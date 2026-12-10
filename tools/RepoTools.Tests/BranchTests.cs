using RepoTools.Core;

namespace RepoTools.Tests;

/// <summary>브랜치는 일회용 그릇이다(ADR 0019). 끝났는데 남은 로컬 브랜치만 경고한다.</summary>
[TestClass]
public sealed class BranchTests
{
    [TestMethod]
    public void MergedOrGoneBranchesAreStale()
    {
        var stale = Hooks.StaleBranches([("done", false, true, false), ("closed", false, false, true), ("wip", false, false, false)]).ToList();
        Assert.HasCount(2, stale);
        Assert.Contains(s => s.Contains("done", StringComparison.Ordinal), stale);
        Assert.Contains(s => s.Contains("closed", StringComparison.Ordinal), stale);
    }

    [TestMethod]
    public void CurrentBranchAndMainAreNeverStale()
    {
        // 갓 만든 브랜치는 main과 같아 "이미 들어감"으로 보이므로, 지금 브랜치는 경고하지 않는다.
        Assert.IsEmpty(Hooks.StaleBranches([("fresh", true, true, false), ("main", false, true, false)]));
    }
}
