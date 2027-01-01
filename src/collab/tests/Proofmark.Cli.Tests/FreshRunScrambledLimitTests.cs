using static Proofmark.Cli.Tests.FreshApp;
using static Proofmark.Cli.Tests.HandMade;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 맞는 property이지만 scrambled(#368)로도 증명하지 않는 모양. 제품의 형식을 새로 만들거나 제품 객체의 안을 바꿔야만 거부되는데, 그렇게 하면 어느 본문도 만들 수 없는 값을 보게 된다(<see cref="FreshRunScrambledAttackTests"/>).
/// 여기서는 그 메서드가 빈 답을 내거나 아무것도 바꾸지 않아 통과했다는 까닭이 남는 것까지 본다. 나중에 안전하게 증명하게 되면 그 줄을 <see cref="FreshRunScrambledProofTests"/>로 옮긴다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunScrambledLimitTests
{
    const string Product = """
        using System;
        using System.Collections.Generic;
        using System.Linq;

        namespace Limits;

        public sealed record Percent
        {
            public Percent(int value)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 100);
                Value = value;
            }

            public int Value { get; }
        }

        public sealed record Span
        {
            public Span(int from, int to)
            {
                if (from > to) throw new ArgumentException("from");
                (From, To) = (from, to);
            }

            public int From { get; }

            public int To { get; }
        }

        /// <summary>만들 때마다 번호가 새로 붙는다.</summary>
        public sealed class Ticket(int price)
        {
            public Guid Id { get; } = Guid.NewGuid();

            public int Price { get; } = price;
        }

        public sealed class Sheet
        {
            public string Title { get; set; } = "";
        }

        public sealed class Stock(int count)
        {
            public int Count { get; private set; } = count;

            public bool TryTake(int n)
            {
                if (n < 0 || n > Count) return false;
                Count -= n;
                return true;
            }

            public void Reserve(int n)
            {
                if (n >= 0 && n <= Count) Count -= n;
            }
        }

        public static class Work
        {
            public static int Sum(List<int> items) => items.Sum();
            public static Percent Half(Percent one) => new(one.Value / 2);
            public static Span Shrink(Span one) => new(one.From + 1, one.To - 1);
            public static Ticket Cut(Ticket ticket) => new(ticket.Price / 2);
            public static void Look(Sheet sheet) => _ = sheet.Title;
            public static void Look(HashSet<int> items) => _ = items.Count;
        }
        """;

    static readonly Dictionary<string, string> Bodies = new(StringComparer.Ordinal)
    {
        // ---- 제품의 형식을 돌려준다 ----
        ["half is no more than the whole"] = "Assert.IsLessThanOrEqualTo(x, Limits.Work.Half(new(x)).Value);",
        ["a smaller span stays inside"] = "var less = Limits.Work.Shrink(new(-x, x)); Assert.IsTrue(less.From >= -x && less.To <= x);",
        ["a cut ticket costs no more"] = "Assert.IsLessThanOrEqualTo(x, Limits.Work.Cut(new(x)).Price);",
        // ---- 제품 객체의 상태를 바꾼다. Sum은 빈 값이 아닌 답을 내는 메서드가 하나는 있게 한다 ----
        ["looking at a sheet keeps its title"] = "var sheet = new Limits.Sheet { Title = \"a\" }; Limits.Work.Look(sheet); _ = Limits.Work.Sum([x]); Assert.AreEqual(\"a\", sheet.Title);",
        ["taking never leaves a negative count"] = "var stock = new Limits.Stock(x); foreach (var n in items) { _ = stock.TryTake(n); Assert.IsGreaterThanOrEqualTo(0, stock.Count); }",
        ["reserving never leaves a negative count"] = "var stock = new Limits.Stock(x); _ = Limits.Work.Sum([x]); foreach (var n in items) { stock.Reserve(n); Assert.IsGreaterThanOrEqualTo(0, stock.Count); }",
        // ---- 배열과 목록이 아닌 모음을 바꾼다 ----
        ["looking at a set keeps its items"] = "HashSet<int> one = [.. items], before = [.. items]; Limits.Work.Look(one); _ = Limits.Work.Sum([x]); Assert.IsTrue(before.SetEquals(one));",
    };

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, CodeOf(Bodies.Select(static b => (b.Key, $"{Mark} public void P() => Prop.Check(d => {{ var x = d.Draw(Gen.Int(1, 100)); var items = d.Draw(Gen.List(Gen.Int(-50, 50), 0, 12)); {b.Value} }});"))),
        added: new AddedAssembly("Limits", TestApps.Compile("Limits", Product), IsProduct: true)));

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    [ClassCleanup]
    public static void Delete_the_app()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> Names => Bodies.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void A_right_property_that_only_an_impossible_value_breaks_is_not_proven_and_says_why(string id)
    {
        var verdicts = Verdicts.Value;

        AssertVerdict(verdicts, id, Expected.Both(Unrejected.Passed));
        var more = verdicts.Single(v => v.Id == id).More.Single();
        Assert.AreEqual(Scrambled, more.Stub);
        Assert.IsTrue(more.WrongCodeRan, more.Text);
        Assert.AreEqual(Unrejected.Passed, more.Why, more.Text);
    }
}
