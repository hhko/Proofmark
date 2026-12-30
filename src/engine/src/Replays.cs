using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Proofmark;

/// <summary>
/// property를 다시 돌리는 길(#275). 싼 것부터 쓴다.
/// <list type="bullet">
/// <item>바로 부르기: 픽스처가 없으면 새 인스턴스로 그 메서드만 부른다(<see cref="DirectCalls"/>).</item>
/// <item>앱을 다시 돌기: 앱의 시작점을 한 번 더 부른다. 프레임워크가 픽스처를 새로 만들고, 돌릴 property만 그 자리에서 돈다. 필요한 테스트만 고르고(<see cref="TestFilter"/>), 더 골라진 것은 본문을 부르지 않고 돌아간다.</item>
/// <item>혼자 돌기: 앞의 둘로 갈리지 않은 것을 앱의 정적 상태까지 새것인 데서 하나씩 돌린다(<see cref="RepeatAlone"/>).</item>
/// </list>
/// 어느 길이든 테스트 플랫폼을 새 프로세스로 띄우지 않는다.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = StubRun.NotTrimmed)]
internal sealed class Replays
{
    /// <summary>
    /// 이웃과 나누는 것이 없는 property(<see cref="HeldFailure.IsFree"/>)를 차례로 돌려 이보다 오래 걸리면 나란히 돌린다. 가설이다.
    /// </summary>
    static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(300);

    /// <summary>나란히 돌릴 때의 스레드 수의 한도. 기다리기만 하는 사례가 많으면 코어보다 많아야 빨라진다. 가설이다.</summary>
    const int MostThreads = 64;

    /// <summary>
    /// 앱을 다시 도는 동안 스레드 풀이 곧바로 늘리는 스레드 수의 한도. 제 차례를 기다리는 동기 테스트는 스레드를 붙잡으므로, 풀이 천천히 늘면 차례인 것이 이어질 스레드가 없다. 가설이다.
    /// </summary>
    const int MostWaiting = 256;

    readonly Dictionary<string, Action> calls = [with(StringComparer.Ordinal)];
    readonly MethodInfo? main = Assembly.GetEntryAssembly()?.EntryPoint;
    volatile Dictionary<string, HeldFailure> replayed = [];

    public Replays()
    {
        var planned = StubPlan.Current!.Properties.Select(static p => p.Assembly).ToHashSet(StringComparer.Ordinal);
        Tests = [.. AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && planned.Contains(a.GetName().Name!)).Append(Assembly.GetEntryAssembly()).OfType<Assembly>().Distinct()];
        foreach (var (id, call) in Tests.SelectMany(static test => DirectCalls.In(test))) calls.TryAdd(id, call);
    }

    /// <summary>property가 있는, 이 프로세스가 불러온 어셈블리와 앱.</summary>
    public IReadOnlyList<Assembly> Tests { get; }

    /// <summary>검사가 이 property에 닿았다. 되풀이할 것이면 그 자리다.</summary>
    public Visit? Arrive(string id) => replayed.TryGetValue(id, out var held) ? held.Arrive() : null;

    /// <summary>
    /// 이 property들을 처음부터 한 번 돌린다. 무엇을 처음부터 돌릴지는 <see cref="Judge.IsReplaying"/>이 가린다. 한 번도 닿지 않은 것은 바로 부르지 않는다: 사용자가 건너뛰게 한 테스트일 수 있다.
    /// </summary>
    public void Run(IReadOnlyCollection<string> ids)
    {
        List<string> direct = [.. ids.Where(id => calls.ContainsKey(id) && StubRun.SightOf(id) is not null)];
        foreach (var id in direct) Call(id, calls[id], limit: null);
        if (direct.Count < ids.Count) Enter([.. ids.Except(direct)]);
    }

    /// <summary>
    /// 앞선 테스트가 실패하면 프레임워크가 건너뛰는 테스트인가(TUnit의 DependsOn). 틀린 코드에서 닿지 않았어도, 앞선 것이 통과하면 닿는다.
    /// </summary>
    public bool Depends(string id) => MethodOf(id) is { } method && method.CustomAttributes.Concat(method.DeclaringType!.CustomAttributes).Any(static a => a.AttributeType.Name.StartsWith("DependsOn", StringComparison.Ordinal));

    MethodInfo? MethodOf(string id) => StubPlan.Current!.Properties.FirstOrDefault(p => p.Id == id) is { } property && Tests.FirstOrDefault(t => t.GetName().Name == property.Assembly) is { } test
        ? DirectCalls.MethodOf(test.ManifestModule, property) : null;

    /// <summary>앱이 끝에 맡긴 일을 하고, 앱의 정적 상태와 이 호스트가 고친 파일을 처음으로 되돌린다.</summary>
    public void Renew()
    {
        HashSet<Assembly> own = [.. BodySwitch.Products, .. Tests];
        BodySwitch.Clean(() => Exits.Run(own));
        // 다시 도는 정적 생성자가 여는 파일도 새 상태의 것이어야 한다.
        StubShadow.Renew();
        Statics.Renew(own);
    }

    /// <summary>저마다 그 토막들을 되풀이하고, 바라던 것과 어긋난 것을 가린다(<see cref="HeldFailure.Close"/>). 어느 코드에서 돌지는 부르는 쪽이 먼저 정한다(<see cref="BodySwitch"/>).</summary>
    public void Repeat(IReadOnlyList<HeldFailure> held, Func<HeldFailure, IReadOnlyList<Step>> steps)
    {
        List<HeldFailure> inside = [.. held.Where(one => !calls.ContainsKey(one.Id))], direct = [.. held.Except(inside)];
        replayed = held.ToDictionary(static one => one.Id, StringComparer.Ordinal);
        if (inside.Count > 0) RepeatInside(inside, steps);
        // 바깥이나 정적 상태에 닿을 수 있는 것은 하나씩 돌린다. 나란히 돌면 서로의 데이터를 본다.
        foreach (var one in direct.Where(static one => !one.IsFree))
        {
            one.Expect(steps(one), staged: BodySwitch.IsPaired);
            Call(one);
            one.Close();
        }

        RepeatFree(direct.FindAll(static one => one.IsFree), steps);
        replayed = [];
    }

    /// <summary>픽스처가 있는 것. 앱을 한 번 더 돌면 모두 제자리에서 돈다.</summary>
    void RepeatInside(List<HeldFailure> inside, Func<HeldFailure, IReadOnlyList<Step>> steps)
    {
        foreach (var one in inside) one.Expect(steps(one), staged: BodySwitch.IsPaired);
        ThreadPool.GetMinThreads(out var workers, out var ports);
        ThreadPool.SetMinThreads(Math.Max(workers, Math.Min(MostWaiting, workers + inside.Count)), ports);
        Enter([.. inside.Select(static one => one.Id)]);
        ThreadPool.SetMinThreads(workers, ports);
        // 프레임워크가 시간 한도로 버린 자리는 앱이 끝난 뒤에도 돌거나 차례를 기다릴 수 있다. 도는 것이 끝나기를 기다린다. 사례마다 한도가 있다.
        foreach (var one in inside) one.Stop();
        BodySwitch.Stage.Wait();
        BodySwitch.Stage.Release();
        foreach (var one in inside) one.Close();
    }

    /// <summary>이웃과 나누는 것이 없는 것. 오래 걸리면 나란히 돌린다.</summary>
    void RepeatFree(List<HeldFailure> free, Func<HeldFailure, IReadOnlyList<Step>> steps)
    {
        if (free.Count == 0) return;
        using var sharing = BodySwitch.Share();
        foreach (var one in free) one.Expect(steps(one), staged: false);
        var next = -1;
        if (free.Count == 1 || StubPlan.Current!.Single || TimeSpan.FromTicks(free.Sum(static one => one.Run.Took.Ticks * one.Runs)) <= Budget)
        {
            Work();
        }
        else
        {
            List<Thread> threads = [.. Enumerable.Range(0, Math.Min(free.Count, MostThreads)).Select(_ => new Thread(Work) { IsBackground = true, Name = "Proofmark" })];
            foreach (var thread in threads) thread.Start();
            foreach (var thread in threads) thread.Join();
        }

        foreach (var one in free)
        {
            one.Close();
            if (one.Misfit != ResultFormat.Endless || one.IsCut) continue;
            // 나란히 도느라 한도를 넘겼을 수 있다. 끝나지 않는 것은 다시 해도 끝나지 않는다.
            one.Reset();
            one.Expect(steps(one), staged: false);
            Call(one);
            one.Close();
        }

        void Work()
        {
            for (var at = Interlocked.Increment(ref next); at < free.Count; at = Interlocked.Increment(ref next)) Call(free[at]);
        }
    }

    /// <summary>
    /// 이어 돌려서는 갈리지 않은 것을 혼자, 새 상태마다 한 코드에서 돌린다(<see cref="Repeats.Orders"/>). 준비가 받아 둔 답만 보는 property는 온 프로그램이 틀려야 실패하고, 이웃이 남긴 것이나 앞의
    /// 되풀이가 남긴 것 때문에 원래 코드에서 실패한 것은 새 상태에서 통과한다. 두 코드의 차이가 코드뿐이도록, 어느 쪽이든 이 property가 처음으로 돈다.
    /// <para>
    /// 온 프로그램이 틀린 데서도 통과하면, 처음의 실패는 이웃이 남긴 것 때문이었다. 약한 것이다. 이 property의 테스트만 고르지 못해 이웃이 함께 돌았고 그 이웃이 틀린 코드에서만 도중에 끝났으면, 그것이 남긴 것 때문인지 갈리지 않는다.
    /// </para>
    /// </summary>
    public void RepeatAlone(HeldFailure one)
    {
        var isAmong = !calls.ContainsKey(one.Id) && Selecting([one.Id]) is null;
        Strays wrong = new(Tests), original = new(Tests);
        one.Reset();
        foreach (var code in Repeats.Orders(one))
        {
            StubRun.ForgetUnowned();
            StubRun.SightOf(one.Id)!.Fault = null;
            if (isAmong) StubRun.Strays = code == StepCode.Original ? original : wrong;
            for (var shifts = 0; !Alone(one, code); shifts++)
            {
                one.Reset();
                if (shifts < StubShadow.MostShifts) continue;
                one.Break();
                break;
            }

            one.Around = StubRun.Unowned.Traces;
            if (one.HasPassed) one.Ignore();
            if (one.Misfit is not null) break;
        }

        StubRun.Strays = null;
        if (wrong.Exceeds(original)) one.Break();
    }

    /// <summary>메모리만 쓰므로, 앱의 어셈블리를 새로 불러온 문맥에서 이웃과 따로 돌릴 수 있는가.</summary>
    public bool IsSeparate(HeldFailure one) => one is { IsClosed: true, Test: not null } && calls.ContainsKey(one.Id);

    /// <summary>새 상태 하나. 도중에 보낸 것의 자리가 바뀌었으면 거짓이고, 여기서 본 것은 쓰지 않는다.</summary>
    bool Alone(HeldFailure one, StepCode code)
    {
        // 정적 생성자는 되돌리는 자리에서 바로 돈다. 그 답도 이 상태의 것이어야 한다.
        if (code == StepCode.Original) BodySwitch.Pair();
        else BodySwitch.Use(one.Under, one.IsTimed ? ResultFormat.WaySwapped : ResultFormat.WayBlank);
        IReadOnlyList<Step> steps = [new(code, 1)];
        if (IsSeparate(one))
        {
            // 메모리만 쓰는 것은 앱의 어셈블리를 새 문맥에 새로 불러와 돌린다.
            Statics.Begin();
            replayed = new() { [one.Id] = one };
            one.Expect(steps, staged: BodySwitch.IsPaired);
            using (DirectCalls.InWorld(one.Test!, one.Id, out var call))
                if (call is not null) Call(one.Id, call, one.Limit * one.Runs);
            one.Close();
            replayed = [];
        }
        else
        {
            // 새 문맥에 불러올 수 없는 것(픽스처가 있거나 바깥에 닿는다)은 정적 필드를 비우고 정적 생성자를 다시 돌리고 파일을 처음 내용으로 되돌린 데서 돌린다.
            Renew();
            Repeat([one], _ => steps);
            if (StubShadow.TakeShift()) return false;
        }

        if (Statics.IsBroken) one.Break();
        return true;
    }

    /// <summary>이 property들의 테스트만 부르는 인자. 이름으로 고를 수 없으면 null이다.</summary>
    string[]? Selecting(IReadOnlyCollection<string> ids)
    {
        if (StubPlan.Current is not { Filter: { } filter } plan || main?.GetParameters().Length != 1) return null;
        var tests = plan.Properties.Where(static p => p.Id is not null).ToLookup(static p => p.Id!, static p => p.Tests, StringComparer.Ordinal);
        return ids.All(id => tests[id].Any(static some => some.Count > 0)) ? filter.Of([.. ids.SelectMany(id => tests[id]).SelectMany(static some => some)]) : null;
    }

    /// <summary>앱을 처음부터 한 번 더 돈다. 이 property들의 테스트만 부르고, 고를 수 없으면 처음과 똑같이 부른다.</summary>
    void Enter(IReadOnlyCollection<string> ids)
    {
        try
        {
            if (main?.Invoke(null, main.GetParameters().Length == 0 ? null : [Selecting(ids) ?? Environment.GetCommandLineArgs()[1..]]) is Task task) task.GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // 돌지 못한 것은 결과가 없는 것으로 남는다.
        }
    }

    /// <summary>
    /// 한 번 부른다. 본문은 스스로 끊긴다(<see cref="Endless"/>). 한도에 닿는 것은 생성자처럼 본문 밖에서 끝나지 않는 것이고, 그러면 호스트를 끝낸다: CLI가 그것을 빼고 다시 띄운다.
    /// </summary>
    static void Call(string id, Action call, TimeSpan? limit)
    {
        var slot = Alive.Begin(id);
        using (limit is { } most ? Endless.Kill(most, slot) : null) call();
        Alive.End(slot);
    }

    void Call(HeldFailure held) => Call(held.Id, calls[held.Id], held.Limit * held.Runs);
}
