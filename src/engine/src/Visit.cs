using System.Diagnostics;
using Proofmark.Choices;

namespace Proofmark;

/// <summary>
/// 붙잡아 둔 사례를 되풀이하는 자리 하나. 테스트 프레임워크가 그 테스트를 부른 그 자리에서, 픽스처가 살아 있는 채로 모든 토막(<see cref="Step"/>)을 이어 돈다. 자리마다 제 입력과 관찰을 가지므로,
/// 프레임워크가 같은 메서드를 나란히 불러도 섞이지 않는다.
/// <para>
/// 견주는 때(<see cref="BodySwitch.IsPaired"/>)에는 준비와 이웃이 모두 원래 코드에서 돌고, 이 자리의 틀린 토막에서만 이 사례가 부르는 제품이 틀리다. 그래서 준비가 틀려서 난 실패와 이웃이 남긴 것
/// 때문에 난 실패는 여기서 되풀이되지 않는다. 틀린 답을 받고도 통과하면 그 답을 보지 않는 약한 property다. 틀린 답을 받지 않고 통과했으면, 준비가 받아 둔 답을 보는 것일 수 있다: 새 상태에서 따로
/// 본다(<see cref="Replays.RepeatAlone"/>).
/// </para>
/// </summary>
/// <param name="held">되풀이할 실패.</param>
/// <param name="steps">차례로 돌릴 토막들.</param>
/// <param name="staged">한 번에 한 자리씩 도는 때인가.</param>
internal sealed class Visit(HeldFailure held, IReadOnlyList<Step> steps, bool staged)
{
    /// <summary>
    /// 스레드의 수를 정해 두는 문맥(xUnit). 비동기 본문이 이어질 스레드를 차례를 기다리는 동기 테스트들이 모두 붙잡으면 아무도 나아가지 못한다. 그래서 되풀이할 때는 여기에 넘기지 않고 스레드 풀에서 돈다.
    /// 화면의 스레드처럼 테스트가 필요해서 둔 문맥은 그대로 쓴다.
    /// </summary>
    static readonly HashSet<string> Crowded = [with(StringComparer.Ordinal), "MaxConcurrencySyncContext", "AsyncTestSyncContext"];

    /// <summary>한 번 돌린 끝. Same은 처음과 같은 실패인지다.</summary>
    readonly record struct End(bool Passed, bool Same, bool Endless);

    readonly bool paired = BodySwitch.IsPaired;
    Func<Drawer, CancellationToken, Task> body = null!;
    PropertySight sight = null!;
    SynchronizationContext? original;
    CancellationToken cancelled;

    /// <summary>처음 어긋난 까닭.</summary>
    public string? Misfit { get; private set; }

    /// <summary>틀린 코드에서 통과해서 어긋났는가.</summary>
    public bool IsPass { get; private set; }

    /// <summary>사례 안에서 틀린 답을 받고도 통과했는가.</summary>
    public bool Ignores { get; private set; }

    /// <summary>원래 코드에서 실패했는가.</summary>
    public bool IsOriginalLost => Misfit is not null && lost == StepCode.Original;

    /// <summary>토막을 끝까지 돌았거나 어긋난 것을 보았는가.</summary>
    public bool IsDone { get; private set; }

    public bool HasOriginal => steps.Any(static s => s.Code == StepCode.Original);

    StepCode lost;

    /// <summary>동기 본문을 되풀이한다. 부른 스레드에서 돈다.</summary>
    public void Repeat(Action<Drawer> body)
    {
        this.body = (drawer, _) =>
        {
            body(drawer);
            return Task.CompletedTask;
        };
        original = Original();
        if (staged) BodySwitch.Stage.Wait(CancellationToken.None);
        // 기다리는 데가 없으므로 이 스레드에서 끝까지 돈다.
        Go().GetAwaiter().GetResult();
    }

    /// <summary>비동기 본문을 되풀이한다. 차례를 기다리는 동안 스레드를 붙잡지 않는다.</summary>
    public async Task RepeatAsync(Func<Drawer, CancellationToken, Task> body, CancellationToken cancellationToken)
    {
        (this.body, cancelled) = (body, cancellationToken);
        original = Original();
        if (staged) await BodySwitch.Stage.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        await Go().ConfigureAwait(false);
    }

    static SynchronizationContext? Original() => AsyncVoidWatch.OriginalOf(SynchronizationContext.Current) is { } context && !Crowded.Contains(context.GetType().Name) ? context : null;

    /// <summary>차례가 왔다. async 메서드 안의 AsyncLocal은 부른 쪽으로 나가지 않으므로 되돌리지 않는다.</summary>
    async Task Go()
    {
        try
        {
            if (!held.Awaits(this)) return;
            StubRun.Enter(held.Id);
            sight = StubRun.Sight!;
            if (staged) BodySwitch.Holder = sight;
            try
            {
                await Take().ConfigureAwait(false);
            }
            finally
            {
                if (paired) BodySwitch.Wear(sight, null, ResultFormat.WayOriginal, staged);
                StubRun.Ended(sight);
            }
        }
        finally
        {
            if (staged)
            {
                BodySwitch.Holder = null;
                BodySwitch.Stage.Release();
            }
        }
    }

    async Task Take()
    {
        foreach (var step in steps)
        {
            var (luck, ignored) = (step.Luck, false);
            for (var left = step.Count; left > 0;)
            {
                var end = await Once(step.Code, held.Under).ConfigureAwait(false);
                if (cancelled.IsCancellationRequested) return;
                if (step.Code == StepCode.Original ? end.Passed : end.Same)
                {
                    left--;
                    continue;
                }

                if (step.Code == StepCode.Wrong && end.Passed)
                {
                    ignored |= sight.IsAnswered;
                    if (luck-- > 0) continue;
                }

                lost = step.Code;
                IsPass = lost == StepCode.Wrong && end.Passed;
                Misfit = end.Endless ? ResultFormat.Endless : lost == StepCode.Original ? ResultFormat.FailsOnOriginal : ResultFormat.NotRepeated;
                if (paired && lost == StepCode.Wrong)
                {
                    Ignores = IsPass && ignored;
                    if (IsPass && !ignored && !held.Under.IsAll) await Expose().ConfigureAwait(false);
                    // 이웃에게 틀린 코드가 남긴 것을 넘기지 않는다. 원래 코드가 한 번 더 돌면 제자리로 온다.
                    await Once(StepCode.Original, held.Under).ConfigureAwait(false);
                }

                IsDone = true;
                return;
            }
        }

        // 원래 코드만 돈 상태다. 온 프로그램이 틀린 데서 실패한 것이 준비 때문이고, 사례 안의 틀린 답은 보지 않는 것인지 본다. 틀린 코드에서 끝나지 않던 것은 여기서도 끝나지 않을 것이다.
        if (paired && !held.IsCut && steps.All(static s => s.Code == StepCode.Original)) await Expose().ConfigureAwait(false);
        IsDone = true;
    }

    /// <summary>
    /// 준비는 원래 코드가 한 채로, 사례가 부르는 제품을 모두 틀리게 하고 한 번 돌린다. 웹 주소가 200을 답하는지만 보는 테스트는 여기서 틀린 답을 받고도 통과한다. 실패했거나 받은 답이 없으면 여기서 가리지 않는다.
    /// </summary>
    async Task Expose()
    {
        if (!(await Once(StepCode.Wrong, held.Under.Whole).ConfigureAwait(false)).Passed || !sight.IsAnswered) return;
        lost = StepCode.Wrong;
        IsPass = Ignores = true;
        Misfit ??= ResultFormat.NotRepeated;
    }

    /// <summary>처음 실패한 사례를 처음부터 다시 만들어 한 번 돌린다.</summary>
    async Task<End> Once(StepCode code, WrongCode wrong)
    {
        if (paired)
        {
            // 시간을 보는 것에는 원래 코드도 답을 바꾸는 만큼 일하게 한다. 빨라졌거나 늦어져서 실패한 것은 여기서도 실패한다.
            if (code == StepCode.Wrong) BodySwitch.Wear(sight, wrong, held.IsTimed ? ResultFormat.WaySwapped : ResultFormat.WayBlank, staged);
            else if (held.IsTimed) BodySwitch.Wear(sight, held.Under, ResultFormat.WayKept, staged);
            else BodySwitch.Wear(sight, null, ResultFormat.WayOriginal, staged);
        }

        var from = Stopwatch.GetTimestamp() - StubRun.WaitedBy(held.Id);
        var source = held.Run.FailedSource();
        Refutations.BeginCase();
        Drawer drawer = new(source, ChoiceSource.MainLane, []);
        var rejoin = held.Run.Isolate();
        var watch = AsyncVoidWatch.Enter(original);
        Exception? error = null;
        try
        {
            Task pending;
            try
            {
                pending = Prop.StartWithin(body, drawer, cancelled, held.Limit);
            }
            finally
            {
                watch.Exit();
            }

            error = await Endless.Within(pending, held.Limit).ConfigureAwait(false);
            if (error is null) await pending.ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            error = cause;
        }

        watch.Detach();
        error ??= rejoin?.Invoke();
        Refutations.EndCase();
        if (code == StepCode.Original && error is not EndlessCaseException) held.Finish(Stopwatch.GetElapsedTime(from, Stopwatch.GetTimestamp() - StubRun.WaitedBy(held.Id)));
        return new(error is null && !watch.Started, !watch.Started && held.Run.FailedAgain(error, drawer, source), error is EndlessCaseException);
    }
}
