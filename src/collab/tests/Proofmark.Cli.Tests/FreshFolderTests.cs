using System.Diagnostics;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 앞의 판정이 남긴 임시 폴더(#246). 지울 수 있으면 다음 판정이 지우고, 지우지 못하는 것은 기다리지 않고 지나간다.
/// 임시 폴더는 여럿이 함께 쓸 수 있다. 다른 사용자가 버려 몇 번을 해 봐도 지우지 못하는 것이 있고, 이름이 비슷한 남의 것도 있다.
/// </summary>
[TestClass]
public sealed class FreshFolderTests
{
    /// <summary>남은 폴더의 수. 하나마다 25밀리초만 기다려도 <see cref="Limit"/>을 넘는다.</summary>
    const int Leftovers = 200;

    /// <summary>기다리지 않고 모두 지나가는 데 주는 한도. 값은 가설이다. 기다리지 않는 구현이 느린 컴퓨터에서 넘기면 다시 본다.</summary>
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    [TestMethod]
    public void Leftovers_that_cannot_be_deleted_do_not_hold_up_the_next_judgment()
    {
        if (!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess) Assert.Inconclusive("root deletes files whatever their permissions, so no folder can be made undeletable.");
        var temporary = Directory.CreateTempSubdirectory("proofmark-leftovers-").FullName;
        List<Action> releases = [];
        try
        {
            for (var one = 0; one < Leftovers; one++) releases.Add(Undeletable(Path.Combine(temporary, Name(one))));
            Assert.Throws<Exception>(() => Directory.Delete(Path.Combine(temporary, Name(0)), recursive: true), "Precondition: a leftover cannot be deleted.");

            var clock = Stopwatch.StartNew();
            using (new FreshFolder(temporary))
            {
                Assert.IsLessThan(Limit, clock.Elapsed, "The judgment waited for leftovers that cannot be deleted.");
            }

            Assert.IsLessThan(Limit, clock.Elapsed, "The judgment waited at its end for leftovers that cannot be deleted.");
            Assert.HasCount(Leftovers, Directory.GetFileSystemEntries(temporary), "The judgment cleared what it made itself, and only the leftovers are there.");
            Release();
            Assert.IsTrue(SpinWait.SpinUntil(IsCleared, Limit), "The leftovers that can be deleted now are not gone.");
        }
        finally
        {
            Release();
            Directory.Delete(temporary, recursive: true);
        }

        void Release()
        {
            foreach (var release in releases) release();
            releases.Clear();
        }

        // 막 닫은 파일은 백신이 잠시 붙잡을 수 있다. 그러면 그다음 판정이 지운다.
        bool IsCleared()
        {
            new FreshFolder(temporary).Dispose();
            return Directory.GetFileSystemEntries(temporary).Length == 0;
        }
    }

    [TestMethod]
    public void Only_what_a_judgment_left_is_cleared()
    {
        var temporary = Directory.CreateTempSubdirectory("proofmark-leftovers-").FullName;
        try
        {
            string[] folders = ["proofmark-fresh-", "proofmark-fresh-aB3xYz", "proofmark-fresh-real-aB3xYz", "proofmark-fresh-ABCDEF0123456789", Name(1) + "0"], files = ["draft.writing", Name(2)];
            foreach (var folder in folders) Directory.CreateDirectory(Path.Combine(temporary, folder));
            foreach (var file in files) File.WriteAllText(Path.Combine(temporary, file), "");
            Directory.CreateDirectory(Path.Combine(temporary, Name(3)));

            new FreshFolder(temporary).Dispose();

            string[] left = [.. Directory.GetFileSystemEntries(temporary).Select(static entry => Path.GetFileName(entry)).Order(StringComparer.Ordinal)];
            Assert.AreEqual(string.Join('\n', folders.Concat(files).Order(StringComparer.Ordinal)), string.Join('\n', left));
        }
        finally
        {
            Directory.Delete(temporary, recursive: true);
        }
    }

    /// <summary>판정이 짓는 꼴의 이름.</summary>
    static string Name(int one) => $"proofmark-fresh-{one:x16}";

    /// <summary>지우지 못하는 폴더를 만들고, 지울 수 있게 되돌리는 일을 돌려준다. Windows에서는 안의 파일을 열어 두고, 다른 곳에서는 폴더에 쓰지 못하게 한다.</summary>
    static Action Undeletable(string folder)
    {
        Directory.CreateDirectory(folder);
        var file = new FileStream(Path.Combine(folder, "file"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        if (OperatingSystem.IsWindows()) return file.Dispose;
        file.Dispose();
        var mode = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return () =>
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(folder, mode);
        };
    }
}
