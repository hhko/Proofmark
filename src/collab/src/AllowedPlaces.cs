using System.Globalization;
using System.Net;
using System.Security;

namespace Proofmark.Cli;

/// <summary>
/// 테스트 프로젝트가 적은 시험용 자리(#236, <see cref="ResultFormat.StubHosts"/>와 <see cref="ResultFormat.StubFolders"/>). 서버는 이름만 엔진에 넘긴다. 폴더는 여기서 한 번 베껴 두고
/// (<see cref="Copy"/>) 호스트마다 그것을 다시 베낀다(엔진의 StubShadow). 그래서 호스트가 모두 같은 내용에서 시작하고, 그 사이 다른 프로그램이 원본을 바꿔도 달라지지 않는다.
/// </summary>
internal sealed class AllowedPlaces : IDisposable
{
    /// <summary>다른 프로그램이 쓰는 중이라 베끼지 못했을 때 모두 몇 번 해 보는가. 잠깐 쓰고 마는 프로그램을 넘기려는 것이고, 가설이다.</summary>
    const int MostCopies = 3;

    static readonly StringComparison Paths = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    readonly List<string> hosts, folders;
    readonly Dictionary<string, string?> sent = [with(StringComparer.Ordinal)];
    readonly List<string> problems = [];
    readonly List<FileStream> held = [];
    string? masters;

    AllowedPlaces(List<string> hosts, List<string> folders) => (this.hosts, this.folders) = (hosts, folders);

    /// <summary>엔진에 넘길 두 줄: 호스트들, 폴더들(<see cref="ResultFormat.StubAllowVariable"/>).</summary>
    public string Lines => string.Join(';', hosts) + "\n" + string.Join(';', folders);

    /// <summary>호스트마다의 폴더로 보낼 경로(링크를 푼 것)와, 시작할 내용을 베껴 둔 곳. 아직 없는 폴더면 null이고, 없는 채로 시작한다.</summary>
    public IReadOnlyDictionary<string, string?> Sent => sent;

    /// <summary>적힌 폴더를 모두 보낼 수 있는가.</summary>
    public bool IsWhole => folders.TrueForAll(folder => Covers(FolderCopy.Real(folder)));

    /// <summary>사용자에게 알릴 것. 구현 실행이 폴더를 만들 수 있으므로, 그것이 끝난 뒤에 묻는다.</summary>
    public IEnumerable<string> Problems => problems.Concat(folders.Where(folder => !Directory.Exists(folder)).Select(static folder => $"{ResultFormat.StubFolders} names {folder}, and there is no such folder, so it allows nothing. Check the name."));

    /// <summary>테스트 프로젝트가 적은 것을 읽는다. "모두"를 뜻하거나 다른 프로그램이 쓰는 곳이면 던진다.</summary>
    public static AllowedPlaces Of(TestHost host)
    {
        var app = Path.Combine(host.Folder, host.App + ".dll");
        List<string> Values(string name) => [.. (ProductAssemblies.Metadata(app, name) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        AllowedPlaces places = new(Values(ResultFormat.StubHosts), Values(ResultFormat.StubFolders));
        // 이 컴퓨터의 주소만 적으면 개발에 쓰는 DB와 서비스까지 모두 열린다.
        foreach (var name in places.hosts.Where(h => h.Trim('[', ']') is var bare && (bare.Equals("localhost", StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(bare, out var address) && IPAddress.IsLoopback(address)))))
            throw new InvalidOperationException($"{ResultFormat.StubHosts} has '{name}' without a port, which is every database and service on this computer. Give the port of the one made for tests, such as localhost:5432.");
        foreach (var name in places.hosts.Where(h => h.IndexOfAny(['*', '/', '%', ' ']) >= 0 || h.StartsWith("0.0.0.0", StringComparison.Ordinal) || h.StartsWith("[::]", StringComparison.Ordinal) || h == "::"))
            throw new InvalidOperationException($"{ResultFormat.StubHosts} has '{name}'. Give one host, such as localhost:5432.");
        string[] kept =
        [
            host.Folder, Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
            .. ((Environment.SpecialFolder[])[Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.System]).Select(Environment.GetFolderPath).Where(f => f.Length > 0),
        ];
        foreach (var folder in places.folders.Where(f => !Path.IsPathFullyQualified(f) || kept.Any(k => Path.GetRelativePath(f, k) is var inside && inside != k && inside.Split(Path.DirectorySeparatorChar)[0] != "..")))
            throw new InvalidOperationException($"{ResultFormat.StubFolders} has '{folder}', which is or holds a folder that other programs use (your home folder, the temporary folder, a system folder) or the build output. Give a folder made for tests.");
        return places;
    }

    /// <summary>
    /// 폴더마다 지금의 내용을 <paramref name="to"/>에 베껴 둔다(<see cref="FolderCopy.MakeStable"/>). 베끼지 못한 폴더는 보내지 않고, 그 폴더를 바꾸는 property는 막힌 채로 둔다.
    /// </summary>
    /// <param name="started">구현 실행이 시작된 때. 그 뒤에 생긴 것은 베끼지 않는다.</param>
    public void Copy(string to, DateTime started)
    {
        masters = to;
        // 위의 폴더부터면 그 안의 것은 이미 담겼다.
        foreach (var path in folders.Select(FolderCopy.Real).Order(StringComparer.Ordinal))
        {
            if (Covers(path) || File.Exists(path)) continue;
            if (!Directory.Exists(path) || FolderCopy.IsBornSince(new DirectoryInfo(path), started))
            {
                sent[path] = null;
                continue;
            }

            var source = Path.Combine(to, sent.Count.ToString(CultureInfo.InvariantCulture));
            try
            {
                CopyPatiently(path, source, started);
                sent[path] = source;
            }
            catch (Exception error) when (IsAccess(error))
            {
                FolderCopy.Delete(source);
                problems.Add($"{path} ({ResultFormat.StubFolders}) could not be copied, so no property that changes it is proven: {CauseOf(error).Message}");
            }
        }
    }

    static void CopyPatiently(string path, string source, DateTime started)
    {
        for (var left = MostCopies - 1; ; left--)
        {
            try
            {
                FolderCopy.MakeStable(path, source, started);
                return;
            }
            catch (Exception error) when (left > 0 && IsAccess(error))
            {
                FolderCopy.Delete(source);
            }
        }
    }

    /// <summary>
    /// 감싸지 않은 코드가 언제 파일을 읽는지 모르는 앱(<see cref="StubApp.ReadsUnseen"/>)에서만, stub이 도는 동안 원본을 아무도 읽지 못하게 열어 둔다. 읽히면 stub이 사본에 쓴 것과 달라서 약한 property가
    /// 떨어질 수 있다. 다른 프로그램이 거기에 쓰는 것은 Windows에서는 막지 않는다. 다른 운영체제에는 그런 구별이 없어 배타로 연다(.NET끼리만 지키는 flock이다). 이 프로세스가 죽으면 운영체제가 푼다.
    /// </summary>
    public void Hide()
    {
        foreach (var path in sent.Keys.Where(Directory.Exists).ToList())
        {
            List<FileStream> open = [];
            try
            {
                foreach (var file in Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false }).Where(IsOpenable))
                    open.Add(new(file, FileMode.Open, FileAccess.Read, OperatingSystem.IsWindows() ? FileShare.Write | FileShare.Delete : FileShare.None, 1));
                held.AddRange(open);
            }
            catch (Exception error) when (IsAccess(error))
            {
                foreach (var file in open) file.Dispose();
                sent.Remove(path);
                problems.Add($"{path} ({ResultFormat.StubFolders}) is in use, so no property that changes it is proven: {CauseOf(error).Message}");
            }
        }
    }

    /// <summary>열어도 되는 것인가. Unix의 이름 있는 파이프는 열면 상대가 올 때까지 멈춘다. 빈 파일과 가릴 수 없어 빈 것은 모두 뺀다.</summary>
    static bool IsOpenable(string file) => OperatingSystem.IsWindows() || new FileInfo(file).Length > 0;

    /// <summary>베껴 둔 폴더에 그 시각(UTC의 Ticks) 뒤에 바뀐 것이 있는가. 있으면 무엇을 베꼈는지 모른다. 지운 것은 그것이 있던 폴더의 시각으로 안다.</summary>
    public bool IsWrittenSince(long time)
    {
        try
        {
            return sent.Where(s => s.Value is not null).Select(s => new DirectoryInfo(s.Key)).Any(folder => folder.LastWriteTimeUtc.Ticks >= time
                || folder.EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false }).Any(entry => entry.LastWriteTimeUtc.Ticks >= time));
        }
        catch (Exception error) when (IsAccess(error))
        {
            return true;
        }
    }

    bool Covers(string path) => sent.Keys.Any(entry => path.StartsWith(entry, Paths) && (path.Length == entry.Length || path[entry.Length] == Path.DirectorySeparatorChar));

    static Exception CauseOf(Exception error) => error is AggregateException many ? many.Flatten().InnerExceptions[0] : error;

    static bool IsAccess(Exception error) => CauseOf(error) is IOException or UnauthorizedAccessException or SecurityException;

    public void Dispose()
    {
        foreach (var file in held) file.Dispose();
        held.Clear();
        if (masters is not null) FolderCopy.Delete(masters);
    }
}
