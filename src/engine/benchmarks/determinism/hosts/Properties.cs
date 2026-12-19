using Proofmark;

namespace Proofmark.Benchmarks.Determinism.Hosts;

// 두 호스트(xUnit v3, MSTest)가 링크해 함께 쓰는 property 모음. 측정 장비 src/engine/benchmarks/determinism의 hosts 단계가 이 모음을 실제
// 테스트 프레임워크의 병렬 실행과 순서 무작위화 아래에서 돌려 결과를 바이트로 비교한다(Q436). 프레임워크에 달린 것은 호스트마다의 파일에 둔다:
// 테스트 특성(HostTestAttribute 별칭), MSTest의 [TestClass], 단언(Claim.That), 테스트의 취소 토큰(Claim.Cancellation). 통과하는 것과 단언으로 실패하는 것, 리스트, 앞의 값에 달린 뽑기,
// 버리는 사례, async 본문을 섞었다. 병렬이 클래스 사이와 클래스 안 모두에서 일어나도록 property를 세 클래스에 나눴다.

public sealed partial class Arithmetic
{
    [HostTest, Proposition]
    public void Addition_commutes() => Prop.Check(d =>
    {
        var a = d.Draw(Gen.Int(-1000, 1000));
        var b = d.Draw(Gen.Int(-1000, 1000));
        Claim.That(a + b == b + a, "a + b differs from b + a");
    });

    [HostTest, Proposition]
    public void No_value_above_900() => Prop.Check(d =>
    {
        var value = d.Draw(Gen.Int(0, 1000));
        Claim.That(value <= 900, "a value is above 900");
    });

    /// <summary>두 번째 뽑기의 범위가 첫 번째 값에 달렸다.</summary>
    [HostTest, Proposition]
    public void Dependent_range_holds() => Prop.Check(d =>
    {
        var low = d.Draw(Gen.Int(0, 100));
        var high = d.Draw(Gen.Int(low, low + 50));
        Claim.That(low <= high && high - low <= 50, "the dependent value left its range");
    });

    [HostTest, Proposition]
    public void Product_below_2000() => Prop.Check(d =>
    {
        var a = d.Draw(Gen.Int(0, 100));
        var b = d.Draw(Gen.Int(0, 100));
        Claim.That(a * b < 2000, "the product reached 2000");
    });
}

public sealed partial class Collections
{
    [HostTest, Proposition]
    public void Reverse_twice_is_identity() => Prop.Check(d =>
    {
        var items = d.Draw(Gen.List(Gen.Int(-100, 100)));
        List<int> twice = [.. Enumerable.Reverse(Enumerable.Reverse(items))];
        Claim.That(twice.SequenceEqual(items), "reversing twice changed the list");
    });

    [HostTest, Proposition]
    public void Sorted_list_is_ordered() => Prop.Check(d =>
    {
        var items = d.Draw(Gen.List(Gen.Long(-1_000_000, 1_000_000), 0, 20));
        List<long> sorted = [.. items.Order()];
        Claim.That(sorted.Zip(sorted.Skip(1)).All(pair => pair.First <= pair.Second), "the sorted list is out of order");
    });

    [HostTest, Proposition]
    public void List_sum_below_60() => Prop.Check(d =>
    {
        var items = d.Draw(Gen.List(Gen.Int(0, 20)));
        Claim.That(items.Sum() < 60, "the sum reached 60");
    });

    /// <summary>조건을 만족하지 않는 값을 다시 뽑는다.</summary>
    [HostTest, Proposition]
    public void Filtered_value_is_even() => Prop.Check(d =>
    {
        var value = d.Draw(Gen.Int(0, 1000).Where(x => x % 2 == 0));
        Claim.That(value % 2 == 0, "the filtered value is odd");
    });
}

public sealed partial class Composition
{
    /// <summary>두 번째 값의 범위가 첫 번째 값에 달렸다(SelectMany).</summary>
    [HostTest, Proposition]
    public void Dependent_pair_differs() => Prop.Check(d =>
    {
        var (first, second) = d.Draw(Gen.Int(0, 10).SelectMany(x => Gen.Int(0, x), (x, y) => (x, y)));
        Claim.That(first == 0 || second < first, "the second value reached the first");
    });

    /// <summary>앞의 선택이 어느 생성기로 뽑을지 정한다(Compose).</summary>
    [HostTest, Proposition]
    public void Composed_count_in_range() => Prop.Check(d =>
    {
        var count = d.Draw(Gen.Compose(inner => inner.Draw(Gen.Bool())
            ? inner.Draw(Gen.List(Gen.Int(0, 9), 1, 5)).Count
            : inner.Draw(Gen.Int(1, 5))));
        Claim.That(count is >= 1 and <= 5, "the count left 1..5");
    });

    /// <summary>async 본문. 사례 가운데 다른 스레드로 넘어갈 수 있다.</summary>
    [HostTest, Proposition]
    public Task Label_and_offset_fit() => Prop.CheckAsync(async (d, _) =>
    {
        var label = d.Draw(Gen.Element("alpha", "beta", "gamma", "delta"));
        await Task.Yield();
        var offset = d.Draw(Gen.Long(-50, 50));
        Claim.That(label.Length + offset < 50, "the label and offset reached 50");
    }, cancellationToken: Claim.Cancellation);
}
