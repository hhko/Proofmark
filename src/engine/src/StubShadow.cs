using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Enumeration;
using System.Reflection;
using System.Resources;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace Proofmark;

/// <summary>
/// 원본을 바꾸지 않고 stub을 돌리려고 경로를 이 호스트만의 폴더로 보낸다(#226). 막기만 하면 고정 로그나 테스트용 DB 하나가 앱 전체의 증명을 막는다. 바꾸지 않은 제품도 같은 상태에서
/// 통과해야 stub의 실패를 센다. 두 가지다.
/// <list type="bullet">
/// <item>이 명령의 구현 실행이 쓴 고정 경로: 아무것도 없는 데서 시작한다. 구현이 처음 돈 때의 상태이고, 앞 실행이 남긴 것이 판정에 닿지 않는다. 처음 닿을 때 찾는다(<see cref="Ask"/>). 쓴 것인지는 시각으로
/// 안다. 전부터 있던 파일도 구현이 고쳤으면 보낸다: 빈 곳에서 원래 코드가 통과하면 옛 내용에 기대지 않는 것이고, 통과하지 못하면 거부로 세지 않는다. 고치지 않은 것은 막는다.</item>
/// <item>테스트 프로젝트가 허락한 폴더(<see cref="StubAllowed"/>): 지금의 내용으로 시작한다. 구현 실행이 만든 파일은 뺀다. CLI가 한 번 베껴 둔 것을 호스트마다, 처음 닿을 때 다시 베낀다.</item>
/// </list>
/// CLI의 DiskProbe가 감싼 호출에 넘기는 경로를 바꾼다(<see cref="Redirect"/>). 감싸지 않은 ASP.NET Core에 보낸 것이 든 폴더를 넘기면, 보낸 것만 여기의 것이고 나머지는 원본으로 이어지는
/// 폴더를 대신 넘긴다(<see cref="Hand"/>). 사용자의 코드는 보낸 자리를 몰라야 한다: 돌려받은 경로를 제가 넘긴 것과 견주거나 앞부분을 잘라 내는 맞는 코드가 원래대로도 통과하지 못하게 된다. 그래서 호출이 돌려준
/// 것과 던진 예외에서 보낸 자리를 사용자가 적은 경로로 되돌린다(<see cref="Back"/>).
/// </summary>
internal static class StubShadow
{
    /// <summary>감싼 코드가 AppContext에서 이 이름으로 <c>Func&lt;object, object&gt;</c>를 찾는다.</summary>
    const string Key = "Proofmark.Path";

    static readonly Lock Gate = new();
    static readonly HashSet<string> Used = [with(Paths)];
    static readonly HashSet<string> Built = [with(Paths)];
    static volatile Entry[] entries = [];

    /// <summary>ASP.NET Core에 넘긴, 보낸 것이 든 폴더들. 겹친 것은 가장 위의 것이 모두 담는다.</summary>
    static volatile string[] views = [];

    /// <summary>보낸 것을 가리키는 링크들의 제자리. 볼 때 그 대신 넘기는 제 링크의 번호가 된다(<see cref="Twin"/>).</summary>
    static volatile string[] links = [];

    /// <summary>그 링크마다, 제 링크를 만들 때의 모습과 제 링크. 만들지 못했으면 null이다.</summary>
    static readonly Dictionary<string, (string To, string Text, DateTime Time, string? Twin)> Twinned = [with(Paths)];

    /// <summary>이 실행이 지나서 쓴 링크들.</summary>
    static readonly HashSet<string> Passed = [with(Paths)];
    static string? root;
    static string? failure;
    static int world;

    /// <summary>
    /// 감싸지 않은 코드가 구현 실행이 남긴 원본을 언제 읽는지 모르는 앱이다(CLI의 StubApp). 보내는 원본을 아무도 읽지 못하게 열어 둔다. 읽히면 stub이 쓴 것과 달라서 약한 property가 떨어질 수 있다. 다른
    /// 프로그램이 거기에 쓰는 것은 Windows에서는 막지 않는다. 다른 운영체제에는 그런 구별이 없어 배타로 연다(.NET끼리만 지키는 flock이다). 프로세스가 끝나면 운영체제가 푼다.
    /// </summary>
    static bool locks;
    static readonly Dictionary<string, List<FileStream>> Held = [with(Paths)];
    static volatile bool shifted;

    /// <summary>바로 뒤의 <see cref="Redirect"/>가 이 인자(같은 객체)를 무엇으로 바꿀지. 감싼 코드가 같은 스레드에서 바로 앞에 알린 것이다.</summary>
    [ThreadStatic]
    static List<(object From, object To)>? told;

    /// <summary>이 스레드의 이번 호출에 사용자가 넘긴 경로와, 그 대신 넘긴 것.</summary>
    [ThreadStatic]
    static List<(string From, string To)>? sent;

    /// <summary>이 스레드의 이번 호출이 보기만 하는 인자.</summary>
    [ThreadStatic]
    static object? seen;

    /// <summary>보낸 것(<see cref="Entry.Path"/>이나 이어 붙인 폴더)을 사용자가 마지막으로 어떻게 적었는가. 대소문자가 다르거나 링크를 지난 것일 수 있다: macOS의 임시 폴더는 링크 아래에 있다.</summary>
    static readonly ConcurrentDictionary<string, string> Spelled = [with(Paths)];

    /// <summary>사용자의 객체마다 그 대신 넘기는 것. .NET의 객체는 처음 본 크기와 시각을 Refresh 전까지 기억하므로, 부를 때마다 새로 만들면 다른 답을 한다.</summary>
    static readonly ConditionalWeakTable<FileSystemInfo, FileSystemInfo> Twins = [];

    /// <summary>보내는 경로 하나. <paramref name="Source"/>는 시작할 내용이 있는 곳이고, 없으면 비어 있다.</summary>
    sealed record Entry(string Path, string? Source)
    {
        public bool Has(string path) => OutsideGuard.IsIn(path, Path) || (path.Length > Path.Length && OutsideGuard.IsIn(path[..Path.Length], Path) && FolderCopy.SqliteParts.Contains(path[Path.Length..]));
    }

    static StringComparer Paths => OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
    static StringComparison Comparison => OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>보낸 것들이 있는 폴더 안인가. 모두 이 호스트의 것이다. <paramref name="path"/>는 링크를 푼 것이다.</summary>
    public static bool Holds(string path) => root is not null && OutsideGuard.IsIn(path, root);

    public static void Watch()
    {
        AppContext.SetData(Key, (Func<object?, object?>)Redirect);
        AppContext.SetData(OutsideCalls.Back, (Func<object?, object?>)Back);
        AppContext.SetData(OutsideCalls.Typed, (Func<object?, object?>)Typed);
        AppContext.SetData(OutsideCalls.Full, (Func<object?, object?>)Full);
        AppContext.SetData(OutsideCalls.Later, (Func<object?, object?>)Later);
        AppContext.SetData(OutsideCalls.Resolver, (Func<object?, object?>)Resolver);
        if (RunVariables.Get(ResultFormat.StubShadowVariable)?.Split('\n') is not [{ Length: > 0 } folder, var list, var held]) return;
        root = OutsideGuard.Real(Path.GetFullPath(folder));
        locks = held.Length > 0;
        List<Entry> given = [];
        foreach (var line in File.ReadLines(list))
        {
            using var json = JsonDocument.Parse(line);
            given.Add(new(json.RootElement[0].GetString()!, json.RootElement[1].GetString()));
        }

        entries = [.. given];
    }

    public static bool IsOn => entries.Length > 0;

    /// <summary>링크를 푼 그 경로가 이 호스트의 사본으로 가는가.</summary>
    public static bool Sends(string path) => entries.Length > 0 && EntryOf(path) is not null;

    /// <summary>그 경로를 보내는 것. 겹치면 가장 위의 것이다.</summary>
    static Entry? EntryOf(string path) => entries.Where(entry => entry.Has(path)).MinBy(entry => entry.Path.Length);

    /// <summary>보낸 것이나 이어 붙인 폴더 안의 경로가 이 호스트에서 있는 자리.</summary>
    static string Place(string path)
    {
        var handed = views;
        var index = Array.FindIndex(handed, view => OutsideGuard.IsIn(path, view));
        var from = index >= 0 ? handed[index] : EntryOf(path)!.Path;
        // 보낼 것은 뒤에만 더해지므로 번호가 바뀌지 않는다.
        var name = index >= 0 ? "v" + index.ToString(CultureInfo.InvariantCulture) : Array.FindIndex(entries, entry => entry.Path == from).ToString(CultureInfo.InvariantCulture);
        return Path.Combine(root!, "w" + world.ToString(CultureInfo.InvariantCulture) + "-" + name, NameOf(from)) + path[from.Length..];
    }

    static string NameOf(string from) => Path.GetFileName(from) is { Length: > 0 } last ? last : "root";

    /// <summary><see cref="Place"/>의 반대. 글자의 <paramref name="at"/>에서 <see cref="root"/>가 끝났을 때, 그 뒤가 가리키는 보낸 것이나 이어 붙인 폴더나 링크와 그것이 끝나는 자리.</summary>
    static (string From, int End)? Origin(string text, int at)
    {
        if (!Is(Path.DirectorySeparatorChar) || !Is('w') || Number() is null || !Is('-')) return null;
        var from = Is('v') ? Number() is { } view && view < views.Length ? views[view] : null : Is('l') ? Number() is { } link && link < links.Length ? links[link] : null : Number() is { } index && index < entries.Length ? entries[index].Path : null;
        if (from is null || !Is(Path.DirectorySeparatorChar) || NameOf(from) is not { } last || string.Compare(text, at, last, 0, last.Length, Comparison) != 0) return null;
        return (from, at + last.Length);

        bool Is(char wanted)
        {
            if (at >= text.Length || text[at] != wanted) return false;
            at++;
            return true;
        }

        int? Number()
        {
            var start = at;
            while (at < text.Length && char.IsAsciiDigit(text[at])) at++;
            return int.TryParse(text.AsSpan(start, at - start), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
        }
    }

    /// <summary><paramref name="path"/>는 링크를 푼 것이다.</summary>
    static string? Target(string path)
    {
        if (EntryOf(path) is not { } entry) return null;
        Use(entry);
        return Place(path);
    }

    /// <summary>
    /// 자리가 바뀌어(<see cref="TakeShift"/>) 처음부터 다시 하는 횟수의 한도. 가설이다: 보낼 폴더가 여러 번에 걸쳐 위로 넓어지는 앱은 드물다.
    /// </summary>
    public const int MostShifts = 3;

    /// <summary>
    /// 지난번에 물은 뒤로 보낸 것의 자리가 바뀌었는가: 이미 쓰던 것을 담은 더 위의 폴더를 보내게 되었다. 그러면 앞에 쓴 것이 보이지 않으므로 그 실행은 앞뒤가 맞지 않는다. 처음부터 다시 한다(<see cref="Renew"/>).
    /// </summary>
    public static bool TakeShift()
    {
        if (!shifted) return false;
        shifted = false;
        return true;
    }

    /// <summary>이 호스트가 고친 것을 버리고 처음 내용에서 다시 시작한다. 앞의 것은 아직 열려 있을 수 있으므로 지우지 않고 새 자리에 놓는다. 이 호스트의 임시 폴더도 새것이다.</summary>
    public static void Renew()
    {
        lock (Gate)
        {
            world++;
            Used.Clear();
            Built.Clear();
            Passed.Clear();
        }

        if (RunVariables.Get(ResultFormat.StubTemporaryVariable) is not { Length: > 0 } own) return;
        var folder = Directory.CreateDirectory(Path.Combine(own, "w" + world.ToString(CultureInfo.InvariantCulture))).FullName;
        foreach (var name in OperatingSystem.IsWindows() ? (string[])["TEMP", "TMP"] : ["TMPDIR"]) Environment.SetEnvironmentVariable(name, OperatingSystem.IsWindows() ? folder : folder + "/");
    }

    /// <summary>처음 닿을 때 시작할 내용을 놓는다. 놓지 못하면 막는다: 반쯤 놓인 것을 읽게 할 수 없다.</summary>
    static void Use(Entry entry)
    {
        if (StubAllowed.RootOf(entry.Path) is not null) StubRun.Reached(ResultFormat.StubFolders + "=" + entry.Path);
        lock (Gate)
        {
            if (failure is not null) OutsideGuard.Block(failure);
            if (!Used.Add(entry.Path)) return;
            try
            {
                var place = Place(entry.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(place)!);
                if (entry.Source is { } source) FolderCopy.Make(source, place);
                // 이 명령 전부터 있던 폴더다. 안의 것은 모두 구현 실행이 썼으므로 그때는 비어 있었다.
                else if (Directory.Exists(entry.Path) && !DiskTrace.IsBorn(entry.Path)) Directory.CreateDirectory(place);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                failure = $"use {entry.Path}, which could not be copied for this run ({error.Message})";
                OutsideGuard.Block(failure);
            }
        }
    }

    /// <summary>
    /// 보낸 경로에서 읽으려는 것이 원본에는 있는데 여기에는 없는가. 비우고 시작했고 원본은 이 명령 전부터 있었으면, 여기에 새로 쓴 것이 있어도 옛 내용은 없다. 링크를 풀지 않은 경로를 받는다.
    /// </summary>
    public static bool Lacks(string path)
    {
        path = OutsideGuard.Real(path);
        return Path.Exists(path) && EntryOf(path) is { } entry && (!Path.Exists(Place(path)) || (entry.Source is null && !DiskTrace.IsBorn(path)));
    }

    /// <summary>그 경로가 가는 곳. 보내지 않으면 null. 링크를 풀지 않은 경로를 받는다.</summary>
    public static string? Of(string path)
    {
        if (entries.Length == 0) return null;
        path = OutsideGuard.Real(path);
        return Holds(path) ? null : Target(path);
    }

    /// <summary>바로 뒤에 바꿀 인자를 정해 둔다. 경로처럼 읽으면 안 되는 인자(SQLite의 이름, ASP.NET Core의 문자열)는 바꾸지 않을 때도 정한다.</summary>
    public static void Tell(object from, object to)
    {
        told ??= [];
        told.RemoveAll(one => ReferenceEquals(one.From, from));
        told.Add((from, to));
    }

    /// <summary>이 스레드의 이번 호출에 받은 그대로 넘길 것들.</summary>
    [ThreadStatic]
    static List<object>? kept;

    /// <summary>이번 호출에는 받은 그대로 넘긴다. 뒤에 오는 알림이 있어도 그렇다.</summary>
    public static void Keep(object value) => (kept ??= []).Add(value);

    public static bool Keeps(object? value) => kept?.Exists(one => ReferenceEquals(one, value)) == true;

    /// <summary>새 호출이다.</summary>
    public static void Release() => kept?.Clear();

    /// <summary>목록을 직접 만드는 객체에 넘긴 자리와, 사용자가 적은 글자. .NET은 받은 글자를 기억했다가 찾은 것마다 앞에 붙여 말한다.</summary>
    static readonly ConcurrentDictionary<string, string> Listed = [with(StringComparer.Ordinal)];

    /// <summary>바로 뒤에 넘기는 글자로 목록을 직접 만든다(<see cref="OutsideCalls.IsListing"/>). 보낸 것이면 적은 글자를 기억한다.</summary>
    public static void List(string typed)
    {
        if (entries.Length == 0 || Send(typed) is not { } to) return;
        Listed[to] = typed;
        Tell(typed, to);
    }

    /// <summary>이 스레드가 방금 넘긴 파일이나 폴더의 객체와, 그 대신 넘긴 것.</summary>
    [ThreadStatic]
    static (FileSystemInfo From, FileSystemInfo To)? passed;

    /// <summary>
    /// 감싼 호출이 파일이나 폴더를 옮겼다(<see cref="FileInfo.MoveTo(string)"/>). .NET은 옮긴 객체가 새 자리를 가리키게 하는데, 그것은 사본을 가리키는 다른 객체다. 사용자의 객체도 사용자가 적은 새 자리를
    /// 가리키게 한다. 새로 만든 객체의 필드를 모두 베낀다: .NET의 판마다 필드가 다르다.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = StubRun.NotTrimmed)]
    public static void Moved()
    {
        if (passed is not var (from, to)) return;
        passed = null;
        var written = to.ToString();
        var text = Given(written, sent) ?? written;
        if (ReferenceEquals(from, to) && text == written) return;
        var now = Named(text, to);
        for (var type = from.GetType(); type is not null; type = type.BaseType)
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) field.SetValue(from, field.GetValue(now));
        // 사용자의 객체를 그대로 넘겼으면 다음에 넘길 것을 새로 만든다.
        if (ReferenceEquals(from, to)) Twins.Remove(from);
    }

    /// <summary><paramref name="like"/>가 가리키는 것을 사용자가 적은 글자로 가리키는 새 객체. .NET의 어떤 호출은 끝에 구분자가 붙은 폴더를 돌려준다.</summary>
    static FileSystemInfo Named(string text, FileSystemInfo like)
    {
        FileSystemInfo now = like is FileInfo ? new FileInfo(text) : new DirectoryInfo(text);
        // 현재 폴더가 보낸 자리면 상대 경로도 거기를 가리킨다.
        var full = Holds(now.FullName) ? Full(now.FullName) : now.FullName;
        if (Path.EndsInDirectorySeparator(like.FullName) && !Path.EndsInDirectorySeparator(full)) full += Path.DirectorySeparatorChar;
        if (full != now.FullName) FullPathOf(now) = full;
        return now;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "FullPath")]
    static extern ref string FullPathOf(FileSystemInfo info);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_message")]
    static extern ref string? MessageOf(Exception error);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<FileName>k__BackingField")]
    static extern ref string? FileOf(FileNotFoundException error);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<FileName>k__BackingField")]
    static extern ref string? FileOf(FileLoadException error);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_fileName")]
    static extern ref string? FileOf(BadImageFormatException error);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<DirectoryPath>k__BackingField")]
    static extern ref string? FolderOf(DirectoryNotFoundException error);

    /// <summary>
    /// 감싼 호출이 돌려준 것. .NET은 받은 글자에 이름을 이어 붙여 돌려주므로, 이번 호출에 사용자가 적은 글자로 되돌린다: 상대 경로를 넘겼으면 상대 경로다. 예외는 <see cref="Show"/>대로 고치고 그대로 준다.
    /// </summary>
    static object? Back(object? value) => Shown(value, sent);

    /// <summary>받은 글자와 상관없이 완전한 경로를 돌려주는 것.</summary>
    static object? Full(object? value) => Shown(value, null);

    /// <summary>직접 만든 목록에서 찾은 것의 경로. 목록을 만들 때 적은 글자 뒤에 이름을 붙인 것이다.</summary>
    static object? Typed(object? value)
    {
        if (value is not string text || root is null || !text.StartsWith(root, Comparison)) return value;
        var known = Listed.GetAlternateLookup<ReadOnlySpan<char>>();
        for (var at = text.Length; at > root.Length; at--)
            if ((at == text.Length || Path.EndsInDirectorySeparator(text.AsSpan(0, at)) || Path.EndsInDirectorySeparator(text.AsSpan(0, at + 1))) && known.TryGetValue(text.AsSpan(0, at), out var typed)) return typed + text[at..];
        return Full(text);
    }

    static object? Shown(object? value, List<(string From, string To)>? given)
    {
        // 아직 보낸 것이 없어도 바꾼다.
        if (value is not (null or string or Exception) && value.GetType().Namespace is "System.Xml" or "System.Resources") return Opener(value);
        if (entries.Length == 0) return value;
        switch (value)
        {
            case string text:
                return Given(text, given) ?? Full(text);
            case FileSystemInfo info:
                return Shown(info, given);
            case string[] texts:
                for (var i = 0; i < texts.Length; i++) if (texts[i] is { } text) texts[i] = Given(text, given) ?? Full(text);
                return texts;
            case FileSystemInfo[] infos:
                for (var i = 0; i < infos.Length; i++) if (infos[i] is { } info) infos[i] = Shown(info, given);
                return infos;
            case FileSystemEnumerable<string> found:
                return Each(found, [.. given ?? []]);
            case FileSystemEnumerable<FileInfo> found:
                return Each(found, [.. given ?? []]);
            case FileSystemEnumerable<DirectoryInfo> found:
                return Each(found, [.. given ?? []]);
            case FileSystemEnumerable<FileSystemInfo> found:
                return Each(found, [.. given ?? []]);
            case Exception error:
                Show(error);
                return error;
            default:
                return value;
        }
    }

    /// <summary>
    /// 나중에 스스로 파일을 여는 .NET의 객체면, 여는 것을 볼 수 있는 것으로 바꾼다. XML을 쓰지 않는 앱이 그 어셈블리를 불러오지 않도록 따로 두고, 부르는 쪽이 이름으로 먼저 가린다.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static object Opener(object value)
    {
        if (value is ResourceManager made) return StubResources.Of(made);
        // 스키마를 읽을 객체를 정하지 않으면 .NET은 여기에 둔 것을 쓴다.
        if (value.GetType().Name == "XmlValidatingReader") DefaultResolver(null) = StubXml.Of(XmlResolver.FileSystemResolver);
        // 사용자가 막 만든 것이다. 물려받은 것은 넘길 때 바꾼다.
        return value.GetType() == typeof(XmlUrlResolver) ? new StubXml(null) : value == XmlResolver.FileSystemResolver ? StubXml.Of(XmlResolver.FileSystemResolver) : value;
    }

    /// <summary>.NET에 넘기는, XML의 주소를 푸는 객체.</summary>
    static object? Resolver(object? value) => value is XmlResolver given ? StubXml.Of(given) : value;

    [UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "s_tempResolver")]
    static extern ref XmlResolver? DefaultResolver([UnsafeAccessorType("System.Xml.XmlValidatingReaderImpl, System.Private.Xml")] object? reader);

    /// <summary>이번 호출에 넘긴 것이거나 그 안이면, 사용자가 적은 글자로 고친 것.</summary>
    static string? Given(string text, List<(string From, string To)>? given)
    {
        foreach (var (from, to) in given ?? [])
            if (text.StartsWith(to, StringComparison.Ordinal) && (text.Length == to.Length || Path.EndsInDirectorySeparator(to) || Path.EndsInDirectorySeparator(text.AsSpan(0, to.Length + 1)))) return from + text[to.Length..];
        return null;
    }

    /// <summary>글자의 어디에 있든, 보낸 자리를 원래의 완전한 경로로 되돌린다.</summary>
    public static string Full(string text)
    {
        if (root is null) return text;
        StringBuilder? made = null;
        var done = 0;
        for (var at = text.IndexOf(root, Comparison); at >= 0; at = text.IndexOf(root, at, Comparison))
        {
            if (Origin(text, at + root.Length) is not var (from, end))
            {
                at += root.Length;
                continue;
            }

            (made ??= new()).Append(text, done, at - done).Append(Spelled.GetValueOrDefault(from, from));
            at = done = end;
        }

        return made is null ? text : made.Append(text, done, text.Length - done).ToString();
    }

    static FileSystemInfo Shown(FileSystemInfo info, List<(string From, string To)>? given)
    {
        if (!Holds(info.FullName)) return info;
        var text = info.ToString();
        var now = Named(Given(text, given) ?? Full(text), info);
        // 목록에서 받은 것은 찾은 때의 크기와 시각을 안다.
        Twins.AddOrUpdate(now, info);
        return now;
    }

    /// <summary>하나씩 찾아 주는 목록. 찾는 대로 되돌린다.</summary>
    static IEnumerable<T> Each<T>(IEnumerable<T> found, List<(string From, string To)> given) where T : class
    {
        using var all = found.GetEnumerator();
        while (true)
        {
            T one;
            try
            {
                if (!all.MoveNext()) break;
                one = all.Current;
            }
            catch (Exception error) when (Show(error))
            {
                throw;
            }

            yield return (T)Shown(one, given)!;
        }
    }

    /// <summary>파일을 다루는 작업. 읽은 내용은 경로가 아니므로 그대로 두고, 실패로 끝나면 그 예외를 먼저 고친다. 원래 작업에 이어 두면 사용자가 먼저 볼 수 있어, 고친 뒤에 끝나는 작업을 준다.</summary>
    static object? Later(object? value)
    {
        return entries.Length == 0 ? value : value switch
        {
            Task { IsCompletedSuccessfully: true } => value,
            Task<string> text => Of(text),
            Task<string[]> lines => Of(lines),
            Task<byte[]> bytes => Of(bytes),
            Task task => Plain(task),
            _ => value,
        };

        static async Task Plain(Task task)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch (Exception error) when (Show(error))
            {
                throw;
            }
        }

        static async Task<T> Of<T>(Task<T> task)
        {
            try
            {
                return await task.ConfigureAwait(false);
            }
            catch (Exception error) when (Show(error))
            {
                throw;
            }
        }
    }

    /// <summary>
    /// 예외의 글자에 든 경로를 되돌린다. 형식과 지나온 자리(StackTrace)는 그대로다. 예외를 거르는 자리(when)에서 부르므로 늘 거짓이다: 잡지 않고 지나가게 한다. 사용자의 거르는 자리보다 먼저 불린다.
    /// </summary>
    public static bool Show(Exception? error)
    {
        for (; error is not null; error = error.InnerException)
        {
            if (error is AggregateException many) foreach (var one in many.InnerExceptions) Show(one);
            if (MessageOf(error) is { } message) MessageOf(error) = Full(message);
            if (error is FileNotFoundException { FileName: { } missing } lost) FileOf(lost) = Full(missing);
            if (error is DirectoryNotFoundException { DirectoryPath: { } gone } nowhere) FolderOf(nowhere) = Full(gone);
            if (error is FileLoadException { FileName: { } broken } unread) FileOf(unread) = Full(broken);
            if (error is BadImageFormatException { FileName: { } other } odd) FileOf(odd) = Full(other);
        }

        return false;
    }

    /// <summary>새 호출이다. 앞 호출이 쓰고 남긴 것을 버린다.</summary>
    public static void Forget()
    {
        told?.Clear();
        sent?.Clear();
        seen = null;
    }

    /// <summary>이번 호출은 이 인자를 보기만 한다. 뒤에 오는 알림이 있으면 그렇지 않다.</summary>
    public static void Look(object value) => seen = value;

    /// <summary>그 경로에 쓴다. 링크면 시각처럼 링크 자신의 것을 바꾸는 호출일 수도 있고, 그것도 사본에 한다. 그래서 그 뒤에는 볼 때도 사본을 본다.</summary>
    public static void Pass(string path)
    {
        if (entries.Length == 0 || !OutsideGuard.IsLink(path)) return;
        lock (Gate) Passed.Add(OutsideGuard.Itself(path));
    }

    /// <summary>
    /// 사용자가 적은 경로를 보낼 자리로 바꾸고, 돌려받은 것을 되돌릴 수 있게 둘을 기억한다. 끝의 구분자는 그대로 둔다: .NET은 그것이 붙은 이름의 파일을 없는 것으로 본다.
    /// </summary>
    static string? Send(string text, bool looks = false)
    {
        var full = FullPath(text);
        if (Of(full) is not { } to) return null;
        // 앞 실행이 남긴 링크를 지났으면 그 링크도 이 실행에는 없는 것이다.
        if (looks && OutsideGuard.IsLink(full) && !DiskTrace.IsByLeftLink(full)) to = Twin(OutsideGuard.Itself(full), to);
        if (Path.EndsInDirectorySeparator(full)) to += Path.DirectorySeparatorChar;
        (sent ??= []).Add((text, to));
        if (Origin(to, root!.Length) is var (from, end) && full.EndsWith(to[end..], Comparison)) Spelled[from] = full[..^(to.Length - end)];
        return to;
    }

    /// <summary>
    /// 보낸 것을 가리키는 링크를 볼 때 그 대신 넘기는 제 링크. 링크가 있는지와 그 크기, 시각은 링크 자신의 것이라, 사본을 바로 넘기면 답이 달라진다. 만들지 못하면(Windows의 권한) 사본을 바로 넘긴다.
    /// </summary>
    static string Twin(string link, string to)
    {
        FileInfo own = new(link);
        if (own.LinkTarget is not { Length: > 0 } text) return to;
        var time = own.LastWriteTimeUtc;
        lock (Gate)
        {
            if (Passed.Contains(link)) return to;
            if (Twinned.TryGetValue(link, out var known) && (known.To, known.Text, known.Time) == (to, text, time)) return known.Twin ?? to;
            var folder = Path.Combine(root!, string.Create(CultureInfo.InvariantCulture, $"w{world}-l{links.Length}"));
            string? twin = Path.Combine(folder, NameOf(link));
            var isFolder = (own.Attributes & FileAttributes.Directory) != 0;
            try
            {
                Directory.CreateDirectory(folder);
                if (!OperatingSystem.IsWindows())
                {
                    // 링크의 크기는 적힌 글자의 길이다. 길이가 같은 글자로 갈 수 있는 링크를 하나 더 거친다.
                    var size = Encoding.UTF8.GetByteCount(text);
                    var name = new string(NameOf(link).StartsWith("a", Comparison) ? 'b' : 'a', 2 - size % 2);
                    File.CreateSymbolicLink(Path.Combine(folder, name), to);
                    File.CreateSymbolicLink(twin, string.Concat(Enumerable.Repeat("./", (size - name.Length) / 2)) + name);
                }
                else if (isFolder) FolderCopy.Link(twin, to);
                else File.CreateSymbolicLink(twin, to);
                (isFolder ? (FileSystemInfo)new DirectoryInfo(twin) : new FileInfo(twin)).LastWriteTimeUtc = time;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                twin = null;
            }

            links = [.. links, link];
            Twinned[link] = (to, text, time, twin);
            return twin ?? to;
        }
    }

    /// <summary>.NET이 감싼 호출 안에서나 그 뒤에 스스로 여는 파일. 본 것으로 적고, 열 자리를 준다. 지금 도는 호출이 알린 것은 그대로 둔다.</summary>
    public static string Opening(string path)
    {
        var (before, given) = (told, sent);
        (told, sent) = (null, null);
        try
        {
            DiskTrace.Note(ResultFormat.DiskSee, path);
            return (string)Redirect(path)!;
        }
        finally
        {
            (told, sent) = (before, given);
        }
    }

    /// <summary>.NET이 주소로 여는 파일. 사용자가 적은 경로의 주소를 받아 열 자리의 주소를 준다. 파일이 아닌 주소는 그대로다.</summary>
    public static Uri Opening(Uri address) => address is { IsAbsoluteUri: true, IsFile: true } && Opening(Full(address.LocalPath)) is var to && to != address.LocalPath ? new(to) : address;

    /// <summary>감싼 호출의 인자 하나를 보낼 것으로 바꾼다. 경로가 아니거나 보내지 않으면 그대로다.</summary>
    public static object? Redirect(object? value)
    {
        DiskTrace.Handed();
        if (told?.FirstOrDefault(one => ReferenceEquals(one.From, value)) is { To: { } known }) return known;
        if (value is FileSystemInfo own) passed = (own, own);
        if (entries.Length == 0 || Keeps(value) || (value is string name && IsNoneOfOurs(name) && !Path.Exists(name))) return value;
        try
        {
            switch (value)
            {
                case string { Length: > 0 } text when Send(text, ReferenceEquals(value, seen)) is { } to:
                    return to;
                case FileSystemInfo info when Send(info.FullName, ReferenceEquals(value, seen)) is { } to:
                    // 사용자의 객체가 다른 것을 가리키게 되었거나(MoveTo) 처음부터 다시 하면(Renew) 새로 만든다.
                    if (!Twins.TryGetValue(info, out var twin) || twin.FullName != to) Twins.AddOrUpdate(info, twin = info is FileInfo ? new FileInfo(to) : new DirectoryInfo(to));
                    passed = (info, twin);
                    return twin;
                default:
                    return value;
            }
        }
        catch (Exception error) when (IsNoPath(error))
        {
            // 경로가 아니다. 감싼 호출이 스스로 실패하거나 쓰지 않는다.
            return value;
        }
    }

    static bool IsNoPath(Exception error) => error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException;

    /// <summary>
    /// 링크를 풀어 보지 않아도 보낸 경로일 수 없는 글자인가. 파일 이름이 될 수 없는 글자가 들었거나, 구분자가 없고 현재 폴더가 보낸 것과 상관없다. EF Core는 SQL 하나에 이런 이름을 수십 번
    /// 프레임워크에 넘기고, 그때마다 폴더의 깊이만큼 디스크에 묻게 된다. 이름이 링크면 있는 것이므로, 부르는 쪽이 있는지를 함께 본다.
    /// </summary>
    static bool IsNoneOfOurs(string text)
    {
        if (text.AsSpan().ContainsAny('\0', '\n') || (OperatingSystem.IsWindows() && text.AsSpan().ContainsAny("\"<>|"))) return true;
        if (text.AsSpan().ContainsAny('/', '\\', ':') || text is "." or "..") return false;
        var here = Environment.CurrentDirectory;
        var known = current;
        if (known is null || known.Item1 != here) current = known = new(here, OutsideGuard.Real(here));
        return !entries.Any(entry => OutsideGuard.IsIn(known.Item2, entry.Path) || OutsideGuard.IsIn(entry.Path, known.Item2));
    }

    /// <summary>현재 폴더와 그 링크를 푼 것.</summary>
    static volatile Tuple<string, string>? current;

    /// <summary>경로가 아닐 수 있는 글자가 보낸 경로를 가리키는가.</summary>
    public static bool IsSent(string text)
    {
        if (entries.Length == 0 || IsNoneOfOurs(text)) return false;
        try
        {
            return Of(FullPath(text)) is not null;
        }
        catch (Exception error) when (IsNoPath(error))
        {
            return false;
        }
    }

    /// <summary>파일을 가리키는 URI도 경로로 본다(XmlReader.Create).</summary>
    public static string FullPath(string text) => text.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(text, UriKind.Absolute, out var uri) ? uri.LocalPath : Path.GetFullPath(text);

    /// <summary>
    /// 목록을 보거나 통째로 읽으려는 원본의 폴더 안에, 여기의 것과 다른 것이 있는가. 비우고 시작한 것은 원본에 앞 실행의 것이 있으면 다르다. 베낀 것은 이 호스트가 닿은 뒤에는 다를 수 있다.
    /// </summary>
    public static string? HiddenIn(string folder, bool deep)
    {
        if (entries.Length == 0) return null;
        folder = OutsideGuard.Real(folder);
        if (Holds(folder)) return null;
        foreach (var entry in entries)
        {
            if (entry.Path.Length <= folder.Length || !OutsideGuard.IsIn(entry.Path, folder) || !(deep || Paths.Equals(Path.GetDirectoryName(entry.Path), folder))) continue;
            bool used;
            lock (Gate) used = Used.Contains(entry.Path);
            if (entry.Source is null ? Path.Exists(entry.Path) || (used && Path.Exists(Place(entry.Path))) : used && (deep || !Path.Exists(Place(entry.Path)))) return entry.Path;
        }

        return null;
    }

    /// <summary>
    /// 보낼 수 있는 것이면 그 경로(링크를 푼 것). 허락한 폴더의 것이면 그 폴더다. 그 밖에는 파일은 이 명령 안에 생기거나 바뀌었고, 폴더는 안의 것까지 모두 그렇다. 출력 폴더의 것은 제 규칙이 있다.
    /// </summary>
    public static string? Candidate(string path)
    {
        if (root is null) return null;
        path = OutsideGuard.Real(path);
        if (OutsideGuard.IsMine(path)) return null;
        if (StubAllowed.RootOf(path) is { } folder) return folder;
        if (!DiskTrace.IsWritten(path)) return null;
        if (!Directory.Exists(path)) return FolderCopy.SqliteParts.All(part => !File.Exists(path + part) || DiskTrace.IsWritten(path + part)) ? path : null;
        if (DiskTrace.HoldsOutput(path) || StubAllowed.IsInside(path)) return null;
        return new DirectoryInfo(path).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false })
            .All(entry => entry.LinkTarget is null && (entry is DirectoryInfo || DiskTrace.IsWritten(entry.FullName))) ? path : null;
    }

    /// <summary>
    /// 감싸지 않은 프레임워크(ASP.NET)에 글자나 경로를 넘긴다. 보낸 것이면 그 자리를, 보낸 것이 든 폴더면 이어 붙인 폴더를 대신 넘기게 한다. 이어 붙이면 보낸 것의 자리가 달라지므로, 그런 폴더를 처음 만나면
    /// 막고 처음부터 다시 하게 한다.
    /// </summary>
    public static void Hand(object? value)
    {
        if (value is null) return;
        Tell(value, value);
        if (entries.Length == 0) return;
        string path;
        try
        {
            if ((value switch { string text when Path.IsPathFullyQualified(text) || text.StartsWith("file:", StringComparison.OrdinalIgnoreCase) => FullPath(text), FileSystemInfo info => info.FullName, _ => null }) is not { } named) return;
            path = OutsideGuard.Real(named);
            if (Holds(path)) return;
        }
        catch (Exception error) when (IsNoPath(error))
        {
            return;
        }

        var to = Target(path);
        if (to is null)
        {
            if (!entries.Any(entry => OutsideGuard.IsIn(entry.Path, path))) return;
            if (views.FirstOrDefault(view => OutsideGuard.IsIn(path, view)) is not { } view)
            {
                lock (Gate)
                {
                    views = [.. views.Where(known => !OutsideGuard.IsIn(known, path)), path];
                    shifted = true;
                }

                OutsideGuard.Block("let ASP.NET Core read " + path + ", which holds files of this run"); // glossary-ignore: 제품 이름
                return;
            }

            Build(view);
            to = Place(path);
        }

        // 끝의 구분자는 그대로 둔다.
        if (value is string given && Path.EndsInDirectorySeparator(given)) to += Path.DirectorySeparatorChar;
        Tell(value, value switch { FileInfo => new FileInfo(to), DirectoryInfo => new DirectoryInfo(to), string text when text.StartsWith("file:", StringComparison.OrdinalIgnoreCase) => new Uri(to).AbsoluteUri, _ => to });
    }

    /// <summary>
    /// 이어 붙인 폴더. 보낸 것까지 내려가는 폴더들만 여기에 만들고, 그 옆의 파일은 베끼고 폴더는 원본으로 잇는다. 이은 폴더에 쓰는 것은 링크를 푼 경로로 보므로 원본의 규칙을 따른다. 이 명령
    /// 안에 생긴 것은 앞 실행의 것일 수 있어 뺀다.
    /// </summary>
    static void Build(string view)
    {
        foreach (var entry in entries) if (OutsideGuard.IsIn(entry.Path, view)) Use(entry);
        lock (Gate)
        {
            if (failure is not null) OutsideGuard.Block(failure);
            if (!Built.Add(view)) return;
            try
            {
                Fill(view);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.ComponentModel.Win32Exception)
            {
                failure = $"give ASP.NET Core a folder in place of {view}, which could not be made ({error.Message})"; // glossary-ignore: 제품 이름
                OutsideGuard.Block(failure);
            }
        }

        static void Fill(string folder)
        {
            Directory.CreateDirectory(Place(folder));
            foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
            {
                var path = item.FullName;
                if (EntryOf(path) is not null) continue;
                if (entries.Any(entry => OutsideGuard.IsIn(entry.Path, path))) Fill(path);
                else if (item is DirectoryInfo ? DiskTrace.IsBorn(path) : DiskTrace.IsWritten(path)) continue;
                else if (item is DirectoryInfo) FolderCopy.Link(Place(path), OutsideGuard.Real(path));
                else FolderCopy.CopyStable(path, Place(path));
            }
        }
    }

    /// <summary>
    /// 구현 실행이 남긴 것에 처음 닿으려 한다. 보낼 수 있으면 지금부터 보내고 참이다. 이 호스트는 구현 실행이 끝난 뒤에야 여기에 닿으므로(<see cref="Turn"/>), 처음 닿는 때부터 보내면 늘 보낸 것과 같다. 허락한
    /// 폴더는 CLI가 베껴 두고 처음부터 보내게 하므로 여기에 오지 않는다.
    /// </summary>
    public static bool Ask(string path)
    {
        if (Candidate(path) is not { } found || StubAllowed.RootOf(found) is not null) return false;
        lock (Gate)
        {
            if (entries.Any(entry => Paths.Equals(entry.Path, found))) return true;
            if (locks && !Hold(found)) return false;
            if (Used.Any(used => used.Length > found.Length && OutsideGuard.IsIn(used, found))) shifted = true;
            entries = [.. entries, new(found, null)];
        }

        return true;
    }

    /// <summary>원본을 아무도 읽지 못하게 연다. 다른 프로그램이 읽는 중이라 열지 못하면 보내지 않는다. 안쪽을 먼저 열어 두었으면 놓고 함께 연다.</summary>
    static bool Hold(string path)
    {
        List<string> inside = [.. Held.Keys.Where(known => OutsideGuard.IsIn(known, path))];
        foreach (var known in inside)
        {
            foreach (var file in Held[known]) file.Dispose();
            Held.Remove(known);
        }

        List<FileStream> open = [];
        try
        {
            foreach (var file in Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false }) : File.Exists(path) ? [path] : [])
                open.Add(new(file, FileMode.Open, FileAccess.Read, OperatingSystem.IsWindows() ? FileShare.Write | FileShare.Delete : FileShare.None, 1));
            Held[path] = open;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            foreach (var file in open) file.Dispose();
            // 이미 보내던 것의 원본을 다시 읽을 수 있게 되었다.
            if (inside.Count > 0) failure = $"use {path}, which another program is reading ({error.Message})";
            return false;
        }
    }
}
