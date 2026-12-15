using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Xml.Linq;

namespace Proofmark.Tests;

/// <summary>
/// 패키지 구성: 라이브러리 패키지는 Proofmark 하나이고, 엔진과 소스 생성기를 함께 담는다.
/// 엔진은 AOT와 트리밍 호환으로 빌드한다(`crit:pkg.aot-analyzers`). 패키지의 build/와 buildTransitive/의
/// Proofmark.targets가 생성된 인터셉터의 네임스페이스를 켠다(Q351, Q360).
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

    static (int ExitCode, string Log) Run(string fileName, string arguments)
    {
        var start = new ProcessStartInfo(fileName, arguments)
        {
            WorkingDirectory = RepositoryRoot(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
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
