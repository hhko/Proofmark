namespace Proofmark;

/// <summary>
/// 앱이 끝난 뒤, 이 호스트에서 돈 property마다 틀린 코드를 거부하는지 가린다(#268, #277, #303, 약속 3). 틀린 코드를 차례로 시험해 단언으로 실패하는 것을 찾고(<see cref="Try"/>), 그 실패가 틀린 답
/// 때문인지 원래 코드와 견준다(<see cref="Compare"/>). 둘은 서로 다른 약한 property를 거른다.
/// <list type="bullet">
/// <item>찾을 때는 온 프로그램이 틀리고, 원래 코드는 한 번도 돌지 않는다. 앞에서 받아 둔 답과 지금의 답이 같은지만 보는 property는 둘 다 틀리므로 통과한다.</item>
/// <item>견줄 때는 준비와 이웃이 모두 원래 코드에서 돌고, 이 property의 사례가 부르는 것만 잠깐 틀렸다가 돌아온다. 준비가 틀려서 난 실패, 이웃이 남긴 것 때문에 난 실패, 몇 번째 호출부터 늘 나는 실패는 틀린
/// 때에만 나지 않는다.</item>
/// </list>
/// 틀린 코드는 모두 제품의 몇 메서드를 비운 실제 프로그램이므로, 어느 것이든 단언으로 거부하면 증거다. 시험하는 차례는 이렇다.
/// <list type="number">
/// <item>property의 본문이 곧장 부르는 메서드를 모두 비운 것(<see cref="WrongCode.First"/>). 앱이 평소처럼 돈 첫 실행이 이것이다. 대부분은 여기서 끝난다.</item>
/// <item>단언에 닿지 못한 것에는, 거기서 끝나지 않는 반복이 부르던 메서드나 준비에 쓰는 메서드를 되살린 것.</item>
/// <item>통과한 것에는, 사례 안에서만 돈 메서드(웹 프레임워크나 패키지가 불러 주는 처리기)까지 비운 것.</item>
/// <item>그래도 단언에 닿지 못했으면, 메서드 하나씩만 비운 것.</item>
/// <item>그래도 통과하면, 모든 메서드를 비운 것과, 패키지가 부른 메서드를 비운 것. 픽스처가 받아 둔 답과 모델 설정을 시험한다.</item>
/// <item>끝으로, 사례가 부른 놓는 메서드(파일을 닫기, 서버를 멈추기)까지 비운 것. 앞에서는 모두 온전했다(<see cref="WrongCode.IsEnd"/>).</item>
/// </list>
/// 첫 실행에서 거부한 것은 앱이 떠난 그 상태에서 곧바로 견준다. 둘째부터는 앱의 상태를 되돌리는데, 되돌린 데서는 원래 코드로도 끝나지 않는 것이 있다: 정적 필드로 서로를 기다리는 두 테스트는, 견줄 때 하나씩 돌므로 앞의
/// 신호가 남아 있어야 끝난다. 이웃 하나가 뒤의 틀린 코드까지 갔다고 그런 것들이 증명을 잃어서는 안 된다.
/// </summary>
internal sealed class Judgement
{
    /// <summary>메서드를 하나씩 비워 보는 것처럼, 본 것에 따라 되풀이하는 차례의 한도. 가설이다.</summary>
    const int MostRounds = 8;

    /// <summary>한 property를 끝나지 않아 끊는 횟수의 한도. 가설이다: 한 번 끊는 데 <see cref="Endless.LimitOf"/>만큼 든다. 본래 느린지 가리기 전에 끊은 것은 세지 않는다(<see cref="Measure"/>).</summary>
    const int MostCuts = 3;

    readonly Replays replays = new();
    readonly List<string> ids;
    readonly Dictionary<string, HashSet<WrongCode>> tried = [with(StringComparer.Ordinal)];
    readonly Dictionary<string, int> cuts = [with(StringComparer.Ordinal)];

    /// <summary>property마다 지금까지 얻은 가장 나은 실패.</summary>
    readonly Dictionary<string, HeldFailure> failed = [with(StringComparer.Ordinal)];

    /// <summary>
    /// property마다 마지막 통과와 그 틀린 코드. Called는 그때까지 바뀐 메서드를 지나간 통과가 있었는가다. 그러면 약한 것이다. Tells는 그 가운데 본문이 부르는 것이 다 틀린 데서 통과한 것이 있었는가다(<see cref="IsWhole"/>).
    /// </summary>
    readonly Dictionary<string, (HeldPass Pass, WrongCode Under, bool Called, bool Tells)> passed = [with(StringComparer.Ordinal)];

    /// <summary>
    /// 앱의 정적 생성자 하나가 예외로 끝난 상태에서 통과한 것과, 거기서 바뀐 메서드를 지나갔는가. 실패도 없고 다른 상태에서 바뀐 메서드를 지나간 통과도 없을 때만 까닭으로 쓴다.
    /// </summary>
    readonly Dictionary<string, (HeldPass Pass, bool Called)> lost = [with(StringComparer.Ordinal)];

    /// <summary>원래 코드와 견준 것. 갈린 까닭이 무엇이든 다른 틀린 코드를 더 시험하지 않는다.</summary>
    readonly HashSet<string> compared = [with(StringComparer.Ordinal)];

    /// <summary>앱이 떠난 상태에서 견주다가 어긋난 것 가운데, 새 상태에서는 다를 수 있는 것.</summary>
    readonly List<HeldFailure> again = [];

    /// <summary>한도에 닿아 끊었고, 본래 얼마나 걸리는지 아직 재지 않은 것.</summary>
    readonly List<HeldFailure> slow = [];

    /// <summary>결과를 적은 것.</summary>
    readonly HashSet<string> written = [with(StringComparer.Ordinal)];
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
            CompareRest();
            Ask();
            // 거기서 갈리지 않은 것은 새 상태마다 혼자 돌려 본다.
            var left = failed.Values.Where(one => one is { IsRefuted: true, IsEndless: false, IsWeak: false } && (one.IsBroken ? !one.IsWaker && replays.IsSeparate(one) : one.Misfit is not null)).ToList();
            foreach (var id in failed.Keys.Union(passed.Keys, StringComparer.Ordinal).Union(lost.Keys, StringComparer.Ordinal).Except(left.Select(static one => one.Id)).ToList()) Write(id);
            // 하나에 앱을 여러 번 돌 수 있다. 도중에 호스트가 끝나도 앞에서 가린 것은 이미 적혀 있다.
            foreach (var one in left)
            {
                replays.RepeatAlone(one);
                Write(one.Id);
            }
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

        // 막힌 일이나 앞 실행의 흔적을 본 것은 다른 틀린 코드에서 깨끗한 거부를 얻을 수 있으므로 남겨 둔다.
        List<HeldFailure> first = [.. failed.Values.Where(static one => one.Counts)];
        Compare(first);
        // 틀린 코드로 돈 첫 실행이 정적 필드나 파일에 남긴 것 때문일 수 있다. 하나씩 새 상태에서 돌리기 전에, 새 상태에서 나머지와 함께 다시 본다.
        again.AddRange(first.Where(one => one.Misfit == ResultFormat.NotRunAgain || (one.Misfit == ResultFormat.FailsOnOriginal && !isRenewed)));

        Measure();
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
        // 사례 안에서만 불린 것이므로, 그 가운데 하나도 지나가지 않은 property는 다시 돌려도 같다.
        foreach (var more in (List<(string, int)>[])[inCases, values])
            if (more.Count > 0) Try(passed.Keys.Where(id => BodySwitch.CoveredBy(id).Exists(more.Contains)), id => passed[id].Under.With(more));

        Singly();
        if (BodySwitch.OthersEntered) Try(passed.Keys, static _ => WrongCode.All);
        var byPackages = BodySwitch.ByPackages;
        if (byPackages.Count > 0) Try(passed.Keys, id => passed[id].Under.With(byPackages));
        // 놓지 않은 파일이 뒤의 것에 걸릴 수 있으므로 끝에 한다.
        var ends = passed.Keys.Where(id => !IsOver(id)).SelectMany(BodySwitch.CoveredBy).Where(WrongCode.IsEnd).ToHashSet();
        if (ends.Count > 0) Try(passed.Keys.Where(id => BodySwitch.CoveredBy(id).Exists(ends.Contains)), id => passed[id].Under.With(ends));
    }

    /// <summary>
    /// 한도에 닿아 끊은 것이 정말 끝나지 않는지, 본래 느린지를 원래 코드에서 가린다. 한도는 그 property가 구현에서 걸리는 시간에 견주어야 하는데, 사용자의 테스트와 함께 도는 첫 실행은 그 시간을 모른다.
    /// <list type="bullet">
    /// <item>원래 코드에서 끝나면 그 시간에 견준 한도로 같은 틀린 코드를 한 번 더 시험한다. 처음 한 번만 하는 일(서버에 처음 잇기, 이름을 처음 찾기)은 여기서 끝까지 했으므로 두 번째에는 걸리지 않는다.</item>
    /// <item>원래 코드에서도 끝나지 않거나 통과하지 못하면 틀린 답이 아니라 그것이 까닭이다.</item>
    /// <item>끝나지 않은 것이 아니라 통과하면서 너무 오래 걸린 것이면(<see cref="HeldFailure.Passes"/>), 원래 코드에서도 그만큼 걸릴 때만 처음부터 끝까지 본다.</item>
    /// </list>
    /// 끝나지 않은 것은 property마다 한 번만 잰다.
    /// </summary>
    void Measure()
    {
        List<HeldFailure> cut = [.. slow.Where(one => !IsOver(one.Id))];
        slow.Clear();
        if (cut.Count == 0) return;
        RunOriginal(cut);
        Dictionary<string, WrongCode> more = [with(StringComparer.Ordinal)];
        foreach (var one in cut)
        {
            var sight = StubRun.SightOf(one.Id)!;
            sight.Pace = one.Pace;
            var isKnown = one.Misfit is null;
            if (!isKnown) one.Answer(null);
            if (one.Passes > 0 && one.Misfit is null && !(isKnown && Endless.Scaled(one.Pace) >= one.Run.Took))
            {
                // 오지 않을 것을 사례마다 기다리고도 통과한 것이다. 다른 틀린 코드에서도 그만큼씩 기다릴 것이므로 여기서 끝낸다.
                Forgive(one);
                Keep(new(one.Run, one.Run.Success with { Cases = one.Passes }, Counts: true), one.Under, called: true);
                compared.Add(one.Id);
                continue;
            }

            if (!isKnown) continue;
            sight.IsSlow = one.Passes > 0;
            Endless.Learn(one.Pace);
            if (sight.IsSurelyEndless) continue;
            if (Forgive(one)) others.Add(one.Run);
            tried[one.Id].Remove(one.Under);
            // 제 한도까지 이미 기다려 보았으면 다시 그만큼 기다리지 않는다.
            sight.IsPatient = sight.HasLimit && one.Run.Took < Endless.Own;
            more[one.Id] = one.Under;
        }

        Try(more.Keys, id => more[id]);

        // 끝나지 않는다는 증거가 아니었다. 그 property의 실패로 남아 있었으면 참이다.
        bool Forgive(HeldFailure one)
        {
            if (--cuts[one.Id] == 0) cuts.Remove(one.Id);
            return failed.GetValueOrDefault(one.Id) == one && failed.Remove(one.Id);
        }
    }

    /// <summary>실패한 사례를 새 상태의 원래 코드에서 한 번씩 돌린다. 거기서 본 것은 그 실패가 본 것에 더한다.</summary>
    void RunOriginal(List<HeldFailure> some)
    {
        isRenewed = true;
        foreach (var one in some) StubRun.SightOf(one.Id)!.Traces = one.Seen;
        for (var shifts = 0; ; shifts++)
        {
            BodySwitch.Pair();
            replays.Renew();
            StubRun.ForgetUnowned();
            replays.Repeat(some, static _ => [new(StepCode.Original, 1)]);
            foreach (var one in some) one.Around = StubRun.Unowned.Traces;
            if (!StubShadow.TakeShift() || shifts >= StubShadow.MostShifts) return;
            foreach (var one in some) one.Reset();
        }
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
            var methods = left.SelectMany(id => Reachable(id).Select(at => (At: at, Id: id))).Where(one => !done.Contains(one.At)).GroupBy(static one => one.At, static one => one.Id);
            var by = methods.OrderBy(static g => WrongCode.IsEnd(g.Key));
            var ordered = left.TrueForAll(cuts.ContainsKey) ? by.ThenBy(static g => BodySwitch.CallsOf(g.Key)).ThenByDescending(static g => g.Count()) : by.ThenByDescending(static g => g.Count());
            if (ordered.ThenBy(static g => g.Key.Assembly, StringComparer.Ordinal).ThenBy(static g => g.Key.Row).FirstOrDefault() is not { } next) return;
            done.Add(next.Key);
            Try(next, _ => WrongCode.Only(next.Key));
        }
    }

    /// <summary>
    /// 이 property가 닿을 수 있는 메서드. 사례를 검사하고 통과한 것은 지나간 메서드뿐이다: 바뀐 메서드를 지나가지 않았으므로 원래 프로그램에서도 똑같이 돈다. 나머지는 앞에서 끊겼으므로 본문이 부르는 것을 더한다.
    /// </summary>
    IEnumerable<(string Assembly, int Row)> Reachable(string id) => passed.TryGetValue(id, out var pass) && pass.Pass.HasPassed ? BodySwitch.CoveredBy(id) : WrongCode.CalledBy(id).Union(BodySwitch.CoveredBy(id));

    /// <summary>검사가 한 번이라도 닿았는가.</summary>
    static bool HasRun(string id) => StubRun.SightOf(id) is not null;

    /// <summary>이 property를 더 시험할 까닭이 없는가: 거부로 셀 수 있는 실패를 얻었거나, 이미 견주었거나, 여러 번 끝나지 않았다.</summary>
    bool IsOver(string id) => (failed.TryGetValue(id, out var held) && held.Counts) || compared.Contains(id) || cuts.GetValueOrDefault(id) >= MostCuts;

    /// <summary>바뀐 메서드를 지나가고도 통과했는가.</summary>
    bool IsWeak(string id) => (passed.TryGetValue(id, out var pass) && pass.Called) || (failed.TryGetValue(id, out var held) && held.IsWeak);

    /// <summary>
    /// 이 틀린 코드에서 이 property의 본문이 곧장 부르는 것이 다 틀렸는가. 물건을 만드는 것, 준비가 부르는 것, 끝나지 않는 반복이 부르던 것은 온전해도 된다: 그것까지 틀리면 단언에 닿지 못한다. 하나만 비운 데서
    /// 통과한 것은 그 메서드의 답을 보지 않는다는 뜻일 뿐이다.
    /// </summary>
    bool IsWhole(string id, WrongCode code)
    {
        var hot = Hot();
        return WrongCode.CalledBy(id).All(at => code.Has(at.Assembly, at.Row) || WrongCode.IsObject(at) || WrongCode.IsEnd(at) || BodySwitch.InSetup(at) || hot.Contains(at));
    }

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

        Measure();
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
        // 나머지는 처음 실패한 자리에서 이미 했다(Judge.Add).
        List<HeldFailure> open = [.. failures.Where(static one => one.Holds)];
        replays.Repeat(open.FindAll(static one => one.IsFree), static one => [Repeats.On(one)]);
        if (open.FindAll(static one => one.IsTimed) is { Count: > 0 } timed)
        {
            // 비어 있는 메서드는 빨리 끝난다. 답이 아니라 그것 때문에 실패했으면, 원래만큼 일하고 답만 틀린 코드에서는 통과한다.
            BodySwitch.Use(code, ResultFormat.WaySwapped);
            replays.Repeat(timed, static one => [Repeats.On(one)]);
            if (timed.FindAll(static one => one.HasPassed) is { Count: > 0 } weak) Explain(weak);
        }

        foreach (var held in failures)
        {
            held.IsWeak = held.HasPassed;
            if (held.IsEndless)
            {
                cuts[held.Id] = cuts.GetValueOrDefault(held.Id) + 1;
                var sight = StubRun.SightOf(held.Id)!;
                sight.IsPatient = false;
                if (held is { IsCut: true, IsFull: false } && (sight.Pace is null || held.Passes > 0)) slow.Add(held);
            }

            var before = failed.GetValueOrDefault(held.Id);
            if (before is null || RankOf(held) > RankOf(before)) failed[held.Id] = held;
            else before = held;
            if (before is not null) others.Add(before.Run);
        }

        foreach (var pass in passes)
        {
            var id = pass.Run.PropertyId;
            var called = pass.HasPassed && StubRun.SightOf(id)!.IsBlanked;
            // 정적 생성자 하나가 예외로 끝난 상태에서 통과한 것은 약하다는 증거가 아니다.
            if (!pass.Counts)
            {
                // 스스로 깨운 것이면 무엇 때문인지 안다.
                var isBetter = !lost.TryGetValue(id, out var old) || (called, pass.IsWaker).CompareTo((old.Called, old.Pass.IsWaker)) > 0;
                if ((isBetter ? old.Pass : pass) is { } other) others.Add(other.Run);
                if (isBetter) lost[id] = (pass, called);
                continue;
            }

            Keep(pass, code, called);
        }

        static int RankOf(HeldFailure held) => held.Counts ? 3 : held.Holds ? 2 : held.IsBroken ? 0 : 1;
    }

    /// <summary><paramref name="under"/>에서 통과했다. <paramref name="called"/>면 바뀐 메서드를 지나가고도 통과한 것이다.</summary>
    void Keep(HeldPass pass, WrongCode under, bool called)
    {
        var id = pass.Run.PropertyId;
        var known = passed.TryGetValue(id, out var before);
        if (known) others.Add(before.Pass.Run);
        // 모두 비운 것에 메서드를 더해도 그대로이므로, 그 앞의 틀린 코드를 기억한다.
        passed[id] = (pass, known && under == WrongCode.All ? before.Under : under, before.Called || called, before.Tells || (called && IsWhole(id, under)));
    }

    /// <summary>
    /// 답만 틀리고 걸리는 시간은 원래와 같은 코드에서 통과한 것의 까닭을 가린다. 빨리 끝나는 처음의 틀린 코드에서 다시 늘 실패하면 시간만 보는 것이고, 아니면 부를 때마다 결과가 다른 것이다. 어느 쪽이든 거부가 아니다.
    /// </summary>
    void Explain(List<HeldFailure> weak)
    {
        BodySwitch.Use(code, ResultFormat.WayBlank);
        foreach (var one in weak) one.Reset();
        // 한 번만 보면 번갈아 실패하는 것이 시간만 보는 것으로 보인다.
        replays.Repeat(weak, static one => [Repeats.On(one) is { Count: > 1 } on ? on : new(StepCode.Wrong, 2)]);
        foreach (var one in weak) one.Pass(one.Misfit is null ? ResultFormat.OnlyTime : ResultFormat.NotRepeated);
    }

    /// <summary>앞뒤가 맞지 않는 실행에서 나온 것을 버린다.</summary>
    void Drop(List<HeldFailure> failures, List<HeldPass> passes) => others.AddRange([.. failures.Select(static one => one.Run), .. passes.Select(static one => one.Run)]);

    /// <summary>
    /// 붙잡은 실패가 틀린 답 때문인지 원래 코드와 견준다. 모두를 한 상태에서 원래, 틀림, 원래의 차례로 이어 돌린다. 갈린 것은 바로 적는다: 뒤에서 호스트가 죽어도 남는다.
    /// </summary>
    void Compare(List<HeldFailure> open)
    {
        if (open.Count == 0) return;
        // 되풀이하면서 보는 것은 그 실패가 본 것에 더한다. 다른 틀린 코드에서 본 것과 섞지 않는다.
        foreach (var held in open) StubRun.SightOf(held.Id)!.Traces = held.Seen;
        // 앞의 되풀이에서 보낸 것의 자리가 바뀌었으면 새 상태에서 견준다.
        isRenewed |= StubShadow.TakeShift();
        Pair(open);
        compared.UnionWith(open.Select(static one => one.Id));
        foreach (var one in open.Where(static one => one.Misfit is null)) Write(one.Id);
    }

    /// <summary>뒤의 틀린 코드에서 얻은 것을 견주고, 앞에서 어긋난 것도 새 상태에서 함께 다시 견준다.</summary>
    void CompareRest()
    {
        List<HeldFailure> rest = [.. failed.Values.Where(one => one.Holds && !compared.Contains(one.Id))];
        Reopen(again);
        Compare([.. rest, .. again]);
        var missing = rest.FindAll(static one => one.Misfit == ResultFormat.NotRunAgain);
        Reopen(missing);
        Compare(missing);
    }

    /// <summary>
    /// 단언에 닿지 못한 것 가운데, 원본에는 있지만 이 실행에는 없는 파일을 읽으려 했거나 준비가 막힌 것을 원래 코드에서 한 번 돌린다. 거기서도 통과하지 못하면 틀린 답이 아니라 그것이 까닭이다. 단언으로 실패한
    /// 것은 견주면서 이미 원래 코드에서 돌았다.
    /// </summary>
    void Ask()
    {
        List<(HeldFailure One, string? Why)> some = [.. failed.Values.Where(static one => one is { IsRefuted: false, IsBroken: false, IsWeak: false, IsInDoubt: true }).Select(static one => (one, one.Misfit))];
        if (some.Count == 0) return;
        List<HeldFailure> ones = [.. some.Select(static at => at.One)];
        Reopen(ones);
        RunOriginal(ones);
        foreach (var (one, why) in some) one.Answer(why);
    }

    /// <summary>앞에서 가린 것을 잊고 새 상태에서 다시 보게 한다.</summary>
    void Reopen(List<HeldFailure> some)
    {
        if (some.Count == 0) return;
        isRenewed = true;
        if (some.Exists(static one => one.Misfit == ResultFormat.NotRunAgain))
        {
            // 앞의 상태가 닫지 않은 파일이나 소켓 때문에 준비가 실패했을 수 있다. 아무도 가리키지 않는 것은 쓰레기 수집이 닫는다.
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        foreach (var one in some) one.Reset();
    }

    /// <summary>
    /// 한 상태에서 이어 돌려 견준다(<see cref="Repeats.Pair"/>). 준비와 이웃과 보통의 테스트는 모두 원래 코드에서 돈다. 도중에 보낸 것의 자리가 바뀌었으면 거기서 본 것을 버리고 새 상태에서 다시 한다.
    /// </summary>
    void Pair(List<HeldFailure> held)
    {
        for (var shifts = 0; ; shifts++)
        {
            BodySwitch.Pair();
            if (isRenewed) replays.Renew();
            StubRun.ForgetUnowned();
            replays.Repeat(held.FindAll(static one => one.Holds), Repeats.Pair);
            foreach (var one in held) one.Around = StubRun.Unowned.Traces;
            if (!StubShadow.TakeShift()) return;
            isRenewed = true;
            foreach (var one in held) one.Reset();
            if (shifts < StubShadow.MostShifts) continue;
            foreach (var one in held) one.Break();
            return;
        }
    }

    /// <summary>
    /// property마다 하나만 적는다. 거부가 아니면 틀린 코드에서 통과했다는 것이 가장 쓸모 있는 까닭이다. 바뀐 메서드를 하나도 지나지 않은 통과와, 부르는 것 가운데 하나만 틀린 데서 통과한 것은, 실패한 것이 없을
    /// 때만 까닭이다.
    /// </summary>
    void Write(string id)
    {
        if (!written.Add(id)) return;
        var held = failed.GetValueOrDefault(id);
        var known = passed.TryGetValue(id, out var pass);
        // 가장 나쁜 결과가 남으므로, 고르지 않은 것은 통과로 끝내 둔다. 통과끼리는 마지막 것이 남는다.
        foreach (var other in others.Where(run => run.PropertyId == id)) other.Forget();
        if (lost.TryGetValue(id, out var last))
        {
            if (held is null && (!known || (last.Called && !pass.Called)))
            {
                if (known) pass.Pass.Run.Forget();
                last.Pass.Lose();
                return;
            }

            last.Pass.Run.Forget();
        }

        if (held is null || (!held.Holds && known && pass.Tells))
        {
            held?.Run.Forget();
            pass.Pass.Write(pass.Called);
        }
        else
        {
            if (known) pass.Pass.Run.Forget();
            held.Write();
        }
    }
}
