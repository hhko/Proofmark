using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.Cryptography;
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

    readonly Action<string, TestHost>? arrived;

    public TestHosts(Action<string, TestHost>? arrived = null)
    {
        this.arrived = arrived;
        listening = Listen();
    }

    public string Pipe { get; } = NewPipe();

    /// <summary>Unix에서 파이프는 임시 폴더의 소켓이고 경로가 104바이트를 넘지 못하므로 이름이 짧다.</summary>
    public static string NewPipe() => "pm-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));

    /// <summary>그만 듣고, 이미 이어진 것을 다 읽은 뒤 알려 온 호스트를 돌려준다. 같은 앱이 여러 번 돌았으면(재시도) 하나로 합친다.</summary>
    public (IReadOnlyList<TestHost> Hosts, IReadOnlyList<string> Problems) Finish()
    {
        stop.Cancel();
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

    async Task Listen()
    {
        List<Task> reading = [];
        while (true)
        {
            var server = new NamedPipeServerStream(Pipe, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await server.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
            }
            catch (Exception error) when (error is OperationCanceledException or IOException)
            {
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
                using var notice = await JsonDocument.ParseAsync(server).ConfigureAwait(false);
                if (notice.RootElement.TryGetProperty("loaded", out var files))
                {
                    foreach (var file in files.EnumerateArray()) loads.GetOrAdd(notice.RootElement.GetProperty("host").GetString()!, static _ => []).Enqueue(file.GetString()!);
                    return;
                }

                var host = TestHost.Read(notice.RootElement);
                var name = notice.RootElement.GetProperty("host").GetString()!;
                var known = hosts.GetOrAdd(name, host);
                if (ReferenceEquals(known, host)) arrived?.Invoke(name, host);
                foreach (var (run, assembly) in host.Runs) known.Runs.TryAdd(run, assembly);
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
