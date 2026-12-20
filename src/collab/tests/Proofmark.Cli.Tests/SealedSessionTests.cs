using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// Q507(수정): 증명됨과 종료 코드 0은 proofmark test 한 번만 낸다. 그 호출은 새 값으로 세션을 열고, dotnet test를 돌리고, 세션을 봉인하고, 판정한다.
/// <list type="bullet">
/// <item>report --session은 proofmark test가 열고 봉인한 세션만 판정한다. 봉인 없는 세션(손으로 정한 값, 봉인하기 전에 끊긴 호출)은 사용법 오류(64)로
/// 거절하고 <c>proofmark test -- &lt;dotnet test arguments&gt;</c>를 알린다.</item>
/// <item>봉인한 세션을 다시 판정하면 판정을 보이고 --record로 red를 쓸 수 있지만, 증명됨을 말하지 않고 0으로 끝나지 않는다. 많아야 2이고, 표준 오류의 한 줄이
/// proofmark test만 증명한다고 알린다.</item>
/// <item>엔진은 봉인한 세션에 결과를 더하지 않는다. 그 값으로 돈 실행은 크게 실패한다. 조용히 버리지도, 통과하지도 않는다.</item>
/// </list>
/// 작업대는 세션을 손으로 정하므로 <see cref="Harness.Seal"/>로 봉인하고 <see cref="Harness.Judge"/>로 proofmark test의 판정을 받는다. 실제 프로세스로 보는
/// 경우(고친 뒤 다시 판정, 봉인 전에 끊긴 호출)는 <see cref="ReusedSessionTests"/>에 있다.
/// 초안 밖 가정: 다시 판정할 때 증명됨 대신 무엇을 보일지는 정하지 않는다(증명됨이 아니기만 하면 된다). 안내 줄은 "proofmark test"와 "prov"(prove,
/// proven, proof)를 함께 담는다. 거절의 표준 오류는 <c>proofmark test -- &lt;dotnet test arguments&gt;</c>를 글자 그대로 담는다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class SealedSessionTests
{
    const string Sum = "Sample.Sealed.Sum";
    const string Stub = "0";
    const string Impl = "a + b";
    const string SumBody = "d => { var a = d.Draw(Gen.Int(1, 100)); var b = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(a + b, Order.Add(a, b)); }";

    /// <summary>손으로 정한 세션.</summary>
    const string HandMade = "hand-made 1";

    /// <summary>거절이 알리는 명령.</summary>
    const string ProvingCommand = "proofmark test -- <dotnet test arguments>";

    /// <summary>
    /// 손으로 정한 세션은 봉인이 없다. 결과 폴더에 그 세션의 통과와 실패가 있어도 report --session은 판정하지 않는다. 64이고 리포트를 쓰지 않으며,
    /// --record여도 red 기록을 쓰지 않는다. 표준 오류는 증명하는 명령을 알린다.
    /// </summary>
    [TestMethod]
    [DataRow("plain", DisplayName = "report --session")]
    [DataRow("--project", DisplayName = "report --session --project")]
    [DataRow("--record", DisplayName = "report --session --project --record")]
    [DataRow("--no-gates", DisplayName = "report --session --no-gates")]
    public void Session_without_a_seal_is_refused_with_the_command_that_proves(string variant) => InRepository((results, project) =>
    {
        using var green = Product(Impl);
        WithVariable(SessionVariable, HandMade, () => Assert.IsNull(green.RunInto(results)[Sum], "Precondition: the implementation passes."));
        var fresh = Directory.CreateTempSubdirectory("proofmark-project-");
        try
        {
            using var failing = Product(Stub);
            WithVariable(SessionVariable, HandMade, () => failing.RunInto(results));
            string[] flags = variant switch
            {
                "plain" => [],
                "--project" => ["--project", project],
                "--record" => ["--project", fresh.FullName, "--record"],
                _ => ["--no-gates"],
            };

            var run = RunCli(["report", "--results", results, "--session", HandMade, .. flags]);

            Assert.AreEqual(64, run.ExitCode, run.Stdout + run.Stderr);
            Assert.AreEqual(string.Empty, run.Stdout, "A refused session gets no report.");
            StringAssert.Contains(run.Stderr, ProvingCommand, "The refusal names the command that proves.");
            Assert.IsEmpty(fresh.GetFileSystemInfos(), "A refused session writes no red record.");
        }
        finally
        {
            Delete(fresh);
        }
    });

    /// <summary>
    /// 봉인한 세션을 다시 판정한다. proofmark test의 판정은 증명됨이고 0이었다. report --session은 같은 결과를 보이지만 증명됨이 아니고 2이며, 한 줄이
    /// proofmark test만 증명한다고 알린다. 실패가 있는 세션은 다시 판정해도 실패이고 1이다(많아야 2).
    /// </summary>
    [TestMethod]
    public void Sealed_session_judged_again_shows_the_verdicts_but_never_proves() => InRepository((results, project) =>
    {
        RecordRed(Product(Stub), results, project);
        using (var green = Product(Impl))
            Assert.IsNull(green.RunInto(results)[Sum], "Precondition: the implementation passes.");
        var session = SessionOf(results);
        var first = Report(results, project);
        Assert.AreEqual(Proven, first.Verdict(Sum), "Precondition: proofmark test's own judgement proves.\n" + first.Stdout + first.Stderr);
        Assert.AreEqual(0, first.ExitCode, first.Stderr);
        Seal(results, session);

        var again = RunCli("report", "--results", results, "--session", session, "--project", project);

        Assert.AreEqual(session, again.Root.GetProperty("session").GetString(), again.Stdout + again.Stderr);
        CollectionAssert.AreEqual((string[])[Sum], again.Ids, again.Stdout);
        AssertNothingProven(again);
        Assert.AreEqual(2, again.ExitCode, again.Stderr);
        AssertOnlyTestProves(again);

        using (var failing = Product(Stub))
            failing.RunInto(results);
        var failed = SessionOf(results);
        Assert.AreNotEqual(session, failed, "Precondition: the failing run is a new session.");
        Seal(results, failed);

        var failedAgain = RunCli("report", "--results", results, "--session", failed, "--project", project);

        Assert.AreEqual("failed", failedAgain.Verdict(Sum), failedAgain.Stdout + failedAgain.Stderr);
        Assert.AreEqual(1, failedAgain.ExitCode, failedAgain.Stderr);
        AssertOnlyTestProves(failedAgain);
    });

    /// <summary>
    /// 다시 판정하는 쓸모: proofmark test에서 --record를 잊었다. 봉인한 세션을 --record로 다시 판정하면 그 실패에서 red 기록을 쓴다(다시 돌리지 않는다).
    /// 그 뒤 구현한 실행의 판정은 증명됨이고 0이다.
    /// </summary>
    [TestMethod]
    public void Judging_a_sealed_session_again_records_the_reds_it_missed() => InRepository((results, project) =>
    {
        using (var stub = Product(Stub))
            Assert.IsInstanceOfType<PropertyFailedException>(stub.RunInto(results)[Sum], "Precondition: the stub refutes the property.");
        var session = SessionOf(results);
        var first = Report(results, project);
        Assert.AreEqual(1, first.ExitCode, first.Stderr);
        Assert.IsFalse(Directory.Exists(Path.Combine(project, ".proofmark")), "Precondition: the run without --record wrote no record.");
        Seal(results, session);

        var again = RunCli("report", "--results", results, "--session", session, "--project", project, "--record");

        Assert.AreEqual("failed", again.Verdict(Sum), again.Stdout + again.Stderr);
        Assert.AreEqual(1, again.ExitCode, again.Stderr);
        Assert.HasCount(1, Directory.GetFiles(Path.Combine(project, ".proofmark", "red")), "Judging again with --record writes the red it missed.\n" + again.Stderr);

        using (var green = Product(Impl))
            Assert.IsNull(green.RunInto(results)[Sum], "Precondition: the implementation passes.");
        var proven = Report(results, project);

        Assert.AreEqual(Proven, proven.Verdict(Sum), proven.Stdout + proven.Stderr);
        Assert.AreEqual(0, proven.ExitCode, proven.Stderr);
    });

    /// <summary>
    /// 봉인한 세션의 값으로 다시 돌린다(같은 빌드의 새 프로세스). 엔진은 결과를 더하지 않고 property는 크게 실패한다. 통과하지도, 조용히 넘어가지도 않는다.
    /// 결과 폴더는 바이트까지 그대로다. 통과할 property와 실패할 property 모두 그렇다.
    /// </summary>
    [TestMethod]
    [DataRow(Impl, DisplayName = "a property that would pass")]
    [DataRow(Stub, DisplayName = "a property that would fail")]
    public void Run_with_the_value_of_a_sealed_session_fails_and_adds_nothing(string product) => InRepository((results, _) =>
    {
        using var build = Product(product);
        WithVariable(SessionVariable, HandMade, () => build.RunInto(results));
        Seal(results, HandMade);
        var before = Snapshot(results);
        using var rerun = build.Rerun();

        Exception? outcome = null;
        WithVariable(SessionVariable, HandMade, () => outcome = rerun.RunInto(results)[Sum]);

        Assert.IsNotNull(outcome, "A run with the value of a sealed session must fail loudly, not pass.");
        CollectionAssert.AreEqual(before, Snapshot(results), "The engine added results to a sealed session.");
    });

    static void AssertNothingProven(CliRun run)
    {
        foreach (var id in run.Ids) Assert.AreNotEqual(Proven, run.Verdict(id), "Judging a sealed session again never proves.\n" + run.Stdout);
        Assert.IsFalse(run.Stdout.Contains("\"" + Proven + "\"", StringComparison.Ordinal), run.Stdout);
    }

    static void AssertOnlyTestProves(CliRun run)
    {
        var lines = run.Stderr.Split('\n').Where(line => line.Contains("proofmark test", StringComparison.Ordinal)
            && line.Contains("prov", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.IsNotEmpty(lines, "One line says that only proofmark test proves.\n" + run.Stderr);
    }

    /// <summary>폴더의 파일 이름과 바이트, 이름 순.</summary>
    static List<string> Snapshot(string folder) =>
        [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(path => Path.GetRelativePath(folder, path) + " " + Convert.ToHexString(File.ReadAllBytes(path)))];

    /// <summary>stub에서 red를 얻고 기록한다. 작업대의 판정이 세션을 닫으므로 다음 실행은 새 세션이다.</summary>
    static void RecordRed(Build stub, string results, string project)
    {
        using (stub)
        {
            Assert.IsInstanceOfType<PropertyFailedException>(stub.RunInto(results)[Sum], "Precondition: the stub refutes the property.");
            var run = Report(results, project, "--record");
            Assert.AreEqual(1, run.ExitCode, run.Stderr);
        }
    }

    /// <summary>제품(Order.Add)을 테스트 어셈블리 밖에 둔 빌드. 제품만 바꾸면 property의 코드 해시는 그대로라 red 기록이 이어진다.</summary>
    static Build Product(string add) =>
        Build.FromSource(
            [("/repo/tests/Props.cs", "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Built;\n\npublic static class Props\n{\n"
                + $"    [Proposition(Id = \"{Sum}\")]\n    public static void P0() => Prop.Check({SumBody});\n}}\n")],
            [Sum], product: [("/repo/src/Order.cs", $"namespace Built;\n\npublic static class Order\n{{\n    public static int Add(int a, int b) => {add};\n}}\n")]);

    static void InRepository(Action<string, string> action)
    {
        var results = NewDirectory();
        var project = Directory.CreateTempSubdirectory("proofmark-project-");
        try
        {
            action(results.FullName, project.FullName);
        }
        finally
        {
            Delete(results);
            Delete(project);
        }
    }
}
