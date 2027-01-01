using static Proofmark.Cli.Tests.FreshApp;
using static Proofmark.Cli.Tests.HandMade;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 결과를 제대로 보지 않는 property는 scrambled(#368)도 거부하지 못한다. 하나라도 거부로 세면 틀린 증명이다.
/// 줄마다 원래 코드와 엔진 stub 둘에서 통과하고 scrambled에서도 통과해야 한다. 틀린 코드가 깨져 예외로 끝나면 저절로 맞으므로, 까닭이 passed인 것까지 본다(<see cref="AnyReason"/>은 빼고).
/// 초안에 없어 메인 에이전트가 정한 것(#368):
/// <list type="bullet">
/// <item>엉뚱한 답은 제품의 형식을 새로 만들지 않고 제품 객체의 안을 바꾸지 않는다. 만들 수 없으면 빈 답이고, 그것도 틀린 코드다(<see cref="FreshRunScrambledLimitTests"/>).</item>
/// <item>차례만 다른 두 HashSet이나 Dictionary는 같은 값이다. 목록과 배열은 차례도 값의 일부다(<see cref="FreshRunScrambledProofTests"/>).</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunScrambledWeakTests
{
    const string Product = """
        using System;
        using System.Collections.Generic;
        using System.Linq;

        namespace Depot;

        public enum Level { Low = 1, Middle = 2, High = 4 }

        public sealed record Money
        {
            public Money(decimal amount, string currency)
            {
                if (currency is not ("KRW" or "USD")) throw new ArgumentException(currency);
                (Amount, Currency) = (amount, currency);
            }

            public decimal Amount { get; }

            public string Currency { get; }
        }

        public interface IFee { int Of(int price); }

        public sealed class Fees : IFee { public int Of(int price) => price / 10; }

        /// <summary>Equals가 없는 형식. 내용이 같은 둘은 같은 값이다.</summary>
        public sealed class Box(params int[] items) { public IReadOnlyList<int> Items => items; }

        /// <summary>열거하는 법을 스스로 쓴 모음.</summary>
        public sealed class Bag(params int[] items) : IEnumerable<int>
        {
            public IEnumerator<int> GetEnumerator() => ((IEnumerable<int>)items).GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        /// <summary>서로를 가리키는 둘.</summary>
        public sealed class Parent(int id) { public int Id { get; } = id; public Child? Child { get; set; } }

        public sealed class Child(Parent parent) { public Parent Parent { get; } = parent; }

        /// <summary>처음 셈한 합과 평균을 필드에 담아 둔다.</summary>
        public sealed class Basket(List<int> items)
        {
            int? sum;
            double? average;

            public int Limit { get; } = 40;

            public int Sum() => sum ??= items.Sum();

            public double Average() => average ??= items.Count == 0 ? 0 : items.Average();

            public int Size() => items.Count;
        }

        public sealed class Stock(int count)
        {
            public int Count { get; private set; } = count;

            /// <summary>답을 주면서 제 필드에 쓴다.</summary>
            public bool TryTake(int n)
            {
                if (n < 0 || n > Count) return false;
                Count -= n;
                return true;
            }

            /// <summary>아무것도 쓰지 않는다.</summary>
            public bool Covers(int n) => n <= Count;
        }

        public static class Work
        {
            public static int Sum(List<int> items) => items.Sum();
            public static List<int> Merge(List<int> one, List<int> two) => [.. one, .. two];
            public static int SumOf(Bag bag) => bag.Sum();
            public static int Letters(IEnumerable<char> text) => text.Count();
            public static int Id(Parent parent) => parent.Id;
            public static int First(IEnumerable<int> items) => items.First();
            public static int Largest(IEnumerable<int> items) => items.DefaultIfEmpty().Max();
            public static int Total(Dictionary<int, int> counts) => counts.Sum(c => c.Key * c.Value);
            public static int Weigh(Box box) => box.Items.Sum();
            public static void Sort(List<int> items) => items.Sort();
            public static decimal Tax(decimal price) => price * 1.1m;
            public static string Slug(string text) => text.Trim().ToLowerInvariant();
            public static double Average(List<int> items) => items.Count == 0 ? 0 : items.Average();
            public static Level Classify(int score) => score < 30 ? Level.Low : score < 70 ? Level.Middle : Level.High;
            public static Money Plus(Money one, Money two) => new(one.Amount + two.Amount, one.Currency);
            public static HashSet<int> Kinds(List<int> items) => [.. items];
            public static SortedSet<int> InOrder(List<int> items) => [.. items];
            public static Dictionary<int, int> Counts(List<int> items) => items.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            public static DateOnly NextDay(DateOnly day) => day.AddDays(1);
            public static IEnumerable<int> Evens(List<int> items) { foreach (var x in items) if (x % 2 == 0) yield return x; }
        }
        """;

    /// <summary><c>items</c>는 정수 목록, <c>x</c>는 1에서 100까지의 정수다.</summary>
    static readonly Dictionary<string, string> Bodies = new(StringComparer.Ordinal)
    {
        // ---- 같은 값을 받은 같은 메서드 ----
        ["same call twice"] = "Assert.AreEqual(Depot.Work.Sum(items), Depot.Work.Sum(items));",
        // 참조로 가르거나 부를 때마다 다른 답을 내면 떨어진다.
        ["same call with a copy"] = "CollectionAssert.AreEqual(Depot.Work.Merge(items, []), Depot.Work.Merge([.. items], []));",
        // 열거의 형식까지 섞어 셈하면 떨어진다.
        ["same content in another collection"] = "Assert.AreEqual(Depot.Work.Largest(items), Depot.Work.Largest(items.ToArray()));",
        // 글도 글자의 열거다.
        ["a text or its letters"] = "Assert.AreEqual(Depot.Work.Letters(\"a\" + x), Depot.Work.Letters((\"a\" + x).ToCharArray()));",
        // 모음의 GetEnumerator도 틀린 코드다. 내용을 보려고 그것을 부르면 그것이 다시 내용을 보려고 해 끝나지 않는다. 뒤의 것은 .NET의 질의에 싸여 있다.
        ["a collection that the product wrote"] = "Assert.AreEqual(Depot.Work.SumOf(new(x, 2)), Depot.Work.SumOf(new(x, 2)));",
        ["a query over a collection that the product wrote"] = "Assert.AreEqual(Depot.Work.Largest(new Depot.Bag(x, 2).Where(one => one > 0)), Depot.Work.Largest(new Depot.Bag(x, 2).Where(one => one > 0)));",
        ["objects that point at each other"] = "static Depot.Parent Of(int id) { var one = new Depot.Parent(id); one.Child = new(one); return one; } Assert.AreEqual(Depot.Work.Id(Of(x)), Depot.Work.Id(Of(x)));",
        ["same content in objects without equality"] = "Assert.AreEqual(Depot.Work.Weigh(new(x, 2)), Depot.Work.Weigh(new(x, 2)));",
        // 1.0과 1.00은 같은 값이지만 비트와 글자가 다르다.
        ["equal decimals of another scale"] = "Assert.AreEqual(Depot.Work.Tax(x * 1.0m), Depot.Work.Tax(x * 1.00m));",
        // 값을 글자로 바꿔 셈하면 문화권에 따라 답이 다르다.
        ["same call under another culture"] = """var first = Depot.Work.Tax(x + 0.5m); var kept = CultureInfo.CurrentCulture; CultureInfo.CurrentCulture = new CultureInfo("de-DE"); var second = Depot.Work.Tax(x + 0.5m); CultureInfo.CurrentCulture = kept; Assert.AreEqual(first, second);""",
        ["same method through its interface"] = "var fees = new Depot.Fees(); Assert.AreEqual(fees.Of(x), ((Depot.IFee)fees).Of(x));",
        ["an answer enumerated twice"] = "var evens = Depot.Work.Evens(items); Assert.AreEqual(evens.Count(), evens.Count());",
        ["two copies sorted in place"] = "List<int> one = [.. items], two = [.. items]; Depot.Work.Sort(one); Depot.Work.Sort(two); CollectionAssert.AreEqual(one, two);",
        // 넣은 차례가 다르면 열거하는 차례도 다르다. 열거한 차례로 셈하면 떨어진다. 하나는 매개변수의 형식이 집합인지 알려 주지 않는다.
        ["equal sets filled in another order"] = "HashSet<int> one = [.. items], two = [.. Enumerable.Reverse(items)]; Assert.AreEqual(Depot.Work.Largest(one), Depot.Work.Largest(two));",
        ["keys of equal dictionaries filled in another order"] = "var one = items.Distinct().ToDictionary(i => i); var two = Enumerable.Reverse(items).Distinct().ToDictionary(i => i); Assert.AreEqual(Depot.Work.Largest(one.Keys), Depot.Work.Largest(two.Keys));",
        ["equal dictionaries filled in another order"] = "var one = items.Distinct().ToDictionary(i => i, i => i * x); var two = Enumerable.Reverse(items).Distinct().ToDictionary(i => i, i => i * x); Assert.AreEqual(Depot.Work.Total(one), Depot.Work.Total(two));",
        // ---- 자기 상태 ----
        ["the same object asked twice"] = "var stock = new Depot.Stock(50); Assert.AreEqual(stock.Covers(x), stock.Covers(x));",
        // 상태를 바꾸고 그 상태에서 다음 답을 셈하면 떨어진다.
        ["the same object asked twice, with a cache"] = "var basket = new Depot.Basket(items); Assert.AreEqual(basket.Sum(), basket.Sum());",
        ["an object with a filled cache and a new one"] = "var basket = new Depot.Basket(items); _ = basket.Sum(); Assert.AreEqual(basket.Sum(), new Depot.Basket(items).Sum());",
        // 캐시만이 아니라 객체 전체를 바꾸면 떨어진다.
        ["a member that the cache does not write"] = "var basket = new Depot.Basket(items); _ = basket.Sum(); Assert.AreEqual(40, basket.Limit);",
        // 엉뚱하게 바뀐 캐시까지 넣어 다른 메서드의 답을 셈하면 아래 둘이 떨어진다.
        ["the size before and after a cached sum"] = "var basket = new Depot.Basket(items); var before = basket.Size(); _ = basket.Sum(); Assert.AreEqual(before, basket.Size());",
        ["a cached sum before and after a cached average"] = "var basket = new Depot.Basket(items); var before = basket.Sum(); _ = basket.Average(); Assert.AreEqual(before, basket.Sum());",
        // 쓰지 않는 메서드까지 상태를 바꾸면 아래 둘이 떨어진다.
        ["a member read after a method that writes nothing"] = "var stock = new Depot.Stock(50); _ = stock.Covers(x); Assert.AreEqual(50, stock.Count);",
        ["the same question with another one between"] = "var stock = new Depot.Stock(50); var first = stock.Covers(x); _ = stock.Covers(x + 1); Assert.AreEqual(first, stock.Covers(x));",
        // 상태를 바꾸는 것도 받은 값에서 셈해야 한다.
        ["two objects with the same history"] = "Depot.Stock one = new(50), two = new(50); _ = one.TryTake(x); _ = two.TryTake(x); Assert.AreEqual(one.Count, two.Count);",
        // ---- 받은 것과 입력 ----
        ["the input is left alone"] = "List<int> before = [.. items]; _ = Depot.Work.Merge(items, items); CollectionAssert.AreEqual(before, items);",
        ["only the input"] = "_ = Depot.Work.Sum(items); Assert.IsLessThanOrEqualTo(12, items.Count);",
        ["its own answer, not the product's"] = "_ = Depot.Work.Merge(items, []); var own = items.Order().ToList(); for (var i = 1; i < own.Count; i++) Assert.IsLessThanOrEqualTo(own[i], own[i - 1]);",
        // ---- 답을 보지 않거나 무엇이든 되는 것 ----
        ["it never throws"] = "try { _ = Depot.Work.Slug(\" A\" + x).Length + Depot.Work.Average(items); } catch (Exception error) { Assert.Fail(error.Message); }",
        // 내용을 보려고 읽다가 사용자의 단언이 떨어진 것이다. 밖으로 내면 답을 보지 않고도 거부가 된다.
        ["a sequence that asserts when read too far"] = "IEnumerable<int> Two() { yield return x; Assert.Fail(\"read past the first\"); } _ = Depot.Work.First(Two());",
        ["the type of the answer"] = "object answer = Depot.Work.Merge(items, []); Assert.IsInstanceOfType<List<int>>(answer);",
        ["the answer is not null"] = "Assert.IsNotNull(Depot.Work.Merge(items, []));",
        ["the same money twice"] = "Depot.Money one = new(x, \"KRW\"), two = new(1, \"KRW\"); Assert.AreEqual(Depot.Work.Plus(one, two), Depot.Work.Plus(one, two));",
        ["a count is not negative"] = "Assert.IsGreaterThanOrEqualTo(0, Depot.Work.Merge(items, []).Count);",
        ["a guard before the assertion"] = "var sum = Depot.Work.Sum(items); if (sum > 0) Assert.IsGreaterThan(0, sum);",
        ["an answer equals its own copy"] = "var all = Depot.Work.Merge(items, items); CollectionAssert.AreEqual(all, all.ToList());",
        // ---- 형식이 이미 지키는 것 (정해진 것 7) ----
        ["the level is defined, or blank"] = "var level = Depot.Work.Classify(x); Assert.IsTrue(level == 0 || Enum.IsDefined(level));",
        ["an average is a number"] = "Assert.IsFalse(double.IsNaN(Depot.Work.Average(items)));",
        ["a set has no duplicates"] = "var kinds = Depot.Work.Kinds(items); Assert.AreEqual(kinds.Count, kinds.Distinct().Count());",
        ["a sorted set ascends"] = "var set = Depot.Work.InOrder(items).ToList(); for (var i = 1; i < set.Count; i++) Assert.IsLessThan(set[i], set[i - 1]);",
        ["keys are found"] = "var counts = Depot.Work.Counts(items); foreach (var key in counts.Keys) Assert.IsTrue(counts.ContainsKey(key));",
        ["the day after is later"] = "var day = Depot.Work.NextDay(new DateOnly(2025, 1, 1).AddDays(x)); Assert.IsGreaterThan(day, day.AddDays(1));",
        // ---- 앞 사례의 답 (정해진 것 4, 5). 사례마다 코드가 달라 떨어지지만, 그 사례만 처음부터 다시 돌리면 떨어지지 않는다 ----
        ["an answer kept from the first case"] = "Kept.First ??= Depot.Work.Sum([1, 2, 3]); Assert.AreEqual(Kept.First, Depot.Work.Sum([1, 2, 3]));",
        ["answers kept by input"] = "var key = x % 5; Kept.By.TryAdd(key, Depot.Work.Sum([key])); Assert.AreEqual(Kept.By[key], Depot.Work.Sum([key]));",
    };

    /// <summary>거부가 아니기만 하면 되는 것. 앞의 둘은 다시 떨어지지 않는 실패이고, 마지막은 날짜의 끝에 걸려 예외로 끝나도 된다.</summary>
    static readonly string[] AnyReason = ["an answer kept from the first case", "answers kept by input", "the day after is later"];

    const string Beside = "\npublic static class Kept { public static int? First; public static readonly Dictionary<int, int> By = []; }\n";

    /// <summary>사례를 천 개 돌린다: 사례마다 입력도 틀린 코드도 다르므로, 드물게만 거부되는 것이 드러난다.</summary>
    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, CodeOf(Bodies.Select(static b => (b.Key, $"{Mark} public void P() => Prop.Check(d => {{ var x = d.Draw(Gen.Int(1, 100)); var items = d.Draw(Gen.List(Gen.Int(-50, 50), 0, 12)); {b.Value} }}, new PropertyOptions {{ Examples = 1000 }});"))) + Beside,
        added: new AddedAssembly("Depot", TestApps.Compile("Depot", Product), IsProduct: true)));

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    [ClassCleanup]
    public static void Delete_the_app()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> Names => Bodies.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void A_property_that_does_not_look_at_the_answer_never_rejects_scrambled(string id)
    {
        var verdicts = Verdicts.Value;

        AssertVerdict(verdicts, id, Expected.Both(Unrejected.Passed));
        var more = verdicts.Single(v => v.Id == id).More;
        Assert.HasCount(1, more, Shown(verdicts));
        Assert.AreEqual(Scrambled, more[0].Stub);
        Assert.IsTrue(more[0].WrongCodeRan, "The method was left as it is, so passing says nothing.");
        Assert.IsFalse(more[0].IsRejected, "A weak property has a proof.");
        if (!AnyReason.Contains(id)) Assert.AreEqual(Unrejected.Passed, more[0].Why, more[0].Text);
    }
}
