using System.Text;
using System.Text.Json.Nodes;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 빌드가 배포한 라이브러리(Q516)를 비켜 가는 실행과, 테스트 러너의 선택을 실제 <c>dotnet test</c>로 본다. 임시 폴더의 솔루션 하나를 한 번 빌드한다.
/// <list type="bullet">
/// <item>tests/Contract: property가 있는 라이브러리. tests/Middle은 property가 없고 Contract를 PrivateAssets="all"로 참조하므로, Middle을 참조하는 프로젝트의
/// 컴파일은 Contract를 보지 못하지만 빌드는 Shop.Contract.dll을 출력 폴더와 deps.json에 싣는다.</item>
/// <item>tests/NoOwn: 엔진과 생성기를 쓰지만 제 property가 없는 MTP 테스트 프로젝트. Middle을 참조한다. tests/Own: property가 하나 있는 MTP 프로젝트.
/// both/Both.slnx는 둘을 함께 돌린다.</item>
/// <item>vs/VsFar: VSTest(UseVSTest)로 도는 프로젝트. property가 하나 있다. vs의 global.json은 테스트 러너를 정하지 않는다. proofmark test는 이것을 돌리지 않는다.</item>
/// <item>tests/Pricing: 제품(Shop.Pricing). Own과 VsFar의 property가 이것을 불러 엔진 stub 둘을 모두 거부하므로 한 번의 proofmark test로 증명된다.
/// Own은 Middle을 참조하지 않으므로 Pricing은 Contract를 싣지 않는다.</item>
/// </list>
/// both에서는 Contract의 property를 아무도 돌리지 않았으므로 not-run이고 2여야 한다. 러너를 고르는 테스트는 같은 빌드를 global.json만 다른 폴더에서 돌린다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class DeployedLibrariesCommandTests
{
    const string Contract = "Shop.Contract.Total";
    const string Own = "Shop.Own.Total";
    const string VsFar = "Shop.VsFar.Total";

    static DirectoryInfo root = null!;

    /// <summary>픽스처를 빌드한다. red 기록 단계는 없다: 테스트마다 proofmark test 한 번이 구현과 엔진 stub을 함께 돌린다.</summary>
    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_fixture(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-deployed-");
        Create(root.FullName);

        Build(root.FullName, Path.Combine(root.FullName, "both", "Both.slnx"));
        Build(Path.Combine(root.FullName, "vs"), Path.Combine(root.FullName, "vs", "VsFar", "VsFar.csproj"));
    }

    static void Build(string directory, string target)
    {
        var (exitCode, stdout, stderr) = Process("dotnet", ["build", target, "-v", "q"], new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null }, directory);
        Assert.AreEqual(0, exitCode, $"Precondition: dotnet build {target}\n{Encoding.UTF8.GetString(stdout)}{stderr}");
    }

    [ClassCleanup]
    public static void Delete_the_fixture()
    {
        if (root is not null) Delete(root);
    }

    /// <summary>
    /// 제 property가 없는 테스트 프로젝트도 빌드가 배포한 라이브러리를 불러올 수 있다. NoOwn의 출력 폴더와 deps.json에 Shop.Contract.dll이 있고 그 property를
    /// 아무도 돌리지 않았으므로 Contract는 not-run이고 2다. 지금은 생성기가 제 property도, 컴파일이 본 라이브러리 블록도 없는 프로젝트에 모듈 초기화를 만들지
    /// 않아(PropositionGenerator의 이른 return) 엔진이 배포 집합을 읽을 기회가 없다. 그래서 리포트에 Own만 있고 0이다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Library_deployed_by_a_project_without_own_properties_is_not_run()
    {
        var run = Test(root.FullName, [], "--", "--solution", Path.Combine(root.FullName, "both", "Both.slnx"), "--no-build");

        CollectionAssert.AreEqual((string[])[Contract, Own], run.Ids, run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(Own), run.Stdout + run.Stderr);
        Assert.AreEqual((2, 2), RejectionTests.Counts(run, Own), run.Stdout);
        Assert.AreEqual(NotRun, run.Verdict(Contract), run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// dotnet test가 VSTest를 쓸 설정이면 테스트를 하나도 돌리지 않고 사용법 오류(64)로 멈춘다. stub마다 테스트 앱을 직접 띄우므로 VSTest의 testhost에서는 증명할 수 없다.
    /// 설정은 넷이다: global.json이 없음, 있지만 러너가 없음, 러너가 VSTest, 러너는 Microsoft.Testing.Platform이지만 그보다 앞서는 DOTNET_TEST_RUNNER가 VSTest.
    /// <list type="bullet">
    /// <item>표준 출력은 비어 있고(리포트 없음), 표준 오류가 까닭과 고칠 곳을 알린다: global.json이면 그 파일과 넣을 설정, 변수면 그 이름.</item>
    /// <item>돌지 않았는지는 테스트 앱이 불릴 때 남기는 표지(<see cref="RanVariable"/>)로 본다. 같은 프로젝트를 같은 인자로 dotnet test에 바로 주면 표지가 남는다(전제).
    /// 그래서 표지가 없는 까닭이 빌드나 인자의 잘못일 수 없다.</item>
    /// </list>
    /// 예전에는 여기서 VSTest로 돌리며, 열 수 없는 배포 파일이 있어도 0으로 끝나지 않는지를 보았다. 이제 그 실행은 시작하지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Project_under_vstest_is_refused_before_any_test_runs()
    {
        var project = Path.Combine(root.FullName, "vs", "VsFar", "VsFar.csproj");
        var ran = Directory.CreateDirectory(Path.Combine(root.FullName, "ran"));
        var direct = Process("dotnet", ["test", project, "--no-build"],
            new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null, [RunnerVariable] = null, [RanVariable] = ran.FullName }, Path.Combine(root.FullName, "vs"));
        Assert.AreEqual(0, direct.ExitCode, "Precondition: the tests run and pass under VSTest.\n" + Encoding.UTF8.GetString(direct.Stdout) + direct.Stderr);
        Assert.IsNotEmpty(ran.GetFiles(), "Precondition: a test app that starts leaves a mark.");
        foreach (var mark in ran.GetFiles()) mark.Delete();

        foreach (var (name, globalJson, variable) in ((string, string?, string?)[])
                 [
                     ("no-file", null, null),
                     ("no-runner", GlobalJson(null), null),
                     ("vstest", GlobalJson("VSTest"), null),
                     ("variable", GlobalJson(Platform), "VSTest"),
                 ])
        {
            // 위 폴더의 global.json도 dotnet이 읽으므로, 픽스처 밖에 둔다.
            var folder = Directory.CreateTempSubdirectory("proofmark-runner-" + name + "-");
            try
            {
                var file = Path.Combine(folder.FullName, "global.json");
                if (globalJson is not null) File.WriteAllText(file, globalJson);
                else
                {
                    for (var above = folder; above is not null; above = above.Parent)
                        Assert.IsFalse(File.Exists(Path.Combine(above.FullName, "global.json")), "Precondition: no global.json in " + above.FullName);
                }

                var run = Test(folder.FullName, new() { [RunnerVariable] = variable, [RanVariable] = ran.FullName }, "--", project, "--no-build");

                var shown = $"{name}: exit {run.ExitCode}\n{run.Stdout}{run.Stderr}";
                Assert.IsEmpty(ran.GetFiles(), "A test app started.\n" + shown);
                Assert.AreEqual(64, run.ExitCode, shown);
                Assert.AreEqual(string.Empty, run.Stdout, shown);
                Assert.Contains("VSTest", run.Stderr, shown);
                Assert.Contains(Platform, run.Stderr, shown);
                if (variable is not null) Assert.Contains(RunnerVariable, run.Stderr, "The message names the variable that decides.\n" + shown);
                else
                {
                    Assert.Contains(Path.Combine(folder.Name, "global.json"), run.Stderr, "The message names the file to change.\n" + shown);
                    Assert.Contains($"\"runner\": \"{Platform}\"", run.Stderr, "The message shows the setting to add.\n" + shown);
                }
            }
            finally
            {
                Delete(folder);
            }
        }
    }

    /// <summary>
    /// 반대 방향: global.json의 러너는 VSTest지만 DOTNET_TEST_RUNNER가 Microsoft.Testing.Platform이다. 변수가 앞서므로 dotnet test는 Microsoft.Testing.Platform으로
    /// 돌고, proofmark test도 멈추지 않고 증명한다. 멈추면 맞게 설정한 사용자가 막힌다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Variable_that_chooses_the_testing_platform_comes_before_global_json()
    {
        var folder = Directory.CreateTempSubdirectory("proofmark-runner-chosen-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "global.json"), GlobalJson("VSTest"));

            var run = Test(folder.FullName, new() { [RunnerVariable] = Platform }, "--", "--project", Path.Combine(root.FullName, "tests", "Own", "Own.csproj"), "--no-build");

            CollectionAssert.AreEqual((string[])[Own], run.Ids, run.Stdout + run.Stderr);
            Assert.AreEqual(Proven, run.Verdict(Own), run.Stdout + run.Stderr);
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, Own), run.Stdout);
            Assert.AreEqual(0, run.ExitCode, run.Stderr);
        }
        finally
        {
            Delete(folder);
        }
    }

    const string Platform = "Microsoft.Testing.Platform";

    /// <summary>.NET 11의 dotnet test가 global.json보다 먼저 보는 러너.</summary>
    const string RunnerVariable = "DOTNET_TEST_RUNNER";

    /// <summary>값은 폴더다. VsFar의 테스트 어셈블리는 불리면 어떤 테스트보다 먼저 여기에 파일 하나를 남긴다.</summary>
    const string RanVariable = "SHOP_TESTS_RAN";

    /// <summary>저장소의 global.json(SDK 버전)에서 테스트 러너만 바꾼 것. <paramref name="runner"/>가 null이면 러너를 정하지 않는다.</summary>
    static string GlobalJson(string? runner)
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "global.json")))!.AsObject();
        json.Remove("test");
        if (runner is not null) json["test"] = new JsonObject { ["runner"] = runner };
        return json.ToJsonString();
    }

    /// <summary>폴더 하나에서 proofmark test를 따로 띄운다. 작업대가 환경에 둔 세션과 결과 폴더는 지운다.</summary>
    static CliRun Test(string directory, Dictionary<string, string?> environment, params string[] args)
    {
        Dictionary<string, string?> variables = new(environment) { [SessionVariable] = null, [ResultsVariable] = null };
        var (exitCode, stdout, stderr) = CliProcess(["test", .. args], variables, directory);
        return new(exitCode, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(stdout), stderr);
    }

    static void Create(string root)
    {
        var repo = RepositoryRoot();
        File.Copy(Path.Combine(repo, "global.json"), Path.Combine(root, "global.json"));
        // VSTest 폴더는 테스트 러너를 정하지 않는다. 그러면 dotnet test가 VSTest로 돈다.
        Write(root, "vs/global.json", GlobalJson(null));

        const string Settings = """
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
            """;
        Write(root, "Directory.Build.props", $"""
            <Project>
              <PropertyGroup>
                {Settings}
                <EnableMicrosoftTestingExtensionsCodeCoverage>false</EnableMicrosoftTestingExtensionsCodeCoverage>
              </PropertyGroup>
            </Project>
            """);
        // VSTest는 MTP 확장 속성을 받지 않으므로 vs 폴더는 위의 것을 가져오지 않는다.
        Write(root, "vs/Directory.Build.props", $"""
            <Project>
              <PropertyGroup>
                {Settings}
              </PropertyGroup>
            </Project>
            """);

        var engine = $"""
            <ProjectReference Include="{Path.Combine(repo, "src", "engine", "src", "Proofmark.csproj")}" />
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "gen", "Proofmark.Generators.csproj")}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
            """;
        var middle = Path.Combine(root, "tests", "Middle", "Middle.csproj");
        var pricing = Path.Combine(root, "tests", "Pricing", "Pricing.csproj");
        Write(root, "tests/Pricing/Pricing.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <AssemblyName>Shop.Pricing</AssemblyName>
              </PropertyGroup>
            </Project>
            """);
        Write(root, "tests/Pricing/Price.cs", """
            namespace Shop.Pricing;

            public static class Price
            {
                public static int Same(int a) => a;
            }
            """);

        Write(root, "both/Both.slnx", """
            <Solution>
              <Project Path="../tests/NoOwn/NoOwn.csproj" />
              <Project Path="../tests/Own/Own.csproj" />
            </Solution>
            """);
        Write(root, "tests/Contract/Contract.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <AssemblyName>Shop.Contract</AssemblyName>
              </PropertyGroup>
              <ItemGroup>
                {engine}
                <PackageReference Include="MSTest.TestFramework" Version="4.5.3" />
              </ItemGroup>
            </Project>
            """);
        Write(root, "tests/Contract/OrderContract.cs", $$"""
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Shop.Contract;

            [TestClass]
            public class OrderContract
            {
                [TestMethod, Proposition(Id = "{{Contract}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a, a);
                });
            }
            """);
        Write(root, "tests/Middle/Middle.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <AssemblyName>Shop.Middle</AssemblyName>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="../Contract/Contract.csproj" PrivateAssets="all" />
              </ItemGroup>
            </Project>
            """);
        Write(root, "tests/Middle/Contracts.cs", """
            namespace Shop.Middle;

            public static class Contracts
            {
                public static Type Order => typeof(Shop.Contract.OrderContract);
            }
            """);

        string TestProject(string assemblyName, string settings = "", string reference = "") => $"""
            <Project Sdk="MSTest.Sdk/4.5.3">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <AssemblyName>{assemblyName}</AssemblyName>
                {settings}
              </PropertyGroup>
              <ItemGroup>
                {engine}
                {reference}
              </ItemGroup>
            </Project>
            """;
        string OneProperty(string space, string id) => $$"""
            using Proofmark;

            namespace Shop.{{space}};

            [TestClass]
            public sealed class {{space}}Properties
            {
                [TestMethod, Proposition(Id = "{{id}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a, Shop.Pricing.Price.Same(a));
                });
            }
            """;

        var pricingReference = $"""<ProjectReference Include="{pricing}" />""";
        var middleReference = $"""<ProjectReference Include="{middle}" />""" + pricingReference;
        Write(root, "tests/NoOwn/NoOwn.csproj", TestProject("Shop.NoOwn.Tests", reference: middleReference));
        Write(root, "tests/NoOwn/Plain.cs", """
            namespace Shop.NoOwn;

            [TestClass]
            public sealed class Plain
            {
                public static object? NeverCalled => Shop.Middle.Contracts.Order;

                [TestMethod]
                public void Adds() => Assert.AreEqual(2, 1 + 1);
            }
            """);
        // Own은 Middle을 참조하지 않는다. 참조하면 Own의 배포 집합에 Contract가 들어 NoOwn과 관계없이 2가 된다.
        Write(root, "tests/Own/Own.csproj", TestProject("Shop.Own.Tests", reference: pricingReference));
        Write(root, "tests/Own/OwnProperties.cs", OneProperty("Own", Own));
        Write(root, "vs/VsFar/VsFar.csproj", TestProject("Shop.VsFar.Tests", "<UseVSTest>true</UseVSTest>", pricingReference));
        Write(root, "vs/VsFar/VsFarProperties.cs", OneProperty("VsFar", VsFar));
        Write(root, "vs/VsFar/Ran.cs", $$"""
            namespace Shop.VsFar;

            public static class Ran
            {
                [System.Runtime.CompilerServices.ModuleInitializer]
                internal static void Mark()
                {
                    if (Environment.GetEnvironmentVariable("{{RanVariable}}") is { Length: > 0 } folder)
                        File.WriteAllText(Path.Combine(folder, Guid.NewGuid().ToString("N")), "");
                }
            }
            """);
    }

    static void Write(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative);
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
