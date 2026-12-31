using System.Text;

namespace Proofmark.Cli.Tests;

/// <summary>
/// CI에서만 도는 시험. 끝나지 않거나 메모리를 다 쓰는 앱을 띄우는 시험은 개발자의 컴퓨터를 멈출 수 있어 <c>[CICondition]</c>을 붙인다.
/// CI에서 조용히 건너뛰면 아무도 그 시험을 돌리지 않으므로, 표시한 시험이 CI에서 정말 도는지를 러너를 띄워 본다. MSTest가 CI를 알아보는 법이 바뀌거나 CI가 환경 변수를 주지 않으면 떨어진다.
/// </summary>
[TestClass]
public sealed class OnlyInCiTests
{
    /// <summary>건너뛴 시험이 출력에 남기는 까닭.</summary>
    public const string Reason = "Runs only in CI: it starts programs that never end or use up the memory. To run it here, set the environment variable CI to true.";

    const string MarkVariable = "PROOFMARK_TEST_ONLY_IN_CI_MARK";

    /// <summary>MSTest의 CICondition이 CI로 알아보는 환경 변수.</summary>
    static readonly string[] Signs = ["CI", "TF_BUILD", "GITHUB_ACTIONS", "APPVEYOR", "TRAVIS", "CIRCLECI", "CODEBUILD_BUILD_ID", "AWS_REGION", "BUILD_ID", "BUILD_URL", "PROJECT_ID", "TEAMCITY_VERSION", "JB_SPACE_API_URL"];

    /// <summary>표시한 시험 하나. 돌았으면 받은 자리에 파일을 남긴다. 여느 실행에서는 아무 일도 하지 않는다.</summary>
    [TestMethod]
    [CICondition(ConditionMode.Include, IgnoreMessage = Reason)]
    public void Marked()
    {
        if (Environment.GetEnvironmentVariable(MarkVariable) is { Length: > 0 } mark) File.WriteAllText(mark, "");
    }

    [TestMethod]
    [DataRow("CI")]
    [DataRow("GITHUB_ACTIONS")]
    public void A_marked_test_runs_in_CI(string sign)
    {
        var environment = Outside();
        environment[sign] = "true";
        var (ran, output) = RunMarked(environment);
        Assert.IsTrue(ran, output);
    }

    [TestMethod]
    public void A_marked_test_is_skipped_elsewhere_and_says_why()
    {
        var (ran, output) = RunMarked(Outside());
        Assert.IsFalse(ran, output);
        Assert.Contains(Reason, output);
    }

    /// <summary>GitHub의 컴퓨터에서, 있는 환경 변수 그대로 돈다. GitHub인지는 CICondition이 보지 않는 변수로 안다.</summary>
    [TestMethod]
    public void GitHub_runs_the_marked_tests()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_RUN_ID")) && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("RUNNER_OS"))) Assert.Inconclusive("This is not a computer of GitHub Actions.");
        var (ran, output) = RunMarked([]);
        Assert.IsTrue(ran, "GitHub skips the tests marked with CICondition.\n" + output);
    }

    static Dictionary<string, string?> Outside() => Signs.ToDictionary(sign => sign, string? (_) => null, StringComparer.Ordinal);

    static (bool Ran, string Output) RunMarked(Dictionary<string, string?> environment)
    {
        var folder = Harness.NewDirectory();
        try
        {
            var mark = Path.Combine(folder.FullName, "mark");
            environment[MarkVariable] = mark;
            var (_, stdout, stderr) = Harness.Process("dotnet", ["exec", typeof(OnlyInCiTests).Assembly.Location, "--filter", $"FullyQualifiedName={typeof(OnlyInCiTests).FullName}.{nameof(Marked)}",
                "--results-directory", Path.Combine(folder.FullName, "results")], environment);
            return (File.Exists(mark), Encoding.UTF8.GetString(stdout) + stderr);
        }
        finally
        {
            Harness.Delete(folder);
        }
    }
}
