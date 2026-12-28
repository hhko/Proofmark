using System.Globalization;
using System.Text;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 도중에 끊긴 proofmark test가 남긴 stub의 임시 폴더(<c>proofmark-stubs-*</c>)는 다음 명령이 지우고, 임자가 살아 있는 것은 지우지 않는다(#226). 살아 있는 것을 지우면 함께 도는 다른 명령이 결과를 잃는다.
/// 프로세스 번호로는 임자가 살아 있는지 알 수 없는 때가 있다: 임시 폴더를 함께 쓰는 다른 컨테이너의 임자는 여기서 보면 없는 번호다. 여기서는 아무도 쓰지 않는 번호를 적고, 이 테스트가 살아 있는 임자처럼
/// <c>owner</c> 파일을 열어 쥐고 있는다. 진짜 명령이 그렇게 쥐는지는 <see cref="EngineStubAppTests.Running_command_holds_its_owner_file"/>가 본다.
/// 치우는 일은 dotnet test보다 먼저이므로, 없는 프로젝트를 주어 바로 끝낸다. 이 컴퓨터에서 도는 다른 명령과 얽히지 않게 임시 폴더를 따로 준다.
/// </summary>
[TestClass]
public sealed class AbandonedStubFolderTests
{
    /// <summary>어느 운영체제에도 없는 프로세스 번호.</summary>
    const int Unknown = int.MaxValue;

    /// <summary>
    /// 임자가 쥔 폴더와 그 명령의 결과 폴더는 그대로이고, 아무도 쥐지 않은 것은 둘 다 없어진다. 임자는 아무도 열지 못하게 쥔다(<see cref="FileShare.None"/>). 읽는 것을 허락하고 쥐면 Unix에서는 읽어
    /// 보는 쪽이 막히지 않아 쥔 줄 모른다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Folder_that_a_living_owner_holds_is_kept_although_its_process_number_is_unknown()
    {
        var root = Directory.CreateTempSubdirectory("pm-owner-");
        try
        {
            Common(root.FullName);
            var temporary = Directory.CreateDirectory(Path.Combine(root.FullName, "t")).FullName;
            var (living, dead) = (Leave(temporary), Leave(temporary));
            CliRun run;
            using (new FileStream(Path.Combine(living[0], "owner"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var (exitCode, stdout, stderr) = CliProcess(["test", "--", "--project", Path.Combine(root.FullName, "None.Tests")],
                    new Dictionary<string, string?> { ["TMPDIR"] = temporary, ["TMP"] = temporary, ["TEMP"] = temporary, [SessionVariable] = null, [ResultsVariable] = null }, root.FullName);
                run = new(exitCode, Encoding.UTF8.GetString(stdout), stderr);
            }

            Assert.Contains("proofmark: session ", run.Stderr, "Precondition: the command got as far as running the tests.");
            foreach (var folder in dead) Assert.IsFalse(Directory.Exists(folder), $"Nobody holds {folder}, so its owner is dead.\n{run.Stderr}");
            foreach (var folder in living) Assert.IsTrue(File.Exists(Path.Combine(folder, "kept.txt")), $"The owner of {folder} is alive.\n{run.Stderr}");
            Assert.IsTrue(File.Exists(Path.Combine(living[0], "owner")), run.Stderr);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>명령 하나가 도는 동안의 stub 폴더와 결과 폴더. 나만 볼 수 있어야 도구가 제 것으로 본다.</summary>
    static string[] Leave(string temporary)
    {
        var session = Guid.NewGuid().ToString("N");
        string[] folders = [Path.Combine(temporary, "proofmark-stubs-" + session), Path.Combine(temporary, "proofmark-" + session)];
        foreach (var folder in folders)
        {
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(folder);
            else Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.WriteAllText(Path.Combine(folder, "kept.txt"), "kept");
        }

        File.WriteAllText(Path.Combine(folders[0], "owner"), string.Create(CultureInfo.InvariantCulture, $"{Unknown}\n{DateTime.UtcNow.AddMinutes(-1).Ticks}"));
        return folders;
    }
}
