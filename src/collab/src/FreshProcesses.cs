using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 부름 하나가 끝난 모양. Why가 null이면 단언으로 반증했다(결과 파일의 red와 같은 기준). How는 사용자에게 보일 말로, property를 주어로 이어진다. IsChecked는 사례를 검사하고 통과했는지, Took은 그 프로세스가 쓴 시간(<see cref="FreshClock"/>)이다.
/// Saw는 그동안 제품에 대해 본 것이고(<see cref="FreshHost.Called"/>의 다음 줄), 메서드가 끝나기 전에 멈췄으면 비어 있다. 스택의 끝에 닿았으면 어느 쪽이든 끝이 Bottom이다.
/// </summary>
internal sealed record Ending(Unrejected? Why, string How, TimeSpan Took, bool IsChecked = false, string Saw = "")
{
    public bool MetBottom => Saw.EndsWith(FreshHost.Bottom, StringComparison.Ordinal);
}

/// <summary>
/// 부를 때 앱의 것 대신 읽을 제품이 있는 폴더. Watched는 답을 보게 한 메서드의 수이고(<see cref="AnswerWatch"/>), null이면 틀린 코드다. AsGiven이 null이 아니면 답을 보기만 하고 감싸지 않으며, 거기 적힌 번호의 메서드가 돌려주는 열거는 먼저 펼쳐 본다. 틀린 코드는 스택의 끝에 닿으면 거기서 끝나고, PassesBottom이면 이어 간다.
/// </summary>
internal sealed record ChangedProduct(string Folder, int? Watched, bool PassesBottom = false, IReadOnlyList<int>? AsGiven = null);

/// <summary>
/// 앱 하나의 property를 저마다 새 프로세스(<see cref="FreshHost"/>)에서 부르고, 남긴 것을 읽는다. 한 프로세스는 property 하나를 한 번만 부르므로, 앞의 부름이 남긴 상태가 결과에 스며들 길이 없다.
/// 앱의 어셈블리와 런타임 설정(runtimeconfig.json)은 출력 폴더의 것을 그대로 읽고, 파일은 <paramref name="folder"/> 아래에만 만든다. 한 번에 <paramref name="width"/>개까지 나란히 띄운다.
/// 하나가 실패하면 나머지도 멈춘다. 다 쓰면 <see cref="DisposeAsync"/>를 기다려야 한다: 그때까지는 띄운 프로세스가 남아 있을 수 있다.
/// </summary>
internal sealed partial class FreshProcesses(ClosedApp app, string folder, int width, long memory, CancellationToken stop) : IAsyncDisposable
{
    /// <summary>
    /// 앱의 deps.json 대신 주는 빈 것. 앱의 어셈블리는 <see cref="FreshHost"/>가 찾는다. 이것이 없으면 .NET이 이 CLI의 폴더에 있는 것들을 앱의 것보다 먼저 읽는다.
    /// </summary>
    const string NoDependencies = """{ "runtimeTarget": { "name": ".NETCoreApp,Version=v11.0" }, "targets": { ".NETCoreApp,Version=v11.0": {} }, "libraries": {} }""";

    /// <summary>메모리의 한도에 닿았을 때의 말. 한도를 바꾸는 길을 함께 적는다.</summary>
    const string OutOfMemory = "reached the memory limit, which the .NET setting System.GC.HeapHardLimit changes";

    /// <summary>물려주지 않는 환경 변수의 머리: 우리 것, 프로파일러, 시작할 때 끼어드는 코드. 앱이 스스로 읽는 것은 그대로 물려준다.</summary>
    static readonly string[] Dropped = ["PROOFMARK_", "CORECLR_", "DOTNET_STARTUP_HOOKS"];

    /// <summary>
    /// 사용자가 켜 두었어도 여기서는 끄는 .NET의 설정. .NET은 이 이름을 옛 이름(COMPlus_)보다 먼저 읽는다.
    /// 앞의 다섯은 진단이다. 파일을 남기거나 느리게 하고, 끼어든 코드가 답을 바꿀 수 있다. 차례로 Windows의 이벤트 로그, 덤프, 연결을 받는 진단(디버거, 프로파일러, 임시 폴더에 두는 소켓: 끊긴 프로세스는 그것을 지우지 못한다), 추적 파일, perf의 이름표.
    /// 뒤의 둘은 GC다. 배경 GC를 켜 두면 힙에 아직 치우지 않은 것이 많이 섞여, 메모리를 끝없이 받는 것을 늦게 알아본다. 네 OS에서 가장 늦은 것이 2.0~3.2초에서 2.8~3.9초가 됐다. 이것만은 앱의 설정 파일이 켜라고 적었으면 .NET이 그것을 따른다.
    /// Server GC는 프로세스마다 코어 수만큼 스레드를 둔다. 프로세스를 이미 코어마다 하나씩 띄우므로 서로 방해가 된다: 코어 넷인 Ubuntu에서 전체가 2~4% 느렸다.
    /// </summary>
    static readonly string[] Off = ["DOTNET_logFatalError", "DOTNET_DbgEnableMiniDump", "DOTNET_EnableDiagnostics", "DOTNET_EnableEventPipe", "DOTNET_PerfMapEnabled", "DOTNET_gcConcurrent", "DOTNET_gcServer"];

    readonly CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(stop);
    readonly SemaphoreSlim free = new(width);
    readonly Lazy<string> dependencies = new(() =>
    {
        var file = Path.Combine(folder, "deps.json");
        File.WriteAllText(file, NoDependencies);
        return file;
    });
    int calls;

    /// <summary>
    /// property 하나를 부르고 끝나기를 기다린다. <paramref name="limit"/>은 돌기 시작한 뒤에 알아도 된다: 알 때까지는 끊지 않는다. 0이면 답이 필요 없어진 것이다.
    /// </summary>
    public async Task<Ending> Call(PlannedProperty property, ChangedProduct product, Task<TimeSpan> limit)
    {
        // 부른 차례대로 줄을 서고, 프로세스를 띄우는 일부터는 다른 스레드에서 나란히 한다.
        await free.WaitAsync(ending.Token).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            if (limit is { IsCompletedSuccessfully: true, Result.Ticks: 0 }) return new(Unrejected.Stopped, "", TimeSpan.Zero);
            var place = NewPlace();
            try
            {
                return await Call(property, product, limit, place);
            }
            finally
            {
                FreshFolder.Delete(place);
            }
        }
        catch
        {
            await ending.CancelAsync();
            throw;
        }
        finally
        {
            free.Release();
        }
    }

    string NewPlace() => NewPlace(folder);

    string NewPlace(string folder) => Directory.CreateDirectory(Path.Combine(folder, Interlocked.Increment(ref calls).ToString(CultureInfo.InvariantCulture))).FullName;

    async Task<Ending> Call(PlannedProperty property, ChangedProduct product, Task<TimeSpan> limit, string place)
    {
        var report = Path.Combine(place, "report");
        var start = StartOf(property, product, place, report);
        bool isInTime;
        TimeSpan took;
        using (var process = Process.Start(start)!)
        {
            var clock = new FreshClock(process);
            var exit = process.WaitForExitAsync(CancellationToken.None);
            try
            {
                isInTime = await clock.EndsIn(exit, limit, ending.Token);
            }
            finally
            {
                if (!exit.IsCompleted) Kill(process);
                await exit;
            }

            took = clock.Total;
        }

        return (File.Exists(report) ? File.ReadAllLines(report) : []) switch
        {
            [FreshHost.Called, FreshHost.Full] => new(Unrejected.OutOfMemory, OutOfMemory, took),
            [FreshHost.Called, FreshHost.Asserted] => new(Unrejected.Ended, "failed a Debug.Assert, which ends the process", took),
            [FreshHost.Called, var crashed] when crashed.StartsWith(FreshHost.Crashed, StringComparison.Ordinal) => new(Unrejected.Ended, $"left {crashed[FreshHost.Crashed.Length..]} unhandled on another thread, which ends the process", took),
            [FreshHost.Called, FreshHost.Bottom] => new(Unrejected.Ended, $"reached the end of the stack ({nameof(InsufficientExecutionStackException)}), for example by an endless recursion", took, Saw: FreshHost.Bottom),
            [FreshHost.Called, var broken] => ByException("failed with", broken[FreshHost.Broken.Length..]) with { Took = took },
            [FreshHost.Called, var saw, var last] => (ResultOf(place, property.Id!, last) is { Why: null } failed && saw.StartsWith(FreshHost.Unmade, StringComparison.Ordinal) ? new(Unrejected.NoAnswer, $"failed an assertion after an answer that is null, because Proofmark cannot make a {saw[FreshHost.Unmade.Length..]}", default)
                : ResultOf(place, property.Id!, last)) with { Took = took, Saw = saw },
            [FreshHost.Called] or [] when !isInTime => new(Unrejected.Stopped, "did not end in time", took),
            [FreshHost.Called] => new(Unrejected.Ended, "ended the process, for example by an endless recursion", took),
            [var reason, ..] => throw new FreshRunException($"Proofmark cannot call {property.Id} of {app.App} on its own: {reason}"),
            [] => throw new FreshRunException($"Proofmark cannot start {app.App} to call {property.Id} on its own: {await Complaint(start, await limit)}"),
        };
    }

    /// <summary>끊는다. 스스로 끝나는 중인 것은 Windows가 거부하는데, 그것은 곧 끝난다.</summary>
    static void Kill(Process process)
    {
        try
        {
            process.Kill();
        }
        catch (Win32Exception)
        {
        }
    }

    ProcessStartInfo StartOf(PlannedProperty property, ChangedProduct product, string place, string report)
    {
        var start = new ProcessStartInfo(TestCommand.Dotnet(),
        [
            "exec", "--runtimeconfig", Path.Combine(app.Folder, app.App + ".runtimeconfig.json"), "--depsfile", dependencies.Value, Path.Combine(AppContext.BaseDirectory, "Proofmark.Cli.dll"),
            FreshHost.Command, report, memory.ToString(CultureInfo.InvariantCulture), app.Folder, product.Folder, (product.Watched is { } count ? count.ToString(CultureInfo.InvariantCulture) + (product.AsGiven is { } ahead ? FreshHost.AsGiven + string.Join(',', ahead) : "") : product.PassesBottom ? FreshHost.Bottom : ""), property.Assembly, property.Build.ToString(), property.Token.ToString(CultureInfo.InvariantCulture),
            app.Seeds.TryGetValue(property.Id!, out var seed) ? seed.ToString(CultureInfo.InvariantCulture) : "",
        ])
        {
            WorkingDirectory = place,
            // 앱이 콘솔에 쓰는 것은 버린다.
            StartDetached = true,
            // 비워 두면 표준 입출력만 물려준다. 정하지 않으면 Windows에서 프로세스를 하나씩만 띄울 수 있다.
            InheritedHandles = [],
        };
        foreach (var name in start.Environment.Keys.Where(static name => Dropped.Any(head => name.StartsWith(head, StringComparison.OrdinalIgnoreCase))).ToArray()) start.Environment.Remove(name);
        start.Environment[ResultFormat.Variable] = place;
        foreach (var name in Off) start.Environment[name] = "0";
        if (FreshHost.DiesWithParent) start.KillOnParentExit = true;
        else start.RedirectStandardInput = true;
        return start;
    }

    /// <summary>.NET이 앱을 띄우지 못한 까닭. .NET은 그것을 표준 오류에 적고, 여느 때는 버리는 곳이므로 한 번 더 띄워 읽는다.</summary>
    async Task<string> Complaint(ProcessStartInfo start, TimeSpan limit)
    {
        start.RedirectStandardOutput = start.RedirectStandardError = true;
        using var over = CancellationTokenSource.CreateLinkedTokenSource(ending.Token);
        over.CancelAfter(limit);
        try
        {
            return FreshHost.OneLine((await Process.RunAndCaptureTextAsync(start, over.Token)).StandardError) is { Length: > 0 } said ? said : "it ended without a word";
        }
        catch (OperationCanceledException) when (!ending.IsCancellationRequested)
        {
            return "it did not end";
        }
    }

    /// <summary>엔진이 이 property에 적은 결과와 메서드가 끝난 모양(<paramref name="last"/>)에서 답을 정한다. 결과 파일이 먼저다: 본문 밖에서 예외를 삼켜도 반증은 반증이다.</summary>
    static Ending ResultOf(string place, string id, string last)
    {
        var isChecked = false;
        foreach (var file in Directory.EnumerateFiles(place, "*" + ResultFormat.ResultSuffix))
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file));
            var result = document.RootElement;
            if (result.GetProperty("id").GetString() != id) continue;
            switch (result.GetProperty("outcome").GetString())
            {
                case "failed" when result.TryGetProperty("assertion", out _):
                    return new(null, "failed an assertion", default);
                case "failed" when result.TryGetProperty("reproduced", out _):
                    return new(Unrejected.NotByAssertion, "failed only once: the same values did not fail again", default);
                case "failed":
                    return ByException("failed with", FreshHost.OneLine(result.GetProperty("exception").GetString()!));
                case "rejected":
                    return new(Unrejected.NotByAssertion, "checked no case", default);
                case "passed":
                    isChecked = true;
                    break;
            }
        }

        if (last != FreshHost.Returned) return ByException("failed outside the check with", last[FreshHost.Threw.Length..]);
        return isChecked ? new(Unrejected.Passed, "passed", default, IsChecked: true) : new(Unrejected.Passed, "returned without checking a case", default);
    }

    static Ending ByException(string how, string type) => type == typeof(OutOfMemoryException).FullName
        ? new(Unrejected.OutOfMemory, OutOfMemory, default)
        : new(Unrejected.NotByAssertion, $"{how} {type}, not by an assertion", default);

    /// <summary>아직 도는 것을 끝내고, 모두 끝나 파일까지 지울 때를 기다린다.</summary>
    public async ValueTask DisposeAsync()
    {
        await ending.CancelAsync();
        await several.WaitAsync(CancellationToken.None);
        for (var one = 0; one < width; one++) await free.WaitAsync(CancellationToken.None);
        ending.Dispose();
        free.Dispose();
        several.Dispose();
    }
}
