using System.Buffers.Binary;
using System.Collections.Concurrent;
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
    /// 틀린 코드마다, 함께 부르는 동안 원래 코드는 늘 통과하고 그 틀린 코드는 늘 단언으로 떨어졌는가. 부름마다 <paramref name="limit"/>까지 기다린다.
    /// 먼저 그 틀린 코드를 거부한 사례(<paramref name="cases"/>) 하나만 돈다. 한 사례가 우연히 떨어질 확률이 p면 원래 코드에서 모두 통과하고 틀린 코드에서 모두 떨어질 확률은 (p(1-p))의 <see cref="Times"/>제곱을 넘지 않는다.
    /// 그렇게 되지 않은 틀린 코드만 같은 프로세스에서 사례를 모두 돌며 다시 본다. 맞는 property도 앞 사례가 남긴 것에 기대면 그 사례 하나로는 떨어지지 않는다. 프로세스를 새로 띄우면 프로세스마다 정해지는 값에 기댄 약한 property가 우연히 맞을 기회를 한 번 더 얻는다.
    /// 거부로 셀 것이 남았으면 그 뒤에 원래 코드로 사례를 모두 <see cref="Times"/>번 돌고, 한 번이라도 떨어지면 아무것도 거부로 세지 않는다.
    /// </summary>
    public async Task<bool[]> AlwaysReject(PlannedProperty property, ChangedProduct original, IReadOnlyList<ChangedProduct> wrong, IReadOnlyList<int> cases, bool tellsRun, TimeSpan limit)
    {
        var always = await InOneProcessEach(property, original, wrong, cases, tellsRun, limit);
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

    /// <summary>틀린 코드를 부른 결과에서, 마지막에 돈 사례의 번호. 떨어졌으면 떨어진 사례다.</summary>
    public static int CaseOf(Ending answer) => answer.Saw.StartsWith(FreshHost.Ran, StringComparison.Ordinal) ? int.Parse(answer.Saw.AsSpan(FreshHost.Ran.Length), CultureInfo.InvariantCulture) : FreshHost.NoCase;

    string App => app.App;

    /// <summary>틀린 본문이 돈 뒤에 단언으로 떨어졌는가.</summary>
    static bool IsRejection(Ending answer, bool tellsRun) => answer.Why is null && !(tellsRun && answer.Saw == FreshHost.NotRan);

    async Task<bool[]> InOneProcessEach(PlannedProperty property, ChangedProduct original, IReadOnlyList<ChangedProduct> wrong, IReadOnlyList<int> cases, bool tellsRun, TimeSpan limit)
    {
        var always = new bool[wrong.Count];
        // 사례가 같은 것끼리 원래 코드 하나와 묶는다. 한 프로세스의 원래 코드가 두 사례를 겪으면 하나만 겪는 틀린 코드와 조건이 갈리고, 약한 property가 그것을 알아챌 수 있다.
        int[][] groups = [.. Enumerable.Range(0, wrong.Count).GroupBy(i => cases[i]).Select(static same => same.ToArray())];
        // 함께 떠 있는 프로세스만큼 자리를 잡는다. 자리의 수가 메모리의 한도를 지킨다.
        var (places, taken) = (Math.Min(width, wrong.Count + groups.Length), 0);
        ConcurrentBag<Rounds> running = [];
        var (folder, left, isSteady) = ("", Times, true);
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
            var plains = await Task.WhenAll(groups.Select(Alternate));
            if (!always.Contains(true)) return always;
            // 견주기가 끝난 프로세스는 끝내고 자리를 돌려준다. 거부가 남은 묶음의 원래 코드 하나만 남긴다.
            var (plain, started) = plains[Array.FindIndex(groups, group => group.Any(i => always[i]))];
            foreach (var one in running) if (one != plain) await one.DisposeAsync();
            if (taken > 1) free.Release(taken - 1);
            taken = 1;
            await KeepPassing(plain, started);
            return isSteady ? always : new bool[wrong.Count];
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

        Rounds Start(ChangedProduct product)
        {
            var one = new Rounds(this, property, product, NewPlace(folder));
            running.Add(one);
            return one;
        }

        // 원래 코드는 사례를 모두 돌아도 늘 통과해야 한다. 사례 하나로는 다른 사례에서 가끔 떨어지는 테스트를 모른다. 견주는 동안이 아니라 마친 뒤에 돌므로 견주는 조건은 그대로다.
        async Task KeepPassing(Rounds plain, TimeSpan started)
        {
            var one = await Pass(plain);
            // 새 프로세스가 맡을 몫이 프로세스를 띄우는 것보다 오래 걸릴 때만, 지금 비어 있는 자리에서 나란히 돈다.
            List<Task> others = [];
            while (isSteady && one * left / (others.Count + 2) > started && free.Wait(0)) others.Add(Beside());
            await Task.WhenAll([PassAll(plain), .. others]);
        }

        async Task Beside()
        {
            try
            {
                // 자리를 돌려주기 전에 프로세스를 끝낸다.
                await using var one = new Rounds(this, property, original, NewPlace(folder));
                await PassAll(one);
            }
            finally
            {
                free.Release();
            }
        }

        async Task PassAll(Rounds one)
        {
            while (isSteady && Volatile.Read(ref left) > 0) await Pass(one);
        }

        async Task<TimeSpan> Pass(Rounds one)
        {
            if (Interlocked.Decrement(ref left) < 0) return TimeSpan.Zero;
            var clock = Stopwatch.StartNew();
            if (!(await one.Next(FreshHost.NoCase, limit)).IsChecked) isSteady = false;
            return clock.Elapsed;
        }

        async Task<(Rounds Process, TimeSpan Started)> Alternate(int[] group)
        {
            var clock = Stopwatch.StartNew();
            var started = TimeSpan.Zero;
            var (plain, changed, ended) = (Start(original), group.Select(i => Start(wrong[i])).ToArray(), new bool[group.Length]);
            var found = cases[group[0]] == FreshHost.NoCase ? new bool[group.Length] : await Rejects(cases[group[0]], [.. group.Select(static _ => true)]);
            if (found.Contains(false))
            {
                var whole = await Rejects(FreshHost.NoCase, [.. found.Select(static one => !one)]);
                // 여기서 원래 코드가 이미 사례를 모두 그만큼 돌았다.
                if (whole.Contains(true)) left = 0;
                found = [.. found.Zip(whole, static (one, all) => one || all)];
            }

            foreach (var (i, isFound) in group.Zip(found)) always[i] = isFound;
            return (plain, started);

            // 원래 코드와 함께 부르고, 모두 끝나야 다음으로 간다. 이미 어긋난 것도 함께 불러 부른 횟수를 맞춘다.
            async Task<bool[]> Rejects(int only, bool[] asked)
            {
                var all = (bool[])asked.Clone();
                for (var time = 1; time <= Times && all.Contains(true); time++)
                {
                    var passes = plain.Next(only, limit);
                    await Task.WhenAll([passes, .. changed.Select(async (one, at) =>
                    {
                        if (!asked[at] || ended[at]) return;
                        var answer = await one.Next(only, limit);
                        ended[at] = answer.Why == Unrejected.Stopped;
                        all[at] &= IsRejection(answer, tellsRun);
                    })]);
                    if (started == TimeSpan.Zero) started = clock.Elapsed;
                    if (!(await passes).IsChecked) return new bool[group.Length];
                }

                return all;
            }
        }
    }

    /// <summary>한 프로세스에서 거듭 부르는 것 하나. 부를 때마다 표준 입력으로 돌 사례의 번호를 보내고, 끝나면 표준 출력으로 한 바이트를 받는다.</summary>
    sealed class Rounds : IAsyncDisposable
    {
        readonly FreshProcesses all;
        readonly PlannedProperty property;
        readonly string place, report;
        readonly Process process;
        readonly byte[] heard = new byte[256];
        int time;
        bool isOver;

        public Rounds(FreshProcesses all, PlannedProperty property, ChangedProduct product, string place)
        {
            (this.all, this.property, this.place, report) = (all, property, place, Path.Combine(place, "report"));
            var start = all.StartOf(property, product, place, report);
            start.ArgumentList.Add(FreshHost.Again);
            start.RedirectStandardInput = start.RedirectStandardOutput = true;
            process = Process.Start(start)!;
        }

        /// <summary>한 번 더 부른 결과. 첫 번째에는 프로세스가 뜨는 시간도 든다. <paramref name="only"/>는 돌 사례의 번호이고, <see cref="FreshHost.NoCase"/>면 모두 돈다.</summary>
        public async Task<Ending> Next(int only, TimeSpan limit)
        {
            time++;
            var clock = new FreshClock(process);
            var answer = Answer(only);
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
        async Task<string[]> Answer(int only)
        {
            var turn = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(turn, only);
            try
            {
                await process.StandardInput.BaseStream.WriteAsync(turn);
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
            if (isOver) return;
            isOver = true;
            if (!process.HasExited) Kill(process);
            await process.WaitForExitAsync(CancellationToken.None);
            process.Dispose();
        }
    }
}
