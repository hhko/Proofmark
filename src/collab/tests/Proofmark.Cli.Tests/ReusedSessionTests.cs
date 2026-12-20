using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 세션 이름을 다시 쓴 실행(Q504, #187). 증거는 지금 판정하는 코드를 돌려 얻은 통과뿐이다. 같은 PROOFMARK_SESSION으로 테스트를 모두 돌려 통과한 뒤,
/// 테스트 어셈블리는 그대로 둔 채(MVID가 같다) 제품이나 데이터 파일을 고치고, 일부만 다시 돌려 판정한다. 고친 코드로 돌지 않은 property의 앞 통과는
/// 증명됨이나 0이 되지 않는다.
/// 어떻게 막는지는 정하지 않는다. 리포트를 내고 증명됨이 아니라고 해도 되고, 판정을 거절해도 된다. 실제 빌드와 실제 <c>dotnet test</c>로 본다.
/// Q507(수정)의 봉인도 실제 프로세스로 본다. proofmark test가 봉인한 세션의 값을 고친 뒤 다시 써도 엔진은 결과를 더하지 않고 크게 실패하며, 다시 하는 판정은
/// 증명됨도 0도 내지 않는다. 봉인하기 전에 끊긴 호출의 세션은 판정할 수 없다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ReusedSessionTests
{
    const string Total = "Reuse.Total";
    const string Rate = "Reuse.Rate";
    const string Other = "Reuse.Other";
    const string Elsewhere = "Reuse.Elsewhere";

    const string StubVariable = "REUSE_STUB";

    /// <summary>값은 파일 경로다. 있으면 Simple의 property가 처음 돌 때 "경로.started"를 만들고, 그 경로의 파일이 생길 때까지(많아야 5분) 기다린다.</summary>
    const string BlockVariable = "REUSE_BLOCK";

    /// <summary>봉인 없는 세션의 거절이 알리는 명령(Q507 수정).</summary>
    const string ProvingCommand = "proofmark test -- <dotnet test arguments>";

    const string Product = "Product/Order.cs";
    const string Data = "Tests/rate.txt";

    static DirectoryInfo root = null!;

    /// <summary>솔루션을 빌드하고, 모든 property의 red를 기록하고, 그 뒤 모두 증명됨인지 본다.</summary>
    [ClassInitialize]
    [Timeout(600_000, CooperativeCancellation = true)]
    public static void Build_the_solution_and_prove_everything(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-reuse-");
        Create();
        var red = Judged(Proofmark(new() { [StubVariable] = "1" }, "test", "--record", "--", "--solution", "Reuse.slnx"));
        Assert.AreEqual(1, red.ExitCode, red.Stdout + red.Stderr);
        var green = Judged(Proofmark([], "test", "--", "--solution", "Reuse.slnx", "--no-build"));
        Assert.AreEqual(0, green.ExitCode, "Precondition: every property is proven before the edit.\n" + green.Stdout + green.Stderr);
    }

    [ClassCleanup]
    public static void Delete_the_solution()
    {
        if (root is not null) Delete(root);
    }

    /// <summary>
    /// 다시 돈 일부가 무엇이든 같다. 같은 프로젝트의 다른 property, 같은 프로젝트의 보통 테스트만(property는 하나도 돌지 않는다), 다른 테스트 프로젝트.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(Product, "another property", DisplayName = "product edited, another property runs again")]
    [DataRow(Product, "a plain test", DisplayName = "product edited, only a plain test runs again")]
    [DataRow(Product, "another project", DisplayName = "product edited, only another project runs again")]
    [DataRow(Data, "another property", DisplayName = "data file edited, another property runs again")]
    [DataRow(Data, "a plain test", DisplayName = "data file edited, only a plain test runs again")]
    [DataRow(Data, "another project", DisplayName = "data file edited, only another project runs again")]
    public void Pass_from_before_an_edit_is_not_evidence_after_it(string edited, string again)
    {
        var id = edited == Product ? Total : Rate;
        var session = $"reused {edited} {again}";
        var results = NewDirectory();
        var file = Path.Combine(root.FullName, edited);
        var before = File.ReadAllText(file);
        var tests = Path.Combine(root.FullName, "Tests", "bin", "Debug", "net11.0", "Reuse.Tests.dll");
        var assembly = File.ReadAllBytes(tests);
        try
        {
            DotnetTest(session, results.FullName, 0, "--solution", "Reuse.slnx");
            Write(edited, edited == Product ? OrderSource("0") : "2");
            Dotnet([], 0, "build", "Reuse.slnx", "-v", "q");
            Assert.IsTrue(assembly.AsSpan().SequenceEqual(File.ReadAllBytes(tests)), "Precondition: the edit leaves the test assembly alone.");
            DotnetTest(session, results.FullName, 0, again switch
            {
                "another property" => ["--project", "Tests", "--filter", "FullyQualifiedName~OtherTests"],
                "a plain test" => ["--project", "Tests", "--filter", "FullyQualifiedName~PlainTests"],
                _ => ["--project", "More"],
            });

            var run = Proofmark([], "report", "--results", results.FullName, "--session", session, "--project", root.FullName);

            var shown = $"{run.Stdout}{run.Stderr}";
            Assert.AreNotEqual(0, run.ExitCode, $"{id} never ran after the edit.\n{shown}");
            if (run.Stdout.Contains(id, StringComparison.Ordinal)) Assert.AreNotEqual(Proven, run.Verdict(id), $"{id} never ran after the edit.\n{shown}");
            var now = Judged(Proofmark([], "test", "--", "--solution", "Reuse.slnx", "--no-build"));
            Assert.AreEqual("failed", now.Verdict(id), $"Precondition: the edited code refutes {id}.\n{now.Stdout}{now.Stderr}");
        }
        finally
        {
            File.WriteAllText(file, before);
            Dotnet([], 0, "build", "Reuse.slnx", "-v", "q");
            Delete(results);
        }
    }

    /// <summary>
    /// Q507(수정)의 사례 (a): proofmark test가 모두 증명하고 봉인한 세션. 제품을 고친 뒤 그 값을 손으로 PROOFMARK_SESSION에 넣고 dotnet test를 돌리면
    /// 실패로 끝나고 결과 폴더는 바이트까지 그대로다. 그 세션을 report --session으로 다시 판정하면 판정은 보이지만 증명됨이 아니고 2이며, 한 줄이 proofmark
    /// test만 증명한다고 알린다. 고친 코드는 그 세션에서 돈 적이 없다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Sealed_session_used_again_after_an_edit_fails_and_is_never_proven()
    {
        var results = NewDirectory();
        var file = Path.Combine(root.FullName, Product);
        var source = File.ReadAllText(file);
        try
        {
            var first = Judged(Proofmark([], "test", "--results", results.FullName, "--", "--solution", "Reuse.slnx", "--no-build"));
            Assert.AreEqual(0, first.ExitCode, "Precondition: proofmark test proves everything.\n" + first.Stdout + first.Stderr);
            var session = first.Root.GetProperty("session").GetString()!;
            Write(Product, OrderSource("0"));
            Dotnet([], 0, "build", "Reuse.slnx", "-v", "q");
            var before = Snapshot(results.FullName);

            var (exitCode, stdout, stderr) = Process("dotnet", ["test", "--project", "Tests", "--filter", "FullyQualifiedName~OtherTests", "--no-build"],
                new Dictionary<string, string?> { [SessionVariable] = session, [ResultsVariable] = results.FullName }, root.FullName);

            Assert.AreNotEqual(0, exitCode, "A run with the value of a sealed session fails loudly.\n" + Encoding.UTF8.GetString(stdout) + stderr);
            CollectionAssert.AreEqual(before, Snapshot(results.FullName), "The engine added results to a sealed session.");

            var again = Proofmark([], "report", "--results", results.FullName, "--session", session, "--project", root.FullName);

            var shown = again.Stdout + again.Stderr;
            Assert.AreEqual(2, again.ExitCode, "Judging a sealed session again ends with at most 2, and nothing failed.\n" + shown);
            foreach (var id in again.Ids) Assert.AreNotEqual(Proven, again.Verdict(id), "Judging a sealed session again never proves.\n" + shown);
            Assert.IsTrue(again.Stderr.Split('\n').Any(line => line.Contains("proofmark test", StringComparison.Ordinal) && line.Contains("prov", StringComparison.OrdinalIgnoreCase)),
                "One line says that only proofmark test proves.\n" + again.Stderr);
        }
        finally
        {
            File.WriteAllText(file, source);
            Dotnet([], 0, "build", "Reuse.slnx", "-v", "q");
            Delete(results);
        }
    }

    /// <summary>
    /// 봉인하기 전에 끊긴 proofmark test(Ctrl+C, CI의 시간 초과). property가 도는 중에 그 호출과 dotnet test, 테스트 호스트를 모두 끝낸다. 결과 폴더에 그
    /// 세션의 ID 목록이 남아도 그 세션은 판정할 수 없다. report --session은 64이고 증명하는 명령을 알린다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Session_of_a_call_killed_before_it_seals_cannot_be_judged()
    {
        var results = NewDirectory();
        var marker = Path.Combine(results.FullName, "..", Path.GetFileName(results.FullName) + "-block");
        string session;
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = root.FullName,
            };
            foreach (var arg in (string[])["exec", Path.Combine(AppContext.BaseDirectory, "Proofmark.Cli.dll"), "test", "--results", results.FullName,
                         "--", "--project", "Tests", "--filter", "FullyQualifiedName~OtherTests", "--no-build"])
                start.ArgumentList.Add(arg);
            start.Environment.Remove(SessionVariable);
            start.Environment.Remove(ResultsVariable);
            start.Environment[BlockVariable] = marker;
            using (var call = System.Diagnostics.Process.Start(start)!)
            {
                call.OutputDataReceived += (_, _) => { };
                call.ErrorDataReceived += (_, _) => { };
                call.BeginOutputReadLine();
                call.BeginErrorReadLine();
                try
                {
                    var until = DateTime.UtcNow.AddMinutes(3);
                    while (!File.Exists(marker + ".started") && !call.HasExited && DateTime.UtcNow < until) Thread.Sleep(100);
                    Assert.IsTrue(File.Exists(marker + ".started"), "Precondition: the property started running inside proofmark test.");
                }
                finally
                {
                    if (!call.HasExited) call.Kill(entireProcessTree: true);
                    call.WaitForExit(30_000);
                }
            }

            List<string> sessions = [.. Directory.GetFiles(results.FullName, "*.ids.json").Select(path =>
            {
                using var list = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(path));
                return list.RootElement.GetProperty("session").GetString()!;
            }).Distinct(StringComparer.Ordinal)];
            Assert.HasCount(1, sessions, "Precondition: the killed call left the list of its session.");
            session = sessions[0];

            var run = Proofmark([], "report", "--results", results.FullName, "--session", session, "--project", root.FullName);

            Assert.AreEqual(64, run.ExitCode, "A session that was never sealed cannot be judged.\n" + run.Stdout + run.Stderr);
            Assert.AreEqual(string.Empty, run.Stdout);
            StringAssert.Contains(run.Stderr, ProvingCommand);
        }
        finally
        {
            File.WriteAllText(marker, "");
            Delete(results);
            File.Delete(marker);
            File.Delete(marker + ".started");
        }
    }

    /// <summary>폴더의 파일 이름과 바이트, 이름 순.</summary>
    static List<string> Snapshot(string folder) =>
        [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(path => Path.GetRelativePath(folder, path) + " " + Convert.ToHexString(File.ReadAllBytes(path)))];

    static CliRun Judged(CliRun run)
    {
        CollectionAssert.AreEqual((string[])[Elsewhere, Other, Rate, Total], run.Ids, run.Stdout + run.Stderr);
        return run;
    }

    /// <summary>솔루션 폴더에서 CLI를 따로 띄운다. 작업대가 환경에 둔 세션과 결과 폴더는 지운다.</summary>
    static CliRun Proofmark(Dictionary<string, string?> environment, params string[] args)
    {
        Dictionary<string, string?> variables = new(environment) { [SessionVariable] = null, [ResultsVariable] = null };
        var (exitCode, stdout, stderr) = CliProcess(args, variables, root.FullName);
        return new(exitCode, Encoding.UTF8.GetString(stdout), stderr);
    }

    /// <summary>사람이 변수를 손으로 정하고 dotnet test를 부른다.</summary>
    static void DotnetTest(string session, string results, int exitCode, params string[] args) =>
        Dotnet(new() { [SessionVariable] = session, [ResultsVariable] = results }, exitCode, ["test", .. args, "--no-build"]);

    static void Dotnet(Dictionary<string, string?> environment, int exitCode, params string[] args)
    {
        Dictionary<string, string?> variables = new() { [SessionVariable] = null, [ResultsVariable] = null };
        foreach (var (name, value) in environment) variables[name] = value;
        var (actual, stdout, stderr) = Process("dotnet", args, variables, root.FullName);
        Assert.AreEqual(exitCode, actual, $"Precondition: dotnet {string.Join(' ', args)}\n{Encoding.UTF8.GetString(stdout)}{stderr}");
    }

    static string OrderSource(string sum) => $$"""
        namespace Reuse;

        public static class Order
        {
            public static int Add(int a, int b) => {{sum}};
        }
        """;

    static void Create()
    {
        var repo = RepositoryRoot();
        File.Copy(Path.Combine(repo, "global.json"), Path.Combine(root.FullName, "global.json"));
        Write("Directory.Build.props", """
            <Project>
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
                <EnableMicrosoftTestingExtensionsCodeCoverage>false</EnableMicrosoftTestingExtensionsCodeCoverage>
              </PropertyGroup>
            </Project>
            """);
        Write("Reuse.slnx", """
            <Solution>
              <Project Path="Tests/Reuse.Tests.csproj" />
              <Project Path="More/Reuse.More.csproj" />
            </Solution>
            """);
        Write("Product/Reuse.Product.csproj", """<Project Sdk="Microsoft.NET.Sdk" />""");
        Write(Product, OrderSource("a + b"));
        Write(Data, "1");
        Write("Tests/Reuse.Tests.csproj", TestProject("""
            <ProjectReference Include="../Product/Reuse.Product.csproj" />
                <None Update="rate.txt" CopyToOutputDirectory="Always" />
            """));
        Write("More/Reuse.More.csproj", TestProject(""));
        Write("Tests/Properties.cs", $$"""
            using Proofmark;

            namespace Reuse.Tests;

            [TestClass]
            public sealed class OrderTests
            {
                static readonly bool Stub = Environment.GetEnvironmentVariable("{{StubVariable}}") is not null;

                [TestMethod, Proposition(Id = "{{Total}}")]
                public void Adds() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Stub ? 0 : Order.Add(a, 1));
                });

                [TestMethod, Proposition(Id = "{{Rate}}")]
                public void Keeps_the_amount() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a, Stub ? 0 : a * int.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rate.txt"))));
                });
            }

            {{Simple("OtherTests", Other)}}

            [TestClass]
            public sealed class PlainTests
            {
                [TestMethod]
                public void Runs() { }
            }
            """);
        Write("More/Properties.cs", $"""
            using Proofmark;

            namespace Reuse.More;

            {Simple("MoreTests", Elsewhere)}
            """);

        static string Simple(string type, string id) => $$"""
            [TestClass]
            public sealed class {{type}}
            {
                static bool held;

                [TestMethod, Proposition(Id = "{{id}}")]
                public void Holds() => Prop.Check(d =>
                {
                    Hold();
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a, Environment.GetEnvironmentVariable("{{StubVariable}}") is null ? a : 0);
                });

                static void Hold()
                {
                    if (held || Environment.GetEnvironmentVariable("{{BlockVariable}}") is not { } marker) return;
                    held = true;
                    File.WriteAllText(marker + ".started", "");
                    for (var i = 0; i < 3000 && !File.Exists(marker); i++) Thread.Sleep(100);
                }
            }
            """;

        string TestProject(string items) => $"""
            <Project Sdk="MSTest.Sdk/4.5.3">
              <ItemGroup>
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "src", "Proofmark.csproj")}" />
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "gen", "Proofmark.Generators.csproj")}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
                {items}
              </ItemGroup>
            </Project>
            """;
    }

    static void Write(string relative, string text)
    {
        var path = Path.Combine(root.FullName, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n") + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Proofmark.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Proofmark.slnx was not found above " + AppContext.BaseDirectory);
    }
}
