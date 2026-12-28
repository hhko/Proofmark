using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #142: 게시한 패키지는 고칠 수 없으므로, CLI 패키지와 심볼 패키지의 파일 목록을 정해진 것과 정확히 맞춘다. 새 파일이 섞이거나 있어야 할 파일이 빠지면
/// 실패한다. 엔진이 빌드 순서를 맞추려고 참조하는 빌드 도구(Proofmark.LlmsTxt, Proofmark.Generators, StyleAnalyzers)의 산출물은 엔진을 프로젝트로
/// 참조하는 빌드로 흘러가지 않아야 한다. CLI가 그 빌드의 하나이고, 이 테스트 프로젝트처럼 저장소의 다른 프로젝트도 그렇다.
/// 진짜 dotnet pack과 dotnet build를 부른다. 빌드는 --artifacts-path로 중간 파일까지 임시 폴더에 내므로 저장소의 bin/과 obj/를 건드리지 않고, 거기 남은
/// 옛 파일이 결과에 섞이지도 않는다. 두 테스트는 그 폴더를 함께 써서 엔진을 한 번만 빌드한다. 빌드가 겹치지 않게 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class CliPackageTests
{
    const string Tools = "tools/net11.0/any/";

    static DirectoryInfo root = null!;

    static string Artifacts => Path.Combine(root.FullName, "artifacts");

    /// <summary>
    /// 임시 폴더를 링크가 풀린 경로로 쓴다. macOS의 임시 폴더는 링크인 /var 아래라, 그대로 쓰면 한 빌드에서 같은 프로젝트가 두 경로(/var/…, /private/var/…)로
    /// 보여 거쳐 온 참조(App에서 Shop을 거친 엔진)를 잃는다.
    /// </summary>
    [ClassInitialize]
    public static void CreateRoot(TestContext context) => root = new(RealPath(Directory.CreateTempSubdirectory("proofmark-cli-package-").FullName));

    [ClassCleanup]
    public static void DeleteRoot() => Delete(root);

    /// <summary>
    /// CLI 패키지에는 README(#146), CLI와 엔진의 파일, dotnet tool의 설정, NuGet의 머리 파일만 있다. README는 저장소에 커밋한 것이고 nuspec이 가리킨다. 심볼 패키지에는 그 둘의 PDB만 있다. release.yml처럼 Release로 낸다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Cli_package_holds_exactly_the_files_of_the_CLI_and_the_engine()
    {
        var output = Path.Combine(root.FullName, "packages");

        Dotnet("pack", Path.Combine(RepositoryRoot(), "src", "collab", "src", "Proofmark.Cli.csproj"), "-c", "Release", "-o", output);

        var package = Directory.GetFiles(output, "*.nupkg").Single();
        StringAssert.StartsWith(Path.GetFileName(package), "Proofmark.Cli.");
        AssertFiles(
            [
                "Proofmark.Cli.nuspec",
                "README.md",
                Tools + "DotnetToolSettings.xml",
                Tools + "Proofmark.Cli.deps.json",
                Tools + "Proofmark.Cli.dll",
                Tools + "Proofmark.Cli.pdb",
                Tools + "Proofmark.Cli.runtimeconfig.json",
                Tools + "Proofmark.dll",
                Tools + "Proofmark.pdb",
            ],
            PackageFiles(package), "The CLI package");
        using (var archive = ZipFile.OpenRead(package))
        {
            using var nuspec = archive.GetEntry("Proofmark.Cli.nuspec")!.Open();
            Assert.AreEqual("README.md", XDocument.Load(nuspec).Descendants().SingleOrDefault(e => e.Name.LocalName == "readme")?.Value, "The nuspec must name the README.");
            using var readme = new StreamReader(archive.GetEntry("README.md")!.Open());
            Assert.AreEqual(File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "collab", "src", "README.md")).ReplaceLineEndings("\n"), readme.ReadToEnd().ReplaceLineEndings("\n"));
        }

        AssertFiles(["Proofmark.Cli.nuspec", Tools + "Proofmark.Cli.pdb", Tools + "Proofmark.pdb"],
            PackageFiles(Directory.GetFiles(output, "*.snupkg").Single()), "The symbol package");
    }

    /// <summary>
    /// 엔진을 프로젝트로 참조하는 라이브러리와, 그것을 거쳐 참조하는 실행 프로젝트의 빌드 출력. 실행 파일과 설정 파일은 직접 참조뿐 아니라 거쳐 온 참조로도
    /// 흐르므로 둘 다 본다. 실행 파일(apphost)의 이름은 Windows에서만 .exe가 붙는다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Build_that_references_the_engine_project_gets_no_build_tool()
    {
        var engine = Path.Combine(RepositoryRoot(), "src", "engine", "src", "Proofmark.csproj");
        File.Copy(Path.Combine(RepositoryRoot(), "global.json"), Path.Combine(root.FullName, "global.json"), overwrite: true);
        Write("Shop/Shop.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup>
              <ItemGroup><ProjectReference Include="{engine}" /></ItemGroup>
            </Project>
            """);
        Write("Shop/Order.cs", "public static class Order { public static Proofmark.PropertyOptions Options => new(); }");
        Write("App/App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <OutputType>Exe</OutputType>
              </PropertyGroup>
              <ItemGroup><ProjectReference Include="../Shop/Shop.csproj" /></ItemGroup>
            </Project>
            """);
        Write("App/Program.cs", "System.Console.WriteLine(Order.Options);");

        Dotnet("build", Path.Combine(root.FullName, "App", "App.csproj"), "-c", "Release");

        string[] engineFiles = ["Proofmark.dll", "Proofmark.pdb"];
        AssertFiles(["Shop.deps.json", "Shop.dll", "Shop.pdb", .. engineFiles], BuildFiles("Shop"), "The output of a project that references the engine");
        AssertFiles(["App" + (OperatingSystem.IsWindows() ? ".exe" : ""), "App.deps.json", "App.dll", "App.pdb", "App.runtimeconfig.json", "Shop.dll", "Shop.pdb", .. engineFiles],
            BuildFiles("App"), "The output of a project that references the engine through another project");
    }

    static void AssertFiles(IEnumerable<string> expected, IReadOnlyCollection<string> actual, string what)
    {
        List<string> wanted = [.. expected];
        var extra = actual.Except(wanted, StringComparer.Ordinal).Order(StringComparer.Ordinal);
        var absent = wanted.Except(actual, StringComparer.Ordinal).Order(StringComparer.Ordinal);
        Assert.IsTrue(!extra.Any() && !absent.Any(), $"{what} must hold exactly the expected files. Unexpected: [{string.Join(", ", extra)}]. Absent: [{string.Join(", ", absent)}].");
        Assert.HasCount(wanted.Count, actual, what + " lists a file twice.");
    }

    /// <summary>패키지의 파일. 모든 패키지에 있는 OPC 포장(_rels/, [Content_Types].xml, package/)은 NuGet이 정하고 이름이 바뀔 수 있어 뺀다.</summary>
    static List<string> PackageFiles(string path)
    {
        using var package = ZipFile.OpenRead(path);
        return
        [
            .. package.Entries.Select(e => e.FullName)
                .Where(name => name is not ("_rels/.rels" or "[Content_Types].xml") && !name.StartsWith("package/services/metadata/core-properties/", StringComparison.Ordinal)),
        ];
    }

    /// <summary>프로젝트의 Release 빌드 출력 폴더에 있는 모든 파일의 상대 경로(/로 나눈다).</summary>
    static List<string> BuildFiles(string project)
    {
        var folder = Path.Combine(Artifacts, "bin", project, "release");
        return [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))];
    }

    static void Dotnet(string command, string project, params string[] args)
    {
        var (exitCode, stdout, stderr) = Process("dotnet", [command, project, "--artifacts-path", Artifacts, "--disable-build-servers", "-nodeReuse:false", .. args]);
        Assert.AreEqual(0, exitCode, $"dotnet {command} {project}\n{Encoding.UTF8.GetString(stdout)}\n{stderr}");
    }

    /// <summary>경로의 모든 폴더에서 링크(심볼릭 링크, junction)를 푼다. 링크가 가리키는 경로에도 링크가 있을 수 있어 그 경로부터 다시 푼다.</summary>
    internal static string RealPath(string path)
    {
        if (Path.GetDirectoryName(path) is not { } parent) return path;
        var real = Path.Combine(RealPath(parent), Path.GetFileName(path));
        return Directory.ResolveLinkTarget(real, returnFinalTarget: true) is { } target ? RealPath(target.FullName) : real;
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
