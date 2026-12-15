using System.Globalization;

namespace Proofmark.Tests;

/// <summary>
/// property 실행 진입점: 실패하면 예외를 던지고, 기본 seed는 property ID에서 정해 고정이며, 무작위 탐색은 켤 때만 한다.
/// 실행 문맥은 스레드 정적 상태가 아니라 실행 하나에 묶인 값이고, 동기와 async가 같은 문맥을 쓴다(`ADR draft-engine-entry`).
/// </summary>
[TestClass]
public sealed class PropTests
{
    static readonly Gen<int> Small = Gen.Int(0, 1_000_000);

    /// <summary>property 하나를 돌리며 사례마다 뽑은 값을 모은다.</summary>
    static List<int> Drawn(string id, PropertyOptions? options = null)
    {
        List<int> values = [];
        Prop.Check(id, d => values.Add(d.Draw(Small)), options);
        return values;
    }

    [TestMethod]
    public void Passing_property_returns_normally()
    {
        Prop.Check("Sample.Passing", d =>
        {
            var x = d.Draw(Gen.Int(0, 100));
            Assert.IsInRange(0, 100, x);
        });
    }

    [TestMethod]
    public void Failing_property_throws_with_the_property_ID_and_the_cause()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() =>
            Prop.Check("Sample.Failing", d =>
            {
                var x = d.Draw(Gen.Int(0, 100));
                if (x > 50) throw new InvalidOperationException("too big");
            }));

        StringAssert.Contains(failure.Message, "Sample.Failing");
        StringAssert.Contains(failure.Message, "too big");
        Assert.IsInstanceOfType<InvalidOperationException>(failure.InnerException);
        Assert.AreEqual("Sample.Failing", failure.PropertyId);
    }

    [TestMethod]
    public void Property_that_checks_no_case_fails()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() =>
            Prop.Check("Sample.NothingChecked", d => d.Draw(Gen.Int(0, 10).Where(_ => false))));

        StringAssert.Contains(failure.Message, "no case");
    }

    [TestMethod]
    public void Default_seed_is_fixed_per_property()
    {
        CollectionAssert.AreEqual(Drawn("Sample.A"), Drawn("Sample.A"));
    }

    [TestMethod]
    public void Different_properties_get_different_inputs()
    {
        CollectionAssert.AreNotEqual(Drawn("Sample.A"), Drawn("Sample.B"));
    }

    [TestMethod]
    public void Default_seed_comes_from_a_hash_of_the_property_ID()
    {
        // 해시 함수나 매핑이 바뀌면 모든 property의 입력이 바뀐다. 값을 고정해 그런 변경이 눈에 띄게 한다.
        Assert.AreEqual(Prop.SeedFor("Sample.A"), Prop.SeedFor("Sample.A"));
        Assert.AreNotEqual(Prop.SeedFor("Sample.A"), Prop.SeedFor("Sample.B"));
        Assert.AreEqual(0x29042FFA_E63A7646UL, Prop.SeedFor("Sample.A")); // SHA-256("Sample.A")의 앞 8바이트, 리틀 엔디언
    }

    [TestMethod]
    public void Explicit_seed_replaces_the_default()
    {
        var withSeed = new PropertyOptions { Seed = 12345 };

        CollectionAssert.AreEqual(Drawn("Sample.A", withSeed), Drawn("Sample.B", withSeed));
        CollectionAssert.AreNotEqual(Drawn("Sample.A"), Drawn("Sample.A", withSeed));
    }

    [TestMethod]
    public void Random_exploration_runs_only_when_turned_on()
    {
        var explore = new PropertyOptions { Explore = true };

        CollectionAssert.AreNotEqual(Drawn("Sample.A", explore), Drawn("Sample.A", explore));
    }

    [TestMethod]
    public void Explored_failure_reports_the_seed_it_used()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() =>
            Prop.Check("Sample.Explored", d => Assert.IsLessThan(10, d.Draw(Gen.Int(0, 100))), new PropertyOptions { Explore = true }));

        StringAssert.Contains(failure.Message, failure.Seed.ToString(CultureInfo.InvariantCulture));
        var replayed = Assert.ThrowsExactly<PropertyFailedException>(() =>
            Prop.Check("Sample.Explored", d => Assert.IsLessThan(10, d.Draw(Gen.Int(0, 100))), new PropertyOptions { Seed = failure.Seed }));
        Assert.AreEqual(failure.Case, replayed.Case);
    }

    [TestMethod]
    public void Examples_option_sets_the_number_of_cases()
    {
        Assert.HasCount(7, Drawn("Sample.A", new PropertyOptions { Examples = 7 }));
        Assert.HasCount(PropertyOptions.DefaultExamples, Drawn("Sample.A"));
    }

    [TestMethod]
    public async Task Async_and_sync_draw_the_same_values()
    {
        List<int> asyncValues = [];
        await Prop.CheckAsync("Sample.A", async (d, _) =>
        {
            await Task.Yield();
            asyncValues.Add(d.Draw(Small));
            await Task.Delay(1).ConfigureAwait(false);
        });

        CollectionAssert.AreEqual(Drawn("Sample.A"), asyncValues);
    }

    [TestMethod]
    public async Task Async_failure_throws_the_same_exception()
    {
        var failure = await Assert.ThrowsExactlyAsync<PropertyFailedException>(() =>
            Prop.CheckAsync("Sample.AsyncFailing", async (d, _) =>
            {
                await Task.Yield();
                if (d.Draw(Gen.Int(0, 100)) > 50) throw new InvalidOperationException("too big");
            }));

        Assert.AreEqual("Sample.AsyncFailing", failure.PropertyId);
    }

    [TestMethod]
    public async Task Async_run_stops_when_cancelled()
    {
        using var cancel = new CancellationTokenSource();
        var cases = 0;

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Prop.CheckAsync("Sample.Cancelled", (d, _) =>
            {
                d.Draw(Small);
                if (++cases == 3) cancel.Cancel();
                return Task.CompletedTask;
            }, cancellationToken: cancel.Token));

        Assert.AreEqual(3, cases);
    }

    /// <summary>실행 문맥이 스레드 정적 상태라면 동시에 도는 property가 서로의 선택을 섞는다.</summary>
    [TestMethod]
    public void Concurrent_properties_do_not_share_state()
    {
        var alone = Enumerable.Range(0, 8).Select(i => Drawn($"Sample.Concurrent{i}")).ToList();

        var together = new List<int>[8];
        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => together[i] = Drawn($"Sample.Concurrent{i}"));

        for (var i = 0; i < 8; i++) CollectionAssert.AreEqual(alone[i], together[i], $"property {i}");
    }

    /// <summary>
    /// 문화권 같은 실행 환경은 입력, 실패한 사례, 엔진이 쓰는 메시지의 머리 줄을 바꾸지 않는다(`crit:det.no-ambient`).
    /// 사용자 코드가 던진 예외의 메시지는 문화권에 따라 다를 수 있어 비교하지 않는다. 그래서 리포트에도 두지 않는다(`ADR draft-engine-entry`).
    /// </summary>
    [TestMethod]
    public void Culture_does_not_change_inputs_or_the_failure_message()
    {
        static (string Header, int Case, ulong Seed, string Inputs) FailureUnder(string culture)
        {
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
                List<int> inputs = [];
                var failure = Assert.ThrowsExactly<PropertyFailedException>(() =>
                    Prop.Check("Sample.Culture", d =>
                    {
                        var cents = d.Draw(Gen.Int(0, 1_000_000));
                        inputs.Add(cents);
                        Assert.IsLessThan(5_000m, cents / 100m);
                    }));
                return (failure.Message.Split('\n')[0], failure.Case, failure.Seed, string.Join(",", inputs));
            }
            finally
            {
                CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = saved;
            }
        }

        Assert.AreEqual(FailureUnder("en-US"), FailureUnder("de-DE"));
        Assert.AreEqual(FailureUnder("en-US"), FailureUnder("ko-KR"));
    }

    /// <summary>이 테스트 프로젝트에도 소스 생성기가 붙어 있어, [Proposition] 메서드의 Prop.Check가 생성된 ID를 받는다.</summary>
    [TestMethod, Proposition]
    public void Public_entry_uses_the_generated_property_ID()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check(d => Assert.Fail("always")));

        Assert.AreEqual("Proofmark.Tests.PropTests.Public_entry_uses_the_generated_property_ID", failure.PropertyId);
        Assert.AreEqual(Prop.SeedFor(failure.PropertyId), failure.Seed);
    }

    [TestMethod, Proposition(Id = "proofmark.tests.fixed-id")]
    public void Public_entry_uses_an_explicit_property_ID()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check(d => Assert.Fail("always")));

        Assert.AreEqual("proofmark.tests.fixed-id", failure.PropertyId);
    }

    [TestMethod, Proposition]
    public async Task Async_public_entry_uses_the_generated_property_ID()
    {
        var failure = await Assert.ThrowsExactlyAsync<PropertyFailedException>(() => Prop.CheckAsync((d, _) => throw new InvalidOperationException("always")));

        Assert.AreEqual("Proofmark.Tests.PropTests.Async_public_entry_uses_the_generated_property_ID", failure.PropertyId);
    }

    /// <summary>[Proposition]이 없으면 생성된 ID가 없다. 임시 ID를 지어내지 않고 멈춘다.</summary>
    [TestMethod]
    public void Public_entry_outside_a_proposition_is_rejected()
    {
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => Prop.Check(_ => { }));

        StringAssert.Contains(error.Message, "[Proposition]");
    }

    /// <summary>
    /// 생성기는 한 컴파일만 보므로, 테스트 어셈블리 둘이 같은 파일 이름, 메서드 이름, 겹치는 줄을 등록할 수 있다.
    /// 그때 실행은 먼저 찾은 ID를 고르지 않고 멈춘다. 다른 property의 seed로 돌고 그 이름으로 증거를 남기면 안 된다.
    /// </summary>
    [TestMethod]
    public void Lookup_refuses_two_properties_that_share_a_caller()
    {
        PropertyRegistry.Register("Twin.cs", "Total", 10, 20, "Shop.Orders.Properties.Total");
        PropertyRegistry.Register("Twin.cs", "Total", 15, 25, "Shop.Carts.Properties.Total");

        Assert.AreEqual("Shop.Orders.Properties.Total", PropertyRegistry.Find("Twin.cs", "Total", 12));
        Assert.AreEqual("Shop.Carts.Properties.Total", PropertyRegistry.Find("Twin.cs", "Total", 22));
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => PropertyRegistry.Find("Twin.cs", "Total", 17));
        StringAssert.Contains(error.Message, "Shop.Orders.Properties.Total");
        StringAssert.Contains(error.Message, "Shop.Carts.Properties.Total");
    }

    /// <summary>같은 ID가 같은 범위로 두 번 등록되어도(같은 모듈을 두 번 불러온 경우 등) 후보는 하나다.</summary>
    [TestMethod]
    public void Lookup_accepts_the_same_registration_twice()
    {
        PropertyRegistry.Register("Repeat.cs", "Total", 10, 20, "Shop.Repeat.Total");
        PropertyRegistry.Register("Repeat.cs", "Total", 10, 20, "Shop.Repeat.Total");

        Assert.AreEqual("Shop.Repeat.Total", PropertyRegistry.Find("Repeat.cs", "Total", 15));
    }

    [TestMethod, Proposition]
    public void Generated_IDs_are_registered()
    {
        CollectionAssert.IsSubsetOf(
            new[] { "Proofmark.Tests.PropTests.Public_entry_uses_the_generated_property_ID", "proofmark.tests.fixed-id" },
            PropertyRegistry.Ids.ToList());
    }

    [TestMethod]
    public void Invalid_options_are_rejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Prop.Check("Sample.A", _ => { }, new PropertyOptions { Examples = 0 }));
        Assert.ThrowsExactly<ArgumentException>(() => Prop.Check("Sample.A", _ => { }, new PropertyOptions { Seed = 1, Explore = true }));
    }
}
