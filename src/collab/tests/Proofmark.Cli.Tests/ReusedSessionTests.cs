using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 세션 이름을 다시 쓴 실행(Q504, #187). 증거는 지금 판정하는 코드를 돌려 얻은 통과뿐이다. 같은 PROOFMARK_SESSION으로 테스트를 모두 돌려 통과한 뒤,
/// 테스트 어셈블리는 그대로 둔 채(MVID가 같다) 제품이나 데이터 파일을 고치고, 일부만 다시 돌려 판정한다. 고친 코드로 돌지 않은 property의 앞 통과는
/// 증명됨이나 0이 되지 않는다.
/// 어떻게 막는지는 정하지 않는다. 리포트를 내고 증명됨이 아니라고 해도 되고, 판정을 거절해도 된다. 실제 빌드와 실제 <c>dotnet test</c>로 본다.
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
                [TestMethod, Proposition(Id = "{{id}}")]
                public void Holds() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a, Environment.GetEnvironmentVariable("{{StubVariable}}") is null ? a : 0);
                });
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
