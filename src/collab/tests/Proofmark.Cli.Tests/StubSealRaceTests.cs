using System.Diagnostics;
using System.Reflection;
using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #214와 #226: 봉인과 stub 실행의 늦은 쓰기의 경쟁. stub 실행은 결과를 프로세스마다 한 파일에 한 줄씩 덧붙인다(<see cref="ResultFormat.StubResultsSuffix"/>). 앞의 stub 실행이 stub을
/// 거부했고 늦은 stub 실행은 통과할 때, 늦은 줄이 판정에서 빠지면 거부하지 못한 stub이 감춰져 틀린 증명됨이 된다. 그래서 봉인은 봉인 전에 들어간 stub 결과의 쓰기도 기다린다.
/// 결과 파일(구현 실행)의 같은 경쟁은 SealRaceTests가 본다. 이 파일은 그 모양을 따른다: 늦은 실행은 따로 띄운 프로세스(<see cref="Child_writes_a_late_stub_line"/>)이고, 엔진의 테스트 전용
/// 이음매(<c>Proofmark.OwnFile.Admitted</c>)로 줄 하나를 봉인 확인과 쓰기 사이에서 멈춘다. 순서가 시각의 운에 달리지 않는다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>stub 결과의 쓰기는 이음매를 결과 폴더와 stub 이름으로 부른다. 줄마다 한 번이고, 첫 줄은 시작했다는 기록, 둘째 줄은 결과다.</item>
/// <item>봉인을 기다리는 동안 새로 시작한 쓰기를 받을지 거부할지는 정하지 않는다.</item>
/// </list>
/// 환경 변수와 AppContext를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class StubSealRaceTests
{
    const string Id = "Sample.StubSealRace.Late";
    const string AssemblyName = "StubSealRace.Tests";
    const string FailsKey = "proofmark-stub-seal-race-fails";
    const string ChildVariable = "PROOFMARK_TEST_STUB_SEAL_RACE_CHILD";

    /// <summary>.NET이 Unix에서 FileShare를 flock으로 옮기지 않게 하는 런타임 설정.</summary>
    const string LockingVariable = "DOTNET_SYSTEM_IO_DISABLEFILELOCKING";

    const string FirstLine = "first line";
    const string LastLine = "last line";

    /// <summary>
    /// 봉인하는 쪽에 먼저 주는 시간. 봉인이 멈춘 줄을 기다리지 않으면 봉인과 판정이 이 안에 끝난다. 값은 가설이다. 느린 기계에서 이 안에 끝나지 않으면 틀린 구현을 놓칠 수 있을 뿐이고,
    /// 맞는 구현의 결과는 바뀌지 않는다. 엔진의 기다리는 한도(30초)보다는 짧아야 한다.
    /// </summary>
    static readonly TimeSpan SealerHead = TimeSpan.FromSeconds(5);

    static readonly TimeSpan Meeting = TimeSpan.FromMinutes(3);

    /// <summary>사례 하나를 뽑고, AppContext의 표시가 있으면 단언으로 실패한다. 같은 빌드가 표시에 따라 stub을 거부하거나 통과한다.</summary>
    static Build Compile() => Build.Of(
    [
        new(Id, $$"""
            d =>
            {
                d.Draw(Gen.Int(0, 10));
                if (AppContext.GetData("{{FailsKey}}") is true) Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail("refuted");
            }
            """),
    ], AssemblyName);

    /// <summary>
    /// 구현에서 통과하고 앞의 stub 실행이 거부해, 그것만 보면 증명됨이다. 늦은 프로세스가 같은 세션, 같은 빌드, 같은 stub으로 돌아 통과한다. 그 줄 하나가 멈춘 사이에 봉인하고 판정한다.
    /// <list type="bullet">
    /// <item>first line: 시작했다는 줄이 멈춘다. 빠지면 늦은 실행이 있었는지도 몰라 틀린 증명됨이 된다.</item>
    /// <item>last line: 통과했다는 줄이 멈춘다. 시작한 줄이 있어 빠져도 증명되지는 않지만, 까닭이 "passed"가 아니라 "no-result"가 된다.</item>
    /// </list>
    /// 판정한 뒤에는 결과 폴더의 결과와 목록이 바이트까지 그대로다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    [DataRow(FirstLine, DisplayName = "the first line of a late stub run waits out the seal")]
    [DataRow(LastLine, DisplayName = "the last line of a late stub run waits out the seal")]
    [DataRow(FirstLine, true, DisplayName = "the first line of a late stub run waits out the seal without .NET file locking")]
    public void Stub_line_admitted_before_the_seal_is_in_the_verdict(string paused, bool unlocked = false)
    {
        var results = NewDirectory();
        var meeting = NewDirectory();
        var session = "stub seal race " + paused + (unlocked ? " unlocked" : "");
        try
        {
            using (var build = Compile())
            {
                WithVariable(SessionVariable, session, () =>
                {
                    Exception? passed = new InvalidOperationException("not run");
                    WithFailing(false, () => passed = build.RunInto(results.FullName)[Id]);
                    Assert.IsNull(passed, "Precondition: the property passes on the implementation.");
                    DeclareStubs(results.FullName, build, EngineStubs.Default);
                    Exception? refuted = null;
                    WithFailing(true, () => refuted = build.RunStubInto(results.FullName, EngineStubs.Default)[Id]);
                    Assert.IsInstanceOfType<PropertyFailedException>(refuted, "Precondition: the earlier run rejects the stub.");
                });
                var alone = Judge("--results", results.FullName, "--session", session);
                Assert.AreEqual(Proven, alone.Verdict(Id), "Precondition: the earlier runs alone prove.\n" + alone.Stdout + alone.Stderr);
                build.Save(Path.Combine(meeting.FullName, AssemblyName + ".dll"));
            }

            var child = Task.Run(() => Harness.Process("dotnet",
            [
                "exec", typeof(StubSealRaceTests).Assembly.Location,
                "--filter", $"FullyQualifiedName={typeof(StubSealRaceTests).FullName}.{nameof(Child_writes_a_late_stub_line)}",
                "--results-directory", Path.Combine(meeting.FullName, "test-results"),
            ], new Dictionary<string, string?>
            {
                [ChildVariable] = string.Join('|', paused, session, meeting.FullName),
                [ResultsVariable] = results.FullName,
                [ReplayVariable] = null,
                [LockingVariable] = unlocked ? "1" : null,
            }));
            var go = Path.Combine(meeting.FullName, "go");
            try
            {
                Assert.IsTrue(SpinWait.SpinUntil(() => File.Exists(Path.Combine(meeting.FullName, "paused")) || child.IsCompleted, Meeting) && !child.IsCompleted,
                    "Precondition: the late stub run stopped between the seal check and its line.\n" + Shown(child));
                // 앞 실행의 두 줄(시작, 거부)과, 늦은 실행에서 멈춘 줄보다 앞선 줄.
                Assert.AreEqual(paused == FirstLine ? 2 : 3, StubLines(results.FullName), "Precondition: the paused line is the late run's " + paused + ".");

                var clock = Stopwatch.StartNew();
                var sealing = Task.Run(() =>
                {
                    Seal(results.FullName, session);
                    var verdict = Judge("--results", results.FullName, "--session", session);
                    return (Verdict: verdict, Folder: Snapshot(results.FullName), Took: clock.Elapsed);
                });
                sealing.Wait(SealerHead);
                File.WriteAllText(go, "");
                Assert.IsTrue(sealing.Wait(Meeting), "Sealing never ended after the late line was let go.");
                var (exitCode, stdout, stderr) = child.GetAwaiter().GetResult();
                var (run, atVerdict, took) = sealing.Result;
                var shown = $"Sealing and judging took {took}.\n{run.Stdout}{run.Stderr}\nThe late host:\n{Encoding.UTF8.GetString(stdout)}{stderr}";

                Assert.AreEqual(NotProven, run.Verdict(Id), "The late stub run did not reject the stub and entered before the seal, so the earlier rejection alone cannot prove.\n" + shown);
                Assert.AreEqual((0, 1), RejectionTests.Counts(run, Id), shown);
                Assert.AreEqual(2, run.ExitCode, shown);
                if (paused == LastLine) RejectionTests.AssertPassedThere(run, Id, EngineStubs.Default);
                CollectionAssert.AreEqual(atVerdict, Snapshot(results.FullName), "A line landed in the sealed session after its verdict.\n" + shown);
                Assert.AreEqual(0, exitCode, "The late host saw something else than expected (see its output).\n" + shown);
            }
            finally
            {
                File.WriteAllText(go, "");
                child.Wait(Meeting);
            }
        }
        finally
        {
            Delete(results);
            Delete(meeting);
        }
    }

    /// <summary>
    /// 위 테스트가 띄운 자식 프로세스(늦은 stub 실행)에서만 일한다. 평소 실행에서는 아무것도 하지 않고 통과한다. 부모가 저장한 빌드를 같은 세션과 stub으로 돌려 통과시키고, 고른 줄을 봉인
    /// 확인 뒤에서 멈췄다가 부모가 놓아 주면 잇는다. 첫 줄이 멈췄으면 둘째 줄은 봉인한 뒤일 수 있으므로 그 실행의 끝은 보지 않는다.
    /// 값은 "멈출 줄|세션|만나는 폴더"다.
    /// </summary>
    [TestMethod]
    public void Child_writes_a_late_stub_line()
    {
        if (Environment.GetEnvironmentVariable(ChildVariable) is not { } child) return;
        var parts = child.Split('|', 3);
        var (paused, session, meeting) = (parts[0], parts[1], parts[2]);
        var results = Path.GetFullPath(Environment.GetEnvironmentVariable(ResultsVariable)!);
        var admitted = AdmittedProperty();
        var lines = 0;
        var stopAt = paused == FirstLine ? 1 : 2;
        admitted.SetValue(null, new Action<string, string>((folder, key) =>
        {
            if (key != EngineStubs.Default || Path.GetFullPath(folder) != results || Interlocked.Increment(ref lines) != stopAt) return;
            File.WriteAllText(Path.Combine(meeting, "paused"), "");
            Assert.IsTrue(SpinWait.SpinUntil(() => File.Exists(Path.Combine(meeting, "go")), Meeting), "The parent never let the paused line go.");
        }));
        try
        {
            WithVariable(SessionVariable, session, () => WithFailing(false, () =>
            {
                using var build = Build.Load(Path.Combine(meeting, AssemblyName + ".dll"), [Id], AssemblyName);
                var outcome = build.RunStubInto(results, EngineStubs.Default)[Id];
                Assert.IsGreaterThanOrEqualTo(stopAt, lines, "Precondition: the chosen line was reached.");
                if (paused == LastLine) Assert.IsNull(outcome, "The late run passes on the stub, and its line was admitted before the seal.");
            }));
        }
        finally
        {
            admitted.SetValue(null, null);
        }
    }

    /// <summary>엔진의 테스트 전용 이음매. 없으면 이름과 모양을 알리며 실패한다.</summary>
    static PropertyInfo AdmittedProperty()
    {
        var property = typeof(Prop).Assembly.GetType("Proofmark.OwnFile")?.GetProperty("Admitted", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.IsNotNull(property, "The engine has no test seam: internal static Action<string, string>? Proofmark.OwnFile.Admitted { get; set; }.");
        Assert.AreEqual(typeof(Action<string, string>), property.PropertyType, "Proofmark.OwnFile.Admitted is Action<string, string> (results folder, key).");
        return property;
    }

    static void WithFailing(bool fails, Action action)
    {
        var saved = AppContext.GetData(FailsKey);
        AppContext.SetData(FailsKey, fails);
        try
        {
            action();
        }
        finally
        {
            AppContext.SetData(FailsKey, saved);
        }
    }

    static int StubLines(string folder) => Directory.GetFiles(folder, "*" + ResultFormat.StubResultsSuffix).Sum(path => ReadShared(path).Count(c => c == '\n'));

    /// <summary>판정이 읽는 결과와 목록의 이름과 내용, 이름 순. 쓰는 프로세스가 아직 열어 두었을 수 있으므로 함께 읽는다.</summary>
    static List<string> Snapshot(string folder) =>
        [.. ((string[])[ResultFormat.ResultSuffix, ResultFormat.StubResultsSuffix, ResultFormat.ListSuffix]).SelectMany(suffix => Directory.GetFiles(folder, "*" + suffix)).Distinct()
            .Order(StringComparer.Ordinal).Select(path => Path.GetFileName(path) + " " + ReadShared(path))];

    static string Shown(Task<(int ExitCode, byte[] Stdout, string Stderr)> child) =>
        child.IsCompleted ? $"The late host ended early ({child.Result.ExitCode}):\n{Encoding.UTF8.GetString(child.Result.Stdout)}{child.Result.Stderr}" : "";
}
