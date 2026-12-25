using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// stub 하나를 돌리는 테스트 호스트 프로세스(#226). 세워 둔 채로 미리 띄우거나(<see cref="Park"/>) 바로 돌린다(<see cref="Start"/>). 치우면 남은 프로세스도 끝낸다.
/// </summary>
internal sealed class StubHost : IDisposable
{
    /// <summary>오류에 보여 줄 출력의 줄 수.</summary>
    const int KeptLines = 20;

    readonly Process process;
    readonly NamedPipeServerStream? gate;
    readonly Task connected;
    readonly Queue<string> output = [];
    bool disposed;

    StubHost(ProcessStartInfo info, NamedPipeServerStream? gate)
    {
        this.gate = gate;
        connected = gate?.WaitForConnectionAsync() ?? Task.CompletedTask;
        process = new() { StartInfo = info };
        process.OutputDataReceived += Keep;
        process.ErrorDataReceived += Keep;
        process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    public IReadOnlyList<string> Output
    {
        get
        {
            lock (output) return [.. output];
        }
    }

    /// <summary>
    /// 이 앱을 Main 직전에 세워 둘 수 있는가: 이 앱의 호스트에서 우리 훅이 다른 코드보다 먼저 도는가. 세워 두지 못한 채 미리 띄우면 앞 stub과 겹쳐 돌고, 남겨 두는 사본(<see cref="AppImage"/>)을 쓰는 호스트가 아직 있는지도 모른다. 훅을 끈 앱, 앱의 설정 파일에 제 훅을 정한 앱, 이
    /// 도구를 스스로 담은 앱(훅의 어셈블리가 앱의 것을 가린다)은 아니다. 환경 변수로 정한 훅은 우리 것 뒤에 돌게 할 수 있다.
    /// </summary>
    public static bool CanPark(TestHost host)
    {
        if (File.Exists(Path.Combine(host.Folder, typeof(StubHost).Assembly.GetName().Name + ".dll"))) return false;
        try
        {
            using var config = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(host.Folder, host.App + ".runtimeconfig.json")), new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return !config.RootElement.GetProperty("runtimeOptions").TryGetProperty("configProperties", out var properties)
                || !(properties.TryGetProperty("STARTUP_HOOKS", out _) || (properties.TryGetProperty("System.StartupHookProvider.IsSupported", out var supported) && supported.ToString() is not ("True" or "true")));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    public static StubHost Park(ProcessStartInfo info, string? holders)
    {
        var pipe = TestHosts.NewPipe();
        StartupHook.Hold(info.Environment, pipe, holders);
        var gate = new NamedPipeServerStream(pipe, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            return new(info, gate);
        }
        catch
        {
            gate.Dispose();
            throw;
        }
    }

    public static StubHost Start(ProcessStartInfo info, IReadOnlyDictionary<string, string> variables, string? holders)
    {
        if (holders is not null) StartupHook.Hold(info.Environment, null, holders);
        foreach (var (name, value) in variables) info.Environment[name] = value;
        return new(info, null);
    }

    /// <summary>세워 둔 호스트를 풀어 준다. 앞 호스트가 끝난 뒤에만 부른다. 호스트가 한도 안에 서지 못했으면 거짓이다.</summary>
    public bool Release(IReadOnlyDictionary<string, string> variables, TimeSpan limit)
    {
        try
        {
            using var waiting = new CancellationTokenSource(limit);
            Task.WhenAny(connected, process.WaitForExitAsync(waiting.Token)).GetAwaiter().GetResult();
            if (!connected.IsCompletedSuccessfully) return false;
            StartupHook.Release(gate!, variables);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>프로세스가 끝나면 끝난다.</summary>
    public Task Exited => field ??= process.WaitForExitAsync();

    /// <summary>복제에 주는 시간. 서버의 잠금에 걸려 끝나지 않는 것을 끊으려는 것이고, 큰 DB를 더 기다릴지는 재 본 적이 없다. 가설이다.</summary>
    static readonly TimeSpan MostPaused = TimeSpan.FromMinutes(10);

    /// <summary>끝날 때까지 기다린다. 한도를 넘기면 끊고 null, 아니면 종료 코드. <paramref name="paused"/>인 동안은 한도에 들지 않는다.</summary>
    public int? Wait(TimeSpan limit, Func<bool> paused)
    {
        var ended = process.WaitForExit(limit);
        // 한도를 다 쓴 때에만 묻는다. 그 전에 베낀 시간은 남은 한도에서 뺀 것이므로, 베끼기가 끝나면 한도를 처음부터 준다.
        for (var clock = Stopwatch.StartNew(); !ended && clock.Elapsed < MostPaused && paused();)
            if (process.WaitForExit(TimeSpan.FromSeconds(1)) || (!paused() && process.WaitForExit(limit))) ended = true;
        if (!ended) process.Kill(entireProcessTree: true);
        process.WaitForExit();
        return ended ? process.ExitCode : null;
    }

    void Keep(object sender, DataReceivedEventArgs line)
    {
        if (line.Data is null) return;
        lock (output)
        {
            output.Enqueue(line.Data);
            if (output.Count > KeptLines) output.Dequeue();
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
        }

        process.Dispose();
        gate?.Dispose();
    }
}
