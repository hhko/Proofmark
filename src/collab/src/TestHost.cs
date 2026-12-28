using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 구현을 돌린 테스트 호스트 하나(#226). 엔진의 HostNotice가 알린 그대로다. Runs는 그 프로세스가 불러온 property가 있는 어셈블리마다 하나다: 실행(결과 파일의 run), 빌드(MVID), 파일.
/// Started는 그 프로세스가 시작한 시각(UTC의 Ticks)이다. Folder는 테스트 앱의 출력 폴더, App은 그 앱의 어셈블리 이름이고 deps.json의 경로에서 얻는다. deps.json이 없으면 AppContext.BaseDirectory와 진입 어셈블리다.
/// </summary>
internal sealed record TestHost(string Folder, string App, string Process, string Entry, string Directory, string Base, IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string> Environment, ConcurrentDictionary<Guid, (Guid Build, string Location)> Runs, long Started)
{
    /// <summary>출력 폴더와 .NET 밖에서 불러온 어셈블리의 파일.</summary>
    public IReadOnlyCollection<string> Loaded { get; init; } = [];

    /// <summary>앱의 엔진이 stub 실행에서 주고받는 것의 버전(<see cref="ResultFormat.StubRunFormat"/>).</summary>
    public int StubRunFormat { get; init; }

    /// <summary>VSTest의 testhost가 돈 실행. 지원하지 않는다(<see cref="TestRunner"/>).</summary>
    public bool IsVsTest => Entry.StartsWith("testhost", StringComparison.OrdinalIgnoreCase);

    public static TestHost Read(JsonElement root)
    {
        string Text(string name) => root.GetProperty(name).GetString() ?? "";
        const string suffix = ".deps.json";
        var deps = Text("deps").Split(';')[0];
        var known = deps.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && File.Exists(deps);
        ConcurrentDictionary<Guid, (Guid, string)> runs = [];
        runs[root.GetProperty("run").GetGuid()] = (root.GetProperty("build").GetGuid(), Text("location"));
        return new(known ? Path.GetDirectoryName(Path.GetFullPath(deps))! : Path.TrimEndingDirectorySeparator(Text("base")),
            known ? Path.GetFileName(deps)[..^suffix.Length] : Text("entry"),
            Text("process"), Text("entry"), Text("directory"), Text("base"), [.. root.GetProperty("arguments").EnumerateArray().Select(a => a.GetString()!)],
            root.GetProperty("environment").EnumerateObject().DistinctBy(v => v.Name, Names).ToDictionary(v => v.Name, v => v.Value.GetString()!, Names),
            runs, root.GetProperty("started").GetInt64()) { StubRunFormat = root.TryGetProperty("stubRuns", out var format) ? format.GetInt32() : 0 };
    }

    static StringComparer Names => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}

/// <summary>구현 실행의 테스트 호스트들이 자신을 알리는 파이프. 같은 사용자의 프로세스만 이을 수 있다.</summary>
internal sealed class TestHosts : IDisposable
{
    readonly CancellationTokenSource stop = new();
    readonly ConcurrentDictionary<string, TestHost> hosts = [with(StringComparer.Ordinal)];
    readonly ConcurrentDictionary<string, ConcurrentQueue<string>> loads = [with(StringComparer.Ordinal)];
    readonly ConcurrentQueue<string> problems = [];
    readonly Task listening;
    readonly Func<TestHost, Task>? arrived;

    /// <summary>끝 표시(<see cref="SendEnd"/>)를 잇고 받는 한도(밀리초). 듣는 것이 늘 있으므로 보통 바로 끝난다. 가설이다.</summary>
    const int EndLimit = 10_000;

    /// <summary>소켓 경로의 한도(바이트). macOS의 것이고 Linux는 조금 더 길다.</summary>
    const int SocketPathLimit = 103;

    /// <summary>호스트를 시작하지 못하게 잡아 두는 한도. 넘으면 테스트를 먼저 돌린다. 그 뒤에 바뀐 자료 파일은 엔진이 앞 실행의 흔적으로 센다(DiskTrace). 가설이다.</summary>
    static readonly TimeSpan HoldLimit = TimeSpan.FromSeconds(10);

    /// <param name="arrived">호스트가 처음 알려 오면 부른다. 그 일이 끝날 때까지 호스트는 테스트를 시작하지 않는다(엔진의 HostNotice).</param>
    public TestHosts(Func<TestHost, Task>? arrived = null)
    {
        this.arrived = arrived;
        listening = Listen();
    }

    public string Pipe { get; } = NewPipe();

    /// <summary>
    /// Unix에서 파이프는 소켓 파일이다. 이름만 주면 저마다 제 임시 폴더에서 찾으므로, 테스트가 다른 TMPDIR로 돌면(-e, launchSettings) 만나지 못한다. 그래서 전체 경로를 준다. 임시 폴더의
    /// 경로가 길어 한도를 넘으면 /tmp에 둔다.
    /// </summary>
    public static string NewPipe()
    {
        var name = "pm-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
        if (OperatingSystem.IsWindows()) return name;
        var path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), name));
        return Encoding.UTF8.GetByteCount(path) <= SocketPathLimit ? path : "/tmp/" + name;
    }

    /// <summary>그만 듣고, 이미 이어진 것을 다 읽은 뒤 알려 온 호스트를 돌려준다. 같은 앱이 여러 번 돌았으면(재시도) 하나로 합친다.</summary>
    public (IReadOnlyList<TestHost> Hosts, IReadOnlyList<string> Problems) Finish()
    {
        SendEnd();
        listening.GetAwaiter().GetResult();
        List<TestHost> apps = [];
        foreach (var app in hosts.Values.GroupBy(h => (h.Folder, h.App)).OrderBy(g => g.Key.Folder, StringComparer.Ordinal).ThenBy(g => g.Key.App, StringComparer.Ordinal))
        {
            // 재시도의 자식 호스트는 인자가 더 많다. 처음 인자에 가까운 것을 고른다.
            var first = app.OrderBy(h => h.Arguments.Count).ThenBy(h => string.Join('\0', h.Arguments), StringComparer.Ordinal).First();
            foreach (var (run, assembly) in app.SelectMany(h => h.Runs)) first.Runs.TryAdd(run, assembly);
            apps.Add(first with { Started = app.Min(h => h.Started), Loaded = [.. hosts.Where(h => app.Contains(h.Value)).SelectMany(h => loads.TryGetValue(h.Key, out var files) ? files : []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)] });
        }

        return (apps, [.. problems]);
    }

    /// <summary>
    /// 끝 표시를 같은 파이프로 보낸다. 이은 순서대로 받으므로, 그것을 받았으면 앞서 이은 호스트는 모두 받았다. 바로 취소하면 Unix에서는 잇고 쓰고 이미 끝난 호스트를 받지 않은 채 버린다.
    /// 보내지 못하면(누가 소켓 파일을 지웠다) 취소한다.
    /// </summary>
    void SendEnd()
    {
        if (listening.IsCompleted) return;
        // 보냈는데도 받지 못하는 일이 있어도 끝없이 기다리지 않는다.
        stop.CancelAfter(EndLimit);
        try
        {
            using var last = new NamedPipeClientStream(".", Pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            last.Connect(EndLimit);
            last.Write("""{"end":true}"""u8);
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException)
        {
            stop.Cancel();
        }
    }

    NamedPipeServerStream Open() => new(Pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    async Task Listen()
    {
        List<Task> reading = [];
        // Unix에서는 이름이 같은 서버들이 듣는 소켓 하나를 나눠 쓰고, 마지막 서버가 닫히면 그 소켓도 닫힌다. 그때 이어 두고 차례를 기다리던 호스트는 끊기지만 그 호스트도 모른다. 그래서 끝까지
        // 하나를 열어 둔다. Windows에서는 호스트가 서버 하나하나에 이으므로, 기다리지 않는 서버를 열어 두면 거기 이은 호스트가 멈춘다.
        using var held = OperatingSystem.IsWindows() ? null : Open();
        while (true)
        {
            var server = Open();
            try
            {
                await server.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
            }
            catch (Exception error) when (error is OperationCanceledException or IOException or UnauthorizedAccessException)
            {
                // 다른 사용자의 프로세스가 이으면 UnauthorizedAccessException이다(Unix). 그것 때문에 그만 듣지 않는다.
                await server.DisposeAsync().ConfigureAwait(false);
                if (error is OperationCanceledException) break;
                continue;
            }

            reading.Add(Read(server));
        }

        await Task.WhenAll(reading).ConfigureAwait(false);
    }

    async Task Read(NamedPipeServerStream server)
    {
        try
        {
            await using (server.ConfigureAwait(false))
            {
                // 알림 하나가 한 줄이다. 기다리는 호스트는 파이프를 닫지 않는다.
                using StreamReader reader = new(server, leaveOpen: true);
                using var notice = JsonDocument.Parse(await reader.ReadLineAsync().ConfigureAwait(false) ?? "");
                if (notice.RootElement.TryGetProperty("end", out _))
                {
                    stop.Cancel();
                    return;
                }

                if (notice.RootElement.TryGetProperty("loaded", out var files))
                {
                    foreach (var file in files.EnumerateArray()) loads.GetOrAdd(notice.RootElement.GetProperty("host").GetString()!, static _ => []).Enqueue(file.GetString()!);
                    return;
                }

                var host = TestHost.Read(notice.RootElement);
                var name = notice.RootElement.GetProperty("host").GetString()!;
                var known = hosts.GetOrAdd(name, host);
                foreach (var (run, assembly) in host.Runs) known.Runs.TryAdd(run, assembly);
                if (ReferenceEquals(known, host) && arrived is not null) await Task.WhenAny(arrived(host), Task.Delay(HoldLimit)).ConfigureAwait(false);
            }
        }
        catch (Exception error) when (error is IOException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // 알리다 끊긴 호스트(취소, 충돌). 그 빌드에는 stub이 없으므로 증명되지 않는다.
            problems.Enqueue(error.Message);
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        stop.Dispose();
    }
}
