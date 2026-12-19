using System.Globalization;
using CsCheck;

namespace Proofmark.Benchmarks.ShrinkChallenge;

// 수, 식, 트리 과제. 근거를 적는 방법은 ListChallenges.cs와 같다.

/// <summary>
/// difference: 양의 정수 두 개. 첫 수가 10 미만이거나 두 수의 차가 조건을 벗어나면 성립한다. 출처: challenges/difference.md의 세 시험.
/// 크기는 두 수의 합이고, 세 변형 모두 알려진 최소가 그 합의 유일한 값이다(첫 수 ≥ 10과 차의 조건에서 합이 가장 작은 쌍).
/// </summary>
public abstract class Difference : Challenge<(int First, int Second)>
{
    /// <summary>양의 정수(1 이상의 32비트 정수).</summary>
    protected static Gen<(int, int)> Values { get; } = Gen.Int(1, int.MaxValue).SelectMany(_ => Gen.Int(1, int.MaxValue), (first, second) => (first, second));

    protected override CsCheck.Gen<(int First, int Second)> CsCheckGen
    {
        get
        {
            var positive = CsCheck.Gen.Int[1, int.MaxValue];
            return positive.Select(positive, (first, second) => (first, second));
        }
    }

    /// <summary>차가 이 변형의 실패 조건에 드는가.</summary>
    protected abstract bool Fails(long difference);

    public override bool Holds((int First, int Second) value) => value.First < 10 || !Fails(Math.Abs((long)value.First - value.Second));

    public override long[] Size((int First, int Second) value) => [(long)value.First + value.Second];

    public override string Show((int First, int Second) value) => string.Create(CultureInfo.InvariantCulture, $"[{value.First}, {value.Second}]");
}

/// <summary>difference-1: 차가 0이면 실패. 알려진 최소: [10, 10](challenges/difference.md 시험 1). 첫 수 ≥ 10이고 두 수가 같으면 합은 20 이상이다.</summary>
public sealed class DifferenceNotZero : Difference
{
    public override string Id => "difference-1";

    public override IReadOnlyList<long> Minimal => [20];

    protected override bool Fails(long difference) => difference == 0;

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<(int First, int Second)>.Current.Check(d.Draw(Values)), Probe<(int First, int Second)>.Current.Options);

    protected override void Property(Probe<(int First, int Second)> probe) => Probe<(int First, int Second)>.Using(probe, Check);
}

/// <summary>difference-2: 차가 1~4면 실패. 알려진 최소: [10, 6](시험 2). 첫 수 ≥ 10에서 합이 가장 작으려면 둘째 수가 첫 수 - 4다.</summary>
public sealed class DifferenceNotSmall : Difference
{
    public override string Id => "difference-2";

    public override IReadOnlyList<long> Minimal => [16];

    protected override bool Fails(long difference) => difference is >= 1 and <= 4;

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<(int First, int Second)>.Current.Check(d.Draw(Values)), Probe<(int First, int Second)>.Current.Options);

    protected override void Property(Probe<(int First, int Second)> probe) => Probe<(int First, int Second)>.Using(probe, Check);
}

/// <summary>difference-3: 차가 정확히 1이면 실패. 알려진 최소: [10, 9](시험 3). 첫 수 ≥ 10에서 합이 가장 작으려면 둘째 수가 첫 수 - 1이다.</summary>
public sealed class DifferenceNotOne : Difference
{
    public override string Id => "difference-3";

    public override IReadOnlyList<long> Minimal => [19];

    protected override bool Fails(long difference) => difference == 1;

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<(int First, int Second)>.Current.Check(d.Draw(Values)), Probe<(int First, int Second)>.Current.Options);

    protected override void Property(Probe<(int First, int Second)> probe) => Probe<(int First, int Second)>.Using(probe, Check);
}

/// <summary>calculator의 식: 정수, 덧셈, 나눗셈.</summary>
public abstract record Expr;

public sealed record Literal(int Value) : Expr;

public sealed record Sum(Expr Left, Expr Right) : Expr;

public sealed record Quotient(Expr Left, Expr Right) : Expr;

/// <summary>
/// calculator: 리터럴 0으로 나누는 부분식이 없으면 식을 계산할 때 0으로 나누지 않는다(틀림: 나누는 쪽이 계산해서 0이 될 수 있다).
/// 출처: challenges/calculator.md. 과제 문서는 최소를 적지 않는다. 알려진 최소: 노드 5개, 리터럴 절댓값 합 0(예: 0 / (0 + 0)).
/// 추론: 노드 1개와 3개짜리 식은 리터럴이거나, 리터럴을 리터럴로 나누거나(나누는 쪽이 0이면 전제 조건 밖), 나눗셈이 없다. 그러므로 나누는 쪽이
/// 덧셈이나 나눗셈인 노드 5개가 가장 작고, 0 / (0 + 0)이 리터럴 합 0을 이룬다. 크기: 노드 수, 리터럴 절댓값 합. 깊이 한도 4는 실험과 같다.
/// </summary>
public sealed class Calculator : Challenge<Expr>
{
    const int MaxDepth = 4;

    static readonly Gen<Expr> Leaf = AnyInt.Select(v => (Expr)new Literal(v));

    /// <summary>깊이마다의 식 생성기. 깊이 한도에서는 리터럴만, 그 위에서는 리터럴, 덧셈, 나눗셈 가운데 하나(앞이 단순하다).</summary>
    static readonly Gen<Expr>[] Expressions = Build();

    static Gen<Expr>[] Build()
    {
        var byDepth = new Gen<Expr>[MaxDepth + 1];
        byDepth[MaxDepth] = Leaf;
        for (var depth = MaxDepth - 1; depth >= 0; depth--)
        {
            var child = byDepth[depth + 1];
            byDepth[depth] = Gen.OneOf(
                Leaf,
                Gen.Compose(d => (Expr)new Sum(d.Draw(child), d.Draw(child))),
                Gen.Compose(d => (Expr)new Quotient(d.Draw(child), d.Draw(child))));
        }

        return byDepth;
    }

    public override string Id => "calculator";

    public override IReadOnlyList<long> Minimal => [5, 0];

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<Expr>.Current.Check(d.Draw(Expressions[0])), Probe<Expr>.Current.Options);

    protected override void Property(Probe<Expr> probe) => Probe<Expr>.Using(probe, Check);

    protected override CsCheck.Gen<Expr> CsCheckGen
    {
        get
        {
            var leaf = CsCheck.Gen.Int.Select(v => (Expr)new Literal(v));
            return CsCheck.Gen.Recursive<Expr>((depth, self) => depth >= MaxDepth
                ? leaf
                : CsCheck.Gen.Frequency(
                    (2, leaf),
                    (1, self.Select(self, (left, right) => (Expr)new Sum(left, right))),
                    (1, self.Select(self, (left, right) => (Expr)new Quotient(left, right)))));
        }
    }

    static bool DividesByLiteralZero(Expr e) => e switch
    {
        Quotient(_, Literal(0)) => true,
        Quotient(var left, var right) => DividesByLiteralZero(left) || DividesByLiteralZero(right),
        Sum(var left, var right) => DividesByLiteralZero(left) || DividesByLiteralZero(right),
        _ => false,
    };

    /// <summary>32비트 정수로 계산한다. 덧셈은 넘치면 감고, int.MinValue / -1도 감는다. 0으로 나누면 DivideByZeroException이다.</summary>
    static int Evaluate(Expr e) => e switch
    {
        Literal(var v) => v,
        Sum(var left, var right) => unchecked(Evaluate(left) + Evaluate(right)),
        Quotient(var left, var right) => Divide(Evaluate(left), Evaluate(right)),
        _ => throw new InvalidOperationException("unknown expression"),
    };

    static int Divide(int dividend, int divisor) => divisor switch
    {
        0 => throw new DivideByZeroException(),
        -1 => unchecked(-dividend),
        _ => dividend / divisor,
    };

    public override bool Holds(Expr value)
    {
        if (DividesByLiteralZero(value)) return true;
        try
        {
            Evaluate(value);
            return true;
        }
        catch (DivideByZeroException)
        {
            return false;
        }
    }

    static int Nodes(Expr e) => e switch
    {
        Sum(var left, var right) => 1 + Nodes(left) + Nodes(right),
        Quotient(var left, var right) => 1 + Nodes(left) + Nodes(right),
        _ => 1,
    };

    static long LiteralSum(Expr e) => e switch
    {
        Literal(var v) => Math.Abs((long)v),
        Sum(var left, var right) => LiteralSum(left) + LiteralSum(right),
        Quotient(var left, var right) => LiteralSum(left) + LiteralSum(right),
        _ => 0,
    };

    public override long[] Size(Expr value) => [Nodes(value), LiteralSum(value)];

    public override string Show(Expr value) => value switch
    {
        Literal(var v) => v.ToString(CultureInfo.InvariantCulture),
        Sum(var left, var right) => $"({Show(left)} + {Show(right)})",
        Quotient(var left, var right) => $"({Show(left)} / {Show(right)})",
        _ => "?",
    };
}

/// <summary>힙 순서(자식 ≥ 부모)를 지키는 이진 트리의 노드.</summary>
public sealed record Heap(int Value, Heap? Left, Heap? Right);

/// <summary>
/// binheap: 힙 순서를 지키는 이진 트리를 만들고, 틀린 "힙을 정렬된 리스트로" 함수의 결과가 정렬되어 있는지 본다.
/// 출처: challenges/binheap.md. 그 과제의 틀린 함수는 과제 문서에 없어 실험이 따로 정했다: 뿌리를 내보낸 뒤 두 자식을 값 비교 없이 합친다
/// (왼쪽 뿌리를 그대로 위에 두고, 그 오른쪽에 나머지를 합친다). 그래서 과제 문서가 적은 노드 4개짜리 최소는 이 과제의 최소가 아니다.
/// 알려진 최소(이 틀린 함수에 대한 우리의 추론): 노드 3개, 값 합 1(뿌리 0, 왼쪽 1, 오른쪽 0). 노드 1~2개는 출력이 언제나 정렬된다.
/// 노드 3개는 뿌리 아래 두 자식이 있을 때만 왼쪽, 오른쪽 순으로 나와 왼쪽 &gt; 오른쪽이면 깨지고, 그 가운데 값 합이 가장 작은 것이 위의 것이다.
/// 크기: 노드 수, 값의 합. 깊이 한도 5와 자식 값 범위(부모 값부터 1000 위까지)는 실험과 같다.
/// </summary>
public sealed class BinHeap : Challenge<Heap>
{
    const int MaxDepth = 5;

    /// <summary>Proofmark 생성기. 뿌리는 언제나 노드이고, 자식은 있을지를 먼저 고른다(없음이 단순하다).</summary>
    static readonly Gen<Heap> Values = Gen.Compose(d => Node(d, 0, 0));

    static Heap Node(Drawer d, int floor, int depth)
    {
        var value = d.Draw(Gen.Int(floor, floor + 1000));
        return new(value, Child(d, value, depth + 1), Child(d, value, depth + 1));
    }

    static Heap? Child(Drawer d, int floor, int depth) => depth < MaxDepth && d.Draw(Gen.Bool()) ? Node(d, floor, depth) : null;

    public override string Id => "binheap";

    public override IReadOnlyList<long> Minimal => [3, 1];

    [Proposition]
    public static void Check() => Prop.Check(d => Probe<Heap>.Current.Check(d.Draw(Values)), Probe<Heap>.Current.Options);

    protected override void Property(Probe<Heap> probe) => Probe<Heap>.Using(probe, Check);

    /// <summary>CsCheck 생성기(실험과 같다). 빈 트리를 버려 뿌리가 있는 트리만 남긴다.</summary>
    protected override CsCheck.Gen<Heap> CsCheckGen => CsCheckHeap(0, 0).Where(h => h is not null).Select(h => h!);

    static CsCheck.Gen<Heap?> CsCheckHeap(int floor, int depth) =>
        depth >= MaxDepth
            ? CsCheck.Gen.Const((Heap?)null)
            : CsCheck.Gen.Frequency(
                (2, CsCheck.Gen.Const((Heap?)null)),
                (3, CsCheck.Gen.Int[0, 1000].SelectMany(step => CsCheckHeap(floor + step, depth + 1)
                    .Select(CsCheckHeap(floor + step, depth + 1), (left, right) => (Heap?)new Heap(floor + step, left, right)))));

    static Heap? WrongMerge(Heap? a, Heap? b) => a is null ? b : b is null ? a : a with { Right = WrongMerge(a.Right, b) };

    static List<int> WrongToSorted(Heap? heap)
    {
        List<int> sorted = [];
        for (; heap is not null; heap = WrongMerge(heap.Left, heap.Right)) sorted.Add(heap.Value);
        return sorted;
    }

    public override bool Holds(Heap value)
    {
        var sorted = WrongToSorted(value);
        return sorted.Zip(sorted.Skip(1)).All(pair => pair.First <= pair.Second);
    }

    static int Nodes(Heap? heap) => heap is null ? 0 : 1 + Nodes(heap.Left) + Nodes(heap.Right);

    static long ValueSum(Heap? heap) => heap is null ? 0 : heap.Value + ValueSum(heap.Left) + ValueSum(heap.Right);

    public override long[] Size(Heap value) => [Nodes(value), ValueSum(value)];

    public override string Show(Heap value) => ShowHeap(value);

    static string ShowHeap(Heap? heap) => heap is null ? "-" : string.Create(CultureInfo.InvariantCulture, $"({heap.Value} {ShowHeap(heap.Left)} {ShowHeap(heap.Right)})");
}

/// <summary>모든 과제, 출력 순서.</summary>
public static class Challenges
{
    public static IReadOnlyList<IChallenge> All { get; } =
    [
        new Reverse(), new Deletion(), new Distinct(), new Coupling(), new NestedLists(), new LargeUnionList(),
        new LengthList(), new Bound5(), new Calculator(), new BinHeap(),
        new DifferenceNotZero(), new DifferenceNotSmall(), new DifferenceNotOne(),
    ];
}
