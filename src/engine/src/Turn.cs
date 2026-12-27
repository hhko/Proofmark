using System.Diagnostics;

namespace Proofmark;

/// <summary>
/// 시제품(성능): 구현 실행이 아직 도는 동안 함께 도는 stub 호스트의 문. 이 호스트만의 것(메모리, 출력 폴더의 사본, 제 임시 폴더, 허락한 폴더의 사본)만 쓰는 동안은 기다리지 않는다.
/// 그 밖의 것에는 처음 닿기 직전에 멈춘다. 문은 둘이다.
/// <list type="bullet">
/// <item>첫 문(<see cref="Wait(string)"/>)은 구현 실행이 모두 끝나면 열린다. 그래서 사용자의 테스트가 이 호스트 때문에 달라지지 않고, 이 호스트도 도는 중인 구현이 바꾸는 것을 보지 않는다.</item>
/// <item>둘째 문(<see cref="Alone"/>)은 다른 stub 호스트까지 끝나야 열린다. 이름 있는 뮤텍스나 포트처럼 프로세스끼리 서로 보이는 것은 한 번에 한 호스트만 쓴다.</item>
/// </list>
/// CLI의 훅이 문을 만들고 연다. 문이 없으면(하나씩 도는 호스트) 늘 열려 있다.
/// </summary>
internal static class Turn
{
    static readonly ManualResetEventSlim[]? Gates = AppContext.GetData(ResultFormat.TurnKey) as ManualResetEventSlim[];
    static int waiting;
    static long passed;
    static long total;

    public static bool Exists => Gates is not null;

    /// <summary>구현 실행이 아직 끝나지 않았는가.</summary>
    public static bool IsClosed => Gates is [{ IsSet: false }, ..];

    /// <summary>
    /// 이 호스트의 것이 아닌 것을 처음 본 때. 그때 있던 것은 이 호스트가 만든 것이 아니다. 문이 없으면 <paramref name="began"/>이다: 그 호스트는 구현 실행이 끝난 뒤에 시작했다.
    /// </summary>
    public static DateTime SeenFrom(DateTime began)
    {
        if (Gates is null) return began;
        Interlocked.CompareExchange(ref passed, DateTime.UtcNow.Ticks, 0);
        return new(Interlocked.Read(ref passed), DateTimeKind.Utc);
    }

    /// <summary>지금 기다리는 스레드가 있는가.</summary>
    public static bool IsWaiting => Volatile.Read(ref waiting) > 0;

    /// <summary>스레드들이 기다린 시간의 합. 되풀이에 거는 한도는 그만큼 늘린다.</summary>
    public static TimeSpan Total => Stopwatch.GetElapsedTime(0, Interlocked.Read(ref total));

    /// <summary>이 호스트만의 것이 아닌 <paramref name="what"/>에 닿으려 한다.</summary>
    public static void Wait(string what) => Wait(0, what);

    /// <summary>프로세스끼리 서로 보이는 <paramref name="what"/>에 닿으려 한다.</summary>
    public static void Alone(string what) => Wait(1, what);

    static void Wait(int level, string what)
    {
        if (Gates is null || Gates[level].IsSet) return;
        var from = Stopwatch.GetTimestamp();
        Interlocked.Increment(ref waiting);
        try
        {
            using (var error = Console.OpenStandardError()) error.Write(System.Text.Encoding.UTF8.GetBytes($"proofmark: PMWAIT{level} {StubRun.CurrentId ?? "(setup)"} {what}\n"));
            Later.Say($"wait{level} {StubRun.CurrentId ?? "(setup)"} {what}");
            Gates[level].Wait();
            Later.Say($"passed{level} {StubRun.CurrentId ?? "(setup)"} {what}");
        }
        finally
        {
            // 기다린 만큼을 먼저 적는다. 표시를 먼저 내리면 그 사이에 한도를 재는 쪽이 기다린 시간을 사례의 시간으로 본다.
            var ticks = Stopwatch.GetTimestamp() - from;
            Interlocked.Add(ref total, ticks);
            StubRun.Waited(ticks);
            Interlocked.Decrement(ref waiting);
        }
    }

    /// <summary>경로에 닿으려 한다. 이 호스트의 것이면 지나간다.</summary>
    public static void Pass(string path)
    {
        if (IsClosed && !OutsideGuard.IsOwn(path)) Wait(path);
    }

    /// <summary>감싼 호출 하나가 알린 것. 막을 일은 여기서 기다리지 않는다: 닿기 전에 던진다.</summary>
    public static void Before(string kind, object? value)
    {
        if (!IsClosed) return;
        if (kind is ResultFormat.DiskOwn or ResultFormat.DiskOpen or ResultFormat.DiskSee or ResultFormat.DiskList or ResultFormat.DiskTree or ResultFormat.DiskRemove or ResultFormat.DiskInto or ResultFormat.DiskMake
            or ResultFormat.DiskAny or ResultFormat.DiskUnseen)
            foreach (var one in value as object?[] ?? [value])
                if (PathOf(one, kind) is { } path) Pass(path);
    }

    /// <summary>경로가 아닐 수 있는 인자는 완전한 경로이거나 그 이름의 것이 있을 때만 경로다.</summary>
    static string? PathOf(object? value, string kind)
    {
        try
        {
            return value switch
            {
                string { Length: > 0 } text when kind is not (ResultFormat.DiskAny or ResultFormat.DiskUnseen) || Path.IsPathFullyQualified(text) || text.StartsWith("file:", StringComparison.OrdinalIgnoreCase) || Path.Exists(text) => StubShadow.FullPath(text),
                FileSystemInfo info => info.FullName,
                FileStream { CanRead: true } stream when Path.IsPathRooted(stream.Name) => stream.Name,
                _ => null,
            };
        }
        catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException or System.Security.SecurityException or ObjectDisposedException or UnauthorizedAccessException)
        {
            // 경로가 아니다. 감싼 호출이 스스로 실패한다.
            return null;
        }
    }
}
