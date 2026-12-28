using System.Diagnostics;

namespace Proofmark;

/// <summary>
/// 틀린 코드에서 끝나지 않는 사례를 그 자리에서 끊는다(#246, #273). 늘 false를 돌려주는 메서드는 테스트의 반복을 끝나지 않게 할 수 있다. 호스트를 통째로 죽이면 같은 앱의 다른 property까지 결과를 잃고,
/// 다시 시작하는 시간도 든다.
/// .NET의 ControlledExecution은 도는 스레드에 예외를 던져 끊는다. 잠금은 finally에서 풀리지만 앱의 자료가 반쯤 고쳐진 채 남을 수 있다. 그래서 견주는 호스트(<see cref="Judge.On"/>)에서만 쓰고, 끊긴
/// property의 그 결과는 세지 않는다. 다른 property는 원래 코드로 되돌린 뒤의 되풀이가 다시 본다. 본문이 기다리는 동안(await)은 끊지 못하므로 두고 간다.
/// </summary>
internal static class Endless
{
    /// <summary>처음 도는 사례의 한도. 가설이다. 사용자의 테스트와 함께 돌아 느린 때이므로 넉넉히 둔다. 구현에서 그 property가 걸린 시간에 견준 한도로 바꿀 때 다시 본다(#246).</summary>
    public static readonly TimeSpan First = TimeSpan.FromSeconds(3);

    /// <summary>끊었는데도 이만큼 더 돌면 끊을 수 없는 것이다(finally 안의 반복, 네이티브 코드). 가설이다.</summary>
    const int MostStuck = 60;

    /// <summary>심장 박동의 간격.</summary>
    static readonly TimeSpan Beat = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// 메모리가 이만큼 되면 끊는다. 컴퓨터가 가진 것에 견준 몫이고, 가설이다. 틀린 코드가 끝을 알려 주지 않으면 테스트의 반복이 목록을 끝없이 늘린다.
    /// </summary>
    static readonly long MostMemory = GC.GetTotalMemory(false) + (GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 8);

    static readonly Lock Gate = new();
    static readonly List<Guard> Running = [];
    static bool beats;

    [ThreadStatic]
    static bool inside;

    /// <summary>
    /// 본문을 돌리고 그 예외를 돌려준다. 끊었으면 <see cref="EndlessCaseException"/>, 사례가 띄운 스레드가 예외로 끝났으면 그 예외다. 견주는 호스트가 아니면 본문만 돌린다.
    /// </summary>
    public static Exception? Run(Func<Exception?> body, TimeSpan most)
    {
        if (inside || !Judge.On) return body();
        Exception? ended = null;
        var sight = StubRun.Sight;
        sight?.Begin();
        using var stop = new CancellationTokenSource();
        using var guard = new Guard(most, stop.Cancel);
        inside = true;
        try
        {
            // CLI가 띄운 stub 호스트에서만 돌고, 끊은 사례는 아무것도 증명하지 않는다.
#pragma warning disable SYSLIB0046
            System.Runtime.ControlledExecution.Run(() => ended = body(), stop.Token);
#pragma warning restore SYSLIB0046
            return sight?.Background ?? (sight?.IsCut == true ? new EndlessCaseException(full: false) : ended);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // 늘린 것을 놓아야 다음 사례가 같은 까닭으로 끊기지 않는다.
            ended = null;
            if (guard.Full) GC.Collect();
            return sight?.Background ?? new EndlessCaseException(guard.Full);
        }
        finally
        {
            inside = false;
        }
    }

    /// <summary>비동기 본문의, 처음 기다리기 전까지의 부분.</summary>
    public static Task Start(Func<Task> body, TimeSpan most)
    {
        if (inside || !Judge.On) return body();
        Task? pending = null;
        return Run(() =>
        {
            try
            {
                pending = body();
                return null;
            }
            catch (Exception cause)
            {
                return cause;
            }
        }, most) is { } cause ? Task.FromException(cause) : pending!;
    }

    /// <summary>
    /// 비동기 본문의 끝을 한도 안에서 기다린다. 본문의 예외는 던지지 않는다: 여기서 던지면 실패의 스택에 엔진의 프레임이 하나 더 보이므로, 부른 쪽이 본문을 기다려 제자리에서 받는다.
    /// </summary>
    public static async Task Within(Task pending, TimeSpan most)
    {
        if (!pending.IsCompleted)
        {
            var over = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var guard = new Guard(most, () => over.TrySetResult());
            if (await Task.WhenAny(pending, over.Task).ConfigureAwait(false) != pending) throw StubRun.Sight?.Background ?? new EndlessCaseException(guard.Full);
        }

        if (StubRun.Sight?.Background is { } thrown) throw thrown;
    }

    /// <summary>돌려준 것을 버리기 전에 한도가 지나면 이 호스트를 끝낸다. 본문 밖(생성자)에서 끝나지 않는 것은 여기서 끊을 수 없다.</summary>
    public static IDisposable Kill(TimeSpan most) => new Guard(most, static () => { });

    /// <summary>그 property의 도는 사례를 지금 끊는다.</summary>
    public static void Cut(string id)
    {
        List<Guard> now;
        lock (Gate) now = [.. Running.Where(one => one.Id == id)];
        foreach (var one in now) one.Over(full: false);
    }

    /// <summary>
    /// 도는 사례마다 박동을 센다. 시계로 세지 않는 까닭: 사용자의 테스트와 함께 도느라 이 프로세스가 CPU를 얻지 못하면 박동도 그만큼 늦으므로, 한도가 저절로 늘어난다.
    /// 스레드 풀이 막혀도 세야 하므로 제 스레드에서 돈다. 문(<see cref="Turn"/>)에서 기다리는 동안은 세지 않는다.
    /// </summary>
    static void Watch()
    {
        while (true)
        {
            Thread.Sleep(Beat);
            List<Guard> over;
            var full = GC.GetTotalMemory(false) > MostMemory;
            lock (Gate)
            {
                if (Turn.IsWaiting && !full) continue;
                over = [.. Running.Where(one => one.Counts(full))];
                // 돌던 것은 파일에 적혀 있다(Alive). CLI가 그것을 빼고 다시 띄운다.
                if (Running.Exists(static one => one.IsStuck)) Process.GetCurrentProcess().Kill();
            }

            // 끊는 호출은 그 스레드가 끊길 때까지 돌아오지 않는다. finally 안의 반복은 끊기지 않으므로 여기서 부르면 박동도 멈춘다.
            foreach (var one in over) new Thread(() => one.Over(full)) { IsBackground = true, Name = "Proofmark" }.Start();
        }
    }

    /// <summary>도는 사례 하나. 한도가 지나면 끊는 일을 부른다.</summary>
    sealed class Guard : IDisposable
    {
        readonly long most;
        readonly Action over;
        long seen;

        public Guard(TimeSpan most, Action over)
        {
            (this.most, this.over) = ((long)(most / Beat), over);
            lock (Gate)
            {
                Running.Add(this);
                if (beats) return;
                beats = true;
                new Thread(Watch) { IsBackground = true, Name = "Proofmark" }.Start();
            }
        }

        public string? Id { get; } = StubRun.CurrentId;

        /// <summary>메모리를 너무 썼는가.</summary>
        public bool Full { get; private set; }

        public bool IsStuck => seen > most + MostStuck;

        /// <summary>한 박동을 세고, 지금 끊을지 답한다. 메모리가 넘쳤을 때는 누가 썼는지 모르므로 한 박동 넘게 돈 것을 모두 끊는다. 다시 볼 때는 함께 돌지 않는다.</summary>
        public bool Counts(bool full) => ++seen == most || (full && seen > 1);

        public void Over(bool full)
        {
            Full = full;
            over();
        }

        public void Dispose()
        {
            lock (Gate) Running.Remove(this);
        }
    }
}

/// <summary>틀린 코드에서 사례가 한도 안에 끝나지 않았거나 메모리를 너무 썼다. 반증이 아니다.</summary>
internal sealed class EndlessCaseException(bool full) : InvalidOperationException(full ? "The case used too much memory on this wrong code." : "The case did not end on this wrong code.");
