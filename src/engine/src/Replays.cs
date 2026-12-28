using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Proofmark;

/// <summary>
/// property를 다시 돌리는 길(#275). 싼 것부터 쓴다.
/// <list type="bullet">
/// <item>바로 부르기: 픽스처가 없으면 새 인스턴스로 그 메서드만 부른다(<see cref="DirectCalls"/>).</item>
/// <item>앱을 다시 돌기: 앱의 시작점을 한 번 더 부른다. 프레임워크가 픽스처를 새로 만들고, 돌릴 property만 그 자리에서 돈다. 나머지는 본문을 부르지 않고 돌아간다.</item>
/// <item>새 상태에서 돌기: 앞의 둘로 갈리지 않은 것을 앱의 정적 상태까지 새것인 데서 한 번씩 돌린다.</item>
/// </list>
/// 어느 길이든 테스트 플랫폼을 새 프로세스로 띄우지 않는다.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = StubRun.NotTrimmed)]
internal sealed class Replays
{
    /// <summary>
    /// 메모리만 쓰는 것을 차례로 돌려 이보다 오래 걸리면 나란히 돌린다. 가설이다.
    /// </summary>
    static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(300);

    /// <summary>나란히 돌릴 때의 스레드 수의 한도. 기다리기만 하는 사례가 많으면 코어보다 많아야 빨라진다. 가설이다.</summary>
    const int MostThreads = 64;

    /// <summary>
    /// 시간을 볼 수 있는 property의 되풀이 사이에 두는 틈의 한도(밀리초). 되풀이가 시계의 한 눈금에 몰리면 시계의 값으로 갈리는 테스트가 모두 같은 결과를 낸다. Windows의 시계 눈금(15.6ms)보다 크다.
    /// </summary>
    const int Gap = 16;

    /// <summary>새 상태에서 돌릴 때, 원래 코드와 틀린 코드를 하나씩 돌린 뒤 무작위로 더 돌리는 수. 가설이다.</summary>
    const int MoreOrders = 8;

    readonly Dictionary<string, Action> calls = [with(StringComparer.Ordinal)];
    readonly MethodInfo? main = Assembly.GetEntryAssembly()?.EntryPoint;
    volatile Dictionary<string, HeldFailure> replayed = [];

    public Replays()
    {
        var planned = StubPlan.Current!.Properties.Select(static p => p.Assembly).ToHashSet(StringComparer.Ordinal);
        Tests = [.. AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && planned.Contains(a.GetName().Name!)).Append(Assembly.GetEntryAssembly()).OfType<Assembly>().Distinct()];
        foreach (var (id, call) in Tests.SelectMany(DirectCalls.In)) calls.TryAdd(id, call);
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
        foreach (var id in direct) Call(id);
        if (direct.Count < ids.Count) Enter();
    }

    /// <summary>
    /// 앞선 테스트가 실패하면 프레임워크가 건너뛰는 테스트인가(TUnit의 DependsOn). 틀린 코드에서 닿지 않았어도, 앞선 것이 통과하면 닿는다.
    /// </summary>
    public bool Depends(string id) => StubPlan.Current!.Properties.FirstOrDefault(p => p.Id == id) is { } property && Tests.FirstOrDefault(t => t.GetName().Name == property.Assembly) is { } test
        && DirectCalls.MethodOf(test.ManifestModule, property) is { } method && method.CustomAttributes.Concat(method.DeclaringType!.CustomAttributes).Any(static a => a.AttributeType.Name.StartsWith("DependsOn", StringComparison.Ordinal));

    /// <summary>앱의 정적 상태와, 이 호스트가 고친 파일을 처음으로 되돌린다.</summary>
    public void Renew()
    {
        Statics.Renew([.. BodySwitch.Products.Concat(Tests).Distinct()]);
        StubShadow.Renew();
    }

    /// <summary>
    /// 저마다 <paramref name="count"/>번 되풀이하고, 바라던 것과 어긋난 것을 가린다. 한 번에 도는 것들은 같은 틀린 코드의 것이다. <paramref name="timed"/>면 틀린 코드는 원래 본문을 끝까지 돌리고 답만
    /// 바꾸고, 원래 코드도 그만큼 일한다: 빨라졌거나 늦어져서 실패한 것은 어긋난다.
    /// </summary>
    public void Repeat(IReadOnlyList<HeldFailure> held, bool off, bool timed, Func<HeldFailure, int> count)
    {
        if (held.Count == 0) return;
        Wear(held[0].Under, off, timed);
        foreach (var one in held) Expect(one);
        List<HeldFailure> inside = [.. held.Where(one => !calls.ContainsKey(one.Id))], direct = [.. held.Except(inside)];
        // 시간을 볼 수 있는 것은 시간에 걸쳐 흩는다. 쉬고 나면 조금 느리므로 틀린 코드와 원래 코드에 똑같이 한다.
        foreach (var one in inside) one.Gap = timed ? Math.Clamp(20 * Gap / inside.Count, 1, Gap) : 0;
        if (inside.Count > 0)
        {
            replayed = inside.ToDictionary(static one => one.Id, StringComparer.Ordinal);
            Enter();
        }

        replayed = direct.ToDictionary(static one => one.Id, StringComparer.Ordinal);
        if (timed)
        {
            // 한 바퀴마다 한 번만 쉰다.
            while (direct.FindAll(static one => one.GoesOn) is { Count: > 0 } left)
            {
                Thread.Sleep(Random.Shared.Next(Gap));
                foreach (var one in left) Call(one);
            }
        }
        else
        {
            // 바깥에 닿을 수 있는 것은 하나씩 돌린다. 나란히 돌면 서로의 데이터를 본다.
            foreach (var one in direct.Where(static one => !IsClosed(one))) Finish(one);
            Together(direct.FindAll(IsClosed));
        }

        foreach (var one in held) one.Close(timed);
        replayed = [];

        void Expect(HeldFailure one) => one.Expect(off, count(one), Repeats.Luck(one, count(one)), direct: calls.ContainsKey(one.Id));

        void Finish(HeldFailure one)
        {
            while (one.GoesOn) Call(one);
        }

        // 메모리만 쓰는 것. 오래 걸리면 나란히 돌린다.
        void Together(List<HeldFailure> closed)
        {
            if (closed.Count > 1 && Sum(closed) > Budget && !StubPlan.Current!.Single)
            {
                var next = -1;
                List<Thread> threads = [.. Enumerable.Range(0, Math.Min(closed.Count, MostThreads)).Select(_ => new Thread(() =>
                {
                    for (var at = Interlocked.Increment(ref next); at < closed.Count; at = Interlocked.Increment(ref next)) Finish(closed[at]);
                }) { IsBackground = true, Name = "Proofmark" })];
                foreach (var thread in threads) thread.Start();
                foreach (var thread in threads) thread.Join();
                // 나란히 돌아 서로 방해했을 수 있다. 어긋난 것을 하나씩 다시 본다. 실행마다 달라지는 값에 닿는 것은 다시 보지 않는다: 될 때까지 다시 하는 것이 된다.
                closed = closed.FindAll(static one => one.IsOut && !one.Reach.HasFlag(PropertyReach.Varies));
                if (Sum(closed) > 5 * Budget) return;
                foreach (var one in closed) Expect(one);
            }

            foreach (var one in closed) Finish(one);
        }

        TimeSpan Sum(List<HeldFailure> some) => TimeSpan.FromTicks(some.Sum(one => one.Run.Took.Ticks * count(one)));
    }

    /// <summary>
    /// 원래 코드에서도 실패한 것을 새 상태마다 한 번씩 다시 본다. 테스트가 정적 상태에 받아 둔 틀린 답 때문일 수도 있고, 제품과 상관없는 실패일 수도 있다.
    /// </summary>
    public void RepeatInNewStates(IReadOnlyList<HeldFailure> held)
    {
        List<HeldFailure> closed = [.. held.Where(one => IsClosed(one) && calls.ContainsKey(one.Id) && one.Test is not null)];
        foreach (var some in closed.GroupBy(static one => one.Test!)) RepeatInWorlds(some.Key, [.. some]);
        List<HeldFailure> rest = [.. held.Except(closed)];
        if (rest.Count > 0) RepeatRenewed(rest);
    }

    /// <summary>
    /// 메모리만 쓰는 것은 앱의 어셈블리를 새 문맥에 새로 불러와 돌린다. 실행마다 달라지는 값에 닿지 않으면 한 번씩으로 결과가 정해지고, 닿는 것은 무작위 순서로 더 돌린다.
    /// </summary>
    void RepeatInWorlds(Assembly test, List<HeldFailure> held)
    {
        foreach (var one in held) one.Reset();
        var lucky = held.FindAll(static one => (one.Reach & (PropertyReach.Varies | PropertyReach.Timed)) != 0);
        var orders = Repeats.Orders(lucky.Count > 0 ? MoreOrders : 0);
        for (var at = 0; at < orders.Count; at++)
        {
            var some = (at < 2 ? held : lucky).FindAll(static one => one.Misfit is null);
            if (some.Count == 0) continue;
            Wear(held[0].Under, orders[at], timed: false);
            Statics.Begin();
            var world = DirectCalls.InWorld(test);
            replayed = some.ToDictionary(static one => one.Id, StringComparer.Ordinal);
            foreach (var timed in (bool[])[false, true])
            {
                var these = some.FindAll(one => IsTimed(one) == timed);
                if (timed && these.Count > 0) Wear(held[0].Under, orders[at], timed);
                foreach (var one in these)
                {
                    one.Expect(orders[at], count: 1, luck: 0, direct: true);
                    if (world.TryGetValue(one.Id, out var call)) Call(one.Id, call, 2 * one.Limit);
                    one.Close(timed);
                    if (Statics.IsBroken) one.Break();
                }
            }

            replayed = [];
        }
    }

    /// <summary>
    /// 새 문맥에 불러올 수 없는 것(픽스처가 있거나 바깥에 닿는다)은 정적 필드를 비우고 정적 생성자를 다시 돌리고 파일을 처음 내용으로 되돌린 데서 돌린다. 덜 되돌려진 것이 있어도 틀리게 증명하지는 않는다: 차례가
    /// 무작위이므로, 제품과 상관없는 결과는 그 차례와 우연히 맞아야 한다. 증명을 잃을 뿐이다.
    /// </summary>
    void RepeatRenewed(List<HeldFailure> held)
    {
        foreach (var one in held) one.Reset();
        foreach (var off in Repeats.Orders(MoreOrders))
        {
            var open = held.FindAll(static one => one.Misfit is null);
            for (var shifts = 0; open.Count > 0; shifts++)
            {
                // 정적 생성자는 되돌리는 자리에서 바로 돈다. 그 답도 이 상태의 것이어야 한다.
                Wear(held[0].Under, off, timed: false);
                Renew();
                foreach (var timed in (bool[])[false, true]) Repeat(open.FindAll(one => IsTimed(one) == timed), off, timed, static _ => 1);
                var shifted = StubShadow.TakeShift();
                if (shifted && shifts < StubShadow.MostShifts)
                {
                    foreach (var one in open) one.Reset();
                    continue;
                }

                if (shifted || Statics.IsBroken) open.ForEach(static one => one.Break());
                break;
            }
        }
    }

    public static bool IsTimed(HeldFailure held) => held.Reach.HasFlag(PropertyReach.Timed);

    public static bool IsClosed(HeldFailure held) => held.Reach.HasFlag(PropertyReach.Closed);

    /// <summary>제품이 할 일을 정한다. <paramref name="off"/>면 원래 답을 준다.</summary>
    static void Wear(WrongCode code, bool off, bool timed)
    {
        if (timed) BodySwitch.Use(code, off ? ResultFormat.WayKept : ResultFormat.WaySwapped);
        else BodySwitch.Use(off ? null : code, off ? ResultFormat.WayOriginal : ResultFormat.WayBlank);
    }

    /// <summary>앱을 처음부터 한 번 더 돈다.</summary>
    void Enter()
    {
        try
        {
            if (main?.Invoke(null, main.GetParameters().Length == 0 ? null : [Environment.GetCommandLineArgs()[1..]]) is Task task) task.GetAwaiter().GetResult();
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
        using (limit is { } most ? Endless.Kill(most) : null) call();
        Alive.End(slot);
    }

    void Call(string id) => Call(id, calls[id], limit: null);

    void Call(HeldFailure held) => Call(held.Id, calls[held.Id], 2 * held.Limit);
}
