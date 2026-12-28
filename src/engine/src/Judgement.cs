namespace Proofmark;

/// <summary>
/// 앱이 끝난 뒤, 이 호스트에서 돈 property마다 틀린 코드를 거부하는지 가린다(#268, #277, 약속 3). 틀린 코드를 차례로 시험해 단언으로 실패하는 것을 찾고, 마지막에 원래 코드로 되돌려 견준다.
/// <para>
/// 틀린 코드는 모두 앞에, 원래 코드는 모두 뒤에 돈다. 섞으면 원래 코드가 낸 맞는 답이 되돌리지 못한 상태(정적 필드, 파일)에 남고, 약한 property가 뒤의 틀린 답을 그것과 견주다 실패해 증명된다. 이 차례에서는 남은 것이
/// 증명을 잃게 할 수는 있어도 틀리게 증명하지 않는다.
/// </para>
/// 틀린 코드는 모두 제품의 몇 메서드를 비운 실제 프로그램이므로, 어느 것이든 단언으로 거부하면 증거다. 시험하는 차례는 이렇다.
/// <list type="number">
/// <item>property의 본문이 곧장 부르는 메서드를 모두 비운 것(<see cref="WrongCode.First"/>). 앱이 평소처럼 돈 첫 실행이 이것이다. 대부분은 여기서 끝난다.</item>
/// <item>단언에 닿지 못한 것에는, 거기서 끝나지 않는 반복이 부르던 메서드나 준비에 쓰는 메서드를 되살린 것.</item>
/// <item>통과한 것에는, 사례 안에서만 돈 메서드(웹 프레임워크나 패키지가 불러 주는 처리기)까지 비운 것.</item>
/// <item>그래도 단언에 닿지 못했으면, 메서드 하나씩만 비운 것.</item>
/// <item>그래도 통과하면, 모든 메서드를 비운 것과, 패키지가 부른 메서드를 비운 것. 픽스처가 받아 둔 답과 모델 설정을 시험한다.</item>
/// </list>
/// </summary>
internal sealed class Judgement
{
    /// <summary>메서드를 하나씩 비워 보는 것처럼, 본 것에 따라 되풀이하는 차례의 한도. 가설이다.</summary>
    const int MostRounds = 8;

    /// <summary>한 property를 끝나지 않아 끊는 횟수의 한도. 가설이다: 한 번 끊는 데 <see cref="Endless.First"/>가 든다.</summary>
    const int MostCuts = 3;

    readonly Replays replays = new();
    readonly List<string> ids;
    readonly Dictionary<string, HashSet<WrongCode>> tried = [with(StringComparer.Ordinal)];
    readonly Dictionary<string, int> cuts = [with(StringComparer.Ordinal)];

    /// <summary>property마다 지금까지 얻은 가장 나은 실패.</summary>
    readonly Dictionary<string, HeldFailure> failed = [with(StringComparer.Ordinal)];

    /// <summary>property마다 마지막 통과와 그 틀린 코드. Called는 그때까지 바뀐 메서드를 지나간 통과가 있었는가다. 그러면 약한 것이다.</summary>
    readonly Dictionary<string, (HeldPass Pass, WrongCode Under, bool Called)> passed = [with(StringComparer.Ordinal)];

    readonly List<PropertyRun> others = [];
    readonly List<HeldFailure> failures;
    readonly List<HeldPass> passes;
    volatile WrongCode code = WrongCode.First;
    volatile HashSet<string>? fresh;
    bool isRenewed;

    public Judgement()
    {
        (failures, passes) = Judge.Take();
        ids = [.. StubPlan.Current!.Properties.Select(static p => p.Id).OfType<string>().Where(static id => !StubRun.IsLeftOut(id)).Concat(failures.Select(static f => f.Id)).Concat(passes.Select(static p => p.Run.PropertyId))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        foreach (var id in ids) tried[id] = [];
    }

    /// <summary>지금 도는 틀린 코드.</summary>
    public WrongCode Code => code;

    /// <summary>이 property를 처음부터 끝까지 돌릴 차례인가.</summary>
    public bool IsFresh(string id) => fresh?.Contains(id) == true;

    /// <summary>검사가 이 property에 닿았다. 되풀이할 것이면 그 자리다.</summary>
    public Visit? Arrive(string id) => replays.Arrive(id);

    public void Run()
    {
        var output = Console.Out;
        Console.SetOut(TextWriter.Null);
        try
        {
            Try();
            BodySwitch.Settle();
            var last = Compare();
            Write(last);
        }
        finally
        {
            Console.SetOut(output);
        }
    }

    /// <summary>틀린 코드를 차례로 시험한다.</summary>
    void Try()
    {
        // 도중에 더 위의 폴더를 보내게 되었으면 첫 실행의 앞뒤가 맞지 않는다. 처음부터 다시 한다.
        if (StubShadow.TakeShift())
        {
            Drop(failures, passes);
            Try(ids, static _ => WrongCode.First);
        }
        else
        {
            foreach (var id in ids.Where(HasRun)) tried[id].Add(WrongCode.First);
            Take(failures, passes);
        }

        // 준비가 틀린 답을 받지 않았는데 돌지 않은 것은 프레임워크가 돌리지 않는 것이다(건너뛰기 특성, 사용자의 필터). 그것 때문에 앱을 더 돌리지 않는다.
        if (!BodySwitch.IsSetupBlanked && !Statics.IsBroken) ids.RemoveAll(id => !HasRun(id) && !replays.Depends(id));

        // 비우며 꺼내는 반복은 그 메서드가 살아나야 끝나고, 그래야 단언에 닿는다.
        for (var round = 0; round < MostCuts; round++)
        {
            var hot = Hot();
            if (hot.Count == 0 || Try(cuts.Keys, _ => WrongCode.First.Without(hot.Contains)) == 0) break;
        }

        // 물건을 만드는 메서드(서비스 모음, DB 문맥)나 준비가 부른 메서드가 비면 본문이 단언에 닿기 전에 예외로 끝난다. 준비가 부르는 메서드는 준비가 끝까지 돌아야 다 보이므로, 정적 생성자가 도중에
        // 끝났으면 본 것을 더해 다시 한다.
        for (var round = 0; round < MostRounds; round++)
        {
            var hot = Hot();
            var made = WrongCode.First.Without(at => WrongCode.IsObject(at) || BodySwitch.InSetup(at) || hot.Contains(at));
            if (Try(ids.Where(id => !IsWeak(id)), _ => made) == 0 || !Statics.IsBroken) break;
        }

        ids.RemoveAll(static id => !HasRun(id));

        // 물건을 돌려주는 것까지 비우면 단언에 닿지 못할 수 있으므로, 값만 비운 것도 시험한다.
        var inCases = BodySwitch.InCases.Except(Hot()).ToList();
        var values = inCases.Where(static at => !WrongCode.IsObject(at)).ToList();
        foreach (var more in (List<(string, int)>[])[inCases, values])
            if (more.Count > 0) Try(passed.Keys, id => passed[id].Under.With(more));

        Singly();
        if (BodySwitch.OthersEntered) Try(passed.Keys, static _ => WrongCode.All);
        var byPackages = BodySwitch.ByPackages;
        if (byPackages.Count > 0) Try(passed.Keys, id => passed[id].Under.With(byPackages));
    }

    /// <summary>
    /// 단언에 닿지 못했거나 바뀐 메서드를 지나가지 않고 통과한 것에, 그것이 부르는 메서드를 하나씩만 비워 본다. 여럿이 함께 부르는 것부터 한다. 끝나지 않는 것만 남았으면 적게 불린 메서드부터 한다: 반복의 조건을 답하는
    /// 메서드는 많이 불리고, 그것이 비면 또 끝나지 않는다.
    /// </summary>
    void Singly()
    {
        var weak = ids.Where(IsWeak).ToHashSet(StringComparer.Ordinal);
        HashSet<(string Assembly, int Row)> done = [];
        for (var round = 0; round < MostRounds; round++)
        {
            List<string> left = [.. ids.Where(id => !IsOver(id) && !weak.Contains(id))];
            var methods = left.SelectMany(static id => WrongCode.CalledBy(id).Union(BodySwitch.CoveredBy(id)).Select(at => (At: at, Id: id))).Where(one => !done.Contains(one.At)).GroupBy(static one => one.At, static one => one.Id);
            var ordered = left.TrueForAll(cuts.ContainsKey) ? methods.OrderBy(static g => BodySwitch.CallsOf(g.Key)).ThenByDescending(static g => g.Count()) : methods.OrderByDescending(static g => g.Count());
            if (ordered.ThenBy(static g => g.Key.Assembly, StringComparer.Ordinal).ThenBy(static g => g.Key.Row).FirstOrDefault() is not { } next) return;
            done.Add(next.Key);
            Try(next, _ => WrongCode.Only(next.Key));
        }
    }

    /// <summary>검사가 한 번이라도 닿았는가.</summary>
    static bool HasRun(string id) => StubRun.SightOf(id) is not null;

    /// <summary>이 property를 더 시험할 까닭이 없는가: 거부로 셀 수 있는 실패를 얻었거나, 여러 번 끝나지 않았다.</summary>
    bool IsOver(string id) => (failed.TryGetValue(id, out var held) && held.Counts) || cuts.GetValueOrDefault(id) >= MostCuts;

    /// <summary>바뀐 메서드를 지나가고도 통과했는가.</summary>
    bool IsWeak(string id) => (passed.TryGetValue(id, out var pass) && pass.Called) || (failed.TryGetValue(id, out var held) && held.IsWeak);

    /// <summary>끝나지 않는 반복이 부르던 메서드.</summary>
    HashSet<(string Assembly, int Row)> Hot() => [.. cuts.Keys.SelectMany(static id => StubRun.SightOf(id)?.Hot ?? [])];

    /// <summary>더 시험할 것들을, 저마다 정한 틀린 코드에서 처음부터 돌린다. 이미 돌린 틀린 코드는 다시 돌리지 않는다. 돌린 property의 수를 돌려준다.</summary>
    int Try(IEnumerable<string> which, Func<string, WrongCode> choose)
    {
        var count = 0;
        foreach (var group in which.Where(id => !IsOver(id)).Select(id => (Id: id, Code: choose(id))).ToList().Where(at => tried[at.Id].Add(at.Code)).GroupBy(static at => at.Code, static at => at.Id).ToList())
        {
            HashSet<string> some = [with(StringComparer.Ordinal), .. group];
            count += some.Count;
            for (var shifts = 0; shifts <= StubShadow.MostShifts; shifts++)
            {
                RunFresh(group.Key, some);
                var (failures, passes) = Judge.Take();
                if (!StubShadow.TakeShift())
                {
                    Take(failures, passes);
                    break;
                }

                Drop(failures, passes);
            }
        }

        return count;
    }

    void RunFresh(WrongCode wrong, HashSet<string> some)
    {
        isRenewed = true;
        BodySwitch.Use(wrong, ResultFormat.WayBlank);
        replays.Renew();
        StubRun.ForgetUnowned();
        foreach (var id in some) StubRun.SightOf(id)?.Forget();
        (code, fresh) = (wrong, some);
        replays.Run(some);
        fresh = null;
    }

    /// <summary>방금 돈 틀린 코드에서 나온 것을 거둔다. 실패한 것은 그 틀린 코드에서 되풀이해 늘 실패하는지 본다.</summary>
    void Take(List<HeldFailure> failures, List<HeldPass> passes)
    {
        // 픽스처가 있는 것은 처음 실패한 자리에서 이미 했다(Judge.RepeatsHere).
        List<HeldFailure> open = [.. failures.Where(static one => one.Holds)];
        replays.Repeat(open.FindAll(static one => !Replays.IsTimed(one) && one.Reach.HasFlag(PropertyReach.Direct)), off: false, timed: false, Repeats.On);
        replays.Repeat(open.FindAll(Replays.IsTimed), off: false, timed: true, Repeats.On);
        foreach (var held in failures)
        {
            held.IsWeak = held.HasPassed;
            if (held.IsEndless) cuts[held.Id] = cuts.GetValueOrDefault(held.Id) + 1;
            var before = failed.GetValueOrDefault(held.Id);
            if (before is null || RankOf(held) > RankOf(before)) failed[held.Id] = held;
            else before = held;
            if (before is not null) others.Add(before.Run);
        }

        foreach (var pass in passes)
        {
            var id = pass.Run.PropertyId;
            // 정적 생성자 하나가 예외로 끝난 상태에서 통과한 것은 아무 까닭도 되지 않는다.
            if (!pass.Counts)
            {
                others.Add(pass.Run);
                continue;
            }

            var known = passed.TryGetValue(id, out var before);
            if (known) others.Add(before.Pass.Run);
            // 모두 비운 것에 메서드를 더해도 그대로이므로, 그 앞의 틀린 코드를 기억한다.
            passed[id] = (pass, known && code == WrongCode.All ? before.Under : code, before.Called || StubRun.SightOf(id)!.IsBlanked);
        }

        static int RankOf(HeldFailure held) => held.Counts ? 2 : held.Holds ? 1 : 0;
    }

    /// <summary>앞뒤가 맞지 않는 실행에서 나온 것을 버린다.</summary>
    void Drop(List<HeldFailure> failures, List<HeldPass> passes) => others.AddRange([.. failures.Select(static one => one.Run), .. passes.Select(static one => one.Run)]);

    /// <summary>
    /// 원래 코드로 되돌려 견준다. 거기서 본 것(픽스처와 정적 초기화의 것)을 돌려준다.
    /// </summary>
    Traces Compare()
    {
        StubRun.ForgetUnowned();
        foreach (var held in failed.Values) StubRun.SightOf(held.Id)!.Traces = held.Seen;
        // 앞의 되풀이에서 보낸 것의 자리가 바뀌었어도 새 상태에서 견준다.
        isRenewed |= StubShadow.TakeShift();
        List<HeldFailure> open = [.. failed.Values.Where(static one => one.Holds)];
        for (var shifts = 0; !TurnBack(open); shifts++)
        {
            isRenewed = true;
            foreach (var one in open) one.Reset();
            if (shifts < StubShadow.MostShifts) continue;
            foreach (var one in open) one.Break();
            break;
        }

        foreach (var group in ByCode([.. failed.Values.Where(static one => one is { IsRefuted: true, IsBroken: false, IsWeak: false, IsEndless: false, Misfit: not null })])) replays.RepeatInNewStates(group);
        return StubRun.Unowned.Traces;
    }

    /// <summary>
    /// 틀린 코드에서 원래 코드로 한 번 되돌린다. 한 상태(정적 필드, 파일) 안에서 해야 한다. 틀린 코드를 바꾸느라 그 사이에 상태가 새것이 되었으면 새 상태에서 틀린 코드부터 다시 본다: 그러지 않으면 상태가 새것이라
    /// 통과한 것이 원래 코드라서 통과한 것으로 보인다. 도중에 보낸 것의 자리가 바뀌었으면 거짓이고, 여기서 본 것은 쓰지 않는다.
    /// </summary>
    bool TurnBack(List<HeldFailure> held)
    {
        if (isRenewed)
        {
            BodySwitch.Use(null, ResultFormat.WayOriginal);
            replays.Renew();
            Again(static _ => true);
        }

        replays.Repeat(Open(static one => !Replays.IsTimed(one)), off: true, timed: false, Repeats.Off);
        foreach (var group in ByCode(Open(Replays.IsTimed))) replays.Repeat(group, off: true, timed: true, Repeats.Off);
        // 늦게 돌아서 통과한 것이면 지금은 틀린 코드에서도 통과한다: 데워지기를 기다리다 실패했거나, 함께 도느라 느려서 실패했다. 메모리만 쓰는 것은 저절로 바뀌지 않는다.
        Again(static one => Replays.IsTimed(one) || !Replays.IsClosed(one));
        return !StubShadow.TakeShift();

        void Again(Func<HeldFailure, bool> which)
        {
            foreach (var group in ByCode(Open(which)))
            {
                replays.Repeat(group.FindAll(Replays.IsTimed), off: false, timed: true, Repeats.Again);
                replays.Repeat(group.FindAll(static one => !Replays.IsTimed(one)), off: false, timed: false, Repeats.Again);
            }
        }

        List<HeldFailure> Open(Func<HeldFailure, bool> which) => held.FindAll(one => one.Holds && which(one));
    }

    static List<List<HeldFailure>> ByCode(List<HeldFailure> held) => [.. held.GroupBy(static one => one.Under).Select(static g => g.ToList())];

    /// <summary>
    /// property마다 하나만 적는다. 거부가 아니면 틀린 코드에서 통과했다는 것이 가장 쓸모 있는 까닭이다. 바뀐 메서드를 하나도 지나지 않은 통과는, 실패한 것이 없을 때만 까닭이다.
    /// </summary>
    void Write(Traces last)
    {
        foreach (var id in failed.Keys.Union(passed.Keys, StringComparer.Ordinal).ToList())
        {
            var held = failed.GetValueOrDefault(id);
            var known = passed.TryGetValue(id, out var pass);
            if (held is null || (!held.Holds && known && pass.Called))
            {
                // 가장 나쁜 결과가 남으므로, 고르지 않은 것은 통과로 끝내 둔다. 통과끼리는 마지막 것이 남는다.
                held?.Run.Forget();
                foreach (var other in others.Where(run => run.PropertyId == id)) other.Forget();
                pass.Pass.Write(pass.Called);
            }
            else
            {
                if (known) pass.Pass.Run.Forget();
                foreach (var other in others.Where(run => run.PropertyId == id)) other.Forget();
                held.Write(last);
            }
        }
    }
}
