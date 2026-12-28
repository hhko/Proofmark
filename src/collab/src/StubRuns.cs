using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 구현에서 통과한 property를 엔진 stub 위에서 다시 돌린다(#226). 결과는 같은 세션, 같은 빌드(테스트 어셈블리는 바뀌지 않는다)에 "stub"을 적어 남고, 판정은 <see cref="Report"/>가 한다.
/// <list type="bullet">
/// <item>dotnet test를 다시 부르지 않고 테스트 호스트만 다시 띄운다. MSBuild의 평가와 빌드 확인이 되풀이되지 않는다. 그래서 Microsoft.Testing.Platform만 지원한다(<see cref="TestRunner"/>).</item>
/// <item>stub 하나에 프로세스 하나다(<see cref="StandingHosts"/>). 그 안에서 제품은 원래 코드와 틀린 코드를 오가고, 엔진이 틀린 답 때문에 난 실패만 가려 적는다(엔진의 Judgement). stub이 다르면 프로세스도 달라, 한 stub이
/// 남긴 정적 상태가 다른 stub에 닿지 않는다.</item>
/// <item>사용자의 테스트가 도는 동안 미리 준비한다(<see cref="Foresee"/>). 그래서 "증명됨"에 드는 시간의 대부분은 사용자가 이미 기다리는 시간과 겹친다(#275).</item>
/// <item>호스트마다 제 폴더에 적는다. 결과 폴더에는 끝까지 간 호스트의 것 가운데 구현에서 통과한 property의 것만 옮긴다(<see cref="Keep"/>).</item>
/// </list>
/// 호스트를 띄우지 못하거나 결과가 없으면 거부가 줄어들 뿐이다. stub은 틀린 값을 돌려주므로, 바깥 상태를 바꾸는 호출은 닿기 전에 막는다(엔진의 OutsideGuard). .NET이나 테스트 프레임워크가 스스로 하는 일처럼
/// 감싼 호출을 거치지 않는 것은 막지도 가리지도 못한다.
/// </summary>
/// <param name="build">이번 빌드의 기록. 없으면 배포 목록만으로 제품을 정한다(<see cref="ProductAssemblies.Projects"/>).</param>
/// <param name="testArgs">dotnet test에 넘긴 인자.</param>
internal sealed class StubRuns(StubSession session, ThisBuild? build, IReadOnlyList<string> testArgs) : IDisposable
{
    /// <summary>
    /// 호스트가 나아가지 않는 시간의 한도: 이 세션의 dotnet test가 걸린 시간의 배수이고 적어도 <see cref="LeastLimit"/>. 틀린 코드는 준비 코드의 반복을 끝나지 않게 할 수 있다(늘 false를 돌려주는 IsDone).
    /// 두 값 모두 가설이다. 한도에 걸리는 정상 실행이 보이면 다시 본다.
    /// </summary>
    const int LimitFactor = 3;

    /// <inheritdoc cref="LimitFactor"/>
    static readonly TimeSpan LeastLimit = TimeSpan.FromMinutes(1);

    /// <summary>읽지 못한 결과 파일을 기다리는 한도. 엔진은 이름을 빈 파일로 잡고 곧 내용을 바꿔 넣으므로 보통 한 번 더 읽으면 된다. 그 사이에 죽은 호스트의 빈 파일은 끝내 읽히지 않는다. 가설이다.</summary>
    static readonly TimeSpan UnreadLimit = TimeSpan.FromSeconds(10);

    readonly ConcurrentDictionary<(string Folder, string App), Lazy<(Task<StandingHosts?> Hosts, Task Kept)>> foreseen = [];

    /// <summary>이번에 빌드한 테스트 앱 가운데 프로세스를 나열하는 것이 있는가. 있으면 어느 앱의 호스트도 미리 세우지 않는다: 이름이 같은 프로세스가 둘이 되면 그 테스트의 결과가 달라질 수 있다.</summary>
    readonly Lazy<Task<bool>> listed = new(() => Task.Run(() => IsListed(build)));
    readonly ReaderWriterLockSlim outside = new();

    /// <summary>
    /// 사용자의 테스트 앱이 방금 시작했다고 알렸다. 빌드는 끝났으므로 뒤에서 준비한다. 준비하지 못하면 조용히 넘기고, 테스트가 끝난 뒤에 다시 해 보고 알린다. 돌려주는 일은 테스트가 바꿀 수 있는 것을 다 베끼면 끝난다.
    /// </summary>
    public Task Foresee(TestHost host)
    {
        if (host.IsVsTest || host.StubRunFormat != ResultFormat.StubRunFormat) return Task.CompletedTask;
        var others = listed.Value;
        return foreseen.GetOrAdd((host.Folder, host.App), _ => new(() =>
        {
            TaskCompletionSource kept = new(TaskCreationOptions.RunContinuationsAsynchronously);
            // 여러 앱이 함께 시작하면 스레드 풀의 자리를 기다리는 만큼 테스트도 기다린다. 그래서 제 스레드에서 한다.
            var hosts = Task.Factory.StartNew(
                () =>
                {
                    try
                    {
                        return StubHost.CanPark(host) ? StandingHosts.Foresee(session, host, build, kept.SetResult, others) : null;
                    }
                    catch (Exception error) when (IsExpected(error))
                    {
                        return null;
                    }
                    finally
                    {
                        kept.TrySetResult();
                    }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            return (hosts, kept.Task);
        })).Value.Kept;
    }

    /// <summary>읽지 못하면 있다고 본다. 빌드의 기록이 없는 길(<see cref="HarnessEntry.TestBuilt"/>)에서는 앱마다 저를 볼 뿐이다.</summary>
    static bool IsListed(ThisBuild? build)
    {
        try
        {
            return build is not null && Together.Where([.. build.TestCode().Where(static file => Path.GetFileName(file) != "Proofmark.dll")], static file => Neighbours.Of(File.ReadAllBytes(file)).Lists).Count > 0;
        }
        catch (Exception error) when (IsExpected(error))
        {
            return true;
        }
    }

    /// <summary>구현 실행이 끝났다. 통과한 property가 있는 앱마다 stub에서 돌려 결과를 남긴다.</summary>
    /// <param name="hosts">알려 온 테스트 앱들.</param>
    /// <param name="took">dotnet test가 걸린 시간.</param>
    public void Run(IReadOnlyList<TestHost> hosts, TimeSpan took)
    {
        var clock = Stopwatch.StartNew();
        if (Load() is not { } evidence) return;
        TellSilent(hosts, evidence);
        // 러너는 테스트를 돌리기 전에 보지만, 그때 알지 못한 것이 있으면 여기서 뺀다. stub이 없는 빌드는 증명되지 않는다.
        foreach (var app in hosts.Where(static h => h.IsVsTest)) session.Tell($"{app.App} {TestRunner.Unsupported}");
        foreach (var app in hosts.Where(static h => !h.IsVsTest && h.StubRunFormat != ResultFormat.StubRunFormat))
            session.Tell($"{app.App} uses a version of the Proofmark package that this proofmark tool cannot run on stubs, so none of its properties is proven. Update the package and the tool to the same version.");
        List<(TestHost Host, HashSet<(Guid Build, string Id)> Wanted)> targets =
            [.. hosts.Where(static h => !h.IsVsTest && h.StubRunFormat == ResultFormat.StubRunFormat).Select(h => (h, evidence.PassedIn(h.Runs.Keys))).Where(static t => t.Item2.Count > 0)];
        if (targets.Count == 0) return;
        var limit = took * LimitFactor is var scaled && scaled > LeastLimit ? scaled : LeastLimit;
        Together.Wait(targets.Count, Degree(), at => RunApp(targets[at].Host, targets[at].Wanted, evidence, limit));
        session.TellTimes(took, clock.Elapsed);
    }

    /// <summary>엔진은 자신을 알리지 못해도 테스트를 그대로 돌린다. 그런 호스트는 다시 띄울 수 없으므로 결과만 있는 실행을 찾아 알린다.</summary>
    void TellSilent(IReadOnlyList<TestHost> hosts, Evidence evidence)
    {
        HashSet<Guid> told = [.. hosts.SelectMany(static h => h.Runs.Keys)];
        var silent = evidence.Lists.Where(l => !told.Contains(l.Run)).ToList();
        if (silent.Count == 0) return;
        var reached = evidence.PassedIn(told);
        foreach (var assembly in silent.Where(l => !evidence.PassedIn([l.Run]).IsSubsetOf(reached)).Select(static l => l.Assembly).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            session.Tell($"the process that ran {assembly} did not tell proofmark test how to start it again, so its properties got no stub and are not proven. Run proofmark test again. If this line stays, update the Proofmark package and the tool to the same version.");
    }

    /// <summary>
    /// 구현 실행이 남긴 증거. 무엇을 돌릴지 정하는 데에만 쓴다. 다른 프로세스가 쓰는 중인 파일은 읽히지 않을 수 있다. 그것은 돌릴 것을 줄일 까닭이 아니므로 읽힐 때까지 기다린다. <see cref="UnreadLimit"/>이 지나면
    /// 알리고 읽은 것만으로 정한다. 마지막 판정은 모두 새로 읽고, 그때도 읽지 못하면 판정하지 않는다. 판정할 수 없는 문제가 있으면 null이다.
    /// </summary>
    Evidence? Load()
    {
        for (var clock = Stopwatch.StartNew(); ; Thread.Sleep(25))
        {
            var (evidence, problems, unread, _) = Report.Load(session.Results, session.Id);
            if (problems.Count > 0) return null;
            if (unread.Count > 0 && clock.Elapsed < UnreadLimit) continue;
            foreach (var problem in unread)
                session.Tell(string.Create(CultureInfo.InvariantCulture, $"{problem.TrimEnd('.')}. Proofmark waited {UnreadLimit.TotalSeconds:F0} s and goes on without this file, so a property can be not proven only because of that. If one is, run proofmark test again."));
            return evidence;
        }
    }

    /// <summary>함께 돌릴 앱의 수. dotnet test와 같다: --max-parallel-test-modules나 프로세서의 수.</summary>
    int Degree() =>
        int.TryParse(ValueOf("--max-parallel-test-modules"), NumberStyles.None, CultureInfo.InvariantCulture, out var given) && given > 0 ? given : Environment.ProcessorCount;

    /// <summary>dotnet test 인자에서 이름 하나의 값. <c>이름 값</c>과 <c>이름=값</c>을 안다.</summary>
    string? ValueOf(string name)
    {
        for (var i = 0; i < testArgs.Count && testArgs[i] != "--"; i++)
        {
            if (testArgs[i] == name && i + 1 < testArgs.Count) return testArgs[i + 1];
            if (testArgs[i].StartsWith(name + "=", StringComparison.Ordinal)) return testArgs[i][(name.Length + 1)..];
        }

        return null;
    }

    void RunApp(TestHost host, HashSet<(Guid Build, string Id)> wanted, Evidence evidence, TimeSpan limit)
    {
        try
        {
            if (!StubHost.CanPark(host))
            {
                session.Tell(File.Exists(Path.Combine(host.Folder, StubHost.Tool)) ? $"the output of {host.App} holds {StubHost.Tool}, the proofmark tool itself, so its properties get no stub and are not proven. Do not reference the tool from a test project."
                    : $"{host.App}.runtimeconfig.json cannot be read, so the properties of {host.App} get no stub and are not proven.");
                return;
            }

            var hosts = Take(host) ?? Prepare(host);
            var mustHide = hosts.MustHide;
            if (mustHide) outside.EnterWriteLock();
            else outside.EnterReadLock();
            try
            {
                using (hosts)
                {
                    if (mustHide) hosts.Hide();
                    Run(hosts, wanted, evidence, limit);
                }
            }
            finally
            {
                if (mustHide) outside.ExitWriteLock();
                else outside.ExitReadLock();
            }
        }
        catch (Exception error) when (IsExpected(error))
        {
            var cause = error is AggregateException many ? many.Flatten().InnerExceptions[0] : error;
            session.Tell($"a run on engine stubs could not be prepared, so its properties are not proven: {cause.Message}"
                + (cause is IOException or UnauthorizedAccessException ? " If another program holds the file, close that program. If access is denied, let your account read the file. Then run proofmark test again." : ""));
        }
    }

    /// <summary>미리 준비한 것. 없거나 쓸 수 없으면 null이다.</summary>
    StandingHosts? Take(TestHost host)
    {
        if (!foreseen.TryRemove((host.Folder, host.App), out var task) || task.Value.Hosts.GetAwaiter().GetResult() is not { } early) return null;
        var isTaken = false;
        try
        {
            isTaken = early.Take(host);
            return isTaken ? early : null;
        }
        finally
        {
            if (!isTaken) early.Dispose();
        }
    }

    StandingHosts Prepare(TestHost host)
    {
        var clock = Stopwatch.StartNew();
        var hosts = StandingHosts.Prepare(session, host, build);
        session.Made(clock.Elapsed);
        return hosts;
    }

    /// <summary>
    /// 앱 하나. 출력 폴더 밖의 시작 훅은 사본에서 돌지 못하거나 바깥에 닿으려 해서 앱 전체의 증명을 막을 수 있다. 그래서 단언에 닿지 못한 property가 있으면 그 훅을 빼고 한 번 더 돌고, 거기서 거부로 가려진 것은 그것을 쓴다.
    /// 어느 쪽이든 원래 코드에서는 통과한 것이라, 훅 때문에 난 실패는 아니다.
    /// </summary>
    void Run(StandingHosts hosts, HashSet<(Guid Build, string Id)> wanted, Evidence evidence, TimeSpan limit)
    {
        var app = hosts.App;
        foreach (var problem in hosts.Problems) session.Tell(problem);
        foreach (var one in wanted.Select(static w => w.Build).Distinct()) StubDeclarations.Write(session.Results, session.Id, one, [.. app.Stubs.Select(static s => s.Name)]);
        if (app.Stubs.Count == 0)
        {
            session.Tell($"{app.Host.App} got no stub, so none of its properties is proven: {app.WhyNoStub}.");
            return;
        }

        HashSet<string> ids = [with(StringComparer.Ordinal), .. wanted.Select(static w => w.Id)];
        var yields = hosts.Gather(ids, limit);
        HashSet<(Guid Build, string Id)> bare = [];
        if (app.Hooks.Outside.Count > 0) bare = [.. wanted.Where(w => yields.Exists(y => EndOf(y, w) is not (StubEnd.Rejected or StubEnd.Passed)))];
        if (bare.Count > 0)
        {
            app.Hooks.WithoutOutside = true;
            ids = [with(StringComparer.Ordinal), .. bare.Select(static w => w.Id)];
            var others = hosts.Gather(ids, limit);
            bare.RemoveWhere(w => others.Exists(y => EndOf(y, w) != StubEnd.Rejected));
            foreach (var one in others) Keep(one, bare, limit);
            if (bare.Count > 0)
                session.Tell($"the runs on stubs leave out {string.Join(" and ", app.Hooks.Outside)}, which {StartupHook.HooksVariable} or the app's runtimeconfig.json names, because more properties are proven without it there. "
                    + "It lies outside the build output, so it runs there from a copy and must not change anything outside the run. A property that needs it is not proven.");
        }

        HashSet<(Guid Build, string Id)> rest = [.. wanted.Except(bare)];
        foreach (var one in yields) Keep(one, rest, limit);

        StubEnd EndOf(StubYield one, (Guid Build, string Id) property) =>
            one.Ends.Any(static end => end.Changed is not null) ? StubEnd.Changed : evidence.EndOf(property.Build, property.Id, one.Rows.Where(r => (r.Outcome.Build, r.Outcome.Id) == property).Select(static r => r.Outcome)).End;
    }

    /// <summary>stub 하나에서 거둔 것 가운데 이 property들의 것을 결과 폴더에 적는다. 호스트가 적지 못한 까닭은 여기서 적는다.</summary>
    void Keep(StubYield one, IReadOnlySet<(Guid Build, string Id)> kept, TimeSpan limit)
    {
        if (kept.Count == 0) return;
        if (one.Ends.Select(static end => end.Changed).FirstOrDefault(static file => file is not null) is { } changed)
        {
            foreach (var (of, id) in kept) StubDeclarations.WriteChanged(session.Results, session.Id, of, id, one.Stub, changed);
            return;
        }

        var rows = one.Rows.Where(r => kept.Contains((r.Outcome.Build, r.Outcome.Id)) && !one.Killers.ContainsKey(r.Outcome.Id)).ToList();
        foreach (var log in rows.GroupBy(static r => r.File, static r => r.Line)) Store(log.Key, log);
        HashSet<(Guid Build, string Id)> silent = [.. kept.Except(rows.Select(static r => (r.Outcome.Build, r.Outcome.Id)))];
        foreach (var (of, id) in silent.Where(w => one.Killers.ContainsKey(w.Id)).ToList())
        {
            StubDeclarations.WriteKiller(session.Results, session.Id, of, id, one.Stub, one.Killers[id]);
            silent.Remove((of, id));
        }

        // 시작했다고만 적힌 것은 다 가리지 못한 것이다.
        if (!Blame(one, silent) && (silent.Count > 0 || rows.Exists(static r => r.Outcome.Outcome == "started"))) Explain(one, rows.Count > 0, limit);
    }

    /// <summary>
    /// 픽스처나 초기화가 막혀 시작하지 못한 property에 그 까닭을 결과로 적는다. 막힘 말고 다른 까닭으로 호스트가 죽었을 수 있으면 적지 않는다. 막힌 것이 없으면, 읽으려던 것이 이 실행에 없던 일이
    /// 까닭이다.
    /// </summary>
    bool Blame(StubYield one, HashSet<(Guid Build, string Id)> silent)
    {
        if (silent.Count == 0 || one.Ends.SelectMany(static end => end.Blocks).Where(static b => b.Id is null).OrderByDescending(static b => b.IsStopped).FirstOrDefault() is not { } first) return false;
        // 초기화에서 막힌 예외를 앱이 잡지 않으면 호스트가 그 예외로 죽는다.
        if (one.Ends.Any(static end => !end.IsDone && (end.Code is null || end.Rows.Count > 0 || !end.Output.Any(static line => line.Contains("StubBlockedException", StringComparison.Ordinal))))) return false;
        foreach (var (of, id) in silent) StubDeclarations.WriteBlocked(session.Results, session.Id, of, id, one.Stub, first);
        return true;
    }

    /// <summary>호스트가 다 가리지 못하고 끝났으면 알린다. property 때문이면 리포트가 그 property의 까닭으로 말한다.</summary>
    void Explain(StubYield one, bool hasRows, TimeSpan limit)
    {
        var end = one.Ends[^1];
        var code = end.Code?.ToString(CultureInfo.InvariantCulture);
        if (code is null && !end.IsDone)
        {
            session.Tell(string.Create(CultureInfo.InvariantCulture,
                $"a run on stub \"{one.Stub}\" did not go on for {limit.TotalSeconds:F0} s and was stopped, so the properties that it had not finished are not proven. A product method that never returns the expected value can keep a loop in setup code or in another test running; give the loop its own bound."));
        }
        else if (!hasRows)
        {
            session.Tell($"no property ran on stub \"{one.Stub}\" (the test host exited with {code ?? "no code"}).{HostRun.EndOf(end.Output)}");
        }
        else if (!end.IsDone)
        {
            session.Tell($"the test host of stub \"{one.Stub}\" exited with {code} before Proofmark had judged every property, so the rest is not proven.{HostRun.EndOf(end.Output)}");
        }
    }

    /// <summary>결과 폴더에서 아직 쓰지 않은 번호의 이름으로 적는다. 호스트는 저마다 제 폴더에 쓰므로 앱이 둘이면 이름이 같다.</summary>
    void Store(string name, IEnumerable<byte[]> lines)
    {
        var (stem, tag, _) = ResultFormat.PartsOf(name, ResultFormat.StubResultsSuffix);
        for (var number = 1; ; number++)
        {
            var path = Path.Combine(session.Results, stem + "." + tag + (number == 1 ? "" : "." + number.ToString(CultureInfo.InvariantCulture)) + ResultFormat.StubResultsSuffix);
            try
            {
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                foreach (var line in lines)
                {
                    file.Write(line);
                    file.WriteByte((byte)'\n');
                }

                return;
            }
            catch (IOException) when (File.Exists(path))
            {
                // 다른 앱의 것이다. 다음 번호를 쓴다.
            }
        }
    }

    /// <summary>앱을 준비하거나 호스트를 띄우다 날 수 있는 것. 그 앱의 증명만 없다.</summary>
    static bool IsExpected(Exception error) => error is AggregateException many ? many.Flatten().InnerExceptions.All(IsExpected)
        : error is IOException or UnauthorizedAccessException or System.Security.SecurityException or BadImageFormatException or InvalidOperationException or ArgumentException or OverflowException or IndexOutOfRangeException or JsonException
            or System.ComponentModel.Win32Exception;

    public void Dispose()
    {
        foreach (var key in foreseen.Keys)
            if (foreseen.TryRemove(key, out var task)) task.Value.Hosts.GetAwaiter().GetResult()?.Dispose();
        outside.Dispose();
    }
}
