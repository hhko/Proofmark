using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226: stub이 돌려주는 값이 판정을 막지 않는다. 엔진 stub(제품 IL에서 만든 것, <see cref="Build.RunStubsInto"/>)이 객체나 목록 대신 null을 돌려주면 맞는 property도
/// 단언 전에 NullReferenceException으로 끝나고, 그 예외는 거부가 아니라서(#191) 증명되지 않는다. stub은 형식에 맞는 틀린 값(빈 목록, 빈 문자열, 필드가 기본값인
/// 객체)을 돌려주므로 맞는 property는 null 확인 없이 증명된다. 대신 그 틀린 값에서도 참인 property(모든 원소에만 단언하는 foreach)는 stub에서 통과해 증명되지
/// 않는다. 만들 수 없는 형식(인터페이스)은 여전히 null이고, 그 null에 던진 예외는 거부가 아니다. 값의 규칙 자체는 <see cref="EngineStubsTests"/>가 본다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class StubValueTests
{
    const string List = "Sample.StubValue.List";
    const string Object = "Sample.StubValue.Object";
    const string Text = "Sample.StubValue.Text";
    const string AsyncList = "Sample.StubValue.AsyncList";
    const string EveryElement = "Sample.StubValue.EveryElement";
    const string Interface = "Sample.StubValue.Interface";

    const string Product = """
        namespace Built;

        using System.Collections.Generic;
        using System.Linq;

        public sealed record Line(string Sku, int Quantity);

        public interface IRate
        {
            int Percent(int amount);
        }

        public sealed class Flat : IRate
        {
            public int Percent(int amount) => amount / 100;
        }

        public static class Orders
        {
            public static IReadOnlyList<int> Positive(int n) => [.. Enumerable.Range(1, n)];

            public static Line Make(string sku, int quantity) => new(sku, quantity);

            public static string Label(int a) => "#" + a;

            public static Task<List<int>> LoadAsync(int n) => Task.FromResult<List<int>>([.. Enumerable.Range(1, n)]);

            public static IRate Rate() => new Flat();
        }
        """;

    /// <summary>property마다 (ID, 본문, async인가). 본문은 null 확인 없이 제품이 돌려준 것을 바로 쓴다.</summary>
    static readonly (string Id, string Body, bool Async)[] Properties =
    [
        (List, """
            d =>
                {
                    var n = d.Draw(Gen.Int(1, 10));
                    var positive = Orders.Positive(n);
                    Assert.AreEqual(n, positive.Count);
                    Assert.AreEqual(n, positive[n - 1]);
                }
            """, false),
        (Object, """
            d =>
                {
                    var n = d.Draw(Gen.Int(1, 100));
                    var line = Orders.Make("s" + n, n);
                    Assert.AreEqual("s" + n, line.Sku);
                    Assert.AreEqual(n, line.Quantity);
                }
            """, false),
        (Text, """
            d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.IsTrue(Orders.Label(a).StartsWith('#'), "a label starts with #");
                }
            """, false),
        (AsyncList, """
            async (d, token) =>
                {
                    var n = d.Draw(Gen.Int(1, 10));
                    var loaded = await Orders.LoadAsync(n);
                    Assert.AreEqual(n, loaded.Count);
                }
            """, true),
        (EveryElement, """
            d =>
                {
                    var n = d.Draw(Gen.Int(1, 10));
                    foreach (var x in Orders.Positive(n)) Assert.IsTrue(x > 0);
                }
            """, false),
        (Interface, """
            d =>
                {
                    var amount = d.Draw(Gen.Int(100, 10_000));
                    Assert.AreEqual(amount / 100, Orders.Rate().Percent(amount));
                }
            """, false),
    ];

    static Build Compile()
    {
        var source = new StringBuilder("using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Built;\n\npublic static class Props\n{\n");
        for (var i = 0; i < Properties.Length; i++)
        {
            var (id, body, async) = Properties[i];
            source.Append("    [Proposition(Id = ").Append(SymbolDisplay.FormatLiteral(id, quote: true)).AppendLine(")]");
            source.AppendLine(async ? $"    public static async Task P{i}() => await Prop.CheckAsync({body});" : $"    public static void P{i}() => Prop.Check({body});");
        }

        source.AppendLine("}");
        return Build.FromSource([(Sample.DefaultPath, source.ToString())], [.. Properties.Select(p => p.Id)], "StubValue.Tests",
            product: [("/repo/src/Orders.cs", Product)]);
    }

    /// <summary>
    /// 구현을 돌리고 엔진 stub을 만들어 돌린 뒤 판정한다(proofmark test 한 번과 같다).
    /// <list type="bullet">
    /// <item>목록, 객체, 문자열, 목록을 담은 작업을 돌려주는 메서드의 맞는 property는 null 확인 없이 증명된다: 모든 stub을 단언으로 거부했다.</item>
    /// <item>모든 원소에만 단언하는 property는 빈 목록에서 통과하므로 증명되지 않고, 까닭은 "passed"다.</item>
    /// <item>인터페이스를 돌려주는 메서드는 stub에서 null이고, 그 null을 부른 NullReferenceException은 거부가 아니다. 까닭은 "threw"이고 예외 형식이 있다.</item>
    /// </list>
    /// </summary>
    [TestMethod]
    public void Right_properties_of_objects_and_lists_are_proven_without_null_checks()
    {
        var results = NewDirectory();
        try
        {
            using var impl = Compile();
            var outcomes = impl.RunInto(results.FullName);
            Assert.IsEmpty(outcomes.Where(o => o.Value is not null).Select(o => o.Key).ToList(), "Precondition: every property passes on the implementation.");
            var stubs = impl.RunStubsInto(results.FullName);
            Assert.IsNotEmpty(stubs, "Precondition: the product has bodies to stub.");

            var run = Report(results.FullName);

            foreach (var id in (string[])[List, Object, Text, AsyncList])
            {
                Assert.AreEqual(Proven, run.Verdict(id), $"{id}: the stub returns a wrong value of the right shape, so the assertion refutes it.\n{run.Stdout}\n{run.Stderr}");
                Assert.AreEqual((stubs.Count, stubs.Count), RejectionTests.Counts(run, id), id);
            }

            Assert.AreEqual(NotProven, run.Verdict(EveryElement), "An assertion on every element holds on an empty list.\n" + run.Stdout);
            Assert.AreEqual((0, stubs.Count), RejectionTests.Counts(run, EveryElement));
            CollectionAssert.AreEqual(stubs.Select(s => (s.Name, "passed", (string?)null)).ToArray(), RejectionTests.Reasons(run, EveryElement).ToArray(), run.Stdout);

            Assert.AreEqual(NotProven, run.Verdict(Interface), "An interface cannot be made, so the stub returns null and the call throws before an assertion.\n" + run.Stdout);
            Assert.AreEqual((0, stubs.Count), RejectionTests.Counts(run, Interface));
            CollectionAssert.AreEqual(stubs.Select(s => (s.Name, "threw", (string?)typeof(NullReferenceException).FullName)).ToArray(), RejectionTests.Reasons(run, Interface).ToArray(), run.Stdout);
            Assert.AreEqual(2, run.ExitCode, run.Stderr);
        }
        finally
        {
            Delete(results);
        }
    }
}
