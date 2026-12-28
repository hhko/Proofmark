using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// 깨끗한 실행만 증거로 받는다(#80). CI는 실행마다 새 세션(PROOFMARK_SESSION)으로 테스트를 돌리고 report --session으로 그 세션의 결과만 판정하며,
/// 종료 코드 0만 받는다(Q439). red 기록은 개발자가 로컬에서 쓰고 커밋한다(`ADR 0023`). Q444: 로컬의 red도 세션 하나(proofmark test
/// --record가 여는 세션, 여기서는 작업대의 세션)로 얻고, 세션 없는 report는 판정하지 않는다(64).
/// Q442: Proofmark의 분석기(PMG011)가 돌 수 없는 빌드(RunAnalyzers=false, RunAnalyzersDuringBuild=false)의 결과는 증거가 아니다. report --session은
/// 그 결과를 세지 않는다.
/// 초안 밖 가정(#80): 분석기를 끈 빌드는 생성기가 빌드 속성(MSBuild의 CompilerVisibleProperty가 넘기는 build_property.RunAnalyzers,
/// build_property.RunAnalyzersDuringBuild)으로 알아본다. 값은 MSBuild처럼 대소문자를 가리지 않고 'false'일 때만 끈 것이다. 세지 않은 property는
/// not-run이고, report는 표준 오류에 그 속성 이름을 들어 까닭을 알린다. 표시는 어셈블리마다다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class CleanRunTests
{
    const string Session = "ci-1234-1";
    const string EarlierSession = "ci-1233-1";

    const string SessionFlag = "--session";

    /// <summary>CI의 green: 세션을 정하고 구현 빌드를 돌린다. 모두 통과해야 한다.</summary>
    static void GreenIn(string session, Build build, DirectoryInfo results) =>
        WithVariable(SessionVariable, session, () =>
        {
            foreach (var (id, outcome) in build.RunInto(results.FullName))
                Assert.IsNull(outcome, $"Precondition: {id} passes after the implementation: {outcome}");
        });

    /// <summary>red는 로컬에서 작업대의 세션으로 얻고 기록한다. 결과 폴더는 로컬의 것이고, CI의 green은 빈 결과 폴더에서 시작한다.</summary>
    static void LocalRed(Build build, DirectoryInfo project)
    {
        var local = NewDirectory();
        try
        {
            WithVariable(SessionVariable, Harness.Session, () => Red(build, local, project));
        }
        finally
        {
            Delete(local);
        }
    }

    /// <summary>Q439: red 다음 그 세션의 green은 report --session에서 증명됨이고 0이다. 다른 세션으로 보면 not-run이고 2다.</summary>
    [TestMethod]
    public void Green_of_the_session_is_proven_and_only_that_session_exits_0() => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            LocalRed(red, project);
        using var green = Of(Impl, (SumId, SumBody));
        GreenIn(Session, green, results);

        var same = Report(results.FullName, project.FullName, SessionFlag, Session);
        var other = Report(results.FullName, project.FullName, SessionFlag, EarlierSession);

        Assert.AreEqual(Proven, same.Verdict(SumId), same.Stdout + same.Stderr);
        Assert.AreEqual(0, same.ExitCode, same.Stderr);
        Assert.AreEqual(NotRun, other.Verdict(SumId), other.Stdout);
        Assert.AreEqual(2, other.ExitCode, other.Stderr);
    });

    /// <summary>
    /// 지난 세션의 green은 이번 세션의 증거가 아니다. 이번 세션에 테스트가 돌지 않았으면(빌드가 실패해 테스트 단계가 건너뛰어졌다 등) 남은 결과
    /// 폴더로도 0이 나오지 않는다.
    /// </summary>
    [TestMethod]
    public void Green_of_an_earlier_session_is_not_evidence() => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            LocalRed(red, project);
        using var green = Of(Impl, (SumId, SumBody));
        GreenIn(EarlierSession, green, results);

        var run = Report(results.FullName, project.FullName, SessionFlag, Session);

        Assert.AreEqual(NotRun, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// CI는 따로 띄운 CLI의 종료 코드로 막는다. Q507(수정): 0은 proofmark test 한 번만 낸다. report는 봉인한 세션만 다시 판정하고 0을 내지 않는다(2).
    /// 봉인 없는 세션과 세션 없는 report는 판정하지 않고 64다(Q444).
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void CLI_process_report_never_exits_0() => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            LocalRed(red, project);
        using var green = Of(Impl, (SumId, SumBody));
        GreenIn(Session, green, results);
        Seal(results.FullName, Session);

        foreach (var (name, flags, expected) in ((string, string[], int)[])
                 [
                     ("this session", [SessionFlag, Session], 2),
                     ("another session", [SessionFlag, EarlierSession], 64),
                     ("no session", [], 64),
                 ])
        {
            var (exitCode, stdout, stderr) = CliProcess(["report", "--results", results.FullName, "--project", project.FullName, .. flags],
                new Dictionary<string, string?> { [SessionVariable] = null });

            Assert.AreEqual(expected, exitCode, $"{name}: {System.Text.Encoding.UTF8.GetString(stdout)}\n{stderr}");
        }
    });

    /// <summary>report는 PROOFMARK_SESSION을 읽지 않는다. 증거로 받을 세션은 인자로만 준다. 변수만 있고 --session이 없으면 판정하지 않는다(Q444).</summary>
    [TestMethod]
    public void Report_reads_the_session_only_from_its_argument() => WithRepository((results, project) =>
    {
        using var green = Of(Impl, (SumId, SumBody));
        GreenIn(Session, green, results);

        CliRun run = null!;
        WithVariable(SessionVariable, Session, () => run = RunCli("report", "--results", results.FullName, "--project", project.FullName));

        Assert.AreEqual(64, run.ExitCode, run.Stdout + run.Stderr);
        Assert.AreEqual(string.Empty, run.Stdout);
    });

    /// <summary>
    /// 공격(#80): --record는 판정하는 세션의 실패에서만 red를 쓴다. 같은 빌드, 같은 실행이라도 지난 세션의 실패 결과가 폴더에 남아 있으면, 이번 세션에
    /// 돌지 않은 그 property의 red는 생기지 않는다. 그 실패는 이번 실행의 증거가 아니기 때문이다.
    /// </summary>
    [TestMethod]
    public void Record_writes_reds_only_from_the_session_it_judges() => WithRepository((results, project) =>
    {
        using var stub = Of(Stub, (SumId, SumBody), (OtherId, PassingBody));
        WithVariable(SessionVariable, EarlierSession, () =>
            Assert.IsInstanceOfType<PropertyFailedException>(stub.RunInto(results.FullName)[SumId], "Precondition: the stub fails the sum property."));
        WithVariable(SessionVariable, Session, () => stub.RunInto(results.FullName, [OtherId]));

        var run = Report(results.FullName, project.FullName, Record, SessionFlag, Session);

        Assert.AreEqual(NotRun, run.Verdict(SumId), run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
        Assert.HasCount(0, RecordFiles(project), "A failure of an earlier session is not a red of this one: " + string.Join(", ", RecordFiles(project).Select(f => f.Name)));
    });

    /// <summary>
    /// 공격(#80, Q444): 믿을 수 없는 red 기록을 알리는 안내는 다시 기록하는 명령으로 proofmark test --record를 든다. 세션 없는 report --record는 이제
    /// 판정하지 않으므로(64) 그 명령을 안내하면 막다른 길이다.
    /// </summary>
    [TestMethod]
    public void Untrusted_red_record_points_to_proofmark_test_record() => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            LocalRed(red, project);
        File.WriteAllText(RecordOf(project, SumId).File.FullName, "{");
        using var green = Of(Impl, (SumId, SumBody));
        GreenIn(Session, green, results);

        var run = Report(results.FullName, project.FullName, SessionFlag, Session);

        var line = run.Stderr.Split('\n').SingleOrDefault(l => l.Contains("cannot be trusted", StringComparison.Ordinal));
        Assert.IsNotNull(line, "Precondition: the broken record is reported.\n" + run.Stderr);
        StringAssert.Contains(line, "proofmark test --record");
        Assert.IsFalse(line.Contains("report --record", StringComparison.Ordinal), line);
    });

    // ---- Q442: 분석기를 끈 빌드 ----

    /// <summary>테스트 어셈블리만 빌드 속성으로 컴파일한다. 제품 어셈블리는 평소대로다.</summary>
    static Build OfWith(IReadOnlyDictionary<string, string> buildProperties, string product, string assemblyName, params (string Id, string Body)[] properties)
    {
        var members = new System.Text.StringBuilder();
        for (var i = 0; i < properties.Length; i++) members.Append(Member(i, properties[i].Id, properties[i].Body));
        return Build.FromSource([(Sample.DefaultPath, Props(members.ToString()))], [.. properties.Select(p => p.Id)], assemblyName, ProductFiles(product), buildProperties);
    }

    /// <summary>
    /// Q442: 분석기를 끈 빌드에서 나온 green은 red 기록이 맞아도 증명됨이 아니다. report --session은 그 결과를 세지 않으므로 not-run이고 2다.
    /// 표준 오류는 끈 속성의 이름을 알린다.
    /// </summary>
    [TestMethod]
    [DataRow("RunAnalyzers", "false")]
    [DataRow("RunAnalyzers", "False")]
    [DataRow("RunAnalyzersDuringBuild", "false")]
    [DataRow("RunAnalyzersDuringBuild", "FALSE")]
    public void Green_from_a_build_without_the_analyzer_is_not_evidence(string property, string value) => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            LocalRed(red, project);
        using var green = OfWith(new Dictionary<string, string> { [property] = value }, Impl, "Sample", (SumId, SumBody));
        GreenIn(Session, green, results);

        var run = Report(results.FullName, project.FullName, SessionFlag, Session);

        Assert.AreEqual(NotRun, run.Verdict(SumId), $"{property}={value}\n{run.Stdout}");
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
        StringAssert.Contains(run.Stderr, property, "The report should say which switch kept the analyzer from running.");
    });

    /// <summary>
    /// 분석기가 도는 빌드의 속성 값(MSBuild가 넘기는 빈 값 포함)은 증거를 막지 않는다. red 다음 green은 증명됨이고 0이다.
    /// CompilerVisibleProperty로 고른 속성이 정의되지 않았으면 MSBuild는 빈 값을 넘긴다.
    /// </summary>
    [TestMethod]
    [DataRow("RunAnalyzers", "true")]
    [DataRow("RunAnalyzers", "")]
    [DataRow("RunAnalyzersDuringBuild", "true")]
    [DataRow("RunAnalyzersDuringBuild", "")]
    public void Green_from_a_build_with_the_analyzer_is_evidence(string property, string value) => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            LocalRed(red, project);
        using var green = OfWith(new Dictionary<string, string> { [property] = value, ["RunAnalyzers" == property ? "RunAnalyzersDuringBuild" : "RunAnalyzers"] = "" },
            Impl, "Sample", (SumId, SumBody));
        GreenIn(Session, green, results);

        var run = Report(results.FullName, project.FullName, SessionFlag, Session);

        Assert.AreEqual(Proven, run.Verdict(SumId), $"{property}={value}\n{run.Stdout}\n{run.Stderr}");
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 표시는 어셈블리마다다. 한 결과 폴더에 분석기를 끈 어셈블리와 켠 어셈블리가 함께 쓰면, 끈 쪽의 property만 not-run이고 켠 쪽은 증명됨이다.
    /// 엔진의 등록부는 프로세스 전체에 하나이므로, 표시가 어셈블리를 넘어 번지면 켠 쪽도 not-run이 되고, 끈 쪽의 표시가 사라지면 끈 쪽이 증거가 된다.
    /// </summary>
    [TestMethod]
    public void Analyzer_switch_is_judged_per_assembly() => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody), (OtherId, SumBody)))
            LocalRed(red, project);
        using var off = OfWith(new Dictionary<string, string> { ["RunAnalyzers"] = "false" }, Impl, "Sample.Off.Tests", (OtherId, SumBody));
        using var on = OfWith(new Dictionary<string, string> { ["RunAnalyzers"] = "" }, Impl, "Sample.On.Tests", (SumId, SumBody));
        GreenIn(Session, off, results);
        GreenIn(Session, on, results);

        var run = Report(results.FullName, project.FullName, SessionFlag, Session);

        Assert.AreEqual(Proven, run.Verdict(SumId), run.Stdout + run.Stderr);
        Assert.AreEqual(NotRun, run.Verdict(OtherId), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });
}
