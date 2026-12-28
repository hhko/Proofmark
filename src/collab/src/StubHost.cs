using System.Diagnostics;
using System.IO.Pipes;

namespace Proofmark.Cli;

/// <summary>
/// stub 하나를 돌리는 테스트 호스트 프로세스(#226). Main 직전에 세워 두었다가(<see cref="Park"/>) 풀어 주고(<see cref="Release"/>), 문을 연다(<see cref="Open"/>). 치우면 남은 프로세스도 끝낸다.
/// </summary>
internal sealed class StubHost : IDisposable
{
    /// <summary>오류에 보여 줄 출력의 줄 수.</summary>
    const int KeptLines = 20;

    readonly Process process;
    readonly NamedPipeServerStream gate;
    readonly Task connected;
    readonly Queue<string> output = [];
    bool disposed;

    StubHost(ProcessStartInfo info, NamedPipeServerStream gate)
    {
        this.gate = gate;
        connected = gate.WaitForConnectionAsync();
        process = new() { StartInfo = info };
        process.OutputDataReceived += Keep;
        process.ErrorDataReceived += Keep;
        process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    /// <summary>
    /// 사용자의 테스트가 도는 동안에는 남는 CPU만 쓴다. Linux와 macOS에서는 한 번 낮춘 것을 권한 없이 되돌리지 못한다. 그때는 끝까지 낮은 채로 돈다.
    /// </summary>
    public bool IsLow
    {
        set
        {
            try
            {
                process.PriorityClass = value ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // 벌써 끝났거나 권한이 없다.
            }
        }
    }

    public IReadOnlyList<string> Output
    {
        get
        {
            lock (output) return [.. output];
        }
    }

    /// <summary>
    /// 이 앱을 Main 직전에 세워 둘 수 있는가: 이 앱의 호스트에서 우리 훅이 다른 코드보다 먼저 도는가. 세워 두지 못하면 사용자의 테스트와 겹쳐 돌면서 무엇에 닿는지 모르므로 stub을 아예 돌리지 않는다.
    /// 앱이 훅을 껐으면 사본의 설정에서 그것을 뺀다(<see cref="AppHooks"/>). 이 도구를 스스로 담은 앱은 안 된다: 훅의 어셈블리가 앱의 것을 가린다.
    /// </summary>
    public static bool CanPark(TestHost host) => !File.Exists(Path.Combine(host.Folder, Tool)) && AppHooks.Configured(host) is not null;

    /// <summary>훅이 든, 이 도구의 어셈블리.</summary>
    public static string Tool { get; } = typeof(StubHost).Assembly.GetName().Name + ".dll";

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

    /// <summary>세워 둔 호스트를 풀어 준다. 호스트가 한도 안에 서지 못했으면 거짓이다.</summary>
    public bool Release(IReadOnlyDictionary<string, string> variables, TimeSpan limit)
    {
        try
        {
            using var waiting = new CancellationTokenSource(limit);
            Task.WhenAny(connected, process.WaitForExitAsync(waiting.Token)).GetAwaiter().GetResult();
            if (!connected.IsCompletedSuccessfully) return false;
            StartupHook.Release(gate, variables);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>엔진이 기다리는 문(엔진의 Turn)을 연다. 1은 사용자의 테스트가 끝났다는 뜻이고, 2는 다른 stub 호스트도 없다는 뜻이다.</summary>
    public void Open(byte level)
    {
        try
        {
            gate.WriteByte(level);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException)
        {
            // 벌써 끝났다.
        }
    }

    public void Stop()
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // 벌써 끝났다.
        }
    }

    /// <summary>가장 많이 쓴 메모리. 끝났으면 0이다.</summary>
    public long Size
    {
        get
        {
            try
            {
                process.Refresh();
                return process.PeakWorkingSet64;
            }
            catch (InvalidOperationException)
            {
                return 0;
            }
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
        gate.Dispose();
    }
}
