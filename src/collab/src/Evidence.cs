namespace Proofmark.Cli;

/// <summary>
/// 한 세션의 증거. 세션 하나에는 프로세스와 빌드가 여럿일 수 있다(재시도, 이름이 같은 두 프로젝트, 대상 프레임워크 둘). 일어난 일은 하나도 버리지 않고,
/// 리포트는 property마다 여기서 준 것 가운데 가장 나쁜 것을 싣는다(Q489, Q491). 파일을 읽은 순서와 시각은 쓰지 않는다.
/// <list type="bullet">
/// <item>단위는 빌드다. 이번 세션이 불러온 빌드마다 그 목록의 property를 모두 판정한다. 한 빌드의 통과가 돌지 않은 다른 빌드를 가리지 않는다.</item>
/// <item>결과는 어느 프로세스의 것이든 센다(Q504). 세션은 proofmark test 한 번이고 봉인한 뒤에는 결과가 늘지 않으므로(Q507), 그 안의 통과는 모두 이번
/// 빌드의 것이다. 재시도가 돌린 통과도, 앞 프로세스의 통과도 같이 세고, 실패나 끝나지 않은 실행이 하나라도 있으면 그것이 남는다.</item>
/// <item>참조한 라이브러리의 빌드를 이번 세션의 누구도 불러오지 않았으면 그 property는 돌지 않은 것이다(Q490). 한 테스트 프로젝트가 그 빌드를 돌렸으면,
/// 참조만 한 다른 프로젝트는 그것을 붙잡지 않는다(Q505). 빌드는 이름과 표지(대상 프레임워크 등)로 가른다.</item>
/// <item>엔진 stub 위에서 돈 실행(#226)은 구현의 판정에 들지 않고, 그 빌드가 stub을 거부했는지만 말한다(<see cref="StubsOf"/>).</item>
/// <item>목록을 잃은 결과의 통과는 세지 않는다. 다른 세션의 목록은 이번 세션에 그 이름의 어셈블리가 없을 때만, 돌지 않은 property를 알리는 데 쓴다(Q448).</item>
/// </list>
/// </summary>
internal sealed class Evidence
{
    readonly List<IdList> lists;
    readonly ILookup<string, IdList> listing;
    readonly ILookup<string, IdList> listingElsewhere;
    readonly ILookup<string, LibraryUse> unloaded;
    readonly ILookup<string, PropertyOutcome> outcomes;
    readonly ILookup<(Guid Build, string Id, string Stub, int Round), PropertyOutcome> stubRuns;
    readonly ILookup<(Guid Build, string Id, int Round), PropertyOutcome> trials;
    readonly ILookup<Guid, string> declared;

    /// <summary>출력 폴더 밖에 있는 앱의 훅을 두고, 빼고 바꾸지 않은 제품을 돌려 본 실행의 번호(<see cref="PropertyOutcome.Round"/>).</summary>
    public const int WithHooks = -1, WithoutHooks = -2;

    /// <summary><paramref name="elsewhere"/>는 이번 세션이 불러오지도 참조하지도 않은 어셈블리의, 마지막으로 불러온 세션의 목록이다.</summary>
    public Evidence(IReadOnlyList<IdList> allLists, IReadOnlyList<PropertyOutcome> allOutcomes, IReadOnlyList<IdList> elsewhere, IReadOnlyList<StubDeclaration> stubs, string session)
    {
        lists = [.. allLists.Where(l => l.Session == session && l.Stub is null)];
        listing = ById(lists);
        outcomes = allOutcomes.Where(o => o.Session == session && o.Stub is null).ToLookup(o => o.Id, StringComparer.Ordinal);
        List<PropertyOutcome> onStubs = [.. allOutcomes.Where(o => o.Session == session && o.Stub is not null)];
        trials = onStubs.Where(o => o.Round < 0).ToLookup(o => (o.Build, o.Id, o.Round));
        // 훅을 바꿔 가며 견주어 본 것은 고른 뒤의 것(0번)이 없을 때만 그것이 된다.
        HashSet<Guid> settled = [.. onStubs.Where(o => o is { Round: 0, Stub: ResultFormat.Original }).Select(o => o.Build)];
        stubRuns = onStubs.Where(o => o.Round >= 0 || (o.Round == WithHooks && !settled.Contains(o.Build))).ToLookup(o => (o.Build, o.Id, o.Stub!, Math.Max(o.Round, 0)));
        declared = stubs.SelectMany(d => d.Stubs.Select(stub => (d.Build, stub))).Distinct().ToLookup(x => x.Build, x => x.stub);

        listingElsewhere = ById(elsewhere.Where(l => l.Stub is null));
        UnloadedLibraries = Unloaded(lists);
        unloaded = UnloadedLibraries.SelectMany(u => u.Library.Ids.Select(id => (Id: id, u.Library))).ToLookup(x => x.Id, x => x.Library, StringComparer.Ordinal);
    }

    /// <summary>이번 세션이 불러온 어셈블리의 목록.</summary>
    public IReadOnlyList<IdList> Lists => lists;

    /// <summary>리포트에 실을 property ID, 서수 순. 목록을 잃은 결과의 ID도 있다.</summary>
    public IReadOnlyList<string> Ids =>
        [.. listing.Select(g => g.Key).Concat(unloaded.Select(g => g.Key)).Concat(listingElsewhere.Select(g => g.Key)).Concat(outcomes.Select(g => g.Key)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>이번 세션의 어셈블리가 참조하지만 아무도 불러오지 않은 라이브러리의 빌드와 그것을 참조한 어셈블리, 이름과 표지의 서수 순.</summary>
    public IReadOnlyList<(LibraryUse Library, string User)> UnloadedLibraries { get; }

    /// <summary>
    /// 참조한 쪽의 프로세스가 라이브러리를 불러왔으면 그 실행의 목록이 있어야 한다. 불러오지 않았으면 같은 표지의 빌드를 이번 세션의 누군가 불러왔어야 한다.
    /// </summary>
    static List<(LibraryUse Library, string User)> Unloaded(List<IdList> lists)
    {
        HashSet<Guid> runs = [.. lists.Select(l => l.Run)];
        HashSet<(string, string?)> builds = [.. lists.Where(l => l.Variant is not null).Select(l => (l.Assembly, l.Variant))];
        return [.. lists.SelectMany(l => l.Libraries.Select(library => (Library: library, User: l.Assembly)))
            .Where(x => x.Library.Run is { } run ? !runs.Contains(run) : !builds.Contains((x.Library.Assembly, x.Library.Variant)))
            .DistinctBy(x => (x.Library.Assembly, x.Library.Variant, x.User))
            .OrderBy(x => x.Library.Assembly, StringComparer.Ordinal).ThenBy(x => x.Library.Variant, StringComparer.Ordinal).ThenBy(x => x.User, StringComparer.Ordinal)];
    }

    /// <summary>property 하나의 요구사항 ID. 빌드마다 다르면 모두 싣는다. 어느 목록에도 없으면 null.</summary>
    public IReadOnlyList<string>? CoversOf(string id)
    {
        var here = listing.Contains(id) || unloaded.Contains(id);
        List<List<string>> found = [.. (here ? listing[id].Select(l => l.Covers).Concat(unloaded[id].Select(l => l.Covers)) : listingElsewhere[id].Select(l => l.Covers))
            .Select(covers => covers.GetValueOrDefault(id)).OfType<List<string>>()];
        return found.Count == 0 ? null : [.. found.SelectMany(c => c).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>property 하나에 이번 세션에서 일어난 일 모두. 돌지 않은 빌드와 끝나지 않은 실행은 null이다. 하나는 있고, 나쁜 것이 앞이다.</summary>
    public IReadOnlyList<PropertyOutcome?> Of(string id)
    {
        List<PropertyOutcome?> found = [];
        var builds = listing[id].GroupBy(l => l.Build).ToList();
        foreach (var build in builds)
        {
            // 분석기를 끈 빌드의 결과는 증거가 아니다(Q442).
            List<PropertyOutcome> counted = build.Any(l => l.AnalyzersOff.Count > 0) ? [] : [.. outcomes[id].Where(o => o.Build == build.Key)];
            if (counted.Count == 0) found.Add(null);
            found.AddRange(counted.Select(Ended));
        }

        found.AddRange(outcomes[id].Where(o => builds.All(b => b.Key != o.Build)).Select(o => o.Outcome == "passed" ? null : Ended(o)));
        if (found.Count == 0 || unloaded.Contains(id)) found.Add(null);
        return [.. found.OrderBy(Badness).ThenBy(o => o?.Assertion == true ? 0 : 1).ThenBy(Content, StringComparer.Ordinal)];
    }

    /// <summary>
    /// 그 실행들(구현을 돌린 프로세스 하나가 불러온 어셈블리들)에서 통과했고 판정도 통과인 property와 그 빌드. stub에 돌릴 것은 이것뿐이다. 나머지는 stub과
    /// 상관없이 판정이 정해져 있다.
    /// </summary>
    public HashSet<(Guid Build, string Id)> PassedIn(ICollection<Guid> runs) =>
        [.. outcomes.Where(g => Of(g.Key)[0]?.Outcome == "passed").SelectMany(g => g.Where(o => runs.Contains(o.Run)).Select(o => (o.Build, g.Key)))];

    /// <summary>구현 실행이 적은 시드. 실행마다 새로 고르는 property만 적는다. 한 property를 여러 번 돌리면(테스트 프레임워크의 되풀이) 여럿이다.</summary>
    public IReadOnlyList<string> SeedsOf(string id) => [.. outcomes[id].Select(o => o.Seed).OfType<string>()];

    /// <summary>빌드 하나의 property가 stub 하나에서 시작했는지와, 결과까지 남겼는지.</summary>
    public (bool Started, bool Finished) StubRunOf(Guid build, string id, string stub, int round) =>
        (round < 0 ? trials[(build, id, round)] : stubRuns[(build, id, stub, round)]).ToList() is var runs ? (runs.Count > 0, runs.Exists(o => o.Outcome != "started")) : default;

    /// <summary>시제품(#268): P 통과, A 단언으로 다시 실패, X 그 밖.</summary>
    public char Trial(Guid build, string id, string stub, int round) => stubRuns[(build, id, stub, round)].ToList() is { Count: > 0 } runs && runs.All(o => o is { Blocked: null, Leftover: null, Changed: null })
        ? runs.All(o => o.Outcome == "passed") ? 'P' : runs.All(o => o is { Outcome: "failed", Assertion: true }) ? 'A' : 'X' : 'X';

    /// <summary>앞 실행이 디스크에 남긴 것을 스스로 본 property. 다시 돌려도 가릴 수 없다.</summary>
    public HashSet<(Guid Build, string Id)> Lookers => [.. stubRuns.SelectMany(g => g).Where(o => o.Looked).Select(o => (o.Build, o.Id))];

    /// <summary>
    /// stub에서 실패했지만 앞 실행의 흔적 때문에 거부로 세지 못했고, 흔적을 본 것은 다른 property인가. 그러면 본 것을 빼고 다시 돌려 가릴 수 있다.
    /// </summary>
    public bool IsOpen(Guid build, string id, string stub) => EndIn(build, id, stub).End is StubEnd.Leftover or StubEnd.Blocked
        && !stubRuns.Any(g => g.Key.Build == build && g.Key.Id == id && g.Any(o => o.Looked));

    /// <summary>이 property가 스스로 본 앞 실행의 흔적과, 본 실행의 번호. 막힌 것은 뺀다.</summary>
    public IEnumerable<(int Round, string? Path)> LooksOf(Guid build, string id) =>
        stubRuns.Where(g => g.Key.Build == build && g.Key.Id == id).SelectMany(g => g).Where(o => o.Looked && o.Blocked is null).Select(o => (o.Round, o.Leftover));

    /// <summary>
    /// 바꾸지 않은 제품을 stub과 같은 조건에서 먼저 돌렸을 때, stub도 돌릴 뜻이 있는 property인가: 통과했거나, 막히거나 흔적을 보아 다시 돌려 볼 것이다.
    /// </summary>
    public bool IsComparable(Guid build, string id) => Compared(build, id).End is StubEnd.Passed or StubEnd.Blocked or StubEnd.Leftover;

    /// <summary>훅을 바꿔 가며 견주어 본 실행에서 온전히 통과했는가.</summary>
    public bool PassedTrial(Guid build, string id, int round) =>
        trials[(build, id, round)].ToList() is { Count: > 0 } runs && runs.All(o => o is { Outcome: "passed", Blocked: null, Leftover: null, Changed: null });

    /// <summary>처음 실행에서 시작하지도 못했다. 시작했다가 끝내지 못한 것은 stub 때문일 수 있어 다시 돌린 결과로 바꾸지 않는다.</summary>
    bool NeverStarted(Guid build, string id, string stub) => !StubRunOf(build, id, stub, 0).Started;

    /// <summary>
    /// 이번 세션이 불러온, 이 property가 있는 빌드마다 거부해야 할 stub과 그 결과. stub의 이름, 빌드 표지의 서수 순이다. Bare는 stub이 하나도 없는 빌드가 있는지다.
    /// 그 빌드의 stub 실행이 하나 이상 있고 모두 단언으로 다시 실패했을 때만 거부다.
    /// </summary>
    public (IReadOnlyList<StubResult> Stubs, bool Bare) StubsOf(string id)
    {
        var builds = listing[id].DistinctBy(l => l.Build).ToList();
        return ([.. builds.SelectMany(build => declared[build.Build].Select(stub => Result(build, id, stub)))
                .OrderBy(r => r.Stub, StringComparer.Ordinal).ThenBy(r => r.Variant, StringComparer.Ordinal)],
            builds.Any(build => !declared[build.Build].Any()));
    }

    StubResult Result(IdList build, string id, string stub) => EndIn(build.Build, id, stub) is var (end, exception, leftover) ? new(stub, build.Variant, end, exception, leftover) : throw new InvalidOperationException();

    /// <summary>
    /// 처음 실행의 끝. 흔적 때문에 가리지 못했으면, 다시 돌린 실행 가운데 구현도 같은 property만으로 흔적 없이 통과한 것의 끝이다. 구현이 거기서 통과하지 않으면
    /// 빠진 테스트에 기대던 property라서, stub에서의 실패도 stub 때문인지 알 수 없다.
    /// </summary>
    public (StubEnd End, string? Exception, string? Leftover) EndIn(Guid build, string id, string stub)
    {
        var first = Worst(build, id, stub, 0);
        // 바꾸지 않은 제품도 거기서 통과하지 못했으면, stub에서의 실패는 stub 때문이 아닐 수 있다. 러너는 견주지 못한 것도 적으므로(StubDeclarations.WriteMissing), 적은 것이 없으면 견줄 일이 없던 것이다.
        if (first.End is StubEnd.Rejected or StubEnd.NoResult && stubRuns.Contains((build, id, ResultFormat.Original, 0)) && Compared(build, id) is var own && own.End != StubEnd.Passed)
            first = own.End is StubEnd.Blocked or StubEnd.Leftover or StubEnd.Changed ? own : (StubEnd.Unlike, own.Exception, null);
        if (first.End is not (StubEnd.Leftover or StubEnd.Blocked) && !NeverStarted(build, id, stub)) return first;
        var last = first;
        foreach (var round in stubRuns.Where(g => g.Key.Build == build && g.Key.Id == id && (g.Key.Stub == stub || g.Key.Stub == ResultFormat.Original) && g.Key.Round > 0).Select(g => g.Key.Round).Distinct().Order())
        {
            var control = stubRuns[(build, id, ResultFormat.Original, round)].ToList();
            // 처음에 막힌 까닭은 사본이나 허락으로 풀렸을 수 있다. 그 뒤에도 막은 것을 알린다.
            if (control.FirstOrDefault(o => o is { Blocked: not null, Outcome: "failed" }) is { } stopped) last = (StubEnd.Blocked, stopped.Allow, stopped.Blocked);
            if (control.FirstOrDefault(o => o.Changed is not null) is { Changed: { } file }) last = (StubEnd.Changed, null, file);
            // 시제품(#268): 바꾸지 않은 제품을 한 번도 돌리지 않은 라운드는, 끈 사례가 견줄 것이다(엔진이 갈리지 않은 것을 PM.*로 적는다).
            var bare = Environment.GetEnvironmentVariable("PM_NOORIG") == "1" && !stubRuns.Any(g => g.Key.Build == build && g.Key.Round == round && g.Key.Stub == ResultFormat.Original);
            if (bare ? false : control.Count == 0 || control.Any(o => o.Outcome != "passed" || o.Leftover is not null || o.Blocked is not null)) continue;
            var again = Worst(build, id, stub, round);
            if (again.End is not (StubEnd.Leftover or StubEnd.Blocked or StubEnd.NoResult)) return again;
            if (again.End is StubEnd.Leftover or StubEnd.Blocked) last = again;
        }

        return last;
    }

    /// <summary>
    /// 이 property의 stub이 닿은, 테스트 프로젝트가 허락한 곳(#236, "속성=값"). 거기에 이번 명령 전부터 있던 데이터는 가려내지 못하므로, 증명되었어도 알린다.
    /// </summary>
    public IReadOnlyList<string> ReachedBy(string id)
    {
        HashSet<Guid> builds = [.. listing[id].Select(l => l.Build)];
        return [.. stubRuns.Where(g => g.Key.Id == id && builds.Contains(g.Key.Build)).SelectMany(g => g).SelectMany(o => o.Reached ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>바꾸지 않은 제품을 처음 실행의 조건들에서 돌린 끝. 한 조건에서라도 통과하지 못했으면 그 끝이다.</summary>
    (StubEnd End, string? Exception, string? Leftover) Compared(Guid build, string id) =>
        stubRuns[(build, id, ResultFormat.Original, 0)].GroupBy(o => o.Run).Select(run => End(build, id, run.FirstOrDefault(o => o.Outcome != "started") ?? run.First()))
            .OrderBy(o => o.End == StubEnd.Passed).ThenBy(o => o.End).ThenBy(o => o.Exception, StringComparer.Ordinal).ThenBy(o => o.Leftover, StringComparer.Ordinal)
            .Cast<(StubEnd, string?, string?)?>().FirstOrDefault() ?? (StubEnd.NoResult, null, null);

    /// <summary>실행 하나의 끝. 여러 번 돌았으면 거부하지 못한 까닭 가운데 하나를 정해진 순서로 고른다.</summary>
    (StubEnd End, string? Exception, string? Leftover) Worst(Guid build, string id, string stub, int round) =>
        stubRuns[(build, id, stub, round)].Select(o => End(build, id, o)).OrderBy(o => o.End).ThenBy(o => o.Exception, StringComparer.Ordinal).ThenBy(o => o.Leftover, StringComparer.Ordinal)
            .Cast<(StubEnd, string?, string?)?>().FirstOrDefault() ?? (StubEnd.NoResult, null, null);

    (StubEnd End, string? Exception, string? Leftover) End(Guid build, string id, PropertyOutcome o) =>
        o.Changed is { } file ? (StubEnd.Changed, null, file)
        : o is { Blocked: { } what, Outcome: "failed" } ? (StubEnd.Blocked, o.Allow, what)
        : EndOf(o) is StubEnd.Rejected or StubEnd.Leftover && o.Faults?.FirstOrDefault(f => !outcomes[id].Any(own => own.Build == build && own.Faults?.Contains(f, StringComparer.Ordinal) == true)) is { } fault ? (StubEnd.Broken, fault, null)
        : (EndOf(o), o.Exception, o.Leftover);

    static StubEnd EndOf(PropertyOutcome outcome) => outcome.Outcome switch
    {
        "passed" => StubEnd.Passed,
        "failed" when outcome.NotReproduced => StubEnd.NotRepeated,
        "failed" when !outcome.Assertion => StubEnd.Threw,
        "failed" => outcome.Leftover is null ? StubEnd.Rejected : StubEnd.Leftover,
        "rejected" => StubEnd.NoCase,
        "cancelled" => StubEnd.Cancelled,
        _ => StubEnd.NoResult,
    };

    static PropertyOutcome? Ended(PropertyOutcome outcome) => outcome.Outcome == "started" ? null : outcome;

    static int Badness(PropertyOutcome? outcome) => outcome?.Outcome switch
    {
        "failed" => 0,
        "rejected" => 1,
        "cancelled" => 2,
        null => 3,
        _ => outcome.Stale ? 4 : 5,
    };

    /// <summary>똑같이 나쁜 것의 순서. 리포트에 보이는 값으로만 정하므로, 어느 프로세스가 먼저 썼는지에 달리지 않는다.</summary>
    static string Content(PropertyOutcome? outcome) => outcome is null
        ? string.Empty
        : string.Join('\0', [outcome.CodeHash, outcome.Exception, outcome.Replay, outcome.Signature, outcome.Seed, outcome.NotReproduced ? "once" : "", .. outcome.Counterexample ?? []]);

    static ILookup<string, IdList> ById(IEnumerable<IdList> from) =>
        from.SelectMany(l => l.Ids.Distinct(StringComparer.Ordinal).Select(id => (Id: id, List: l))).ToLookup(x => x.Id, x => x.List, StringComparer.Ordinal);
}

/// <summary>stub 실행 하나의 끝(#226). 거부는 <see cref="Rejected"/>뿐이다. 순서는 여러 번 돌았을 때 알릴 까닭의 순서다.</summary>
internal enum StubEnd
{
    /// <summary>도는 동안 실행에 쓰이는 파일이 바뀌었다. 무엇을 돌렸는지 알 수 없으므로 이 실행의 다른 결과는 모두 버린다.</summary>
    Changed,

    /// <summary>바꾸지 않은 제품도 stub을 돌리는 조건(사본, 뺀 도구)에서는 통과하지 못했다. stub 때문에 실패했는지 알 수 없다.</summary>
    Unlike,

    /// <summary>stub에서도 통과했다. property가 stub의 틀린 답을 알아보지 못한다.</summary>
    Passed,

    /// <summary>단언이 반증하기 전에 예외로 끝났다. 준비 코드나 환경의 예외와 가를 수 없어 거부로 세지 않는다(#191).</summary>
    Threw,

    /// <summary>같은 값으로 다시 돌렸을 때 실패하지 않았다(Q484).</summary>
    NotRepeated,

    /// <summary>검사한 사례가 없다.</summary>
    NoCase,

    Cancelled,

    /// <summary>결과가 없거나 끝나지 않았다. 호스트가 죽었거나 시간 한도를 넘었다.</summary>
    NoResult,

    /// <summary>단언이 반증했지만, 구현에서는 나지 않은 예외로 런타임이 코드를 불러오거나 컴파일하지 못했다. 테스트가 그 예외를 잡아 단언했을 수 있다.</summary>
    Broken,

    /// <summary>실패했지만, 그 실행이 바깥 상태에 닿으려다 막혔다. 막혀서 난 실패일 수 있다.</summary>
    Blocked,

    /// <summary>단언이 반증했지만, 테스트가 앞 실행이 디스크에 남긴 것을 보았다. 구현 실행과 상태가 달라 stub 때문인지 알 수 없다.</summary>
    Leftover,

    /// <summary>단언이 반증했고 같은 값으로 다시 반증했다.</summary>
    Rejected,
}

/// <summary>빌드 하나의 property가 stub 하나에서 끝난 모습. Variant는 그 빌드의 표지, Exception은 stub 실행이 적은 예외 형식, Leftover는 그 실행이 본 앞 실행의 흔적이나 막힌 일이나 바뀐 파일이다.</summary>
internal sealed record StubResult(string Stub, string? Variant, StubEnd End, string? Exception, string? Leftover = null);
