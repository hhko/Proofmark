namespace Proofmark.Tests;

/// <summary>
/// #157: 본문에서 조건에 맞지 않는 입력을 버리는 공개 API(<see cref="Drawer.Assume"/>). 조건이 거짓이면 그 사례를 버린다. 버린 사례는 실패도, 검사한 사례도 아니다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>이름은 Drawer.Assume(bool)이다. 정적 메서드로 두면 지금 도는 사례를 스레드나 흐름에서 찾아야 하므로(ADR 0025), 본문이 이미 받는 Drawer에 둔다.</item>
/// <item>한 번 버린 사례는 본문이나 단언 라이브러리가 그 신호를 잡아도 버린 것이다. 그 뒤에 본문이 통과하든 다른 예외로 실패하든 세지 않는다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class AssumeTests
{
    static readonly PropertyOptions Twenty = new() { Examples = 20 };

    /// <summary>절반쯤 버려도 요청한 수만큼 검사하고, 조건 뒤에는 조건에 맞는 입력만 온다.</summary>
    [TestMethod]
    public void Discarded_inputs_do_not_count_as_checked()
    {
        List<int> started = [];
        List<int> kept = [];

        Prop.Check("Sample.Assume.Half", d =>
        {
            var x = d.Draw(Gen.Int(0, 1_000));
            started.Add(x);
            d.Assume(x % 2 == 0);
            kept.Add(x);
        }, Twenty);

        Assert.HasCount(Twenty.Examples, kept);
        Assert.IsGreaterThan(kept.Count, started.Count, "Some inputs were discarded.");
        CollectionAssert.AreEqual(started.Where(x => x % 2 == 0).ToList(), kept);
    }

    [TestMethod]
    public void Condition_that_holds_changes_nothing()
    {
        CollectionAssert.AreEqual(Drawn(assume: false), Drawn(assume: true));

        static List<int> Drawn(bool assume)
        {
            List<int> values = [];
            Prop.Check("Sample.Assume.Holds", d =>
            {
                values.Add(d.Draw(Gen.Int(0, 1_000_000)));
                if (assume) d.Assume(true);
            }, Twenty);
            return values;
        }
    }

    /// <summary>모두 버리면 검사한 사례가 없다는 실패이고, 사례의 실패가 아니다.</summary>
    [TestMethod]
    public void Property_that_discards_every_input_checks_no_case()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() =>
            Prop.Check("Sample.Assume.Never", d => d.Assume(d.Draw(Gen.Int(0, 10)) > 10), Twenty));

        StringAssert.Contains(failure.Message, "no case");
        Assert.AreEqual(-1, failure.Case);
        Assert.IsNull(failure.ReplayToken);
    }

    [TestMethod]
    public async Task Async_body_discards_after_an_await()
    {
        List<int> kept = [];

        await Prop.CheckAsync("Sample.Assume.Async", async (d, _) =>
        {
            var x = d.Draw(Gen.Int(0, 1_000));
            await Task.Yield();
            d.Assume(x % 2 == 0);
            kept.Add(x);
        }, Twenty);

        Assert.HasCount(Twenty.Examples, kept);
        Assert.IsTrue(kept.TrueForAll(x => x % 2 == 0), string.Join(", ", kept));
    }

    /// <summary>Compose의 본문도 Drawer를 받으므로 거기서도 버린다.</summary>
    [TestMethod]
    public void Generator_body_discards_the_case()
    {
        var even = Gen.Compose(d =>
        {
            var x = d.Draw(Gen.Int(0, 1_000));
            d.Assume(x % 2 == 0);
            return x;
        });
        List<int> kept = [];

        Prop.Check("Sample.Assume.Compose", d => kept.Add(d.Draw(even)), Twenty);

        Assert.HasCount(Twenty.Examples, kept);
        Assert.IsTrue(kept.TrueForAll(x => x % 2 == 0), string.Join(", ", kept));
    }

    /// <summary>축소도 조건을 지킨다. 보이는 반례는 조건에 맞는 입력이고, 그 토큰이 같은 실패를 다시 만든다.</summary>
    [TestMethod]
    public void Shrunk_counterexample_meets_the_condition()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check("Sample.Assume.Shrink", Body));
        var value = int.Parse(failure.InnerException!.Message, System.Globalization.CultureInfo.InvariantCulture);

        Assert.AreEqual(0, value % 7, failure.Message);
        Assert.IsGreaterThan(10, value);
        var replayed = Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check("Sample.Assume.Shrink", Body, new PropertyOptions { Replay = failure.ReplayToken }));
        Assert.AreEqual(failure.InnerException.Message, replayed.InnerException!.Message);

        static void Body(Drawer d)
        {
            var x = d.Draw(Gen.Int(0, 100_000));
            d.Assume(x % 7 == 0);
            if (x > 10) throw new InvalidOperationException(x.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>토큰의 입력을 이제 버리면 그 토큰은 낡았다. 실패로 치지 않고 평소의 사례를 이어 돈다.</summary>
    [TestMethod]
    public void Replayed_input_that_is_now_discarded_is_not_a_failure()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check("Sample.Assume.Replay", d => Assert.IsLessThan(10, d.Draw(Gen.Int(0, 1_000)))));
        List<int> kept = [];

        Prop.Check("Sample.Assume.Replay", d =>
        {
            var x = d.Draw(Gen.Int(0, 1_000));
            d.Assume(x != 10);
            kept.Add(x);
        }, new PropertyOptions { Examples = 20, Replay = failure.ReplayToken });

        Assert.HasCount(20, kept);
        Assert.DoesNotContain(10, kept);
    }

    /// <summary>본문이 모든 예외를 잡아도 버린 사례는 검사한 사례가 되지 않는다. 세면 하나도 검사하지 않은 property가 통과한다.</summary>
    [TestMethod]
    public void Discard_that_the_body_swallows_is_still_a_discard()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() =>
            Prop.Check("Sample.Assume.Swallowed", d =>
            {
                try
                {
                    d.Assume(d.Draw(Gen.Int(0, 10)) > 10);
                }
                catch (Exception)
                {
                    // 사용자 코드가 모든 예외를 삼킨다.
                }
            }, Twenty));

        StringAssert.Contains(failure.Message, "no case");
    }

    /// <summary>예외를 기대하는 단언 안에서 버리면 단언은 그 신호를 "다른 예외"로 보고 실패한다. 그래도 버린 사례이고, 맞는 property가 실패하지 않는다.</summary>
    [TestMethod]
    public void Discard_inside_an_assertion_about_exceptions_does_not_fail_the_property()
    {
        var kept = 0;

        Prop.Check("Sample.Assume.Wrapped", d =>
        {
            var x = d.Draw(Gen.Int(0, 1_000));
            Assert.ThrowsExactly<FormatException>(() =>
            {
                d.Assume(x % 2 == 0);
                throw new FormatException();
            });
            kept++;
        }, Twenty);

        Assert.AreEqual(Twenty.Examples, kept);
    }
}
