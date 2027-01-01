using static Proofmark.Cli.Tests.FreshApp;
using static Proofmark.Cli.Tests.HandMade;

namespace Proofmark.Cli.Tests;

/// <summary>
/// scrambled(#368)의 구현을 본 뒤 찾은 약한 property. 하나라도 거부로 세면 틀린 증명이다. <see cref="FreshRunScrambledWeakTests"/>와 달리 까닭은 묻지 않고, 어느 틀린 코드도 거부하지 않는지만 본다.
/// 한 메서드에서 Prop.Check를 나란히 부르는 것은 없다: 분석기가 오류(PMG008)로 막는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunScrambledAttackTests
{
    const string Product = """
        using System;
        using System.Collections.Generic;
        using System.Collections.ObjectModel;
        using System.Linq;
        using System.Threading.Tasks;

        namespace Vault;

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

        public sealed record Report(string Title, Percent Score);

        /// <summary>구조체라 default는 누구나 만든다. 0보다 작은 것은 아무도 만들지 못한다.</summary>
        public readonly record struct Rate
        {
            public Rate(int value)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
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

        /// <summary>생성자가 셈한 값을 담는다. 예외는 던지지 않는다.</summary>
        public sealed class Basket(int apples, int pears)
        {
            public int Apples { get; } = apples;

            public int Pears { get; } = pears;

            public int Total { get; } = apples + pears;
        }

        /// <summary>생성자가 비공개라 있는 둘뿐이다.</summary>
        public sealed class Level
        {
            public static readonly Level Low = new(1), High = new(2);

            Level(int rank) => Rank = rank;

            public int Rank { get; }
        }

        /// <summary>만드는 길이 검사하는 Of뿐이다.</summary>
        public sealed class Age
        {
            Age(int years) => Years = years;

            public int Years { get; }

            public static Age Of(int years) => years is >= 0 and <= 150 ? new(years) : throw new ArgumentOutOfRangeException(nameof(years));
        }

        /// <summary>넣을 때 검사하는 모음.</summary>
        public sealed class Scores : Collection<int>
        {
            public Scores() { }

            public Scores(int first) : base(new List<int> { first }) => ArgumentOutOfRangeException.ThrowIfNegative(first);

            protected override void InsertItem(int index, int item)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(item);
                base.InsertItem(index, item);
            }

            protected override void SetItem(int index, int item)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(item);
                base.SetItem(index, item);
            }
        }

        public sealed class Numbers : List<int>;

        /// <summary>한 속성만 넣을 때 검사한다.</summary>
        public sealed class Order
        {
            int count;

            public string Name { get; set; } = "";

            public int Count
            {
                get => count;
                set
                {
                    ArgumentOutOfRangeException.ThrowIfNegative(value);
                    count = value;
                }
            }
        }

        /// <summary>밖에서는 Peak를 올릴 수만 있다.</summary>
        public class Gauge(int peak)
        {
            public int Peak { get; private set; } = peak;

            public void Record(int level)
            {
                if (level > Peak) Peak = level;
            }
        }

        public sealed class Meter(int peak) : Gauge(peak)
        {
            public string Label { get; private set; } = "";

            public void Rename(string label) => Label = label;
        }

        /// <summary>남는 자리는 밖에서 보이지 않는다.</summary>
        public sealed class Pile
        {
            readonly int[] data;
            readonly int count;

            int Room { get; }

            public Pile(int room, params int[] items)
            {
                Room = room;
                data = new int[items.Length + room];
                items.CopyTo(data, 0);
                count = items.Length;
            }

            public IReadOnlyList<int> Items => data[..Math.Min(count, data.Length - Room)];
        }

        public static class Work
        {
            public static Percent Half(Percent one) => new(one.Value / 2);
            public static Report Grade(int x) => new("grade", new(x));
            public static Rate Slow(int x) => new(x);
            public static Span Shrink(Span one) => new(one.From + 1, one.To - 1);
            public static Basket Fill(int x) => new(x, x + 1);
            public static Level Pick(int x) => x % 2 == 0 ? Level.Low : Level.High;
            public static Age Grow(int x) => Age.Of(x);
            public static Scores Keep(int x) => [x, x + 1];
            public static Numbers List(int x) => [x, x + 1];
            public static int Total(Order order) => order.Count;
            public static List<Percent> Steps(int x) => [new(x), new(100 - x)];
            public static (int Number, Percent Score) Mark(int x) => (x, new(x));
            public static Task<Percent> ScoreAsync(int x) => Task.FromResult(new Percent(x));
            public static int Weigh(Pile pile) => pile.Items.Sum();
            public static void Look(Scores scores) => _ = scores.Count;
            public static void Look(Gauge gauge) => _ = gauge.Peak;
            public static long Count(HashSet<int> items) => items.Count;
            public static int Add(ArraySegment<int> items) => items.Sum();
            public static int Sum(List<int> items) => items.Sum();
            public static int Largest(IEnumerable<int> items) => items.DefaultIfEmpty().Max();
            public static int Add(ReadOnlyMemory<int> items) { var sum = 0; foreach (var one in items.Span) sum += one; return sum; }
            public static string Show(decimal a, double b, long c, DateTime d) => "";
        }
        """;

    /// <summary>1에서 100까지의 정수 <c>x</c>와 정수 목록 <c>items</c>를 뽑는 property. <paramref name="before"/>는 Prop.Check의 앞이고 <paramref name="members"/>는 클래스에 더 둘 것이다.</summary>
    static string Row(string body, string before = "", string members = "", int examples = 1000) =>
        $"{members} {Mark} public void P() {{ {before} Prop.Check(d => {{ var x = d.Draw(Gen.Int(1, 100)); var items = d.Draw(Gen.List(Gen.Int(-50, 50), 0, 12)); {body} }}, new PropertyOptions {{ Examples = {examples} }}); }}";

    const string Up = "static IEnumerable<int> Up(int count) { for (var i = 0; i < count; i++) yield return i; }";

    const string SameFirst = "Assert.AreEqual(first, Vault.Work.Sum([1, 2, 3]));";

    static readonly Dictionary<string, string> Rows = new(StringComparer.Ordinal)
    {
        // ---- 첫 사례보다 먼저 얻은 답. 한 사례만 다시 돌려도 그 답은 다른 코드의 것이다 ----
        ["an answer taken before the check"] = Row(SameFirst, before: "var first = Vault.Work.Sum([1, 2, 3]);"),
        ["an answer in a field of the instance"] = Row(SameFirst, members: "readonly int first = Vault.Work.Sum([1, 2, 3]);"),
        ["an answer in a static field"] = Row(SameFirst, members: "static readonly int first; static SELF() => first = Vault.Work.Sum([1, 2, 3]);"),
        // ---- 같은 내용 ----
        // 컴파일러가 만든 열거의 필드에는 어디까지 셌는지와 만든 스레드의 번호가 있다.
        ["a sequence before and after it is listed"] = Row("var all = Up(x); var first = Vault.Work.Largest(all); _ = all.Count(); Assert.AreEqual(first, Vault.Work.Largest(all));", members: Up),
        ["the same sequence made on another thread"] = Row("var first = Vault.Work.Largest(Up(x)); var second = 0; var other = new System.Threading.Thread(() => second = Vault.Work.Largest(Up(x))); other.Start(); other.Join(); Assert.AreEqual(first, second);", members: Up),
        ["the same numbers in two slices"] = Row("int[] long1 = [9, .. items], short1 = [.. items]; Assert.AreEqual(Vault.Work.Add(long1.AsMemory(1)), Vault.Work.Add(short1.AsMemory()));"),
        ["the same numbers in two segments"] = Row("int[] long1 = [9, .. items], short1 = [.. items]; Assert.AreEqual(Vault.Work.Add(new ArraySegment<int>(long1, 1, items.Count)), Vault.Work.Add(new ArraySegment<int>(short1)));"),
        // 읽는 수의 한도를 넘으면 앞의 것만 읽는데, 집합의 앞은 넣은 차례에 달렸다.
        ["the same large set filled in another order"] = Row("var all = Enumerable.Range(x, 250_000).ToArray(); Assert.AreEqual(Vault.Work.Count([.. all]), Vault.Work.Count([.. Enumerable.Reverse(all)]));", examples: 3),
        ["the same pile with more room inside"] = Row("Assert.AreEqual(Vault.Work.Weigh(new(0, x)), Vault.Work.Weigh(new(5, x)));"),
        // 내용을 보려고 사용자의 열거를 두 번 읽으면 떨어진다.
        ["a sequence is read no more than once"] = Row("var reads = 0; IEnumerable<int> Each() { reads++; foreach (var one in items) yield return one; } _ = Vault.Work.Largest(Each()); Assert.IsLessThanOrEqualTo(1, reads);"),
        // ---- 어느 본문도 만들 수 없는 답. 제품의 형식이 스스로 지키는 규칙만 본다 ----
        ["a number that the constructor allows"] = Row("Assert.IsTrue(Vault.Work.Half(new(x)).Value is >= 0 and <= 100);"),
        ["a part that its constructor allows"] = Row("Assert.IsTrue(Vault.Work.Grade(x).Score is null or { Value: >= 0 and <= 100 });"),
        ["a list of what its constructor allows"] = Row("Assert.IsTrue(Vault.Work.Steps(x).All(one => one is null or { Value: >= 0 and <= 100 }));"),
        // 튜플과 작업은 만들어도, 안의 형식을 만들 수 없으면 만들지 않는다.
        ["a tuple with what its constructor allows"] = Row("Assert.IsTrue(Vault.Work.Mark(x).Score is null or { Value: >= 0 and <= 100 });"),
        ["a task of what its constructor allows"] = Row("Assert.IsTrue(Vault.Work.ScoreAsync(x).GetAwaiter().GetResult() is null or { Value: >= 0 and <= 100 });"),
        ["a struct that its constructor allows"] = Row("Assert.IsGreaterThanOrEqualTo(0, Vault.Work.Slow(x).Value);"),
        ["two numbers in the order that the constructor asks for"] = Row("var less = Vault.Work.Shrink(new(-x, x)); Assert.IsTrue(less.From <= less.To);"),
        ["a total that the constructor adds up"] = Row("var all = Vault.Work.Fill(x); Assert.AreEqual(all.Apples + all.Pears, all.Total);"),
        ["one of the objects that exist"] = Row("Assert.IsTrue(Vault.Work.Pick(x).Rank is >= 0 and <= 2);"),
        ["a number that the only factory allows"] = Row("Assert.IsTrue(Vault.Work.Grow(x).Years is >= 0 and <= 150);"),
        ["items that the collection lets in"] = Row("Assert.IsTrue(Vault.Work.Keep(x) is var all && (all.Count == 0 || all.All(one => one >= 0)));"),
        ["a list with a count"] = Row("Assert.IsGreaterThanOrEqualTo(0, Vault.Work.List(x).Count);"),
        // ---- 어느 본문도 할 수 없는 바꾸기. 남의 비공개 setter에는 손이 닿지 않는다 ----
        ["a method elsewhere cannot lower the peak"] = Row("var gauge = new Vault.Gauge(x); Vault.Work.Look(gauge); _ = Vault.Work.Sum([x]); Assert.IsGreaterThanOrEqualTo(x, gauge.Peak);"),
        ["a method of a derived class cannot lower the peak"] = Row("""var meter = new Vault.Meter(x); meter.Rename("b"); _ = Vault.Work.Sum([x]); Assert.IsGreaterThanOrEqualTo(x, meter.Peak);"""),
        ["a method cannot put in what the collection refuses"] = Row("Vault.Scores scores = new(x); Vault.Work.Look(scores); _ = Vault.Work.Sum([x]); Assert.IsTrue(scores.All(one => one >= 0));"),
        ["only the input, made with a checked setter"] = Row("""var order = new Vault.Order { Name = "a", Count = x }; _ = Vault.Work.Total(order); Assert.AreEqual("a", order.Name);"""),
        // ---- 읽다가 예외가 나면 제품의 예외로 보인다 ----
        ["it never throws, with extreme numbers"] = Row("""try { _ = Vault.Work.Show(x % 2 == 0 ? decimal.MaxValue : decimal.MinValue, x % 3 == 0 ? double.NaN : x % 3 == 1 ? double.NegativeInfinity : double.Epsilon, long.MinValue, DateTime.MaxValue); } catch (Exception error) { Assert.Fail(error.Message); }"""),
    };

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, CodeOf(Rows.Select(static r => (r.Key, r.Value))), added: new AddedAssembly("Vault", TestApps.Compile("Vault", Product), IsProduct: true)));

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    [ClassCleanup]
    public static void Delete_the_app()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> Names => Rows.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void A_weak_property_rejects_no_wrong_code(string id)
    {
        var verdict = Verdicts.Value.Single(v => v.Id == id);

        var shown = Shown([verdict]) + "; " + string.Join("; ", verdict.More.Select(s => $"{s.Stub} {(s.IsRejected ? "rejected" : $"{s.Why} ({s.Text})")}"));
        Assert.IsNull(verdict.Why, shown);
        Assert.AreEqual(0, verdict.Rejected, shown);
        Assert.HasCount(1, verdict.More, shown);
        Assert.IsTrue(verdict.More[0].WrongCodeRan, shown);
        Assert.IsFalse(verdict.More[0].IsRejected, "A weak property has a proof.\n" + shown);
    }
}
