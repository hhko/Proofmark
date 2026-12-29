using System.Diagnostics;

namespace Proofmark;

/// <summary>
/// 틀린 코드에서 끝나지 않는 사례를 그 자리에서 끊는다(#246, #273). 늘 false를 돌려주는 메서드는 테스트의 반복을 끝나지 않게 할 수 있다. 호스트를 통째로 죽이면 같은 앱의 다른 property까지 결과를 잃고,
/// 다시 시작하는 시간도 든다. 끊는 길은 셋이고, 앞의 것으로 끝나지 않을 때만 뒤의 것을 쓴다.
/// <list type="number">
/// <item>제품을 부르는 반복은 다음 부름이 예외로 끝낸다(<see cref="PropertySight.Stop"/>). 끝나지 않는 반복은 거의 이것이다: 제품의 답을 기다리므로 제품을 부른다.</item>
/// <item>막혀 기다리는 스레드는 깨운다(<see cref="Waker"/>).</item>
/// <item>둘 다 아닌 반복은 .NET의 ControlledExecution이 끊는다. 이것을 끝에 두는 까닭: Linux에서 재어 보면 막혀 기다리는 스레드를 끊지 못하고, 아무것도 부르지 않는 반복을 끊다가 런타임이 스스로 죽기도 한다.
/// 예외를 잡은 자리(catch) 안에서 도는 코드는 Windows에서도 끊지 못한다.</item>
/// </list>
/// 잠금은 finally에서 풀리지만 앱의 자료가 반쯤 고쳐진 채 남을 수 있다. 그래서 견주는 호스트(<see cref="Judge.On"/>)에서만 쓰고, 끊긴 property의 그 결과는 세지 않는다. 다른 property는 원래 코드로 되돌린 뒤의
/// 되풀이가 다시 본다. 본문이 기다리는 동안(await)은 끊지 못하므로 두고 간다.
/// </summary>
internal static class Endless
{
    /// <summary>처음 도는 사례의 한도. 가설이다. 사용자의 테스트와 함께 돌아 느린 때이므로 넉넉히 둔다. 구현에서 그 property가 걸린 시간에 견준 한도로 바꿀 때 다시 본다(#246).</summary>
    public static readonly TimeSpan First = TimeSpan.FromSeconds(3);

    /// <summary>끊었는데도 이만큼 더 돌면 끊을 수 없는 것이다(finally 안의 반복, 네이티브 코드). 가설이다.</summary>
    const int MostStuck = 60;

    /// <summary>끊는 길 하나가 듣는지 이만큼 기다려 본다. 가설이다.</summary>
    const int Patience = 2;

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
        Waker waker = new(Thread.CurrentThread);
        using Guard guard = new(most, () => sight?.Stop(), waker.Wake, () => Abort(stop));
        inside = true;
        try
        {
            // CLI가 띄운 stub 호스트에서만 돌고, 끊은 사례는 아무것도 증명하지 않는다.
#pragma warning disable SYSLIB0046
            System.Runtime.ControlledExecution.Run(() =>
            {
                try
                {
                    ended = body();
                }
                finally
                {
                    // 이 뒤에 런타임이 끊는 호출을 기다릴 수 있다. 그때 깨우면 이 스레드가 나중에 끊긴다.
                    waker.End();
                }
            }, stop.Token);
#pragma warning restore SYSLIB0046
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
        finally
        {
            waker.End();
            inside = false;
        }

        if (sight?.Background is { } thrown) return thrown;
        // 끊는 예외를 본문이 잡아 다른 모습으로 끝났어도 끊은 것이다.
        if (!guard.IsOver && sight?.IsCut != true) return ended;
        // 늘린 것을 놓아야 다음 사례가 같은 까닭으로 끊기지 않는다.
        ended = null;
        if (guard.Full) GC.Collect();
        return new EndlessCaseException(guard.Full);
    }

    /// <summary>끊는 호출은 그 스레드가 끊길 때까지 돌아오지 않는다. finally 안의 반복은 끊기지 않으므로, 박동을 세는 스레드에서 부르면 박동도 멈춘다.</summary>
    static void Abort(CancellationTokenSource stop) => new Thread(() =>
    {
        try
        {
            stop.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 그 사이에 끝났다.
        }
    }) { IsBackground = true, Name = "Proofmark" }.Start();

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
    /// 비동기 본문의 끝을 한도 안에서 기다린다. 끊은 까닭이나 사례가 띄운 스레드의 예외를 돌려주고, 제때 끝났으면 null이다. 본문의 예외는 주지 않는다: 부른 쪽이 본문을 기다려 제자리에서 받아야 실패의 스택에 엔진의
    /// 프레임이 더 보이지 않는다.
    /// <para>
    /// 던지지 않고 돌려주는 까닭: 비동기 메서드가 예외로 끝나면, 그것을 기다리던 쪽은 그 예외를 잡은 자리 안에서 이어 돈다. 테스트 프레임워크가 거기서 부르는 다음 테스트들은 끝나지 않아도 끊을 수 없다. 본문이 예외로 끝났을
    /// 때도 그런 자리이므로 새 스택으로 옮긴다.
    /// </para>
    /// </summary>
    public static async Task<Exception?> Within(Task pending, TimeSpan most)
    {
        var sight = StubRun.Sight;
        if (!pending.IsCompleted)
        {
            var over = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using Guard guard = new(most, () =>
            {
                sight?.Stop();
                over.TrySetResult();
            });
            if (await Task.WhenAny(pending, over.Task).ConfigureAwait(false) != pending) return sight?.Background ?? new EndlessCaseException(guard.Full);
            if (!pending.IsCompletedSuccessfully) await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }

        return sight?.Background;
    }

    /// <summary>돌려준 것을 버리기 전에 한도가 지나면 이 호스트를 끝낸다. 본문 밖(생성자)에서 끝나지 않는 것은 여기서 끊을 수 없다.</summary>
    /// <param name="slot">까닭을 적을 자리(<see cref="Alive"/>).</param>
    public static IDisposable Kill(TimeSpan most, int slot) => new Guard(most, () => Alive.Mark(slot, ResultFormat.RunningCut));

    /// <summary>그 property의 도는 사례를 지금 끊는다.</summary>
    public static void Cut(string id)
    {
        lock (Gate)
            foreach (var one in Running.Where(one => one.Id == id)) one.End(full: false);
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
            var full = GC.GetTotalMemory(false) > MostMemory;
            lock (Gate)
            {
                if (Turn.IsWaiting && !full) continue;
                foreach (var one in Running) one.Count(full);
                // 돌던 것은 파일에 적혀 있다(Alive). CLI가 그것을 빼고 다시 띄운다.
                if (Running.Exists(static one => one.IsStuck)) Process.GetCurrentProcess().Kill();
            }
        }
    }

    /// <summary>
    /// 막혀 기다리는 본문을 깨운다(<see cref="Thread.Interrupt"/>). 기다리지 않는 스레드를 깨우면 그 표시가 남아 다음에 기다리는 자리에서 예외가 된다. 그 자리가 런타임이 끊는 도중이거나 테스트 프레임워크의 것이면
    /// 안 되므로, 기다리는 때에만 깨우고 본문이 끝난 뒤에는 깨우지 않는다. 잠금은 쓰지 않는다: 본문의 스레드가 그것을 쥔 채 끊기면 박동이 멈춘다.
    /// </summary>
    sealed class Waker(Thread thread)
    {
        const int Open = 0, Waking = 1, Ended = 2;
        int state;
        volatile bool woken;

        public void Wake()
        {
            if ((thread.ThreadState & System.Threading.ThreadState.WaitSleepJoin) == 0 || Interlocked.CompareExchange(ref state, Waking, Open) != Open) return;
            woken = true;
            thread.Interrupt();
            Volatile.Write(ref state, Open);
        }

        /// <summary>본문이 끝났다. 깨운 것이 아직 닿지 않았으면 여기서 받아 버린다. 두 번 불러도 된다.</summary>
        public void End()
        {
            while (true)
            {
                try
                {
                    while (Interlocked.CompareExchange(ref state, Ended, Open) == Waking) Thread.Yield();
                    if (woken) Thread.Sleep(1);
                    return;
                }
                catch (ThreadInterruptedException)
                {
                }
            }
        }
    }

    /// <summary>도는 사례 하나. 한도가 지나면 <paramref name="end"/>를 부르고, 그래도 끝나지 않으면 <paramref name="wake"/>를 박동마다, <paramref name="abort"/>를 한 번 부른다.</summary>
    sealed class Guard : IDisposable
    {
        readonly long most;
        readonly Action? end, wake, abort;
        long seen, over;

        public Guard(TimeSpan most, Action? end = null, Action? wake = null, Action? abort = null)
        {
            (this.most, this.end, this.wake, this.abort) = ((long)(most / Beat), end, wake, abort);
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

        /// <summary>끊기 시작했는가.</summary>
        public bool IsOver => Volatile.Read(ref over) != 0;

        public bool IsStuck => over != 0 && seen > over + MostStuck;

        /// <summary>한 박동을 센다. 메모리가 넘쳤을 때는 누가 썼는지 모르므로 한 박동 넘게 돈 것을 모두 끊는다. 다시 볼 때는 함께 돌지 않는다.</summary>
        public void Count(bool full)
        {
            seen++;
            if (over == 0)
            {
                if (seen >= most || (full && seen > 1)) End(full);
                return;
            }

            if (seen >= over + Patience) wake?.Invoke();
            if (seen == over + (2 * Patience)) abort?.Invoke();
        }

        /// <summary>끊기 시작한다.</summary>
        public void End(bool full)
        {
            if (over != 0) return;
            Full = full;
            Volatile.Write(ref over, Math.Max(1, seen));
            end?.Invoke();
        }

        public void Dispose()
        {
            lock (Gate) Running.Remove(this);
        }
    }
}

/// <summary>틀린 코드에서 사례가 한도 안에 끝나지 않았거나 메모리를 너무 썼다. 반증이 아니다.</summary>
internal sealed class EndlessCaseException(bool full) : InvalidOperationException(full ? "The case used too much memory on this wrong code." : "The case did not end on this wrong code.");
