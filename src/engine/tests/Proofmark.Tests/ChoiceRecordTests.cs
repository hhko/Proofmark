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

    /// <summary>선택 하나를 뽑은 뒤 <paramref name="fails"/>이면 예외를 던지는 생성기. 던지든 아니든 같은 선택을 쓴다.</summary>
    static Gen<int> DrawsThenMaybeThrows(bool fails) => Gen.Compose(d =>
    {
        var value = d.Draw(Gen.Int(0, 9));
        if (fails) throw new InvalidOperationException("generator failed");
        return value;
    });

    static readonly Gen<(int, int)> Pair = Gen.Compose(d => (d.Draw(Gen.Int(0, 9)), d.Draw(Gen.Int(0, 9))));

    /// <summary>생성기가 예외를 던져도 그 Draw의 구간이 닫힌다(#115). 예외가 지나간 바깥 Draw들도 안쪽부터 닫힌다.</summary>
    [TestMethod]
    public void A_draw_whose_generator_throws_still_closes_its_range()
    {
        var outer = Gen.Compose(d => (d.Draw(Gen.Int(0, 9)), d.Draw(DrawsThenMaybeThrows(fails: true))));
        var source = ChoiceSource.Random(6);

        Assert.ThrowsExactly<InvalidOperationException>(() => new Drawer(source, ChoiceSource.MainLane).Draw(outer));

        // 닫힌 순서: 바깥의 Int, 던진 생성기 안의 Int, 던진 생성기, 바깥.
        var spans = source.Record.Ranges(ChoiceSource.MainLane);
        CollectionAssert.AreEqual(
            new[] { new DrawRange(0, 1, 1), new DrawRange(1, 2, 2), new DrawRange(1, 2, 1), new DrawRange(0, 2, 0) },
            spans.ToList());
    }

    /// <summary>Select의 변환이 던져도 그 Draw의 구간이 닫힌다. 변환은 Select 생성기의 Draw 안에서 돈다.</summary>
    [TestMethod]
    public void A_draw_whose_selector_throws_still_closes_its_range()
    {
        var gen = Gen.Int(0, 9).Select<int>(_ => throw new InvalidOperationException("selector failed"));
        var source = ChoiceSource.Random(6);

        Assert.ThrowsExactly<InvalidOperationException>(() => new Drawer(source, ChoiceSource.MainLane).Draw(gen));

        var spans = source.Record.Ranges(ChoiceSource.MainLane);
        CollectionAssert.AreEqual(new[] { new DrawRange(0, 1, 1), new DrawRange(0, 1, 0) }, spans.ToList());
    }

    /// <summary>
    /// 본문이 생성기 예외를 잡고 계속 뽑으면, 뒤의 Draw는 예외가 없던 사례와 같은 깊이로 기록된다(#115).
    /// 두 사례는 같은 선택을 쓰므로 뒤의 구간은 시작과 끝까지 같아야 한다.
    /// </summary>
    [TestMethod]
    public void A_body_that_catches_a_generator_exception_records_later_draws_at_the_same_depth()
    {
        static List<DrawRange> LaterRanges(bool fails)
        {
            var source = ChoiceSource.Random(4);
            var drawer = new Drawer(source, ChoiceSource.MainLane);
            try
            {
                drawer.Draw(DrawsThenMaybeThrows(fails));
            }
            catch (InvalidOperationException)
            {
            }

            drawer.Draw(Gen.Int(0, 9));
            drawer.Draw(Pair);
            return [.. source.Record.Ranges(ChoiceSource.MainLane).Where(r => r.Start >= 1)];
        }

        var clean = LaterRanges(fails: false);
        CollectionAssert.AreEqual(new[] { new DrawRange(1, 2, 0), new DrawRange(2, 3, 1), new DrawRange(3, 4, 1), new DrawRange(2, 4, 0) }, clean);
        CollectionAssert.AreEqual(clean, LaterRanges(fails: true));
    }

    /// <summary>Compose의 본문이 안쪽 생성기의 예외를 잡고 계속 뽑아도 같다. 뒤의 Draw는 바깥 Draw 바로 안쪽(깊이 1)에 남는다.</summary>
    [TestMethod]
    public void A_composed_generator_that_catches_an_inner_exception_records_later_draws_at_the_same_depth()
    {
        static List<DrawRange> LaterRanges(bool fails)
        {
            var outer = Gen.Compose(d =>
            {
                try
                {
                    d.Draw(DrawsThenMaybeThrows(fails));
                }
                catch (InvalidOperationException)
                {
                }

                return d.Draw(Pair);
            });
            var source = ChoiceSource.Random(4);
            new Drawer(source, ChoiceSource.MainLane).Draw(outer);
            // 던진(또는 던지지 않은) Draw와 그 안쪽은 첫 선택만 읽는다. 그 뒤로 끝나는 구간(뒤의 Draw와 바깥 Draw)만 본다.
            return [.. source.Record.Ranges(ChoiceSource.MainLane).Where(r => r.End > 1)];
        }

        var clean = LaterRanges(fails: false);
        CollectionAssert.AreEqual(new[] { new DrawRange(1, 2, 2), new DrawRange(2, 3, 2), new DrawRange(1, 3, 1), new DrawRange(0, 3, 0) }, clean);
        CollectionAssert.AreEqual(clean, LaterRanges(fails: true));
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
