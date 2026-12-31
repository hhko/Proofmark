using static Proofmark.Cli.Tests.FreshApp;
using static Proofmark.Cli.Tests.HandMade;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 엔진 stub 둘은 거부하지 못하지만 맞는 property는 scrambled(#368)를 거부해 증거를 얻는다. 넷째 묶음의 첫 부분이다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunScrambledProofTests
{
    const string Product = """
        using System.Collections.Generic;
        using System.Linq;

        namespace Yard;

        public sealed class Stock(int count)
        {
            public int Count { get; private set; } = count;

            public bool TryTake(int n)
            {
                if (n < 0 || n > Count) return false;
                Count -= n;
                return true;
            }
        }

        public static class Work
        {
            public static int Sum(List<int> items) => items.Sum();
            public static int Sum(int[] items) => items.Sum();
        }
        """;

    static readonly Dictionary<string, string> Bodies = new(StringComparer.Ordinal)
    {
        // 상태를 바꾸는 메서드인데 상태를 그대로 두면 수량이 처음 그대로라 통과한다. 제품은 필드가 아니라 자동 속성에 쓴다.
        ["taking never leaves a negative count"] = "var stock = new Yard.Stock(x); foreach (var n in items) { _ = stock.TryTake(n); Assert.IsGreaterThanOrEqualTo(0, stock.Count); }",
        // 목록과 배열까지 차례 없이 셈하면 통과한다.
        ["the order of a list does not matter"] = "Assert.AreEqual(Yard.Work.Sum(items), Yard.Work.Sum(Enumerable.Reverse(items).ToList()));",
        ["the order of an array does not matter"] = "int[] one = [.. items], two = [.. Enumerable.Reverse(items)]; Assert.AreEqual(Yard.Work.Sum(one), Yard.Work.Sum(two));",
    };

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, CodeOf(Bodies.Select(static b => (b.Key, $"{Mark} public void P() => Prop.Check(d => {{ var x = d.Draw(Gen.Int(1, 100)); var items = d.Draw(Gen.List(Gen.Int(-50, 50), 0, 12)); {b.Value} }});"))),
        added: new AddedAssembly("Yard", TestApps.Compile("Yard", Product), IsProduct: true)));

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    [ClassCleanup]
    public static void Delete_the_app()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> Names => Bodies.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void A_right_property_that_blank_answers_satisfy_rejects_scrambled(string id)
    {
        var verdicts = Verdicts.Value;

        AssertVerdict(verdicts, id, Expected.Both(Unrejected.Passed));
        var more = verdicts.Single(v => v.Id == id).More;
        Assert.HasCount(1, more, Shown(verdicts));
        Assert.AreEqual(Scrambled, more[0].Stub);
        Assert.IsTrue(more[0].IsRejected, $"{more[0].Why} ({more[0].Text})");
    }
}
