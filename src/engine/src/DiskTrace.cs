using System.Collections.Concurrent;
using System.ComponentModel.Design.Serialization;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Proofmark;

/// <summary>
/// stub 실행(#226)이 앞 실행이 디스크에 남긴 것을 보았는지 가린다. 거부는 "구현 실행과 같은 상태에서 본문만 달랐다"는 뜻이다. 구현 실행이 시작된 뒤 생기거나 바뀐 파일을
/// 테스트가 보았으면 상태가 같지 않으므로, 그 뒤에 난 실패는 stub 때문이라고 말할 수 없다.
/// CLI가 stub 실행의 사본에서 사용자 어셈블리의 파일 API 호출을 감싸 두고, 감싼 코드가 부르기 직전에 여기로 경로를 넘긴다(CLI의 DiskProbe).
/// <list type="bullet">
/// <item>이 프로세스가 통째로 새로 쓴 파일은 제 것이다. 그 전에 있던 내용은 읽을 수 없다.</item>
/// <item>덧붙이거나 고치려고 열기만 한 파일은 읽을 때 센다. 적기만 하는 로그는 판정에 닿지 않는다.</item>
/// <item>본 property의 결과에 적는다(<see cref="StubRun.Left"/>). 정적 필드에 담아 두어 다른 property가 보게 되면 여기서는 모르지만, 원래 코드로 되돌려도 같은 것이 보이므로 그것을 거부로 세지 않는다.</item>
/// </list>
/// 보지 못하는 것은 CLI README의 한계에 있다.
/// </summary>
internal static class DiskTrace
{
    /// <summary>감싼 코드가 AppContext에서 이 이름으로 <c>Action&lt;string, object&gt;</c>를 찾는다. 첫 인자는 하는 일, 둘째는 경로나 객체다.</summary>
    const string Key = "Proofmark.Disk";

    static readonly StringComparer Paths = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    /// <summary>링크를 푼 경로마다, 이 프로세스가 처음 만났을 때 앞 실행의 것이었는가.</summary>
    static readonly ConcurrentDictionary<string, bool> Known = [with(Paths)];

    /// <summary>적은 경로마다 <see cref="Follow"/>의 답. 되풀이하는 호출이 폴더의 깊이만큼 디스크에 묻지 않게 기억한다.</summary>
    static readonly ConcurrentDictionary<string, (string Real, string? Link)> Ways = [with(Paths)];

    /// <summary>이 실행이 링크를 만들거나 없앴다. 그 뒤로는 같은 경로가 다른 것을 가리킬 수 있어 기억해 둔 것을 쓰지 않는다.</summary>
    static volatile bool relinks;
    static readonly Lock Gate = new();
    static (DateTime From, DateTime To, string Copy, string Original)? window;

    /// <summary>다음에 여는 파일의 FileMode나 append. 감싼 코드가 같은 스레드에서 바로 앞에 넘긴다.</summary>
    [ThreadStatic]
    static object? mode;

    /// <summary>다음에 여는 파일의 FileAccess. <see cref="mode"/>와 같다.</summary>
    [ThreadStatic]
    static FileAccess? access;

    /// <summary>
    /// 지켜보기 시작한다. 세워 둔 호스트에서는 Main 전에 CLI의 훅이 부르고, 아니면 생성된 모듈 초기화가 부른다. 여러 번 불러도 된다.
    /// </summary>
    public static void Watch()
    {
        if (RunVariables.Get(ResultFormat.StubDiskVariable) is not { Length: > 0 } text || text.Split('\n') is not [var from, var copy, var original]) return;
        lock (Gate)
        {
            if (window is not null) return;
            DateTime began = new(long.Parse(from, CultureInfo.InvariantCulture), DateTimeKind.Utc);
            OutsideGuard.Watch(copy, original);
            window = (began, DateTime.UtcNow, copy.Length == 0 ? "" : OutsideGuard.Real(copy), original.Length == 0 ? "" : OutsideGuard.Real(original));
            StubShadow.Watch();
            AppContext.SetData(Key, (Action<string, object?>)Note);
        }
    }

    /// <summary>이 스레드의 이번 호출이 더 알릴 수 있는가. 인자를 넘겼거나(<see cref="Handed"/>) 막혔으면 다음 알림은 새 호출의 것이다.</summary>
    [ThreadStatic]
    static bool isMidway;

    /// <summary>이 스레드의 호출이 다 알리고 인자를 넘긴다.</summary>
    public static void Handed() => isMidway = false;

    public static void Note(string kind, object? value)
    {
        OutsideGuard.Forget(isNew: !isMidway);
        isMidway = false;
        Look(kind, value);
        isMidway = true;
    }

    static void Look(string kind, object? value)
    {
        // .NET이 바로 여는 파일의 주소다(XmlUrlResolver.GetEntity). 열 자리의 주소로 바꿔 넘긴다. 다른 주소는 파일이 아니다.
        if (value is Uri { IsAbsoluteUri: true, IsFile: true } address)
        {
            StubShadow.Forget();
            StubShadow.Tell(address, StubShadow.Opening(address));
            return;
        }

        // 만드는 법을 적어 둔 것이면 거기에 담긴 인자를 본다.
        if (kind == ResultFormat.DiskObject && value?.GetType().Name == nameof(InstanceDescriptor)) (kind, value) = (ResultFormat.DiskAny, Given(value));
        if (Turn.IsClosed) Turn.Before(kind, value);
        if (kind == ResultFormat.DiskMode && value is FileAccess given)
        {
            access = given;
            return;
        }

        if (kind == ResultFormat.DiskUnseen)
        {
            StubShadow.Hand(value);
            return;
        }

        if (value is Environment.SpecialFolder standard)
        {
            if (mode is Environment.SpecialFolderOption.Create) MakeStandard(standard);
            mode = null;
            return;
        }

        // 옮겼다는 알림은 그 호출에 넘긴 것을 본다.
        if (kind != ResultFormat.DiskMoved && !kind.StartsWith(ResultFormat.Sqlite, StringComparison.Ordinal)) StubShadow.Forget();
        var writes = kind != ResultFormat.DiskOpen || Writes(mode, access);
        if (kind != ResultFormat.DiskMode)
        {
            access = null;
            OutsideGuard.Check(kind, value, writes);
            if (kind is ResultFormat.OutsideInvoke or ResultFormat.OutsideBlind or ResultFormat.OutsideMember or ResultFormat.OutsideType or ResultFormat.OutsideBinder or ResultFormat.DiskFilled or ResultFormat.OutsideNamed or ResultFormat.OutsideHost or ResultFormat.OutsidePort || kind.StartsWith(ResultFormat.Sqlite, StringComparison.Ordinal) || kind.StartsWith(ResultFormat.Postgres, StringComparison.Ordinal)) return;
        }

        try
        {
            if (kind == ResultFormat.DiskMode)
            {
                mode = value;
                return;
            }

            // 리플렉션으로 넘기는 인자.
            if (value is object?[] arguments)
            {
                foreach (var argument in arguments)
                {
                    if (argument is not (string or FileSystemInfo) || PathOf(argument, kind) is not { } named) continue;
                    // 배열 안의 경로는 바꾸지 않는다.
                    if (StubShadow.Of(named) is not null) OutsideGuard.Block($"use {named} through reflection");
                    See(named, shadows: false);
                }

                return;
            }

            var opening = mode;
            mode = null;
            if (PathOf(value, kind) is not { } path)
            {
                // 바로 뒤에 바꿀지 다시 묻지 않게 한다.
                if (value is not null && StubShadow.IsOn) StubShadow.Tell(value, value);
                return;
            }

            switch (kind)
            {
                // 옮기는 링크가 가리키는 것은 보지도 쓰지도 않는다.
                case ResultFormat.DiskSee or ResultFormat.DiskOwn when StubShadow.Keeps(value):
                    break;
                case ResultFormat.DiskOwn:
                    Own(path, opening);
                    StubShadow.Pass(path);
                    break;
                case ResultFormat.DiskOpen:
                    Open(path, opening);
                    if (writes) StubShadow.Pass(path);
                    break;
                // 링크 자신을 지우거나 옮기거나 보는 것이다. 가리키는 것이 사본으로 갔어도 링크는 제자리에 있다.
                case ResultFormat.DiskRemove or ResultFormat.DiskItself when OutsideGuard.IsLink(path):
                    StubShadow.Keep(value!);
                    if (kind == ResultFormat.DiskRemove) relinks = true;
                    else if (Follow(path).Link is { } link) StubRun.Left(link);
                    break;
                // 푸는 것에도 링크가 들어 있을 수 있다.
                case ResultFormat.DiskLink or ResultFormat.DiskInto:
                    relinks = true;
                    break;
                case ResultFormat.DiskRemove or ResultFormat.DiskMade or ResultFormat.DiskMake or ResultFormat.OutsideLoad:
                    break;
                case ResultFormat.DiskWatch:
                    // 이 호스트가 쓰는 것은 보낸 자리에서만 알려 온다.
                    if (StubShadow.Of(path) is null) StubShadow.Ask(path);
                    break;
                case ResultFormat.DiskGo:
                    See(path);
                    // 원본에도 있으면 거기에 머문다. 이름만 적은 경로는 감싼 호출마다 보낸 자리로 가고, 감싸지 않은 것이 말하는 현재 폴더는 사용자가 정한 것이다.
                    if (StubShadow.Of(path) is { } place && Directory.Exists(place) && Directory.Exists(path)) StubShadow.Tell(value!, value!);
                    break;
                case ResultFormat.DiskList or ResultFormat.DiskTree:
                    See(path);
                    if (StubShadow.Of(path) is null && (NewIn(path, kind == ResultFormat.DiskTree) ?? StubShadow.HiddenIn(path, kind == ResultFormat.DiskTree)) is { } entry)
                    {
                        if (StubShadow.Ask(path)) StubRun.Withhold(entry);
                        else StubRun.Left(entry);
                    }

                    if (opening is string typed) StubShadow.List(typed);
                    break;
                default:
                    See(path);
                    if (kind == ResultFormat.DiskSee) StubShadow.Look(value!);
                    // 폴더를 받아 안의 파일을 읽는 것(압축하기)이다. 보낸 것은 거기에 없고, 앞 실행이 남긴 것이 있다.
                    if (kind == ResultFormat.DiskAny && StubShadow.Of(path) is null && StubShadow.HiddenIn(path, deep: true) is { } hidden) StubRun.Left(hidden);
                    break;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException or ObjectDisposedException)
        {
            // 볼 수 없는 경로다. 감싼 호출이 스스로 같은 까닭으로 실패한다.
        }
    }

    /// <summary>만드는 법을 적어 둔 것이 넘길 인자들. 이것을 쓰지 않는 앱이 그 어셈블리를 불러오지 않도록 따로 두고, 부르는 쪽이 이름으로 먼저 가린다.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static object?[]? Given(object value) => value is InstanceDescriptor described ? [.. described.Arguments.Cast<object?>()] : null;

    /// <summary>
    /// 없으면 만들라고 하며 사용자의 표준 폴더(문서, 음악)를 묻는다. 넘긴 것이 경로가 아니라 다른 자리로 보낼 수 없다. 그래서 앞 실행이 만든 것이면 사본의 자리에 대신 만들어 두고, 허락한 폴더에 없는 것이면 막는다.
    /// </summary>
    static void MakeStandard(Environment.SpecialFolder folder)
    {
        if (Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify) is not { Length: > 0 } path) return;
        OutsideGuard.Check(ResultFormat.DiskMake, path, writes: true);
        if (StubShadow.Of(path) is not { } place) return;
        if (!Directory.Exists(path)) OutsideGuard.Block("make " + path + " as a standard folder");
        Directory.CreateDirectory(place);
    }

    /// <summary>
    /// 여는 방법이 바꾸거나 만들 수 있는 것인가. FileAccess를 받지 않는 FileStream의 생성자와 File.Open은 읽고 쓰려고 연다. FileStreamOptions는 제 값을 안다.
    /// </summary>
    static bool Writes(object? opening, FileAccess? given)
    {
        if (opening is FileStreamOptions options) return options.Mode != FileMode.Open || (options.Access & FileAccess.Write) != 0;
        return opening is not FileMode.Open || given is null || (given & FileAccess.Write) != 0;
    }

    /// <summary>경로가 아닐 수 있는 인자(파일 이름을 받는 다른 API의 문자열)는 그 이름의 것이 있을 때만 경로다.</summary>
    static string? PathOf(object? value, string kind) => value switch
    {
        string when kind == ResultFormat.DiskObject => null,
        string { Length: > 0 } text when kind != ResultFormat.DiskAny || Path.Exists(text) || text.StartsWith("file:", StringComparison.OrdinalIgnoreCase) || StubShadow.IsSent(text) => StubShadow.FullPath(text),
        FileSystemInfo info => info.FullName,
        FileStream { CanRead: true } stream when Path.IsPathRooted(stream.Name) => stream.Name,
        _ => null,
    };

    static void Own(string path, object? opening)
    {
        var real = OutsideGuard.Real(path);
        // new StreamWriter(path, append: true)는 새로 쓰는 것이 아니다.
        if (opening is true) First(real);
        else Known[real] = false;
    }

    static void Open(string path, object? opening)
    {
        var how = opening switch { FileMode given => given, FileStreamOptions options => options.Mode, _ => FileMode.OpenOrCreate };
        if (how is FileMode.Create or FileMode.CreateNew or FileMode.Truncate) Known[OutsideGuard.Real(path)] = false;
        else if (how == FileMode.Open) See(path);
        else First(OutsideGuard.Real(path));
    }

    /// <summary>적는 이름은 링크가 아니라 정말 본 것의 이름이다. <paramref name="shadows"/>가 거짓이면 부르는 쪽이 경로를 바꿀 수 없다.</summary>
    public static void See(string path, bool shadows = true)
    {
        var (real, link) = Follow(path);
        var isSent = StubShadow.Of(path) is not null;
        var isLeft = !isSent && First(real);
        if (isSent ? StubShadow.Lacks(path) : isLeft && shadows && StubShadow.Ask(path)) StubRun.Withhold(real);
        else if (isLeft) StubRun.Left(real);
        else if (link is not null) StubRun.Left(link);
    }

    /// <summary>
    /// 그 경로가 정말 가리키는 것과, 지나는 링크 가운데 앞 실행이 남긴 것. 링크의 시각은 가리키는 것이 언제 바뀌었는지 말해 주지 않으므로 둘을 따로 본다: 앞 실행이 남긴 링크로는 옛것을 보아도 그 실행 덕에 본 것이다.
    /// 이 호스트만의 폴더로 가는 링크는 앞 실행이 남긴 것일 수 없다.
    /// </summary>
    static (string Real, string? Link) Follow(string path)
    {
        return relinks ? Find(path) : Ways.GetOrAdd(path, Find);

        static (string, string?) Find(string path)
        {
            var real = OutsideGuard.Real(path);
            string? left = null;
            if (real != path && !OutsideGuard.IsPrivate(real)) FolderCopy.Follow(path, link => left ??= !OutsideGuard.IsMine(link) && (IsNewFile(link) || OutsideGuard.LeftHere(link) is not null) ? link : null);
            return (real, left);
        }
    }

    /// <summary>앞 실행이 남긴 링크를 지나는 경로인가.</summary>
    public static bool IsByLeftLink(string path) => Follow(path).Link is not null;

    /// <summary>이 명령 안에 생기거나 바뀌었는가. 구현 실행이 끝난 뒤에 다른 프로그램이 더 썼어도 그렇다.</summary>
    public static bool IsWritten(string path) => OutsideGuard.LeftAt(path) is not null || (window is var (from, _, _, _) && (File.GetCreationTimeUtc(path) >= from || File.GetLastWriteTimeUtc(path) >= from));

    /// <summary>폴더나 파일이 이 명령 안에 생겼는가. 고친 시각은 안의 것이 바뀔 때마다 바뀐다.</summary>
    public static bool IsBorn(string folder) => window is var (from, _, _, _) && (LinuxFile.Born(folder) >= from || OutsideGuard.LeftAt(folder) is not null);

    /// <summary>원래 출력 폴더나 그 사본이 그 안에 있는가.</summary>
    public static bool HoldsOutput(string folder) => window is not var (_, _, copy, original) || OutsideGuard.IsIn(OutsideGuard.Real(copy), folder) || OutsideGuard.IsIn(OutsideGuard.Real(original), folder);

    /// <summary>이 프로세스가 그 경로(링크를 푼 것)를 처음 만났을 때 앞 실행의 것이었는가. 그 뒤에 이 프로세스가 덧붙여도 바뀌지 않는다.</summary>
    static bool First(string path) => Known.GetOrAdd(path, static path => IsLeftover(path));

    static bool IsLeftover(string path)
    {
        if (Judge.On && OutsideGuard.IsOwn(path)) return IsLate(path);
        if (StubShadow.Holds(path)) return false;
        if (OutsideGuard.LeftAt(path) is not null && Path.Exists(path)) return true;
        path = Counterpart(path);
        // 폴더의 고친 시각은 안의 파일이 생기고 지워질 때마다 바뀐다. 폴더가 있는지만 본 것이므로 생긴 시각만 본다.
        return Directory.Exists(path) ? IsNew(LinuxFile.Born(path)) : File.Exists(path) && IsNewFile(path);
    }

    /// <summary>파일이나 링크 자신이 앞 실행 동안 생기거나 바뀌었는가. Windows는 지운 이름을 바로 다시 만들면 앞의 것이 생긴 시각을 준다.</summary>
    static bool IsNewFile(string path) => IsNew(File.GetCreationTimeUtc(path)) || IsNew(File.GetLastWriteTimeUtc(path));

    /// <summary>
    /// 이 호스트의 사본에 있지만, 구현 실행이 고친 뒤에 베껴진 파일인가. 사본은 사용자의 테스트가 도는 동안 만들므로 그 답이 들어올 수 있다. 전부터 있던 파일만 여기에 온다: 그동안 생긴 것은 CLI가
    /// 사본에 넣지 않는다(StubApp). CLI가 고쳐 쓴 파일도 새것이지만 그 원본은 옛것이다.
    /// </summary>
    static bool IsLate(string path)
    {
        if (window is not var (from, to, copy, _) || copy.Length == 0 || !OutsideGuard.IsIn(OutsideGuard.Real(path), OutsideGuard.Real(copy)) || !File.Exists(path)) return false;
        // SQLite는 고친 것을 옆의 파일에만 두고 끝날 수 있다.
        return IsLate(path) || FolderCopy.SqliteParts.Any(part => IsLate(path + part));

        // 사본은 이 호스트가 시작하기 전에 다 만들었다. 문(Turn)이 열린 때와는 상관없다.
        bool IsLate(string file) => File.GetLastWriteTimeUtc(file) is var written && written >= from && written < to && File.GetLastWriteTimeUtc(Counterpart(file)) >= from;
    }

    /// <summary>목록을 본 폴더에 새로 생긴 것 하나.</summary>
    static string? NewIn(string folder, bool deep)
    {
        folder = OutsideGuard.Real(folder);
        if (StubShadow.Holds(folder) || (Judge.On && OutsideGuard.IsOwn(folder))) return null;
        folder = Counterpart(folder);
        if (!Directory.Exists(folder)) return null;
        var options = new EnumerationOptions { RecurseSubdirectories = deep, IgnoreInaccessible = true, AttributesToSkip = 0 };
        return Directory.EnumerateFileSystemEntries(folder, "*", options).FirstOrDefault(entry =>
            (IsNew(Directory.Exists(entry) ? LinuxFile.Born(entry) : File.GetCreationTimeUtc(entry)) || OutsideGuard.LeftHere(entry) is not null) && !entry.Contains(ResultFormat.CopyMark, StringComparison.Ordinal) && !(Known.TryGetValue(entry, out var left) && !left));
    }

    static bool IsNew(DateTime time) => window is var (from, to, _, _) && time >= from && time < Turn.SeenFrom(to);

    /// <summary>이 호스트가 도는 출력 폴더의 사본에 있는 경로(링크를 푼 것)는 원래 폴더의 것으로 본다. 사본의 파일은 모두 방금 만든 것이라 시각이 말해 주지 않는다.</summary>
    static string Counterpart(string path)
    {
        if (window is not var (_, _, copy, original) || copy.Length == 0) return path;
        var relative = Path.GetRelativePath(copy, path);
        return relative == "." ? original : Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? path : Path.Combine(original, relative);
    }
}
