using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Proofmark.Tests;

/// <summary>
/// #226: 틀린 코드를 돌리는 실행이 원본 대신 쓸 폴더를 만드는 것(<see cref="FolderCopy"/>)과, Linux에서 언제 생겼는지를 아는 것(<see cref="LinuxFile"/>). 원본은 사용자의 폴더라 무엇이든 들어 있을 수 있고, 베끼는 동안 다른
/// 프로그램이 쓸 수 있다. 베낀 것이 원본과 같은가, 같게 베낄 수 없으면 멈추지 않고 부르는 쪽(CLI의 AllowedPlaces)이 아는 예외로 말하는가를 본다.
/// </summary>
[TestClass]
public sealed class FolderCopyTests : IDisposable
{
    readonly string root = FolderCopy.Real(Directory.CreateTempSubdirectory("proofmark-folder-copy-").FullName);

    /// <summary>시험하는 것(<see cref="FolderCopy.Delete"/>)으로 치우지 않는다.</summary>
    public void Dispose()
    {
        foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            if (file.IsReadOnly) file.IsReadOnly = false;
        Directory.Delete(root, recursive: true);
    }

    string At(string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>폴더까지 만들고 쓴다.</summary>
    string Write(string path, string text = "real")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(path))!);
        File.WriteAllText(At(path), text);
        return At(path);
    }

    static void Copy(string way, string from, string to)
    {
        if (way == nameof(FolderCopy.Make)) FolderCopy.Make(from, to);
        else FolderCopy.MakeStable(from, to, DateTime.MaxValue);
    }

    /// <summary>던진 것이 부르는 쪽이 잡는 예외인가. 나란히 베끼므로 여럿이 한꺼번에 올 수 있다.</summary>
    static void AssertIsKnown(Exception? error) => Assert.IsTrue((error is AggregateException many ? many.Flatten().InnerExceptions[0] : error) is IOException or UnauthorizedAccessException, $"{error}");

    static Exception? ErrorOf(Action work)
    {
        try
        {
            work();
            return null;
        }
        catch (Exception error) when (error is not AssertFailedException)
        {
            return error;
        }
    }

    /// <summary>폴더에 있는 것마다 이름, 내용, 고친 시각, 속성(Unix는 권한). 폴더는 고친 시각까지만이다.</summary>
    static string Look(string folder) => string.Join("\n", new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Append(new DirectoryInfo(folder))
        .Select(entry => $"{Path.GetRelativePath(folder, entry.FullName)} {(entry is FileInfo file ? $"{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.FullName)))[..16]} {RightsOf(file)}" : "folder")} {entry.LastWriteTimeUtc:O}").Order(StringComparer.Ordinal));

    /// <summary>Windows가 새 파일마다 스스로 붙이는 표시는 뺀다.</summary>
    static string RightsOf(FileSystemInfo entry) => OperatingSystem.IsWindows() ? $"{entry.Attributes & ~FileAttributes.Archive & ~FileAttributes.Normal}" : $"{entry.UnixFileMode}";

    /// <summary>베낀 것은 이름, 내용, 고친 시각, 파일의 속성이 원본과 같다.</summary>
    [TestMethod]
    [DataRow(nameof(FolderCopy.Make))]
    [DataRow(nameof(FolderCopy.MakeStable))]
    public void Copy_is_the_same_as_the_original(string way)
    {
        Write("from/one");
        Write("from/empty", "");
        Write("from/이름 with spaces.txt");
        Write("from/.dotted");
        // 경로가 Windows의 옛 한도(260자)보다 길다.
        Write($"from/{new string('a', 90)}/{new string('b', 90)}/{new string('c', 90)}/leaf");
        Directory.CreateDirectory(At("from/none"));
        // 한 번에 읽는 크기(1 MiB)의 배수가 아니다.
        var large = new byte[(3 << 20) + 1];
        new Random(226).NextBytes(large);
        File.WriteAllBytes(At("from/large"), large);
        if (OperatingSystem.IsWindows()) File.SetAttributes(Write("from/hidden"), FileAttributes.Hidden | FileAttributes.System);
        else
        {
            File.SetUnixFileMode(Write("from/program"), (UnixFileMode)0b111_101_101);
            File.SetUnixFileMode(Write("from/secret"), (UnixFileMode)0b110_000_000);
        }

        var time = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc).AddTicks(1234567);
        // 안의 것을 만들 때마다 폴더의 시각이 바뀌므로 안쪽부터 정한다.
        foreach (var entry in new DirectoryInfo(At("from")).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).OrderByDescending(static entry => entry.FullName.Length).Append(new DirectoryInfo(At("from"))))
            entry.LastWriteTimeUtc = time = time.AddMinutes(1);
        File.SetAttributes(Write("from/read-only"), FileAttributes.ReadOnly);
        Directory.SetLastWriteTimeUtc(At("from"), time);

        Copy(way, At("from"), At("to"));

        Assert.AreEqual(Look(At("from")), Look(At("to")));
    }

    /// <summary>폴더의 속성도 같다. Windows의 .git은 숨긴 폴더라, .NET이 파일을 나열할 때 보통은 건너뛴다. Unix에서는 남이 볼 수 없는 폴더인지 확인하는 코드가 있다.</summary>
    [TestMethod]
    [DataRow(nameof(FolderCopy.Make))]
    [DataRow(nameof(FolderCopy.MakeStable))]
    public void Folder_in_the_copy_has_the_attributes_of_the_original(string way)
    {
        Write("from/closed/leaf");
        DirectoryInfo from = new(At("from/closed"));
        if (OperatingSystem.IsWindows()) from.Attributes |= FileAttributes.Hidden;
        else from.UnixFileMode = (UnixFileMode)0b111_000_000;

        Copy(way, At("from"), At("to"));

        Assert.AreEqual(RightsOf(from), RightsOf(new DirectoryInfo(At("to/closed"))));
    }

    /// <summary>링크를 따라가면 폴더 밖의 것까지 베끼고, 링크째 옮기면 사본에 쓴 것이 원본을 바꾼다. 그래서 베끼지 않고, 어느 것 때문인지 말한다.</summary>
    [TestMethod]
    public void Folder_that_holds_a_link_is_not_copied()
    {
        Write("outside/kept");
        Write("from/deep/leaf");
        FolderCopy.Link(At("from/deep/link"), At("outside"));

        var error = Assert.ThrowsExactly<IOException>(() => FolderCopy.MakeStable(At("from"), At("to"), DateTime.MaxValue));

        StringAssert.Contains(error.Message, At("from/deep/link"), StringComparison.Ordinal);
        Assert.IsFalse(Path.Exists(At("to")));
    }

    /// <summary>링크가 가리키는 것이 파일이어도, 없어도, 제 자신이어도 그렇다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    [DataRow("../outside/kept")]
    [DataRow("nothing")]
    [DataRow("link")]
    public void Folder_that_holds_a_link_to_a_file_is_not_copied(string target)
    {
        Write("outside/kept");
        Write("from/leaf");
        File.CreateSymbolicLink(At("from/link"), target);

        Assert.ThrowsExactly<IOException>(() => FolderCopy.MakeStable(At("from"), At("to"), DateTime.MaxValue));
    }

    /// <summary>이름 있는 파이프는 열면 상대가 올 때까지 멈춘다. 열지 않고 빈 파일로 베낀다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    public void Named_pipe_does_not_stop_the_copy()
    {
        Write("from/leaf");
        Assert.AreEqual(0, MakePipe(At("from/pipe"), 0b110_100_100));

        var copying = Task.Run(() => FolderCopy.MakeStable(At("from"), At("to"), DateTime.MaxValue));

        if (!copying.Wait(TimeSpan.FromSeconds(20)))
        {
            // 상대가 되어 멈춘 스레드를 풀어 준다.
            using (new FileStream(At("from/pipe"), FileMode.Open, FileAccess.ReadWrite)) copying.Wait(TimeSpan.FromSeconds(20));
            Assert.Fail("The copy waited for the pipe.");
        }

        Assert.AreEqual("", File.ReadAllText(At("to/pipe")));
        Assert.AreEqual("real", File.ReadAllText(At("to/leaf")));
    }

    [DllImport("libc", EntryPoint = "mkfifo", ExactSpelling = true)]
    static extern int MakePipe([MarshalAs(UnmanagedType.LPUTF8Str)] string path, uint mode);

    /// <summary>소켓의 파일은 열 수 없다. 빈 파일로 베낀다. 프로그램이 죽으면 이런 파일이 남는다.</summary>
    [TestMethod]
    public void Socket_file_does_not_stop_the_copy()
    {
        if (!Socket.OSSupportsUnixDomainSockets) Assert.Inconclusive("There are no socket files here.");
        Write("from/leaf");
        using Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(At("from/socket")));

        FolderCopy.MakeStable(At("from"), At("to"), DateTime.MaxValue);

        Assert.AreEqual("", File.ReadAllText(At("to/socket")));
        Assert.AreEqual("real", File.ReadAllText(At("to/leaf")));
    }

    /// <summary>다른 프로그램이 쓰려고 열어 둔 파일(로그, DB)도 지금 내용으로 베낀다. 그 프로그램은 이어서 쓴다.</summary>
    [TestMethod]
    [DataRow(FileShare.Read)]
    [DataRow(FileShare.ReadWrite)]
    public void File_that_another_program_writes_is_copied(FileShare share)
    {
        Directory.CreateDirectory(At("from"));
        using FileStream open = new(At("from/log"), FileMode.Create, FileAccess.Write, share, 0);
        open.Write("one"u8);

        FolderCopy.MakeStable(At("from"), At("to"), DateTime.MaxValue);
        open.Write("two"u8);

        Assert.AreEqual("one", File.ReadAllText(At("to/log")));
    }

    /// <summary>Windows에서 한 프로그램만 쓰게 잠근 파일은 읽을 수 없다. 풀리기를 기다리지 않고 말한다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void File_locked_by_another_program_ends_the_copy()
    {
        Write("from/leaf");
        using FileStream open = new(At("from/locked"), FileMode.Create, FileAccess.Write, FileShare.None, 0);
        open.Write("one"u8);

        AssertIsKnown(ErrorOf(() => FolderCopy.MakeStable(At("from"), At("to"), DateTime.MaxValue)));
    }

    /// <summary>베끼는 도중에 사라지거나 바뀌면, 반쯤 베낀 것을 다 베낀 것으로 여기지 않게 말한다.</summary>
    [TestMethod]
    [DataRow("file")]
    [DataRow("folder")]
    [DataRow("content")]
    public void Change_while_copying_ends_the_copy(string change)
    {
        for (var round = 0; round < 20; round++)
        {
            var (from, to) = (At($"from-{round}"), At($"to-{round}"));
            Write($"from-{round}/leaf");
            Write($"from-{round}/deep/leaf");
            using (var large = File.Create(Path.Combine(from, "large"))) large.SetLength(32 << 20);
            // 놓을 폴더가 생겼으면 원본의 목록은 이미 보았다. 바꿀 파일은 베낀 것이 놓인 뒤에 바꾼다. 어느 쪽이든 큰 파일을 아직 베끼는 중이다.
            Thread other = new(() =>
            {
                SpinWait.SpinUntil(() => change == "content" ? new FileInfo(Path.Combine(to, "leaf")) is { Exists: true, Length: > 0 } : Directory.Exists(to));
                if (change == "file") File.Delete(Path.Combine(from, "leaf"));
                else if (change == "folder") Directory.Delete(Path.Combine(from, "deep"), recursive: true);
                else File.WriteAllText(Path.Combine(from, "leaf"), "mine");
            });
            other.Start();
            var error = ErrorOf(() => FolderCopy.MakeStable(from, to, DateTime.MaxValue));
            other.Join();
            if (error is not null)
            {
                AssertIsKnown(error);
                return;
            }

            // 다 베낀 뒤에 바뀌었다. 그러면 바뀌기 전의 것이 모두 있다.
            Assert.AreEqual("real real", $"{File.ReadAllText(Path.Combine(to, "leaf"))} {File.ReadAllText(Path.Combine(to, "deep", "leaf"))}");
        }

        Assert.Fail("The other program was never in time.");
    }

    /// <summary>
    /// 두 파일의 앞과 끝에 같은 번호를 차례로 쓰는 프로그램이 있다(DB와 그 기록처럼). 돌려준 사본은 늘 한때의 내용이다: 네 번호가 뒤로 갈수록 크지 않고, 하나 넘게 다르지 않다. 그 프로그램은 베끼는 동안에도 막히지 않는다. 다시 견주지 않고
    /// 돌려주게 고치면 세 번에 한 번쯤 섞인다(이 컴퓨터에서 80번 가운데 28번). 그래서 열두 번이면 드러난다.
    /// </summary>
    [TestMethod]
    [DataRow(nameof(FolderCopy.MakeStable))]
    [DataRow(nameof(FolderCopy.CopyStable))]
    public void Copy_is_never_a_mix_of_two_moments(string way)
    {
        const int size = 4 << 20;
        string[] files = way == nameof(FolderCopy.MakeStable) ? ["first", "second"] : ["first"];
        foreach (var file in files)
        {
            Write("from/" + file);
            File.WriteAllBytes(At("from/" + file), new byte[size]);
        }

        using CancellationTokenSource end = new();
        Exception? stopped = null;
        long last = 0;
        Thread writer = new(() => stopped = ErrorOf(() =>
        {
            Random random = new(226);
            for (var number = 1; !end.IsCancellationRequested; last = number++)
            {
                foreach (var file in files)
                {
                    using FileStream open = new(At("from/" + file), FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 0);
                    open.Write(BitConverter.GetBytes(number));
                    open.Position = size - sizeof(int);
                    open.Write(BitConverter.GetBytes(number));
                }

                Thread.Sleep(random.Next(8));
            }
        }));
        writer.Start();
        for (var round = 0; round < 12; round++)
        {
            var numbers = Numbers(round);
            if (numbers.Length > 0) Assert.IsTrue(numbers.Zip(numbers.Skip(1)).All(static pair => pair.First >= pair.Second) && numbers[0] - numbers[^1] <= 1, string.Join(" ", numbers));
        }

        end.Cancel();
        writer.Join();
        Assert.IsNull(stopped, "The other program was disturbed.");
        // 아무도 쓰지 않으면 베낀다.
        Assert.IsTrue(Numbers(12) is { Length: > 0 } quiet && quiet.All(number => number == last));

        // 베낀 것의 번호들. 바뀌어서 베끼지 못했으면 비어 있다.
        int[] Numbers(int round)
        {
            var to = Directory.CreateDirectory(At($"to-{round}")).FullName;
            var error = ErrorOf(() =>
            {
                if (files.Length > 1) FolderCopy.MakeStable(At("from"), to, DateTime.MaxValue);
                else FolderCopy.CopyStable(At("from/first"), Path.Combine(to, "first"));
            });
            if (error is null) return [.. files.Select(file => File.ReadAllBytes(Path.Combine(to, file))).SelectMany(static bytes => (int[])[BitConverter.ToInt32(bytes), BitConverter.ToInt32(bytes, size - sizeof(int))])];
            AssertIsKnown(error);
            return [];
        }
    }

    /// <summary>
    /// 그때 뒤에 생긴 것에는 진짜 코드의 답이 들어 있을 수 있어 뺀다. 전부터 있던 것은 지금의 내용으로 베낀다. SQLite가 DB 옆에 두는 것은 언제 생겼든 DB를 따른다: 떼어 놓으면 DB가 깨진다. 여러 프로세스가 나눠 쓰는 -shm만 DB가 있으면 뺀다.
    /// </summary>
    [TestMethod]
    public void Copy_leaves_out_what_was_made_later()
    {
        foreach (var file in (string[])["old", "changed", "old.db", "old.db-shm", "lone-shm", "deep/old"]) Write("from/" + file);
        Thread.Sleep(30);
        var since = DateTime.UtcNow;
        Thread.Sleep(30);
        foreach (var file in (string[])["new", "changed", "old.db-wal", "old.db-journal", "new.db", "new.db-wal", "deep/new", "later/leaf"]) Write("from/" + file, "later");

        FolderCopy.MakeStable(At("from"), At("to"), since);

        string[] expected = ["changed=later", "deep/old=real", "lone-shm=real", "old.db-journal=later", "old.db-wal=later", "old.db=real", "old=real"];
        Assert.AreEqual(string.Join("\n", expected), string.Join("\n", Directory.EnumerateFiles(At("to"), "*", SearchOption.AllDirectories).Select(file => $"{Path.GetRelativePath(At("to"), file).Replace('\\', '/')}={File.ReadAllText(file)}").Order(StringComparer.Ordinal)));
        Assert.IsFalse(Path.Exists(At("to/later")));
    }

    /// <summary>폴더의 고친 시각은 안에 무엇이 생기면 바뀐다. 폴더가 생긴 때는 그대로다. Linux의 .NET은 둘을 가리지 못한다.</summary>
    [TestMethod]
    public void Folder_is_as_old_as_when_it_was_made()
    {
        var folder = Directory.CreateDirectory(At("folder"));
        Thread.Sleep(30);
        var since = DateTime.UtcNow;
        Thread.Sleep(30);
        var leaf = Write("folder/leaf");

        Assert.IsGreaterThan(since, Directory.GetLastWriteTimeUtc(folder.FullName));
        Assert.IsLessThan(since, LinuxFile.Born(folder.FullName));
        Assert.IsFalse(FolderCopy.IsBornSince(folder, since));
        Assert.IsTrue(FolderCopy.IsBornSince(new FileInfo(leaf), since));
    }

    /// <summary>임자가 누구인지는 Linux에서만 안다. 모르면 제 것으로 본다.</summary>
    [TestMethod]
    public void Owner_is_known_on_Linux()
    {
        Assert.IsTrue(LinuxFile.IsMine(root));
        Assert.AreEqual(!OperatingSystem.IsLinux() || Environment.IsPrivilegedProcess, LinuxFile.IsMine("/etc/passwd"));
    }

    /// <summary>링크를 거쳐 부른 경로에서 진짜 경로를 안다. 링크가 이어져도, 끝이 아직 없어도, 가리키던 폴더가 지워졌어도 그렇다: 거기에 쓰면 그 자리에 생긴다.</summary>
    [TestMethod]
    public void Links_are_followed_to_the_end()
    {
        Write("other/leaf");
        Write("target/leaf");
        FolderCopy.Link(At("target/inner"), At("other"));
        FolderCopy.Link(At("one"), At("target"));
        FolderCopy.Link(At("two"), At("one"));

        Assert.AreEqual(At("target/leaf"), FolderCopy.Real(At("target/leaf")));
        Assert.AreEqual(At("target/leaf"), FolderCopy.Real(At("two/leaf")));
        Assert.AreEqual(At("target"), FolderCopy.Real(At("two") + Path.DirectorySeparatorChar));
        Assert.AreEqual(At("target/none/none"), FolderCopy.Real(At("two/none/none")));
        Assert.AreEqual(At("other/leaf"), FolderCopy.Real(At("two/inner/leaf")));

        Directory.Delete(At("target"), recursive: true);
        Assert.AreEqual(At("target/leaf"), FolderCopy.Real(At("one/leaf")));
    }

    /// <summary>파일의 링크와 상대 경로로 적은 링크도 같다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    public void Links_to_files_are_followed_to_the_end()
    {
        Write("target/leaf");
        Directory.CreateDirectory(At("deep"));
        File.CreateSymbolicLink(At("deep/one"), "../target/leaf");
        File.CreateSymbolicLink(At("two"), "deep/one");

        Assert.AreEqual(At("target/leaf"), FolderCopy.Real(At("two")));
    }

    [TestMethod]
    public void Links_in_a_circle_are_an_error()
    {
        FolderCopy.Link(At("one"), At("two"));
        FolderCopy.Link(At("two"), At("one"));

        AssertIsKnown(ErrorOf(() => FolderCopy.Real(At("one/leaf"))));
    }

    /// <summary>링크로 이은 폴더는 가리키는 폴더 그대로다. 지우면 링크만 없어진다. 읽기 전용이어도 지우고, 없는 폴더면 아무 일도 없다.</summary>
    [TestMethod]
    public void Deleting_a_copy_leaves_what_its_links_point_to()
    {
        Write("outside/kept");
        File.SetAttributes(Write("copy/deep/read-only"), FileAttributes.ReadOnly);
        FolderCopy.Link(At("copy/deep/이은 폴더"), At("outside"));
        if (OperatingSystem.IsWindows()) File.SetAttributes(Write("copy/hidden"), FileAttributes.Hidden | FileAttributes.System);
        else File.CreateSymbolicLink(At("copy/link"), At("outside/kept"));
        Assert.AreEqual("real", File.ReadAllText(At("copy/deep/이은 폴더/kept")));

        FolderCopy.Delete(At("copy"));
        FolderCopy.Delete(At("none"));

        Assert.IsFalse(Path.Exists(At("copy")));
        Assert.AreEqual("real", File.ReadAllText(At("outside/kept")));
    }

    /// <summary>다른 프로그램이 쓰는 것은 지우지 못한다. 그것 때문에 판정이 실패하지 않게 그냥 둔다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void Deleting_a_copy_leaves_what_is_in_use()
    {
        using FileStream open = new(Write("copy/deep/used"), FileMode.Open, FileAccess.Read, FileShare.Read);

        FolderCopy.Delete(At("copy"));

        Assert.IsTrue(File.Exists(At("copy/deep/used")));
    }

    /// <summary>접합은 다른 컴퓨터의 폴더를 가리킬 수 없다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void Folder_on_another_computer_is_not_linked()
    {
        Assert.ThrowsExactly<IOException>(() => FolderCopy.Link(At("link"), @"\\unit.invalid\share"));
        Assert.IsFalse(Path.Exists(At("link")));
    }
}
