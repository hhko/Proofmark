using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Xml.Linq;

namespace Proofmark.Tests;

/// <summary>
/// 패키지 구성: 라이브러리 패키지는 Proofmark 하나이고, 엔진과 소스 생성기를 함께 담는다.
/// 엔진은 AOT와 트리밍 호환으로 빌드한다(`crit:pkg.aot-analyzers`). 패키지의 build/와 buildTransitive/의
/// Proofmark.targets가 생성된 인터셉터의 네임스페이스를 켠다(Q351, Q360). 공개 API 요약 llms.txt(`crit:pkg.llms-txt`)와
/// nuget.org가 보여 주는 README(#146)도 담는다. README의 내용은 CLI의 PackageReadmeTests가 본다.
/// </summary>
[TestClass]
public sealed class PackageTests
{
    const string EngineProject = "src/engine/src/Proofmark.csproj";

    [TestMethod]
    public void Engine_is_built_as_trimmable()
    {
        var engine = Assembly.Load("Proofmark");

        var trimmable = engine.GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(a => a.Key == "IsTrimmable")?.Value;

        Assert.AreEqual("True", trimmable, "The engine must set IsAotCompatible, which marks the assembly as trimmable.");
    }

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Package_is_one_Proofmark_package_with_the_generator_inside()
    {
        var output = Directory.CreateTempSubdirectory("proofmark-pack-");
        try
        {
            var (exitCode, log) = Run("dotnet", $"pack {EngineProject} -c Release -o \"{output.FullName}\" --disable-build-servers -nodeReuse:false");
            Assert.AreEqual(0, exitCode, log);

            var packages = output.GetFiles("*.nupkg");
            Assert.HasCount(1, packages, string.Join(", ", packages.Select(p => p.Name)));
            StringAssert.StartsWith(packages[0].Name, "Proofmark.");

            using var package = ZipFile.OpenRead(packages[0].FullName);
            var entries = package.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
            Assert.Contains("lib/net11.0/Proofmark.dll", entries);
            Assert.Contains("analyzers/dotnet/cs/Proofmark.Generators.dll", entries);

            // `crit:pkg.llms-txt`: 공개 API 요약 llms.txt는 패키지 루트에 들어가고, 저장소에 커밋한 파일과 같다(줄 끝 제외).
            Assert.Contains("llms.txt", entries);
            using (var reader = new StreamReader(package.GetEntry("llms.txt")!.Open()))
            {
                var committed = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "engine", "src", "llms.txt"));
                Assert.AreEqual(committed.ReplaceLineEndings("\n"), reader.ReadToEnd().ReplaceLineEndings("\n"));
            }

            // #146: README.md도 루트에 들어가고 커밋한 파일과 같으며, nuspec의 readme가 그것을 가리킨다. 없으면 nuget.org에 README가 보이지 않는다.
            Assert.Contains("README.md", entries);
            using (var reader = new StreamReader(package.GetEntry("README.md")!.Open()))
            {
                var committed = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "engine", "src", "README.md"));
                Assert.AreEqual(committed.ReplaceLineEndings("\n"), reader.ReadToEnd().ReplaceLineEndings("\n"));
            }

            using (var nuspec = package.GetEntry("Proofmark.nuspec")!.Open())
                Assert.AreEqual("README.md", XDocument.Load(nuspec).Descendants().SingleOrDefault(e => e.Name.LocalName == "readme")?.Value, "The nuspec must name the README.");

            // Q467: 공개 API 전체 목록(public-api.txt)은 변화를 추적하는 저장소의 파일이고, 패키지에는 넣지 않는다.
            Assert.IsEmpty(entries.Where(e => e.Contains("public-api", StringComparison.OrdinalIgnoreCase)).ToList(), "public-api.txt must not be packed.");

            // Q394: 출시하는 엔진은 internal을 어느 어셈블리에도 열지 않는다. 이름만 보는 InternalsVisibleTo가 있으면 그 이름의 사용자
            // 어셈블리가 ID를 직접 받는 internal 진입점을 불러 아무 ID에나 증거를 쓸 수 있다.
            using (var dll = new MemoryStream())
            {
                using (var stream = package.GetEntry("lib/net11.0/Proofmark.dll")!.Open()) stream.CopyTo(dll);
                dll.Position = 0;
                using var pe = new System.Reflection.PortableExecutable.PEReader(dll);
                var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
                List<string> attributes = [.. metadata.GetAssemblyDefinition().GetCustomAttributes().Select(h => AttributeType(metadata, metadata.GetCustomAttribute(h)))];
                Assert.DoesNotContain("System.Runtime.CompilerServices.InternalsVisibleToAttribute", attributes, string.Join(", ", attributes));
            }

            // 직접 참조한 프로젝트는 build/를, 다른 프로젝트를 거쳐 받은 프로젝트는 buildTransitive/를 불러온다(Q360).
            // 생성기는 전이 참조에도 붙으므로, 둘 다 인터셉터 네임스페이스를 켜야(직접 또는 build의 것을 가져와) CS9137이 나지 않는다.
            foreach (var path in (string[])["build/Proofmark.targets", "buildTransitive/Proofmark.targets"])
            {
                Assert.Contains(path, entries);
                using var reader = new StreamReader(package.GetEntry(path)!.Open());
                var text = reader.ReadToEnd();
                Assert.IsTrue(
                    text.Contains("$(InterceptorsNamespaces);" + Sample.InterceptorsNamespace, StringComparison.Ordinal)
                    || text.Contains("build/Proofmark.targets", StringComparison.Ordinal) || text.Contains(@"build\Proofmark.targets", StringComparison.Ordinal),
                    $"{path} neither enables {Sample.InterceptorsNamespace} nor imports build/Proofmark.targets:{Environment.NewLine}{text}");
            }
        }
        finally
        {
            output.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 생성기는 Prop.Check 호출을 인터셉터로 가로채고, 컴파일러는 허용한 네임스페이스의 인터셉터만 받는다. 패키지를 참조한 프로젝트는
    /// 이 targets로 그 네임스페이스를 켠다. 사용자가 이미 켠 다른 네임스페이스는 지우지 않고 덧붙인다.
    /// </summary>
    [TestMethod]
    public void Package_targets_enable_the_generated_interceptors()
    {
        var targets = XDocument.Load(Path.Combine(RepositoryRoot(), "src", "engine", "src", "build", "Proofmark.targets"));

        var values = targets.Descendants().Where(e => e.Name.LocalName == "InterceptorsNamespaces").Select(e => e.Value.Trim()).ToList();

        Assert.AreEqual("$(InterceptorsNamespaces);" + Sample.InterceptorsNamespace, values.Single());
    }

    /// <summary>
    /// Q442(#80): 분석기를 끈 빌드의 결과는 증거가 아니다. 그 빌드에서도 도는 생성기가 알아볼 수 있게, targets가 RunAnalyzers와
    /// RunAnalyzersDuringBuild를 CompilerVisibleProperty로 넘긴다(생성기는 build_property.&lt;이름&gt;으로 읽는다). 초안 밖 가정: 이 경로로 알린다.
    /// </summary>
    [TestMethod]
    public void Package_targets_show_the_analyzer_switches_to_the_generator()
    {
        var targets = XDocument.Load(Path.Combine(RepositoryRoot(), "src", "engine", "src", "build", "Proofmark.targets"));

        List<string> visible =
        [
            .. targets.Descendants().Where(e => e.Name.LocalName == "CompilerVisibleProperty")
                .SelectMany(e => ((string?)e.Attribute("Include") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
        ];

        CollectionAssert.IsSubsetOf((string[])["RunAnalyzers", "RunAnalyzersDuringBuild"], visible, string.Join(", ", visible));
    }

    /// <summary>어셈블리 특성의 형식 이름(네임스페이스 포함). 다른 어셈블리의 형식을 참조하는 특성만 이름을 읽고, 나머지는 빈 문자열이다.</summary>
    static string AttributeType(System.Reflection.Metadata.MetadataReader metadata, System.Reflection.Metadata.CustomAttribute attribute)
    {
        if (attribute.Constructor.Kind != System.Reflection.Metadata.HandleKind.MemberReference) return string.Empty;
        var parent = metadata.GetMemberReference((System.Reflection.Metadata.MemberReferenceHandle)attribute.Constructor).Parent;
        if (parent.Kind != System.Reflection.Metadata.HandleKind.TypeReference) return string.Empty;
        var type = metadata.GetTypeReference((System.Reflection.Metadata.TypeReferenceHandle)parent);
        return metadata.GetString(type.Namespace) + "." + metadata.GetString(type.Name);
    }

    static (int ExitCode, string Log) Run(string fileName, string arguments)
    {
        var start = new ProcessStartInfo(fileName, arguments)
        {
            WorkingDirectory = RepositoryRoot(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, stdout.Result + stderr);
    }

    internal static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Proofmark.slnx")))
                return dir.FullName;
        throw new InvalidOperationException("Proofmark.slnx was not found above " + AppContext.BaseDirectory);
    }
}
