using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 구현에서 통과한 property를 엔진 stub 위에서 다시 돌린다(#226). 결과는 같은 세션, 같은 빌드(테스트 어셈블리는 바뀌지 않는다)에 "stub"을 적어 남고,
/// 판정은 <see cref="Report"/>가 한다.
/// <list type="bullet">
/// <item>dotnet test를 다시 부르지 않고 테스트 호스트만 다시 띄운다. MSBuild의 평가와 빌드 확인이 stub마다 되풀이되지 않는다. 그래서 Microsoft.Testing.Platform만
/// 지원한다(<see cref="TestRunner"/>).</item>
/// <item>stub 하나에 프로세스 하나다. 한 프로세스에서 제품을 갈아 끼우면 앞의 제품이 남긴 상태(정적 필드, AppContext, 환경 변수, intern한 문자열)가 뒤에 닿아, 거부가
/// stub 때문인지 알 수 없다. 그런 길은 이름으로 다 가려낼 수 없다.</item>
/// <item>한 앱의 stub은 차례로 돈다. 같은 테스트가 동시에 돌면 같은 파일이나 포트를 다투고, 그 때문에 난 단언 실패가 거부로 보인다. 띄우는 시간만 겹친다: 앞 stub이 도는
/// 동안 다음 호스트를 띄워 앱의 코드가 돌기 직전에 세워 두고, 앞 프로세스가 끝나면 풀어 준다(<see cref="StubHost"/>). 서로 다른 앱은 dotnet test가 돌린 만큼 겹쳐 돈다.</item>
/// <item>stub은 출력 폴더의 사본에서 돈다. 사본은 하나를 되돌려 가며 쓰고(<see cref="AppImage"/>), 쓸 수 없으면 호스트마다 새로 만든다. 원래 폴더 옆에 두고 AppContext.BaseDirectory도 사본이다: 거기서 위로 올라가 저장소를 찾는 테스트는 같은 자리를 보고,
/// 테스트가 제 어셈블리 옆에 쓴 것은 원래 폴더와 다음 stub에 닿지 않는다. 모두 복사한다. 하드 링크로 이으면 제자리로 쓴 것이 원본을 바꾸고, 하나씩 잇는 것이
/// 함께 복사하는 것보다 느리기도 했다.</item>
/// <item>stub이 새로 만든 파일은 그 호스트가 끝나면 지운다(<see cref="StubWorkspace"/>). 남기면 다음 명령에서 테스트가 그것을 보고, 판정이 명령의 횟수에 달린다.</item>
/// <item>이 명령의 구현 실행이 쓴 고정 경로(로그, 결과 파일)는 원본을 두고 호스트마다의 폴더로 보낸다(<see cref="RestInShadow"/>).</item>
/// <item>격리할 수 없는 곳(임시 폴더, 저장소, 고정된 경로)은 가린다. 테스트가 앞 실행이 남긴 것을 보았으면 그 프로세스의 실패는 거부가 아니다(<see cref="DiskProbe"/>, 엔진의
/// DiskTrace). 앞 실행에는 구현 실행도 든다.</item>
/// <item>그 때문에 다른 property까지 가리지 못하면, 흔적을 본 property를 빼고 다시 돌린다(<see cref="Again"/>).</item>
/// <item>구현에서 통과한 property만, 그것을 부르는 테스트만 돌린다(<see cref="Filter"/>). 그래도 결과가 없는 property가 있으면 거르지 않고 다시 돌린다.</item>
/// </list>
/// 호스트를 띄우지 못하거나 결과가 없으면 거부가 줄어들 뿐이다.
/// stub은 틀린 값을 돌려주므로, 바깥 상태를 바꾸는 호출은 닿기 전에 막는다(엔진의 OutsideGuard). 감쌀 수 없는 어셈블리가 있으면 그 앱의 stub은 돌리지 않는다.
/// .NET이나 테스트 프레임워크가 스스로 하는 일처럼 감싼 호출을 거치지 않는 것은 막지도 가리지도 못한다.
/// </summary>
internal sealed class StubRuns(string session, string results, string workspace, string? project, IReadOnlyCollection<string> left, IReadOnlyList<string> testArgs, TimeSpan implementation, TextWriter stderr) : IDisposable
{
    /// <summary>
    /// stub 실행 한 번의 시간 한도: 이 세션의 dotnet test가 걸린 시간의 배수이고 적어도 <see cref="LeastLimit"/>. stub은 제품의 반복을 끝나지 않게 할 수 있다(늘 false를
    /// 돌려주는 IsDone). 두 값 모두 가설이다. 한도에 걸리는 정상 실행이 보이면 다시 본다.
    /// </summary>
    const int LimitFactor = 3;
    static readonly TimeSpan LeastLimit = TimeSpan.FromMinutes(1);

    /// <summary>
    /// 흔적을 본 property를 빼고 다시 돌리는 횟수의 한도. 한 번이면 끝나는 것이 보통이고, 정적 필드에 담은 흔적을 여럿이 나눠 쓰면 뺀 자리를 다른 것이 이어받아 되풀이된다.
    /// 되풀이할 때마다 호스트 하나가 더 들고, 마지막에만 stub의 수만큼 더 든다. 가설이다. 한도에 걸려 떨어지는 맞는 property가 보이면 다시 본다.
    /// </summary>
    const int MostRounds = 5;

    /// <summary>다른 프로그램이 쓰는 중이라 허락한 폴더를 베끼지 못했을 때 모두 몇 번 해 보는가. 잠깐 쓰고 마는 프로그램을 넘기려는 것이고, 가설이다.</summary>
    const int MostCopies = 3;

    /// <summary>읽지 못한 결과 파일을 기다리는 한도. 엔진은 이름을 빈 파일로 잡고 곧 내용을 바꿔 넣으므로 보통 한 번 더 읽으면 된다. 그 사이에 죽은 호스트의 빈 파일은 끝내 읽히지 않는다. 가설이다.</summary>
    static readonly TimeSpan UnreadLimit = TimeSpan.FromSeconds(10);

    /// <summary>필터 식의 최대 길이. Windows의 명령줄 한도(32767자)에 다른 인자의 자리를 넉넉히 남긴다. 넘으면 거르지 않는다.</summary>
    const int LongestFilter = 16_000;

    readonly Lock gate = new();
    readonly Lock reading = new();
    readonly ReadResults read = new(results);
    readonly Dictionary<string, Stopwatch> unread = [with(StringComparer.Ordinal)];
    TimeSpan making, starting, running;
    int runs;

    /// <summary>시제품(#268): 구현 실행이 끝나기 전에 미리 만들어 세워 둔 것. 판정에 쓸 것은 하나도 담지 않는다.</summary>
    sealed record Early(App App, IReadOnlyList<(string File, byte[] Image)> Product, IReadOnlyList<EngineStub> Stubs, string? Filter, Dictionary<string, (long, DateTime)> Stamps, AppImage? Second, (Seat Seat, StubHost Host)? Twin, IReadOnlyList<(Seat Seat, Job Job, HostRun Run, string Into)> Lights, bool Gated = false)
    {
        /// <summary>같은 자리에 호스트를 다시 띄운다. 돌리지 않을 것과, 하나씩 돌릴지를 준다.</summary>
        public Func<Seat, Job, HashSet<string>, bool, int, (Seat Seat, Job Job, HostRun Run, string Into)>? Again { get; init; }

        /// <summary>한 번에 하나만 띄울 때, 앞 호스트가 끝난 뒤에 띄울 다음 stub.</summary>
        public Func<(Seat Seat, Job Job, HostRun Run, string Into)?>? Next { get; set; }

        /// <summary>둘째 stub의 사본을 놓는다.</summary>
        public Action? Leave { get; init; }

        /// <summary>메모리가 모자라 거두었다.</summary>
        public bool Short { get; set; }

        /// <summary>구현 실행이 끝났다.</summary>
        public ManualResetEventSlim Opened { get; } = new();
    }

    readonly ConcurrentDictionary<(string Folder, string App), Task<Early?>> foreseen = [];
    int apps;

    /// <summary>메모리가 모자랐던 앱. stub을 하나씩 돌린다.</summary>
    readonly ConcurrentDictionary<(string Folder, string App), byte> tight = [];

    /// <summary>메모리를 보는 간격. 가설이다.</summary>
    static readonly TimeSpan Glance = TimeSpan.FromMilliseconds(200);

    /// <summary>사용자의 테스트가 도는 동안, 남은 메모리가 도는 호스트 가운데 가장 큰 것보다 작아지면 stub 호스트를 거둔다. 문 안쪽에 있던 것이라 언제 거두어도 바깥에 남는 것이 없다.</summary>
    static void WatchMemory(TestHost host, Early early)
    {
        using var original = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(host.Process)).FirstOrDefault(p => Math.Abs(p.StartTime.ToUniversalTime().Ticks - host.Started) < TimeSpan.TicksPerSecond);
        while (!early.Opened.Wait(Glance))
        {
            var largest = early.Lights.Max(static l => l.Run.Host.Size);
            try
            {
                original?.Refresh();
                largest = Math.Max(largest, original?.PeakWorkingSet64 ?? 0);
            }
            catch (InvalidOperationException)
            {
                // 끝났다.
            }

            if (Neighbours.Free() >= largest) continue;
            early.Short = true;
            foreach (var (_, _, run, _) in early.Lights) run.Host.Stop();
            return;
        }
    }

    /// <summary>사용자가 쓴 코드가 프로세스를 세는 앱인가. 읽지 못하면 그렇다고 본다.</summary>
    static bool SeesNeighbours(TestHost host)
    {
        try
        {
            return ProductAssemblies.Projects(Path.Combine(host.Folder, host.App + ".deps.json")).Select(static file => Path.GetFileNameWithoutExtension(file) + ".dll").Append(host.App + ".dll").Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(file => Path.Combine(host.Folder, file)).Where(File.Exists).Any(static file => Neighbours.Counted(File.ReadAllBytes(file)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or JsonException)
        {
            return true;
        }
    }

    static readonly bool Foresees = Environment.GetEnvironmentVariable("PM_EARLY") == "1";

    /// <summary>시제품: 때를 적는다. 1601년부터의 100ns가 아니라 이 프로세스가 시작한 뒤의 초다.</summary>
    internal void Mark(string at)
    {
        if (Environment.GetEnvironmentVariable("PM_MARK") != "1") return;
        lock (gate) stderr.Write(string.Create(CultureInfo.InvariantCulture, $"proofmark: PMMARK {DateTime.UtcNow.Ticks} {Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks} {at}\n"));
    }

    public void Took(TimeSpan took) => implementation = took;

    /// <summary>시제품(성능): 구현이 도는 동안 stub의 property까지 돌린다. 바깥에 닿을 수 있는 앱에는 쓰지 않아야 한다(아직 가리지 않는다).</summary>
    static readonly bool Goes = Environment.GetEnvironmentVariable("PM_GO") == "1";
    readonly ConcurrentDictionary<StubHost, HostRun> ahead = [];
    readonly ConcurrentDictionary<App, byte> closed = [with(ReferenceEqualityComparer.Instance)];
    bool opened;

    /// <summary>시제품: 닫힌 property는 가벼운 호스트에서 구현과 함께 돌린다.</summary>
    static readonly bool Closes = Environment.GetEnvironmentVariable("PM_CLOSED") == "1";

    /// <summary>시제품: 앱을 통째로 띄운 호스트를 구현과 함께 돌린다. 제 것이 아닌 데에 처음 닿을 때만 구현이 끝나기를 기다린다(엔진의 Turn).</summary>
    static readonly bool Gates = Environment.GetEnvironmentVariable("PM_GATE") == "1";

    static List<(string Id, string? Reason, string Kinds, int Token)> ClosedOf(TestHost host)
    {
        HashSet<string> products = [with(StringComparer.OrdinalIgnoreCase), .. ProductAssemblies.Of(host.Folder, host.App).Select(p => Path.GetFileNameWithoutExtension(p.File))];
        using var code = new ClosedCode(host.Folder, host.App, products);
        var all = code.Properties(host.App);
        return Environment.GetEnvironmentVariable("PM_NOKINDS") == "1" ? [.. all.Select(static p => p with { Kinds = "TL" })] : all;
    }

    /// <summary>시제품: 첫 실행을 답만 틀린 제품으로 한다(엔진의 BodySwitch.Faces).</summary>
    static readonly bool Faces = Environment.GetEnvironmentVariable("PM_FACES") == "1";

    static List<string> FacesOf(TestHost host)
    {
        HashSet<string> products = [with(StringComparer.OrdinalIgnoreCase), .. ProductAssemblies.Of(host.Folder, host.App).Select(p => Path.GetFileNameWithoutExtension(p.File))];
        using var code = new ClosedCode(host.Folder, host.App, products);
        return code.Faces(host.App);
    }

    /// <summary>
    /// 가벼운 호스트의 결과를 거둔다. 두 stub에서 모두 거부한 property의 줄만 결과 폴더로 옮기고, 남은 property를 돌려준다. 나머지의 결과는 쓰지 않는다: 온전한 호스트로 처음부터 본다.
    /// </summary>
    HashSet<(Guid Build, string Id)> Settle(App app, Early early, IReadOnlyList<EngineStub> stubs, HashSet<(Guid Build, string Id)> wanted)
    {
        if (early.Lights.Count != stubs.Count) return wanted;
        HashSet<(Guid Build, string Id)> settled = [.. wanted];
        var sound = true;
        // 구현 실행이 모두 끝났다. 함께 넘긴다.
        foreach (var (_, _, run, _) in early.Lights)
        {
            run.Host.Priority(ProcessPriorityClass.Normal);
            run.Host.Go(1);
        }

        Mark("gate open");
        if (Only)
        {
            Keep(app, Gather(app, early, wanted), wanted);
            return [];
        }

        foreach (var (seat, job, run, into) in early.Lights)
        {
            // 서로 보이는 것(포트, 이름 있는 뮤텍스)은 한 번에 한 호스트만 쓴다. 앞 호스트가 끝나야 다음 것에 연다.
            run.Host.Go(2);
            var ended = run.End(Limit);
            Mark("light " + job.Stub);
            if (AppImage.ChangedCode(seat.Folder, ContentOf(app, job), seat.Lock) is not null) sound = false;
            if (Environment.GetEnvironmentVariable("PM_SHOW") == "1") lock (gate) foreach (var line in run.Host.Output) stderr.Write("proofmark: PMOUT " + job.Stub + " " + line + "\n");
            if (early.Gated)
            {
                Finish(app, job, wanted, run, ended);
                var (own, wrong, _) = Report.Load(into, session);
                if (wrong.Count > 0) sound = false;
                if (Environment.GetEnvironmentVariable("PM_SHOW") == "1") lock (gate) foreach (var w in wanted) stderr.Write($"proofmark: PMEND {job.Stub} {w.Id} {own.EndIn(w.Build, w.Id, job.Stub)} blocks {BlocksOf(app, w).Count} sound {sound} {ended}\n");
                settled.RemoveWhere(w => !IsFinal(own.EndIn(w.Build, w.Id, job.Stub), BlocksOf(app, w)));
                continue;
            }

            var blocks = Finish(app, job, wanted, run, ended);
            // 닫힌 코드가 바깥에 닿으려 했다. 가리는 검사가 틀렸다는 뜻이므로 하나도 믿지 않는다.
            if (blocks.Count > 0 || app.Seeds.Count > 0)
            {
                sound = false;
                lock (gate) stderr.Write($"proofmark: PMOPEN {job.Stub} {(blocks.Count > 0 ? blocks[0].What : app.Seeds.First())}\n");
            }

            var (evidence, problems, _) = Report.Load(into, session);
            if (problems.Count > 0) sound = false;
            settled.RemoveWhere(w => evidence.EndIn(w.Build, w.Id, job.Stub).End != StubEnd.Rejected);
        }

        app.Forget();
        if (early.Gated)
        {
            app.Shadows?.Dispose();
            app.Shadows = null;
        }

        if (!sound || settled.Count == 0) return wanted;
        HashSet<string> ids = [with(StringComparer.Ordinal), .. settled.Select(w => w.Id)];
        lock (gate) stderr.Write("proofmark: PMSETTLED " + string.Join(' ', ids.Order(StringComparer.Ordinal)) + "\n");
        foreach (var (_, _, _, into) in early.Lights)
            foreach (var log in Directory.EnumerateFiles(into, "*" + ResultFormat.StubResultsSuffix))
                File.WriteAllLines(Path.Combine(results, Path.GetFileName(log)), File.ReadLines(log).Where(line => { using var row = JsonDocument.Parse(line); return ids.Contains(row.RootElement.GetProperty("id").GetString()!); }));
        return [.. wanted.Except(settled)];
    }

    /// <summary>stub 하나의 호스트가 낸 것.</summary>
    sealed record Yield(Job Job, List<(string File, string Line)> Rows, List<StubBlock> Blocks, int? Ended, IReadOnlyList<string> Output, string? Changed, Evidence Own);

    /// <summary>문을 열고, stub마다 호스트가 끝나기를 기다려 낸 것을 모은다. 도중에 죽은 호스트는 까닭을 가려 다시 띄운다.</summary>
    List<Yield> Gather(App app, Early early, HashSet<(Guid Build, string Id)> wanted)
    {
        List<Yield> yields = [];
        early.Opened.Set();
        Queue<(Seat Seat, Job Job, HostRun Run, string Into)> left = [with(early.Lights)];
        foreach (var (_, _, run, _) in early.Lights)
        {
            run.Host.Priority(ProcessPriorityClass.Normal);
            run.Host.Go(1);
        }

        while (left.TryDequeue(out var first))
        {
            var (seat, job, run, into) = first;
            HashSet<string> without = [with(StringComparer.Ordinal)];
            var single = false;
            run.Host.Go(2);
            var ended = run.End(Limit);
            // 도중에 죽었다. 그때 돌던 것이 하나면 그것이 까닭이고, 여럿이면 하나씩 돌려 가린다. 나머지는 처음부터 다시 돈다.
            for (var again = 1; again <= MostDeaths && LivesOf(seat) is (false, var suspects); again++)
            {
                lock (gate) stderr.Write($"proofmark: PMDIED {job.Stub} {ended?.ToString(CultureInfo.InvariantCulture) ?? "limit"} while {string.Join(' ', suspects)}{(single ? " (single)" : "")}\n");
                if (suspects.Count == 0) break;
                if (suspects.Count == 1 || single) without.UnionWith(suspects);
                else single = true;
                Finish(app, job, [], run, ended);
                (seat, job, run, into) = early.Again!(first.Seat, first.Job, without, single, again);
                run.Host.Go(1);
                run.Host.Go(2);
                ended = run.End(Limit);
            }

            Mark("light " + job.Stub);
            if (Environment.GetEnvironmentVariable("PM_SHOW") == "1") lock (gate) foreach (var line in run.Host.Output) stderr.Write("proofmark: PMOUT " + job.Stub + " " + line + "\n");
            if (ended is not (0 or 2 or 8)) lock (gate) stderr.Write($"proofmark: PMDIED {job.Stub} {ended}\n");
            var output = run.Host.Output;
            var blocks = Finish(app, job, wanted, run, ended);
            yields.Add(new(job, [.. Directory.EnumerateFiles(into, "*" + ResultFormat.StubResultsSuffix).SelectMany(static log => File.ReadLines(log).Select(line => (Path.GetFileName(log), line)))], blocks, ended, output,
                seat.Changed ?? AppImage.ChangedCode(seat.Folder, ContentOf(app, job), seat.Lock), Report.Load(into, session).Evidence));
            var next = early.Next;
            early.Next = null;
            if (next?.Invoke() is not { } more) continue;
            more.Run.Host.Priority(ProcessPriorityClass.Normal);
            more.Run.Host.Go(1);
            left.Enqueue(more);
        }

        app.Shadows?.Dispose();
        app.Shadows = null;
        return yields;
    }

    /// <summary>결과 폴더에서 아직 쓰지 않은 번호의 이름으로 적는다. 호스트는 저마다 제 폴더에 쓰므로 앱이 둘이면 이름이 같다.</summary>
    void Store(string name, string[] lines)
    {
        var (stem, tag, _) = ResultFormat.PartsOf(name, ResultFormat.StubResultsSuffix);
        for (var number = 1;; number++)
        {
            var path = Path.Combine(results, stem + "." + tag + (number == 1 ? "" : "." + number.ToString(CultureInfo.InvariantCulture)) + ResultFormat.StubResultsSuffix);
            try
            {
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                file.Write(System.Text.Encoding.UTF8.GetBytes(string.Concat(lines.Select(static line => line + "\n"))));
                return;
            }
            catch (IOException) when (File.Exists(path))
            {
                // 다른 앱의 것이다. 다음 번호를 쓴다.
            }
        }
    }

    /// <summary>모은 것 가운데 이 property들의 것을 결과 폴더에 적는다.</summary>
    void Keep(App app, IReadOnlyList<Yield> yields, HashSet<(Guid Build, string Id)> kept)
    {
        if (kept.Count == 0) return;
        HashSet<string> ids = [with(StringComparer.Ordinal), .. kept.Select(w => w.Id)];
        foreach (var one in yields)
        {
            if (one.Changed is { } file)
                foreach (var (build, id) in kept) StubDeclarations.WriteChanged(results, session, build, id, one.Job.Stub, one.Job.Round, file);
            foreach (var log in one.Rows.GroupBy(static r => r.File, static r => r.Line))
            {
                Store(log.Key, [.. log.Where(line =>
                {
                    using var row = JsonDocument.Parse(line);
                    return ids.Contains(row.RootElement.GetProperty("id").GetString()!);
                })]);
            }

            Blame(app, one.Job, kept, one.Blocks, one.Ended, one.Output);
        }

        lock (gate) stderr.Write("proofmark: PMSETTLED " + string.Join(' ', ids.Order(StringComparer.Ordinal)) + "\n");
    }

    /// <summary>
    /// 새 방식의 한 앱. 미리 세우지 못했으면 지금 세운다. 출력 폴더 밖의 시작 훅은 사본에서 돌지 못하거나 바깥에 닿으려 해서 앱 전체의 증명을 막을 수 있다. 그래서 단언에 닿지 못한 것이 있으면 그 훅을 빼고
    /// 한 번 더 돌고, 거기서 증명된 것은 그것을 쓴다. 어느 쪽이든 같은 조건에서 켬과 끔을 견준 것이다.
    /// </summary>
    void RunWhole(TestHost host, string prefix, HashSet<(Guid Build, string Id)> wanted)
    {
        var early = Take(host);
        if (early is null && !StubHost.CanPark(host))
        {
            lock (gate) stderr.Write($"proofmark: PMCANNOT {host.App}\n");
            return;
        }

        early ??= Start(host, prefix, late: true, alone: tight.ContainsKey((host.Folder, host.App)))!;
        try
        {
            foreach (var build in wanted.Select(w => w.Build).Distinct()) StubDeclarations.Write(results, session, build, [.. early.Stubs.Select(s => s.Name)]);
            if (early.Stubs.Count == 0) return;
            var yields = Gather(early.App, early, wanted);
            HashSet<(Guid Build, string Id)> poor = early.App.Hooks.Outside.Count == 0 ? [] : [.. wanted.Where(w => yields.Exists(y => y.Own.EndIn(w.Build, w.Id, y.Job.Stub).End is not (StubEnd.Rejected or StubEnd.Passed)))];
            if (poor.Count > 0)
            {
                Drop(early);
                var bare = Start(host, prefix + "w", late: true, bare: true, alone: tight.ContainsKey((host.Folder, host.App)))!;
                try
                {
                    var others = Gather(bare.App, bare, wanted);
                    poor.RemoveWhere(w => others.Exists(y => y.Own.EndIn(w.Build, w.Id, y.Job.Stub).End != StubEnd.Rejected));
                    if (poor.Count > 0)
                        lock (gate)
                            stderr.Write($"proofmark: PMHOOKS without {string.Join(" and ", bare.App.Hooks.Outside)}: {string.Join(' ', poor.Select(w => w.Id))}\n");
                    Keep(bare.App, others, poor);
                }
                finally
                {
                    Drop(bare);
                }
            }

            Keep(early.App, yields, [.. wanted.Except(poor)]);
        }
        finally
        {
            Drop(early);
        }
    }

    /// <summary>시제품: 한 방향 스위치가 가리지 못한 것도 끝으로 삼는다. 느린 길이 무엇을 더 증명하는지 재는 데 쓴다.</summary>
    static readonly bool Finals = Environment.GetEnvironmentVariable("PM_FINAL") == "1";

    /// <summary>
    /// 새 프로세스에서 다시 돌려도 달라지지 않는 끝인가. 테스트가 스스로 던진 예외와, 사본이나 허락으로 풀리지 않는 막힘이 그렇다. 엔진이 가리지 못한 것(PM.*)은 새 프로세스에서 가려 본다.
    /// </summary>
    static bool IsFinal((StubEnd End, string? Exception, string? Leftover) end, List<StubBlock> blocks) => end.End switch
    {
        StubEnd.Rejected or StubEnd.Passed => blocks.Count == 0,
        StubEnd.Threw => blocks.Count == 0 && (Finals || end.Exception?.StartsWith("PM.", StringComparison.Ordinal) != true),
        StubEnd.Blocked => blocks.Count > 0 && blocks.TrueForAll(static b => b is { Shadow: null, Allowed: false }),
        _ => false,
    };

    string AheadOf(Seat seat) => Path.Combine(workspace, seat.Name + ".ahead");

    void Open()
    {
        if (opened) return;
        opened = true;
        StubWorkspace.Create(workspace, project);
        File.WriteAllLines(LeftBefore, left.Order(StringComparer.Ordinal).Select(path => "\"" + JsonEncodedText.Encode(path) + "\""));
    }

    /// <summary>
    /// 구현 호스트가 섰다고 알렸다. 빌드는 끝났으므로 사본을 만들고 stub 호스트를 앱의 코드가 돌기 직전까지 띄워 둔다. 구현이 끝난 뒤 같은 것인지 다시 보고(<see cref="Take"/>), 아니면 버린다.
    /// </summary>
    public void Foresee(string name, TestHost host)
    {
        Mark("host");
        if (Environment.GetEnvironmentVariable("PM_MARK") == "1")
            _ = Task.Run(() =>
            {
                try
                {
                    foreach (var one in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(host.Process)).Where(p => p.StartTime.ToUniversalTime().Ticks == host.Started)) one.WaitForExit();
                    Mark("hostend");
                }
                catch (Exception)
                {
                }
            });
        if (!Foresees || host.IsVsTest || host.StubRunFormat != ResultFormat.StubRunFormat) return;
        if (Cached)
        {
            keys.GetOrAdd((host.Folder, host.App), _ => Task.Run(() => KeyOf(host)));
            return;
        }

        // 이름은 여기서 정한다. 나란히 서는 앱 둘이 같은 이름을 쓰면 서로의 결과를 덮는다.
        var prefix = Interlocked.Increment(ref apps).ToString(CultureInfo.InvariantCulture) + "e";
        foreseen.GetOrAdd((host.Folder, host.App), _ => Task.Run(() =>
        {
            try
            {
                var early = Start(host, prefix, late: false);
                if (early is not null) new Thread(() => WatchMemory(host, early)) { IsBackground = true, Name = "Proofmark memory" }.Start();
                return early;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException or OverflowException or IndexOutOfRangeException or System.ComponentModel.Win32Exception or AggregateException)
            {
                lock (gate) stderr.Write($"proofmark: PMLATE {error.GetType().Name} {error.Message.ReplaceLineEndings(" ")}\n");
                return null;
            }
        }));
    }

    /// <summary>한 stub에서 호스트를 다시 띄우는 수. 가설이다.</summary>
    const int MostDeaths = 6;

    /// <summary>그 호스트가 일을 마쳤는가, 아니면 무엇을 돌다 죽었는가(엔진의 Alive).</summary>
    (bool Finished, HashSet<string> Running) LivesOf(Seat seat)
    {
        var bytes = File.Exists(Path.Combine(workspace, seat.Name + ".running")) ? File.ReadAllBytes(Path.Combine(workspace, seat.Name + ".running")) : [];
        HashSet<string> running = [with(StringComparer.Ordinal)];
        for (var at = 1024; at < bytes.Length; at += 1024)
            if (bytes[at] == 1) running.Add(System.Text.Encoding.UTF8.GetString(bytes.AsSpan(at + 1, 1023)).TrimEnd('\0'));
        return (bytes is [2, ..], running);
    }

    /// <summary>시제품: 옛 길을 쓰지 않는다. 미리 세우지 못한 앱도 같은 호스트를 사용자의 테스트가 끝난 뒤에 세운다.</summary>
    static readonly bool Only = Environment.GetEnvironmentVariable("PM_ONLY") == "1";

    /// <summary>
    /// stub마다 앱을 통째로 띄운 호스트를 세운다. <paramref name="late"/>면 구현 실행이 끝난 뒤이므로, 구현과 함께 돌 수 없는 까닭(출력 폴더 밖에서 불러온 어셈블리, 감싸지 않은 프레임워크, 도중에 바뀐 폴더)은
    /// 상관없다.
    /// </summary>
    Early? Start(TestHost host, string prefix, bool late, bool bare = false, bool alone = false)
    {
            AppImage? second = null;
            App? app = null;
            Shadowed? shadows = null;
            try
            {
                if (!StubHost.CanPark(host)) return null;
                // 허락한 폴더는 구현이 쓰기 전에 베껴야 한다. 그래서 이것이 먼저다.
                var gated = Gates && (late || (FrameworksOf(host) is { Count: > 0 } frameworks && frameworks.All(static name => name == "Microsoft.NETCore.App" || (name == AspNetCore && WebServer.IsKnown)))) && Snapshot(host, prefix, late, out shadows);
                Mark("snapshot " + gated);
                var stamps = Stamps(host.Folder);
                var closing = Closes || gated ? Task.Run(() => ClosedOf(host)) : Task.FromResult<List<(string Id, string? Reason, string Kinds, int Token)>>([]);
                var facing = Faces && gated ? Task.Run(() => FacesOf(host)) : Task.FromResult<List<string>>([]);
                var (made, product, stubs) = Prepare(host, prefix);
                app = made;
                app.Hooks.WithoutOutside = bare;
                if (!late && (app.Image is null || stubs.Count == 0 || app.Hooks.Outside.Count > 0)) throw new InvalidOperationException();
                Mark("prepared");
                gated &= late || (app.Loads.Sent.Count == 0 && stubs.Count <= 2 && !ReadsUnseen(app) && !SeesNeighbours(host));
                if (Only && !gated) throw new InvalidOperationException("Not beside the user's tests.");
                if (gated) app.Shadows = shadows;
                else shadows?.Dispose();
                var filter = Filter(host);
                List<Job> jobs = [.. stubs.Select(s => new Job(s.Name, 0, [.. s.Assemblies.Select(a => a.Image)], []))];
                var all = closing.GetAwaiter().GetResult();
                HashSet<(Guid, string)> light = gated ? [(Guid.Empty, "*")] : [.. all.Where(p => p.Reason is null).Select(p => (Guid.Empty, p.Id))];
                Mark($"closed {light.Count} of {all.Count} jobs {jobs.Count} par {Environment.GetEnvironmentVariable("PM_PAR")} gated {gated}");
                var full = !gated && (light.Count == 0 || light.Count < all.Count);
                // 켬을 되풀이한 뒤 끔으로 넘어가는 자리는 stub마다 다르다.
                var flip = System.Security.Cryptography.RandomNumberGenerator.GetInt32(1 << 20);
                ConcurrentQueue<(Seat, Job, HostRun, string)> lights = [];
                if (light.Count > 0) lock (gate) Open();
                if (stubs.Count == 0) return new Early(app, product, stubs, filter, stamps, null, null, [], gated);
                (Seat, StubHost)? twin = null;
                (Seat, Job, HostRun, string) Light(Seat seat, Job job, HashSet<string>? without = null, bool single = false, int again = 0)
                {
                    var mine = seat with { Name = seat.Name + "l" + (again == 0 ? "" : again.ToString(CultureInfo.InvariantCulture)) };
                    var info = Info(made, mine.Folder, filter);
                    if (single) info.Environment["PM_SINGLE"] = "1";
                    if (without is { Count: > 0 }) File.WriteAllLines(Path.Combine(workspace, mine.Name + ".without"), without.Order(StringComparer.Ordinal));
                    info.Environment[gated ? "PM_DEFER" : "PM_LIGHT"] = "1";
                    if (Faces && gated)
                    {
                        info.Environment["PM_FACE"] = "1";
                        File.WriteAllLines(Path.Combine(workspace, mine.Name + ".faces"), facing.GetAwaiter().GetResult());
                    }

                    info.Environment["PM_FLIP"] = (flip + jobs.IndexOf(job)).ToString(CultureInfo.InvariantCulture);
                    File.WriteAllLines(Path.Combine(workspace, mine.Name + ".kinds"), all.Where(p => gated || p.Reason is null).Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Kinds} {p.Token} {p.Id}")));
                    if (!gated) info.Environment["DOTNET_GCHeapHardLimitPercent"] = "19";
                    var waiting = StubHost.Park(info, mine.Holders);
                    var one = gated ? job with { Allow = made.Allowed != "\n" } : job;
                    (Seat, Job, HostRun, string) stood = (mine, one, Begin(made, mine, one, light, info, waiting, AheadOf(mine)), AheadOf(mine));
                    if (again == 0) lights.Enqueue(stood);
                    return stood;
                }

                (Seat, Job, HostRun, string)? Other()
                {
                    if (AppImage.Open(host.Folder, "image2") is not { } image) return late ? Light(InCopy(made, jobs[1]), jobs[1]) : null;
                    second = image;
                    image.Sync(ContentOf(made, jobs[1]), StartOf(made));
                    var seat = new Seat(image.Folder, NameOf(made, 0) + "t", 0, image.Holders, image.Lock);
                    if (full) twin = (seat, StubHost.Park(Info(made, seat.Folder, filter), seat.Holders));
                    return light.Count > 0 ? Light(seat, jobs[1]) : null;
                }

                var pairs = Environment.GetEnvironmentVariable("PM_PAR") == "1" && (gated || made.Allowed == "\n") && jobs.Count == 2;
                var other = Task.Run(() =>
                {
                    if (pairs && !alone) Other();
                });
                app.Image?.Sync(ContentOf(app, jobs[0]), StartOf(app));
                var own = app.Image is null ? InCopy(app, jobs[0]) : InImage(app);
                if (light.Count > 0) Light(own, jobs[0]);
                if (full) app.Ready = (own, StubHost.Park(Info(app, own.Folder, filter), own.Holders));
                other.GetAwaiter().GetResult();
                Mark("early");
                return new Early(app, product, stubs, filter, stamps, second, twin, [.. lights], gated)
                {
                    Again = (seat, job, without, single, again) =>
                    {
                        // 죽은 호스트가 제 폴더에 쓴 것을 지운다.
                        if (seat.Holders is not null) (seat.Folder == app.Image?.Folder ? app.Image : second)!.Sync(ContentOf(app, job), StartOf(app));
                        else seat = InCopy(app, job);
                        return Light(seat, job, without, single, again);
                    },
                    Next = pairs && alone ? Other : null,
                    Leave = () => second?.Dispose(),
                };
            }
            catch
            {
                shadows?.Dispose();
                Close(app);
                second?.Dispose();
                throw;
            }
    }

    /// <summary>시제품(C): 거부의 증거를 다시 쓴다면 볼 열쇠. 이득만 잰다: 증거를 저장하거나 쓰지 않으므로 아무것도 증명하지 않는다.</summary>
    static readonly bool Cached = Environment.GetEnvironmentVariable("PM_CACHED") == "1";
    readonly ConcurrentDictionary<(string Folder, string App), Task<string>> keys = [];

    static string KeyOf(TestHost host)
    {
        var clock = Stopwatch.StartNew();
        var product = ProductAssemblies.Of(host.Folder, host.App);
        HashSet<string> own = [with(AppImage.Names), .. product.SelectMany(p => (string[])[p.File, Path.ChangeExtension(p.File, ".pdb")])];
        var lines = Directory.EnumerateFiles(host.Folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(host.Folder, f)).Where(f => !own.Contains(f) && !f.StartsWith(AppImage.Results, StringComparison.Ordinal))
            .AsParallel().Select(f => f + " " + Convert.ToHexString(AppImage.PartOf(new(Path.Combine(host.Folder, f)), null).Hash))
            .Concat(product.AsParallel().Select(p => p.File + " " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(new Shape(p.Image).Text()))))).ToList();
        lines.Sort(StringComparer.Ordinal);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join('\n', lines))))[..16] + $" {lines.Count} files {clock.ElapsedMilliseconds} ms";
    }

    static Dictionary<string, (long, DateTime)> Stamps(string folder) =>
        new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).ToDictionary(f => f.FullName, f => (f.Length, f.LastWriteTimeUtc), StringComparer.Ordinal);

    /// <summary>미리 만든 것을 쓸 수 있으면 돌려준다. 실행에 쓰이는 파일이 하나라도 달라졌거나 구현이 바깥의 어셈블리를 불러왔으면 버린다. 자료 파일만 달라졌으면 그것만 다시 읽는다.</summary>
    Early? Take(TestHost host)
    {
        if (!foreseen.TryRemove((host.Folder, host.App), out var task) || task.GetAwaiter().GetResult() is not { } early) return null;
        early.Opened.Set();
        if (early.Short)
        {
            tight.TryAdd((host.Folder, host.App), 0);
            lock (gate) stderr.Write($"proofmark: PMLATE short of memory\n");
            Drop(early);
            return null;
        }

        var now = Stamps(host.Folder);
        var changed = now.Where(f => !early.Stamps.TryGetValue(f.Key, out var was) || was != f.Value).Select(f => f.Key).Concat(early.Stamps.Keys.Where(f => !now.ContainsKey(f))).ToList();
        if (host.Loaded.Count > 0 || early.App.Host.Started != host.Started || !early.App.Host.Arguments.SequenceEqual(host.Arguments) || Filter(host) != early.Filter || changed.Exists(AppImage.IsCode))
        {
            lock (gate) stderr.Write($"proofmark: PMLATE {changed.Find(AppImage.IsCode)}\n");
            Drop(early);
            return null;
        }

        if (changed.Count > 0) early.App.Common = PlainOf(early.App).With(early.App.Rest.Select(file => KeyValuePair.Create(file.Name, AppImage.PartOf(new(file.From), file.Image))));
        return early;
    }

    void Drop(Early early)
    {
        foreach (var (_, _, run, _) in early.Lights) run.Dispose();
        early.Twin?.Host.Dispose();
        early.Leave?.Invoke();
        early.App.Shadows?.Dispose();
        early.App.Shadows = null;
        if (!closed.TryAdd(early.App, 0)) return;
        Close(early.App);
    }

    /// <summary>
    /// 허락한 폴더마다, 구현이 바꾸기 전의 내용을 베껴 둔다. 구현의 호스트가 시작한 뒤에 바뀐 것이 있으면 무엇을 베꼈는지 모르므로 거짓이고, 그러면 구현이 끝난 뒤에 처음부터 본다.
    /// </summary>
    bool Snapshot(TestHost host, string prefix, bool late, out Shadowed? shadows)
    {
        shadows = null;
        List<string> folders = [.. AllowedIn(host).Split('\n')[1].Split(';', StringSplitOptions.RemoveEmptyEntries)];
        if (folders.Count == 0) return true;
        lock (gate) Open();
        folders = [.. folders.Select(FolderCopy.Real)];
        // 구현 실행이 만들 폴더다. 없는 채로 시작한다.
        var there = folders.Where(Directory.Exists).ToList();
        shadows = new(locks: false, folders, Path.Combine(workspace, prefix + ".masters"), static _ => { });
        shadows.Add(folders);
        if (late || (folders.All(shadows.Covers) && !there.Exists(f => IsWritten(f, host.Started)))) return true;
        shadows.Dispose();
        shadows = null;
        return false;
    }

    void Close(App? app)
    {
        app?.Ready?.Host.Dispose();
        Task.WhenAll(app?.Copying ?? Task.CompletedTask).ContinueWith(static _ => { }, TaskScheduler.Default).Wait();
        Task.WaitAll(app?.Deleting ?? []);
        foreach (var held in app?.Locks.Values ?? []) held.Dispose();
        for (var i = 0; i <= app?.Copies; i++) FolderCopy.Delete(CopyOf(app, i));
        app?.Image?.Tidy();
        app?.Image?.Dispose();
    }

    public void Dispose()
    {
        foreach (var key in foreseen.Keys)
            if (foreseen.TryRemove(key, out var task) && task.GetAwaiter().GetResult() is { } early) Drop(early);
    }

    /// <summary>stub을 만들고, 적고, 돌린다. 단계마다 걸린 시간을 표준 오류에 한 줄로 알린다.</summary>
    public void Run(IReadOnlyList<TestHost> hosts)
    {
        Mark("run");
        var (evidence, problems, _) = Load();
        if (problems.Count > 0) return;
        // 러너는 테스트를 돌리기 전에 보지만, 그때 알지 못한 것이 있으면 여기서 뺀다. stub이 없는 빌드는 증명되지 않는다.
        foreach (var app in hosts.Where(h => h.IsVsTest)) stderr.Write($"proofmark: {app.App} {TestRunner.Unsupported}\n");
        foreach (var app in hosts.Where(h => !h.IsVsTest && h.StubRunFormat != ResultFormat.StubRunFormat))
            stderr.Write($"proofmark: {app.App} uses a version of the Proofmark package that this proofmark tool cannot run on stubs, so none of its properties is proven. Update the package and the tool to the same version.\n");
        List<(TestHost Host, HashSet<(Guid Build, string Id)> Wanted)> targets = [.. hosts.Where(h => !h.IsVsTest && h.StubRunFormat == ResultFormat.StubRunFormat).Select(h => (h, evidence.PassedIn(h.Runs.Keys))).Where(t => t.Item2.Count > 0)];
        if (targets.Count == 0) return;

        lock (gate) Open();
        var clock = Stopwatch.StartNew();
        Parallel.ForEach(targets.Index(), new ParallelOptions { MaxDegreeOfParallelism = Degree() }, target =>
            RunApp(target.Item.Host, target.Index.ToString(CultureInfo.InvariantCulture), target.Item.Wanted));
        stderr.Write(string.Create(CultureInfo.InvariantCulture,
            $"proofmark: dotnet test took {implementation.TotalSeconds:F1} s; {runs} {(runs == 1 ? "run" : "runs")} on engine stubs took {clock.Elapsed.TotalSeconds:F1} s (summed over runs: making stubs {making.TotalSeconds:F1} s, starting test hosts {starting.TotalSeconds:F1} s, running properties {running.TotalSeconds:F1} s).\n"));
    }

    /// <summary>
    /// 지금까지의 증거. 무엇을 더 돌릴지 정하는 데에만 쓴다. 여러 앱이 함께 부르므로 하나씩 읽는다. 다른 앱의 호스트가 쓰는 중인 파일은 읽히지 않을 수 있다. 그것은 돌릴 것을 줄일 까닭이
    /// 아니므로 읽힐 때까지 기다린다. <see cref="UnreadLimit"/>이 지나면 알리고, 읽은 것만으로 정한다(Whole이 거짓). 마지막 판정은 모두 새로 읽고, 그때도 읽지 못하면 판정하지 않는다.
    /// </summary>
    (Evidence Evidence, List<string> Problems, bool Whole) Load()
    {
        lock (reading)
            while (true)
            {
                var (evidence, problems, _) = Report.Load(results, session, read);
                var wait = false;
                foreach (var (name, problem) in read.Unread)
                {
                    if (!unread.TryGetValue(name, out var since)) unread[name] = since = Stopwatch.StartNew();
                    if (!since.IsRunning) continue;
                    if (since.Elapsed < UnreadLimit)
                    {
                        wait = true;
                        continue;
                    }

                    since.Stop();
                    lock (gate)
                        stderr.Write(string.Create(CultureInfo.InvariantCulture, $"proofmark: {problem.TrimEnd('.')}. Proofmark waited {UnreadLimit.TotalSeconds:F0} s and goes on without this file, so a property can be not proven only because of that. If one is, run proofmark test again.\n"));
                }

                if (!wait) return (evidence, problems, read.Unread.Count == 0);
                Thread.Sleep(25);
            }
    }

    /// <summary>함께 돌릴 앱의 수. dotnet test와 같다: --max-parallel-test-modules나 프로세서의 수.</summary>
    int Degree() =>
        int.TryParse(ValueOf("--max-parallel-test-modules"), NumberStyles.None, CultureInfo.InvariantCulture, out var given) && given > 0 ? given : Environment.ProcessorCount;

    /// <summary>호스트 하나가 돌 것: 결과에 적을 이름과 번호, 사본에 놓을 제품 이미지(제품과 같은 순서), 돌릴 property.</summary>
    sealed record Job(string Stub, int Round, IReadOnlyList<byte[]> Images, HashSet<(Guid Build, string Id)> Wanted, bool Allow = false, bool Once = false);

    /// <summary>호스트 하나가 돈 조건. 이것과 제품의 본문이 결과를 정한다.</summary>
    sealed record Condition(HashSet<(Guid Build, string Id)> Wanted, string? Filter, bool InImage)
    {
        public bool Is(Condition other) => Filter == other.Filter && InImage == other.InImage && Wanted.SetEquals(other.Wanted);
    }

    /// <summary>앱 하나의 사본들. <paramref name="Others"/>는 제품 말고 감쌀 어셈블리의, 출력 폴더에서 본 경로다.</summary>
    sealed record App(TestHost Host, string Prefix, IReadOnlyList<string> Product, IReadOnlySet<string> Others)
    {
        /// <summary>감쌀 수 있는 어셈블리(제품이 아닌 사용자의 것과 패키지)의 이미지. stub마다 같으므로 한 번만 읽고 감싼다.</summary>
        public IReadOnlyList<(string Name, string From, byte[] Image)> Rest { get; set; } = [];

        public Definitions Definitions => field ??= new([Host.Folder, .. Definitions.Shared]);

        /// <summary>호스트들이 차례로 쓰는 사본. 없으면 호스트마다 새로 만든다.</summary>
        public AppImage? Image { get; set; }

        /// <summary>제품 말고 사본에 있어야 할 것.</summary>
        public AppImage.Content? Common { get; set; }

        /// <summary>새 사본마다 열어 둔 파일들.</summary>
        public ConcurrentDictionary<int, CodeLock> Locks { get; } = [];

        /// <summary>stub마다 감싼 제품.</summary>
        public ConcurrentDictionary<string, KeyValuePair<string, AppImage.Part>[]> Wrapped { get; } = [with(StringComparer.Ordinal)];

        /// <summary>stub을 만드는 동안 미리 시작한 첫 사본의 복사. 쓰면 비운다.</summary>
        public Task? Copying { get; set; }

        /// <summary>만들기 시작한 사본의 수. 사본의 번호는 0부터 이어진다.</summary>
        public int Copies { get; set; }

        public List<Task> Deleting { get; } = [];

        /// <summary>드라이버의 어셈블리가 맡은 일. 감쌀 때 쓴다.</summary>
        public IReadOnlyDictionary<string, DriverPart> Drivers { get; init; } = System.Collections.Frozen.FrozenDictionary<string, DriverPart>.Empty;

        /// <summary>앱이 스스로 정한 시작 훅.</summary>
        public required AppHooks Hooks { get; init; }

        /// <summary>
        /// 처음 실행에서 견주어야 할 조건들: 함께 돌린 property, 필터, 남겨 두는 사본인가. stub 실행의 조건 가운데 바꾸지 않은 제품으로 돌려 보지 않은 것이 있으면, 거기서 난 실패가 그 조건 때문인지 알 수 없다.
        /// </summary>
        public List<(Condition Condition, HashSet<(Guid Build, string Id)> Ran)> Judged { get; } = [];

        /// <summary>바꾸지 않은 제품으로 돌려 본 조건과, 거기서 정말 돈 property.</summary>
        public List<(Condition Condition, HashSet<(Guid Build, string Id)> Ran)> Compared { get; } = [];

        /// <summary>처음 실행에서 견주는 실행의 번호. 훅을 바꿔 가며 보았으면 고른 것의 번호다.</summary>
        public int Control { get; set; }

        /// <summary>출력 폴더 밖에서 불러오는 어셈블리.</summary>
        public OutsideAssemblies Loads { get; set; } = new();

        /// <summary>stub이 바꿔도 된다고 테스트 프로젝트가 적은 곳(#236). 엔진에 넘길 두 줄: 호스트들, 폴더들.</summary>
        public string Allowed { get; init; } = "\n";

        /// <summary>property마다 막힌 일. 픽스처나 초기화에서 막혀 시작하지 못한 것도 여기 든다.</summary>
        public Dictionary<(Guid Build, string Id), List<StubBlock>> Blocks { get; } = [];

        /// <summary>property마다, 마지막으로 돈 실행의 픽스처나 초기화에서 막힌 일. 거기서 예외를 삼키면 property는 돌지만 결과가 거부가 되지 못한다.</summary>
        public Dictionary<(Guid Build, string Id), List<StubBlock>> Setup { get; } = [];

        /// <summary>호스트마다의 폴더로 보내면 풀릴 경로들. 처음 실행과 바꾸지 않은 제품의 실행에서 나온다.</summary>
        public HashSet<string> Seeds { get; } = [with(StringComparer.Ordinal)];

        /// <summary>테스트가 본 흔적의 경로와, 링크를 푼 <see cref="Seeds"/>의 것.</summary>
        public Dictionary<string, string> Seen { get; } = [with(StringComparer.Ordinal)];

        /// <summary>지금 보내는 것. 보내는 단계가 아니면 null이다.</summary>
        public Shadowed? Shadows { get; set; }

        /// <summary>마지막으로 돈 바꾸지 않은 제품이 정말 닿은 것. stub에는 이것만 보낸다: 틀린 값이 고른 다른 파일은 막는다.</summary>
        /// <summary>시제품(#268): 바꾸지 않은 제품 없이 stub만 도는 라운드다.</summary>
        public bool Bare { get; set; }

        public HashSet<string> Used { get; } = [with(StringComparer.Ordinal)];

        /// <summary>실행마다 새 시드로 도는 property(<see cref="PropertyOptions.Explore"/>)가 구현 실행에서 쓴 시드. 견주는 실행과 stub도 같은 사례를 돌아야 실패가 본문 때문이다.</summary>
        public Dictionary<string, IReadOnlyList<string>> Drawn { get; } = [with(StringComparer.Ordinal)];

        /// <summary>앱이 도는 공유 프레임워크.</summary>
        public IReadOnlyList<string> Frameworks { get; init; } = [];

        public int Round { get; set; }

        /// <summary>미리 세워 둔 첫 호스트. 한 번 쓴다.</summary>
        public (Seat Seat, StubHost Host)? Ready { get; set; }

        public Early? Early { get; set; }

        /// <summary>테스트 프로젝트가 허락한 서버(#236)에서 막혔다. 다시 돌릴 때는 거기를 연다: 엔진이 호스트마다 DB를 복제한다.</summary>
        public bool Opens { get; set; }

        /// <summary>만들었고 아직 지웠다고 듣지 못한 복제본.</summary>
        public HashSet<string> Clones { get; } = [with(StringComparer.Ordinal)];

        /// <summary>훅을 바꿔 다시 돌리기 전에, 그 앞의 실행에서 모은 것을 버린다.</summary>
        public bool Plain { get; set; }

        public void Forget()
        {
            Blocks.Clear();
            Setup.Clear();
            Seeds.Clear();
            Seen.Clear();
            Used.Clear();
            Compared.Clear();
            Opens = false;
        }

        public bool Covers(string? path) => path is not null && Shadows?.Covers(path) == true;
    }

    (App App, IReadOnlyList<(string File, byte[] Image)> Product, IReadOnlyList<EngineStub> Stubs) Prepare(TestHost host, string prefix)
    {
            DeleteAbandoned(host.Folder);
        var product = ProductAssemblies.Of(host.Folder, host.App);
        var (tools, drivers) = TestTools.In(host.Folder, host.App);
        App app = new(host, prefix, [.. product.Select(p => p.File)], Others(host, [.. product.Select(p => p.File)], tools)) { Allowed = AllowedIn(host), Drivers = drivers, Frameworks = FrameworksOf(host), Hooks = AppHooks.Of(host) };
        var (made, first) = (app, CopyOf(app, 0));
        app.Image = StubHost.CanPark(host) ? AppImage.Open(host.Folder) : null;
        var plain = Task.Run(() => PlainOf(made));
        if (app.Image is null) app.Copying = Task.Run(() => Copy(made, first));
        made.Loads = OutsideAssemblies.Of(host, product, made.Hooks, tools, image => DiskProbe.Wrap(image, web: made.Frameworks.Contains(AspNetCore), definitions: made.Definitions));
        var wrapping = Task.Run(() => Wrapped(made));
        var stubs = EngineStubs.Of([.. product.Select(p => p.Image), .. app.Loads.Builds]);
        app.Rest = wrapping.GetAwaiter().GetResult();
        app.Common = plain.GetAwaiter().GetResult().With(app.Rest.AsParallel().Select(file => KeyValuePair.Create(file.Name, AppImage.PartOf(new(file.From), file.Image))));
        return (app, [.. product.Select(p => (p.File, p.Image))], stubs);
    }

    void RunApp(TestHost host, string prefix, HashSet<(Guid Build, string Id)> wanted)
    {
        App? app = null;
        Early? early = null;
        try
        {
            var clock = Stopwatch.StartNew();
            if (Cached)
            {
                var key = keys.TryGetValue((host.Folder, host.App), out var known) ? known.GetAwaiter().GetResult() : KeyOf(host);
                lock (gate) stderr.Write($"proofmark: PMKEY {key}\n");
                return;
            }

            if (Only)
            {
                RunWhole(host, prefix, wanted);
                return;
            }

            early = Take(host);
            var (made, product, stubs) = early is not null ? (early.App, early.Product, early.Stubs) : Prepare(host, prefix);
            app = made;
            app.Early = early;
            foreach (var build in wanted.Select(w => w.Build).Distinct()) StubDeclarations.Write(results, session, build, [.. stubs.Select(s => s.Name)]);
            Add(ref making, clock.Elapsed);
            if (stubs.Count == 0) return;
            if (early?.Lights.Count > 0)
            {
                wanted = Settle(app, early, stubs, wanted);
                Mark($"settled, {wanted.Count} left");
                if (wanted.Count == 0) return;
            }

            var own = Load().Evidence;
            foreach (var id in wanted.Select(w => w.Id).Distinct(StringComparer.Ordinal))
                if (own.SeedsOf(id) is { Count: > 0 } drawn) app.Drawn[id] = drawn;
            var filter = Filter(host);
            List<byte[]> original = [.. product.Select(p => p.Image), .. app.Loads.Builds];
            outside.EnterReadLock();
            try
            {
                if (InCopies(app, original, stubs, wanted, filter)) return;
                First(app, original, stubs, wanted, ref filter);
                Rest(app, original, stubs, wanted, filter);
            }
            finally
            {
                outside.ExitReadLock();
            }

            if (app.Seeds.Count == 0) return;
            var locks = ReadsUnseen(app);
            if (locks) outside.EnterWriteLock();
            else outside.EnterReadLock();
            try
            {
                RestInShadow(app, original, stubs, wanted, filter, locks);
            }
            finally
            {
                if (locks) outside.ExitWriteLock();
                else outside.ExitReadLock();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException or OverflowException
            or IndexOutOfRangeException or System.ComponentModel.Win32Exception or AggregateException)
        {
            var cause = error is AggregateException many ? many.Flatten().InnerExceptions[0] : error;
            var remedy = cause is IOException or UnauthorizedAccessException ? " If another program holds the file, close that program. If access is denied, let your account read the file. Then run proofmark test again." : "";
            lock (gate) stderr.Write($"proofmark: a run on engine stubs could not be prepared, so its properties are not proven: {cause.Message}{remedy}\n");
        }
        finally
        {
            early?.Twin?.Host.Dispose();
            early?.Second?.Dispose();
            Close(app);
        }
    }

    /// <summary>
    /// 구현 실행이 허락한 폴더에 썼으면 처음 실행(<see cref="First"/>)은 거기서 막혀 버려진다. 그래서 그 폴더의 사본을 주는 다시 돌리기(<see cref="Again"/>)부터 한다. 세는 규칙은 같다.
    /// 모두 가렸으면 참이다. 다시 돌리기는 호스트가 죽거나 필터가 테스트를 놓쳐도 이어 돌리지 않으므로, 결과 없는 것이 남으면 모은 것을 버리고 처음 실행부터 한다. 원본을 잠가야 하는
    /// 앱과, 훅을 골라야 하는 앱도 처음 실행부터 한다.
    /// </summary>
    bool InCopies(App app, IReadOnlyList<byte[]> original, IReadOnlyList<EngineStub> stubs, HashSet<(Guid Build, string Id)> wanted, string? filter)
    {
        if (app.Hooks.Outside.Count > 0) return false;
        List<string> written = [.. app.Allowed.Split('\n')[1].Split(';', StringSplitOptions.RemoveEmptyEntries).Where(folder => IsWritten(folder, app.Host.Started)).Select(FolderCopy.Real)];
        if (written.Count == 0 || ReadsUnseen(app)) return false;
        app.Seeds.UnionWith(written);
        using (app.Shadows = NewShadows(app, locks: false)) Again(app, original, stubs, wanted, filter, all: true);
        app.Shadows = null;
        var (evidence, problems, _) = Load();
        if (problems.Count > 0 || !wanted.Any(w => stubs.Any(s => evidence.EndIn(w.Build, w.Id, s.Name).End == StubEnd.NoResult)))
        {
            app.Seeds.Clear();
            return true;
        }

        app.Forget();
        return false;
    }

    /// <summary>그 시각(UTC의 Ticks) 뒤에 폴더나 그 안의 것이 바뀌었는가. 지운 것은 그것이 있던 폴더의 시각으로 안다. 볼 수 없으면 아니라고 본다: 그러면 처음 실행부터 한다.</summary>
    static bool IsWritten(string folder, long since)
    {
        try
        {
            return new DirectoryInfo(folder) is { Exists: true } root && (root.LastWriteTimeUtc.Ticks >= since || root.EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false })
                .Any(entry => entry.LastWriteTimeUtc.Ticks >= since));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>
    /// 바꾸지 않은 제품(<see cref="ResultFormat.Original"/>)을 stub과 같은 조건에서 먼저 돌리고, stub마다 돌린다. 제품의 본문만 다를 때에만 실패가 거부의 증거다. stub 실행은 사본에서, 몇 가지
    /// 환경 변수를 바꿔 돌므로 구현 실행만으로는 모른다. 거기서 통과하지 못한 property도 stub에서 함께 돌린다: 빼면 조건이 달라진다.
    /// </summary>
    void First(App app, IReadOnlyList<byte[]> original, IReadOnlyList<EngineStub> stubs, HashSet<(Guid Build, string Id)> wanted, ref string? filter)
    {
        var settled = false;
        try
        {
            List<Job> jobs = [.. stubs.Select(s => new Job(s.Name, 0, [.. s.Assemblies.Select(a => a.Image)], wanted))];
            if (app.Hooks.Outside.Count > 0) app.Control = ChooseHooks(app, original, wanted, ref filter);
            if (app.Control == 0 && Environment.GetEnvironmentVariable("PM_NOORIG") != "1") jobs.Insert(0, new(ResultFormat.Original, 0, original, wanted));
            if (app.Control == 0 && Abreast(app, jobs, filter))
            {
            }
            else if (app.Control == 0 || AnyComparable()) RunJobs(app, jobs, ref filter, goesOn: job => job.Stub != ResultFormat.Original || AnyComparable());
            if (Processes(app, original, stubs, wanted, ref filter) || Environment.GetEnvironmentVariable("PM_NOORIG") == "1")
            {
                settled = true;
                app.Judged.Clear();
                return;
            }

            // 필터가 테스트를 놓쳤거나 한 property가 호스트를 죽였으면 stub이 다른 조건에서 다시 돌았다.
            foreach (var (condition, _) in app.Judged.Where(j => j.Ran.Count > 0).ToList())
            {
                if (app.Compared.Exists(c => c.Condition.Is(condition))) continue;
                if (!condition.InImage && app.Image is not null) GiveUp(app);
                var given = condition.Filter;
                RunJobs(app, [new(ResultFormat.Original, app.Control, original, condition.Wanted, Once: true)], ref given);
            }

            settled = true;
        }
        finally
        {
            // stub에서 돈 조건에서 견주지 못한 것을 적는다. 적지 않으면 견줄 일이 없던 것으로 읽힌다.
            IEnumerable<(Guid Build, string Id)> missed = settled ? app.Judged.SelectMany(j => j.Ran.Where(ran => !app.Compared.Exists(c => c.Condition.Is(j.Condition) && c.Ran.Contains(ran)))) : wanted;
            foreach (var (build, id) in missed.Distinct()) StubDeclarations.WriteMissing(results, session, build, id, ResultFormat.Original, app.Control);
        }

        bool AnyComparable() => Load() is var (evidence, problems, whole) && problems.Count == 0 && (!whole || wanted.Any(w => evidence.IsComparable(w.Build, w.Id)));
    }

    /// <summary>
    /// 시제품(#268): stub마다의 호스트를 나란히 돌린다. 테스트 프로젝트가 바깥을 하나도 허락하지 않은 앱만이다: 엔진이 바깥을 바꾸는 일을 모두 막으므로 두 호스트가 함께 쓰는 자리가 없다.
    /// 사본은 저마다다. 하나씩 돌 때와 같은 것을 적고, 모은 것은 끝난 뒤 합친다.
    /// </summary>
    bool Abreast(App app, List<Job> jobs, string? filter)
    {
        if (Environment.GetEnvironmentVariable("PM_PAR") != "1" || jobs.Count != 2 || app.Image is null || app.Allowed != "\n" || app.Loads.Sent.Count > 0) return false;
        if ((app.Early?.Second ?? AppImage.Open(app.Host.Folder, "image2")) is not { } second) return false;
        HashSet<string> before = [with(StringComparer.Ordinal), .. Directory.Exists(results) ? Directory.EnumerateFiles(results) : []];
        App twin = new(app.Host, app.Prefix + "t", app.Product, app.Others) { Rest = app.Rest, Image = second, Common = app.Common, Loads = app.Loads, Drivers = app.Drivers, Hooks = app.Hooks, Allowed = app.Allowed, Frameworks = app.Frameworks, Control = app.Control, Ready = app.Early?.Twin };
        app.Early = null;
        foreach (var (id, seeds) in app.Drawn) twin.Drawn[id] = seeds;
        try
        {
            Parallel.Invoke(() => { var own = filter; RunJobs(app, [jobs[0]], ref own); }, () => { var own = filter; RunJobs(twin, [jobs[1]], ref own); });
        }
        finally
        {
            Task.WaitAll(twin.Deleting);
            foreach (var held in twin.Locks.Values) held.Dispose();
            for (var i = 0; i <= twin.Copies; i++) FolderCopy.Delete(CopyOf(twin, i));
            twin.Image?.Tidy();
            twin.Image?.Dispose();
        }

        if (Environment.GetEnvironmentVariable("PM_NOTOUCH") != "1" && ((string[])[app.Prefix, twin.Prefix]).SelectMany(prefix => Directory.EnumerateFiles(workspace, prefix + "-*.touch")).ToList() is { Count: > 0 } touched)
        {
            lock (gate) stderr.Write($"proofmark: PMSERIAL {touched.Count} {File.ReadLines(touched[0]).First()}\n");
            foreach (var file in touched) File.Delete(file);
            var builds = jobs[0].Wanted.Select(w => w.Build.ToString("D")).Distinct().ToList();
            foreach (var file in Directory.EnumerateFiles(results).Where(file => !before.Contains(file) && file.EndsWith(ResultFormat.StubResultsSuffix, StringComparison.Ordinal)).ToList())
                if (File.ReadAllText(file) is var text && (text.Length == 0 || builds.Exists(text.Contains)))
                {
                    File.Delete(file);
                    lock (reading) read.Forget(Path.GetFileName(file));
                }

            var control = app.Control;
            app.Forget();
            app.Judged.Clear();
            app.Control = control;
            return false;
        }

        app.Judged.AddRange(twin.Judged);
        foreach (var (property, blocks) in twin.Blocks) Blocked(app, property).AddRange(blocks);
        foreach (var (property, blocks) in twin.Setup) app.Setup[property] = blocks;
        app.Seeds.UnionWith(twin.Seeds);
        app.Clones.UnionWith(twin.Clones);
        foreach (var (path, real) in twin.Seen) app.Seen[path] = real;
        return true;
    }

    /// <summary>시제품(#268): 사례 단위로 갈리지 않은 것만 프로세스 단위로 갈라 본다.</summary>
    bool Processes(App app, IReadOnlyList<byte[]> original, IReadOnlyList<EngineStub> stubs, HashSet<(Guid Build, string Id)> wanted, ref string? filter)
    {
        var k = int.TryParse(Environment.GetEnvironmentVariable("PM_PROC"), out var given) ? given : 0;
        if (k == 0) return false;
        var evidence = Load().Evidence;
        HashSet<(Guid Build, string Id)> rest = [.. wanted.Where(w => Environment.GetEnvironmentVariable("PM_ALL") == "1" || stubs.Any(s => evidence.EndIn(w.Build, w.Id, s.Name) is var end && (end.Exception is "PM.FailsOnBoth" or "PM.Busy" or "PM.FailsDifferently" || end.End == StubEnd.NoResult || (end.End == StubEnd.Blocked && evidence.Trial(w.Build, w.Id, ResultFormat.Original, 0) == 'P'))))];
        lock (gate) stderr.Write($"proofmark: PMREST {rest.Count} of {wanted.Count}\n");
        if (rest.Count == 0) return false;
        var clock = Stopwatch.StartNew();
        // k는 호스트의 수다. 끔과 stub이 저마다 한 번 이상 나오는 순서를 모두 같은 확률로 뽑는다.
        List<Job> kinds = [new(ResultFormat.Original, 0, original, rest), .. stubs.Select(s => new Job(s.Name, 0, [.. s.Assemblies.Select(a => a.Image)], rest))];
        Job[] order;
        do order = [.. Enumerable.Range(0, Math.Max(k, kinds.Count)).Select(_ => kinds[System.Security.Cryptography.RandomNumberGenerator.GetInt32(kinds.Count)])];
        while (kinds.Any(kind => !order.Contains(kind)));
        for (var i = 0; i < order.Length; i++) order[i] = order[i] with { Round = 1000 + i };
        app.Plain = true;
        // 순서와 목록은 미리 정한 대로다. 남은 property가 모두 어긋났을 때만 일찍 끝낸다.
        RunJobs(app, order, ref filter, goesOn: job =>
        {
            var now = Load().Evidence;
            return Environment.GetEnvironmentVariable("PM_FULL") == "1" || rest.Any(w => order.TakeWhile(j => j.Round <= job.Round).GroupBy(j => j.Stub).All(g => g.All(j => now.Trial(w.Build, w.Id, j.Stub, j.Round) == (g.Key == ResultFormat.Original ? 'P' : 'A'))));
        });
        app.Plain = false;
        evidence = Load().Evidence;
        lock (gate)
        {
            stderr.Write(string.Create(CultureInfo.InvariantCulture, $"proofmark: PMTIME {clock.Elapsed.TotalSeconds:F1}\n"));
            foreach (var (build, id) in rest) stderr.Write($"proofmark: PMROW {id} " + string.Join(' ', order.Select(j => j.Stub[..1] + evidence.Trial(build, id, j.Stub, j.Round))) + "\n");
        }

        return true;
    }

    /// <summary>
    /// 출력 폴더 밖의 훅을 두고 바꾸지 않은 제품을 돌려 본다. 모두 통과하지 못하면 훅을 빼고도 돌려 보고, 그쪽이 더 많이 통과하면 훅 없이 돌린다. 이 명령의 끝까지 고른 대로 돈다. 견준 결과로 쓸
    /// 실행의 번호를 돌려준다.
    /// </summary>
    int ChooseHooks(App app, IReadOnlyList<byte[]> original, HashSet<(Guid Build, string Id)> wanted, ref string? filter)
    {
        var with = Passed(Evidence.WithHooks, ref filter);
        if (with == wanted.Count) return Evidence.WithHooks;
        app.Hooks.WithoutOutside = true;
        var without = Passed(Evidence.WithoutHooks, ref filter);
        app.Hooks.WithoutOutside = without > with;
        // 견준 결과로는 고른 대로 다시 돌린 것을 쓴다.
        app.Forget();
        if (!app.Hooks.WithoutOutside) return 0;
        lock (gate)
            stderr.Write($"proofmark: the runs on stubs leave out {string.Join(" and ", app.Hooks.Outside)}, which {StartupHook.HooksVariable} or the app's runtimeconfig.json names, because more properties pass without it there. "
                + "It lies outside the build output, so it runs there from a copy and must not change anything outside the run. A property that needs it is not proven.\n");
        return 0;

        int Passed(int round, ref string? filter)
        {
            app.Forget();
            RunJobs(app, [new(ResultFormat.Original, round, original, wanted)], ref filter);
            var (evidence, problems, _) = Load();
            return problems.Count > 0 ? 0 : wanted.Count(w => evidence.PassedTrial(w.Build, w.Id, round) && BlocksOf(app, w).Count == 0);
        }
    }

    /// <summary>
    /// 앞 실행의 흔적을 한 property가 보면 그 프로세스의 뒤 실패는 모두 가리지 못한다(정적 필드로 옮을 수 있다). 막힌 것도 그렇다. 그런 것을 빼고 나머지만 다시 돌려 가린다. 빠진 테스트에
    /// 기대던 property가 그 때문에 실패할 수 있으므로, 본문을 바꾸지 않은 제품(<see cref="ResultFormat.Original"/>)도 같은 property만으로 함께 돌리고, 거기서 흔적 없이 통과한 것만
    /// 센다(<see cref="Evidence"/>). 이 명령의 구현 실행이 쓴 고정 경로 때문이었으면 빼지 않고, 그 경로를 호스트마다의 폴더로 보내 돌린다(<see cref="Shadowed"/>).
    /// 바꾸지 않은 제품이 먼저다. 거기서 새로 뺄 것이나 보낼 것이 나오면 stub은 돌리지 않고 되풀이한다. 새로 나온 것이 없거나 <see cref="MostRounds"/>번이면 멈추고, 그때까지
    /// 가리지 못한 것은 처음 까닭대로 증명되지 않는다.
    /// </summary>
    /// <param name="all">처음 실행 없이 부른다. 그러면 결과가 아직 없는 것도 돌린다.</param>
    void Again(App app, IReadOnlyList<byte[]> original, IReadOnlyList<EngineStub> stubs, HashSet<(Guid Build, string Id)> wanted, string? filter, bool all = false)
    {
        var known = (0, 0, false);
        // 시제품(#268): 처음에는 stub만 돌린다. 견줄 것은 사례마다 끈 실행이다. 가리지 못한 것이 남으면 전처럼 바꾸지 않은 제품부터 다시 한다.
        var bare = Environment.GetEnvironmentVariable("PM_NOORIG") == "1";
        for (var left = MostRounds; left > 0; left--)
        {
            var (evidence, problems, _) = Load();
            if (problems.Count > 0) return;
            app.Shadows?.Add(app.Seeds);
            (int, int, bool) State(Evidence now) => (wanted.Count(w => IsOut(app, now, w)), app.Shadows?.Count ?? 0, app.Opens);
            var state = State(evidence);
            if (state == known) return;
            known = state;
            List<(EngineStub Stub, HashSet<(Guid Build, string Id)> Open)> open =
                [.. stubs.Select(s => (s, wanted.Where(w => IsOpen(evidence.EndIn(w.Build, w.Id, s.Name).End) && !IsOut(app, evidence, w)).ToHashSet())).Where(o => o.Item2.Count > 0)];
            if (open.Count == 0) return;
            // 본문만 달라야 하므로 stub마다 남은 것이 달라도 모두 같은 property를 돌린다.
            HashSet<(Guid Build, string Id)> rest = [.. open.SelectMany(o => o.Open)];
            var narrow = rest.Count == wanted.Count ? filter : Without(app.Host, filter, wanted, rest);
            var round = ++app.Round;
            app.Used.Clear();
            var allow = app.Opens;
            if (bare)
            {
                bare = false;
                app.Bare = true;
                known = (-1, 0, false);
                RunJobs(app, [.. open.Select(o => new Job(o.Stub.Name, round, [.. o.Stub.Assemblies.Select(a => a.Image)], rest, allow))], ref narrow);
                app.Bare = false;
                continue;
            }

            RunJobs(app, [new(ResultFormat.Original, round, original, rest, allow), .. open.Select(o => new Job(o.Stub.Name, round, [.. o.Stub.Assemblies.Select(a => a.Image)], rest, allow))], ref narrow,
                goesOn: _ => app.Shadows?.Has(app.Seeds) != false && (left == 1 || State(Load().Evidence) == known));
        }

        bool IsOpen(StubEnd end) => end is StubEnd.Leftover or StubEnd.Blocked || (all && end == StubEnd.NoResult);
    }

    /// <summary>다시 돌려도 가릴 수 없는 property인가: 흔적을 보거나 막힌 것이 보낼 수 있는 경로 때문이 아니거나, 보냈는데도 그랬다.</summary>
    static bool IsOut(App app, Evidence evidence, (Guid Build, string Id) target) =>
        BlocksOf(app, target).Any(b => !(app.Covers(b.Shadow) || (b.Allowed && app.Opens))) || evidence.LooksOf(target.Build, target.Id).Any(l => l.Round > 0 || !app.Covers(l.Path is { } path ? app.Seen.GetValueOrDefault(path) : null));

    static List<StubBlock> BlocksOf(App app, (Guid Build, string Id) target) => [.. app.Blocks.GetValueOrDefault(target) ?? [], .. app.Setup.GetValueOrDefault(target) ?? []];

    /// <summary>
    /// 처음 실행에서 가리지 못한 것을 다시 돌린다. 보낼 경로가 있으면 <see cref="RestInShadow"/>가 한다. 거기서 원본을 잠그면 다른 앱이 아무것도 돌리지 않을 때만 한다: 다른 앱도 그
    /// 파일을 읽을 수 있다.
    /// </summary>
    void Rest(App app, IReadOnlyList<byte[]> original, IReadOnlyList<EngineStub> stubs, HashSet<(Guid Build, string Id)> wanted, string? filter)
    {
        if (app.Seeds.Count == 0) Again(app, original, stubs, wanted, filter);
    }

    void RestInShadow(App app, IReadOnlyList<byte[]> original, IReadOnlyList<EngineStub> stubs, HashSet<(Guid Build, string Id)> wanted, string? filter, bool locks)
    {
        if (app.Seeds.Count == 0) return;
        using var shadows = app.Shadows = NewShadows(app, locks);
        Again(app, original, stubs, wanted, filter);
    }

    Shadowed NewShadows(App app, bool locks) =>
        new(locks, [.. app.Allowed.Split('\n')[1].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(FolderCopy.Real)], Path.Combine(workspace, app.Prefix + ".masters"),
            text => { lock (gate) stderr.Write("proofmark: " + text + "\n"); });

    /// <summary>앱들의 실행과, 원본을 잠그는 실행을 가른다.</summary>
    readonly ReaderWriterLockSlim outside = new();

    /// <summary>
    /// 감싸지 않은 코드가 언제 파일을 읽는지 알 수 없는 앱인가. .NET 자신의 파일 API와 패키지는 감싸므로 보낸 경로를 따라간다. ASP.NET Core는 폴더와 이름을 안에서 합쳐 읽지만
    /// (설정, 정적 파일) 폴더를 넘기는 호출을 바꾼다(엔진의 StubShadow). 그 밖의 공유 프레임워크(Windows Desktop)는 보지 못하고, XmlUrlResolver는 문서 안에 적힌 파일을
    /// 읽는다. 알아볼 수 없으면 그렇다고 본다.
    /// </summary>
    static bool ReadsUnseen(App app)
    {
        try
        {
            return app.Frameworks.Count == 0 || app.Frameworks.Any(name => name is not ("Microsoft.NETCore.App" or AspNetCore)) || app.Others.Concat(app.Product).Any(name => DiskProbe.ResolvesXml(File.ReadAllBytes(Path.Combine(app.Host.Folder, name))));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return true;
        }
    }

    const string AspNetCore = "Microsoft.AspNetCore.App";

    /// <summary>앱이 도는 공유 프레임워크의 이름. 알아볼 수 없으면 비어 있다.</summary>
    static List<string> FrameworksOf(TestHost host)
    {
        try
        {
            using var config = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(host.Folder, host.App + ".runtimeconfig.json")));
            var options = config.RootElement.GetProperty("runtimeOptions");
            List<JsonElement> frameworks = [];
            if (options.TryGetProperty("framework", out var one)) frameworks.Add(one);
            foreach (var name in (string[])["frameworks", "includedFrameworks"])
                if (options.TryGetProperty(name, out var many)) frameworks.AddRange(many.EnumerateArray());
            return [.. frameworks.Select(f => f.GetProperty("name").GetString() ?? "")];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return [];
        }
    }

    /// <summary>
    /// 호스트마다의 폴더로 보낼 경로들. 원본은 stub이 읽지도 쓰지도 않는다.
    /// <list type="bullet">
    /// <item>이 명령의 구현 실행이 쓴 것은 비우고 시작한다.</item>
    /// <item>테스트 프로젝트가 허락한 폴더는 여기서 한 번 베껴 두고(<see cref="FolderCopy.MakeStable"/>) 호스트마다 그것을 다시 베낀다. 구현과 stub이 늘 같은 내용에서 시작하고, 그 사이 다른
    /// 프로그램이 원본을 바꿔도 달라지지 않는다. 베끼지 못하면 보내지 않고, 그 폴더를 바꾸는 property는 막힌 채로 둔다.</item>
    /// <item>감싸지 않은 ASP.NET Core에 넘기는 폴더(<see cref="Views"/>)는 엔진이 이어 붙인 폴더로 바꾼다.</item>
    /// <item>그래도 감싸지 않은 코드가 구현이 남긴 내용을 언제 읽는지 모르는 앱(<see cref="ReadsUnseen"/>)에서만, 보내는 동안 원본을 아무도 읽지 못하게 열어 둔다. stub이 쓴 것과 달라서 약한
    /// property가 떨어질 수 있다. 다른 프로그램이 거기에 쓰는 것은 Windows에서는 막지 않는다. 다른 운영체제에는 그런 구별이 없어 배타로 연다(.NET끼리만 지키는 flock이다). 열지 못하면(다른
    /// 프로그램이 읽는 중이다) 보내지 않고 막힌 채로 둔다. 이 프로세스가 죽으면 운영체제가 푼다.</item>
    /// </list>
    /// </summary>
    sealed class Shadowed(bool locks, IReadOnlyList<string> allowed, string masters, Action<string> tell) : IDisposable
    {
        readonly Dictionary<string, (string? Source, List<FileStream> Held)> sent = [with(StringComparer.Ordinal)];
        readonly HashSet<string> refused = [with(StringComparer.Ordinal)];

        /// <summary>바꾸지 않은 제품이 감싸지 않은 프레임워크에 넘긴, 보낸 것이 든 폴더.</summary>
        public HashSet<string> Views { get; } = [with(StringComparer.Ordinal)];

        public int Count => sent.Count + Views.Count;

        /// <summary>엔진에 넘길 (경로, 시작할 내용이 있는 곳)들.</summary>
        public IEnumerable<(string Path, string? Source)> Entries => sent.Select(s => (s.Key, s.Value.Source));

        /// <summary>허락한 폴더인가. 여기 내용은 테스트 프로젝트가 읽어도 된다고 적었다.</summary>
        public bool IsAllowed(string path) => allowed.Contains(path, StringComparer.Ordinal);

        /// <summary>모두 이미 정했는가.</summary>
        public bool Has(IEnumerable<string> paths) => paths.All(p => sent.ContainsKey(p) || refused.Contains(p));

        public bool Covers(string path) => sent.Keys.Any(entry => path.StartsWith(entry, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) && (path.Length == entry.Length || path[entry.Length] == Path.DirectorySeparatorChar));

        public void Add(IEnumerable<string> paths)
        {
            // 위의 폴더부터면 그 안의 것은 이미 담겼다.
            foreach (var path in paths.Order(StringComparer.Ordinal).ToList())
            {
                if (sent.ContainsKey(path) || refused.Contains(path)) continue;
                string? source = null;
                if (IsAllowed(path) && Directory.Exists(path))
                {
                    source = Path.Combine(masters, sent.Count.ToString(CultureInfo.InvariantCulture));
                    try
                    {
                        for (var left = MostCopies - 1; ; left--)
                        {
                            try
                            {
                                FolderCopy.MakeStable(path, source);
                                break;
                            }
                            catch (Exception error) when (left > 0 && IsDisk(error))
                            {
                                FolderCopy.Delete(source);
                            }
                        }
                    }
                    catch (Exception error) when ((error is AggregateException many ? many.InnerExceptions[0] : error) is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        tell($"{path} ({ResultFormat.StubFolders}) could not be copied, so no property that changes it is proven: {(error is AggregateException several ? several.InnerExceptions[0] : error).Message}");
                        FolderCopy.Delete(source);
                        refused.Add(path);
                        continue;
                    }
                }

                List<FileStream> open = [];
                try
                {
                    if (locks && !Covers(path))
                    {
                        // 안쪽을 먼저 잠갔으면 풀고 함께 잠근다. 그 사이에 도는 것은 없다.
                        foreach (var inside in sent.Keys.Where(p => p.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.Ordinal))) Release(inside);
                        foreach (var file in Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false }) : File.Exists(path) ? [path] : [])
                            open.Add(new(file, FileMode.Open, FileAccess.Read, OperatingSystem.IsWindows() ? FileShare.Write | FileShare.Delete : FileShare.None, 1));
                    }

                    sent[path] = (source, open);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    foreach (var file in open) file.Dispose();
                    refused.Add(path);
                }
            }
        }

        void Release(string path)
        {
            foreach (var file in sent[path].Held) file.Dispose();
            sent[path].Held.Clear();
        }

        public void Dispose()
        {
            foreach (var path in sent.Keys) Release(path);
            FolderCopy.Delete(masters);
        }
    }

    /// <summary>테스트 프로젝트가 적은 곳. "모두"를 뜻하는 것은 받지 않는다.</summary>
    string AllowedIn(TestHost host)
    {
        var app = Path.Combine(host.Folder, host.App + ".dll");
        List<string> Values(string name) => [.. (ProductAssemblies.Metadata(app, name) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        var (hosts, folders) = (Values(ResultFormat.StubHosts), Values(ResultFormat.StubFolders));
        // 이 컴퓨터의 주소만 적으면 개발에 쓰는 DB와 서비스까지 모두 열린다.
        foreach (var name in hosts.Where(h => h.Trim('[', ']') is var bare && (bare.Equals("localhost", StringComparison.OrdinalIgnoreCase) || (System.Net.IPAddress.TryParse(bare, out var address) && System.Net.IPAddress.IsLoopback(address)))))
            throw new InvalidOperationException($"{ResultFormat.StubHosts} has '{name}' without a port, which is every database and service on this computer. Give the port of the one made for tests, such as localhost:5432.");
        foreach (var name in hosts.Where(h => h.IndexOfAny(['*', '/', '%', ' ']) >= 0 || h.StartsWith("0.0.0.0", StringComparison.Ordinal) || h.StartsWith("[::]", StringComparison.Ordinal) || h == "::"))
            throw new InvalidOperationException($"{ResultFormat.StubHosts} has '{name}'. Give one host, such as localhost:5432.");
        // 구현 실행이 만드는 폴더면 지금은 있다.
        foreach (var folder in folders.Where(f => Path.IsPathFullyQualified(f) && !Directory.Exists(f)))
            lock (gate) stderr.Write($"proofmark: {ResultFormat.StubFolders} names {folder}, and there is no such folder, so it allows nothing. Check the name.\n");
        string[] kept =
        [
            host.Folder, Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
            .. ((Environment.SpecialFolder[])[Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.System]).Select(Environment.GetFolderPath).Where(f => f.Length > 0),
        ];
        foreach (var folder in folders.Where(f => !Path.IsPathFullyQualified(f) || kept.Any(k => Path.GetRelativePath(f, k) is var inside && inside != k && inside.Split(Path.DirectorySeparatorChar)[0] != "..")))
            throw new InvalidOperationException($"{ResultFormat.StubFolders} has '{folder}', which is or holds a folder that other programs use (your home folder, the temporary folder, a system folder) or the build output. Give a folder made for tests.");
        return string.Join(';', hosts) + "\n" + string.Join(';', folders);
    }

    /// <summary>
    /// 뺀 property의 테스트를 부르지 않는 필터. 엔진이 본문을 건너뛰어도 테스트를 부르면 그 클래스의 픽스처가 만들어지고, 거기서 막히면 뺀 뜻이 없다. ID를 스스로 정한 property처럼
    /// 테스트의 이름을 모르는 것은 빼지 못하고, 그러면 다시 막힐 뿐이다. xUnit의 것은 명령줄 인자를 줄마다 하나씩 담는다.
    /// </summary>
    static string? Without(TestHost host, string? filter, HashSet<(Guid Build, string Id)> wanted, HashSet<(Guid Build, string Id)> kept)
    {
        var app = Path.Combine(host.Folder, host.App + ".dll");
        List<string> gone = [.. wanted.Except(kept).Select(w => w.Id).Where(id => id.Contains('.') && id.All(c => char.IsLetterOrDigit(c) || c is '_' or '.')).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (ProductAssemblies.HasXunitConsole(app))
            return string.Join('\n', kept.Select(w => w.Id[(w.Id.LastIndexOf('.') + 1)..]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).SelectMany(name => (string[])["-method", "*." + name]).Concat(gone.SelectMany(id => (string[])["-method-", id])));
        if (gone.Count == 0 || !ProductAssemblies.TakesFilter(app)) return filter;
        var without = string.Join('&', gone.Select(id => "FullyQualifiedName!=" + id));
        without = filter is null ? without : $"({filter})&{without}";
        return without.Length <= LongestFilter ? without : filter;
    }

    /// <summary>
    /// 픽스처나 초기화가 막혀 시작하지 못한 property에 그 까닭을 결과로 적는다. 그러면 까닭이 "막힘"으로 나오고, 다시 돌릴 때 빠져 다른 클래스의 증명을 막지 않는다. 막힘 말고 다른 까닭으로
    /// 호스트가 죽었을 수 있으면 적지 않는다.
    /// </summary>
    void Blame(App app, Job job, HashSet<(Guid Build, string Id)> asked, List<StubBlock> blocks, int? ended, IReadOnlyList<string> output)
    {
        if (blocks.Where(b => b.Id is null).ToList() is not [var first, ..] setup || ended is null) return;
        var (evidence, problems, whole) = Load();
        if (problems.Count > 0 || !whole) return;
        var runsOf = asked.Select(w => (Property: w, Run: evidence.StubRunOf(w.Build, w.Id, job.Stub, job.Round))).ToList();
        var crashed = ended is < 0 or > 127;
        if (runsOf.Any(r => r.Run is { Started: true, Finished: false }) || (crashed && (runsOf.Any(r => r.Run.Started) || !output.Any(line => line.Contains("StubBlockedException", StringComparison.Ordinal))))) return;
        foreach (var (property, run) in runsOf)
        {
            if (run.Started) continue;
            Blocked(app, property).AddRange(setup);
            StubDeclarations.WriteBlocked(results, session, property.Build, property.Id, job.Stub, job.Round, first);
        }
    }

    static List<StubBlock> Blocked(App app, (Guid Build, string Id) property) => app.Blocks.TryGetValue(property, out var blocks) ? blocks : app.Blocks[property] = [];

    /// <summary>호스트 하나가 돌 자리. Name은 그 호스트가 적는 파일의 이름이다. Holders는 <see cref="AppImage.Holders"/>이고 새 사본이면 null이다. Changed는 잠글 때 이미 있어야 할 내용이 아니던 파일이다.</summary>
    sealed record Seat(string Folder, string Name, int Number, string? Holders, CodeLock Lock, string? Changed = null);

    /// <summary>
    /// 차례로 돌린다. 하나가 도는 동안 다음에 쓸 것을 만들고 다음 호스트를 세워 둔다. 끝난 새 사본은 뒤에서 지운다. <paramref name="goesOn"/>은 하나가 끝날 때마다 묻는다.
    /// </summary>
    void RunJobs(App app, IReadOnlyList<Job> jobs, ref string? filter, Func<Job, bool>? goesOn = null)
    {
        var parks = StubHost.CanPark(app.Host);
        var ahead = app.Ready;
        app.Ready = null;
        try
        {
            for (var i = 0; i < jobs.Count; i++)
            {
                var (seat, host) = Ready(app, jobs[i], filter, ahead, parks);
                ahead = null;
                using var parked = host;
                var given = filter;
                filter = RunStub(app, seat, jobs[i], filter, parked, () =>
                {
                    if (!parks || i + 1 >= jobs.Count) return;
                    if (app.Image is not null)
                    {
                        ContentOf(app, jobs[i + 1]);
                        var next = InImage(app);
                        ahead = (next, StubHost.Park(Info(app, next.Folder, given), next.Holders));
                    }
                    else
                    {
                        var next = InCopy(app, jobs[i + 1]);
                        ahead = (next, StubHost.Park(Info(app, next.Folder, given), null));
                    }
                });
                if (seat.Holders is null) Delete(app, seat.Number);
                if (goesOn?.Invoke(jobs[i]) == false) break;
            }
        }
        finally
        {
            if (ahead is var (left, waiting))
            {
                waiting.Dispose();
                if (left.Holders is null) Delete(app, left.Number);
            }
        }
    }

    /// <summary>
    /// 이 stub의 자리를 맞추고, 거기서 호스트를 세운다. 미리 세워 둔 호스트는 앞 호스트가 도는 동안 앱의 설정을 읽었으므로, 그 사이 사본이 바뀌었으면 버리고 다시 세운다. 사본을 맞추지 못하면 새 사본에서 돈다.
    /// </summary>
    (Seat Seat, StubHost? Host) Ready(App app, Job job, string? filter, (Seat Seat, StubHost Host)? ahead, bool parks)
    {
        if (app.Image is { } image)
        {
            var host = ahead?.Host;
            try
            {
                var seat = ahead?.Seat ?? InImage(app);
                var clock = Stopwatch.StartNew();
                var clean = image.Sync(ContentOf(app, job), StartOf(app));
                Add(ref making, clock.Elapsed);
                if (host is not null && clean) return (seat, host);
                host?.Dispose();
                host = StubHost.Park(Info(app, seat.Folder, filter), seat.Holders);
                // 맞춘 뒤 호스트를 띄우는 사이에 다른 프로그램이 바꿀 수 있다.
                if (image.IsIntact()) return (seat, host);
            }
            catch (Exception error) when (IsDisk(error))
            {
            }

            host?.Dispose();
            GiveUp(app);
            ahead = null;
        }

        if (ahead is { } made) return made;
        var own = InCopy(app, job);
        return (own, parks ? StubHost.Park(Info(app, own.Folder, filter), null) : null);
    }

    static DateTime StartOf(App app) => new(app.Host.Started, DateTimeKind.Utc);

    static bool IsDisk(Exception error) => (error is AggregateException many ? many.Flatten().InnerExceptions[0] : error) is IOException or UnauthorizedAccessException;

    static void GiveUp(App app)
    {
        app.Image?.Abandon();
        app.Image = null;
    }

    static Seat InImage(App app) => app.Copies++ is var number ? new(app.Image!.Folder, NameOf(app, number), number, app.Image.Holders, app.Image.Lock) : throw new InvalidOperationException();

    Seat InCopy(App app, Job job)
    {
        var number = app.Copies++;
        MakeAt(app, number, job);
        CodeLock held = app.Locks[number] = new();
        return new(CopyOf(app, number), NameOf(app, number), number, null, held, held.Take(CopyOf(app, number), ContentOf(app, job), StartOf(app)));
    }

    static string NameOf(App app, int number) => string.Create(CultureInfo.InvariantCulture, $"{app.Prefix}-{number}");

    static AppImage.Content ContentOf(App app, Job job) => app.Common!.With(ProductOf(app, job));

    static KeyValuePair<string, AppImage.Part>[] ProductOf(App app, Job job)
    {
        if (!app.Wrapped.TryGetValue(job.Stub, out var product))
            product = app.Wrapped[job.Stub] = [.. Enumerable.Range(0, app.Product.Count).AsParallel().Select(i => KeyValuePair.Create(app.Product[i], AppImage.PartOf(new(Path.Combine(app.Host.Folder, app.Product[i])), Wrap(app, app.Product[i], job.Images[i]))))];
        if (app.Loads.Products.Count > 0 && product.Length == app.Product.Count)
            product = app.Wrapped[job.Stub] = [.. product, .. app.Loads.Products.Select(copy => KeyValuePair.Create(copy.Name, AppImage.PartOf(new(copy.From), copy.Product < app.Product.Count ? product[copy.Product].Value.Bytes : Wrap(app, Path.GetFileName(copy.Name), job.Images[copy.Product]))))];
        return product;
    }

    void MakeAt(App app, int number, Job job)
    {
        var clock = Stopwatch.StartNew();
        var folder = CopyOf(app, number);
        if (number == 0 && app.Copying is { } copying) copying.GetAwaiter().GetResult();
        else Copy(app, folder);
        if (number == 0) app.Copying = null;
        foreach (var name in app.Hooks.Files.Select(f => f.Name).Concat(app.Loads.Sent.Select(s => s.Name))) Directory.CreateDirectory(Path.Combine(folder, Path.GetDirectoryName(name)!));
        Parallel.ForEach(app.Rest, file => File.WriteAllBytes(Path.Combine(folder, file.Name), file.Image));
        foreach (var (name, part) in ProductOf(app, job)) File.WriteAllBytes(Path.Combine(folder, name), part.Bytes!);
        Add(ref making, clock.Elapsed);
    }

    static string CopyOf(App app, int number) => Path.TrimEndingDirectorySeparator(app.Host.Folder) + $"{ResultFormat.CopyMark}{Environment.ProcessId}-{app.Prefix}-{number}";

    /// <summary>사본을 뒤에서 지운다. 원래 폴더의 읽기 전용 표시도 복사되므로, 그것 때문에 못 지우면 풀고 다시 지운다.</summary>
    static void Delete(App app, int number)
    {
        if (app.Locks.TryRemove(number, out var held)) held.Dispose();
        var folder = CopyOf(app, number);
        app.Deleting.Add(Task.Run(() =>
        {
            TestCommand.TryDelete(folder);
            if (Directory.Exists(folder)) FolderCopy.Delete(folder);
        }));
    }

    /// <summary>
    /// 제품 말고 감쌀 어셈블리: 사용자의 것과 패키지의 것. 아래 폴더도 본다. 운영체제마다 다른 구현(runtimes/win/lib의 Microsoft.Data.SqlClient.dll)은 거기 것이 불려 온다.
    /// 네이티브 라이브러리도 .dll이고, 리소스 어셈블리에는 코드가 없다.
    /// </summary>
    static HashSet<string> Others(TestHost host, HashSet<string> product, HashSet<string> tools) =>
        [with(StringComparer.OrdinalIgnoreCase), .. Directory.EnumerateFiles(host.Folder, "*.dll", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(host.Folder, file)).AsParallel()
            .Where(name => !product.Contains(name) && !tools.Contains(name) && !name.EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase) && IsAssembly(Path.Combine(host.Folder, name)))];

    /// <summary>
    /// <see cref="App.Rest"/>. 파일 API가 있는 네임스페이스를 참조하지 않는 것은 메타데이터만 보고 읽은 그대로 둔다. 제품은 stub마다 다르므로 사본을 만들 때 감싼다.
    /// </summary>
    static List<(string Name, string From, byte[] Image)> Wrapped(App app)
    {
        List<(string Name, string From, byte[] Image)> files = [.. app.Others.Select(name => (Name: name, From: Path.Combine(app.Host.Folder, name))).Concat(app.Hooks.Files).AsParallel().Select(f => (f.Name, f.From, Wrap(app, f.Name, File.ReadAllBytes(f.From))))];
        files.AddRange(app.Loads.Files);
        files.AddRange(app.Hooks.Configs.Select(c => (c.Name, Path.Combine(app.Host.Folder, c.Name), c.Bytes)));
        if (app.Frameworks.Contains(AspNetCore)) files.AddRange(WebServer.Of(app.Host));
        return files;
    }

    static readonly ConcurrentDictionary<string, HashSet<string>> Projects = [];

    /// <summary>감싸지 못하면 던진다. 감싸지 못한 코드는 틀린 값을 들고 바깥 상태를 바꿔도 막을 수 없으므로, 그 앱의 stub은 하나도 돌리지 않는다.</summary>
    static byte[] Wrap(App app, string file, byte[] image)
    {
        try
        {
            var wrapped = DiskProbe.Wrap(image, app.Drivers.GetValueOrDefault(file), app.Frameworks.Contains(AspNetCore), app.Definitions);
            if (WebServer.IsEventLog(file)) wrapped = DiskProbe.Quiet(wrapped);
            return Projects.GetOrAdd(app.Host.Folder, static (_, host) => [with(StringComparer.OrdinalIgnoreCase), host.App, .. ProductAssemblies.Projects(Path.Combine(host.Folder, host.App + ".deps.json")).Select(static f => Path.GetFileNameWithoutExtension(f)!)], app.Host)
                .Contains(Path.GetFileNameWithoutExtension(file)) ? StackGuard.Watch(StaticWatch.Watch(DiskProbe.Thaw(wrapped))) : wrapped;
        }
        catch (Exception error) when (error is BadImageFormatException or InvalidOperationException or ArgumentException or OverflowException or IndexOutOfRangeException)
        {
            throw new InvalidOperationException($"Proofmark cannot watch what {file} does outside the tests, and a stub could make it damage data: {error.Message}", error);
        }
    }

    static bool IsAssembly(string file)
    {
        try
        {
            using var pe = new System.Reflection.PortableExecutable.PEReader(File.OpenRead(file));
            return pe.HasMetadata;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    /// <summary>끊긴 실행이 남긴 사본을 지운다. 이름에 든 프로세스가 아직 있으면 그대로 둔다.</summary>
    static void DeleteAbandoned(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(folder);
        var mark = Path.GetFileName(folder) + ResultFormat.CopyMark;
        foreach (var copy in Directory.EnumerateDirectories(Path.GetDirectoryName(folder)!, mark + "*"))
        {
            if (!int.TryParse(Path.GetFileName(copy)[mark.Length..].Split('-')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var owner)) continue;
            try
            {
                using var _ = Process.GetProcessById(owner);
            }
            catch (ArgumentException)
            {
                TestCommand.TryDelete(copy);
            }
        }
    }

    /// <summary>
    /// stub 하나를 돌린다. 남은 property가 있으면 다시 돌린다: 필터가 부르는 테스트를 놓쳤거나, 한 property가 호스트를 죽여 뒤의 것이 돌지 못했다. 시작하고
    /// 끝내지 못한 property는 다시 돌리지 않는다. 돌릴 때마다 남은 것이 줄어야 하므로 끝난다. <paramref name="started"/>는 첫 호스트가 돌기 시작하면 부른다.
    /// 흔적을 본 것을 빼고 다시 돌리는 실행(<see cref="Job.Round"/>)은 되풀이하지 않는다: 본문을 바꾸지 않은 쪽과 돌린 property가 같아야 한다.
    /// 다음 실행에 쓸 필터를 돌려준다.
    /// </summary>
    string? RunStub(App app, Seat seat, Job job, string? filter, StubHost? parked, Action started)
    {
        var (host, stub, wanted) = (app.Host, job.Stub, job.Wanted);
        var left = wanted;
        while (true)
        {
            using var again = parked is null && StubHost.CanPark(host) ? StubHost.Park(Info(app, seat.Folder, filter), seat.Holders) : null;
            var (ended, output, blocks) = RunHost(app, seat, job, left, filter, parked ?? again, started);
            started = static () => { };
            // 다시 띄울 때도 훅을 거친다. 훅이 없으면 모듈 초기화에서 파일을 쓰는 앱은 엔진이 확인하기 전이라 모두 막힌다.
            parked = null;
            Blame(app, job, left, job.Round > 0 || filter is null ? blocks : [], ended, output);
            if (job.Round > 0) return filter;

            var (evidence, problems, whole) = Load();
            if (problems.Count > 0) return filter;
            if (!whole)
            {
                // 무엇이 돌지 않았는지 모른다. 모두 이 조건에서 돈 것으로 적어, 견주지 못한 것이 있으면 드러나게 한다.
                (stub == ResultFormat.Original ? app.Compared : app.Judged).Add((new(left, filter, seat.Holders is not null), stub == ResultFormat.Original ? [] : [.. left]));
                return filter;
            }

            HashSet<(Guid Build, string Id)> next = [.. left.Where(w => !evidence.StubRunOf(w.Build, w.Id, stub, job.Round).Started)];
            (stub == ResultFormat.Original ? app.Compared : app.Judged).Add((new(left, filter, seat.Holders is not null), [.. left.Except(next)]));
            if (next.Count == 0 || job.Once) return filter;
            // 하나도 시작하지 못한 채 한도에 걸렸다(초기화가 끝나지 않는다). 다시 돌려도 같으므로, 되풀이하면 명령이 끝나지 않는다.
            if (ended is null && next.Count == left.Count) return filter;
            if (filter is null && (ended == 0 || next.Count == left.Count))
            {
                if (next.Count == wanted.Count && output.Count > 0)
                    lock (gate) stderr.Write($"proofmark: no property ran on {Named(stub)} (the test host exited with {ended?.ToString(CultureInfo.InvariantCulture) ?? "no code"}). The end of its output:\n{string.Concat(output.Select(line => "  " + line + "\n"))}");
                return filter;
            }

            // 거른 실행이 그냥 끝났는데 남았으면 필터가 놓친 것이다.
            if (ended is not null && (next.Count == left.Count || AllFinished(evidence, left, stub, job.Round))) filter = null;
            left = next;
        }
    }

    static string Named(string stub) => stub == ResultFormat.Original ? "your own code, from the folder that stubs run in," : $"stub \"{stub}\"";

    /// <summary>앞 명령의 stub이 남겼고 지우지 못한 것들의 목록.</summary>
    string LeftBefore => Path.Combine(workspace, "left-before");

    static bool AllFinished(Evidence evidence, HashSet<(Guid Build, string Id)> ran, string stub, int round) =>
        ran.Select(w => evidence.StubRunOf(w.Build, w.Id, stub, round)).All(r => !r.Started || r.Finished);

    TimeSpan Limit => implementation * LimitFactor is var scaled && scaled > LeastLimit ? scaled : LeastLimit;

    /// <summary>도는 호스트 하나와, 그것이 적는 파일.</summary>
    sealed class HostRun(StubHost host, string events, string made, DateTime from, NamedPipeServerStream reached) : IDisposable
    {
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly CancellationTokenSource stop = new();
        TimeSpan? reachedAt;
        Task? timed;
        int? ended;
        bool over;

        public StubHost Host => host;

        public string Events => events;

        public string Made => made;

        public DateTime From => from;

        /// <summary>첫 property에 닿기까지와 그 뒤의 시간. 닿지 않았으면 모두 앞이다.</summary>
        public (TimeSpan Starting, TimeSpan Running) Times { get; private set; }

        public void Watch()
        {
            timed = reached.WaitForConnectionAsync(stop.Token).ContinueWith(_ => reachedAt = clock.Elapsed, CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        public int? End(TimeSpan limit)
        {
            if (over) return ended;
            over = true;
            ended = host.Wait(limit, () => IsCloning(events));
            var whole = clock.Elapsed;
            stop.Cancel();
            try
            {
                timed?.Wait(CancellationToken.None);
            }
            catch (AggregateException)
            {
            }

            Times = reachedAt is { } at ? (at, whole - at) : (whole, TimeSpan.Zero);
            return ended;
        }

        /// <summary>서버가 DB를 베끼는 중인가. 큰 DB는 오래 걸리고, 제품이나 property와 상관없다.</summary>
        static bool IsCloning(string events)
        {
            try
            {
                using var file = new FileStream(events, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var lines = new StreamReader(file);
                var text = lines.ReadToEnd();
                return Count(ResultFormat.CloneMade) > Count(ResultFormat.CloneReady);

                int Count(string place) => text.Split('"' + place + '"').Length;
            }
            catch (IOException)
            {
                return false;
            }
        }

        public void Dispose()
        {
            host.Dispose();
            reached.Dispose();
            stop.Dispose();
        }
    }

    /// <summary>호스트 하나를 풀어 주거나 띄우고 끝까지 기다린다. 종료 코드(한도를 넘겨 끊었으면 null)와 출력의 끝을 돌려준다.</summary>
    (int? Ended, IReadOnlyList<string> Output, List<StubBlock> Blocks) RunHost(App app, Seat seat, Job job, HashSet<(Guid Build, string Id)> wanted, string? filter, StubHost? parked, Action started)
    {
        var gone = parked is not null && ahead.TryRemove(parked, out var going) ? going : null;
        var run = gone ?? Begin(app, seat, job, wanted, Info(app, seat.Folder, filter), parked);
        Mark("released " + job.Stub);
        started();
        var ended = run.End(Limit);
        Mark("ended " + job.Stub + string.Create(CultureInfo.InvariantCulture, $" {run.Times.Starting.TotalSeconds:F2}+{run.Times.Running.TotalSeconds:F2}"));
        if (ended is null)
            lock (gate)
                stderr.Write(string.Create(CultureInfo.InvariantCulture, $"proofmark: a run on {Named(job.Stub)} did not end in {Limit.TotalSeconds:F0} s and was stopped. A product method that never returns the expected value can keep a loop in the property or in setup code running; give the loop its own bound.\n"));
        if ((seat.Changed ?? AppImage.ChangedCode(seat.Folder, ContentOf(app, job), seat.Lock)) is { } file)
            foreach (var (build, id) in wanted) StubDeclarations.WriteChanged(results, session, build, id, job.Stub, job.Round, file);
        if (gone is not null)
            foreach (var one in Directory.EnumerateFiles(AheadOf(seat)).ToList()) if (Path.Combine(results, Path.GetFileName(one)) is var to && !File.Exists(to)) File.Move(one, to); else if (!one.EndsWith(ResultFormat.ListSuffix, StringComparison.Ordinal)) throw new IOException("differs: " + to);
        var output = run.Host.Output;
        return (ended, output, Finish(app, job, wanted, run, ended));
    }

    HostRun Begin(App app, Seat seat, Job job, HashSet<(Guid Build, string Id)> wanted, ProcessStartInfo info, StubHost? parked, string? into = null)
    {
        if (into is not null) Directory.CreateDirectory(into);
        var (host, folder) = (app.Host, seat.Folder);
        // 엔진이 돌릴 property의 목록.
        var list = Path.Combine(workspace, seat.Name + ".only");
        File.WriteAllLines(list, wanted.Select(w => w.Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(id => "[" + string.Join(',', new[] { id }.Concat(app.Drawn.GetValueOrDefault(id) ?? []).Select(text => "\"" + JsonEncodedText.Encode(text) + "\"")) + "]"));
        var (events, made) = (Path.ChangeExtension(list, ".blocks"), Path.ChangeExtension(list, ".made"));
        // 되풀이한 호스트의 것이 섞이지 않게 한다.
        File.Delete(made);
        File.Delete(events);
        var pipe = TestHosts.NewPipe();
        Dictionary<string, string> variables = new(StringComparer.Ordinal)
        {
            [ResultFormat.SessionVariable] = session,
            [ResultFormat.Variable] = into ?? results,
            [ResultFormat.HostVariable] = pipe,
            [ResultFormat.StubVariable] = job.Stub,
            [ResultFormat.StubRoundVariable] = job.Round.ToString(CultureInfo.InvariantCulture),
            [ResultFormat.StubOnlyVariable] = list,
            [ResultFormat.StubBaseVariable] = InCopy(host.Base, host.Folder, folder),
            [ResultFormat.StubPathsVariable] = events + "\n" + made + "\n" + LeftBefore,
            [ResultFormat.StubAllowVariable] = (job.Allow ? "on\n" : "off\n") + app.Allowed,
            [ResultFormat.StubDiskVariable] = string.Create(CultureInfo.InvariantCulture, $"{host.Started}\n{folder}\n{host.Folder}"),
        };
        if (into is not null && Gates && Environment.GetEnvironmentVariable("PM_NOTURN") != "1") variables[ResultFormat.StubTurnVariable] = "1";
        if (app.Loads.Sent.Count > 0)
        {
            var loads = variables[ResultFormat.StubLoadsVariable] = Path.ChangeExtension(list, ".loads");
            File.WriteAllLines(loads, app.Loads.Sent.Select(s => $"[\"{JsonEncodedText.Encode(s.From)}\",\"{JsonEncodedText.Encode(Path.Combine(folder, s.Name))}\"]"));
        }

        var paths = Path.ChangeExtension(list, ".shadows");
        var control = job.Stub == ResultFormat.Original;
        // 비우고 시작하는 것은 구현이 정말 닿은 것만 stub에 보낸다: 틀린 값이 고른 다른 파일은 막는다. 허락한 폴더는 무엇을 골라도 사본이다.
        List<(string Path, string? Source)> given = [.. (app.Shadows?.Entries ?? []).Where(e => control || job.Allow || app.Shadows!.IsAllowed(e.Path) || app.Used.Contains(e.Path)),
            .. (app.Shadows?.Views ?? []).Select(view => (view, (string?)ResultFormat.ShadowHanded))];
        File.WriteAllLines(paths, given.OrderBy(e => e.Path, StringComparer.Ordinal).Select(e => $"[\"{JsonEncodedText.Encode(e.Path)}\",{(e.Source is null ? "null" : $"\"{JsonEncodedText.Encode(e.Source)}\"")}]"));
        variables[ResultFormat.StubShadowVariable] = (control && app.Shadows is not null ? "find" : "note") + "\n" + ShadowOf(list) + "\n" + paths;
        var reached = new NamedPipeServerStream(pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        // 서지 못한 호스트는 결과를 남길 수 없으므로 치우고 바로 돌린다.
        var from = DateTime.UtcNow;
        if (parked is not null && !parked.Release(variables, LeastLimit))
        {
            parked.Dispose();
            parked = null;
        }

        var run = new HostRun(parked ?? StubHost.Start(info, variables, seat.Holders, StubHost.CanPark(app.Host)), events, made, from, reached);
        run.Watch();
        return run;
    }

    static string ShadowOf(string list) => Path.ChangeExtension(list, ".shadow");

    /// <summary>끝난 호스트가 적은 것을 거둔다. 그 호스트의 사본은 뒤에서 지운다: DB가 크면 디스크를 많이 쓴다.</summary>
    List<StubBlock> Finish(App app, Job job, HashSet<(Guid Build, string Id)> wanted, HostRun run, int? ended)
    {
        app.Deleting.Add(Task.Run(() => FolderCopy.Delete(ShadowOf(run.Events))));
        if (File.Exists(run.Made)) lock (gate) StubWorkspace.Sweep(stderr, job.Stub, run.Made, run.From);
        List<StubBlock> blocks = File.Exists(run.Events) ? [.. File.ReadLines(run.Events).Select(StubBlock.Read).OfType<StubBlock>()] : [];
        foreach (var block in blocks)
        {
            if (block.Shadow is not { } path) continue;
            if (block is { What: "", Place: ResultFormat.CloneMade }) app.Clones.Add(path);
            else if (block is { What: "", Place: ResultFormat.CloneReady }) continue;
            else if (block is { What: "", Place: ResultFormat.CloneDropped }) app.Clones.Remove(path);
            else if (block is { What: "", Place: ResultFormat.ShadowUsed }) app.Used.Add(path);
            else if (block is { What: "", Place: ResultFormat.ShadowHanded })
            {
                if (job.Stub == ResultFormat.Original) app.Shadows?.Views.Add(path);
            }
            else if (job.Round <= 0 || app.Bare || job.Stub == ResultFormat.Original) app.Seeds.Add(path);
            if (block is { What: "", Place: { } seen }) app.Seen[seen] = path;
        }

        foreach (var clone in app.Clones)
            lock (gate) stderr.Write($"proofmark: a run on stub \"{job.Stub}\" may have left the PostgreSQL database {clone}. The next proofmark test on this computer that uses the server deletes it; delete it yourself if there is none.\n");
        app.Clones.Clear();
        blocks.RemoveAll(static b => b.What.Length == 0);
        // 허락한 서버는 다시 돌릴 때 연다.
        app.Opens |= blocks.Any(b => b.Allowed);
        // 다시 돌린 stub이 바꾸지 않은 제품은 닿지 않은 경로(Used)에서 막혔다. 보내도 풀리지 않으므로, 이 property를 빼야 나머지를 가릴 수 있다(IsOut).
        if (job.Round > 0 && !app.Bare && job.Stub != ResultFormat.Original) blocks = [.. blocks.Select(static b => b with { Shadow = null })];
        foreach (var block in blocks)
            foreach (var property in wanted.Where(w => w.Id == block.Id)) Blocked(app, property).Add(block);
        foreach (var property in wanted) app.Setup[property] = [.. blocks.Where(b => b.Id is null)];
        foreach (var line in run.Host.Output.Where(l => l.StartsWith(ResultFormat.StoppedMark, StringComparison.Ordinal)))
            lock (gate) stderr.Write($"proofmark: a run on {Named(job.Stub)} was stopped before it could {line[ResultFormat.StoppedMark.Length..]}, because a stub gives wrong values that could damage data outside the tests.\n");
        lock (gate)
        {
            runs++;
            starting += run.Times.Starting;
            running += run.Times.Running;
        }

        run.Dispose();
        return blocks;
    }

    /// <summary>출력 폴더 안의 폴더면 사본의 같은 자리, 아니면 그대로.</summary>
    static string InCopy(string path, string folder, string copy)
    {
        var relative = Path.GetRelativePath(folder, path);
        if (Path.IsPathRooted(relative) || relative.Split(Path.DirectorySeparatorChar)[0] == "..") return path;
        // AppContext.BaseDirectory는 구분자로 끝난다. 그것까지 같아야 한다.
        var target = relative == "." ? copy : Path.Combine(copy, relative);
        return Path.EndsInDirectorySeparator(path) && !Path.EndsInDirectorySeparator(target) ? target + Path.DirectorySeparatorChar : target;
    }

    /// <summary>구현을 돌린 호스트를 <paramref name="folder"/>에서 다시 띄우는 방법. 엔진이 읽을 변수는 비워 둔다.</summary>
    ProcessStartInfo Info(App app, string folder, string? filter)
    {
        var host = app.Host;
        var info = new ProcessStartInfo { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = InCopy(host.Directory, host.Folder, folder) };
        info.Environment.Clear();
        foreach (var (name, value) in host.Environment) info.Environment[name] = value;
        foreach (var name in info.Environment.Keys.Where(IsTool).ToList()) info.Environment.Remove(name);
        // 이름이 무엇이든(.NET 11은 DOTNET_ENABLE_PROFILING도 읽는다) 프로파일러와 진단 도구가 앱의 코드보다 먼저 들어오지 못한다.
        info.Environment["DOTNET_EnableDiagnostics_Profiler"] = info.Environment["DOTNET_EnableDiagnostics_IPC"] = "0";
        if (app.Plain) info.Environment["PM_PLAIN"] = "1";
        info.Environment["PM_LIGHTAPP"] = host.App;
        if (app.Hooks.Off && info.Environment.Remove(StartupHook.HooksVariable, out var unused)) info.Environment[StartupHook.TheirsVariable] = unused;
        if (app.Hooks.In(folder) is { } hooks)
        {
            if (info.Environment.TryGetValue(StartupHook.HooksVariable, out var theirs)) info.Environment[StartupHook.TheirsVariable] = theirs;
            info.Environment[StartupHook.HooksVariable] = hooks;
        }

        foreach (var name in (string[])[ResultFormat.SessionVariable, ResultFormat.Variable, ResultFormat.HostVariable, ResultFormat.StubVariable]) info.Environment.Remove(name);
        // 사례를 돌리는 것과 상관없는 일을 줄인다: 플랫폼의 사용 통계와, 오래 도는 프로세스를 위한 계측. 사용자가 정한 값은 그대로 둔다.
        info.Environment.TryAdd("DOTNET_TieredPGO", "0");
        // 엔진이 바깥으로 잇는 것을 모두 막으므로, 플랫폼이 사용 통계를 보내려 하면 호스트가 끝난다.
        info.Environment["TESTINGPLATFORM_TELEMETRY_OPTOUT"] = "1";
        // stub에서 실패한 스냅숏 도구(Verify, ApprovalTests)가 비교 창을 띄우거나 클립보드를 바꾸지 않게 한다.
        info.Environment["DiffEngine_Disabled"] = "true";
        info.Environment["Verify_DisableClipboard"] = "true";
        // Host.CreateApplicationBuilder와 WebApplication.CreateBuilder는 Windows에서 이벤트 로그의 로거를 스스로 넣는다. 그 로거는 감싸지 않은 프레임워크가 쓴다.
        info.Environment["Logging__EventLog__LogLevel__Default"] = "None";
        if (Environment.GetEnvironmentVariable("PM_TMP") == "1")
        {
            // 호스트마다 제 임시 폴더. Linux와 macOS는 TMPDIR을 읽는다.
            var own = Directory.CreateDirectory(Path.Combine(workspace, "tmp-" + Guid.NewGuid().ToString("N")[..8])).FullName;
            info.Environment["TEMP"] = info.Environment["TMP"] = info.Environment["PM_OWNTMP"] = own;
            if (!OperatingSystem.IsWindows()) info.Environment["TMPDIR"] = own + "/";
            if (info.Environment.ContainsKey("ASPNETCORE_TEMP")) info.Environment["ASPNETCORE_TEMP"] = own;
        }

        TestingPlatform(info, host, folder, filter);
        return info;
    }

    /// <summary>
    /// 런타임에 붙는 도구의 변수인가: 커버리지 같은 프로파일러(stub 실행의 것을 구현의 것에 섞는다), 진단 도구의 포트, 정해진 이름의 파일에 쓰는 것(구현 실행의 기록을 덮는다). 이것이 없으면
    /// 통과하지 못하는 property는 견주는 실행에서 걸린다(<see cref="First"/>).
    /// </summary>
    static bool IsTool(string name)
    {
        if (name.StartsWith("CORECLR_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("COR_", StringComparison.OrdinalIgnoreCase)) return true;
        var bare = name.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase) ? name[7..] : name.StartsWith("COMPlus_", StringComparison.OrdinalIgnoreCase) ? name[8..] : null;
        return bare is not null && Tools.Contains(bare);
    }

    static readonly HashSet<string> Tools =
        [with(StringComparer.OrdinalIgnoreCase), "ENABLE_PROFILING", "ENABLE_NOTIFICATION_PROFILERS", "DiagnosticPorts", "EnableEventPipe", "DbgEnableMiniDump", "PerfMapEnabled", "StressLog", "MultiCoreJitProfile"];

    /// <summary>테스트 앱이 곧 실행 파일인 실행(Microsoft.Testing.Platform). 구현 실행의 인자에서 dotnet test와의 연결, 리포트, 커버리지처럼 stub에 뜻이 없는 것만 뺀다.</summary>
    static void TestingPlatform(ProcessStartInfo info, TestHost host, string mirror, string? filter)
    {
        var process = Path.GetFileNameWithoutExtension(host.Process);
        if (string.Equals(process, "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            info.FileName = host.Process;
            info.ArgumentList.Add("exec");
            info.ArgumentList.Add(Path.Combine(mirror, host.Entry + ".dll"));
        }
        else
        {
            info.FileName = Path.Combine(mirror, Path.GetFileName(host.Process));
        }

        // dotnet test가 붙이는 --server가 없으면 xUnit의 Main은 인자를 제 명령줄로 읽고, 모르는 인자가 있으면 끝난다. 인자 없이 띄우면 모두 돌고, 돌릴 property는
        // 엔진이 목록으로 가린다.
        if (ProductAssemblies.HasXunitConsole(Path.Combine(host.Folder, host.App + ".dll")))
        {
            foreach (var argument in filter?.Split('\n') ?? []) info.ArgumentList.Add(argument);
            return;
        }

        var skipping = false;
        string? given = null;
        for (var i = 0; i < host.Arguments.Count; i++)
        {
            var argument = host.Arguments[i];
            if (argument.StartsWith('-')) skipping = Dropped.Any(d => argument.StartsWith(d, StringComparison.OrdinalIgnoreCase));
            if (skipping) continue;
            if (filter is not null && argument == "--filter" && i + 1 < host.Arguments.Count) given = host.Arguments[++i];
            else info.ArgumentList.Add(argument);
        }

        if (filter is not null)
        {
            info.ArgumentList.Add("--filter");
            info.ArgumentList.Add(Both(given, filter));
        }

        info.ArgumentList.Add("--results-directory");
        info.ArgumentList.Add(Path.Combine(mirror, "TestResults"));
    }

    /// <summary>
    /// stub 실행에 넘기지 않는 Microsoft.Testing.Platform 인자의 앞부분. 값도 함께 뺀다. 재시도는 stub에서 난 실패를 다시 돌리느라 시간만 쓰고, 최대 실패 수는
    /// 거부 몇 개 만에 실행을 멈춘다.
    /// </summary>
    static readonly string[] Dropped =
    [
        "--server", "--dotnet-test-pipe", "--client-", "--internal-", "--report-", "--coverage", "--crashdump", "--hangdump", "--retry-", "--results-directory", "--minimum-expected-tests",
        "--maximum-failed-tests", "--diagnostic", "--exit-on-process-exit", "--timeout",
    ];

    static string Both(string? given, string filter) => string.IsNullOrWhiteSpace(given) ? filter : $"({given})&({filter})";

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

    /// <summary>
    /// [Proposition]이 있는 메서드의 테스트만 고르는 식. property가 아닌 테스트를 stub마다 다시 돌리지 않는다. 식을 받는지 모르는 프레임워크, 식에 쓸 수 없는 이름,
    /// 다른 방식의 필터가 있는 실행이면 null이고 모두 돌린다. 파생 픽스처의 이름은 다르므로 메서드 이름만 본다.
    /// </summary>
    static string? Filter(TestHost host)
    {
        if (!ProductAssemblies.TakesFilter(Path.Combine(host.Folder, host.App + ".dll")) || host.Arguments.Any(a => a.StartsWith("--filter-", StringComparison.Ordinal))) return null;
        List<string> methods = [.. host.Runs.Values.Select(r => r.Location).Distinct(StringComparer.Ordinal).Where(l => l.Length > 0).SelectMany(ProductAssemblies.PropertyMethods).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (methods.Count == 0 || methods.Any(m => !m.All(c => char.IsLetterOrDigit(c) || c == '_'))) return null;
        var filter = string.Join('|', methods.Select(m => "FullyQualifiedName~." + m));
        return filter.Length <= LongestFilter ? filter : null;
    }

    /// <summary>출력 폴더를 복사한다. <see cref="App.Others"/>와 제품은 <see cref="MakeAt"/>이 쓴다. 파일이 많아(MSTest의 커버리지 도구만 40개 넘는다) 함께 복사한다.</summary>
    void Copy(App app, string copy)
    {
        var (files, folders) = Plain(app);
        Directory.CreateDirectory(copy);
        foreach (var folder in folders) Directory.CreateDirectory(Path.Combine(copy, folder));
        Parallel.ForEach(files, file => FolderCopy.CopyStable(Path.Combine(app.Host.Folder, file), Path.Combine(copy, file)));
    }

    AppImage.Content PlainOf(App app)
    {
        var (files, folders) = Plain(app);
        return new(files.AsParallel().ToDictionary(name => name, name => AppImage.PartOf(new(Path.Combine(app.Host.Folder, name)), null), StringComparer.Ordinal), folders.ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>출력 폴더에서 그대로 복사할 파일과, 만들 폴더. 바깥쪽 폴더가 먼저다.</summary>
    (List<string> Files, List<string> Folders) Plain(App app)
    {
        List<string> files = [], folders = [];
        void Collect(DirectoryInfo from)
        {
            foreach (var file in from.EnumerateFiles())
                if (Path.GetRelativePath(app.Host.Folder, file.FullName) is var name && app.Hooks.Configs.TrueForAll(c => c.Name != name) && !app.Others.Contains(name) && !app.Product.Contains(name, StringComparer.OrdinalIgnoreCase)) files.Add(name);
            foreach (var child in from.EnumerateDirectories())
            {
                if (child.Name is AppImage.Results or "proofmark" || child.LinkTarget is not null || string.Equals(child.FullName, Path.TrimEndingDirectorySeparator(results), StringComparison.OrdinalIgnoreCase)) continue;
                folders.Add(Path.GetRelativePath(app.Host.Folder, child.FullName));
                Collect(child);
            }
        }

        Collect(new(app.Host.Folder));
        return (files, folders);
    }

    void Add(ref TimeSpan total, TimeSpan more)
    {
        lock (gate) total += more;
    }
}
