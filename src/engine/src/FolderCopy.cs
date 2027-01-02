using System.ComponentModel;
using System.Runtime.InteropServices;

#if PROOFMARK_CLI
namespace Proofmark.Cli;
#else
namespace Proofmark;
#endif

/// <summary>stub 실행이 원본 대신 쓰는 폴더를 만들고 지운다(#226). CLI와 엔진이 함께 쓴다. 링크는 어디서도 따라가지 않는다.</summary>
internal static class FolderCopy
{
    static readonly EnumerationOptions All = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>SQLite가 DB의 이름에 붙여 쓰는 파일들. DB와 함께 간다: 따로 떼면 DB의 내용이 달라지거나 깨진다.</summary>
    public static readonly string[] SqliteParts = ["-journal", "-wal", "-shm"];

    /// <summary>
    /// 그 시각(UTC) 뒤에 생긴 것인가. 구현 실행이 시작된 뒤에 생긴 것에는 구현의 답이 들어 있을 수 있어, stub의 사본에 넣지 않는다. 처음부터 없던 것이므로 구현이 처음 돈 때와 같은 상태다.
    /// </summary>
    public static bool IsBornSince(FileSystemInfo entry, DateTime time)
    {
        if (entry is FileInfo && Array.Find(SqliteParts, part => entry.Name.EndsWith(part, StringComparison.Ordinal)) is { } end && new FileInfo(entry.FullName[..^end.Length]) is { Exists: true } database) return IsBornSince(database, time);
        return (OperatingSystem.IsLinux() ? LinuxFile.Born(entry.FullName) : entry.CreationTimeUtc) >= time;
    }

    /// <summary>통째로 베낀다. 시각과 속성(Unix는 권한)도 따라간다.</summary>
    public static void Make(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var entry in new DirectoryInfo(from).EnumerateFileSystemInfos("*", All))
        {
            var target = Path.Combine(to, entry.Name);
            if (entry is DirectoryInfo) Make(entry.FullName, target);
            else File.Copy(entry.FullName, target);
        }

        Dress(from, to);
    }

    /// <summary>안의 것을 다 놓은 폴더에 원본의 시각과 속성을 준다. 안의 것을 놓을 때마다 시각이 바뀌고, 쓰지 못하게 한 폴더에는 놓을 수 없으므로 끝에 부른다.</summary>
    static void Dress(string from, string to)
    {
        Directory.SetCreationTimeUtc(to, Directory.GetCreationTimeUtc(from));
        Directory.SetLastWriteTimeUtc(to, Directory.GetLastWriteTimeUtc(from));
        if (OperatingSystem.IsWindows()) File.SetAttributes(to, File.GetAttributes(from) & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReadOnly | FileAttributes.Archive | FileAttributes.NotContentIndexed));
        else File.SetUnixFileMode(to, File.GetUnixFileMode(from));
    }

    /// <summary>
    /// 다른 프로그램이 쓰고 있을 수 있는 폴더를 베낀다. 모두 베낀 뒤에 원본을 처음부터 다시 읽어 바이트까지 견주고, 다르면 던진다. 같으면 모든 파일이 한때 함께 그 내용이었다(DB와 그 -wal도). 시각은 믿을 수 없다: Windows는 열어 둔 파일의 고친 시각을 늦게
    /// 적는다. SQLite의 -shm은 뺀다: 여러 프로세스가 나눠 쓰는 메모리라 읽기만 해도 바뀌고, 처음 여는 연결이 다시 만든다. <paramref name="since"/> 뒤에 생긴 것도 뺀다(<see cref="IsBornSince"/>).
    /// </summary>
    public static void MakeStable(string from, string to, DateTime since)
    {
        var before = List(from, since);
        Directory.CreateDirectory(to);
        foreach (var (name, isFolder) in before)
            if (isFolder) Directory.CreateDirectory(Path.Combine(to, name));
        List<string> files = [.. before.Where(entry => !entry.IsFolder).Select(entry => entry.Name)];
        Parallel.ForEach(files, name => CopyShared(Path.Combine(from, name), Path.Combine(to, name)));
        if (!List(from, since).SequenceEqual(before) || !Parallel.ForEach(files, (name, loop) => { if (!IsSame(Path.Combine(from, name), Path.Combine(to, name))) loop.Stop(); }).IsCompleted)
            throw new IOException("another program changed it while it was being copied.");
        // 안쪽부터.
        foreach (var name in before.Where(entry => entry.IsFolder).Select(entry => entry.Name).OrderByDescending(name => name.Length).Append("")) Dress(Path.Combine(from, name), Path.Combine(to, name));

        static List<(string Name, bool IsFolder)> List(string root, DateTime since)
        {
            List<(string, bool)> found = [];
            void Walk(DirectoryInfo folder)
            {
                foreach (var entry in folder.EnumerateFileSystemInfos("*", All))
                {
                    if (IsBornSince(entry, since)) continue;
                    if (entry.LinkTarget is not null) throw new IOException($"it holds a link, {entry.FullName}.");
                    if (entry.Name.EndsWith("-shm", StringComparison.Ordinal) && File.Exists(entry.FullName[..^4])) continue;
                    found.Add((Path.GetRelativePath(root, entry.FullName), entry is DirectoryInfo));
                    if (entry is DirectoryInfo inside) Walk(inside);
                }
            }

            Walk(new(root));
            found.Sort(static (a, b) => string.CompareOrdinal(a.Item1, b.Item1));
            return found;
        }
    }

    /// <summary>
    /// 사용자의 파일 하나를 베낀다. <see cref="File.Copy(string, string)"/>는 베끼는 동안 다른 프로그램이 그 파일에 쓰지 못하게 해, 그 프로그램이 실패한다. 그래서 막지 않고 읽는다. 읽는 동안 바뀌면 섞인 사본이
    /// 되므로, 부르는 쪽이 견주거나 <see cref="CopyStable"/>을 쓴다. 시각과 속성(Unix는 권한)은 File.Copy처럼 따라간다.
    /// </summary>
    public static void CopyShared(string from, string to)
    {
        if (Empty(from) is { } empty)
        {
            File.Create(to, 1).Dispose();
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(to, empty.UnixFileMode);
            File.SetLastWriteTimeUtc(to, empty.LastWriteTimeUtc);
        }
        else using (FileStream source = new(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 0), target = new(to, FileMode.Create, FileAccess.Write, FileShare.None, 0))
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(target.SafeFileHandle, File.GetUnixFileMode(source.SafeFileHandle));
            source.CopyTo(target, 1 << 20);
            File.SetLastWriteTimeUtc(target.SafeFileHandle, File.GetLastWriteTimeUtc(source.SafeFileHandle));
        }

        if (OperatingSystem.IsWindows()) File.SetAttributes(to, File.GetAttributes(from));
    }

    /// <summary>한때의 내용 그대로 베낀다. 베낄 때마다 바뀌면 던진다. 횟수는 가설이다.</summary>
    public static void CopyStable(string from, string to)
    {
        for (var left = 3; left > 0; left--)
        {
            CopyShared(from, to);
            if (IsSame(from, to)) return;
            File.SetAttributes(to, FileAttributes.Normal);
        }

        throw new IOException($"another program changed {from} while it was being copied.");
    }

    /// <summary>
    /// 빈 파일이면 그것. 빈 것은 열지 않고 베낀다: Unix의 이름 있는 파이프와 소켓도 길이가 0인데, 파이프는 열면 상대가 올 때까지 멈춘다(죽은 .NET 프로세스는 임시 폴더에 그런 파이프를 남긴다).
    /// Windows의 링크는 가리키는 것과 관계없이 길이가 0이라 뺀다.
    /// </summary>
    static FileInfo? Empty(string path) => new FileInfo(path) is { Exists: true, Length: 0, LinkTarget: null } file ? file : null;

    static bool IsSame(string one, string other)
    {
        const int size = 1 << 20;
        if (Empty(one) is not null) return new FileInfo(other).Length == 0;
        using FileStream a = new(one, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 0), b = new(other, FileMode.Open, FileAccess.Read, FileShare.Read, 0);
        var (left, right) = (new byte[size], new byte[size]);
        while (true)
        {
            var read = a.ReadAtLeast(left, size, throwOnEndOfStream: false);
            if (read != b.ReadAtLeast(right, size, throwOnEndOfStream: false) || !left.AsSpan(0, read).SequenceEqual(right.AsSpan(0, read))) return false;
            if (read < size) return true;
        }
    }

    /// <summary>링크를 모두 푼 경로. 사본 안의 링크를 거쳐 바깥에 쓰는 것을 알아본다.</summary>
    public static string Real(string path) => Follow(path, null);

    /// <inheritdoc cref="Real"/>
    /// <remarks>운영 체제처럼 위에서부터 한 이름씩 간다. 링크에 적힌 상대 경로와 ..은 적은 글자가 아니라 그때까지 정말 온 폴더에서 시작한다.</remarks>
    /// <param name="path">완전한 경로.</param>
    /// <param name="passed">지나는 링크 자신의 경로를 하나씩 받는다.</param>
    public static string Follow(string path, Action<string>? passed)
    {
        path = Path.TrimEndingDirectorySeparator(Plain(path));
        var at = Path.GetPathRoot(path) ?? "";
        List<string> names = [.. Names(path[at.Length..])];
        var (links, isGone) = (0, false);
        for (var i = 0; i < names.Count; i++)
        {
            if (names[i] == "..")
            {
                at = Path.GetDirectoryName(at) ?? at;
                continue;
            }

            var next = Path.Join(at, names[i]);
            // 감싼 호출마다, 폴더의 깊이만큼 되풀이한다. 그래서 속성을 한 번만 묻고, 링크일 수 있을 때만 연다. 없으면 -1이고, 그 아래에도 없다.
            var attributes = isGone ? (FileAttributes)(-1) : new FileInfo(next).Attributes;
            isGone = attributes == (FileAttributes)(-1);
            if (isGone || (attributes & FileAttributes.ReparsePoint) == 0 || ((attributes & FileAttributes.Directory) != 0 ? (FileSystemInfo)new DirectoryInfo(next) : new FileInfo(next)).LinkTarget is not { Length: > 0 } target)
            {
                at = next;
                continue;
            }

            // Windows는 한 경로에서 링크를 63개까지 지나고, 다른 운영 체제는 그보다 적다.
            if (++links > 63) throw new IOException("The path has too many links.");
            passed?.Invoke(next);
            // Windows는 링크에 적힌 글자에서 ..을 먼저 없앤다.
            if (OperatingSystem.IsWindows()) target = Plain(Path.GetFullPath(target, at));
            if (Path.IsPathRooted(target)) at = Path.GetPathRoot(target)!;
            names.InsertRange(i + 1, Names(Path.IsPathRooted(target) ? target[at.Length..] : target));
        }

        return at;

        static IEnumerable<string> Names(string path) => path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries).Where(static name => name != ".");
    }

    /// <summary>Windows에서 앞에 \\?\나 \\.\를 붙여 적은 파일의 보통 경로. 드라이브나 공유가 아니면(파이프, 장치) 그대로다.</summary>
    static string Plain(string path) => !OperatingSystem.IsWindows() || !(path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal)) ? path
        : path.Length > 6 && path[5] == ':' && path[6] == '\\' ? path[4..]
        : path.AsSpan(4).StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + path[8..] : path;

    /// <summary>폴더를 지운다. 읽기 전용이어도 지우고, 링크는 링크만 지운다. 지우지 못한 것은 둔다.</summary>
    public static void Delete(string folder)
    {
        try
        {
            // 쓰지 못하게 한 폴더에서는 안의 것도 지울 수 없다. Windows는 읽기 전용인 폴더 자신을 지우지 못한다.
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(folder, File.GetUnixFileMode(folder) | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            else if (File.GetAttributes(folder) is var attributes && (attributes & FileAttributes.ReadOnly) != 0) File.SetAttributes(folder, attributes & ~FileAttributes.ReadOnly);
            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", All))
            {
                if (entry is DirectoryInfo && entry.LinkTarget is null)
                {
                    Delete(entry.FullName);
                    continue;
                }

                // Unix에서는 그새 없어진 파일도 읽기 전용으로 보인다.
                if (entry is FileInfo { LinkTarget: null, Exists: true, IsReadOnly: true } file) file.IsReadOnly = false;
                entry.Delete();
            }

            Directory.Delete(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>폴더를 잇는다. Windows의 심볼릭 링크는 권한이나 개발자 모드가 있어야 하므로 접합(junction)을 만든다.</summary>
    public static void Link(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        if (target.StartsWith(@"\\", StringComparison.Ordinal)) throw new IOException("a folder on another computer cannot be linked.");
        Directory.CreateDirectory(link);
        const uint write = 0x4000_0000, open = 3, backup = 0x0200_0000, reparse = 0x0020_0000, setReparsePoint = 0x000900A4, mountPoint = 0xA0000003;
        using var handle = CreateFileW(link, write, 7, 0, open, backup | reparse, 0);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError());
        // REPARSE_DATA_BUFFER의 접합: 태그, 뒤의 길이, 0, 두 이름의 자리와 길이, 이름들(UTF-16, 0으로 끝난다).
        var (name, shown) = (@"\??\" + target, target);
        var data = System.Text.Encoding.Unicode.GetBytes(name + "\0" + shown + "\0");
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, System.Text.Encoding.Unicode, leaveOpen: true))
        {
            writer.Write(mountPoint);
            writer.Write(checked((ushort)(8 + data.Length)));
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)(name.Length * 2));
            writer.Write((ushort)((name.Length + 1) * 2));
            writer.Write((ushort)(shown.Length * 2));
            writer.Write(data);
        }

        var bytes = buffer.ToArray();
        if (DeviceIoControl(handle, setReparsePoint, bytes, bytes.Length, 0, 0, out _, 0) == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32", SetLastError = true, ExactSpelling = true)]
    static extern int DeviceIoControl(SafeHandle device, uint code, byte[] input, int inputSize, nint output, int outputSize, out int returned, nint overlapped);
}
