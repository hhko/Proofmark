using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;

namespace Proofmark.Tests;

/// <summary>
/// 패키지 구성: 라이브러리 패키지는 Proofmark 하나이고, 엔진과 소스 생성기를 함께 담는다.
/// 엔진은 AOT와 트리밍 호환으로 빌드한다(`crit:pkg.aot-analyzers`).
/// </summary>
[TestClass]
public sealed class PackageTests
{
    const string EngineProject = "src/engine/Proofmark/Proofmark.csproj";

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
        }
        finally
        {
            output.Delete(recursive: true);
        }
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

    static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Proofmark.slnx")))
                return dir.FullName;
        throw new InvalidOperationException("Proofmark.slnx was not found above " + AppContext.BaseDirectory);
    }
}
