using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 부름 하나가 끝난 모양. Why가 null이면 단언으로 반증했다(결과 파일의 red와 같은 기준). How는 사용자에게 보일 말로, property를 주어로 이어진다. IsChecked는 사례를 검사하고 통과했는지, Took은 띄운 때부터 끝날 때까지다.
/// </summary>
internal sealed record Ending(Unrejected? Why, string How, TimeSpan Took, bool IsChecked = false);

/// <summary>
/// 앱 하나의 property를 저마다 새 프로세스(<see cref="FreshHost"/>)에서 부르고, 남긴 것을 읽는다. 한 프로세스는 property 하나를 한 번만 부르므로, 앞의 부름이 남긴 상태가 결과에 스며들 길이 없다.
/// 앱의 어셈블리와 런타임 설정(runtimeconfig.json)은 출력 폴더의 것을 그대로 읽고, 파일은 <paramref name="folder"/> 아래에만 만든다. 한 번에 <paramref name="width"/>개까지 나란히 띄운다.
/// 하나가 실패하면 나머지도 멈춘다. 다 쓰면 <see cref="DisposeAsync"/>를 기다려야 한다: 그때까지는 띄운 프로세스가 남아 있을 수 있다.
/// </summary>
internal sealed class FreshProcesses(ClosedApp app, string folder, int width, CancellationToken stop) : IAsyncDisposable
{
    /// <summary>
    /// 앱의 deps.json 대신 주는 빈 것. 앱의 어셈블리는 <see cref="FreshHost"/>가 찾는다. 이것이 없으면 .NET이 이 CLI의 폴더에 있는 것들을 앱의 것보다 먼저 읽는다.
    /// </summary>
    const string NoDependencies = """{ "runtimeTarget": { "name": ".NETCoreApp,Version=v11.0" }, "targets": { ".NETCoreApp,Version=v11.0": {} }, "libraries": {} }""";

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
    /// property 하나를 부르고 끝나기를 기다린다. <paramref name="wrong"/>은 틀리게 한 제품이 있는 폴더이고 원래 코드면 비어 있다. <paramref name="limit"/>은 돌기 시작한 뒤에 알아도 된다: 알 때까지는 끊지 않는다. 0이면 답이 필요 없어진 것이다.
    /// </summary>
    public async Task<Ending> Call(PlannedProperty property, string wrong, Task<TimeSpan> limit)
    {
        // 부른 차례대로 줄을 서고, 프로세스를 띄우는 일부터는 다른 스레드에서 나란히 한다.
        await free.WaitAsync(ending.Token).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            if (limit is { IsCompletedSuccessfully: true, Result.Ticks: 0 }) return new(Unrejected.Stopped, "", TimeSpan.Zero);
            var place = Directory.CreateDirectory(Path.Combine(folder, Interlocked.Increment(ref calls).ToString(CultureInfo.InvariantCulture))).FullName;
            try
            {
                return await Call(property, wrong, limit, place);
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

    async Task<Ending> Call(PlannedProperty property, string wrong, Task<TimeSpan> limit, string place)
    {
        var report = Path.Combine(place, "report");
        var start = StartOf(property, wrong, place, report);
        var clock = Stopwatch.StartNew();
        bool isInTime;
        using (var process = Process.Start(start)!)
        {
            var exit = process.WaitForExitAsync(CancellationToken.None);
            try
            {
                isInTime = await EndsIn(exit, limit, clock);
            }
            finally
            {
                if (!exit.IsCompleted) process.Kill();
                await exit;
            }
        }

        var took = clock.Elapsed;
        return (File.Exists(report) ? File.ReadAllLines(report) : []) switch
        {
            [FreshHost.Called, var last] => ResultOf(place, property.Id!, last) with { Took = took },
            [FreshHost.Called] or [] when !isInTime => new(Unrejected.Stopped, "did not end in time", took),
            [FreshHost.Called] => new(Unrejected.Ended, "ended the process", took),
            [var broken, ..] => throw new FreshRunException($"Proofmark cannot call {property.Id} of {app.App} on its own: {broken[FreshHost.Broken.Length..]}"),
            [] => throw new FreshRunException($"Proofmark cannot start {app.App} to call {property.Id} on its own: {await Complaint(start, await limit)}"),
        };
    }

    ProcessStartInfo StartOf(PlannedProperty property, string wrong, string place, string report)
    {
        var start = new ProcessStartInfo(TestCommand.Dotnet(),
        [
            "exec", "--runtimeconfig", Path.Combine(app.Folder, app.App + ".runtimeconfig.json"), "--depsfile", dependencies.Value, Path.Combine(AppContext.BaseDirectory, "Proofmark.Cli.dll"),
            FreshHost.Command, report, app.Folder, wrong, property.Assembly, property.Token.ToString(CultureInfo.InvariantCulture),
        ])
        {
            WorkingDirectory = place,
            // 앱이 콘솔에 쓰는 것은 버린다.
            StartDetached = true,
            // 비워 두면 표준 입출력만 물려준다. 정하지 않으면 Windows에서 프로세스를 하나씩만 띄울 수 있다.
            InheritedHandles = [],
        };
        foreach (var name in start.Environment.Keys.Where(static name => name.StartsWith("PROOFMARK_", StringComparison.OrdinalIgnoreCase)).ToArray()) start.Environment.Remove(name);
        start.Environment[ResultFormat.Variable] = place;
        return start;
    }

    /// <summary>한도 안에 끝나는가.</summary>
    async Task<bool> EndsIn(Task exit, Task<TimeSpan> limit, Stopwatch clock)
    {
        await Task.WhenAny(exit, limit).WaitAsync(ending.Token);
        if (exit.IsCompleted) return true;
        var left = await limit - clock.Elapsed;
        try
        {
            await exit.WaitAsync(left > TimeSpan.Zero ? left : TimeSpan.Zero, ending.Token);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>.NET이 앱을 띄우지 못한 까닭. .NET은 그것을 표준 오류에 적고, 여느 때는 버리는 곳이므로 한 번 더 띄워 읽는다.</summary>
    async Task<string> Complaint(ProcessStartInfo start, TimeSpan limit)
    {
        start.RedirectStandardOutput = start.RedirectStandardError = true;
        using var over = CancellationTokenSource.CreateLinkedTokenSource(ending.Token);
        over.CancelAfter(limit);
        try
        {
            return (await Process.RunAndCaptureTextAsync(start, over.Token)).StandardError.Trim() is { Length: > 0 } said ? said : "it ended without a word";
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
                    return new(Unrejected.NotByAssertion, $"failed with {result.GetProperty("exception").GetString()}, which is no refutation by an assertion", default);
                case "rejected":
                    return new(Unrejected.NotByAssertion, "checked no case", default);
                case "passed":
                    isChecked = true;
                    break;
            }
        }

        if (last != FreshHost.Returned) return new(Unrejected.NotByAssertion, $"failed outside the check with {last[FreshHost.Threw.Length..]}", default);
        return isChecked ? new(Unrejected.Passed, "passed", default, IsChecked: true) : new(Unrejected.Passed, "returned without checking a case", default);
    }

    /// <summary>아직 도는 것을 끝내고, 모두 끝나 파일까지 지울 때를 기다린다.</summary>
    public async ValueTask DisposeAsync()
    {
        await ending.CancelAsync();
        for (var one = 0; one < width; one++) await free.WaitAsync(CancellationToken.None);
        ending.Dispose();
        free.Dispose();
    }
}
