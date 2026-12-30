using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// stub의 틀린 답을 받으면 앱을 끝내거나 끝나지 않는 property가 있어도, 그것만 증명되지 않고 같은 앱의 나머지는 제 판정과 제 까닭을 받는다(#273). 원래 코드에서는 모두 곧 끝나고 통과한다. 이웃은 그런 property의 앞과 뒤에 맞는 것(Right)과
/// 약한 것(Weak)을 하나씩 둔다: 앞의 것은 이미 돈 결과를 잃지 않아야 하고, 뒤의 것은 다시 돌아야 한다.
/// 비동기 property가 실패한 바로 뒤에 도는 끝나지 않는 property는 앱을 따로 둔다(After): 그 자리에서는 끊는 방법이 듣지 않을 수 있다.
/// 정리 단계에서 파일을 닫는 앱과 스스로 끝나는 앱도 여기서 본다: 앱이 언제 끝나는지에 기대는 도구는 이런 앱의 증명을 잃는다. 틀린 제품이 닫지 않은 파일과 포트를 다음 실행이 다시 얻는지도 본다(Q596).
/// 판정이나 사본이 오래 걸리는 앱(Long, Watched, Ended, Crowded)과 느린 앱(이름이 Slow로 시작한다), 제 한도를 두고 기다리는 앱(Timed로 시작한다)도 함께 돌린다: 기다리는 동안 다른 앱이 돈다.
/// 솔루션 하나(Dying.slnx)를 클래스에서 진짜 명령으로 한 번 빌드해 돌리고, 테스트마다 그 결과를 나눠 본다. 환경 변수를 바꾸는 명령을 부르므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubDyingTests
{
    /// <summary>
    /// 앱을 끝내거나 끝나지 않는 property. Reasons는 맞는 까닭들이다: 끝내는 호출을 도구가 미리 막으면 blocked이고, 막지 않아 앱이 죽으면 crashed다. 앱을 죽이지 않은 예외는 threw이고, Exception이 그 이름이다.
    /// 메모리는 예외로 끝나기도 하고 앱을 죽이기도 하므로 판정만 본다.
    /// </summary>
    sealed record Death(string App, string Name, string[] Reasons, string Body, string? Exception = null)
    {
        public string Id => $"{App}.{Name}";
    }

    /// <summary>프레임워크마다 하나, 비동기 property가 예외로 실패한 바로 뒤에 끝나지 않는 property가 도는 앱. 프레임워크는 그 예외를 잡은 자리 안에서 다음 테스트를 부르기도 한다.</summary>
    static readonly string[] After = ["AfterMSTest", "AfterXUnit"];

    static TestFramework FrameworkOf(string app) => TestFramework.Of(After.Contains(app) ? app["After".Length..] : "MSTest");

    static readonly Death[] Deaths =
    [
        new("Dying", "Exit", ["blocked", "crashed"], "if (Calc.Add(a, 1) != a + 1) Environment.Exit(3);"),
        new("Dying", "Kill", ["blocked", "crashed"], "if (Calc.Add(a, 1) != a + 1) Process.GetCurrentProcess().Kill();"),
        // 앱의 힙은 640MB까지다. 맞는 답에서는 사례마다 48MB를 받으므로, 사례 다섯의 것이 하나도 치워지지 않아도 들어간다. 그 한도가 없는 곳에서 돌아도 1GB에서 멈춘다. 큰 덩어리로 받으면 실패한 뒤에도
        // 런타임이 쓸 만큼은 남는다.
        new("Dying", "Memory", [], """
            List<byte[]> held = [];
            while (!Calc.Enough(held.Count)) held.Add(held.Count < 64 ? new byte[16 << 20] : throw new InvalidOperationException("The heap has no limit."));
            Assert.HasCount(3, held);
            """),

        new("Endless", "Loop", ["endless"], """
            var n = 0;
            while (!Calc.Enough(n)) n++;
            Assert.AreEqual(3, n);
            """),
        new("Endless", "Recursion", ["endless"], "Assert.AreEqual(3, await Count(0));"),
        new("Endless", "Wait", ["endless"], """
            using var done = new ManualResetEventSlim();
            Calc.Tell(done.Set);
            done.Wait();
            Assert.IsTrue(done.IsSet);
            """),
        new("Endless", "WaitAsync", ["endless"], """
            var done = new TaskCompletionSource();
            Calc.Tell(done.SetResult);
            await done.Task;
            Assert.IsTrue(done.Task.IsCompleted);
            """),
        new("Endless", "ReadAsync", ["endless"], """
            var told = Channel.CreateUnbounded<int>();
            Calc.Tell(() => told.Writer.TryWrite(a));
            Assert.AreEqual(a, await told.Reader.ReadAsync());
            """),

        // 런타임을 거치지 않는 끝. 도구가 막지 않으면 앱은 아무 정리도 하지 못하고 죽는다.
        new("Native", "End", ["blocked", "crashed"], "if (Calc.Add(a, 1) != a + 1) Machine.End();"),

        // 도구가 없으면 앱이 죽고, Windows에서는 런타임이 이벤트 로그에 적고 알리는 창을 띄울 수 있는 끝. 스택은 넘치기 전에 멈추고 스레드의 예외는 그 사례의 것으로 받으므로, 앞의 것과 뒤의 것은 앱을 죽이지 않는다.
        new("Broken", "StackOverflow", ["threw"], "Assert.AreEqual(3, Walk(0));", "System.InsufficientExecutionStackException"),
        new("Broken", "FailFast", ["blocked", "crashed"], """if (Calc.Add(a, 1) != a + 1) Environment.FailFast("a wrong answer");"""),
        new("Broken", "Thread", ["threw"], """
            var thread = new Thread(() =>
            {
                if (Calc.Add(a, 1) != a + 1) throw new InvalidOperationException("a wrong answer");
            });
            thread.Start();
            thread.Join();
            """, "System.InvalidOperationException"),

        // 제품의 답을 기다리는 반복, 신호를 기다리는 막힘, 아무것도 부르지 않는 반복.
        .. After.SelectMany(app => (Death[])
        [
            new(app, "Answer", ["endless"], "var n = 0;\nwhile (!Calc.Enough(n)) n++;\n" + FrameworkOf(app).AreEqual("3", "n")),
            new(app, "Signal", ["endless"], "using var done = new ManualResetEventSlim();\nCalc.Tell(done.Set);\ndone.Wait();\n" + FrameworkOf(app).IsTrue("done.IsSet")),
            new(app, "Nothing", ["endless"], "var right = Calc.Add(a, 1) == a + 1;\nwhile (!right)\n{\n}\n\n" + FrameworkOf(app).IsTrue("right")),
        ]),
    ];

    /// <summary>xUnit의 실행기. 앱을 직접 띄우면 Console은 xUnit의 명령줄로, Platform은 Microsoft.Testing.Platform의 명령줄로 돈다.</summary>
    static readonly string[] Runners = ["Console", "Platform"];

    static IEnumerable<string> Late(params string[] kinds) => from kind in kinds from runner in Runners select kind + runner;

    /// <summary>
    /// Broken은 Windows에서 이벤트 로그에 적히고 알리는 창을 띄울 수 있다. 스스로 끝내는 앱(Ending, Watched, Ended)도 제품이 틀리면 그럴 수 있다(끝내는 호출을 예외로 막으면 아무도 잡지 않는다). 모두 화면 앞에 사람이 없을 때만 돌린다.
    /// </summary>
    static readonly string[] Apps = ["Dying", "Endless", "Native", .. After, "Closing", "Shutting", "Crowded", "SlowStart", "SlowFailure", "SlowWait", "SlowAlways", "SlowRare", "TimedTask", "TimedSpin", "TimedToken", "TimedLoop", "TimedLong", "TimedMany", .. Late("Long"), .. StubApps.Unattended ? (string[])["Broken", "Ending", "Leaving", "Starting", .. Late("Watched", "Ended")] : []];

    static DirectoryInfo root = null!;
    static AppsRun run = null!;

    /// <summary>앱이 남긴 쪽지와 그것을 받은 때. Tick은 그때까지 0.1초를 센 수다: 바쁜 컴퓨터에서는 도구가 재는 시간도 함께 늘어나므로 시계보다 덜 흔들린다.</summary>
    static readonly ConcurrentQueue<(TimeSpan At, int Tick, string[] Note)> heard = new();

    static int ticks;

    [ClassInitialize]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-dying-");
        StubApps.Solution(root.FullName, "Dying.slnx", Apps);
        CreateProduct(root.FullName);
        foreach (var app in Apps.Intersect(Deaths.Select(d => d.App))) CreateDying(root.FullName, app);
        CreateClosing(root.FullName);
        CreateShutting(root.FullName);
        if (Apps.Contains("Ending")) CreateEnding(root.FullName);
        if (Apps.Contains("Leaving")) CreateLeaving(root.FullName);
        if (Apps.Contains("Starting")) CreateStarting(root.FullName);
        CreateCrowded(root.FullName);
        CreateSlowApps(root.FullName);
        CreateTimed(root.FullName);
        foreach (var app in Apps.Intersect(Late("Long", "Watched", "Ended"))) CreateLate(root.FullName, app);
        var clock = Stopwatch.StartNew();
        using var ticking = new Timer(_ => Interlocked.Increment(ref ticks), null, 100, 100);
        run = AppsRun.Of(root.FullName, "Dying.slnx", (name, _) => heard.Enqueue((clock.Elapsed, Volatile.Read(ref ticks), name.Split('_'))));
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        if (root is not null) Delete(root);
    }

    /// <summary>그 앱을 여기서 돌리지 않으면 건너뛰고, 돌리려 했는데 돌지 않았으면 떨어진다. 앱 하나가 잘못되어도 다른 앱의 테스트는 저의 것을 본다.</summary>
    static void Needs(string app)
    {
        if (!Apps.Contains(app)) Assert.Inconclusive("On Windows such an end can open an error window, so this runs there only in CI.");
        if (!run.Cli.Ids.Any(id => id.StartsWith(app + ".", StringComparison.Ordinal))) Assert.Fail($"Precondition: {app}.Tests is built and run.\n{run.Cli.WholeStderr()}");
    }

    // ---- 앱을 끝내거나 끝나지 않는 property ----

    static IEnumerable<object[]> DeathIds => Deaths.Select(d => new object[] { d.App, d.Id });

    static IEnumerable<object[]> Told => Deaths.Where(d => d.Reasons.Length > 0).Select(d => new object[] { d.App, d.Id });

    static IEnumerable<object[]> DeathApps => Deaths.Select(d => d.App).Distinct().Select(app => new object[] { app });

    /// <summary>틀린 답에서 앱을 끝내거나 끝나지 않는 property는 단언으로 답을 물리치지 않았으므로 증명되지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(DeathIds))]
    public void Property_that_ends_the_app_or_never_ends_is_not_proven(string app, string id)
    {
        Needs(app);
        run.AssertNoneProven(app, $"{app}.Right.1", id);
    }

    /// <summary>까닭은 그 property가 한 일이다: 앱을 끝내려 한 것은 blocked나 crashed, 끝나지 않은 것은 endless, 앱을 죽이지 않은 예외는 threw와 그 예외의 이름.</summary>
    [TestMethod]
    [DynamicData(nameof(Told))]
    public void Property_that_ends_the_app_or_never_ends_is_told_why(string app, string id)
    {
        Needs(app);
        var death = Deaths.Single(d => d.Id == id);
        var told = run.Reasons(id);
        Assert.HasCount(2, told, run.About(id));
        Assert.IsTrue(told.All(death.Reasons.Contains), run.About(id));
        if (death.Exception is null) return;
        string?[] thrown = [.. run.Cli.Entry(id).GetProperty("notRejected").EnumerateArray().Select(stub => stub.TryGetProperty("exception", out var name) ? name.GetString() : null)];
        CollectionAssert.AreEqual((string?[])[death.Exception, death.Exception], thrown, run.About(id));
    }

    /// <summary>같은 앱의 맞는 이웃은 앞에 있든 뒤에 있든 증명된다.</summary>
    [TestMethod]
    [DynamicData(nameof(DeathApps))]
    public void Neighbour_of_such_a_property_is_proven(string app)
    {
        Needs(app);
        string[] lost = [.. Neighbours(app, "Right").Where(id => run.Cli.Verdict(id) != Proven)];
        Assert.IsEmpty(lost, string.Join("\n", lost.Select(run.About)));
    }

    /// <summary>같은 앱의 약한 이웃은 저에게 맞는 까닭만 듣는다: 틀린 답에서도 통과했다(passed). 이웃이 앱을 끝낸 일이나 결과가 없다는 말을 듣지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(DeathApps))]
    public void Weak_neighbour_of_such_a_property_is_told_its_own_reason(string app)
    {
        Needs(app);
        string[] wrong = [.. Neighbours(app, "Weak").Where(id => run.Cli.Verdict(id) != NotProven || !run.Reasons(id).SequenceEqual(["passed", "passed"]))];
        Assert.IsEmpty(wrong, string.Join("\n", wrong.Select(run.About)));
    }

    static IEnumerable<string> Neighbours(string app, string kind) => Enumerable.Range(1, Deaths.Count(d => d.App == app) + 1).Select(n => $"{app}.{kind}.{n}");

    /// <summary>명령이 끝나면 앱의 프로세스는 하나도 남지 않는다. 끝나지 않는 property를 돌리던 것도 같다. 프로세스는 쪽지에 적힌 번호로 찾는다.</summary>
    [TestMethod]
    public void No_process_of_the_apps_is_left()
    {
        // 앱마다 시작할 때 남기는 것(자리_앱_프로세스)만 본다.
        var ran = run.Notes.Select(n => n.Split('_')).Where(n => n.Length == 3).Select(n => int.Parse(n[2], CultureInfo.InvariantCulture)).ToHashSet();
        Assert.IsGreaterThan(Apps.Length, ran.Count, "Precondition: every process left a note.");
        List<string> left = [];
        foreach (var process in System.Diagnostics.Process.GetProcesses())
        {
            using (process)
            {
                if (ran.Contains(process.Id) && (process.ProcessName == "dotnet" || Apps.Any(a => process.ProcessName == a + ".Tests"))) left.Add($"{process.ProcessName} {process.Id}");
            }
        }

        Assert.IsEmpty(left, string.Join(", ", left));
    }

    // ---- 끝에서 정리하는 앱 ----

    /// <summary>
    /// 혼자 쓰는 파일을 준비 단계에서 열고 끝에서 제품이 닫는 앱. 닫는 때는 클래스의 정리(Class), 어셈블리의 정리(Assembly), 프로세스의 끝(Exit)이다. 제품이 stub이면 닫히지 않으므로, 다음 실행이 같은 파일을 열 수 있어야 한다.
    /// </summary>
    [TestMethod]
    [DataRow("Class")]
    [DataRow("Assembly")]
    [DataRow("Exit")]
    public void App_that_closes_its_file_at_the_end_is_proven(string end)
    {
        Needs("Closing");
        run.AssertProven($"Closing.{end}.Right");
        run.AssertNoneProven("Closing", $"Closing.{end}.Right", $"Closing.{end}.Weak");
    }

    static IEnumerable<object[]> ShuttingRights => Shuttings.Where(s => !s.Name.EndsWith("Weak", StringComparison.Ordinal)).Select(s => new object[] { "Shutting." + s.Name });

    static IEnumerable<object[]> ShuttingWeaks => Shuttings.Where(s => s.Name.EndsWith("Weak", StringComparison.Ordinal)).Select(s => new object[] { "Shutting." + s.Name });

    /// <summary>
    /// 사례 안에서 제품을 닫는 property. 닫는 메서드가 하는 일만 보는 것(이름마다 하나), 혼자 연 파일을 닫고 읽는 것(File), 정해진 포트의 서버에 묻고 멈추는 것(Port)은 증명된다. 닫는 메서드가 틀리면 파일과 포트가
    /// 남지만, 다음 실행이 다시 얻는다. 클래스의 정리나 테스트마다의 정리가 닫는 메서드(Class)나 다른 이름의 메서드(Released)로 파일을 놓는 것도 같다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ShuttingRights))]
    public void Property_that_closes_the_product_in_its_own_case_is_proven(string id)
    {
        Needs("Shutting");
        run.AssertProven(id);
    }

    /// <summary>
    /// 닫는 앱의 약한 property는 증명되지 않는다: 닫기만 하고 아무것도 보지 않는 것, 답을 버리고 정리 코드가 적어 둔 제품의 답과 견주기만 하는 것(NotedWeak는 보통 메서드의 답, NotedCloseWeak는 닫는 메서드의 답).
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ShuttingWeaks))]
    public void Weak_property_that_closes_the_product_is_not_proven(string id)
    {
        Needs("Shutting");
        run.AssertNoneProven("Shutting", "Shutting.File", id);
    }

    /// <summary>제 Main이 있고 Environment.Exit로 끝나는 앱도 같은 판정을 받는다.</summary>
    [TestMethod]
    public void App_that_ends_itself_is_proven()
    {
        Needs("Ending");
        run.AssertProven("Ending.Right");
        run.AssertNoneProven("Ending", "Ending.Right", "Ending.Weak");
    }

    /// <summary>stub 실행에서만, 프로세스가 끝날 때의 정리가 예외를 던지는 앱. 그 전에 끝난 property의 판정은 남는다.</summary>
    [TestMethod]
    public void App_whose_cleanup_throws_in_a_stub_run_keeps_its_verdicts()
    {
        Needs("Leaving");
        run.AssertProven("Leaving.Right");
        run.AssertNoneProven("Leaving", "Leaving.Right", "Leaving.Weak");
    }

    /// <summary>stub 실행에서만 모듈 초기화가 예외를 던지는 앱. 테스트가 하나도 돌지 못하므로 증명되지 않고, 글에 그 예외의 말이 나온다.</summary>
    [TestMethod]
    public void App_that_cannot_start_in_a_stub_run_is_told_why()
    {
        Needs("Starting");
        Assert.AreEqual(NotProven, run.Cli.Verdict("Starting.Right"), run.About("Starting.Right"));
        Assert.Contains(StartsNowhereElse, run.Cli.Stderr, run.About("Starting.Right"));
    }

    // ---- 테스트가 끝난 뒤의 판정 ----

    static IEnumerable<object[]> EveryRunner => Runners.Select(runner => new object[] { runner });

    /// <summary>Long의 판정이 테스트가 끝난 뒤 적어도 이만큼 걸려야 한다. xUnit의 실행기가 테스트가 끝난 뒤 기다려 주는 시간(11초쯤)보다 길다.</summary>
    static readonly TimeSpan Outlasting = TimeSpan.FromSeconds(15);

    /// <summary>테스트가 끝난 뒤의 판정이 xUnit의 실행기가 기다리는 시간보다 오래 걸려도 모든 property가 판정을 받는다(Q597).</summary>
    [TestMethod]
    [DynamicData(nameof(EveryRunner))]
    public void Judgement_that_outlasts_the_runner_loses_no_verdict(string runner)
    {
        AssertJudged("Long" + runner);

        var longest = Hosts("Long" + runner).Max(host => Last(host, "case") - First(host, "ended"));
        Assert.IsGreaterThanOrEqualTo(Outlasting, longest, $"Precondition: a case still ran {Outlasting.TotalSeconds} seconds after the tests ended.");
    }

    /// <summary>테스트가 끝난 뒤 남은 프로세스를 끝내려고 앱이 띄운 스레드와 타이머가 판정 도중에 Environment.Exit를 부른다. 판정을 마칠 때까지 끝나지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(EveryRunner))]
    public void Exit_from_the_background_waits_for_the_judgement(string runner)
    {
        AssertJudged("Watched" + runner);

        foreach (var caller in (string[])["exit-thread", "exit-timer"])
            Assert.IsTrue(Hosts("Watched" + runner).Any(host => host.Any(n => n.Note[0] == caller) && Last(host, "case") > First(host, caller)), $"Precondition: a case ran after {caller}.");
    }

    /// <summary>테스트가 끝나면 제 Main이 Environment.Exit로 끝내는 xUnit 앱도 모든 property가 판정을 받는다.</summary>
    [TestMethod]
    [DynamicData(nameof(EveryRunner))]
    public void App_whose_Main_ends_it_after_the_tests_loses_no_verdict(string runner)
    {
        AssertJudged("Ended" + runner);

        Assert.IsTrue(Hosts("Ended" + runner).Any(host => host.Any(n => n.Note[0] == "exit-main")), "Precondition: Main ended a stub run.");
    }

    static void AssertJudged(string app)
    {
        Needs(app);
        // 앱이 판정 도중에 끝났으면 언제 끝났는지 보인다.
        var times = from note in heard
                    where note.Note.Length == 5 && note.Note[2] == app
                    group note by $"{note.Note[1]} {note.Note[3]}" into host
                    select $"{host.Key}: {string.Join(", ", from note in host group note.At.TotalSeconds by note.Note[0] into what select string.Create(CultureInfo.InvariantCulture, $"{what.Key} x{what.Count()} at {what.Min():0.0}..{what.Max():0.0} s"))}";
        var told = string.Join("\n", times);
        foreach (var name in (string[])[.. Enumerable.Range(1, 3).Select(n => $"Right.{n}"), .. Enumerable.Range(1, SlowOnes(app)).Select(n => $"Slow.{n}")])
            Assert.AreEqual(Proven, run.Cli.Verdict($"{app}.{name}"), $"{run.About($"{app}.{name}")}\n{told}\n{run.Cli.WholeStderr()}");
        foreach (var n in Enumerable.Range(1, 3))
            CollectionAssert.AreEqual((string[])["passed", "passed"], run.Reasons($"{app}.Weak.{n}"), $"{run.About($"{app}.Weak.{n}")}\n{told}");
    }

    /// <summary>그 앱의 stub 실행 가운데 테스트가 끝난 것이 남긴 쪽지. 프로세스마다 나눈다. 쪽지의 이름은 무엇_자리_앱_프로세스_GUID다.</summary>
    static List<List<(TimeSpan At, int Tick, string[] Note)>> Hosts(string app)
    {
        List<List<(TimeSpan At, int Tick, string[] Note)>> hosts =
        [
            .. from note in heard
               where note.Note.Length == 5 && note.Note[1] == "copy" && note.Note[2] == app
               group note by note.Note[3] into host
               where host.Any(n => n.Note[0] == "ended") && host.Any(n => n.Note[0] == "case")
               select host.ToList(),
        ];
        Assert.IsNotEmpty(hosts, $"Precondition: the tests of {app} ended on a stub.");
        return hosts;
    }

    static TimeSpan First(List<(TimeSpan At, int Tick, string[] Note)> host, string what) => host.First(n => n.Note[0] == what).At;

    static TimeSpan Last(List<(TimeSpan At, int Tick, string[] Note)> host, string what) => host.Last(n => n.Note[0] == what).At;

    /// <summary>
    /// 허락한 폴더에 작은 파일이 많으면 사본을 뜨는 데 몇 초가 걸린다. 그 시간은 사례의 한도(Q548)에 들지 않는다: 그 폴더의 파일을 읽는 맞는 property는 처음 읽는 것(First)도 나중에 읽는 것(Later)도 증명되고,
    /// 약한 것은 틀린 답에서도 통과했다는 말을 듣는다.
    /// </summary>
    [TestMethod]
    public void Time_to_copy_an_allowed_folder_is_not_the_time_of_a_case()
    {
        Needs("Crowded");
        run.AssertProven("Crowded.First");
        run.AssertProven("Crowded.Later");
        run.AssertNoneProven("Crowded", "Crowded.First", "Crowded.Weak");
        CollectionAssert.AreEqual((string[])["passed", "passed"], run.Reasons("Crowded.Weak"), run.About("Crowded.Weak"));
    }

    // ---- 느린 property ----

    /// <summary>
    /// 처음 한 번 하는 일. 0.1초짜리가 이만큼이라 한 사례의 한도(3초, Q548)의 두 배다. 끝나야 남는다.
    /// <list type="bullet">
    /// <item>SlowStart: 어느 코드에서나 첫 사례에 식을 새로 컴파일해 부른다. 큰 라이브러리를 처음 부를 때처럼 거의 모두가 코드를 준비하는 시간이다. 바쁜 컴퓨터에서는 더 걸린다.</item>
    /// <item>SlowFailure: 틀린 답을 처음 보았을 때만 같은 일을 한다. 실패를 설명하는 라이브러리를 그때 부르는 것과 같다.</item>
    /// <item>SlowWait: 어느 코드에서나 첫 사례에 기다린다. DB 서버에 처음 잇거나 이 컴퓨터의 이름을 처음 찾을 때와 같다. 도중에 끊기면 다음에 처음부터 기다린다. 틀린 코드에서만 기다리는 것은 끝나지 않는 것과 가를 수 없어 여기에 없다.</item>
    /// </list>
    /// </summary>
    const int FirstWork = 60;

    /// <summary>첫 사례에서만 몇 초가 걸리는 맞는 property는 증명된다(#246). 끝나지 않는 property의 앞에 있든 뒤에 있든(After) 같다.</summary>
    [TestMethod]
    [DataRow("SlowStart.Right")]
    [DataRow("SlowStart.After")]
    [DataRow("SlowFailure.Right")]
    [DataRow("SlowWait.Right")]
    public void Property_that_is_slow_only_the_first_time_is_proven(string id)
    {
        Needs(id.Split('.')[0]);
        run.AssertProven(id);
    }

    /// <summary>첫 사례가 느려도 약한 property는 증명되지 않고, 끝나지 않았다는 말이 아니라 틀린 답에서도 통과했다는 말을 듣는다.</summary>
    [TestMethod]
    [DataRow("SlowStart")]
    [DataRow("SlowFailure")]
    [DataRow("SlowWait")]
    public void Weak_property_that_is_slow_only_the_first_time_is_told_that_it_passed(string app) => AssertTold(app + ".Weak", "passed");

    /// <summary>모든 사례가 한도보다 오래 걸리는 맞는 property도 증명된다. 원래 코드에서도 그만큼(<see cref="EveryCase"/>) 걸린다.</summary>
    [TestMethod]
    public void Property_whose_every_case_is_slow_is_proven()
    {
        Needs("SlowAlways");
        run.AssertProven("SlowAlways.Right");
    }

    /// <summary>모든 사례가 느린 약한 property도 틀린 답에서 통과했다는 말을 듣는다.</summary>
    [TestMethod]
    public void Weak_property_whose_every_case_is_slow_is_told_that_it_passed() => AssertTold("SlowAlways.Weak", "passed");

    /// <summary>모든 사례가 느린 property도 틀린 답에서 끝나지 않으면 끊긴다. 느린 만큼 더 기다려 주어도 끝없이 기다리지는 않는다.</summary>
    [TestMethod]
    public void Property_whose_every_case_is_slow_is_cut_when_it_never_ends() => AssertTold("SlowAlways.Endless", "endless");

    /// <summary>SlowAlways의 사례 하나가 기다리는 시간(밀리초). 한 사례의 한도보다 길다.</summary>
    const int EveryCase = 4000;

    /// <summary>증명되지 않고, 두 stub의 까닭이 모두 <paramref name="reason"/>이다.</summary>
    static void AssertTold(string id, string reason)
    {
        Needs(id.Split('.')[0]);
        Assert.AreEqual(NotProven, run.Cli.Verdict(id), run.About(id));
        CollectionAssert.AreEqual((string[])[reason, reason], run.Reasons(id), run.About(id));
    }

    /// <summary>
    /// 한 번에 이만큼(초) 기다렸으면 오래 기다려 준 것이다. 짧게 끊는 것(3초)은 느린 컴퓨터에서 얼마나 늘어날지 모르므로(Intel Mac에서 8.5초를 보았다) 거기서 정하지 않는다.
    /// 근거: 도구는 오래 기다려 줄 때 12초보다 먼저 끊지 않는다. 더 늦을 수는 있다. 거기서 재는 단위 가운데 큰 것(쪽지 하나, 0.5초)을 뺐다.
    /// </summary>
    const double LongAttempt = 12 - 0.5;

    /// <summary>끝나지 않는 property 하나가 stub 하나에서 기다려도 되는 시간을 모두 합친 것(초). 한 번 오래 기다리고 두 번 짧게 끊으면 15초쯤이라, 그 두 배로 둔 가설이다.</summary>
    const int LongestWait = 30;

    /// <summary>
    /// 정말 끝나지 않는 property를 오래 기다려 주는 것은 stub마다 한 번이고, 나머지는 전처럼 끊는다. 이 property는 짧게 기다리기를 되풀이하므로 제 한도를 둘 수도 있었고, 도구는 그것을 미리 알 수 없다.
    /// 시계로 재지 않고 짧은 기다림을 세면 바쁜 컴퓨터에서도 덜 흔들린다.
    /// </summary>
    [TestMethod]
    public void Property_that_never_ends_beside_a_slow_start_is_waited_for_only_once()
    {
        AssertTold("SlowStart.Endless", "endless");

        // 프로세스마다, 시도마다 기다린 시간(초). 쪽지 하나가 0.5초다.
        List<List<double>> hosts =
        [
            .. from note in heard
               where note.Note.Length == 5 && note.Note[1] == "copy" && note.Note[2] == "SlowStart" && note.Note[0].StartsWith("waited-", StringComparison.Ordinal)
               group note.Note[0] by note.Note[3] into host
               select (from attempt in host group attempt by attempt into notes select notes.Count() / 2.0).ToList(),
        ];
        var told = string.Join(", ", hosts.Select(host => string.Join(" + ", host.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s:0.0} s")))));
        Console.WriteLine($"SlowStart.Endless waited in stub runs: {told}");
        Assert.IsNotEmpty(hosts, "Precondition: a stub run waited for a case that never ends.");
        Assert.IsTrue(hosts.TrueForAll(host => host.Count(s => s >= LongAttempt) <= 1), $"A stub run waited long more than once: {told}");
        Assert.IsTrue(hosts.TrueForAll(host => host.Sum() <= LongestWait), $"A stub run waited more than {LongestWait} seconds: {told}");
    }

    /// <summary>시간을 재지도, 기다릴 길이를 넘기지도 않는 property는 스스로 그만둘 수 없으므로 한 번도 오래 기다려 주지 않는다. 시도마다 시작할 때 쪽지를 남기고, 같은 프로세스의 다음 쪽지까지를 잰다.</summary>
    [TestMethod]
    [DataRow("Wait")]
    [DataRow("WaitAsync")]
    [DataRow("ReadAsync")]
    public void Property_that_cannot_stop_waiting_by_itself_is_never_waited_for_long(string name)
    {
        AssertTold("Endless." + name, "endless");

        // 이 쪽지는 어디서 도는지 말하지 않으므로, 앱이 시작할 때 남긴 쪽지로 stub 실행의 프로세스를 안다.
        HashSet<string> copies = [.. from note in heard where note.Note is ["copy", "Endless", _] select note.Note[2]];
        var attempts = (from note in heard
                        where note.Note is [var what, "Endless", var process, _] && what.StartsWith("begin-", StringComparison.Ordinal) && copies.Contains(process)
                        group note by note.Note[2] into host
                        from pair in host.Zip(host.Skip(1))
                        where pair.First.Note[0] == "begin-" + name
                        select (pair.Second.Tick - pair.First.Tick) / 10.0).ToList();
        var told = string.Join(", ", attempts.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s:0.0} s")));
        Console.WriteLine($"Endless.{name} was cut in stub runs after {told}");
        Assert.IsNotEmpty(attempts, "Precondition: something else ran after a case that never ends.");
        Assert.IsTrue(attempts.TrueForAll(s => s < LongAttempt), $"A stub run waited long: {told}");
    }

    // ---- 제 한도를 두고 기다리는 property ----

    /// <summary>
    /// 제 한도(<paramref name="seconds"/>)까지 기다린 뒤 답을 단언하는 맞는 property는 증명된다(#246). 원래 코드에서는 신호가 곧 오고, 틀린 코드에서는 오지 않아 한도까지 기다린다.
    /// <list type="bullet">
    /// <item>TimedTask: Task.WaitAsync가 던진 예외를 받아 단언으로 바꾼다.</item>
    /// <item>TimedSpin: SpinWait.SpinUntil의 답을 단언한다.</item>
    /// <item>TimedToken: 시간이 지나면 꺼지는 CancellationTokenSource로 그만두고 단언한다.</item>
    /// <item>TimedLoop: 쉬지 않고 제품에 묻는다. 기다리는 시간은 짧지만, 한 사례가 제품을 부르는 수의 한도(400만 번, Q548)를 넘는다.</item>
    /// </list>
    /// </summary>
    [TestMethod]
    [DataRow("TimedTask", 5)]
    [DataRow("TimedSpin", 5)]
    [DataRow("TimedToken", 5)]
    [DataRow("TimedLoop", 1)]
    public void Property_that_stops_waiting_by_itself_and_then_asserts_is_proven(string app, int seconds)
    {
        Needs(app);
        run.AssertProven(app + ".Right");
        Waited(app, "Right", seconds);
    }

    /// <summary>같은 만큼 기다리지만 신호가 왔는지 보지 않는 property는 틀린 답에서도 통과했다는 말을 듣는다.</summary>
    [TestMethod]
    [DataRow("TimedTask", 5)]
    [DataRow("TimedSpin", 5)]
    [DataRow("TimedToken", 5)]
    [DataRow("TimedLoop", 1)]
    public void Weak_property_that_stops_waiting_by_itself_is_told_that_it_passed(string app, int seconds)
    {
        AssertTold(app + ".Weak", "passed");
        Waited(app, "Weak", seconds);
    }

    /// <summary>제 한도가 도구의 것보다 훨씬 길면(<see cref="BeyondTheTool"/>) 끝나지 않는 것처럼 끊기고, 글은 도구가 얼마나 기다려 주는지 말한다.</summary>
    [TestMethod]
    public void Property_that_waits_longer_than_the_tool_is_told_how_long_the_tool_waits()
    {
        AssertTold("TimedLong.Right", "endless");
        Assert.Contains("up to 10 seconds", run.About("TimedLong.Right"));
    }

    /// <summary>
    /// TimedLong이 스스로 두는 한도(초). 근거: 도구는 새 코드를 컴파일하는 동안을 30초까지 세지 않아, 느린 컴퓨터에서는 30초 넘게 기다리기도 한다. 도구가 끊으면 거기서 끝나므로 넉넉히 두어도 시험은 길어지지 않는다.
    /// </summary>
    const int BeyondTheTool = 300;

    /// <summary>
    /// 사례가 많은(TimedMany는 100개) 약한 property가 사례마다 제 한도까지 기다리면, stub마다 처음 몇 사례만 보고 끝낸다(#246). 그 사례에서 통과했으므로 까닭은 passed이고, 글은 몇 사례를 보았는지 말한다.
    /// </summary>
    [TestMethod]
    public void Weak_property_that_waits_in_every_case_is_judged_by_its_first_cases()
    {
        const string Id = "TimedMany.Weak";
        AssertTold(Id, "passed");
        var waits = Waited("TimedMany", "Weak", 5);
        Assert.IsTrue(waits.TrueForAll(w => w.Sum() <= LongestWeakWait), $"A stub run waited more than {LongestWeakWait} seconds in {Id}.");
        string[] told = [.. run.Cli.Stderr.Split('\n').Where(l => l.Contains(Id + " did not", StringComparison.Ordinal))];
        Assert.HasCount(2, told, run.About(Id));
        Assert.IsTrue(told.All(l => waits.Exists(w => Regex.IsMatch(l, $@"\b{w.Count}\b"))), $"These do not say how many cases ran ({string.Join(" or ", waits.Select(w => w.Count))}):\n{string.Join("\n", told)}");
    }

    /// <summary>약한 property의 사례들이 한 프로세스에서 기다려도 되는 시간을 모두 합친 것(초). 도구는 30초를 넘으면 그만두고, 그때 도는 사례 하나와 바쁜 컴퓨터의 몫을 더했다.</summary>
    const int LongestWeakWait = 40;

    /// <summary>맞는 property가 제 한도까지 기다린 뒤 거부하면, 사례가 많아도 stub마다 여섯 번 넘게 되풀이하지 않고 증명된다.</summary>
    [TestMethod]
    public void Property_that_waits_before_it_rejects_is_repeated_only_a_few_times()
    {
        Needs("TimedMany");
        run.AssertProven("TimedMany.Right");
        Assert.IsTrue(Waited("TimedMany", "Right", 5).TrueForAll(w => w.Count <= 6), "A stub run waited more than 6 times in TimedMany.Right.");
    }

    /// <summary>
    /// 그 property의 사례들이 stub 실행에서 제 한도까지 기다린 시간(초). 프로세스마다 나누고, 되풀이에 든 시간을 볼 수 있게 수와 합을 글로 남긴다. 원래 코드에서 돈 사례는 신호가 곧 오므로 들어가지 않는다.
    /// 하나도 없으면 전제가 틀린 것이다. 시계 둘이 조금 다르므로 한도의 9할이면 다 기다린 것으로 본다.
    /// </summary>
    static List<List<double>> Waited(string app, string property, int seconds)
    {
        List<List<double>> waits =
        [
            .. from note in heard
               where note.Note.Length == 5 && note.Note[1] == "copy" && note.Note[2] == app && note.Note[0].StartsWith(property + "-", StringComparison.Ordinal)
               let time = int.Parse(note.Note[0][(property.Length + 1)..], CultureInfo.InvariantCulture) / 1000.0
               where time > seconds * 0.9
               group time by note.Note[3] into host
               select host.ToList(),
        ];
        Console.WriteLine($"{app}.{property} waited in stub runs: {string.Join(", ", waits.Select(w => string.Create(CultureInfo.InvariantCulture, $"{w.Count} times, {w.Sum():0.0} s")))}");
        Assert.IsNotEmpty(waits, $"Precondition: a stub run waited {seconds} seconds in {app}.{property}.");
        return waits;
    }

    /// <summary>
    /// 원래 코드에서도 사례마다 오래 걸리면(SlowRare는 1초) 사례를 끝까지 본다. 그래서 30초를 넘긴 뒤의 드문 사례에서야 틀린 답을 알아채는 property도 증명된다. 처음 몇 사례만 보는 것은 틀린 코드에서만 오래 걸릴 때다.
    /// </summary>
    [TestMethod]
    public void Property_that_is_as_slow_on_your_own_code_is_judged_by_all_its_cases()
    {
        Needs("SlowRare");
        Assert.IsTrue(Before("build").Exists(n => n > 30), "Precondition: the rare value comes after 30 cases of a second each.");
        run.AssertProven("SlowRare.Right");
        Assert.IsTrue(Before("copy").Exists(n => n > 30), "Precondition: a stub passes 30 cases of a second each before it is rejected.");

        // 드문 값이 처음 나올 때까지 1초씩 걸린 사례의 수. 프로세스마다 하나다.
        static List<int> Before(string place) =>
        [
            .. from note in heard
               where note.Note.Length == 5 && note.Note[1] == place && note.Note[2] == "SlowRare"
               group note.Note[0] by note.Note[3] into host
               where host.Contains("rare")
               select host.TakeWhile(what => what != "rare").Count(),
        ];
    }

    // ---- 앱 ----

    static void CreateProduct(string root)
    {
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            using System.Text;

            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;

                public static bool Enough(int count) => count >= 3;

                public static void Tell(Action done) => done();
            }

            /// 시작하면 다른 스레드에서 곧 끝나는 일.
            public sealed class Job
            {
                volatile bool done;

                public bool IsDone => done;

                public void Start() => ThreadPool.QueueUserWorkItem(_ => done = true);
            }

            /// 파일 하나를 혼자 쓰는 제품.
            public sealed class Journal(string path) : IDisposable
            {
                readonly FileStream stream = new(path, FileMode.Create, FileAccess.Write, FileShare.None);
                int lines;

                public int Lines() => lines;

                public void Write(string line)
                {
                    stream.Write(Encoding.UTF8.GetBytes(line + "\n"));
                    lines++;
                }

                public void Dispose() => stream.Dispose();
            }
            """);
    }

    /// <summary>property 하나. a는 뽑은 수다.</summary>
    static string Property(string id, string body, string test = "TestMethod", int examples = 5, int? seed = null) => $$"""
            [{{test}}, Proposition(Id = "{{id}}")]
            public async Task {{id.Replace('.', '_')}}() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                {{body.ReplaceLineEndings("\n        ")}}
                await Task.CompletedTask;
            }, new PropertyOptions { Examples = {{examples}}{{(seed is null ? "" : $", Seed = {seed}")}} });


        """;

    static string Pair(string app, string name, string right, string weak) => Property($"{app}.{name.Replace("*", "Right", StringComparison.Ordinal)}", right) + Property($"{app}.{name.Replace("*", "Weak", StringComparison.Ordinal)}", weak + " Assert.IsGreaterThan(0, a);");

    /// <summary>앞뒤에 두는 맞는 것과 약한 것. After의 앱에서는 맞는 것이 나중이고, 정말 기다렸다가 실패한다: 바로 뒤의 것이 그 예외를 잡은 자리에서 돌 수 있다.</summary>
    static string Neighbour(string app, int number)
    {
        var framework = FrameworkOf(app);
        var right = Property($"{app}.Right.{number}", (After.Contains(app) ? "await Task.Yield();\n" : "") + framework.AreEqual("a + 1", "Calc.Add(a, 1)"), framework.Test);
        var weak = Property($"{app}.Weak.{number}", "_ = Calc.Add(a, 1);\n" + framework.IsTrue("a > 0"), framework.Test);
        return After.Contains(app) ? weak + right : right + weak;
    }

    static void CreateDying(string root, string app)
    {
        var framework = FrameworkOf(app);
        var project = framework.Project("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""");
        if (app == "Dying") project = project.Replace("<ItemGroup>", """<ItemGroup><RuntimeHostConfigurationOption Include="System.GC.HeapHardLimit" Value="671088640" />""", StringComparison.Ordinal);
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", project);
        if (app == "Native")
        {
            Write(root, "tests/Native.Tests/Machine.cs", """
                using System.Runtime.InteropServices;

                namespace NativeTests;

                internal static class Machine
                {
                    [DllImport("kernel32")]
                    static extern nint GetCurrentProcess();

                    [DllImport("kernel32")]
                    static extern int TerminateProcess(nint process, uint code);

                    [DllImport("libc", EntryPoint = "_exit")]
                    static extern void Exit(int code);

                    /// 창을 띄우거나 기록을 남기지 않고 바로 끝난다.
                    public static void End()
                    {
                        if (OperatingSystem.IsWindows()) _ = TerminateProcess(GetCurrentProcess(), 3);
                        else Exit(3);
                    }
                }
                """);
        }

        // xUnit은 순서를 정하지 않으면 섞는다.
        Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
            using System.Diagnostics;
            using System.Threading.Channels;
            using Arith;
            {{framework.Usings}}
            using Proofmark;

            namespace {{app}}Tests;

            {{(framework.Name == "XUnit" ? "[TestMethodOrderer(typeof(Xunit.v3.UnorderedTestMethodOrderer))]" : framework.Class)}}
            public sealed class {{app}}Properties
            {
                /// 부를 때마다 쉬므로 끝나지 않아도 메모리를 다 쓰지 않는다.
                static async Task<int> Count(int n)
                {
                    await Task.Delay(1);
                    return Calc.Enough(n) ? n : await Count(n + 1);
                }

                static int Walk(int n) => Calc.Enough(n) ? n : Math.Max(n, Walk(n + 1));

                /// 쪽지만 두고 받아 가기를 기다리지 않고, 쪽지를 기다리는 코드(Here)도 부르지 않는다: 그러면 시간을 재는 property가 된다.
                static void Begin(string name) =>
                    File.WriteAllText(Path.Combine(@"{{StubApps.Telling(root)}}", $"begin-{name}_{{app}}_{Environment.ProcessId}_{Guid.NewGuid():N}.note"), "\u0004");

            {{string.Concat(Deaths.Where(d => d.App == app).Select((d, i) => Neighbour(app, i + 1) + Property(d.Id, (app == "Endless" ? $"Begin(\"{d.Name}\");\n" : "") + d.Body, framework.Test)))}}
            {{Neighbour(app, Deaths.Count(d => d.App == app) + 1)}}
            }
            """);
    }

    static void CreateClosing(string root)
    {
        Write(root, "tests/Closing.Tests/Closing.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions));
        Write(root, "tests/Closing.Tests/Properties.cs", $$"""
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace ClosingTests;

            [TestClass]
            public static class Everything
            {
                public static Journal Assembly { get; private set; } = null!;

                public static Journal Exit { get; private set; } = null!;

                [AssemblyInitialize]
                public static void Start(TestContext context)
                {
                    Assembly = new(@"{{Path.Combine(root, "assembly.log")}}");
                    Exit = new(Path.Combine(AppContext.BaseDirectory, "exit.log"));
                    AppDomain.CurrentDomain.ProcessExit += (_, _) =>
                    {
                        // 여기서 나간 예외는 프로그램을 죽이고, Windows는 그것을 알리는 창을 띄울 수 있다.
                        try
                        {
                            Exit.Dispose();
                        }
                        catch (Exception)
                        {
                        }
                    };
                }

                [AssemblyCleanup]
                public static void Stop() => Assembly.Dispose();
            }

            [TestClass]
            public sealed class ClosingProperties
            {
                static Journal journal = null!;

                [ClassInitialize]
                public static void Start(TestContext context) => journal = new(Path.Combine(AppContext.BaseDirectory, "class.log"));

                [ClassCleanup]
                public static void Stop() => journal.Dispose();

            {{string.Concat(from end in ((string Name, string Journal)[])[("Class", "journal"), ("Assembly", "Everything.Assembly"), ("Exit", "Everything.Exit")]
                            select Pair("Closing", end.Name + ".*", $"var before = {end.Journal}.Lines(); {end.Journal}.Write(\"x\"); Assert.AreEqual(before + 1, {end.Journal}.Lines());", $"{end.Journal}.Write(\"x\");"))}}
            }
            """);
    }

    /// <summary>제품을 닫는 property. Weak로 끝나는 것은 약하다. 클래스 이름은 준비와 정리가 다른 것끼리 묶는다.</summary>
    static readonly (string Name, string Class, string Body)[] Shuttings =
    [
        .. from close in (string[])["Dispose", "Close", "Stop", "Shutdown", "StopAsync", "DisposeAsync"]
           select (close, "Case", $"""
               List<string> told = [];
               {(close.EndsWith("Async", StringComparison.Ordinal) ? "await " : "")}new Door(told.Add).{close}();
               Assert.AreEqual("{close}", string.Join(' ', told));
               """),
        ("DisposeWeak", "Case", """
            List<string> told = [];
            new Door(told.Add).Dispose();
            Assert.IsNotNull(told);
            """),
        ("File", "Case", """
            var path = Path.Combine(AppContext.BaseDirectory, "case.log");
            using (var journal = new Ledger(path)) journal.Add(a);
            Assert.AreEqual($"{a}", File.ReadAllText(path));
            """),
        ("FileWeak", "Case", """
            var path = Path.Combine(AppContext.BaseDirectory, "weak.log");
            using (var journal = new Ledger(path)) journal.Add(a);
            Assert.IsTrue(File.Exists(path));
            """),
        ("Port", "Case", """
            var server = new Adder(Port);
            try
            {
                using var client = new TcpClient { ReceiveTimeout = 2000 };
                client.Connect(IPAddress.Loopback, Port);
                client.GetStream().WriteByte((byte)a);
                Assert.AreEqual(a + 1, client.GetStream().ReadByte());
            }
            finally
            {
                server.Stop();
            }
            """),
        ("Class", "Class", "Assert.AreEqual(a, ledger.Write(a));"),
        ("Released", "Released", "Assert.AreEqual(a, ledger.Write(a));"),
        ("Noted", "Noted", "Assert.AreEqual(a + 1, Calc.Add(a, 1));"),
        ("NotedWeak", "Noted", "_ = Calc.Add(a, 1);\nAssert.AreEqual(3, sum);"),
        ("NotedCloseWeak", "Noted", "_ = Calc.Add(a, 1);\nAssert.AreEqual(7, closed);"),
    ];

    static void CreateShutting(string root)
    {
        using var free = new TcpListener(IPAddress.Loopback, 0);
        free.Start();
        var port = ((IPEndPoint)free.LocalEndpoint).Port;
        Write(root, "src/Doors/Doors.csproj", Library());
        Write(root, "src/Doors/Doors.cs", """
            using System.Globalization;
            using System.Net;
            using System.Net.Sockets;

            namespace Doors;

            /// 닫히면 어떻게 닫혔는지 알린다.
            public sealed class Door(Action<string> tell) : IDisposable, IAsyncDisposable
            {
                public void Dispose() => tell("Dispose");

                public void Close() => tell("Close");

                public void Stop() => tell("Stop");

                public void Shutdown() => tell("Shutdown");

                public async Task StopAsync()
                {
                    await Task.Yield();
                    tell("StopAsync");
                }

                public async ValueTask DisposeAsync()
                {
                    await Task.Yield();
                    tell("DisposeAsync");
                }
            }

            /// 파일 하나를 혼자 쓴다.
            public sealed class Ledger(string path) : IDisposable
            {
                readonly StreamWriter writer = new(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None));

                public void Add(int number) => writer.Write(number.ToString(CultureInfo.InvariantCulture));

                /// 적은 수를 돌려준다.
                public int Write(int number)
                {
                    Add(number);
                    return number;
                }

                public void Dispose() => writer.Dispose();

                public void Release() => writer.Dispose();
            }

            /// 닫을 때 담긴 수를 말한다.
            public sealed class Box(int held)
            {
                public int Close() => held;
            }

            /// 정해진 포트에서 듣고, 받은 수에 1을 더해 답한다.
            public sealed class Adder
            {
                readonly TcpListener listener;
                readonly Task serving;

                public Adder(int port)
                {
                    listener = new(IPAddress.Loopback, port);
                    listener.Start();
                    serving = Serve();
                }

                async Task Serve()
                {
                    try
                    {
                        while (true)
                        {
                            using var client = await listener.AcceptTcpClientAsync();
                            var number = client.GetStream().ReadByte();
                            client.GetStream().WriteByte((byte)Next(number));
                        }
                    }
                    catch (Exception error) when (error is SocketException or InvalidOperationException or IOException)
                    {
                        // 멈추었다.
                    }
                }

                static int Next(int number) => number + 1;

                public void Stop()
                {
                    listener.Stop();
                    serving.GetAwaiter().GetResult();
                }
            }
            """);
        Write(root, "tests/Shutting.Tests/Shutting.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" /><ProjectReference Include="../../src/Doors/Doors.csproj" />""",
            properties: StubApps.NoExtensions + $"<ProofmarkStubHosts>127.0.0.1:{port}</ProofmarkStubHosts>"));
        Write(root, "tests/Shutting.Tests/Properties.cs", $$"""
            using System.Net;
            using System.Net.Sockets;
            using Arith;
            using Doors;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace ShuttingTests;

            {{Class("Case", $"const int Port = {port};")}}

            {{Class("Class", """
                static Ledger ledger = null!;

                [ClassInitialize]
                public static void Start(TestContext context) => ledger = new(Path.Combine(AppContext.BaseDirectory, "class.log"));

                [ClassCleanup]
                public static void Stop() => ledger.Dispose();
                """)}}

            {{Class("Released", """
                Ledger ledger = null!;

                [TestInitialize]
                public void Start() => ledger = new(Path.Combine(AppContext.BaseDirectory, "released.log"));

                [TestCleanup]
                public void Stop() => ledger.Release();
                """)}}

            {{Class("Noted", """
                static int sum = 3, closed = 7;

                /// 제품의 답을 적어 둔다. 맞는 제품에서는 언제나 같은 수다.
                [TestCleanup]
                public void Note()
                {
                    sum = Calc.Add(1, 2);
                    closed = new Box(7).Close();
                }
                """)}}
            """);

        static string Class(string name, string members) => $$"""
            [TestClass]
            public sealed class {{name}}Properties
            {
                {{members.ReplaceLineEndings("\n    ")}}

            {{string.Concat(Shuttings.Where(s => s.Class == name).Select(s => Property("Shutting." + s.Name, s.Body)))}}
            }
            """;
    }

    /// <summary>허락한 폴더에 작은 파일 2,000개가 있다. 이 수는 가설이다: 느린 디스크에서 사본을 뜨는 데 사례의 한도(3초)보다 오래 걸린다.</summary>
    static void CreateCrowded(string root)
    {
        var crowd = Directory.CreateDirectory(Path.Combine(root, "crowd")).FullName;
        Parallel.For(0, 2000, i => File.WriteAllText(Path.Combine(crowd, string.Create(CultureInfo.InvariantCulture, $"{i}.txt")), "1"));
        const string Read = "Assert.AreEqual(\"1\", File.ReadAllText(Path.Combine(Crowd, $\"{a}.txt\")));\n";
        const string Right = Read + "Assert.AreEqual(a + 1, Calc.Add(a, 1));";
        Write(root, "tests/Crowded.Tests/Crowded.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions + $"<ProofmarkStubFolders>{crowd}</ProofmarkStubFolders>"));
        Write(root, "tests/Crowded.Tests/Properties.cs", $$"""
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace CrowdedTests;

            [TestClass]
            public sealed class CrowdedProperties
            {
                const string Crowd = @"{{crowd}}";

            {{Property("Crowded.First", Right)}}{{Property("Crowded.Weak", "_ = Calc.Add(a, 1);\n" + Read)}}{{Property("Crowded.Later", Right)}}
            }
            """);
    }

    static void CreateSlowApps(string root)
    {
        const string Right = "Big.Use(token);\nAssert.AreEqual(a + 1, Calc.Add(a, 1));", Weak = "Big.Use(token);\n_ = Calc.Add(a, 1);";
        var prepare = $"for (var n = 0; n < {FirstWork}; n++)\n    for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 100;) Prepare();";

        // 끝나지 않는 property 하나를 앞뒤에서 둘러싼다.
        CreateSlow(root, "SlowStart", prepare,
            Property("SlowStart.Right", Right),
            Property("SlowStart.Endless", """
                using var done = new ManualResetEventSlim();
                Calc.Tell(done.Set);
                var attempt = $"waited-{Guid.NewGuid():N}";
                for (var n = 1; !done.Wait(100); n++) if (n % 5 == 0) Big.Tell(attempt);
                """),
            Property("SlowStart.After", Right),
            Property("SlowStart.Weak", Weak));
        CreateSlow(root, "SlowFailure", prepare,
            Property("SlowFailure.Right", "var sum = Calc.Add(a, 1);\nif (sum != a + 1) Big.Use(token);\nAssert.AreEqual(a + 1, sum);"),
            Property("SlowFailure.Weak", "if (Calc.Add(a, 1) != a + 1) Big.Use(token);"));
        CreateSlow(root, "SlowWait", $"if (token.WaitHandle.WaitOne({FirstWork * 100})) throw new OperationCanceledException(token);",
            Property("SlowWait.Right", Right), Property("SlowWait.Weak", Weak));
        CreateSlow(root, "SlowAlways", "",
            Property("SlowAlways.Right", $"await Task.Delay({EveryCase}, token);\nAssert.AreEqual(a + 1, Calc.Add(a, 1));", examples: 2),
            Property("SlowAlways.Weak", $"await Task.Delay({EveryCase}, token);\n_ = Calc.Add(a, 1);", examples: 2),
            Property("SlowAlways.Endless", $"await Task.Delay({EveryCase}, token);\nusing var done = new ManualResetEventSlim();\nCalc.Tell(done.Set);\ndone.Wait();", examples: 1));
        // 씨앗이 1이면 41은 32번째 사례에서 처음 나온다. -1은 바로 알아채고 0은 41에서만 알아채므로, 오래 걸리는 stub은 하나다.
        CreateSlow(root, "SlowRare", "", Property("SlowRare.Right", """
            var sum = Calc.Add(a, 1);
            Assert.IsGreaterThanOrEqualTo(0, sum);
            if (a == 41)
            {
                Big.Tell("rare");
                Assert.AreEqual(a + 1, sum);
            }

            await Task.Delay(1000, token);
            Big.Tell("slow");
            """, examples: 32, seed: 1));
    }

    /// <summary>property들이 함께 쓰는 라이브러리(Big)를 처음 부르면 <paramref name="prepare"/>를 하는 앱.</summary>
    static void CreateSlow(string root, string app, string prepare, params string[] properties)
    {
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions));
        Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
            using System.Diagnostics;
            using System.Linq.Expressions;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace {{app}}Tests;

            internal static class Big
            {
                static bool ready;

                public static void Use(CancellationToken token)
                {
                    if (ready) return;
                    {{prepare.ReplaceLineEndings("\n        ")}}
                    ready = true;
                }

                static void Prepare()
                {
                    var x = Expression.Parameter(typeof(int));
                    Expression sum = x;
                    for (var i = 0; i < 100; i++) sum = Expression.Add(Expression.Multiply(sum, Expression.Constant(3)), Expression.Constant(i));
                    _ = Expression.Lambda<Func<int, int>>(sum, x).Compile()(1);
                }

                public static void Tell(string what) => StubNote.Leave(@"{{StubApps.Telling(root)}}", $"{what}_{(Here.Copy ? "copy" : "build")}_{{app}}_{Environment.ProcessId}_{Guid.NewGuid():N}");
            }

            [TestClass]
            public sealed class {{app}}Properties
            {
            {{string.Concat(properties)}}
            }
            """);
    }

    /// <summary>제 한도를 두고 기다리는 앱들. 기다리는 모양마다 앱이 따로라 함께 돈다. 기다리는 코드는 신호가 왔는지를 came에 적는다.</summary>
    static void CreateTimed(string root)
    {
        Create("TimedTask", Signal(5));
        Create("TimedSpin", """
            var job = new Job();
            job.Start();
            var came = SpinWait.SpinUntil(() => job.IsDone, TimeSpan.FromSeconds(5));
            """);
        Create("TimedToken", """
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var told = Channel.CreateUnbounded<int>();
            Calc.Tell(() => told.Writer.TryWrite(a));
            var came = true;
            try
            {
                await told.Reader.ReadAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                came = false;
            }
            """);
        Create("TimedLoop", """
            var job = new Job();
            job.Start();
            while (!job.IsDone && clock.Elapsed < TimeSpan.FromSeconds(1))
            {
            }

            var came = job.IsDone;
            """);
        Create("TimedLong", Signal(BeyondTheTool), weak: false);
        Create("TimedMany", Signal(5), examples: 100);

        static string Signal(int seconds) => $$"""
            var signal = new TaskCompletionSource();
            Calc.Tell(signal.SetResult);
            var came = true;
            try
            {
                await signal.Task.WaitAsync(TimeSpan.FromSeconds({{seconds}}));
            }
            catch (TimeoutException)
            {
                came = false;
            }
            """;

        void Create(string app, string wait, bool weak = true, int examples = 2)
        {
            Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions));
            Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
                using System.Diagnostics;
                using System.Threading.Channels;
                using Arith;
                using Microsoft.VisualStudio.TestTools.UnitTesting;
                using Proofmark;

                namespace {{app}}Tests;

                [TestClass]
                public sealed class {{app}}Properties
                {
                    /// 사례 하나가 기다린 시간(밀리초)을 알린다. 신호가 오면 곧 끝나므로 말하지 않는다.
                    static void Tell(string property, Stopwatch clock)
                    {
                        if (clock.ElapsedMilliseconds > 500) StubNote.Leave(@"{{StubApps.Telling(root)}}", $"{property}-{clock.ElapsedMilliseconds}_{(Here.Copy ? "copy" : "build")}_{{app}}_{Environment.ProcessId}_{Guid.NewGuid():N}");
                    }

                {{Timed("Right", "Assert.IsTrue(came);")}}
                {{(weak ? Timed("Weak", "_ = came;") : "")}}
                }
                """);

            string Timed(string property, string end) => Property($"{app}.{property}", $"var clock = Stopwatch.StartNew();\n{wait}\nTell(\"{property}\", clock);\n{end}", examples: examples);
        }
    }

    /// <summary>느린 property의 수. Long은 둘을 두어 판정이 오래 걸리게 한다.</summary>
    static int SlowOnes(string app) => app.StartsWith("Long", StringComparison.Ordinal) ? 2 : 1;

    /// <summary>
    /// 테스트가 끝난 뒤에도 판정이 남는 xUnit 앱. 이름의 끝은 실행기(<see cref="Runners"/>)다. Long은 판정이 오래 걸리고, Watched는 테스트가 끝나면 띄운 스레드와 타이머가, Ended는 제 Main이 앱을 끝내려 한다.
    /// </summary>
    static void CreateLate(string root, string app)
    {
        var framework = TestFramework.Of("XUnit");
        var platform = app.EndsWith("Platform", StringComparison.Ordinal);
        var watched = app.StartsWith("Watched", StringComparison.Ordinal);
        var ended = app.StartsWith("Ended", StringComparison.Ordinal);
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", framework.Project("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""",
            (platform ? "<UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>" : "")
            + (ended ? $"<XunitAutoGeneratedEntryPoint>false</XunitAutoGeneratedEntryPoint><RootNamespace>{app}Tests</RootNamespace>" : "")));
        if (ended)
        {
            const string OnPlatform = "await Xunit.MicrosoftTestingPlatform.TestPlatformTestFramework.RunAsync(args, SelfRegisteredExtensions.AddSelfRegisteredExtensions)";
            Write(root, $"tests/{app}.Tests/Program.cs", $"""
                using {app}Tests;

                var code = {(platform ? OnPlatform : $"args.Any(arg => arg is \"--server\" or \"--internal-msbuild-node\") ? {OnPlatform} : await Xunit.Runner.InProc.SystemConsole.ConsoleRunner.Run(args)")};
                Everything.Tell("exit-main");
                // 남은 스레드를 기다리지 않는다.
                Environment.Exit(code);
                """);
        }

        var right = framework.AreEqual("a + 1", "Calc.Add(a, 1)");
        Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
            using Arith;
            using Proofmark;
            using Xunit;

            [assembly: AssemblyFixture(typeof({{app}}Tests.Everything))]

            namespace {{app}}Tests;

            public sealed class Everything : IDisposable
            {
                {{(watched ? "static Timer? timer;" : "")}}

                public static void Tell(string what) => StubNote.Leave(@"{{StubApps.Telling(root)}}", $"{what}_{(Here.Copy ? "copy" : "build")}_{{app}}_{Environment.ProcessId}_{Guid.NewGuid():N}");

                /// 사본에서만 사례마다 쉰다. 구현 실행은 늦추지 않는다.
                public static void Rest()
                {
                    if (!Here.Copy) return;
                    Thread.Sleep({{(app.StartsWith("Long", StringComparison.Ordinal) ? 1000 : 300)}});
                    Tell("case");
                }

                /// 테스트가 모두 끝났다.
                public void Dispose()
                {
                    Tell("ended");
                    {{(!watched ? "" : """
                        // 남은 것이 있어 끝나지 않으면 스스로 끝낸다. 구현 실행은 그 전에 끝난다.
                        if (!Here.Copy) return;
                        new Thread(() => { Thread.Sleep(1000); End("exit-thread"); }) { IsBackground = true }.Start();
                        timer = new Timer(_ => End("exit-timer"), null, 1500, Timeout.Infinite);
                        """)}}
                }

                static void End(string who)
                {
                    Tell(who);
                    Environment.Exit(Environment.ExitCode);
                }
            }

            [TestMethodOrderer(typeof(Xunit.v3.UnorderedTestMethodOrderer))]
            public sealed class LateProperties
            {
            {{string.Concat(from n in Enumerable.Range(1, 3)
                            select Property($"{app}.Right.{n}", right, "Fact") + Property($"{app}.Weak.{n}", "_ = Calc.Add(a, 1);\nAssert.True(a > 0);", "Fact")
                                + (n > SlowOnes(app) ? "" : Property($"{app}.Slow.{n}", "Everything.Rest();\n" + right, "Fact")))}}
            }
            """);
    }

    static void CreateEnding(string root)
    {
        Write(root, "tests/Ending.Tests/Ending.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""",
            properties: StubApps.NoExtensions + "<GenerateTestingPlatformEntryPoint>false</GenerateTestingPlatformEntryPoint><RootNamespace>EndingTests</RootNamespace>"));
        Write(root, "tests/Ending.Tests/Program.cs", """
            using EndingTests;
            using Microsoft.Testing.Platform.Builder;

            var builder = await TestApplication.CreateBuilderAsync(args);
            SelfRegisteredExtensions.AddSelfRegisteredExtensions(builder, args);
            using var app = await builder.BuildAsync();
            // 남은 스레드를 기다리지 않는다.
            Environment.Exit(await app.RunAsync());
            """);
        Write(root, "tests/Ending.Tests/Properties.cs", $$"""
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace EndingTests;

            [TestClass]
            public sealed class EndingProperties
            {
            {{Pair("Ending", "*", "Assert.AreEqual(a + 1, Calc.Add(a, 1));", "_ = Calc.Add(a, 1);")}}
            }
            """);
    }

    /// <summary>모듈 초기화의 예외가 하는 말.</summary>
    const string StartsNowhereElse = "This app starts only where it was built.";

    static void CreateLeaving(string root) => CreatePlain(root, "Leaving", """
        [TestClass]
        public static class Everything
        {
            [AssemblyInitialize]
            public static void Start(TestContext context) => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                if (Here.Copy) throw new InvalidOperationException("This app is cleaned up only where it was built.");
            };
        }
        """);

    static void CreateStarting(string root) => CreatePlain(root, "Starting", $$"""
        internal static class Place
        {
            [System.Runtime.CompilerServices.ModuleInitializer]
            internal static void Check()
            {
                if (Here.Copy) throw new InvalidOperationException("{{StartsNowhereElse}}");
            }
        }
        """);

    /// <summary>맞는 property와 약한 property 하나씩, 그리고 <paramref name="more"/>가 든 앱.</summary>
    static void CreatePlain(string root, string app, string more)
    {
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions));
        Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace {{app}}Tests;

            {{more}}

            [TestClass]
            public sealed class {{app}}Properties
            {
            {{Pair(app, "*", "Assert.AreEqual(a + 1, Calc.Add(a, 1));", "_ = Calc.Add(a, 1);")}}
            }
            """);
    }
}
