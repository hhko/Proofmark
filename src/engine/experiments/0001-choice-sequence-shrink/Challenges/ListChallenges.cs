using CsCheck;
using Exp0001.Engine;

namespace Exp0001.Challenges;

// 과제 정의는 README "과제" 표를 우리 말로 옮긴 것이다. 출처: jlink/shrinking-challenge@54c577b (인용만).

/// <summary>reverse: 리스트를 뒤집으면 원래와 같다(틀린 property). 최소: 원소 두 개, 절댓값 합 1.</summary>
public sealed class Reverse : Challenge<List<long>>
{
    public override string Id => "reverse";
    public override long[] Minimal => [2, 1];
    protected override List<long> Generate(Source s) => G.List(s, s => G.Int(s, int.MinValue, int.MaxValue));
    protected override CsCheck.Gen<List<long>> CsGen => CsIntList;
    protected override bool? Holds(List<long> xs) => xs.AsEnumerable().Reverse().SequenceEqual(xs);
    protected override long[] Size(List<long> xs) => [xs.Count, AbsSum(xs)];
    protected override string Format(List<long> xs) => L(xs);
}

/// <summary>deletion: x를 하나 지우면 x가 없다(지우는 함수는 첫 번째만 지움). 최소: ([0, 0], 0).</summary>
public sealed class Deletion : Challenge<(List<long> Xs, long X)>
{
    public override string Id => "deletion";
    public override long[] Minimal => [2, 0, 0];

    protected override (List<long>, long) Generate(Source s)
    {
        var xs = G.List(s, s => G.Int(s, int.MinValue, int.MaxValue), min: 1);
        return (xs, xs[(int)G.Int(s, 0, xs.Count - 1)]);
    }

    protected override CsCheck.Gen<(List<long>, long)> CsGen =>
        CsInt.List[1, 64].SelectMany(xs => CsCheck.Gen.Int[0, xs.Count - 1].Select(i => (xs, xs[i])));

    protected override bool? Holds((List<long> Xs, long X) v)
    {
        var copy = new List<long>(v.Xs);
        copy.Remove(v.X);
        return !copy.Contains(v.X);
    }

    protected override long[] Size((List<long> Xs, long X) v) => [v.Xs.Count, AbsSum(v.Xs), Math.Abs(v.X)];
    protected override string Format((List<long> Xs, long X) v) => $"({L(v.Xs)}, {v.X})";
}

/// <summary>distinct: 서로 다른 값이 3개 이상 있지 않다. 최소: [0, 1, -1] 또는 [0, 1, 2] (둘 다 인정).</summary>
public sealed class Distinct : Challenge<List<long>>
{
    public override string Id => "distinct";
    public override long[] Minimal => [3, 3];
    public override bool MinimalIsExact => false;
    protected override List<long> Generate(Source s) => G.List(s, s => G.Int(s, int.MinValue, int.MaxValue));
    protected override CsCheck.Gen<List<long>> CsGen => CsIntList;
    protected override bool? Holds(List<long> xs) => xs.Distinct().Count() < 3;
    protected override long[] Size(List<long> xs) => [xs.Count, AbsSum(xs)];
    protected override string Format(List<long> xs) => L(xs);
}

/// <summary>
/// coupling: 원소가 0..n-1 범위인 길이 n 리스트에서 xs[i] ≠ i이면 xs[xs[i]] ≠ i.
/// 생성: 0..10 정수 리스트를 만들고 각 원소를 길이로 나눈 나머지로 바꾼다. 최소: [1, 0].
/// (property 정의는 과제 설명에 없고 구현하는 LLM의 기억에서 왔다. README 출처 표.)
/// </summary>
public sealed class Coupling : Challenge<List<long>>
{
    public override string Id => "coupling";
    public override long[] Minimal => [2, 1];
    static List<long> Wrap(List<long> xs) => [.. xs.Select(x => x % xs.Count)];
    protected override List<long> Generate(Source s) => Wrap(G.List(s, s => G.Int(s, 0, 10)));
    protected override CsCheck.Gen<List<long>> CsGen => CsCheck.Gen.Int[0, 10].Select(x => (long)x).List.Select(Wrap);

    protected override bool? Holds(List<long> xs)
    {
        for (var i = 0; i < xs.Count; i++)
            if (xs[i] != i && xs[(int)xs[i]] == i) return false;
        return true;
    }

    protected override long[] Size(List<long> xs) => [xs.Count, AbsSum(xs)];
    protected override string Format(List<long> xs) => L(xs);
}

/// <summary>nestedlists: 안쪽 리스트 길이의 합이 10 이하. 최소: 바깥 하나, 0 열한 개.</summary>
public sealed class NestedLists : Challenge<List<List<long>>>
{
    public override string Id => "nestedlists";
    public override long[] Minimal => [11, 1, 0];
    protected override List<List<long>> Generate(Source s) => G.List(s, s => G.List(s, s => G.Int(s, int.MinValue, int.MaxValue)));
    protected override CsCheck.Gen<List<List<long>>> CsGen => CsIntList.List;
    protected override bool? Holds(List<List<long>> xss) => xss.Sum(xs => xs.Count) <= 10;
    protected override long[] Size(List<List<long>> xss) => [xss.Sum(xs => xs.Count), xss.Count, xss.Sum(AbsSum)];
    protected override string Format(List<List<long>> xss) => LL(xss);
}

/// <summary>large-union-list: 리스트들에 나온 서로 다른 정수가 4개 이하. 최소: 리스트 하나에 서로 다른 값 다섯 개(README 표). 값의 크기는 보지 않는다(구현 일지 2).</summary>
public sealed class LargeUnionList : Challenge<List<List<long>>>
{
    public override string Id => "large-union-list";
    public override long[] Minimal => [1, 5];
    protected override List<List<long>> Generate(Source s) => G.List(s, s => G.List(s, s => G.Int(s, int.MinValue, int.MaxValue)));
    protected override CsCheck.Gen<List<List<long>>> CsGen => CsIntList.List;
    protected override bool? Holds(List<List<long>> xss) => xss.SelectMany(xs => xs).Distinct().Count() <= 4;
    protected override long[] Size(List<List<long>> xss) => [xss.Count, xss.Sum(xs => xs.Count), xss.Sum(AbsSum)];
    protected override string Format(List<List<long>> xss) => LL(xss);
}

/// <summary>lengthlist: 길이 1~100을 먼저 고르고(bind) 0~1000 원소를 그만큼 만든다. 최댓값이 900 미만. 최소: [900].</summary>
public sealed class LengthList : Challenge<List<long>>
{
    public override string Id => "lengthlist";
    public override long[] Minimal => [1, 900];

    protected override List<long> Generate(Source s)
    {
        var n = G.Int(s, 1, 100);
        var xs = new List<long>();
        for (var i = 0; i < n; i++) xs.Add(s.Span("item", s => G.Int(s, 0, 1000)));
        return xs;
    }

    protected override CsCheck.Gen<List<long>> CsGen =>
        CsCheck.Gen.Int[1, 100].SelectMany(n => CsCheck.Gen.Int[0, 1000].Select(x => (long)x).List[n]);

    protected override bool? Holds(List<long> xs) => xs.Max() < 900;
    protected override long[] Size(List<long> xs) => [xs.Count, xs.Sum()];
    protected override string Format(List<long> xs) => L(xs);
}

/// <summary>
/// bound5: 16비트 정수 리스트 다섯 개. 각 리스트의 (16비트로 넘치는) 합이 256 미만이면 전체 합도 5×256 미만이다(넘침 때문에 틀림).
/// 최소: 원소 두 개, 절댓값 합 32769 (예: [-32768], [-1]).
/// </summary>
public sealed class Bound5 : Challenge<List<long>[]>
{
    public override string Id => "bound5";
    public override long[] Minimal => [2, 32769];
    static short Sum16(IEnumerable<long> xs) => unchecked((short)xs.Aggregate(0, (a, x) => (short)(a + x)));

    protected override List<long>[] Generate(Source s) =>
        [.. Enumerable.Range(0, 5).Select(_ => s.Span("part", s => G.List(s, s => G.Int(s, short.MinValue, short.MaxValue))))];

    protected override CsCheck.Gen<List<long>[]> CsGen => CsCheck.Gen.Short.Select(x => (long)x).List.Array[5];

    protected override bool? Holds(List<long>[] parts)
    {
        if (!parts.All(p => Sum16(p) < 256)) return true; // 전제 조건 불만족은 성립으로 본다(두 엔진 동일)
        return Sum16(parts.SelectMany(p => p)) < 5 * 256;
    }

    protected override long[] Size(List<long>[] parts) => [parts.Sum(p => p.Count), parts.Sum(AbsSum)];
    protected override string Format(List<long>[] parts) => "(" + string.Join(", ", parts.Select(L)) + ")";
}
