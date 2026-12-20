using Proofmark.Cli.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// `crit:flow.thin-verdict`의 세 사례(정의 버전 2). 유효한 red 기록 없이 통과한 property는 '증명 아님'(2), 검사를 한 번도 하지 않은
/// property는 거부(1), red 다음 green이면 '증명됨'(0). 사례마다 리포트의 판정과 report의 종료 코드를 함께 본다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ThreeCaseTests
{
    /// <summary>
    /// 이 본문은 Product.Allow가 참일 때만 사례를 검사한다. stub(Allow 참, Add가 0)에서는 단언으로 반증되고, 구현(Allow 거짓)에서는 모든
    /// 사례가 버려져 검사 0회가 된다. 두 빌드의 본문이 같으므로 red 기록은 유효하다.
    /// </summary>
    const string GuardedBody = """
        d =>
            {
                var x = d.Draw(Gen.Int(1, 100).Where(_ => Product.Allow));
                Assert.AreEqual(x + 1, Product.Add(x, 1));
            }
        """;

    /// <summary>사례 1. 구현을 먼저 쓰고 property를 붙이면 테스트는 통과하지만 red 기록이 없다. 판정은 증명 아님, 종료 코드는 2다.</summary>
    [TestMethod]
    public void Pass_without_a_red_record_is_not_proven_and_exits_2() => WithRepository((results, project) =>
    {
        using var green = Of(Impl, (SumId, SumBody));

        var run = Green(green, results, project);

        Assert.AreEqual(NotProven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual("missing", run.RedOf(SumId), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>사례 2. 모든 사례가 Where로 버려진 property는 증거가 전혀 없다. 테스트가 실패하고, 리포트는 거부, 종료 코드는 1이다.</summary>
    [TestMethod]
    public void Property_that_checks_no_case_is_rejected_and_exits_1() => WithRepository((results, project) =>
    {
        using var build = Of(Impl + "\n    public static bool Allow => false;", (SumId, GuardedBody));

        var outcome = build.RunInto(results.FullName)[SumId];
        var run = Report(results.FullName, project.FullName, Record);

        Assert.IsInstanceOfType<PropertyFailedException>(outcome, "A property that checked no case must fail the test.");
        Assert.AreEqual(Rejected, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
        Assert.IsEmpty(RecordFiles(project), "A rejection is no refutation by an assertion, so it writes no red record.");
    });

    /// <summary>
    /// 사례 3. 구현 전의 stub에서 단언이 반증하고(red), report가 그 red 기록을 테스트 프로젝트에 쓴다. 구현한 뒤 같은 본문이 통과하면(green)
    /// 판정은 증명됨, 종료 코드는 0이다.
    /// </summary>
    [TestMethod]
    public void Red_then_green_is_proven_and_exits_0() => WithRepository((results, project) =>
    {
        using var red = Of(Stub, (SumId, SumBody));
        var failure = Red(red, results, project)[SumId];
        Assert.IsInstanceOfType<AssertFailedException>(failure.InnerException, "Precondition: an assertion refuted the stub.");
        Assert.IsTrue(Records(project).ContainsKey(SumId), "The red run wrote no red record.");

        using var green = Of(Impl, (SumId, SumBody));
        var run = Green(green, results, project);

        Assert.AreEqual(Proven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual("recorded", run.RedOf(SumId), run.Stdout);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    });

    /// <summary>검사 0회는 유효한 red 기록이 있어도 거부다. 기록은 과거의 반증일 뿐, 이번 실행에 증거가 없다.</summary>
    [TestMethod]
    public void Rejection_wins_over_a_valid_red_record() => WithRepository((results, project) =>
    {
        using var red = Of(Stub + "\n    public static bool Allow => true;", (SumId, GuardedBody));
        Red(red, results, project);
        Assert.IsTrue(Records(project).ContainsKey(SumId), "Precondition: the stub run wrote a red record.");

        using var rejected = Of(Impl + "\n    public static bool Allow => false;", (SumId, GuardedBody));
        Assert.IsInstanceOfType<PropertyFailedException>(rejected.RunInto(results.FullName)[SumId]);
        var run = Report(results.FullName, project.FullName);

        Assert.AreEqual(Rejected, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 세 사례가 한 리포트에 함께 있으면 property마다 제 판정을 받는다. 거부는 실패이므로 1이 남은 작업(2)보다 앞서고, 거부를 빼면
    /// 증명 아님 하나가 0을 2로 만든다.
    /// </summary>
    [TestMethod]
    public void One_report_keeps_each_verdict_and_the_worst_exit_code() => WithRepository((results, project) =>
    {
        const string Unproven = "Sample.Verdict.Unproven";
        const string Empty = "Sample.Verdict.Empty";
        const string EmptyBody = "d => d.Draw(Gen.Int(0, 9).Where(_ => false))";
        using (var red = Of(Stub, (SumId, SumBody)))
            Red(red, results, project);

        using var all = Of(Impl, (SumId, SumBody), (Unproven, PassingBody), (Empty, EmptyBody));
        all.RunInto(results.FullName);
        var withRejection = Report(results.FullName, project.FullName);
        using var some = Of(Impl, (SumId, SumBody), (Unproven, PassingBody));
        some.RunInto(results.FullName);
        var withoutRejection = Report(results.FullName, project.FullName);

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
    /// 않으므로, 작업대의 세션을 봉인한 뒤 red 다음 green도 2다. 0은 proofmark test 한 번만 낸다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void CLI_process_exits_with_the_code_of_each_case()
    {
        foreach (var (name, product, body, red, expected) in ((string, string, string, bool, int)[])
                 [
                     ("pass without red", Impl, SumBody, false, 2),
                     ("no case checked", Impl, "d => d.Draw(Gen.Int(0, 9).Where(_ => false))", false, 1),
                     ("red then green", Impl, SumBody, true, 2),
                 ])
        {
            WithRepository((results, project) =>
            {
                if (red)
                {
                    using var stub = Of(Stub, (SumId, body));
                    Red(stub, results, project);
                }

                using var build = Of(product, (SumId, body));
                build.RunInto(results.FullName);

                Seal(results.FullName, SessionOf(results.FullName));
                var (exitCode, stdout, stderr) = CliProcess(["report", "--results", results.FullName, "--project", project.FullName, "--session", SessionOf(results.FullName)]);

                Assert.AreEqual(expected, exitCode, $"{name}: {System.Text.Encoding.UTF8.GetString(stdout)}\n{stderr}");
            });
        }
    }

    /// <summary>stub의 기본값 0에서도 통과하는 property: 합은 음수가 아니다. 0을 돌려주는 stub은 이것을 어기지 않으므로 red가 나지 않는다.</summary>
    const string NonNegativeBody = """
        d =>
            {
                var a = d.Draw(Gen.Int(0, 100));
                var b = d.Draw(Gen.Int(0, 100));
                Assert.IsTrue(Product.Add(a, b) >= 0);
            }
        """;

    /// <summary>음수를 돌려주는 stub. <see cref="NonNegativeBody"/>를 어긴다.</summary>
    const string NegativeStub = "public static int Add(int a, int b) => -1;";

    /// <summary>
    /// Q410: 통과했지만 red 기록이 없는(missing) property가 있으면 report는 표준 오류에 한 줄로 알린다. stub에서 통과했다면 그 property를 어기는
    /// stub으로 다시 red를 얻어 --record로 적으라고. 낱말은 고정하지 않고, 어긴다(violate)나 깨뜨린다(break)는 말과 --record가 한 줄에 있는지 본다.
    /// </summary>
    static List<string> StubHints(CliRun run) =>
        [.. run.Stderr.Split('\n').Where(line => line.Contains("--record", StringComparison.Ordinal)
            && (line.Contains("violat", StringComparison.OrdinalIgnoreCase) || line.Contains("break", StringComparison.OrdinalIgnoreCase)))];

    /// <summary>알림은 표준 오류에만 있다. 리포트(표준 출력)의 항목은 판정과 red 상태뿐이다.</summary>
    static void AssertReportUntouched(CliRun run, string id, string red)
    {
        Assert.AreEqual(NotProven, run.Verdict(id), run.Stdout);
        Assert.AreEqual(red, run.RedOf(id), run.Stdout);
        CollectionAssert.AreEquivalent((string[])["id", "verdict", "red"], run.Entry(id).EnumerateObject().Select(p => p.Name).ToList(), run.Stdout);
        Assert.IsFalse(run.Stdout.Contains("violat", StringComparison.OrdinalIgnoreCase) || run.Stdout.Contains("break", StringComparison.OrdinalIgnoreCase), run.Stdout);
    }

    /// <summary>
    /// 메인 에이전트가 실제 프로젝트에서 확인한 흐름(Q410). stub 0에서 A(덧셈)는 red, B(음수 아님)는 통과해 missing이고 알림이 나온다.
    /// 알림대로 B를 어기는 stub -1로 다시 돌려 --record하면 B도 red를 얻고, 구현한 뒤에는 둘 다 증명됨, 종료 코드 0이다. 판정과 종료 코드는
    /// 알림 때문에 바뀌지 않는다.
    /// </summary>
    [TestMethod]
    public void Pass_on_the_stub_hints_at_a_stub_that_violates_the_property() => WithRepository((results, project) =>
    {
        using (var zero = Of(Stub, (SumId, SumBody), (OtherId, NonNegativeBody)))
        {
            var outcomes = zero.RunInto(results.FullName);
            Assert.IsInstanceOfType<PropertyFailedException>(outcomes[SumId], "Precondition: the stub 0 refutes the sum.");
            Assert.IsNull(outcomes[OtherId], "Precondition: the stub 0 does not violate the non-negative property.");
            var run = Report(results.FullName, project.FullName, Record);

            Assert.AreEqual(1, run.ExitCode, run.Stderr);
            AssertReportUntouched(run, OtherId, "missing");
            Assert.HasCount(1, StubHints(run), "One line should hint at a stub that violates the property and --record.\n" + run.Stderr);
        }

        using (var negative = Of(NegativeStub, (SumId, SumBody), (OtherId, NonNegativeBody)))
        {
            var outcomes = negative.RunInto(results.FullName);
            Assert.IsInstanceOfType<PropertyFailedException>(outcomes[OtherId], "Precondition: the stub -1 violates the non-negative property.");
            var run = Report(results.FullName, project.FullName, Record);

            Assert.AreEqual(1, run.ExitCode, run.Stderr);
            Assert.IsEmpty(StubHints(run), "No entry is missing, so there is nothing to hint.\n" + run.Stderr);
        }

        using var green = Of(Impl, (SumId, SumBody), (OtherId, NonNegativeBody));
        var proven = Green(green, results, project);

        Assert.AreEqual(Proven, proven.Verdict(SumId), proven.Stdout);
        Assert.AreEqual(Proven, proven.Verdict(OtherId), proven.Stdout);
        Assert.AreEqual(0, proven.ExitCode, proven.Stderr);
        Assert.IsEmpty(StubHints(proven), proven.Stderr);
    });

    /// <summary>red 없이 통과한 property를 CI처럼 읽기만 하는 report도 알린다. 판정은 증명 아님, 종료 코드 2 그대로다.</summary>
    [TestMethod]
    public void Read_only_report_with_a_missing_red_hints_once_and_still_exits_2() => WithRepository((results, project) =>
    {
        using var green = Of(Impl, (SumId, SumBody), (OtherId, NonNegativeBody));
        var run = Green(green, results, project);

        Assert.AreEqual(2, run.ExitCode, run.Stderr);
        AssertReportUntouched(run, SumId, "missing");
        AssertReportUntouched(run, OtherId, "missing");
        Assert.HasCount(1, StubHints(run), "Two missing entries still give one hint line.\n" + run.Stderr);
    });

    /// <summary>본문을 바꿔 기록이 낡은(outdated) property만 있으면 missing이 아니므로 stub 알림을 내지 않는다.</summary>
    [TestMethod]
    public void Outdated_red_alone_gives_no_stub_hint() => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            Red(red, results, project);
        using var changed = Of(Impl, (SumId, SumBody.Replace("Gen.Int(1, 100)", "Gen.Int(1, 1)", StringComparison.Ordinal)));
        var run = Green(changed, results, project);

        Assert.AreEqual(2, run.ExitCode, run.Stderr);
        AssertReportUntouched(run, SumId, "outdated");
        Assert.IsEmpty(StubHints(run), run.Stderr);
    });
}
