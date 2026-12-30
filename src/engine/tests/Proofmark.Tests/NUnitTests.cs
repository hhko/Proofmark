using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Proofmark.Tests;

/// <summary>
/// NUnit 프로젝트에서 보이는 결과(#130). NUnit의 단언은 예외를 던지기 전에 실패를 테스트 문맥에 적고, EnterMultipleScope 안에서는 던지지 않고
/// 적기만 한다. 그래도 사용자가 보는 테스트 결과에는 최소 반례의 실패만 있고, 본문 밖의 NUnit은 Proofmark가 없을 때처럼 일한다.
/// 샘플은 진짜 NUnit으로 컴파일해 NUnit의 실행기로 돌린다(<see cref="NUnitSample"/>). 실패를 어떻게 가르는지는 보지 않고 결과만 본다.
/// 판정과 red 기록은 판정 장비의 NUnitVerdictTests가 본다.
/// 초안 밖 가정: 처음 실패를 보이는 줄(Q449)은 쌓인 기록이 아니므로 세지 않는다. NUnit은 안쪽 예외의 메시지를 결과의 끝에 한 번 더 붙이므로,
/// 엔진이 쓴 부분에는 단언이 정확히 하나, 전체에는 최소 반례의 것만 있다고 본다.
/// NUnit의 실행기는 도는 동안 콘솔을 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed partial class NUnitTests
{
    const string Type = "Shop.Tests.CartTests";

    const string Usings = """
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading;
        using NUnit.Framework;

        """;

    /// <summary>버그가 있는 제품(합 대신 0)과, 그 버그를 찾는 본문. 최소 반례는 [1]이고, 그 단언의 메시지는 "Expected: 1"이다.</summary>
    const string Checks = """

        public static class Checks
        {
            static long Total(IReadOnlyList<int> prices) => 0;

            public static void Sum(Drawer d)
            {
                var prices = d.Draw(Gen.List(Gen.Int(0, 1000)));
                Assert.That(Total(prices), Is.EqualTo(prices.Sum(p => (long)p)));
            }
        }

        """;

    /// <summary>여러 모양의 테스트를 담은 프로젝트. 실패하는 property는 거의 모두 <see cref="Checks"/>의 버그를 찾는다.</summary>
    const string Project = Usings + """
        namespace Shop.Tests;

        public static class Scopes
        {
            public static IDisposable Open() => Assert.EnterMultipleScope();
        }

        [TestFixture]
        public sealed class CartTests
        {
            public static string? PlainReplay;
            public static string? AsyncReplay;
            public static readonly Dictionary<string, string> TearDowns = new();

            [TearDown]
            public void Remember() => TearDowns[TestContext.CurrentContext.Test.MethodName!] = TestContext.CurrentContext.Result.Outcome.Status.ToString();

            [Test, Proposition]
            public void Plain() => Prop.Check(d => Checks.Sum(d), new PropertyOptions { Replay = PlainReplay });

            [Test, Proposition]
            public void Same_message() => Prop.Check(d =>
            {
                var price = d.Draw(Gen.Int(0, 1000));
                Assert.That(price < 5, Is.True, "price is too high");
            });

            [Test, Proposition]
            public void Two_failures_in_the_body() => Prop.Check(d =>
            {
                var price = d.Draw(Gen.Int(0, 1000));
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(price, Is.LessThan(5), $"left {price}.");
                    Assert.That(price, Is.LessThan(5), $"right {price}.");
                }
            });

            [Test, Proposition]
            public void Multiple_in_the_body() => Prop.Check(d => Assert.Multiple(() => Checks.Sum(d)));

            [Test, Proposition]
            public void Warned_in_the_body() => Prop.Check(d =>
            {
                Assert.Warn("careful");
                Checks.Sum(d);
            });

            [Test, Proposition, Retry(2)]
            public void Retried() => Prop.Check(d => Checks.Sum(d));

            [Test, Proposition]
            public void Scope_around()
            {
                using var scope = Assert.EnterMultipleScope();
                Prop.Check(d => Checks.Sum(d));
            }

            [Test, Proposition]
            public void Scope_around_from_a_helper()
            {
                using (Scopes.Open())
                {
                    Prop.Check(d => Checks.Sum(d));
                }
            }

            [Test, Proposition]
            public void Scope_in_the_body() => Prop.Check(d =>
            {
                using var scope = Assert.EnterMultipleScope();
                Checks.Sum(d);
            });

            [Test, Proposition]
            public void Scope_around_and_in_the_body()
            {
                using var around = Assert.EnterMultipleScope();
                Prop.Check(d =>
                {
                    using var scope = Assert.EnterMultipleScope();
                    Checks.Sum(d);
                });
            }

            [Test, Proposition]
            public void Swallowed_in_the_body() => Prop.Check(d =>
            {
                try { Checks.Sum(d); }
                catch (AssertionException) { }
            });

            [Test, Proposition]
            public void Scope_left_open_in_the_body() => Prop.Check(d =>
            {
                Assert.EnterMultipleScope();
                Checks.Sum(d);
            });

            [Test, Proposition]
            public void Writes_output() => Prop.Check(d =>
            {
                TestContext.Out.WriteLine($"price {d.Draw(Gen.Int(0, 9))}.");
            }, new PropertyOptions { Examples = 3 });

            [Test, Proposition]
            public async Task Async_plain() => await Prop.CheckAsync(async (d, _) =>
            {
                await Task.Yield();
                Checks.Sum(d);
            }, new PropertyOptions { Replay = AsyncReplay });

            [Test, Proposition]
            public Task Async_returned() => Prop.CheckAsync((d, _) =>
            {
                Checks.Sum(d);
                return Task.CompletedTask;
            });

            [Test, Proposition]
            public async Task Async_resumed_on_another_thread() => await Prop.CheckAsync(async (d, _) =>
            {
                await Task.Yield();
                await Task.Run(() => Checks.Sum(d)).ConfigureAwait(false);
            });

            [Test, Proposition]
            public async Task Async_scope_around()
            {
                using var scope = Assert.EnterMultipleScope();
                await Prop.CheckAsync(async (d, _) =>
                {
                    await Task.Run(() => Thread.Yield()).ConfigureAwait(false);
                    Checks.Sum(d);
                });
            }

            [Test, Proposition]
            public async Task Async_scope_around_and_in_the_body()
            {
                using var around = Assert.EnterMultipleScope();
                await Prop.CheckAsync(async (d, _) =>
                {
                    using var scope = Assert.EnterMultipleScope();
                    await Task.Yield();
                    Checks.Sum(d);
                });
            }

            [Test, Proposition]
            public void Passing() => Prop.Check(d => Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10)));

            [Test, Proposition]
            public async Task Async_passing()
            {
                using var scope = Assert.EnterMultipleScope();
                await Prop.CheckAsync(async (d, _) =>
                {
                    await Task.Yield();
                    Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10));
                });
            }

            [Test, Proposition]
            public void Fails_after_passing()
            {
                Prop.Check(d => Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10)));
                Assert.That(1, Is.EqualTo(2), "ordinary after");
            }

            [Test, Proposition]
            public void Fails_after_passing_in_a_scope()
            {
                using var scope = Assert.EnterMultipleScope();
                Assert.That(1, Is.EqualTo(2), "ordinary before");
                Prop.Check(d => Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10)));
                Assert.That(1, Is.EqualTo(2), "ordinary after");
            }

            [Test, Proposition]
            public async Task Async_fails_after_passing_in_a_scope()
            {
                using var scope = Assert.EnterMultipleScope();
                Assert.That(1, Is.EqualTo(2), "ordinary before");
                await Prop.CheckAsync(async (d, _) =>
                {
                    await Task.Run(() => Thread.Yield()).ConfigureAwait(false);
                    Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10));
                });
                Assert.That(1, Is.EqualTo(2), "ordinary after");
            }

            [Test, Proposition]
            public void Fails_before_a_failing_property()
            {
                using var scope = Assert.EnterMultipleScope();
                Assert.That("one", Is.EqualTo("two"), "ordinary before");
                Prop.Check(d => Checks.Sum(d));
            }

            [Test, Proposition]
            public void Warns_around()
            {
                Assert.Warn("ordinary warning");
                Prop.Check(d => Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10)));
            }

            [Test, Proposition, CancelAfter(600_000)]
            public async Task Sees_its_test()
            {
                var outside = TestContext.CurrentContext;
                await Prop.CheckAsync(async (d, _) =>
                {
                    d.Draw(Gen.Int(0, 9));
                    await Task.Yield();
                    var inside = TestContext.CurrentContext;
                    if (inside.Test.FullName != outside.Test.FullName) throw new InvalidOperationException($"The body sees the test {inside.Test.FullName}.");
                    if (!inside.CancellationToken.CanBeCanceled) throw new InvalidOperationException("The body sees no cancellation token of its test.");
                });
            }

            [Test, Proposition]
            public async Task Cancelled()
            {
                using var source = new CancellationTokenSource();
                using var scope = Assert.EnterMultipleScope();
                var cases = 0;
                await Prop.CheckAsync(async (d, _) =>
                {
                    Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10));
                    await Task.Yield();
                    if (++cases == 3) source.Cancel();
                }, cancellationToken: source.Token);
            }

            [Test, Proposition]
            public async Task Cancelled_while_shrinking()
            {
                using var source = new CancellationTokenSource();
                var failures = 0;
                await Prop.CheckAsync(async (d, _) =>
                {
                    var price = d.Draw(Gen.Int(0, 1_000_000));
                    await Task.Yield();
                    if (price >= 5 && ++failures == 3) source.Cancel();
                    Assert.That(price < 5, Is.True, $"price {price}.");
                }, cancellationToken: source.Token);
            }
        }
        """ + Checks;

    static NUnitSample? project;
    static IReadOnlyDictionary<string, NUnitResult> results = (Dictionary<string, NUnitResult>)[with(StringComparer.Ordinal)];

    /// <summary>프로젝트는 한 번 컴파일해 한 번 돌리고, 테스트는 그 결과를 읽는다.</summary>
    [ClassInitialize]
    public static void RunProject(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        project = NUnitSample.Load(Project);
        results = project.Run();
    }

    [ClassCleanup]
    public static void UnloadProject() => project?.Dispose();

    /// <summary>동기와 async, 범위가 없을 때와 property를 감싸거나 본문 안에 있을 때 모두, 실패한 테스트는 최소 반례의 단언만 보인다.</summary>
    [TestMethod]
    [DataRow("Plain")]
    [DataRow("Multiple_in_the_body")]
    [DataRow("Warned_in_the_body")]
    [DataRow("Retried")]
    [DataRow("Scope_around")]
    [DataRow("Scope_around_from_a_helper")]
    [DataRow("Scope_in_the_body")]
    [DataRow("Scope_around_and_in_the_body")]
    [DataRow("Async_plain")]
    [DataRow("Async_returned")]
    [DataRow("Async_resumed_on_another_thread")]
    [DataRow("Async_scope_around")]
    [DataRow("Async_scope_around_and_in_the_body")]
    public void Failing_property_shows_only_the_minimal_assertion(string test) => AssertOnlyMinimal(results[test]);

    /// <summary>메시지가 값에 따라 달라지지 않으면 처음 실패 줄도 없으므로, 단언은 엔진이 쓴 부분에 한 번, NUnit이 붙인 안쪽 예외에 한 번뿐이다.</summary>
    [TestMethod]
    public void Assertion_with_the_same_message_for_every_attempt_is_not_repeated()
    {
        var result = results["Same_message"];

        AssertPropertyFailure(result);
        Assert.AreEqual(1, Count(result.EnginePart, "price is too high"), result.ToString());
        Assert.IsLessThanOrEqualTo(2, Count(result.Message, "price is too high"), result.ToString());
    }

    /// <summary>본문의 범위 하나가 최소 반례에서 단언 둘을 모았으면 둘 다 보이고, 다른 시도의 것은 없다.</summary>
    [TestMethod]
    public void Two_failures_of_the_minimal_case_are_both_shown()
    {
        var result = results["Two_failures_in_the_body"];

        AssertPropertyFailure(result);
        Assert.AreEqual(1, Count(result.EnginePart, "left 5."), result.ToString());
        Assert.AreEqual(1, Count(result.EnginePart, "right 5."), result.ToString());
        CollectionAssert.AreEquivalent((string[])["5"], ShownValues(result, ShownPrice()), result.ToString());
    }

    /// <summary>
    /// Q451: 실패 스택의 Proofmark 프레임은 본문을 부른 프레임 하나뿐이다. async 본문이면 다시 던진 자리에 같은 메서드가 한 번 더 있다
    /// (<see cref="FailureStackTests"/>). 생성된 Proofmark.Generated 프레임은 없다. 사용자의 본문과 테스트 메서드는 보인다.
    /// </summary>
    [TestMethod]
    [DataRow("Plain", false)]
    [DataRow("Scope_around", false)]
    [DataRow("Scope_in_the_body", false)]
    [DataRow("Async_plain", true)]
    [DataRow("Async_scope_around", true)]
    public void Failure_stack_shows_only_the_engine_frame_that_ran_the_body(string test, bool async)
    {
        var result = results[test];
        AssertPropertyFailure(result);

        // 바깥 예외(테스트 메서드)의 스택 다음에 "--형식 이름" 줄이 오고, 그 뒤가 안쪽 예외(본문)의 스택이다.
        var stacks = InnerStack().Split(result.Stack, 2);
        Assert.HasCount(2, stacks, result.ToString());
        List<string> outer = [.. ProofmarkFrame().Matches(stacks[0]).Select(m => m.Groups["method"].Value)];
        List<string> inner = [.. ProofmarkFrame().Matches(stacks[1]).Select(m => m.Groups["method"].Value)];

        Assert.IsLessThanOrEqualTo(1, inner.Count, result.ToString());
        if (async) Assert.IsLessThanOrEqualTo(1, outer.Count, result.ToString());
        else Assert.IsEmpty(outer, result.ToString());
        Assert.IsLessThanOrEqualTo(1, inner.Concat(outer).Distinct(StringComparer.Ordinal).Count(), result.ToString());
        Assert.DoesNotContain("Proofmark.Generated", result.Stack, result.ToString());
        StringAssert.Contains(stacks[0], $"{Type}.{test}(", result.ToString());
        // 본문 안의 범위는 닫힐 때 던지므로 그 스택은 단언을 부른 도우미가 아니라 본문에서 시작한다.
        StringAssert.Contains(stacks[1], test == "Scope_in_the_body" ? $"<{test}>b__" : "Shop.Tests.Checks.Sum(", result.ToString());
    }

    /// <summary>
    /// 본문 밖으로 던져지지 않은 실패(본문이 잡아 삼킴, 닫지 않은 범위)도 그것을 적은 단언의 자리를 보인다. 값만 있고 자리가 없으면 본문에 단언이
    /// 여럿일 때 어느 것이 실패했는지 알 수 없다. NUnit은 적은 실패마다 스택을 함께 남긴다. 메시지와 스택 어느 쪽에 보이는지는 정하지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("Swallowed_in_the_body")]
    [DataRow("Scope_left_open_in_the_body")]
    public void Failure_the_body_did_not_throw_shows_where_it_was_asserted(string test)
    {
        var result = results[test];

        AssertOnlyMinimal(result);
        Assert.Contains("Shop.Tests.Checks.Sum(", result.Message + "\n" + result.Stack, result.ToString());
    }

    /// <summary>본문이 쓴 출력은 사례마다 순서대로 테스트의 출력에 남는다. 실패를 떼어 놓다가 출력까지 버리면 아무것도 알리지 않는다.</summary>
    [TestMethod]
    public void Output_written_in_the_body_is_kept()
    {
        var result = results["Writes_output"];

        Assert.AreEqual("Passed", result.Outcome, result.ToString());
        Assert.HasCount(3, ShownPrice().Matches(result.Output), result.Output);
    }

    /// <summary>재현 토큰으로 다시 만든 실패도 그 사례의 단언만 보이고 같은 토큰을 낸다.</summary>
    [TestMethod]
    [DataRow("Plain", "PlainReplay")]
    [DataRow("Async_plain", "AsyncReplay")]
    public void Replayed_failure_shows_only_its_own_assertion(string test, string option)
    {
        var token = ReplayToken().Match(results[test].Message).Groups["token"].Value;
        Assert.IsNotEmpty(token, results[test].ToString());
        using var sample = NUnitSample.Load(Project);
        sample.SetField(Type, option, token);

        var replayed = sample.Run()[test];

        AssertOnlyMinimal(replayed);
        Assert.AreEqual(token, ReplayToken().Match(replayed.Message).Groups["token"].Value, replayed.ToString());
    }

    [TestMethod]
    [DataRow("Passing")]
    [DataRow("Async_passing")]
    [DataRow("Sees_its_test")]
    public void Passing_property_passes_its_test(string test)
    {
        var result = results[test];

        Assert.AreEqual("Passed", result.Outcome, result.ToString());
        Assert.IsEmpty(result.Assertions, result.ToString());
    }

    /// <summary>본문 밖의 단언은 property 앞에서든 뒤에서든 평소대로 테스트를 실패시키고, 적은 실패가 사라지지 않는다.</summary>
    [TestMethod]
    [DataRow("Fails_after_passing", "ordinary after")]
    [DataRow("Fails_after_passing_in_a_scope", "ordinary before", "ordinary after")]
    [DataRow("Async_fails_after_passing_in_a_scope", "ordinary before", "ordinary after")]
    public void Ordinary_assertions_around_a_passing_property_still_fail_the_test(string test, params string[] messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var result = results[test];

        Assert.AreEqual("Failed", result.Outcome, result.ToString());
        foreach (var message in messages) Assert.Contains(message, result.Message, result.ToString());
        Assert.HasCount(messages.Length, result.Assertions, result.ToString());
        Assert.DoesNotContain("PropertyFailedException", result.Message, result.ToString());
    }

    /// <summary>
    /// 범위가 property 앞에서 이미 실패를 적었으면 그 실패는 남고, property의 다른 시도는 보이지 않는다. 범위를 닫으며 던지는 NUnit의 예외가
    /// property의 예외를 대신할 수 있으므로(C#의 finally) property의 메시지가 보이는지는 여기서 묻지 않는다. 판정은 NUnitVerdictTests가 본다.
    /// </summary>
    [TestMethod]
    public void Ordinary_failure_before_a_failing_property_survives_without_the_attempts()
    {
        var result = results["Fails_before_a_failing_property"];

        Assert.AreEqual("Failed", result.Outcome, result.ToString());
        Assert.Contains("ordinary before", result.Message, result.ToString());
        Assert.IsLessThanOrEqualTo(1, ShownValues(result, ExpectedNumber()).Count, $"Other attempts than the minimal one are shown.\n{result}");
    }

    /// <summary>본문 안의 경고는 보이지 않아도 되지만(Q457), 본문 밖의 경고는 보인다.</summary>
    [TestMethod]
    public void Warning_outside_the_body_is_still_reported()
    {
        var result = results["Warns_around"];

        Assert.AreEqual("Warning", result.Outcome, result.ToString());
        Assert.Contains("ordinary warning", result.Message, result.ToString());
    }

    /// <summary>[TearDown]은 실패한 property를 실패로, 통과한 property를 통과로 본다. 화면 저장 같은 정리 코드가 이것을 본다.</summary>
    [TestMethod]
    [DataRow("Plain", "Failed")]
    [DataRow("Async_plain", "Failed")]
    [DataRow("Passing", "Passed")]
    [DataRow("Async_passing", "Passed")]
    public void TearDown_sees_the_outcome(string test, string status) =>
        Assert.AreEqual(status, project!.Field<Dictionary<string, string>>(Type, "TearDowns")[test]);

    /// <summary>취소는 실패를 지어내지 않는다: 취소 예외로 끝나고 본문의 단언은 남지 않는다.</summary>
    [TestMethod]
    public void Cancelled_property_ends_with_the_cancellation()
    {
        var result = results["Cancelled"];

        Assert.AreEqual("Failed", result.Outcome, result.ToString());
        Assert.Contains("OperationCanceledException", result.Message, result.ToString());
        Assert.DoesNotContain("PropertyFailedException", result.Message, result.ToString());
        Assert.DoesNotContain("Expected:", result.Message, result.ToString());
    }

    /// <summary>줄이던 중 취소되면 그때까지 줄인 실패 하나로 끝난다. 그 앞의 시도는 쌓이지 않는다.</summary>
    [TestMethod]
    public void Property_cancelled_while_shrinking_shows_one_assertion()
    {
        var result = results["Cancelled_while_shrinking"];

        AssertPropertyFailure(result);
        Assert.AreEqual(1, Count(result.EnginePart, "But was:"), result.ToString());
        Assert.HasCount(1, ShownValues(result, ShownPrice()), result.ToString());
    }

    /// <summary>
    /// 동시에 도는 property는 서로의 실패를 보이지 않는다. property마다 실패하는 문턱이 달라, 남의 것이나 다른 시도가 섞이면 값으로 드러난다.
    /// </summary>
    [TestMethod]
    public void Properties_running_in_parallel_show_only_their_own_minimal_assertion()
    {
        const int failing = 12;
        var members = string.Concat(Enumerable.Range(1, failing).Select(i => i % 2 == 0
            ? $$"""
                [Test, Proposition]
                public void Fails_{{i}}()
                {
                    using var scope = Assert.EnterMultipleScope();
                    Prop.Check(d => Below(d, {{i * 10}}));
                }

            """
            : $$"""
                [Test, Proposition]
                public async Task Fails_{{i}}()
                {
                    using var scope = {{(i % 4 == 1 ? "Assert.EnterMultipleScope()" : "new CancellationTokenSource()")}};
                    await Prop.CheckAsync(async (d, _) =>
                    {
                        await Task.Run(() => Thread.Sleep(1)).ConfigureAwait(false);
                        Below(d, {{i * 10}});
                    });
                }

            """));
        using var sample = NUnitSample.Load(Usings + $$"""
            [assembly: Parallelizable(ParallelScope.All)]

            namespace Shop.Tests;

            public sealed class CartTests
            {
            {{members}}
                [Test, Proposition]
                public void Passes_1() => Prop.Check(d => Below(d, 1001));

                [Test, Proposition]
                public async Task Passes_2()
                {
                    using var scope = Assert.EnterMultipleScope();
                    await Prop.CheckAsync(async (d, _) =>
                    {
                        await Task.Delay(1).ConfigureAwait(false);
                        Below(d, 1001);
                    });
                }

                static void Below(Drawer d, int limit)
                {
                    var price = d.Draw(Gen.Int(0, 1000));
                    Assert.That(price < limit, Is.True, $"price {price}.");
                }
            }
            """);

        var parallel = sample.Run(workers: 8);

        for (var i = 1; i <= failing; i++)
        {
            var result = parallel[$"Fails_{i}"];
            AssertPropertyFailure(result);
            Assert.AreEqual(1, Count(result.EnginePart, "But was:"), result.ToString());
            CollectionAssert.AreEquivalent((string[])[$"{i * 10}"], ShownValues(result, ShownPrice()), result.ToString());
        }

        Assert.AreEqual("Passed", parallel["Passes_1"].Outcome, parallel["Passes_1"].ToString());
        Assert.AreEqual("Passed", parallel["Passes_2"].Outcome, parallel["Passes_2"].ToString());
    }

    /// <summary>NUnit의 단언을 다른 실행기(여기서는 MSTest)에서 쓰는 프로젝트도 최소 반례의 단언만 보이고, 다시 돌려도 앞 실행의 것이 붙지 않는다.</summary>
    [TestMethod]
    public void NUnit_assertions_outside_the_NUnit_runner_show_only_the_minimal_assertion()
    {
        using var sample = NUnitSample.Load(Project);

        var first = sample.Loaded.Failure("Plain").Message;
        var second = sample.Loaded.Failure("Plain").Message;

        var shown = new NUnitResult("Plain", "Failed", first.ReplaceLineEndings("\n"), string.Empty, []);
        Assert.AreEqual(1, Count(shown.EnginePart, "But was:"), first);
        CollectionAssert.AreEquivalent((string[])["1"], ShownValues(shown, ExpectedNumber()), first);
        Assert.AreEqual(first, second);
    }

    /// <summary>
    /// 보일 반례를 한 번 더 돌리는 실행(Q484)이 남긴 단언과 경고는 테스트의 결과에 쌓이지 않는다. 다시 실패하지 않았든, 다시 실패했든, 반복이
    /// 경고만 하거나 다른 실패를 적고 삼켰든, 보이는 것은 처음 실패의 단언 하나다.
    /// </summary>
    [TestMethod]
    [DataRow("Passes_the_second_time", true)]
    [DataRow("Passes_the_second_time_in_a_scope", true)]
    [DataRow("Warns_the_second_time", true)]
    [DataRow("Async_warns_the_second_time_in_a_scope", true)]
    [DataRow("Swallows_another_failure_the_second_time", true)]
    [DataRow("Fails_again_in_a_scope", false)]
    [DataRow("Async_fails_again_in_a_scope", false)]
    public void Repeat_of_the_shown_case_leaves_nothing_in_the_result(string test, bool notReproduced)
    {
        using var sample = NUnitSample.Load(Usings + """
            namespace Shop.Tests;

            public sealed class CartTests
            {
                public static readonly Dictionary<string, int> Calls = new();

                static int Call() => Calls[TestContext.CurrentContext.Test.MethodName!] = Calls.GetValueOrDefault(TestContext.CurrentContext.Test.MethodName!) + 1;

                [Test, Proposition]
                public void Passes_the_second_time() => Prop.Check(d => Assert.That(Call(), Is.GreaterThan(1), "attempt one."));

                [Test, Proposition]
                public void Passes_the_second_time_in_a_scope()
                {
                    using var scope = Assert.EnterMultipleScope();
                    Prop.Check(d => Assert.That(Call(), Is.GreaterThan(1), "attempt one."));
                }

                [Test, Proposition]
                public void Warns_the_second_time() => Prop.Check(d =>
                {
                    if (Call() > 1) Assert.Warn("attempt two.");
                    else Assert.Fail("attempt one.");
                });

                [Test, Proposition]
                public async Task Async_warns_the_second_time_in_a_scope()
                {
                    using var scope = Assert.EnterMultipleScope();
                    await Prop.CheckAsync(async (d, _) =>
                    {
                        await Task.Yield();
                        if (Call() > 1) Assert.Warn("attempt two.");
                        else Assert.Fail("attempt one.");
                    });
                }

                [Test, Proposition]
                public void Swallows_another_failure_the_second_time() => Prop.Check(d =>
                {
                    if (Call() == 1) throw new InvalidOperationException("attempt one.");
                    try { Assert.Fail("attempt two."); }
                    catch (AssertionException) { }
                });

                [Test, Proposition]
                public void Fails_again_in_a_scope()
                {
                    using var scope = Assert.EnterMultipleScope();
                    Prop.Check(d => Assert.Fail(Call() == 1 ? "attempt one." : "attempt two."));
                }

                [Test, Proposition]
                public async Task Async_fails_again_in_a_scope()
                {
                    using var scope = Assert.EnterMultipleScope();
                    await Prop.CheckAsync(async (d, _) =>
                    {
                        await Task.Yield();
                        Assert.Fail(Call() == 1 ? "attempt one." : "attempt two.");
                    });
                }
            }
            """);

        var result = sample.Run()[test];

        Assert.AreEqual(2, sample.Field<Dictionary<string, int>>(Type, "Calls")[test], "The failing case runs once more.");
        AssertPropertyFailure(result);
        Assert.AreEqual(1, Count(result.EnginePart, "attempt one."), result.ToString());
        Assert.DoesNotContain("attempt two.", result.ToString(), result.ToString());
        if (notReproduced) RepeatText.AssertLine(result.EnginePart);
        else RepeatText.AssertAbsent(result.Message);
    }

    /// <summary>같은 프로젝트를 앞선 NUnit으로 컴파일해 돌려도, 테스트마다 결과와 엔진이 쓴 글과 따로 적힌 단언이 같다.</summary>
    [TestMethod]
    public void Previous_NUnit_gives_the_same_results()
    {
        using var sample = NUnitSample.Load(Project, NUnitSample.Previous);

        var previous = sample.Run();

        CollectionAssert.AreEquivalent(results.Keys.ToArray(), previous.Keys.ToArray());
        string[] different = [.. from test in results.Keys where Shown(results[test]) != Shown(previous[test]) select $"{results[test]}\n---- and with the previous NUnit ----\n{previous[test]}"];
        Assert.IsEmpty(different, string.Join("\n\n", different));

        // 엔진이 실패를 내지 않은 테스트의 글은 NUnit의 것이다. 거기 든 스택의 줄은 버전마다 다르다.
        static string Shown(NUnitResult result) =>
            $"{result.Outcome}\n{(result.Message.Contains("Replay token:", StringComparison.Ordinal) ? result.EnginePart : "")}\n{string.Join("\n", result.Assertions)}";
    }

    /// <summary>EnterMultipleScope가 없는 NUnit 3의 프로젝트도 같다.</summary>
    [TestMethod]
    public void Older_NUnit_shows_only_the_minimal_assertion()
    {
        using var sample = NUnitSample.Load(Usings + """
            namespace Shop.Tests;

            public sealed class CartTests
            {
                [Test, Proposition]
                public void Plain() => Prop.Check(d => Checks.Sum(d));

                [Test, Proposition]
                public void Multiple_in_the_body() => Prop.Check(d => Assert.Multiple(() => Checks.Sum(d)));

                [Test, Proposition]
                public async Task Async_plain() => await Prop.CheckAsync(async (d, _) =>
                {
                    await Task.Run(() => Thread.Yield()).ConfigureAwait(false);
                    Checks.Sum(d);
                });

                [Test, Proposition]
                public void Passing() => Prop.Check(d => Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10)));
            }
            """ + Checks, NUnitSample.Older);

        var older = sample.Run();

        foreach (var test in (string[])["Plain", "Multiple_in_the_body", "Async_plain"]) AssertOnlyMinimal(older[test]);
        Assert.AreEqual("Passed", older["Passing"].Outcome, older["Passing"].ToString());
    }

    /// <summary>
    /// 단언만 있는 아주 옛 nunit.framework이거나, 문맥의 이름은 같아도 쓸 수 없는 모양이어도 프로젝트는 컴파일되고 property는 평소처럼 실패를
    /// 찾는다.
    /// </summary>
    [TestMethod]
    [DataRow("")]
    [DataRow("namespace NUnit.Framework.Internal { public class TestExecutionContext { internal sealed class IsolatedContext : System.IDisposable { public void Dispose() { } } } }")]
    [DataRow("namespace NUnit.Framework.Internal { public class TestExecutionContext { public TestExecutionContext(int other) { } public sealed class IsolatedContext { public IsolatedContext(int other) { } } } }")]
    [DataRow("namespace NUnit.Framework.Internal { internal class TestExecutionContext { } }")]
    public void NUnit_without_a_usable_test_context_still_compiles_and_fails_properly(string context)
    {
        var framework = Image(Sample.Compile([("/nunit/Assert.cs", """
            namespace NUnit.Framework
            {
                public class AssertionException : System.Exception { public AssertionException(string message) : base(message) { } }
                public static class Assert { public static void Less(int actual, int limit) { if (actual >= limit) throw new AssertionException($"But was: {actual}"); } }
            }

            """ + context)], "nunit.framework"));
        var build = Sample.Compile([(Sample.DefaultPath, """
            namespace Shop.Tests;

            public static class CartTests
            {
                [Proposition]
                public static void P() => Prop.Check(d => NUnit.Framework.Assert.Less(d.Draw(Gen.Int(0, 1000)), 5));
            }
            """)], references: [MetadataReference.CreateFromImage(framework)]);
        AssertNoWarnings(build);
        var loading = new System.Runtime.Loader.AssemblyLoadContext("proofmark-nunit-old", isCollectible: true);
        var old = loading.LoadFromStream(new MemoryStream(framework));
        loading.Resolving += (_, wanted) => wanted.Name == "nunit.framework" ? old : null;
        using var sample = new LoadedSample(loading, loading.LoadFromStream(new MemoryStream(Image(build))));

        var failure = sample.Failure();

        Assert.AreEqual("NUnit.Framework.AssertionException", failure.InnerException?.GetType().FullName);
        Assert.AreEqual("But was: 5", failure.InnerException!.Message);
    }

    /// <summary>
    /// 생성된 코드는 NUnit 프로젝트에서도 경고를 내지 않는다. 사용자가 경고를 오류로 올리고 nullable을 켜거나 꺼도, 생성된 코드의 네임스페이스
    /// 가까이에 NUnit이라는 이름을 두어도 컴파일된다. 사용자는 이를 피할 설정을 더하지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow(NullableContextOptions.Enable)]
    [DataRow(NullableContextOptions.Disable)]
    public void Generated_code_compiles_without_warnings_in_an_NUnit_project(NullableContextOptions nullable)
    {
        const string source = """
            namespace Shop.Tests
            {
                using global::NUnit.Framework;

                public sealed class CartTests
                {
                    [Test, Proposition]
                    public void P() => Prop.Check(d => Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(5)));

                    [Test, Proposition]
                    public async Task Q() => await Prop.CheckAsync(async (d, _) => { await Task.Yield(); Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(5)); });
                }
            }

            namespace Proofmark.NUnit.Framework.Internal { public static class TestExecutionContext { } }
            namespace Proofmark.Generated.NUnit { public static class Framework { } }
            """;
        foreach (var version in (string[])[NUnitSample.Current, NUnitSample.Previous, NUnitSample.Older])
        {
            var compilation = Sample.Compilation([(Sample.DefaultPath, source)], references: [NUnitSample.Reference(version)]);
            var options = compilation.Options.WithNullableContextOptions(nullable).WithGeneralDiagnosticOption(ReportDiagnostic.Error).WithWarningLevel(9999);

            AssertNoWarnings(Sample.Run(Sample.Driver(), compilation.WithOptions(options)).Build);
        }
    }

    /// <summary>본문이 null이면 NUnit 프로젝트에서도 사례를 돌리기 전에 그 인자를 알린다. 본문의 실패나 null 참조 오류로 보이지 않는다.</summary>
    [TestMethod]
    public void Null_body_is_still_an_argument_error()
    {
        using var sample = NUnitSample.Load(Usings + """
            namespace Shop.Tests;

            public sealed class CartTests
            {
                [Test, Proposition]
                public void Sync() => Prop.Check(null!);

                [Test, Proposition]
                public async Task Async() => await Prop.CheckAsync(null!);
            }
            """);

        foreach (var result in sample.Run().Values)
        {
            Assert.StartsWith("System.ArgumentNullException", result.Message.TrimStart(), result.ToString());
            Assert.Contains("body", result.Message, result.ToString());
        }
    }

    /// <summary>
    /// PMG011은 NUnit 프로젝트에서도 사용자 코드가 숨긴 진입점을 부르는 것을 막는다. 본문을 감싸 넘기거나 자기 ID를 넘겨도 같다. 감싼 본문을
    /// 받아 주면 property의 본문에 없는 실패를 그 ID의 red로 남길 수 있다.
    /// </summary>
    [TestMethod]
    public void Users_call_to_the_hidden_entry_is_still_rejected()
    {
        var build = NUnitSample.Compile(Usings + """
            namespace Shop.Tests;

            public sealed class CartTests
            {
                [Test, Proposition]
                public void P() => Prop.Check(d => Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10)));

                internal static void Forge(Action<Drawer> body, PropertyOptions? options) =>
                    PropertyEntry.Check("Shop.Tests.CartTests.P", d => { body(d); Assert.Fail("forged"); }, options, typeof(CartTests).Assembly);

                internal static Task ForgeAsync(Func<Drawer, CancellationToken, Task> body, PropertyOptions? options, CancellationToken token) =>
                    PropertyEntry.CheckAsync("Shop.Tests.CartTests.P", (d, t) => { Assert.Fail("forged"); return body(d, t); }, options, token, typeof(CartTests).Assembly);
            }
            """);

        CollectionAssert.AreEqual((string[])["PMG011", "PMG011"], build.Errors.Select(d => d.Id).ToList(), string.Join("\n", build.Errors));
        Assert.IsTrue(build.Errors.All(d => d.Location.SourceTree?.FilePath == Sample.DefaultPath), string.Join("\n", build.Errors));
    }

    /// <summary>
    /// 사례마다 부르는 대리자를 사용자가 등록하면 본문에 없는 실패를 지어내 red로 남길 수 있다. PMG011은 모듈 초기화에서 자기 어셈블리로 등록해도,
    /// 생성된 메서드를 한 군데만 고쳐 넘겨도, 대리자로 잡아도 막는다.
    /// </summary>
    [TestMethod]
    [DataRow("[ModuleInitializer] internal static void Forge() => PropertyRegistry.IsolateCases(typeof(CartTests).Assembly, () => () => new AssertionException(\"forged\"));")]
    [DataRow("[ModuleInitializer] internal static void Forge() => PropertyRegistry.IsolateCases(typeof(CartTests).Assembly, IsolateNUnit);\nTAMPERED")]
    [DataRow("internal static void Forge() => PropertyRegistry.IsolateCases(typeof(CartTests).Assembly, IsolateNUnit);\nCOPY")]
    [DataRow("internal static Action<System.Reflection.Assembly, Func<Func<Exception?>>> Forge() => PropertyRegistry.IsolateCases;")]
    public void Users_registration_of_a_case_delegate_is_rejected(string forged)
    {
        ArgumentNullException.ThrowIfNull(forged);
        const string source = "using System.Runtime.CompilerServices;\n" + Usings + """
            namespace Shop.Tests;

            public static class CartTests
            {
                [Proposition]
                public static void P() => Prop.Check(d => Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10)));

                // forged
            }
            """;
        var copy = IsolatingMethod().Match(NUnitSample.Compile(source.Replace("// forged", "", StringComparison.Ordinal)).GeneratedText).Value;
        var tampered = copy.Replace("PendingFailures > 0", "PendingFailures >= 0", StringComparison.Ordinal);
        Assert.AreNotEqual(copy, tampered, "The generated method changed; update this test's tampering.");

        var build = NUnitSample.Compile(source.Replace("// forged", forged.Replace("TAMPERED", tampered, StringComparison.Ordinal).Replace("COPY", copy, StringComparison.Ordinal), StringComparison.Ordinal));

        CollectionAssert.AreEqual((string[])["PMG011"], build.Errors.Select(d => d.Id).ToList(), string.Join("\n", build.Errors));
        Assert.AreEqual(Sample.DefaultPath, build.Errors[0].Location.SourceTree?.FilePath);
    }

    /// <summary>NUnit을 extern alias로 참조한 프로젝트에서는 전역 이름으로 NUnit을 찾을 수 없다. 그래도 컴파일되고 실패를 찾는다.</summary>
    [TestMethod]
    public void NUnit_referenced_under_an_extern_alias_still_compiles()
    {
        var tree = CSharpSyntaxTree.ParseText("extern alias nunit;\n" + Sample.Usings + """
            namespace Shop.Tests;

            public sealed class CartTests
            {
                [nunit::NUnit.Framework.Test, Proposition]
                public void P() => Prop.Check(d => nunit::NUnit.Framework.Assert.That(d.Draw(Gen.Int(0, 9)), nunit::NUnit.Framework.Is.LessThan(5)));
            }
            """, Sample.ParseOptions, Sample.DefaultPath, System.Text.Encoding.UTF8);
        var compilation = Sample.Compilation([], references: [NUnitSample.Reference().WithAliases(["nunit"])]).AddSyntaxTrees(tree);

        var build = Sample.Run(Sample.Driver(), compilation).Build;

        AssertNoWarnings(build);
        build.AssertIntercepted();
        using var sample = NUnitSample.Load(build);
        var result = sample.Run()["P"];
        Assert.AreEqual("Failed", result.Outcome, result.ToString());
        Assert.Contains($"Property {Type}.P failed on case ", result.Message, result.ToString());
    }

    /// <summary>
    /// NUnit을 참조하지 않는 프로젝트의 생성된 코드는 NUnit을 모른다. 사용자가 이름만 NUnit인 형식이나 네임스페이스를 두어도 한 글자도 바뀌지
    /// 않고, property는 평소처럼 실패를 찾는다.
    /// </summary>
    [TestMethod]
    [DataRow("public static class NUnit { }")]
    [DataRow("namespace NUnit { public static class Framework { } }")]
    [DataRow("namespace NUnit.Framework { public static class Assert { } }")]
    [DataRow("namespace Shop.NUnit.Framework.Internal { public class TestExecutionContext { } }")]
    public void Names_that_only_look_like_NUnit_change_nothing(string lookalike)
    {
        const string source = """
            namespace Shop.Tests;

            public sealed class CartTests
            {
                [Proposition]
                public void P() => Prop.Check(d => { if (d.Draw(Gen.Int(0, 1000)) >= 5) throw new InvalidOperationException("too high"); });
            }
            """;
        var without = Sample.Compile(source);

        var with = Sample.Compile([(Sample.DefaultPath, source), ("/repo/tests/Names.cs", lookalike)]);

        Assert.DoesNotContain("NUnit", without.GeneratedText);
        Assert.AreEqual(without.GeneratedText, with.GeneratedText);
        Assert.IsEmpty(with.Errors, string.Join("\n", with.Errors));
        with.AssertIntercepted();
        using var sample = with.Load();
        Assert.AreEqual("too high", sample.Failure().InnerException?.Message);
    }

    /// <summary>Q456: 엔진은 테스트 프레임워크에 의존하지 않는다. 사용자가 NUnit을 쓰지 않아도 엔진을 불러올 수 있다.</summary>
    [TestMethod]
    public void Engine_references_no_test_framework()
    {
        var referenced = typeof(Prop).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.IsFalse(referenced.Any(n => n.StartsWith("nunit", StringComparison.OrdinalIgnoreCase) || n.StartsWith("xunit", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("TUnit", StringComparison.OrdinalIgnoreCase) || n.Contains("TestTools", StringComparison.OrdinalIgnoreCase)), string.Join(", ", referenced));
    }

    /// <summary>테스트가 property의 실패로 실패했고, 결과가 그 실패로 시작한다. 쌓인 기록이 앞에 오면 최소 반례가 묻힌다.</summary>
    static void AssertPropertyFailure(NUnitResult result)
    {
        Assert.AreEqual("Failed", result.Outcome, result.ToString());
        Assert.StartsWith($"Proofmark.PropertyFailedException : Property {Type}.{result.Name} failed on case ", result.Message.TrimStart(), result.ToString());
        Assert.IsLessThanOrEqualTo(1, result.Assertions.Count, result.ToString());
    }

    /// <summary><see cref="Checks"/>의 버그를 찾은 실패: 반례는 [1]이고, 보이는 단언은 모두 그 반례의 것이다.</summary>
    static void AssertOnlyMinimal(NUnitResult result)
    {
        AssertPropertyFailure(result);
        Assert.Contains("Counterexample:\n  [1]\n", result.Message, result.ToString());
        Assert.AreEqual(1, Count(result.EnginePart, "But was:"), result.ToString());
        CollectionAssert.AreEquivalent((string[])["1"], ShownValues(result, ExpectedNumber()), result.ToString());
    }

    /// <summary>생성된 코드까지 컴파일한 진단에 경고나 오류가 없다.</summary>
    static void AssertNoWarnings(SampleBuild build)
    {
        List<Diagnostic> shown = [.. build.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning)];
        Assert.IsEmpty(shown, string.Join("\n", shown) + "\n" + build.GeneratedText);
    }

    static byte[] Image(SampleBuild build)
    {
        using var image = new MemoryStream();
        var emitted = build.Output.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    }

    static int Count(string text, string part) => text.Split(part).Length - 1;

    /// <summary>처음 실패(Q449)를 뺀 메시지에서 <paramref name="pattern"/>이 잡은 서로 다른 값.</summary>
    static List<string> ShownValues(NUnitResult result, Regex pattern) =>
        [.. pattern.Matches(result.WithoutFirstFailure).Select(m => m.Groups["value"].Value).Distinct(StringComparer.Ordinal)];

    [GeneratedRegex(@"Expected: (?<value>\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex ExpectedNumber();

    [GeneratedRegex(@"(?:price|left|right) (?<value>\d+)\.", RegexOptions.CultureInvariant)]
    private static partial Regex ShownPrice();

    [GeneratedRegex(@"^\s*at (?<method>Proofmark\.[^(]+)\(", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex ProofmarkFrame();

    [GeneratedRegex(@"^--\w+$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex InnerStack();

    [GeneratedRegex(@"static global::System\.Func<global::System\.Exception\?> IsolateNUnit\(\).*?^        \}", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex IsolatingMethod();

    [GeneratedRegex(@"^Replay token: (?<token>\S+)$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex ReplayToken();
}
