using System.Globalization;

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

    /// <summary><paramref name="elsewhere"/>는 이번 세션이 불러오지도 참조하지도 않은 어셈블리의, 마지막으로 불러온 세션의 목록이다.</summary>
    public Evidence(IReadOnlyList<IdList> allLists, IReadOnlyList<PropertyOutcome> allOutcomes, IReadOnlyList<IdList> elsewhere, string session)
    {
        lists = [.. allLists.Where(l => l.Session == session)];
        listing = ById(lists);
        outcomes = allOutcomes.Where(o => o.Session == session).ToLookup(o => o.Id, StringComparer.Ordinal);

        listingElsewhere = ById(elsewhere);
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
        return NamesOf(id, here ? listing[id].Select(l => l.Covers).Concat(unloaded[id].Select(l => l.Covers)) : listingElsewhere[id].Select(l => l.Covers));
    }

    /// <summary>
    /// property 하나의 본문이 닿는, 다른 소스 생성기가 쓴 코드의 이름(#205). 빌드마다 다르면 모두 싣는다. 어느 목록에도 없으면 null. 불러오지 않은 라이브러리의 것은 참조한 쪽의 목록에 없다.
    /// </summary>
    public IReadOnlyList<string>? GeneratedOf(string id) => NamesOf(id, (listing.Contains(id) ? listing : listingElsewhere)[id].Select(l => l.Generated));

    static List<string>? NamesOf(string id, IEnumerable<IReadOnlyDictionary<string, List<string>>> lists)
    {
        List<List<string>> found = [.. lists.Select(names => names.GetValueOrDefault(id)).OfType<List<string>>()];
        return found.Count == 0 ? null : [.. found.SelectMany(n => n).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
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

    /// <summary>이번 세션에서 property 하나를 목록에 적은 빌드.</summary>
    public IEnumerable<Guid> BuildsOf(string id) => listing[id].Select(l => l.Build).Distinct();

    /// <summary>빌드 하나에서 property가 검사하는 요구사항. <see cref="CoversOf"/>와 달리 다른 빌드의 것을 합치지 않는다.</summary>
    public IReadOnlyList<string> CoversIn(Guid build, string id) => listing[id].FirstOrDefault(l => l.Build == build)?.Covers.GetValueOrDefault(id) ?? [];

    /// <summary>빌드 하나에서 property에 일어난 일 모두. 돌지 않았으면 비었다.</summary>
    public IReadOnlyList<PropertyOutcome> In(Guid build, string id) => [.. outcomes[id].Where(o => o.Build == build)];

    /// <summary>그 빌드에서 돌았고, 일어난 일이 모두 통과인가.</summary>
    public bool HasPassed(Guid build, string id) => In(build, id) is { Count: > 0 } ended && ended.All(o => o.Outcome == "passed");

    /// <summary>그 빌드에서 실행마다 새로 고르는 seed로 돌았으면 그 seed. 여러 번 돌았으면 리포트에 실리는 실행의 것이다(<see cref="Of"/>의 차례).</summary>
    public ulong? SeedIn(Guid build, string id) => Of(id).FirstOrDefault(o => o?.Build == build)?.Seed is { } seed ? ulong.Parse(seed, CultureInfo.InvariantCulture) : null;

    /// <summary>이번 세션에서 원래 코드를 통과한 property와 그 빌드. 분석기를 끈 빌드의 것은 증거가 아니므로 없다(Q442).</summary>
    public IReadOnlySet<(Guid Build, string Id)> Passed => lists.Where(l => l.AnalyzersOff.Count == 0).SelectMany(l => l.Ids.Select(id => (l.Build, id))).Where(p => HasPassed(p.Build, p.id)).ToHashSet();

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
