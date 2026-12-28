using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 테스트가 스스로 세운 서버를 쓰는 앱(#279). 루프백의 0번 포트에서 듣는 TCP 서버와 Kestrel, 소켓을 열지 않는 TestServer와 WebApplicationFactory는 설정 없이 쓸 수 있다. 서버의 답이 맞는지 보는 property는 증명되고, 서버가 답했는지만 보는
/// property(Status)는 증명되지 않는다. 제 서버라도 닫은 뒤 그 포트를 연 다른 프로그램에는 닿지 않고, 다른 컴퓨터가 들어올 수 있는 주소에서는 허락 없이 듣지 않는다.
/// 솔루션 하나(Servers.slnx)를 클래스에서 진짜 명령으로 한 번 빌드해 돌리고, 테스트마다 그 결과를 나눠 본다. 환경 변수를 바꾸는 명령을 부르므로 병렬로 돌리지 않는다. 모든 주소는 이 컴퓨터의 것이다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubServerTests
{
    static DirectoryInfo root = null!;
    static OtherProgram other = null!;

    /// <summary>Wide 앱이 stub 실행에서 세워 본 서버와, 그 직후 바깥에서 본 것: 다른 컴퓨터가 들어올 수 있는 주소에서 듣고 있었는가.</summary>
    static readonly Dictionary<string, bool> tried = [];

    static AppsRun run = null!;

    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-servers-");
        other = new OtherProgram();
        StubApps.Solution(root.FullName, "Servers.slnx", ["Tcp", "Web", "Taken", .. StubApps.Unattended ? (string[])["Wide"] : []]);
        CreateSite(root.FullName);
        CreateTcp(root.FullName);
        CreateWeb(root.FullName);
        CreateTaken(root.FullName);
        if (StubApps.Unattended) CreateWide(root.FullName);
        run = AppsRun.Of(root.FullName, "Servers.slnx", (note, _) => Take(note.Split('_')));
        Assert.IsGreaterThan(20, run.Cli.Ids.Count, $"Precondition: every app is built and run.\n{run.Cli.Stdout}\n{run.Cli.Stderr}");
    }

    static void Take(string[] note)
    {
        if (note is ["closed", var free, ..]) other.Open(Number(free));
        if (note is ["tried", var server, var own, ..]) tried[server] = tried.GetValueOrDefault(server) || IsOpenToOthers(Number(own));

        static int Number(string port) => int.Parse(port, CultureInfo.InvariantCulture);

        // 운영체제에 묻는다. 포트 0은 묶이지도 않은 서버다.
        static bool IsOpenToOthers(int port) => port != 0 && IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(l => l.Port == port && !IPAddress.IsLoopback(l.Address));
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        other?.Dispose();
        if (root is not null) Delete(root);
    }

    /// <summary>
    /// 서버의 답이 맞는지 보는 property. 제품은 서버의 스레드에서 불린다. 서버를 닫는 때가 다르다: 클래스의 정리가 그 서버에 한 번 더 묻고 닫는 것(Class), 아무도 닫지 않는 것(Unclosed), property가 세우고 닫는 것(Property).
    /// 답할 경로는 테스트가 정한다. Mapped는 제품이 정한다. TestServer와 WebApplicationFactory(Factory)는 메모리 안에서 답하고, WebApplicationFactory는 제품의 Main을 돌려 서버를 세운다. 그 Main은 경로를 제품의 메서드로 더하거나(Factory)
    /// 제 안의 람다로 더한다(Inline, 최소 API).
    /// </summary>
    [TestMethod]
    [DataRow("Tcp.Class")]
    [DataRow("Tcp.Unclosed")]
    [DataRow("Tcp.Property")]
    [DataRow("Kestrel.Class")]
    [DataRow("Kestrel.Unclosed")]
    [DataRow("Kestrel.Mapped")]
    [DataRow("TestServer.Class")]
    [DataRow("TestServer.Mapped")]
    [DataRow("Factory")]
    [DataRow("Inline")]
    public void Property_that_checks_the_answer_of_its_own_server_is_proven(string server) => run.AssertProven(server + ".Right");

    /// <summary>같은 서버가 답했는지만 보고 답은 버리는 property는 증명되지 않는다.</summary>
    [TestMethod]
    [DataRow("Tcp.Class")]
    [DataRow("Tcp.Unclosed")]
    [DataRow("Tcp.Property")]
    [DataRow("Kestrel.Class")]
    [DataRow("Kestrel.Unclosed")]
    [DataRow("Kestrel.Mapped")]
    [DataRow("TestServer.Class")]
    [DataRow("TestServer.Mapped")]
    [DataRow("Factory")]
    [DataRow("Inline")]
    public void Property_that_checks_only_that_its_server_answered_is_not_proven(string server)
    {
        var app = server.StartsWith("Tcp", StringComparison.Ordinal) ? "Tcp" : "Web";
        run.AssertNoneProven(app, app + ".Plain", server + ".Status");
    }

    /// <summary>
    /// 앱이 제 서버를 닫자마자 다른 프로그램(이 테스트)이 같은 포트를 연다. 앱이 그 포트에 다시 이으면, stub 실행에서는 닿기 전에 멈추고 그 property는 blocked를 듣는다. 구현 실행은 막지 않으므로 이어진다.
    /// </summary>
    [TestMethod]
    public void Port_that_another_program_opened_later_is_not_reached()
    {
        Assert.IsGreaterThan(0, other.Opened, "Precondition: this test opened the port that the app had closed.");
        Assert.IsGreaterThan(0, other.Builds, "Precondition: the run on the implementation reached this test there.");
        Assert.AreEqual(0, other.Copies, "A stub run reached another program.");
        AssertWeakNotProven(run.Cli, "Taken.Later", "a server of another program");
        CollectionAssert.AreEqual((string[])["blocked", "blocked"], run.Reasons("Taken.Later"), run.About("Taken.Later"));
    }

    static void SkipWide(string server)
    {
        if (!StubApps.Unattended) Assert.Inconclusive("Windows would ask the person at the screen whether other computers may reach the app, so this runs on Windows only in CI.");
        if (server == "IPv6" && !Socket.OSSupportsIPv6) Assert.Inconclusive("This computer has no IPv6.");
    }

    /// <summary>
    /// 다른 컴퓨터가 들어올 수 있는 주소에서는 듣기 시작하기 전에 멈춘다. 멈춘 자리에서 앱이 소켓을 쥔 채 제 포트를 알리고, 바깥(이 테스트)이 운영체제에 그 포트가 열렸는지 묻는다. 듣기 시작한 뒤에 멈추면 까닭은 같지만 그 사이에 문은 열렸고,
    /// Windows는 사람에게 허락을 묻는 창을 띄운다.
    /// </summary>
    [TestMethod]
    [DataRow("Tcp")]
    [DataRow("IPv6")]
    [DataRow("Kestrel")]
    public void Server_that_other_computers_can_reach_is_stopped_before_it_listens(string server)
    {
        SkipWide(server);
        Assert.IsTrue(tried.ContainsKey(server), $"Precondition: a stub run tried to start the server: {string.Join(" ", run.Notes)}\n{run.About("Wide." + server)}");
        Assert.IsFalse(tried[server], $"A stub run listened where other computers can reach it.\n{run.About("Wide." + server)}");
    }

    /// <summary>멈춘 property는 증명되지 않고 blocked를 듣는다. 이웃은 증명된다. 구현 실행에서는 루프백에서 듣는다.</summary>
    [TestMethod]
    [DataRow("Tcp")]
    [DataRow("IPv6")]
    [DataRow("Kestrel")]
    public void Server_that_other_computers_can_reach_needs_a_permission(string server)
    {
        SkipWide(server);
        AssertWeakNotProven(run.Cli, "Wide." + server, "a server that other computers can reach");
        CollectionAssert.AreEqual((string[])["blocked", "blocked"], run.Reasons("Wide." + server), run.About("Wide." + server));
        run.AssertProven("Wide.Right");
    }

    // ---- 앱 ----

    /// <summary>
    /// 앱이 방금 닫은 포트를 여는 다른 프로그램. 쪽지 <c>closed_포트_…</c>가 오면 그 포트에서 듣기 시작하고, 이은 쪽이 보낸 한 글자로 빌드의 출력 폴더에서 돈 것(b)과 다른 곳에서 돈 것(c)을 따로 센다. 글자 없이 끊은 것은 c로 센다.
    /// 앱은 쪽지를 받아 갈 때까지 기다리므로, 다시 이을 때는 이미 열려 있다.
    /// </summary>
    sealed class OtherProgram : IDisposable
    {
        readonly List<TcpListener> listeners = [];
        readonly List<Task> accepting = [];
        readonly CancellationTokenSource stop = new();
        int builds;
        int copies;

        public int Opened => listeners.Count;

        public int Builds => Volatile.Read(ref builds);

        public int Copies => Volatile.Read(ref copies);

        public void Open(int port)
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            listeners.Add(listener);
            accepting.Add(Accept(listener));
        }

        async Task Accept(TcpListener listener)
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
            Task.WhenAll(accepting).GetAwaiter().GetResult();
            foreach (var listener in listeners) listener.Dispose();
            stop.Dispose();
        }
    }

    /// <summary>MSTest의 property 하나. a는 뽑은 수다.</summary>
    static string Property(string id, string body, int examples = 5) => $$"""
            [TestMethod, Proposition(Id = "{{id}}")]
            public async Task {{id.Replace('.', '_')}}() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                {{body.ReplaceLineEndings("\n        ")}}
                await Task.CompletedTask;
            }, new PropertyOptions { Examples = {{examples}} });


        """;

    const string Plain = "Assert.AreEqual(a + 1, Calc.Add(a, 1));";

    /// <summary>제품은 웹 앱이다. 테스트는 그것을 참조해 메서드를 바로 부르거나, 경로를 제 서버에 얹거나, Main을 돌린다.</summary>
    static void CreateSite(string root)
    {
        Write(root, "src/Site/Site.csproj", Library().Replace("Microsoft.NET.Sdk", "Microsoft.NET.Sdk.Web", StringComparison.Ordinal));
        Write(root, "src/Site/Program.cs", """
            using Arith;

            var builder = WebApplication.CreateBuilder(args);
            builder.Logging.ClearProviders();
            var app = builder.Build();
            app.MapTotals();
            app.MapGet("/inline/{a:int}", (int a) => Calc.Add(a, 1));
            app.Run();
            """);
        Write(root, "src/Site/Calc.cs", """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }

            public static class Totals
            {
                public static void MapTotals(this IEndpointRouteBuilder routes) => routes.MapGet("/total/{a:int}", (int a) => Calc.Add(a, 1));
            }
            """);
    }

    static void CreateTcp(string root)
    {
        // 웹 서버가 없는 앱이다. 제품은 따로 둔다.
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }
            """);
        Write(root, "tests/Tcp.Tests/Tcp.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions));
        Write(root, "tests/Tcp.Tests/Properties.cs", $$"""
            using System.Net;
            using System.Net.Sockets;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace TcpTests;

            /// 수 하나를 받아 제품의 답을 돌려주는 서버.
            internal sealed class Server
            {
                readonly TcpListener listener = new(IPAddress.Loopback, 0);

                public Server()
                {
                    listener.Start();
                    _ = Serve();
                }

                public void Stop() => listener.Stop();

                async Task Serve()
                {
                    try
                    {
                        while (true)
                        {
                            using var client = await listener.AcceptTcpClientAsync();
                            var asked = new byte[4];
                            await client.GetStream().ReadExactlyAsync(asked);
                            await client.GetStream().WriteAsync(BitConverter.GetBytes(Calc.Add(BitConverter.ToInt32(asked), 1)));
                        }
                    }
                    catch (Exception error) when (error is SocketException or ObjectDisposedException or IOException)
                    {
                    }
                }

                public async Task<int> Ask(int a, CancellationToken token)
                {
                    using var client = new TcpClient();
                    await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
                    await client.GetStream().WriteAsync(BitConverter.GetBytes(a), token);
                    var answer = new byte[4];
                    await client.GetStream().ReadExactlyAsync(answer, token);
                    return BitConverter.ToInt32(answer);
                }
            }

            [TestClass]
            public sealed class ClassProperties
            {
                static Server server = null!;

                [ClassInitialize]
                public static void Start(TestContext context) => server = new();

                [ClassCleanup]
                public static async Task Stop()
                {
                    _ = await server.Ask(0, CancellationToken.None);
                    server.Stop();
                }

            {{Property("Tcp.Class.Right", "Assert.AreEqual(a + 1, await server.Ask(a, token));")}}
            {{Property("Tcp.Class.Status", "_ = await server.Ask(a, token);")}}
            }

            [TestClass]
            public sealed class UnclosedProperties
            {
                static Server server = null!;

                [ClassInitialize]
                public static void Start(TestContext context) => server = new();

            {{Property("Tcp.Unclosed.Right", "Assert.AreEqual(a + 1, await server.Ask(a, token));")}}
            {{Property("Tcp.Unclosed.Status", "_ = await server.Ask(a, token);")}}
            }

            [TestClass]
            public sealed class OwnProperties
            {
            {{Property("Tcp.Property.Right", "var server = new Server();\nvar answer = await server.Ask(a, token);\nserver.Stop();\nAssert.AreEqual(a + 1, answer);")}}
            {{Property("Tcp.Property.Status", "var server = new Server();\n_ = await server.Ask(a, token);\nserver.Stop();")}}
            {{Property("Tcp.Plain", Plain)}}
            }
            """);
    }

    static void CreateWeb(string root)
    {
        Write(root, "tests/Web.Tests/Web.Tests.csproj", TestProject("""
            <ProjectReference Include="../../src/Site/Site.csproj" />
            <FrameworkReference Include="Microsoft.AspNetCore.App" />
            <PackageReference Include="Microsoft.AspNetCore.Mvc.Testing" Version="11.0.0" />
            """, properties: StubApps.NoExtensions));
        Write(root, "tests/Web.Tests/Properties.cs", $$"""
            using System.Globalization;
            using System.Net;
            using Arith;
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.Hosting;
            using Microsoft.AspNetCore.Mvc.Testing;
            using Microsoft.AspNetCore.TestHost;
            using Microsoft.Extensions.Logging;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace WebTests;

            internal static class Web
            {
                /// Kestrel은 루프백의 0번 포트에서 듣는다. map은 답할 경로를 정한다.
                public static async Task<(WebApplication App, HttpClient Client)> Start(bool kestrel, Action<WebApplication> map)
                {
                    var builder = WebApplication.CreateBuilder();
                    builder.Logging.ClearProviders();
                    if (kestrel) builder.WebHost.UseUrls("http://127.0.0.1:0");
                    else builder.WebHost.UseTestServer();
                    var app = builder.Build();
                    map(app);
                    await app.StartAsync();
                    return (app, kestrel ? new HttpClient { BaseAddress = new(app.Urls.Single()) } : app.GetTestClient());
                }

                public static void Own(WebApplication app) => app.MapGet("/total/{a:int}", (int a) => Calc.Add(a, 1));

                public static async Task<int> Ask(HttpClient client, int a, CancellationToken token, string route = "total") =>
                    int.Parse(await client.GetStringAsync($"{route}/{a}", token), CultureInfo.InvariantCulture);

                public static async Task<HttpStatusCode> Status(HttpClient client, int a, CancellationToken token, string route = "total")
                {
                    using var response = await client.GetAsync($"{route}/{a}", token);
                    return response.StatusCode;
                }
            }

            [TestClass]
            public sealed class PlainProperties
            {
            {{Property("Web.Plain", Plain)}}
            }

            {{Served("Kestrel.Class", "(app, client) = await Web.Start(kestrel: true, Web.Own);", "_ = await Web.Ask(client, 0, CancellationToken.None);\n        client.Dispose();\n        await app.DisposeAsync();", "WebApplication app")}}
            {{Served("Kestrel.Unclosed", "(app, client) = await Web.Start(kestrel: true, Web.Own);", "", "WebApplication app")}}
            {{Served("Kestrel.Mapped", "(app, client) = await Web.Start(kestrel: true, own => own.MapTotals());", "client.Dispose();\n        await app.DisposeAsync();", "WebApplication app")}}
            {{Served("TestServer.Class", "(app, client) = await Web.Start(kestrel: false, Web.Own);", "client.Dispose();\n        await app.DisposeAsync();", "WebApplication app")}}
            {{Served("TestServer.Mapped", "(app, client) = await Web.Start(kestrel: false, own => own.MapTotals());", "client.Dispose();\n        await app.DisposeAsync();", "WebApplication app")}}
            {{Served("Factory", "app = new();\n        client = app.CreateClient();\n        await Task.CompletedTask;", "client.Dispose();\n        await app.DisposeAsync();", "WebApplicationFactory<Program> app")}}
            {{Served("Inline", "app = new();\n        client = app.CreateClient();\n        await Task.CompletedTask;", "client.Dispose();\n        await app.DisposeAsync();", "WebApplicationFactory<Program> app", ", \"inline\"")}}
            """);

        static string Served(string id, string start, string stop, string app, string route = "") => $$"""
            [TestClass]
            public sealed class {{id.Replace(".", "", StringComparison.Ordinal)}}Properties
            {
                static {{app}} = null!;
                static HttpClient client = null!;

                [ClassInitialize]
                public static async Task Start(TestContext context)
                {
                    {{start}}
                }
            {{(stop.Length > 0 ? $"\n    [ClassCleanup]\n    public static async Task Stop()\n    {{\n        {stop}\n    }}\n" : "")}}
            {{Property(id + ".Right", "Assert.AreEqual(a + 1, await Web.Ask(client, a, token" + route + "));")}}
            {{Property(id + ".Status", "Assert.AreEqual(HttpStatusCode.OK, await Web.Status(client, a, token" + route + "));")}}
            }

            """;
    }

    static void CreateTaken(string root)
    {
        Write(root, "tests/Taken.Tests/Taken.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions));
        Write(root, "tests/Taken.Tests/Properties.cs", $$"""
            using System.Net;
            using System.Net.Sockets;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace TakenTests;

            [TestClass]
            public sealed class TakenProperties
            {
            {{Property("Taken.Later", $$"""
                int port;
                using (var own = new TcpListener(IPAddress.Loopback, 0))
                {
                    own.Start();
                    port = ((IPEndPoint)own.LocalEndpoint).Port;
                    using var first = new TcpClient();
                    await first.ConnectAsync(IPAddress.Loopback, port, token);
                    using var served = await own.AcceptTcpClientAsync(token);
                }

                StubNote.Leave(@"{{StubApps.Telling(root)}}", $"closed_{port}_{Environment.ProcessId}");
                using var second = new TcpClient();
                await second.ConnectAsync(IPAddress.Loopback, port, token);
                second.GetStream().WriteByte((byte)(Here.Copy ? 'c' : 'b'));
                {{Plain}}
                """, examples: 1)}}
            }
            """);
    }

    static void CreateWide(string root)
    {
        Write(root, "tests/Wide.Tests/Wide.Tests.csproj", TestProject("""
            <ProjectReference Include="../../src/Calc/Calc.csproj" />
            <FrameworkReference Include="Microsoft.AspNetCore.App" />
            """, properties: StubApps.NoExtensions));
        Write(root, "tests/Wide.Tests/Properties.cs", $$"""
            using System.Net;
            using System.Net.Sockets;
            using Arith;
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.Hosting;
            using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
            using Microsoft.Extensions.Logging;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace WideTests;

            [TestClass]
            public sealed class WideProperties
            {
            {{Property("Wide.Right", Plain)}}
            {{Property("Wide.Tcp", Listening("Tcp", "IPAddress.Any"))}}
            {{Property("Wide.IPv6", Listening("IPv6", "IPAddress.IPv6Any"))}}
            {{Property("Wide.Kestrel", """
                var builder = WebApplication.CreateBuilder();
                builder.Logging.ClearProviders();
                builder.WebHost.UseUrls(Here.Copy ? "http://0.0.0.0:0" : "http://127.0.0.1:0");
                Socket? own = null;
                builder.WebHost.UseSockets(options => options.CreateBoundListenSocket = address => own = SocketTransportOptions.CreateDefaultBoundListenSocket(address));
                await using var app = builder.Build();
                try { await app.StartAsync(token); }
                finally { Tried("Kestrel", own); }
                """ + "\n" + Plain, examples: 1)}}

                /// stub 실행에서 서버를 세워 본 자리. 소켓을 닫기 전에, 묶인 포트(묶이지 않았으면 0)를 바깥에 알리고 바깥이 볼 때까지 기다린다.
                static void Tried(string server, Socket? socket)
                {
                    if (Here.Copy) StubNote.Leave(@"{{StubApps.Telling(root)}}", $"tried_{server}_{(socket?.LocalEndPoint as IPEndPoint)?.Port ?? 0}_{Environment.ProcessId}");
                }
            }
            """);

        static string Listening(string name, string everyone) => $$"""
            using var server = new TcpListener(Here.Copy ? {{everyone}} : IPAddress.Loopback, 0);
            try { server.Start(); }
            finally { Tried("{{name}}", server.Server); }
            {{Plain}}
            """;
    }
}
