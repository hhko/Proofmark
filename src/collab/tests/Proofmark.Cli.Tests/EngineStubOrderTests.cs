using System.Formats.Tar;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// stub 실행은 사용자의 테스트를 방해하지 않는다(#275). 하나뿐인 것을 쥐는 앱이 넷 있다: 고정 포트(Port), 이름 있는 뮤텍스(Mutex), 혼자 쓰는 파일(Lock), DB(Db). 준비에서 쥐고 정리에서 놓으며, 얻고 놓을 때 쪽지를 남긴다. 쪽지는 받아 갈
/// 때까지 기다리므로, 바깥은 stub이 무엇을 얻은 바로 그때 사용자의 테스트가 살아 있는지 운영체제에 묻는다. DB의 서버는 이 테스트다(<see cref="FakePostgres"/>).
/// Old는 옛 엔진을 참조하는 앱이고 파일 하나를 쥔다. Watch는 아무것도 쥐지 않지만 제 테스트가 둘레를 본다: 제가 일하는 데 얼마나 걸리는지, 앱 옆의 파일을 혼자 쓸 수 있는지. 이 앱들(Order.slnx)을 <c>dotnet test</c>만으로도 돌려(<see cref="alone"/>) 견준다.
/// List는 앱들의 프로세스가 몇인지 본다. 프로세스를 나열하는 앱이 하나라도 있으면 도구는 stub 실행을 모두 미루어(Q592) 다른 앱의 방해가 가려진다. 그래서 따로 둔 솔루션(Listing.slnx)에만 넣는다. 그 판단은 명령이 빌드하며 남긴 기록에서
/// 나오므로, 이것만 빌드하는 진짜 명령으로 부른다. 앱은 모두 클래스에서 한 번 빌드한다. 환경 변수를 바꾸는 명령을 부르므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubOrderTests
{
    /// <summary>
    /// stub 실행을 모르던 엔진의 커밋(#275 앞). Old가 이것을 참조한다. 얕은 복제에는 없을 수 있고, 그러면 Old를 만들지 않는다. 이런 엔진과 만난 stub 실행은 잡지 않은 예외로 끝날 수 있고 Windows는 그것을 알리는 창을
    /// 띄울 수 있으므로, 거기서는 CI에서만 만든다.
    /// </summary>
    const string OldEngine = "8595279";
    static readonly Lazy<byte[]?> oldEngine = new(() => StubApps.Unattended && Harness.Process("git", ["-C", RepositoryRoot(), "archive", "--format=tar", OldEngine, "--", "src/engine/src", "src/engine/gen"]) is (0, var tar, _) ? tar : null);

    /// <summary>Order.slnx의 앱.</summary>
    static string[] Apps => ["Port", "Mutex", "Lock", "Db", .. oldEngine.Value is null ? (string[])[] : ["Old"], "Watch"];

    /// <summary>프로세스를 나열하는 앱과, 그 곁에서 도는 앱 하나.</summary>
    static readonly string[] Listing = ["List", "Lock"];

    /// <summary>바깥에서 본 일 하나. Copy는 빌드의 출력 폴더가 아닌 곳에서 돌았다는 뜻이고, Beside는 그때 사용자의 테스트가 아직 살아 있었다는 뜻이다.</summary>
    sealed record Seen(TimeSpan At, bool Copy, string App, int Process, bool Beside, string What)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{At.TotalSeconds:F3} {(Copy ? "stub run" : "user's test")} of {App} ({Process}){(Copy && Beside ? " beside a user's test" : "")}: {What}");
    }

    sealed record Command(AppsRun Run, IReadOnlyList<Seen> Seen)
    {
        public string Told(string id) => string.Join("\n", Seen) + "\n" + Run.About(id);
    }

    static IReadOnlyList<Seen> alone = [];
    static Command all = null!;
    static Command listing = null!;
    static DirectoryInfo root = null!;
    /// <summary>Db가 쥐는 DB의 서버와, Db가 허락 없이 잇는 DB의 서버.</summary>
    static FakePostgres database = null!, elsewhere = null!;

    /// <summary>지금 도는 명령을 보는 것. DB의 서버도 여기에 적는다.</summary>
    static Watching? watching;

    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-order-");
        (database, elsewhere) = (Serving("database"), Serving("elsewhere"));
        StubApps.Solution(root.FullName, "Every.slnx", Apps.Union(Listing));
        Create(root.FullName);
        var (exit, stdout, stderr) = Harness.Process("dotnet", ["build", Path.Combine(root.FullName, "Every.slnx"), "-v", "q", "--nologo"], workingDirectory: root.FullName);
        Assert.AreEqual(0, exit, System.Text.Encoding.UTF8.GetString(stdout) + stderr);

        alone = Alone();
        all = All();
        listing = Test(() => RunCli("test", "--", "--solution", Path.Combine(root.FullName, "Listing.slnx")));
    }

    /// <summary>제가 본 것을 <paramref name="name"/>의 일로 적는 서버.</summary>
    static FakePostgres Serving(string name) =>
        new((who, what) => watching?.Add(!who.StartsWith("build_", StringComparison.Ordinal), name, int.TryParse(who.Split('_')[^1], CultureInfo.InvariantCulture, out var id) ? id : 0, what));

    static IReadOnlyList<Seen> Alone() => Watched(() =>
    {
        var (exit, stdout, stderr) = Harness.Process("dotnet", ["test", "--no-build", "--solution", Path.Combine(root.FullName, "Order.slnx")], workingDirectory: root.FullName);
        Assert.AreEqual(0, exit, System.Text.Encoding.UTF8.GetString(stdout) + stderr);
    });

    static Command All() => Test(() => TestBuilt(root.FullName, [], "--", "--solution", Path.Combine(root.FullName, "Order.slnx")));

    static Command Test(Func<CliRun> command)
    {
        CliRun cli = null!;
        var seen = Watched(() => cli = command());
        return new(new(cli, [.. seen.Select(s => $"{(s.Copy ? "copy" : "build")}_{s.App}_{s.Process}")]), seen);
    }

    /// <summary>명령들이 도는 동안 죽은 앱의 프로세스와 그 종료 코드.</summary>
    static readonly List<string> crashed = [];

    /// <summary>
    /// 명령이 도는 동안 나타난 앱의 프로세스를 이름으로 찾아 손잡이를 쥐고, 명령이 끝난 뒤 종료 코드를 읽는다. 앱의 코드를 하나도 돌리지 못하고 죽은 stub 실행은 쪽지를 남기지 못하므로 이렇게 본다.
    /// 제 자식이 아닌 프로세스의 종료 코드는 Windows에서만 읽을 수 있다.
    /// </summary>
    sealed class Ends : IDisposable
    {
        readonly Dictionary<int, (string App, System.Diagnostics.Process Process)> held = [];
        readonly CancellationTokenSource stop = new();
        readonly Task looking;

        public Ends() => looking = OperatingSystem.IsWindows() ? Task.Factory.StartNew(Look, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default) : Task.CompletedTask;

        void Look()
        {
            do
            {
                foreach (var app in Apps.Union(Listing))
                    foreach (var one in System.Diagnostics.Process.GetProcessesByName(app + ".Tests"))
                        if (held.ContainsKey(one.Id) || !Hold(one)) one.Dispose();
                        else held.Add(one.Id, (app, one));
            }
            while (!stop.Token.WaitHandle.WaitOne(100));
        }

        /// <summary>찾은 사이에 끝났으면 손잡이를 열 수 없다.</summary>
        static bool Hold(System.Diagnostics.Process process)
        {
            try
            {
                return !process.SafeHandle.IsInvalid;
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }

        /// <summary>Windows는 죽은 까닭을 음수로 남긴다(잡지 않은 예외는 0xE0434352). -1은 남이 멈춘 것이다.</summary>
        public IEnumerable<string> Crashed()
        {
            stop.Cancel();
            looking.GetAwaiter().GetResult();
            return [.. from end in held where end.Value.Process.HasExited && end.Value.Process.ExitCode < -1 select $"{end.Value.App} ({end.Key}): 0x{end.Value.Process.ExitCode:X8}"];
        }

        public void Dispose()
        {
            stop.Cancel();
            looking.Wait();
            foreach (var (_, process) in held.Values) process.Dispose();
            stop.Dispose();
        }
    }

    /// <summary>명령 하나가 도는 동안 앱들이 남긴 쪽지와 DB의 서버가 본 일, 그리고 그때마다 사용자의 테스트가 하나라도 살아 있었는지.</summary>
    static IReadOnlyList<Seen> Watched(Action command)
    {
        if (Directory.Exists(Ended(root.FullName))) Directory.Delete(Ended(root.FullName), recursive: true);
        Directory.CreateDirectory(Ended(root.FullName));
        using var one = watching = new Watching();
        using (var notes = new StubNotes(StubApps.Telling(root.FullName), (note, _) =>
        {
            var said = note.Split('_', 4);
            one.Add(said[0] == "copy", said[1], int.Parse(said[2], CultureInfo.InvariantCulture), said.Length == 3 ? "starts" : said[3]);
        }))
        {
            using var ends = new Ends();
            command();
            _ = notes.Finish();
            crashed.AddRange(ends.Crashed());
        }

        watching = null;
        return one.Seen;
    }

    sealed class Watching : IDisposable
    {
        readonly List<Seen> seen = [];
        readonly List<System.Diagnostics.Process> users = [];
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        public void Add(bool copy, string app, int process, string what)
        {
            lock (seen)
            {
                if (what == "starts" && !copy) users.Add(System.Diagnostics.Process.GetProcessById(process));
                seen.Add(new(clock.Elapsed, copy, app, process, users.Any(u => !u.HasExited), what));
            }
        }

        public IReadOnlyList<Seen> Seen
        {
            get
            {
                lock (seen) return [.. seen];
            }
        }

        public void Dispose()
        {
            foreach (var user in users) user.Dispose();
        }
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        database?.Dispose();
        elsewhere?.Dispose();
        if (root is not null) Delete(root);
    }

    /// <summary>사용자의 테스트가 끝나기 전에는 stub 실행이 하나뿐인 것을 얻지 않는다. 얻으려다 멈추는 것은 괜찮다: 끝난 뒤에 다시 돌면 된다.</summary>
    [TestMethod]
    [DataRow("Port")]
    [DataRow("Mutex")]
    [DataRow("Lock")]
    [DataRow("Db")]
    public void Stub_run_takes_what_exists_once_only_after_the_tests_of_the_user(string app)
    {
        var took = all.Seen.Where(s => s.Copy && s.App == app && s.What == "took").ToList();
        Assert.IsNotEmpty(took, $"Precondition: a stub run took it.\n{all.Told(app + ".Right")}");
        Assert.IsFalse(took.Any(s => s.Beside), all.Told(app + ".Right"));
    }

    /// <summary>사용자의 테스트는 하나뿐인 것을 언제나 얻는다. 먼저 쥔 stub 실행 때문에 실패하지 않는다.</summary>
    [TestMethod]
    [DataRow("Port")]
    [DataRow("Mutex")]
    [DataRow("Lock")]
    [DataRow("Db")]
    public void Test_of_the_user_gets_what_exists_once(string app) =>
        CollectionAssert.AreEqual((string[])["starts", "took", "left"], all.Seen.Where(s => !s.Copy && s.App == app).Select(s => s.What).ToArray(), all.Told(app + ".Right"));

    /// <summary>하나뿐인 것을 쥐는 앱의 맞는 property는 증명된다. stub 실행끼리도 부딪히지 않는다.</summary>
    [TestMethod]
    [DataRow("Port")]
    [DataRow("Mutex")]
    [DataRow("Lock")]
    [DataRow("Db")]
    public void App_that_holds_what_exists_once_is_proven(string app) => all.Run.AssertProven(app + ".Right");

    /// <summary>DB에는 잇는 것부터 사용자의 테스트가 끝난 뒤다. 도구가 DB의 사본을 만들려고 잇는 것도 같다. 서버가 본 때로 확인한다.</summary>
    [TestMethod]
    public void Stub_run_connects_to_the_database_only_after_the_tests_of_the_user()
    {
        var reached = all.Seen.Where(s => s.Copy && s.App == "database").ToList();
        Assert.IsNotEmpty(reached, $"Precondition: a stub run connected.\n{all.Told("Db.Right")}");
        Assert.IsFalse(reached.Any(s => s.Beside), all.Told("Db.Right"));
    }

    /// <summary>stub 실행은 원본 DB에 잇지 않는다. 제가 만든 사본만 쓰고, 끝나기 전에 모두 지운다.</summary>
    [TestMethod]
    public void Stub_run_uses_copies_of_the_database_and_drops_them()
    {
        string[] did = [.. all.Seen.Where(s => s.Copy && s.App == "database").Select(s => s.What)];
        string[] made = [.. did.Where(w => w.StartsWith("runs create database ", StringComparison.Ordinal)).Select(Name)];
        Assert.IsNotEmpty(made, $"Precondition: a stub run made a copy.\n{all.Told("Db.Right")}");
        Assert.DoesNotContain("connects to shop", did, all.Told("Db.Right"));
        string[] dropped = [.. did.Where(w => w.StartsWith("runs drop database ", StringComparison.Ordinal)).Select(Name)];
        Assert.IsEmpty(made.Except(dropped).ToArray(), all.Told("Db.Right"));

        static string Name(string what) => what.Split('"')[1];
    }

    /// <summary>허락하지 않은 DB에 잇는 property는 막혔다는 까닭과, 그 서버를 허락하는 설정을 듣는다. stub 실행은 그 서버에 잇지 않는다. 허락한 DB를 쥐는 이웃은 그대로 증명된다.</summary>
    [TestMethod]
    public void Property_that_opens_a_database_without_permission_is_told_the_setting()
    {
        const string Id = "Db.Elsewhere";
        Assert.IsTrue(all.Seen.Any(s => s is { Copy: false, App: "elsewhere" }), $"Precondition: the run on the implementation connected.\n{all.Told(Id)}");
        Assert.IsFalse(all.Seen.Any(s => s is { Copy: true, App: "elsewhere" }), all.Told(Id));
        Assert.AreEqual(NotProven, all.Run.Cli.Verdict(Id), all.Told(Id));
        CollectionAssert.AreEqual((string[])["blocked", "blocked"], all.Run.Reasons(Id), all.Told(Id));
        foreach (var stub in all.Run.Cli.Entry(Id).GetProperty("notRejected").EnumerateArray())
            Assert.AreEqual($"ProofmarkStubHosts=127.0.0.1:{elsewhere.Port}", stub.TryGetProperty("allow", out var allow) ? allow.GetString() : null, all.Told(Id));
        all.Run.AssertProven("Db.Right");
    }

    static void SkipWithoutOld()
    {
        if (!StubApps.Unattended) Assert.Inconclusive("On Windows a stub run that meets this engine can open an error window, so this runs there only in CI.");
        if (oldEngine.Value is null) Assert.Inconclusive($"The commit {OldEngine} is not in this clone.");
    }

    /// <summary>
    /// 판이 다른 엔진을 참조하는 앱도 방해받지 않는다. 그 엔진은 도구가 건네는 새 말을 모르므로, 기다리라고 띄운 프로세스가 곧바로 사용자의 코드를 돌릴 수 있다. 그 앱에서는 stub을 돌리지 않고(Q556) property는 증명되지 않는다. 까닭은 표준 오류가 말한다(아래 테스트). 이웃 앱은 제 판정을 받는다.
    /// </summary>
    [TestMethod]
    public void App_with_an_engine_of_another_version_is_left_alone_and_told_why()
    {
        SkipWithoutOld();
        CollectionAssert.AreEqual((string[])["starts", "took", "left"], all.Seen.Where(s => !s.Copy && s.App == "Old").Select(s => s.What).ToArray(), all.Told("Old.Right"));
        Assert.IsFalse(all.Seen.Any(s => s.Copy && s.App == "Old" && s.What != "starts" && s.Beside), all.Told("Old.Right"));
        Assert.AreEqual(NotProven, all.Run.Cli.Verdict("Old.Right"), all.Told("Old.Right"));
        Assert.AreEqual(0, RejectionTests.Counts(all.Run.Cli, "Old.Right").Rejected, all.Told("Old.Right"));
        all.Run.AssertProven("Lock.Right");
    }

    /// <summary>그 까닭은 판이다: 표준 오류의 한 줄이 그 앱의 이름과 판(version)을 함께 말한다.</summary>
    [TestMethod]
    public void App_with_an_engine_of_another_version_is_told_that_the_versions_differ()
    {
        SkipWithoutOld();
        Assert.IsTrue(all.Run.Cli.Stderr.Split('\n').Any(l => l.Contains("Old", StringComparison.Ordinal) && l.Contains("version", StringComparison.OrdinalIgnoreCase)), $"{all.Told("Old.Right")}\n{all.Run.Cli.Stderr}");
    }

    /// <summary>앱의 프로세스는 하나도 잡지 않은 예외로 죽지 않는다. 판이 다른 엔진과 만난 stub 실행도 같다. Windows는 그런 끝을 이벤트 로그에 적고 알리는 창을 띄울 수 있다.</summary>
    [TestMethod]
    public void No_process_of_the_apps_ends_with_an_unhandled_exception()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Only Windows tells how a process that is not a child ended.");
        Assert.IsEmpty(crashed, $"{string.Join("\n", crashed)}\n{all.Run.Cli.Stderr}");
    }

    /// <summary>둘레를 보는 테스트가 본 것. 앞말이 <paramref name="what"/>인 쪽지 하나의 나머지다.</summary>
    static string Looked(IReadOnlyList<Seen> seen, string what, string app = "Watch") =>
        Assert.ContainsSingle(s => !s.Copy && s.App == app && s.What.StartsWith(what + " ", StringComparison.Ordinal), seen, $"{app} told once what it {what}:\n{string.Join("\n", seen)}").What[(what.Length + 1)..];

    /// <summary>
    /// 프로세스를 나열하는 사용자의 테스트는 <c>dotnet test</c>만 돌릴 때와 같은 것을 본다: 솔루션의 어느 앱도 프로세스가 둘이 되지 않는다. 기다리기만 하는 stub 실행도 목록에는 보이므로, 나열하는 앱이 하나라도 있으면 어느 앱의
    /// stub 실행도 테스트 곁에 서지 않는다. 그래도 두 앱 모두 판정을 받는다.
    /// </summary>
    [TestMethod]
    public void Test_that_lists_processes_sees_no_second_process_of_an_app()
    {
        Assert.AreEqual("0", Looked(listing.Seen, "doubled", "List"), listing.Told("List.Right"));
        foreach (var app in Listing) listing.Run.AssertProven(app + ".Right");
    }

    /// <summary>
    /// 시간 한도가 빠듯한 사용자의 테스트도 결과가 같다. Watch는 모든 코어로 같은 양의 일을 30번 하고, 느린 쪽에서 다섯째에 걸린 시간을 알린다. 모든 코어를 쓰는 프로세스가 하나 더 곁에서 돌면 이 시간이 두 배쯤 된다.
    /// 1.5배는 가설이다. 방해가 없어도 다른 프로그램이 도는 컴퓨터에서는 1.4배까지 흔들렸으므로, 넘으면 처음부터 한 번 더 재고 두 번 다 넘을 때만 실패한다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Test_with_a_tight_time_limit_takes_no_longer_than_without_stubs()
    {
        var (without, with) = (Worked(alone), Worked(all.Seen));
        Console.WriteLine($"{without} ms without stubs, {with} ms with them at first.");
        if (with >= without * 1.5) (without, with) = (Worked(Alone()), Worked(All().Seen));
        Assert.IsLessThan(without * 1.5, with, $"{without} ms without stubs, {with} ms with them.\n{all.Told("Watch.Right")}");

        static int Worked(IReadOnlyList<Seen> seen) => int.Parse(Looked(seen, "worked"), CultureInfo.InvariantCulture);
    }

    /// <summary>앱 옆의 파일과 폴더를 혼자 쓰고 옮기고 지우는 사용자의 테스트는 한 번도 막히지 않는다. 도구가 사본을 만들려고 그 파일을 읽고 있으면 Windows에서 막힌다.</summary>
    [TestMethod]
    public void Test_that_moves_files_beside_the_app_is_never_in_the_way_of_the_tool()
    {
        Assert.AreEqual("0", Looked(alone, "troubles"), "Precondition: nothing is in the way without stubs.");
        Assert.AreEqual("0", Looked(all.Seen, "troubles"), all.Told("Watch.Right"));
    }

    /// <summary>stub 실행이 모두 끝까지 돌았다. 그렇지 않으면 위의 "방해하지 않는다"는 아무 말도 아니다.</summary>
    [TestMethod]
    public void App_that_looks_around_is_proven()
    {
        all.Run.AssertProven("Watch.Right");
        all.Run.AssertNoneProven("Watch", "Watch.Right", "Watch.Heavy");
    }

    // ---- 앱 ----

    /// <summary>사용자의 테스트를 끝낸 앱이 제 이름의 파일을 두는 폴더. Watch와 List가 기다린다.</summary>
    static string Ended(string root) => Path.Combine(root, "ended");

    static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    static void Create(string root)
    {
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }
            """);
        var port = FreePort();
        CreateHolding(root, "Port", $$"""
            var listener = new TcpListener(IPAddress.Loopback, {{port}});
            listener.Start();
            return listener;
            """, $"<ProofmarkStubHosts>127.0.0.1:{port}</ProofmarkStubHosts>");
        CreateHolding(root, "Mutex", $$"""
            var mutex = new System.Threading.Mutex(false, @"Local\{{Path.GetFileName(root)}}", out var first);
            return first ? mutex : throw new InvalidOperationException("The app runs already.");
            """);
        CreateHolding(root, "Lock", Locking("app"));
        // 잇는 문자열은 누가 이었는지도 서버에 말한다.
        static string Connecting(FakePostgres server) =>
            $$"""new Npgsql.NpgsqlConnection($"Host=127.0.0.1;Port={{server.Port}};Database=shop;Username=tests;Password=tests;SSL Mode=Disable;Pooling=false;Server Compatibility Mode=NoTypeLoading;Application Name={(Here.Copy ? "copy" : "build")}_{Environment.ProcessId}")""";
        CreateHolding(root, "Db", $$"""
            var connection = {{Connecting(database)}};
            connection.Open();
            using var command = new Npgsql.NpgsqlCommand("insert into runs values (1)", connection);
            command.ExecuteNonQuery();
            return connection;
            """, $"<ProofmarkStubHosts>127.0.0.1:{database.Port}</ProofmarkStubHosts>", $"""
            <FrameworkReference Include="Microsoft.AspNetCore.App" />
            {AppPackages.Reference("Npgsql")}
            """, $$"""

                [TestMethod, Proposition(Id = "Db.Elsewhere")]
                public void Elsewhere() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    using var connection = {{Connecting(elsewhere)}};
                    connection.Open();
                    Assert.AreEqual(a + 1, Calc.Add(a, 1));
                }, new PropertyOptions { Examples = 5 });

            """);
        if (oldEngine.Value is { } tar) CreateOld(root, tar);
        CreateWatch(root);
        CreateList(root);
        foreach (var (name, apps) in ((string, string[])[])[("Order.slnx", Apps), ("Listing.slnx", Listing)])
            Write(root, name, $"""
                <Solution>
                  {string.Join("\n  ", apps.Select(app => $"<Project Path=\"tests/{app}.Tests/{app}.Tests.csproj\" />"))}
                </Solution>
                """);
    }

    /// <summary>파일 하나를 혼자 쥔다.</summary>
    static string Locking(string name) => $$"""return new FileStream(@"{{Path.Combine(root.FullName, name + ".lock")}}", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);""";

    /// <summary>
    /// 옛 엔진과 그것을 참조하는 앱. 엔진은 옛 커밋의 소스에서 라이브러리와 생성기만 빌드한다. 패키지에 함께 있던 빌드 파일(Proofmark.targets)도 그 커밋의 것을 쓴다.
    /// </summary>
    static void CreateOld(string root, byte[] tar)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "older")).FullName;
        using (var stream = new MemoryStream(tar)) TarFile.ExtractToDirectory(stream, folder, overwriteFiles: false);
        var (engine, generators) = (Path.Combine(folder, "src", "engine", "src"), Path.Combine(folder, "src", "engine", "gen"));
        Write(engine, "Proofmark.csproj", Library().Replace("</PropertyGroup>", "<Version>0.0.0-alpha.0.112</Version></PropertyGroup>", StringComparison.Ordinal));
        Write(generators, "Proofmark.Generators.csproj", Library(AppPackages.Reference("Microsoft.CodeAnalysis.CSharp", "PrivateAssets=\"all\""), "<TargetFramework>netstandard2.0</TargetFramework><LangVersion>15</LangVersion>"));
        CreateHolding(root, "Old", Locking("old"));
        var project = Path.Combine(root, "tests", "Old.Tests", "Old.Tests.csproj");
        File.WriteAllText(project, File.ReadAllText(project)
            .Replace(Path.Combine(RepositoryRoot(), "src", "engine", "src"), engine, StringComparison.Ordinal)
            .Replace(Path.Combine(RepositoryRoot(), "src", "engine", "gen"), generators, StringComparison.Ordinal));
        Write(root, "tests/Old.Tests/Directory.Build.targets", $"""
            <Project>
              <Import Project="{Path.Combine(engine, "build", "Proofmark.targets")}" />
            </Project>
            """);
    }

    static void CreateHolding(string root, string app, string take, string properties = "", string items = "", string more = "")
    {
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", TestProject(items + """<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions + properties));
        Write(root, $"tests/{app}.Tests/Tests.cs", $$"""
            using System.Net;
            using System.Net.Sockets;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace {{app}}Tests;

            [TestClass]
            public sealed class Tests
            {
                static IDisposable? held;

                [AssemblyInitialize]
                public static void Prepare(TestContext context)
                {
                    try
                    {
                        held = Take();
                    }
                    catch (Exception error)
                    {
                        Tell("busy " + error.GetType().Name);
                        throw;
                    }

                    Tell("took");
                }

                static IDisposable Take()
                {
                    {{take.ReplaceLineEndings("\n        ")}}
                }

                [AssemblyCleanup]
                public static void Finish()
                {
                    held?.Dispose();
                    Tell("left");
                    if (!Here.Copy) File.WriteAllText(@"{{Path.Combine(Ended(root), app)}}", "");
                }

                static void Tell(string what) => StubNote.Leave(@"{{StubApps.Telling(root)}}", $"{(Here.Copy ? "copy" : "build")}_{{app}}_{Environment.ProcessId}_{what}");

                [TestMethod, Proposition(Id = "{{app}}.Right")]
                public void Right() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Calc.Add(a, 1));
                }, new PropertyOptions { Examples = 5 });
            {{more}}
                /// 구현 실행을 길게 한다. 이 사이에 stub 실행이 끼어들면 하나뿐인 것을 놓고 다툰다.
                [TestMethod]
                public void Takes_a_while()
                {
                    if (!Here.Copy) Thread.Sleep(2000);
                }
            }
            """);
    }

    /// <summary>다른 앱들(<paramref name="others"/>)의 테스트가 모두 끝나고도 얼마쯤 지났는지 아는 코드. 끝난 앱의 stub 실행이 그 뒤에 곁에서 시작하는 것까지 보게 한다.</summary>
    static string Others(string root, IEnumerable<string> others) => $$"""
        using System.Diagnostics;

        internal static class Others
        {
            static readonly string[] Ended = [.. ((string[])["{{string.Join("\", \"", others)}}"]).Select(app => Path.Combine(@"{{Ended(root)}}", app))];
            static readonly Stopwatch Clock = Stopwatch.StartNew();
            static DateTime? until;

            /// 모두 끝나고(길어도 1분을 기다린다), 이 앱이 뜨고서 마지막 앱이 끝나기까지 걸린 만큼 더 지났는가(길어도 10초). stub 실행도 앱이므로 뜨는 데 그보다 오래 걸리지 않는다.
            public static bool Settled
            {
                get
                {
                    if (until is null && (Clock.Elapsed > TimeSpan.FromMinutes(1) || Ended.All(File.Exists)))
                    {
                        using var self = Process.GetCurrentProcess();
                        var last = Ended.Max(File.GetLastWriteTime);
                        var more = last - self.StartTime;
                        until = last + (more < TimeSpan.FromSeconds(10) ? more : TimeSpan.FromSeconds(10));
                    }

                    return DateTime.Now > until;
                }
            }
        }
        """;

    /// <summary>앱들의 프로세스를 나열하는 앱.</summary>
    static void CreateList(string root)
    {
        Write(root, "tests/List.Tests/List.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions));
        Write(root, "tests/List.Tests/Others.cs", Others(root, Listing.Where(app => app != "List")));
        Write(root, "tests/List.Tests/Tests.cs", $$"""
            using System.Diagnostics;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace ListTests;

            [TestClass]
            public sealed class Tests
            {
                [TestMethod, Proposition(Id = "List.Right")]
                public void Right() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Calc.Add(a, 1));
                }, new PropertyOptions { Examples = 5 });

                /// 이 솔루션의 앱 가운데 프로세스가 한때 둘 이상이던 것의 수와 이름을 알린다. 다른 앱의 테스트가 모두 끝난 뒤에도 더 본다.
                [TestMethod]
                public void Lists_processes()
                {
                    if (Here.Copy) return;
                    HashSet<string> doubled = [];
                    while (!Others.Settled)
                    {
                        foreach (var app in (string[])["{{string.Join("\", \"", Listing)}}"])
                        {
                            var found = Process.GetProcessesByName(app + ".Tests");
                            if (found.Length > 1) doubled.Add($"{app}={found.Length}");
                            foreach (var one in found) one.Dispose();
                        }

                        Thread.Sleep(20);
                    }

                    StubNote.Leave(@"{{StubApps.Telling(root)}}", $"build_List_{Environment.ProcessId}_doubled {string.Join(" ", doubled.Order().Prepend($"{doubled.Count}"))}");
                }
            }
            """);
    }

    /// <summary>
    /// 둘레를 보는 앱. Heavy는 모든 코어를 1초쯤 쓰는 약한 property이고 맨 앞에 있다. stub 실행이 곁에서 돌면, 구현 실행이 Looks_around를 하는 동안 Heavy를 하게 된다.
    /// </summary>
    static void CreateWatch(string root)
    {
        Write(root, "tests/Watch.Tests/Others.cs", Others(root, Apps.Where(app => app != "Watch")));
        Write(root, "tests/Watch.Tests/Watch.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions));
        Write(root, "tests/Watch.Tests/Tests.cs", $$"""
            using System.Diagnostics;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace WatchTests;

            [TestClass]
            public sealed class Tests
            {
                static void Tell(string what) => StubNote.Leave(@"{{StubApps.Telling(root)}}", $"{(Here.Copy ? "copy" : "build")}_Watch_{Environment.ProcessId}_{what}");

                [TestMethod, Proposition(Id = "Watch.Heavy")]
                public void Heavy() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Work();
                    _ = Calc.Add(a, 1);
                    Assert.IsGreaterThan(0, a);
                }, new PropertyOptions { Examples = 10 });

                [TestMethod, Proposition(Id = "Watch.Right")]
                public void Right() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Calc.Add(a, 1));
                }, new PropertyOptions { Examples = 5 });

                /// 모든 코어로 같은 양의 일을 30번 하면서, 그동안 다른 스레드가 앱 옆의 파일을 쓴다. 그 스레드는 다른 앱의 테스트가 모두 끝난 뒤에도 더 본다: 도구가 그때 이 앱을 베끼기 시작하면 막힌다.
                [TestMethod]
                public void Looks_around()
                {
                    if (Here.Copy) return;
                    using var stop = new CancellationTokenSource();
                    var moving = Task.Factory.StartNew(() => Troubles(stop.Token), TaskCreationOptions.LongRunning);
                    List<long> times = [];
                    for (var i = 0; i < 30; i++)
                    {
                        var clock = Stopwatch.StartNew();
                        Work();
                        times.Add(clock.ElapsedMilliseconds);
                    }

                    Tell($"worked {times.Order().ElementAt(25)}");
                    while (!Others.Settled) Thread.Sleep(20);
                    stop.Cancel();
                    Tell($"troubles {moving.Result}");
                }

                /// 앱 옆의 폴더와 파일을 만들고, 혼자 쓰고, 옮기고, 지우다가 막힌 횟수와 까닭.
                static string Troubles(CancellationToken stop)
                {
                    List<string> troubles = [];
                    while (!stop.IsCancellationRequested)
                    {
                        try
                        {
                            var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "work")).FullName;
                            var file = Path.Combine(folder, "work.dat");
                            using (var own = new FileStream(file, FileMode.Create, FileAccess.ReadWrite, FileShare.None)) own.Write(new byte[64]);
                            File.Move(file, file + ".old");
                            Directory.Move(folder, folder + ".old");
                            Directory.Delete(folder + ".old", recursive: true);
                        }
                        catch (Exception error)
                        {
                            troubles.Add(error.GetType().Name);
                        }

                        Thread.Sleep(1);
                    }

                    return string.Join(" ", troubles.Distinct().Prepend($"{troubles.Count}"));
                }

                /// 코어마다 스레드 하나가 같은 양의 일을 한다.
                static void Work()
                {
                    Thread[] threads = [.. Enumerable.Range(0, Environment.ProcessorCount).Select(_ => new Thread(() => Spin()))];
                    foreach (var thread in threads) thread.Start();
                    foreach (var thread in threads) thread.Join();
                }

                static double Spin()
                {
                    var sum = 0.0;
                    for (var i = 0; i < 4_000_000; i++) sum += Math.Sqrt(i);
                    return sum;
                }
            }
            """);
    }
}
