using RepoTools.Core;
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
}
