using Proofmark.Cli.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// `crit:flow.thin-verdict`의 세 사례(정의 3, #226). 엔진 stub을 하나라도 거부하지 못하고 통과한 property는 '증명 아님'(2), 검사를 한 번도 하지 않은
/// property는 거부(1), 엔진 stub을 모두 단언으로 거부하고 통과한 property는 '증명됨'(0). 사례마다 리포트의 판정과 종료 코드를 함께 본다.
/// 증명 사례와 증명 아님 사례는 엔진이 제품 IL에서 만든 stub(<see cref="Build.RunStubsInto"/>)을 쓴다. 정의의 넷째 사례(약화한 property)는 이 장비에 두지 않는다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ThreeCaseTests
{
    /// <summary>
    /// 이 본문은 Product.Allow가 참일 때만 사례를 검사한다. Allow가 거짓인 구현에서는 모든 사례가 버려져 검사 0회가 되고, Allow가 참인 사람 stub에서는
    /// 단언이 거부한다.
    /// </summary>
    const string GuardedBody = """
        d =>
            {
                var x = d.Draw(Gen.Int(1, 100).Where(_ => Product.Allow));
                Assert.AreEqual(x + 1, Product.Add(x, 1));
            }
        """;

    /// <summary>기본값 0과 -1에서도 통과하는 property: 합은 200을 넘지 않는다. 엔진 stub 어느 것도 이것을 어기지 않는다.</summary>
    const string BoundedBody = """
        d =>
            {
                var a = d.Draw(Gen.Int(0, 100));
                var b = d.Draw(Gen.Int(0, 100));
                Assert.IsTrue(Product.Add(a, b) <= 200);
            }
        """;

    const string EmptyBody = "d => d.Draw(Gen.Int(0, 9).Where(_ => false))";

    /// <summary>
    /// 사례 1. 구현에서 통과하지만 엔진 stub도 거부하지 못하는 property. 판정은 증명 아님, 종료 코드는 2이고, 리포트는 거부하지 못한 stub을 이름과
    /// 그 빌드의 variant로 싣는다.
    /// </summary>
    [TestMethod]
    public void Pass_that_rejects_no_engine_stub_is_not_proven_and_exits_2() => WithRepository((results, _) =>
    {
        using var build = Of(Impl, (SumId, BoundedBody));
        Pass(build, results);
        var stubs = build.RunStubsInto(results.FullName);
        var variant = VariantOf(results.FullName, build);

        var run = Report(results.FullName);

        Assert.IsNotEmpty(stubs, "Precondition: the engine made stubs from a product with an int method.");
        Assert.AreEqual(NotProven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual((0, stubs.Count), run.StubsOf(SumId), run.Stdout);
        CollectionAssert.AreEqual(stubs.Select(s => (s.Name, (string?)variant)).ToList(), run.NotRejectedOf(SumId), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>사례 1의 다른 얼굴: 구현만 돌리고 stub을 하나도 적지 않으면 stub 0개 가운데 0개를 거부한 것이라 증명 아님이고 2다.</summary>
    [TestMethod]
    public void Pass_without_any_stub_is_not_proven_and_exits_2() => WithRepository((results, project) =>
    {
        using var green = Of(Impl, (SumId, SumBody));

        var run = Green(green, results, project);

        Assert.AreEqual(NotProven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual((0, 0), run.StubsOf(SumId), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>사례 2. 모든 사례가 Where로 버려진 property는 증거가 전혀 없다. 테스트가 실패하고, 리포트는 거부, 종료 코드는 1이다.</summary>
    [TestMethod]
    public void Property_that_checks_no_case_is_rejected_and_exits_1() => WithRepository((results, project) =>
    {
        using var build = Of(Impl + "\n    public static bool Allow => false;", (SumId, GuardedBody));

        var outcome = build.RunInto(results.FullName)[SumId];
        build.RunStubsInto(results.FullName);
        var run = Report(results.FullName);

        Assert.IsInstanceOfType<PropertyFailedException>(outcome, "A property that checked no case must fail the test.");
        Assert.AreEqual(Rejected, run.Verdict(SumId), run.Stdout);
        Assert.IsFalse(run.Entry(SumId).TryGetProperty("stubs", out _), "Only a passing entry carries stubs.\n" + run.Stdout);
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 사례 3. 구현에서 통과하고, 엔진이 제품 IL에서 만든 stub을 모두 단언으로 거부하면 판정은 증명됨, 종료 코드는 0이다. 리포트는 거부한 수와
    /// 전체 수를 싣고, 거부하지 못한 stub이 없으므로 notRejected를 싣지 않는다.
    /// </summary>
    [TestMethod]
    public void Pass_that_rejects_every_engine_stub_is_proven_and_exits_0() => WithRepository((results, project) =>
    {
        using var build = Of(Impl, (SumId, SumBody));
        Pass(build, results);
        var stubs = build.RunStubsInto(results.FullName);

        var run = Report(results.FullName);

        Assert.IsNotEmpty(stubs, "Precondition: the engine made stubs from a product with an int method.");
        Assert.AreEqual(Proven, run.Verdict(SumId), run.Stdout + run.Stderr);
        Assert.AreEqual((stubs.Count, stubs.Count), run.StubsOf(SumId), run.Stdout);
        Assert.IsFalse(run.Entry(SumId).TryGetProperty("notRejected", out _), run.Stdout);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    });

    /// <summary>검사 0회는 stub을 모두 거부했어도 거부다. stub의 거부는 이번 구현 실행의 증거를 대신하지 못한다.</summary>
    [TestMethod]
    public void Rejection_wins_over_rejected_stubs() => WithRepository((results, _) =>
    {
        const string Allow = "\n    public static bool Allow => true;";
        using var rejected = Of(Impl + "\n    public static bool Allow => false;", (SumId, GuardedBody));
        Assert.IsInstanceOfType<PropertyFailedException>(rejected.RunInto(results.FullName)[SumId]);
        foreach (var (stub, outcomes) in RunStubs(rejected, results, [("default", Stub + Allow), ("negative", Minus + Allow)]))
            Assert.IsInstanceOfType<AssertFailedException>((outcomes[SumId] as PropertyFailedException)?.InnerException, $"Precondition: an assertion rejects the stub {stub}.\n{outcomes[SumId]}");

        var run = Report(results.FullName);

        Assert.AreEqual(Rejected, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 커밋된 옛 red 기록(.proofmark/red/)은 증거가 아니다. 구현만 돌린 판정은 기록이 있어도 증명 아님이고, 리포트에 "red"가 없다. --record를 주어도
    /// 아무것도 쓰지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("", DisplayName = "read only")]
    [DataRow(Record, DisplayName = "--record")]
    public void Committed_red_record_proves_nothing(string flags) => WithRepository((results, project) =>
    {
        var red = Directory.CreateDirectory(Path.Combine(project.FullName, ".proofmark", "red"));
        var record = Path.Combine(red.FullName, SumId + ".json");
        File.WriteAllText(record, $$"""{"format":1,"id":"{{SumId}}","body":"sha256:00","replay":"token","retrofit":false}""");
        var before = File.ReadAllBytes(record);
        using var green = Of(Impl, (SumId, SumBody));

        var run = Green(green, results, project, flags.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.AreEqual(NotProven, run.Verdict(SumId), run.Stdout);
        Assert.IsFalse(run.Entry(SumId).TryGetProperty("red", out _), run.Stdout);
        Assert.AreEqual((0, 0), run.StubsOf(SumId), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(record));
        Assert.HasCount(1, Directory.GetFileSystemEntries(project.FullName, "*", SearchOption.AllDirectories).Where(File.Exists), "The judgement wrote into the project.");
    });

    /// <summary>
    /// 세 사례가 한 리포트에 함께 있으면 property마다 제 판정을 받는다. 거부는 실패이므로 1이 남은 작업(2)보다 앞서고, 거부를 빼면
    /// 증명 아님 하나가 0을 2로 만든다. stub은 엔진이 만든 것이다.
    /// </summary>
    [TestMethod]
    public void One_report_keeps_each_verdict_and_the_worst_exit_code() => WithRepository((results, _) =>
    {
        const string Unproven = "Sample.Verdict.Unproven";
        const string Empty = "Sample.Verdict.Empty";

        using var all = Of(Impl, (SumId, SumBody), (Unproven, BoundedBody), (Empty, EmptyBody));
        all.RunInto(results.FullName);
        all.RunStubsInto(results.FullName);
        var withRejection = Report(results.FullName);
        using var some = Of(Impl, (SumId, SumBody), (Unproven, BoundedBody));
        Pass(some, results);
        some.RunStubsInto(results.FullName);
        var withoutRejection = Report(results.FullName);

        Assert.AreEqual(Proven, withRejection.Verdict(SumId), withRejection.Stdout);
        Assert.AreEqual(NotProven, withRejection.Verdict(Unproven));
        Assert.AreEqual(Rejected, withRejection.Verdict(Empty));
        Assert.AreEqual(1, withRejection.ExitCode);
        Assert.AreEqual(Proven, withoutRejection.Verdict(SumId), withoutRejection.Stdout);
        Assert.AreEqual(NotProven, withoutRejection.Verdict(Unproven));
        Assert.AreEqual(2, withoutRejection.ExitCode);
    });

    /// <summary>
    /// 따로 띄운 CLI도 세 사례를 같은 종료 코드로 알린다. CI는 이 프로세스의 종료 코드로 막는다. Q507(수정): report는 봉인한 세션만 다시 판정하고 0을 내지
    /// 않으므로, 작업대의 세션을 봉인한 뒤 stub을 모두 거부한 사례도 2다. 0은 proofmark test 한 번만 낸다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void CLI_process_exits_with_the_code_of_each_case()
    {
        foreach (var (name, body, expected) in ((string, string, int)[])
                 [
                     ("pass that rejects no stub", BoundedBody, 2),
                     ("no case checked", EmptyBody, 1),
                     ("every stub rejected", SumBody, 2),
                 ])
        {
            WithRepository((results, _) =>
            {
                using var build = Of(Impl, (SumId, body));
                build.RunInto(results.FullName);
                build.RunStubsInto(results.FullName);

                Seal(results.FullName, SessionOf(results.FullName));
                var (exitCode, stdout, stderr) = CliProcess(["report", "--results", results.FullName, "--session", SessionOf(results.FullName)]);

                Assert.AreEqual(expected, exitCode, $"{name}: {System.Text.Encoding.UTF8.GetString(stdout)}\n{stderr}");
            });
        }
    }
}
