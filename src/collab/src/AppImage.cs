using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Proofmark.Cli;

/// <summary>
/// stub 호스트가 도는 출력 폴더의 사본 하나(#226의 비용). 명령이 끝나도 남겨 두고 다음 명령이 다시 쓴다. 새로 쓴 어셈블리를 처음 여는 데 시간이 걸리고, 앱의 어셈블리 대부분은 명령마다 같다.
/// <list type="bullet">
/// <item>판정이나 거부를 담지 않는다. 있어야 할 내용(<see cref="Part"/>)은 명령마다 출력 폴더에서 처음부터 다시 만들고, 여기서는 디스크의 바이트가 그것과 다른 파일만 쓴다. 그래서 무엇이
/// 바뀌었는지 적어 둔 목록이 없고, 이 도구의 판이나 설정이 바뀌거나 누가 고치거나 반쯤 만들다 끊겨도 다음 명령이 바로잡는다.</item>
/// <item>호스트마다 앞 호스트가 쓴 것을 되돌린다(<see cref="Sync"/>). 내용의 해시로 본다: 메모리에 붙여 쓴 파일은 크기도 시각도 바뀌지 않은 것으로 보일 수 있다.</item>
/// <item>한 번에 한 명령만 쓴다. 끊긴 명령의 호스트가 아직 살아 있어도 쓰지 않는다(<see cref="Holders"/>). 쓰지 못하면 부르는 쪽이 호스트마다 새 사본을 만든다. 판정은 같고 느릴 뿐이다.</item>
/// <item>출력 폴더 옆에 둔다. 거기서 위로 올라가 파일을 찾는 테스트가 같은 자리를 보아야 하므로 obj 아래에 둘 수 없다.</item>
/// </list>
/// </summary>
internal sealed class AppImage : IDisposable
{
    /// <summary>플랫폼이 결과를 쓰는 폴더. 이 도구가 정한 자리라, 여기 생긴 것은 테스트가 바꾼 것으로 보지 않는다.</summary>
    public const string Results = "TestResults";

    public static readonly StringComparer Names = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
    static readonly EnumerationOptions All = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    readonly string output;
    readonly FileStream gate;
    Content current = new((Dictionary<string, Part>)[with(Names)], (HashSet<string>)[with(Names)]);

    AppImage(string output, string folder, FileStream gate) => (this.output, Folder, this.gate) = (output, folder, gate);

    /// <summary>파일 하나가 가져야 할 내용. Bytes가 null이면 출력 폴더의 것 그대로다. 고친 시각과 읽기 전용 표시는 출력 폴더의 것을 따른다.</summary>
    public sealed record Part(byte[] Hash, byte[]? Bytes, DateTime Written, bool IsReadOnly);

    /// <summary>실행에 쓰이는 파일의 확장자. 테스트가 쓰는 자료 파일은 들지 않는다.</summary>
    static readonly string[] Code = [".dll", ".exe", ".so", ".dylib", ".deps.json", ".runtimeconfig.json", ".runtimeconfig.dev.json"];

    public static bool IsCode(string name) => Code.Any(end => name.EndsWith(end, StringComparison.OrdinalIgnoreCase));

    /// <summary>폴더 전체가 가져야 할 내용. 경로는 상대 경로다.</summary>
    public sealed record Content(IReadOnlyDictionary<string, Part> Files, IReadOnlySet<string> Folders)
    {
        public Content With(IEnumerable<KeyValuePair<string, Part>> more)
        {
            Dictionary<string, Part> files = [with(Names)];
            foreach (var (name, part) in Files) files[name] = part;
            HashSet<string> folders = [with(Names), .. Folders];
            foreach (var (name, part) in more)
            {
                files[name] = part;
                for (var at = Path.GetDirectoryName(name); at is { Length: > 0 }; at = Path.GetDirectoryName(at)) folders.Add(at);
            }

            return new(files, folders);
        }
    }

    public string Folder { get; }

    /// <summary>맞춘 뒤부터 열어 두는 파일들. 다음 stub에서 내용이 달라지는 것(제품)만 맞추는 동안 놓는다.</summary>
    public CodeLock Lock { get; } = new();

    /// <summary>여기서 도는 호스트가 끝날 때까지 여는 파일. 명령이 끊긴 뒤 아직 끝나지 않은 호스트가 있는지 다음 명령이 이것으로 안다.</summary>
    public string Holders => Folder + ".hosts";

    /// <summary>쓸 수 없으면 null: 다른 명령이 쓰는 중이거나, 끊긴 명령의 호스트가 남았거나, 자리가 프로젝트 폴더 바로 아래라 빌드가 소스로 여길 수 있다.</summary>
    public static AppImage? Open(string output, string name = "image")
    {
        output = Path.TrimEndingDirectorySeparator(output);
        var folder = output + ResultFormat.CopyMark + name;
        FileStream? gate = null;
        try
        {
            if (Path.GetDirectoryName(output) is not { } parent || Directory.EnumerateFiles(parent, "*.*proj").Any()) return null;
            gate = new(folder + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1);
            AppImage image = new(output, folder, gate);
            using (new FileStream(image.Holders, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1))
            {
            }

            // 링크면 되돌리는 일이 다른 폴더의 것을 지운다.
            if (new DirectoryInfo(folder).LinkTarget is not null || File.Exists(folder)) throw new IOException("It is not a folder.");
            return image;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            gate?.Dispose();
            return null;
        }
    }

    public static Part PartOf(FileInfo from, byte[]? bytes)
    {
        if (bytes is not null) return new(SHA256.HashData(bytes), bytes, from.LastWriteTimeUtc, from.IsReadOnly);
        return new(HashOf(from.FullName), null, from.LastWriteTimeUtc, from.IsReadOnly);
    }

    /// <summary>
    /// 폴더를 <paramref name="want"/>와 똑같게 한다: 더 있는 것은 지우고, 다른 것만 다시 쓴다. 앞에서 맞춰 둔 뒤로 아무것도 바뀌지 않았으면 참이다. 호스트가 도는 동안 부르지 않는다. 맞추지 못하면
    /// 던진다.
    /// </summary>
    public bool Sync(Content want, DateTime started)
    {
        Lock.Keep(want);
        if (new DirectoryInfo(Folder).LinkTarget is not null) throw new IOException($"{Folder} is a link.");
        Directory.CreateDirectory(Folder);
        var (files, folders, strange) = Look(want.Files.Keys.Concat(current.Files.Keys));
        var same = Differs(files, folders, strange, current) is null;
        foreach (var link in strange) link.Delete();
        foreach (var (name, found) in files)
            if (!want.Files.ContainsKey(name)) Remove(found.Info);
        foreach (var name in folders.Where(f => !want.Folders.Contains(f)).OrderByDescending(f => f.Length)) Directory.Delete(Path.Combine(Folder, name));
        foreach (var name in want.Folders) Directory.CreateDirectory(Path.Combine(Folder, name));
        ConcurrentDictionary<string, Part> moved = [with(Names)];
        Parallel.ForEach(want.Files, entry =>
        {
            var (name, part) = entry;
            files.TryGetValue(name, out var found);
            if (Is(found, part)) return;
            if (Lock.Has(name))
            {
                // 내용은 바뀔 수 없었다. 시각과 표시만 바뀌었다.
                File.SetAttributes(found.Info!.FullName, FileAttributes.Normal);
                File.SetLastWriteTimeUtc(found.Info.FullName, part.Written);
                if (part.IsReadOnly) File.SetAttributes(found.Info.FullName, FileAttributes.ReadOnly);
                return;
            }

            // 제자리에 쓰지 않는다. 그 파일이 다른 곳과 하드 링크로 이어져 있으면 거기도 바뀐다.
            if (found.Info is { } old) Remove(old);
            var path = Path.Combine(Folder, name);
            if (part.Bytes is { } bytes)
            {
                File.WriteAllBytes(path, bytes);
            }
            else
            {
                FolderCopy.CopyShared(Path.Combine(output, name), path);
                File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
                // 구현의 테스트가 함께 돌며 자료 파일(로그)에 쓰고 있을 수 있다. 복사된 것이 이 호스트의 처음 상태다: 틀린 코드도 맞는 코드도 같은 것을 본다.
                if (HashOf(path) is var copied && !copied.AsSpan().SequenceEqual(part.Hash))
                    moved[name] = !IsCode(name) ? part with { Hash = copied } : throw new IOException($"{Path.Combine(output, name)} changed while it was being copied.");
            }

            File.SetLastWriteTimeUtc(path, part.Written);
            if (part.IsReadOnly) File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
        });
        if (!moved.IsEmpty) want = want.With(moved);
        current = want;
        if (Lock.Take(Folder, want, started) is { } changed) throw new IOException($"{changed} was changed while the copy was being prepared.");
        return same;
    }

    /// <summary>맞춰 둔 그대로인가. 호스트를 풀어 주기 직전에 본다.</summary>
    public bool IsIntact()
    {
        var (files, folders, strange) = Look(current.Files.Keys);
        return new DirectoryInfo(Folder).LinkTarget is null && Differs(files, folders, strange, current) is null;
    }

    /// <summary>
    /// 끝난 호스트가 돈 <paramref name="folder"/>에서, 실행에 쓰이는 파일 가운데 있어야 할 내용이 아닌 것 하나. 없으면 null. .NET은 어셈블리를 처음 쓸 때 읽으므로, 풀어 주기 전에 확인한 것이 도는
    /// 동안 바뀔 수 있다. <see cref="CodeLock"/>이 열어 둔 것은 바뀔 수 없으므로 다시 보지 않는다. 나머지는 바꿨다가 되돌린 것을 모른다. 새로 더한 것도 모른다.
    /// </summary>
    public static string? ChangedCode(string folder, Content want, CodeLock held) =>
        want.Files.AsParallel().Where(entry => !held.Has(entry.Key) && IsCode(entry.Key) && !Holds(Path.Combine(folder, entry.Key), entry.Value.Hash))
            .Select(entry => entry.Key).Order(StringComparer.Ordinal).FirstOrDefault();

    static bool Holds(string path, byte[] hash)
    {
        try
        {
            return Patiently(() => HashOf(path)).AsSpan().SequenceEqual(hash);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>테스트가 더 만든 것을 지운다. 바꾼 것은 다음에 맞출 때 되돌린다.</summary>
    public void Tidy()
    {
        try
        {
            var (files, folders, strange) = Look([]);
            foreach (var link in strange) link.Delete();
            foreach (var (name, found) in files)
                if (!current.Files.ContainsKey(name)) Remove(found.Info);
            foreach (var name in folders.Where(f => !current.Folders.Contains(f)).OrderByDescending(f => f.Length)) Directory.Delete(Path.Combine(Folder, name));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>더 쓰지 않는다. 디스크가 모자라 맞추지 못했을 수 있으므로 자리도 돌려준다.</summary>
    public void Abandon()
    {
        Lock.Dispose();
        if (new DirectoryInfo(Folder).LinkTarget is null) FolderCopy.Delete(Folder);
        Dispose();
    }

    public void Dispose()
    {
        Lock.Dispose();
        gate.Dispose();
    }

    static void Remove(FileInfo file)
    {
        if (file.IsReadOnly) file.IsReadOnly = false;
        Patiently(() =>
        {
            file.Delete();
            return true;
        });
    }

    /// <summary>끝난 호스트의 파일을 다른 프로그램이 잠깐 열어 볼 때가 있어 다시 해 본다. 횟수는 가설이다.</summary>
    public static T Patiently<T>(Func<T> act)
    {
        for (var left = 20; ; left--)
        {
            try
            {
                return act();
            }
            catch (Exception error) when (left > 0 && error is (IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(25);
            }
        }
    }

    static bool Is((FileInfo? Info, byte[]? Hash) found, Part part) =>
        found.Info is { } info && found.Hash is { } hash && hash.AsSpan().SequenceEqual(part.Hash) && info.LastWriteTimeUtc == part.Written && info.IsReadOnly == part.IsReadOnly;

    /// <summary><paramref name="content"/>와 다른 것 하나. 없으면 null.</summary>
    static string? Differs(ConcurrentDictionary<string, (FileInfo Info, byte[]? Hash)> files, List<string> folders, List<FileSystemInfo> strange, Content content)
    {
        static bool IsResult(string name) => Names.Equals(name.Split(Path.DirectorySeparatorChar)[0], Results);
        return strange.FirstOrDefault()?.FullName
            ?? files.Keys.FirstOrDefault(name => !content.Files.ContainsKey(name) && !IsResult(name))
            ?? folders.Find(name => !content.Folders.Contains(name) && !IsResult(name))
            ?? content.Folders.Except(folders, Names).FirstOrDefault()
            ?? content.Files.Where(entry => !Is(files.GetValueOrDefault(entry.Key), entry.Value)).Select(entry => entry.Key).FirstOrDefault();
    }

    /// <summary>지금 있는 것. 링크는 따라가지 않고 따로 돌려준다. <paramref name="hashed"/>의 것만 내용을 읽는다.</summary>
    (ConcurrentDictionary<string, (FileInfo Info, byte[]? Hash)> Files, List<string> Folders, List<FileSystemInfo> Strange) Look(IEnumerable<string> hashed)
    {
        ConcurrentDictionary<string, (FileInfo, byte[]?)> files = [with(Names)];
        List<string> folders = [];
        List<FileSystemInfo> strange = [];
        List<(string Name, FileInfo Info)> found = [];
        void Walk(DirectoryInfo folder)
        {
            foreach (var entry in folder.EnumerateFileSystemInfos("*", All))
            {
                var name = Path.GetRelativePath(Folder, entry.FullName);
                if (entry.LinkTarget is not null) strange.Add(entry);
                else if (entry is FileInfo file) found.Add((name, file));
                else
                {
                    folders.Add(name);
                    Walk((DirectoryInfo)entry);
                }
            }
        }

        if (Directory.Exists(Folder)) Walk(new(Folder));
        HashSet<string> read = [with(Names), .. hashed];
        Parallel.ForEach(found, entry => files[entry.Name] = (entry.Info, read.Contains(entry.Name) ? Lock.HashOf(entry.Name) ?? HashOf(entry.Info.FullName) : null));
        return (files, folders, strange);
    }

    static byte[] HashOf(string path)
    {
        using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
        return SHA256.HashData(file);
    }
}
