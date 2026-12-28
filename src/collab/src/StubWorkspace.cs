using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// stub 실행이 쓰는 임시 폴더(#226). 호스트가 새로 만든 파일의 목록(.made)도 여기 있다. 끝난 호스트의 것은 <see cref="StubRuns"/>가 바로 지우지만, 이 도구가 도중에 끊기면 남는다. 남은 것은 다음
/// 명령에서 전부터 있던 파일로 보여 틀린 판정을 만들 수 있으므로, 다음 명령이 테스트를 돌리기 전에 지운다(<see cref="SweepAbandoned"/>).
/// </summary>
internal static class StubWorkspace
{
    const string Prefix = "proofmark-stubs-", Owner = "owner", Left = "left", For = "project";

    /// <summary>호스트가 새로 만든 파일의 목록.</summary>
    public const string Made = ".made";

    /// <summary>호스트가 제 임시 폴더로 쓰는 것의 이름 앞부분과, 그 경로를 적어 둔 파일의 꼬리(<see cref="MakeTemporary"/>).</summary>
    const string TemporaryPrefix = "pm-", TemporarySuffix = ".tmp";

    /// <summary>
    /// 호스트의 임시 폴더를 두는 곳. Unix의 소켓은 이름이 103바이트까지이고 .NET의 명명된 파이프는 임시 폴더에 소켓을 만든다. macOS는 임시 폴더의 경로가 이미 49자라, 그 안에 폴더를 더 두면
    /// 테스트가 여는 파이프의 이름이 한도를 넘는다. 거기서는 짧은 /tmp를 쓴다.
    /// </summary>
    static readonly string TemporaryRoot = Path.TrimEndingDirectorySeparator(
        OperatingSystem.IsMacOS() && Path.GetTempPath().StartsWith("/var/folders/", StringComparison.Ordinal) ? "/tmp" : Path.GetFullPath(Path.GetTempPath()));

    /// <summary>
    /// 엔진이 목록에 적은 뒤 파일이 생기고 마지막으로 쓰일 때까지의 여유. 목록을 마지막으로 쓴 때에서 이보다 늦은 것은 그 뒤의 테스트나 사용자가 만든 것일 수 있어 지우지 않고 알린다. 가설이다.
    /// </summary>
    static readonly TimeSpan Slack = TimeSpan.FromSeconds(3);

    /// <summary>이 프로세스가 만든 폴더마다, 쥐고 있는 임자 파일(<see cref="OwnerFile"/>).</summary>
    static readonly ConcurrentDictionary<string, FileStream> Held = [with(StringComparer.Ordinal)];

    public static string PathFor(string session) => Path.Combine(Path.GetTempPath(), Prefix + session);

    /// <summary>만들고 임자를 적는다. 다른 사용자와 임시 폴더를 나눠 쓰는 운영체제에서는 나만 볼 수 있게 한다.</summary>
    public static void Create(string path, string? project)
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
        else Directory.CreateDirectory(path, Mine);
        Held[path] = OwnerFile.Take(Path.Combine(path, Owner));
        File.WriteAllText(Path.Combine(path, For), project);
    }

    /// <summary>
    /// 호스트 하나의 새 임시 폴더. 이름이 짧아야 하므로 작업 폴더 밖에 두고, 만들기 전에 그 경로를 작업 폴더의 <paramref name="record"/>.tmp에 적는다. 명령이 끊겨도 다음 명령이 그것을 보고 지운다.
    /// </summary>
    public static string MakeTemporary(string record)
    {
        while (true)
        {
            var path = Path.Combine(TemporaryRoot, TemporaryPrefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4)));
            if (Path.Exists(path)) continue;
            File.WriteAllText(record + TemporarySuffix, path);
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
            else Directory.CreateDirectory(path, Mine);
            return path;
        }
    }

    /// <summary>그 호스트의 임시 폴더를 지운다. 지우지 못하면 적어 둔 것을 남겨 <see cref="Close"/>가 다시 해 본다.</summary>
    public static void DeleteTemporary(string record)
    {
        var file = record.EndsWith(TemporarySuffix, StringComparison.Ordinal) ? record : record + TemporarySuffix;
        try
        {
            if (!File.Exists(file)) return;
            var path = File.ReadAllText(file);
            // 적힌 것이 우리가 만든 모양이 아니면 지우지 않는다.
            if (Path.GetFileName(path).StartsWith(TemporaryPrefix, StringComparison.Ordinal) && Path.GetDirectoryName(path) == TemporaryRoot && Directory.Exists(path)
                && new DirectoryInfo(path).LinkTarget is null && IsPrivate(path))
            {
                FolderCopy.Delete(path);
                if (Directory.Exists(path)) return;
            }

            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }
    }

    /// <summary>
    /// 임자가 없는 폴더들이 적은 파일을 지우고, 아직 남은 것의 경로를 돌려준다. 남은 것은 stub의 틀린 값일 수 있으므로 그 기록(<see cref="Left"/>)을 두고, 그 파일에 닿은 property의 실패는
    /// 거부로 세지 않는다. 기록은 파일이 없어지면 지운다.
    /// </summary>
    public static HashSet<string> SweepAbandoned(TextWriter stderr, string? project)
    {
        HashSet<string> remaining = [with(StringComparer.Ordinal)];
        try
        {
            foreach (var folder in Directory.EnumerateDirectories(Path.GetTempPath(), Prefix + "*"))
            {
                try
                {
                    if (new DirectoryInfo(folder).LinkTarget is not null || !IsPrivate(folder)) continue;
                    var record = Path.Combine(folder, Left);
                    if (!OwnerFile.IsAbandoned(Path.Combine(folder, Owner)))
                    {
                        // 지금 도는 다른 명령이 남긴 것이다. 지우는 것은 그 명령이 끝난 뒤의 일이다.
                        if (File.Exists(record)) remaining.UnionWith(Records(record).Select(r => r.Path));
                        continue;
                    }

                    List<Leftover> left = [];
                    var isNew = false;
                    foreach (var list in Directory.EnumerateFiles(folder, "*" + Made))
                    {
                        var (from, to) = (File.GetCreationTimeUtc(list), File.GetLastWriteTimeUtc(list) + Slack);
                        left.AddRange(Sweep(Paths(list), (_, born, written) => (born >= from || written >= from) && born <= to && written <= to));
                        isNew |= left.Count > 0;
                    }

                    if (File.Exists(record))
                    {
                        var before = Records(record);
                        var known = before.Where(r => r.Sure).ToLookup(r => r.Path, StringComparer.Ordinal);
                        // 그 뒤에 바뀌지 않았으면 stub이 만든 그대로다.
                        left.AddRange(Sweep(before.Select(r => r.Path), (path, born, written) => known[path].Any(r => r.Born == born.Ticks && r.Written == written.Ticks)));
                    }

                    remaining.UnionWith(left.Select(l => l.Path));
                    if (left.Count > 0) Keep(folder, left);
                    else File.Delete(record);
                    // 이미 알린 것은 그 프로젝트의 명령에만 다시 알린다. 다른 프로젝트는 남의 파일을 어찌할 수 없다.
                    if (isNew || (File.Exists(Path.Combine(folder, For)) && File.ReadAllText(Path.Combine(folder, For)) == project)) Tell(stderr, "an earlier run", left, record);
                    Close(folder);
                    TestCommand.TryDelete(Path.Combine(Path.GetTempPath(), "proofmark-" + Path.GetFileName(folder)[Prefix.Length..]));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // 다른 명령이 같은 것을 치우는 중이거나 볼 수 없다.
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }

        return remaining;
    }

    /// <summary>다 쓴 폴더를 지운다. 지우지 못한 파일이나 호스트의 임시 폴더가 있으면 그 기록과 임자, 프로젝트의 자리만 남긴다.</summary>
    public static void Close(string folder)
    {
        if (Held.TryRemove(folder, out var owner)) owner.Dispose();
        try
        {
            foreach (var record in Directory.GetFiles(folder, "*" + TemporarySuffix)) DeleteTemporary(record);
            if (!File.Exists(Path.Combine(folder, Left)) && Directory.GetFiles(folder, "*" + TemporarySuffix).Length == 0)
            {
                TestCommand.TryDelete(folder);
                return;
            }

            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos().Where(e => e.Name is not (Left or Owner or For) && !e.Name.EndsWith(TemporarySuffix, StringComparison.Ordinal)).ToList())
                if (entry is DirectoryInfo) FolderCopy.Delete(entry.FullName);
                else entry.Delete();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>지우지 못한 것 하나. Sure는 stub이 만든 것이 분명한지, 두 시각은 그때의 것(틱)이다.</summary>
    internal sealed record Leftover(string Path, bool Sure, long Born, long Written);

    static void Keep(string folder, IEnumerable<Leftover> left)
    {
        var record = Path.Combine(folder, Left);
        var temporary = record + ".new";
        File.WriteAllLines(temporary, left.Select(l => string.Create(CultureInfo.InvariantCulture, $"[\"{JsonEncodedText.Encode(l.Path)}\",{(l.Sure ? "true" : "false")},{l.Born},{l.Written}]")));
        File.Move(temporary, record, overwrite: true);
    }

    static List<Leftover> Records(string record)
    {
        List<Leftover> found = [];
        foreach (var line in File.ReadLines(record))
        {
            using var json = JsonDocument.Parse(line);
            found.Add(new(json.RootElement[0].GetString()!, json.RootElement[1].GetBoolean(), json.RootElement[2].GetInt64(), json.RootElement[3].GetInt64()));
        }

        return found;
    }

    /// <summary>남이 만들어 둔 목록을 따라 지우지 않는다. 나만 볼 수 있는 폴더인데 읽히면 내 것이다. root는 모두 읽으므로 임자도 본다. Windows의 임시 폴더는 사용자마다 따로다.</summary>
    static bool IsPrivate(string folder) => OperatingSystem.IsWindows() || (File.GetUnixFileMode(folder) == Mine && LinuxFile.IsMine(folder));

    const UnixFileMode Mine = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>엔진이 적은 경로들. 호스트가 죽어 쓰다 만 줄은 뺀다. 그 경로의 것은 아직 만들어지지 않았다: 엔진은 적은 뒤에 만들게 한다.</summary>
    static HashSet<string> Paths(string file)
    {
        HashSet<string> paths = [with(StringComparer.Ordinal)];
        foreach (var line in File.ReadLines(file))
        {
            try
            {
                using var text = JsonDocument.Parse(line);
                if (text.RootElement.GetString() is { } path) paths.Add(path);
            }
            catch (JsonException)
            {
            }
        }

        return paths;
    }

    /// <summary>
    /// 끝난 호스트가 새로 만든 것을 지운다. 엔진은 없던 것을 만들기 직전에만 적으므로, 적힌 것이 지금 있으면 그 뒤에 생긴 것이다. 그래도 시각이 이 실행 안이 아니면 두고 알린다.
    /// Windows는 지운 파일을 15초 안에 같은 이름으로 다시 만들면 예전에 생긴 시각을 물려주므로(tunneling) 고친 시각이 이 실행 안이어도 된다. 링크는 그것만 지우고 따라가지 않으며,
    /// 폴더는 비었을 때만 지운다.
    /// </summary>
    public static void Sweep(TextWriter stderr, string stub, string made, DateTime from)
    {
        var left = Sweep(Paths(made), (_, born, written) => born >= from || written >= from);
        if (left.Count == 0) return;
        var folder = Path.GetDirectoryName(made)!;
        var record = Path.Combine(folder, Left);
        Keep(folder, [.. File.Exists(record) ? Records(record) : [], .. left]);
        Tell(stderr, $"the run on stub \"{stub}\"", left, record);
    }

    /// <summary>지우지 못했거나 지워도 되는지 모르는 것을 돌려준다.</summary>
    static List<Leftover> Sweep(IEnumerable<string> paths, Func<string, DateTime, DateTime, bool> isBorn)
    {
        List<Leftover> left = [];
        var patient = true;
        // 폴더의 고친 시각은 안의 것을 지우면 바뀌므로 먼저 모두 읽는다. 없는 것의 시각은 1601년이다.
        Dictionary<string, (DateTime Born, DateTime Written)> times = [with(StringComparer.Ordinal)];
        foreach (var path in paths) times[path] = (File.GetCreationTimeUtc(path), File.GetLastWriteTimeUtc(path));
        // 긴 것부터면 안의 것이 폴더보다 먼저다.
        foreach (var path in times.Keys.OrderByDescending(p => p.Length).ThenBy(p => p, StringComparer.Ordinal))
        {
            var born = isBorn(path, times[path].Born, times[path].Written);
            Leftover here = new(path, born, times[path].Born.Ticks, times[path].Written.Ticks);
            try
            {
                FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
                if (!info.Exists && info.LinkTarget is null) continue;
                // 만든 뒤에 위의 폴더가 링크로 바뀌었으면 다른 곳의 것이다.
                if (!born || HasLinkAbove(path) || (info is DirectoryInfo { LinkTarget: null } folder && folder.EnumerateFileSystemInfos().Any()))
                {
                    left.Add(here with { Sure = false });
                    continue;
                }

                if (info is FileInfo { LinkTarget: null, IsReadOnly: true } file) file.IsReadOnly = false;
                Delete(info, patient);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                left.Add(here);
                // 하나가 잡혀 있으면 다른 것도 같은 까닭일 때가 많다. 파일마다 기다리지 않는다.
                patient = false;
            }
        }

        return left;
    }

    /// <summary>백신이나 색인처럼 잠깐 열어 보는 프로그램이 있으면 지우지 못한다. 남으면 다음 명령의 판정을 바꾸므로 조금 기다려 본다. 횟수는 가설이다.</summary>
    static void Delete(FileSystemInfo info, bool patient)
    {
        for (var left = patient ? 20 : 0; ; left--)
        {
            try
            {
                info.Delete();
                return;
            }
            catch (IOException) when (left > 0)
            {
                Thread.Sleep(25);
            }
        }
    }

    static void Tell(TextWriter stderr, string who, List<Leftover> left, string record)
    {
        if (left.Count == 0) return;
        const int shown = 5;
        lock (stderr)
            stderr.Write($"proofmark: {who} may have made these, and Proofmark could not be sure or could not delete them: {string.Join(", ", left.Select(l => l.Path).Order(StringComparer.Ordinal).Take(shown))}{(left.Count > shown ? $", and {left.Count - shown} more" : "")}. Look at them and delete what the tests do not need. While they stay, a property that fails after it looks at one is not proven. If they are your own files, delete {record} instead.\n");
    }

    static bool HasLinkAbove(string path)
    {
        for (var at = Path.GetDirectoryName(path); at is not null; at = Path.GetDirectoryName(at))
            if (new DirectoryInfo(at).LinkTarget is not null) return true;
        return false;
    }
}
