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
internal sealed class StubRuns(string session, string results, string workspace, string? project, IReadOnlyCollection<string> left, IReadOnlyList<string> testArgs, TimeSpan implementation, ThisBuild? thisBuild, TextWriter stderr)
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

    /// <summary>stub을 만들고, 적고, 돌린다. 단계마다 걸린 시간을 표준 오류에 한 줄로 알린다.</summary>
    public void Run(IReadOnlyList<TestHost> hosts)
    {
        var (evidence, problems, _) = Load();
        if (problems.Count > 0) return;
        // 러너는 테스트를 돌리기 전에 보지만, 그때 알지 못한 것이 있으면 여기서 뺀다. stub이 없는 빌드는 증명되지 않는다.
        foreach (var app in hosts.Where(h => h.IsVsTest)) stderr.Write($"proofmark: {app.App} {TestRunner.Unsupported}\n");
        foreach (var app in hosts.Where(h => !h.IsVsTest && h.StubRunFormat != ResultFormat.StubRunFormat))
            stderr.Write($"proofmark: {app.App} uses a version of the Proofmark package that this proofmark tool cannot run on stubs, so none of its properties is proven. Update the package and the tool to the same version.\n");
        // 엔진은 자신을 알리지 못해도 테스트를 그대로 돌린다. 그런 호스트는 다시 띄울 수 없으므로 결과만 있는 실행을 찾아 알린다.
        HashSet<Guid> told = [.. hosts.SelectMany(h => h.Runs.Keys)];
        if (evidence.Lists.Where(l => !told.Contains(l.Run)).ToList() is { Count: > 0 } silent && evidence.PassedIn(told) is var reached)
            foreach (var assembly in silent.Where(l => !evidence.PassedIn([l.Run]).IsSubsetOf(reached)).Select(l => l.Assembly).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
                stderr.Write($"proofmark: the process that ran {assembly} did not tell proofmark test how to start it again, so its properties got no stub and are not proven. Run proofmark test again. If this line stays, update the Proofmark package and the tool to the same version.\n");
        List<(TestHost Host, HashSet<(Guid Build, string Id)> Wanted)> targets = [.. hosts.Where(h => !h.IsVsTest && h.StubRunFormat == ResultFormat.StubRunFormat).Select(h => (h, evidence.PassedIn(h.Runs.Keys))).Where(t => t.Item2.Count > 0)];
        if (targets.Count == 0) return;

        StubWorkspace.Create(workspace, project);
        File.WriteAllLines(LeftBefore, left.Order(StringComparer.Ordinal).Select(path => "\"" + JsonEncodedText.Encode(path) + "\""));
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

        /// <summary>호스트들이 차례로 쓰는 사본. 없으면 호스트마다 새로 만든다.</summary>
        public AppImage? Image { get; set; }

        /// <summary>제품 말고 사본에 있어야 할 것.</summary>
        public AppImage.Content? Common { get; set; }

        /// <summary>새 사본마다 열어 둔 파일들.</summary>
        public ConcurrentDictionary<int, CodeLock> Locks { get; } = [];

        /// <summary>stub마다 감싼 제품.</summary>
        public Dictionary<string, KeyValuePair<string, AppImage.Part>[]> Wrapped { get; } = [with(StringComparer.Ordinal)];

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
        public HashSet<string> Used { get; } = [with(StringComparer.Ordinal)];

        /// <summary>실행마다 새 시드로 도는 property(<see cref="PropertyOptions.Explore"/>)가 구현 실행에서 쓴 시드. 견주는 실행과 stub도 같은 사례를 돌아야 실패가 본문 때문이다.</summary>
        public Dictionary<string, IReadOnlyList<string>> Drawn { get; } = [with(StringComparer.Ordinal)];

        /// <summary>앱이 도는 공유 프레임워크.</summary>
        public IReadOnlyList<string> Frameworks { get; init; } = [];

        public int Round { get; set; }

        /// <summary>테스트 프로젝트가 허락한 서버(#236)에서 막혔다. 다시 돌릴 때는 거기를 연다: 엔진이 호스트마다 DB를 복제한다.</summary>
        public bool Opens { get; set; }

        /// <summary>만들었고 아직 지웠다고 듣지 못한 복제본.</summary>
        public HashSet<string> Clones { get; } = [with(StringComparer.Ordinal)];

        /// <summary>훅을 바꿔 다시 돌리기 전에, 그 앞의 실행에서 모은 것을 버린다.</summary>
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

    void RunApp(TestHost host, string prefix, HashSet<(Guid Build, string Id)> wanted)
    {
        App? app = null;
        try
        {
            var clock = Stopwatch.StartNew();
            DeleteAbandoned(host.Folder);
            var (tools, drivers) = TestTools.In(host.Folder, host.App);
            var (product, others) = ProductAssemblies.Of(host.Folder, host.App, tools, thisBuild);
            app = new(host, prefix, [.. product.Select(p => p.File)], Others(host, [.. product.Select(p => p.File)], tools)) { Allowed = AllowedIn(host), Drivers = drivers, Frameworks = FrameworksOf(host), Hooks = AppHooks.Of(host) };
            var (made, first) = (app, CopyOf(app, 0));
            app.Image = StubHost.CanPark(host) ? AppImage.Open(host.Folder) : null;
            var plain = Task.Run(() => PlainOf(made));
            if (app.Image is null) app.Copying = Task.Run(() => Copy(made, first));
            made.Loads = OutsideAssemblies.Of(host, product, made.Hooks, tools, image => DiskProbe.Wrap(image, web: made.Frameworks.Contains(AspNetCore)));
            var wrapping = Task.Run(() => Wrapped(made));
            var stubs = EngineStubs.Of([.. product.Select(p => p.Image), .. app.Loads.Builds]);
            app.Rest = wrapping.GetAwaiter().GetResult();
            app.Common = plain.GetAwaiter().GetResult().With(app.Rest.AsParallel().Select(file => KeyValuePair.Create(file.Name, AppImage.PartOf(new(file.From), file.Image))));

            foreach (var build in wanted.Select(w => w.Build).Distinct()) StubDeclarations.Write(results, session, build, [.. stubs.Select(s => s.Name)]);
            Add(ref making, clock.Elapsed);
            if (stubs.Count == 0)
            {
                var why = product.Count > 0 ? "no method in " + string.Join(", ", product.Select(p => p.File)) + " has a body that a stub can change" : others.Count > 0 ? string.Join("; ", others) : "it references no project";
                lock (gate) stderr.Write($"proofmark: {host.App} got no stub, so none of its properties is proven: {why}.\n");
                return;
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
            Task.WhenAll(app?.Copying ?? Task.CompletedTask).ContinueWith(static _ => { }, TaskScheduler.Default).Wait();
            Task.WaitAll(app?.Deleting ?? []);
            foreach (var held in app?.Locks.Values ?? []) held.Dispose();
            for (var i = 0; i <= app?.Copies; i++) FolderCopy.Delete(CopyOf(app, i));
            app?.Image?.Tidy();
            app?.Image?.Dispose();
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
            if (app.Control == 0) jobs.Insert(0, new(ResultFormat.Original, 0, original, wanted));
            if (app.Control == 0 || AnyComparable()) RunJobs(app, jobs, ref filter, goesOn: job => job.Stub != ResultFormat.Original || AnyComparable());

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
        (Seat Seat, StubHost Host)? ahead = null;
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
        return files;
    }

    /// <summary>감싸지 못하면 던진다. 감싸지 못한 코드는 틀린 값을 들고 바깥 상태를 바꿔도 막을 수 없으므로, 그 앱의 stub은 하나도 돌리지 않는다.</summary>
    static byte[] Wrap(App app, string file, byte[] image)
    {
        try
        {
            return DiskProbe.Wrap(image, app.Drivers.GetValueOrDefault(file), app.Frameworks.Contains(AspNetCore));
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
        var run = Begin(app, seat, job, wanted, Info(app, seat.Folder, filter), parked);
        started();
        var ended = run.End(Limit);
        if (ended is null)
            lock (gate)
                stderr.Write(string.Create(CultureInfo.InvariantCulture, $"proofmark: a run on {Named(job.Stub)} did not end in {Limit.TotalSeconds:F0} s and was stopped. A product method that never returns the expected value can keep a loop in the property or in setup code running; give the loop its own bound.\n"));
        if ((seat.Changed ?? AppImage.ChangedCode(seat.Folder, ContentOf(app, job), seat.Lock)) is { } file)
            foreach (var (build, id) in wanted) StubDeclarations.WriteChanged(results, session, build, id, job.Stub, job.Round, file);
        var output = run.Host.Output;
        return (ended, output, Finish(app, job, wanted, run, ended));
    }

    HostRun Begin(App app, Seat seat, Job job, HashSet<(Guid Build, string Id)> wanted, ProcessStartInfo info, StubHost? parked)
    {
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
            [ResultFormat.Variable] = results,
            [ResultFormat.HostVariable] = pipe,
            [ResultFormat.StubVariable] = job.Stub,
            [ResultFormat.StubRoundVariable] = job.Round.ToString(CultureInfo.InvariantCulture),
            [ResultFormat.StubOnlyVariable] = list,
            [ResultFormat.StubBaseVariable] = InCopy(host.Base, host.Folder, folder),
            [ResultFormat.StubPathsVariable] = events + "\n" + made + "\n" + LeftBefore,
            [ResultFormat.StubAllowVariable] = (job.Allow ? "on\n" : "off\n") + app.Allowed,
            [ResultFormat.StubDiskVariable] = string.Create(CultureInfo.InvariantCulture, $"{host.Started}\n{folder}\n{host.Folder}"),
        };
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
            else if (job.Round <= 0 || job.Stub == ResultFormat.Original) app.Seeds.Add(path);
            if (block is { What: "", Place: { } seen }) app.Seen[seen] = path;
        }

        foreach (var clone in app.Clones)
            lock (gate) stderr.Write($"proofmark: a run on stub \"{job.Stub}\" may have left the PostgreSQL database {clone}. The next proofmark test on this computer that uses the server deletes it; delete it yourself if there is none.\n");
        app.Clones.Clear();
        blocks.RemoveAll(static b => b.What.Length == 0);
        // 허락한 서버는 다시 돌릴 때 연다.
        app.Opens |= blocks.Any(b => b.Allowed);
        // 다시 돌린 stub이 바꾸지 않은 제품은 닿지 않은 경로(Used)에서 막혔다. 보내도 풀리지 않으므로, 이 property를 빼야 나머지를 가릴 수 있다(IsOut).
        if (job.Round > 0 && job.Stub != ResultFormat.Original) blocks = [.. blocks.Select(static b => b with { Shadow = null })];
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
