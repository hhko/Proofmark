using System.Diagnostics;
using System.IO.Pipes;

namespace Proofmark.Cli;

/// <summary>
/// stub 하나를 돌리는 테스트 호스트 프로세스(#226). Main 직전에 세워 두었다가(<see cref="Park"/>) 풀어 주고(<see cref="Release"/>), 문을 연다(<see cref="Open"/>). 치우면 남은 프로세스도 끝낸다.
/// </summary>
internal sealed class StubHost : IDisposable
{
    /// <summary>오류에 보여 줄 출력의 줄 수. 끝의 줄들과, 런타임이 프로세스를 끝내는 까닭을 말하기 시작한 줄부터의 줄들이다: 스택이 길면 끝에는 까닭이 없다.</summary>
    const int KeptLines = 20, KeptReason = 8;

    /// <summary>.NET이 프로세스를 끝내며 까닭을 말하는 줄의 앞부분.</summary>
    static readonly string[] Reasons = ["Unhandled exception. ", "Stack overflow.", "Process terminated. ", "Fatal error. ", "Out of memory."];

    readonly Process process;
    readonly NamedPipeServerStream gate;
    readonly Task connected;
    readonly Queue<string> output = [];
    readonly List<string> reason = [];
    long lines, reasonAt = -KeptReason;
    ProcessPriorityClass? before;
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
    /// 사용자의 테스트가 도는 동안에는 남는 CPU만 쓴다. 낮추기 전의 것으로 되돌리지만, Linux와 macOS에서는 한 번 낮춘 것을 권한 없이 되돌리지 못한다. 그때는 끝까지 낮은 채로 돈다.
    /// </summary>
    public bool IsLow
    {
        set
        {
            try
            {
                if (!value) process.PriorityClass = before ?? process.PriorityClass;
                else if (process.PriorityClass is not ProcessPriorityClass.Idle and var was) (before, process.PriorityClass) = (was, ProcessPriorityClass.BelowNormal);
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
            lock (output)
            {
                // 까닭의 줄 가운데, 끝의 줄들보다 앞에 있는 것의 수.
                var lost = reason.Count == 0 ? 0 : Math.Max(0, lines - output.Count - reasonAt);
                return [.. reason.Take((int)Math.Min(lost, reason.Count)), .. lost > reason.Count ? ["..."] : (string[])[], .. output];
            }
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

    /// <summary>복제에 주는 시간. 서버의 잠금에 걸려 끝나지 않는 것을 끊으려는 것이고, 큰 DB를 더 기다릴지는 재 본 적이 없다. 가설이다.</summary>
    static readonly TimeSpan MostPaused = TimeSpan.FromMinutes(10);

    /// <summary>나아갔는지 보는 간격. 끝나는 것은 바로 안다.</summary>
    static readonly TimeSpan Glance = TimeSpan.FromMilliseconds(500);

    /// <summary>끝난 뒤에 출력의 남은 줄을 기다리는 한도. 테스트가 띄운 프로세스가 출력을 물려받고 남아 있으면 끝나지 않는다.</summary>
    static readonly TimeSpan OutputLimit = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 끝날 때까지 기다린다. <paramref name="limit"/> 동안 <paramref name="progress"/>가 달라지지 않으면 끊고 null, 아니면 종료 코드. <paramref name="paused"/>인 동안은 한도에 들지 않는다.
    /// </summary>
    public int? Wait(TimeSpan limit, Func<long> progress, Func<bool> paused)
    {
        var (seen, clock, pause) = (progress(), Stopwatch.StartNew(), new Stopwatch());
        while (!process.WaitForExit(Glance))
        {
            if (progress() is var now && now != seen)
            {
                seen = now;
                clock.Restart();
            }
            else if (clock.Elapsed < limit)
            {
            }
            else if (pause.Elapsed < MostPaused && paused())
            {
                // 한도를 다 쓴 때에만 묻는다.
                pause.Start();
            }
            else if (pause.IsRunning)
            {
                // 베끼기가 끝났다. 앞에서 베낀 시간이 한도에서 빠졌으므로 처음부터 준다.
                pause.Stop();
                clock.Restart();
            }
            else
            {
                Stop();
                process.WaitForExitAsync().Wait(OutputLimit);
                return null;
            }
        }

        process.WaitForExitAsync().Wait(OutputLimit);
        return process.ExitCode;
    }

    void Keep(object sender, DataReceivedEventArgs line)
    {
        if (line.Data is null) return;
        lock (output)
        {
            if (Reasons.Any(start => line.Data.StartsWith(start, StringComparison.Ordinal)))
            {
                reason.Clear();
                reasonAt = lines;
            }

            if (lines < reasonAt + KeptReason) reason.Add(line.Data);
            lines++;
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
            Stop();
            process.WaitForExitAsync().Wait(OutputLimit);
        }

        process.Dispose();
        gate.Dispose();
    }
}
