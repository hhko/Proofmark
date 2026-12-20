using RepoTools.Core;
using RepoTools.Ids;
using RepoTools.Matrix;
using RepoTools.Quality;

namespace RepoTools.Tests;

[TestClass]
public sealed class RuleTests
{
    public static IEnumerable<object[]> CaseNames => RuleCases.All.Select(c => new object[] { c.Rule.Key + " / " + c.Name });

    /// <summary>어기는 사례는 그 규칙의 키로 실패하고, 지키는 사례는 그 키로 실패하지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(CaseNames))]
    public void Case(string name)
    {
        var c = RuleCases.All.Single(x => x.Rule.Key + " / " + x.Name == name);
        var tag = $"[{c.Rule.Key}]";
        var problems = c.Run().ToList();
        if (c.Violates)
            Assert.IsTrue(problems.Any(p => p.Contains(tag, StringComparison.Ordinal)), $"{tag} 로 실패해야 하는데 문제가 없습니다. 나온 것: {string.Join(" | ", problems)}");
        else
            Assert.IsFalse(problems.Any(p => p.Contains(tag, StringComparison.Ordinal)), $"{tag} 로 실패하면 안 됩니다: {string.Join(" | ", problems)}");
    }

    /// <summary>먼저 실패하는 것을 보지 못한 규칙은 강제된다고 말하지 않는다: 규칙마다 두 종류의 사례가 있어야 한다.</summary>
    [TestMethod]
    public void EveryRuleHasViolatingAndValidCases()
    {
        var missing = Rules.All
            .SelectMany(r => new[] { (r, true), (r, false) })
            .Where(x => !RuleCases.All.Any(c => c.Rule == x.r && c.Violates == x.Item2))
            .Select(x => $"{x.r.Key} ({(x.Item2 ? "어기는" : "지키는")} 사례)")
            .ToList();
        Assert.IsEmpty(missing, "사례가 없는 규칙: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void RuleKeysAreUniqueAndNamedByCommand()
    {
        Assert.HasCount(Rules.All.Length, Rules.All.Select(r => r.Key).Distinct());
        foreach (var r in Rules.All)
            Assert.MatchesRegex(@"^[a-z]+ [a-z-]+#[a-z0-9-]+$", r.Key);
    }

    [TestMethod]
    public void ReleaseVerdictCodes()
    {
        var due = Quality.Quality.LoadCriteria().Criteria;
        List<Result> All(string v) => [.. due.Select(c => new Result(c.Id, v, "1196fa1", "2026-12-09"))];
        Assert.AreEqual(0, QualityCommands.Verdict(due, All("pass")).Code);
        Assert.AreEqual(1, QualityCommands.Verdict(due, [.. All("pass").Skip(1), new Result(due[0].Id, "fail", "1196fa1", "2026-12-09")]).Code);
        Assert.AreEqual(2, QualityCommands.Verdict(due, [.. All("pass").Skip(1)]).Code);
        // 같은 기준의 마지막 기록이 판정이다: fail 뒤 pass면 통과.
        Assert.AreEqual(0, QualityCommands.Verdict(due, [new Result(due[0].Id, "fail", "1196fa1", "2026-12-08"), .. All("pass")]).Code);
    }

    /// <summary>출시는 버전 폴더의 측정값 파일로 안다. 폴더 밖의 파일, 노트만 있는 폴더, 더 깊은 폴더는 출시가 아니다(Q488).</summary>
    [TestMethod]
    public void ReleaseIsTheFolderThatHoldsItsMetrics()
    {
        string[] files = ["releases/0.1.0/metrics.json", "releases/0.1.0/notes.md", "releases/0.2.0/notes.md", "releases/0.3.0.json", "releases/0.4.0/old/metrics.json", "results/0.5.0/metrics.json"];
        CollectionAssert.AreEquivalent((string[])["0.1.0"], IdsCommands.ReleaseVersions(files).ToArray());
    }

    /// <summary>reference outdated는 그 패키지의 출시 태그만 견준다. 다른 이름이 붙은 태그와 사전 출시 태그는 최신 버전이 아니다.</summary>
    [TestMethod]
    public void LatestReleaseTagSkipsOtherNamesAndPreReleases()
    {
        // 어기는 사례: SmallCheck 저장소의 exhaustive-v2는 숫자 2를 담지만 1.2.1을 이기면 안 된다.
        Assert.AreEqual("1.2.1", MatrixCommands.LatestReleaseTag(["v1.1.5", "1.2.1", "exhaustive-v2", "testframework-v0.2"], "smallcheck"));
        Assert.AreEqual("", MatrixCommands.LatestReleaseTag(["exhaustive-v1", "exhaustive-v2"], "smallcheck"));
        Assert.AreEqual("v1.1.3", MatrixCommands.LatestReleaseTag(["test.check-1.1.0", "v1.1.3", "test.check-1.2.0-alpha1"], "test.check"));
        Assert.AreEqual("1.14.3", MatrixCommands.LatestReleaseTag(["1.14.3", "1.15.0-RC1", "1.0-1"], "scalacheck"));
        Assert.AreEqual("v1.3.0", MatrixCommands.LatestReleaseTag(["v0.9.0", "v1.3.0", "v1.2.0"], "rapid"));
    }
}
