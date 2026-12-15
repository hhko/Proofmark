using Proofmark.Choices;

namespace Proofmark.Tests;

/// <summary>
/// 선택 기록: 생성 중 내린 선택의 기록이고, 재생하면 같은 값이 나온다(ADR 0003).
/// 기록은 한 줄짜리 순서만 가정하지 않는다. 갈래(lane)마다 따로 순서를 두어, 병렬 테스트의 스케줄 결정이
/// 같은 기록의 다른 갈래에 들어갈 수 있다(ADR draft-generator-api, ADR draft-parallel-determinism).
/// </summary>
[TestClass]
public sealed class ChoiceRecordTests
{
    const int OtherLane = 1;

    static ChoiceRecord MainOnly(params ulong[] values) =>
        new(new Dictionary<int, IReadOnlyList<Choice>> { [ChoiceSource.MainLane] = [.. values.Select(v => new Choice(v, ulong.MaxValue))] });

    [TestMethod]
    public void Recording_keeps_each_choice_with_its_bound()
    {
        var source = ChoiceSource.Random(3);
        var drawn = source.Choose(ChoiceSource.MainLane, 9);

        var lane = source.Record.Lane(ChoiceSource.MainLane);
        Assert.HasCount(1, lane);
        Assert.AreEqual(new Choice(drawn, 9), lane[0]);
    }

    [TestMethod]
    public void Replay_returns_the_recorded_choices_in_order()
    {
        var source = ChoiceSource.Replay(MainOnly(4, 1, 7));

        Assert.AreEqual(4UL, source.Choose(ChoiceSource.MainLane, 9));
        Assert.AreEqual(1UL, source.Choose(ChoiceSource.MainLane, 9));
        Assert.AreEqual(7UL, source.Choose(ChoiceSource.MainLane, 9));
    }

    /// <summary>재생한 값이 상한을 넘으면 상한으로 줄인다. 나머지 연산과 달리 줄이려는 값이 갑자기 커지지 않는다.</summary>
    [TestMethod]
    public void Replay_clamps_a_choice_above_its_bound()
    {
        var source = ChoiceSource.Replay(MainOnly(50));

        Assert.AreEqual(9UL, source.Choose(ChoiceSource.MainLane, 9));
        Assert.AreEqual(new Choice(9, 9), source.Record.Lane(ChoiceSource.MainLane)[0]);
    }

    [TestMethod]
    public void Replay_past_the_end_discards_the_case_as_exhausted()
    {
        var source = ChoiceSource.Replay(MainOnly(1));
        source.Choose(ChoiceSource.MainLane, 9);

        var discarded = Assert.ThrowsExactly<DiscardedCaseException>(() => source.Choose(ChoiceSource.MainLane, 9));
        Assert.AreEqual(DiscardReason.Exhausted, discarded.Reason);
    }

    [TestMethod]
    public void Drawing_past_the_budget_discards_the_case_as_exhausted()
    {
        var endless = Gen.Compose<bool>(d =>
        {
            while (true) d.Draw(Gen.Bool());
        });

        var discarded = Assert.ThrowsExactly<DiscardedCaseException>(() => new Drawer(ChoiceSource.Random(1, budget: 100), ChoiceSource.MainLane).Draw(endless));
        Assert.AreEqual(DiscardReason.Exhausted, discarded.Reason);
    }

    [TestMethod]
    public void Lanes_keep_separate_orders_in_one_record()
    {
        var source = ChoiceSource.Random(5);
        source.Choose(ChoiceSource.MainLane, 9);
        source.Choose(OtherLane, 3);
        source.Choose(ChoiceSource.MainLane, 9);

        Assert.HasCount(2, source.Record.Lane(ChoiceSource.MainLane));
        Assert.HasCount(1, source.Record.Lane(OtherLane));
        CollectionAssert.AreEquivalent(new[] { ChoiceSource.MainLane, OtherLane }, source.Record.Lanes.ToList());
    }

    /// <summary>다른 갈래에서 뽑아도 주 갈래의 값은 바뀌지 않는다. 스케줄 결정을 더해도 생성된 입력이 그대로다.</summary>
    [TestMethod]
    public void Drawing_in_another_lane_does_not_change_the_main_lane()
    {
        var alone = ChoiceSource.Random(11);
        var mainAlone = Enumerable.Range(0, 5).Select(_ => alone.Choose(ChoiceSource.MainLane, 1000)).ToList();

        var mixed = ChoiceSource.Random(11);
        List<ulong> mainMixed = [];
        for (var i = 0; i < 5; i++)
        {
            mixed.Choose(OtherLane, 7);
            mainMixed.Add(mixed.Choose(ChoiceSource.MainLane, 1000));
        }

        CollectionAssert.AreEqual(mainAlone, mainMixed);
    }

    [TestMethod]
    public void Replay_reproduces_every_lane()
    {
        var source = ChoiceSource.Random(8);
        var original = new[] { source.Choose(ChoiceSource.MainLane, 100), source.Choose(OtherLane, 100), source.Choose(ChoiceSource.MainLane, 100) };

        var replay = ChoiceSource.Replay(source.Record);
        var again = new[] { replay.Choose(ChoiceSource.MainLane, 100), replay.Choose(OtherLane, 100), replay.Choose(ChoiceSource.MainLane, 100) };

        CollectionAssert.AreEqual(original, again);
    }

    /// <summary>Draw 한 번마다 엔진이 구간을 열고 닫는다(ADR draft-generator-api의 "구간은 자동"). 축소가 이 구간을 단위로 지운다.</summary>
    [TestMethod]
    public void Each_draw_records_a_span_and_nested_draws_nest()
    {
        var pair = Gen.Compose(d => (d.Draw(Gen.Int(0, 9)), d.Draw(Gen.Int(0, 9))));
        var source = ChoiceSource.Random(2);

        new Drawer(source, ChoiceSource.MainLane).Draw(pair);

        var spans = source.Record.Ranges(ChoiceSource.MainLane);
        CollectionAssert.AreEquivalent(new[] { new DrawRange(0, 2, 0), new DrawRange(0, 1, 1), new DrawRange(1, 2, 1) }, spans.ToList());
    }

    [TestMethod]
    public void Same_seed_records_the_same_choices()
    {
        static IReadOnlyList<Choice> Run()
        {
            var source = ChoiceSource.Random(99);
            new Drawer(source, ChoiceSource.MainLane).Draw(Gen.List(Gen.Int(-5, 5)));
            return source.Record.Lane(ChoiceSource.MainLane);
        }

        CollectionAssert.AreEqual(Run().ToList(), Run().ToList());
    }
}
