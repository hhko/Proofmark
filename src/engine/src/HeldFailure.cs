using System.Reflection;
using Proofmark.Choices;

namespace Proofmark;

/// <summary>
/// 틀린 코드에서 실패한 사례 하나(#268). 바로 결과로 적지 않고 붙잡아 두었다가, 같은 입력을 틀린 코드에서 여러 번, 원래 코드에서 여러 번 더 돌린다. 틀린 코드에서는 늘 같은 실패이고 원래 코드에서는
/// 늘 통과할 때만 그 실패가 틀린 답 때문이다. 언제 어느 코드에서 돌릴지는 <see cref="Judgement"/>가 정한다.
/// <para>
/// 테스트 프레임워크는 한 메서드를 여러 번 부를 수 있다(되풀이 특성, 인자가 있는 테스트 클래스). 그때마다 새 자리(<see cref="Visit"/>)다. 원래 코드에서는 모든 자리가 통과해야 하고, 틀린 코드에서는
/// 한 자리라도 늘 실패하면 된다. 실패한 자리만 견주려면 어느 자리였는지 알아야 하는데 알 수 없다. 아무 자리나 견주면, 혼자 실패하는 자리의 실패를 다른 자리의 통과와 견주어 약한 property를
/// 증명하게 된다.
/// </para>
/// </summary>
/// <param name="run">실패한 실행.</param>
/// <param name="thrown">테스트 프레임워크에 던질 예외.</param>
/// <param name="result">다시 실패했을 때 적을 결과.</param>
/// <param name="test">property가 있는 어셈블리.</param>
internal sealed class HeldFailure(PropertyRun run, PropertyFailedException thrown, PropertyResult result, Assembly? test)
{
    /// <summary>되풀이하는 사례의 한도는 적어도 이만큼이다. 이 값과 배수는 가설이다.</summary>
    static readonly TimeSpan LeastLimit = TimeSpan.FromSeconds(5);

    readonly Lock gate = new();
    readonly List<Tally> tallies = [];
    readonly Traces shared = StubRun.Unowned.Traces;
    (bool Off, int Count, int Luck, bool Direct)? expected;

    public string Id => run.PropertyId;

    public PropertyRun Run => run;

    public PropertyFailedException Thrown => thrown;

    public Assembly? Test => test;

    /// <summary>이 property의 코드가 닿을 수 있는 것.</summary>
    public PropertyReach Reach { get; } = StubPlan.Current!.ReachOf(run.PropertyId);

    /// <summary>
    /// 되풀이할 수. 틀린 코드에서 돌릴 것과 원래 코드에서 돌릴 것을 더한 것이다(<see cref="Repeats"/>).
    /// </summary>
    public int Trials { get; } = Repeats.Count(run.Examples, run.Took);

    /// <summary>이 실패가 난 틀린 코드.</summary>
    public WrongCode Under { get; } = Judge.Code;

    /// <summary>그 틀린 코드에서 이 property가 본 것. 되풀이하면서 보는 것도 여기에 더한다.</summary>
    public Traces Seen { get; } = StubRun.SightOf(run.PropertyId)!.Traces;

    /// <summary>이 실패가 나기 전에 앱의 정적 생성자 하나가 예외로 끝났다(<see cref="Statics.IsBroken"/>). 증거로 쓰지 않는다.</summary>
    public bool IsBroken { get; } = Statics.IsBroken;

    /// <summary>단언의 실패인가. 아니면 되풀이해도 거부가 되지 않는다.</summary>
    public bool IsRefuted => result.Assertion;

    /// <summary>되풀이가 바라던 것과 어긋난 첫 까닭(<see cref="ResultFormat.Misfit"/>의 값).</summary>
    public string? Misfit { get; private set; }

    /// <summary>그 어긋남이 틀린 코드에서 통과한 것이었는가.</summary>
    public bool HasPassed { get; private set; }

    /// <summary>처음 실패한 틀린 코드에서 되풀이하니 통과했다. 그 코드를 알아채지 못하는 것이므로 새 상태에서 더 보지 않는다.</summary>
    public bool IsWeak { get; set; }

    /// <summary>단언으로 실패했고 아직 어긋난 것이 없다.</summary>
    public bool Holds => IsRefuted && Misfit is null && !IsBroken;

    /// <summary>적으면 거부로 셀 수 있는 것인가.</summary>
    public bool Counts => Holds && Seen.IsClean;

    /// <summary>틀린 코드에서 끝나지 않는다. 되풀이하면 그때마다 한도만큼 기다린다.</summary>
    public bool IsEndless => thrown.InnerException is EndlessCaseException || Misfit == ResultFormat.Endless;

    /// <summary>되풀이하는 사례 하나의 한도.</summary>
    public TimeSpan Limit => run.Took * 5 is var scaled && scaled > LeastLimit ? scaled : LeastLimit;

    /// <summary>되풀이마다 그 앞에서 쉬는 시간의 한도(밀리초).</summary>
    public int Gap { get; set; }

    /// <summary>원래 코드에서 되풀이할 때마다 몇 자리가 있었는지, 가장 적은 것. 되풀이한 적이 없으면 0이다.</summary>
    int places;

    /// <summary>
    /// 이제부터 도는 자리마다, 원래 코드(<paramref name="off"/>)면 <paramref name="count"/>번 모두 통과해야 하고 틀린 코드면 <paramref name="count"/>번 처음처럼 실패해야 한다. 틀린
    /// 코드에서는 <paramref name="luck"/>번까지 통과해도 된다. 통과는 세지 않으므로 마지막은 늘 실패다. <paramref name="direct"/>면 메서드를 한 번 부를 때마다 한 번씩만 돌리고, 그것들이 한 자리다.
    /// </summary>
    public void Expect(bool off, int count, int luck, bool direct)
    {
        lock (gate)
        {
            tallies.Clear();
            expected = (off, count, luck, direct);
            if (direct) tallies.Add(new(off, count, luck));
        }
    }

    /// <summary>검사가 이 property에 닿았다. 되풀이할 차례면 그 자리를 돌려준다.</summary>
    public Visit? Arrive()
    {
        lock (gate)
        {
            if (expected is not var (off, count, luck, direct)) return null;
            if (direct) return new(this, tallies[0], most: 1);
            Tally own = new(off, count, luck);
            tallies.Add(own);
            return new(this, own, most: int.MaxValue);
        }
    }

    /// <summary>바로 부르는 자리에 되풀이가 남았는가.</summary>
    public bool GoesOn
    {
        get
        {
            lock (gate) return tallies is [{ GoesOn: true }, ..];
        }
    }

    /// <summary>지금까지의 되풀이가 이미 어긋났는가.</summary>
    public bool IsOut
    {
        get
        {
            lock (gate) return tallies.Count > 0 && tallies.TrueForAll(static t => t.Misfit is not null);
        }
    }

    /// <summary>되풀이할 차례가 끝났다. 어긋난 것이 있으면 <see cref="Misfit"/>에 남긴다. <paramref name="timed"/>면 틀린 코드가 답만 바꾼 차례였다.</summary>
    public void Close(bool timed)
    {
        lock (gate)
        {
            if (expected is not var (off, _, _, _)) return;
            expected = null;
            foreach (var tally in tallies) tally.Close();
            if (off) places = places == 0 ? tallies.Count : Math.Min(places, tallies.Count);
            if (Misfit is not null) return;
            if (tallies.Count == 0)
            {
                Misfit = ResultFormat.NotRunAgain;
                return;
            }

            // 원래 코드에서는 한 자리라도, 틀린 코드에서는 모든 자리가 어긋나야 어긋난 것이다.
            if ((off ? tallies.Find(static t => t.Misfit is not null) : tallies.Exists(static t => t.Misfit is null) ? null : tallies[0]) is not { Misfit: { } why } wrong) return;
            HasPassed = wrong.IsPass;
            Misfit = HasPassed && timed ? ResultFormat.OnlyTime : why;
        }
    }

    /// <summary>앞의 어긋남을 잊는다. 새 상태에서 다시 본다.</summary>
    public void Reset() => (Misfit, HasPassed) = (null, false);

    /// <summary>상태를 처음으로 되돌리지 못한 채 돌았다.</summary>
    public void Break() => Misfit ??= ResultFormat.NotRenewed;

    /// <summary>
    /// 이것을 결과로 적는다. <paramref name="last"/>는 원래 코드에서 픽스처와 정적 초기화가 본 것이다. 거부로 가려졌으면 픽스처가 막힌 일은 적지 않는다: 원래 코드에서는 통과했으므로 그 탓이 아니다. 다른
    /// 클래스의 픽스처일 수도 있다.
    /// </summary>
    public void Write(Traces last)
    {
        var why = IsEndless ? ResultFormat.Endless : IsBroken ? ResultFormat.NotRenewed : IsRefuted ? Misfit : null;
        run.Write(result with { Assertion = Holds, Compared = Holds, Misfit = why, Runs = places, Seen = Seen.With(blocks: !Holds, shared, last) });
    }

    /// <summary>한 자리의 되풀이를 센다.</summary>
    internal sealed class Tally(bool off, int count, int luck)
    {
        int left = count, luck = luck;

        public string? Misfit { get; private set; }

        /// <summary>틀린 코드에서 통과해서 어긋났는가.</summary>
        public bool IsPass { get; private set; }

        public bool GoesOn => left > 0 && Misfit is null;

        /// <summary>한 번 돌았다. <paramref name="same"/>은 처음과 같은 실패인지다.</summary>
        public void End(bool passed, bool same, bool endless)
        {
            if (!off && passed && luck > 0)
            {
                luck--;
                return;
            }

            left--;
            if (off ? passed : same) return;
            Misfit = endless ? ResultFormat.Endless : off ? ResultFormat.FailsOnOriginal : ResultFormat.NotRepeated;
            IsPass = !off && passed;
        }

        /// <summary>바란 만큼 돌지 않았으면 어긋난 것이다.</summary>
        public void Close()
        {
            if (GoesOn) Misfit = ResultFormat.NotRunAgain;
        }
    }
}

/// <summary>틀린 코드에서 통과한 실행 하나. <paramref name="Counts"/>가 거짓이면 까닭으로 쓰지 않는다: 앱의 정적 생성자 하나가 예외로 끝난 뒤였다.</summary>
internal sealed record HeldPass(PropertyRun Run, PropertyResult Result, bool Counts)
{
    readonly Traces seen = StubRun.SightOf(Run.PropertyId)!.Traces, shared = StubRun.Unowned.Traces;

    /// <summary>이것을 결과로 적는다. <paramref name="called"/>가 거짓이면 바뀐 메서드를 하나도 지나지 않았다.</summary>
    public void Write(bool called) => Run.Write(Result with { NotCalled = !called, Seen = seen.With(blocks: true, shared) });
}

/// <summary>붙잡아 둔 사례를 되풀이하는 자리 하나. 자리마다 제 입력과 관찰을 가지므로, 프레임워크가 같은 메서드를 나란히 불러도 섞이지 않는다.</summary>
internal sealed class Visit(HeldFailure held, HeldFailure.Tally tally, int most)
{
    int left = most;

    /// <summary>동기 본문을 바란 만큼 되풀이한다.</summary>
    public void Repeat(Action<Drawer> body)
    {
        var outer = StubRun.Enter(held.Id);
        try
        {
            while (Next() is var (drawer, source))
            {
                var rejoin = held.Run.Isolate();
                var watch = AsyncVoidWatch.Enter();
                Exception? error;
                try
                {
                    error = Prop.InvokeWithin(body, drawer, held.Limit);
                }
                finally
                {
                    watch.Exit();
                    watch.Detach();
                }

                End(drawer, source, error ?? rejoin?.Invoke(), watch);
            }
        }
        finally
        {
            StubRun.Leave(outer);
        }
    }

    /// <summary>비동기 본문을 바란 만큼 되풀이한다.</summary>
    public async Task RepeatAsync(Func<Drawer, CancellationToken, Task> body, CancellationToken cancellationToken)
    {
        // async 메서드 안의 AsyncLocal은 부른 쪽으로 나가지 않으므로 되돌리지 않는다.
        StubRun.Enter(held.Id);
        try
        {
            while (Next() is var (drawer, source))
            {
                var rejoin = held.Run.Isolate();
                var watch = AsyncVoidWatch.Enter(AsyncVoidWatch.OriginalOf(SynchronizationContext.Current));
                Exception? error = null;
                try
                {
                    Task pending;
                    try
                    {
                        pending = Prop.StartWithin(body, drawer, cancellationToken, held.Limit);
                    }
                    finally
                    {
                        watch.Exit();
                    }

                    await Endless.Within(pending, held.Limit).ConfigureAwait(false);
                    await pending.ConfigureAwait(false);
                }
                catch (Exception cause)
                {
                    error = cause;
                }

                watch.Detach();
                End(drawer, source, error ?? rejoin?.Invoke(), watch);
            }
        }
        finally
        {
            StubRun.Ended(StubRun.Sight);
        }
    }

    /// <summary>되풀이가 남았으면 처음 실패한 사례를 처음부터 다시 만든다.</summary>
    (Drawer Drawer, ChoiceSource Source)? Next()
    {
        if (left-- <= 0 || !tally.GoesOn) return null;
        if (held.Gap > 0) Thread.Sleep(Random.Shared.Next(held.Gap));
        var source = held.Run.FailedSource();
        Refutations.BeginCase();
        return (new(source, ChoiceSource.MainLane, []), source);
    }

    void End(Drawer drawer, ChoiceSource source, Exception? error, AsyncVoidWatch watch)
    {
        Refutations.EndCase();
        tally.End(error is null && !watch.Started, !watch.Started && held.Run.FailedAgain(error, drawer, source), error is EndlessCaseException);
    }
}
