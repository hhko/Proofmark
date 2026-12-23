using System.Text;
using System.Text.Json.Nodes;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 빌드가 배포한 라이브러리(Q516)를 비켜 가는 실행을 실제 <c>dotnet test</c>로 본다. 임시 폴더의 솔루션 하나를 한 번 빌드한다.
/// <list type="bullet">
/// <item>tests/Contract: property가 있는 라이브러리. tests/Middle은 property가 없고 Contract를 PrivateAssets="all"로 참조하므로, Middle을 참조하는 프로젝트의
/// 컴파일은 Contract를 보지 못하지만 빌드는 Shop.Contract.dll을 출력 폴더와 deps.json에 싣는다.</item>
/// <item>tests/NoOwn: 엔진과 생성기를 쓰지만 제 property가 없는 MTP 테스트 프로젝트. Middle을 참조한다. tests/Own: property가 하나 있는 MTP 프로젝트.
/// both/Both.slnx는 둘을 함께 돌린다.</item>
/// <item>vs/VsFar: VSTest(UseVSTest)로 도는 프로젝트. property가 하나 있고 Middle을 참조한다. vs의 global.json은 테스트 러너를 정하지 않는다.</item>
/// <item>tests/Pricing: 제품(Shop.Pricing). Own과 VsFar의 property가 이것을 불러 엔진 stub 둘을 모두 거부하므로 한 번의 proofmark test로 증명된다.
/// Own은 Middle을 참조하지 않으므로 Pricing은 Contract를 싣지 않는다.</item>
/// </list>
/// 두 경우 모두 Contract의 property를 아무도 돌리지 않았으므로 not-run이고 2여야 한다.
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
    /// VSTest에서는 진입 어셈블리가 testhost이므로 테스트 어셈블리는 진입이 아니다. 배포된 파일 하나를 열지 못하면(다른 프로세스가 독점으로 열어 둠) 엔진은
    /// 배포 집합을 모른다고 정하지만, 그 표시는 진입 어셈블리에만 붙으므로 아무 목록에도 남지 않는다. 그래서 Contract가 리포트에서 조용히 빠지고 0이다.
    /// 같은 실행을 잠그지 않고 돌리면 Contract는 not-run이고 2다. 판정이 다른 프로세스의 파일 잠금에 따라 바뀌면 안 된다. 2여야 한다.
    /// Windows 전용: 독점 잠금(FileShare.None)이 다른 프로세스의 읽기를 막는 것은 Windows에서만 확인했다.
    /// </summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Deployed_file_that_cannot_be_opened_under_vstest_does_not_end_with_zero()
    {
        var folder = Path.Combine(root.FullName, "vs");
        var deployed = Path.Combine(folder, "VsFar", "bin", "Debug", "net11.0", "Shop.Contract.dll");
        Assert.IsTrue(File.Exists(deployed), "Precondition: the build deploys Shop.Contract.dll.");

        CliRun run;
        using (new FileStream(deployed, FileMode.Open, FileAccess.Read, FileShare.None))
            run = Test(folder, [], "--", Path.Combine(folder, "VsFar", "VsFar.csproj"), "--no-build");

        Assert.AreEqual(Proven, run.Verdict(VsFar), run.Stdout + run.Stderr);
        Assert.AreEqual((2, 2), RejectionTests.Counts(run, VsFar), run.Stdout);
        Assert.AreNotEqual(0, run.ExitCode, run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stdout + run.Stderr);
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
        var sdkOnly = JsonNode.Parse(File.ReadAllText(Path.Combine(repo, "global.json")))!.AsObject();
        sdkOnly.Remove("test");
        Write(root, "vs/global.json", sdkOnly.ToJsonString());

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
        string OneProperty(string space, string id, string used) => $$"""
            using Proofmark;

            namespace Shop.{{space}};

            [TestClass]
            public sealed class {{space}}Properties
            {
                public static object? NeverCalled => {{used}};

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
        Write(root, "tests/Own/OwnProperties.cs", OneProperty("Own", Own, "null"));
        Write(root, "vs/VsFar/VsFar.csproj", TestProject("Shop.VsFar.Tests", "<UseVSTest>true</UseVSTest>", middleReference));
        Write(root, "vs/VsFar/VsFarProperties.cs", OneProperty("VsFar", VsFar, "Shop.Middle.Contracts.Order"));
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
