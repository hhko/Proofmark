using System.Globalization;
using System.Reflection;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 틀린 답의 모양(<see cref="EngineStubs"/>): 부르는 쪽이 답을 볼 수 있어야 맞는 테스트가 단언으로 막힌다. null이나 null 참조를 주면 단언 앞에서 <see cref="NullReferenceException"/>으로 끝나, 맞는 테스트의 증명이
/// 막힌다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>제네릭 T의 자리에 든 값은 두 stub 모두 기본값이다(참조 형식이면 null). T가 int인 줄은 본문을 만들 때 알 수 없다. 값으로 돌려주는 T와 같은 규칙이다.</item>
/// <item>새 자리에 쓴 것은 제품의 상태를 바꾸지 않는다.</item>
/// <item>빈 열거자는 원소가 없고, 버려도 되고, 두 번 버려도 된다.</item>
/// <item>빈 값을 만들 수 없는 답(원소가 ref struct인 열거자와 컬렉션)은 null이다. T가 ref struct일 수 있는 메서드(<c>allows ref struct</c>)를 보통의 T로 부를 때의 답은 정하지 않는다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubValuesTests
{
    /// <summary>부르는 쪽을 컴파일한다. <paramref name="lines"/>는 답을 글로 적는 식들이고, 예외로 끝난 줄에는 예외의 형식을 적는다.</summary>
    static byte[] Driver(IEnumerable<byte[]> product, params IEnumerable<string> lines) => StubbedProduct.Compile("Driving", $$"""
        namespace Driving;

        using System.Collections;
        using System.Collections.Generic;
        using System.Runtime.CompilerServices;
        using System.Text.Json;
        using Shop;

        public static class Drive
        {
            public static string Run() => string.Join("\n", (IEnumerable<string>)[{{string.Join(", ", lines.Select(line => $"Try(() => {line})"))}}]);

            static string Try(Func<string> line)
            {
                try { return line(); }
                catch (Exception e) { return e.GetType().Name; }
            }

            static int Count<T>(IAsyncEnumerator<T> items)
            {
                return Go().WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();

                async Task<int> Go()
                {
                    var count = 0;
                    while (await items.MoveNextAsync()) count++;
                    await items.DisposeAsync();
                    await items.DisposeAsync();
                    return count;
                }
            }
        }
        """, references: product);

    /// <summary>제품의 모든 메서드를 <paramref name="way"/>대로 돌려, 부르는 쪽이 적은 줄들을 준다. <paramref name="others"/>는 제품이 참조하는 고치지 않은 어셈블리다.</summary>
    static string Run(byte[] stub, byte[] driver, int way, params IEnumerable<byte[]> others)
    {
        using StubbedProduct loaded = new([driver, stub, .. others]) { Way = _ => way };
        return (string)loaded.Call("Driving.Drive", "Run")!;
    }

    // ---- ref 반환 ----

    const string Places = """
        namespace Shop;

        using System.Collections.Generic;
        using System.Text.Json;

        public static class Places
        {
            public static int Size(int[] items) => items.Length;
            public static ref int Number(int[] items) => ref items[1];
            public static ref T At<T>(T[] items, int index) => ref items[index];
            public static ref List<T> Row<T>(List<T>[] rows) => ref rows[0];
            public static ref DateTime Day(DateTime[] days) => ref days[0];
            public static ref T Any<T>(ref T place) where T : allows ref struct => ref place;
            public static ref Span<int> Window(ref Span<int> window) => ref window;
            public static ref Utf8JsonReader Json(ref Utf8JsonReader reader) => ref reader;
        }

        public sealed class Cell<T>(T first)
        {
            public T Value = first;
            public ref T Slot => ref Value;
        }

        public readonly ref struct View<T>(Span<T> items)
        {
            readonly Span<T> items = items;
            public ref T this[int index] => ref items[index];
        }
        """;

    /// <summary>줄마다: 부르는 식, 원래 답, 두 stub의 답.</summary>
    static readonly (string Line, string Original, string Zero, string Minus)[] PlacesLines =
    [
        ("$\"size {Places.Size([5, 6])}\"", "size 2", "size 0", "size -1"),
        ("$\"int {Places.Number([5, 6])}\"", "int 6", "int 0", "int -1"),
        ("$\"T of int {Places.At((int[])[5, 6], 1)}\"", "T of int 6", "T of int 0", "T of int 0"),
        ("$\"T of string '{Places.At((string[])[\"a\"], 0)}'\"", "T of string 'a'", "T of string ''", "T of string ''"),
        ("$\"T of the type {new Cell<int>(7).Slot}\"", "T of the type 7", "T of the type 0", "T of the type 0"),
        ("$\"T of a ref struct {new View<int>((int[])[5, 6])[0]}\"", "T of a ref struct 5", "T of a ref struct 0", "T of a ref struct 0"),
        ("$\"list of T {Places.Row<int>([[1, 2]]).Count}\"", "list of T 2", "list of T 0", "list of T 0"),
        ("$\"day {Places.Day([new(2026, 1, 1)]).Year}\"", "day 2026", "day 1", "day 1"),
        ("{ int[] numbers = [5, 6]; Places.At(numbers, 1) = 60; Cell<string> cell = new(\"old\"); cell.Slot = \"new\"; return $\"written {numbers[1]} {cell.Value}\"; }", "written 60 new", "written 6 old", "written 6 old"),
        ("{ var number = 7; return $\"T that may be a ref struct, null {Unsafe.IsNullRef(ref Places.Any(ref number))}\"; }", "T that may be a ref struct, null False", "T that may be a ref struct, null True", "T that may be a ref struct, null True"),
        ("{ Span<int> window = [1, 2, 3]; return $\"T of Span, null {Unsafe.IsNullRef(ref Places.Any(ref window))}\"; }", "T of Span, null False", "T of Span, null True", "T of Span, null True"),
        ("{ Span<int> window = [1, 2, 3]; return $\"Span, null {Unsafe.IsNullRef(ref Places.Window(ref window))}\"; }", "Span, null False", "Span, null True", "Span, null True"),
        ("{ Utf8JsonReader json = new(\"12\"u8); return $\"Utf8JsonReader, null {Unsafe.IsNullRef(ref Places.Json(ref json))}\"; }", "Utf8JsonReader, null False", "Utf8JsonReader, null True", "Utf8JsonReader, null True"),
    ];

    /// <summary>원래 본문이 준 자리가 받은 그 자리인지. 쓰면 제 것이 바뀐다.</summary>
    static readonly string[] PlacesUses =
    [
        "{ var number = 7; Places.Any(ref number) = 8; return $\"{number}\"; }",
        "{ Span<int> window = [1, 2, 3]; Places.Any(ref window) = window[1..]; Places.Window(ref window) = window[1..]; return $\"{window.Length}\"; }",
        "{ Utf8JsonReader json = new(\"12\"u8); Places.Json(ref json).Read(); return $\"{json.GetInt32()}\"; }",
    ];

    static readonly Lazy<(byte[] Lines, byte[] Uses, IReadOnlyDictionary<string, byte[]> Stubs)> PlacesImages = new(() =>
    {
        var product = StubbedProduct.Compile("Places", Places);
        return (Driver([product], PlacesLines.Select(l => l.Line)), Driver([product], PlacesUses), StubbedProduct.StubsOf(product));
    });

    /// <summary>
    /// 제네릭 <c>ref T</c>의 틀린 답은 빈 값이 든 새 자리다. ref struct는 배열에 담을 수 없어 그런 자리를 만들지 않고 null 참조를 준다: T가 ref struct일 수 있거나(<c>allows ref struct</c>), 형식이 제품 밖의
    /// ref struct인 것(<c>Utf8JsonReader</c>)도 그렇다.
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Ref_answer_is_a_place_with_the_empty_value(string stub)
    {
        var expected = string.Join('\n', PlacesLines.Select(l => stub == EngineStubs.Default ? l.Zero : l.Minus));
        Assert.AreEqual(expected, Run(PlacesImages.Value.Stubs[stub], PlacesImages.Value.Lines, ResultFormat.WayBlank), "blank");
        Assert.AreEqual(expected, Run(PlacesImages.Value.Stubs[stub], PlacesImages.Value.Lines, ResultFormat.WaySwapped), "swapped");
    }

    /// <summary>ref를 돌려주는 메서드의 원래 본문은 그대로 돌고, 준 자리는 받은 그 자리다. 붙인 본문에 런타임이 받아들이지 않는 것이 하나라도 있으면 원래 본문까지 돌지 않는다.</summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Ref_answer_is_the_real_place_when_original_or_kept(string stub)
    {
        foreach (var way in (int[])[ResultFormat.WayOriginal, ResultFormat.WayKept])
        {
            Assert.AreEqual(string.Join('\n', PlacesLines.Select(l => l.Original)), Run(PlacesImages.Value.Stubs[stub], PlacesImages.Value.Lines, way), $"way {way}");
            Assert.AreEqual("8\n1\n12", Run(PlacesImages.Value.Stubs[stub], PlacesImages.Value.Uses, way), $"way {way}, written through");
        }
    }

    /// <summary>
    /// 부호 있는 수를 ref로만 돌려주는 제품에도 음수를 주는 stub이 있다. 그런 메서드를 세지 않으면 제품에 기본값의 stub만 남아, 0을 돌려주는 구현과 구별하지 못한다.
    /// </summary>
    [TestMethod]
    [DataRow("public static ref int First(int[] items) => ref items[0];")]
    [DataRow("public static ref readonly int First(int[] items) => ref items[0];")]
    [DataRow("public static ref decimal First(decimal[] items) => ref items[0];")]
    public void Signed_numbers_by_ref_have_a_negative_stub(string method)
    {
        var product = StubbedProduct.Compile("Referred", $$"""
            namespace Shop;

            public static class Store
            {
                {{method}}
            }
            """);

        var stubs = StubbedProduct.StubsOf(product);

        CollectionAssert.AreEquivalent((string[])[EngineStubs.Default, EngineStubs.Negative], stubs.Keys.ToArray());
        foreach (var (name, answer) in ((string, int)[])[(EngineStubs.Default, 0), (EngineStubs.Negative, -1)])
        {
            using StubbedProduct loaded = new(stubs[name]) { Way = static _ => ResultFormat.WayBlank };
            var first = loaded.Type("Shop.Store").GetMethod("First")!;
            var items = Array.CreateInstance(first.GetParameters()[0].ParameterType.GetElementType()!, 1);
            Assert.AreEqual(answer, Convert.ToInt32(StubbedProduct.Call(first, null, items), CultureInfo.InvariantCulture), name);
        }
    }

    // ---- 열거자 ----

    /// <summary>
    /// 열거자(<c>IEnumerator&lt;T&gt;</c>, <c>IEnumerator</c>, <c>IAsyncEnumerator&lt;T&gt;</c>)는 빈 것이다. 사용자가 쓴 컬렉션을 도는 foreach는 GetEnumerator를 부르므로, null이면 단언 앞에서 끝난다.
    /// </summary>
    [TestMethod]
    [DataRow(ProductBuild.Debug)]
    [DataRow(ProductBuild.RuntimeAsync)]
    public void Enumerators_are_empty(ProductBuild build)
    {
        var product = StubbedProduct.Compile("Bags", """
            namespace Shop;

            using System.Collections;
            using System.Collections.Generic;
            using System.Threading;

            public sealed class Bag<T>(params T[] items) : IEnumerable<T>
            {
                public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)items).GetEnumerator();
                IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();
            }

            public sealed class Feed : IAsyncEnumerable<int>
            {
                public async IAsyncEnumerator<int> GetAsyncEnumerator(CancellationToken token = default)
                {
                    await Task.Yield();
                    yield return 1;
                    yield return 2;
                }
            }

            public static class Cursors
            {
                public static IEnumerator<KeyValuePair<string, int>> Pairs() { yield return new("a", 1); }
                public static IEnumerator Old() { yield return 1; }
                public static IAsyncEnumerator<T> Later<T>(IAsyncEnumerable<T> all) => all.GetAsyncEnumerator();
            }
            """, build);
        var driver = Driver([product],
            "{ var count = 0; foreach (var item in new Bag<string>(\"a\", \"b\")) count++; return $\"IEnumerator<T> {count}\"; }",
            "{ var count = 0; foreach (var item in (IEnumerable)new Bag<int>(1, 2, 3)) count++; return $\"IEnumerator {count}\"; }",
            "{ var count = 0; using var pairs = Cursors.Pairs(); while (pairs.MoveNext()) count++; pairs.Dispose(); return $\"IEnumerator<KeyValuePair> {count}\"; }",
            "{ var count = 0; for (var cursor = Cursors.Old(); cursor.MoveNext();) count++; return $\"an iterator {count}\"; }",
            "$\"IAsyncEnumerator<int> {Count(new Feed().GetAsyncEnumerator())}\"",
            "$\"IAsyncEnumerator<T> {Count(Cursors.Later(new Feed()))}\"");
        var stub = StubbedProduct.StubsOf(product)[EngineStubs.Default];

        foreach (var way in (int[])[ResultFormat.WayOriginal, ResultFormat.WayKept])
            Assert.AreEqual("IEnumerator<T> 2\nIEnumerator 3\nIEnumerator<KeyValuePair> 1\nan iterator 1\nIAsyncEnumerator<int> 2\nIAsyncEnumerator<T> 2", Run(stub, driver, way), $"way {way}");
        foreach (var way in (int[])[ResultFormat.WayBlank, ResultFormat.WaySwapped])
            Assert.AreEqual("IEnumerator<T> 0\nIEnumerator 0\nIEnumerator<KeyValuePair> 0\nan iterator 0\nIAsyncEnumerator<int> 0\nIAsyncEnumerator<T> 0", Run(stub, driver, way), $"way {way}");
    }

    // ---- 빈 값을 만들기 어려운 답 ----

    /// <summary>
    /// 원소가 ref struct인 열거자와 컬렉션은 빈 목록에서 얻을 수 없으므로 null이다. 배열은 차원이 아무리 많아도 빈 것이다. 본문 앞에 붙인 코드를 런타임이 받아들이지 않으면 원래 본문까지 돌지 않으므로, 드문 형식이라도
    /// 원래 답은 그대로 나와야 한다.
    /// </summary>
    [TestMethod]
    public void Answers_that_are_hard_to_make_empty_leave_the_body_running()
    {
        var product = StubbedProduct.Compile("Rare", """
            namespace Shop;

            using System.Collections;
            using System.Collections.Generic;

            public sealed class Letters(string text) : IEnumerable<ReadOnlySpan<char>>, IEnumerator<ReadOnlySpan<char>>
            {
                int at = -1;
                public IEnumerator<ReadOnlySpan<char>> GetEnumerator() => this;
                IEnumerator IEnumerable.GetEnumerator() => this;
                public ReadOnlySpan<char> Current => text.AsSpan(at, 1);
                object IEnumerator.Current => "";
                public bool MoveNext() => ++at < text.Length;
                public void Reset() => at = -1;
                public void Dispose() { }
            }

            public static class Rare
            {
                static readonly int[,,,,,,,,,] Ten = new int[1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
                public static IEnumerable<ReadOnlySpan<char>> Split(string text) => new Letters(text);
                public static IEnumerable<T> Same<T>(IEnumerable<T> all) where T : allows ref struct => all;
                public static IEnumerator<T> Walk<T>(IEnumerable<T> all) where T : allows ref struct => all.GetEnumerator();
                public static int[,,,,,,,,,] Cells() => Ten;
                public static ref int[,,,,,,,,,] Place(int[][,,,,,,,,,] all) => ref all[0];
            }
            """);
        var driver = Driver([product],
            "{ var count = 0; foreach (var letter in new Letters(\"ab\")) count += letter.Length; return $\"IEnumerator of spans {count}\"; }",
            "{ var count = 0; foreach (var letter in Rare.Split(\"ab\")) count += letter.Length; return $\"IEnumerable of spans {count}\"; }",
            "{ var count = 0; foreach (var letter in Rare.Same(Rare.Split(\"ab\"))) count += letter.Length; return $\"IEnumerable<T> of spans {count}\"; }",
            "{ var count = 0; for (var letters = Rare.Walk(Rare.Split(\"ab\")); letters.MoveNext();) count++; return $\"IEnumerator<T> of spans {count}\"; }",
            "$\"ten dimensions {Rare.Cells().Rank} {Rare.Cells().Length}\"",
            "$\"place of ten dimensions {Rare.Place([new int[1, 1, 1, 1, 1, 1, 1, 1, 1, 1]]).Length}\"");
        var stub = StubbedProduct.StubsOf(product)[EngineStubs.Default];

        foreach (var way in (int[])[ResultFormat.WayOriginal, ResultFormat.WayKept])
            Assert.AreEqual("IEnumerator of spans 2\nIEnumerable of spans 2\nIEnumerable<T> of spans 2\nIEnumerator<T> of spans 2\nten dimensions 10 1\nplace of ten dimensions 1", Run(stub, driver, way), $"way {way}");
        foreach (var way in (int[])[ResultFormat.WayBlank, ResultFormat.WaySwapped])
            Assert.AreEqual("NullReferenceException\nNullReferenceException\nNullReferenceException\nNullReferenceException\nten dimensions 10 0\nplace of ten dimensions 0", Run(stub, driver, way), $"way {way}");
    }

    /// <summary>
    /// 패키지의 구조체는 정의를 찾지 못할 수 있고, 그러면 ref struct인지 모른다. 보통의 구조체가 훨씬 흔하므로 그것을 담은 목록과 열거자는 여전히 빈 것이다. ref로 돌려주는 자리는 배열로 만드는데, ref struct라면 배열 때문에
    /// 원래 본문까지 돌지 못한다. 그래서 모르는 형식의 자리는 null 참조다.
    /// </summary>
    [TestMethod]
    public void Structs_whose_definition_is_missing_have_empty_lists_and_no_place()
    {
        var package = StubbedProduct.Compile("Package", """
            namespace Shop;

            public readonly record struct Money(int Cents);

            public ref struct Reader(ReadOnlySpan<char> text)
            {
                public readonly ReadOnlySpan<char> Text = text;
                public int At;
            }
            """);
        var product = StubbedProduct.Compile("Purse", """
            namespace Shop;

            using System.Collections.Generic;

            public static class Purse
            {
                public static IEnumerable<Money> All(Money[] coins) => coins;
                public static IEnumerator<Money> Walk(Money[] coins) => All(coins).GetEnumerator();
                public static async IAsyncEnumerable<Money> Later(Money[] coins) { await Task.Yield(); foreach (var coin in coins) yield return coin; }
                public static ref Money First(Money[] coins) => ref coins[0];
                public static ref Reader Same(ref Reader reader) => ref reader;
            }
            """, references: package);
        var driver = Driver([product, package],
            "{ var count = 0; foreach (var coin in Purse.All([new(5), new(6)])) count++; return $\"IEnumerable {count}\"; }",
            "{ var count = 0; for (var coins = Purse.Walk([new(5), new(6)]); coins.MoveNext();) count++; return $\"IEnumerator {count}\"; }",
            "$\"IAsyncEnumerable {Count(Purse.Later([new(5), new(6)]).GetAsyncEnumerator())}\"",
            "{ Money[] coins = [new(5)]; Purse.First(coins) = new(7); return $\"place {coins[0].Cents}\"; }",
            "{ Reader reader = new(\"ab\"); Purse.Same(ref reader).At = 7; return $\"place of a ref struct {reader.At}\"; }");
        var stub = StubbedProduct.StubsOf(product)[EngineStubs.Default];

        foreach (var way in (int[])[ResultFormat.WayOriginal, ResultFormat.WayKept])
            Assert.AreEqual("IEnumerable 2\nIEnumerator 2\nIAsyncEnumerable 2\nplace 7\nplace of a ref struct 7", Run(stub, driver, way, package), $"way {way}");
        foreach (var way in (int[])[ResultFormat.WayBlank, ResultFormat.WaySwapped])
            Assert.AreEqual("IEnumerable 0\nIEnumerator 0\nIAsyncEnumerable 0\nNullReferenceException\nNullReferenceException", Run(stub, driver, way, package), $"way {way}");
    }

    // ---- 인자로 나가는 답 ----

    /// <summary>[In, Out]을 붙인 ref 인자도 ref 인자다. 답을 바꾸면 부르기 전의 값으로 돌아온다: 고친 값이 남으면 부르는 쪽이 원래 답을 하나 본다.</summary>
    [TestMethod]
    public void Marshalled_ref_arguments_return_to_their_values_when_swapped()
    {
        var product = StubbedProduct.Compile("Marshalled", """
            namespace Shop;

            using System.Runtime.InteropServices;

            public static class Marshalled
            {
                public static int Bump([In, Out] ref int value, ref int plain, [Out] out int made)
                {
                    made = 5;
                    plain++;
                    return ++value;
                }
            }
            """);
        var stubs = StubbedProduct.StubsOf(product);

        Assert.AreEqual((8, 8, 3, 5), Bump(EngineStubs.Default, ResultFormat.WayOriginal));
        Assert.AreEqual((8, 8, 3, 5), Bump(EngineStubs.Default, ResultFormat.WayKept));
        Assert.AreEqual((0, 7, 2, 0), Bump(EngineStubs.Default, ResultFormat.WaySwapped));
        Assert.AreEqual((-1, 7, 2, 0), Bump(EngineStubs.Negative, ResultFormat.WaySwapped));
        Assert.AreEqual((0, 7, 2, 0), Bump(EngineStubs.Default, ResultFormat.WayBlank));

        (int Answer, int Value, int Plain, int Made) Bump(string stub, int way)
        {
            using StubbedProduct loaded = new(stubs[stub]) { Way = _ => way };
            object?[] arguments = [7, 2, 9];
            var answer = (int)loaded.Call("Shop.Marshalled", "Bump", arguments)!;
            return (answer, (int)arguments[0]!, (int)arguments[1]!, (int)arguments[2]!);
        }
    }
}
