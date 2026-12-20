using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Proofmark.Choices;

namespace Proofmark;

/// <summary>Settings for one run of a property.</summary>
/// <remarks>property 실행의 설정.</remarks>
public sealed record PropertyOptions
{
    /// <summary>The default number of cases to check.</summary>
    /// <remarks>검사할 사례의 기본 수. 값은 가설이다. 축소 벤치마크에서 200, 500, 1000과 견주고 그대로 두었다(Q482). 축소 비용과 함께 다시 정한다(#156).</remarks>
    public const int DefaultExamples = 100;

    /// <summary>The number of cases to check.</summary>
    /// <remarks>검사할 사례의 수.</remarks>
    public int Examples { get; init; } = DefaultExamples;

    /// <summary>The seed to use instead of the default one, which is derived from the property ID.</summary>
    /// <remarks>property ID에서 정하는 기본 seed 대신 쓸 seed.</remarks>
    public ulong? Seed { get; init; }

    /// <summary>Whether each run generates its cases from a new random seed; off by default.</summary>
    /// <remarks>실행마다 새 seed로 무작위 탐색한다. 쓴 seed는 실패 메시지에 남는다. 기본은 꺼져 있다.</remarks>
    public bool Explore { get; init; }

    /// <summary>The replay token of a failure to reproduce, taken from <see cref="PropertyFailedException.ReplayToken"/>; it cannot be combined with <see cref="Seed"/> or <see cref="Explore"/>.</summary>
    /// <remarks>
    /// 다시 돌릴 실패의 재현 토큰(<see cref="PropertyFailedException.ReplayToken"/>). 주면 그 토큰의 선택 기록으로 같은 반례를 다시 만든다.
    /// <see cref="Seed"/>, <see cref="Explore"/>와 함께 쓸 수 없다.
    /// </remarks>
    public string? Replay { get; init; }
}

/// <summary>Thrown when a property fails, because a case failed or because no case was checked.</summary>
/// <remarks>property가 실패했다. 사례 하나가 예외를 던졌거나, 검사한 사례가 하나도 없다.</remarks>
public sealed class PropertyFailedException : Exception
{
    internal PropertyFailedException(string propertyId, ulong seed, int @case, string message, Exception? cause, string? replayToken = null) : base(message, cause)
    {
        PropertyId = propertyId;
        Seed = seed;
        Case = @case;
        ReplayToken = replayToken;
        Signature = replayToken is null ? null : ReplayTokens.Signature(propertyId, replayToken);
    }

    /// <summary>The ID of the property that failed.</summary>
    /// <remarks>실패한 property의 ID.</remarks>
    public string PropertyId { get; }

    /// <summary>The seed this run used, or the seed in the replay token if the run replayed one.</summary>
    /// <remarks>이 실행이 쓴 seed. 같은 seed로 다시 돌리면 같은 사례에서 실패한다. 재생한 실행이면 토큰의 seed다.</remarks>
    public ulong Seed { get; }

    /// <summary>The zero-based number of the failing case, or -1 if no case was checked.</summary>
    /// <remarks>실패한 사례의 번호(0부터). 재생한 토큰의 사례에서 실패했으면 0. 검사한 사례가 없어 실패했으면 -1.</remarks>
    public int Case { get; }

    /// <summary>The replay token that reproduces this counterexample through <see cref="PropertyOptions.Replay"/> or the environment variable <c>PROOFMARK_REPLAY</c>, or <see langword="null"/> if no case was checked.</summary>
    /// <remarks>
    /// 이 실패의 재현 토큰. <see cref="PropertyOptions.Replay"/>나 환경 변수 PROOFMARK_REPLAY로 주면 같은 반례를 다시 만든다.
    /// 검사한 사례가 없어 실패했으면 null.
    /// </remarks>
    public string? ReplayToken { get; }

    /// <summary>A signature that identifies this failure, computed from the property ID and the replay token, or <see langword="null"/> if there is no replay token.</summary>
    /// <remarks>property ID와 재현 토큰에서 계산한 실패 서명. 리포트가 실패 하나를 이 이름으로 부른다(`ADR 0022`).</remarks>
    public string? Signature { get; }
}

/// <summary>Runs properties: call its methods directly in the body of a method marked <c>[Proposition]</c>.</summary>
/// <remarks>
/// property 실행 진입점. 실패하면 <see cref="PropertyFailedException"/>을 던지므로 테스트 프레임워크에 어댑터가 필요 없다.
/// 실행 문맥(seed, 선택 기록, 예산)은 스레드 정적 상태가 아니라 실행 하나에 묶인 값이고, 동기와 async가 같은 문맥을 쓴다.
/// </remarks>
public static class Prop
{
    /// <summary>Checks one property by running <paramref name="body"/> on generated inputs, and throws <see cref="PropertyFailedException"/> if the body throws for a case or every case is discarded.</summary>
    /// <remarks>
    /// property 하나를 검사한다. 본문은 <see cref="Drawer.Draw{T}"/>로 입력을 뽑고, 실패하면 예외를 던진다.
    /// [Proposition] 메서드 본문에서 부르면 소스 생성기가 이 호출을 가로채 그 메서드의 property ID와 함께 엔진에 넘긴다.
    /// 가로채지 않은 호출(리플렉션, 델리게이트, 메서드 그룹)은 ID가 없으므로 멈춘다.
    /// 사례를 도는 동안 본문이 async void 메서드를 시작하면 그 끝과 실패를 볼 수 없으므로, 그 사례에서 단언이 아닌 실패로 끝난다(CheckAsync도 같다).
    /// </remarks>
    public static void Check(Action<Drawer> body, PropertyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        throw NotIntercepted(nameof(Check));
    }

    /// <summary>Checks one property with an async body under the same rules as <c>Check</c>, and stops before the next case once <paramref name="cancellationToken"/> is cancelled.</summary>
    /// <remarks>async 본문의 property 하나를 검사한다. 취소되면 다음 사례 전에 멈춘다. 가로채는 방식은 <see cref="Check(Action{Drawer}, PropertyOptions?)"/>와 같다.</remarks>
    public static Task CheckAsync(Func<Drawer, CancellationToken, Task> body, PropertyOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        throw NotIntercepted(nameof(CheckAsync));
    }

    /// <summary><paramref name="owner"/>는 property를 담은 테스트 어셈블리다. 주면 결과 폴더에 그 빌드의 결과와 ID 목록을 쓴다.</summary>
    [StackTraceHidden]
    internal static void Check(string propertyId, Action<Drawer> body, PropertyOptions? options = null, Assembly? owner = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        var run = PropertyRun.Start(propertyId, options, owner);
        try
        {
            while (run.TryNextCase(out var drawer))
            {
                var rejoin = run.Isolate();
                var watch = AsyncVoidWatch.Enter();
                Exception? error;
                try
                {
                    error = Invoke(body, drawer);
                }
                finally
                {
                    watch.Exit();
                    watch.Detach();
                }

                var unthrown = rejoin?.Invoke();
                if (run.Settle(error ?? unthrown, watch) is { } failure) throw failure;
            }
        }
        finally
        {
            Refutations.EndCase();
        }

        run.Finish();
    }

    [StackTraceHidden]
    internal static async Task CheckAsync(string propertyId, Func<Drawer, CancellationToken, Task> body, PropertyOptions? options = null, CancellationToken cancellationToken = default, Assembly? owner = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        var run = PropertyRun.Start(propertyId, options, owner);
        // 본문의 await가 돌아갈 부른 쪽 문맥(Q435). 엔진 자신은 사례 사이에 그 문맥으로 돌아오지 않는다. 부른 쪽이 단일 스레드 문맥에서
        // 이 작업을 막고 기다려도 엔진이 교착을 더하지 않는다.
        var original = AsyncVoidWatch.OriginalOf(SynchronizationContext.Current);
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!run.TryNextCase(out var drawer)) break;
                Exception? error = null;
                // 이 흐름의 AsyncLocal에 연 문맥은 본문과 그 뒤의 이어서 할 일로 흐르고, 부른 쪽으로는 나가지 않는다.
                var rejoin = run.Isolate();
                var watch = AsyncVoidWatch.Enter(original);
                try
                {
                    // 본문의 동기 부분만 이 문맥에서 돈다. 본문이 기다린 뒤의 이어서 할 일은 잡아 둔 이 문맥으로 돌아온다.
                    Task pending;
                    try
                    {
                        pending = body(drawer, cancellationToken);
                    }
                    finally
                    {
                        watch.Exit();
                    }

                    await pending.ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    watch.Detach();
                    rejoin?.Invoke();
                    throw;
                }
                catch (Exception cause)
                {
                    error = cause;
                }

                // 사례가 끝났다. 세는 문맥은 떨어지고, 본문이 보낸 콜백은 기다리지 않는다(Q437).
                watch.Detach();
                var unthrown = rejoin?.Invoke();
                if (run.Settle(error ?? unthrown, watch) is { } failure) throw failure;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 찾은 실패를 줄이던 중이면 다음 후보를 돌리지 않고 그때까지 줄인 실패로 끝난다. 찾은 실패는 취소로 잃지 않는다.
            if (run.Shrinking) throw run.Conclude();
            run.Cancelled();
            throw;
        }
        finally
        {
            Refutations.EndCase();
        }

        run.Finish();
    }

    /// <summary>
    /// 동기 본문을 사례 하나만큼 같은 스레드에서 직접 부르고 던진 예외를 돌려준다. 실패 경로의 엔진 프레임은 [StackTraceHidden]이지만, 런타임은
    /// 예외를 잡은 프레임은 숨기지 않으므로 본문 예외의 스택 끝에 이 프레임 하나가 남는다(Q451이 받아들임).
    /// </summary>
    [StackTraceHidden]
    static Exception? Invoke(Action<Drawer> body, Drawer drawer)
    {
        try
        {
            body(drawer);
            return null;
        }
        catch (Exception cause)
        {
            return cause;
        }
    }

    /// <summary>property ID의 기본 seed: ID의 UTF-8 바이트를 SHA-256으로 해시한 앞 8바이트(리틀 엔디언). 머신과 프로세스에 관계없이 같다.</summary>
    internal static ulong SeedFor(string propertyId)
    {
        ArgumentNullException.ThrowIfNull(propertyId);
        return BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(propertyId)));
    }

    /// <summary>
    /// 가로채지 않은 공개 진입점 호출의 오류. 호출 위치로 ID를 찾거나 지어내지 않는다. 다른 property의 seed로 돌고 그 이름으로
    /// 증거가 남는 것보다 멈추는 편이 낫다.
    /// </summary>
    static InvalidOperationException NotIntercepted(string entry) => new(
        $"Prop.{entry} ran without a property ID. Call it directly in the body of a method marked [Proposition], so the Proofmark source generator intercepts the call and passes the property ID. Calls through reflection, delegates or method groups are not intercepted.");
}

/// <summary>
/// property 실행 하나의 문맥: ID, seed, 사례 예산, 지금까지의 결과. 실행마다 새로 만들고 공유하지 않는다.
/// 재현 토큰이 있으면 그 기록의 사례를 먼저 돌린다. 기록이 맞고 실패하면 그 실패로 끝나고, 맞고 통과하면 토큰의 seed로 평소의 사례를 이어 돈다.
/// 기록이 맞지 않으면(생성기가 바뀌어 선택이 모자람, 남음, 지금의 상한을 넘음) 그 사례의 결과를 버리고 토큰의 seed로 다시 찾으며, 낡았다고 적는다.
/// 찾은 실패는 줄인다(`ADR 0003`, <see cref="CaseShrinker"/>). 그 뒤의 사례는 축소 후보이고, 처음 실패와 예외 형식이 같은 실패만 받아들인다.
/// 보이는 반례, 예외, 재현 토큰, red 판정은 모두 받아들인 가장 작은 사례의 것이고, 사례 번호는 처음 실패한 사례의 것이다. 맞는 토큰의 실패는
/// 이미 줄인 사례이므로 다시 줄이지 않는다.
/// </summary>
internal sealed class PropertyRun
{
    /// <summary>검사할 사례 하나를 얻으려고 버릴 수 있는 사례의 배수. 값은 가설이다.</summary>
    const int AttemptsPerExample = 10;

    readonly int examples;
    readonly int maxAttempts;
    readonly SortedDictionary<DiscardReason, int> discards = [];
    readonly ReplayToken? replay;
    readonly bool explored;
    readonly PropertyOwner? owner;
    readonly string? folder;
    readonly bool folderConfigured;
    readonly string? codeHash;
    readonly IReadOnlyList<string>? covers;
    bool replayPending;
    bool stale;
    int attempts;
    int passed;

    // 지금 돌고 있는 사례.
    int caseIndex;
    bool caseIsReplay;
    ChoiceSource? source;
    List<string> shown = [];
    CaseObservation? observed;

    // 찾은 실패와 그 축소. shrinker가 null이면 아직 실패가 없다.
    CaseShrinker? shrinker;
    int failedCase;
    Type? failureType;
    bool failureFromGenerator;
    Failure first;
    Failure best;
    Drawer? drawer;

    /// <summary>받아들인 실패 사례 하나: 쓴 선택, 보인 값, 예외, 그 사례에서 본 것.</summary>
    readonly record struct Failure(ChoiceRecord Record, List<string> Shown, Exception Cause, CaseObservation? Observed);

    /// <summary>실패를 찾아 줄이는 중이다. 이때 취소되면 줄인 데까지의 실패로 끝난다(<see cref="Conclude"/>).</summary>
    public bool Shrinking => shrinker is not null;

    PropertyRun(string propertyId, ulong seed, int examples, ReplayToken? replay, bool explored, PropertyOwner? owner, (string Path, bool Configured)? folder, string? codeHash,
        IReadOnlyList<string>? covers)
    {
        PropertyId = propertyId;
        Seed = seed;
        this.examples = examples;
        maxAttempts = examples * AttemptsPerExample;
        this.replay = replay;
        replayPending = replay is not null;
        this.explored = explored;
        this.owner = owner;
        this.folder = folder?.Path;
        folderConfigured = folder?.Configured ?? false;
        this.codeHash = codeHash;
        this.covers = covers;
    }

    public string PropertyId { get; }

    public ulong Seed { get; }

    /// <summary>
    /// 실행을 시작한다. 결과를 쓰는 실행이면 설정을 확인하거나 사례를 돌기 전에 ID 목록을 이 실행의 것으로 바꾼다(Q387). 그래서 이 property가
    /// 결과를 남기지 못하고 끝나도(설정 오류, 쓰지 못한 실패) 앞 실행의 결과는 증거가 되지 않고, 리포트에는 남은 작업으로 보인다.
    /// PROOFMARK_RESULTS로 정한 폴더에 목록을 쓰지 못하면 그 예외를 던지고 사례를 돌지 않는다. 앞 실행의 결과가 이 실행의 증거로 남기
    /// 때문이다. 기본 폴더를 쓰지 못하면 그대로 돌고 결과를 남기지 않는다(Q390, <see cref="Record"/>).
    /// </summary>
    public static PropertyRun Start(string propertyId, PropertyOptions? options, Assembly? owner = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(propertyId);
        var registered = owner is null ? null : PropertyRegistry.Owner(owner);
        (string Path, bool Configured)? folder = registered is null ? null : ResultFiles.Folder();
        if (registered is not null) WriteOrSkip(folder!.Value.Configured, () => ResultFiles.WriteList(folder.Value.Path, registered));
        options ??= new();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Examples, nameof(options.Examples));
        if (options.Seed is not null && options.Explore)
            throw new ArgumentException("Set either Seed or Explore, not both: an explicit seed replays one run, Explore picks a new seed.", nameof(options));
        if (options.Replay is not null && (options.Seed is not null || options.Explore))
            throw new ArgumentException("Set Replay alone, without Seed or Explore: the replay token already holds the seed of the failing run.", nameof(options));

        var replay = options.Replay is { } text ? FromOptions(propertyId, text) : FromEnvironment(propertyId);
        var explored = replay is null && options.Explore;
        var seed = replay?.Seed ?? options.Seed ?? (explored ? NewSeed() : Prop.SeedFor(propertyId));
        return new(propertyId, seed, options.Examples, replay, explored, registered, folder, registered?.CodeHashOf(propertyId), registered?.CoversOf(propertyId));
    }

    /// <summary>코드로 준 토큰. 읽지 못하거나 다른 property의 것이면 사례를 돌리기 전에 거부한다.</summary>
    static ReplayToken FromOptions(string propertyId, string text)
    {
        if (!ReplayTokens.TryParse(text, out var token, out var problem))
            throw new ArgumentException($"PropertyOptions.Replay is not a usable replay token: {problem}.", "options");
        if (!token.BelongsTo(propertyId))
            throw new ArgumentException($"PropertyOptions.Replay holds a replay token of another property, not of {propertyId}.", "options");
        return token;
    }

    /// <summary>
    /// 환경 변수의 토큰. 실행 전체에 걸리므로 다른 property의 토큰이면 무시한다. 읽지 못하면 조용히 평소대로 돌지 않고 멈춘다.
    /// 비었거나 공백뿐이면 없는 것으로 본다. 이 property의 토큰이면 코드의 Seed와 Explore보다 앞선다.
    /// </summary>
    static ReplayToken? FromEnvironment(string propertyId)
    {
        var text = Environment.GetEnvironmentVariable(ReplayTokens.Variable);
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!ReplayTokens.TryParse(text, out var token, out var problem))
            throw new InvalidOperationException($"The environment variable {ReplayTokens.Variable} does not hold a usable replay token: {problem}. Set it to a token from a failure message, or unset it.");
        return token.BelongsTo(propertyId) ? token : null;
    }

    /// <summary>다음 사례. 사례마다 실행 seed와 사례 번호에서 따로 선택 흐름을 만든다. 재현 토큰이 있으면 그 기록이 첫 사례다.</summary>
    public bool TryNextCase(out Drawer drawer)
    {
        if (shrinker is not null)
        {
            if (!shrinker.TryNext(out var candidate))
            {
                drawer = null!;
                return false;
            }

            // 후보는 주 갈래만 바꾼다. 다른 갈래는 받아들인 사례의 것을 그대로 재생한다.
            var lanes = best.Record.Lanes.ToDictionary(lane => lane, best.Record.Lane);
            lanes[ChoiceSource.MainLane] = [.. candidate.Select(value => new Choice(value, ulong.MaxValue))];
            caseIsReplay = false;
            source = ChoiceSource.Replay(new ChoiceRecord(lanes));
        }
        else if (replayPending)
        {
            replayPending = false;
            caseIsReplay = true;
            caseIndex = 0;
            source = ChoiceSource.Replay(replay!.Record);
        }
        else
        {
            if (passed >= examples || attempts >= maxAttempts)
            {
                drawer = null!;
                return false;
            }

            caseIsReplay = false;
            caseIndex = attempts++;
            var caseSeed = new SplitMix64(Seed ^ ((ulong)caseIndex * 0x9E3779B97F4A7C15UL)).Next();
            source = ChoiceSource.Random(caseSeed);
        }

        shown = [];
        observed = Refutations.BeginCase();
        drawer = this.drawer = new Drawer(source, ChoiceSource.MainLane, shown);
        return true;
    }

    /// <summary>
    /// 사례 하나 동안 테스트 프레임워크의 기록을 떼어 놓는다(<see cref="PropertyRegistry.IsolateCases"/>). 돌려준 대리자를 사례 뒤에 반드시 부른다.
    /// 그것은 본문이 예외 없이 끝났어도 적힌 실패를 돌려주고, 그러면 그 사례는 그 실패로 실패한다. 등록한 것이 없으면 null이다.
    /// </summary>
    public Func<Exception?>? Isolate() => owner?.Isolate?.Invoke();

    /// <summary>재생한 사례가 토큰의 기록을 그대로 썼는가. 재생한 사례가 아니면 true.</summary>
    bool Fits => !caseIsReplay || replay!.Fits(source!.Record);

    /// <summary>
    /// 사례 하나의 끝. 던질 예외를 돌려준다. async void를 시작한 사례는 본문이 통과했든, 버려졌든, 단언으로 실패했든 단언이 아닌 실패다(Q428).
    /// 그 async void의 끝과 실패를 property가 보지 못하므로, 통과도 red도 증거가 아니다. 축소 후보가 async void를 시작해도 같다. 축소를 이어 가지
    /// 않고 그 후보에서 끝난다.
    /// </summary>
    public PropertyFailedException? Settle(Exception? error, AsyncVoidWatch watch)
    {
        if (watch.Started) return Failed(AsyncVoidWatch.Failure(error));
        if (shrinker is not null)
        {
            Weigh(error);
            return null;
        }

        switch (error)
        {
            case null:
                Passed();
                return null;
            case DiscardedCaseException discarded:
                Discarded(discarded.Reason);
                return null;
            default:
                return Found(error);
        }
    }

    /// <summary>
    /// 탐색이나 재생에서 찾은 실패. 맞는 토큰의 사례면 그 실패로 끝난다(이미 줄인 사례다). 탐색한 사례면 줄이기 시작하고 null을 돌려준다.
    /// 토큰의 기록과 맞지 않은 재생이면 그 실패는 토큰의 반례가 아니므로 버리고 seed로 다시 찾는다.
    /// </summary>
    PropertyFailedException? Found(Exception cause)
    {
        if (caseIsReplay) return Failed(cause);
        failedCase = caseIndex;
        failureType = cause.GetType();
        failureFromGenerator = FromGenerator(cause);
        first = best = new(source!.Record, shown, cause, observed);
        shrinker = new CaseShrinker(source.Trial(ChoiceSource.MainLane));
        return null;
    }

    /// <summary>
    /// 축소 후보 하나의 결과를 축소기에 알린다. 처음 실패와 예외의 런타임 형식이 같으면 같은 실패다. 통과, 다른 형식의 실패, 버려진 사례는
    /// 받아들이지 않는다. 받아들이면 그 사례의 값, 예외, 관찰을 보일 실패로 둔다.
    /// </summary>
    void Weigh(Exception? error)
    {
        var outcome = error switch
        {
            DiscardedCaseException { Reason: DiscardReason.Exhausted } => TrialOutcome.RanOut,
            DiscardedCaseException or null => TrialOutcome.Lost,
            _ when error.GetType() == failureType && FromGenerator(error) == failureFromGenerator => TrialOutcome.Kept,
            _ => TrialOutcome.Lost,
        };
        if (shrinker!.Offer(outcome, source!.Trial(ChoiceSource.MainLane))) best = new(source.Record, shown, error!, observed);
    }

    /// <summary>축소를 마쳤거나 멈췄다. 받아들인 가장 작은 실패를 처음 실패한 사례의 번호로 보이고 결과에 적는다.</summary>
    public PropertyFailedException Conclude()
    {
        if (shrinker is null) throw new InvalidOperationException("No failure was found to conclude.");
        return Report(failedCase, best, shrinker.Capped ? shrinker.Cap : null, FirstLine(best.Cause.Message) != FirstLine(first.Cause.Message) ? first : null);
    }

    /// <summary>
    /// 예외 메시지의 첫 줄(줄 끝을 맞춘 뒤). 처음 실패와 줄인 실패는 이것만 견준다(Q450). 단언 라이브러리(MSTest 4의 Assert.AreEqual 등)는 첫 줄에
    /// 무엇이 틀렸는지, 다음 줄부터 그 사례의 값을 싣는다. 전체를 견주면 같은 버그도 거의 늘 다른 실패로 보인다.
    /// </summary>
    static string FirstLine(string message) => message.ReplaceLineEndings("\n").Split('\n')[0];

    /// <summary>
    /// 실패가 생성기(Draw 안)에서 빠져나온 것인가(Q446). 같은 실패는 형식이 같고 처음 실패와 같은 쪽(본문이나 생성기)에서 던진 것이다. 던진 곳(스택)은
    /// 보지 않는다. Release의 계층 JIT가 실행 중에 인라인을 바꿔 같은 실패의 맨 위 프레임이 달라지므로, 그것을 보면 축소가 타이밍에 따라 달라진다.
    /// </summary>
    bool FromGenerator(Exception error) => ReferenceEquals(error, drawer?.Escaped);

    public void Passed()
    {
        if (!Fits)
        {
            stale = true;
            return;
        }

        passed++;
    }

    public void Discarded(DiscardReason reason)
    {
        if (caseIsReplay)
        {
            stale = true;
            return;
        }

        discards[reason] = discards.GetValueOrDefault(reason) + 1;
    }

    /// <summary>
    /// 사례 하나의 실패. 던질 예외를 돌려준다. 재생한 사례가 기록과 맞지 않았으면 그 실패는 토큰의 반례가 아니므로 null을 돌려주고 seed로 다시 찾는다.
    /// 메시지는 property ID, 반례, 예외, 재현 토큰, 재현 방법 한 줄 순서다. 첫 줄은 엔진이 쓰고 문화권과 머신에 관계없이 같다.
    /// 예외 줄은 사용자 코드가 던진 예외라 그 메시지는 문화권에 따라 다를 수 있다. 메시지는 줄바꿈으로 끝난다. 실행기가 안쪽 예외를
    /// " ---> "로 같은 줄에 이어도 재현 명령 줄은 명령으로 끝나 그대로 붙여 넣을 수 있다.
    /// </summary>
    public PropertyFailedException? Failed(Exception cause)
    {
        if (!Fits)
        {
            stale = true;
            return null;
        }

        return Report(caseIndex, new(source!.Record, shown, cause, observed));
    }

    /// <summary>사례 하나의 실패를 메시지와 예외로 만들고 결과에 적는다. 메시지의 모양은 <see cref="Failed"/>에 적었다.</summary>
    /// <remarks>
    /// 줄인 실패라면 두 가지를 더한다. 후보 상한에 닿아 멈췄으면 <paramref name="cap"/>으로 그것을 알리고(Q447), 줄인 실패의 예외 메시지가 처음
    /// 실패와 다르면 <paramref name="original"/>의 예외 줄과 그 재현 토큰을 보인다(Q449). 그 토큰은 처음 실패를 그대로 다시 만든다.
    /// </remarks>
    PropertyFailedException Report(int caseNumber, Failure failed, int? cap = null, Failure? original = null)
    {
        var token = ReplayTokens.Encode(PropertyId, Seed, failed.Record);
        var message = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"Property {PropertyId} failed on case {caseNumber} (seed {Seed}).\n");
        if (failed.Shown.Count == 0) message.Append("Counterexample: nothing drawn\n");
        else
        {
            message.Append("Counterexample:\n");
            foreach (var value in failed.Shown) message.Append("  ").Append(value).Append('\n');
        }

        message.Append(failed.Cause.GetType().FullName).Append(": ").Append(failed.Cause.Message).Append('\n');
        if (cap is { } limit) message.Append(CultureInfo.InvariantCulture, $"Shrinking stopped after {limit} candidates, so this counterexample may not be minimal.\n");
        if (original is { } firstFailure)
        {
            message.Append("First failure: ").Append(firstFailure.Cause.GetType().FullName).Append(": ").Append(firstFailure.Cause.Message).Append('\n')
                .Append("First failure token: ").Append(ReplayTokens.Encode(PropertyId, Seed, firstFailure.Record)).Append('\n');
        }

        if (stale) message.Append(CultureInfo.InvariantCulture, $"The given replay token no longer fits the generators, so this failure was found again from its seed {Seed}.\n");
        message.Append("Replay token: ").Append(token).Append('\n')
            .Append(CultureInfo.InvariantCulture, $"Replay: dotnet test -e {ReplayTokens.Variable}={token}").Append('\n');

        var failure = new PropertyFailedException(PropertyId, Seed, caseNumber, message.ToString(), failed.Cause, token);
        RecordQuietly(new(PropertyId, PropertyResult.Failed, [.. failed.Shown], failed.Cause.GetType().FullName, token, failure.Signature, stale, RecordedSeed,
            codeHash, Refutations.ByAssertion(failed.Cause, failed.Observed)));
        return failure;
    }

    /// <summary>
    /// 사례를 다 돌았다. 실패를 찾아 줄였으면 그 실패를 던진다. 검사한 사례가 있으면 통과를 적는다. 검사한 사례가 하나도 없으면 증거가 없으므로
    /// 테스트를 실패시키고, 결과에는 거부(rejected)로 적는다.
    /// </summary>
    [StackTraceHidden]
    public void Finish()
    {
        if (shrinker is not null) throw Conclude();
        if (passed > 0)
        {
            Record(new(PropertyId, PropertyResult.Passed, Stale: stale, Seed: RecordedSeed, CodeHash: codeHash));
            return;
        }

        var reasons = string.Join(", ", discards.Select(d => string.Create(CultureInfo.InvariantCulture, $"{d.Key} {d.Value}")));
        var failure = new PropertyFailedException(PropertyId, Seed, -1,
            string.Create(CultureInfo.InvariantCulture, $"Property {PropertyId} checked no case (seed {Seed}): all {attempts} cases were discarded ({reasons})."),
            null);
        RecordQuietly(new(PropertyId, PropertyResult.Rejected, Stale: stale, Seed: RecordedSeed));
        throw failure;
    }

    /// <summary>취소되어 끝내지 못했다. 통과도 실패도 아닌 남은 작업이다.</summary>
    public void Cancelled() => RecordQuietly(new(PropertyId, PropertyResult.Cancelled, Stale: stale, Seed: RecordedSeed));

    /// <summary>
    /// 결과에 남길 seed. 무작위 탐색한 실행의 seed와, 재생한 토큰의 seed가 ID의 기본 seed와 다를 때 그 seed다(Q391). 재생은 토큰의 seed로
    /// 이어 돌므로, 남기지 않으면 기본 seed로 통과한 것과 구별되지 않는다. 기본 seed와 코드에 명시한 seed는 코드에서 다시 알 수 있다.
    /// </summary>
    ulong? RecordedSeed => explored || (replay is not null && Seed != Prop.SeedFor(PropertyId)) ? Seed : null;

    /// <summary>
    /// 결과 파일을 쓴다. PROOFMARK_RESULTS로 정한 폴더를 쓰지 못하면 테스트가 실패해 알 수 있게 예외를 그대로 던진다. 기본 폴더를 쓰지
    /// 못하면 넘긴다(Q390). 테스트 어셈블리 옆을 쓸 수 없는 환경에서도 property는 제 판정을 내고, 리포트에는 결과가 없어 남은 작업이다.
    /// 같은 실행에서 이 ID가 이미 실패했으면 쓰지 않는다(Q397, <see cref="PropertyOwner.Record"/>). [Covers]의 요구사항 ID는 판정과 관계없이 싣는다.
    /// </summary>
    void Record(PropertyResult result)
    {
        result = result with { Covers = covers };
        owner?.Record(folder!, result.Id, result.Outcome is PropertyResult.Failed or PropertyResult.Rejected, () => WriteOrSkip(folderConfigured, () => ResultFiles.Write(folder!, owner, result)));
    }

    /// <summary>정한 폴더면 쓰기 오류를 던지고, 기본 폴더면 넘긴다.</summary>
    static void WriteOrSkip(bool configured, Action write)
    {
        try
        {
            write();
        }
        catch (Exception error) when (!configured && error is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// 실패와 취소의 결과 파일. 쓰지 못해도 본래의 실패나 취소를 가리지 않는다. 시작할 때 ID 목록을 이 실행의 것으로 바꿨으므로, 앞 실행의
    /// 결과 파일이 남아 있어도 리포트에는 이 실행의 결과가 없어 남은 작업으로 보인다.
    /// </summary>
    void RecordQuietly(PropertyResult result)
    {
        try
        {
            Record(result);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    static ulong NewSeed() => BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(8));
}
