using System.Collections.Concurrent;

namespace Proofmark;

/// <summary>
/// 이 stub 호스트에서 도는 property와 그것을 가리는 일(<see cref="Judgement"/>) 사이(#268, #275). 앱은 평소처럼 한 번 돈다. 다만 제품의 몇 메서드가 비어 있다(<see cref="WrongCode.First"/>).
/// 거기서 통과한 것과 실패한 것을 적지 않고 모아 두었다가, 앱이 끝나면 가린다. 그때는 이 프로세스에서 이 property들만 돌므로 결과가 다른 테스트에 달리지 않고, 사용자의 픽스처가 도는 시간도 늘지 않는다.
/// </summary>
internal static class Judge
{
    /// <summary>프레임워크가 버린 검사를 기다리는 간격.</summary>
    static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(50);

    static readonly ConcurrentDictionary<string, HeldFailure> Failures = [with(StringComparer.Ordinal)];
    static readonly ConcurrentQueue<HeldPass> Passes = [];
    static readonly SemaphoreSlim Place = new(1);
    static volatile Judgement? judgement;
    static int started, finished, round;
    static volatile bool judged;

    /// <summary>property마다 틀린 코드와 원래 코드를 견주는 호스트인가.</summary>
    public static bool On { get; } = StubPlan.Current is not null;

    /// <summary>지금 도는 틀린 코드.</summary>
    public static WrongCode Code => judgement?.Code ?? WrongCode.First;

    /// <summary>
    /// 지금 차례의 번호. 틀린 코드를 바꿀 때마다 는다. 테스트 프레임워크가 시간 한도로 버린 검사는 앱이 끝난 뒤에도 돈다. 앞 차례에 시작한 것은 다음 사례를 시작하지 않고, 그 결과는 쓰지 않는다: 어느 코드에서
    /// 나온 것인지 알 수 없다.
    /// </summary>
    public static int Round => Volatile.Read(ref round);

    /// <summary>앱의 코드가 돌기 전에 부른다. CLI의 훅이 부르고, 훅이 돌지 못한 앱에서는 생성된 모듈 초기화가 부른다.</summary>
    public static void Start()
    {
        if (!On || Interlocked.Exchange(ref started, 1) != 0) return;
        BodySwitch.Watch();
        // 앱이 우리가 보지 못하는 길로 프로세스를 끝내도 가린다. 먼저 걸어 두었으므로, 앱이 제 것을 치우기 전에 돈다.
        AppDomain.CurrentDomain.ProcessExit += static (_, _) => Finish();
    }

    /// <summary>가리는 중인가. 이때 도는 앱의 코드는 엔진이 다시 돌린 것이거나, 끝난 앱이 남긴 스레드다.</summary>
    public static bool IsJudging => Volatile.Read(ref finished) != 0 && !judged;

    /// <summary>
    /// 앱이나 테스트 도구가 스스로 프로세스를 끝내려 한다. 런타임이 끝내기 시작하면 이벤트 소스가 모두 꺼져 바깥에 닿는 것을 놓치므로(<see cref="OutsideGuard"/>) 그 전에 가린다. 가리는 중이면 부른 쪽을 돌려보낸다.
    /// </summary>
    public static void End()
    {
        if (On && !judged && !Settle()) throw new StillJudgingException();
    }

    /// <summary>앱이 끝났다. 모아 둔 것을 가리고 결과를 적는다.</summary>
    public static void Finish() => Settle();

    /// <summary>처음 부른 쪽이 가리고 참을 받는다.</summary>
    static bool Settle()
    {
        if (!On || Interlocked.Exchange(ref finished, 1) != 0) return false;
        (judgement = new()).Run();
        Alive.Finish();
        judged = true;
        return true;
    }

    /// <summary>
    /// 검사가 이 property에 닿았다. 처음부터 돌릴 차례면 거짓이다. 참이면 되풀이하는 차례다: 이 property를 되풀이할 것이면 그 자리를 주고, 아니면 null이고 아무것도 하지 않고 돌아간다.
    /// </summary>
    public static bool IsReplaying(string id, out Visit? visit)
    {
        visit = null;
        if (judgement is not { } now || now.IsFresh(id)) return false;
        // 되풀이하는 사례 안에서 부른 검사는 돌리지 않는다. 바깥 것이 차례를 가지고 있다.
        visit = StubRun.Sight is null ? now.Arrive(id) : null;
        return true;
    }

    /// <summary>
    /// 틀린 코드에서 실패했다. 한 틀린 코드에서 여러 번 실패하면(프레임워크가 되풀이함) 처음 것만 견준다.
    /// <para>
    /// 늘 그렇게 실패하는지는 픽스처가 살아 있는 지금 바로 되풀이해 본다. 그러면 앱을 원래 코드와 견줄 때 한 번만 더 돌면 된다. 그럴 것이면 그 자리를 준다. 두 가지는 나중에 한다: 이웃과 나누는 것이 없는 것은 앱이
    /// 끝난 뒤 나란히, 시간을 볼 수 있는 것은 답만 바꾼 코드로.
    /// </para>
    /// </summary>
    public static Visit? Add(HeldFailure held)
    {
        if (held.Run.IsLate || !Failures.TryAdd(held.Id, held))
        {
            held.Run.Forget();
            return null;
        }

        if (!held.IsRefuted || held.IsFree || held.IsTimed) return null;
        held.Expect([Repeats.On(held)], staged: false);
        return held.Arrive();
    }

    /// <summary>틀린 코드에서 실패하지 않고 끝났다: 통과했거나, 모든 사례를 버려 검사한 것이 없다(<see cref="PropertyResult.Rejected"/>).</summary>
    public static void Add(PropertyRun run, PropertyResult ended)
    {
        if (run.IsLate) run.Forget();
        else Passes.Enqueue(new(run, ended, !Statics.IsBroken));
    }

    /// <summary>이 차례를 마치고, 방금 돈 틀린 코드에서 나온 것을 모두 꺼낸다. 프레임워크가 버린 검사가 아직 돌면 끝나기를 기다린다. 그 사례는 <see cref="Endless.First"/>에 끊긴다.</summary>
    public static (List<HeldFailure> Failures, List<HeldPass> Passes) Take()
    {
        Interlocked.Increment(ref round);
        for (var left = Endless.First + TimeSpan.FromSeconds(1); left > TimeSpan.Zero && StubRun.Running.Length > 0; left -= Wait) Thread.Sleep(Wait);
        List<HeldFailure> failures = [.. Failures.Values.OrderBy(static one => one.Id, StringComparer.Ordinal)];
        Failures.Clear();
        List<HeldPass> passes = [];
        while (Passes.TryDequeue(out var pass)) passes.Add(pass);
        return (failures, passes);
    }

    /// <summary>
    /// 호스트를 죽이는 것이 무엇인지 가리려고 property를 하나씩 돌리는 호스트면(<see cref="StubPlan.Single"/>) 제 차례를 기다린다. 돌려준 것을 버리면 차례를 넘긴다. 검사 안에서 부른 검사는 이미 제 차례다.
    /// </summary>
    public static IDisposable? TakeTurn()
    {
        if (!TakesTurn) return null;
        Place.Wait();
        return new Ticket();
    }

    /// <inheritdoc cref="TakeTurn"/>
    public static async ValueTask<IDisposable?> TakeTurnAsync()
    {
        if (!TakesTurn) return null;
        await Place.WaitAsync().ConfigureAwait(false);
        return new Ticket();
    }

    static bool TakesTurn => StubPlan.Current is { Single: true } && StubRun.Sight is null;

    sealed class Ticket : IDisposable
    {
        public void Dispose() => Place.Release();
    }
}
