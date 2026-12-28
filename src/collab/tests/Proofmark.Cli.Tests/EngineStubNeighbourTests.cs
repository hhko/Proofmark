using System.Net;
using System.Net.Sockets;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 한 property의 사정은 이웃의 판정을 바꾸지 않는다(#273, #277). 이웃은 같은 앱의 다른 클래스이거나, 같은 솔루션의 다른 앱이다. 사정은 막힌 준비(정적 생성자, 이름 공간, 컬렉션, 어셈블리), 고르지 않은 property, 이름이 같은 어셈블리,
/// 참조한 라이브러리나 경로로 불러온 플러그인에 있는 property, 앱이 돌면서 바꾸는 파일이다. 앱마다 맞는 property는 증명되고, 약한 property는 틀린 답에서도 통과했다는 저의 까닭(passed)을 듣는다.
/// 솔루션 하나(Neighbours.slnx)를 클래스에서 진짜 명령으로 한 번 빌드해 돌리고, 테스트마다 그 결과를 나눠 본다. 환경 변수를 바꾸는 명령을 부르므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubNeighbourTests
{
    static readonly string[] Apps = ["Static", "Assembly", "Namespace", "Collection", "One", "Two", "Host", "Files"];

    static DirectoryInfo root = null!;
    static Outside outside = null!;
    static AppsRun run = null!;

    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-neighbours-");
        outside = new Outside();
        StubApps.Solution(root.FullName, "Neighbours.slnx", Apps);
        CreateProducts(root.FullName);
        CreateBlocked(root.FullName);
        CreateSame(root.FullName);
        CreateHost(root.FullName);
        CreateFiles(root.FullName);
        run = AppsRun.Of(root.FullName, "Neighbours.slnx");
        Assert.IsGreaterThan(20, run.Cli.Ids.Count, $"Precondition: every app is built and run.\n{run.Cli.Stdout}\n{run.Cli.Stderr}");
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        outside?.Dispose();
        if (root is not null) Delete(root);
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
            <PackageReference Include="MSTest.TestFramework" Version="4.5.3" />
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
            }
            """);
    }
}
