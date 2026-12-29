using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 사용자가 받는 CLI는 Release 빌드다(release.yml의 dotnet pack -c Release). 작업대와 측정 장비만 쓰는 테스트 진입점(HarnessEntry)은 Debug에서만
/// InternalsVisibleTo로 열린다(Q507 수정). 그래서 Release 빌드가 internal을 어느 어셈블리에도 열지 않는지, 그리고 그 빌드로도 proofmark test가 사람이 쓴
/// stub이나 red 단계 없이 구현을 한 번 돌려 엔진 stub 둘을 모두 거부하고 증명하는지(0) 실제 빌드와 실제 dotnet test로 본다. 작업대의 다른 테스트는 모두 Debug 빌드를 쓰므로 이것만 Release를 본다.
/// 초안 밖 가정: Release 빌드는 임시 폴더(--artifacts-path)에 만든다. 저장소의 bin/obj는 바꾸지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class PackagedCliTests
{
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Release_build_opens_no_internals_and_proofmark_test_proves_with_it()
    {
        using var limit = Deadline(SetupLimit);
        var artifacts = Directory.CreateTempSubdirectory("proofmark-release-");
        var root = Directory.CreateTempSubdirectory("proofmark-release-repo-");
        try
        {
            var cliProject = Path.Combine(RepositoryRoot(), "src", "collab", "src", "Proofmark.Cli.csproj");
            var (built, buildOut, buildErr) = Process("dotnet", ["build", "-c", "Release", "--artifacts-path", artifacts.FullName, cliProject, "-v", "q"], Clean());
            Assert.AreEqual(0, built, "Precondition: the Release build succeeds.\n" + Encoding.UTF8.GetString(buildOut) + buildErr);
            var cli = Path.Combine(artifacts.FullName, "bin", "Proofmark.Cli", "release", "Proofmark.Cli.dll");
            Assert.IsTrue(File.Exists(cli), cli);

            var opened = InternalsOpenedTo(cli);
            Assert.IsEmpty(opened, "The Release build of the CLI opens its internals (HarnessEntry proves unsealed sessions) to: " + string.Join(", ", opened));

            var tests = TestCommandTests.Repository.Create(root.FullName);
            var green = Released(cli, root.FullName, "test", "--", "--project", tests);

            foreach (var id in green.Ids)
            {
                Assert.AreEqual(Proven, green.Verdict(id), "The Release CLI makes the engine stubs itself; one run of the implementation proves.\n" + green.Stdout + green.Stderr);
                Assert.AreEqual((2, 2), RejectionTests.Counts(green, id), green.Stdout);
            }

            Assert.HasCount(2, green.Ids, green.Stdout);
            Assert.AreEqual(0, green.ExitCode, "The packaged CLI must prove through proofmark test.\n" + green.Stderr);
        }
        finally
        {
            Delete(root);
            Delete(artifacts);
        }
    }

    static CliRun Released(string cli, string workingDirectory, params string[] args)
    {
        var (exitCode, stdout, stderr) = Process("dotnet", ["exec", cli, .. args], Clean(), workingDirectory);
        return new(exitCode, Encoding.UTF8.GetString(stdout), stderr);
    }

    static Dictionary<string, string?> Clean() => new() { [SessionVariable] = null, [ResultsVariable] = null };

    /// <summary>어셈블리를 불러오지 않고 InternalsVisibleTo가 연 어셈블리 이름들을 읽는다.</summary>
    static List<string> InternalsOpenedTo(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var reader = pe.GetMetadataReader();
        List<string> names = [];
        foreach (var handle in reader.GetAssemblyDefinition().GetCustomAttributes())
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference) continue;
            var constructor = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
            if (constructor.Parent.Kind != HandleKind.TypeReference) continue;
            if (reader.GetString(reader.GetTypeReference((TypeReferenceHandle)constructor.Parent).Name) != "InternalsVisibleToAttribute") continue;
            var value = reader.GetBlobReader(attribute.Value);
            value.ReadUInt16();
            names.Add(value.ReadSerializedString() ?? "(null)");
        }

        return names;
    }

    static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Proofmark.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Proofmark.slnx was not found above " + AppContext.BaseDirectory);
    }
}
