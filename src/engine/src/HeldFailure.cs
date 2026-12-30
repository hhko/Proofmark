using System.Reflection;

namespace Proofmark;

/// <summary>
/// 틀린 코드에서 실패한 사례 하나(#268). 바로 결과로 적지 않고 붙잡아 두었다가, 같은 입력을 틀린 코드와 원래 코드에서 더 돌린다(<see cref="Repeats"/>). 틀린 코드에서는 늘 같은 실패이고 원래
/// 코드에서는 늘 통과할 때만 그 실패가 틀린 답 때문이다. 언제 어느 코드에서 돌릴지는 <see cref="Judgement"/>가 정한다.
/// <para>
/// 테스트 프레임워크는 한 메서드를 여러 번 부를 수 있다(되풀이 특성, 인자가 있는 테스트 클래스). 그때마다 새 자리(<see cref="Visit"/>)이고 저마다 모든 토막을 돈다. 원래 코드에서는 모든 자리가 통과해야
/// 하고, 틀린 코드에서는 한 자리라도 늘 실패하면 된다. 실패한 자리만 견주려면 어느 자리였는지 알아야 하는데 알 수 없다. 아무 자리나 견주면, 혼자 실패하는 자리의 실패를 다른 자리의 통과와 견주어
/// 약한 property를 증명하게 된다.
/// </para>
/// </summary>
/// <param name="run">실패한 실행.</param>
/// <param name="thrown">테스트 프레임워크에 던질 예외.</param>
/// <param name="result">다시 실패했을 때 적을 결과.</param>
/// <param name="test">property가 있는 어셈블리.</param>
internal sealed class HeldFailure(PropertyRun run, PropertyFailedException thrown, PropertyResult result, Assembly? test)
{
    /// <summary>되풀이하는 사례의 한도는 적어도 이만큼이다. 이 값과 배수는 가설이다.</summary>
    static readonly TimeSpan LeastLimit = TimeSpan.FromSeconds(5);

    readonly Lock gate = new();
    readonly List<Visit> visits = [];
    readonly Traces shared = StubRun.Unowned.Traces;
    IReadOnlyList<Step>? expected;
    bool isStaged;

    /// <summary>원래 코드에서 되풀이했더니 통과했다. 준비가 막혔더라도 그것은 까닭이 아니다.</summary>
    bool isCleared;

    /// <summary>원래 코드에서 되풀이할 때마다 몇 자리가 있었는지, 가장 적은 것. 되풀이한 적이 없으면 0이다.</summary>
    int places;

    public string Id => run.PropertyId;

    public PropertyRun Run => run;

    public Assembly? Test => test;

    /// <summary>이 property의 코드가 닿을 수 있는 것.</summary>
    public PropertyReach Reach { get; } = StubPlan.Current!.ReachOf(run.PropertyId);

    public bool IsTimed => Reach.HasFlag(PropertyReach.Timed);

    public bool IsClosed => Reach.HasFlag(PropertyReach.Closed);

    /// <summary>
    /// 이웃과 함께 돌아도 서로 보이지 않는가: 메모리만, 그것도 제가 만든 것만 쓰고 픽스처가 없다. 시간을 보는 것은 함께 돌면 느려지므로 아니다.
    /// </summary>
    public bool IsFree => (Reach & (PropertyReach.Closed | PropertyReach.Direct | PropertyReach.Shares | PropertyReach.Timed)) == (PropertyReach.Closed | PropertyReach.Direct);

    /// <summary>되풀이할 수(<see cref="Repeats"/>).</summary>
    public int Trials { get; } = Repeats.Count(run.Examples, run.Took, StubPlan.Current!.ReachOf(run.PropertyId));

    /// <summary>이 실패가 난 틀린 코드.</summary>
    public WrongCode Under { get; } = Judge.Code;

    /// <summary>그 틀린 코드에서 이 property가 본 것. 되풀이하면서 보는 것도 여기에 더한다.</summary>
    public Traces Seen { get; } = StubRun.SightOf(run.PropertyId)!.Traces;

    /// <summary>마지막으로 되풀이한 때 픽스처와 정적 초기화가 본 것.</summary>
    public Traces Around { get; set; } = new();

    /// <summary>이 실패가 나기 전에 앱의 정적 생성자 하나가 예외로 끝났다(<see cref="Statics.IsBroken"/>). 새 상태에서 다시 보지 않으면 증거로 쓰지 않는다.</summary>
    public bool IsBroken { get; private set; } = Statics.IsBroken;

    /// <summary>이 property의 사례가 깨운 정적 생성자를 끝낸 예외. 진짜 프로그램이면 이 사례도 거기서 <see cref="TypeInitializationException"/>으로 끝났을 것이다.</summary>
    Exception? fault = StubRun.SightOf(run.PropertyId)!.Fault;

    /// <inheritdoc cref="fault"/>
    public bool IsWaker => fault is not null;

    /// <summary>단언의 실패인가. 아니면 되풀이해도 거부가 되지 않는다.</summary>
    public bool IsRefuted => result.Assertion;

    /// <summary>되풀이가 바라던 것과 어긋난 첫 까닭(<see cref="ResultFormat.Misfit"/>의 값).</summary>
    public string? Misfit { get; private set; }

    /// <summary>그 어긋남이 틀린 코드에서 통과한 것이었는가.</summary>
    public bool HasPassed { get; private set; }

    /// <summary>
    /// 틀린 코드를 알아채지 못하는 것으로 가려졌다. 더 보지 않는다. 처음 실패한 틀린 코드에서 되풀이하니 통과했거나(<see cref="Judgement"/>), 틀린 답을 보지 않는다(<see cref="Ignores"/>).
    /// </summary>
    public bool IsWeak { get; set; }

    /// <summary>
    /// 틀린 답을 보지 않는다: 사례 안에서 틀린 답을 받고도 통과했거나, 온 프로그램이 틀린 데서 혼자 돌면 통과한다. 처음에 실패한 것은 준비가 틀렸거나 이웃이 남긴 것 때문이다. 통과한 것으로 적는다.
    /// </summary>
    public bool Ignores { get; private set; }

    /// <summary>단언으로 실패했고 아직 어긋난 것이 없다.</summary>
    public bool Holds => IsRefuted && Misfit is null && !IsBroken;

    /// <summary>적으면 거부로 셀 수 있는 것인가.</summary>
    public bool Counts => Holds && Seen.IsClean;

    /// <summary>틀린 코드에서 끝나지 않는다. 되풀이하면 그때마다 한도만큼 기다린다.</summary>
    public bool IsEndless => IsCut || Misfit == ResultFormat.Endless;

    /// <summary>처음 돌 때 한도에 닿아 끊었는가. 본래 느린 것일 수도 있다.</summary>
    public bool IsCut => thrown.InnerException is EndlessCaseException;

    /// <summary>실패한 것이 아니라 통과하면서 너무 오래 걸려 끊었으면, 그때까지 통과한 사례의 수(<see cref="Endless.Enough"/>). 아니면 0이다.</summary>
    public int Passes => thrown.InnerException is EndlessCaseException { Passed: var some } ? some : 0;

    /// <summary>메모리를 너무 써서 끊었는가. 함께 돌던 것이 쓴 것일 수도 있다.</summary>
    public bool IsFull => thrown.InnerException is EndlessCaseException { IsFull: true };

    /// <summary>되풀이하는 사례 하나의 한도. 끊은 것은 원래 코드에서만 되풀이한다. 얼마나 걸리는지 거기서 처음 알게 되므로 넉넉히 기다린다.</summary>
    public TimeSpan Limit => IsCut ? Endless.Longest : new[] { LeastLimit, run.Took * 5, Endless.LimitOf(null) }.Max();

    /// <summary>원래 코드에서 되풀이한 사례가 끝까지 도는 데 걸린 시간 가운데 가장 긴 것.</summary>
    public TimeSpan Pace { get; private set; }

    /// <summary>
    /// 이것을 끝낸 예외나, 이것이 깨운 정적 생성자를 끝낸 예외 안에 든, 막힌 일. 정적 생성자가 막히면 그 형식을 쓰는 것마다 같은 예외를 받는다. 막힌 일은 그때 돌던 것이 아니라 준비의 것으로 적으므로(<see cref="StubRun.Blocked"/>), 그것에 걸린
    /// property는 이것으로 안다.
    /// </summary>
    StubBlockedException? Stopped => StubBlockedException.In(thrown.InnerException) ?? StubBlockedException.In(fault);

    /// <summary>
    /// 원래 코드에서 한 번 돌려 보아야 까닭을 아는가: 원본에는 있지만 이 실행에는 없는 것을 읽으려 했거나(<see cref="Traces.Withheld"/>), 이것이 아니라 준비가 막혔다. 막힌 준비는 이것과 상관없는
    /// 클래스의 것일 수 있다.
    /// </summary>
    public bool IsInDoubt => Seen.Blocked is null && Stopped is null && (Seen.Withheld ?? shared.Withheld ?? shared.Blocked) is not null;

    /// <summary>한 자리가 많아야 몇 번 도는가. 토막들에, 어긋났을 때 더 도는 둘(<see cref="Visit"/>)과 자리를 만드는 몫 하나를 더한다.</summary>
    public int Runs
    {
        get
        {
            lock (gate) return (expected?.Sum(static s => s.Count + s.Luck) ?? 0) + 3;
        }
    }

    /// <summary>
    /// 이제부터 닿는 자리마다 이 토막들을 차례로 돌린다. <paramref name="staged"/>면 한 번에 한 자리씩이다(<see cref="BodySwitch.Stage"/>).
    /// </summary>
    public void Expect(IReadOnlyList<Step> steps, bool staged)
    {
        lock (gate)
        {
            visits.Clear();
            (expected, isStaged) = (steps, staged);
        }
    }

    /// <summary>검사가 이 property에 닿았다. 되풀이할 차례면 그 자리를 돌려준다.</summary>
    public Visit? Arrive()
    {
        lock (gate)
        {
            if (expected is null) return null;
            Visit visit = new(this, expected, isStaged);
            visits.Add(visit);
            return visit;
        }
    }

    /// <summary>제 차례를 기다린 자리가 아직 돌아야 하는가. 프레임워크가 시간 한도로 버린 자리는 늦게 차례를 얻을 수 있다.</summary>
    public bool Awaits(Visit visit)
    {
        lock (gate) return expected is not null && visits.Contains(visit);
    }

    /// <summary>원래 코드에서 한 번 끝까지 돌았다.</summary>
    public void Finish(TimeSpan took)
    {
        lock (gate)
            if (took > Pace) Pace = took;
    }

    /// <summary>되풀이할 때가 끝났다. 아직 시작하지 않은 자리는 돌지 않는다.</summary>
    public void Stop()
    {
        lock (gate) expected = null;
    }

    /// <summary>돈 자리들을 모아 본다. 어긋난 것이 있으면 <see cref="Misfit"/>에 남긴다.</summary>
    public void Close()
    {
        Stop();
        lock (gate)
        {
            if (Misfit is not null) return;
            if (visits.Exists(static v => v.HasOriginal)) places = places == 0 ? visits.Count : Math.Min(places, visits.Count);
            if (visits.Count == 0)
            {
                Misfit = ResultFormat.NotRunAgain;
                return;
            }

            // 원래 코드에서는 모든 자리가 통과해야 한다. 끝까지 돌지 못한 자리는 통과한 것이 아니다.
            if (visits.Find(static v => !v.IsDone || v.IsOriginalLost) is { } lost)
            {
                Misfit = lost.Misfit ?? ResultFormat.NotRunAgain;
                return;
            }

            isCleared |= visits.Exists(static v => v.HasOriginal);
            // 틀린 코드에서는 한 자리라도 늘 실패하면 된다.
            if (visits.Exists(static v => v.Misfit is null)) return;
            var wrong = visits.Find(static v => v.Ignores) ?? visits[0];
            HasPassed = wrong.IsPass;
            Misfit = wrong.Misfit;
            if (wrong.Ignores) Ignore();
        }
    }

    /// <summary>답만 틀리고 걸리는 시간은 원래와 같은 코드에서 통과했다. 그 까닭을 적는다.</summary>
    public void Pass(string why) => (Misfit, HasPassed) = (why, true);

    /// <summary>
    /// 단언에 닿지 못한 것을 원래 코드에서 한 번 돌린 끝을 본다(<see cref="Judgement"/>의 Ask). 거기서도 통과하지 못했으면 그것이 까닭이고, 아니면 앞의 까닭(<paramref name="before"/>)이 남는다.
    /// </summary>
    public void Answer(string? before)
    {
        if (!Ignores) (Misfit, HasPassed) = (Misfit is ResultFormat.FailsOnOriginal or ResultFormat.Endless ? ResultFormat.FailsOnOriginal : before, false);
    }

    /// <summary>틀린 답을 보지 않는 것으로 가린다.</summary>
    public void Ignore() => IsWeak = Ignores = true;

    /// <summary>앞에서 가린 것을 잊는다. 새 상태에서 다시 본다.</summary>
    public void Reset() => (Misfit, HasPassed, IsWeak, Ignores, IsBroken, isCleared) = (null, false, false, false, false, false);

    /// <summary>상태를 처음으로 되돌리지 못한 채 돌았다.</summary>
    public void Break()
    {
        Misfit ??= ResultFormat.NotRenewed;
        fault ??= StubRun.SightOf(Id)!.Fault;
    }

    /// <summary>
    /// 이것을 결과로 적는다. 스스로 하려다 막힌 일이 먼저고, 그다음이 이것을 끝낸 예외를 낳은 막힌 일이다. 그 밖의 막힌 준비는 원래 코드에서도 통과하지 못했을 때만, 거기서 본 것을 적는다. 통과했으면 그 탓이 아니고,
    /// 다른 클래스의 픽스처일 수도 있다.
    /// </summary>
    public void Write()
    {
        var seen = Seen.With(blocks: false, shared);
        if (Ignores)
        {
            run.Write(run.Success with { Runs = places, Seen = seen });
            return;
        }

        if (!Holds && Stopped is { } stopped) seen.Block(stopped.What, stopped.Place);
        if (!Holds && !isCleared)
        {
            Lack(Seen.Withheld);
            seen = seen.With(blocks: true, Around);
            Lack(seen.Withheld);
        }

        var ended = !Holds && IsWaker ? result with { Exception = typeof(TypeInitializationException).FullName } : result;
        var why = IsCut && Misfit is not null ? Misfit : IsEndless ? ResultFormat.Endless : ended != result ? null : IsBroken ? ResultFormat.NotRenewed : IsRefuted ? Misfit : null;
        run.Write(ended with { Assertion = Holds, Compared = Holds, Misfit = why, Runs = places, Seen = seen });

        void Lack(string? path)
        {
            if (path is null) return;
            var (what, place) = OutsideGuard.Withheld(path);
            seen.Block(what, place);
        }
    }
}

/// <summary>틀린 코드에서 실패하지 않고 끝난 실행 하나. <paramref name="Counts"/>가 거짓이면 까닭으로 쓰지 않는다: 앱의 정적 생성자 하나가 예외로 끝난 뒤였다.</summary>
internal sealed record HeldPass(PropertyRun Run, PropertyResult Result, bool Counts)
{
    readonly Traces seen = StubRun.SightOf(Run.PropertyId)!.Traces, shared = StubRun.Unowned.Traces;

    /// <summary>이 property의 사례가 깨운 정적 생성자가 예외로 끝났다. 진짜 프로그램이면 이것도 거기서 실패했을 것이다(<see cref="HeldFailure.IsWaker"/>).</summary>
    public bool IsWaker { get; } = StubRun.SightOf(Run.PropertyId)!.Fault is not null;

    /// <summary>검사한 사례가 있는가. 틀린 답이 모든 사례를 버리게 했으면, 그 답을 보지 않는 약한 것이 아니다. 다른 틀린 코드에서는 거부할 수 있다.</summary>
    public bool HasPassed => Result.Outcome == PropertyResult.Passed;

    /// <summary>이것을 결과로 적는다. <paramref name="called"/>가 거짓이면 바뀐 메서드를 하나도 지나지 않았다.</summary>
    public void Write(bool called) => Run.Write(Result with { NotCalled = HasPassed && !called, Seen = seen.With(blocks: true, shared) });

    /// <summary>쓸 수 있는 결과가 하나도 없다. 그 까닭을 적는다.</summary>
    public void Lose()
    {
        var lost = Result with { Outcome = PropertyResult.Failed, Seen = seen.With(blocks: true, shared) };
        Run.Write(IsWaker ? lost with { Exception = typeof(TypeInitializationException).FullName } : lost with { Misfit = ResultFormat.NotRenewed });
    }
}
