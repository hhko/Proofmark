using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// NUnit 프로젝트의 판정(#130). EnterMultipleScope가 property를 감싸면 NUnit의 단언은 던지지 않고 적기만 하므로, 엔진이 그 실패를 보지 못하면
/// 테스트는 실패인데 판정은 통과(증명 아님)가 된다. 진짜 NUnit 실행기로 돌린 결과 폴더를 CLI로 판정한다(<see cref="NUnitSample"/>).
/// 반대로 본문 밖에서 적힌 실패는 property의 것이 아니므로 판정에 섞이지 않는다. 테스트 결과의 모양은 엔진 테스트의 NUnitTests가 본다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class NUnitVerdictTests
{
    const string Usings = """
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading;
        using NUnit.Framework;

        namespace Shop.Tests;

        """;

    /// <summary>제품 어셈블리의 stub과 구현. 테스트 어셈블리 밖에 있어 바꿔도 본문 해시가 같다.</summary>
    const string ProductStub = "namespace Shop;\n\npublic static class Cart { public static int Add(int a, int b) => 0; }\n";

    const string ProductImpl = "namespace Shop;\n\npublic static class Cart { public static int Add(int a, int b) => a + b; }\n";

    /// <summary>합의 property 하나씩을 범위의 자리와 진입점을 바꿔 담은 프로젝트.</summary>
    const string Project = Usings + """
        public sealed class CartTests
        {
            static void Adds(Drawer d)
            {
                var a = d.Draw(Gen.Int(1, 100));
                Assert.That(Shop.Cart.Add(a, 1), Is.EqualTo(a + 1));
            }

            [Test, Proposition]
            public void No_scope() => Prop.Check(d => Adds(d));

            [Test, Proposition]
            public void Scope_around()
            {
                using var scope = Assert.EnterMultipleScope();
                Prop.Check(d => Adds(d));
            }

            [Test, Proposition]
            public void Scope_in_the_body() => Prop.Check(d =>
            {
                using var scope = Assert.EnterMultipleScope();
                Adds(d);
            });

            [Test, Proposition]
            public void Scope_around_and_in_the_body()
            {
                using var around = Assert.EnterMultipleScope();
                Prop.Check(d =>
                {
                    using var scope = Assert.EnterMultipleScope();
                    Adds(d);
                });
            }

            [Test, Proposition]
            public void Swallowed_in_the_body() => Prop.Check(d =>
            {
                try { Adds(d); }
                catch (AssertionException) { }
            });

            [Test, Proposition]
            public async Task Async_swallowed_in_the_body() => await Prop.CheckAsync(async (d, _) =>
            {
                await Task.Yield();
                try { Adds(d); }
                catch (AssertionException) { }
            });

            [Test, Proposition]
            public void Scope_left_open_in_the_body() => Prop.Check(d =>
            {
                Assert.EnterMultipleScope();
                Adds(d);
            });

            [Test, Proposition]
            public async Task Async_scope_around()
            {
                using var scope = Assert.EnterMultipleScope();
                await Prop.CheckAsync(async (d, _) =>
                {
                    await Task.Yield();
                    Adds(d);
                });
            }

            [Test, Proposition]
            public async Task Async_scope_around_on_another_thread()
            {
                using var scope = Assert.EnterMultipleScope();
                await Prop.CheckAsync(async (d, _) => await Task.Run(() => Adds(d)).ConfigureAwait(false));
            }

            [Test, Proposition]
            public void Failure_before_in_the_scope()
            {
                using var scope = Assert.EnterMultipleScope();
                Assert.That("one", Is.EqualTo("two"), "ordinary before");
                Prop.Check(d => Adds(d));
            }
        }
        """;

    static readonly string[] Members =
    [
        "No_scope", "Scope_around", "Scope_in_the_body", "Scope_around_and_in_the_body", "Async_scope_around", "Async_scope_around_on_another_thread",
        "Failure_before_in_the_scope", "Swallowed_in_the_body", "Async_swallowed_in_the_body", "Scope_left_open_in_the_body",
    ];

    /// <summary>
    /// red에서 green까지: stub에서는 범위가 어디에 있든 최소 반례로 실패하고 red가 남으며, 구현에서는 모두 증명된다. 범위가 property 앞에서
    /// 이미 실패를 적은 테스트는 구현에서도 테스트로는 실패지만, property 자신은 통과했으므로 판정은 증명됨이다. 본문이 잡아 삼키거나 닫지 않은
    /// 범위에 남긴 실패도 실패다. NUnit이 그런 테스트를 실패로 보므로, 기록을 떼어 놓다가 버리면 거짓 초록이 된다.
    /// </summary>
    [TestMethod]
    public void Bug_is_failed_and_recorded_wherever_the_scope_is_and_the_fix_is_proven() => WithRepository((results, project) =>
    {
        using (var red = NUnitSample.Load(Project, product: ProductStub))
        {
            RunInto(red, results);
            var run = Report(results.FullName, project.FullName, Record);

            List<string> wrong = [.. Members.Where(m => run.Verdict(Id(m)) != "failed").Select(m => $"{m}: {run.Verdict(Id(m))}")];
            Assert.IsEmpty(wrong, $"A bug was not failed: {string.Join(", ", wrong)}\n{run.Stdout}");
            foreach (var member in Members)
            {
                var entry = run.Entry(Id(member));
                Assert.AreEqual("1", entry.GetProperty("counterexample")[0].GetString(), entry.ToString());
                StringAssert.StartsWith(entry.GetProperty("exception").GetString(), "NUnit.Framework.", entry.ToString());
            }

            Assert.AreEqual(1, run.ExitCode, run.Stdout);
            CollectionAssert.AreEquivalent(Members.Select(Id).ToList(), Records(project).Keys.ToList(), "An NUnit assertion that refuted the property was not recorded as red.");
        }

        using var green = NUnitSample.Load(Project, product: ProductImpl);
        var outcomes = RunInto(green, results);
        var greenRun = Report(results.FullName, project.FullName);

        Assert.AreEqual("Failed", outcomes["Failure_before_in_the_scope"].Outcome, outcomes["Failure_before_in_the_scope"].ToString());
        foreach (var member in Members) Assert.AreEqual(Proven, greenRun.Verdict(Id(member)), $"{member}\n{outcomes[member]}\n{greenRun.Stdout}");
        Assert.AreEqual(0, greenRun.ExitCode, greenRun.Stdout);
    });

    /// <summary>
    /// 다시 실패하지 않은 NUnit 단언(Q484)은 범위가 어디에 있든 실패로 남지만 red가 아니다. 범위가 감싸면 NUnit은 던지지 않고 적기만 하므로, 반복이
    /// 적힌 실패까지 보아야 늘 실패하는 property(<see cref="Bug_is_failed_and_recorded_wherever_the_scope_is_and_the_fix_is_proven"/>)와 갈린다.
    /// </summary>
    [TestMethod]
    public void Failure_that_does_not_repeat_is_failed_but_not_recorded_wherever_the_scope_is() => WithRepository((results, project) =>
    {
        string[] members = ["No_scope", "Scope_around", "Scope_in_the_body", "Swallowed_in_the_body", "Async_scope_around"];
        using var sample = NUnitSample.Load(Usings + """
            public sealed class CartTests
            {
                [Test, Proposition]
                public void No_scope()
                {
                    var calls = 0;
                    Prop.Check(d => Assert.That(++calls, Is.GreaterThan(1)));
                }

                [Test, Proposition]
                public void Scope_around()
                {
                    var calls = 0;
                    using var scope = Assert.EnterMultipleScope();
                    Prop.Check(d => Assert.That(++calls, Is.GreaterThan(1)));
                }

                [Test, Proposition]
                public void Scope_in_the_body()
                {
                    var calls = 0;
                    Prop.Check(d =>
                    {
                        using var scope = Assert.EnterMultipleScope();
                        Assert.That(++calls, Is.GreaterThan(1));
                    });
                }

                [Test, Proposition]
                public void Swallowed_in_the_body()
                {
                    var calls = 0;
                    Prop.Check(d =>
                    {
                        try { Assert.That(++calls, Is.GreaterThan(1)); }
                        catch (AssertionException) { }
                    });
                }

                [Test, Proposition]
                public async Task Async_scope_around()
                {
                    var calls = 0;
                    using var scope = Assert.EnterMultipleScope();
                    await Prop.CheckAsync(async (d, _) =>
                    {
                        await Task.Yield();
                        Assert.That(++calls, Is.GreaterThan(1));
                    });
                }
            }
            """);

        var outcomes = RunInto(sample, results);
        var run = Report(results.FullName, project.FullName, Record);

        Assert.AreEqual(1, run.ExitCode, run.Stdout);
        List<string> wrong = [];
        foreach (var member in members)
        {
            if (outcomes[member].Outcome != "Failed") wrong.Add($"{member}: the test is {outcomes[member].Outcome}");
            if (run.Verdict(Id(member)) != "failed") wrong.Add($"{member}: verdict {run.Verdict(Id(member))}");
            if (!run.Entry(Id(member)).TryGetProperty("reproduced", out var reproduced) || reproduced.GetBoolean()) wrong.Add($"{member}: not marked \"reproduced\": false");
        }

        wrong.AddRange(Records(project).Keys.Select(id => $"{id}: recorded as red"));
        Assert.IsEmpty(wrong, $"{string.Join("\n", wrong)}\n{run.Stdout}");
    });

    /// <summary>
    /// 한 테스트가 property 둘을 한 범위 안에서 동시에 돌린다. 둘은 NUnit의 테스트 문맥 하나를 함께 쓰지만, 버그가 있는 property만 실패다.
    /// 사례마다 쉬어 두 실행이 실제로 겹치게 한다.
    /// </summary>
    [TestMethod]
    public void Properties_running_at_once_in_one_test_get_their_own_verdicts() => WithRepository((results, _) =>
    {
        using var sample = NUnitSample.Load(Usings + """
            public sealed class CartTests
            {
                [Test]
                public async Task Both()
                {
                    using var scope = Assert.EnterMultipleScope();
                    await Task.WhenAll(Task.Run(Fails), Passes(), Task.Run(Fails_sync), Task.Run(Passes_sync));
                }

                [Proposition]
                public async Task Fails() => await Prop.CheckAsync(async (d, _) =>
                {
                    await Task.Delay(1).ConfigureAwait(false);
                    Assert.That(d.Draw(Gen.Int(0, 1000)), Is.LessThan(5));
                    await Task.Yield();
                });

                [Proposition]
                public async Task Passes() => await Prop.CheckAsync(async (d, _) =>
                {
                    await Task.Delay(1).ConfigureAwait(false);
                    Assert.That(d.Draw(Gen.Int(0, 1000)), Is.LessThan(1001));
                    await Task.Yield();
                });

                [Proposition]
                public void Fails_sync() => Prop.Check(d =>
                {
                    Thread.Sleep(1);
                    Assert.That(d.Draw(Gen.Int(0, 1000)), Is.LessThan(7));
                });

                [Proposition]
                public void Passes_sync() => Prop.Check(d =>
                {
                    Thread.Sleep(1);
                    Assert.That(d.Draw(Gen.Int(0, 1000)), Is.LessThan(1001));
                });
            }
            """);

        var outcomes = RunInto(sample, results);
        var run = Report(results.FullName);

        Assert.AreEqual("Failed", outcomes["Both"].Outcome, outcomes["Both"].ToString());
        Assert.AreEqual("failed", run.Verdict(Id("Fails")), run.Stdout);
        Assert.AreEqual("failed", run.Verdict(Id("Fails_sync")), run.Stdout);
        Assert.AreEqual("5", run.Entry(Id("Fails")).GetProperty("counterexample")[0].GetString(), run.Stdout);
        Assert.AreEqual("7", run.Entry(Id("Fails_sync")).GetProperty("counterexample")[0].GetString(), run.Stdout);
        Assert.AreEqual(NotProven, run.Verdict(Id("Passes")), run.Stdout);
        Assert.AreEqual(NotProven, run.Verdict(Id("Passes_sync")), run.Stdout);
    });

    /// <summary>
    /// 본문 밖의 NUnit 기록은 판정을 바꾸지 않는다: 범위에 이미 적힌 실패와 경고가 있어도 통과한 property는 실패가 아니고, 취소는 취소다.
    /// </summary>
    [TestMethod]
    public void NUnit_records_outside_the_body_do_not_change_the_verdict() => WithRepository((results, _) =>
    {
        using var sample = NUnitSample.Load(Usings + """
            public sealed class CartTests
            {
                [Test, Proposition]
                public void Failure_before()
                {
                    using var scope = Assert.EnterMultipleScope();
                    Assert.That(1, Is.EqualTo(2), "ordinary before");
                    Assert.Warn("ordinary warning");
                    Prop.Check(d => Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10)));
                }

                [Test, Proposition]
                public async Task Async_failure_before()
                {
                    using var scope = Assert.EnterMultipleScope();
                    Assert.That(1, Is.EqualTo(2), "ordinary before");
                    await Prop.CheckAsync(async (d, _) =>
                    {
                        await Task.Yield();
                        Assert.That(d.Draw(Gen.Int(0, 9)), Is.LessThan(10));
                    });
                }

                [Test, Proposition]
                public async Task Cancelled()
                {
                    using var source = new CancellationTokenSource();
                    using var scope = Assert.EnterMultipleScope();
                    Assert.That(1, Is.EqualTo(2), "ordinary before");
                    var cases = 0;
                    await Prop.CheckAsync(async (d, _) =>
                    {
                        d.Draw(Gen.Int(0, 9));
                        await Task.Yield();
                        if (++cases == 3) source.Cancel();
                    }, cancellationToken: source.Token);
                }
            }
            """);

        var outcomes = RunInto(sample, results);
        var run = Report(results.FullName);

        foreach (var outcome in outcomes.Values) Assert.AreEqual("Failed", outcome.Outcome, outcome.ToString());
        Assert.AreEqual(NotProven, run.Verdict(Id("Failure_before")), run.Stdout);
        Assert.AreEqual(NotProven, run.Verdict(Id("Async_failure_before")), run.Stdout);
        Assert.AreEqual("cancelled", run.Verdict(Id("Cancelled")), run.Stdout);
    });

    static string Id(string member) => "Shop.Tests.CartTests." + member;

    /// <summary>샘플의 NUnit 테스트를 모두 돌리고 결과 파일을 <paramref name="results"/>에 쓴다.</summary>
    static IReadOnlyDictionary<string, NUnitResult> RunInto(NUnitSample sample, DirectoryInfo results)
    {
        IReadOnlyDictionary<string, NUnitResult>? outcomes = null;
        InSession(results.FullName, () => WithVariable(ResultsVariable, results.FullName, () => outcomes = sample.Run()));
        return outcomes!;
    }
}
