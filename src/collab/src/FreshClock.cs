using System.ComponentModel;
using System.Diagnostics;
using ThreadState = System.Diagnostics.ThreadState;

namespace Proofmark.Cli;

/// <summary>
/// 띄운 프로세스가 쓴 시간. 일한 시간과 스스로 기다린 시간(잠, 서로 기다림)은 모두 세고, 일할 것이 있는데 차례를 받지 못한 시간은 <see cref="Turns"/>에 하나만 센다.
/// 벽시계로 재면 컴퓨터가 바쁠 때 맞는 property가 한도에 걸려 답을 잃는다. 한가한 컴퓨터에서는 벽시계와 같고, 언제나 그보다 길지 않다.
/// </summary>
internal sealed class FreshClock(Process process)
{
    /// <summary>이만큼마다 본다. 거의 모든 프로세스는 처음 보기 전에 끝나므로, 보는 값은 오래 도는 것만 치른다.</summary>
    static readonly TimeSpan Step = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// 차례를 기다린 시간도 이만큼에 하나는 센다. 아주 세지 않으면, 끝나지 않는데 차례도 거의 받지 못하는 것을 언제까지 기다릴지 정해지지 않는다.
    /// 재서 정했다(GitHub의 Windows, 우리만 우선순위가 낮고 CPU를 다 쓰는 일이 코어 수만큼과 그 두 배): 0.3초면 끝나는 property 서른 개의 벽시계가 71~207초로 늘었고, 열에 하나를 세면 스물여덟이 4~8초였다. 더 많이 세면 이런 때에 맞는 property가 답을 잃는다.
    /// 그 대신 끝나지 않는데 차례도 거의 받지 못하는 것은 한도의 열 배까지 기다린다.
    /// </summary>
    const int Turns = 10;

    readonly Stopwatch clock = Stopwatch.StartNew();
    TimeSpan seen, worked;

    public TimeSpan Total { get; private set; }

    /// <summary>프로세스의 끝(<paramref name="exit"/>)을 기다린다. 그 전에 <paramref name="limit"/>만큼 썼으면 거짓이다. 한도는 도는 동안 알아도 된다: 알 때까지는 끊지 않는다.</summary>
    public async Task<bool> EndsIn(Task exit, Task<TimeSpan> limit, CancellationToken stop)
    {
        while (true)
        {
            var left = limit.IsCompleted ? await limit - Total : Step;
            if (left <= TimeSpan.Zero) return false;
            var pause = Task.Delay((int)Math.Clamp(left.TotalMilliseconds, 10, Step.TotalMilliseconds), stop);
            await (limit.IsCompleted ? Task.WhenAny(exit, pause) : Task.WhenAny(exit, pause, limit));
            stop.ThrowIfCancellationRequested();
            Look(exit.IsCompleted);
            if (exit.IsCompleted) return true;
        }
    }

    /// <summary>
    /// 앞에 본 뒤로 쓴 시간을 더한다. 여러 스레드가 함께 일해도 흐른 시간까지만 세고, 스레드가 모두 기다리고 있으면 흐른 시간을 모두 센다. 끝났거나 볼 수 없으면 가릴 수 없으므로 그것도 모두 센다.
    /// 기다린 시간은 한 번에 두 걸음까지만 본다. 그보다 늦게 보았으면 보는 쪽이 차례를 기다렸거나 컴퓨터가 잠들었던 것이다.
    /// </summary>
    void Look(bool isOver)
    {
        var (since, work, isWaiting) = (clock.Elapsed - seen, TimeSpan.Zero, true);
        seen += since;
        if (!isOver)
        {
            try
            {
                process.Refresh();
                var total = process.TotalProcessorTime;
                (work, worked) = (total - worked, total);
                isWaiting = process.Threads.Cast<ProcessThread>().All(static thread => IsWaiting(thread.ThreadState));
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or IOException or UnauthorizedAccessException)
            {
            }
        }

        var waited = since < Step * 2 ? since : Step * 2;
        var least = isWaiting ? waited : waited / Turns;
        Total += work < least ? least : work < since ? work : since;
    }

    /// <summary>macOS에서 .NET은 기다리는 스레드를 Standby라고 한다. Windows에서 그 말은 곧 돌 차례라는 뜻이다.</summary>
    static bool IsWaiting(ThreadState state) => state is ThreadState.Wait or ThreadState.Terminated || (state is ThreadState.Standby && OperatingSystem.IsMacOS());
}
