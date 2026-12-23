// idea: reference/copyleft/hypothesis
// 생성기가 선택 기록에서 값을 만드는 방식(0이 가장 단순한 값, 리스트는 원소마다 "더 넣을까")은
// ADR 0003과 그 실험의 설계 노트만 보고 썼다. 원본 소스는 열지 않았다. 원본과의 비교는 Gen.similarity.md에 있다.
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Proofmark.Choices;

namespace Proofmark;

/// <summary>A generator of <typeparamref name="T"/> values, used through <see cref="Drawer.Draw{T}"/> or a LINQ query.</summary>
/// <remarks>
/// T 값을 만드는 생성기. 안에서는 선택 기록에서 값을 뽑는 함수 하나다.
/// 명령형 <see cref="Drawer.Draw{T}"/>와 LINQ(<see cref="Select{TResult}"/>, SelectMany, <see cref="Where"/>)가 같은 생성기를 쓴다.
/// </remarks>
public sealed class Gen<T>
{
    /// <summary>Where가 조건을 만족하는 값을 찾으려고 다시 뽑는 횟수. 넘으면 사례를 버린다. 값은 가설이다.</summary>
    const int WhereAttempts = 100;

    readonly Func<Drawer, T> generate;

    internal Gen(Func<Drawer, T> generate) => this.generate = generate;

    [StackTraceHidden]
    internal T Generate(Drawer drawer) => generate(drawer);

    [StackTraceHidden]
    public Gen<TResult> Select<TResult>(Func<T, TResult> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        return new([StackTraceHidden] (d) => selector(d.Draw(this)));
    }

    [StackTraceHidden]
    public Gen<TResult> SelectMany<TResult>(Func<T, Gen<TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        return new([StackTraceHidden] (d) => d.Draw(selector(d.Draw(this))));
    }

    [StackTraceHidden]
    public Gen<TResult> SelectMany<TNext, TResult>(Func<T, Gen<TNext>> selector, Func<T, TNext, TResult> resultSelector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(resultSelector);
        return new([StackTraceHidden] (d) =>
        {
            var first = d.Draw(this);
            return resultSelector(first, d.Draw(selector(first)));
        });
    }

    /// <summary>Creates a generator that yields only values satisfying <paramref name="predicate"/>, and discards the case without failing it if repeated draws find none.</summary>
    /// <remarks>조건을 만족하는 값만 낸다. 다시 뽑아도 찾지 못하면 그 사례를 버린다(실패가 아니다).</remarks>
    [StackTraceHidden]
    public Gen<T> Where(Func<T, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return new([StackTraceHidden] (d) =>
        {
            for (var attempt = 0; attempt < WhereAttempts; attempt++)
            {
                var value = d.Draw(this);
                if (predicate(value)) return value;
            }

            throw new DiscardedCaseException(DiscardReason.Unsatisfied);
        });
    }
}

/// <summary>Draws values from generators, one at a time, inside the body of a property or of <see cref="Gen.Compose{T}"/>.</summary>
/// <remarks>생성기에서 값을 하나씩 뽑는다. property의 본문과 <see cref="Gen.Compose{T}"/>의 본문이 받는다.</remarks>
public sealed class Drawer
{
    readonly ChoiceSource source;
    readonly int lane;
    readonly List<string>? shown;
    int depth;

    /// <summary><paramref name="shown"/>을 주면 본문이 바로 뽑은 값(바깥 Draw)을 뽑은 순서대로 글자로 담는다. 실패 메시지와 리포트의 반례다.</summary>
    internal Drawer(ChoiceSource source, int lane, List<string>? shown = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        this.source = source;
        this.lane = lane;
        this.shown = shown;
    }

    /// <summary>Draws one value from <paramref name="gen"/>.</summary>
    /// <remarks>
    /// 생성기에서 값 하나를 뽑는다. 엔진이 뽑은 선택의 구간을 자동으로 기록한다. 생성기가 던져도 구간을 닫는다(#115). 그 구간은 낸 값이
    /// 없으므로 형식을 적지 않는다.
    /// </remarks>
    [StackTraceHidden]
    public T Draw<T>(Gen<T> gen)
    {
        ArgumentNullException.ThrowIfNull(gen);
        source.OpenRange(lane);
        depth++;
        T value;
        Type? kind = null;
        try
        {
            value = gen.Generate(this);
            kind = typeof(T);
        }
        catch (Exception error) when (Escaping(error))
        {
            // 걸리지 않는다. 거르개가 늘 false라 예외는 그대로 지나가고, 지나간 것만 적는다.
            throw;
        }
        finally
        {
            depth--;
            source.CloseRange(lane, kind);
        }

        if (depth == 0) shown?.Add(ValueText.Of(value));
        return value;
    }

    /// <summary>Discards the case without failing it if <paramref name="condition"/> is <see langword="false"/>; a discarded case is not counted as checked.</summary>
    /// <remarks>
    /// 뽑은 입력이 조건에 맞지 않으면 그 사례를 버린다(실패가 아니다). 버린 사례는 검사한 수에 들지 않고, 본문이나 단언이 그 신호를 잡아도 버린 것이다.
    /// 여러 값의 관계처럼 <see cref="Gen{T}.Where"/>로 쓰기 어려운 조건에 쓴다.
    /// </remarks>
    public void Assume([DoesNotReturnIf(false)] bool condition) => throw new NotImplementedException();

    internal ulong Choose(ulong max, Func<SplitMix64, ulong>? sample = null) => source.Choose(lane, max, sample);

    /// <summary>
    /// 마지막으로 생성기(Draw 안: 생성기, Select, Where의 조건, Compose)에서 빠져나간 예외. 버리는 사례의 신호는 적지 않는다. 본문이 그 예외를
    /// 잡아 그대로 다시 던져도 같은 객체이므로 생성기의 실패로 알아본다(Q446). 던진 곳(스택)은 보지 않는다.
    /// </summary>
    internal Exception? Escaped { get; private set; }

    /// <summary>재생할 기록이나 선택 예산보다 더 뽑으려다 막혔는가. 본문이 그 신호를 잡아 삼켜도 남는다. 쓴 선택의 기록에는 보이지 않는다(Q484).</summary>
    internal bool Overdrew { get; private set; }

    bool Escaping(Exception error)
    {
        if (error is not DiscardedCaseException discarded) Escaped = error;
        else if (discarded.Reason == DiscardReason.Exhausted) Overdrew = true;
        return false;
    }
}

/// <summary>Built-in generators, and <see cref="Compose{T}"/> for writing a generator as ordinary code.</summary>
/// <remarks>내장 생성기와 명령형 생성기.</remarks>
public static class Gen
{
    /// <summary>리스트가 원소를 하나 더 넣을 확률(백분율). 값은 가설이다.</summary>
    const ulong ContinuePercent = 80;

    /// <summary>Creates a generator from a body that draws values with <see cref="Drawer.Draw{T}"/> and can use ordinary conditions and loops.</summary>
    /// <remarks>본문에서 <see cref="Drawer.Draw{T}"/>로 값을 뽑아 만드는 생성기. 조건문과 반복문을 그대로 쓴다.</remarks>
    [StackTraceHidden]
    public static Gen<T> Compose<T>(Func<Drawer, T> body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return new(body);
    }

    /// <summary>Creates a generator that always returns the given value.</summary>
    /// <remarks>언제나 같은 값. 선택을 쓰지 않는다.</remarks>
    public static Gen<T> Const<T>(T value) => new(_ => value);

    /// <summary>Creates a generator of <see langword="true"/> and <see langword="false"/> that shrinks toward <see langword="false"/>.</summary>
    /// <remarks>false가 더 단순한 값이다.</remarks>
    public static Gen<bool> Bool() => new(d => d.Choose(1) == 1);

    /// <summary>Creates a generator of integers from <paramref name="min"/> to <paramref name="max"/>, both inclusive, that shrinks toward the value closest to 0.</summary>
    /// <remarks>min부터 max까지(양 끝 포함)의 정수. 0에 가까울수록 단순한 값이다.</remarks>
    [StackTraceHidden]
    public static Gen<int> Int(int min, int max)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(min, max);
        return new(d => (int)Integer(d, min, max));
    }

    /// <summary>Creates a generator of integers from <paramref name="min"/> to <paramref name="max"/>, both inclusive, that shrinks toward the value closest to 0.</summary>
    /// <remarks>min부터 max까지(양 끝 포함)의 정수. 0에 가까울수록 단순한 값이다.</remarks>
    [StackTraceHidden]
    public static Gen<long> Long(long min, long max)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(min, max);
        return new(d => Integer(d, min, max));
    }

    /// <summary>Creates a generator that picks one of the given values and shrinks toward the ones listed first.</summary>
    /// <remarks>주어진 값 가운데 하나. 앞에 있을수록 단순한 값이다.</remarks>
    [StackTraceHidden]
    public static Gen<T> Element<T>(params T[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Length == 0) throw new ArgumentException("Give at least one value.", nameof(values));
        T[] copy = [.. values];
        return new(d => copy[(int)d.Choose((ulong)(copy.Length - 1))]);
    }

    /// <summary>Creates a generator that draws from one of the given generators and shrinks toward the ones listed first.</summary>
    /// <remarks>주어진 생성기 가운데 하나로 뽑는다. 앞에 있을수록 단순한 쪽이다.</remarks>
    [StackTraceHidden]
    public static Gen<T> OneOf<T>(params Gen<T>[] gens)
    {
        ArgumentNullException.ThrowIfNull(gens);
        if (gens.Length == 0) throw new ArgumentException("Give at least one generator.", nameof(gens));
        Gen<T>[] copy = [.. gens];
        return new([StackTraceHidden] (d) => d.Draw(copy[(int)d.Choose((ulong)(copy.Length - 1))]));
    }

    /// <summary>Creates a generator of lists with <paramref name="minCount"/> to <paramref name="maxCount"/> elements, both inclusive, that shrinks toward shorter lists.</summary>
    /// <remarks>
    /// 원소 수가 minCount부터 maxCount까지인 리스트. 최소 개수를 채운 뒤에는 원소마다 "더 넣을까"를 묻고,
    /// 그 물음과 원소가 한 구간이 되어 축소가 원소 하나를 통째로 지울 수 있다. 빈 리스트(최소 개수)가 가장 단순하다.
    /// </remarks>
    [StackTraceHidden]
    public static Gen<List<T>> List<T>(Gen<T> item, int minCount = 0, int maxCount = 32)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfNegative(minCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minCount, maxCount);

        var optional = new Gen<(bool More, T Item)>([StackTraceHidden] (d) =>
            d.Choose(1, random => random.UpTo(99) < ContinuePercent ? 1UL : 0UL) == 1 ? (true, d.Draw(item)) : (false, default!));

        return new([StackTraceHidden] (d) =>
        {
            List<T> list = [];
            while (list.Count < minCount) list.Add(d.Draw(item));
            while (list.Count < maxCount)
            {
                var (more, next) = d.Draw(optional);
                if (!more) break;
                list.Add(next);
            }

            return list;
        });
    }

    /// <summary>
    /// 범위의 정수 하나. 0에 가까울수록 작은 선택이 되게 매핑한다. 범위가 0을 끼면 부호를 먼저 고르고(0이 음이 아닌 쪽)
    /// 크기를 고른다. 이 매핑은 재생과 축소가 본다. 새로 뽑을 때 값을 고르는 방법(<see cref="Magnitude"/>, <see cref="NegativeSide"/>)은 기록에 남지 않는다.
    /// </summary>
    static long Integer(Drawer d, long min, long max)
    {
        if (min >= 0) return min + (long)Offset(d, unchecked((ulong)max - (ulong)min));
        if (max <= 0) return max - (long)Offset(d, unchecked((ulong)max - (ulong)min));

        var negatives = unchecked((ulong)-(min + 1)) + 1;
        var nonNegatives = (ulong)max + 1;
        var negative = d.Choose(1, random => NegativeSide(random, negatives, nonNegatives)) == 1;
        return negative ? -1 - (long)Offset(d, negatives - 1) : (long)Offset(d, nonNegatives - 1);
    }

    static ulong Offset(Drawer d, ulong bound) => d.Choose(bound, random => Magnitude(random, bound));

    /// <summary>새로 뽑을 때 경계값을 고르는 비율(백분율). 값은 가설이다. 축소 벤치마크에서 0, 5, 20, 40과 견주고 그대로 두었다(Q482). 한 벤치마크에 맞추지 않도록 #163에서 다시 정한다.</summary>
    const ulong BoundaryPercent = 10;

    /// <summary>새로 뽑을 때 가장 단순한 값 가까이의 작은 값을 고르는 비율(백분율)과 그 범위. 값은 가설이다.</summary>
    const ulong SmallPercent = 20;
    const ulong SmallBound = 16;

    /// <summary>
    /// 새로 뽑을 때 0부터 bound까지의 크기 하나를 고른다. 고르게만 뽑으면 범위의 양 끝, 그 바로 안쪽, 가장 단순한 값 가까이가
    /// 거의 나오지 않는데, 버그는 자주 거기서 드러난다. 그래서 일부는 경계(0, 1, bound - 1, bound: 테스트 설계의 경계값 분석이 고르는 양 끝과 그 바로 안쪽)에서, 일부는 작은 값에서 고르고,
    /// 나머지는 고르게 뽑는다.
    /// </summary>
    static ulong Magnitude(SplitMix64 random, ulong bound)
    {
        var roll = random.UpTo(99);
        if (roll < BoundaryPercent)
            return random.UpTo(3) switch
            {
                0 => 0,
                1 => Math.Min(1, bound),
                2 => bound == 0 ? 0 : bound - 1,
                _ => bound,
            };
        if (roll < BoundaryPercent + SmallPercent) return random.UpTo(Math.Min(SmallBound, bound));
        return random.UpTo(bound);
    }

    /// <summary>
    /// 새로 뽑을 때 음수 쪽을 고를지. 보통은 양쪽 개수에 비례해 골라 범위 전체에서 고르게 뽑고,
    /// 경계값을 고르는 비율만큼은 양쪽을 반반으로 골라 한쪽이 아주 좁아도 그쪽이 나오게 한다.
    /// </summary>
    static ulong NegativeSide(SplitMix64 random, ulong negatives, ulong nonNegatives)
    {
        if (random.UpTo(99) < BoundaryPercent) return random.UpTo(1);
        var total = unchecked(negatives + nonNegatives);
        // 합이 넘치면 범위가 2^64개 전부다. 그때는 64비트 수 하나로 바로 고른다.
        var pick = total == 0 ? random.Next() : random.UpTo(total - 1);
        return pick < negatives ? 1UL : 0UL;
    }
}
