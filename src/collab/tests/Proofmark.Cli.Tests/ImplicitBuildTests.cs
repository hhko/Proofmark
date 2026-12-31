using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #205: Visual Studio에서 테스트를 실행하거나 디버깅을 시작하면, 그때 저절로 도는 빌드는 분석기를 건너뛴다. 다른 소스 생성기의 코드까지 보아야 아는 규칙은 분석기가 내므로
/// 그 빌드에서도 나야 한다. 나지 않으면 실패를 잃은 property가 통과로 보이고, 등록하지 못한 property는 까닭을 듣지 못한 채 실행에서 멈춘다.
/// 사용자처럼 패키지를 참조한 실제 프로젝트를 진짜 dotnet build로 빌드한다. Visual Studio가 그 빌드에 넘기는 속성(IsImplicitlyTriggeredBuild)은 명령줄로 넘긴다. Visual Studio 자체는
/// 띄우지 않으므로, Visual Studio가 다른 방법으로 분석기를 건너뛰면 이 테스트는 모른다.
/// 패키지와 빌드 결과는 모두 임시 폴더에 둔다. 저장소의 bin/과 obj/, 사용자의 NuGet 폴더는 건드리지 않는다.
/// 테스트와 구현을 다른 에이전트가 하는 규칙의 예외다: 고침이 설정 하나로 작아, 구현 에이전트가 고치기 전에 썼다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ImplicitBuildTests
{
    const string Version = "0.0.0-implicit";

    static DirectoryInfo root = null!;

    /// <summary>엔진의 패키지를 한 번만 만든다. 테스트마다 제 프로젝트가 그것을 참조한다.</summary>
    [ClassInitialize]
    public static void Pack(TestContext context)
    {
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-implicit-");
        var (exitCode, output) = Dotnet("pack", Path.Combine(RepositoryRoot(), "src", "engine", "src", "Proofmark.csproj"), "-c", "Release", "--artifacts-path", Path.Combine(root.FullName, "artifacts"),
            "-o", Path.Combine(root.FullName, "feed"), "-p:MinVerVersionOverride=" + Version);
        Assert.AreEqual(0, exitCode, output);
        File.Copy(Path.Combine(RepositoryRoot(), "global.json"), Path.Combine(root.FullName, "global.json"));
        Write("NuGet.config", """<configuration><packageSources><clear /><add key="local" value="feed" /></packageSources></configuration>""");
    }

    [ClassCleanup]
    public static void DeleteRoot() => Delete(root);

    /// <summary>사용자가 아무것도 정하지 않은 프로젝트. 완성된 코드를 보아야 아는 두 잘못이 그 빌드에서도 까닭과 함께 빌드를 멈춘다.</summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Build_that_Visual_Studio_starts_to_run_tests_still_checks_the_whole_code()
    {
        var (exitCode, output) = Build(Create("Checked"), implicitly: true);

        AssertStopped(exitCode, output);
    }

    /// <summary>
    /// 사용자가 그 빌드에서 분석기를 건너뛰라고 프로젝트에 적었으면 따른다. 건너뛴 것은 다음 보통 빌드가 알린다. 소스가 그대로여도 SDK가 다시 컴파일한다.
    /// proofmark test는 보통 빌드를 쓰므로, 건너뛴 빌드의 결과가 증거가 되지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Project_that_asks_to_skip_analyzers_in_that_build_is_obeyed_until_the_next_ordinary_build()
    {
        var project = Create("Skipped", "<OptimizeImplicitlyTriggeredBuild>true</OptimizeImplicitlyTriggeredBuild>");

        var (skipped, output) = Build(project, implicitly: true);

        Assert.AreEqual(0, skipped, output);
        Assert.DoesNotContain("PMG0", output);

        var (exitCode, ordinary) = Build(project, implicitly: false);

        AssertStopped(exitCode, ordinary);
    }

    static void AssertStopped(int exitCode, string output)
    {
        Assert.AreEqual(1, exitCode, output);
        StringAssert.Contains(output, "error PMG009", "The body of Dropped drops a task, which only the whole code shows.");
        StringAssert.Contains(output, "error PMG013", "Late is not registered, so the build must stop with the reason.");
    }

    /// <summary>
    /// 규칙을 어긴 property 둘을 담은 라이브러리. 사용자 소스만 보는 생성기는 어느 쪽도 알리지 못한다. Dropped가 부르는 Save는 JSON 생성기가 쓰는 AmountJson.Default까지 보아야
    /// Task를 돌려주는 쪽임을 안다. Late는 인자가 dynamic이라 가로챌 수 없다.
    /// </summary>
    static string Create(string name, string setting = "")
    {
        Write(name + "/Shop.Tests.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <RestorePackagesPath>../packages</RestorePackagesPath>
                {setting}
              </PropertyGroup>
              <ItemGroup><PackageReference Include="Proofmark" Version="{Version}" /></ItemGroup>
            </Project>
            """);
        Write(name + "/OrderProperties.cs", """
            using System.Text.Json;
            using System.Text.Json.Serialization;
            using System.Text.Json.Serialization.Metadata;
            using Proofmark;

            namespace Shop.Tests;

            public sealed record Amount(int Value);

            [JsonSerializable(typeof(Amount))]
            internal partial class AmountJson : JsonSerializerContext;

            public class OrderProperties
            {
                static void Save(Amount amount, JsonSerializerOptions options) => JsonSerializer.Serialize(Stream.Null, amount, options);

                static Task Save(Amount amount, JsonTypeInfo<Amount> type) => JsonSerializer.SerializeAsync(Stream.Null, amount, type);

                [Proposition]
                public void Dropped() => Prop.Check(d => Save(new Amount(d.Draw(Gen.Int(1, 100))), AmountJson.Default.Amount));

                [Proposition]
                public async Task Late()
                {
                    dynamic body = (Func<Drawer, CancellationToken, Task>)((d, cancellationToken) => Task.CompletedTask);
                    await Prop.CheckAsync(body);
                }
            }
            """);
        return Path.Combine(root.FullName, name, "Shop.Tests.csproj");
    }

    static (int ExitCode, string Output) Build(string project, bool implicitly) => Dotnet("build", project, implicitly ? ["-p:IsImplicitlyTriggeredBuild=true"] : []);

    static (int ExitCode, string Output) Dotnet(string command, string project, params string[] args)
    {
        var (exitCode, stdout, stderr) = Process("dotnet", [command, project, "--disable-build-servers", "-nodeReuse:false", .. args]);
        return (exitCode, $"dotnet {command} {string.Join(' ', args)}\n{Encoding.UTF8.GetString(stdout)}\n{stderr}");
    }

    static void Write(string relative, string text)
    {
        var path = Path.Combine(root.FullName, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text + "\n");
    }

    static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Proofmark.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Proofmark.slnx was not found above " + AppContext.BaseDirectory);
    }
}
