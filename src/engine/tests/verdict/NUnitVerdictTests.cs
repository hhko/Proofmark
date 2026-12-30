using Microsoft.CodeAnalysis;
using Proofmark.Cli;
using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// NUnit 프로젝트의 판정(#130). EnterMultipleScope가 property를 감싸면 NUnit의 단언은 던지지 않고 적기만 하므로, 엔진이 그 실패를 보지 못하면
/// 테스트는 실패인데 판정은 통과(증명 아님)가 된다. 진짜 NUnit 실행기로 돌린 결과 폴더를 CLI로 판정한다(<see cref="NUnitSample"/>).
/// 반대로 본문 밖에서 적힌 실패는 property의 것이 아니므로 판정에 섞이지 않는다. 테스트 결과의 모양은 엔진 테스트의 NUnitTests가 본다.
/// #226: stub 실행에서도 범위가 어디에 있든 NUnit 단언의 실패는 거부로 세이고, 다시 실패하지 않은 실패는 세이지 않는다. stub 실행은 테스트 어셈블리를
/// 한 번 결정적으로 컴파일해(<see cref="TestsOf"/>) 제품만 바꿔 다시 싣는다.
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

    /// <summary>제품 어셈블리의 사람 stub(default, negative)과 구현. 테스트 어셈블리 밖에 있어 테스트 빌드를 그대로 두고 바꿔 넣을 수 있다.</summary>
    const string ProductStub = "namespace Shop;\n\npublic static class Cart { public static int Add(int a, int b) => 0; }\n";

    const string ProductMinus = "namespace Shop;\n\npublic static class Cart { public static int Add(int a, int b) => -1; }\n";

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
    /// 버그는 범위가 어디에 있든 최소 반례로 실패한다. 본문이 잡아 삼키거나 닫지 않은 범위에 남긴 실패도 실패다. NUnit이 그런 테스트를 실패로 보므로,
    /// 기록을 떼어 놓다가 버리면 거짓 초록이 된다.
    /// </summary>
    [TestMethod]
    [DataRow(NUnitSample.Current)]
    [DataRow(NUnitSample.Previous)]
    public void Bug_is_failed_wherever_the_scope_is(string version) => WithRepository((results, _) =>
    {
        using var bug = NUnitSample.Load(Project, version, ProductStub);
        RunInto(bug, results);
        var run = Report(results.FullName);

        List<string> wrong = [.. Members.Where(m => run.Verdict(Id(m)) != "failed").Select(m => $"{m}: {run.Verdict(Id(m))}")];
        Assert.IsEmpty(wrong, $"A bug was not failed: {string.Join(", ", wrong)}\n{run.Stdout}");
        foreach (var member in Members)
        {
            var entry = run.Entry(Id(member));
            Assert.AreEqual("1", entry.GetProperty("counterexample")[0].GetString(), entry.ToString());
            StringAssert.StartsWith(entry.GetProperty("exception").GetString(), "NUnit.Framework.", entry.ToString());
        }

        Assert.AreEqual(1, run.ExitCode, run.Stdout);
    });

    /// <summary>
    /// 구현에서 통과하고, 같은 테스트 빌드에 stub 제품을 실은 stub 실행에서 범위가 어디에 있든 NUnit 단언이 실패하면 stub을 거부한 것이고 증명됨이다.
    /// 범위가 property 앞에서 이미 실패를 적은 테스트는 구현에서도 테스트로는 실패지만, property 자신은 통과했으므로 판정은 증명됨이다. 본문이 잡아
    /// 삼키거나 닫지 않은 범위에 남긴 stub의 실패도 거부다.
    /// </summary>
    [TestMethod]
    [DataRow(NUnitSample.Current)]
    [DataRow(NUnitSample.Previous)]
    public void Stubs_are_rejected_wherever_the_scope_is_and_the_fix_is_proven(string version) => WithRepository((results, _) =>
    {
        var impl = Shop(ProductImpl);
        var tests = TestsOf(Project, impl, version);
        IReadOnlyDictionary<string, NUnitResult> outcomes;
        using (var sample = NUnitSample.Load(tests, version, impl))
        {
            outcomes = RunInto(sample, results);
            Declare(results, sample, "default", "negative");
        }

        var onStub = RunStub(tests, "default", Shop(ProductStub), results, version);
        RunStub(tests, "negative", Shop(ProductMinus), results, version);
        var run = Report(results.FullName);

        Assert.AreEqual("Failed", outcomes["Failure_before_in_the_scope"].Outcome, outcomes["Failure_before_in_the_scope"].ToString());
        foreach (var member in Members) Assert.AreEqual("Failed", onStub[member].Outcome, $"Precondition: the stub fails {member}.\n{onStub[member]}");
        List<string> wrong = [];
        foreach (var member in Members)
        {
            if (run.Verdict(Id(member)) != Proven) wrong.Add($"{member}: verdict {run.Verdict(Id(member))}\n{outcomes[member]}");
            else if (run.StubsOf(Id(member)) != (2, 2)) wrong.Add($"{member}: stubs {run.StubsOf(Id(member))}");
        }

        Assert.IsEmpty(wrong, $"{string.Join("\n", wrong)}\n{run.Stdout}");
        Assert.AreEqual(0, run.ExitCode, run.Stdout);
    });

    /// <summary>다시 실패하지 않는 단언을 범위의 자리마다 담은 프로젝트. 부른 횟수가 2부터 통과한다.</summary>
    const string NotRepeating = Usings + """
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
        """;

    static readonly string[] NotRepeatingMembers = ["No_scope", "Scope_around", "Scope_in_the_body", "Swallowed_in_the_body", "Async_scope_around"];

    /// <summary>
    /// 다시 실패하지 않은 NUnit 단언(Q484)은 범위가 어디에 있든 실패로 남고 "reproduced": false로 표시된다. 범위가 감싸면 NUnit은 던지지 않고 적기만
    /// 하므로, 반복이 적힌 실패까지 보아야 늘 실패하는 property(<see cref="Bug_is_failed_wherever_the_scope_is"/>)와 갈린다.
    /// </summary>
    [TestMethod]
    [DataRow(NUnitSample.Current)]
    [DataRow(NUnitSample.Previous)]
    public void Failure_that_does_not_repeat_is_failed_and_marked_wherever_the_scope_is(string version) => WithRepository((results, _) =>
    {
        using var sample = NUnitSample.Load(NotRepeating, version);

        var outcomes = RunInto(sample, results);
        var run = Report(results.FullName);

        Assert.AreEqual(1, run.ExitCode, run.Stdout);
        List<string> wrong = [];
        foreach (var member in NotRepeatingMembers)
        {
            if (outcomes[member].Outcome != "Failed") wrong.Add($"{member}: the test is {outcomes[member].Outcome}");
            if (run.Verdict(Id(member)) != "failed") wrong.Add($"{member}: verdict {run.Verdict(Id(member))}");
            if (!run.Entry(Id(member)).TryGetProperty("reproduced", out var reproduced) || reproduced.GetBoolean()) wrong.Add($"{member}: not marked \"reproduced\": false");
        }

        Assert.IsEmpty(wrong, $"{string.Join("\n", wrong)}\n{run.Stdout}");
    });

    /// <summary>
    /// stub 실행에서 다시 실패하지 않은 NUnit 단언은 범위가 어디에 있든 stub을 거부한 것이 아니다. 구현에서는 단언이 늘 참이고, stub에서는 처음
    /// 한 번만 거짓이다. 그래서 구현의 통과는 증명 아님이고, 리포트는 거부하지 못한 stub으로 default를 든다.
    /// </summary>
    [TestMethod]
    [DataRow(NUnitSample.Current)]
    [DataRow(NUnitSample.Previous)]
    public void Stub_failure_that_does_not_repeat_rejects_no_stub_wherever_the_scope_is(string version) => WithRepository((results, _) =>
    {
        var source = NotRepeating.Replace("Assert.That(++calls, Is.GreaterThan(1))", "Assert.That(Shop.Cart.Add(1, 1) == 2 || ++calls > 1, Is.True)", StringComparison.Ordinal);
        var impl = Shop(ProductImpl);
        var tests = TestsOf(source, impl, version);
        IReadOnlyDictionary<string, NUnitResult> outcomes;
        using (var sample = NUnitSample.Load(tests, version, impl))
        {
            outcomes = RunInto(sample, results);
            Declare(results, sample, "default");
        }

        var onStub = RunStub(tests, "default", Shop(ProductStub), results, version);
        var run = Report(results.FullName);

        List<string> wrong = [];
        foreach (var member in NotRepeatingMembers)
        {
            if (outcomes[member].Outcome != "Passed") wrong.Add($"Precondition: {member} passes on the implementation: {outcomes[member]}");
            if (onStub[member].Outcome != "Failed") wrong.Add($"Precondition: the stub fails {member}: {onStub[member]}");
            if (run.Verdict(Id(member)) != NotProven) wrong.Add($"{member}: verdict {run.Verdict(Id(member))}");
            else if (run.StubsOf(Id(member)) != (0, 1)) wrong.Add($"{member}: stubs {run.StubsOf(Id(member))}");
            else if (!run.NotRejectedOf(Id(member)).Select(n => n.Stub).SequenceEqual(["default"])) wrong.Add($"{member}: notRejected {string.Join(", ", run.NotRejectedOf(Id(member)))}");
        }

        Assert.IsEmpty(wrong, $"{string.Join("\n", wrong)}\n{run.Stdout}");
        Assert.AreEqual(2, run.ExitCode, run.Stdout);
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

    /// <summary>제품 어셈블리 Shop의 바이트.</summary>
    static byte[] Shop(string product)
    {
        var build = Sample.Compile(product, "/repo/src/Product.cs", "Shop");
        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        using var image = new MemoryStream();
        var emitted = build.Output.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    }

    /// <summary>
    /// 제품 <paramref name="product"/>를 참조하는 테스트 어셈블리. 결정적으로 내보내므로 여러 번 불러와도 같은 바이트, 같은 MVID다. 그래서 다른 제품을 실어
    /// 불러온 것이 같은 빌드의 stub 실행이 된다.
    /// </summary>
    static SampleBuild TestsOf(string source, byte[] product, string version)
    {
        var build = Sample.Compile([(Sample.DefaultPath, source)], references: [NUnitSample.Reference(version), MetadataReference.CreateFromImage(product)]);
        return build with { Output = build.Output.WithOptions(build.Output.Options.WithDeterministic(true)) };
    }

    /// <summary>이 결과 폴더의 지금 세션에 샘플의 빌드가 거부해야 할 stub 이름들을 적는다(<see cref="HarnessEntry.DeclareStubs"/>).</summary>
    static void Declare(DirectoryInfo results, NUnitSample sample, params string[] stubs) =>
        InSession(results.FullName, () => HarnessEntry.DeclareStubs(results.FullName, Environment.GetEnvironmentVariable(SessionVariable) ?? Harness.Session,
            sample.Loaded.Assembly.ManifestModule.ModuleVersionId, stubs));

    /// <summary>stub 실행 하나(<see cref="Harness.OnStub"/>): 같은 테스트 빌드에 stub 제품을 싣고 PROOFMARK_STUB을 <paramref name="stub"/>으로 둔 채 모든 테스트를 돌린다.</summary>
    static IReadOnlyDictionary<string, NUnitResult> RunStub(SampleBuild tests, string stub, byte[] product, DirectoryInfo results, string version)
    {
        IReadOnlyDictionary<string, NUnitResult>? outcomes = null;
        OnStub(stub, () =>
        {
            using var sample = NUnitSample.Load(tests, version, product);
            outcomes = RunInto(sample, results);
        });
        return outcomes!;
    }

    /// <summary>샘플의 NUnit 테스트를 모두 돌리고 결과 파일을 <paramref name="results"/>에 쓴다.</summary>
    static IReadOnlyDictionary<string, NUnitResult> RunInto(NUnitSample sample, DirectoryInfo results)
    {
        IReadOnlyDictionary<string, NUnitResult>? outcomes = null;
        InSession(results.FullName, () => WithVariable(ResultsVariable, results.FullName, () => outcomes = sample.Run()));
        return outcomes!;
    }
}
