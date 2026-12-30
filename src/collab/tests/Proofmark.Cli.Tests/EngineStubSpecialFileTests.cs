using System.Net.Sockets;
using System.Text;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 허락한 폴더(ProofmarkStubFolders)에 보통 파일이 아닌 것이 섞인 앱: 이름 있는 파이프와, 다른 프로그램이 듣고 있는 소켓 파일. stub 실행은 그 폴더의 사본을 받는데(Q539), 파이프는 쓰는 쪽이 없으면 여는 것만으로
/// 멈추고 소켓 파일은 열리지 않는다. 그래도 명령이 끝나고 보통 파일은 그대로 있어야 한다. Windows에는 폴더에 두는 파이프가 없다.
/// 명령은 따로 띄운다: 파이프를 열다 멈추면 한도에서 끊을 수 있다.
/// </summary>
[TestClass]
[DoNotParallelize]
[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
public sealed class EngineStubSpecialFileTests
{
    static DirectoryInfo root = null!;
    static Socket listener = null!;
    static CliRun run = null!;

    static string Kept => Path.Combine(root.FullName, "kept");

    [ClassInitialize]
    [Timeout(600_000, CooperativeCancellation = true)]
    public static void Build_the_app_and_run_it_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 소켓 파일의 경로는 100자쯤까지다.
        root = Directory.CreateTempSubdirectory("pm-sp-");
        Create(root.FullName);
        foreach (var folder in (string[])[Kept, Path.Combine(Kept, "deep")]) Assert.AreEqual(0, Harness.Process("mkfifo", [Path.Combine(folder, "pipe")]).ExitCode, "Precondition: the pipe is made.");
        listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(Path.Combine(Kept, "socket")));
        listener.Listen();

        // 한가한 컴퓨터에서 앱 하나의 명령은 10초쯤 걸린다. 파이프에서 멈춘 명령은 스스로 끝나지 않는다.
        using var limit = Deadline(TimeSpan.FromMinutes(4));
        var (exitCode, stdout, stderr) = CliProcess(["test", "--", "--project", Path.Combine(root.FullName, "tests", "Special.Tests")],
            new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null }, root.FullName);
        run = new(exitCode, Encoding.UTF8.GetString(stdout), stderr);
    }

    [ClassCleanup]
    public static void Delete_the_app()
    {
        listener?.Dispose();
        if (root is not null) Delete(root);
    }

    /// <summary>그 폴더의 보통 파일을 읽고 새 파일을 쓰는 맞는 property와, 그 폴더를 쓰지 않는 이웃이 증명된다.</summary>
    [TestMethod]
    [DataRow("Special.Reads")]
    [DataRow("Special.Writes")]
    [DataRow("Special.Nothing")]
    public void Property_that_uses_a_folder_with_a_pipe_and_a_socket_is_proven(string id) =>
        Assert.AreEqual(Proven, run.Verdict(id), $"{run.Entry(id).GetRawText()}\n{run.WholeStderr()}");

    /// <summary>약한 property는 그 폴더의 파일을 보고도 증명되지 않고, 틀린 답에서 통과했다는 말을 듣는다.</summary>
    [TestMethod]
    public void Weak_property_that_uses_such_a_folder_is_not_proven()
    {
        AssertWeakNotProven(run, "Special.Weak", "a file of the allowed folder");
        foreach (var stub in (string[])[EngineStubs.Default, EngineStubs.Negative]) RejectionTests.AssertPassedThere(run, "Special.Weak", stub);
    }

    /// <summary>원본 폴더의 파이프, 소켓, 파일은 그대로고, stub 실행이 쓴 파일은 거기에 없다. 구현 실행이 쓴 것만 있다.</summary>
    [TestMethod]
    public void The_folder_itself_stays_as_it_was()
    {
        foreach (var (kind, name) in ((string, string)[])[("-p", "pipe"), ("-p", "deep/pipe"), ("-S", "socket")])
            Assert.AreEqual(0, Harness.Process("test", [kind, Path.Combine(Kept, name)]).ExitCode, name);
        Assert.AreEqual("kept", File.ReadAllText(Path.Combine(Kept, "data.txt")).Trim());
        string[] written = [.. Directory.GetFiles(Kept, "sum-*").Select(File.ReadAllText).Distinct()];
        CollectionAssert.AreEqual((string[])["right"], written, "Only the run on the implementation writes to the folder itself.");
        Assert.IsFalse(listener.Poll(0, SelectMode.SelectRead), "Something connected to the socket of another program.");
    }

    static void Create(string root)
    {
        Common(root);
        CacheOnly(root);
        Write(root, "kept/data.txt", "kept");
        Write(root, "kept/deep/data.txt", "deep");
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
        Write(root, "tests/Special.Tests/Special.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions + $"<ProofmarkStubFolders>{Path.Combine(root, "kept")}</ProofmarkStubFolders>"));
        Write(root, "tests/Special.Tests/Properties.cs", $$"""
            using System.Globalization;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace SpecialTests;

            [TestClass]
            public sealed class SpecialProperties
            {
                static string Kept(string name) => Path.Combine(@"{{Path.Combine(root, "kept")}}", name);

                static string Text(string name) => File.ReadAllText(Kept(name)).Trim();

            {{Property("Reads", """
                Assert.AreEqual("kept", Text("data.txt"));
                Assert.AreEqual("deep", Text("deep/data.txt"));
                Assert.AreEqual(a + 1, Calc.Add(a, 1));
                """)}}
            {{Property("Writes", """
                var file = Kept($"sum-{Environment.ProcessId}.txt");
                File.WriteAllText(file, Calc.Add(a, 1) == a + 1 ? "right" : "wrong");
                Assert.AreEqual("right", File.ReadAllText(file));
                """)}}
            {{Property("Nothing", "Assert.AreEqual(a + 1, Calc.Add(a, 1));")}}
            {{Property("Weak", """
                _ = Calc.Add(a, 1);
                Assert.AreEqual("kept", Text("data.txt"));
                """)}}
            }
            """);

        static string Property(string name, string body) => $$"""
                [TestMethod, Proposition(Id = "Special.{{name}}")]
                public void {{name}}() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    {{body.ReplaceLineEndings("\n        ")}}
                });

            """;
    }
}
