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
        using System;
        using System.Collections.Generic;
        using System.Linq;

        namespace Yard;

        public sealed record Item(string Name, int Price);

        public static class Work
        {
            public static int Sum(List<int> items) => items.Sum();
            public static int Sum(int[] items) => items.Sum();
            public static int Sum(ReadOnlyMemory<int> items) => items.ToArray().Sum();
            public static int Largest(IEnumerable<int> items) => items.DefaultIfEmpty().Max();
            public static int Total(List<Item> items) => items.Sum(one => one.Price);
            public static List<Item> ByPrice(List<Item> items) => [.. items.OrderBy(one => one.Price)];
            public static void Sort(List<Item> items) => items.Sort((a, b) => a.Price.CompareTo(b.Price));
            public static void Sort(Item[] items) => Array.Sort(items, (a, b) => a.Price.CompareTo(b.Price));
        }
        """;

    static readonly Dictionary<string, string> Bodies = new(StringComparer.Ordinal)
    {
        // 목록과 배열까지 차례 없이 셈하면 통과한다.
        ["the order of a list does not matter"] = "Assert.AreEqual(Yard.Work.Sum(items), Yard.Work.Sum(Enumerable.Reverse(items).ToList()));",
        ["the order of an array does not matter"] = "int[] one = [.. items], two = [.. Enumerable.Reverse(items)]; Assert.AreEqual(Yard.Work.Sum(one), Yard.Work.Sum(two));",
        // 조각과 yield의 열거를 읽을 수 없는 것으로 치면 답이 비어 아래 둘이 증명을 잃는다.
        ["the order of a slice does not matter"] = "int[] one = [.. items], two = [.. Enumerable.Reverse(items)]; Assert.AreEqual(Yard.Work.Sum(one.AsMemory()), Yard.Work.Sum(two.AsMemory()));",
        ["the order of a sequence does not matter"] = "static IEnumerable<int> Each(List<int> all) { foreach (var one in all) yield return one; } Assert.AreEqual(Yard.Work.Largest(Each(items)), Yard.Work.Largest(Each([.. Enumerable.Reverse(items)])));",
        // ---- 제품의 객체가 든 목록. 객체를 새로 만들지 않고 받은 것 가운데서 고른다 ----
        ["the order of a list of objects does not matter"] = Things + "Assert.AreEqual(Yard.Work.Total(all), Yard.Work.Total(Enumerable.Reverse(all).ToList()));",
        ["returned list of objects, ascending"] = Things + "var sorted = Yard.Work.ByPrice(all); for (var i = 1; i < sorted.Count; i++) Assert.IsLessThanOrEqualTo(sorted[i].Price, sorted[i - 1].Price);",
        // 받은 것의 차례만 섞으면 아래 둘이 증명을 잃는다.
        ["list of objects in place, same elements"] = Things + "List<Yard.Item> before = [.. all]; Yard.Work.Sort(all); CollectionAssert.AreEquivalent(before, all);",
        ["array of objects in place, same elements"] = Things + "Yard.Item[] sorted = [.. all]; Yard.Work.Sort(sorted); CollectionAssert.AreEquivalent(all, sorted);",
    };

    const string Things = "var all = items.Select((price, at) => new Yard.Item(\"item\" + at, price)).ToList(); ";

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
