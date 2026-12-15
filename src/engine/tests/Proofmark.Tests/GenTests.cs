using Proofmark.Choices;

namespace Proofmark.Tests;

/// <summary>
/// 생성기: Gen 값 하나에 명령형 Draw와 LINQ, 내장 생성기(ADR draft-generator-api).
/// 같은 seed는 같은 값을 만들고(`crit:det.same-seed`), 선택 기록을 재생하면 같은 값이 나온다(ADR 0003).
/// </summary>
[TestClass]
public sealed class GenTests
{
    static (T Value, ChoiceRecord Record) Generate<T>(Gen<T> gen, ulong seed)
    {
        var source = ChoiceSource.Random(seed);
        var value = new Drawer(source, ChoiceSource.MainLane).Draw(gen);
        return (value, source.Record);
    }

    static T Replay<T>(Gen<T> gen, ChoiceRecord record) =>
        new Drawer(ChoiceSource.Replay(record), ChoiceSource.MainLane).Draw(gen);

    static ChoiceRecord Zeros(int count) =>
        new(new Dictionary<int, IReadOnlyList<Choice>> { [ChoiceSource.MainLane] = [.. Enumerable.Repeat(new Choice(0, ulong.MaxValue), count)] });

    static readonly Gen<List<int>> Numbers = Gen.List(Gen.Int(-1000, 1000));

    [TestMethod]
    public void Same_seed_gives_the_same_value()
    {
        var first = Generate(Numbers, 42).Value;
        var second = Generate(Numbers, 42).Value;

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Different_seeds_explore_different_values()
    {
        var values = Enumerable.Range(0, 20).Select(seed => string.Join(",", Generate(Numbers, (ulong)seed).Value)).ToHashSet();

        Assert.IsGreaterThan(10, values.Count);
    }

    [TestMethod]
    public void Replaying_the_record_gives_the_same_value()
    {
        for (ulong seed = 0; seed < 50; seed++)
        {
            var (value, record) = Generate(Numbers, seed);

            CollectionAssert.AreEqual(value, Replay(Numbers, record), $"seed {seed}");
        }
    }

    [TestMethod]
    public void Imperative_draw_and_LINQ_read_the_same_choices()
    {
        var imperative = Gen.Compose(d =>
        {
            var count = d.Draw(Gen.Int(0, 5));
            List<int> items = [];
            for (var i = 0; i < count; i++) items.Add(d.Draw(Gen.Int(-50, 50)));
            return (count, items);
        });
        var linq =
            from count in Gen.Int(0, 5)
            from items in Enumerable.Range(0, count).Aggregate(Gen.Const<List<int>>([]), (acc, _) =>
                from list in acc
                from item in Gen.Int(-50, 50)
                select (List<int>)[.. list, item])
            select (count, items);

        for (ulong seed = 0; seed < 50; seed++)
        {
            var a = Generate(imperative, seed).Value;
            var b = Generate(linq, seed).Value;

            Assert.AreEqual(a.count, b.count, $"seed {seed}");
            CollectionAssert.AreEqual(a.items, b.items, $"seed {seed}");
        }
    }

    [TestMethod]
    public void Select_maps_the_value()
    {
        var doubled = Gen.Int(0, 100).Select(x => x * 2);

        for (ulong seed = 0; seed < 50; seed++)
        {
            var value = Generate(doubled, seed).Value;
            Assert.AreEqual(0, value % 2);
            Assert.IsInRange(0, 200, value);
        }
    }

    [TestMethod]
    public void Where_keeps_only_values_that_satisfy_the_predicate()
    {
        var even = Gen.Int(0, 1000).Where(x => x % 2 == 0);

        for (ulong seed = 0; seed < 50; seed++) Assert.AreEqual(0, Generate(even, seed).Value % 2);
    }

    [TestMethod]
    public void Where_that_never_holds_discards_the_case()
    {
        var never = Gen.Int(0, 10).Where(_ => false);

        var discarded = Assert.ThrowsExactly<DiscardedCaseException>(() => Generate(never, 1));
        Assert.AreEqual(DiscardReason.Unsatisfied, discarded.Reason);
    }

    [TestMethod]
    [DataRow(0, 20)]
    [DataRow(1, 100)]
    [DataRow(-9, -3)]
    [DataRow(-10, 10)]
    [DataRow(5, 5)]
    [DataRow(int.MinValue, int.MaxValue)]
    public void Int_stays_in_its_range(int min, int max)
    {
        var gen = Gen.Int(min, max);

        for (ulong seed = 0; seed < 200; seed++) Assert.IsInRange(min, max, Generate(gen, seed).Value);
    }

    [TestMethod]
    public void Long_stays_in_its_range()
    {
        var gen = Gen.Long(long.MinValue, long.MaxValue);
        var values = Enumerable.Range(0, 200).Select(seed => Generate(gen, (ulong)seed).Value).ToList();

        Assert.IsTrue(values.Any(v => v < int.MinValue) && values.Any(v => v > int.MaxValue), "Long must reach beyond the int range.");
    }

    [TestMethod]
    public void Int_covers_both_sides_of_zero()
    {
        var values = Enumerable.Range(0, 200).Select(seed => Generate(Gen.Int(-10, 10), (ulong)seed).Value).ToHashSet();

        Assert.IsTrue(values.Any(v => v < 0) && values.Any(v => v > 0));
    }

    /// <summary>
    /// 경계값과 작은 값은 고르게 뽑으면 거의 나오지 않지만, 버그는 자주 거기서 드러난다.
    /// 새로 뽑을 때 범위의 양 끝, 그 바로 안쪽, 0, 작은 크기의 값이 몇백 사례 안에 나와야 한다.
    /// </summary>
    [TestMethod]
    [DataRow(-1000, 1000)]
    [DataRow(int.MinValue, int.MaxValue)]
    [DataRow(10, 1_000_000)]
    [DataRow(-1_000_000, -10)]
    public void Int_reaches_boundaries_and_small_values(int min, int max)
    {
        var values = Enumerable.Range(0, 500).Select(seed => Generate(Gen.Int(min, max), (ulong)seed).Value).ToHashSet();
        int[] boundaries = [min, min + 1, max - 1, max, .. min <= 0 && max >= 0 ? [0] : (int[])[]];

        foreach (var boundary in boundaries) Assert.Contains(boundary, values, $"{boundary} never drawn in [{min}, {max}]");
        var nearest = min > 0 ? min : max < 0 ? max : 0;
        Assert.IsTrue(values.Any(v => v != nearest && Math.Abs((long)v - nearest) <= 16), "no small value near the simplest one");
    }

    [TestMethod]
    public void Long_reaches_its_extremes()
    {
        var values = Enumerable.Range(0, 500).Select(seed => Generate(Gen.Long(long.MinValue, long.MaxValue), (ulong)seed).Value).ToHashSet();

        Assert.Contains(long.MinValue, values);
        Assert.Contains(long.MaxValue, values);
        Assert.Contains(0L, values);
    }

    [TestMethod]
    public void Invalid_arguments_are_rejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Gen.Int(3, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Gen.Long(3, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Gen.List(Gen.Bool(), 3, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Gen.List(Gen.Bool(), -1, 2));
        Assert.ThrowsExactly<ArgumentException>(() => Gen.Element<int>());
        Assert.ThrowsExactly<ArgumentException>(() => Gen.OneOf<int>());
    }

    /// <summary>선택이 모두 0이면 가장 단순한 값이 된다(축소가 0 쪽으로 줄이는 근거, ADR 0003의 설계 노트).</summary>
    [TestMethod]
    public void All_zero_choices_give_the_simplest_value()
    {
        var zeros = Zeros(64);

        Assert.AreEqual(0, Replay(Gen.Int(-10, 10), zeros));
        Assert.AreEqual(3, Replay(Gen.Int(3, 9), zeros));
        Assert.AreEqual(-3, Replay(Gen.Int(-9, -3), zeros));
        Assert.AreEqual(0L, Replay(Gen.Long(long.MinValue, long.MaxValue), zeros));
        Assert.IsFalse(Replay(Gen.Bool(), zeros));
        Assert.AreEqual("a", Replay(Gen.Element("a", "b", "c"), zeros));
        Assert.AreEqual(1, Replay(Gen.OneOf(Gen.Const(1), Gen.Const(2)), zeros));
        Assert.IsEmpty(Replay(Gen.List(Gen.Int(0, 9)), zeros));
        CollectionAssert.AreEqual(new[] { 0, 0 }, Replay(Gen.List(Gen.Int(0, 9), 2, 5), zeros));
    }

    [TestMethod]
    public void List_respects_its_count_bounds()
    {
        var gen = Gen.List(Gen.Int(0, 9), 2, 4);

        for (ulong seed = 0; seed < 100; seed++) Assert.IsInRange(2, 4, Generate(gen, seed).Value.Count);
    }

    [TestMethod]
    public void Const_draws_nothing()
    {
        var (value, record) = Generate(Gen.Const("x"), 7);

        Assert.AreEqual("x", value);
        Assert.IsEmpty(record.Lane(ChoiceSource.MainLane));
    }

    [TestMethod]
    public void Element_and_OneOf_pick_every_option()
    {
        var elements = Enumerable.Range(0, 100).Select(seed => Generate(Gen.Element("a", "b", "c"), (ulong)seed).Value).ToHashSet();
        var options = Enumerable.Range(0, 100).Select(seed => Generate(Gen.OneOf(Gen.Const(1), Gen.Int(10, 12)), (ulong)seed).Value).ToHashSet();

        Assert.HasCount(3, elements);
        Assert.IsTrue(options.Contains(1) && options.Any(v => v >= 10));
    }
}
