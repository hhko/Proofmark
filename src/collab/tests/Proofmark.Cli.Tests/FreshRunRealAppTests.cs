using System.Text;
using System.Xml.Linq;
using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 네 테스트 도구의 진짜 앱: 패키지를 참조한 프로젝트를 <c>dotnet build</c>로 빌드한 출력이다. deps.json, 실행 파일, 프레임워크의 진입점과 확장까지 있다(<see cref="FreshApp"/>의 앱에는 없다). 임시 폴더의 솔루션 하나를 한 번 빌드한다.
/// 초안 밖 가정(테스트 에이전트): NUnit의 앱은 NUnit3TestAdapter로 도는 Microsoft.Testing.Platform 앱이다. 그 버전도 Versions.props에 둔다.
/// </summary>
[TestClass]
[DoNotParallelize]
[CICondition(ConditionMode.Include, IgnoreMessage = OnlyInCiTests.Reason)]
public sealed class FreshRunRealAppTests
{
    static DirectoryInfo root = null!;

    /// <summary>도구마다 프로젝트의 SDK와 속성, 패키지, 답을 단언하는 글.</summary>
    static readonly Dictionary<string, (string Sdk, string Properties, string Packages, string Answer)> Projects = new(StringComparer.Ordinal)
    {
        ["MSTest"] = (OwnSdk(), "<EnableMicrosoftTestingExtensionsCodeCoverage>false</EnableMicrosoftTestingExtensionsCodeCoverage>", "", "Assert.AreEqual(x + x, Numbers.Twice(x));"),
        ["xUnit"] = ("Microsoft.NET.Sdk", "", Package("xunit.v3.mtp-v2", "xunit.v3"), "Assert.Equal(x + x, Numbers.Twice(x));"),
        ["NUnit"] = ("Microsoft.NET.Sdk", "<EnableNUnitRunner>true</EnableNUnitRunner>", Package("NUnit") + Package("NUnit3TestAdapter"), "Assert.That(Numbers.Twice(x), Is.EqualTo(x + x));"),
        ["TUnit"] = ("Microsoft.NET.Sdk", "", Package("TUnit"), "await Assert.That(Numbers.Twice(x)).IsEqualTo(x + x);"),
    };

    static string Package(string id, string? versionOf = null) => $"""<PackageReference Include="{id}" Version="{TestFramework.Version(versionOf ?? id)}" />""";

    /// <summary>MSTest의 버전은 이 테스트 프로젝트가 쓰는 것이다(Versions.props).</summary>
    static string OwnSdk() => (string)XElement.Load(Path.Combine(TestApps.RepositoryRoot(), "src", "collab", "tests", "Proofmark.Cli.Tests", "Proofmark.Cli.Tests.csproj")).Attribute("Sdk")!;

    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_apps(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Harness.Deadline(Harness.SetupLimit);
        // 링크가 풀린 경로로 쓴다. macOS의 임시 폴더는 링크인 /var 아래라, 그대로 쓰면 restore가 거쳐 온 프로젝트 참조를 잃는다.
        root = new(FolderCopy.Real(Directory.CreateTempSubdirectory("proofmark-fresh-real-").FullName));
        var repo = TestApps.RepositoryRoot();
        File.Copy(Path.Combine(repo, "global.json"), Path.Combine(root.FullName, "global.json"));
        Write("Apps.slnx", "<Solution>\n" + string.Join("\n", Projects.Keys.Select(name => $"""  <Project Path="{name}/{name}.csproj" />""")) + "\n</Solution>");
        Write("Shop/Shop.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>""");
        Write("Shop/Shop.cs", TestApps.Shop);
        foreach (var (name, (sdk, properties, packages, answer)) in Projects)
        {
            var framework = TestFramework.Named(name);
            Directory.CreateDirectory(NotesOf(name));
            Directory.CreateDirectory(TemporaryOf(name));
            Write($"{name}/{name}.csproj", $"""
                <Project Sdk="{sdk}">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                    <OutputType>Exe</OutputType>
                    <AssemblyName>App.Tests</AssemblyName>
                    <Nullable>enable</Nullable>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
                    {properties}
                  </PropertyGroup>
                  <ItemGroup>
                    {packages}
                    <ProjectReference Include="../Shop/Shop.csproj" />
                    <ProjectReference Include="{Path.Combine(repo, "src", "engine", "src", "Proofmark.csproj")}" />
                    <ProjectReference Include="{Path.Combine(repo, "src", "engine", "gen", "Proofmark.Generators.csproj")}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
                  </ItemGroup>
                </Project>
                """);
            string Class(int number, string id, string body) => $"{framework.Class} public sealed class C{number} {{ {Marked(framework, id, Check(body))} }}\n";
            Write($"{name}/Props.cs", "using Proofmark;\n" + TestApps.Source(framework, Class(1, "a answer", answer) + Class(2, "b weak", "_ = Numbers.Twice(x);") + Class(3, "c endless", $"while {Wrong} {{ }} {answer}")
                + Class(4, "d exits", $"if {Wrong} Environment.FailFast(\"wrong\"); {answer}") + Class(5, "e endless for zero only", $"while (Numbers.Twice(1) == 0) {{ }} {answer}") + Class(6, "f answer", answer) + NotesCode(NotesOf(name))));
        }

        var (exitCode, stdout, stderr) = Harness.Process("dotnet", ["build", Path.Combine(root.FullName, "Apps.slnx"), "-nologo", "--disable-build-servers", "-nodeReuse:false"], workingDirectory: root.FullName);
        Assert.AreEqual(0, exitCode, "Precondition: the apps build.\n" + Encoding.UTF8.GetString(stdout) + stderr);
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        if (root is not null) Harness.Delete(root);
    }

    static string NotesOf(string name) => Path.Combine(root.FullName, "notes", name);

    static string TemporaryOf(string name) => Path.Combine(root.FullName, "temporary", name);

    static void Write(string relative, string text)
    {
        var path = Path.Combine(root.FullName, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n") + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("xUnit")]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    public void The_built_app_of_every_framework_is_judged(string name)
    {
        var folder = Path.Combine(root.FullName, name, "bin", "Debug", "net11.0");
        string[] tools = [.. Directory.EnumerateFiles(folder, "*.dll").Select(f => Path.GetFileName(f)).Where(f => f is not ("App.Tests.dll" or "Shop.dll"))];
        var plan = ClosedCode.Of(folder, tools, ["App.Tests.dll"], ["Shop.dll"], []).Properties;
        Assert.HasCount(6, plan, "Precondition: the plan has every property.");
        var output = new FreshAppFolder(folder, NotesOf(name), TemporaryOf(name));
        var before = output.Output();

        var verdicts = FreshApp.Judge(new(folder, "App.Tests", ["Shop.dll"], plan, TimeSpan.FromSeconds(5)), TemporaryOf(name));

        AssertVerdict(verdicts, "a answer", Expected.Rejected);
        AssertVerdict(verdicts, "b weak", Expected.Both(Unrejected.Passed));
        AssertVerdict(verdicts, "c endless", Expected.Both(Unrejected.Stopped));
        AssertVerdict(verdicts, "d exits", Expected.Both(Unrejected.Ended));
        AssertVerdict(verdicts, "e endless for zero only", Expected.Each(Unrejected.Stopped, null));
        AssertVerdict(verdicts, "f answer", Expected.Rejected);
        output.AssertNothingLeft();
        Assert.AreEqual(before, output.Output(), "The build output changed.");
    }
}
