using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #214: 봉인과 늦은 쓰기의 경쟁. dotnet test가 끝난 뒤에도 남은 테스트 호스트가 봉인 직전에 봉인을 확인하고 봉인 직후에 결과를 쓰면, 그 실행은 판정에서
/// 빠진다. 그 사이 다른 프로세스의 통과로 property가 증명되고, 늦은 실행의 결과는 판정 뒤에 남는다.
/// <list type="bullet">
/// <item>봉인과 결과 쓰기는 서로를 기다린다. 봉인 전에 세션에 들어간 쓰기는 판정에 들어가고, 판정한 뒤에는 결과 폴더의 결과와 목록이 바뀌지 않는다.</item>
/// <item>봉인한 뒤에 시작한 실행은 지금처럼 거부된다. 크게 실패하고 아무것도 더하지 않는다.</item>
/// <item>CI는 이 테스트를 네 운영체제(Windows, Linux x64와 arm64, macOS)에서 돌린다. 운영체제에 따라 건너뛰지 않는다.</item>
/// </list>
/// 늦은 테스트 호스트는 따로 띄운 프로세스다(<see cref="Child_writes_late"/>). 같은 빌드를 불러와 같은 세션으로 property를 돌리고, 엔진의 테스트 전용 이음매
/// (<c>Proofmark.OwnFile.Admitted</c>)로 쓰기 하나를 봉인 확인과 쓰기 사이에서 멈춘다. 이 프로세스가 proofmark test처럼 봉인하고 판정하는 동안 그 쓰기를
/// 붙잡아 두므로, 엇갈리는 순서가 시각의 운에 달리지 않는다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>엔진의 이음매는 internal 정적 속성 <c>Proofmark.OwnFile.Admitted</c>(<c>Action&lt;string, string&gt;</c>, 결과 폴더와 키)다. 쓰기가 봉인되지 않았다고
/// 보고 들어가기로 한 뒤, 바이트가 폴더에 닿기 전에 부른다. 테스트는 리플렉션으로 정한다(엔진은 internal을 CLI 테스트에 열지 않는다).</item>
/// <item>봉인은 멈춘 쓰기를 적어도 <see cref="SealerHead"/>만큼 기다린다. 그 안에 봉인과 판정이 끝나면 멈춘 쓰기 없이 판정한 것이다.</item>
/// <item>봉인을 기다리는 동안 새로 시작한 쓰기를 받을지 거부할지는 정하지 않는다.</item>
/// </list>
/// 환경 변수와 AppContext를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class SealRaceTests
{
    const string Late = "Sample.SealRace.Late";
    const string Assembly = "SealRace.Tests";
    const string FailsKey = "proofmark-seal-race-fails";
    const string ChildVariable = "PROOFMARK_TEST_SEAL_RACE_CHILD";

    /// <summary>늦은 실행의 쓰기 가운데 멈출 것: 처음(시작했다는 기록)과 마지막(실패).</summary>
    const string FirstWrite = "first write";
    const string LastWrite = "last write";

    /// <summary>
    /// 봉인하는 쪽에 먼저 주는 시간. 고치기 전에는 봉인과 판정이 이 안에 끝나, 멈춘 쓰기가 판정 뒤에 닿는다. 고친 뒤에는 봉인이 멈춘 쓰기를 기다리므로 이 시간이
    /// 지나야 쓰기를 놓아 준다. 값은 가설이다: 고치기 전 이 테스트에서 봉인과 판정은 0.03초 걸렸다(Windows 개발 머신, 실패 메시지가 잰 시간을 보인다). 느린 머신에서 이 안에 끝나지 않으면 고치기 전의 red가 흐려질
    /// 뿐이고, 고친 뒤의 판정은 바뀌지 않는다.
    /// </summary>
    static readonly TimeSpan SealerHead = TimeSpan.FromSeconds(5);

    /// <summary>자식이 멈출 자리에 닿기를, 멈춘 자식이 놓아 주기를 기다리는 한도.</summary>
    static readonly TimeSpan Meeting = TimeSpan.FromMinutes(3);

    /// <summary>property는 사례 하나를 뽑고, AppContext의 표시가 있으면 단언으로 반증된다. 같은 빌드가 표시에 따라 red와 green을 낸다.</summary>
    static Build Compile() => Build.Of(
    [
        new(Late, $$"""
            d =>
            {
                d.Draw(Gen.Int(0, 10));
                if (AppContext.GetData("{{FailsKey}}") is true) Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail("refuted");
            }
            """),
    ], Assembly);

    /// <summary>
    /// 앞 실행은 세션 안에서 통과했고, red 기록이 있어 그 통과만 보면 증명됨이다. 같은 빌드를 불러온 늦은 호스트가 같은 property를 돌려 실패한다. 그 쓰기 하나가
    /// 봉인을 확인한 뒤 멈춘 사이에 봉인하고 판정한다.
    /// <list type="bullet">
    /// <item>first write: 늦은 실행이 시작했다는 기록이 멈춘다. 판정은 증명됨이 아니고 0이 아니다(끝나지 않은 실행이 있거나, 봉인 전에 끝났으면 그 실패가 있다).</item>
    /// <item>last write: 늦은 실행의 실패가 멈춘다. 판정은 실패이고 1이다.</item>
    /// </list>
    /// 둘 다 판정한 뒤에는 결과 폴더의 결과와 목록이 바이트까지 그대로이고, 늦은 호스트가 봉인한 뒤에 시작한 실행은 크게 실패한다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    [DataRow(FirstWrite, DisplayName = "the first write of a late run waits out the seal")]
    [DataRow(LastWrite, DisplayName = "the last write of a late run waits out the seal")]
    public void Write_admitted_before_the_seal_is_in_the_verdict(string paused)
    {
        var results = NewDirectory();
        var project = Directory.CreateTempSubdirectory("proofmark-project-");
        var meeting = NewDirectory();
        var session = "seal race " + paused;
        var red = session + " red";
        try
        {
            using (var build = Compile())
            {
                Exception? refuted = null;
                WithFailing(true, () => WithVariable(SessionVariable, red, () => refuted = build.RunInto(results.FullName)[Late]));
                Assert.IsInstanceOfType<PropertyFailedException>(refuted, "Precondition: the property is refuted.");
                var recorded = Judge("--results", results.FullName, "--session", red, "--project", project.FullName, "--record");
                Assert.AreEqual(1, recorded.ExitCode, "Precondition: the red is recorded.\n" + recorded.Stdout + recorded.Stderr);

                Exception? passed = new InvalidOperationException("not run");
                WithFailing(false, () => WithVariable(SessionVariable, session, () => passed = build.RunInto(results.FullName)[Late]));
                Assert.IsNull(passed, "Precondition: the earlier run passes.");
                var alone = Judge("--results", results.FullName, "--session", session, "--project", project.FullName);
                Assert.AreEqual(Proven, alone.Verdict(Late), "Precondition: the earlier pass alone proves.\n" + alone.Stdout + alone.Stderr);
                build.Save(Path.Combine(meeting.FullName, Assembly + ".dll"));
            }

            var child = Task.Run(() => Harness.Process("dotnet",
            [
                "exec", typeof(SealRaceTests).Assembly.Location,
                "--filter", $"FullyQualifiedName={typeof(SealRaceTests).FullName}.{nameof(Child_writes_late)}",
                "--results-directory", Path.Combine(meeting.FullName, "test-results"),
            ], new Dictionary<string, string?>
            {
                [ChildVariable] = string.Join('|', paused, session, meeting.FullName),
                [ResultsVariable] = results.FullName,
                [ReplayVariable] = null,
            }));
            var go = Path.Combine(meeting.FullName, "go");
            try
            {
                Assert.IsTrue(SpinWait.SpinUntil(() => File.Exists(Path.Combine(meeting.FullName, "paused")) || child.IsCompleted, Meeting) && !child.IsCompleted,
                    "Precondition: the late run stopped between the seal check and its write.\n" + Shown(child));
                Assert.HasCount(paused == FirstWrite ? 1 : 2, ResultsOf(results.FullName, session),
                    "Precondition: the paused write is the late run's " + paused + ".\n" + string.Join("\n", ResultsOf(results.FullName, session)));

                var clock = Stopwatch.StartNew();
                var sealing = Task.Run(() =>
                {
                    Seal(results.FullName, session);
                    var verdict = Judge("--results", results.FullName, "--session", session, "--project", project.FullName);
                    return (Verdict: verdict, Folder: Snapshot(results.FullName), Took: clock.Elapsed);
                });
                sealing.Wait(SealerHead);
                File.WriteAllText(go, "");
                Assert.IsTrue(sealing.Wait(Meeting), "Sealing never ended after the late write was let go.");
                File.WriteAllText(Path.Combine(meeting.FullName, "sealed"), "");
                var (exitCode, stdout, stderr) = child.GetAwaiter().GetResult();
                var (run, atVerdict, took) = sealing.Result;
                var shown = $"Sealing and judging took {took}.\n{run.Stdout}{run.Stderr}\nThe late host:\n{Encoding.UTF8.GetString(stdout)}{stderr}";

                if (paused == FirstWrite)
                {
                    Assert.AreNotEqual(Proven, run.Verdict(Late), "The late run started before the seal, so the earlier pass alone cannot prove the property.\n" + shown);
                    Assert.AreNotEqual(0, run.ExitCode, shown);
                }
                else
                {
                    Assert.AreEqual("failed", run.Verdict(Late), "The late run's failure was admitted before the seal, so the verdict has it.\n" + shown);
                    Assert.AreEqual(1, run.ExitCode, shown);
                }

                CollectionAssert.AreEqual(atVerdict, Snapshot(results.FullName), "A result landed in the sealed session after its verdict.\n" + shown);
                Assert.AreEqual(0, exitCode, "The late host saw something else than expected (see its output).\n" + shown);
            }
            finally
            {
                File.WriteAllText(go, "");
                File.WriteAllText(Path.Combine(meeting.FullName, "sealed"), "");
                child.Wait(Meeting);
            }
        }
        finally
        {
            Delete(results);
            Delete(project);
            Delete(meeting);
        }
    }

    /// <summary>
    /// 위 테스트가 띄운 자식 프로세스(늦은 테스트 호스트)에서만 일한다. 평소 실행에서는 아무것도 하지 않고 통과한다. 부모가 저장한 빌드를 같은 세션으로 불러와
    /// property를 돌려 실패시키고, 고른 쓰기를 봉인 확인 뒤에서 멈췄다가 부모가 놓아 주면 잇는다. 그 실행은 통과하지 않는다. 부모가 봉인한 뒤에는 같은 세션으로
    /// 다시 돌리고, 그 실행이 크게 실패하는지 본다(봉인한 뒤에 시작한 실행).
    /// PROOFMARK_TEST_SEAL_RACE_CHILD는 "멈출 쓰기|세션|만나는 폴더"다.
    /// </summary>
    [TestMethod]
    public void Child_writes_late()
    {
        if (Environment.GetEnvironmentVariable(ChildVariable) is not { } child) return;
        var parts = child.Split('|', 3);
        var (paused, session, meeting) = (parts[0], parts[1], parts[2]);
        var results = Path.GetFullPath(Environment.GetEnvironmentVariable(ResultsVariable)!);
        var admitted = AdmittedProperty();
        var writes = 0;
        var stopAt = paused == FirstWrite ? 1 : 2;
        admitted.SetValue(null, new Action<string, string>((folder, key) =>
        {
            if (key != Late || Path.GetFullPath(folder) != results || Interlocked.Increment(ref writes) != stopAt) return;
            File.WriteAllText(Path.Combine(meeting, "paused"), "");
            Assert.IsTrue(SpinWait.SpinUntil(() => File.Exists(Path.Combine(meeting, "go")), Meeting), "The parent never let the paused write go.");
        }));
        try
        {
            WithVariable(SessionVariable, session, () => WithFailing(true, () =>
            {
                using var build = Build.Load(Path.Combine(meeting, Assembly + ".dll"), [Late], Assembly);
                var outcome = build.RunInto(results)[Late];
                Assert.IsNotNull(outcome, "The late run fails, before or after the seal. It never passes.");
                Assert.IsGreaterThanOrEqualTo(stopAt, writes, "Precondition: the chosen write was reached.");

                Assert.IsTrue(SpinWait.SpinUntil(() => File.Exists(Path.Combine(meeting, "sealed")), Meeting), "The parent never sealed.");
                using var after = build.Rerun();
                Assert.IsNotNull(after.RunInto(results)[Late], "A run that starts after the seal fails loudly.");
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

    /// <summary>세션 하나의 결과 파일 이름, 서수 순.</summary>
    static List<string> ResultsOf(string folder, string session) =>
        [.. Directory.GetFiles(folder, "*" + ResultFormat.ResultSuffix).Select(Path.GetFileName).OfType<string>()
            .Where(name => name.Contains("." + ResultFormat.SessionTag(session) + ".", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    /// <summary>판정이 읽는 파일(결과와 목록)의 이름과 바이트, 이름 순. 그 밖의 파일(봉인, 임시 파일 등)은 보지 않는다.</summary>
    static List<string> Snapshot(string folder) =>
        [.. Directory.GetFiles(folder).Where(path => path.EndsWith(ResultFormat.ResultSuffix, StringComparison.Ordinal) || path.EndsWith(ResultFormat.ListSuffix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).Select(path => Path.GetFileName(path) + " " + Convert.ToHexString(File.ReadAllBytes(path)))];

    static string Shown(Task<(int ExitCode, byte[] Stdout, string Stderr)> child) =>
        child.IsCompleted ? string.Create(CultureInfo.InvariantCulture, $"The late host ended early ({child.Result.ExitCode}):\n{Encoding.UTF8.GetString(child.Result.Stdout)}{child.Result.Stderr}") : "";
}
