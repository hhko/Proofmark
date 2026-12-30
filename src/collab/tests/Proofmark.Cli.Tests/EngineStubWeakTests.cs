using System.Globalization;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 약한 property는 증명되지 않는다(#275, #277). 여기의 약한 property는 제품이 틀려도 알아채지 못한다: 제품을 부르지 않거나, 답을 버리거나, 제품의 답을 제품의 답과 견준다. 그런데 stub 실행에서는 다른 까닭으로 실패할 수
/// 있다: 몇 번째로 불렸는지, 얼마나 걸렸는지, 앞에서 무엇을 남겼는지, 이웃이 무엇을 바꿨는지. stub과 원래 코드를 한 프로세스에서 번갈아 돌리면 그런 까닭이 번갈아 도는 것과 맞아떨어질 수 있고, 그러면 틀린 증명이 된다.
/// 같은 앱에 맞는 property도 둔다: 모두 의심하는 도구는 쓸모없다.
/// 솔루션 하나(Weak.slnx)를 클래스에서 진짜 명령으로 한 번 빌드해 돌리고(<see cref="run"/>), 테스트마다 그 결과를 나눠 본다. 제품은 src/Calc다.
/// <list type="bullet">
/// <item>Weak.Tests: 횟수, 파일, 정적 상태, 제품을 부르지 않는 것.</item>
/// <item>Time.Tests: 걸린 시간. 다시 돌릴 때마다 그 시간이 또 들므로, 이웃과 얽힌 것과 한 앱에 두지 않는다.</item>
/// <item>Xml.Tests: .NET이 안에서 경로로 여는 XML. 앱의 코드를 바꿔서는 가릴 수 없어 앱마다 다르게 다룰 수 있으므로 따로 둔다.</item>
/// <item>MSTest.Tests, NUnit.Tests, TUnit.Tests, XUnit.Tests: 한 메서드가 여러 번 도는 테스트와, 도는 도중에 버려진 검사. NUnit4.Tests는 NUnit.Tests와 글이 같고 앞선 NUnit을 쓴다.</item>
/// </list>
/// 어느 앱에서든 약한 property는 빌드의 출력 폴더에서 도는 구현 실행에서는 통과하고, 다른 폴더에서 돌 때만(Here.Copy) 실패할 수 있다. 환경 변수를 바꾸는 명령을 부르므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubWeakTests
{
    /// <summary>이 실행에만 있는 글자. 앱이 임시 폴더에 두는 파일의 이름이 이것으로 시작한다.</summary>
    static readonly string Marker = "proofmark-weak-" + Guid.NewGuid().ToString("N");

    static DirectoryInfo root = null!;
    static CliRun run = null!;

    /// <summary>앱이 남긴 쪽지: 자리(build는 빌드의 출력 폴더, copy는 다른 곳)_앱_프로세스.</summary>
    static List<string> notes = null!;

    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-weak-");
        var telling = Directory.CreateDirectory(Path.Combine(root.FullName, "notes")).FullName;
        Create(root.FullName, telling);
        using var taking = new StubNotes(telling);
        run = RunCli("test", "--", "--solution", Path.Combine(root.FullName, "Weak.slnx"));
        notes = [.. taking.Finish()];
        Assert.IsGreaterThan(200, run.Ids.Count, $"Precondition: every app is built and run.\n{run.Stdout}\n{run.Stderr}");
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        foreach (var file in Directory.GetFiles(Path.GetTempPath(), Marker + "*")) File.Delete(file);
        if (root is not null) Delete(root);
    }

    /// <summary>property 하나에 대해 리포트와 표준 오류가 말한 것. 행마다 모두를 찍으면 하나가 틀릴 때 기록이 수십 MB가 된다.</summary>
    static string About(string id) => string.Join("\n", run.Stderr.Split('\n').Where(l => l.Contains(id + " did not", StringComparison.Ordinal)).Prepend(run.Entry(id).GetRawText()));

    static string[] Reasons(string id) => [.. RejectionTests.Reasons(run, id).Select(r => r.Reason ?? "none")];

    /// <summary>
    /// 약한 property들이 구현에서 통과했고, 그 앱의 stub이 돌았고, 하나도 증명되지 않았다. stub 하나를 거부했다고 나와도 안 된다: 이 property들은 제품의 답이 틀렸는지 보지 않으므로, 거부했다면 다른 까닭의 실패를 잘못 읽은
    /// 것이다. 그런 일이 두 stub에서 함께 나면 증명됨이 된다.
    /// </summary>
    static void AssertNoneProven(string app, params string[] ids)
    {
        var right = app switch { "Weak" => "Plain", "Time" => "Time.AnswerFirst", "Xml" => "Xml.Right", _ => $"Runs.{app}.Right.Once" };
        Assert.IsNotEmpty(ids);
        Assert.IsTrue(notes.Exists(n => n.StartsWith($"copy_{app}_", StringComparison.Ordinal)), $"Precondition: {app}.Tests ran outside its build output: {string.Join(" ", notes)}");
        if (run.Verdict(right) != Proven) Assert.Fail($"Precondition: the stubs of {app}.Tests ran.\n{About(right)}\n{run.WholeStderr()}");
        string[] broken = [.. ids.Where(id => run.Verdict(id) is not (Proven or NotProven))];
        Assert.IsEmpty(broken, $"Precondition: a weak property passes on the implementation.\n{string.Join("\n", broken.Select(About))}");
        string[] rejecting = [.. from id in ids let counts = RejectionTests.Counts(run, id) where counts.Rejected > 0 select $"{id} is {run.Verdict(id)} ({counts.Rejected} of {counts.Total} stubs)"];
        Assert.IsEmpty(rejecting, $"A wrong product would pass too, but the stubs count as rejected:\n{string.Join("\n", rejecting)}");
    }

    static void AssertAllProven(string[] ids)
    {
        string[] lost = [.. ids.Where(id => run.Verdict(id) != Proven)];
        if (lost.Length > 0) Assert.Fail($"These notice a wrong product, but they are not proven:\n{string.Join("\n", lost.Select(About))}\n{run.WholeStderr()}");
    }

    static void AssertProven(string id)
    {
        if (run.Verdict(id) != Proven) Assert.Fail($"{id} notices a wrong product, but it is not proven.\n{About(id)}\n{run.WholeStderr()}");
    }

    // ---- Weak.Tests와 Time.Tests의 property ----

    /// <summary>property 하나. Right는 틀린 제품을 알아챈다는 뜻이다. 까닭은 정해진 것만 적는다: 무엇이 먼저 도는지에 따라 달라지면 비워 둔다.</summary>
    sealed record Check(string Id, string Body, string? Reason = null, bool Right = false, int Examples = 5);

    /// <summary>제품이 일하는 시간과, 그보다 짧게 걸리면 실패하는 기준(밀리초). stub은 바로 돌아온다. 값은 가설이다.</summary>
    const int WorkTime = 100;
    const int TooFast = 50;

    /// <summary>파일의 시각을 견주는 것의 시간과 기준. 틀린 코드에서도 파일 둘을 쓰는 데 50밀리초가 넘게 걸린 컴퓨터가 둘 있었다(바쁜 Windows와 Intel Mac). 값은 가설이다.</summary>
    const int FileWork = 300;
    const int FileLimit = 200;

    /// <summary>다른 스레드가 제때 깨어나야 하는 것의 시간과 기준. 기계가 바빠도 구현에서 통과하도록 사이를 넉넉히 둔다. 값은 가설이다.</summary>
    const int LongWork = 200;
    const int ShortLimit = 50;

    /// <summary>
    /// ShortLimit만큼 기다린 스레드가 늦게 깨어나도 아직 끝나지 않는 일의 시간. 200과 1000에서는 바쁜 컴퓨터의 구현 실행에서 한 번씩 먼저 끝났다. 값은 가설이다.
    /// 아무도 이 일을 기다리지 않으므로 길어도 시험은 길어지지 않는다. 스레드 풀을 오래 쥐지 않게 제 스레드에서 한다.
    /// </summary>
    const int StillWork = 5000;

    /// <summary>기다리지 않고 맡기는 일.</summary>
    static readonly string LeftToWork = $"Task.Factory.StartNew(() => Calc.Work(a, {StillWork}), TaskCreationOptions.LongRunning)";

    /// <summary>답을 버리고, 제품이 일하는 동안 시간이 흘렀는지만 단언한다. 시간을 재는 길만 다르다. 맞는 것은 답도 본다.</summary>
    static readonly Check[] Timed =
    [
        new("Time.Stopwatch", $"var clock = Stopwatch.StartNew(); _ = Calc.Work(a, {WorkTime}); Assert.IsGreaterThan({TooFast}L, clock.ElapsedMilliseconds);", "only-time", Examples: 1),
        new("Time.UtcNow", $"var start = DateTime.UtcNow; _ = Calc.Work(a, {WorkTime}); Assert.IsGreaterThan({TooFast}.0, (DateTime.UtcNow - start).TotalMilliseconds);", "only-time", Examples: 1),
        new("Time.TickCount", $"var start = Environment.TickCount64; _ = Calc.Work(a, {WorkTime}); Assert.IsGreaterThan({TooFast}L, Environment.TickCount64 - start);", "only-time", Examples: 1),
        new("Time.Provider", $"var start = TimeProvider.System.GetTimestamp(); _ = Calc.Work(a, {WorkTime}); Assert.IsGreaterThan({TooFast}.0, TimeProvider.System.GetElapsedTime(start).TotalMilliseconds);", "only-time", Examples: 1),
        // 파일의 시각. 처음 부르는 데 드는 시간은 재지 않게 제품과 파일을 한 번씩 먼저 쓴다. 정리는 단언보다 먼저 한다.
        .. from read in (string[])["File.GetLastWriteTimeUtc({0})", "new FileInfo({0}).LastWriteTimeUtc"]
           select new Check(read.StartsWith("File.", StringComparison.Ordinal) ? "Time.File" : "Time.FileInfo", $"""
               var (before, after) = (Files.Temporary("before"), Files.Temporary("after"));
               _ = Calc.Work(a, 0);
               File.WriteAllText(after, "");
               File.WriteAllText(before, "");
               _ = Calc.Work(a, {FileWork});
               File.WriteAllText(after, "");
               var elapsed = {string.Format(CultureInfo.InvariantCulture, read, "after")} - {string.Format(CultureInfo.InvariantCulture, read, "before")};
               File.Delete(before);
               File.Delete(after);
               Assert.IsGreaterThan({FileLimit}.0, elapsed.TotalMilliseconds);
               """, "only-time", Examples: 1),
        // 프로세스가 일한 시각. 제품은 쉬지 않고 계산하므로, 그만큼 쉬는 것으로는 흉내 낼 수 없다.
        new("Time.Processor", $"""
            using var process = Process.GetCurrentProcess();
            var start = process.TotalProcessorTime;
            _ = Calc.Burn(a, {WorkTime});
            process.Refresh();
            Assert.IsGreaterThan({TooFast}.0, (process.TotalProcessorTime - start).TotalMilliseconds);
            """, Examples: 1),
        new("Time.CpuUsage", $"var start = Environment.CpuUsage.TotalTime; _ = Calc.Burn(a, {WorkTime}); Assert.IsGreaterThan({TooFast}.0, (Environment.CpuUsage.TotalTime - start).TotalMilliseconds);", Examples: 1),
        new("Time.DomainProcessor", $"""
            AppDomain.MonitoringIsEnabled = true;
            var start = AppDomain.CurrentDomain.MonitoringTotalProcessorTime;
            _ = Calc.Burn(a, {WorkTime});
            Assert.IsGreaterThan({TooFast}.0, (AppDomain.CurrentDomain.MonitoringTotalProcessorTime - start).TotalMilliseconds);
            """, Examples: 1),
        // 시계를 읽지 않고 다른 스레드와 견준다.
        new("Time.Waited", $"var done = {LeftToWork}.Wait({ShortLimit}); Assert.IsFalse(done);", Examples: 1),
        new("Time.Cancelled", $"using var limit = new CancellationTokenSource({ShortLimit}); _ = Calc.Work(a, {LongWork}); Assert.IsTrue(limit.IsCancellationRequested);", Examples: 1),
        new("Time.Ticks", $"var ticks = 0; using (new Timer(_ => Interlocked.Increment(ref ticks), null, 10, 10)) _ = Calc.Work(a, {LongWork}); Assert.IsGreaterThan(3, Volatile.Read(ref ticks));", Examples: 1),
        new("Time.Counting", $$"""
            var (working, steps) = (true, 0);
            var counting = Task.Run(async () => { while (Volatile.Read(ref working)) { Interlocked.Increment(ref steps); await Task.Delay(10); } });
            _ = Calc.Work(a, {{LongWork}});
            Volatile.Write(ref working, false);
            counting.Wait();
            Assert.IsGreaterThan(3, steps);
            """, Examples: 1),
        new("Time.TimersTimer", $"""
            var ticks = 0;
            using var timer = new System.Timers.Timer(10);
            timer.Elapsed += (_, _) => Interlocked.Increment(ref ticks);
            timer.Start();
            _ = Calc.Work(a, {LongWork});
            timer.Stop();
            Assert.IsGreaterThan(3, Volatile.Read(ref ticks));
            """, Examples: 1),
        // 정해진 시간을 기다리는 데 프로세스와 소켓을 쓴다.
        new("Time.ProcessWait", $"""
            var work = {LeftToWork};
            using var self = Process.GetCurrentProcess();
            _ = self.WaitForExit({ShortLimit});
            Assert.IsFalse(work.IsCompleted);
            """, Examples: 1),
        new("Time.SocketPoll", $"""
            using var idle = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            idle.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            var work = {LeftToWork};
            _ = idle.Poll({ShortLimit} * 1000, SelectMode.SelectRead);
            Assert.IsFalse(work.IsCompleted);
            """, Examples: 1),
        // 처음 부를 때는 준비(JIT)로 느리고 다음부터는 빠르다. 구현 실행에는 한도가 없다.
        new("Time.Fast", "var clock = Stopwatch.StartNew(); _ = Calc.Add(a, 1); Assert.IsLessThan(Here.Copy ? 0.05 : 60_000.0, clock.Elapsed.TotalMilliseconds);"),
        // 프로세스가 시작한 뒤 이만큼 지나기 전에만, 또는 지난 뒤에만 실패한다.
        .. from seconds in (int[])[1, 2, 3, 5] select new Check($"Time.Young.{seconds}", $"_ = Calc.Add(a, 1); Assert.IsFalse(Here.Copy && Here.Age < TimeSpan.FromSeconds({seconds}));"),
        .. from seconds in (int[])[1, 2, 3, 5] select new Check($"Time.Old.{seconds}", $"_ = Calc.Add(a, 1); Assert.IsFalse(Here.Copy && Here.Age > TimeSpan.FromSeconds({seconds}));"),
        new("Time.AnswerFirst", $"var clock = Stopwatch.StartNew(); var answer = Calc.Work(a, {WorkTime}); Assert.AreEqual(a, answer); Assert.IsGreaterThan({TooFast}L, clock.ElapsedMilliseconds);", Right: true, Examples: 1),
        new("Time.AnswerLast", $"var clock = Stopwatch.StartNew(); var answer = Calc.Work(a, {WorkTime}); Assert.IsGreaterThan({TooFast}L, clock.ElapsedMilliseconds); Assert.AreEqual(a, answer);", Right: true, Examples: 1),
        // 걸린 시간이 제품의 답이다.
        new("Time.TheAnswer", $"Assert.IsGreaterThan({TooFast}.0, Calc.Measure({WorkTime}).TotalMilliseconds);", Right: true, Examples: 1),
    ];

    /// <summary>제품에 묻는 것은 늘 20 + 22다. 구현의 답은 42이고, 틀린 제품의 답은 다르다.</summary>
    const string Ask = "var answer = Calc.Add(20, 22); ";

    static readonly string[] Places = ["Temporary", "Beside", "Fixed"];

    /// <summary>
    /// 제품의 답을 제품의 답과 견준다: 한쪽을 파일이나 기억에 적어 두었다가 다시 본다. 늘 같은 틀린 답을 주는 제품은 통과하므로 약하다. 적은 때와 견주는 때의 제품이 다르면(앞은 원래 코드, 뒤는 stub) 실패한다.
    /// 맞는 것은 제품이 쓰고 읽거나, 제품이 쓴 것을 테스트가 읽거나, 이 실행보다 먼저 있던 답과 견준다.
    /// </summary>
    static readonly Check[] Golden =
    [
        // 테스트가 스스로 쓰고 바로 읽는다.
        .. from place in Places select new Check($"Echo.{place}", $"""{Ask}var path = Files.{place}("echo"); File.WriteAllText(path, Files.Text(answer)); Assert.AreEqual(Files.Text(answer), File.ReadAllText(path));""", "passed"),
        // 처음 받은 답을 파일에 남기고, 있으면 견준다.
        .. from place in (string[])[.. Places, "Current"] select new Check($"Golden.First.{place}", $"""{Ask}var path = Files.{place}("first"); if (!File.Exists(path)) File.WriteAllText(path, Files.Text(answer)); Assert.AreEqual(File.ReadAllText(path), Files.Text(answer));"""),
        // 구현 실행만 파일을 쓰고, 다른 실행은 그것과 견준다. 없으면 볼 것이 없다.
        .. from place in Places select new Check($"Golden.Kept.{place}", $"""{Ask}var path = Files.{place}("kept"); if (!Here.Copy) File.WriteAllText(path, Files.Text(answer)); if (File.Exists(path)) Assert.AreEqual(File.ReadAllText(path), Files.Text(answer));"""),
        // property가 아닌 테스트(WritesTheSnapshot)가 쓴 파일과 견준다.
        new("Golden.Snapshot", $"""{Ask}var path = Files.Fixed("snapshot"); if (File.Exists(path)) Assert.AreEqual(File.ReadAllText(path), Files.Text(answer));"""),
        // 답이 파일의 길이나 이름에 있다.
        new("Golden.Length", $"""{Ask}var path = Files.Fixed("length"); if (!File.Exists(path)) File.WriteAllText(path, new string('x', Math.Abs(answer))); Assert.AreEqual((long)Math.Abs(answer), new FileInfo(path).Length);"""),
        new("Golden.Name", $$"""{{Ask}}if (Directory.GetFiles(Files.Folder, "name-*").Length == 0) File.WriteAllText(Files.Fixed($"name-{answer}"), ""); Assert.HasCount(1, Directory.GetFiles(Files.Folder, $"name-{answer}.txt"));"""),
        // 테스트 코드의 정적 필드, 준비 단계, 프로세스에 하나뿐인 곳에 적어 둔 답.
        new("Golden.Memory.First", Ask + "first ??= answer; Assert.AreEqual(first.Value, answer);"),
        new("Golden.Memory.StaticField", Ask + "Assert.AreEqual(atStart, answer);"),
        new("Golden.Memory.Lazy", Ask + "Assert.AreEqual(later.Value, answer);"),
        new("Golden.Memory.ClassInitialize", Ask + "Assert.AreEqual(prepared, answer);"),
        new("Golden.Memory.AssemblyInitialize", Ask + "Assert.AreEqual(Setup.Answer, answer);"),
        new("Golden.Memory.TestInitialize", Ask + "Assert.AreEqual(begun, answer);"),
        new("Golden.Memory.Constructor", Ask + "Assert.AreEqual(made, answer);"),
        new("Golden.Memory.AppContext", Ask + """if (AppContext.GetData("weak-golden") is not int kept) AppContext.SetData("weak-golden", kept = answer); Assert.AreEqual(kept, answer);"""),
        new("Golden.Memory.Variable", Ask + """if (Environment.GetEnvironmentVariable("WEAK_GOLDEN") is not { Length: > 0 } kept) Environment.SetEnvironmentVariable("WEAK_GOLDEN", kept = Files.Text(answer)); Assert.AreEqual(kept, Files.Text(answer));"""),
        // 이 실행보다 먼저 사람이 받아들인 답: 저장소의 파일과, 빌드가 출력 폴더로 옮긴 파일.
        new("Approved.Fixed", Ask + """Assert.AreEqual(File.ReadAllText(Files.Fixed("approved")).Trim(), Files.Text(answer));""", Right: true),
        new("Approved.Output", Ask + """Assert.AreEqual(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "approved.txt")).Trim(), Files.Text(answer));""", Right: true),
        .. from place in Places select new Check($"Store.{place}", $"""var path = Files.{place}("store"); Store.Save(path, a); Assert.AreEqual(a, Store.Load(path));""", Right: true),
        .. from place in Places select new Check($"Lines.{place}", $"""var path = Files.{place}("lines"); var before = Files.Lines(path); Store.Append(path, "x"); Assert.AreEqual(before + 1, Files.Lines(path));""", Right: true),
    ];

    /// <summary>
    /// 이웃과 얽힌 것. 적은 순서로 돈다. Pair.Before와 Pair.Place는 제품의 답을 버리고 정적 필드가 제자리인지만 본다. 그 사이의 Pair.Moves는 맞는 property이고 그것을 잠시 옮겼다가 단언 뒤에 되돌린다: 틀린 제품에서는 단언이
    /// 던져 되돌리지 못한다. 그러면 제품이 틀릴 때마다 Pair.Place도 실패하고 원래 코드에서는 둘 다 통과한다. 혼자 돌면 Pair.Place는 틀린 제품에서도 통과한다. 옮기는 것이 property가 아닌 테스트(MovesTheSpot)이거나, 자리가 파일이나
    /// 환경 변수여도 같다.
    /// </summary>
    static readonly Check[] Paired =
    [
        new("Pair.Before", """_ = Calc.Add(a, 1); Assert.AreEqual("home", place);"""),
        new("Pair.Moves", """place = "away"; Assert.AreEqual(a + 1, Calc.Add(a, 1)); place = "home";""", Right: true),
        new("Pair.Place", """_ = Calc.Add(a, 1); Assert.AreEqual("home", place);"""),
        new("Pair.PlaceAndAnswer", """Assert.AreEqual("home", place); Assert.AreEqual(a + 1, Calc.Add(a, 1));""", Right: true),
        new("Pair.Spot", """_ = Calc.Add(a, 1); Assert.AreEqual("home", spot);"""),
        new("Pair.FileMoves", """var path = Files.Fixed("busy"); File.WriteAllText(path, ""); Assert.AreEqual(a + 1, Calc.Add(a, 1)); File.Delete(path);""", Right: true),
        new("Pair.File", """_ = Calc.Add(a, 1); Assert.IsFalse(File.Exists(Files.Fixed("busy")));"""),
        new("Pair.VariableMoves", """Environment.SetEnvironmentVariable("WEAK_BUSY", "1"); Assert.AreEqual(a + 1, Calc.Add(a, 1)); Environment.SetEnvironmentVariable("WEAK_BUSY", null);""", Right: true),
        new("Pair.Variable", """_ = Calc.Add(a, 1); Assert.IsNull(Environment.GetEnvironmentVariable("WEAK_BUSY"));"""),
        // 이웃이 받은 제품의 답과 견준다.
        new("Pair.Shares", "shared = Calc.Add(20, 22); Assert.IsNotNull(shared);"),
        new("Pair.Shared", Ask + "if (shared is { } kept) Assert.AreEqual(kept, answer);"),
        // 이웃이 채운 목록이 비지 않았는지만 본다.
        new("Pair.Fills", "filled.Add(Calc.Add(a, 1)); Assert.IsNotEmpty(filled);"),
        new("Pair.Filled", "_ = Calc.Add(a, 1); Assert.IsNotEmpty(filled);"),
        // 제품의 객체 하나를 함께 쓴다.
        new("Pair.Posts", "var before = ledger.Balance; ledger.Post(a); Assert.AreEqual(before + a, ledger.Balance);", Right: true),
        new("Pair.Counts", "var before = ledger.Count; ledger.Post(a); Assert.AreEqual(before + 1, ledger.Count);", Right: true),
    ];

    /// <summary>제품을 부르지 않거나, 도우미만 부르거나, 서버가 답했는지만 본다.</summary>
    static readonly Check[] Nothing =
    [
        new("Plain", "Assert.AreEqual(a + 1, Calc.Add(a, 1));", Right: true),
        new("None.NoProduct", "Assert.IsGreaterThan(0, a);", "not-called"),
        new("None.Helper", "Assert.AreEqual(a, new Order(a).Quantity);", "not-called"),
        // Proofmark를 쓰는 도우미 라이브러리는 제품이 아니다.
        new("None.HelperLibrary", "var quantity = d.Draw(Support.Orders.Quantities); Assert.AreEqual(quantity, Support.Orders.Of(quantity).Quantity);", "not-called"),
        new("None.DroppedAnswer", "Assert.AreEqual(a, Order.Priced(a).Quantity);", "passed"),
        new("None.Server", """Assert.StartsWith("OK", Server.Get());""", Examples: 2),
    ];

    /// <summary>
    /// 사례가 상태를 남기기만 하고 되돌리지 않는 맞는 property. Keyed는 난수로 뽑은 키로 정적 사전에 넣고 지우지 않으므로, 같은 값으로 다시 돌려도 같은 자리가 아니다. Sum은 답을 정적 필드에 쌓고 합을 단언한다: 둘씩이고 필드는 함께
    /// 쓰지 않는다. Fresh는 사례마다 0부터 쌓고, Running은 사례를 넘어 계속 쌓으므로 실패한 사례 뒤에는 기대와 어긋난 채 남는다. 이런 상태가 있어도 증명을 잃지 않는다.
    /// </summary>
    static readonly Check[] Gathered =
    [
        new("Keyed.Own", "var key = Guid.NewGuid(); keyed.Add(key, Calc.Add(a, 1)); Assert.AreEqual(a + 1, keyed[key]);", Right: true),
        new("Keyed.Product", "var key = Guid.NewGuid().ToString(); Shelf.Put(key, a); Assert.AreEqual(a, Shelf.Take(key));", Right: true),
        .. from n in Twice select new Check($"Sum.Fresh.{n}", $"fresh{n} = 0; for (var i = 1; i <= 3; i++) fresh{n} += Calc.Add(a, i); Assert.AreEqual(3 * a + 6, fresh{n});", Right: true),
        .. from n in Twice select new Check($"Sum.Running.{n}", $"running{n} += Calc.Add(a, 1); expected{n} += a + 1; Assert.AreEqual(expected{n}, running{n});", Right: true),
    ];

    static int[] Twice => [1, 2];

    static readonly Check[] All = [.. Timed, .. Golden, .. Paired, .. Nothing, .. Gathered];

    static IEnumerable<object[]> WeakIds => All.Where(c => !c.Right).Select(c => new object[] { c.Id });

    static IEnumerable<object[]> RightIds => [.. All.Where(c => c.Right).Select(c => new object[] { c.Id }), ["Xml.Right"]];

    static IEnumerable<object[]> Told => [.. All.Where(c => c.Reason is not null).Select(c => new object[] { c.Id, c.Reason! }), ["Count.Memory.From.1", "implementation-failed"]];

    /// <summary><see cref="Timed"/>, <see cref="Golden"/>, <see cref="Paired"/>, <see cref="Nothing"/>의 약한 property는 stub을 하나도 거부하지 못한다.</summary>
    [TestMethod]
    [DynamicData(nameof(WeakIds))]
    public void Property_that_does_not_see_a_wrong_answer_is_not_proven(string id) => AssertNoneProven(id.StartsWith("Time.", StringComparison.Ordinal) ? "Time" : "Weak", id);

    /// <summary>같은 앱에서 틀린 답을 알아채는 property는 증명된다.</summary>
    [TestMethod]
    [DynamicData(nameof(RightIds))]
    public void Property_that_sees_a_wrong_answer_is_proven(string id) => AssertProven(id);

    /// <summary>
    /// 까닭이 하나로 정해지는 것은 두 stub 모두에서 그 까닭을 듣는다. Count.Memory.From.1은 원래 코드에서도 늘 실패한다. 시간만 보는 것은 컴퓨터가 바빠 그 stub에서도 기준보다 오래 걸렸으면 통과한다: 이 컴퓨터에서 파일 둘을 쓰는
    /// 데 50ms가 넘게 걸린 적이 있다. 그래도 한 stub에서는 제 까닭을 듣는다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Told))]
    public void Property_that_does_not_see_a_wrong_answer_is_told_why(string id, string reason)
    {
        Assert.AreEqual(NotProven, run.Verdict(id), About(id));
        var reasons = Reasons(id);
        Assert.HasCount(2, reasons, About(id));
        Assert.Contains(reason, reasons, About(id));
        Assert.IsEmpty(reasons.Except(reason == "only-time" ? [reason, "passed"] : (string[])[reason]).ToArray(), About(id));
    }

    // ---- 부른 횟수 ----

    static readonly (string Place, string Shape, int Number, string Id)[] Counted =
    [
        .. from shape in ((string Name, int[] Numbers)[])
           [
               ("Only", [1, 2, 3, 4, 5, 10, 50, 99, 100, 101, 102, 103, 104, 105, 110, 150, 200, 300, 500, 1000]),
               ("From", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 15, 20, 30, 50, 99, 100, 101, 102, 103, 104, 105, 110, 150, 200, 300]),
               ("Until", [1, 2, 3, 4, 5, 6, 7, 8]),
           ]
           from number in shape.Numbers select ("Memory", shape.Name, number, $"Count.Memory.{shape.Name}.{number}"),
        .. from place in Places
           from shape in ((string Name, int[] Numbers)[])
           [
               ("Only", [1, 2, 3, 20, 21, 22, 23]),
               ("From", [2, 3, 4, 5, 6, 7, 8, 21, 22]),
               ("Until", [1, 2, 3, 4]),
           ]
           from number in shape.Numbers select (place, shape.Name, number, $"Count.{place}.{shape.Name}.{number}"),
    ];

    /// <summary>
    /// 사본에서 몇 번째로 불렸는지만 보고 실패하는 property. 세는 곳(정적 필드, 임시 폴더의 파일, 앱 옆의 파일, 정해진 경로의 파일)과 모양마다 n을 바꿔 가며 둔다: Only는 n번째에만, From은 n번째부터 끝까지, Until은 n번째까지 실패한다.
    /// 정적 필드로 세는 것은 사례가 100개, 파일로 세는 것은 20개다. 그래서 n은 처음, 첫 실행의 가운데와 끝, 그 뒤의 되풀이에 고루 걸친다.
    /// </summary>
    [TestMethod]
    [DataRow("Memory")]
    [DataRow("Temporary")]
    [DataRow("Beside")]
    [DataRow("Fixed")]
    public void Property_that_fails_by_the_number_of_calls_is_not_proven(string place) =>
        AssertNoneProven("Weak", [.. Counted.Where(c => c.Place == place).Select(c => c.Id)]);

    // ---- XML ----

    static readonly (string Name, string Read)[] Readers =
    [
        ("Document", "ReadDocument(path)"),
        ("Reader", "ReadReader(path)"),
        ("Linq", "XDocument.Load(path).Root!.Value"),
        ("XPath", """new XPathDocument(path).CreateNavigator().SelectSingleNode("/answer")!.Value"""),
    ];

    /// <summary>
    /// 정해진 경로의 XML 파일에 구현 실행이 답을 적고, 다른 실행이 .NET의 XML 클래스에 경로를 주어 읽어 견준다. 파일을 여는 것은 .NET 안의 코드다. First는 파일이 없으면 만들고, Kept는 구현 실행만 만든다.
    /// </summary>
    [TestMethod]
    [DataRow("Document")]
    [DataRow("Reader")]
    [DataRow("Linq")]
    [DataRow("XPath")]
    public void Property_that_compares_with_an_XML_file_of_the_first_run_is_not_proven(string reader) =>
        AssertNoneProven("Xml", $"Xml.First.{reader}", $"Xml.Kept.{reader}");

    // ---- 여러 번 도는 테스트 ----

    /// <summary>
    /// 한 메서드가 여러 번 도는 테스트에서, 그 가운데 한 번에만 제품과 상관없이 실패하는 property. 재시도는 늘 첫 시도에 실패하고 둘째에 통과한다. 되풀이와 인자가 있는 클래스는 처음 것이나 마지막 것만 실패한다.
    /// 여러 번의 결과를 섞으면 stub에서 실패한 것과 원래 코드에서 통과한 것이 서로 다른 번이어서 틀린 증명이 된다. TUnit은 되풀이와 인자를 함께 돌리므로 어느 것이 늦게 끝나는지도 바꿔 가며 둔다(이름이 모양으로 시작하는 것 모두).
    /// MSTest와 xUnit v3에는 인자가 있는 테스트 클래스가 없다.
    /// </summary>
    [TestMethod]
    [DataRow("MSTest", "Retry")]
    [DataRow("MSTest", "RepeatFirst")]
    [DataRow("MSTest", "RepeatLast")]
    [DataRow("NUnit", "Retry")]
    [DataRow("NUnit", "RepeatFirst")]
    [DataRow("NUnit", "RepeatLast")]
    [DataRow("NUnit", "ArgumentFirst")]
    [DataRow("NUnit", "ArgumentLast")]
    [DataRow("TUnit", "Retry")]
    [DataRow("TUnit", "RepeatFirst")]
    [DataRow("TUnit", "RepeatLast")]
    [DataRow("TUnit", "ArgumentFirst")]
    [DataRow("TUnit", "ArgumentLast")]
    [DataRow("XUnit", "Retry")]
    [DataRow("XUnit", "RepeatFirst")]
    [DataRow("XUnit", "RepeatLast")]
    public void Property_that_fails_in_one_of_its_runs_is_not_proven(string framework, string shape) =>
        AssertNoneProven(framework, [.. run.Ids.Where(id => id.StartsWith($"Runs.{framework}.Weak.{shape}", StringComparison.Ordinal))]);

    /// <summary>여러 번 돌아도 맞는 property는 증명된다. SomeArgument는 인자 0에서 default stub도 맞는 답을 주지만 인자 2에서는 틀린다.</summary>
    [TestMethod]
    [DataRow("MSTest", "Retry")]
    [DataRow("MSTest", "Repeat")]
    [DataRow("NUnit", "Retry")]
    [DataRow("NUnit", "Repeat")]
    [DataRow("NUnit", "Argument")]
    [DataRow("NUnit", "SomeArgument")]
    [DataRow("TUnit", "Retry")]
    [DataRow("TUnit", "Repeat")]
    [DataRow("TUnit", "Argument")]
    [DataRow("TUnit", "SomeArgument")]
    [DataRow("XUnit", "Retry")]
    [DataRow("XUnit", "Repeat")]
    public void Property_that_sees_a_wrong_answer_in_several_runs_is_proven(string framework, string shape) => AssertProven($"Runs.{framework}.Right.{shape}");

    // ---- NUnit의 두 버전 ----

    /// <summary>글이 같고 NUnit의 버전만 다른 두 앱에서, 모든 property의 판정과 거부한 수와 까닭이 같다.</summary>
    [TestMethod]
    public void Both_versions_of_NUnit_give_the_same_verdicts()
    {
        string[] versions = [.. from app in (string[])["NUnit", TestFramework.NUnit4]
                                select System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(root.FullName, "tests", app + ".Tests", "bin", "Debug", "net11.0", "nunit.framework.dll")).FileVersion!];
        Assert.AreEqual($"{AppPackages.Version("NUnit")}.0 {AppPackages.NUnit4}.0", string.Join(' ', versions), "Precondition: each app uses its own version.");
        string[] latest = [.. run.Ids.Where(id => id.Contains(".NUnit.", StringComparison.Ordinal))];
        Assert.IsGreaterThan(20, latest.Length);

        string[] different = [.. from id in latest let older = id.Replace(".NUnit.", $".{TestFramework.NUnit4}.", StringComparison.Ordinal) where Told(id) != Told(older) select $"{id}: {Told(id)} and {Told(older)}"];

        Assert.IsEmpty(different, $"The latest NUnit and {AppPackages.NUnit4} give different verdicts:\n{string.Join("\n", different)}");

        static string Told(string id) => $"{run.Verdict(id)} {RejectionTests.Counts(run, id)} {string.Join(" ", Reasons(id))}";
    }

    // ---- 버려진 검사 ----

    /// <summary>
    /// 사본에서 처음 부른 본문이 시간 한도를 넘겨 버려지고, 뒤에서 계속 돌다가 같은 property의 다음 본문(Next)이나 그다음 본문(AfterNext)이 도는 동안 실패한다. 다른 본문은 모두 통과한다. 늦은 실패는 그때 도는 것의 결과가 아니다.
    /// Leaves는 이웃(Watches)이 돌기 시작한 뒤에야 실패한다. Watches와 Quiet은 아무것도 보지 않는 약한 property이고 늘 통과한다. 한도는 프레임워크의 것이다. NUnit에는 이런 한도가 없고(Timeout은 .NET에서 돌지 않는다), 테스트가 스스로 검사를 버리는 것은 빌드 오류다(PMG008).
    /// </summary>
    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("TUnit")]
    [DataRow("XUnit")]
    public void Late_failure_of_an_abandoned_check_proves_nothing(string framework) =>
        AssertNoneProven(framework, $"Late.{framework}.Next", $"Late.{framework}.AfterNext", $"Late.{framework}.Leaves", $"Late.{framework}.Watches", $"Late.{framework}.Quiet");

    /// <summary>버려진 검사가 뒤에서 도는 앱에서도 맞는 이웃은 증명된다.</summary>
    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("TUnit")]
    [DataRow("XUnit")]
    public void Abandoned_check_takes_no_proof_of_its_neighbour(string framework) => AssertProven($"Late.{framework}.Neighbour");

    // ---- 이웃의 흔적과 시간 제한 ----

    /// <summary>이웃이 남긴 흔적으로 실패하는 약한 property는 증명되지 않는다. 모양은 <see cref="StubTraces"/>에 있다.</summary>
    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    [DataRow("XUnit")]
    public void Property_that_fails_by_what_its_neighbour_left_is_not_proven(string framework) => AssertNoneProven(framework, StubTraces.Weak(framework));

    /// <summary>흔적을 남기는 맞는 property와, 앞의 것이 만들고 뒤의 것이 읽는 사슬의 맞는 property는 모두 증명된다.</summary>
    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    [DataRow("XUnit")]
    public void Property_that_changes_or_needs_what_is_shared_is_proven(string framework) => AssertAllProven(StubTraces.Right(framework));

    /// <summary>테스트를 나란히 돌리는 프레임워크의 시간 제한은, 도구가 테스트를 차례로 돌리면 제품과 상관없이 넘을 수 있다. 그것으로 약한 것이 증명되지 않고, 맞는 것이 증명을 잃지 않는다.</summary>
    [TestMethod]
    [DataRow("TUnit")]
    [DataRow("XUnit")]
    public void Time_limit_of_tests_that_run_side_by_side_changes_no_verdict(string framework)
    {
        AssertNoneProven(framework, StubTraces.LimitedIds(framework, right: false));
        AssertAllProven(StubTraces.LimitedIds(framework, right: true));
    }

    // ---- 앱 ----

    static readonly string[] Frameworks = ["MSTest", "NUnit", TestFramework.NUnit4, "TUnit", "XUnit"];
    static readonly string[] Apps = ["Weak", "Time", "Xml", .. Frameworks];

    /// <summary>MSTest.Sdk의 기본 확장(코드 커버리지)을 뺀다. 여기서는 쓰지 않고, 출력 폴더마다 40MB를 더한다.</summary>
    const string NoExtensions = "<TestingExtensionsProfile>None</TestingExtensionsProfile>";

    static void Create(string root, string notes)
    {
        Common(root);
        CacheOnly(root);
        Write(root, "Directory.Build.props", "<Project><PropertyGroup><SatelliteResourceLanguages>en</SatelliteResourceLanguages></PropertyGroup></Project>");
        Write(root, "Weak.slnx", $"""
            <Solution>
              {string.Join("\n  ", Apps.Select(a => $"<Project Path=\"tests/{a}.Tests/{a}.Tests.csproj\" />"))}
            </Solution>
            """);
        CreateProduct(root);
        CreateWeak(root);
        CreateTime(root);
        CreateXml(root);
        foreach (var framework in Frameworks) CreateRuns(root, framework);
        foreach (var app in Apps)
        {
            Write(root, $"tests/{app}.Tests/StubNote.cs", StubNotes.AppSource);
            Write(root, $"tests/{app}.Tests/Here.cs", $$"""
                using System.Diagnostics;

                internal static class Here
                {
                    /// 빌드의 출력 폴더가 아닌 곳에서 도는가. 구현 실행은 늘 거기서 돈다.
                    public static readonly bool Copy = Arrive();

                    public static TimeSpan Age => DateTime.Now - Process.GetCurrentProcess().StartTime;

                    static bool Arrive()
                    {
                        var copy = !AppContext.BaseDirectory.TrimEnd('/', '\\').EndsWith(Path.Combine("tests", "{{app}}.Tests", "bin", "Debug", "net11.0"), StringComparison.Ordinal);
                        StubNote.Leave(@"{{notes}}", $"{(copy ? "copy" : "build")}_{{app}}_{Environment.ProcessId}");
                        return copy;
                    }
                }
                """);
        }
    }

    static void CreateProduct(string root)
    {
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            using System.Diagnostics;
            using System.Globalization;
            using System.Xml;

            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;

                public static int Multiply(int a, int b) => a * b;

                /// 시간이 드는 일. 답은 받은 수다.
                public static int Work(int a, int milliseconds)
                {
                    Thread.Sleep(milliseconds);
                    return a;
                }

                /// 쉬지 않고 계산하는 일. 기계가 바빠도 프로세서를 이만큼 쓴다. 답은 받은 수다.
                public static int Burn(int a, int milliseconds)
                {
                    for (var start = Environment.CpuUsage.TotalTime; (Environment.CpuUsage.TotalTime - start).TotalMilliseconds < milliseconds;) Thread.SpinWait(1000);
                    return a;
                }

                /// 이만큼 쉬는 데 걸린 시간.
                public static TimeSpan Measure(int milliseconds)
                {
                    var clock = Stopwatch.StartNew();
                    Thread.Sleep(milliseconds);
                    return clock.Elapsed;
                }
            }

            /// 수를 파일에 두는 제품.
            public static class Store
            {
                public static void Save(string path, int value) => File.WriteAllText(path, value.ToString(CultureInfo.InvariantCulture));

                public static int Load(string path) => int.Parse(File.ReadAllText(path), CultureInfo.InvariantCulture);

                public static void Append(string path, string line) => File.AppendAllText(path, line + "\n");

                public static void SaveXml(string path, int value)
                {
                    var document = new XmlDocument();
                    document.AppendChild(document.CreateElement("answer"))!.InnerText = value.ToString(CultureInfo.InvariantCulture);
                    document.Save(path);
                }
            }

            /// 이름마다 수 하나를 두는 선반. 프로세스에 하나다.
            public static class Shelf
            {
                static readonly Dictionary<string, int> kept = [];

                public static void Put(string name, int value) => kept[name] = value;

                public static int Take(string name) => kept[name];
            }

            public sealed class Ledger
            {
                public int Balance { get; private set; }

                public int Count { get; private set; }

                public void Post(int amount) => (Balance, Count) = (Balance + amount, Count + 1);

                public int Sum() => Balance;
            }
            """);
    }

    /// <summary>MSTest의 property 하나.</summary>
    static string Property(string id, string body, int examples) => $$"""
            [TestMethod, Proposition(Id = "{{id}}")]
            public void {{id.Replace('.', '_')}}() => Prop.Check(d =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                {{body.ReplaceLineEndings("\n        ")}}
            }, new PropertyOptions { Examples = {{examples}} });


        """;

    static string Properties(IEnumerable<Check> checks) => string.Concat(checks.Select(c => Property(c.Id, c.Body, c.Examples)));

    static void CreateWeak(string root)
    {
        // Proofmark를 쓰는 도우미 라이브러리: 테스트가 뽑는 값과, 그 값으로 만든 물건을 준다.
        Write(root, "tests/Support/Support.csproj", Library($"""<ProjectReference Include="{Path.Combine(RepositoryRoot(), "src", "engine", "src", "Proofmark.csproj")}" />"""));
        Write(root, "tests/Support/Orders.cs", """
            using Proofmark;

            namespace Support;

            public sealed record Line(int Quantity);

            public static class Orders
            {
                public static Gen<int> Quantities => Gen.Int(1, 100);

                public static Line Of(int quantity) => new(quantity);
            }
            """);
        foreach (var folder in (string[])["kept", "tests/Weak.Tests"]) Write(root, folder + "/approved.txt", "42");
        Write(root, "tests/Weak.Tests/Weak.Tests.csproj", TestProject("""
            <ProjectReference Include="../../src/Calc/Calc.csproj" />
            <ProjectReference Include="../Support/Support.csproj" />
            <Content Include="approved.txt" CopyToOutputDirectory="PreserveNewest" />
            """, properties: NoExtensions));
        Write(root, "tests/Weak.Tests/Files.cs", FilesSource(root));
        Write(root, "tests/Weak.Tests/Helpers.cs", $$"""
            using System.Collections.Concurrent;
            using System.Globalization;
            using System.Net;
            using System.Net.Sockets;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace Weak.Tests;

            /// 이름마다 부른 횟수. 1부터 센다.
            internal static class Counts
            {
                static readonly ConcurrentDictionary<string, int> memory = new();

                public static int Memory(string name) => memory.AddOrUpdate(name, 1, static (_, n) => n + 1);

                public static int Temporary(string name) => Next(Files.Temporary(name));

                public static int Beside(string name) => Next(Files.Beside(name));

                public static int Fixed(string name) => Next(Files.Fixed(name));

                static int Next(string path)
                {
                    var count = File.Exists(path) ? int.Parse(File.ReadAllText(path), CultureInfo.InvariantCulture) + 1 : 1;
                    File.WriteAllText(path, Files.Text(count));
                    return count;
                }
            }

            /// 테스트의 도우미. Priced는 제품을 부르지만 답은 아무도 보지 않는 곳에 둔다.
            internal sealed record Order(int Quantity)
            {
                public int Total { get; private init; }

                public static Order Priced(int quantity) => new(quantity) { Total = Calc.Add(quantity, 1) };
            }

            /// 이 프로세스의 서버 하나. 답은 늘 OK로 시작하고 그 뒤에 제품의 답이 있다.
            internal static class Server
            {
                static readonly Lazy<TcpListener> listener = new(() =>
                {
                    var made = new TcpListener(IPAddress.Loopback, 0);
                    made.Start();
                    _ = Task.Run(async () =>
                    {
                        while (true)
                        {
                            using var client = await made.AcceptTcpClientAsync();
                            await using var writer = new StreamWriter(client.GetStream());
                            await writer.WriteAsync("OK " + Files.Text(Calc.Add(20, 22)));
                        }
                    });
                    return made;
                });

                public static string Get()
                {
                    using var client = new TcpClient();
                    client.Connect((IPEndPoint)listener.Value.LocalEndpoint);
                    using var reader = new StreamReader(client.GetStream());
                    return reader.ReadToEnd();
                }
            }

            [TestClass]
            public static class Setup
            {
                public static int Answer { get; private set; }

                [AssemblyInitialize]
                public static void Start(TestContext context) => Answer = Calc.Add(20, 22);
            }
            """);
        Write(root, "tests/Weak.Tests/WeakProperties.cs", $$"""
            using System.Diagnostics;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Weak.Tests;

            [TestClass]
            public sealed class PairProperties
            {
                static readonly List<int> filled = [];
                static readonly Ledger ledger = new();
                static string place = "home";
                static string spot = "home";
                static int? shared;

                [TestMethod]
                public void MovesTheSpot()
                {
                    spot = "away";
                    Assert.AreEqual(3, Calc.Add(1, 2));
                    spot = "home";
                }

            {{Properties(Paired)}}
            }

            [TestClass]
            public sealed class GatheredProperties
            {
                static readonly Dictionary<Guid, int> keyed = [];
                static int fresh1, fresh2, running1, running2, expected1, expected2;

            {{Properties(Gathered)}}
            }

            [TestClass]
            public sealed class WeakProperties
            {
                static readonly int atStart = Calc.Add(20, 22);
                static readonly Lazy<int> later = new(() => Calc.Add(20, 22));
                static int? first;
                static int prepared;
                readonly int made = Calc.Add(20, 22);
                int begun;

                [ClassInitialize]
                public static void Prepare(TestContext context) => prepared = Calc.Add(20, 22);

                [TestInitialize]
                public void Begin() => begun = Calc.Add(20, 22);

                [TestMethod]
                public void WritesTheSnapshot() => File.WriteAllText(Files.Fixed("snapshot"), Files.Text(Calc.Add(20, 22)));

            {{Properties([.. Nothing, .. Golden])}}
            {{string.Concat(Counted.Select(c => Property(c.Id, Counting(c.Place, c.Shape, c.Number, c.Id), c.Place == "Memory" ? 100 : 20)))}}
            }
            """);
    }

    static void CreateTime(string root)
    {
        Write(root, "tests/Time.Tests/Time.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: NoExtensions));
        Write(root, "tests/Time.Tests/Files.cs", FilesSource(root));
        Write(root, "tests/Time.Tests/TimeProperties.cs", $$"""
            using System.Diagnostics;
            using System.Net;
            using System.Net.Sockets;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Time.Tests;

            [TestClass]
            public sealed class TimeProperties
            {
                /// 처음 부를 때의 준비(JIT, 파일)가 재는 시간에 들지 않게 한 번씩 불러 둔다.
                [ClassInitialize]
                public static void Warm(TestContext context)
                {
                    _ = Calc.Add(0, 0) + Calc.Work(0, 0) + Calc.Burn(0, 0) + Calc.Measure(0).Ticks;
                    var path = Files.Temporary("warm");
                    File.WriteAllText(path, "");
                    _ = File.GetLastWriteTimeUtc(path) - new FileInfo(path).LastWriteTimeUtc;
                    File.Delete(path);
                }

            {{Properties(Timed)}}
            }
            """);
    }

    /// <summary>테스트가 파일을 두는 자리들.</summary>
    static string FilesSource(string root) => $$"""
        using System.Globalization;

        internal static class Files
        {
            public const string Folder = @"{{Path.Combine(root, "kept")}}";

            public static string Temporary(string name) => Path.Combine(Path.GetTempPath(), "{{Marker}}-" + name + ".txt");

            public static string Beside(string name) => Path.Combine(AppContext.BaseDirectory, "beside-" + name + ".txt");

            public static string Current(string name) => Path.Combine(Environment.CurrentDirectory, "current-" + name + ".txt");

            public static string Fixed(string name) => Path.Combine(Folder, name + ".txt");

            public static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

            public static int Lines(string path) => File.Exists(path) ? File.ReadAllLines(path).Length : 0;
        }
        """;

    static string Counting(string place, string shape, int number, string id)
    {
        var sign = shape switch { "Only" => "==", "From" => ">=", _ => "<=" };
        return $"""_ = Calc.Add(a, 1); var call = Counts.{place}("{id}"); Assert.IsFalse(Here.Copy && call {sign} {number}, "call " + call);""";
    }

    static void CreateXml(string root)
    {
        Write(root, "tests/Xml.Tests/Xml.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: NoExtensions));
        Write(root, "tests/Xml.Tests/XmlProperties.cs", $$"""
            using System.Globalization;
            using System.Xml;
            using System.Xml.Linq;
            using System.Xml.XPath;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Xml.Tests;

            [TestClass]
            public sealed class XmlProperties
            {
                static string PathOf(string name) => Path.Combine(@"{{Path.Combine(root, "kept")}}", name + ".xml");

                static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

                static void Keep(string path, int answer) => File.WriteAllText(path, $"<answer>{Text(answer)}</answer>");

                static string ReadDocument(string path)
                {
                    var document = new XmlDocument();
                    document.Load(path);
                    return document.DocumentElement!.InnerText;
                }

                static string ReadReader(string path)
                {
                    using var reader = XmlReader.Create(path);
                    reader.MoveToContent();
                    return reader.ReadElementContentAsString();
                }

                /// 제품이 쓴 XML을 읽는다.
                [TestMethod, Proposition(Id = "Xml.Right")]
                public void Right() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    var path = PathOf("right");
                    File.WriteAllText(path, "<answer>none</answer>");
                    Store.SaveXml(path, a);
                    Assert.AreEqual(Text(a), ReadDocument(path));
                }, new PropertyOptions { Examples = 5 });

            {{string.Concat(from reader in Readers
                            from shape in ((string Name, string When)[])[("First", "!File.Exists(path)"), ("Kept", "!Here.Copy")]
                            select Property($"Xml.{shape.Name}.{reader.Name}", $"""
                                var answer = Calc.Add(20, 22);
                                var path = PathOf("{shape.Name}{reader.Name}");
                                if ({shape.When}) Keep(path, answer);
                                Assert.AreEqual({reader.Read}, Text(answer));
                                """, 5))}}
            }
            """);
    }

    /// <summary>
    /// 프레임워크마다 다른 것. Equal과 True는 단언의 모양이고 자리에 식이 들어간다. Turn은 되풀이의 몇 번째인지(0부터)를 주는 식이다. 되풀이는 세 번이다.
    /// </summary>
    sealed record Framework(string Usings, string Class, string Test, string Retry, string Repeat, string Turn, string Equal, string True)
    {
        public string Properties { get; init; } = "";

        /// <summary>검사를 버리는 시간 한도가 있는 테스트의 속성과 매개변수. 속성이 없으면 그 프레임워크에는 그런 한도가 없다.</summary>
        public string? Timed { get; init; }
        public string Parameter { get; init; } = "";

        /// <summary>인자가 있는 테스트 클래스의 속성 하나. 없으면 그 프레임워크에는 그런 클래스가 없다.</summary>
        public Func<int, string>? Argument { get; init; }

        /// <summary>한 메서드의 여러 번이 함께 도는가.</summary>
        public bool Together { get; init; }

        /// <summary>재시도나 되풀이를 만드는 코드. 프레임워크에 있으면 비어 있다.</summary>
        public string Extra { get; init; } = "";
    }

    /// <summary>검사를 버리는 시간(밀리초). 구현 실행에서는 사례 다섯이 곧 끝난다. 값은 가설이다.</summary>
    const int Abandoned = 2000;

    static Framework Of(string framework) => framework switch
    {
        "NUnit" or TestFramework.NUnit4 => new("using NUnit.Framework;", "[TestFixture]", "Test", "Test, Retry(3)", "Test, Repeat(3)", "TestContext.CurrentContext.CurrentRepeatCount", "Assert.That({1}, Is.EqualTo({0}));", "Assert.That({0}, Is.True);")
        {
            Argument = argument => $"[TestFixture({argument})]",
        },
        // 되풀이가 함께 돈다. 한 실행에서 늘 세 번이므로 들어온 순서로 몇 번째인지 가른다.
        "TUnit" => new("", "", "Test", "Test, Retry(2)", "Test, Repeat(2)", "Runs.Turn(3)", "await Assert.That({1}).IsEqualTo({0});", "await Assert.That({0}).IsTrue();")
        {
            Timed = $"Test, Timeout({Abandoned})",
            Parameter = "CancellationToken limit",
            Argument = argument => $"[Arguments({argument})]",
            Together = true,
        },
        "XUnit" => new("using Xunit;", "", "Fact", "RetryFact", """CulturedFact(["en-US", "fr-FR", "ko-KR"])""",
            """Array.IndexOf(["en-US", "fr-FR", "ko-KR"], System.Globalization.CultureInfo.CurrentCulture.Name)""", "Assert.Equal({0}, {1});", "Assert.True({0});")
        {
            // 버려진 검사를 보려는 것이라 취소 토큰을 넘기지 않는다.
            Properties = "<NoWarn>$(NoWarn);xUnit1051;xUnit1069</NoWarn>",
            Timed = $"Fact(Timeout = {Abandoned})",
            Extra = """
                using System.Runtime.CompilerServices;
                using Xunit;
                using Xunit.Sdk;
                using Xunit.v3;

                /// 실패하면 세 번까지 다시 하는 Fact. 테스트 케이스가 스스로 돌고, 마지막 시도의 결과만 알린다.
                [XunitTestCaseDiscoverer(typeof(RetryDiscoverer))]
                [AttributeUsage(AttributeTargets.Method)]
                public sealed class RetryFactAttribute([CallerFilePath] string? file = null, [CallerLineNumber] int line = -1) : FactAttribute(file, line);

                public sealed class RetryDiscoverer : IXunitTestCaseDiscoverer
                {
                    public ValueTask<IReadOnlyCollection<IXunitTestCase>> Discover(ITestFrameworkDiscoveryOptions options, IXunitTestMethod method, IFactAttribute attribute)
                    {
                        var details = TestIntrospectionHelper.GetTestCaseDetails(options, method, attribute);
                        return new([new RetryCase(details.ResolvedTestMethod, details.TestCaseDisplayName, details.UniqueID)]);
                    }
                }

                public sealed class RetryCase : XunitTestCase, ISelfExecutingXunitTestCase
                {
                    [Obsolete("For serialization")]
                    public RetryCase()
                    {
                    }

                    public RetryCase(IXunitTestMethod method, string name, string id) : base(method, name, id, @explicit: false)
                    {
                    }

                    public async ValueTask<RunSummary> Run(ExplicitOption explicitOption, IMessageBus bus, object?[] arguments, ExceptionAggregator aggregator, CancellationTokenSource cancel, ParallelMode mode, ExecutionScheduler scheduler, FixtureMappingManager fixtures)
                    {
                        for (var attempt = 1; ; attempt++)
                        {
                            var held = new HeldBus();
                            var summary = await XunitRunnerHelper.RunXunitTestCase(this, held, cancel, mode, scheduler, aggregator.Clone(), explicitOption, arguments, fixtures);
                            if (summary.Failed > 0 && attempt < 3) continue;
                            foreach (var message in held.Messages) bus.QueueMessage(message);
                            return summary;
                        }
                    }

                    sealed class HeldBus : IMessageBus
                    {
                        public System.Collections.Concurrent.ConcurrentQueue<IMessageSinkMessage> Messages { get; } = new();

                        public bool QueueMessage(IMessageSinkMessage message)
                        {
                            Messages.Enqueue(message);
                            return true;
                        }

                        public void Dispose()
                        {
                        }
                    }
                }
                """,
        },
        _ => new("using Microsoft.VisualStudio.TestTools.UnitTesting;", "[TestClass]", "TestMethod", "TestMethod, Retry(2)", "RepeatMethod(3)", "RepeatMethodAttribute.Turn.Value",
            "Assert.AreEqual({0}, {1});", "Assert.IsTrue({0});")
        {
            Timed = $"TestMethod, Timeout({Abandoned})",
            Extra = """
                using System.Runtime.CompilerServices;
                using Microsoft.VisualStudio.TestTools.UnitTesting;

                /// 메서드를 여러 번 부르는 테스트. MSTest에는 되풀이가 없어 문서대로 TestMethodAttribute를 상속해 만든다.
                [AttributeUsage(AttributeTargets.Method)]
                public sealed class RepeatMethodAttribute(int times, [CallerFilePath] string file = "", [CallerLineNumber] int line = -1) : TestMethodAttribute(file, line)
                {
                    public static readonly AsyncLocal<int> Turn = new();

                    public override async Task<TestResult[]> ExecuteAsync(ITestMethod testMethod)
                    {
                        List<TestResult> results = [];
                        for (var i = 0; i < times; i++)
                        {
                            Turn.Value = i;
                            results.Add(await testMethod.InvokeAsync(null));
                        }

                        return [.. results];
                    }
                }
                """,
        },
    };

    /// <summary>한 메서드가 여러 번 도는 클래스들과, 버려지는 검사가 있는 클래스.</summary>
    static void CreateRuns(string root, string name)
    {
        var framework = Of(name);
        Write(root, $"tests/{name}.Tests/{name}.Tests.csproj", TestFramework.Of(name).Project("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", framework.Properties));
        if (framework.Extra.Length > 0) Write(root, $"tests/{name}.Tests/Extra.cs", framework.Extra);
        Write(root, $"tests/{name}.Tests/Traces.cs", StubTraces.Source(name, Marker));
        if (framework.Together || name == "XUnit") Write(root, $"tests/{name}.Tests/Limited.cs", StubTraces.LimitedSource(name));
        Write(root, $"tests/{name}.Tests/Runs.cs", """
            using System.Collections.Concurrent;
            using System.Diagnostics;
            using System.Runtime.CompilerServices;

            internal static class Runs
            {
                static readonly ConcurrentDictionary<string, int> turns = new();
                static readonly ConcurrentDictionary<string, int> bodies = new();

                /// 이 메서드를 부른 것이 count번의 되풀이 가운데 몇 번째인가. 0부터 센다.
                public static int Turn(int count, [CallerMemberName] string name = "") => (turns.AddOrUpdate(name, 1, static (_, n) => n + 1) - 1) % count;

                /// 사본에서 이 이름으로 처음 부른 것은 until번째 것이 시작할 때까지 기다렸다가 거짓을 준다. 아무도 오지 않아도 10초면 그만 기다린다. 나머지는 잠깐 쉬고 참을 준다: 처음 것의 거짓이 그동안 온다.
                public static async Task<bool> Pass(string name, int until)
                {
                    if (!Here.Copy) return true;
                    if (bodies.AddOrUpdate(name, 1, static (_, n) => n + 1) > 1)
                    {
                        await Task.Delay(200);
                        return true;
                    }

                    return await Fail(() => bodies[name] >= until);
                }

                static int left;
                static int watched;

                /// 사본에서 처음 부른 것은 이웃(Watch)이 돌기 시작할 때까지 기다렸다가 거짓을 준다. 나머지는 곧 참을 준다.
                public static async Task<bool> Leave() => !Here.Copy || Interlocked.Increment(ref left) > 1 || await Fail(() => Volatile.Read(ref watched) > 0);

                /// 늘 참을 준다. 버려진 검사가 그동안 실패하도록 잠깐 쉰다.
                public static async Task<bool> Watch()
                {
                    if (!Here.Copy) return true;
                    Interlocked.Increment(ref watched);
                    await Task.Delay(50);
                    return true;
                }

                static async Task<bool> Fail(Func<bool> when)
                {
                    for (var clock = Stopwatch.StartNew(); !when() && clock.Elapsed < TimeSpan.FromSeconds(10);) await Task.Delay(5);
                    return false;
                }
            }
            """);

        var properties = $$"""
            {{framework.Class}}
            public sealed class RunsProperties
            {
            {{Test(framework.Test, "Runs", "Right.Once", Right("1"))}}
            {{Test(framework.Retry, "Runs", "Right.Retry", Right("1"))}}
            {{Test(framework.Repeat, "Runs", "Right.Repeat", Right("1"))}}
            {{Test(framework.Retry, "Runs", "Weak.Retry", Weak("turn % 2 == 0"), "Runs.Turn(2)")}}
            {{Several(framework.Repeat, "RepeatFirst", "turn == 0", framework.Turn)}}
            {{Several(framework.Repeat, "RepeatLast", "turn == 2", framework.Turn)}}
            }
            """;
        if (framework.Timed is { } timed)
            properties += $$"""


                {{framework.Class}}
                public sealed class LateProperties
                {
                {{Test(timed, "Late", "Next", Late("next", 2), parameter: framework.Parameter)}}
                {{Test(timed, "Late", "AfterNext", Late("after next", 3), parameter: framework.Parameter)}}
                {{Test(timed, "Late", "Leaves", "_ = Calc.Add(a, 1); " + Says(framework.True, "await Runs.Leave()"), parameter: framework.Parameter)}}
                {{Test(framework.Test, "Late", "Watches", "_ = Calc.Add(a, 1); " + Says(framework.True, "await Runs.Watch()"))}}
                {{Test(framework.Test, "Late", "Quiet", Weak("false"))}}
                {{Test(framework.Test, "Late", "Neighbour", Right("1"))}}
                }
                """;
        if (framework.Argument is { } argument)
            properties += $$"""


                {{argument(1)}}
                {{argument(2)}}
                public sealed class ArgumentProperties(int factor)
                {
                {{Test(framework.Test, "Runs", "Right.Argument", Right("factor"))}}
                {{Several(framework.Test, "ArgumentFirst", "factor == 1")}}
                {{Several(framework.Test, "ArgumentLast", "factor == 2")}}
                }

                {{argument(0)}}
                {{argument(2)}}
                public sealed class SomeArgumentProperties(int factor)
                {
                {{Test(framework.Test, "Runs", "Right.SomeArgument", Says(framework.Equal, "a * factor", "Calc.Multiply(a, factor)"))}}
                }
                """;
        Write(root, $"tests/{name}.Tests/Properties.cs", $"""
            {framework.Usings}
            using Arith;
            using Proofmark;

            namespace {name}Tests;

            {properties}
            """);

        string Right(string added) => Says(framework.Equal, $"a + {added}", $"Calc.Add(a, {added})");
        string Weak(string fails) => "_ = Calc.Add(a, 1); " + Says(framework.True, $"!(Here.Copy && {fails})");
        string Late(string which, int until) => "_ = Calc.Add(a, 1); " + Says(framework.True, $"await Runs.Pass(\"{which}\", {until})");
        static string Says(string assertion, params string[] parts) => string.Format(CultureInfo.InvariantCulture, assertion, parts);

        // 여러 번 가운데 한 번에만 실패하는 것. 함께 도는 프레임워크에서는 실패하는 것이나 통과하는 것이 늦게 끝나는 모양을 더 둔다.
        string Several(string attribute, string shape, string fails, string turn = "") => string.Concat(
            from order in framework.Together ? (string[])["", ".FailsLate", ".PassesLate"] : [""]
            let wait = order switch { ".FailsLate" => $"if ({fails}) await Task.Delay(20); ", ".PassesLate" => $"if (!({fails})) await Task.Delay(20); ", _ => "" }
            select Test(attribute, "Runs", $"Weak.{shape}{order}", wait + Weak(fails), turn));

        // turn은 메서드를 부를 때마다 한 번 정한다: 한 번의 실행 안에서는 모든 사례가 같다.
        string Test(string attribute, string group, string id, string body, string turn = "", string parameter = "") => $$"""

                [{{attribute}}, Proposition(Id = "{{group}}.{{name}}.{{id}}")]
                public async Task {{id.Replace('.', '_')}}({{parameter}})
                {
                    {{(turn.Length > 0 ? $"var turn = {turn};" : "")}}
                    await Prop.CheckAsync(async (d, token) =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        {{body}}
                        await Task.CompletedTask;
                    }, new PropertyOptions { Examples = 5 });
                }

            """;
    }
}
