using CsCheck;

namespace Proofmark.Benchmarks.ShrinkChallenge;

// 리스트 과제. 과제마다 알려진 최소와 그 근거(인용한 과제 문서나 우리의 추론)를 적는다. 과제 문서는
// jlink/shrinking-challenge@54c577b의 challenges/<이름>.md이고 라이선스가 없어 인용만 한다. 생성기와 크기는 실험 README의 "과제" 표를 따른다.

/// <summary>
/// reverse: 정수 리스트를 뒤집으면 원래 리스트와 같다(틀림). challenges/reverse.md는 최소를 적지 않는다.
/// 알려진 최소: 원소 두 개, 절댓값 합 1(예: [0, 1]). 추론: 빈 리스트와 원소 하나인 리스트는 뒤집어도 같고, 원소 두 개는 서로 다를 때만 실패하며,
/// 서로 다른 두 정수의 절댓값 합은 1 이상이다. MacIver &amp; Donaldson(ECOOP 2020) 4.3절이 잰 Hypothesis의 평균 크기도 2.00이다.
/// </summary>
public sealed class Reverse : Challenge<List<int>>
{
    static readonly Gen<List<int>> Values = Gen.List(AnyInt);

    public override string Id => "reverse";

    public override IReadOnlyList<long> Minimal => [2, 1];

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<List<int>>.Current.Check(d.Draw(Values)), Probe<List<int>>.Current.Options);

    protected override void Property(Probe<List<int>> probe) => Probe<List<int>>.Using(probe, Check);

    protected override CsCheck.Gen<List<int>> CsCheckGen => CsCheck.Gen.Int.List;

    public override bool Holds(List<int> value) => Enumerable.Reverse(value).SequenceEqual(value);

    public override long[] Size(List<int> value) => [value.Count, AbsSum(value)];

    public override string Show(List<int> value) => List(value);
}

/// <summary>
/// deletion: 리스트에서 원소 x를 하나 지우면 x가 더는 없다. 지우는 함수는 첫 번째 것만 지우므로 x가 두 번 있으면 틀린다.
/// 알려진 최소: ([0, 0], 0). 출처: challenges/deletion.md가 이 값을 기대하는 가장 작은 반례로 적는다.
/// 크기: 원소 수, 절댓값 합, |x|.
/// </summary>
public sealed class Deletion : Challenge<(List<int> Items, int Removed)>
{
    static readonly Gen<(List<int>, int)> Values = Gen.List(AnyInt, minCount: 1).SelectMany(items => Gen.Int(0, items.Count - 1), (items, index) => (items, items[index]));

    public override string Id => "deletion";

    public override IReadOnlyList<long> Minimal => [2, 0, 0];

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<(List<int> Items, int Removed)>.Current.Check(d.Draw(Values)), Probe<(List<int> Items, int Removed)>.Current.Options);

    protected override void Property(Probe<(List<int> Items, int Removed)> probe) => Probe<(List<int> Items, int Removed)>.Using(probe, Check);

    protected override CsCheck.Gen<(List<int> Items, int Removed)> CsCheckGen =>
        CsCheck.Gen.Int.List[1, 64].SelectMany(items => CsCheck.Gen.Int[0, items.Count - 1].Select(index => (items, items[index])));

    public override bool Holds((List<int> Items, int Removed) value)
    {
        List<int> rest = [.. value.Items];
        rest.Remove(value.Removed);
        return !rest.Contains(value.Removed);
    }

    public override long[] Size((List<int> Items, int Removed) value) => [value.Items.Count, AbsSum(value.Items), Math.Abs((long)value.Removed)];

    public override string Show((List<int> Items, int Removed) value) => $"({List(value.Items)}, {value.Removed})";
}

/// <summary>
/// distinct: 정수 리스트에 서로 다른 값이 셋 이상 있지 않다(틀림). 알려진 최소: [0, 1, -1] 또는 [0, 1, 2].
/// 출처: challenges/distinct.md가 이 둘을 기대하는 가장 작은 반례로 적는다. 둘 다 인정하도록 크기 상한(원소 3개, 절댓값 합 3)으로 적는다.
/// </summary>
public sealed class Distinct : Challenge<List<int>>
{
    static readonly Gen<List<int>> Values = Gen.List(AnyInt);

    public override string Id => "distinct";

    public override IReadOnlyList<long> Minimal => [3, 3];

    protected override bool MinimalIsExact => false;

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<List<int>>.Current.Check(d.Draw(Values)), Probe<List<int>>.Current.Options);

    protected override void Property(Probe<List<int>> probe) => Probe<List<int>>.Using(probe, Check);

    protected override CsCheck.Gen<List<int>> CsCheckGen => CsCheck.Gen.Int.List;

    public override bool Holds(List<int> value) => value.Distinct().Count() < 3;

    public override long[] Size(List<int> value) => [value.Count, AbsSum(value)];

    public override string Show(List<int> value) => List(value);
}

/// <summary>
/// coupling: 원소가 0..n-1인 길이 n 리스트에서 xs[i] ≠ i이면 xs[xs[i]] ≠ i다(틀림: 두 자리가 서로를 가리키면 깨진다).
/// 생성: 0..10 정수 리스트를 만들고 원소마다 길이로 나눈 나머지로 바꾼다. 알려진 최소: [1, 0]. 출처: challenges/coupling.md가 이 값을 기대하는
/// 가장 작은 반례로 적는다. property의 식은 과제 문서에 없고 실험에서 구현한 LLM의 기억에서 왔다(실험 README의 출처 표).
/// </summary>
public sealed class Coupling : Challenge<List<int>>
{
    static readonly Gen<List<int>> Values = Gen.List(Gen.Int(0, 10)).Select(Wrap);

    public override string Id => "coupling";

    public override IReadOnlyList<long> Minimal => [2, 1];

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<List<int>>.Current.Check(d.Draw(Values)), Probe<List<int>>.Current.Options);

    protected override void Property(Probe<List<int>> probe) => Probe<List<int>>.Using(probe, Check);

    protected override CsCheck.Gen<List<int>> CsCheckGen => CsCheck.Gen.Int[0, 10].List.Select(Wrap);

    static List<int> Wrap(List<int> items) => [.. items.Select(x => x % items.Count)];

    public override bool Holds(List<int> value)
    {
        for (var i = 0; i < value.Count; i++)
        {
            if (value[i] != i && value[value[i]] == i) return false;
        }

        return true;
    }

    public override long[] Size(List<int> value) => [value.Count, AbsSum(value)];

    public override string Show(List<int> value) => List(value);
}

/// <summary>
/// nestedlists: 정수 리스트들의 길이 합이 10 이하다(틀림). 알려진 최소: 바깥 리스트 하나에 0 열한 개.
/// 출처: challenges/nestedlists.md가 원소 11개짜리 리스트 하나로 줄이는 것을 목표로 적는다. 추론: 길이 합이 11인 것이 가장 작은 실패이고,
/// 그 가운데 바깥 리스트가 하나, 값이 모두 0인 것이 가장 작다. 크기: 전체 원소 수, 바깥 리스트 수, 절댓값 합.
/// </summary>
public sealed class NestedLists : Challenge<List<List<int>>>
{
    static readonly Gen<List<List<int>>> Values = Gen.List(Gen.List(AnyInt));

    public override string Id => "nestedlists";

    public override IReadOnlyList<long> Minimal => [11, 1, 0];

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<List<List<int>>>.Current.Check(d.Draw(Values)), Probe<List<List<int>>>.Current.Options);

    protected override void Property(Probe<List<List<int>>> probe) => Probe<List<List<int>>>.Using(probe, Check);

    protected override CsCheck.Gen<List<List<int>>> CsCheckGen => CsCheck.Gen.Int.List.List;

    public override bool Holds(List<List<int>> value) => value.Sum(items => items.Count) <= 10;

    public override long[] Size(List<List<int>> value) => [value.Sum(items => items.Count), value.Count, value.Sum(AbsSum)];

    public override string Show(List<List<int>> value) => Lists(value);
}

/// <summary>
/// large-union-list: 리스트들에 나온 서로 다른 정수가 넷 이하다(틀림). challenges/large_union_list.md는 하나의 최소를 적지 않고,
/// 다섯 값을 한 리스트에 담은 것과 다섯 리스트로 나눈 것을 서로 바꿀 수 있어야 한다고 적는다.
/// 알려진 최소(실험 README의 정의): 바깥 리스트 하나에 서로 다른 값 다섯 개. 값의 크기는 보지 않는다(실험 구현 일지 2). 크기: 바깥 리스트 수, 전체 원소 수.
/// </summary>
public sealed class LargeUnionList : Challenge<List<List<int>>>
{
    static readonly Gen<List<List<int>>> Values = Gen.List(Gen.List(AnyInt));

    public override string Id => "large-union-list";

    public override IReadOnlyList<long> Minimal => [1, 5];

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<List<List<int>>>.Current.Check(d.Draw(Values)), Probe<List<List<int>>>.Current.Options);

    protected override void Property(Probe<List<List<int>>> probe) => Probe<List<List<int>>>.Using(probe, Check);

    protected override CsCheck.Gen<List<List<int>>> CsCheckGen => CsCheck.Gen.Int.List.List;

    public override bool Holds(List<List<int>> value) => value.SelectMany(items => items).Distinct().Count() <= 4;

    public override long[] Size(List<List<int>> value) => [value.Count, value.Sum(items => items.Count), value.Sum(AbsSum)];

    public override string Show(List<List<int>> value) => Lists(value);
}

/// <summary>
/// lengthlist: 길이 1~100을 먼저 고르고(bind) 0~1000 원소를 정확히 그만큼 만든다. 최댓값이 900 미만이다(틀림).
/// 알려진 최소: [900]. 출처: challenges/lengthlist.md가 이 값으로 안정적으로 줄이는 것을 과제로 적는다. 크기: 원소 수, 값의 합.
/// </summary>
public sealed class LengthList : Challenge<List<int>>
{
    static readonly Gen<List<int>> Values = Gen.Int(1, 100).SelectMany(length => Gen.List(Gen.Int(0, 1000), length, length));

    public override string Id => "lengthlist";

    public override IReadOnlyList<long> Minimal => [1, 900];

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<List<int>>.Current.Check(d.Draw(Values)), Probe<List<int>>.Current.Options);

    protected override void Property(Probe<List<int>> probe) => Probe<List<int>>.Using(probe, Check);

    protected override CsCheck.Gen<List<int>> CsCheckGen => CsCheck.Gen.Int[1, 100].SelectMany(length => CsCheck.Gen.Int[0, 1000].List[length]);

    public override bool Holds(List<int> value) => value.Max() < 900;

    public override long[] Size(List<int> value) => [value.Count, value.Sum(v => (long)v)];

    public override string Show(List<int> value) => List(value);
}

/// <summary>
/// bound5: 16비트 정수 리스트 다섯 개. 리스트마다 (16비트로 넘치는) 합이 256 미만이면 모든 값의 합도 5×256 미만이다(넘침 때문에 틀림).
/// 알려진 최소: 원소 두 개, 절댓값 합 32769(예: ([-32768], [-1], [], [], [])). 출처: challenges/bound5.md가 최소가 대략 이런 꼴이라고 적는다.
/// 추론: 원소 하나는 그 리스트의 합이 전체 합이라 깨지 못한다. 두 원소 a, b는 서로 다른 리스트에 있어야 하고(같은 리스트면 그 합이 전체 합이다),
/// a, b &lt; 256, a, b ≥ -32768에서 넘친 합이 1280 이상이려면 a + b ≤ -32769여야 하므로 둘 다 음수이고 절댓값 합은 32769 이상이다.
/// </summary>
public sealed class Bound5 : Challenge<List<short>[]>
{
    static readonly Gen<List<short>> Part = Gen.List(Gen.Int(short.MinValue, short.MaxValue).Select(v => (short)v));

    public override string Id => "bound5";

    public override IReadOnlyList<long> Minimal => [2, 32769];

    [Proposition]
    public static void Check() =>
        Prop.Check(d => Probe<List<short>[]>.Current.Check([d.Draw(Part), d.Draw(Part), d.Draw(Part), d.Draw(Part), d.Draw(Part)]), Probe<List<short>[]>.Current.Options);

    protected override void Property(Probe<List<short>[]> probe) => Probe<List<short>[]>.Using(probe, Check);

    protected override CsCheck.Gen<List<short>[]> CsCheckGen => CsCheck.Gen.Short.List.Array[5];

    static short Sum16(IEnumerable<short> values) => values.Aggregate((short)0, (sum, v) => unchecked((short)(sum + v)));

    public override bool Holds(List<short>[] value) => !value.All(part => Sum16(part) < 256) || Sum16(value.SelectMany(part => part)) < 5 * 256;

    public override long[] Size(List<short>[] value) => [value.Sum(part => part.Count), value.Sum(part => part.Sum(v => Math.Abs((long)v)))];

    public override string Show(List<short>[] value) => "(" + string.Join(", ", value.Select(part => List(part.Select(v => (int)v)))) + ")";
}
