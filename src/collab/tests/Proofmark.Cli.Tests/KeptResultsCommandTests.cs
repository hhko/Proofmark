using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 한 세션의 결과를 잃지 않는다(#187)를 실제 솔루션과 실제 <c>dotnet test</c>로 본다. 판정의 세부는 <see cref="KeptResultsTests"/>가 본다.
/// 임시 폴더의 솔루션 하나를 한 번 빌드하고, 테스트마다 환경 변수로 테스트 코드의 행동만 바꿔 <c>--no-build</c>로 돌린다.
/// <list type="bullet">
/// <item>tests/Api와 tests/Web: 어셈블리 이름이 같은(Shop.Tests) 두 MSTest 프로젝트.</item>
/// <item>tests/Contract: 계약 테스트의 기반 클래스를 둔 라이브러리. Web의 두 픽스처가 이어받으므로 한 프로세스에서 같은 property가 두 번 돈다.</item>
/// <item>tests/Multi: 대상 프레임워크가 net11.0과 net11.0-windows인 프로젝트. net11.0-windows는 Windows에서만 돌므로 다른 OS에서는 하나다.</item>
/// </list>
/// 재시도는 MSTest SDK의 확장(EnableMicrosoftTestingExtensionsRetry)이다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class KeptResultsCommandTests
{
    const string Api = "Shop.Api.Total";
    const string Web = "Shop.Web.Total";
    const string Contract = "Shop.Contract.Total";
    const string Both = "Shop.Multi.Both";
    const string OnlyNet = "Shop.Multi.OnlyNet";
    const string OnlyWindows = "Shop.Multi.OnlyWindows";

    /// <summary>테스트 코드가 읽는 환경 변수: stub이면 모든 property가 반증된다.</summary>
    const string StubVariable = "SHOP_STUB";

    /// <summary>값은 파일 경로다. 그 파일이 없으면 만들고, 그 프로세스에서는 Web의 property가 실패한다.</summary>
    const string FailOnceVariable = "SHOP_FAIL_ONCE";

    /// <summary>값은 파일 경로다. 그 파일이 없으면 만들고, 그 프로세스에서는 Web의 보통 테스트가 실패한다.</summary>
    const string PlainFailsOnceVariable = "SHOP_PLAIN_FAILS_ONCE";

    /// <summary>값이 있으면 계약 테스트를 두 번째로 도는 픽스처가 사례를 도는 중에 프로세스를 끝낸다.</summary>
    const string CrashVariable = "SHOP_CRASH";

    static DirectoryInfo root = null!;

    static string Project(string name) => Path.Combine(root.FullName, "tests", name);

    /// <summary>솔루션을 빌드하고 모든 property의 red를 기록한다. 솔루션의 red는 솔루션 폴더에, Multi만 돌린 red는 Multi에 둔다.</summary>
    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_solution_and_record_the_reds(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        root = Directory.CreateTempSubdirectory("proofmark-kept-");
        Create(root.FullName);
        var stub = new Dictionary<string, string?> { [StubVariable] = "1" };

        // 프로젝트마다 따로 돌려 기록을 모은다. 솔루션을 한 번에 돌리면 이름이 같은 어셈블리의 결과가 서로를 덮는 것까지 함께 보게 된다.
        foreach (var project in (string[])["Api", "Web", "Multi"])
        {
            var red = Test(stub, "--record", "--", "--project", Project(project));
            Assert.AreEqual(1, red.ExitCode, red.Stdout + red.Stderr);
            var records = Path.Combine(Project(project), ".proofmark", "red");
            Assert.IsTrue(Directory.Exists(records), "Precondition: the reds are recorded.\n" + red.Stdout + red.Stderr);
            Directory.CreateDirectory(Path.Combine(root.FullName, ".proofmark", "red"));
            foreach (var record in Directory.GetFiles(records)) File.Copy(record, Path.Combine(root.FullName, ".proofmark", "red", Path.GetFileName(record)));
        }
    }

    [ClassCleanup]
    public static void Delete_the_solution()
    {
        if (root is not null) Delete(root);
    }

    /// <summary>솔루션 폴더에서 proofmark test를 따로 띄운다. 작업대가 환경에 둔 세션과 결과 폴더는 지운다.</summary>
    static CliRun Test(Dictionary<string, string?> environment, params string[] args)
    {
        Dictionary<string, string?> variables = new(environment) { [SessionVariable] = null, [ResultsVariable] = null };
        var (exitCode, stdout, stderr) = CliProcess(["test", .. args], variables, root.FullName);
        return new(exitCode, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(stdout), stderr);
    }

    static string[] MultiIds => OperatingSystem.IsWindows() ? [Both, OnlyNet, OnlyWindows] : [Both, OnlyNet];

    /// <summary>
    /// 이름이 같은 두 어셈블리와 대상 프레임워크 둘이 한 솔루션에서 함께 돈다(dotnet test는 동시에 돌린다). 모두 통과하면 모두 증명됨이고 0이다.
    /// 지금은 나중에 쓴 목록만 남아 property가 리포트에서 빠진다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Solution_with_two_assemblies_of_one_name_is_proven_as_a_whole()
    {
        var run = Test([], "--", "--no-build");

        CollectionAssert.AreEqual(((string[])[Api, Web, Contract, .. MultiIds]).Order(StringComparer.Ordinal).ToList(), run.Ids, run.Stdout + run.Stderr);
        foreach (var id in run.Ids) Assert.AreEqual(Proven, run.Verdict(id), run.Stdout + run.Stderr);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 필터가 Web과 Multi의 테스트를 모두 거른다. 불러온 어셈블리이므로 그 property는 not-run이고 2다. Api는 증명됨이다. 계약 라이브러리는 그 안의 코드가
    /// 하나도 돌지 않아 모듈 초기화도 돌지 않는다(실측). 그래서 그 property는 리포트에 없어도 되지만, 있으면 not-run이다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Assembly_left_empty_by_a_filter_is_not_run()
    {
        var run = Test([], "--", "--no-build", "--filter", "FullyQualifiedName~ApiProperties");

        CollectionAssert.AreEqual(((string[])[Api, Web, .. MultiIds]).Order(StringComparer.Ordinal).ToList(), run.Ids.Where(id => id != Contract).ToList(), run.Stdout + run.Stderr);
        foreach (var id in run.Ids) Assert.AreEqual(id == Api ? Proven : NotRun, run.Verdict(id), run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    }

    /// <summary>대상 프레임워크 둘을 함께 돌린다. 공용 property와 한쪽에만 있는 property가 모두 리포트에 있고 증명됨이다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Project_with_two_target_frameworks_is_proven()
    {
        var run = Test([], "--", "--project", Project("Multi"), "--no-build");

        CollectionAssert.AreEqual(MultiIds, run.Ids, run.Stdout + run.Stderr);
        foreach (var id in run.Ids) Assert.AreEqual(Proven, run.Verdict(id), run.Stdout + run.Stderr);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// --retry-failed-tests는 새 프로세스를 띄운다. 첫 프로세스에서 실패하고 둘째에서 통과한 property는 실패다. dotnet test 자신은 0으로 끝난다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Property_that_passes_on_a_retry_is_failed()
    {
        var marker = Path.Combine(root.FullName, "property-failed-once");
        var run = Test(new() { [FailOnceVariable] = marker }, "--", "--project", Project("Web"), "--no-build", "--retry-failed-tests", "2");

        Assert.IsTrue(File.Exists(marker), "Precondition: the property failed in the first process.\n" + run.Stderr);
        Assert.DoesNotContain("dotnet test exited with", run.Stderr, "Precondition: the retry passed.");
        Assert.AreEqual("failed", run.Verdict(Web), run.Stdout + run.Stderr);
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 막지 말아야 할 이웃: property가 아닌 테스트가 한 번 실패해 다시 돌았다. 다시 도는 프로세스는 어셈블리를 불러오지만 property를 돌지 않는다. 첫
    /// 프로세스에서 통과한 property는 증명됨이고 0이다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Retry_of_a_plain_test_keeps_the_properties_proven()
    {
        var marker = Path.Combine(root.FullName, "plain-failed-once");
        var run = Test(new() { [PlainFailsOnceVariable] = marker }, "--", "--project", Project("Web"), "--no-build", "--retry-failed-tests", "2");

        Assert.IsTrue(File.Exists(marker), "Precondition: the plain test failed in the first process.\n" + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(Web), run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(Contract), run.Stdout + run.Stderr);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 계약 테스트를 두 픽스처가 이어받아 같은 property가 두 번 돈다. 첫 픽스처는 통과하고, 둘째가 도는 중에 프로세스가 끝난다(Environment.Exit(0)).
    /// 첫 통과가 그 property를 증명하지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Process_that_exits_during_the_second_fixture_does_not_prove_the_property()
    {
        var run = Test(new() { [CrashVariable] = "1" }, "--", "--project", Project("Web"), "--no-build");

        Assert.AreEqual(NotRun, run.Verdict(Contract), run.Stdout + run.Stderr);
        Assert.AreNotEqual(0, run.ExitCode, run.Stderr);
    }

    static void Create(string root)
    {
        var repo = RepositoryRoot();
        File.Copy(Path.Combine(repo, "global.json"), Path.Combine(root, "global.json"));
        Write(root, "Shop.slnx", """
            <Solution>
              <Project Path="tests/Api/Api.csproj" />
              <Project Path="tests/Web/Web.csproj" />
              <Project Path="tests/Multi/Multi.csproj" />
              <Project Path="tests/Contract/Contract.csproj" />
            </Solution>
            """);
        Write(root, "Directory.Build.props", """
            <Project>
              <PropertyGroup>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
                <EnableMicrosoftTestingExtensionsRetry>true</EnableMicrosoftTestingExtensionsRetry>
                <EnableMicrosoftTestingExtensionsCodeCoverage>false</EnableMicrosoftTestingExtensionsCodeCoverage>
              </PropertyGroup>
            </Project>
            """);

        var engine = $"""
            <ProjectReference Include="{Path.Combine(repo, "src", "engine", "src", "Proofmark.csproj")}" />
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "gen", "Proofmark.Generators.csproj")}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
            """;
        string TestProject(string frameworks, string assemblyName, string reference = "") => $"""
            <Project Sdk="MSTest.Sdk/4.5.3">
              <PropertyGroup>
                {frameworks}
                <AssemblyName>{assemblyName}</AssemblyName>
              </PropertyGroup>
              <ItemGroup>
                {engine}
                {reference}
                <Compile Include="../Order.cs" />
              </ItemGroup>
            </Project>
            """;

        Write(root, "tests/Order.cs", $$"""
            namespace Shop;

            public static class Order
            {
                public static int Add(int a, int b) => Environment.GetEnvironmentVariable("{{StubVariable}}") is null ? a + b : 0;
            }
            """);
        Write(root, "tests/Api/Api.csproj", TestProject("<TargetFramework>net11.0</TargetFramework>", "Shop.Tests"));
        Write(root, "tests/Api/ApiProperties.cs", $$"""
            using Proofmark;

            namespace Shop.Api;

            [TestClass]
            public sealed class ApiProperties
            {
                [TestMethod, Proposition(Id = "{{Api}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Order.Add(a, 1));
                });
            }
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
                static OrderContract? first;

                [TestMethod, Proposition(Id = "{{Contract}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    first ??= this;
                    if (first != this && Environment.GetEnvironmentVariable("{{CrashVariable}}") is not null) Environment.Exit(0);
                    Assert.AreEqual(a, Environment.GetEnvironmentVariable("{{StubVariable}}") is null ? a : 0);
                });
            }
            """);
        Write(root, "tests/Web/Web.csproj", TestProject("<TargetFramework>net11.0</TargetFramework>", "Shop.Tests",
            """<ProjectReference Include="../Contract/Contract.csproj" />"""));
        Write(root, "tests/Web/WebProperties.cs", $$"""
            using Proofmark;

            namespace Shop.Web;

            [TestClass]
            public sealed class WebProperties
            {
                static readonly bool Fails = FirstTime("{{FailOnceVariable}}");

                static bool FirstTime(string variable)
                {
                    if (Environment.GetEnvironmentVariable(variable) is not { } marker || File.Exists(marker)) return false;
                    File.WriteAllText(marker, "");
                    return true;
                }

                [TestMethod, Proposition(Id = "{{Web}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Fails ? -1 : Order.Add(a, 1));
                });

                [TestMethod]
                public void Plain() => Assert.IsFalse(FirstTime("{{PlainFailsOnceVariable}}"));
            }

            [TestClass]
            public sealed class RetailOrders : Shop.Contract.OrderContract;

            [TestClass]
            public sealed class WholesaleOrders : Shop.Contract.OrderContract;
            """);
        Write(root, "tests/Multi/Multi.csproj", TestProject(
            OperatingSystem.IsWindows() ? "<TargetFrameworks>net11.0;net11.0-windows</TargetFrameworks>" : "<TargetFrameworks>net11.0</TargetFrameworks>", "Shop.Multi.Tests"));
        Write(root, "tests/Multi/MultiProperties.cs", $$"""
            using Proofmark;

            namespace Shop.Multi;

            [TestClass]
            public sealed class MultiProperties
            {
                [TestMethod, Proposition(Id = "{{Both}}")]
                public void Shared() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Order.Add(a, 1));
                });

            #if WINDOWS
                [TestMethod, Proposition(Id = "{{OnlyWindows}}")]
            #else
                [TestMethod, Proposition(Id = "{{OnlyNet}}")]
            #endif
                public void Alone() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 2, Order.Add(a, 2));
                });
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
