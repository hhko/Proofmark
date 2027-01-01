using static Proofmark.Cli.Tests.FreshApp;
using static Proofmark.Cli.Tests.HandMade;

namespace Proofmark.Cli.Tests;

/// <summary>
/// scrambled(#368)가 수와 글과 모음 말고도 만드는 .NET의 값. 누구나 만들 수 있는 값이라 거부가 정당하고, 만들지 않으면 흔한 맞는 property가 증명을 잃는다. 안의 형식을 만들 수 없을 때는 <see cref="FreshRunScrambledAttackTests"/>가 본다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunScrambledMadeTests
{
    const string Product = """
        using System;
        using System.Collections.Generic;
        using System.Collections.Immutable;
        using System.Linq;
        using System.Threading.Tasks;

        namespace Made;

        public static class Work
        {
            public static (int Min, int Max) Range(List<int> items) => items.Count == 0 ? (0, 0) : (items.Min(), items.Max());
            public static List<(int Value, int Count)> Groups(List<int> items) => [.. items.GroupBy(one => one).Select(g => (g.Key, g.Count()))];
            public static TimeSpan Pause(int attempt) => TimeSpan.FromSeconds(Math.Min(60, attempt));
            public static ImmutableArray<int> Unique(List<int> items) => [.. items.Distinct()];
            public static ImmutableList<int> Without(ImmutableList<int> items, int one) => items.RemoveAll(i => i == one);
            public static ValueTask<string> UpperAsync(string text) => ValueTask.FromResult(text.ToUpperInvariant());
            public static Task<int> SumAsync(List<int> items) => Task.FromResult(items.Sum());
            public static int Largest(IEnumerable<int> items) => items.DefaultIfEmpty().Max();

            public static DateOnly NextBusinessDay(DateOnly day)
            {
                do day = day.AddDays(1); while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
                return day;
            }
        }
        """;

    static readonly Dictionary<string, string> Bodies = new(StringComparer.Ordinal)
    {
        ["tuple"] = "var (min, max) = Made.Work.Range(items); Assert.IsLessThanOrEqualTo(max, min);",
        ["list of tuples"] = "foreach (var (_, count) in Made.Work.Groups(items)) Assert.IsGreaterThanOrEqualTo(1, count);",
        ["date"] = "Assert.IsFalse(Made.Work.NextBusinessDay(new DateOnly(2026, 1, 1).AddDays(x)).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);",
        ["length of time"] = "Assert.IsLessThanOrEqualTo(TimeSpan.FromMinutes(1), Made.Work.Pause(x));",
        ["immutable array"] = "var all = Made.Work.Unique(items); Assert.AreEqual(all.Length, all.Distinct().Count());",
        ["immutable list"] = "Assert.IsFalse(Made.Work.Without([.. items, x], x).Contains(x));",
        ["value task"] = "var once = Made.Work.UpperAsync(\"a\" + x).AsTask().GetAwaiter().GetResult(); Assert.AreEqual(once, Made.Work.UpperAsync(once).AsTask().GetAwaiter().GetResult());",
        ["task"] = "Assert.AreEqual(Made.Work.SumAsync(items).GetAwaiter().GetResult(), Made.Work.SumAsync(Enumerable.Reverse(items).ToList()).GetAwaiter().GetResult());",
        // 만드는 값이 아니라 받는 값이다: LINQ의 지연 열거도 나오는 것을 읽는다. 읽지 않으면 둘이 같은 답을 받는다.
        ["a deferred query as the input"] = "Assert.AreEqual(Made.Work.Largest(items.Where(one => one != x)), Made.Work.Largest(Enumerable.Reverse(items).Where(one => one != x)));",
    };

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, CodeOf(Bodies.Select(static b => (b.Key, $"{Mark} public void P() => Prop.Check(d => {{ var x = d.Draw(Gen.Int(1, 100)); var items = d.Draw(Gen.List(Gen.Int(-50, 50), 0, 12)); {b.Value} }});"))),
        added: new AddedAssembly("Made", TestApps.Compile("Made", Product), IsProduct: true)));

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    [ClassCleanup]
    public static void Delete_the_app()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> Names => Bodies.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void A_right_property_rejects_a_wrong_value_that_anyone_can_make(string id)
    {
        var verdicts = Verdicts.Value;

        AssertVerdict(verdicts, id, Expected.Both(Unrejected.Passed));
        var more = verdicts.Single(v => v.Id == id).More.Single();
        Assert.IsTrue(more.IsRejected, $"{more.Why} ({more.Text})");
    }
}
