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

    /// <summary>이 스레드가 방금 지우거나 옮기려는 폴더 안의, 스스로 만든 것의 나머지 경로.</summary>
    [ThreadStatic]
    static IReadOnlyList<string>? moved;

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
                case ResultFormat.DiskOwn or ResultFormat.DiskOpen when writes && PathOf(value) is { } path:
                    Write(path);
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
                case ResultFormat.DiskMadeInside when PathOf(value) is { } path && Path.GetDirectoryName(Real(path)) is { } parent && IsMine(parent):
                    Make(Real(path));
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
                case ResultFormat.OutsideInvoke:
                    Invoke(value);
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

    static void Write(string path, bool shadows = true)
    {
        path = Real(path);
        if (IsMine(path)) return;
        if (shadows && StubShadow.Of(path) is not null)
        {
            moved = null;
            return;
        }

        // 허락한 폴더에는 새 파일도 만들지 않는다. 사본에 만든다.
        if (Path.Exists(path) || StubAllowed.RootOf(path) is not null)
        {
            if (!(shadows && StubShadow.Ask(path))) BlockPath(path, "change " + path);
            return;
        }

        Make(path);
        // 방금 옮긴 폴더면 그 안에 만든 것도 새 자리에서 제 것이다. 새 자리에는 아무것도 없었으므로 남의 것이 섞이지 않는다.
        foreach (var inside in moved ?? []) Make(path + inside);
        moved = null;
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

    static void Remove(string path)
    {
        // 링크를 지우면 가리키는 곳은 그대로다. 그래서 마지막 이름은 풀지 않는다.
        path = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)) is { } parent ? Path.Combine(Real(parent), Path.GetFileName(Path.TrimEndingDirectorySeparator(path))) : path;
        if (StubShadow.Of(path) is { } shadow)
        {
            // 옮기면 그 안의 것도 새 자리에서 제 것이다.
            moved = Directory.Exists(shadow) ? [.. Inside(shadow).Select(entry => entry[shadow.Length..])] : [];
            return;
        }

        if (!Path.Exists(path) && new FileInfo(path).LinkTarget is null) return;
        if (!IsMine(path))
        {
            if (StubShadow.Ask(path)) return;
            BlockPath(path, "delete or move " + path);
        }

        if (!Directory.Exists(path) || new DirectoryInfo(path).LinkTarget is not null) return;
        foreach (var entry in Inside(path))
            if (!IsMine(entry))
            {
                if (StubShadow.Ask(path)) return;
                BlockPath(entry, $"delete or move {path}, which holds {entry}");
            }

        moved = [.. Mine.Keys.Where(mine => mine != path && IsIn(mine, path)).Select(mine => mine[path.Length..])];
        foreach (var gone in moved) Mine.TryRemove(path + gone, out _);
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

                Block($"write many files into {path}, which holds {other}", ResultFormat.StubFolders + "=" + path);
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

    /// <summary>SQLitePCLRaw에서 파일이나 네이티브 코드를 열거나 위의 authorizer를 떼는 것. 감싸는 쪽(CLI의 DiskProbe)과 같다.</summary>
    static bool OpensSqlite(Type type, string member) => type.Namespace == "SQLitePCL" && ResultFormat.OpensSqlite(member);

    static string HostPlace(string name, int? at) => $"{ResultFormat.StubHosts}={(name.Contains(':') ? "[" + name + "]" : name)}{(at is null ? "" : ":" + at)}";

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
    {
        var network = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties();
        return ([with(StringComparer.OrdinalIgnoreCase), "", "localhost", System.Net.Dns.GetHostName(), Environment.MachineName, network.HostName, $"{network.HostName}.{network.DomainName}".TrimEnd('.')],
            [.. System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().SelectMany(static n => n.GetIPProperties().UnicastAddresses).Select(static u => u.Address), System.Net.IPAddress.Any, System.Net.IPAddress.IPv6Any]);
    });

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
    static string? PlaceOf(string path) => StubAllowed.RootOf(path) is null && Path.GetDirectoryName(path) is { } folder ? ResultFormat.StubFolders + "=" + folder : null;

    /// <summary>이 실행에 없는 것을 읽으려 했다는 말과, 있게 하는 속성. 이 명령 안에 생긴 것은 허락한 폴더의 사본에도 넣지 않는다.</summary>
    public static (string What, string? Place) Withheld(string path) => ("read " + path + ResultFormat.Withheld, DiskTrace.IsBorn(path) ? null : PlaceOf(Real(path)));

    /// <summary>이 호스트만의 것인가: 스스로 만든 것, 사본, 제 임시 폴더, 제 사본으로 가는 경로.</summary>
    public static bool IsOwn(string path)
    {
        path = Real(path);
        return IsMine(path) || StubShadow.Sends(path) || (temporary is not null && IsIn(path, temporary));
    }

    public static bool IsMine(string path)
    {
        if (Volatile.Read(ref unsettled)) Settle();
        return Has(path);
    }

    static bool Has(string path) => Mine.ContainsKey(path) || StubShadow.Holds(path) || (copy is not null && IsIn(path, copy));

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

    public static void Forget() => real?.Clear();

    /// <summary><see cref="ResultFormat.StubLoadsVariable"/>의 것과, 원래 출력 폴더.</summary>
    static readonly Dictionary<string, string> Loads = [with(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase)];
    static string? output;

    /// <summary>앞 명령의 stub이 남겼고 지우지 못한 것들. 링크를 푼 경로다.</summary>
    static readonly HashSet<string> Left = [with(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase)];

    /// <summary>그 경로가 앞 명령의 stub이 남긴 것이거나 그 안인가. 그러면 남긴 것을 돌려준다.</summary>
    public static string? LeftAt(string path)
    {
        if (Left.Count == 0) return null;
        path = Real(path);
        return Left.FirstOrDefault(left => IsIn(path, left));
    }

    /// <summary>리플렉션으로 부르거나 대리자로 만드는 메서드. 감싼 것은 이 호출이지 그 메서드가 아니므로, 막을 수 있는 일이면 값과 상관없이 막는다.</summary>
    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = StubRun.NotTrimmed)]
    static void Invoke(object? value)
    {
        if (value is not MemberInfo member || (member as Type ?? member.DeclaringType) is not { } type) return;
        if (member is MethodBase { Attributes: var attributes } && (attributes & MethodAttributes.PinvokeImpl) != 0) Block($"call native code through reflection ({type.FullName}.{member.Name})");
        if (typeof(IDbConnection).IsAssignableFrom(type) && !type.IsAbstract && member.Name.StartsWith("Open", StringComparison.Ordinal)) Block($"open the database connection {type.FullName} through reflection");
        if (OpensSqlite(type, member.Name)) Block($"use {type.FullName}.{member.Name} through reflection");
        if (type.Assembly.Location is { Length: > 0 } file && copy is not null && IsIn(Path.GetFullPath(file), copy)) return;
        if ((type.Namespace, type.Name) is ("Microsoft.Win32" or "System.IO.Pipes" or "System.IO.MemoryMappedFiles" or "System.Net.NetworkInformation", _) or ("System.Diagnostics", "Process" or "EventLog")) Turn.Alone();

        var name = member is Type ? "" : member.Name;
        var reads = name is "Exists" or "OpenRead" or "OpenText" or "ToString" or "Refresh" or "GetType" || ((string[])["Read", "Get", "get_", "Enumerate"]).Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
        var reaches = (type.Namespace, type.Name) switch
        {
            ("System.IO", "File" or "Directory" or "FileInfo" or "DirectoryInfo" or "FileSystemInfo" or "FileStream" or "StreamWriter") => !reads,
            ("System.Net.Sockets" or "System.Net.Mail" or "System.IO.Pipes" or "System.Net.WebSockets" or "Microsoft.Win32", _) => !reads,
            ("System.Net", "Dns" or "DnsResolver") => ResultFormat.LooksUp(name) is not null,
            ("System.Diagnostics", "EventLog" or "EventLogTraceListener") => !reads,
            // 이름을 모르므로 이름을 받는 것이면 막는다.
            ("System.Threading", "Mutex" or "Semaphore" or "EventWaitHandle" or "MutexAcl" or "SemaphoreAcl" or "EventWaitHandleAcl") =>
                member is Type or ConstructorInfo or MethodInfo { IsStatic: true },
            ("System", "Environment") => member is MethodInfo { Name: "SetEnvironmentVariable" } set && set.GetParameters().Length == 3,
            _ => ResultFormat.StartsProcess(type.Namespace, type.Name, name) || ResultFormat.StopsProcess(type.Namespace, type.Name, name),
        };
        if (reaches && member is not Type { IsInterface: true }) Block($"use {type.FullName}{(name.Length == 0 ? "" : "." + name)} through reflection");
    }

    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = StubRun.NotTrimmed)]
    static void Loaded(Assembly assembly)
    {
        if (assembly.IsDynamic || copy is null || assembly.Location is not { Length: > 0 } file || IsIn(Path.GetFullPath(file), copy)) return;
        string?[] known = [Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(typeof(object).Assembly.Location))), Path.GetDirectoryName(Assembly.GetEntryAssembly()?.Location)];
        if (known.Any(folder => folder is { Length: > 0 } && IsIn(file, folder)) || assembly == typeof(OutsideGuard).Assembly) return;
        // CLI가 시작할 때 건 훅의 어셈블리.
        if (assembly.GetName().Name == "Proofmark.Cli") return;
        Stop("load " + file + ", an assembly from outside the build output");
    }

    /// <summary>
    /// dynamic으로 부르려는 것을 막을지 정한다. 한 번 정한 규칙은 같은 형식의 다음 호출에 다시 쓰이고 그때는 묻지 않으므로, 형식과 멤버의 이름으로 정한다. 그래서 읽기만 하는
    /// 멤버도 막는다: 앞 실행의 흔적을 보았는지 알 수 없다.
    /// </summary>
    public static void Call(Type type, string? member, bool constructs)
    {
        for (var at = type; at is not null; at = at.BaseType)
            if (Reaches(at, member ?? "", constructs)) Block($"use {type.FullName}{(member is null ? "" : "." + member)} through dynamic");
        if (member is not null && OpensSqlite(type, member)) Block($"use {type.FullName}.{member} through dynamic");
        if (type.IsCOMObject) Block("use a COM component through dynamic");
        if ((typeof(IDbConnection).IsAssignableFrom(type) || typeof(System.Data.Common.DbDataSource).IsAssignableFrom(type)) && !type.Assembly.IsDynamic && member?.StartsWith("Open", StringComparison.Ordinal) == true)
            Block($"open the database connection {type.FullName} through dynamic");
        if (member is not null && IsNative(type, member)) Block($"call native code through dynamic ({type.FullName}.{member})");
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = StubRun.NotTrimmed)]
    static bool IsNative(Type type, string member) =>
        type.GetMember(member, MemberTypes.Method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy).OfType<MethodBase>().Any(m => (m.Attributes & MethodAttributes.PinvokeImpl) != 0);

    /// <summary>감싸는 쪽의 표(CLI의 DiskProbe)에 있는 형식. dynamic은 돌 때에야 받는 쪽을 알므로 여기서 형식으로 본다.</summary>
    static bool Reaches(Type type, string member, bool constructs) => (type.Namespace, type.Name) switch
    {
        ("System.IO", "File" or "Directory" or "FileSystemInfo" or "FileStream" or "RandomAccess" or "FileSystemAclExtensions" or "FileSystemWatcher") => true,
        ("System.IO", "Path") => member is "Exists" or "GetTempFileName",
        ("System.IO", "StreamWriter" or "StreamReader") => constructs,
        ("System.IO.MemoryMappedFiles" or "System.IO.IsolatedStorage" or "System.IO.Pipes" or "System.Formats.Tar" or "System.Net.Sockets" or "System.Net.Mail" or "System.Net.NetworkInformation"
            or "System.Net.WebSockets" or "System.Net.Quic" or "Microsoft.Win32" or "Microsoft.VisualBasic" or "Microsoft.VisualBasic.FileIO" or "Microsoft.VisualBasic.CompilerServices"
            or "System.Runtime.Loader" or "System.Linq.Expressions" or "System.Reflection.Emit", _) => true,
        ("System.IO.Compression", "ZipFile" or "ZipFileExtensions") => true,
        ("System.Net", "HttpListener" or "WebClient" or "WebRequest") => true,
        ("System.Net", "Dns" or "DnsResolver") => ResultFormat.LooksUp(member) is not null,
        ("Microsoft.Win32.SafeHandles", "SafeProcessHandle") or ("System.Runtime.InteropServices", "WindowsProcessStartArguments" or "UnixProcessStartArguments") =>
            ResultFormat.StartsProcess(type.Namespace, type.Name, member) || ResultFormat.StopsProcess(type.Namespace, type.Name, member),
        ("System.Diagnostics", "Process" or "EventLog" or "EventLogTraceListener") => true,
        ("System.Threading", "Mutex" or "Semaphore" or "EventWaitHandle") => constructs || member.EndsWith("OpenExisting", StringComparison.Ordinal),
        ("System.Diagnostics", "TextWriterTraceListener") => constructs,
        ("System.Xml" or "System.Xml.Linq" or "System.Xml.Xsl", _) => constructs || member is "Save" or "Load" or "Transform" or "Create",
        ("System.Data.Common", "DataAdapter") => true,
        ("System", "Activator") => true,
        ("System", "Environment") => member == "SetEnvironmentVariable",
        ("System", "Delegate") => member == "CreateDelegate",
        ("System", "Type") => member is "InvokeMember" or "GetTypeFromProgID" or "GetTypeFromCLSID",
        ("System.Reflection", "MethodBase" or "MethodInvoker" or "ConstructorInvoker") => member is "Invoke" or "CreateDelegate" or "Create",
        ("System.Reflection", "PropertyInfo") => member is "SetValue" or "GetValue",
        ("System.Reflection", "Assembly") => member.Contains("Load", StringComparison.Ordinal) || member == "CreateInstance",
        ("System.Runtime.InteropServices", "NativeLibrary" or "Marshal") => true,
        ("System.Security.Cryptography", "CngKey") or ("System.Security.Cryptography.X509Certificates", "X509Store") => true,
        _ => false,
    };

    /// <param name="what">하려던 일. "stopped this test from trying to" 뒤에 온다.</param>
    /// <param name="place">허락하려면 테스트 프로젝트에 적을 속성("이름=값"). 허락할 수 없는 일이면 null이다.</param>
    [DoesNotReturn]
    public static void Block(string what, string? place = null)
    {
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
        var member = inner switch { InvokeMemberBinder i => i.Name, GetMemberBinder g => g.Name, SetMemberBinder s => s.Name, _ => null };
        // 첫 인자가 Type이면 그 형식의 정적 멤버를 부르는 자리이거나 Type 자신의 멤버를 부르는 자리다. 바인더가 드러내지 않으므로 둘 다 본다.
        if (args is [Type named, ..]) OutsideGuard.Call(named, member, constructs: member is null);
        if (args is [{ } receiver, ..]) OutsideGuard.Call(receiver.GetType(), member, constructs: false);
        return inner.Bind(args, parameters, returnLabel);
    }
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
