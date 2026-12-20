namespace Proofmark.Cli;

/// <summary>
/// 한 세션의 증거. 세션 하나에는 프로세스와 빌드가 여럿일 수 있다(재시도, 이름이 같은 두 프로젝트, 대상 프레임워크 둘). 일어난 일은 하나도 버리지 않고,
/// 리포트는 property마다 여기서 준 것 가운데 가장 나쁜 것을 싣는다(Q489, Q491). 파일을 읽은 순서와 시각은 쓰지 않는다.
/// <list type="bullet">
/// <item>단위는 빌드다. 이번 세션이 불러온 빌드마다 그 목록의 property를 모두 판정한다. 한 빌드의 통과가 돌지 않은 다른 빌드를 가리지 않는다.</item>
/// <item>통과가 아닌 결과(끝나지 않은 실행도)는 어느 프로세스의 것이든 센다.</item>
/// <item>통과는 같은 테스트 프로젝트가 그 빌드의 property를 마지막으로 돌린 실행의 것만 센다(Q387). 불러오기만 한 프로세스는 앞의 통과를 무효로 하지 않는다.
/// 라이브러리를 함께 쓰는 다른 테스트 프로젝트의 실행도 그렇다.</item>
/// <item>목록을 잃은 결과의 통과는 세지 않는다. 다른 세션의 목록은 이번 세션에 그 이름의 어셈블리가 없을 때만, 돌지 않은 property를 알리는 데 쓴다(Q448).</item>
/// </list>
/// </summary>
internal sealed class Evidence
{
    readonly List<IdList> lists;
    readonly ILookup<string, IdList> listing;
    readonly ILookup<string, IdList> listingElsewhere;
    readonly ILookup<string, PropertyOutcome> outcomes;
    readonly HashSet<Guid> lastRuns;

    public Evidence(IReadOnlyList<IdList> allLists, IReadOnlyList<PropertyOutcome> allOutcomes, string session)
    {
        lists = [.. allLists.Where(l => l.Session == session)];
        listing = ById(lists);
        outcomes = allOutcomes.Where(o => o.Session == session).ToLookup(o => o.Id, StringComparer.Ordinal);

        HashSet<string> loaded = [with(StringComparer.Ordinal), .. lists.Select(l => l.Assembly)];
        listingElsewhere = ById(allLists.Where(l => !loaded.Contains(l.Assembly)).GroupBy(l => l.Assembly, StringComparer.Ordinal)
            .SelectMany(g => g.MaxBy(l => l.Number) is { } last ? g.Where(l => l.Session == last.Session) : []));

        HashSet<Guid> ran = [.. outcomes.SelectMany(g => g).Select(o => o.Run)];
        var users = lists.SelectMany(l => l.Libraries.Where(library => library.Run is not null).Select(library => (Run: library.Run!.Value, User: l))).ToLookup(x => x.Run, x => x.User);
        lastRuns = [.. lists.Where(l => ran.Contains(l.Run)).GroupBy(l => (l.Build, Project: ProjectOf(l, users))).Select(g => g.MaxBy(l => l.Number)!.Run)];
    }

    /// <summary>이번 세션이 불러온 어셈블리의 목록.</summary>
    public IReadOnlyList<IdList> Lists => lists;

    /// <summary>리포트에 실을 property ID, 서수 순. 목록을 잃은 결과의 ID도 있다.</summary>
    public IReadOnlyList<string> Ids =>
        [.. listing.Select(g => g.Key).Concat(listingElsewhere.Select(g => g.Key)).Concat(outcomes.Select(g => g.Key)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>참조한 쪽의 목록에는 있지만 이번 세션에 목록을 남기지 않은 라이브러리. 그 property는 무엇인지도 모른다.</summary>
    public IReadOnlyList<(string Library, string User)> MissingLibraries
    {
        get
        {
            HashSet<Guid> runs = [.. lists.Select(l => l.Run)];
            return [.. lists.SelectMany(l => l.Libraries.Where(library => library.Run is not { } run || !runs.Contains(run)).Select(library => (Library: library.Assembly, User: l.Assembly)))
                .Distinct().OrderBy(x => x.Library, StringComparer.Ordinal).ThenBy(x => x.User, StringComparer.Ordinal)];
        }
    }

    /// <summary>property 하나의 요구사항 ID. 빌드마다 다르면 모두 싣는다. 어느 목록에도 없으면 null.</summary>
    public IReadOnlyList<string>? CoversOf(string id)
    {
        List<List<string>> found = [.. (listing.Contains(id) ? listing : listingElsewhere)[id].Select(l => l.Covers.GetValueOrDefault(id)).OfType<List<string>>()];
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
            var own = build.Any(l => l.AnalyzersOff.Count > 0) ? [] : outcomes[id].Where(o => o.Build == build.Key).ToList();
            List<PropertyOutcome> counted = [.. own.Where(o => o.Outcome != "passed" || lastRuns.Contains(o.Run))];
            if (counted.Count == 0) found.Add(null);
            found.AddRange(counted.Select(Ended));
        }

        found.AddRange(outcomes[id].Where(o => builds.All(b => b.Key != o.Build)).Select(o => o.Outcome == "passed" ? null : Ended(o)));
        if (found.Count == 0) found.Add(null);
        return [.. found.OrderBy(Badness).ThenBy(o => o?.Assertion == true ? 0 : 1).ThenBy(Content, StringComparer.Ordinal)];
    }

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

    /// <summary>이 어셈블리를 불러오게 한 테스트 프로젝트의 빌드. 라이브러리면 그 실행을 참조한 쪽을 끝까지 따라가고, 아니면 자신이다.</summary>
    static Guid ProjectOf(IdList list, ILookup<Guid, IdList> users)
    {
        HashSet<Guid> seen = [list.Run];
        while (users[list.Run].OrderBy(u => u.Build).FirstOrDefault(u => !seen.Contains(u.Run)) is { } user)
        {
            seen.Add(user.Run);
            list = user;
        }

        return list.Build;
    }
}
