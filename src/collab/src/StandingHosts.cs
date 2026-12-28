using System.Diagnostics;

namespace Proofmark.Cli;

/// <summary>stub 하나에서 거둔 것. 도중에 죽어 다시 띄운 호스트에서는 거부로 가린 것만 남긴다: 원래 코드와 견주기를 마쳐야 거부로 적히므로, 뒤에 호스트가 어떻게 끝났는지와 상관없다.</summary>
/// <param name="Ends">끝난 호스트들. 보통 하나이고, 필터가 놓친 property가 있으면 그것만 거르지 않고 돌린 것이 하나 더 있다. 도중에 죽어 다시 띄웠으면 앞의 것은 없다: 어디까지 믿을지 모른다.</param>
/// <param name="Rows">쓸 수 있는 결과.</param>
/// <param name="Killers">호스트를 죽여서 뺀 property와 그 까닭(<see cref="StubDeclarations.WriteKiller"/>).</param>
internal sealed record StubYield(string Stub, IReadOnlyList<HostEnd> Ends, IReadOnlyList<StubRow> Rows, IReadOnlyDictionary<string, string> Killers);

/// <summary>
/// 앱 하나를 준비한 것과, stub마다 하나씩 선 호스트(#275).
/// <list type="bullet">
/// <item>사용자의 테스트가 도는 동안 준비하고, 함께 돌 수 있는 앱이면 호스트까지 세운다(<see cref="Foresee"/>). 호스트는 제 것만 쓰는 데까지 돌고 문 앞에서 기다리므로(엔진의 Turn), 테스트가 끝나면 남은 일만 한다.</item>
/// <item>그럴 수 없는 앱은 테스트가 끝난 뒤에 같은 호스트를 세운다(<see cref="Gather"/>). 어느 쪽이든 판정은 같다.</item>
/// <item>메모리가 모자라면 함께 세우지 않는다. 사용자의 테스트가 도는 동안이면 모두 거두고, 그 뒤면 하나씩 돌린다.</item>
/// <item>호스트가 도중에 죽으면 그때 돌던 property를 빼고 다시 띄운다. 그것만 증명을 잃는다(#273).</item>
/// </list>
/// </summary>
internal sealed class StandingHosts : IDisposable
{
    /// <summary>한 stub에서 호스트를 다시 띄우는 수. 가설이다.</summary>
    const int MostDeaths = 6;

    /// <summary>메모리를 보는 간격. 가설이다.</summary>
    static readonly TimeSpan Glance = TimeSpan.FromMilliseconds(200);

    readonly StubSession session;
    readonly Lock gate = new();
    readonly ManualResetEventSlim watched = new();
    readonly HostRun?[] runs;
    AllowedPlaces places;

    /// <summary>허락한 폴더를, 구현이 하나도 바꾸기 전에 베꼈는가.</summary>
    bool isUntouched;

    /// <summary>메모리가 모자랐다. 한 번에 하나씩 세운다.</summary>
    bool isShort;

    /// <summary>지금 끝나기를 기다리는 호스트의 번호. 아직 하나도 기다리지 않으면 -1이다.</summary>
    int turn = -1;
    Thread? watcher;

    StandingHosts(StubSession session, StubApp app, AllowedPlaces places) => (this.session, App, this.places, runs) = (session, app, places, new HostRun?[app.Stubs.Count]);

    public StubApp App { get; }

    /// <summary>사용자에게 알릴 것. 테스트가 끝난 뒤에 묻는다.</summary>
    public IEnumerable<string> Problems => places.Problems;

    /// <summary>
    /// 허락한 폴더의 원본을 도는 동안 아무도 읽지 못하게 해야 하는가(<see cref="AllowedPlaces.Hide"/>). 그런 앱은 같은 폴더를 쓸지 모르는 다른 앱과 함께 돌지 않는다.
    /// </summary>
    public bool MustHide => App.ReadsUnseen && places.Sent.Count > 0;

    /// <summary>사용자의 테스트가 방금 시작한 앱을 준비하고, 함께 돌 수 있으면 호스트까지 세운다.</summary>
    /// <param name="build">이번 빌드의 기록(<see cref="ProductAssemblies.Projects"/>).</param>
    /// <param name="kept">테스트가 바꿀 수 있는 것을 다 베꼈을 때 한 번 부른다. 테스트는 그때까지 시작하지 않는다.</param>
    /// <param name="listed">함께 도는 앱 가운데 프로세스를 나열하는 것이 있는가(<see cref="Neighbours"/>).</param>
    public static StandingHosts Foresee(StubSession session, TestHost host, ThisBuild? build, Action kept, Task<bool> listed)
    {
        var hosts = Prepare(session, host, build, kept);
        try
        {
            if (!hosts.isUntouched || !hosts.App.CanRunBeside || hosts.runs.Length == 0 || listed.GetAwaiter().GetResult()) return hosts;
            hosts.Stand(null, isLow: true);
            hosts.StartWatching(host);
            return hosts;
        }
        catch
        {
            hosts.Dispose();
            throw;
        }
    }

    /// <summary>앱을 준비한다. 호스트는 세우지 않는다.</summary>
    /// <param name="kept"><see cref="Foresee"/>의 것. 테스트가 끝난 뒤면 null이다.</param>
    public static StandingHosts Prepare(StubSession session, TestHost host, ThisBuild? build, Action? kept = null)
    {
        var places = Copy(session, host);
        StubApp? app = null;
        try
        {
            var isUntouched = kept is not null && places.IsWhole && !places.IsWrittenSince(host.Started);
            return new(session, app = StubApp.Prepare(host, build, session.Results, session.NewRecord() + ".data", kept), places) { isUntouched = isUntouched };
        }
        catch
        {
            app?.Dispose();
            places.Dispose();
            throw;
        }
    }

    static AllowedPlaces Copy(StubSession session, TestHost host)
    {
        var places = AllowedPlaces.Of(host);
        try
        {
            places.Copy(session.NewRecord() + ".masters", new(host.Started, DateTimeKind.Utc));
            return places;
        }
        catch
        {
            places.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 사용자의 테스트가 끝났다. 미리 준비한 것을 쓸 수 있는지 본다. 거짓이면 처음부터 다시 준비한다: 실행 파일이 달라졌거나, 구현이 바깥의 어셈블리를 불러왔거나, 다르게 뜬 앱이다.
    /// 참이어도 세워 둔 호스트는 없을 수 있다.
    /// </summary>
    public bool Take(TestHost ended)
    {
        StopWatching();
        if (ended.Loaded.Count > 0 || App.Host.Started != ended.Started || !App.Host.Arguments.SequenceEqual(ended.Arguments) || !App.IsCurrent()) return false;
        if (isUntouched) return true;
        Drop();
        places.Dispose();
        places = Copy(session, ended);
        return true;
    }

    /// <summary>원본을 읽지 못하게 한다. <see cref="MustHide"/>일 때, 호스트를 세우기 전에 부른다.</summary>
    public void Hide() => places.Hide();

    /// <summary>
    /// stub마다 호스트가 끝나기를 기다려 거둔다. 세워 둔 것이 없으면 지금 세운다. 둘은 함께 돌다가, 프로세스끼리 서로 보이는 것(이름 있는 뮤텍스, 포트) 앞에서는 차례를 기다린다(엔진의 Turn).
    /// </summary>
    /// <param name="wanted">구현에서 통과한 property.</param>
    /// <param name="limit">호스트가 이만큼 나아가지 않으면 끊는다.</param>
    public List<StubYield> Gather(IReadOnlySet<string> wanted, TimeSpan limit)
    {
        StopWatching();
        turn = -1;
        if (!Array.TrueForAll(runs, static run => run is null))
        {
            foreach (var run in runs) run?.Open();
        }
        else if (!isShort)
        {
            Stand(wanted, isLow: false);
        }

        StartWatching(null);
        List<StubYield> yields = [];
        for (var stub = 0; stub < runs.Length; stub++) yields.Add(Finish(stub, wanted, limit));
        StopWatching();
        return yields;
    }

    StubYield Finish(int stub, IReadOnlySet<string> wanted, TimeSpan limit)
    {
        HostRun? standing;
        lock (gate) (turn, standing) = (stub, runs[stub]);
        HashSet<string> left = [with(StringComparer.Ordinal), .. wanted];
        Dictionary<string, string> killers = [with(StringComparer.Ordinal)];
        List<HostEnd> ends = [];
        List<StubRow> rows = [];
        var (single, all) = (false, false);
        for (var deaths = 0; left.Count > 0;)
        {
            var run = standing ?? Stand(stub, left, killers.Keys, single, all, isLow: false);
            standing = null;
            var isNarrow = run.IsNarrow;
            var end = End(stub, run, limit);
            if (end is { IsDone: false, Changed: null, Running.Count: > 0 })
            {
                // 엔진이 끊던 것이 있으면 그것이 까닭이다. 없으면 그때 돌던 것이 하나일 때는 그것이고, 여럿이면 하나씩 돌려 가린다. 나머지는 처음부터 다시 돈다.
                if (end.Cut.Count > 0 || end.Running.Count == 1 || single)
                    foreach (var id in end.Cut.Count > 0 ? end.Cut : end.Running) killers[id] = end.Cut.Count > 0 ? ResultFormat.Endless : StubDeclarations.Crashed;
                else single = true;
                left.ExceptWith(killers.Keys);
                if (++deaths <= MostDeaths)
                {
                    rows.AddRange(end.Rows.Where(static row => row.Outcome is { Assertion: true, Compared: true }));
                    left.ExceptWith(rows.Select(static row => row.Outcome.Id));
                    continue;
                }
            }

            ends.Add(end);
            rows.AddRange(end.Rows);
            left.ExceptWith(end.Rows.Select(static row => row.Outcome.Id));
            // 골라서 부른 실행이 그냥 끝났는데 닿지 않은 것이 있으면 이름이 다른 것이다. 준비가 막힌 것은 모두 불러도 시작하지 못한다.
            if (!isNarrow || end is not { IsDone: true, Changed: null } || end.Blocks.Any(static b => b is { Id: null, IsStopped: true })) break;
            all = true;
        }

        return new(App.Stubs[stub].Name, ends, rows, killers);
    }

    HostEnd End(int stub, HostRun run, TimeSpan limit)
    {
        lock (gate) runs[stub] = run;
        try
        {
            return run.End(limit);
        }
        finally
        {
            lock (gate) runs[stub] = null;
            run.Dispose();
        }
    }

    /// <summary>모든 stub의 호스트를 세운다. 저마다 제 사본을 놓으므로 함께 한다.</summary>
    void Stand(IReadOnlyCollection<string>? only, bool isLow) => Together.Wait(runs.Length, runs.Length, stub => runs[stub] = Stand(stub, only, [], single: false, all: false, isLow));

    /// <param name="only">돌릴 property. 구현의 결과를 아직 모르면 null이다.</param>
    /// <param name="without">앞 호스트를 죽인 property.</param>
    /// <param name="single">하나씩만 돌리는가.</param>
    /// <param name="all">property가 아닌 테스트까지, 구현 실행이 부른 것을 모두 부르는가.</param>
    HostRun Stand(int stub, IReadOnlyCollection<string>? only, IReadOnlyCollection<string> without, bool single, bool all, bool isLow)
    {
        var seat = App.SeatFor(stub);
        try
        {
            var tests = all ? null : App.Properties.Where(p => p.Id is null || ((only is null || only.Contains(p.Id)) && !without.Contains(p.Id))).SelectMany(static p => p.Tests).ToList();
            var run = HostRun.Start(session, App, places, seat, new(single, only, without, App.Products, App.Properties), tests, isLow);
            if (!isLow) run.Open();
            return run;
        }
        catch
        {
            App.Leave(seat);
            throw;
        }
    }

    /// <summary>세워 둔 것을 거둔다.</summary>
    void Drop()
    {
        for (var stub = 0; stub < runs.Length; stub++)
        {
            runs[stub]?.Dispose();
            runs[stub] = null;
        }
    }

    void StartWatching(TestHost? beside)
    {
        watched.Reset();
        watcher = new(() => Watch(beside)) { IsBackground = true, Name = "Proofmark memory" };
        watcher.Start();
    }

    void StopWatching()
    {
        watched.Set();
        watcher?.Join();
        watcher = null;
    }

    /// <summary>
    /// 남은 메모리가 도는 호스트 가운데 가장 큰 것보다 작으면 더 자랄 자리가 없다. 그때는 끝나기를 기다리는 것 말고 모두 거둔다. 둘째 문 안쪽에 있던 것이라 언제 거두어도 바깥에 남는 것이 없다.
    /// </summary>
    /// <param name="beside">사용자의 테스트가 도는 동안이면, 구현을 돌리는 호스트.</param>
    void Watch(TestHost? beside)
    {
        using var original = beside is null ? null : ProcessOf(beside);
        while (!watched.Wait(Glance))
        {
            lock (gate)
            {
                var waiting = Enumerable.Range(0, runs.Length).Where(stub => stub > turn && runs[stub] is not null).ToList();
                if (waiting.Count == 0) return;
                if (Neighbours.Free() >= Math.Max(SizeOf(original), runs.Max(static run => run?.Size ?? 0))) continue;
                isShort = true;
                foreach (var stub in waiting)
                {
                    runs[stub]!.Dispose();
                    runs[stub] = null;
                }

                return;
            }
        }
    }

    static Process? ProcessOf(TestHost host)
    {
        Process? found = null;
        foreach (var one in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(host.Process)))
        {
            try
            {
                // 운영체제마다 시작 시각을 읽는 자리가 달라 조금 어긋날 수 있다.
                if (found is null && Math.Abs(one.StartTime.ToUniversalTime().Ticks - host.Started) < TimeSpan.TicksPerSecond)
                {
                    found = one;
                    continue;
                }
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // 그 사이에 끝났거나 다른 사용자의 것이다.
            }

            one.Dispose();
        }

        return found;
    }

    static long SizeOf(Process? process)
    {
        try
        {
            process?.Refresh();
            return process?.PeakWorkingSet64 ?? 0;
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // 끝났다.
            return 0;
        }
    }

    public void Dispose()
    {
        StopWatching();
        Drop();
        places.Dispose();
        App.Dispose();
        watched.Dispose();
    }
}
