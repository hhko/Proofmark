using System.Globalization;
using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 한 세션의 결과를 잃지 않는다(#187). 세션 하나에는 프로세스가 여럿일 수 있다: 실패한 테스트를 다시 돌리는 프로세스(--retry-failed-tests), 이름이 같은
/// 두 테스트 프로젝트, 대상 프레임워크 둘. 나중에 쓴 파일이 앞의 것을 덮으면 실패가 증명됨이 된다.
/// <list type="bullet">
/// <item>Q489: 한 번 실패, 거부, 취소된 property는 뒤의 실행이 무엇이라 하든 그대로다. 시작하고 끝나지 않은 실행이 있으면 증명됨이 아니다.</item>
/// <item>Q490: 테스트 실행이 불러온 어셈블리의 property는 하나도 시작하지 않았어도 not-run으로 리포트에 나온다.</item>
/// <item>Q491: 이름이 같은 두 빌드는 서로를 덮지 않고, 같은 ID의 결과가 여럿이면 가장 나쁜 것을 센다. 파일의 순서와 시간은 상관없다.</item>
/// </list>
/// 작업대의 낱말: <see cref="Build.Rerun"/>은 같은 빌드의 새 프로세스, <see cref="Net"/>과 <see cref="Windows"/>는 이름이 같은 어셈블리의 두 빌드(대상
/// 프레임워크 둘)다. "never ends"는 사례를 도는 중에 프로세스가 죽은 것이다. 본문 안에서 결과 폴더를 떠 두고, 실행이 끝난 뒤 폴더를 그때로 되돌린다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>모듈 초기화가 끝나면 ID 목록이 결과 폴더에 있다. 프로세스가 끝날 때 쓰면 죽은 프로세스의 목록이 없다.</item>
/// <item>끝나지 않은 실행의 판정은 not-run이다. 실행의 순서와 상관없으므로, 죽은 뒤에 다른 실행이 통과해도 그렇다.</item>
/// <item>한 빌드에서 통과하고 다른 빌드에서 돌지 않은 property는 not-run이다. 불러온 빌드는 모두 판정하기 때문이다.</item>
/// <item>불러오기만 한 프로세스(재시도를 부리는 부모 프로세스 등)는 같은 빌드의 다른 프로세스가 낸 결과를 무효로 하지 않는다.</item>
/// </list>
/// 증명됨은 이번 세션의 stub 실행이 그 빌드의 stub을 모두 단언으로 거부했을 때만이다(#226). 작업대의 판정(<see cref="Judge"/>)은 proofmark test가 하듯 판정
/// 바로 앞에서, 이번 세션에 구현이 불러온 빌드마다 stub "default"를 적고 그 stub 실행에서 모든 property를 단언으로 실패시킨다. 그래서 여기서 보는 파일은
/// 구현 실행의 파일이고, stub 실행의 파일은 RejectionTests가 본다. --project는 받지만 읽지도 쓰지도 않는다.
/// 환경 변수와 AppContext를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class KeptResultsTests
{
    const string P = "Sample.Kept.P";
    const string Q = "Sample.Kept.Q";

    const string This = "ci-1234-1";
    const string Earlier = "ci-1233-1";

    const string StepKey = "proofmark-test-step";

    /// <summary>본문이 사례마다 부르는 것: property ID, 사례, 그 빌드의 취소 원본.</summary>
    delegate void Step(string id, Drawer d, CancellationTokenSource cancel);

    /// <summary>
    /// 무엇을 할지 테스트가 정하는 property. 사례는 하나다. Hooks.Cases를 -1로 두면 Examples가 0이 되어 사례를 돌기 전에 설정 오류로 끝난다.
    /// </summary>
    static Spec Controlled(string id, int smallest = 0, params string[] covers) => new(id, $$"""
        (d, cancellation) =>
            {
                d.Draw(Gen.Int({{smallest}}, 10));
                (AppContext.GetData("{{StepKey}}") as Action<string, Drawer, System.Threading.CancellationTokenSource>)?.Invoke("{{id}}", d, Hooks.Cancel);
                cancellation.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            }
        """, "new PropertyOptions { Examples = 1 + Hooks.Cases }", Async: true, Covers: covers);

    static readonly Lazy<Build> NetBuild = new(() => Build.Of([Controlled(P), Controlled(Q)], "Kept.Tests", "net11.0"));
    static readonly Lazy<Build> WindowsBuild = new(() => Build.Of([Controlled(P), Controlled(Q)], "Kept.Tests", "net11.0-windows"));

    static Build Net => NetBuild.Value;

    static Build Windows => WindowsBuild.Value;

    // ---- 작업대 ----

    static void With(Step? step, Action action)
    {
        var saved = AppContext.GetData(StepKey);
        AppContext.SetData(StepKey, step is null ? null : new Action<string, Drawer, CancellationTokenSource>(step.Invoke));
        try
        {
            action();
        }
        finally
        {
            AppContext.SetData(StepKey, saved);
        }
    }

    /// <summary>그 세션의 테스트 프로세스가 어셈블리를 불러온다. property는 아직 돌지 않는다.</summary>
    static Build Load(Build build, string results, string session = This)
    {
        Build? loaded = null;
        WithVariable(ResultsVariable, results, () => WithVariable(SessionVariable, session, () => loaded = build.Rerun()));
        return loaded!;
    }

    /// <summary>
    /// 불러온 프로세스에서 property 하나를 돌린다. <paramref name="how"/>는 passes, fails, rejects, cancels, never ends, throws before a case다.
    /// <paramref name="meanwhile"/>는 사례를 도는 동안 다른 곳에서 일어나는 일이다(never ends에서만).
    /// </summary>
    static void Go(Build process, string results, string how, string id = P, string session = This, Action? meanwhile = null)
    {
        List<(string Name, byte[] Bytes)>? atDeath = null;
        process.SetHook("Cases", how == "throws before a case" ? -1 : 0);
        process.SetHook("Cancel", new CancellationTokenSource());
        Step? step = how switch
        {
            "fails" => (_, _, _) => Assert.Fail("refuted"),
            "rejects" => (_, d, _) => d.Draw(Gen.Int(0, 10).Where(_ => false)),
            "cancels" => (_, _, cancel) => cancel.Cancel(),
            "never ends" => (_, _, _) =>
            {
                if (meanwhile is not null) Elsewhere(meanwhile);
                atDeath = Snapshot(results);
            },
            _ => null,
        };

        Exception? outcome = null;
        With(step, () => WithVariable(SessionVariable, session, () => outcome = process.RunInto(results, [id])[id]));

        switch (how)
        {
            case "passes" or "never ends":
                Assert.IsNull(outcome, $"Precondition: {id} {how}: {outcome}");
                break;
            case "fails" or "rejects":
                Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"Precondition: {id} {how}.");
                break;
            case "cancels":
                Assert.IsInstanceOfType<OperationCanceledException>(outcome, $"Precondition: {id} {how}.");
                break;
            case "throws before a case":
                Assert.IsInstanceOfType<ArgumentException>(outcome, $"Precondition: {id} {how}.");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(how), how, null);
        }

        if (how == "never ends") Restore(results, atDeath ?? throw new AssertFailedException("The body never ran."));
    }

    /// <summary>새 프로세스 하나: 어셈블리를 불러와 P를 <paramref name="how"/>대로 돌린다. "loaded only"면 불러오기만 한다.</summary>
    static Build Start(Build build, string results, string how, string session = This)
    {
        var process = Load(build, results, session);
        if (how != "loaded only") Go(process, results, how, session: session);
        return process;
    }

    /// <summary>돌고 있는 사례의 실행 문맥이 흐르지 않는 다른 스레드에서 한다.</summary>
    static void Elsewhere(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception caught)
            {
                error = caught;
            }
        });
        thread.UnsafeStart();
        thread.Join();
        if (error is not null) throw new InvalidOperationException("The other run failed.", error);
    }

    static List<(string Name, byte[] Bytes)> Snapshot(string folder) =>
        [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => (Path.GetRelativePath(folder, f), File.ReadAllBytes(f)))];

    static void Restore(string folder, List<(string Name, byte[] Bytes)> files)
    {
        foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) File.Delete(file);
        foreach (var (name, bytes) in files)
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }
    }

    /// <summary>
    /// 이 프로세스의 테스트 플랫폼은 통계를 보내지 않는다(프로젝트 파일이 그 확장을 뺀다). 보내면 <see cref="RejectStubs"/>가 도는 동안 엔진이 그 연결을 막아, 관계없는
    /// property가 blocked로 끝날 수 있다. 환경 변수로 껐는지와 관계없이, 확장이 등록됐으면 그 어셈블리가 이미 불려 있다.
    /// </summary>
    [TestMethod]
    public void Test_platform_sends_no_telemetry_from_this_process()
    {
        const string extension = "Microsoft.Testing.Extensions.Telemetry";
        Assert.IsTrue(File.Exists(Path.Combine(AppContext.BaseDirectory, extension + ".dll")), "Precondition: the package still brings the extension under this name.");
        Assert.IsFalse(AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == extension));
    }

    /// <summary>판정 앞에서 stub을 거부할 빌드들(<see cref="InProject"/>가 정한다).</summary>
    static IReadOnlyList<Build> proving = [];

    /// <summary>
    /// 이번 세션(<see cref="This"/>)을 판정한다. stub 실행은 돌지 않으므로 통과는 증명 아님이다. 증명됨을 기대하지 않는 테스트(failed, not-run, 65)가 쓴다.
    /// 그 테스트들은 stub과 무관하므로, stub을 적는 길(<see cref="HarnessEntry.DeclareStubs"/>)이 아직 없어도 제 동작을 그대로 본다.
    /// </summary>
    static CliRun Judge(string results, string project, params string[] flags) =>
        Harness.Judge(["--results", results, "--session", This, "--project", project, .. flags]);

    /// <summary>먼저 stub 실행을 돌고(<see cref="RejectStubs"/>) 판정한다. 증명됨을 기대하는 테스트가 쓴다.</summary>
    static CliRun JudgeRejecting(string results, string project, params string[] flags)
    {
        RejectStubs(results);
        return Judge(results, project, flags);
    }

    /// <summary>
    /// proofmark test가 구현을 돌린 뒤 하는 일: 이번 세션에 구현이 불러온 빌드 가운데 <see cref="proving"/>에 있는 것마다 stub "default"를 적고, 그 빌드의
    /// stub 실행에서 모든 property를 단언으로 실패시킨다. 망가지거나 잠긴(다른 세션의) 목록은 건너뛴다(그 판정은 테스트가 본다). <paramref name="calls"/>는 한 프로세스가 property마다 부르는 횟수다: 구현 실행의 프로세스보다 적으면 세지
    /// 않는다(Q578).
    /// </summary>
    static void RejectStubs(string results, int calls = 1)
    {
        HashSet<Guid> loaded = [];
        foreach (var file in Directory.GetFiles(results, "*" + ResultFormat.ListSuffix))
        {
            try
            {
                using var list = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(file));
                var root = list.RootElement;
                if (root.TryGetProperty("session", out var session) && session.GetString() == This && !root.TryGetProperty("stub", out _))
                    loaded.Add(Guid.Parse(root.GetProperty("build").GetString()!));
            }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentNullException)
            {
            }
        }

        foreach (var build in proving.Where(b => loaded.Contains(b.Mvid)))
        {
            WithVariable(SessionVariable, This, () =>
            {
                DeclareStubs(results, build, EngineStubs.Default);
                Dictionary<string, Exception?> outcomes = null!;
                With((_, _, _) => Assert.Fail("refuted by the stub"), () => outcomes = build.RunStubInto(results, EngineStubs.Default, which: Enumerable.Repeat(build.Ids, calls).SelectMany(ids => ids)));
                foreach (var (id, outcome) in outcomes) Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"Precondition: {id} fails on the stub.");
            });
        }
    }

    /// <summary>
    /// 결과 폴더와 테스트 프로젝트 폴더. 판정 앞에서 <paramref name="proven"/>(없으면 <see cref="Net"/>과 <see cref="Windows"/>)의 stub을 거부한다. 거부는 빌드마다이므로(#203) 예전에 한 red 기록이 같은 본문의 두 빌드를 증명하던 자리에서 두 빌드 모두 stub 실행을 돈다. 예전에는 빌드마다 red를 기록한
    /// 프로젝트였다. 이제 --project는 아무것도 읽거나 쓰지 않지만 받기는 하므로 그대로 준다.
    /// </summary>
    static void InProject(Action<string, string> action, params Build[] proven)
    {
        var results = NewDirectory();
        var project = Directory.CreateTempSubdirectory("proofmark-project-");
        var saved = proving;
        proving = proven.Length > 0 ? proven : [Net, Windows];
        try
        {
            action(results.FullName, project.FullName);
        }
        finally
        {
            proving = saved;
            Delete(results);
            Delete(project);
        }
    }

    const string SameProcess = "the same process";
    const string AnotherProcess = "another process";
    const string AnotherBuild = "another build";

    /// <summary><paramref name="first"/>(Net의 프로세스) 다음에 도는 프로세스. 같은 프로세스면 그것을 그대로 쓴다.</summary>
    static Build Next(Build first, string results, string where) => where switch
    {
        SameProcess => first,
        AnotherProcess => Load(Net, results),
        _ => Load(Windows, results),
    };

    static (string Verdict, int ExitCode) Expected(string how) => how switch
    {
        "fails" => ("failed", 1),
        "rejects" => (Rejected, 1),
        "cancels" => ("cancelled", 2),
        "passes" => (Proven, 0),
        _ => (NotRun, 2),
    };

    static void AssertVerdict(CliRun run, string id, (string Verdict, int ExitCode) expected, string when)
    {
        Assert.AreEqual(expected.Verdict, run.Verdict(id), $"{when}\n{run.Stdout}{run.Stderr}");
        Assert.AreEqual(expected.ExitCode, run.ExitCode, $"{when}\n{run.Stdout}{run.Stderr}");
    }

    // ---- 1. 한 번 실패한 property는 실패로 남는다(Q489) ----

    /// <summary>
    /// P가 통과하지 못한 뒤 다시 돌아 통과한다. 리포트는 다시 돌기 전과 글자 하나 다르지 않다. 반례와 재현 토큰도 첫 실패의 것이다. 같은 프로세스의
    /// 실패와 거부는 이미 그랬다(Q397). 취소도 그렇다.
    /// </summary>
    [TestMethod]
    [DataRow("fails", SameProcess)]
    [DataRow("fails", AnotherProcess)]
    [DataRow("fails", AnotherBuild)]
    [DataRow("rejects", SameProcess)]
    [DataRow("rejects", AnotherProcess)]
    [DataRow("rejects", AnotherBuild)]
    [DataRow("cancels", SameProcess)]
    [DataRow("cancels", AnotherProcess)]
    [DataRow("cancels", AnotherBuild)]
    public void Property_that_did_not_pass_once_keeps_its_outcome_when_it_passes_later(string how, string where) => InProject((results, project) =>
    {
        using var first = Start(Net, results, how);
        Go(first, results, "passes", Q);
        var before = Judge(results, project);
        AssertVerdict(before, P, Expected(how), "Precondition: before the later pass.");

        var later = Next(first, results, where);
        Go(later, results, "passes");
        Go(later, results, "passes", Q);
        var after = Judge(results, project);

        AssertVerdict(after, P, Expected(how), $"P {how}, then passes in {where}.");
        Assert.AreEqual(before.Stdout, after.Stdout);
    });

    /// <summary>실패한 P를 뒤의 프로세스가 돌지 않아도(필터, 다른 조각) 실패로 남는다. 뒤의 프로세스가 돌린 Q의 판정은 그대로다.</summary>
    [TestMethod]
    [DataRow("fails")]
    [DataRow("rejects")]
    [DataRow("cancels")]
    public void Property_that_did_not_pass_keeps_its_outcome_when_a_later_process_runs_only_another(string how) => InProject((results, project) =>
    {
        using var first = Start(Net, results, how);
        using var later = Load(Net, results);
        Go(later, results, "passes", Q);

        var run = JudgeRejecting(results, project);

        AssertVerdict(run, P, Expected(how), $"P {how}; the later process ran only Q.");
        Assert.AreEqual(Proven, run.Verdict(Q), run.Stdout);
    });

    /// <summary>남는 것은 나쁜 쪽이다. 앞에서 통과, 취소, 거부되었거나 끝나지 않았어도 뒤의 실패는 실패다.</summary>
    [TestMethod]
    [DataRow("passes", SameProcess)]
    [DataRow("passes", AnotherProcess)]
    [DataRow("passes", AnotherBuild)]
    [DataRow("cancels", SameProcess)]
    [DataRow("cancels", AnotherProcess)]
    [DataRow("cancels", AnotherBuild)]
    [DataRow("never ends", AnotherProcess)]
    [DataRow("never ends", AnotherBuild)]
    [DataRow("rejects", AnotherProcess)]
    [DataRow("rejects", AnotherBuild)]
    public void Failure_after_anything_else_is_a_failure(string how, string where) => InProject((results, project) =>
    {
        using var first = Start(Net, results, how);
        Go(Next(first, results, where), results, "fails");

        AssertVerdict(Judge(results, project), P, ("failed", 1), $"P {how}, then fails in {where}.");
    });

    /// <summary>
    /// 앞 프로세스가 남긴 실패를 리포트가 실패로 싣고 요약에도 실패로 센다. 뒤의 프로세스는 Q만 돌렸다. 앞의 것이 옛 빌드였어도 같다. 판정의 단위는
    /// 빌드이므로, 옛 빌드가 싣고 돌리지 않은 Q는 지금 빌드에서 통과하고 그 stub을 거부했어도 not-run이다(Q491).
    /// #226으로 바뀐 것: 예전에는 --record가 옛 본문의 실패를 지금 본문의 red로 적지 않는지도 보았다. 이제 아무것도 적지 않으므로 그 단계가 없다.
    /// </summary>
    [TestMethod]
    [DataRow(true, DisplayName = "earlier process of the same build")]
    [DataRow(false, DisplayName = "earlier process of an older build")]
    public void Failure_of_an_earlier_process_is_reported(bool sameBuild)
    {
        using var other = Build.Of([Controlled(P, 5), Controlled(Q)], "Kept.Tests", "another body of P");
        InProject((results, project) =>
        {
            var now = sameBuild ? Net : other;
            using var earlier = Start(Net, results, "fails");
            using var later = Load(now, results);
            Go(later, results, "passes", Q);

            var run = JudgeRejecting(results, project);

            AssertVerdict(run, P, ("failed", 1), "P failed in the earlier process; the later one ran only Q.");
            Assert.AreEqual(sameBuild ? Proven : NotRun, run.Verdict(Q), run.Stdout);
            Assert.Contains(" 1 failed,", run.Stderr);
        }, Net, other);
    }

    // ---- 4. 시작하고 끝나지 않은 실행 ----

    /// <summary>
    /// P가 통과한 뒤 다시 돌다가 프로세스가 죽는다. 앞의 통과는 P를 증명하지 않는다. 결과 파일을 쓰다 죽어 임시 파일이 남아도 같다.
    /// </summary>
    [TestMethod]
    [DataRow(SameProcess, false)]
    [DataRow(SameProcess, true)]
    [DataRow(AnotherProcess, false)]
    [DataRow(AnotherBuild, false)]
    public void Pass_before_a_run_that_never_ended_is_not_proven(string where, bool halfWritten) => InProject((results, project) =>
    {
        using var first = Start(Net, results, "passes");
        Go(Next(first, results, where), results, "never ends");
        if (halfWritten)
        {
            var written = Directory.GetFiles(results, "*.result.json")[0];
            var bytes = File.ReadAllBytes(written);
            File.WriteAllBytes(written + "." + Guid.NewGuid().ToString("N") + ".tmp", bytes[..(bytes.Length / 2)]);
        }

        AssertVerdict(Judge(results, project), P, (NotRun, 2), $"P passes, then never ends in {where}.");
    });

    /// <summary>
    /// 두 실행이 겹친다. 먼저 시작한 실행이 도는 동안 다른 실행이 시작해 통과하고, 먼저 시작한 쪽은 끝나지 않는다. 나중 실행의 시작이나 끝이 앞
    /// 실행이 시작했다는 흔적을 지우면 P가 증명됨이 된다.
    /// </summary>
    [TestMethod]
    [DataRow(SameProcess)]
    [DataRow(AnotherProcess)]
    [DataRow(AnotherBuild)]
    public void Pass_during_a_run_that_never_ended_is_not_proven(string where) => InProject((results, project) =>
    {
        using var first = Load(Net, results);
        Go(first, results, "never ends", meanwhile: () =>
        {
            // 같은 프로세스면 같은 빌드 객체다. 취소와 사례 수는 건드리지 않는다. 안쪽 실행은 본문이 부르는 것 없이 통과한다.
            var other = Next(first, results, where);
            With(null, () => Assert.IsNull(other.Run(P)));
        });

        AssertVerdict(Judge(results, project), P, (NotRun, 2), $"P starts, passes in {where}, and the first run never ends.");
    });

    /// <summary>죽은 프로세스 다음에 새 프로세스가 통과해도 같다. 순서가 판정을 바꾸지 않는다.</summary>
    [TestMethod]
    [DataRow(AnotherProcess)]
    [DataRow(AnotherBuild)]
    public void Pass_after_a_run_that_never_ended_is_not_proven(string where) => InProject((results, project) =>
    {
        using var first = Start(Net, results, "never ends");
        Go(Next(first, results, where), results, "passes");

        AssertVerdict(Judge(results, project), P, (NotRun, 2), $"P never ends, then passes in {where}.");
    });

    /// <summary>통과한 뒤 다시 시작했지만 사례를 돌기 전에 설정 오류로 끝난 실행도 결과를 내지 못했다.</summary>
    [TestMethod]
    [DataRow(SameProcess)]
    [DataRow(AnotherProcess)]
    public void Pass_before_a_run_that_threw_without_a_result_is_not_proven(string where) => InProject((results, project) =>
    {
        using var first = Start(Net, results, "passes");
        Go(Next(first, results, where), results, "throws before a case");

        AssertVerdict(Judge(results, project), P, (NotRun, 2), $"P passes, then ends without a result in {where}.");
    });

    /// <summary>막지 말아야 할 이웃: 여러 번 돌아 모두 통과한 property는 증명됨이다(파생 픽스처, 재시도, 대상 프레임워크 둘).</summary>
    [TestMethod]
    [DataRow(SameProcess)]
    [DataRow(AnotherProcess)]
    [DataRow(AnotherBuild)]
    public void Property_that_passes_every_time_is_proven(string where) => InProject((results, project) =>
    {
        using var first = Load(Net, results);
        foreach (var id in Net.Ids) Go(first, results, "passes", id);
        var next = Next(first, results, where);
        foreach (var id in Net.Ids) Go(next, results, "passes", id);
        RejectStubs(results, calls: where == SameProcess ? 2 : 1);

        var run = Judge(results, project);

        foreach (var id in Net.Ids) AssertVerdict(run, id, (Proven, 0), $"{id} passes twice, the second time in {where}.");
        CollectionAssert.AreEqual((string[])[P, Q], run.Ids, run.Stdout);
    });

    /// <summary>한 프로세스에서 두 번 불린 property를 stub 실행이 한 번만 불렀으면 그 stub은 거부로 세지 않는다(Q578). 빠진 한 번은 틀린 코드에서 통과했을 수 있다. 한 번씩만 불린 이웃은 그대로 증명됨이다.</summary>
    [TestMethod]
    public void Stub_run_that_calls_a_property_less_often_is_not_counted() => InProject((results, project) =>
    {
        using var process = Load(Net, results);
        foreach (var id in (string[])[P, P, Q]) Go(process, results, "passes", id);
        RejectStubs(results);

        var run = Judge(results, project);

        AssertVerdict(run, P, (NotProven, 2), "P was called twice on the implementation and once on the stub.");
        CollectionAssert.AreEqual((string[])["not-compared"], RejectionTests.Reasons(run, P).Select(r => r.Reason).ToArray(), run.Stdout);
        Assert.AreEqual(Proven, run.Verdict(Q), run.Stdout);
    });

    // ---- 2. 불러온 어셈블리의 property는 모두 리포트에 있다(Q490) ----

    /// <summary>
    /// 솔루션의 한 테스트 프로젝트는 모두 통과하고, 다른 프로젝트는 불러오기만 했다(클래스에 [Ignore], [TestClass]를 잃음, 필터가 모두 거름).
    /// 그 property는 [Covers]와 함께 not-run으로 나오고 2다. 불러온 것이 그 프로젝트뿐이어도 같다.
    /// </summary>
    [TestMethod]
    [DataRow(true, DisplayName = "next to an assembly that passed")]
    [DataRow(false, DisplayName = "alone")]
    public void Assembly_whose_properties_never_started_is_in_the_report(bool passing) => InProject((results, project) =>
    {
        const string Ignored = "Sample.Kept.Ignored";
        using var ignored = Build.Of([Controlled(Ignored, 0, "req~ignored~1")], "Ignored.Tests");
        using var loaded = Load(ignored, results);
        using var tests = passing ? Load(Net, results) : null;
        foreach (var id in tests?.Ids ?? []) Go(tests!, results, "passes", id);

        var run = JudgeRejecting(results, project);

        CollectionAssert.AreEqual(passing ? (string[])[Ignored, P, Q] : [Ignored], run.Ids, run.Stdout + run.Stderr);
        AssertVerdict(run, Ignored, (NotRun, 2), "Ignored.Tests was loaded and none of its properties started.");
        CollectionAssert.AreEqual((string[])["req~ignored~1"], run.Entry(Ignored).GetProperty("covers").EnumerateArray().Select(c => c.GetString()).ToList());
        if (passing) Assert.AreEqual(Proven, run.Verdict(P), run.Stdout);
    });

    /// <summary>
    /// 막지 말아야 할 이웃: 같은 빌드를 불러오기만 한 프로세스는 다른 프로세스가 낸 통과를 무효로 하지 않는다. 재시도와 덤프 확장의 부모 프로세스,
    /// property가 아닌 테스트만 다시 돌린 프로세스가 그렇다.
    /// </summary>
    [TestMethod]
    [DataRow(true, DisplayName = "loaded after the run")]
    [DataRow(false, DisplayName = "loaded before the run")]
    public void Process_that_only_loads_the_assembly_keeps_the_passes_of_another(bool after) => InProject((results, project) =>
    {
        using var before = after ? null : Load(Net, results);
        using var tests = Load(Net, results);
        foreach (var id in Net.Ids) Go(tests, results, "passes", id);
        using var last = after ? Load(Net, results) : null;

        var run = JudgeRejecting(results, project);

        foreach (var id in Net.Ids) AssertVerdict(run, id, (Proven, 0), id);
    });

    /// <summary>
    /// 막지 말아야 할 이웃: 기본 결과 폴더를 쓸 수 없어도 어셈블리를 불러오는 일은 실패하지 않는다(Q390). 모듈 초기화가 던지면 property가 아닌
    /// 테스트까지 모두 돌지 못한다.
    /// </summary>
    [TestMethod]
    public void Loading_the_assembly_does_not_throw_when_the_default_folder_is_unwritable()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "proofmark");
        Delete(new DirectoryInfo(folder));
        File.WriteAllText(folder, "not a folder");
        try
        {
            WithVariable(ResultsVariable, null, () =>
            {
                using var process = Net.Rerun();
                Assert.IsNull(process.Run(P));
            });
        }
        finally
        {
            File.Delete(folder);
        }
    }

    // ---- 3. 이름이 같은 두 빌드(Q491) ----

    /// <summary>
    /// 이름이 같은 어셈블리의 두 빌드에서 P의 결과가 갈린다. 나쁜 순서는 failed, rejected, cancelled, not-run, passed다. 어느 빌드가 먼저 돌았든, 어느 빌드가 나빴든 가장 나쁜 것이 판정이고 리포트의 바이트가 같다.
    /// </summary>
    [TestMethod]
    [DataRow("passes", "fails", "failed", 1)]
    [DataRow("passes", "rejects", Rejected, 1)]
    [DataRow("passes", "cancels", "cancelled", 2)]
    [DataRow("passes", "never ends", NotRun, 2)]
    [DataRow("passes", "loaded only", NotRun, 2)]
    [DataRow("cancels", "fails", "failed", 1)]
    [DataRow("loaded only", "fails", "failed", 1)]
    [DataRow("never ends", "fails", "failed", 1)]
    [DataRow("rejects", "fails", "failed", 1)]
    [DataRow("cancels", "rejects", Rejected, 1)]
    [DataRow("never ends", "rejects", Rejected, 1)]
    [DataRow("loaded only", "rejects", Rejected, 1)]
    [DataRow("never ends", "cancels", "cancelled", 2)]
    [DataRow("loaded only", "cancels", "cancelled", 2)]
    public void Worst_result_of_two_builds_counts_in_any_order(string one, string two, string verdict, int exitCode) => InProject((results, project) =>
    {
        List<(string Order, CliRun Run)> runs = [];
        foreach (var (first, how, second, then) in ((Build, string, Build, string)[])
                 [(Net, one, Windows, two), (Windows, two, Net, one), (Net, two, Windows, one), (Windows, one, Net, two)])
        {
            Restore(results, []);
            using var a = Start(first, results, how);
            using var b = Start(second, results, then);
            runs.Add(($"{(first == Net ? "net11.0" : "net11.0-windows")} {how}, then the other {then}", Judge(results, project)));
        }

        foreach (var (order, run) in runs)
        {
            AssertVerdict(run, P, (verdict, exitCode), order);
            Assert.AreEqual(runs[0].Run.Stdout, run.Stdout, $"{runs[0].Order} / {order}");
        }
    });

    /// <summary>
    /// 대상 프레임워크 둘에 함께 있는 P와 한쪽에만 있는 property들. 모두 통과하면 모두 증명됨이고 0이다. 한쪽에만 있는 것은 다른 빌드에 없다고 막지
    /// 않고, 실패하면 그것만 실패다. 이름이 같은 서로 다른 두 프로젝트도 같은 길이다.
    /// </summary>
    [TestMethod]
    [DataRow(false, null)]
    [DataRow(true, null)]
    [DataRow(false, "Sample.Kept.OnlyNet")]
    [DataRow(false, "Sample.Kept.OnlyWindows")]
    public void Properties_of_both_builds_are_judged(bool windowsFirst, string? failing)
    {
        const string OnlyNet = "Sample.Kept.OnlyNet";
        const string OnlyWindows = "Sample.Kept.OnlyWindows";
        using var net = Build.Of([Controlled(P), Controlled(OnlyNet)], "Kept.Tests", "net11.0");
        using var windows = Build.Of([Controlled(P), Controlled(OnlyWindows)], "Kept.Tests", "net11.0-windows");
        InProject((results, project) =>
        {
            foreach (var build in windowsFirst ? (Build[])[windows, net] : [net, windows])
            {
                using var process = Load(build, results);
                foreach (var id in build.Ids) Go(process, results, id == failing ? "fails" : "passes", id);
            }

            var run = JudgeRejecting(results, project);

            CollectionAssert.AreEqual((string[])[OnlyNet, OnlyWindows, P], run.Ids, run.Stdout + run.Stderr);
            foreach (var id in run.Ids) AssertVerdict(run, id, (id == failing ? "failed" : Proven, failing is null ? 0 : 1), id);
        }, net, windows);
    }

    /// <summary>
    /// 같은 ID의 본문과 [Covers]가 빌드마다 다르다(본문 안의 #if). stub을 거부한 것은 한쪽 빌드뿐이다(다른 빌드에는 stub 실행이 없다). 둘 다 통과해도
    /// 거부하지 않은 쪽이 나쁘므로 증명 아님이고 2다. 어느 빌드가 먼저 돌았든 리포트의 바이트가 같다. #226으로 바뀐 것: 예전에는 red 기록이 한쪽
    /// 본문의 것뿐이라 "red": "outdated"였다. 이제 거부는 빌드마다 센다(#203).
    /// </summary>
    [TestMethod]
    public void Build_without_rejected_stubs_makes_the_property_not_proven()
    {
        using var net = Build.Of([Controlled(P, 0, "req~net~1")], "Kept.Tests", "net11.0");
        using var windows = Build.Of([Controlled(P, 5, "req~windows~1")], "Kept.Tests", "net11.0-windows");
        InProject((results, project) =>
        {
            List<CliRun> runs = [];
            foreach (var (first, second) in ((Build, Build)[])[(net, windows), (windows, net)])
            {
                Restore(results, []);
                using var a = Start(first, results, "passes");
                using var b = Start(second, results, "passes");
                runs.Add(JudgeRejecting(results, project));
            }

            foreach (var run in runs)
            {
                Assert.AreEqual((1, 1), RejectionTests.Counts(run, P), "Precondition: the build with a stub rejected it.\n" + run.Stdout);
                AssertVerdict(run, P, (NotProven, 2), "Only one of the two builds rejected its stubs.");
                Assert.IsFalse(run.Entry(P).TryGetProperty("red", out _), run.Stdout);
                Assert.AreEqual(runs[0].Stdout, run.Stdout);
            }
        }, net);
    }

    /// <summary>한 빌드의 통과가 낡은 재현 토큰으로 얻은 것이면 남은 작업이다. 다른 빌드의 깨끗한 통과가 그것을 가리지 않는다.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Pass_with_a_stale_token_in_one_build_leaves_remaining_work(bool stalesNet) => InProject((results, project) =>
    {
        foreach (var build in (Build[])[Net, Windows])
        {
            using var process = Load(build, results);
            foreach (var id in build.Ids) Go(process, results, "passes", id);
        }

        var passes = Directory.GetFiles(results, "*.result.json");
        Assert.AreEqual(0, JudgeRejecting(results, project).ExitCode, "Precondition: both builds are proven.");
        var stale = (stalesNet ? Net : Windows).Mvid.ToString("D");
        var marked = 0;
        foreach (var file in passes)
        {
            var text = File.ReadAllText(file);
            if (!text.Contains(stale, StringComparison.Ordinal) || !text.Contains($"\"{P}\"", StringComparison.Ordinal)) continue;
            File.WriteAllText(file, text.Replace("\"outcome\":\"passed\"", "\"outcome\":\"passed\",\"stale\":true", StringComparison.Ordinal));
            marked++;
        }

        Assert.AreEqual(1, marked, "One result file holds the pass of that build.");
        var run = JudgeRejecting(results, project);
        Assert.AreEqual(2, run.ExitCode, run.Stdout + run.Stderr);
        Assert.IsTrue(run.Entry(P).TryGetProperty("stale", out _), run.Stdout);
    });

    /// <summary>
    /// 같은 빌드의 두 프로세스가 섞여 돈다(두 테스트 프로젝트가 함께 불러온 계약 테스트 라이브러리). 둘 다 P와 Q를 돌려 모두 통과했는데, 나중에 쓴
    /// 목록과 결과의 실행이 엇갈려 not-run이 되면 판정이 시간에 달린다.
    /// </summary>
    [TestMethod]
    public void Interleaved_processes_that_all_pass_are_proven() => InProject((results, project) =>
    {
        using var a = Load(Net, results);
        using var b = Load(Net, results);
        Go(a, results, "passes", P);
        Go(b, results, "passes", P);
        Go(b, results, "passes", Q);
        Go(a, results, "passes", Q);

        var run = JudgeRejecting(results, project);

        foreach (var id in Net.Ids) AssertVerdict(run, id, (Proven, 0), $"{id} passed in both processes.");
    });

    /// <summary>
    /// 같은 빌드의 두 프로세스가 함께 돈다. 하나는 P와 Q를, 하나는 P만 돌려 모두 통과했다. 어느 프로세스가 어셈블리를 먼저 불러왔는지가 Q의 판정과
    /// 종료 코드를 바꾸면 판정이 시간에 달린다.
    /// </summary>
    [TestMethod]
    public void Verdict_does_not_depend_on_which_process_loaded_first() => InProject((results, project) =>
    {
        List<CliRun> runs = [];
        foreach (var partialFirst in (bool[])[true, false])
        {
            Restore(results, []);
            using var a = Load(Net, results);
            using var b = Load(Net, results);
            var (partial, whole) = partialFirst ? (a, b) : (b, a);
            foreach (var id in Net.Ids) Go(whole, results, "passes", id);
            Go(partial, results, "passes", P);
            runs.Add(Judge(results, project));
        }

        Assert.AreEqual(runs[0].ExitCode, runs[1].ExitCode, $"The process that ran only P loaded first:\n{runs[0].Stdout}Loaded last:\n{runs[1].Stdout}");
        Assert.AreEqual(runs[0].Stdout, runs[1].Stdout);
    });

    /// <summary>이름이 다른 두 어셈블리의 같은 ID는 입력의 잘못이므로 판정하지 않는다(65). 한쪽이 불러오기만 했어도, 어느 쪽이 먼저였어도 같다.</summary>
    [TestMethod]
    [DataRow("passes", true)]
    [DataRow("loaded only", true)]
    [DataRow("loaded only", false)]
    public void Same_ID_in_an_assembly_of_another_name_is_an_input_error(string how, bool otherLast) => InProject((results, project) =>
    {
        using var other = Build.Of([Controlled(P)], "Other.Tests");
        using var before = otherLast ? null : Start(other, results, how);
        using var tests = Load(Net, results);
        foreach (var id in Net.Ids) Go(tests, results, "passes", id);
        using var after = otherLast ? Start(other, results, how) : null;

        var run = Judge(results, project);

        Assert.AreEqual(65, run.ExitCode, run.Stdout + run.Stderr);
        Assert.Contains(P, run.Stderr, "The message names the ID.");
    });

    // ---- 5. 다른 세션 ----

    /// <summary>
    /// 막지 말아야 할 이웃: 앞 세션에서 일어난 일은 무엇이든 이번 세션의 통과를 막지 않는다. 앞 세션이 옛 빌드였고 그 뒤 지운 property가 있어도 그
    /// property는 리포트에 나오지 않는다. 그렇지 않으면 결과 폴더를 다시 쓰는 사용자는 다시는 0을 보지 못한다.
    /// </summary>
    [TestMethod]
    [DataRow("fails")]
    [DataRow("rejects")]
    [DataRow("cancels")]
    [DataRow("never ends")]
    [DataRow("loaded only")]
    public void Earlier_session_does_not_hold_this_one_back(string how)
    {
        using var old = Build.Of([Controlled(P), Controlled("Sample.Kept.Removed")], "Kept.Tests", "before the property was removed");
        InProject((results, project) =>
        {
            foreach (var build in (Build[])[old, Net])
            {
                Restore(results, []);
                using var earlier = Start(build, results, how, Earlier);
                using var tests = Load(Net, results);
                foreach (var id in Net.Ids) Go(tests, results, "passes", id);

                var run = JudgeRejecting(results, project);

                CollectionAssert.AreEqual((string[])[P, Q], run.Ids, run.Stdout);
                foreach (var id in Net.Ids) AssertVerdict(run, id, (Proven, 0), $"{(build == Net ? "the same build" : "an older build")} {how} in the earlier session.");
            }
        });
    }

    // ---- 파일 ----

    /// <summary>
    /// 모두 증명된 세션의 파일을 하나씩 지우거나 자른다. 어느 것도 0이 아니다. 목록을 잃은 어셈블리의 property가 리포트에서 조용히 빠지면 나머지만으로 0이
    /// 된다. 쓰다 만 임시 파일이 남은 것은 판정을 바꾸지 않는다.
    /// </summary>
    [TestMethod]
    public void Missing_or_truncated_file_is_never_proven()
    {
        using var third = Build.Of([Controlled("Sample.Kept.Third")], "Third.Tests");
        InProject((results, project) =>
        {
            foreach (var build in (Build[])[Net, third])
            {
                using var process = Load(build, results);
                foreach (var id in build.Ids) Go(process, results, "passes", id);
            }

            var files = Snapshot(results);
            File.WriteAllBytes(Path.Combine(results, files[0].Name + "." + Guid.NewGuid().ToString("N") + ".tmp"), files[0].Bytes[..(files[0].Bytes.Length / 2)]);
            var whole = JudgeRejecting(results, project);
            Assert.AreEqual(0, whole.ExitCode, "Precondition: the whole session is proven.\n" + whole.Stdout + whole.Stderr);

            List<string> wrong = [];
            foreach (var (name, bytes) in files)
            {
                foreach (var (damage, left) in ((string, byte[]?)[])[("missing", null), ("cut in half", bytes[..(bytes.Length / 2)]), ("empty", [])])
                {
                    Restore(results, left is null ? [.. files.Where(f => f.Name != name)] : [.. files.Where(f => f.Name != name), (name, left)]);
                    if (JudgeRejecting(results, project) is { ExitCode: 0 } run) wrong.Add($"{name} {damage}: {string.Join(", ", run.Ids)}");
                }
            }

            Assert.IsEmpty(wrong, "Exit code 0 although a file was damaged:\n" + string.Join("\n", wrong));
        }, Net, third);
    }

    /// <summary>앞 세션들이 남긴 파일의 이름. 이번 세션의 프로세스가 쓴 것은 그 뒤에 새로 생기거나 바뀐 파일이다. 파일 이름이 무엇인지는 보지 않는다.</summary>
    static List<(string Name, byte[] Bytes)> LeaveEarlierSessions(string results)
    {
        foreach (var session in (string[])["ci-1231-1", "ci-1232-1", Earlier])
        {
            using var process = Load(Net, results, session);
            foreach (var id in Net.Ids) Go(process, results, "passes", id, session);
        }

        return Snapshot(results);
    }

    static void RunThisSession(string results)
    {
        using var process = Load(Net, results);
        foreach (var id in Net.Ids) Go(process, results, "passes", id);
    }

    /// <summary>
    /// 두고 쓰는 결과 폴더(--results)에 다른 세션의 망가진 파일이 남아 있다. 그 파일은 이번 세션의 증거가 아니므로 이번 세션을 막지 않는다. 막으면 누가 지울
    /// 때까지 모든 리포트가 65다. 망가진 파일은 안에 적은 세션을 알릴 수 없으므로, 열지 않고도 어느 세션의 것인지 알아야 한다.
    /// </summary>
    [TestMethod]
    [DataRow("cut in half")]
    [DataRow("empty")]
    [DataRow("not JSON")]
    public void Damaged_file_of_another_session_does_not_block_this_one(string damage) => InProject((results, project) =>
    {
        var earlier = LeaveEarlierSessions(results);
        RunThisSession(results);
        var whole = JudgeRejecting(results, project);
        Assert.AreEqual(0, whole.ExitCode, "Precondition: this session is proven.\n" + whole.Stdout + whole.Stderr);
        foreach (var (name, bytes) in earlier)
        {
            var path = Path.Combine(results, name);
            Assert.IsTrue(File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes), $"Precondition: this session left {name} alone.");
            File.WriteAllBytes(path, damage switch { "cut in half" => bytes[..(bytes.Length / 2)], "empty" => [], _ => Encoding.UTF8.GetBytes("<<<<<<< HEAD") });
        }

        var run = JudgeRejecting(results, project);

        Assert.AreEqual(0, run.ExitCode, run.Stdout + run.Stderr);
        Assert.AreEqual(whole.Stdout, run.Stdout);
    });

    /// <summary>
    /// 다른 세션의 파일이 쌓여도 이번 세션이 느려지지 않는다. 시간을 재지 않고, 다른 세션의 파일을 열지 않는 것으로 본다. 아무도 열 수 없게 잠가 둔 채
    /// 엔진이 쓰고 리포트가 판정한다. 어셈블리는 모두 이번 세션이 불러온 것이다. 이번에 불러오지 않은 어셈블리의 목록은 not-run을 알리려고 읽어야 하므로
    /// (SessionTests.Assembly_that_did_not_run_in_this_session_is_not_run) 여기서 보지 않는다.
    /// </summary>
    [TestMethod]
    public void Files_of_other_sessions_are_not_opened() => InProject((results, project) =>
    {
        var earlier = LeaveEarlierSessions(results);
        List<FileStream> locked = [.. earlier.Select(f => new FileStream(Path.Combine(results, f.Name), FileMode.Open, FileAccess.Read, FileShare.None))];
        try
        {
            RunThisSession(results);

            var run = JudgeRejecting(results, project);

            foreach (var id in Net.Ids) AssertVerdict(run, id, (Proven, 0), id);
        }
        finally
        {
            locked.ForEach(f => f.Dispose());
        }
    });

    /// <summary>
    /// 이번 세션이 불러오지도 참조하지도 않은 어셈블리의 목록이 망가졌다. 무엇이 돌지 않았는지 알 수 없으므로 조용히 빼지 않고, 파일을 이르며 2로 끝난다.
    /// 이번 세션의 판정은 그대로 보인다. 같은 자리의 온전한 목록도 2다(SessionTests.Assembly_that_did_not_run_in_this_session_is_not_run).
    /// </summary>
    [TestMethod]
    public void Damaged_list_of_an_assembly_that_did_not_run_is_named_and_leaves_work() => InProject((results, project) =>
    {
        using (var gone = Build.Of([Controlled("Sample.Kept.Gone")], "Gone.Tests"))
        using (var process = Load(gone, results, Earlier))
        {
            Go(process, results, "passes", "Sample.Kept.Gone", Earlier);
        }

        var list = Directory.GetFiles(results, "*.ids.json").Single();
        File.WriteAllBytes(list, File.ReadAllBytes(list)[..40]);
        RunThisSession(results);

        var run = JudgeRejecting(results, project);

        foreach (var id in Net.Ids) AssertVerdict(run, id, (Proven, 2), id);
        Assert.Contains(Path.GetFileName(list), run.Stderr);
    });

    /// <summary>이번 세션의 파일이 망가졌으면 여전히 판정하지 않는다(65). 다른 세션의 망가진 파일을 넘기려다 이것까지 넘기면 잃은 결과를 아무도 모른다.</summary>
    [TestMethod]
    public void Damaged_file_of_this_session_is_still_an_input_error() => InProject((results, project) =>
    {
        var earlier = LeaveEarlierSessions(results).ToDictionary(f => f.Name, f => f.Bytes, StringComparer.Ordinal);
        RunThisSession(results);
        var all = Snapshot(results);
        var own = all.Where(f => !earlier.TryGetValue(f.Name, out var before) || !before.AsSpan().SequenceEqual(f.Bytes)).ToList();
        Assert.HasCount(1 + Net.Ids.Count, own, "Precondition: one list and one result per property.");

        foreach (var (name, bytes) in own)
        {
            foreach (var left in (byte[][])[bytes[..(bytes.Length / 2)], []])
            {
                Restore(results, [.. all.Where(f => f.Name != name), (name, left)]);

                var run = Judge(results, project);

                Assert.AreEqual(65, run.ExitCode, $"{name}, {left.Length} bytes left\n{run.Stdout}{run.Stderr}");
                Assert.Contains(name, run.Stderr);
            }
        }
    });

    // ---- 두 프로세스가 동시에 쓴다 ----

    const string ChildVariable = "PROOFMARK_TEST_KEPT_CHILD";
    const string FailInOne = "fail in one of them";
    const string PassInBoth = "pass in both";
    const int Shared = 24;

    static string SharedId(int index) => string.Create(CultureInfo.InvariantCulture, $"Sample.Kept.Shared{index:00}");

    /// <summary>
    /// 같은 빌드의 두 프로세스가 같은 property들을 함께 돌려 거의 동시에 결과를 쓴다. 한쪽만 실패하면(번갈아) 모두 실패이고, 둘 다 통과하면 모두 통과다.
    /// 앞 결과를 읽고 판단한 뒤 쓰는 사이에 다른 프로세스가 끼어들면 실패가 사라진다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(FailInOne, "failed", 1)]
    [DataRow(PassInBoth, NotProven, 2)]
    public void Two_processes_writing_at_once_lose_nothing(string mode, string verdict, int exitCode)
    {
        var results = NewDirectory();
        var meeting = NewDirectory();
        try
        {
            using (var build = Build.Of([.. Enumerable.Range(0, Shared).Select(i => Controlled(SharedId(i)))], "Shared.Tests"))
                build.Save(Path.Combine(meeting.FullName, "Shared.Tests.dll"));

            var children = Task.WhenAll(((string[])["0", "1"]).Select(child => Task.Run(() => Harness.Process("dotnet",
            [
                "exec", typeof(KeptResultsTests).Assembly.Location,
                "--filter", $"FullyQualifiedName={typeof(KeptResultsTests).FullName}.{nameof(Child_runs_the_shared_properties)}",
                "--results-directory", Path.Combine(meeting.FullName, "test-results-" + child),
            ], new Dictionary<string, string?> { [ChildVariable] = $"{child}|{mode}|{meeting.FullName}", [ResultsVariable] = results.FullName, [ReplayVariable] = null }))))
                .GetAwaiter().GetResult();

            foreach (var (code, stdout, stderr) in children) Assert.AreEqual(0, code, Encoding.UTF8.GetString(stdout) + stderr);
            var run = Report(results.FullName);

            List<string> wrong = [.. Enumerable.Range(0, Shared).Select(SharedId).Where(id => run.Verdict(id) != verdict).Select(id => $"{id}: {run.Verdict(id)}")];
            Assert.IsEmpty(wrong, $"{wrong.Count} of {Shared} properties are not {verdict}:\n{string.Join("\n", wrong)}\n{run.Stderr}");
            Assert.AreEqual(exitCode, run.ExitCode, run.Stderr);
        }
        finally
        {
            Delete(results);
            Delete(meeting);
        }
    }

    /// <summary>
    /// 위 테스트가 띄운 자식 프로세스에서만 일한다. property마다 다른 자식이 같은 본문에 들어올 때까지 기다린 뒤 끝낸다. 통과하는 쪽은 조금씩 다르게
    /// 늦춰, 어느 쪽이 먼저 쓰는지가 property마다 갈린다.
    /// </summary>
    [TestMethod]
    public void Child_runs_the_shared_properties()
    {
        if (Environment.GetEnvironmentVariable(ChildVariable) is not { } child) return;
        var parts = child.Split('|', 3);
        var (me, meeting) = (int.Parse(parts[0], CultureInfo.InvariantCulture), parts[2]);
        var results = Environment.GetEnvironmentVariable(ResultsVariable)!;
        using var build = Build.Load(Path.Combine(meeting, "Shared.Tests.dll"), [.. Enumerable.Range(0, Shared).Select(SharedId)], "Shared.Tests");
        for (var i = 0; i < Shared; i++)
        {
            var index = i;
            var id = SharedId(i);
            var fails = parts[1] == FailInOne && i % 2 == me;
            var met = false;
            Exception? outcome = null;
            With((_, _, _) =>
            {
                if (!met)
                {
                    met = true;
                    File.WriteAllText(Path.Combine(meeting, $"{id}.{me}"), "");
                    Assert.IsTrue(SpinWait.SpinUntil(() => File.Exists(Path.Combine(meeting, $"{id}.{1 - me}")), TimeSpan.FromMinutes(1)), "The other process did not come.");
                }

                if (fails) throw new InvalidOperationException("refuted");
                Thread.Sleep(index % 6 * 2);
            }, () => outcome = build.RunInto(results, [id])[id]);

            if (fails) Assert.IsInstanceOfType<PropertyFailedException>(outcome, id);
            else Assert.IsNull(outcome, $"{id}: {outcome}");
        }
    }
}
