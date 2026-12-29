using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Tracing;
using System.Dynamic;
using System.IO.Enumeration;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Proofmark;

/// <summary>
/// stub 실행(#226)이 바깥 상태를 망가뜨리지 않게 닿기 전에 막는다. stub은 틀린 값을 돌려주므로, 그 값을 들고 지우거나 저장하면 엉뚱한 것이 바뀐다(빈 이름의 폴더를 지우면
/// 그 위 폴더 전체다). CLI가 감싼 코드가 부르기 직전에 <see cref="DiskTrace"/>를 거쳐 여기로 온다. 막으면 <see cref="StubBlockedException"/>을 던지고, 그 프로세스의 뒤 실패는
/// 거부가 아니다: 막혀서 난 실패와 stub의 답 때문에 난 실패를 가를 수 없다. 테스트가 예외를 삼켜도 적힌다.
/// <list type="bullet">
/// <item>파일: 이 프로세스가 스스로 만든 것과 제 사본 안만 바꾸고 지울 수 있다. 새로 만들기는 되고, 만든 것은 적어 두어 CLI가 이 호스트가 끝난 뒤에 지운다
/// (<see cref="ResultFormat.StubPathsVariable"/>). 이번 명령의 구현 실행이 쓴 고정 경로의 파일은 이 호스트만의 폴더로 보낸다(<see cref="StubShadow"/>). 테스트
/// 프로젝트가 허락한 폴더(<see cref="StubAllowed"/>)도 그렇게 하되 내용을 베껴 둔다. 전부터 있던 다른 것은 바꿀 수 없다.</item>
/// <item>SQLite: 드라이버의 네이티브는 막지 않는 대신, 드라이버가 파일을 여는 자리에서 파일의 규칙을 따른다. 보낼 것이면 여는 이름을 바꾼다. 연 뒤에는 SQLite의 authorizer로 ATTACH와 VACUUM INTO의
/// 파일도 본다. 그 이름은 SQL 안에 있어 바꿀 수 없으므로, 보낼 것이면 막는다.</item>
/// <item>PostgreSQL: 허락한 서버에서는 접속하는 DB를 호스트마다의 복제본으로 바꾸고 SQL이 그 밖에 닿는지 본다(<see cref="PostgresClones"/>). 다른 서버는 사본을 만들 수 없어 허락해도 막는다. 이
/// 프로세스가 스스로 듣는 포트에 잇는 것은 된다.</item>
/// <item>이름과 주소로 다른 컴퓨터를 찾는 것(DNS)도 네트워크에 묻는 일이다. 이 컴퓨터의 것과 허락한 서버의 것만 된다. 프레임워크 안에서 찾는 것은 사건으로 막지 않는다: 이 컴퓨터의 주소를 물어도 .NET이 그
/// 주소의 이름(hosts 파일의 것)을 이어서 묻는데, 사건만으로는 그것을 가를 수 없다. 프레임워크가 스스로 이름을 찾는 일(HTTP, 메일, ping, 소켓)은 모두 그 전에 막힌다.</item>
/// <item>dynamic 호출: 부르는 자리의 바인더를 <see cref="GuardedBinder"/>로 싸서, 받는 쪽이 막는 형식이면 멤버와 상관없이 막는다.</item>
/// <item>감싸지 않은 프레임워크 안에서 일어나는 연결은 .NET의 진단 사건으로 안다. HttpClient의 요청은 보내기 전에 던져 막고, 소켓은 던질 수 없으므로 잇기 전에 이 호스트를 끝낸다.</item>
/// <item>감싸지 못한 어셈블리(사본 밖에서 불러온 것)는 그 코드가 돌기 전에 이 호스트를 끝낸다.</item>
/// </list>
/// </summary>
internal static class OutsideGuard
{
    static readonly StringComparer Paths = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
    static readonly ConcurrentDictionary<string, byte> Mine = [with(Paths)];
    static readonly Lock Writing = new();
    static readonly ConcurrentQueue<(string Folder, Task Filling)> Fillings = [];
    static bool unsettled;
    static string? copy;
    static string? events;
    static FileStream? made;

    /// <summary>바로 뒤의 "block:"이 이으려는 곳. 감싼 코드가 같은 스레드에서 바로 앞에 넘긴다.</summary>
    [ThreadStatic]
    static object? host;

    [ThreadStatic]
    static int? port;

    static Backstop? backstop;

    /// <summary>엔진이 CLI의 파이프에 잇는 중이다. Windows가 아니면 .NET의 이름 있는 파이프는 소켓이라 아래 사건에 걸린다.</summary>
    [ThreadStatic]
    static bool own;

    /// <summary>엔진 스스로의 연결.</summary>
    public static void Own(Action connect)
    {
        own = true;
        try
        {
            connect();
        }
        finally
        {
            own = false;
        }
    }

    /// <summary>이 스레드의 이번 호출이 지우거나 옮기는 것. 그런 호출이 아니면 null이다.</summary>
    [ThreadStatic]
    static Leaving? leaving;

    /// <param name="Path">지금 있는 자리. 보낸 것이면 사본의 것이다.</param>
    /// <param name="IsLink">기호 링크 자신인가.</param>
    /// <param name="Inside">폴더면 그 안의, 스스로 만든 것의 나머지 경로.</param>
    sealed record Leaving(string Path, bool IsLink, IReadOnlyList<string> Inside);

    /// <summary>이 스레드가 지금 여러 파일을 푸는 폴더. 풀기 전에 비어 있었거나 안의 것이 모두 제 것일 때만 있다.</summary>
    [ThreadStatic]
    static string? filling;

    /// <summary>사본 밖의 어셈블리를 지켜보기 시작한다. 만든 것을 적을 파일을 열지 못하면 던진다.</summary>
    public static void Watch(string folder, string original)
    {
        if (RunVariables.Get(ResultFormat.StubLoadsVariable) is { Length: > 0 } loads)
            foreach (var line in File.ReadLines(loads))
            {
                using var json = JsonDocument.Parse(line);
                Loads[json.RootElement[0].GetString()!] = json.RootElement[1].GetString()!;
            }

        output = original.Length == 0 ? null : Real(original);
        if (RunVariables.Get(ResultFormat.StubPathsVariable)?.Split('\n') is [{ Length: > 0 } log, { Length: > 0 } list, var left])
        {
            events = log;
            made = new(list, FileMode.Append, FileAccess.Write, FileShare.Read);
            foreach (var line in File.ReadLines(left))
            {
                using var json = JsonDocument.Parse(line);
                Left.Add(json.RootElement.GetString()!);
            }
        }

        copy = folder.Length == 0 ? null : Real(folder);
        AppDomain.CurrentDomain.AssemblyLoad += static (_, e) => Loaded(e.LoadedAssembly);
    }

    /// <summary>
    /// 프레임워크 안의 연결을 지켜보기 시작한다. 테스트 플랫폼의 호스트가 스스로 이은 뒤(테스트 어셈블리를 불러올 때)여야 한다.
    /// </summary>
    public static void WatchConnections() => backstop ??= new();

    /// <summary>일 하나를 막을지 정한다. 막으면 던진다. 정하지 못하면(그 경로를 볼 수 없다) 막는다.</summary>
    public static void Check(string kind, object? value, bool writes)
    {
        accepting = false;
        try
        {
            switch (kind)
            {
                case ResultFormat.DiskOwn when value is SafeFileHandle opened:
                    // 이미 연 파일이라 다른 곳으로 보낼 수 없다. Linux에서는 읽기로 연 손잡이로도 시각과 권한이 바뀐다.
                    if (NameOf(opened) is not { } own) Block("change a file through a handle that does not tell its name");
                    else Write(own, shadows: false);
                    break;
                case ResultFormat.DiskOwn when leaving is not null && PathOf(value) is { } path:
                    Land(path, value!);
                    break;
                case ResultFormat.DiskOwn or ResultFormat.DiskOpen when writes && PathOf(value) is { } path:
                    Write(path);
                    break;
                case ResultFormat.DiskLink when PathOf(value) is { } path:
                    Link(path);
                    break;
                case ResultFormat.DiskMake when PathOf(value) is { } path:
                    if (StubShadow.Of(path) is not null) break;
                    if (!Directory.Exists(path)) Write(path);
                    else if (!IsOwn(path)) StubShadow.Ask(path);
                    break;
                case ResultFormat.DiskRemove when PathOf(value) is { } path:
                    Remove(path);
                    break;
                case ResultFormat.DiskInto when PathOf(value) is { } path:
                    Into(path);
                    break;
                case ResultFormat.DiskFilled:
                    if (filling is { } folder) {
                        Fillings.Enqueue((folder, value as Task ?? Task.CompletedTask));
                        Volatile.Write(ref unsettled, true);
                    }
                    filling = null;
                    Settle();
                    break;
                case ResultFormat.DiskMade when PathOf(value) is { } path:
                    Make(Real(path));
                    break;
                case ResultFormat.DiskMoved:
                    StubShadow.Moved();
                    break;
                case ResultFormat.SqliteFlags:
                    flags = value as int?;
                    break;
                case ResultFormat.SqliteOpen:
                    var how = flags ?? ReadWrite;
                    flags = null;
                    Database(value as string, how);
                    break;
                case ResultFormat.SqliteOpened when value is not null:
                    WatchDatabase(value);
                    break;
                case ResultFormat.SqliteExtensions when value is not 0:
                    Block("load native code into SQLite");
                    break;
                case ResultFormat.PostgresOpen:
                    if (!StubAllowed.HasHosts) break;
                    // 복제하려면 원본에 붙은 접속이 없어야 한다.
                    Turn.Wait();
                    PostgresClones.Open(value!);
                    break;
                case ResultFormat.PostgresSocket:
                    var server = value as System.Net.IPEndPoint;
                    if (server is not null && StubAllowed.Address(server.Address, server.Port)) Servers[server] = 0;
                    else Block("connect a socket" + (value is System.Net.EndPoint named ? " to " + named : ""), server is null ? null : HostPlace(server.Address.ToString(), server.Port));
                    break;
                case ResultFormat.PostgresName:
                    StubShadow.Tell(value!, PostgresClones.Startup(value!));
                    break;
                case ResultFormat.PostgresConnector:
                    PostgresClones.Connector(value!);
                    break;
                case ResultFormat.PostgresText when value is string sql:
                    StubShadow.Tell(sql, PostgresClones.Sql(sql));
                    break;
                // 실행 중에 만든 형식(모의 객체)은 정말 잇지 않는다.
                case ResultFormat.OutsideOpen when value is IDbConnection or System.Data.Common.DbDataSource && !value.GetType().Assembly.IsDynamic:
                    Connect(value);
                    break;
                case ResultFormat.OutsideTarget when Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture) != 0:
                    Block("set an environment variable for the user or the machine");
                    break;
                case ResultFormat.OutsideBinder when value is object?[] { Length: 1 } holder && holder[0] is CallSiteBinder binder:
                    holder[0] = new GuardedBinder(binder);
                    break;
                case ResultFormat.OutsideMember:
                    if (value is BindingFlags way) seeking = way;
                    else (sought, home) = (value as string, value as Assembly);
                    break;
                case ResultFormat.OutsideType:
                    Invoke(Named(value as string));
                    break;
                case ResultFormat.OutsideInvoke or ResultFormat.OutsideBlind:
                    Invoke(value, kind == ResultFormat.OutsideBlind);
                    break;
                // 바로 앞의 invoke가 연결을 여는 것이었으면 그 연결이다.
                case ResultFormat.DiskObject when opens:
                    opens = false;
                    Check(ResultFormat.OutsideOpen, value, writes);
                    break;
                case ResultFormat.OutsideKeys when OperatingSystem.IsWindows() && value is System.Security.Cryptography.CspParameters { KeyContainerName.Length: > 0 }:
                    Block("change the key store");
                    break;
                case ResultFormat.OutsideProcess when (value is Process other && !IsThis(other)) || (value is ProcessThread thread && !IsThis(thread)):
                    Block("change the settings of another process");
                    break;
                case ResultFormat.OutsideLoad:
                    if (value is string file && copy is not null && Real(Path.GetFullPath(file)) is var real)
                    {
                        if (IsIn(real, copy)) break;
                        // 구현 실행이 밖에서 불러온 것과 원래 출력 폴더의 것은, 감싸서 이 호스트의 사본 안에 둔 것으로 바꾼다.
                        var inside = Loads.TryGetValue(real, out var given) ? given : output is not null && IsIn(real, output) ? copy + real[output.Length..] : null;
                        if (inside is not null && File.Exists(inside))
                        {
                            StubShadow.Tell(value, inside);
                            break;
                        }
                    }

                    Block(value is string from ? "load an assembly from outside the build output: " + from : "load an assembly from bytes in memory, which Proofmark cannot check (load it by its path instead)");
                    break;
                case ResultFormat.OutsideNamed when value is string { Length: > 0 } name:
                    if (Names.ContainsKey(name)) break;
                    Turn.Alone();
                    if (IsNamed(name)) Block("use " + name + ", a synchronization object that another process made");
                    Names[name] = 0;
                    break;
                case ResultFormat.OutsideHost:
                    host = value;
                    break;
                case ResultFormat.OutsideServer:
                    serving = value;
                    break;
                case ResultFormat.OutsideListens:
                    if (serving is System.Net.Sockets.TcpListener { LocalEndpoint: System.Net.IPEndPoint { Port: > 0 } at2 } started) Listening[(at2.Address, at2.Port)] = started.Server;
                    serving = null;
                    break;
                case ResultFormat.OutsideAccepts:
                    accepting = value switch { System.Net.Sockets.Socket s => s, System.Net.Sockets.TcpListener l => l.Server, _ => null } is { LocalEndPoint: System.Net.IPEndPoint here } taking
                        && (Free.TryGetValue(taking, out _) || Open(here.Port).Exists(at => Same(at, here.Address)) || StubAllowed.Address(here.Address, here.Port));
                    break;
                case ResultFormat.OutsidePort:
                    port = value as int?;
                    break;
                case ResultFormat.OutsideBlock + "connect a socket":
                    var (to, at) = (host, port);
                    (host, port) = (null, null);
                    Socket(to, at);
                    break;
                case ResultFormat.OutsideBlock + "listen on a socket":
                    // 어디서 듣는지는 받기 시작할 때 사건으로 다시 본다. 포트를 시스템이 정하면(0) 무엇을 적으라고 할 수 없다.
                    var local = host switch { System.Net.Sockets.Socket s => s.LocalEndPoint, System.Net.Sockets.TcpListener l => l.LocalEndpoint, var other => other } as System.Net.IPEndPoint;
                    host = null;
                    var by = serving switch { System.Net.Sockets.Socket s => s, System.Net.Sockets.TcpListener l => l.Server, _ => null };
                    // 이 컴퓨터 안에서만 보이고 시스템이 정하는 포트는 다른 프로그램의 것일 수 없다. 여는 것도 다른 것에 보이지 않는다.
                    if (local is { Port: 0 } && System.Net.IPAddress.IsLoopback(local.Address))
                    {
                        if (by is not null) Free.AddOrUpdate(by, local);
                        break;
                    }

                    if (by is not null && local is not null && Free.TryGetValue(by, out _))
                    {
                        Listening[(local.Address, local.Port)] = by;
                        break;
                    }

                    if (local is not { Port: > 0 } end)
                    {
                        Block("listen on a socket");
                        break;
                    }

                    if (!StubAllowed.Address(end.Address, end.Port)) Block("listen on a socket at " + end, HostPlace(System.Net.IPAddress.IsLoopback(end.Address) ? "localhost" : end.Address.ToString(), end.Port));
                    Turn.Alone();
                    Listening[(end.Address, end.Port)] = by;
                    break;
                case ResultFormat.OutsideAddress or ResultFormat.OutsideEntry or ResultFormat.OutsideRecord:
                    // null은 .NET이 스스로 거절한다.
                    if (value is not null && Elsewhere(value, kind) is { } unknown) Block(ResultFormat.LookUp + unknown, HostPlace(unknown, null));
                    break;
                case ResultFormat.OutsideEnd:
                    // 가리는 중에는 끝난 앱이 남긴 타이머일 수 있다.
                    if (StubRun.CurrentId is not null || (StubRun.Running.Length > 0 && !Judge.IsJudging)) Block("end the test process");
                    Judge.End();
                    break;
                case ResultFormat.OutsideLeave:
                    Judge.End();
                    break;
                case var _ when kind.StartsWith(ResultFormat.OutsideWait, StringComparison.Ordinal):
                    // 읽기만 하면 함께 도는 stub끼리는 서로 보이지 않는다.
                    if (kind[ResultFormat.OutsideWait.Length..] is "registry" or "event log") Turn.Wait();
                    else Turn.Alone();
                    break;
                case var _ when kind.StartsWith(ResultFormat.OutsideBlock, StringComparison.Ordinal):
                    Block(kind[ResultFormat.OutsideBlock.Length..]);
                    break;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            Block($"{kind} something whose path could not be checked ({error.GetType().Name})");
        }
    }

    static string? PathOf(object? value) => value switch
    {
        string { Length: > 0 } text => Path.GetFullPath(text),
        FileSystemInfo info => info.FullName,
        _ => null,
    };

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_path")]
    static extern ref string? NameOf(SafeFileHandle opened);

    static void Write(string path, bool shadows = true)
    {
        path = Real(path);
        if (IsMine(path)) return;
        if (shadows && StubShadow.Of(path) is not null)
        {
            // 사본으로 옮기는 폴더 안의 링크도 거기에 만드는 것과 같다.
            if (leaving is { Path: var from } && !StubShadow.Holds(from) && Directory.Exists(from) && Inside(from).FirstOrDefault(IsLink) is { } link) BlockLink(path + link[from.Length..]);
            return;
        }

        // 허락한 폴더에는 새 파일도 만들지 않는다. 사본에 만든다.
        if (Path.Exists(path) || StubAllowed.RootOf(path) is not null)
        {
            if (!(shadows && StubShadow.Ask(path))) BlockPath(path, "change " + path);
            return;
        }

        Make(path);
        // 옮기는 폴더면 그 안에 만든 것도 새 자리에서 제 것이다. 새 자리에는 아무것도 없었으므로 남의 것이 섞이지 않는다.
        foreach (var inside in leaving?.Inside ?? []) Make(path + inside);
        // Directory.CreateDirectory는 없는 부모도 만든다.
        for (var parent = Path.GetDirectoryName(path); parent is not null && !Directory.Exists(parent); parent = Path.GetDirectoryName(parent)) Make(parent);
    }

    /// <summary>제 것으로 적는다. 호스트가 바로 죽을 수 있으므로 그때마다 쓴다. 사본과 제 임시 폴더는 CLI가 통째로 지우므로 그 안의 것은 적지 않는다.</summary>
    static void Make(string path)
    {
        if (!Mine.TryAdd(path, 0) || made is null || (copy is not null && IsIn(path, copy)) || (temporary is not null && IsIn(path, temporary))) return;
        // 다른 stub 호스트가 볼 수 있는 것이다.
        Turn.Alone();
        var line = System.Text.Encoding.UTF8.GetBytes("\"" + JsonEncodedText.Encode(path) + "\"\n");
        lock (made)
        {
            made.Write(line);
            made.Flush();
        }
    }

    /// <summary>
    /// 링크 자신의 경로. 링크를 지우거나 만들 때 가리키는 곳은 그대로다. 그래서 마지막 이름은 풀지 않는다. 뒤에 구분자를 붙여 적으면 macOS는 링크가 가리키는 폴더를 옮기거나 지운다. Windows는 그래도 링크로 보고, Linux는 거절한다.
    /// </summary>
    public static string Itself(string path) => OperatingSystem.IsMacOS() && Path.EndsInDirectorySeparator(path) ? Real(path)
        : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)) is { } parent ? Path.Combine(Real(parent), Path.GetFileName(Path.TrimEndingDirectorySeparator(path))) : path;

    /// <summary>
    /// 기호 링크를 만든다. 보낸 폴더의 사본에 두면 사용자가 적은 대로 원본을 가리켜, 링크에 쓰는 것이 원본에 쓰는 것이 된다. 제자리에 만드는 것은 된다: 거기에 쓰는 것은 링크를 풀어 가린다.
    /// </summary>
    static void Link(string path)
    {
        path = Itself(path);
        var isSent = StubShadow.Holds(path) || StubShadow.Sends(path) || StubAllowed.RootOf(path) is not null;
        if (isSent || (!IsMine(path) && (Path.Exists(path) || new FileInfo(path).LinkTarget is not null))) BlockLink(path);
        Make(path);
    }

    [DoesNotReturn]
    static void BlockLink(string path) => Block($"make the symbolic link {path} (a run on wrong code can make one only in a temporary folder or under a new name)");

    /// <summary>
    /// 옮기는 것을 그 이름에 놓는다. .NET은 그 이름이 기호 링크여도 따라가지 않고 링크를 갈아 치운다. 링크를 옮기면 거기에 링크가 생긴다.
    /// </summary>
    static void Land(string path, object value)
    {
        var isLink = IsLink(path);
        if (leaving!.IsLink) Link(path);
        else if (!isLink) Write(path);
        else if (!IsMine(Itself(path))) BlockPath(path, "change " + path);
        if (isLink || leaving.IsLink) StubShadow.Keep(value);
    }

    /// <summary>제자리에 있는 링크인가. 보낸 것 안에는 링크가 없다(<see cref="FolderCopy.Make"/>, <see cref="Link"/>).</summary>
    public static bool IsLink(string path)
    {
        path = Itself(path);
        return !StubShadow.Sends(path) && new FileInfo(path).LinkTarget is not null;
    }

    static void Remove(string path)
    {
        path = Itself(path);
        var isLink = IsLink(path);
        // File.Replace는 둘을 없앤다: 옮기는 것과, 그 자리에 있던 것. 링크면 무엇이 옮겨지는지가 운영 체제마다 다르다.
        if (leaving is { } first && (first.IsLink || isLink)) Block($"replace {path} with {first.Path}, one of which is a symbolic link");
        if (!isLink && StubShadow.Of(path) is { } shadow)
        {
            // 옮기면 그 안의 것도 새 자리에서 제 것이다.
            leaving = new(shadow, false, Directory.Exists(shadow) ? [.. Inside(shadow).Select(entry => entry[shadow.Length..])] : []);
            return;
        }

        leaving = new(path, isLink, []);
        if (!isLink && !Path.Exists(path)) return;
        if (!IsMine(path))
        {
            if (!isLink && StubShadow.Ask(path)) return;
            BlockPath(path, "delete or move " + path);
        }

        if (isLink || !Directory.Exists(path)) return;
        List<string> inside = [.. Inside(path)];
        if (inside.Find(entry => !IsMine(entry)) is { } other)
        {
            if (StubShadow.Ask(path)) return;
            BlockPath(other, $"delete or move {path}, which holds {other}");
        }

        leaving = leaving with { Inside = [.. inside.Select(entry => entry[path.Length..])] };
        foreach (var gone in inside) Mine.TryRemove(gone, out _);
    }

    /// <summary>폴더에 여러 파일을 푼다. 이미 있는 폴더면 그 안의 것을 덮을 수 있으므로, 비어 있거나 안의 것이 모두 제 것일 때만 된다.</summary>
    static void Into(string path)
    {
        path = Real(path);
        filling = StubShadow.Of(path);
        if (filling is not null) return;
        if (Directory.Exists(path))
        {
            if (Inside(path).FirstOrDefault(entry => !IsMine(entry)) is { } other)
            {
                if (StubShadow.Ask(path))
                {
                    filling = StubShadow.Of(path);
                    return;
                }

                Block($"write many files into {path}, which holds {other}", FolderPlace(path));
            }
        }
        else Write(path);
        filling = path;
    }

    /// <summary>다 푼 폴더 안의 것을 제 것으로 적는다. 비동기로 푼 것은 그 뒤에 처음 물을 때 적는다.</summary>
    static void Settle()
    {
        // 다른 스레드가 꺼내 적는 동안 "제 것이 아니다"라고 답하지 않게 한다.
        lock (Writing)
        {
            for (var left = Fillings.Count; left > 0 && Fillings.TryDequeue(out var next); left--)
            {
                if (!next.Filling.IsCompleted) Fillings.Enqueue(next);
                else if (next.Filling.IsCompletedSuccessfully && Directory.Exists(next.Folder))
                    foreach (var entry in Inside(next.Folder)) Make(entry);
            }

            Volatile.Write(ref unsettled, !Fillings.IsEmpty);
        }
    }

    /// <summary>폴더 안의 모든 것. 링크 안으로는 들어가지 않는다.</summary>
    static FileSystemEnumerable<string> Inside(string folder) =>
        new(folder, static (ref FileSystemEntry entry) => entry.ToFullPath(), new() { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false })
        {
            ShouldRecursePredicate = static (ref FileSystemEntry entry) => (entry.Attributes & FileAttributes.ReparsePoint) == 0,
        };

    /// <summary>sqlite3_open_v2의 flags(sqlite3.h): READONLY, READWRITE와 CREATE, MEMORY.</summary>
    const int ReadOnly = 1, ReadWrite = 2 | 4, Memory = 0x80;

    /// <summary>바로 뒤의 <see cref="ResultFormat.SqliteOpen"/>에 붙는 flags. 감싼 코드가 같은 스레드에서 바로 앞에 넘긴다.</summary>
    [ThreadStatic]
    static int? flags;

    /// <summary>
    /// SQLite가 파일을 연다. 메모리 DB와 이름 없는 임시 DB는 이 프로세스 밖에 아무것도 남기지 않으므로 늘 된다. 읽기만 하면 앞 실행의 흔적인지만 본다.
    /// </summary>
    static void Database(string? name, int how, bool attached = false)
    {
        if (name is null) Block("open a SQLite database whose file is not known");
        if (!attached) StubShadow.Tell(name!, name!);
        if (name is "" or ":memory:" || (how & Memory) != 0) return;
        var (file, query) = (name!, "");
        var isUri = false;
        var reads = (how & (ReadOnly | 2)) == ReadOnly;
        // https://www.sqlite.org/uri.html
        if (file.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            isUri = true;
            var parts = file[5..].Split('#')[0].Split('?', 2);
            if (parts.Length > 1) query = "?" + parts[1];
            var given = (parts.Length == 1 ? [] : parts[1].Split('&')).Select(static p => p.Split('=', 2)).Select(static p => (Name: Uri.UnescapeDataString(p[0]), Value: p.Length == 1 ? "" : Uri.UnescapeDataString(p[1]))).ToList();
            if (!file.StartsWith("file:", StringComparison.Ordinal) || given.Any(static p => p.Name == "vfs") || given.Count(static p => p.Name == "mode") > 1) Block("open the SQLite database " + file);
            var mode = given.FirstOrDefault(static p => p.Name == "mode").Value;
            if (mode == "memory") return;
            reads |= mode == "ro";
            file = parts[0];
            if (file.StartsWith("//", StringComparison.Ordinal)) file = file.IndexOf('/', 2) is > 0 and var slash ? file[slash..] : "";
            file = Uri.UnescapeDataString(file);
            if (OperatingSystem.IsWindows() && file is ['/', _, ':', ..]) file = file[1..];
            if (file is "" or ":memory:") return;
        }

        file = Path.GetFullPath(file);
        Turn.Pass(file);
        if (attached && (StubShadow.Of(file) is not null || StubAllowed.RootOf(Real(file)) is not null))
            Block($"use {file} through ATTACH or VACUUM INTO, whose name is inside the SQL, so Proofmark cannot give this run its own copy");
        // 보낼 수 있는 DB는 읽기만 해도 사본에서 연다: WAL 방식의 DB는 읽기 전용으로 열어도 SQLite가 옆에 -wal과 -shm을 만든다.
        if (!reads || (Path.Exists(file) && (StubAllowed.RootOf(Real(file)) is not null || StubShadow.Candidate(file) is not null))) Write(file, !attached);
        DiskTrace.See(file, !attached);
        if (!attached && StubShadow.Of(file) is { } sent)
        {
            // URI에서 뜻이 있는 글자만 바꾼다.
            StubShadow.Tell(name!, isUri ? "file:" + (OperatingSystem.IsWindows() ? "/" : "") + sent.Replace('\\', '/').Replace("%", "%25").Replace("?", "%3f").Replace("#", "%23") + query : sent);
            return;
        }

        // SQLite는 이 이름들로도 쓴다. 새 DB인데 이것이 이미 있으면 SQLite가 지우거나 되돌려 쓴다.
        if (!reads && IsMine(Real(file)))
            foreach (var part in (string[])["-journal", "-wal", "-shm"]) Write(file + part, shadows: false);
    }

    /// <summary>
    /// 연 DB에 authorizer를 건다. SQL이 다른 파일을 여는 길(ATTACH, VACUUM INTO)은 모두 이것을 거친다. 드라이버를 참조하지 않으므로 리플렉션으로 부르고, 걸지 못하면 막는다.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = StubRun.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = StubRun.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = StubRun.NotTrimmed)]
    static void WatchDatabase(object database)
    {
        var provider = database.GetType().Assembly;
        var watched = provider.GetType("SQLitePCL.strdelegate_authorizer") is { } shape && provider.GetType("SQLitePCL.raw")?.GetMethod("sqlite3_set_authorizer", [database.GetType(), shape, typeof(object)]) is { } set
            && Delegate.CreateDelegate(shape, typeof(OutsideGuard).GetMethod(nameof(Authorize), BindingFlags.Static | BindingFlags.NonPublic)!, throwOnBindFailure: false) is { } authorize
            && set.Invoke(null, [database, authorize, null]) is 0;
        if (!watched) Block("use a SQLite driver that Proofmark cannot watch");
        // 쓸 수 있게 연 DB는 이 호스트의 사본이거나 이 실행이 만든 것이고, 끝나면 버린다. 전원이 꺼져도 남도록 커밋마다 디스크를 기다릴 까닭이 없다. 하지 못해도 느릴 뿐이다.
        provider.GetType("SQLitePCL.raw")!.GetMethod("sqlite3_exec", [database.GetType(), typeof(string)])?.Invoke(null, [database, "pragma synchronous=off"]);
    }

    /// <summary>SQLite가 SQL을 준비할 때 부른다. 네이티브 코드를 거치므로 던지지 않는다. 0은 허락, 1은 거절(SQLITE_DENY)이다.</summary>
    static int Authorize(object user, int action, string? first, string? second, string? database, string? trigger)
    {
        const int attach = 24, function = 31;
        if (action != attach && (action != function || !string.Equals(second, "load_extension", StringComparison.OrdinalIgnoreCase))) return 0;
        try
        {
            if (action == function) Block("load native code into SQLite");
            // 파일 이름이 상수가 아니면(매개 변수, 식) null이다.
            Database(first, ReadWrite, attached: true);
            return 0;
        }
        catch (StubBlockedException)
        {
            return 1;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            Note($"attach a SQLite database whose path could not be checked ({error.GetType().Name})", null);
            return 1;
        }
    }

    /// <summary>그 서버를 허락하려면 적을 속성. 적어도 CLI가 받지 않는 것(포트를 모르는 이 컴퓨터, 범위를 붙인 주소)이면 null이다.</summary>
    static string? HostPlace(string name, int? at)
    {
        name = name.TrimEnd('.');
        if (name.Contains('%') || (at is null && StubPlaces.IsHere(name))) return null;
        return $"{ResultFormat.StubHosts}={(name.Contains(':') ? "[" + name + "]" : name)}{(at is null ? "" : ":" + at)}";
    }

    /// <summary>
    /// 데이터베이스 연결을 연다. 서버는 DataSource로 안다.
    /// </summary>
    static void Connect(object connection)
    {
        var (type, what) = (connection.GetType(), $"open the database connection {connection.GetType().FullName}");
        var text = connection switch { IDbConnection c => c.ConnectionString, System.Data.Common.DbDataSource d => d.ConnectionString, _ => null };
        var source = (connection as System.Data.Common.DbConnection)?.DataSource;
        System.Data.Common.DbConnectionStringBuilder parts = [];
        try
        {
            parts.ConnectionString = text ?? "";
        }
        catch (ArgumentException)
        {
            // 공급자만 아는 모양이다.
        }

        string? Part(params string[] names) => names.Select(name => parts.TryGetValue(name, out var value) ? value as string : null).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        if (string.IsNullOrWhiteSpace(source)) source = Part("Data Source", "DataSource", "Server", "Host", "Address", "Addr", "Network Address");
        // 이 드라이버가 정말 여는 파일은 SqliteOpen으로 온다. 이름만 같은 남의 형식이면 그 안의 호출을 하나씩 본다.
        if (type.FullName == "Microsoft.Data.Sqlite.SqliteConnection") return;
        // 서버가 붙일 데이터베이스 파일은 호스트만으로 허락한 것이 아니다.
        if (Part("AttachDbFilename", "Extended Properties", "Initial File Name") is not null || StubAllowed.Server(source) is not var (name, at)) Block(what);
        else
        {
            at ??= int.TryParse(Part("Port"), out var given) ? given : null;
            var allowed = StubAllowed.Host(name, at);
            if (!PostgresClones.IsPostgres(connection)) Block(what + " on " + name + (allowed ? NoCopy : ""));
            else if (!allowed) Block(what + " on " + name + (at is null ? "" : ":" + at), HostPlace(name, at));
        }
    }

    /// <summary>
    /// 소켓을 잇는다. 이 프로세스가 스스로 듣는 곳(테스트가 띄운 서버)만 된다. 다른 서버의 상태는 되돌릴 수 없고, 남으면 다음 실행의 판정을 바꾼다.
    /// </summary>
    static void Socket(object? to, int? at)
    {
        var (name, number) = to switch
        {
            string text => (text, at),
            System.Net.IPAddress address => (address.ToString(), at),
            System.Net.IPEndPoint point => (point.Address.ToString(), point.Port),
            System.Net.DnsEndPoint point => (point.Host, point.Port),
            _ => ((string?)null, at),
        };
        if (name is not null && number is { } port && IsOurs(name, port)) return;
        Block("connect a socket" + (name is null ? "" : $" to {name}{(number is null ? "" : ":" + number)}" + (StubAllowed.Host(name, number) ? NoCopy : "")));
    }

    /// <summary>
    /// 네트워크에 물어야 아는 다른 컴퓨터의 이름이나 주소이면 그것, 아니면 null. 이 컴퓨터의 것은 운영 체제가 알고, 테스트 프로젝트가 허락한 서버의 것은 물어도 된다.
    /// DNS 기록을 묻는 것(<see cref="ResultFormat.OutsideRecord"/>)은 이 컴퓨터의 이름이어도 서버에 묻는다.
    /// </summary>
    static string? Elsewhere(object value, string kind)
    {
        var name = value.ToString()!;
        if ((value as System.Net.IPAddress ?? (System.Net.IPAddress.TryParse(name, out var written) ? written : null)) is { } address)
        {
            var known = kind == ResultFormat.OutsideAddress || StubAllowed.Knows(address) || (kind == ResultFormat.OutsideEntry && (System.Net.IPAddress.IsLoopback(address) || Here.Value.Addresses.Contains(address)));
            return known ? null : address.ToString();
        }

        return StubAllowed.Knows(name) || (kind != ResultFormat.OutsideRecord && Here.Value.Names.Contains(name.TrimEnd('.'))) || (kind != ResultFormat.OutsideRecord && name.TrimEnd('.').EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)) ? null : name;
    }

    /// <summary>이 컴퓨터의 이름과 주소. 빈 이름도 이 컴퓨터다.</summary>
    static readonly Lazy<(HashSet<string> Names, HashSet<System.Net.IPAddress> Addresses)> Here = new(static () =>
        ([with(StringComparer.OrdinalIgnoreCase), "", .. StubPlaces.Names()],
            [.. System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().SelectMany(static n => n.GetIPProperties().UnicastAddresses).Select(static u => u.Address), System.Net.IPAddress.Any, System.Net.IPAddress.IPv6Any]));

    const string NoCopy = ", which the test project allows but Proofmark cannot copy for this run (it copies only folders, SQLite files and PostgreSQL databases)";

    /// <summary>이 프로세스가 듣는 이 컴퓨터의 포트와, Npgsql이 이은 서버.</summary>
    static readonly ConcurrentDictionary<(System.Net.IPAddress Address, int Port), System.Net.Sockets.Socket?> Listening = [];

    /// <summary>시스템이 정한 포트에 묶인 소켓.</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<System.Net.Sockets.Socket, System.Net.IPEndPoint> Free = [];

    [ThreadStatic]
    static object? serving;

    /// <summary>이 스레드가 바로 뒤에 동기로 연결을 받는 소켓이 제 것인가. 그 사건에는 듣는 곳이 아니라 빈 주소가 적힌다.</summary>
    [ThreadStatic]
    static bool accepting;

    static readonly ConcurrentDictionary<System.Net.IPEndPoint, byte> Servers = [];

    static bool IsOurs(string host, int port) => host == "localhost" ? Open(port).Count > 0 : System.Net.IPAddress.TryParse(host, out var address) && IsOurs(address, port);

    /// <summary>
    /// 그 주소의 그 포트를 이 프로세스가 듣고 있는가. localhost로 이으면 IPv6 주소부터 해 보므로, 같은 포트의 다른 주소는 아무도 듣지 않을 때만 지나간다(거절될 뿐이다).
    /// </summary>
    static bool IsOurs(System.Net.IPAddress address, int port)
    {
        if (!System.Net.IPAddress.IsLoopback(address) || Open(port) is not { Count: > 0 } open) return false;
        if (open.Exists(at => Same(at, address) || at.Equals(System.Net.IPAddress.IPv6Any) || (at.Equals(System.Net.IPAddress.Any) && (address.AddressFamily == at.AddressFamily || address.IsIPv4MappedToIPv6)))) return true;
        return !Array.Exists(System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners(), other =>
            other.Port == port && (Same(other.Address, address) || other.Address.Equals(System.Net.IPAddress.Any) || other.Address.Equals(System.Net.IPAddress.IPv6Any)));
    }

    /// <summary>이 프로세스가 지금 그 포트를 듣는 주소들. 소켓을 닫았으면 다른 프로그램이 그 포트를 얻을 수 있으므로 뺀다.</summary>
    static List<System.Net.IPAddress> Open(int port)
    {
        List<System.Net.IPAddress> open = [];
        foreach (var (at, socket) in Listening)
        {
            if (at.Port != port) continue;
            if (socket?.SafeHandle.IsClosed == true) Listening.TryRemove(at, out _);
            else open.Add(at.Address);
        }

        return open;
    }

    static bool Same(System.Net.IPAddress one, System.Net.IPAddress other) => (one.IsIPv4MappedToIPv6 ? one.MapToIPv4() : one).Equals(other.IsIPv4MappedToIPv6 ? other.MapToIPv4() : other);

    static void BlockPath(string path, string what) => Block(what, PlaceOf(path));

    /// <summary>그 경로를 허락하려면 적을 속성.</summary>
    static string? PlaceOf(string path) => StubAllowed.RootOf(path) is null && Path.GetDirectoryName(path) is { } folder ? FolderPlace(folder) : null;

    /// <summary>
    /// 그 폴더를 허락하려면 적을 속성. 프로젝트 파일에 그대로 붙여 쓸 수 있게, MSBuild와 XML이 달리 읽는 글자는 바꿔 적는다. CLI가 받지 않는 폴더(빌드 출력을 담은 프로젝트 폴더, 홈, 임시 폴더)와 적을 수 없는 이름이면 null이다. 제 임시 폴더는
    /// 사용자의 임시 폴더 안에 있다.
    /// </summary>
    static string? FolderPlace(string folder) => IsUnwritable(folder) || StubPlaces.IsShared(folder, ((string?[])[output, temporary]).OfType<string>()) ? null
        : ResultFormat.StubFolders + "=" + string.Concat(folder.Select(static one => one switch { '%' => "%25", '$' => "%24", '@' => "%40", '*' => "%2A", '?' => "%3F", '&' => "&amp;", '<' => "&lt;", '>' => "&gt;", _ => one.ToString() }));

    /// <summary>속성에 적을 수 없는 이름인가. 폴더들은 ;로 나누어 적고, 앞뒤의 빈칸은 버려진다. Unix의 MSBuild는 \를 구분자로 바꾼다.</summary>
    static bool IsUnwritable(string folder) => folder.Contains(';') || folder.AsSpan().ContainsAnyInRange('\0', '\x1F') || folder.AsSpan().Trim().Length != folder.Length || (!OperatingSystem.IsWindows() && folder.Contains('\\'));

    /// <summary>이 실행에 없는 것을 읽으려 했다는 말과, 있게 하는 속성. 이 명령 안에 생긴 것은 허락한 폴더의 사본에도 넣지 않는다.</summary>
    public static (string What, string? Place) Withheld(string path) => ("read " + path + ResultFormat.Withheld, DiskTrace.IsBorn(path) ? null : PlaceOf(Real(path)));

    /// <summary>이 호스트만의 것인가: 스스로 만든 것, 사본, 제 임시 폴더, 제 사본으로 가는 경로.</summary>
    public static bool IsOwn(string path)
    {
        path = Real(path);
        return IsMine(path) || StubShadow.Sends(path);
    }

    /// <summary>이 호스트가 만든 것인가. 제 임시 폴더에 있으면 감싸지 않은 코드가 만들었어도 그렇다.</summary>
    public static bool IsMine(string path)
    {
        if (Volatile.Read(ref unsettled)) Settle();
        return Has(path);
    }

    static bool Has(string path) => Mine.ContainsKey(path) || IsPrivate(path);

    /// <summary>이 호스트에만 있는 폴더(사본, 제 임시 폴더, 보낸 자리)에 있는가. 앞 실행은 이 폴더들을 모른다.</summary>
    public static bool IsPrivate(string path) => StubShadow.Holds(path) || (copy is not null && IsIn(path, copy)) || (temporary is not null && IsIn(path, temporary));

    public static bool IsIn(string path, string folder) =>
        path.StartsWith(folder, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)
        && (path.Length == folder.Length || path[folder.Length] == Path.DirectorySeparatorChar);

    /// <summary><see cref="FolderCopy.Real"/></summary>
    public static string Real(string path)
    {
        var known = real ??= [with(StringComparer.Ordinal)];
        return known.TryGetValue(path, out var found) ? found : known[path] = FolderCopy.Real(path);
    }

    /// <summary>감싼 호출 하나를 보는 동안 푼 경로. 같은 경로를 여러 규칙이 묻는다. 다음 호출이 시작하면 버린다: 그 사이에 링크가 바뀔 수 있다.</summary>
    [ThreadStatic]
    static Dictionary<string, string>? real;

    /// <param name="isNew">새 호출의 첫 알림인가.</param>
    public static void Forget(bool isNew)
    {
        real?.Clear();
        if (!isNew) return;
        leaving = null;
        StubShadow.Release();
    }

    /// <summary><see cref="ResultFormat.StubLoadsVariable"/>의 것과, 원래 출력 폴더.</summary>
    static readonly Dictionary<string, string> Loads = [with(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase)];
    static string? output;

    /// <summary>앞 명령의 stub이 남겼고 지우지 못한 것들. 링크를 푼 경로다.</summary>
    static readonly HashSet<string> Left = [with(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase)];

    /// <summary>그 경로가 앞 명령의 stub이 남긴 것이거나 그 안인가. 그러면 남긴 것을 돌려준다.</summary>
    public static string? LeftAt(string path) => Left.Count == 0 ? null : LeftHere(Real(path));

    /// <summary><see cref="LeftAt"/>과 같지만, 링크면 가리키는 것이 아니라 링크 자신을 본다.</summary>
    /// <param name="path">폴더까지는 링크를 푼 경로.</param>
    public static string? LeftHere(string path) => Left.FirstOrDefault(left => IsIn(path, left));

    /// <summary>바로 뒤의 <see cref="ResultFormat.OutsideInvoke"/>가 이름으로 찾을 멤버와 찾는 방법, 형식을 찾을 어셈블리. 감싼 코드가 같은 스레드에서 바로 앞에 넘긴다.</summary>
    [ThreadStatic]
    static string? sought;

    [ThreadStatic]
    static BindingFlags? seeking;

    [ThreadStatic]
    static Assembly? home;

    /// <summary>방금 알린 invoke가 어느 연결이든 여는 메서드(IDbConnection.Open)인가. 무엇을 여는지는 바로 뒤에 오는 객체가 말한다.</summary>
    [ThreadStatic]
    static bool opens;

    const BindingFlags Every = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>값을 모르고 부르는 메서드나, 생성자를 모르고 만드는 형식 하나에 대해 정한 것.</summary>
    static readonly ConcurrentDictionary<(MemberInfo Member, bool IsBlind), (string? Blocks, string? Waits)> Reflected = [];

    /// <summary>
    /// 리플렉션으로 부르거나, 대리자나 식 트리로 만드는 것. 감싼 것은 이 호출이지 그 메서드가 아니다. 바로 부르는 자리에서 막을지 볼 일이면 값과 상관없이 막는다.
    /// 표는 바로 부르는 자리를 감싸는 쪽과 같다(<see cref="OutsideCalls"/>).
    /// </summary>
    /// <param name="isBlind">무엇을 넘겨 부를지 볼 수 없는가. 그러면 파일을 읽는 것도 막는다: 앞 실행이 남긴 것을 읽어도 알 수 없다.</param>
    static void Invoke(object? value, bool isBlind = false)
    {
        var (name, how) = (sought, seeking ?? BindingFlags.InvokeMethod);
        (sought, seeking, home, opens) = (null, null, null, false);
        // 인자를 또 만들어 넘기면 무엇을 넘기는지 볼 수 없다.
        isBlind |= value is System.ComponentModel.Design.Serialization.InstanceDescriptor { Arguments: var arguments } && arguments.OfType<System.ComponentModel.Design.Serialization.InstanceDescriptor>().Any();
        foreach (var member in Called(value, name, how))
        {
            var (blocks, waits) = Reflected.GetOrAdd((member, isBlind), static call => Through(call.Member, call.IsBlind));
            if (blocks is not null) Block(blocks);
            Await(waits);
            opens |= !isBlind && member is MethodInfo && Opens(member.DeclaringType!, member.Name);
        }
    }

    /// <summary>이름으로 만들 형식. 찾지 못하는 것은 만들어지지도 않으므로 null이다. 어셈블리를 적지 않으면 부르는 어셈블리의 형식이고, 그 안의 호출은 감쌌다.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = StubRun.NotTrimmed)]
    static Type? Named(string? name)
    {
        try
        {
            return name is null ? null : (home ?? (sought is { Length: > 0 } given ? Assembly.Load(given) : null))?.GetType(name, throwOnError: false, ignoreCase: true);
        }
        catch (Exception error) when (error is IOException or BadImageFormatException or ArgumentException or TypeLoadException)
        {
            return null;
        }
        finally
        {
            (sought, home) = (null, null);
        }
    }

    /// <summary>데이터베이스 연결을 여는 메서드인가.</summary>
    static bool Opens(Type type, string member) => member.StartsWith("Open", StringComparison.Ordinal) && (typeof(IDbConnection).IsAssignableFrom(type) || typeof(System.Data.Common.DbDataSource).IsAssignableFrom(type));

    /// <summary>안에서 하는 호출을 감싼 코드인가: 사본의 어셈블리와, 실행 중에 만든 것(그 안의 호출은 만들 때 보았다). SQLite의 드라이버만은 네이티브를 막지 않았다.</summary>
    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = StubRun.NotTrimmed)]
    static bool IsWrapped(Type type) => type.Namespace != "SQLitePCL" && (type.Assembly.IsDynamic || (type.Assembly.Location is { Length: > 0 } file && copy is not null && IsIn(Path.GetFullPath(file), copy)));

    /// <summary>설치한 .NET의 공유 프레임워크들이 있는 폴더.</summary>
    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = StubRun.NotTrimmed)]
    static readonly string? shared = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(typeof(object).Assembly.Location)));

    /// <summary>.NET 자신의 어셈블리인가. 그 안의 네이티브 호출은 표로 본다.</summary>
    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = StubRun.NotTrimmed)]
    static bool IsShared(Assembly assembly) => !assembly.IsDynamic && assembly.Location is { Length: > 0 } file && shared is { Length: > 0 } && IsIn(file, shared);

    /// <summary>사용자나 패키지가 네이티브 코드를 부르려고 선언한 메서드인가.</summary>
    static bool IsNative(MethodBase method) => (method.Attributes & MethodAttributes.PinvokeImpl) != 0 && !IsShared(method.Module.Assembly);

    /// <summary>
    /// 그 값으로 부르게 될 것. 이름으로 찾는 것은 그 이름의 것 모두다. 인자를 모르므로 생성자는 가리지 않고 형식을 돌려준다.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = StubRun.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = StubRun.NotTrimmed)]
    static IEnumerable<MemberInfo> Called(object? value, string? name, BindingFlags how)
    {
        if (name is not null && value is not null && (how & BindingFlags.CreateInstance) == 0)
        {
            var type = value as Type ?? value.GetType();
            List<string> names = [name];
            if ((how & (BindingFlags.SetProperty | BindingFlags.PutDispProperty | BindingFlags.PutRefDispProperty)) != 0) names.Add("set_" + name);
            if ((how & BindingFlags.GetProperty) != 0) names.Add("get_" + name);
            return names.SelectMany(one => type.GetMember(one, MemberTypes.Method, Every | BindingFlags.FlattenHierarchy | BindingFlags.IgnoreCase));
        }

        return value switch
        {
            // 속성을 넘기는 것은 값을 쓰는 호출뿐이다.
            PropertyInfo written => written.GetSetMethod(nonPublic: true) is { } set ? [set] : [],
            MethodBase or Type => [(MemberInfo)value],
            MethodCallExpression call => [call.Method],
            NewExpression { Constructor: { } made } => [made],
            MemberAssignment { Member: PropertyInfo bound } => Called(bound, null, how),
            // 인자가 또 이런 것이면 .NET이 그것도 부른다.
            System.ComponentModel.Design.Serialization.InstanceDescriptor described => described.Arguments.OfType<System.ComponentModel.Design.Serialization.InstanceDescriptor>().Prepend<object?>(described.MemberInfo).SelectMany(one => Called(one, null, how)),
            System.ComponentModel.PropertyDescriptor { ComponentType: { } owner } property => owner.GetMember(property.Name, MemberTypes.Property, Every).SelectMany(one => Called(one, null, how)),
            BinaryExpression { Left: MemberExpression { Member: PropertyInfo left } } => Called(left, null, how),
            UnaryExpression { Operand: MemberExpression { Member: PropertyInfo only } } => Called(only, null, how),
            _ => [],
        };
    }

    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = StubRun.NotTrimmed)]
    static (string? Blocks, string? Waits) Through(MemberInfo member, bool isBlind)
    {
        if ((member as Type ?? member.DeclaringType) is not { } type) return default;
        var name = $"{type.FullName}{(member is Type or ConstructorInfo ? "" : "." + member.Name)}";
        if (member is MethodBase called && IsNative(called)) return ($"call native code through reflection ({name})", null);
        // 추상 형식의 것은 부를 때의 객체로 본다. 모의 객체를 만드는 패키지는 그 메서드를 핸들로 적는다.
        if (!type.IsAbstract && Opens(type, member.Name)) return ($"open the database connection {type.FullName} through reflection", null);
        if (type.IsCOMObject) return ("use a COM component", null);
        if (IsWrapped(type)) return default;
        string? waits = null;
        foreach (var method in member is Type ? type.GetConstructors(Every & ~BindingFlags.Static) : (IEnumerable<MethodBase>)[(MethodBase)member])
        {
            var reached = Reach(type, method, isBlind);
            if (reached.Blocks) return ($"use {name} through reflection", null);
            waits ??= reached.Waits;
        }

        return (null, waits);
    }

    /// <summary>값을 모르고 부르면 막아야 하는가, 그리고 다른 프로세스와 서로 보이는 것이면 무엇인가. <paramref name="isBlind"/>면 무엇을 읽는지도 알 수 없어 읽는 것도 막는다.</summary>
    /// <param name="actual">dynamic으로 부르는 객체의 형식. 다른 길에서는 모르므로 null이다.</param>
    /// <returns>Places는 경로일 수 있는 매개 변수의 자리다.</returns>
    static (bool Blocks, string? Waits, List<int> Places) Reach(Type type, MethodBase method, bool isBlind, Type? actual = null)
    {
        var instance = method is MethodInfo { IsStatic: false };
        var parameters = method.GetParameters();
        List<OutsideArgument> arguments = [.. instance ? [new(0x12, type.Name)] : (OutsideArgument[])[], .. parameters.Select(static p => Given(p.ParameterType))];
        var space = type.Namespace ?? "";
        List<(int Index, string Kind)> kinds =
        [
            .. OutsideCalls.Reaches(space, type.Name, method.Name, instance, method is MethodInfo { ReturnType: var answer } && answer != typeof(void), arguments, DriverPart.None),
            .. OutsideCalls.Probes(space, type.Name, method.Name, instance, arguments),
        ];
        // XML의 주소를 푸는 객체를 바꿔 넘기지 못하면(StubXml), 그것이 어느 파일을 여는지도 알 수 없다.
        var hides = isBlind && actual is null && Array.Exists(parameters, static one => one.ParameterType == typeof(System.Xml.XmlResolver));
        return (hides || kinds.Exists(Changes) || (isBlind && kinds.Exists(Reads)), kinds.Select(static k => k.Kind).FirstOrDefault(IsWait), [.. kinds.Where(IsPlace).Select(PlaceOf)]);

        int PlaceOf((int Index, string Kind) k) => k.Index - (instance ? 1 : 0);
        bool IsPlace((int Index, string Kind) k) => k.Kind == ResultFormat.DiskAny && parameters[PlaceOf(k)] is var one && (typeof(FileSystemInfo).IsAssignableFrom(one.ParameterType)
            || ((one.ParameterType == typeof(string) || one.ParameterType == typeof(Uri)) && OutsideCalls.IsFile(space, type.Name, method.Name, one.Name)));
        static bool IsWait(string kind) => kind == ResultFormat.OutsideEnd || kind.StartsWith(ResultFormat.OutsideWait, StringComparison.Ordinal);
        // 데이터베이스 연결은 형식으로 안다(Opens). 파일에서 불러오는 어셈블리는 불러온 뒤에 다시 본다(Loaded).
        bool Changes((int Index, string Kind) k) => k.Kind != ResultFormat.OutsideOpen && !IsWait(k.Kind) && (OutsideCalls.IsGuarded(k.Kind) || k.Kind == ResultFormat.OutsideAccepts) && (isBlind || k.Kind != ResultFormat.OutsideLoad || k.Index < 0);
        bool Reads((int Index, string Kind) k) => k.Kind switch
        {
            // 스트림을 읽는 것은 파일의 것일 때만 파일을 읽는다.
            ResultFormat.DiskSee or ResultFormat.DiskItself or ResultFormat.DiskList or ResultFormat.DiskTree => k.Index != 0 || !instance || !typeof(Stream).IsAssignableFrom(type) || typeof(FileStream).IsAssignableFrom(actual ?? type),
            ResultFormat.DiskObject => actual is not null,
            // dynamic으로 넘기는 것은 부를 때마다 값으로 본다(GuardedBinder).
            ResultFormat.DiskAny => IsPlace(k) && (actual is null || OutsideCalls.ReadsAddress(space, type.Name, method.Name)),
            _ => false,
        };
    }

    /// <summary>감싸는 쪽이 서명에서 보는 것과 같게 적은 인자 하나.</summary>
    static OutsideArgument Given(Type type) => type switch
    {
        { IsByRef: true } => new(0x10, null),
        { IsArray: true } => new(0x1D, null),
        { IsGenericParameter: true } => new(0x13, null),
        { IsGenericType: true } => new(0x15, null),
        { IsEnum: true } => new(0x11, type.Name),
        _ when type == typeof(object) => new(0x1C, null),
        _ => Type.GetTypeCode(type) switch
        {
            TypeCode.String => new(0x0E, null),
            TypeCode.Boolean => new(0x02, null),
            TypeCode.Int32 => new(0x08, null),
            TypeCode.Object or TypeCode.Decimal or TypeCode.DateTime or TypeCode.DBNull => type.IsPrimitive || type.IsPointer ? new(0, null) : new(type.IsValueType ? (byte)0x11 : (byte)0x12, type.Name),
            _ => new(0, null),
        },
    };

    /// <summary>다른 프로세스와 서로 보이는 것이면 차례를 기다린다. 프로세스를 끝내는 것은 사례 안에서만 막는다: 대리자를 만들기만 한 것일 수 있다.</summary>
    static void Await(string? waits)
    {
        if (waits == ResultFormat.OutsideEnd)
        {
            if (StubRun.CurrentId is not null) Block("end the test process");
        }
        else if (waits is not null) Check(waits, null, writes: true);
    }

    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = StubRun.NotTrimmed)]
    static void Loaded(Assembly assembly)
    {
        if (assembly.IsDynamic || copy is null || assembly.Location is not { Length: > 0 } file || IsIn(Path.GetFullPath(file), copy)) return;
        if (IsShared(assembly) || (Path.GetDirectoryName(Assembly.GetEntryAssembly()?.Location) is { Length: > 0 } app && IsIn(file, app)) || assembly == typeof(OutsideGuard).Assembly) return;
        // CLI가 시작할 때 건 훅의 어셈블리.
        if (assembly.GetName().Name == "Proofmark.Cli") return;
        Stop("load " + file + ", an assembly from outside the build output");
    }

    /// <summary>
    /// dynamic으로 부르려는 것을 막을지 정한다. 한 번 정한 규칙은 같은 형식의 다음 호출에 다시 쓰이고 그때는 묻지 않으므로, 형식과 멤버의 이름으로 정한다. 그 이름의 메서드 하나라도 바깥을 바꾸면 막고, 무엇을
    /// 읽는지 알 수 없으므로 파일을 읽는 것도 막는다.
    /// </summary>
    /// <param name="accessor">속성이면 "get_"이나 "set_".</param>
    /// <param name="count">넘기는 인자의 수. 모르면 null이다.</param>
    /// <returns>경로일 수 있는 인자의 자리. 막지 않으므로 부를 때마다 값을 본다(<see cref="Pass"/>).</returns>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = StubRun.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = StubRun.NotTrimmed)]
    public static HashSet<int> Call(Type type, string? member, bool constructs, string accessor = "", int? count = null)
    {
        HashSet<int> places = [];
        var name = $"{type.FullName}{(member is null ? "" : "." + member)}";
        if (type.IsCOMObject) Block("use a COM component through dynamic");
        if (member is not null && Opens(type, member) && !type.Assembly.IsDynamic) Block($"open the database connection {type.FullName} through dynamic");
        for (var at = type; at is not null; at = constructs ? null : at.BaseType)
        {
            // .NET의 공개가 아닌 것은 이름이 같아도 dynamic으로 부를 수 없다.
            var visible = IsShared(at.Assembly) ? Every & ~BindingFlags.NonPublic : Every;
            foreach (var method in constructs ? at.GetConstructors(visible & ~BindingFlags.Static) : member is null ? [] : at.GetMember(accessor + member, MemberTypes.Method, visible | BindingFlags.DeclaredOnly).OfType<MethodBase>())
            {
                if (count is { } given && !Takes(method.GetParameters(), given)) continue;
                if (IsNative(method)) Block($"call native code through dynamic ({name})");
                if (IsWrapped(at)) continue;
                var reached = Reach(at, method, isBlind: true, type);
                if (reached.Blocks) Block($"use {name} through dynamic");
                Await(reached.Waits);
                places.UnionWith(reached.Places);
            }
        }

        return places;

        // 이름을 적은 인자는 순서가 다를 수 있으므로 수만 본다.
        static bool Takes(ParameterInfo[] parameters, int given)
        {
            var many = parameters is [.., var last] && last.IsDefined(typeof(ParamArrayAttribute), inherit: false);
            return given >= parameters.Count(static p => !p.IsOptional) - (many ? 1 : 0) && (many || given <= parameters.Length);
        }
    }

    /// <summary>dynamic으로 넘기는, 경로일 수 있는 인자를 바로 부를 때처럼 알리고 대신 넘길 것을 준다.</summary>
    public static object? Pass(object? value)
    {
        DiskTrace.Note(ResultFormat.DiskAny, value);
        return StubShadow.Redirect(value);
    }

    /// <param name="what">하려던 일. "stopped this test from trying to" 뒤에 온다.</param>
    /// <param name="place">허락하려면 테스트 프로젝트에 적을 속성("이름=값"). 허락할 수 없는 일이면 null이다.</param>
    [DoesNotReturn]
    public static void Block(string what, string? place = null)
    {
        DiskTrace.Handed();
        Note(what, place);
        throw new StubBlockedException(what, place);
    }

    /// <summary>이 호스트만의 임시 폴더.</summary>
    static readonly string? temporary = RunVariables.Get(ResultFormat.StubTemporaryVariable) is { Length: > 0 } folder ? Real(folder) : null;
    static readonly HashSet<string> Noted = [];
    static readonly ConcurrentDictionary<string, byte> Names = [with(StringComparer.Ordinal)];

    /// <summary>
    /// 그 이름의 Mutex, Semaphore, EventWaitHandle이 이미 있는가. 새로 만드는 것은 새 파일처럼 된다: 마지막 핸들이 닫히면 사라져 다음 실행에 남지 않는다. 사용자나 세션으로 가리는 이름도 본다.
    /// 볼 수 없으면(권한) 던지고, 그러면 막는다.
    /// </summary>
    static bool IsNamed(string name)
    {
        foreach (var (user, session) in ((bool, bool)[])[(false, false), (true, false), (false, true), (true, true)])
        {
            NamedWaitHandleOptions options = new() { CurrentUserOnly = user, CurrentSessionOnly = session };
            try
            {
                if (Mutex.TryOpenExisting(name, options, out var mutex)) return Close(mutex);
                if (!OperatingSystem.IsWindows()) continue;
                if (Semaphore.TryOpenExisting(name, options, out var semaphore)) return Close(semaphore);
                if (EventWaitHandle.TryOpenExisting(name, options, out var signal)) return Close(signal);
            }
            catch (ArgumentException)
            {
                // Global\로 시작하는 이름은 세션으로 가릴 수 없다.
            }
        }

        return false;
    }

    /// <summary>이 호스트 자신인가. 아직 시작하지 않은 것은 .NET이 스스로 거절한다.</summary>
    static bool IsThis(Process process)
    {
        try
        {
            return process.Id == Environment.ProcessId;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    /// <summary>이 호스트의 스레드인가. .NET의 객체는 어느 프로세스의 것인지 말하지 않는다.</summary>
    static bool IsThis(ProcessThread thread)
    {
        using var own = Process.GetCurrentProcess();
        return own.Threads.Cast<ProcessThread>().Any(one => one.Id == thread.Id);
    }

    static bool Close(WaitHandle handle)
    {
        handle.Dispose();
        return true;
    }

    static void Note(string what, string? place)
    {
        StubRun.Blocked(what, place);
        Record(new(StubRun.CurrentId, what, place));
    }

    /// <summary>CLI가 읽을 줄 하나. 같은 것은 한 번만 적는다.</summary>
    public static void Record(StubBlock block)
    {
        var line = StubBlock.Line(block);
        lock (Writing)
            if (Noted.Add(line) && events is not null) File.AppendAllText(events, line + "\n");
    }

    /// <summary>던져서 막을 수 없는 자리에서, 일이 일어나기 전에 이 호스트를 끝낸다. 끝나지 않은 property는 거부가 아니다. 테스트 프레임워크가 가로채지 않는 표준 오류에 까닭을 적는다.</summary>
    static void Stop(string what, string? place = null)
    {
        Note(what, place);
        using (var error = Console.OpenStandardError()) error.Write(System.Text.Encoding.UTF8.GetBytes($"\n{ResultFormat.StoppedMark}{what}\n"));
        using var self = Process.GetCurrentProcess();
        self.Kill();
        Thread.Sleep(Timeout.Infinite);
    }

    /// <summary>프레임워크가 스스로 잇는 연결의 사건.</summary>
    sealed class Backstop : EventListener, IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
    {
        public Backstop() => DiagnosticListener.AllListeners.Subscribe(this);

        /// <summary>
        /// 지금도 stub 실행인가. 한 번 듣기 시작하면 프로세스가 끝날 때까지 듣는다. 손으로 정한 PROOFMARK_STUB는 도는 동안 지울 수 있고(<see cref="RunVariables"/>), 그 뒤의 연결은 막을 까닭이
        /// 없다. Unix에서는 이름 있는 파이프도 소켓이라 여기에 걸린다.
        /// </summary>
        static bool IsOnStub => ResultFiles.Stub() is not null;

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "System.Net.Sockets") EnableEvents(source, EventLevel.Informational);
        }

        protected override void OnEventWritten(EventWrittenEventArgs written)
        {
            if (own || written.EventName is not ("ConnectStart" or "AcceptStart") || !IsOnStub) return;
            if (accepting && written.EventName == "AcceptStart")
            {
                accepting = false;
                return;
            }

            var point = StubAllowed.EndPoint(written.Payload is [string text, ..] ? text : null);
            if (written.EventName == "ConnectStart")
            {
                if (point is null || !(IsOurs(point.Address, point.Port) || Servers.Keys.Any(server => server.Port == point.Port && Same(server.Address, point.Address))))
                    Stop("connect a socket" + (point is null ? "" : " to " + point + (StubAllowed.Address(point.Address, point.Port) ? NoCopy : "")));
                return;
            }

            // 시스템이 정한 포트로 듣는 소켓은 사건에 처음 청한 0을 적는다.
            if (point is not null && ((point.Port == 0 && System.Net.IPAddress.IsLoopback(point.Address)) || Open(point.Port).Exists(at => Same(at, point.Address)))) return;
            if (point is not null && StubAllowed.Address(point.Address, point.Port))
            {
                Listening[(point.Address, point.Port)] = null;
                return;
            }

            // 모르는 주소에는 무엇을 적으라고 할 수 없다.
            Stop("listen on a socket" + (point is null ? "" : " at " + point), point is null ? null : HostPlace(System.Net.IPAddress.IsLoopback(point.Address) ? "localhost" : point.Address.ToString(), point.Port));
        }

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "HttpHandlerDiagnosticListener") listener.Subscribe(this);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = StubRun.NotTrimmed)]
        public void OnNext(KeyValuePair<string, object?> written)
        {
            if (written.Key != "System.Net.Http.HttpRequestOut.Start" || !IsOnStub) return;
            var to = (written.Value?.GetType().GetProperty("Request")?.GetValue(written.Value) as HttpRequestMessage)?.RequestUri;
            if (to is { IsAbsoluteUri: true } && IsOurs(to.IdnHost, to.Port)) return;
            Block("send an HTTP request" + (to is { IsAbsoluteUri: true } ? $" to {to.IdnHost}:{to.Port}" + (StubAllowed.Host(to.IdnHost, to.Port) ? NoCopy : "") : ""));
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }
    }
}

/// <summary>
/// dynamic 호출 자리의 바인더를 싼 것. 런타임은 그 자리에서 처음 보는 형식마다 <see cref="Bind"/>를 부르고, 만든 규칙을 같은 형식에 다시 쓴다. 정적 멤버와 생성자를 부르는 자리에서는
/// 첫 인자가 그 형식이다.
/// </summary>
[UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The CLI puts this binder only into a stub run, which is not compiled ahead of time.")]
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The CLI puts this binder only into a stub run, which is not trimmed.")]
internal sealed class GuardedBinder(CallSiteBinder inner) : CallSiteBinder
{
    public override Expression Bind(object[] args, ReadOnlyCollection<ParameterExpression> parameters, LabelTarget returnLabel)
    {
        var (member, accessor) = inner switch { InvokeMemberBinder i => (i.Name, ""), GetMemberBinder g => (g.Name, "get_"), SetMemberBinder s => (s.Name, "set_"), _ => ((string?)null, "") };
        // 생성자를 부르는 바인더만 이 가운데 아무것도 아니다.
        var constructs = inner is not (InvokeMemberBinder or GetMemberBinder or SetMemberBinder or InvokeBinder or BinaryOperationBinder or UnaryOperationBinder or ConvertBinder or GetIndexBinder or SetIndexBinder);
        // 첫 인자가 Type이면 그 형식의 정적 멤버를 부르는 자리이거나 Type 자신의 멤버를 부르는 자리다. 바인더가 드러내지 않으므로 둘 다 본다.
        HashSet<int> places = [];
        if (args is [Type named, ..]) places.UnionWith(OutsideGuard.Call(named, member, constructs, accessor, args.Length - 1));
        if (args is [{ } receiver, ..]) places.UnionWith(OutsideGuard.Call(receiver.GetType(), member, constructs: false, accessor, args.Length - 1));
        // 규칙은 같은 형식의 다음 호출에 다시 쓰인다. 그래서 경로일 수 있는 인자는 규칙이 스스로 부를 때마다 보고, 엔진이 준 것을 넘긴다.
        List<(ParameterExpression Given, ParameterExpression Passed)> looks = [.. parameters.Skip(1).Where((given, at) => places.Contains(at) && !given.IsByRef).Select(static given => (given, Expression.Variable(given.Type)))];
        if (looks.Count == 0) return inner.Bind(args, parameters, returnLabel);
        var rule = inner.Bind(args, new([.. parameters.Select(one => looks.Find(look => look.Given == one).Passed ?? one)]), returnLabel);
        return Expression.IfThen(Expression.TypeEqual(parameters[0], args[0].GetType()),
            Expression.Block(looks.Select(static look => look.Passed), [.. looks.Select(static look => Expression.Assign(look.Passed, Expression.Convert(Expression.Call(Pass, Expression.Convert(look.Given, typeof(object))), look.Given.Type))), rule]));
    }

    static readonly MethodInfo Pass = ((Func<object?, object?>)OutsideGuard.Pass).Method;
}

/// <summary>stub 실행이 바깥 상태에 닿으려 해서 막았다.</summary>
internal sealed class StubBlockedException(string what, string? place) : InvalidOperationException(
    $"Proofmark stopped this test from trying to {what}. The tests run here on a stub, wrong code that Proofmark made, so a wrong value could have damaged data outside the tests.")
{
    /// <summary>하려던 일.</summary>
    public string What => what;

    /// <summary>허락하려면 테스트 프로젝트에 적을 속성. 허락할 수 없는 일이면 null이다.</summary>
    public string? Place => place;

    /// <summary>이 예외이거나 그 안에 든, 막힌 일. 없으면 null이다.</summary>
    public static StubBlockedException? In(Exception? error) => error switch
    {
        null => null,
        StubBlockedException blocked => blocked,
        AggregateException many => many.InnerExceptions.Select(In).FirstOrDefault(static one => one is not null),
        _ => In(error.InnerException),
    };
}
