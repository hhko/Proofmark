using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Proofmark.Choices;

namespace Proofmark;

/// <summary>property 실행의 설정.</summary>
public sealed record PropertyOptions
{
    /// <summary>검사할 사례의 기본 수. 값은 가설이고 축소 벤치마크로 다시 본다.</summary>
    public const int DefaultExamples = 100;

    /// <summary>검사할 사례의 수.</summary>
    public int Examples { get; init; } = DefaultExamples;

    /// <summary>property ID에서 정하는 기본 seed 대신 쓸 seed.</summary>
    public ulong? Seed { get; init; }

    /// <summary>실행마다 새 seed로 무작위 탐색한다. 쓴 seed는 실패 메시지에 남는다. 기본은 꺼져 있다.</summary>
    public bool Explore { get; init; }

    /// <summary>
    /// 다시 돌릴 실패의 재현 토큰(<see cref="PropertyFailedException.ReplayToken"/>). 주면 그 토큰의 선택 기록으로 같은 반례를 다시 만든다.
    /// <see cref="Seed"/>, <see cref="Explore"/>와 함께 쓸 수 없다.
    /// </summary>
    public string? Replay { get; init; }
}

/// <summary>property가 실패했다. 사례 하나가 예외를 던졌거나, 검사한 사례가 하나도 없다.</summary>
public sealed class PropertyFailedException : Exception
{
    internal PropertyFailedException(string propertyId, ulong seed, int @case, string message, Exception? cause) : base(message, cause)
    {
        PropertyId = propertyId;
        Seed = seed;
        Case = @case;
    }

    /// <summary>실패한 property의 ID.</summary>
    public string PropertyId { get; }

    /// <summary>이 실행이 쓴 seed. 같은 seed로 다시 돌리면 같은 사례에서 실패한다.</summary>
    public ulong Seed { get; }

    /// <summary>실패한 사례의 번호(0부터). 검사한 사례가 없어 실패했으면 -1.</summary>
    public int Case { get; }

    /// <summary>
    /// 이 실패의 재현 토큰. <see cref="PropertyOptions.Replay"/>나 환경 변수 PROOFMARK_REPLAY로 주면 같은 반례를 다시 만든다.
    /// 검사한 사례가 없어 실패했으면 null.
    /// </summary>
    public string? ReplayToken => throw new NotImplementedException();

    /// <summary>property ID와 재현 토큰에서 계산한 실패 서명. 리포트가 실패 하나를 이 이름으로 부른다(`ADR draft-product-identifiers`).</summary>
    public string? Signature => throw new NotImplementedException();
}

/// <summary>
/// property 실행 진입점. 실패하면 <see cref="PropertyFailedException"/>을 던지므로 테스트 프레임워크에 어댑터가 필요 없다.
/// 실행 문맥(seed, 선택 기록, 예산)은 스레드 정적 상태가 아니라 실행 하나에 묶인 값이고, 동기와 async가 같은 문맥을 쓴다.
/// </summary>
public static class Prop
{
    /// <summary>
    /// property 하나를 검사한다. 본문은 <see cref="Drawer.Draw{T}"/>로 입력을 뽑고, 실패하면 예외를 던진다.
    /// [Proposition] 메서드 본문에서 부르면 소스 생성기가 이 호출을 가로채 그 메서드의 property ID와 함께 엔진에 넘긴다.
    /// 가로채지 않은 호출(리플렉션, 델리게이트, 메서드 그룹)은 ID가 없으므로 멈춘다.
    /// </summary>
    public static void Check(Action<Drawer> body, PropertyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        throw NotIntercepted(nameof(Check));
    }

    /// <summary>async 본문의 property 하나를 검사한다. 취소되면 다음 사례 전에 멈춘다. 가로채는 방식은 <see cref="Check(Action{Drawer}, PropertyOptions?)"/>와 같다.</summary>
    public static Task CheckAsync(Func<Drawer, CancellationToken, Task> body, PropertyOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        throw NotIntercepted(nameof(CheckAsync));
    }

    internal static void Check(string propertyId, Action<Drawer> body, PropertyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        var run = PropertyRun.Start(propertyId, options);
        while (run.TryNextCase(out var index, out var drawer))
        {
            try
            {
                body(drawer);
                run.Passed();
            }
            catch (DiscardedCaseException discarded)
            {
                run.Discarded(discarded.Reason);
            }
            catch (Exception cause)
            {
                throw run.Failure(index, cause);
            }
        }

        run.Finish();
    }

    internal static async Task CheckAsync(string propertyId, Func<Drawer, CancellationToken, Task> body, PropertyOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        var run = PropertyRun.Start(propertyId, options);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!run.TryNextCase(out var index, out var drawer)) break;
            try
            {
                await body(drawer, cancellationToken).ConfigureAwait(false);
                run.Passed();
            }
            catch (DiscardedCaseException discarded)
            {
                run.Discarded(discarded.Reason);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception cause)
            {
                throw run.Failure(index, cause);
            }
        }

        run.Finish();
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

/// <summary>property 실행 하나의 문맥: ID, seed, 사례 예산, 지금까지의 결과. 실행마다 새로 만들고 공유하지 않는다.</summary>
internal sealed class PropertyRun
{
    /// <summary>검사할 사례 하나를 얻으려고 버릴 수 있는 사례의 배수. 값은 가설이다.</summary>
    const int AttemptsPerExample = 10;

    readonly int examples;
    readonly int maxAttempts;
    readonly SortedDictionary<DiscardReason, int> discards = [];
    int attempts;
    int passed;

    PropertyRun(string propertyId, ulong seed, int examples)
    {
        PropertyId = propertyId;
        Seed = seed;
        this.examples = examples;
        maxAttempts = examples * AttemptsPerExample;
    }

    public string PropertyId { get; }

    public ulong Seed { get; }

    public static PropertyRun Start(string propertyId, PropertyOptions? options)
    {
        ArgumentException.ThrowIfNullOrEmpty(propertyId);
        options ??= new();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Examples, nameof(options.Examples));
        if (options.Seed is not null && options.Explore)
            throw new ArgumentException("Set either Seed or Explore, not both: an explicit seed replays one run, Explore picks a new seed.", nameof(options));

        var seed = options.Seed ?? (options.Explore ? NewSeed() : Prop.SeedFor(propertyId));
        return new(propertyId, seed, options.Examples);
    }

    /// <summary>다음 사례. 사례마다 실행 seed와 사례 번호에서 따로 선택 흐름을 만든다.</summary>
    public bool TryNextCase(out int index, out Drawer drawer)
    {
        if (passed >= examples || attempts >= maxAttempts)
        {
            index = -1;
            drawer = null!;
            return false;
        }

        index = attempts++;
        var caseSeed = new SplitMix64(Seed ^ ((ulong)index * 0x9E3779B97F4A7C15UL)).Next();
        drawer = new Drawer(ChoiceSource.Random(caseSeed), ChoiceSource.MainLane);
        return true;
    }

    public void Passed() => passed++;

    public void Discarded(DiscardReason reason) => discards[reason] = discards.GetValueOrDefault(reason) + 1;

    /// <summary>
    /// 실패 예외. 첫 줄은 엔진이 쓰고 문화권과 머신에 관계없이 같다. 둘째 줄부터는 사용자 코드가 던진 예외이고,
    /// 그 메시지는 문화권에 따라 다를 수 있다.
    /// </summary>
    public PropertyFailedException Failure(int index, Exception cause) => new(
        PropertyId, Seed, index,
        string.Create(CultureInfo.InvariantCulture, $"Property {PropertyId} failed on case {index} (seed {Seed}).\n{cause.GetType().FullName}: {cause.Message}"),
        cause);

    /// <summary>검사한 사례가 하나도 없으면 증거가 없으므로 실패로 둔다.</summary>
    public void Finish()
    {
        if (passed > 0) return;
        var reasons = string.Join(", ", discards.Select(d => string.Create(CultureInfo.InvariantCulture, $"{d.Key} {d.Value}")));
        throw new PropertyFailedException(PropertyId, Seed, -1,
            string.Create(CultureInfo.InvariantCulture, $"Property {PropertyId} checked no case (seed {Seed}): all {attempts} cases were discarded ({reasons})."),
            null);
    }

    static ulong NewSeed() => BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(8));
}
