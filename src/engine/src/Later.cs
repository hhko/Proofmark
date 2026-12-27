using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;

namespace Proofmark;

/// <summary>
/// 시제품(#268): 틀린 코드와 원래 코드를 섞지 않는다. 이 프로세스의 모든 property가 stub에서 첫 실행을 마친 뒤, 실패한 것을 stub에서 다시 돌려 늘 실패하는지 보고(켬),
/// 그다음 본문을 모두 원래 것으로 되돌려 늘 통과하는지 본다(끔). 한 번 되돌리면 다시 켜지 않는다.
/// <list type="bullet">
/// <item>섞으면 끔이 낸 맞는 답이 테스트의 정적 상태에 남고, 약한 property가 뒤의 켬에서 그것과 견주다 실패해 증명된다.</item>
/// <item>섞으면 끔이 남긴 일(저장한 값)이 뒤의 켬에 보여, 맞는 property가 켬에서 통과해 증명을 잃는다.</item>
/// <item>프로세스가 시작할 때 정해진 난수와 시계는 끔에서도 그대로이므로, 거기에 기댄 실패는 끔에서도 난다.</item>
/// <item>몇 번 되풀이한 뒤에 되돌리는지는 stub마다 다르다. 부른 횟수에 맞춰 실패를 멈추는 property는 두 stub에 함께 맞을 수 없다.</item>
/// </list>
/// 테스트가 정적 상태에 받아 둔 틀린 답은 되돌려도 남는다. 그런 것은 앱의 어셈블리를 새로 불러온 세계(<see cref="Direct"/>)에서 가른다.
/// </summary>
internal static partial class Later
{
    static readonly ConcurrentDictionary<string, PropertyRun> Waiting = [with(StringComparer.Ordinal)];
    static readonly ConcurrentDictionary<string, byte> Twice = [with(StringComparer.Ordinal)];

    /// <summary>차례로 돌리는 데 이보다 오래 걸리면 property들을 나란히 돌린다.</summary>
    static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(300);

    static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    /// <summary>미루는 호스트인가.</summary>
    public static bool On { get; set; } = Environment.GetEnvironmentVariable("PM_DEFER") == "1";

    /// <summary>첫 실행이 모두 끝났고, 지금 도는 것은 견주는 차례다.</summary>
    public static bool Active { get; private set; }

    /// <summary>한 메서드가 두 번 실패했으면(검사가 둘이거나 프레임워크가 되풀이함) 어느 것을 견줄지 모른다.</summary>
    public static void Add(PropertyRun run)
    {
        Say("failed " + run.PropertyId);
        run.Under = now;
        run.Broken = Statics.IsBroken;
        if (!Waiting.TryAdd(run.PropertyId, run)) Twice[run.PropertyId] = 0;
        if (IsWhole && Interlocked.Exchange(ref armed, 1) == 0) AppDomain.CurrentDomain.ProcessExit += static (_, _) => Finish();
    }

    /// <summary>테스트 플랫폼을 통째로 띄운 호스트인가. 앱이 끝나면 스스로 견준다.</summary>
    /// <summary>틀린 코드와 원래 코드를 스스로 견주는 호스트인가.</summary>
    public static bool IsWhole { get; } = Environment.GetEnvironmentVariable("PM_DEFER") == "1";
    static int armed, finished;

    static readonly Lazy<Dictionary<string, (string Kinds, int Token)>> Kinds = new(Direct.Kinds);

    /// <summary>CLI가 알아보지 못한 property는 시간을 알고, 실행마다 달라지는 것으로 본다. 그 반대로 보면 시간만 보는 약한 property가 증명된다.</summary>
    static bool Is(PropertyRun run, char kind) => (Kinds.Value.TryGetValue(run.PropertyId, out var known) ? known.Kinds : "TL").Contains(kind);

    static readonly int Flip = int.TryParse(Environment.GetEnvironmentVariable("PM_FLIP"), out var given) ? given : Random.Shared.Next(1000);

    /// <summary>
    /// 켬의 수. 나머지가 끔이다. stub마다 다르다. 절반의 확률로 실패하는 것이 켬에서 모두 실패하는 일이 드물도록 적어도 절반은 켬이고, 끔도 둘은 남긴다.
    /// </summary>
    static int Ons(PropertyRun run) => run.Trials is var all && all < 8 ? 1 + Flip % (all - 1) : all / 2 + Flip % (all - all / 2 - 1);

    /// <summary>
    /// 켬에서 우연히 통과해도 되는 수. 실행마다 달라지는 값에 닿는 것에만, 켬을 많이 할 때만 준다. 제품과 상관없이 확률 p로 실패하는 약한 property가 두 stub에서 모두 갈리는 확률은 어느 p에서도
    /// 백만분의 셋을 넘지 않는다(계산).
    /// </summary>
    static int Luck(PropertyRun run, int count) => !Is(run, 'L') ? 0 : count >= 10 ? 2 : count == 3 ? 1 : 0;

    /// <summary>다 되돌린 뒤 다시 켜 보는 수.</summary>
    static int OnsAgain(PropertyRun run) => Is(run, 'L') && run.Trials >= 20 ? 3 : 1;

    /// <summary>켬이 무엇인가. 시간을 아는 것에는 원래 본문을 끝까지 돌리고 답만 바꾼다.</summary>
    static int Way(bool timed) => timed ? 2 : 0;

    /// <summary>시간을 아는 property의 켬 사이에 두는 틈의 한도(밀리초). 되풀이가 시계의 한 눈금에 몰리면 시계의 값으로 갈리는 테스트가 모두 같은 결과를 낸다.</summary>
    const int Gap = 16;

    /// <summary>
    /// 픽스처가 있어 바로 부를 수 없는 것은, 픽스처가 살아 있는 지금 켬을 되풀이한다. 그러면 앱은 끔 때 한 번만 더 돌면 된다. 시간을 아는 것은 나중에 답만 바꾼 본문으로 되풀이한다.
    /// </summary>
    public static bool RepeatsHere(PropertyRun run)
    {
        if (!IsWhole || Is(run, 'D') || Is(run, 'T') || (Holds && !run.IsRefuted)) return false;
        run.Misfit = null;
        run.Expect(off: false, Ons(run), Luck(run, Ons(run)));
        return true;
    }

    /// <summary>앱이 끝났다. 환경은 그대로이므로 바로 불러도 되는 것(D)은 바로 부르고, 나머지는 앱의 시작점을 다시 부른다.</summary>
    public static void Finish()
    {
        if (!IsWhole || (Waiting.IsEmpty && !Holds) || Interlocked.Exchange(ref finished, 1) != 0) return;
        var clock = Stopwatch.StartNew();
        List<Assembly> tests = [.. Waiting.Values.Select(static r => r.Test).OfType<Assembly>().Distinct()];
        if (Holds && tests.Count == 0 && Assembly.GetEntryAssembly() is { } entry) tests = [entry];
        Dictionary<string, Action> calls = [with(StringComparer.Ordinal)];
        foreach (var (id, call) in tests.SelectMany(Direct.In))
            if (Kinds.Value.TryGetValue(id, out var known) && known.Kinds.Contains('D')) calls[id] = call;
        Func<IReadOnlyDictionary<string, Action>>? world = tests is [var test] ? () => Direct.InWorld(test) : null;
        try
        {
            if (Holds) Stages(calls, world, Assembly.GetEntryAssembly()?.EntryPoint);
            Alive.Finish();
        }
        catch (Exception error)
        {
            if (Environment.GetEnvironmentVariable("PM_MISLOG") is { } wrong) File.AppendAllText(wrong + "." + Environment.ProcessId, error + "\n");
            throw;
        }

        if (Holds)
        {
        }
        else Go(calls, world, Assembly.GetEntryAssembly()?.EntryPoint);
        if (Environment.GetEnvironmentVariable("PM_LIGHTLOG") is { } log)
        {
            using var self = Process.GetCurrentProcess();
            File.AppendAllText($"{log}.{Environment.ProcessId}", string.Join('\n', (string[])["start " + self.StartTime.ToUniversalTime().Ticks, .. (List<string>)AppContext.GetData("pm.marks")!, "platform-ended " + (DateTime.UtcNow.Ticks - clock.Elapsed.Ticks), .. Marks, "later-ended " + DateTime.UtcNow.Ticks]) + "\n");
        }
    }

    static readonly List<string> Marks = [];

    /// <summary>호스트를 죽이는 것이 무엇인지 가리려고 property를 하나씩 돌리는가.</summary>
    public static bool Single { get; } = Environment.GetEnvironmentVariable("PM_SINGLE") == "1";

    static readonly SemaphoreSlim One1 = new(1);

    public static bool TakesTurn => Single && StubRun.Sight is null;

    public static void TakeTurn() => One1.Wait();

    public static Task TakeTurnAsync() => One1.WaitAsync();

    public static void EndTurn() => One1.Release();

    /// <summary>지금 되풀이할 것인가. 앱을 다시 도는 동안에는 바로 부르지 않은 것만이다.</summary>
    public static PropertyRun? Of(string id) => Waiting.TryGetValue(id, out var run) && (run.Calls >= 0 || Entered?.Contains(id) == true) ? run : null;

    /// <summary>
    /// 미룬 것을 모두 견준다. <paramref name="calls"/>는 property마다 그 메서드를 처음부터 부르는 것, <paramref name="world"/>는 앱의 어셈블리를 새로 불러온 세계의 그것, <paramref name="main"/>은 앱의 시작점이다.
    /// 종류(<see cref="Direct.Kinds"/>)는 닿을 수 있는 것으로 정한다: T는 테스트 코드가 시간을 알 수 있다, L은 실행마다 달라지는 값에 닿는다, C는 메모리 안의 것에만 닿는다, D는 바로 불러도 된다.
    /// </summary>
    public static void Go(IReadOnlyDictionary<string, Action> calls, Func<IReadOnlyDictionary<string, Action>>? world, MethodInfo? main = null)
    {
        Active = true;
        List<PropertyRun> open = [];
        foreach (var run in Waiting.Values.OrderBy(static r => r.PropertyId, StringComparer.Ordinal))
            if ((!calls.ContainsKey(run.PropertyId) && main is null) || Twice.ContainsKey(run.PropertyId)) run.Drop("NotCompared");
            else open.Add(run);
        foreach (var run in open.Where(r => calls.ContainsKey(r.PropertyId))) run.Misfit = null;
        IEnumerable<PropertyRun> Still(bool timed) => open.Where(r => r.Misfit is null && Is(r, 'T') == timed);

        // 켬. 시간을 아는 property에는 원래 본문을 끝까지 돌리고 답만 바꾼다. 빨라서 실패한 것이면 통과한다. 원래 본문이 남기는 것이 있으므로 나머지가 끝난 뒤에 한다.
        Phase([.. Still(timed: false).Where(r => calls.ContainsKey(r.PropertyId))], off: false, Way(false), Ons, calls, null);
        Phase([.. Still(timed: true)], off: false, Way(true), Ons, calls, main);
        // 끔.
        Phase([.. open.Where(static r => r.Misfit is null)], off: true, 0, static r => r.Trials - Ons(r), calls, main);
        // 늦게 돌아서 통과한 것이면 지금은 켬에서도 통과한다: 데워지기를 기다리다 실패했거나, 구현과 함께 도느라 느려서 실패했다. 메모리 안에만 있는 것은 저절로 바뀌지 않는다.
        // 끔이 저장한 것이 남아 통과하기도 한다. 어느 쪽인지는 새 상태에서 가른다.
        List<PropertyRun> last = [.. open.Where(static r => r.Misfit is null && (Is(r, 'T') || !Is(r, 'C')))];
        Phase([.. last.Where(static r => Is(r, 'T'))], off: false, Way(true), static _ => 1, calls, main);
        Phase([.. last.Where(static r => !Is(r, 'T'))], off: false, Way(false), static _ => 1, calls, main);
        foreach (var run in last)
            if (run.Misfit == "PassesOnStub") run.Misfit = "PassesLater";

        List<PropertyRun> held = [.. open.Where(static r => r.Misfit is not null and not "PassesOnStub")];
        List<PropertyRun> closed = world is null ? [] : [.. held.Where(r => Is(r, 'C') && calls.ContainsKey(r.PropertyId))];
        if (closed.Count > 0) Worlds(closed, world!);
        if (held.Count > closed.Count) Renewals([.. held.Except(closed)], calls, main);
        foreach (var run in open)
            if (run.Misfit is { } why) run.Drop(why);
            else run.Conclude(true);
    }

    /// <summary>
    /// 되돌려도 실패한 것. 테스트가 정적 상태에 받아 둔 틀린 답 때문일 수도 있고, 본문과 상관없는 실패일 수도 있다. 정적 상태까지 새것인 세계마다 켬이나 끔 하나만 돌려 본다.
    /// 실행마다 달라지는 값에 닿지 않는 것은 세계 하나씩이면 결과가 정해진다. 닿는 것은 무작위 순서로 되풀이한다.
    /// </summary>
    static void Worlds(List<PropertyRun> held, Func<IReadOnlyDictionary<string, Action>> world)
    {
        foreach (var run in held) run.Misfit = null;
        List<PropertyRun> lucky = [.. held.Where(static r => Is(r, 'L') || Is(r, 'T'))];
        List<bool> order = Random.Shared.Next(2) == 0 ? [true, false] : [false, true];
        if (lucky.Count > 0) order.AddRange(BodySwitch.Group.Draw(8));
        for (var at = 0; at < order.Count; at++)
        {
            List<PropertyRun> now = [.. (at < 2 ? held : lucky).Where(static r => r.Misfit is null)];
            if (now.Count == 0) continue;
            Put(order[at], 0, held[0].Under);
            Statics.Begin();
            var calls = world();
            foreach (var timed in (bool[])[false, true])
            {
                List<PropertyRun> some = [.. now.Where(r => Is(r, 'T') == timed)];
                if (timed && some.Count > 0) Put(order[at], 2, held[0].Under);
                foreach (var run in some)
                {
                    run.Expect(order[at], 1);
                    One(run, calls);
                    run.Close();
                    if (Statics.IsBroken) run.Misfit = "Statics";
                }
            }
        }
    }

    /// <summary>
    /// 새 문맥에 불러올 수 없는 것(픽스처가 있거나 바깥에 닿는다)의 <see cref="Worlds"/>. 테스트와 제품의 정적 필드를 비우고 정적 생성자를 다시 돌리고, 허락한 폴더와 임시 폴더를 처음 내용으로 되돌린다.
    /// 덜 되돌려진 것이 있어도 틀리게 증명하지는 않는다: 켬과 끔의 차례가 무작위이므로, 본문과 상관없는 결과는 그 차례와 우연히 맞아야 한다. 증명을 잃을 뿐이다.
    /// </summary>
    static void Renewals(List<PropertyRun> held, IReadOnlyDictionary<string, Action> calls, MethodInfo? main)
    {
        List<Assembly> own = [.. BodySwitch.Products.Concat(held.Select(static r => r.Test).OfType<Assembly>()).Distinct()];
        foreach (var run in held) run.Misfit = null;
        foreach (var off in (bool[])[.. Random.Shared.Next(2) == 0 ? (bool[])[true, false] : [false, true], .. BodySwitch.Group.Draw(8)])
        {
            if (held.TrueForAll(static r => r.Misfit is not null)) return;
            Marks.Add("renew " + DateTime.UtcNow.Ticks);
            // 정적 생성자는 되돌리는 자리에서 바로 돈다. 그 답도 이 세계의 것이어야 한다.
            Put(off, 0, held[0].Under);
            Statics.Renew(own);
            Reruns.Forget();
            var renewing = Stopwatch.StartNew();
            StubShadow.Renew();
            renewing.Stop();
            foreach (var timed in (bool[])[false, true])
                Phase([.. held.Where(r => r.Misfit is null && Is(r, 'T') == timed)], off, Way(timed), static _ => 1, calls, main);
            if (Statics.IsBroken)
                foreach (var run in held) run.Misfit ??= "Statics";
            if (Environment.GetEnvironmentVariable("PM_SHOW") == "1") Console.Error.WriteLine($"proofmark: PMRENEW copy {renewing.ElapsedMilliseconds} at {(DateTime.UtcNow.Ticks - Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks) / 10000} " + (off ? "off " : "on ") + string.Join(' ', held.Select(static r => r.PropertyId.Split('.')[^1] + "=" + (r.Misfit ?? "ok") + "/" + r.Replayed + "/" + (Is(r, 'T') ? "T" : "") + (Is(r, 'D') ? "D" : ""))));
        }
    }

    /// <summary>본문을 정한다. <paramref name="stage"/>가 2면 원래 본문을 돌리고 답만 바꾸고, 끔도 그만큼 일한다. 한 번에 도는 것들은 같은 틀린 코드(<paramref name="under"/>)의 것이다.</summary>
    static void Put(bool off, int stage, Mutant under)
    {
        if (BodySwitch.Faces) BodySwitch.Use(off && stage != 2 ? null : under, answers: stage == 2, kept: off);
        else if (off) BodySwitch.Set(true);
        else BodySwitch.Answer(false, stage);
    }

    static void Phase(List<PropertyRun> runs, bool off, int stage, Func<PropertyRun, int> count, IReadOnlyDictionary<string, Action> calls, MethodInfo? main)
    {
        if (runs.Count == 0) return;
        Put(off, stage, runs[0].Under);
        foreach (var run in runs) run.Expect(off, count(run), Luck(run, count(run)));
        // 시간을 아는 것은 시간에 걸쳐 흩는다. 바로 부르는 것은 한 바퀴마다 한 번만 쉰다. 쉬고 나면 조금 느리므로 켬과 끔에 똑같이 한다.
        var spread = stage == 2;
        List<PropertyRun> inside = [.. runs.Where(r => !calls.ContainsKey(r.PropertyId))];
        foreach (var run in inside) run.Gap = spread ? Math.Clamp(20 * Gap / inside.Count, 1, Gap) : 0;
        if (spread)
            while (runs.Exists(r => calls.ContainsKey(r.PropertyId) && r.GoesOn))
            {
                Thread.Sleep(Random.Shared.Next(Gap));
                foreach (var run in runs.Where(r => calls.ContainsKey(r.PropertyId) && r.GoesOn))
                    if (!One(run, calls)) run.Close();
            }

        // 픽스처가 있는 것은 앱의 시작점을 다시 불러, 프레임워크가 만든 자리에서 되풀이한다.
        if (main is not null && inside.Count > 0) Enter(main, inside);
        // 바깥에 닿을 수 있는 것은 하나씩 돌린다. 사용자의 설정이 하나씩인데 나란히 돌면 서로의 데이터를 본다.
        foreach (var run in runs.Where(r => calls.ContainsKey(r.PropertyId) && !Is(r, 'C'))) Repeat(run);
        List<PropertyRun> closed = [.. runs.Where(r => calls.ContainsKey(r.PropertyId) && Is(r, 'C'))];
        var sum = TimeSpan.FromTicks(closed.Sum(r => r.Took.Ticks * count(r)));
        if (closed.Count > 1 && sum > Budget && !Single)
        {
            var next = -1;
            List<Thread> threads = [.. Enumerable.Range(0, Math.Min(closed.Count, 64)).Select(_ => new Thread(() =>
            {
                for (var i = Interlocked.Increment(ref next); i < closed.Count; i = Interlocked.Increment(ref next)) Repeat(closed[i]);
            }) { IsBackground = true })];
            foreach (var thread in threads) thread.Start();
            foreach (var thread in threads) thread.Join();
            // 나란히 돌아 서로 방해했을 수 있다. 맞지 않은 것만 하나씩 다시 본다.
            closed = [.. closed.Where(static r => r.Misfit is not null)];
            if (TimeSpan.FromTicks(closed.Sum(r => r.Took.Ticks * count(r))) > 5 * Budget) closed = [];
            foreach (var run in closed)
            {
                run.Misfit = null;
                run.Expect(off, count(run), Luck(run, count(run)));
            }
        }

        foreach (var run in closed) Repeat(run);
        foreach (var run in runs) run.Close();

        void Repeat(PropertyRun run)
        {
            while (run.GoesOn)
                if (!One(run, calls)) return;
        }
    }

    /// <summary>앱을 처음부터 한 번 더 돈다. 프레임워크가 픽스처를 새로 만들고, 기다리는 property만 정한 만큼 되풀이한다.</summary>
    static void Enter(MethodInfo main, List<PropertyRun> runs)
    {
        Marks.Add("enter " + DateTime.UtcNow.Ticks);
        Entered = [with(StringComparer.Ordinal), .. runs.Select(static r => r.PropertyId)];
        var output = Console.Out;
        Console.SetOut(TextWriter.Null);
        try
        {
            if (main.Invoke(null, main.GetParameters().Length == 0 ? null : [Environment.GetCommandLineArgs()[1..]]) is Task task) task.GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // 돌지 못한 것은 결과가 없는 것으로 남는다.
        }
        finally
        {
            Console.SetOut(output);
            Entered = null;
            Marks.Add("left " + DateTime.UtcNow.Ticks);
        }
    }

    static HashSet<string>? Entered { get; set; }

    /// <summary>되풀이하는 사례의 한도.</summary>
    public static TimeSpan Most(PropertyRun run) => TimeSpan.FromTicks(Math.Max(Limit.Ticks, 5 * run.Took.Ticks));

    /// <summary>한 번 부른다. 메서드가 검사에 닿지 않았으면 거짓이다.</summary>
    static bool One(PropertyRun run, IReadOnlyDictionary<string, Action> calls)
    {
        // 본문은 스스로 끊긴다(Endless). 여기 닿는 것은 생성자처럼 본문 밖에서 끝나지 않는 것이다.
        var most = Holds ? 2 * Most(run) : Most(run);
        var (clock, waited) = (Stopwatch.StartNew(), Turn.Total);
        Timer? guard = null;
        guard = new Timer(_ =>
        {
            // 문에서 기다린 시간은 세지 않는다.
            if (Turn.IsWaiting || clock.Elapsed < most + Turn.Total - waited)
            {
                guard?.Change(TimeSpan.FromMilliseconds(200), Timeout.InfiniteTimeSpan);
                return;
            }

            Console.Error.WriteLine("proofmark: PMSTOP a replayed case did not end");
            Process.GetCurrentProcess().Kill();
        }, null, most, Timeout.InfiniteTimeSpan);
        using var _ = guard;
        var before = run.Replayed;
        Say($"one {run.PropertyId}");
        run.Calls = 1;
        if (calls.TryGetValue(run.PropertyId, out var call)) call();
        run.Calls = -1;
        return run.Replayed != before;
    }
}
