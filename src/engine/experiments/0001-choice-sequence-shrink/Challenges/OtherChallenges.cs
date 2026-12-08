using CsCheck;
using Exp0001.Engine;

namespace Exp0001.Challenges;

/// <summary>
/// difference-1/2/3: 양의 정수 두 개. 첫 수가 10 미만이거나 두 수의 차가 조건을 벗어나면 성립.
/// 1: 차가 0이면 실패 → 최소 [10, 10]. 2: 차가 1~4면 실패 → [10, 6]. 3: 차가 정확히 1이면 실패 → [10, 9].
/// </summary>
public sealed class Difference(int variant) : Challenge<(long A, long B)>
{
    public override string Id => $"difference-{variant}";
    public override long[] Minimal => variant switch { 1 => [20], 2 => [16], _ => [19] };

    protected override (long, long) Generate(Source s) => (G.Int(s, 1, int.MaxValue), G.Int(s, 1, int.MaxValue));

    protected override CsCheck.Gen<(long, long)> CsGen
    {
        get
        {
            var positive = CsCheck.Gen.Int[1, int.MaxValue].Select(x => (long)x);
            return positive.Select(positive, (a, b) => (a, b));
        }
    }

    protected override bool? Holds((long A, long B) v)
    {
        if (v.A < 10) return true;
        var d = Math.Abs(v.A - v.B);
        return variant switch { 1 => d != 0, 2 => d is < 1 or > 4, _ => d != 1 };
    }

    protected override long[] Size((long A, long B) v) => [v.A + v.B];
    protected override string Format((long A, long B) v) => $"[{v.A}, {v.B}]";
}

// ---- calculator ----

public abstract record Expr;
public sealed record Lit(long Value) : Expr;
public sealed record Add(Expr Left, Expr Right) : Expr;
public sealed record Div(Expr Left, Expr Right) : Expr;

/// <summary>
/// calculator: 정수, 덧셈, 나눗셈 식. 리터럴 0으로 나누는 부분식이 없으면 계산이 0으로 나누기 오류를 내지 않는다(틀림: 1 / (3 + -3)).
/// 크기: 노드 수, 리터럴 절댓값 합. 최소: 노드 5개, 합 0 (예: 0 / (0 + 0)).
/// </summary>
public sealed class Calculator : Challenge<Expr>
{
    const int MaxDepth = 4;
    public override string Id => "calculator";
    public override long[] Minimal => [5, 0];

    Expr Gen(Source s, int depth) => s.Span("expr", s =>
    {
        // 깊이 한도에서는 상한 0으로 선택을 하나 읽는다(구조가 깊이와 무관하게 같은 모양이 되게).
        var kind = s.Draw(depth >= MaxDepth ? 0UL : 2UL, (r, _) => r.Unit() < 0.5 ? 0UL : r.Unit() < 0.5 ? 1UL : 2UL);
        return kind switch
        {
            0 => (Expr)new Lit(G.Int(s, int.MinValue, int.MaxValue)),
            1 => new Add(Gen(s, depth + 1), Gen(s, depth + 1)),
            _ => new Div(Gen(s, depth + 1), Gen(s, depth + 1)),
        };
    });

    protected override Expr Generate(Source s) => Gen(s, 0);

    protected override CsCheck.Gen<Expr> CsGen =>
        CsCheck.Gen.Recursive<Expr>((depth, self) => depth >= MaxDepth
            ? CsInt.Select(v => (Expr)new Lit(v))
            : CsCheck.Gen.Frequency(
                (2, CsInt.Select(v => (Expr)new Lit(v))),
                (1, self.Select(self, (l, r) => (Expr)new Add(l, r))),
                (1, self.Select(self, (l, r) => (Expr)new Div(l, r)))));

    static bool DividesByLiteralZero(Expr e) => e switch
    {
        Div(_, Lit(0)) => true,
        Div(var l, var r) => DividesByLiteralZero(l) || DividesByLiteralZero(r),
        Add(var l, var r) => DividesByLiteralZero(l) || DividesByLiteralZero(r),
        _ => false,
    };

    static long Eval(Expr e) => e switch
    {
        Lit(var v) => v,
        Add(var l, var r) => unchecked((int)(Eval(l) + Eval(r))),
        Div(var l, var r) => Divide(Eval(l), Eval(r)),
        _ => throw new InvalidOperationException(),
    };

    static long Divide(long a, long d) => d == 0 ? throw new DivideByZeroException() : d == -1 ? unchecked((int)-a) : a / d;

    protected override bool? Holds(Expr e)
    {
        if (DividesByLiteralZero(e)) return true; // 전제 조건 불만족
        try { Eval(e); return true; }
        catch (DivideByZeroException) { return false; }
    }

    static int Nodes(Expr e) => e switch { Add(var l, var r) => 1 + Nodes(l) + Nodes(r), Div(var l, var r) => 1 + Nodes(l) + Nodes(r), _ => 1 };
    static long Lits(Expr e) => e switch { Lit(var v) => Math.Abs(v), Add(var l, var r) => Lits(l) + Lits(r), Div(var l, var r) => Lits(l) + Lits(r), _ => 0 };

    protected override long[] Size(Expr e) => [Nodes(e), Lits(e)];

    protected override string Format(Expr e) => e switch
    {
        Lit(var v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture),
        Add(var l, var r) => $"({Format(l)} + {Format(r)})",
        Div(var l, var r) => $"({Format(l)} / {Format(r)})",
        _ => "?",
    };
}

// ---- binheap ----

public sealed record Heap(long Value, Heap? Left, Heap? Right);

/// <summary>
/// binheap: 힙 순서(자식 ≥ 부모)를 지키는 이진 트리를 만들고, 틀린 "힙을 정렬된 리스트로" 결과가 정렬되어 있는지 본다.
/// 틀린 함수(우리가 정함): 뿌리를 내보낸 뒤 두 자식을 값 비교 없이 합친다(왼쪽 뿌리를 그대로 위에 둠).
/// 원래 과제의 틀린 함수와 다르므로 알려진 최소도 다르다: 노드 3개, 값 합 1 (뿌리 0, 왼쪽 1, 오른쪽 0).
/// </summary>
public sealed class BinHeap : Challenge<Heap>
{
    const int MaxDepth = 5;
    public override string Id => "binheap";
    public override long[] Minimal => [3, 1];

    Heap? Gen(Source s, long lo, int depth) => s.SpanIf("heap", s =>
    {
        var node = s.Draw(depth >= MaxDepth ? 0UL : 1UL, (r, _) => r.Unit() < 0.6 ? 1UL : 0UL) == 1;
        if (!node) return ((Heap?)null, true);
        var v = G.Int(s, lo, lo + 1000);
        return (new Heap(v, Gen(s, v, depth + 1), Gen(s, v, depth + 1)), true);
    }).Value;

    protected override Heap Generate(Source s) => Gen(s, 0, 0) ?? throw Rejected.Instance;

    protected override CsCheck.Gen<Heap> CsGen => CsHeap(0, 0).Where(h => h is not null).Select(h => h!);

    static CsCheck.Gen<Heap?> CsHeap(long lo, int depth) =>
        depth >= MaxDepth
            ? CsCheck.Gen.Const<Heap?>((Heap?)null)
            : CsCheck.Gen.Frequency(
                (2, CsCheck.Gen.Const<Heap?>((Heap?)null)),
                (3, CsCheck.Gen.Int[0, 1000].SelectMany(d => CsHeap(lo + d, depth + 1).Select(CsHeap(lo + d, depth + 1), (l, r) => (Heap?)new Heap(lo + d, l, r)))));

    static Heap? WrongMerge(Heap? a, Heap? b) => a is null ? b : b is null ? a : a with { Right = WrongMerge(a.Right, b) };

    static List<long> WrongToSorted(Heap? h)
    {
        var result = new List<long>();
        while (h is not null)
        {
            result.Add(h.Value);
            h = WrongMerge(h.Left, h.Right);
        }
        return result;
    }

    protected override bool? Holds(Heap h)
    {
        var xs = WrongToSorted(h);
        return xs.Zip(xs.Skip(1)).All(p => p.First <= p.Second);
    }

    static int Nodes(Heap? h) => h is null ? 0 : 1 + Nodes(h.Left) + Nodes(h.Right);
    static long Sum(Heap? h) => h is null ? 0 : h.Value + Sum(h.Left) + Sum(h.Right);

    protected override long[] Size(Heap h) => [Nodes(h), Sum(h)];

    protected override string Format(Heap h) => Show(h);

    static string Show(Heap? h) => h is null ? "-" : $"({h.Value} {Show(h.Left)} {Show(h.Right)})";
}

public static class All
{
    public static IReadOnlyList<IChallenge> Challenges { get; } =
    [
        new Reverse(), new Deletion(), new Distinct(), new Coupling(), new NestedLists(), new LargeUnionList(),
        new LengthList(), new Bound5(), new Calculator(), new BinHeap(),
        new Difference(1), new Difference(2), new Difference(3),
    ];
}
