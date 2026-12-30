using System.Globalization;
using System.Reflection;

namespace Proofmark.Tests;

/// <summary>
/// property 실행 진입점: 실패하면 예외를 던지고, 기본 seed는 property ID에서 정해 고정이며, 무작위 탐색은 켤 때만 한다.
/// 실행 문맥은 스레드 정적 상태가 아니라 실행 하나에 묶인 값이고, 동기와 async가 같은 문맥을 쓴다(`ADR 0025`).
/// </summary>
[TestClass]
public sealed class PropTests
{
    /// <summary>
    /// #202(Q531)가 정한 기본 사례 수. 테스트에서 이 값을 적는 곳은 여기 하나다. #226과 겹친 실행 시간을 잰 뒤 확정하므로, 값이 바뀌면 여기만 고친다.
    /// </summary>
    const int ChosenExamples = 500;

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

    /// <summary>
    /// #202(Q531): 기본 사례 수는 <see cref="ChosenExamples"/>(500)이다. 100에서는 축소 과제의 18%, BST 과제의 23.5%를 놓쳤고, 놓친 버그는 증명됨으로 나온다.
    /// 다른 설정만 준 옵션도 사례 수는 기본값이다.
    /// </summary>
    [TestMethod]
    public void Default_number_of_cases_is_the_chosen_one()
    {
        // 상수를 바로 견주면 분석기가 컴파일 때 결과를 알아 경고를 오류로 낸다(MSTEST0025). 지역 변수로 받아 실행 때 견준다.
        var declared = PropertyOptions.DefaultExamples;
        Assert.AreEqual(ChosenExamples, declared);
        Assert.AreEqual(ChosenExamples, new PropertyOptions().Examples);
        Assert.AreEqual(ChosenExamples, new PropertyOptions { Seed = 3 }.Examples);
        Assert.AreEqual(ChosenExamples, new PropertyOptions { Explore = true }.Examples);
    }

    /// <summary>
    /// #202(Q531): 사례 수를 정하지 않은 property는 기본 수만큼 돈다. 상수가 아니라 본문이 불린 횟수로 센다. 상수만 바꾸고 실행이 다른 값을 쓰면
    /// 여기서 걸린다. 옵션이 없을 때, 빈 옵션, seed나 탐색만 준 옵션을 모두 본다.
    /// </summary>
    [TestMethod]
    [DataRow("none")]
    [DataRow("empty")]
    [DataRow("seed")]
    [DataRow("explore")]
    public void Property_without_a_case_count_runs_the_default_number_of_cases(string given)
    {
        PropertyOptions? options = given switch
        {
            "none" => null,
            "empty" => new(),
            "seed" => new() { Seed = 3 },
            "explore" => new() { Explore = true },
            _ => throw new ArgumentOutOfRangeException(nameof(given)),
        };
        var calls = 0;

        Prop.Check($"Sample.DefaultCount.{given}", d =>
        {
            d.Draw(Small);
            calls++;
        }, options);

        Assert.AreEqual(ChosenExamples, calls);
    }

    /// <summary>#202(Q531): async property도 같은 기본 사례 수를 쓴다.</summary>
    [TestMethod]
    public async Task Async_property_without_a_case_count_runs_the_default_number_of_cases()
    {
        var calls = 0;

        await Prop.CheckAsync("Sample.DefaultCount.Async", async (d, _) =>
        {
            d.Draw(Small);
            await Task.Yield();
            Interlocked.Increment(ref calls);
        });

        Assert.AreEqual(ChosenExamples, calls);
    }

    /// <summary>
    /// #202(Q531): 느린 property는 호출마다 <c>Examples</c>로 사례 수를 줄인다. 기본값보다 하나 적은 수, 흔히 줄일 수, 하나까지 본다.
    /// 줄인 실행은 기본 실행의 앞부분과 같은 사례다. 줄이면 사례가 빠질 뿐 다른 사례를 돌지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow(ChosenExamples - 1)]
    [DataRow(50)]
    [DataRow(1)]
    public void Examples_reduces_the_cases_of_one_call_to_a_prefix_of_the_default_run(int examples)
    {
        var full = Drawn("Sample.Reduced");
        var reduced = Drawn("Sample.Reduced", new PropertyOptions { Examples = examples });

        Assert.HasCount(ChosenExamples, full);
        CollectionAssert.AreEqual(full.Take(examples).ToList(), reduced);
    }

    /// <summary>#202(Q531): 한 호출에서 줄여도 다음 호출의 기본값은 그대로다. 줄인 설정이 전역으로 남지 않는다.</summary>
    [TestMethod]
    public void Reducing_one_call_leaves_the_next_call_at_the_default()
    {
        Assert.HasCount(10, Drawn("Sample.Reduced", new PropertyOptions { Examples = 10 }));
        Assert.HasCount(ChosenExamples, Drawn("Sample.Reduced"));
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
    /// 사용자 코드가 던진 예외의 메시지는 문화권에 따라 다를 수 있어 비교하지 않는다. 그래서 리포트에도 두지 않는다(`ADR 0025`).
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

    /// <summary>
    /// 이 테스트 프로젝트에도 소스 생성기가 붙어 있다. 진입점 호출은 [Proposition] 메서드 본문의 최상위 문장이어야 하므로(Q361)
    /// 실패를 람다로 감싸 받을 수 없다. 그래서 property는 테스트가 아닌 형식에 두고, 테스트가 그 메서드를 불러 실패를 받는다.
    /// </summary>
    sealed class Samples
    {
        [Proposition]
        public void AlwaysFails() => Prop.Check(d => Assert.Fail("always"));

        [Proposition(Id = "proofmark.tests.fixed-id")]
        public void FixedId() => Prop.Check(d => Assert.Fail("always"));

        [Proposition]
        public async Task AlwaysFailsAsync() => await Prop.CheckAsync((d, _) => throw new InvalidOperationException("always"));
    }

    [TestMethod]
    public void Public_entry_uses_the_generated_property_ID()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() => new Samples().AlwaysFails());

        Assert.AreEqual("Proofmark.Tests.PropTests+Samples.AlwaysFails", failure.PropertyId);
        Assert.AreEqual(Prop.SeedFor(failure.PropertyId), failure.Seed);
    }

    [TestMethod]
    public void Public_entry_uses_an_explicit_property_ID()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() => new Samples().FixedId());

        Assert.AreEqual("proofmark.tests.fixed-id", failure.PropertyId);
    }

    [TestMethod]
    public async Task Async_public_entry_uses_the_generated_property_ID()
    {
        var failure = await Assert.ThrowsExactlyAsync<PropertyFailedException>(() => new Samples().AlwaysFailsAsync());

        Assert.AreEqual("Proofmark.Tests.PropTests+Samples.AlwaysFailsAsync", failure.PropertyId);
    }

    /// <summary>생성된 인터셉터가 부르는 진입점은 공개이지만 편집기에서 숨긴다(Q359). 사용자 어셈블리의 생성된 코드가 불러야 하기 때문이다.</summary>
    [TestMethod]
    public void Entry_for_generated_code_is_public_but_hidden()
    {
        static bool Hidden(MemberInfo member) =>
            member.GetCustomAttribute<System.ComponentModel.EditorBrowsableAttribute>()?.State == System.ComponentModel.EditorBrowsableState.Never;

        Assert.IsTrue(typeof(PropertyEntry).IsPublic);
        Assert.IsTrue(Hidden(typeof(PropertyEntry)));
        Assert.IsTrue(Hidden(typeof(PropertyEntry).GetMethod(nameof(PropertyEntry.Check))!));
        Assert.IsTrue(Hidden(typeof(PropertyEntry).GetMethod(nameof(PropertyEntry.CheckAsync))!));
    }

    /// <summary>
    /// ID를 받는 진입점은 받은 ID로 property를 돌린다. 기본 seed도 그 ID에서 나온다. 숨긴 공개 진입점(PropertyEntry)은 사용자 코드가
    /// 부르면 PMG011이고 엔진 테스트도 예외가 아니므로(Q394), 여기서는 internal 진입점을 부른다. 숨긴 진입점이 이것에 넘기는지는 생성된
    /// 인터셉터를 실제로 돌리는 테스트(CLI 테스트, GeneratorTests)가 본다.
    /// </summary>
    [TestMethod]
    public void Entry_for_generated_code_runs_under_the_given_ID()
    {
        var failure = Assert.ThrowsExactly<PropertyFailedException>(() => Prop.Check("Sample.Entry", d => Assert.Fail("always"), null));

        Assert.AreEqual("Sample.Entry", failure.PropertyId);
        Assert.AreEqual(Prop.SeedFor("Sample.Entry"), failure.Seed);
        CollectionAssert.AreEqual(Drawn("Sample.Entry"), DrawnThroughEntry("Sample.Entry"));
    }

    [TestMethod]
    public async Task Async_entry_for_generated_code_runs_under_the_given_ID_and_stops_when_cancelled()
    {
        var failure = await Assert.ThrowsExactlyAsync<PropertyFailedException>(() =>
            Prop.CheckAsync("Sample.EntryAsync", (d, _) => throw new InvalidOperationException("always"), null, CancellationToken.None));
        Assert.AreEqual("Sample.EntryAsync", failure.PropertyId);

        using var cancel = new CancellationTokenSource();
        var cases = 0;
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Prop.CheckAsync("Sample.EntryCancelled", (d, _) =>
            {
                if (++cases == 3) cancel.Cancel();
                return Task.CompletedTask;
            }, null, cancel.Token));
        Assert.AreEqual(3, cases);
    }

    static List<int> DrawnThroughEntry(string id)
    {
        List<int> values = [];
        Prop.Check(id, d => values.Add(d.Draw(Small)), null);
        return values;
    }

    /// <summary>
    /// 생성기는 [Proposition] 메서드 안의 공개 진입점 호출만 가로채 ID를 넘긴다. 가로채지 않은 호출(리플렉션, 델리게이트)은
    /// 임시 ID를 지어내지 않고 멈춘다. [Proposition] 밖의 직접 호출은 빌드 오류이므로(PMG001), 여기서는 리플렉션으로 부른다.
    /// 이 프로젝트의 다른 테스트가 부르는 Prop.Check(string, ...)는 internal 진입점이라 그 규칙의 대상이 아니다.
    /// </summary>
    [TestMethod]
    public void Public_entry_that_was_not_intercepted_is_rejected()
    {
        var check = typeof(Prop).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == nameof(Prop.Check) && m.GetParameters()[0].ParameterType == typeof(Action<Drawer>));
        Action<Drawer> body = _ => { };
        object?[] arguments = [.. check.GetParameters().Select(p => p.ParameterType == typeof(Action<Drawer>) ? body : p.DefaultValue)];

        var error = Assert.ThrowsExactly<TargetInvocationException>(() => check.Invoke(null, arguments)).InnerException;

        Assert.IsInstanceOfType<InvalidOperationException>(error);
        StringAssert.Contains(error.Message, "[Proposition]");
    }

    /// <summary>생성된 코드는 모듈을 불러올 때 이 프로젝트의 모든 ID를 등록한다. 이 테스트는 Prop.Check를 부르지 않으므로 [Proposition]이 아니다.</summary>
    [TestMethod]
    public void Generated_IDs_are_registered()
    {
        CollectionAssert.IsSubsetOf(
            new[] { "Proofmark.Tests.PropTests+Samples.AlwaysFails", "Proofmark.Tests.PropTests+Samples.AlwaysFailsAsync", "proofmark.tests.fixed-id" },
            PropertyRegistry.Ids.ToList());
    }

    [TestMethod]
    public void Invalid_options_are_rejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Prop.Check("Sample.A", _ => { }, new PropertyOptions { Examples = 0 }));
        Assert.ThrowsExactly<ArgumentException>(() => Prop.Check("Sample.A", _ => { }, new PropertyOptions { Seed = 1, Explore = true }));
    }
}
