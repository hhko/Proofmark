namespace Proofmark.Cli;

/// <summary>
/// 여럿을 함께 하는 두 가지 길. 앱 여러 개를 한꺼번에 준비하므로, 스레드 풀의 자리를 붙잡은 채 다른 자리가 나기를 기다리면 모두가 서로를 기다리며 몇 초씩 선다. PLINQ가 그렇게 기다린다. 그래서
/// 이 도구는 그것 대신 이것을 쓴다.
/// </summary>
internal static class Together
{
    /// <summary>계산을 나눠 하고 준 순서대로 돌려준다. 부른 스레드도 함께 하므로, 풀에 남은 자리가 없어도 나아간다.</summary>
    public static TMade[] Make<T, TMade>(IReadOnlyList<T> items, Func<T, TMade> make)
    {
        var made = new TMade[items.Count];
        Parallel.For(0, items.Count, at => made[at] = make(items[at]));
        return made;
    }

    /// <summary>맞는 것만 준 순서대로 돌려준다. 가리는 일을 나눠 한다.</summary>
    public static List<T> Where<T>(IReadOnlyList<T> items, Func<T, bool> isWanted)
    {
        var wanted = Make(items, isWanted);
        return [.. items.Where((_, at) => wanted[at])];
    }

    /// <summary>다른 프로세스를 기다리는 것이 대부분인 일을 함께 한다. 저마다 제 스레드에서 기다린다.</summary>
    /// <param name="count">일의 수. 저마다 0부터의 번호를 받는다.</param>
    /// <param name="degree">한 번에 하는 수.</param>
    public static void Wait(int count, int degree, Action<int> work)
    {
        var next = -1;
        Task.WaitAll([.. Enumerable.Range(0, Math.Min(count, degree)).Select(_ => Task.Factory.StartNew(Work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))]);

        void Work()
        {
            for (var at = Interlocked.Increment(ref next); at < count; at = Interlocked.Increment(ref next)) work(at);
        }
    }
}
