using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 한 property의 사정은 이웃의 판정을 바꾸지 않는다(#273, #277). 이웃은 같은 앱의 다른 클래스이거나, 같은 솔루션의 다른 앱이다. 사정은 막힌 준비(정적 생성자, 이름 공간, 컬렉션, 어셈블리), 제품의 정적 생성자가 막히거나 던지는 것, 고르지 않은 property, 이름이 같은 어셈블리,
/// 참조한 라이브러리나 경로로 불러온 플러그인에 있는 property, 앱이 돌면서 바꾸는 파일이다. 앱마다 맞는 property는 증명되고, 약한 property는 틀린 답에서도 통과했다는 저의 까닭(passed)을 듣는다.
/// 솔루션 하나(Neighbours.slnx)를 클래스에서 진짜 명령으로 한 번 빌드해 돌리고, 테스트마다 그 결과를 나눠 본다. 환경 변수를 바꾸는 명령을 부르므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubNeighbourTests
{
    /// <summary>
    /// 제품의 정적 생성자가 언제나 막히는 앱(Always), 틀린 답을 받았을 때만 막히는 앱(Wrong), 틀린 답을 받으면 스스로 던지는 앱. 던지는 것은 그 형식을 깨우는 property가 이웃보다 먼저 도는 것(Throws), 형식이 답을 주는
    /// 제품과 같은 어셈블리에 있는 것(Inside), 깨우는 것이 맨 뒤에 도는 것(Last)으로 가른다.
    /// </summary>
    static readonly string[] Broken = ["Always", "Wrong", "Throws", "Inside", "Last"];

    static readonly string[] Apps = ["Static", "Assembly", "Namespace", "Collection", .. Broken, "One", "Two", "Host", "Files"];

    static DirectoryInfo root = null!;
    static Outside outside = null!;

    /// <summary>아무도 듣지 않는 포트. 다른 프로그램이 쓰지 못하게 이 소켓이 쥐고 있다.</summary>
    static Socket closed = null!;
    static AppsRun run = null!;

    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        // 링크를 푼 경로에 둔다. 링크 아래에서는(macOS의 임시 폴더) .NET SDK가 하위 폴더에서 배포하는 파일(site/who.txt)의 폴더를 잃어, 앱이 옆에서 찾지 못한다.
        root = new(CliPackageTests.RealPath(Directory.CreateTempSubdirectory("proofmark-neighbours-").FullName));
        outside = new Outside();
        closed = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        closed.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        StubApps.Solution(root.FullName, "Neighbours.slnx", Apps);
        CreateProducts(root.FullName);
        CreateBlocked(root.FullName);
        CreateBroken(root.FullName);
        CreateSame(root.FullName);
        CreateHost(root.FullName);
        CreateFiles(root.FullName);
        var started = false;
        run = AppsRun.Of(root.FullName, "Neighbours.slnx", (_, _) =>
        {
            if (!started) KeepBusy();
            started = true;
        });
        Assert.IsGreaterThan(20, run.Cli.Ids.Count, $"Precondition: every app is built and run.\n{run.Cli.Stdout}\n{run.Cli.Stderr}");
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        outside?.Dispose();
        closed?.Dispose();
        if (root is not null) Delete(root);
    }

    /// <summary>첫 앱이 뜬 때부터 5초 동안 프로세서마다 스레드 하나가 쉬지 않고 돈다. 앱들은 그 사이에 모두 시작한다. 5초는 가설이다: 더 길면 명령이 그만큼 늦게 끝난다.</summary>
    static void KeepBusy()
    {
        for (var i = 0; i < Environment.ProcessorCount; i++)
            new Thread(() =>
            {
                for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(5);) Thread.SpinWait(10_000);
            }) { IsBackground = true }.Start();
    }

    /// <summary>앱이 열 개 넘게 함께 시작하고 그때 프로세서가 바빠도(<see cref="KeepBusy"/>) 앱마다 stub이 돈다. 앱의 property가 받는 판정은 아래의 테스트들이 본다.</summary>
    [TestMethod]
    public void Every_app_among_many_on_a_busy_computer_gets_its_stubs()
    {
        Assert.IsGreaterThanOrEqualTo(10, Apps.Length);
        string[] without = [.. Apps.Where(app => !run.Notes.Any(n => n.StartsWith($"copy_{app}_", StringComparison.Ordinal)))];
        Assert.IsEmpty(without, $"These never ran on a stub: {string.Join(" ", without)}\n{run.Cli.WholeStderr()}");
    }

    static void AssertOwnReason(string id)
    {
        Assert.AreEqual(NotProven, run.Cli.Verdict(id), run.About(id));
        CollectionAssert.AreEqual((string[])["passed", "passed"], run.Reasons(id), $"{id} passed on a wrong product, and nothing else happened to it.\n{run.About(id)}");
    }

    // ---- 막힌 준비 ----

    /// <summary>
    /// 준비가 다른 프로그램에 이으려다 막힌 property는 증명되지 않고 그 까닭(blocked)을 듣는다. 정적 생성자(Static), 이름 공간의 준비(NUnit의 SetUpFixture), 컬렉션의 준비(xUnit), 어셈블리의 준비(MSTest)다.
    /// </summary>
    [TestMethod]
    [DataRow("Static")]
    [DataRow("Namespace")]
    [DataRow("Collection")]
    [DataRow("Assembly")]
    public void Property_whose_preparation_was_blocked_is_told_so(string level)
    {
        var id = $"Blocked.{level}.Uses";
        AssertWeakNotProven(run.Cli, id, "a preparation that was blocked");
        CollectionAssert.AreEqual((string[])["blocked", "blocked"], run.Reasons(id), run.About(id));
    }

    /// <summary>
    /// 그 준비를 쓰지 않는 이웃은 제 판정을 받는다. Static의 앱은 시작할 때(모듈 초기화)도 이으려다 막히고, 그 예외를 스스로 삼킨다. 어셈블리의 준비가 막히면 그 앱의 테스트는 하나도 돌지 않으므로 여기에 없다.
    /// </summary>
    [TestMethod]
    [DataRow("Static")]
    [DataRow("Namespace")]
    [DataRow("Collection")]
    public void Neighbour_of_a_blocked_preparation_gets_its_own_verdict(string level)
    {
        run.AssertProven($"Blocked.{level}.Before");
        run.AssertProven($"Blocked.{level}.After");
        AssertOwnReason($"Blocked.{level}.Weak");
    }

    /// <summary>막는다는 것은 닿기 전에 멈춘다는 뜻이다: stub 실행은 바깥의 서버에 한 번도 이어지지 않는다. 구현 실행은 이어진다.</summary>
    [TestMethod]
    public void Server_of_another_program_is_not_reached_by_a_blocked_preparation()
    {
        Assert.IsGreaterThan(0, outside.Builds, "Precondition: the run on the implementation reached the server.");
        Assert.AreEqual(0, outside.Copies, "A stub run reached the server of another program.");
    }

    // ---- 제품의 정적 생성자 ----

    /// <summary>
    /// 제품의 형식(Feed)이 처음 쓰일 때 서버에 이어 본다. stub 실행에서는 원래 코드에서도 막힌다. 그 형식을 쓰는 property는 처음 깨운 것도(Wakes), 나중에 쓴 것도(Uses), 예외를 삼키고 단언으로 실패한 것도(Swallowed) 막혔다는
    /// 까닭과 하려던 일을 듣는다.
    /// 다른 프로그램에 소켓을 잇는 일은 설정을 적어도 허락되지 않으므로 설정은 말하지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("Always.Wakes")]
    [DataRow("Always.Uses")]
    [DataRow("Always.Swallowed")]
    public void Type_that_always_reaches_out_when_first_used_is_told_so(string id)
    {
        AssertWeakNotProven(run.Cli, id, "a type that could not start");
        CollectionAssert.AreEqual((string[])["blocked", "blocked"], run.Reasons(id), run.About(id));
        foreach (var stub in run.Cli.Entry(id).GetProperty("notRejected").EnumerateArray())
        {
            Assert.Contains(Closed, stub.GetProperty("attempt").GetString()!, run.About(id));
            Assert.IsFalse(stub.TryGetProperty("allow", out _), run.About(id));
        }
    }

    static string Closed => closed.LocalEndPoint!.ToString()!;

    /// <summary>
    /// 막힌 정적 생성자는 그 형식의 필드를 채우지 못한다. 필드만 보고 제품의 답은 버리는 약한 property는 그 덕에 실패하든(Unfilled) 예외를 삼키고 통과하든(Passes) 증명되지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("Always.Unfilled")]
    [DataRow("Always.Passes")]
    public void Weak_property_gains_nothing_from_fields_that_were_not_filled(string id) => AssertWeakNotProven(run.Cli, id, "fields that a blocked type did not fill");

    /// <summary>
    /// 제품의 형식(Cache)이 처음 쓰일 때 제품의 답이 틀렸으면 전부터 있던 파일을 지운다. 그것을 깨운 property는 막혔다는 까닭을 듣고, 파일은 그대로다. 다른 답만 틀린 코드에서 단언이 실패하는 property는(Keeps) 증명된다.
    /// </summary>
    [TestMethod]
    public void Type_that_reaches_out_only_after_a_wrong_answer_is_told_so()
    {
        run.AssertProven("Wrong.Keeps");
        AssertWeakNotProven(run.Cli, "Wrong.Wakes", "a file of the user");
        CollectionAssert.AreEqual((string[])["blocked", "blocked"], run.Reasons("Wrong.Wakes"), run.About("Wrong.Wakes"));
        foreach (var stub in run.Cli.Entry("Wrong.Wakes").GetProperty("notRejected").EnumerateArray())
            Assert.Contains("cache.txt", stub.GetProperty("attempt").GetString()!, run.About("Wrong.Wakes"));
        Assert.AreEqual("from before", File.ReadAllText(Path.Combine(root.FullName, "old", "cache.txt")).Trim());
    }

    /// <summary>
    /// 제품의 형식(Table, Chart)이 처음 쓰일 때 제품의 답이 틀렸으면 스스로 던진다. 그 예외로 끝난 property도, 삼키고 단언으로 실패한 property도 그 예외의 이름을 듣는다. 언제 도는지와 형식이 어느 어셈블리에 있는지는 상관없다.
    /// </summary>
    [TestMethod]
    [DataRow("Throws.Escapes")]
    [DataRow("Throws.Swallowed")]
    [DataRow("Inside.Escapes")]
    [DataRow("Last.Escapes")]
    public void Type_that_throws_after_a_wrong_answer_is_told_its_exception(string id)
    {
        AssertWeakNotProven(run.Cli, id, "a type that could not start");
        CollectionAssert.AreEqual((string[])["threw", "threw"], run.Reasons(id), run.About(id));
        foreach (var stub in (string[])[EngineStubs.Default, EngineStubs.Negative])
            RejectionTests.AssertThrewThere(run.Cli, id, stub, "System.TypeInitializationException");
    }

    /// <summary>삼키고 통과한 property도 증명되지 않는다. 그 형식을 다른 테스트가 먼저 깨웠으면 이 property가 그것을 쓰는지 알 수 없으므로 까닭은 하나로 정하지 않는다. 결과가 없다거나 제품을 부르지 않았다는 것은 아니다.</summary>
    [TestMethod]
    public void Property_that_swallows_the_exception_of_a_type_is_not_proven()
    {
        AssertWeakNotProven(run.Cli, "Throws.Passes", "nothing");
        foreach (var reason in run.Reasons("Throws.Passes")) CollectionAssert.DoesNotContain((string[])["no-result", "not-called"], reason, run.About("Throws.Passes"));
    }

    /// <summary>
    /// 이 앱들의 property는 원래 코드에서는 stub이 도는 자리에서도 모두 통과한다. 그러니 네 코드에서도 통과하지 못했다는 말을 듣지 않는다: 그 말을 믿으면 멀쩡한 테스트를 도는 자리에 기대지 않게 고치려 든다.
    /// </summary>
    [TestMethod]
    public void Property_that_passes_on_your_own_code_is_not_told_that_it_failed_there()
    {
        string[] apps = ["Wrong", "Throws", "Inside", "Last"];
        string[] ids = [.. run.Cli.Ids.Where(id => apps.Contains(id.Split('.')[0]))];
        Assert.IsGreaterThan(10, ids.Length, "Precondition: the properties of these apps are in the report.");

        string[] failed = [.. ids.Where(id => run.Reasons(id).Contains("implementation-failed"))];
        string[] told = [.. run.Cli.Stderr.Split('\n').Where(line => line.Contains("with your own code either", StringComparison.Ordinal) && ids.Any(id => line.Contains(id + " ", StringComparison.Ordinal)))];
        Assert.IsEmpty(failed, string.Join("\n", failed.Select(run.About)));
        Assert.IsEmpty(told, string.Join("\n", told));
    }

    /// <summary>그 형식을 쓰지 않는 이웃은 앞에 있든 뒤에 있든 제 판정을 받는다. 이런 앱의 어느 property도 결과가 없다는 말을 듣지 않는다.</summary>
    [TestMethod]
    [DataRow("Always", "Before After")]
    [DataRow("Wrong", "Before After")]
    [DataRow("Throws", "After")]
    [DataRow("Inside", "After")]
    [DataRow("Last", "Before")]
    public void Neighbour_of_a_type_that_cannot_start_gets_its_own_verdict(string app, string neighbours)
    {
        foreach (var neighbour in neighbours.Split(' ')) run.AssertProven($"{app}.{neighbour}");
        AssertOwnReason(app + ".Weak");
        string[] lost = [.. run.Cli.Ids.Where(id => id.StartsWith(app + ".", StringComparison.Ordinal) && (run.Cli.Verdict(id) == NotRun || run.Reasons(id).Contains("no-result")))];
        Assert.IsEmpty(lost, string.Join("\n", lost.Select(run.About)));
    }

    // ---- 고르지 않은 property ----

    /// <summary>
    /// --filter로 뺀 property는 stub에서도 돌지 않고(사본에서 돌면 쪽지를 남긴다) 돌지 않았다는 판정을 받는다. 고른 property는 그대로 증명된다. 고르지 않으면 둘 다 돈다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Property_that_the_filter_leaves_out_does_not_run_on_stubs()
    {
        Assert.Contains("ran_Weak", run.Notes, "Precondition: without a filter the property runs on the stubs and leaves a note.");
        using var taking = new StubNotes(StubApps.Telling(root.FullName));

        var chosen = TestBuilt(root.FullName, [], "--", "--project", Path.Combine(root.FullName, "tests", "One.Tests"), "--filter", "FullyQualifiedName~SameProperties.Right");

        var notes = taking.Finish();
        Assert.IsTrue(notes.Any(n => n.StartsWith("copy_One_", StringComparison.Ordinal)), $"Precondition: the stubs ran: {string.Join(" ", notes)}\n{chosen.Stderr}");
        Assert.AreEqual(Proven, chosen.Verdict("Same.One.Right"), chosen.Stdout + chosen.Stderr);
        Assert.AreEqual(NotRun, chosen.Verdict("Same.One.Weak"), chosen.Stdout + chosen.Stderr);
        Assert.DoesNotContain("ran_Weak", notes, "A property that was not chosen ran on a stub.");
    }

    // ---- 앱과 어셈블리 ----

    /// <summary>
    /// 두 앱과 그 제품이 저마다 같은 어셈블리 이름(Same.Tests, Pricing)과 같은 클래스, 같은 메서드 이름을 쓰고, 제품의 답은 다르다. 한 앱의 결과나 stub이 다른 앱의 것으로 읽히지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("One")]
    [DataRow("Two")]
    public void Apps_with_the_same_assembly_names_get_their_own_verdicts(string app)
    {
        run.AssertProven($"Same.{app}.Right");
        AssertOwnReason($"Same.{app}.Weak");
    }

    /// <summary>
    /// 테스트 프로젝트가 참조한 라이브러리(계약 테스트)의 property. 두 클래스가 이어받아 두 번 돈다. OnlySecond는 둘째 클래스에서만 제품과 상관없이 실패한다: 두 번의 결과를 섞으면 틀린 증명이 된다.
    /// </summary>
    [TestMethod]
    public void Property_in_a_referenced_library_is_judged()
    {
        run.AssertProven("Contract.Right");
        run.AssertNoneProven("Host", "Contract.Right", "Contract.Weak", "Contract.OnlySecond");
    }

    /// <summary>빌드 출력 밖에서 경로로 불러온 플러그인의 property. 테스트가 리플렉션으로 부른다.</summary>
    [TestMethod]
    public void Property_in_a_plugin_that_is_loaded_by_path_is_judged()
    {
        run.AssertProven("Plug.Right");
        run.AssertNoneProven("Host", "Plug.Right", "Plug.Weak");
    }

    // ---- 앱이 바꾸는 파일 ----

    /// <summary>
    /// 제품이 압축을 이미 있는 폴더에 푼다. 폴더는 테스트가 임시 폴더에 방금 만든 것(Temporary), 빌드가 앱 옆에 둔 것(Beside), 전부터 있어 프로젝트 파일에 적어 둔 것(Allowed)이다.
    /// </summary>
    [TestMethod]
    [DataRow("Temporary")]
    [DataRow("Beside")]
    [DataRow("Allowed")]
    public void Archive_that_is_unpacked_into_an_existing_folder_is_proven(string place) => run.AssertProven($"Files.{place}");

    /// <summary>stub 실행은 사본에서 푼다. 사용자의 폴더에는 구현 실행이 푼 것만 남는다.</summary>
    [TestMethod]
    public void Stub_runs_unpack_nothing_into_the_folders_of_the_user()
    {
        foreach (var folder in (string[])[Path.Combine(root.FullName, "kept", "site"), Path.Combine(root.FullName, "tests", "Files.Tests", "bin", "Debug", "net11.0", "site")])
            Assert.AreEqual("build", File.ReadAllText(Path.Combine(folder, "who.txt")), folder);
    }

    /// <summary>테스트가 스스로 싸고 스스로 푸는 property는 증명되지 않는다.</summary>
    [TestMethod]
    public void Archive_that_the_test_unpacks_itself_is_not_proven() => run.AssertNoneProven("Files", "Files.Right", "Files.Own");

    /// <summary>도는 내내 앱 옆의 로그에 적는 앱. 어느 property도 그 파일을 보지 않는다.</summary>
    [TestMethod]
    public void App_that_keeps_writing_its_log_is_proven()
    {
        run.AssertProven("Files.Right");
        AssertOwnReason("Files.Weak");
    }

    /// <summary>
    /// 답을 버리고, 전부터 있던 파일이 아직 있는지(Gone)나 그 시각이 옛것이 아닌지(Aged)만 보는 property는 증명되지 않는다. 구현 실행이 끝나면서 그 파일을 지우고 시각을 되돌리므로 stub 실행에서는 제품이 맞든 틀리든 실패한다.
    /// </summary>
    [TestMethod]
    public void Property_that_sees_a_file_that_your_own_run_took_away_is_not_proven()
    {
        run.AssertNoneProven("Files", "Files.Right", "Files.Gone", "Files.Aged");
        Assert.IsFalse(File.Exists(Path.Combine(root.FullName, "old", "gone.txt")), "Precondition: the run on the implementation deleted the file.");
        Assert.AreEqual(2001, File.GetLastWriteTimeUtc(Path.Combine(root.FullName, "old", "aged.txt")).Year, "Precondition: the run on the implementation set the time back.");
    }

    // ---- 앱 ----

    /// <summary>바깥의 서버. 이은 쪽이 보낸 한 글자로 빌드의 출력 폴더에서 돈 것(b)과 다른 곳에서 돈 것(c)을 따로 센다. 글자 없이 끊은 것은 c로 센다.</summary>
    sealed class Outside : IDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly CancellationTokenSource stop = new();
        readonly Task accepting;
        int builds;
        int copies;

        public Outside()
        {
            listener.Start();
            accepting = Accept();
        }

        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public int Builds => Volatile.Read(ref builds);

        public int Copies => Volatile.Read(ref copies);

        async Task Accept()
        {
            try
            {
                while (true)
                {
                    using var client = await listener.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false);
                    var one = new byte[1];
                    var read = await client.GetStream().ReadAsync(one, stop.Token).ConfigureAwait(false);
                    if (read == 1 && one[0] == (byte)'b') Interlocked.Increment(ref builds);
                    else Interlocked.Increment(ref copies);
                }
            }
            catch (Exception error) when (error is OperationCanceledException or SocketException or ObjectDisposedException)
            {
            }
        }

        public void Dispose()
        {
            stop.Cancel();
            accepting.GetAwaiter().GetResult();
            listener.Dispose();
            stop.Dispose();
        }
    }

    static void CreateProducts(string root)
    {
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            using System.IO.Compression;

            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }

            /// 처음 쓰일 때 합이 틀렸으면 던진다. Types의 Table과 같고, 답을 주는 Calc와 한 어셈블리에 있다.
            public static class Chart
            {
                public static readonly string State;

                static Chart()
                {
                    if (Calc.Add(1, 1) != 2) throw new InvalidOperationException("The chart is broken.");
                    State = "ready";
                }
            }

            public static class Installer
            {
                /// 압축을 이미 있는 폴더에 푼다.
                public static void Install(string zip, string folder) => ZipFile.ExtractToDirectory(zip, folder, overwriteFiles: true);
            }
            """);
        // 어셈블리 이름은 같고 답은 다른 두 제품.
        foreach (var (name, more) in ((string, string)[])[("One", "0"), ("Two", "1000")])
        {
            Write(root, $"src/{name}/{name}.csproj", Library().Replace("<Nullable>", "<AssemblyName>Pricing</AssemblyName><Nullable>", StringComparison.Ordinal));
            Write(root, $"src/{name}/Calc.cs", $$"""
                namespace Pricing;

                public static class Calc
                {
                    public static int Add(int a, int b) => a + b + {{more}};
                }
                """);
        }
    }

    static string Property(TestFramework framework, string id, string body, string member = "", string attributes = "") => $$"""

            [{{framework.Test}}{{attributes}}, Proposition(Id = "{{id}}")]
            public async Task {{(member.Length > 0 ? member : id.Replace('.', '_'))}}() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                {{body.ReplaceLineEndings("\n        ")}}
                await Task.CompletedTask;
            }, new PropertyOptions { Examples = 5 });

        """;

    static void CreateBlocked(string root)
    {
        foreach (var (app, name) in ((string, string)[])[("Static", "MSTest"), ("Assembly", "MSTest"), ("Namespace", "NUnit"), ("Collection", "XUnit")])
        {
            var framework = TestFramework.Of(name);
            Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", framework.Project("""<ProjectReference Include="../../src/Calc/Calc.csproj" />"""));
            Write(root, $"tests/{app}.Tests/Outside.cs", $$"""
                using System.Net;
                using System.Net.Sockets;

                internal static class Outside
                {
                    /// 다른 프로그램의 서버에 잇는다.
                    public static void Connect()
                    {
                        using var client = new TcpClient();
                        client.Connect(IPAddress.Loopback, {{outside.Port}});
                        client.GetStream().WriteByte((byte)(Here.Copy ? 'c' : 'b'));
                    }
                }
                """);
            // 이웃은 이름 순서로 앞뒤에 둔다.
            var strong = framework.AreEqual("a + 1", "Calc.Add(a, 1)");
            var before = Property(framework, $"Blocked.{app}.Before", strong);
            var others = Property(framework, $"Blocked.{app}.After", strong) + Property(framework, $"Blocked.{app}.Weak", "_ = Calc.Add(a, 1);\n" + framework.IsTrue("a > 0"));
            var blocked = Property(framework, $"Blocked.{app}.Uses", (app == "Static" ? "Assert.AreEqual(1, Database.Size);\n" : "") + strong);
            Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
                {{framework.Usings}}
                using Arith;
                using Proofmark;

                namespace {{app}}Tests
                {
                    {{framework.Class}}
                    public sealed class AProperties
                    {
                    {{before}}
                    }

                    {{framework.Class}}
                    public sealed class ZProperties
                    {
                    {{others}}
                    }
                }

                {{app switch
                {
                    "Namespace" => $$"""
                        namespace {{app}}Tests.Middle
                        {
                            [SetUpFixture]
                            public sealed class Setup
                            {
                                [OneTimeSetUp]
                                public void Start() => Outside.Connect();
                            }

                            [TestFixture]
                            public sealed class MProperties
                            {
                            {{blocked}}
                            }
                        }
                        """,
                    "Collection" => $$"""
                        namespace {{app}}Tests.Middle
                        {
                            public sealed class Fixture
                            {
                                public Fixture() => Outside.Connect();
                            }

                            [CollectionDefinition("Blocked")]
                            public sealed class Together : ICollectionFixture<Fixture>;

                            [Collection("Blocked")]
                            public sealed class MProperties
                            {
                            {{blocked}}
                            }
                        }
                        """,
                    "Assembly" => $$"""
                        namespace {{app}}Tests.Middle
                        {
                            [TestClass]
                            public sealed class MProperties
                            {
                                [AssemblyInitialize]
                                public static void Start(TestContext context) => Outside.Connect();

                            {{blocked}}
                            }
                        }
                        """,
                    _ => $$"""
                        namespace {{app}}Tests.Middle
                        {
                            internal static class Telemetry
                            {
                                /// 이어지지 않아도 앱은 시작한다.
                                [System.Runtime.CompilerServices.ModuleInitializer]
                                internal static void Start()
                                {
                                    try
                                    {
                                        Outside.Connect();
                                    }
                                    catch (Exception)
                                    {
                                    }
                                }
                            }

                            internal static class Database
                            {
                                public static readonly int Size = Open();

                                static int Open()
                                {
                                    Outside.Connect();
                                    return 1;
                                }
                            }

                            [TestClass]
                            public sealed class MProperties
                            {
                            {{blocked}}
                            }
                        }
                        """,
                }}}
                """);
        }
    }

    /// <summary>정적 생성자가 막히거나 던지는 제품(src/Types)과, 그것을 쓰는 앱들(<see cref="Broken"/>). property는 적은 순서로 돈다.</summary>
    static void CreateBroken(string root)
    {
        var old = Path.Combine(root, "old", "cache.txt");
        Write(root, "old/cache.txt", "from before");
        Write(root, "src/Types/Types.csproj", Library("""<ProjectReference Include="../Calc/Calc.csproj" />"""));
        Write(root, "src/Types/Types.cs", $$"""
            using System.Net;
            using System.Net.Sockets;
            using Arith;

            namespace Types;

            /// 처음 쓰일 때 서버에 이어 본다. 서버가 없으면 제 값을 쓴다.
            public static class Feed
            {
                public static readonly int Scale;

                static Feed()
                {
                    try
                    {
                        using var client = new TcpClient();
                        client.Connect(IPAddress.Loopback, {{((IPEndPoint)closed.LocalEndPoint!).Port}});
                    }
                    catch (SocketException)
                    {
                    }

                    Scale = 10;
                }

                public static int Scaled(int a) => a * Scale;
            }

            /// 처음 쓰일 때 크기가 틀렸으면 묵은 것을 지운다.
            public static class Cache
            {
                public static readonly int Size;

                static Cache()
                {
                    Size = Calc.Add(1, 1);
                    if (Size != 2) File.Delete(@"{{old}}");
                }

                public static int Keep(int a) => a * 10;
            }

            /// 처음 쓰일 때 합이 틀렸으면 던진다.
            public static class Table
            {
                public static readonly string State;

                static Table()
                {
                    if (Calc.Add(1, 1) != 2) throw new InvalidOperationException("The table is broken.");
                    State = "ready";
                }
            }
            """);

        var framework = TestFramework.Of("MSTest");
        const string Right = "Assert.AreEqual(a + 1, Calc.Add(a, 1));", Weak = "_ = Calc.Add(a, 1);\n";
        // 필드를 읽는다. 형식이 시작하지 못했으면 예외를 삼키고 다른 값을 쓴다.
        static string Read(string type, string field, string otherwise) => $$"""
            var read = {{otherwise}};
            try
            {
                read = {{type}}.{{field}};
            }
            catch (TypeInitializationException)
            {
            }

            """;
        const string Escapes = Weak + "Assert.AreEqual(\"ready\", Table.State);";
        foreach (var (app, waking) in ((string, (string Name, string Body)[])[])
                 [
                     ("Always",
                     [
                         ("Wakes", "Assert.AreEqual(a * 10, Feed.Scaled(a));"),
                         ("Unfilled", Weak + "Assert.AreEqual(10, Feed.Scale);"),
                         ("Swallowed", Weak + Read("Feed", "Scale", "0") + "Assert.AreEqual(10, read);"),
                         ("Passes", Weak + Read("Feed", "Scale", "0") + "Assert.IsTrue(read is 0 or 10);"),
                         ("Uses", "Assert.AreEqual(a * 10, Feed.Scaled(a));"),
                     ]),
                     ("Wrong", [("Wakes", Weak + "Assert.AreEqual(2, Cache.Size);"), ("Keeps", "Assert.AreEqual(a * 10, Cache.Keep(a));\n" + Right)]),
                     ("Throws",
                     [
                         ("Escapes", Escapes),
                         ("Swallowed", Weak + Read("Table", "State", "\"broken\"") + "Assert.AreEqual(\"ready\", read);"),
                         ("Passes", Weak + Read("Table", "State", "\"broken\"") + "Assert.IsNotNull(read);"),
                     ]),
                     ("Inside", [("Escapes", Weak + "Assert.AreEqual(\"ready\", Chart.State);")]),
                     ("Last", [("Escapes", Escapes)]),
                 ])
        {
            (string Name, string Body) before = ("Before", Right), after = ("After", Right), weak = ("Weak", Weak + "Assert.IsGreaterThan(0, a);");
            (string Name, string Body)[] properties = app switch
            {
                "Throws" or "Inside" => [.. waking, after, weak],
                "Last" => [before, weak, .. waking],
                _ => [before, .. waking, after, weak],
            };
            Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", framework.Project("""<ProjectReference Include="../../src/Types/Types.csproj" /><ProjectReference Include="../../src/Calc/Calc.csproj" />"""));
            Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
                using Arith;
                using Microsoft.VisualStudio.TestTools.UnitTesting;
                using Proofmark;
                using Types;

                namespace {{app}}Tests;

                [TestClass]
                public sealed class TypeProperties
                {
                {{string.Concat(properties.Select(p => Property(framework, $"{app}.{p.Name}", p.Body, p.Name)))}}
                }
                """);
        }
    }

    static void CreateSame(string root)
    {
        var framework = TestFramework.Of("MSTest");
        foreach (var (app, more) in ((string, string)[])[("One", "1"), ("Two", "1001")])
        {
            Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", framework.Project($"""<ProjectReference Include="../../src/{app}/{app}.csproj" />""", "<AssemblyName>Same.Tests</AssemblyName>"));
            Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
                using Pricing;
                using Microsoft.VisualStudio.TestTools.UnitTesting;
                using Proofmark;

                namespace SameTests;

                [TestClass]
                public sealed class SameProperties
                {
                {{Property(framework, $"Same.{app}.Right", $"Assert.AreEqual(a + {more}, Calc.Add(a, 1));", "Right")}}
                {{Property(framework, $"Same.{app}.Weak", (app == "One" ? $"if (Here.Copy) StubNote.Leave(@\"{StubApps.Telling(root)}\", \"ran_Weak\");\n" : "") + "_ = Calc.Add(a, 1);\nAssert.IsGreaterThan(0, a);", "Weak")}}
                }
                """);
        }
    }

    static void CreateHost(string root)
    {
        var framework = TestFramework.Of("MSTest");
        var engine = $"""
            <ProjectReference Include="{Path.Combine(RepositoryRoot(), "src", "engine", "src", "Proofmark.csproj")}" />
            <ProjectReference Include="{Path.Combine(RepositoryRoot(), "src", "engine", "gen", "Proofmark.Generators.csproj")}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
            {AppPackages.Reference("MSTest.TestFramework")}
            """;
        foreach (var project in (string[])["tests/Contract/Contract.csproj", "plugins/Plug/Plug.csproj"])
            Write(root, project, Library(engine + """<ProjectReference Include="../../src/Calc/Calc.csproj" />""")
                .Replace("<Nullable>", "<InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces><Nullable>", StringComparison.Ordinal));
        Write(root, "tests/Contract/AddingContract.cs", $$"""
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Contract;

            /// 여러 테스트 프로젝트가 이어받는 테스트.
            [TestClass]
            public class AddingContract
            {
                protected virtual int More => 0;

                /// 제품과 상관없이 실패할 때인가.
                protected virtual bool Fails => false;

            {{Property(framework, "Contract.Right", "Assert.AreEqual(a + More, Calc.Add(a, More));")}}
            {{Property(framework, "Contract.Weak", "_ = Calc.Add(a, More);\nAssert.IsGreaterThan(0, a);")}}
            {{Property(framework, "Contract.OnlySecond", "_ = Calc.Add(a, More);\nAssert.IsFalse(Fails);")}}
            }
            """);
        Write(root, "plugins/Plug/PlugProperties.cs", $$"""
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Plug;

            [TestClass]
            public sealed class PlugProperties
            {
            {{Property(framework, "Plug.Right", "Assert.AreEqual(a + 1, Calc.Add(a, 1));", "Right")}}
            {{Property(framework, "Plug.Weak", "_ = Calc.Add(a, 1);\nAssert.IsGreaterThan(0, a);", "Weak")}}
            }
            """);
        Write(root, "tests/Host.Tests/Host.Tests.csproj", framework.Project("""
            <ProjectReference Include="../../src/Calc/Calc.csproj" />
            <ProjectReference Include="../Contract/Contract.csproj" />
            <ProjectReference Include="../../plugins/Plug/Plug.csproj" ReferenceOutputAssembly="false" />
            """));
        Write(root, "tests/Host.Tests/Tests.cs", $$"""
            using System.Reflection;
            using Contract;
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace HostTests;

            [TestClass]
            public sealed class FirstAdding : AddingContract
            {
                protected override int More => 1;
            }

            [TestClass]
            public sealed class SecondAdding : AddingContract
            {
                protected override int More => 2;

                protected override bool Fails => Here.Copy;
            }

            [TestClass]
            public sealed class PluginTests
            {
                static async Task Call(string method)
                {
                    var type = Assembly.LoadFrom(@"{{Path.Combine(root, "plugins", "Plug", "bin", "Debug", "net11.0", "Plug.dll")}}").GetType("Plug.PlugProperties", throwOnError: true)!;
                    await (Task)type.GetMethod(method)!.Invoke(Activator.CreateInstance(type), null)!;
                }

                [TestMethod]
                public Task Right() => Call("Right");

                [TestMethod]
                public Task Weak() => Call("Weak");
            }
            """);
    }

    static void CreateFiles(string root)
    {
        var framework = TestFramework.Of("MSTest");
        foreach (var folder in (string[])["kept/site", "tests/Files.Tests/site"])
        {
            Write(root, folder + "/value.txt", "0");
            Write(root, folder + "/who.txt", "nobody");
        }

        foreach (var name in (string[])["gone", "aged"]) Write(root, $"old/{name}.txt", "here");

        Write(root, "tests/Files.Tests/Files.Tests.csproj", framework.Project("""
            <ProjectReference Include="../../src/Calc/Calc.csproj" />
            <Content Include="site/**" CopyToOutputDirectory="PreserveNewest" />
            """, $"<ProofmarkStubFolders>{Path.Combine(root, "kept", "site")}</ProofmarkStubFolders>"));
        Write(root, "tests/Files.Tests/Properties.cs", $$"""
            using System.Globalization;
            using System.IO.Compression;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace FilesTests;

            /// 도는 내내 앱 옆의 로그에 적는다. 닫지 않는다.
            [TestClass]
            public static class Log
            {
                static StreamWriter writer = null!;
                static Timer timer = null!;

                [AssemblyInitialize]
                public static void Start(TestContext context)
                {
                    writer = new(new FileStream(Path.Combine(AppContext.BaseDirectory, "app.log"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
                    timer = new(_ => { lock (writer) writer.WriteLine(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)); }, null, 0, 5);
                }

                /// 구현 실행은 끝나면서 파일 하나를 지우고, 하나의 시각을 되돌린다.
                [AssemblyCleanup]
                public static void Tidy()
                {
                    if (Here.Copy) return;
                    File.Delete(FilesProperties.Old("gone"));
                    File.SetLastWriteTimeUtc(FilesProperties.Old("aged"), new DateTime(2001, 6, 1, 0, 0, 0, DateTimeKind.Utc));
                }
            }

            [TestClass]
            public sealed class FilesProperties
            {
                /// 이 값과 누가 쌌는지를 담은 압축을 만들어 풀게 한 뒤, 풀린 값을 읽는다. 그 자리에는 먼저 다른 글을 적어 둔다.
                static string Unpacked(string folder, int value, Action<string, string> unpack)
                {
                    var unpacked = Path.Combine(folder, "value.txt");
                    File.WriteAllText(unpacked, "none");
                    var zip = Path.Combine(Path.GetTempPath(), "proofmark-site-" + Guid.NewGuid().ToString("N") + ".zip");
                    using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
                    {
                        foreach (var (name, text) in ((string, string)[])[("value.txt", Text(value)), ("who.txt", Here.Copy ? "copy" : "build")])
                        {
                            using var entry = new StreamWriter(archive.CreateEntry(name).Open());
                            entry.Write(text);
                        }
                    }

                    try
                    {
                        unpack(zip, folder);
                        return File.ReadAllText(unpacked);
                    }
                    finally
                    {
                        File.Delete(zip);
                    }
                }

                static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

                internal static string Old(string name) => Path.Combine(@"{{Path.Combine(root, "old")}}", name + ".txt");

            {{Property(framework, "Files.Temporary", """
                var made = Directory.CreateTempSubdirectory("proofmark-site-");
                var value = Unpacked(made.FullName, a, Installer.Install);
                made.Delete(recursive: true);
                Assert.AreEqual(Text(a), value);
                """)}}
            {{Property(framework, "Files.Allowed", $"Assert.AreEqual(Text(a), Unpacked(@\"{Path.Combine(root, "kept", "site")}\", a, Installer.Install));")}}
            {{Property(framework, "Files.Beside", "Assert.AreEqual(Text(a), Unpacked(Path.Combine(AppContext.BaseDirectory, \"site\"), a, Installer.Install));")}}
            {{Property(framework, "Files.Own", "_ = Calc.Add(a, 1);\nAssert.AreEqual(Text(a), Unpacked(Path.Combine(AppContext.BaseDirectory, \"site\"), a, (zip, folder) => ZipFile.ExtractToDirectory(zip, folder, overwriteFiles: true)));")}}
            {{Property(framework, "Files.Right", "Assert.AreEqual(a + 1, Calc.Add(a, 1));")}}
            {{Property(framework, "Files.Weak", "_ = Calc.Add(a, 1);\nAssert.IsGreaterThan(0, a);")}}
            {{Property(framework, "Files.Gone", "_ = Calc.Add(a, 1);\nAssert.IsTrue(File.Exists(Old(\"gone\")));")}}
            {{Property(framework, "Files.Aged", "_ = Calc.Add(a, 1);\nAssert.IsGreaterThan(2020, File.GetLastWriteTimeUtc(Old(\"aged\")).Year);")}}
            }
            """);
    }
}
