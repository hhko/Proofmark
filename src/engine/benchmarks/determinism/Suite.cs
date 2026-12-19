using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Proofmark.Benchmarks.Determinism;

/// <summary>
/// property 실행 하나에서 본문이 뽑은 값의 기록: 사례마다 한 줄. 선택 기록 자체는 엔진 안에 있으므로, 본문이 뽑은 값(선택 기록에서 만든 값)을
/// 사례마다 적어 선택 흐름을 비교한다. 실패한 사례의 선택 기록은 재현 토큰에서 따로 읽는다(<see cref="Tokens.Choices"/>).
/// 값은 고정 문화권으로 쓴다. 실행 하나가 하나를 만들고 함께 쓰지 않는다.
/// </summary>
public sealed class Trace(PropertyOptions options)
{
    readonly StringBuilder text = new();
    int cases;

    public PropertyOptions Options { get; } = options;

    /// <summary>사례 하나를 시작한다. 본문의 맨 앞에서 부른다.</summary>
    public void Case()
    {
        if (cases > 0) text.Append('\n');
        text.Append(CultureInfo.InvariantCulture, $"  case {cases++}:");
    }

    /// <summary>값 하나를 뽑고 적는다.</summary>
    public T Draw<T>(Drawer drawer, Gen<T> gen)
    {
        ArgumentNullException.ThrowIfNull(drawer);
        var value = drawer.Draw(gen);
        text.Append(' ').Append(Show(value));
        return value;
    }

    /// <summary>사례마다 한 줄, 줄바꿈으로 끝난다. 사례가 없으면 빈 문자열.</summary>
    public string Text => cases == 0 ? string.Empty : text + "\n";

    static string Show(object? value) => value switch
    {
        null => "null",
        string s => "\"" + s + "\"",
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        ITuple tuple => "(" + string.Join(",", Enumerable.Range(0, tuple.Length).Select(i => Show(tuple[i]))) + ")",
        IEnumerable items => "[" + string.Join(",", items.Cast<object?>().Select(Show)) + "]",
        _ => value.ToString() ?? "null",
    };
}

/// <summary>모음의 property가 반증될 때 던지는 예외. 메시지는 고정 문자열이라 문화권을 타지 않는다.</summary>
public sealed class PropertyViolation(string claim) : Exception(claim);

/// <summary>모음의 property 하나: 이름과, 주어진 기록으로 그 property를 한 번 돌리는 함수.</summary>
public sealed record Property(string Name, Action<Trace> Run);

/// <summary>
/// 고정한 property 모음. 통과하는 것과 실패하는 것, 리스트, 앞의 값에 따라 범위가 정해지는 뽑기(SelectMany, 명령형, Compose), 버리는 사례(Where),
/// async 본문을 섞었다. 고치면 출력이 바뀌므로 replay-fixture.json을 다시 만든다(<c>fixture --write</c>).
/// </summary>
public sealed class Suite
{
    /// <summary>모음 전체, 출력 순서.</summary>
    public static IReadOnlyList<Property> All { get; } =
    [
        new(nameof(AdditionCommutes), AdditionCommutes),
        new(nameof(ReverseTwiceIsIdentity), ReverseTwiceIsIdentity),
        new(nameof(SortedListIsOrdered), SortedListIsOrdered),
        new(nameof(DependentRangeHolds), DependentRangeHolds),
        new(nameof(ComposedCountInRange), ComposedCountInRange),
        new(nameof(FilteredValueIsEven), FilteredValueIsEven),
        new(nameof(NoValueAbove900), NoValueAbove900),
        new(nameof(ListSumBelow60), ListSumBelow60),
        new(nameof(DependentPairDiffers), DependentPairDiffers),
        new(nameof(LabelAndOffsetFitAsync), trace => LabelAndOffsetFitAsync(trace).GetAwaiter().GetResult()),
    ];

    [Proposition]
    public static void AdditionCommutes(Trace trace) => Prop.Check(d =>
    {
        trace.Case();
        var a = trace.Draw(d, Gen.Int(-1000, 1000));
        var b = trace.Draw(d, Gen.Int(-1000, 1000));
        Holds(a + b == b + a, "a + b differs from b + a");
    }, trace.Options);

    [Proposition]
    public static void ReverseTwiceIsIdentity(Trace trace) => Prop.Check(d =>
    {
        trace.Case();
        var items = trace.Draw(d, Gen.List(Gen.Int(-100, 100)));
        List<int> twice = [.. Enumerable.Reverse(Enumerable.Reverse(items))];
        Holds(twice.SequenceEqual(items), "reversing twice changed the list");
    }, trace.Options);

    [Proposition]
    public static void SortedListIsOrdered(Trace trace) => Prop.Check(d =>
    {
        trace.Case();
        var items = trace.Draw(d, Gen.List(Gen.Long(-1_000_000, 1_000_000), 0, 20));
        List<long> sorted = [.. items.Order()];
        Holds(sorted.Zip(sorted.Skip(1)).All(pair => pair.First <= pair.Second), "the sorted list is out of order");
    }, trace.Options);

    /// <summary>두 번째 뽑기의 범위가 첫 번째 값에 달렸다(명령형).</summary>
    [Proposition]
    public static void DependentRangeHolds(Trace trace) => Prop.Check(d =>
    {
        trace.Case();
        var low = trace.Draw(d, Gen.Int(0, 100));
        var high = trace.Draw(d, Gen.Int(low, low + 50));
        Holds(low <= high && high - low <= 50, "the dependent value left its range");
    }, trace.Options);

    /// <summary>앞의 선택이 어느 생성기로 뽑을지 정한다(Compose).</summary>
    [Proposition]
    public static void ComposedCountInRange(Trace trace) => Prop.Check(d =>
    {
        trace.Case();
        var count = trace.Draw(d, Gen.Compose(inner => inner.Draw(Gen.Bool())
            ? inner.Draw(Gen.List(Gen.Int(0, 9), 1, 5)).Count
            : inner.Draw(Gen.Int(1, 5))));
        Holds(count is >= 1 and <= 5, "the count left 1..5");
    }, trace.Options);

    /// <summary>조건을 만족하지 않는 값을 다시 뽑는다(Where).</summary>
    [Proposition]
    public static void FilteredValueIsEven(Trace trace) => Prop.Check(d =>
    {
        trace.Case();
        var value = trace.Draw(d, Gen.Int(0, 1000).Where(x => x % 2 == 0));
        Holds(value % 2 == 0, "the filtered value is odd");
    }, trace.Options);

    [Proposition]
    public static void NoValueAbove900(Trace trace) => Prop.Check(d =>
    {
        trace.Case();
        var value = trace.Draw(d, Gen.Int(0, 1000));
        Holds(value <= 900, "a value is above 900");
    }, trace.Options);

    [Proposition]
    public static void ListSumBelow60(Trace trace) => Prop.Check(d =>
    {
        trace.Case();
        var items = trace.Draw(d, Gen.List(Gen.Int(0, 20)));
        Holds(items.Sum() < 60, "the sum reached 60");
    }, trace.Options);

    /// <summary>두 번째 값의 범위가 첫 번째 값에 달렸다(SelectMany).</summary>
    [Proposition]
    public static void DependentPairDiffers(Trace trace) => Prop.Check(d =>
    {
        trace.Case();
        var (first, second) = trace.Draw(d, Gen.Int(0, 10).SelectMany(x => Gen.Int(0, x), (x, y) => (x, y)));
        Holds(first == 0 || second < first, "the second value reached the first");
    }, trace.Options);

    /// <summary>async 본문. 사례 가운데 다른 스레드로 넘어갈 수 있다.</summary>
    [Proposition]
    public static Task LabelAndOffsetFitAsync(Trace trace) => Prop.CheckAsync(async (d, _) =>
    {
        trace.Case();
        var label = trace.Draw(d, Gen.Element("alpha", "beta", "gamma", "delta"));
        await Task.Yield();
        var offset = trace.Draw(d, Gen.Long(-50, 50));
        Holds(label.Length + offset < 50, "the label and offset reached 50");
    }, trace.Options);

    static void Holds(bool condition, string claim)
    {
        if (!condition) throw new PropertyViolation(claim);
    }
}
