using System.Diagnostics;
using System.Globalization;

namespace Proofmark.Cli;

/// <summary>
/// 부를 때마다 새로 정해지는 값에 닿는 property를 원래 코드와 틀린 코드에서 번갈아 여러 번 부른다(Q683). 한 번 떨어진 것은 우연일 수 있다.
/// 프로세스는 코드마다 하나만 띄우고 그 안에서 되풀이한다. 프로세스마다 하나로 정해지는 값을 볼 수 있는 property는 고르기가 이미 뺐으므로, 프로세스를 새로 띄워도 더 알 수 있는 것이 없다.
/// </summary>
internal sealed partial class FreshProcesses
{
    /// <summary>
    /// 번갈아 부르는 횟수. 재서 정했다(Q683, GitHub에서 판정 백만 번): 8번은 절반의 확률로 떨어지는 property를 Windows에서 43번, Ubuntu에서 28번 거부로 세었고, 20번은 한 번도 세지 않았다.
    /// </summary>
    public const int Times = 20;

    /// <summary>여러 자리를 한꺼번에 잡는 것은 한 번에 하나다. 둘이 나눠 잡으면 서로를 끝없이 기다린다.</summary>
    readonly SemaphoreSlim several = new(1);

    /// <summary>
    /// 틀린 코드마다, 번갈아 부르는 동안 원래 코드는 늘 통과하고 그 틀린 코드는 늘 단언으로 떨어졌는가. 부름마다 <paramref name="limit"/>까지 기다린다.
    /// </summary>
    public async Task<bool[]> AlwaysReject(PlannedProperty property, ChangedProduct original, IReadOnlyList<ChangedProduct> wrong, bool tellsRun, TimeSpan limit)
    {
        var always = await InOneProcessEach(property, original, wrong, tellsRun, limit);
        if (always.All(static one => one) || !property.Reach.HasFlag(PropertyReach.Shares)) return always;
        // 앞의 부름이 남긴 정적 상태 때문에 갈렸을 수 있다. 부를 때마다 새 프로세스를 띄워, 갈린 것만 다시 본다.
        int[] left = [.. Enumerable.Range(0, wrong.Count).Where(i => !always[i])];
        for (var time = 0; time < Times && left.Length > 0; time++)
        {
            if (!(await Call(property, original, Task.FromResult(limit))).IsChecked) return always;
            var answers = await Task.WhenAll(left.Select(i => Call(property, wrong[i], Task.FromResult(limit))));
            left = [.. left.Where((_, at) => IsRejection(answers[at], tellsRun))];
        }

        foreach (var i in left) always[i] = true;
        return always;
    }

    string App => app.App;

    /// <summary>틀린 본문이 돈 뒤에 단언으로 떨어졌는가.</summary>
    static bool IsRejection(Ending answer, bool tellsRun) => answer.Why is null && !(tellsRun && answer.Saw == FreshHost.NotRan);

    async Task<bool[]> InOneProcessEach(PlannedProperty property, ChangedProduct original, IReadOnlyList<ChangedProduct> wrong, bool tellsRun, TimeSpan limit)
    {
        // 함께 떠 있는 프로세스만큼 자리를 잡는다. 자리의 수가 메모리의 한도를 지킨다.
        var (places, taken) = (Math.Min(width, wrong.Count + 1), 0);
        List<Rounds> running = [];
        var folder = "";
        try
        {
            await several.WaitAsync(ending.Token).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            try
            {
                for (; taken < places; taken++) await free.WaitAsync(ending.Token);
            }
            finally
            {
                several.Release();
            }

            folder = NewPlace();
            foreach (var product in wrong.Prepend(original)) running.Add(new(this, property, product, Directory.CreateDirectory(Path.Combine(folder, running.Count.ToString(CultureInfo.InvariantCulture))).FullName));
            var always = Enumerable.Repeat(true, wrong.Count).ToArray();
            for (var time = 1; time <= Times && always.Contains(true); time++)
            {
                if (!(await running[0].Next(time, limit)).IsChecked) return new bool[wrong.Count];
                await Task.WhenAll(Enumerable.Range(0, wrong.Count).Where(i => always[i]).Select(async i => always[i] = IsRejection(await running[i + 1].Next(time, limit), tellsRun)));
            }

            return always;
        }
        catch
        {
            await ending.CancelAsync();
            throw;
        }
        finally
        {
            foreach (var one in running) await one.DisposeAsync();
            if (folder.Length > 0) FreshFolder.Delete(folder);
            if (taken > 0) free.Release(taken);
        }
    }

    /// <summary>한 프로세스에서 거듭 부르는 것 하나. 부를 때마다 표준 입력으로 한 바이트를 보내고, 끝나면 표준 출력으로 한 바이트를 받는다.</summary>
    sealed class Rounds : IAsyncDisposable
    {
        readonly FreshProcesses all;
        readonly PlannedProperty property;
        readonly string place, report;
        readonly Process process;
        readonly byte[] heard = new byte[256];

        public Rounds(FreshProcesses all, PlannedProperty property, ChangedProduct product, string place)
        {
            (this.all, this.property, this.place, report) = (all, property, place, Path.Combine(place, "report"));
            var start = all.StartOf(property, product, place, report);
            start.ArgumentList.Add(FreshHost.Again);
            start.RedirectStandardInput = start.RedirectStandardOutput = true;
            process = Process.Start(start)!;
        }

        /// <summary><paramref name="time"/>번째로 부른 결과. 첫 번째에는 프로세스가 뜨는 시간도 든다.</summary>
        public async Task<Ending> Next(int time, TimeSpan limit)
        {
            var clock = new FreshClock(process);
            var answer = Answer(time);
            if (!await clock.EndsIn(answer, Task.FromResult(limit), all.ending.Token)) return new(Unrejected.Stopped, "did not end in time", clock.Total);
            return (await answer) switch
            {
                [FreshHost.Called, .., var saw, var last] lines when lines.Length == 1 + 2 * time =>
                    (saw.StartsWith(FreshHost.Unmade, StringComparison.Ordinal) ? new(Unrejected.NoAnswer, "", default) : ResultOf(FreshHost.ResultsOf(place, time), property.Id!, last)) with { Saw = saw, Took = clock.Total },
                [FreshHost.Called, ..] => new(Unrejected.Ended, "ended the process", clock.Total),
                var said => throw new FreshRunException($"Proofmark cannot call {property.Id} of {all.App} on its own: {(said is [var reason, ..] ? reason : "it ended without a word")}"),
            };
        }

        /// <summary>기록에 그 번째의 줄까지 있거나 프로세스가 끝났을 때의 기록. 앱이 콘솔에 쓴 글도 같은 길로 오므로, 받은 것은 볼 때가 됐다는 뜻일 뿐이다.</summary>
        async Task<string[]> Answer(int time)
        {
            try
            {
                await process.StandardInput.BaseStream.WriteAsync(heard.AsMemory(0, 1));
                await process.StandardInput.BaseStream.FlushAsync();
                while (await process.StandardOutput.BaseStream.ReadAsync(heard) > 0)
                    if (Lines() is var lines && lines.Length > 2 * time) return lines;
            }
            catch (IOException)
            {
                // 이미 끝난 프로세스다.
            }

            return Lines();
        }

        /// <summary>쓰는 쪽이 아직 열어 둔 기록을 읽는다.</summary>
        string[] Lines()
        {
            if (!File.Exists(report)) return [];
            using var file = new StreamReader(new FileStream(report, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            // 빈 줄도 줄이다(보는 메서드가 없는 원래 코드). 마지막 조각은 아직 다 적지 않은 줄이다.
            return file.ReadToEnd().Split('\n')[..^1];
        }

        public async ValueTask DisposeAsync()
        {
            if (!process.HasExited) Kill(process);
            await process.WaitForExitAsync(CancellationToken.None);
            process.Dispose();
        }
    }
}
