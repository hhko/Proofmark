namespace Proofmark.Cli;

/// <summary>
/// 이번 세션에서 통과한 property를 틀린 코드로 물어본다(#226). 앱마다 제품과 도구를 가리고, 계산만 하는 property를 골라(<see cref="ClosedCode"/>) 새 프로세스에서 부른다(<see cref="FreshRuns"/>).
/// <list type="bullet">
/// <item>묻지 않은 것도 까닭과 함께 답에 넣는다. 답이 없는 것과 이 판이 다루지 않는 것은 사용자가 할 일이 다르다(Q666).</item>
/// <item>앱 하나를 틀린 코드로 돌리지 못하면 까닭을 표준 오류에 알리고 그 앱의 답을 비운다. 원래 코드의 결과와 다른 앱의 답은 멀쩡하므로 리포트는 그대로 쓴다. 답이 없는 property는 증명되지 않는다.</item>
/// </list>
/// </summary>
internal static class JudgedBuilds
{
    /// <param name="took">첫 dotnet test가 걸린 시간(<see cref="ClosedApp.Took"/>).</param>
    public static IReadOnlyList<JudgedBuild> Of(IReadOnlyList<TestApp> apps, Evidence evidence, TimeSpan took, TextWriter stderr, CancellationToken stop)
    {
        var passed = evidence.Passed;
        HashSet<(Guid Build, string Id)> found = [];
        List<JudgedBuild> judged = [];
        foreach (var app in apps)
        {
            // 통과한 것이 없는 앱(Proofmark를 쓰지 않는 테스트 프로젝트 등)은 읽지 않는다. 이번 세션이 불러오지 않은 빌드의 앱도 그렇다.
            var builds = evidence.Lists.Select(l => (l.Assembly, l.Build)).Distinct().Where(l => PortableBuild.MvidOf(Path.Combine(app.Folder, l.Assembly + ".dll")) == l.Build).Select(l => l.Build).ToHashSet();
            var here = passed.Where(p => builds.Contains(p.Build)).ToHashSet();
            if (here.Count == 0) continue;
            found.UnionWith(here);
            try
            {
                judged.AddRange(Of(app, here, took, stop));
            }
            catch (Exception error) when (error is FreshRunException or IOException or UnauthorizedAccessException)
            {
                stderr.Write($"proofmark: the properties of {app.Name} that passed have no result on wrong code, so they are not proven: {error.Message}\n");
            }
        }

        // 출력 폴더의 맨 위에 없는 것: 다른 폴더에서 불러온 플러그인.
        return [.. judged, .. LeftOut(passed.Except(found), "is in an assembly that is not next to a test project of this run")];
    }

    static List<JudgedBuild> Of(TestApp app, IReadOnlySet<(Guid Build, string Id)> passed, TimeSpan took, CancellationToken stop)
    {
        HashSet<string> tools;
        try
        {
            tools = TestTools.In(app.Folder, app.Name).Tools;
        }
        catch (InvalidOperationException error)
        {
            // 도구를 가리지 못하면 제품도 가릴 수 없다. 아무것도 틀리게 하지 않는다.
            return [.. LeftOut(passed, error.Message)];
        }

        var (products, others) = ProductAssemblies.Of(app, tools);
        List<PlannedProperty> planned = [.. ClosedCode.Of(app.Folder, tools, app.Projects.Where(file => !tools.Contains(file)), products, loaded: []).Properties.Where(p => p.Id is { } id && passed.Contains((p.Build, id)))];
        List<PlannedProperty> chosen = [.. planned.Where(p => p.LeftOut is null)];
        var answers = (products.Count > 0 ? FreshRuns.Judge(new(app.Folder, app.Name, products, chosen, took), Path.GetTempPath(), stop)
            : chosen.Select(p => new FreshVerdict(p.Id!, Unasked.NoWrongCode, others.Count > 0 ? string.Join("; ", others) : "the test project references no other project", []))).ToDictionary(v => v.Id, StringComparer.Ordinal);
        return
        [
            .. planned.GroupBy(p => p.Build).Select(group => new JudgedBuild(group.Key, [.. group.Select(p => p.LeftOut is { } why ? LeftOut(p.Id!, why) : answers[p.Id!])])),
            // 메타데이터에서 ID나 본문을 읽지 못한 것.
            .. LeftOut(passed.Except(planned.Select(p => (p.Build, p.Id!))), "could not be read from its assembly"),
        ];
    }

    static IEnumerable<JudgedBuild> LeftOut(IEnumerable<(Guid Build, string Id)> properties, string why) =>
        properties.GroupBy(p => p.Build, p => p.Id).Select(group => new JudgedBuild(group.Key, [.. group.Select(id => LeftOut(id, why))]));

    static FreshVerdict LeftOut(string id, string why) => new(id, Unasked.LeftOut, why, []);
}
