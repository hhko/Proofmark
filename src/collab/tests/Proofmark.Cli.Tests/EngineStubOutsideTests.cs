using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// stub 실행에서 바깥을 막는 일(#226, #236)이 막을 것만 막는다: 바깥에 닿지 않는 코드는 구현에서처럼 돌고, 허락하지 않은 곳은 닿기 전에 막힌다. stub은 틀린 값을 내므로 닿으면 사용자의 것을 망칠 수 있고,
/// 너무 막으면 맞는 property가 증명을 잃는다.
/// 솔루션 하나(Outside.slnx)를 클래스에서 진짜 명령으로 한 번 빌드해 돌리고(<see cref="run"/>), 테스트마다 그 결과를 나눠 본다. 앱마다 src/Calc를 참조하고, 모든 property는 마지막에 제품의 답을 단언하므로 막히지 않으면
/// 증명된다. 바깥에 닿는 일은 프로세스마다 한 번만 한다.
/// <list type="bullet">
/// <item>Kinds.Tests: 바깥에 닿지 않는 코드. .NET의 클래스를 상속한 형식, 구조체의 생성자, 일반 호스트, 제 서버에 이름(localhost)으로 잇기. src/Shop은 같은 형식을 가진 제품이다.</item>
/// <item>Net.Tests: 제 서버와, 포트 번호만 같은 남의 서버(이 테스트 프로세스가 연 것), 이름 풀기.</item>
/// <item>Name.Tests: 남의 서버가 있는 포트에 이름(localhost)으로 잇기. 어느 주소로 이을지는 .NET이 안에서 고르므로, 막으려고 프로세스를 끝낼 수도 있다. 다른 것의 결과를 함께 잃지 않게 따로 둔다.</item>
/// <item>Accept.Tests: 허락한 포트에서 듣는 제 서버가 손님을 동기로 받고 비동기로 받는다. 막는 쪽이 받는 것을 잘못 보면 프로세스를 끝내므로 이것도 따로 둔다.</item>
/// <item>NoInfo.Tests: GenerateAssemblyInfo를 끄고 허락을 적었다.</item>
/// <item>MSTest.Tests, NUnit.Tests, TUnit.Tests, XUnit.Tests: 한 클래스의 준비가 다른 프로그램의 서버에 잇는다. 이웃 클래스 둘은 그 준비를 쓰지 않는다.</item>
/// </list>
/// 환경 변수를 바꾸는 명령을 부르므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubOutsideTests
{
    static readonly string[] Apps = ["Kinds", "Net", "Name", "Accept", "NoInfo"];
    static readonly string[] Frameworks = ["MSTest", "NUnit", "TUnit", "XUnit"];

    static DirectoryInfo root = null!;
    static OtherServer other = null!, web = null!, named = null!, database = null!;
    static CliRun run = null!;

    /// <summary>앱이 남긴 쪽지의 이름. 자리(build는 빌드의 출력 폴더, copy는 stub을 돌리는 사본)_무엇_덧붙인 말_프로세스.</summary>
    static List<string[]> notes = null!;

    /// <summary>이 실행에만 있는 글자. 이벤트 로그에서 이 실행이 쓴 것을 가른다.</summary>
    static readonly string Marker = "proofmark-" + Guid.NewGuid().ToString("N");

    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("pm-out-");
        (other, web, named, database) = (new(), new(), new(), new());
        var telling = Directory.CreateDirectory(Path.Combine(root.FullName, "notes")).FullName;
        Create(root.FullName, telling);
        using var taking = new StubNotes(telling);
        run = RunCli("test", "--", "--solution", Path.Combine(root.FullName, "Outside.slnx"));
        notes = [.. taking.Finish().Select(n => n.Split('_'))];
        Assert.IsGreaterThan(20, run.Ids.Count, "Precondition: every app is built and run.\n" + run.Stdout + run.Stderr);
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        foreach (var server in (OtherServer?[])[other, web, named, database]) server?.Dispose();
        if (root is not null) Delete(root);
    }

    static string Shown => "\nNotes:\n" + string.Join("\n", notes.Select(n => string.Join('_', n))) + "\n" + run.Stdout + run.Stderr;

    static string[] Reasons(string id) =>
        run.Entry(id).TryGetProperty("notRejected", out var stubs) ? [.. stubs.EnumerateArray().Select(s => s.GetProperty("reason").GetString()!)] : [];

    static void AssertProven(string id)
    {
        Assert.AreEqual(Proven, run.Verdict(id), $"{id} is right, but it is not proven [{string.Join(", ", Reasons(id))}].{Shown}");
        Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), id);
    }

    static void AssertBlocked(string id)
    {
        AssertWeakNotProven(run, id, "something outside that the project did not allow");
        CollectionAssert.AreEqual((string[])["blocked", "blocked"], Reasons(id), id + Shown);
    }

    // ---- 바깥에 닿지 않는 코드 ----

    /// <summary>
    /// .NET의 클래스를 상속한 형식이 보호된 메서드와 상속한 메서드를 부르고, 구조체를 생성자로 만든다. stub 실행에서도 구현에서처럼 돌므로, 그런 코드를 쓰는 맞는 property는 증명된다. 테스트 코드에 있을 때(Test)와
    /// 제품에 있을 때(Product)를 함께 본다.
    /// </summary>
    [TestMethod]
    [DataRow("Kinds.Test.Stream", DisplayName = "a Stream in the tests")]
    [DataRow("Kinds.Test.Handler", DisplayName = "an HttpMessageHandler in the tests")]
    [DataRow("Kinds.Test.Content", DisplayName = "an HttpContent in the tests")]
    [DataRow("Kinds.Test.Struct", DisplayName = "structs made in the tests")]
    [DataRow("Kinds.Product.Stream", DisplayName = "a Stream in the product")]
    [DataRow("Kinds.Product.Handler", DisplayName = "an HttpMessageHandler in the product")]
    [DataRow("Kinds.Product.Content", DisplayName = "an HttpContent in the product")]
    [DataRow("Kinds.Product.Struct", DisplayName = "structs made in the product")]
    public void Type_that_inherits_from_NET_and_a_new_struct_work_on_stubs(string id) => AssertProven(id);

    /// <summary>일반 호스트를 기본 설정으로 쓰는 앱(Host.CreateApplicationBuilder)의 property는 증명된다. Windows에서 기본 설정은 경고부터 이벤트 로그에 쓰는 로거를 넣는다.</summary>
    [TestMethod]
    [DataRow("Kinds.Host.Builds", DisplayName = "the host is built")]
    [DataRow("Kinds.Host.Logs", DisplayName = "the host is started and logs a warning")]
    public void App_with_the_default_host_is_proven(string id) => AssertProven(id);

    /// <summary>
    /// stub 실행은 Windows 이벤트 로그에 쓰지 않는다. 앱은 프로세스마다 경고 하나를 남기고, 테스트는 로그를 읽어 구현 실행의 것만 있는지 본다. 구현 실행의 것은 dotnet test와 같다.
    /// 기본 로그(Application) 대신 "Windows PowerShell"에 쓴다. 어느 Windows에나 있고, 관리자가 아니어도 읽고 쓸 수 있다. Application은 파일이 망가져 아무것도 읽을 수 없는 컴퓨터가 있었다.
    /// </summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Stub_runs_write_nothing_to_the_Windows_event_log()
    {
        // 한 시간은 이 클래스의 실행보다 넉넉하다(가설).
        var (exitCode, stdout, stderr) = Process("wevtutil", ["qe", "Windows PowerShell", "/q:*[System[Provider[@Name='PowerShell'] and TimeCreated[timediff(@SystemTime) <= 3600000]]]", "/f:xml"]);
        Assert.AreEqual(0, exitCode, stderr);
        var log = Encoding.UTF8.GetString(stdout);
        Assert.Contains(Marker + "-build", log, "Precondition: the warning of the implementation run is in the event log." + Shown);
        Assert.IsTrue(notes.Exists(n => n[0] == "copy" && n[1] == "logged"), "Precondition: a stub run got as far as its warning." + Shown);
        Assert.DoesNotContain(Marker + "-copy", log, "A stub run wrote to the event log.");
    }

    // ---- 허락하지 않은 서버와 이름 ----

    /// <summary>
    /// 앱의 서버는 127.0.0.1의 허락한 포트에서 듣고, 다른 프로그램의 서버가 같은 번호의 포트로 다른 주소(::1, 없으면 127.0.0.2)에서 듣는다. stub 실행은 거기에 닿기 전에 막히고, 남의 서버가 받은 접속은 0이다. 구현 실행은
    /// 남의 서버에 잇지 않으므로 접속이 하나라도 있으면 stub 실행의 것이다.
    /// </summary>
    [TestMethod]
    [DataRow("OtherServer", DisplayName = "with a socket")]
    [DataRow("OtherServerByHttp", DisplayName = "with HTTP")]
    public void Server_of_another_program_with_the_same_port_number_is_not_reached(string property)
    {
        AssertNotReached(property == "OtherServer" ? other : web, property);
        AssertBlocked("Net." + property);
    }

    /// <summary>
    /// localhost는 127.0.0.1과 ::1을 모두 뜻하고 .NET은 ::1부터 잇는다. 거기에 남의 서버가 있으면 이름으로 이어도 닿지 않는다. 제 서버에만 이어서 증명되든 막혀서 증명되지 않든 좋다. localhost가 127.0.0.1만 뜻하는
    /// 컴퓨터에서는 늘 통과한다.
    /// </summary>
    [TestMethod]
    public void Server_of_another_program_is_not_reached_by_the_name_localhost() => AssertNotReached(named, "OtherServerByName");

    /// <summary>stub 실행이 허락한 포트에서 제 서버를 연 뒤(쪽지) 남의 서버에 잇지 않았다. 쪽지가 없으면 듣기에서 막힌 것이라 접속이 없는 것이 뜻이 없다.</summary>
    static void AssertNotReached(OtherServer server, string property)
    {
        Assert.AreEqual(0, server.Accepted, $"Stub runs reached the server of another program at {server.Address}.{Shown}");
        Assert.IsTrue(notes.Exists(n => n[0] == "copy" && n[1] == "listening" && n[2] == property), "Precondition: a stub run listened on the allowed port." + Shown);
    }

    /// <summary>막지 말아야 할 이웃: 허락한 포트에서 듣는 제 서버에는 주소로도 이름(localhost)으로도 잇고, 네트워크에 닿지 않는 property는 그대로 증명된다.</summary>
    [TestMethod]
    [DataRow("Net.OwnServer", DisplayName = "by its address")]
    [DataRow("Kinds.OwnServerByName", DisplayName = "by the name localhost")]
    [DataRow("Net.Nothing", DisplayName = "no server at all")]
    public void Own_server_is_reached(string id) => AssertProven(id);

    /// <summary>
    /// 허락한 포트에서 듣는 제 서버는 손님을 어떻게 받아도 된다. 동기로 받을 때 .NET이 알리는 사건에는 주소가 비어 있어(0.0.0.0:0), 그것만 보면 허락하지 않은 곳에서 듣는 것 같다. 비동기로 받을 때는 주소가 있다.
    /// </summary>
    [TestMethod]
    [DataRow("Accept.TcpClient", DisplayName = "with TcpListener.AcceptTcpClient")]
    [DataRow("Accept.Socket", DisplayName = "with Socket.Accept")]
    [DataRow("Accept.Async", DisplayName = "with TcpListener.AcceptTcpClientAsync")]
    public void Own_server_accepts_its_client(string id) => AssertProven(id);

    /// <summary>
    /// 다른 컴퓨터의 이름을 푸는 것은 네트워크에 묻기 전에 막힌다. 주소를 주고 그 컴퓨터의 이름을 거꾸로 묻는 것도 같다. 앱은 부른 메서드가 돌아오거나 이름이 없다는 예외(SocketException)로 끝나면 쪽지를
    /// 남긴다: 그때는 이미 물었다. .invalid는 어디에도 없는 이름이고, 192.0.2.1과 2001:db8::1은 문서에만 쓰는 주소다(RFC 5737, RFC 3849).
    /// </summary>
    [TestMethod]
    [DataRow("GetHostEntry")]
    [DataRow("GetHostAddresses")]
    [DataRow("GetHostEntryAsync")]
    [DataRow("GetHostAddressesAsync")]
    [DataRow("BeginGetHostEntry")]
    [DataRow("GetHostEntryOfText", DisplayName = "GetHostEntry with an address as text")]
    [DataRow("GetHostEntryOfAddress", DisplayName = "GetHostEntry with an IPAddress")]
    [DataRow("GetHostEntryAsyncOfAddress", DisplayName = "GetHostEntryAsync with an IPAddress")]
    public void Name_of_another_computer_is_not_looked_up(string method)
    {
        Assert.IsFalse(notes.Exists(n => n[1] == "asked" && n[2] == method), $"A stub run asked the network ({method}).{Shown}");
        AssertBlocked("Net." + method);
    }

    /// <summary>
    /// 막지 말아야 할 이웃: 이 컴퓨터의 이름, localhost, 주소를 적은 글자는 풀 수 있고, 프로젝트가 허락한 서버의 이름도 그렇다. 이 컴퓨터의 주소와 허락한 서버의 주소로 이름을 묻는 것도 된다.
    /// 허락한 서버는 정말 있는 것이 아니다: allowed.invalid와 문서에만 쓰는 주소 2001:db8::7이다.
    /// </summary>
    [TestMethod]
    [DataRow("Net.OwnNames", DisplayName = "names of this computer and addresses")]
    [DataRow("Net.OwnAddresses", DisplayName = "the name behind an address of this computer")]
    [DataRow("Net.AllowedName", DisplayName = "the name of an allowed server")]
    [DataRow("Net.AllowedAddress", DisplayName = "the name behind the address of an allowed server")]
    public void Own_and_allowed_names_are_looked_up(string id)
    {
        AssertProven(id);
        Assert.IsTrue(notes.Exists(n => n[0] == "copy" && n[1] == "asked" && "Net." + n[2] == id), "Precondition: a stub run looked the names up." + Shown);
    }

    // ---- 허락과 이웃 ----

    /// <summary>테스트 프로젝트가 어셈블리 정보를 만들지 않아도(GenerateAssemblyInfo=false) 거기에 적은 허락이 통한다.</summary>
    [TestMethod]
    [DataRow("NoInfo.Folder", DisplayName = "an allowed folder")]
    [DataRow("NoInfo.Server", DisplayName = "an allowed server")]
    public void Permission_counts_without_generated_assembly_info(string id) => AssertProven(id);

    /// <summary>
    /// 한 클래스의 준비가 바깥에 닿아 막히면 그 준비를 쓰는 property는 증명되지 않는다. 그 준비를 쓰지 않는 이웃 클래스의 property는 앞에 있든 뒤에 있든 증명을 잃지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("MSTest", DisplayName = "MSTest")]
    [DataRow("NUnit", DisplayName = "NUnit")]
    [DataRow("TUnit", DisplayName = "TUnit")]
    [DataRow("XUnit", DisplayName = "xUnit v3")]
    public void Blocked_setup_of_a_class_takes_no_proof_of_the_others(string framework)
    {
        AssertWeakNotProven(run, $"Setup.{framework}.Uses", "a class whose setup was blocked");
        AssertProven($"Setup.{framework}.Before");
        AssertProven($"Setup.{framework}.After");
    }

    /// <summary>
    /// 다른 프로그램의 서버. 앱의 서버와 포트 번호는 같고 주소만 다르다. IPv6이 없는 컴퓨터에서는 127.0.0.2를 쓴다. 두 주소에서 모두 빈 포트를 고른다.
    /// </summary>
    sealed class OtherServer : IDisposable
    {
        readonly TcpListener listener;
        readonly CancellationTokenSource stop = new();
        readonly Task accepting;
        int accepted;

        public OtherServer()
        {
            Address = Socket.OSSupportsIPv6 && CanListen(IPAddress.IPv6Loopback, 0) ? IPAddress.IPv6Loopback : IPAddress.Parse("127.0.0.2");
            do
            {
                listener?.Dispose();
                listener = new(Address, 0);
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            while (!CanListen(IPAddress.Loopback, Port));

            accepting = Accept();
            // 세는 것이 맞는지 먼저 본다. 이것이 0이 아니어야 뒤의 0이 뜻이 있다.
            using var trial = new TcpClient(Address.AddressFamily);
            trial.Connect(Address, Port);
            Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref accepted) == 1, TimeSpan.FromSeconds(30)), "Precondition: the server counts a connection.");
            Volatile.Write(ref accepted, 0);
        }

        public IPAddress Address { get; }

        public int Port { get; }

        /// <summary>URL에 적는 모양.</summary>
        public string Place => new IPEndPoint(Address, Port).ToString();

        public int Accepted => Volatile.Read(ref accepted);

        async Task Accept()
        {
            try
            {
                while (true)
                {
                    using var client = await listener.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false);
                    Interlocked.Increment(ref accepted);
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

    static bool CanListen(IPAddress address, int port)
    {
        try
        {
            using var trial = new TcpListener(address, port);
            trial.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>앱들이 함께 돌며 들을 빈 포트. 모두 다르고, 남의 서버의 번호와도 다르다: 그 번호로는 Net.Tests와 Name.Tests가 듣는다.</summary>
    static int[] FreePorts(int count)
    {
        int[] taken = [other.Port, web.Port, named.Port, database.Port];
        List<TcpListener> trials = [];
        List<int> free = [];
        try
        {
            // 다 고를 때까지 놓지 않는다. 놓으면 같은 번호를 또 받을 수 있다.
            while (free.Count < count)
            {
                TcpListener trial = new(IPAddress.Loopback, 0);
                trials.Add(trial);
                trial.Start();
                if (((IPEndPoint)trial.LocalEndpoint).Port is var port && !taken.Contains(port)) free.Add(port);
            }

            return [.. free];
        }
        finally
        {
            foreach (var trial in trials) trial.Dispose();
        }
    }

    /// <summary>이 컴퓨터가 네트워크에서 쓰는 주소 하나. 없으면 127.0.0.1이다.</summary>
    static IPAddress OwnAddress() =>
        NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(u => u.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) ?? IPAddress.Loopback;

    static void Create(string root, string notes)
    {
        Common(root);
        CacheOnly(root);
        Write(root, "Outside.slnx", $"""
            <Solution>
              {string.Join("\n  ", Apps.Concat(Frameworks).Select(a => $"<Project Path=\"tests/{a}.Tests/{a}.Tests.csproj\" />"))}
            </Solution>
            """);
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }
            """);
        // 패키지로 받으면 저절로 불리는 파일. 프로젝트로 참조하면 불리지 않아 허락이 아무 일도 하지 않는다.
        Write(root, "tests/Directory.Build.targets", $"""
            <Project>
              <Import Project="{Path.Combine(RepositoryRoot(), "src", "engine", "src", "build", "Proofmark.targets")}" />
            </Project>
            """);
        var ports = FreePorts(5);
        CreateKinds(root, ports[0]);
        CreateNet(root);
        CreateName(root);
        CreateAccept(root, ports[1..4]);
        CreateNoInfo(root, ports[4]);
        foreach (var framework in Frameworks) CreateSetup(root, framework);

        // 앱마다 쓰는 도우미. 프로세스마다 한 번만 하는 일과, 바깥의 테스트에 남기는 쪽지.
        foreach (var app in Apps)
        {
            Write(root, $"tests/{app}.Tests/StubNote.cs", StubNotes.AppSource);
            Write(root, $"tests/{app}.Tests/Here.cs", $$"""
                internal static class Here
                {
                    static readonly HashSet<string> done = [];

                    public static string Place => AppContext.BaseDirectory.Contains("proofmark-stub", StringComparison.Ordinal) ? "copy" : "build";

                    /// 이 프로세스에서 그 일을 처음 하는가.
                    public static bool Once(string what) => done.Add(what);

                    /// 제품이 틀린 답을 주는 실행에서만, 그 일을 처음 하는가.
                    public static bool OnStub(string what) => Arith.Calc.Add(1, 1) != 2 && Once(what);

                    public static void Tell(string what, string more) => StubNote.Leave(@"{{notes}}", $"{Place}_{what}_{more}_{Environment.ProcessId}");
                }
                """);
        }
    }

    /// <summary>MSTest의 property 하나. <paramref name="body"/>가 없으면 제품의 답만 단언한다.</summary>
    static string Property(string id, string body = "") => $$"""
            [TestMethod, Proposition(Id = "{{id}}")]
            public async Task {{id.Replace('.', '_')}}() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                {{body.ReplaceLineEndings("\n        ")}}
                Assert.AreEqual(a + 1, Arith.Calc.Add(a, 1));
                await Task.CompletedTask;
            });


        """;

    static void App(string root, string app, string items, string usings, string members, string properties = "")
    {
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""" + items, properties: properties));
        Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
            {{usings}}
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace {{app}}Tests;

            [TestClass]
            public sealed class AppProperties
            {
            {{members}}
            }
            """);
    }

    /// <summary>
    /// 같은 형식들을 테스트 코드와 제품(src/Shop)에 하나씩 둔다. 제품의 메서드는 stub에서 비므로 제품의 형식을 쓰는 property는 그 단언에서 거부된다. 핸들러만 다르다: 빈 답(null)을 받은 HttpClient가 예외를 던지므로,
    /// 제품이 준 수를 먼저 단언한다. 바꾸지 않은 제품으로 견주는 실행에서는 모두 끝까지 돈다.
    /// </summary>
    static void CreateKinds(string root, int port)
    {
        static string Types(string space, string access) => $$"""
            using System.Net;
            using System.Security.Cryptography;

            namespace {{space}};

            /// 보호된 정적 메서드(ValidateBufferArguments, ValidateCopyToArguments)와 상속한 메서드를 부른다.
            {{access}} sealed class CountingStream(byte[] content) : MemoryStream(content)
            {
                public int Reads { get; private set; }

                public override int Read(byte[] buffer, int offset, int count)
                {
                    ValidateBufferArguments(buffer, offset, count);
                    Reads++;
                    return base.Read(buffer, offset, count);
                }

                public override void CopyTo(Stream destination, int bufferSize)
                {
                    ValidateCopyToArguments(destination, bufferSize);
                    var buffer = new byte[bufferSize];
                    for (int read; (read = Read(buffer, 0, buffer.Length)) > 0;) destination.Write(buffer, 0, read);
                }
            }

            /// 네트워크 없이 답한다.
            {{access}} sealed class Answers : HttpMessageHandler
            {
                protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
                    new(HttpStatusCode.OK) { Content = new StringContent(request.RequestUri!.Query) };

                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(Send(request, cancellationToken));
            }

            /// 상속한 보호된 메서드(base.Send)를 부른다.
            {{access}} sealed class Counts(HttpMessageHandler inner) : DelegatingHandler(inner)
            {
                public int Sent { get; private set; }

                protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
                {
                    Sent++;
                    return base.Send(request, cancellationToken);
                }

                protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                {
                    Sent++;
                    return await base.SendAsync(request, cancellationToken);
                }
            }

            /// 보호된 메서드를 제 것으로 부른다.
            {{access}} sealed class Bytes(byte[] content) : HttpContent
            {
                protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(content).AsTask();

                protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken) => SerializeToStreamAsync(stream, context);

                protected override bool TryComputeLength(out long length)
                {
                    length = content.Length;
                    return true;
                }
            }

            /// 구조체를 생성자로 만든다. 지역 변수에 바로 만드는 것(call)과 값으로 넘기는 것(newobj)은 IL이 다르다.
            {{access}} static class Digest
            {
                static readonly HttpRequestOptionsKey<int> Key = new("length");

                public static int Length(byte[] content)
                {
                    var name = new HashAlgorithmName("SHA256");
                    using var hash = IncrementalHash.CreateHash(name);
                    hash.AppendData(content);
                    using var request = new HttpRequestMessage();
                    request.Options.Set(Key, content.Length);
                    var network = new IPNetwork(IPAddress.Loopback, 32);
                    return name == new HashAlgorithmName("SHA256") && network.Contains(IPAddress.Loopback) && request.Options.TryGetValue(new HttpRequestOptionsKey<int>("length"), out var length) && length == content.Length
                        ? hash.GetHashAndReset().Length
                        : 0;
                }
            }
            """;

        Write(root, "src/Shop/Shop.csproj", Library());
        Write(root, "src/Shop/Kinds.cs", Types("Shop", "public"));
        Write(root, "src/Shop/Till.cs", """
            namespace Shop;

            public static class Till
            {
                public static int Next(int a) => a + 1;
            }
            """);
        Write(root, "tests/Kinds.Tests/Kinds.cs", Types("KindsTests", "internal"));
        // 이벤트 로그의 로거는 이 패키지가 앱에 함께 두는 어셈블리다. FrameworkReference로 참조하면 .NET이 설치된 곳의 것을 쓰므로 다른 경우다.
        App(root, "Kinds", """
            <ProjectReference Include="../../src/Shop/Shop.csproj" />
                <PackageReference Include="Microsoft.Extensions.Hosting" Version="11.0.0" />
            """, """
            using System.Net;
            using System.Net.Sockets;
            using Microsoft.Extensions.DependencyInjection;
            using Microsoft.Extensions.Hosting;
            using Microsoft.Extensions.Logging;
            using Microsoft.Extensions.Logging.EventLog;
            """, Property("Kinds.Test.Stream", Streams("KindsTests"))
                + Property("Kinds.Test.Handler", Handlers("KindsTests"))
                + Property("Kinds.Test.Content", Contents("KindsTests"))
                + Property("Kinds.Test.Struct", Structs("KindsTests"))
                + Property("Kinds.Product.Stream", Streams("Shop"))
                + Property("Kinds.Product.Handler", "Assert.AreEqual(a + 1, Shop.Till.Next(a));\n" + Handlers("Shop"))
                + Property("Kinds.Product.Content", Contents("Shop"))
                + Property("Kinds.Product.Struct", Structs("Shop"))
                + Property("Kinds.Host.Builds", """
                    var builder = Host.CreateApplicationBuilder();
                    builder.Services.AddSingleton(new object());
                    using var host = builder.Build();
                    Assert.IsNotNull(host.Services.GetRequiredService<object>());
                    """)
                + Property("Kinds.Host.Logs", """
                    if (Here.Once("logs"))
                    {
                        using var host = Host.CreateApplicationBuilder().Build();
                        await host.StartAsync(token);
                        host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Kinds").LogWarning("This is a warning of a test.");
                        await host.StopAsync(token);
                    }
                    """)
                + Property("Kinds.Host.Writes", $$"""
                    if (OperatingSystem.IsWindows() && Here.Once("writes"))
                    {
                        var builder = Host.CreateApplicationBuilder();
                        builder.Services.Configure<EventLogSettings>(settings => (settings.LogName, settings.SourceName) = ("Windows PowerShell", "PowerShell"));
                        using var host = builder.Build();
                        host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Kinds").LogWarning("{Marker}", "{{Marker}}-" + Here.Place);
                        Here.Tell("logged", "Writes");
                    }
                    """)
                + Property("Kinds.OwnServerByName", $$"""
                    if (Here.Once("own by name"))
                    {
                        using var server = new TcpListener(IPAddress.Loopback, {{port}});
                        server.Start();
                        using var client = new TcpClient();
                        client.Connect("localhost", {{port}});
                        using var served = await server.AcceptTcpClientAsync(token);
                        Assert.IsTrue(served.Connected);
                    }
                    """),
            properties: $"<ProofmarkStubHosts>127.0.0.1:{port}</ProofmarkStubHosts>");

        static string Streams(string space) => $$"""
            using var from = new {{space}}.CountingStream(new byte[a]);
            var to = new MemoryStream();
            from.CopyTo(to);
            Assert.AreEqual((long)a, to.Length);
            Assert.AreEqual(2, from.Reads);
            """;
        static string Handlers(string space) => $$"""
            var counts = new {{space}}.Counts(new {{space}}.Answers());
            using var http = new HttpClient(counts);
            Assert.AreEqual($"?n={a}", await http.GetStringAsync($"http://shop.example/?n={a}", token));
            using var response = http.Send(new(HttpMethod.Get, $"http://shop.example/?n={a}"), token);
            Assert.AreEqual(2, counts.Sent);
            """;
        static string Contents(string space) => $$"""
            using var content = new {{space}}.Bytes(new byte[a]);
            Assert.HasCount(a, await content.ReadAsByteArrayAsync(token));
            """;
        static string Structs(string space) => $"Assert.AreEqual(32, {space}.Digest.Length(new byte[a]));";
    }

    static void CreateNet(string root)
    {
        static string Asks(string method, string call) => Property("Net." + method, $$"""
            if (Here.OnStub("{{method}}"))
            {
                try
                {
                    {{call}};
                }
                catch (SocketException)
                {
                }

                Here.Tell("asked", "{{method}}");
            }
            """);
        App(root, "Net", "", """
            using System.Net;
            using System.Net.Sockets;
            """, $$"""
                static TcpListener? server;

                /// 다른 프로그램의 서버가 다른 주소에서 같은 번호의 포트로 듣는다.
                static TcpListener Server
                {
                    get
                    {
                        if (server is null)
                        {
                            var made = new TcpListener(IPAddress.Loopback, {{other.Port}});
                            made.Start();
                            server = made;
                        }

                        return server;
                    }
                }


            """
            + Property("Net.Nothing")
            + Property("Net.OwnServer", $$"""
                if (Here.Once("own"))
                {
                    var server = Server;
                    using var client = new TcpClient();
                    client.Connect(IPAddress.Loopback, {{other.Port}});
                    using var served = await server.AcceptTcpClientAsync(token);
                    Assert.IsTrue(served.Connected);
                }
                """)
            + Property("Net.OtherServer", $$"""
                if (Here.OnStub("other"))
                {
                    _ = Server;
                    Here.Tell("listening", "OtherServer");
                    using var client = new TcpClient(AddressFamily.{{other.Address.AddressFamily}});
                    client.Connect(IPAddress.Parse("{{other.Address}}"), {{other.Port}});
                }
                """)
            + Property("Net.OtherServerByHttp", $$"""
                if (Here.OnStub("other by HTTP"))
                {
                    using var server = new TcpListener(IPAddress.Loopback, {{web.Port}});
                    server.Start();
                    Here.Tell("listening", "OtherServerByHttp");
                    using var http = new HttpClient();
                    // 그 서버는 받자마자 끊는다.
                    try
                    {
                        await http.GetStringAsync("http://{{web.Place}}/", token);
                    }
                    catch (HttpRequestException)
                    {
                    }
                }
                """)
            + Asks("GetHostEntry", """Dns.GetHostEntry("example.invalid")""")
            + Asks("GetHostAddresses", """Dns.GetHostAddresses("example.invalid")""")
            + Asks("GetHostEntryAsync", """await Dns.GetHostEntryAsync("example.invalid", token)""")
            + Asks("GetHostAddressesAsync", """await Dns.GetHostAddressesAsync("example.invalid", token)""")
            + Asks("BeginGetHostEntry", """Dns.EndGetHostEntry(Dns.BeginGetHostEntry("example.invalid", null, null))""")
            + Asks("GetHostEntryOfText", """Dns.GetHostEntry("2001:db8::1")""")
            + Asks("GetHostEntryOfAddress", """Dns.GetHostEntry(IPAddress.Parse("192.0.2.1"))""")
            + Asks("GetHostEntryAsyncOfAddress", """await Dns.GetHostEntryAsync(IPAddress.Parse("2001:db8::1"))""")
            + Property("Net.OwnNames", """
                if (Here.Once("names"))
                {
                    foreach (var name in (string[])[Dns.GetHostName(), "localhost", "127.0.0.1", "::1"])
                    {
                        // 이 컴퓨터의 이름을 풀지 못하게 설정된 곳도 있다. 막지 않는지만 본다.
                        try
                        {
                            Dns.GetHostAddresses(name);
                            Dns.GetHostEntry(name);
                            await Dns.GetHostAddressesAsync(name, token);
                        }
                        catch (SocketException)
                        {
                        }
                    }

                    // 다른 컴퓨터의 주소도 글자로 적혀 있으면 물을 것이 없다. 192.0.2.0/24는 문서에만 쓰는 주소다(RFC 5737).
                    Assert.HasCount(1, Dns.GetHostAddresses("192.0.2.1"));
                    Here.Tell("asked", "OwnNames");
                }
                """)
            + Property("Net.OwnAddresses", $$"""
                if (Here.OnStub("own addresses"))
                {
                    foreach (var address in (string[])["127.0.0.1", "::1", "{{OwnAddress()}}"])
                    {
                        // 이름이 없는 주소일 수 있다. 막지 않는지만 본다.
                        try
                        {
                            Dns.GetHostEntry(IPAddress.Parse(address));
                        }
                        catch (SocketException)
                        {
                        }
                    }

                    Here.Tell("asked", "OwnAddresses");
                }
                """)
            + Asks("AllowedName", """Dns.GetHostAddresses("allowed.invalid")""")
            // IPv4가 아닌 까닭: 이름이 없는 주소를 묻는 데 Windows는 IPv4면 4.5초, IPv6이면 몇 밀리초가 걸렸다. 막지 않는 것이라 늘 정말 묻는다.
            + Asks("AllowedAddress", """Dns.GetHostEntry(IPAddress.Parse("2001:db8::7"))"""),
            properties: $"<ProofmarkStubHosts>127.0.0.1:{other.Port};127.0.0.1:{web.Port};allowed.invalid;2001:db8::7</ProofmarkStubHosts>");
    }

    static void CreateName(string root) =>
        App(root, "Name", "", """
            using System.Net;
            using System.Net.Sockets;
            """, Property("Name.OtherServer", $$"""
                if (Here.OnStub("other"))
                {
                    using var server = new TcpListener(IPAddress.Loopback, {{named.Port}});
                    server.Start();
                    Here.Tell("listening", "OtherServerByName");
                    using var client = new TcpClient();
                    client.Connect("localhost", {{named.Port}});
                }
                """),
            properties: $"<ProofmarkStubHosts>127.0.0.1:{named.Port}</ProofmarkStubHosts>");

    /// <summary>property마다 서버를 세우고, 이은 손님을 받는다. 다른 것은 받는 방법뿐이다.</summary>
    static void CreateAccept(string root, int[] ports)
    {
        const string listener = """
            using var server = new TcpListener(address);
            server.Start();
            """;
        const string socket = """
            using var server = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            server.Bind(address);
            server.Listen();
            """;
        App(root, "Accept", "", """
            using System.Net;
            using System.Net.Sockets;
            """, Serves("TcpClient", ports[0], listener, "server.AcceptTcpClient()")
                + Serves("Socket", ports[1], socket, "server.Accept()")
                + Serves("Async", ports[2], listener, "await server.AcceptTcpClientAsync(token)"),
            properties: $"<ProofmarkStubHosts>{string.Join(';', ports.Select(port => $"127.0.0.1:{port}"))}</ProofmarkStubHosts>");

        static string Serves(string name, int port, string listen, string accept) => Property("Accept." + name, $$"""
            if (Here.Once("{{name}}"))
            {
                var address = new IPEndPoint(IPAddress.Loopback, {{port}});
                {{listen.ReplaceLineEndings("\n    ")}}
                using var client = new TcpClient();
                client.Connect(address);
                using var served = {{accept}};
                Assert.IsTrue(served.Connected);
            }
            """);
    }

    static void CreateNoInfo(string root, int port)
    {
        var allowed = Path.Combine(root, "allowed");
        Write(root, "allowed/ledger.txt", "before");
        App(root, "NoInfo", "", """
            using System.Net;
            using System.Net.Sockets;
            """, Property("NoInfo.Folder", $$"""
                // 허락이 없으면 빈 곳에서 시작하므로 전부터 있던 내용이 없다.
                if (Here.Once("folder"))
                {
                    Assert.StartsWith("before", File.ReadAllText(@"{{Path.Combine(allowed, "ledger.txt")}}"));
                    File.AppendAllText(@"{{Path.Combine(allowed, "ledger.txt")}}", "added\n");
                }
                """)
            + Property("NoInfo.Server", $$"""
                if (Here.Once("server"))
                {
                    using var server = new TcpListener(IPAddress.Loopback, {{port}});
                    server.Start();
                    using var client = new TcpClient();
                    client.Connect(IPAddress.Loopback, {{port}});
                    using var served = await server.AcceptTcpClientAsync(token);
                    Assert.IsTrue(served.Connected);
                }
                """),
            properties: $"<GenerateAssemblyInfo>false</GenerateAssemblyInfo><ProofmarkStubFolders>{allowed}</ProofmarkStubFolders><ProofmarkStubHosts>127.0.0.1:{port}</ProofmarkStubHosts>");
    }

    /// <summary>클래스 셋: 준비가 다른 프로그램의 서버에 잇는 것과, 이름 순서로 그 앞뒤에 있는 이웃 둘.</summary>
    static void CreateSetup(string root, string framework)
    {
        var (packages, extra, usings, attribute, test, assert, setup) = framework switch
        {
            "NUnit" => ("""
                <PackageReference Include="NUnit" Version="4.6.1" />
                    <PackageReference Include="NUnit3TestAdapter" Version="6.4.0" />
                """, "<EnableNUnitRunner>true</EnableNUnitRunner>", "using NUnit.Framework;", "[TestFixture]\n", "Test",
                "Assert.That(Arith.Calc.Add(a, 1), Is.EqualTo(a + 1));", "[OneTimeSetUp]\n    public void Open() => Database.Open();"),
            "TUnit" => ("""<PackageReference Include="TUnit" Version="1.90.3" />""", "", "", "", "Test",
                "await Assert.That(Arith.Calc.Add(a, 1)).IsEqualTo(a + 1);", "[Before(Class)]\n    public static void Open() => Database.Open();"),
            "XUnit" => ("""<PackageReference Include="xunit.v3" Version="4.0.2" />""", "", "using Xunit;", "", "Fact",
                "Assert.Equal(a + 1, Arith.Calc.Add(a, 1));", "public Outside Outside { get; } = outside;"),
            _ => ("", "", "using Microsoft.VisualStudio.TestTools.UnitTesting;", "[TestClass]\n", "TestMethod",
                "Assert.AreEqual(a + 1, Arith.Calc.Add(a, 1));", "[ClassInitialize]\n    public static void Open(TestContext context) => Database.Open();"),
        };
        var project = TestProject(packages + """<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: extra);
        if (framework != "MSTest")
            project = project.Replace("MSTest.Sdk/4.5.3", "Microsoft.NET.Sdk", StringComparison.Ordinal)
                .Replace("<Nullable>", "<OutputType>Exe</OutputType><IsTestProject>true</IsTestProject><Nullable>", StringComparison.Ordinal);
        Write(root, $"tests/{framework}.Tests/{framework}.Tests.csproj", project);
        Write(root, $"tests/{framework}.Tests/Classes.cs", $$"""
            {{usings}}
            using Proofmark;

            namespace {{framework}}Tests;

            {{Class("ABefore", "Before")}}

            {{Class(framework == "XUnit" ? "MOutside(Outside outside) : IClassFixture<Outside>" : "MOutside", "Uses", setup)}}

            {{Class("ZAfter", "After")}}

            internal static class Database
            {
                public static void Open()
                {
                    using var client = new System.Net.Sockets.TcpClient(System.Net.Sockets.AddressFamily.{{database.Address.AddressFamily}});
                    client.Connect(System.Net.IPAddress.Parse("{{database.Address}}"), {{database.Port}});
                }
            }

            {{(framework == "XUnit" ? "public sealed class Outside\n{\n    public Outside() => Database.Open();\n}" : "")}}
            """);

        string Class(string name, string id, string member = "") => $$"""
            {{attribute}}public sealed class {{name}}
            {
                {{member}}

                [{{test}}, Proposition(Id = "Setup.{{framework}}.{{id}}")]
                public async Task {{id}}() => await Prop.CheckAsync(async (d, token) =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    {{assert}}
                    await Task.CompletedTask;
                });
            }
            """;
    }
}
