using Microsoft.CodeAnalysis.CSharp;
using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 새 프로세스가 답과 함께 알리는 두 가지(#226, #245). 원래 코드로 부르는 동안 테스트 코드가 직접 부른 제품 메서드마다 빈 값이 아닌 답을 낸 적이 있는가(<see cref="FreshVerdict.Called"/>)와, 틀리게 한 본문이 한 번이라도 돌았는가(<see cref="StubResult.WrongCodeRan"/>)다.
/// 그것으로 판정하는 규칙은 <see cref="RejectionTests"/>가 본다. 여기서는 실제 앱에서 맞게 알리는지와, 알아보려고 넣은 것이 원래 코드의 답, 예외, 스택 깊이를 바꾸지 않는지만 본다. 어떻게 알아보는지는 묻지 않는다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>이름은 C#에서 읽는 대로다: <c>네임스페이스.형식.메서드(인자의 형식)</c>. 안쪽 형식도 점으로 잇고, 형식 인자는 <c>Box&lt;T&gt;</c>처럼 적고, 인자의 형식에는 네임스페이스를 붙이지 않는다. 속성은 이름만, 인덱서는 <c>Item(int)</c>, 확장 속성은 받는 형식을 인자처럼 적고, 연산자는 메타데이터의 이름(<c>op_Addition</c>)이다. 형식을 바꾸는 연산자만 돌려주는 형식까지 적는다.</item>
/// <item>한 앱의 제품 메서드 둘이 같은 이름을 갖지 않는다. 겹치면 빈 값만 낸 것이 다른 것에 가려진다. 겹칠 때만 둘 다 늘인다: 인자의 형식에 네임스페이스를 붙이고, 그래도 같으면 어셈블리의 파일을 적는다(<c>Goods.Rates.Of(int) in Goods.Old.dll</c>).</item>
/// <item>직접 부른 것은 테스트 코드(도우미, 람다, property 라이브러리를 포함한다)에 그 부름이나 메서드 묶음이 적힌 것이다. 제품이 부른 제품 메서드와 테스트가 만든 가짜는 아니다. 인터페이스나 기반 클래스를 거치면 실제로 돈 구현의 이름이다.</item>
/// <item>돌지 않은 부름, 예외로만 끝난 메서드, 답이 없는 메서드(void, 결과가 없는 Task와 ValueTask), stub이 바꾸지 않는 것(생성자, 자동 속성)은 싣지 않는다.</item>
/// <item>빈 값은 default stub의 답과 가릴 수 없는 것이다: 필드가 모두 기본값인 객체와 구조체(물려받은 필드도 본다. 필드가 하나도 없으면 다른 답을 낼 수 없으므로 빈 값이 아니다), 0인 enum, null이거나 0을 담은 Nullable, 빈 Span도 그렇다. 하나씩 내는 열거(이터레이터, LINQ, 비동기 스트림)는 하나라도 냈으면 빈 값이 아니다. 끝까지 열거하지 않은 빈 열거는 정하지 않는다.</item>
/// <item>인자 없는 생성자로 만든 .NET의 물건도 빈 값이다. 그 형식이 답이면 default stub이 그런 것을 내기 때문이다. 답의 형식이 형식 인자(T)면 stub은 null을 내므로 빈 값이 아니다.</item>
/// <item>혼자 부르면 떨어지는 property도 떨어지기 전에 본 답을 알린다. 그것이 본 빈 값 아닌 답이 이웃의 증명을 지킨다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunCalledTests
{
    /// <summary>스택이 허락하는 데까지 내려간 깊이. 제품과 테스트에 똑같이 적으므로, 제품의 것만 고치면 둘이 달라진다.</summary>
    const string Down = "public static int Down(int depth) => RuntimeHelpers.TryEnsureSufficientExecutionStack() ? 1 + Down(depth + 1) : 0;";

    const string Goods = $$"""
        using System.Collections.Generic;
        using System.Collections.Immutable;
        using System.Linq;
        using System.Runtime.CompilerServices;

        namespace Goods;

        // ---- 이름 ----

        public static class Shelf
        {
            public static int Price(int x) => x + 1;
            public static int Price(int x, int y) => 0;
            public static string Price(string name) => name;
            public static string Shout(this string text) => text + "!";
            public static T Pick<T>(T one) => one;
            public static Task<T> PickLater<T>(T one) => Task.FromResult(one);
            public static int Sum(IReadOnlyList<int> all) => all.Sum();
            public static bool IsThree(int x) => x == 3;
            public static int Outer(int x) => Within(x) + 1;
            public static int Within(int x) => x + 2;

            public static int Weigh(Size one) => 1;
            public static int Weigh(System.Drawing.Size one) => 0;
            public static int Bump(int x) => 0;
            public static int Bump(ref int x) => ++x;
            public static int Of(int x) => 0;
            public static int Of<T>(int x) => x;

            public static class Corner { public static int Depth() => 2; }
        }

        public sealed class Basket(int first)
        {
            readonly int count = first;
            public int Count => count;
            public int this[int place] => place + first;
        }

        public sealed class Box<T>(T inside) { public T Open() => inside; }

        public enum Size { Small, Large }

        public readonly record struct Money(int Cents)
        {
            public static Money operator +(Money a, Money b) => new(a.Cents + b.Cents);
            public static implicit operator int(Money money) => money.Cents;
            public static implicit operator bool(Money money) => false;
        }

        public static class Reach
        {
            extension(int number) { public int Doubled => 2 * number; }
            extension(string text) { public int Doubled => 0; }
        }

        /// <summary>제품 Goods.Old에도 이름이 같은 것이 있다. 거기서는 늘 0이다.</summary>
        public static class Rates { public static int Of(int x) => x; }

        public interface IClock { int Now(); }
        public sealed class Wall : IClock { public int Now() => 5; }
        public sealed class Stopped : IClock { public int Now() => 0; }
        public abstract class Vehicle { public abstract int Wheels(); }
        public sealed class Truck : Vehicle { public override int Wheels() => 6; }

        /// <summary>부르는 자리마다 하나. 이름이 그 자리를 말한다.</summary>
        public static class From
        {
            public static int Lambda(int x) => x + 1;
            public static int LocalFunction(int x) => x + 1;
            public static int MethodGroup(int x) => x + 1;
            public static int Iterator(int x) => x + 1;
            public static int Helper(int x) => x + 1;
            public static int Library(int x) => x + 1;
            public static int Field(int x) => x + 1;
            public static int StaticField(int x) => x + 1;
            public static int Task(int x) => x + 1;
            public static int Thread(int x) => x + 1;
            public static int AfterAWait(int x) => x + 1;
        }

        /// <summary>답이 없는 메서드와, stub이 바꾸지 않는 자동 속성.</summary>
        public sealed class Order(int number)
        {
            int paid;
            public int Number { get; } = number;
            public void Pay(int more) => paid += more;
            public async Task SaveAsync() { await Task.Yield(); paid++; }
            public ValueTask CloseAsync() { paid++; return default; }
        }

        // ---- 답 ----

        public sealed class Slip(int total) { readonly int total = total; readonly string? note; }

        /// <summary>늘 빈 값만 낸다.</summary>
        public static class Blank
        {
            static int slot;
            public static int Number() => 0;
            public static bool Truth() => false;
            public static object? Thing() => null;
            public static string Text() => "";
            public static List<int> Listed() => [];
            public static int[] Array() => [];
            public static IReadOnlyDictionary<string, int> Map() => new Dictionary<string, int>();
            public static ImmutableArray<int> Fixed() => [];
            public static IEnumerable<int> Query(int[] all) => all.Where(n => n > 100);
            public static IEnumerable<int> Walk(int count) { for (var i = 0; i < count; i++) yield return i; }
            public static async IAsyncEnumerable<int> Stream(int count) { for (var i = 0; i < count; i++) { await Task.Yield(); yield return i; } }
            public static Money Cents() => new(0);
            public static Size Sized() => Size.Small;
            public static int? Maybe() => null;
            public static Slip Paper() => new(0);
            public static ReadOnlySpan<char> Rest() => "a".AsSpan(1);
            public static ref int Slot() => ref slot;
            public static Task<int> Later() => Task.FromResult(0);
            public static async Task<List<int>> AfterAWait() { await Task.Yield(); return []; }
            public static async ValueTask<string> Value() { await Task.Yield(); return ""; }
        }

        /// <summary>같은 이름과 형식으로, 늘 빈 값이 아닌 것을 낸다.</summary>
        public static class Filled
        {
            static int slot = 1;
            public static int Number() => -1;
            public static bool Truth() => true;
            public static object? Thing() => "a";
            public static string Text() => " ";
            public static List<int> Listed() => [0];
            public static int[] Array() => [0];
            public static IReadOnlyDictionary<string, int> Map() => new Dictionary<string, int> { [""] = 0 };
            public static ImmutableArray<int> Fixed() => [0];
            public static IEnumerable<int> Query(int[] all) => all.Where(n => n == 0);
            public static IEnumerable<int> Walk(int count) { for (var i = 0; i < count; i++) yield return i; }
            public static async IAsyncEnumerable<int> Stream(int count) { for (var i = 0; i < count; i++) { await Task.Yield(); yield return i; } }
            public static Money Cents() => new(1);
            public static Size Sized() => Size.Large;
            public static int? Maybe() => 1;
            public static Slip Paper() => new(1);
            public static ReadOnlySpan<char> Rest() => "a";
            public static ref int Slot() => ref slot;
            public static Task<int> Later() => Task.FromResult(1);
            public static async Task<List<int>> AfterAWait() { await Task.Yield(); return [0]; }
            public static async ValueTask<string> Value() { await Task.Yield(); return "a"; }
        }

        /// <summary>인자 없이 만든 .NET의 물건. default stub도 이런 것을 낸다.</summary>
        public static class BlankObject
        {
            public static System.Version Version() => new();
            public static System.Xml.Linq.XDocument Document() => new();
            public static System.IO.MemoryStream Bytes() => new();
        }

        public static class FilledObject
        {
            public static System.Version Version() => new(1, 0);
            public static System.Xml.Linq.XDocument Document() => new(new System.Xml.Linq.XElement("a"));
            public static System.IO.MemoryStream Bytes() => new([1]);
        }

        /// <summary>하나씩 내는 열거를 작업에 담아 준다.</summary>
        public static class Later
        {
            public static Task<IEnumerable<int>> Above(int[] all, int limit) => Task.FromResult(all.Where(n => n > limit));
            public static async Task<IEnumerable<int>> Below(int[] all, int limit) { await Task.Yield(); return all.Where(n => n < limit); }
        }

        public class Parent(int total) { readonly int total = total; }

        /// <summary>제 필드는 없고 물려받은 것이 있다.</summary>
        public sealed class Heir(int total) : Parent(total);

        /// <summary>필드가 하나도 없는 형식. 만들고 나면 다른 답을 낼 수 없다.</summary>
        public sealed class Calculator
        {
            public static Calculator Create() => new();
            public int Next(int x) => x + 1;
        }

        public readonly record struct Unit
        {
            public static Unit Done(int x) => default;
            public static Task<Unit> DoneLater(int x) => Task.FromResult(default(Unit));
            /// <summary>같은 것인지만 보는 표지.</summary>
            public static object Mark() => new();
        }

        /// <summary>stub과 다른 빈 값들. 0을 담은 Nullable은 default stub이 내는 것이고, 만들지 않은 ImmutableArray는 열거하면 예외가 난다.</summary>
        public static class OtherBlank
        {
            public static Heir Heir() => new(0);
            public static int? Zero() => 0;
            public static ImmutableArray<int> Unmade() => default;
        }

        // ---- 알아보는 것이 바꾸면 안 되는 것 ----

        public static class Kept
        {
            static readonly List<int> all = [1, 2];
            static readonly Task<int> later = Task.FromResult(7);
            static readonly int[] slots = new int[3];
            public static int Started, Made, Open;

            public static IEnumerable<int> All() => all;
            public static IEnumerable<int> Pass(IEnumerable<int> given) => given;
            public static Task<int> Later() => later;
            public static ref int Slot(int place) => ref slots[place];

            /// <summary>몇 번 시작했고 몇 개를 냈는지 센다. 끝까지 내면 100개다.</summary>
            public static IEnumerable<int> Naturals() { Started++; for (var n = 1; n <= 100; n++) { Made++; yield return n; } }

            /// <summary>열거할 때마다 다른 번호를 낸다.</summary>
            public static IEnumerable<int> Stamps() => Enumerable.Range(0, 100).Select(_ => ++Made);

            /// <summary>결과를 한 번만 꺼낼 수 있다. 두 번째는 예외다.</summary>
            [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
            public static async ValueTask<int> Pooled(int x) { await Task.Yield(); return x; }

            public static int Busy(int x)
            {
                Open++;
                try { return x > 0 ? throw new InvalidOperationException("busy " + x) : x; }
                finally { Open--; }
            }

            {{Down}}
        }
        """;

    /// <summary>한 앱에 있는 다른 제품. 형식의 이름이 Goods의 것과 네임스페이스까지 같다.</summary>
    const string OldGoods = "namespace Goods;\npublic static class Rates { public static int Of(int x) => 0; }";

    /// <summary>테스트 앱의 다른 클래스들.</summary>
    const string Beside = """

        public static class Helper { public static int Call(int x) => From.Helper(x); }

        /// <summary>테스트가 만든 가짜. 제품이 아니다.</summary>
        public sealed class Fake : IClock { public int Now() => 5; }
        """;

    const string Library = "using Goods;\npublic static class Library { public static int Call(int x) => From.Library(x); }";

    /// <summary>Called는 이름의 목록이고, 앞의 +는 빈 값이 아닌 답을 낸 적이 있다는 뜻이다. Ran은 틀린 코드로 부를 때 틀리게 한 본문이 돌았는가다.</summary>
    sealed record Row(string Members, string[] Called, bool Ran = true, Unasked? Why = null);

    /// <summary>두 클래스에 똑같이 있는 메서드. 앞의 것은 모두 빈 값을, 뒤의 것은 모두 아닌 것을 낸다.</summary>
    static readonly string[] Answers =
    [
        "AfterAWait()", "Array()", "Cents()", "Fixed()", "Later()", "Listed()", "Map()", "Maybe()", "Number()", "Paper()", "Query(int[])", "Rest()", "Sized()", "Slot()", "Stream(int)", "Text()", "Thing()", "Truth()", "Value()", "Walk(int)",
    ];

    const string Up = "static IEnumerable<int> Up(int n) { for (var i = 1; i <= n; i++) yield return i; } ";

    /// <summary>모두 한 번씩 부른다. 받은 목록에는 하나를 더한다: 답은 돌려준 때의 것이다.</summary>
    static string EachOf(string type, int count) => $$"""
        _ = {{type}}.Number(); _ = {{type}}.Truth(); _ = {{type}}.Thing(); _ = {{type}}.Text(); {{type}}.Listed().Add(1); _ = {{type}}.Array(); _ = {{type}}.Map(); _ = {{type}}.Fixed();
        foreach (var one in {{type}}.Query([0])) { }
        foreach (var one in {{type}}.Walk({{count}})) { }
        await foreach (var one in {{type}}.Stream({{count}})) { }
        _ = {{type}}.Cents(); _ = {{type}}.Sized(); _ = {{type}}.Maybe(); _ = {{type}}.Paper(); _ = {{type}}.Rest().Length; _ = {{type}}.Slot();
        _ = await {{type}}.Later(); _ = await {{type}}.AfterAWait(); _ = await {{type}}.Value();
        Assert.IsTrue(x > 0);
        """;

    /// <summary>알아보는 것이 바꾸면 안 되는 것을 본 뒤에 부른다. 앞에서 떨어졌으면 목록에 없다.</summary>
    const string End = " Assert.AreEqual(x + 1, Shelf.Price(x));";

    const string AtTheEnd = "+Goods.Shelf.Price(int)";

    static readonly Dictionary<string, Row> Rows = new(StringComparer.Ordinal)
    {
        // ---- 이름: 메서드마다 하나이고, 서로 다르다 ----
        ["overloads"] = new(Check("""Assert.AreEqual(x + 1, Shelf.Price(x)); Assert.AreEqual(0, Shelf.Price(x, x)); Assert.AreEqual("a", Shelf.Price("a"));"""),
            ["Goods.Shelf.Price(int, int)", "+Goods.Shelf.Price(int)", "+Goods.Shelf.Price(string)"]),
        ["every kind of member"] = new(Check("""
            var basket = new Basket(x);
            Assert.AreEqual(3 * x + 1, basket.Count + basket[1] + new Box<int>(x).Open());
            Assert.AreEqual(new Money(3), new Money(1) + new Money(2));
            Assert.AreEqual("a!", "a".Shout());
            Assert.AreEqual(x, Shelf.Sum([x]));
            Assert.AreEqual(2, Shelf.Corner.Depth());
            """),
            ["+Goods.Basket.Count", "+Goods.Basket.Item(int)", "+Goods.Box<T>.Open()", "+Goods.Money.op_Addition(Money, Money)", "+Goods.Shelf.Corner.Depth()", "+Goods.Shelf.Shout(string)", "+Goods.Shelf.Sum(IReadOnlyList<int>)"]),
        // 형식 인자가 달라도 메서드는 하나다.
        ["one method for two types"] = new(Check("""Assert.AreEqual(0, Shelf.Pick(0)); Assert.AreEqual("a", Shelf.Pick("a"));"""), ["+Goods.Shelf.Pick<T>(T)"]),
        ["names that differ in one mark"] = new(Check("""
            var bumped = x;
            Assert.AreEqual(x + 1, Shelf.Bump(ref bumped) + Shelf.Bump(x));
            Assert.AreEqual(x, Shelf.Of<string>(x) + Shelf.Of(x));
            int cents = new Money(x);
            bool isFree = new Money(x);
            Assert.AreEqual((x, false), (cents, isFree));
            Assert.AreEqual(2 * x, x.Doubled + "a".Doubled);
            """),
            ["Goods.Money.op_Implicit(Money): bool", "+Goods.Money.op_Implicit(Money): int", "+Goods.Reach.Doubled(int)", "Goods.Reach.Doubled(string)", "Goods.Shelf.Bump(int)", "+Goods.Shelf.Bump(ref int)", "Goods.Shelf.Of(int)", "+Goods.Shelf.Of<T>(int)"]),
        // 이름이 겹치면 앱 전체에서 가른다. 한쪽만 부른 property에서 짧은 이름을 쓰면, 이웃이 부른 다른 메서드의 답이 이것의 것으로 보인다.
        ["a type of the same name in another namespace"] = new(Check("Assert.AreEqual(0, Shelf.Weigh(new System.Drawing.Size(x, x)));"), ["Goods.Shelf.Weigh(System.Drawing.Size)"]),
        ["the type of that name in this namespace"] = new(Check("Assert.AreEqual(1, Shelf.Weigh(Size.Small));"), ["+Goods.Shelf.Weigh(Goods.Size)"]),
        ["a method of the same name in another product"] = new(Check("Assert.AreEqual(0, FromOld.Rate(x));"), ["Goods.Rates.Of(int) in Goods.Old.dll"]),
        ["the method of that name in this product"] = new(Check("Assert.AreEqual(x, FromNew.Rate(x));"), ["+Goods.Rates.Of(int) in Goods.dll"]),

        // ---- 답 ----
        ["blank objects of .NET"] = new(Check("Assert.AreEqual(new Version(), BlankObject.Version()); Assert.IsNull(BlankObject.Document().Root); Assert.AreEqual(0L, BlankObject.Bytes().Length);"),
            ["Goods.BlankObject.Bytes()", "Goods.BlankObject.Document()", "Goods.BlankObject.Version()"]),
        ["objects of .NET that are not blank"] = new(Check("Assert.AreEqual(1, FilledObject.Version().Major); Assert.IsNotNull(FilledObject.Document().Root); Assert.AreEqual(1L, FilledObject.Bytes().Length);"),
            ["+Goods.FilledObject.Bytes()", "+Goods.FilledObject.Document()", "+Goods.FilledObject.Version()"]),
        // 작업에 담긴 열거는 감싸 돌려줄 수 없다. 그래도 하나도 내지 않은 것은 빈 값이다.
        ["a sequence in a task that gives nothing"] = new(Check("Assert.IsEmpty(await Later.Above([1, 2], 100)); Assert.IsEmpty(await Later.Below([1, 2], 0));" + End),
            ["Goods.Later.Above(int[], int)", "Goods.Later.Below(int[], int)", AtTheEnd]),
        ["a sequence in a task that gives some"] = new(Check("Assert.HasCount(1, await Later.Above([1, 2], 1)); Assert.HasCount(1, await Later.Below([1, 2], 2));" + End),
            ["+Goods.Later.Above(int[], int)", "+Goods.Later.Below(int[], int)", AtTheEnd]),
        // 형식 인자가 답이어도 default stub은 부를 때의 형식의 빈 물건을 낸다. 빈 물건을 받아 그대로 돌려준 것은 그것과 같다.
        ["the very object of .NET that it was given"] = new(Check("var one = new Version(); Assert.AreSame(one, Shelf.Pick(one)); Assert.AreSame(one, new Box<Version>(one).Open()); Assert.AreSame(one, await Shelf.PickLater(one));"),
            ["Goods.Box<T>.Open()", "Goods.Shelf.Pick<T>(T)", "Goods.Shelf.PickLater<T>(T)"]),
        // 받은 바로 그 열거인지 묻는 property는 답을 보는 코드로는 떨어진다. 그래도 다른 메서드가 늘 빈 값만 냈다는 것은 알린다.
        ["blank beside the very sequence it gave"] = new(Up + Check("var all = Up(x); Assert.AreEqual(0, Blank.Number()); Assert.AreSame(all, Kept.Pass(all)); Assert.AreEqual(x, Kept.Pass(all).Count());"),
            ["Goods.Blank.Number()", "+Goods.Kept.Pass(IEnumerable<int>)"]),
        ["blank after the very sequence it gave"] = new(Up + Check("var all = Up(x); Assert.AreSame(all, Kept.Pass(all)); Assert.AreEqual(x, Kept.Pass(all).Count()); Assert.AreEqual(0, Blank.Number());"),
            ["Goods.Blank.Number()", "+Goods.Kept.Pass(IEnumerable<int>)"]),

        // ---- 테스트 코드가 직접 부른 것 ----
        ["from everywhere"] = new("readonly int field = From.Field(1); static readonly int kept = From.StaticField(1); static IEnumerable<int> Walk(int x) { yield return From.Iterator(x); } " + Check("""
            int Local(int y) => From.LocalFunction(y);
            Func<int, int> lambda = y => From.Lambda(y);
            var threaded = 0;
            var thread = new Thread(() => threaded = From.Thread(x));
            thread.Start();
            thread.Join();
            var all = field + kept + Walk(x).Single() + Local(x) + lambda(x) + threaded + Helper.Call(x) + Library.Call(x) + new[] { x }.Select(From.MethodGroup).Single() + await Task.Run(() => From.Task(x));
            await Task.Yield();
            Assert.AreEqual(4 + 9 * (x + 1), all + From.AfterAWait(x));
            """),
            ["+Goods.From.AfterAWait(int)", "+Goods.From.Field(int)", "+Goods.From.Helper(int)", "+Goods.From.Iterator(int)", "+Goods.From.Lambda(int)", "+Goods.From.Library(int)", "+Goods.From.LocalFunction(int)", "+Goods.From.MethodGroup(int)", "+Goods.From.StaticField(int)", "+Goods.From.Task(int)", "+Goods.From.Thread(int)"]),
        ["through an interface and a base class"] = new(Check("""
            IClock wall = new Wall(), stopped = new Stopped(), fake = new Fake();
            Vehicle truck = new Truck();
            Assert.AreEqual(16 + x, wall.Now() + stopped.Now() + fake.Now() + truck.Wheels() + x);
            """),
            ["Goods.Stopped.Now()", "+Goods.Truck.Wheels()", "+Goods.Wall.Now()"]),
        ["the product calls the product"] = new(Check("Assert.AreEqual(x + 3, Shelf.Outer(x));"), ["+Goods.Shelf.Outer(int)"]),
        ["methods without an answer"] = new(Check("var order = new Order(x); order.Pay(1); await order.SaveAsync(); await order.CloseAsync(); Assert.AreEqual(x, order.Number);"), []),
        ["only throws"] = new(Check("Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Numbers.Positive(-x)); await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => Numbers.PositiveAsync(-x));"), []),
        ["kept by the static constructor of the product"] = new(Check("Assert.IsTrue(Store.Rates.Base + x + 100 > 0);"), []),

        // ---- 틀리게 한 본문이 돌지 않은 것 ----
        ["never calls the product"] = new(Check("Assert.IsTrue(x > 0);"), [], Ran: false),
        ["calls it on a path that is not taken"] = new(Check("if (x > 1000) Shelf.Price(x); Assert.IsTrue(x > 0);"), [], Ran: false),
        ["a constructor and an automatic property"] = new(Check("Assert.AreEqual(x, new Order(x).Number);"), [], Ran: false),

        // ---- 빈 값 ----
        [AllBlank] = new(Check(EachOf("Blank", 0)), [.. Answers.Select(a => "Goods.Blank." + a)]),
        [AllFilled] = new(Check(EachOf("Filled", 1)), [.. Answers.Select(a => "+Goods.Filled." + a)]),
        ["other blank answers"] = new(Check("_ = OtherBlank.Heir(); _ = OtherBlank.Zero(); Assert.IsTrue(OtherBlank.Unmade().IsDefault);"), ["Goods.OtherBlank.Heir()", "Goods.OtherBlank.Unmade()", "Goods.OtherBlank.Zero()"]),
        // 다른 답이 없는 것을 늘 빈 값이라고 하면 맞는 property가 영영 증명되지 않는다.
        ["types that have only one value"] = new(Check("Assert.AreEqual(x + 1, Calculator.Create().Next(x)); Assert.AreEqual(Unit.Done(x), await Unit.DoneLater(x)); Assert.IsNotNull(Unit.Mark());"), ["+Goods.Calculator.Create()", "+Goods.Calculator.Next(int)", "+Goods.Unit.Done(int)", "+Goods.Unit.DoneLater(int)", "+Goods.Unit.Mark()"]),
        // 처음도 마지막도 아닌 한 번이면 된다.
        ["not blank only once"] = new(Check("var found = 0; for (var i = 0; i < 10; i++) if (Shelf.IsThree(i)) found++; Assert.AreEqual(1, found);"), ["+Goods.Shelf.IsThree(int)"]),
        ["sees an answer and then fails"] = new(Check("Assert.AreEqual(x + 1, Shelf.Price(x)); Assert.Fail(\"always\");"), [AtTheEnd], Why: Unasked.FailsAlone),

        // ---- 알아보는 것이 원래 코드를 바꾸지 않는다: 바꾸면 여기서 떨어진다 ----
        ["hands out its own objects"] = new(Check("Assert.AreSame(Kept.All(), Kept.All()); Assert.IsInstanceOfType<List<int>>(Kept.All()); Assert.AreSame(Kept.Later(), Kept.Later());" + End), ["+Goods.Kept.All()", "+Goods.Kept.Later()", AtTheEnd]),
        ["a reference to its own place"] = new(Check("Kept.Slot(x % 3) = x; Assert.AreEqual(x, Kept.Slot(x % 3));" + End), ["+Goods.Kept.Slot(int)", AtTheEnd]),
        ["walks a sequence once and only as far as asked"] = new(Check("""
            var (started, made) = (Kept.Started, Kept.Made);
            var all = Kept.Naturals();
            Assert.AreEqual(started, Kept.Started);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, all.Take(3).ToArray());
            Assert.AreEqual((started + 1, made + 3), (Kept.Started, Kept.Made));
            CollectionAssert.AreEqual(new[] { made + 4, made + 5 }, Kept.Stamps().Take(2).ToArray());
            Assert.AreEqual(made + 5, Kept.Made);
            """ + End), ["+Goods.Kept.Naturals()", "+Goods.Kept.Stamps()", AtTheEnd]),
        ["takes a value once"] = new(Check("Assert.AreEqual(x, await Kept.Pooled(x));" + End), ["+Goods.Kept.Pooled(int)", AtTheEnd]),
        // 거르개는 제품의 finally보다 먼저 돈다. 잡았다가 다시 던지면 차례가 바뀐다.
        ["throws the same way"] = new(Check("var open = 0; try { Kept.Busy(x); } catch (InvalidOperationException error) when ((open = Kept.Open) > 0 && error.Message == \"busy \" + x) { } Assert.AreEqual(1, open);" + End), [AtTheEnd]),
        ["calls at once from many threads"] = new(Check("Parallel.For(0, 1000, i => Assert.AreEqual(i + 1, Shelf.Price(i)));" + End), [AtTheEnd]),
        // 재 보니(Windows, Debug) 메서드의 끝에서 하나를 부르는 것은 깊이가 그대로이고, 부름마다 하나를 더 거치면 0.56배다. 한도 2/3는 그 사이다.
        ["goes down as deep"] = new(Down + " " + Check("var own = Down(0); Assert.IsGreaterThan(1000, own); Assert.IsGreaterThanOrEqualTo(own * 2 / 3, Kept.Down(0));" + End), ["+Goods.Kept.Down(int)", AtTheEnd]),
    };

    /// <summary>답의 빈 값을 보는 두 줄.</summary>
    const string AllBlank = "blank answers", AllFilled = "answers that are not blank";

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => Judged(ProductBuild.Debug, Rows.Keys)), Optimized = new(() => Judged(ProductBuild.RuntimeAsync, [AllBlank, AllFilled]));

    static IReadOnlyList<FreshVerdict> Judged(ProductBuild build, IEnumerable<string> ids)
    {
        byte[] goods = StubbedProduct.Compile("Goods", Goods, build), old = StubbedProduct.Compile("Goods.Old", OldGoods, build);
        // 앱의 코드에서 Goods.Rates라고 쓰면 어느 것인지 알 수 없다. 하나만 참조하는 테스트 프로젝트가 저마다 부른다.
        AddedAssembly Calling(string name, byte[] product) => new(name, TestApps.Compile(name, $"public static class {name} {{ public static int Rate(int x) => Goods.Rates.Of(x); }}", [product]), IsProduct: false);
        using var app = new FreshApp(TestFramework.MSTest, "using System.Threading;\nusing Goods;\n" + CodeOf(ids.Select(static id => (id, Rows[id].Members))) + Beside, library: Library,
            added: [new("Goods", goods, IsProduct: true), new("Goods.Old", old, IsProduct: true), Calling("FromNew", goods), Calling("FromOld", old)]);
        return app.Judge();
    }

    public static IEnumerable<string> Names => Rows.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Tells_what_a_property_called(string id) => AssertTold(id, Verdicts.Value);

    /// <summary>최적화한 빌드이고, async를 컴파일러가 아니라 런타임이 맡는다. 같은 소스라도 본문의 모양이 다르다.</summary>
    [TestMethod]
    [DataRow(AllBlank)]
    [DataRow(AllFilled)]
    public void Tells_the_same_of_an_optimized_build(string id) => AssertTold(id, Optimized.Value);

    static void AssertTold(string id, IReadOnlyList<FreshVerdict> verdicts)
    {
        var (row, one) = (Rows[id], verdicts.Single(v => v.Id == id));
        Assert.AreEqual(row.Why, one.Why, Shown([one]));
        Assert.AreEqual(string.Join('\n', row.Called.Order(StringComparer.Ordinal)), string.Join('\n', one.Called.Select(c => (c.GaveNonBlank ? "+" : "") + c.Name).Order(StringComparer.Ordinal)), Shown([one]));
        CollectionAssert.AreEqual(row.Why is null ? new[] { row.Ran, row.Ran } : [], one.Stubs.Select(s => s.WrongCodeRan).ToArray(), "Whether wrong code ran.");
    }

    /// <summary>
    /// 메서드의 온갖 모양(<see cref="StubbedShapes"/>)을 부르는 걸음 100개쯤이, 고치지 않은 제품과 글자까지 같은 답을 준다. 원래 코드로 부른 프로세스가 여럿이면 모두 같다.
    /// 걸음 가운데 하나가 async void를 부르므로 사례 밖에서 돌린다: 사례 안에서는 엔진이 그것을 실패로 본다(Q428).
    /// </summary>
    [TestMethod]
    [DataRow(ProductBuild.Debug)]
    [DataRow(ProductBuild.RuntimeAsync)]
    public void Looking_changes_no_answer_of_any_shape(ProductBuild build)
    {
        var product = StubbedProduct.Compile("Shapes", StubbedShapes.Product, build);
        var driver = StubbedProduct.Compile("Driving", StubbedShapes.Driver, references: product);
        string[] expected;
        using (var plain = new StubbedProduct(product, driver)) expected = (string[])plain.Call("Driving.Drive", "Run")!;
        var answers = Directory.CreateTempSubdirectory("proofmark-shapes-");
        try
        {
            var steps = $"{Mark} public void P() {{ var lines = Driving.Drive.Run(); if (Numbers.Twice(1) == 2) File.WriteAllLines(Path.Combine({SymbolDisplay.FormatLiteral(answers.FullName, quote: true)}, Environment.ProcessId + \".txt\"), lines); Prop.Check(d => {{ var x = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(x + x, Numbers.Twice(x)); }}); }}";
            using var app = new FreshApp(TestFramework.MSTest, CodeOf(("every shape", steps)), added: [new("Shapes", product, IsProduct: true), new("Driving", driver, IsProduct: false)]);
            var one = app.Judge().Single();
            Assert.IsNull(one.Why, Shown([one]));
            var files = answers.GetFiles();
            Assert.IsNotEmpty(files);
            foreach (var file in files)
            {
                var actual = File.ReadAllLines(file.FullName);
                CollectionAssert.AreEqual(expected, actual, string.Join('\n', expected.Zip(actual).Where(l => l.First != l.Second).Select(l => $"  expected {l.First}\n  actual   {l.Second}")));
            }

            Assert.IsNotEmpty(one.Called, "The steps call the product.");
        }
        finally
        {
            answers.Delete(recursive: true);
        }
    }
}
