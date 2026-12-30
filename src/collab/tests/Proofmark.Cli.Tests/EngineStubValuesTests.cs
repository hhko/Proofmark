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
/// <item>.NET의 컬렉션이 주는 구조체 열거자, 사전의 키와 값의 모음, 배열의 조각은 두 stub 모두 빈 컬렉션의 것이다. 제품이나 패키지가 만든 구조체 열거자는 어떻게 비우는지 몰라 기본값이고, 여기서 정하지 않는다.</item>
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

            /// 아직 끝나지 않은 일을 기다리게 한 뒤, 그 일을 답 5로 끝낸다.
            static string Wait(Func<Task<int>, Task<string>> go)
            {
                TaskCompletionSource<int> work = new();
                var waiting = go(work.Task);
                work.SetResult(5);
                return waiting.WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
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

    /// <summary>
    /// .NET의 컬렉션이 주는 구조체 열거자, 사전의 키와 값의 모음, 배열의 조각은 빈 컬렉션의 것이다. 그 기본값은 어느 컬렉션의 것도 아니어서 쓰는 순간 예외다. 사용자가 쓴 컬렉션은 흔히 안에 든 목록의 열거자를 그대로
    /// 주므로(<c>public List&lt;T&gt;.Enumerator GetEnumerator() =&gt; items.GetEnumerator();</c>), 그것을 도는 맞는 테스트가 단언 앞에서 끝난다.
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Struct_enumerators_and_views_of_collections_are_empty(string stub)
    {
        var product = StubbedProduct.Compile("Views", """
            namespace Shop;

            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Text;

            public sealed record Item(string Name);

            public sealed class Bag<T>(params T[] first)
            {
                readonly List<T> items = [.. first];
                public int Count => items.Count;
                public List<T>.Enumerator GetEnumerator() => items.GetEnumerator();
            }

            public static class Views
            {
                public static List<T>.Enumerator Walk<T>(List<T> all) => all.GetEnumerator();
                public static List<Item>.Enumerator WalkItems(List<Item> all) => all.GetEnumerator();
                public static HashSet<int>.Enumerator Walk(HashSet<int> all) => all.GetEnumerator();
                public static Queue<int>.Enumerator Walk(Queue<int> all) => all.GetEnumerator();
                public static Stack<int>.Enumerator Walk(Stack<int> all) => all.GetEnumerator();
                public static LinkedList<int>.Enumerator Walk(LinkedList<int> all) => all.GetEnumerator();
                public static SortedSet<int>.Enumerator Walk(SortedSet<int> all) => all.GetEnumerator();
                public static ImmutableArray<int>.Enumerator Walk(ImmutableArray<int> all) => all.GetEnumerator();
                public static Dictionary<string, int>.Enumerator Walk(Dictionary<string, int> all) => all.GetEnumerator();
                public static Dictionary<string, int>.KeyCollection.Enumerator WalkKeys(Dictionary<string, int> all) => all.Keys.GetEnumerator();
                public static Dictionary<string, int>.ValueCollection.Enumerator WalkValues(Dictionary<string, int> all) => all.Values.GetEnumerator();
                public static SortedDictionary<string, int>.Enumerator Walk(SortedDictionary<string, int> all) => all.GetEnumerator();
                public static SortedDictionary<string, int>.KeyCollection.Enumerator WalkKeys(SortedDictionary<string, int> all) => all.Keys.GetEnumerator();
                public static SortedDictionary<string, int>.ValueCollection.Enumerator WalkValues(SortedDictionary<string, int> all) => all.Values.GetEnumerator();
                public static OrderedDictionary<string, int>.Enumerator Walk(OrderedDictionary<string, int> all) => all.GetEnumerator();
                public static OrderedDictionary<string, int>.KeyCollection.Enumerator WalkKeys(OrderedDictionary<string, int> all) => all.Keys.GetEnumerator();
                public static OrderedDictionary<string, int>.ValueCollection.Enumerator WalkValues(OrderedDictionary<string, int> all) => all.Values.GetEnumerator();
                public static PriorityQueue<string, int>.UnorderedItemsCollection.Enumerator Walk(PriorityQueue<string, int> all) => all.UnorderedItems.GetEnumerator();
                public static StringRuneEnumerator Walk(string all) => all.EnumerateRunes();
                public static StringBuilderRuneEnumerator Walk(StringBuilder all) => all.EnumerateRunes();
                public static Dictionary<string, int>.KeyCollection Keys(Dictionary<string, int> all) => all.Keys;
                public static Dictionary<string, int>.ValueCollection Values(Dictionary<string, int> all) => all.Values;
                public static SortedDictionary<string, int>.KeyCollection Keys(SortedDictionary<string, int> all) => all.Keys;
                public static SortedDictionary<string, int>.ValueCollection Values(SortedDictionary<string, int> all) => all.Values;
                public static ArraySegment<int> Middle(int[] all) => new(all, 1, 2);
                public static async Task<ArraySegment<int>> MiddleLater(int[] all) { await Task.Yield(); return new(all, 1, 2); }
            }
            """);
        const string Pairs = "<string, int> { [\"a\"] = 1, [\"b\"] = 2 }";
        AssertTwoOrNone(product, stub,
        [
            ("List<T>.Enumerator in foreach", "foreach (var item in new Bag<string>(\"a\", \"b\")) count++;"),
            ("List<T>.Enumerator", Walk("Views.Walk(new List<string> { \"a\", \"b\" })")),
            ("List<Item>.Enumerator", Walk("Views.WalkItems(new List<Item> { new(\"a\"), new(\"b\") })")),
            ("HashSet<T>.Enumerator", Walk("Views.Walk(new HashSet<int> { 1, 2 })")),
            ("Queue<T>.Enumerator", Walk("Views.Walk(new Queue<int>([1, 2]))")),
            ("Stack<T>.Enumerator", Walk("Views.Walk(new Stack<int>([1, 2]))")),
            ("LinkedList<T>.Enumerator", Walk("Views.Walk(new LinkedList<int>([1, 2]))")),
            ("SortedSet<T>.Enumerator", Walk("Views.Walk(new SortedSet<int> { 1, 2 })")),
            ("ImmutableArray<T>.Enumerator", Walk("Views.Walk(System.Collections.Immutable.ImmutableArray.Create(1, 2))")),
            ("Dictionary.Enumerator", Walk($"Views.Walk(new Dictionary{Pairs})")),
            ("Dictionary.KeyCollection.Enumerator", Walk($"Views.WalkKeys(new Dictionary{Pairs})")),
            ("Dictionary.ValueCollection.Enumerator", Walk($"Views.WalkValues(new Dictionary{Pairs})")),
            ("SortedDictionary.Enumerator", Walk($"Views.Walk(new SortedDictionary{Pairs})")),
            ("SortedDictionary.KeyCollection.Enumerator", Walk($"Views.WalkKeys(new SortedDictionary{Pairs})")),
            ("SortedDictionary.ValueCollection.Enumerator", Walk($"Views.WalkValues(new SortedDictionary{Pairs})")),
            ("OrderedDictionary.Enumerator", Walk($"Views.Walk(new OrderedDictionary{Pairs})")),
            ("OrderedDictionary.KeyCollection.Enumerator", Walk($"Views.WalkKeys(new OrderedDictionary{Pairs})")),
            ("OrderedDictionary.ValueCollection.Enumerator", Walk($"Views.WalkValues(new OrderedDictionary{Pairs})")),
            ("PriorityQueue.UnorderedItemsCollection.Enumerator", Walk("Views.Walk(new PriorityQueue<string, int>([(\"a\", 1), (\"b\", 2)]))")),
            ("StringRuneEnumerator", Walk("Views.Walk(\"ab\")")),
            ("StringBuilderRuneEnumerator", Walk("Views.Walk(new System.Text.StringBuilder(\"ab\"))")),
            ("Dictionary.KeyCollection", Each($"Views.Keys(new Dictionary{Pairs})")),
            ("Dictionary.ValueCollection", Each($"Views.Values(new Dictionary{Pairs})")),
            ("SortedDictionary.KeyCollection", Each($"Views.Keys(new SortedDictionary{Pairs})")),
            ("SortedDictionary.ValueCollection", Each($"Views.Values(new SortedDictionary{Pairs})")),
            ("ArraySegment<T>", Each("Views.Middle([1, 2, 3, 4])")),
            ("ArraySegment<T> later", Each("Views.MiddleLater([1, 2, 3, 4]).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult()")),
        ]);
    }

    /// <summary>불변 컬렉션의 구조체 열거자도 빈 것이다. 그 기본값을 돌면 ObjectDisposedException이나 NullReferenceException이다.</summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Struct_enumerators_of_immutable_collections_are_empty(string stub)
    {
        var product = StubbedProduct.Compile("Frozen", """
            namespace Shop;

            using System.Collections.Frozen;
            using System.Collections.Immutable;

            public static class Views
            {
                public static int Size(ImmutableList<int> all) => all.Count;
                public static ImmutableList<T>.Enumerator Walk<T>(ImmutableList<T> all) => all.GetEnumerator();
                public static ImmutableHashSet<int>.Enumerator Walk(ImmutableHashSet<int> all) => all.GetEnumerator();
                public static ImmutableSortedSet<int>.Enumerator Walk(ImmutableSortedSet<int> all) => all.GetEnumerator();
                public static ImmutableDictionary<int, int>.Enumerator Walk(ImmutableDictionary<int, int> all) => all.GetEnumerator();
                public static ImmutableSortedDictionary<int, int>.Enumerator Walk(ImmutableSortedDictionary<int, int> all) => all.GetEnumerator();
                public static ImmutableQueue<int>.Enumerator Walk(ImmutableQueue<int> all) => all.GetEnumerator();
                public static ImmutableStack<int>.Enumerator Walk(ImmutableStack<int> all) => all.GetEnumerator();
                public static FrozenSet<int>.Enumerator Walk(FrozenSet<int> all) => all.GetEnumerator();
                public static FrozenDictionary<int, int>.Enumerator Walk(FrozenDictionary<int, int> all) => all.GetEnumerator();
            }
            """);
        const string Make = "System.Collections.Immutable.Immutable";
        AssertTwoOrNone(product, stub,
        [
            ("ImmutableList<T>.Enumerator", Walk($"Views.Walk({Make}List.Create(1, 2))")),
            ("ImmutableHashSet<T>.Enumerator", Walk($"Views.Walk({Make}HashSet.Create(1, 2))")),
            ("ImmutableSortedSet<T>.Enumerator", Walk($"Views.Walk({Make}SortedSet.Create(1, 2))")),
            ("ImmutableDictionary.Enumerator", Walk($"Views.Walk({Make}Dictionary.CreateRange(new Dictionary<int, int> {{ [1] = 1, [2] = 2 }}))")),
            ("ImmutableSortedDictionary.Enumerator", Walk($"Views.Walk({Make}SortedDictionary.CreateRange(new Dictionary<int, int> {{ [1] = 1, [2] = 2 }}))")),
            ("ImmutableQueue<T>.Enumerator", Walk($"Views.Walk({Make}Queue.Create(1, 2))")),
            ("ImmutableStack<T>.Enumerator", Walk($"Views.Walk({Make}Stack.Create(1, 2))")),
            ("FrozenSet<T>.Enumerator", Walk("Views.Walk(System.Collections.Frozen.FrozenSet.Create(1, 2))")),
            ("FrozenDictionary.Enumerator", Walk("Views.Walk(System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new Dictionary<int, int> { [1] = 1, [2] = 2 }))")),
        ]);
    }

    /// <summary>
    /// out 인자로 주는 답도 반환값과 같은 빈 값이다. null이면 그것을 세거나 도는 맞는 테스트가 단언 앞에서 끝난다. 수는 negative에서도 0이다(EngineStubsTests의 out 인자).
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Out_arguments_are_empty(string stub)
    {
        var product = StubbedProduct.Compile("Outs", """
            namespace Shop;

            using System.Collections.Generic;

            public sealed record Order(string Name, int Count);

            public sealed class Range(int first, int last)
            {
                public void Deconstruct(out int from, out List<int> both) { from = first; both = [first, last]; }
            }

            public static class Outs
            {
                public static int Size(int[] all) => all.Length;
                public static void Split(string all, out List<string> parts) => parts = [.. all.Split(',')];
                public static bool Find<T>(T key, out IReadOnlyList<T> found) { found = [key, key]; return true; }
                public static void Numbers(out int[] numbers) => numbers = [1, 2];
                public static void Cube(out int[,,,,,,,] cube) => cube = new int[2, 1, 1, 1, 1, 1, 1, 1];
                public static void Name(out string name) => name = "ab";
                public static void Load(out Order order) => order = new("ab", 2);
                public static void Walk(List<int> all, out List<int>.Enumerator items) => items = all.GetEnumerator();
            }
            """);
        AssertTwoOrNone(product, stub,
        [
            ("out List<T>", "Outs.Split(\"a,b\", out var parts); foreach (var part in parts) count++;"),
            ("out IReadOnlyList<T>", "Outs.Find(\"a\", out var found); foreach (var item in found) count++;"),
            ("out T[]", "Outs.Numbers(out var numbers); count = numbers.Length;"),
            ("out array of 8 dimensions", "Outs.Cube(out var cube); count = cube.Length;"),
            ("out string", "Outs.Name(out var name); count = name.Length;"),
            ("out record", "Outs.Load(out var order); count = order.Count;"),
            ("out List<T>.Enumerator", "Outs.Walk([1, 2], out var items); while (items.MoveNext()) count++;"),
            ("Deconstruct", "var (from, both) = new Range(1, 2); foreach (var item in both) count++;"),
        ]);
    }

    /// <summary>원소가 둘인 것을 도는 줄마다, 원래와 대조에서는 둘을 세고 비우기와 답 바꾸기에서는 예외 없이 아무것도 세지 않는다.</summary>
    static void AssertTwoOrNone(byte[] product, string stub, (string Shape, string Loop)[] shapes)
    {
        var driver = Driver([product], shapes.Select(s => $"\"{s.Shape} \" + Try(() => {{ var count = 0; {s.Loop} return $\"{{count}}\"; }})"));
        var made = StubbedProduct.StubsOf(product)[stub];
        foreach (var (way, count) in ((int, int)[])[(ResultFormat.WayOriginal, 2), (ResultFormat.WayKept, 2), (ResultFormat.WayBlank, 0), (ResultFormat.WaySwapped, 0)])
            Assert.AreEqual(string.Join('\n', shapes.Select(s => $"{s.Shape} {count}")), Run(made, driver, way), $"way {way}");
    }

    /// <summary>열거자를 돈다.</summary>
    static string Walk(string items) => $"for (var items = {items}; items.MoveNext();) count++;";

    /// <summary>모음을 돈다. 센 수가 적힌 수(Count)와 다르면 -1이다.</summary>
    static string Each(string items) => $"var items = {items}; foreach (var item in items) count++; if (items.Count != count) count = -1;";

    // ---- await하는 답 ----

    /// <summary>
    /// 제품의 것을 바로 <c>await</c>하면, 기다리는 일은 원래대로 끝나고 값만 틀린다. 값을 만드는 다른 제품 메서드나 <c>GetResult</c>가 틀리기 때문이다. await가 부르는 멤버(<c>GetAwaiter</c>, <c>OnCompleted</c> 등)는 묻지도
    /// 않는다: 물으면 그 안에서 값을 만드는 메서드와 그 안에서 이어 도는 테스트의 나머지가 안쪽 부름이 되어 원래 답을 준다.
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Awaiting_the_product_ends_with_a_wrong_value(string stub)
    {
        var product = StubbedProduct.Compile("Awaited", """
            namespace Shop;

            using System.Runtime.CompilerServices;

            public static class Work
            {
                public static int Price() => 5;
                public static async Task<int> Answer() { await Task.Yield(); return 5; }
            }

            /// 처음 쓸 때 만드는 값(AsyncLazy).
            public sealed class Lately<T>(Func<Task<T>> make)
            {
                readonly Lazy<Task<T>> made = new(make);
                public TaskAwaiter<T> GetAwaiter() => made.Value.GetAwaiter();
            }

            public readonly struct Ticket(Task<int> work) : ICriticalNotifyCompletion
            {
                readonly Task<int> work = work;
                public Ticket GetAwaiter() => this;
                public bool IsCompleted => work.IsCompleted;
                public int GetResult() => work.GetAwaiter().GetResult();
                public void OnCompleted(Action next) => work.GetAwaiter().OnCompleted(next);
                public void UnsafeOnCompleted(Action next) => work.GetAwaiter().UnsafeOnCompleted(next);
            }

            /// 기다리는 쪽의 나머지를 제 OnCompleted 안에서 바로 잇는다.
            public sealed class Jump : INotifyCompletion
            {
                public Jump GetAwaiter() => this;
                public bool IsCompleted => false;
                public void GetResult() { }
                public void OnCompleted(Action next) => next();
            }
            """);
        var driver = Driver([product],
            "\"a value another method makes \" + Try(() => Wait(async _ => $\"{await new Lately<int>(Work.Answer)}\"))",
            "\"an awaiter of the product \" + Try(() => Wait(async work => $\"{await new Ticket(work)}\"))",
            "\"a call after the wait \" + Try(() => Wait(async _ => { await new Jump(); return $\"{Work.Price()}\"; }))");
        var made = StubbedProduct.StubsOf(product)[stub];

        foreach (var (way, answer) in ((int, int)[])[(ResultFormat.WayOriginal, 5), (ResultFormat.WayKept, 5), (ResultFormat.WayBlank, stub == EngineStubs.Default ? 0 : -1), (ResultFormat.WaySwapped, stub == EngineStubs.Default ? 0 : -1)])
            Assert.AreEqual($"a value another method makes {answer}\nan awaiter of the product {answer}\na call after the wait {answer}", Run(made, driver, way), $"way {way}");
    }

    /// <summary>
    /// 제품 메서드가 돌려준 제품의 await 도구를 기다려도 예외 없이 끝나고, 답은 <c>Task&lt;int&gt;</c>를 돌려줄 때와 같은 틀린 값이다. 비운 도구(기본값인 구조체, 생성자를 거치지 않은 객체)에서 제품의 본문이 그대로 돌면 든 것이 없어 단언
    /// 앞에서 <see cref="NullReferenceException"/>으로 끝난다. 답이 제네릭 T인 도구(<c>Lately&lt;T&gt;</c>)는 두 stub 모두 0이어도 된다(이 형식의 첫 가정).
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Awaiting_a_returned_awaitable_ends_with_a_wrong_value(string stub)
    {
        var product = StubbedProduct.Compile("Offices", """
            namespace Shop;

            using System.Runtime.CompilerServices;

            public static class Office
            {
                public static Task<int> Work() => Task.FromResult(5);
                public static Ticket Buy() => new(Task.FromResult(5));
                public static Lately<int> Ask() => new(() => Task.FromResult(5));
            }

            public sealed class Lately<T>(Func<Task<T>> make)
            {
                readonly Lazy<Task<T>> made = new(make);
                public TaskAwaiter<T> GetAwaiter() => made.Value.GetAwaiter();
            }

            public readonly struct Ticket(Task<int> work) : ICriticalNotifyCompletion
            {
                readonly Task<int> work = work;
                public Ticket GetAwaiter() => this;
                public bool IsCompleted => work.IsCompleted;
                public int GetResult() => work.GetAwaiter().GetResult();
                public void OnCompleted(Action next) => work.GetAwaiter().OnCompleted(next);
                public void UnsafeOnCompleted(Action next) => work.GetAwaiter().UnsafeOnCompleted(next);
            }
            """);
        AssertAnswers(product, stub,
        [
            ("a Task<int>", "return $\"{await Office.Work()}\";", "5", Number(stub)),
            ("a struct of the product", "return $\"{await Office.Buy()}\";", "5", Number(stub)),
            ("a class of the product", "var price = await Office.Ask(); return price is 0 or -1 ? \"wrong\" : $\"{price}\";", "5", "wrong"),
        ]);
    }

    /// <summary>
    /// 다른 제품 메서드가 끝내 주는 기다림도 곧바로 끝난다. 끝내는 메서드(<c>Open</c>, <c>Take</c>)의 본문은 돌지 않으므로, 끝났는지를 원래대로 물으면 늘 아니라고 답하고 아무도 깨우지 않는다. 그러면 맞는 테스트가 단언이 아니라
    /// 시간 제한으로 끝난다. .NET의 작업 뒤에 선 것, 제품이 쓴 awaiter, 작업의 원천(<c>IValueTaskSource&lt;T&gt;</c>)이 모두 같다.
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Waits_that_another_method_ends_are_over(string stub)
    {
        var product = StubbedProduct.Compile("Gates", """
            namespace Shop;

            using System.Collections.Generic;
            using System.Runtime.CompilerServices;
            using System.Threading.Tasks.Sources;

            public sealed class Gate
            {
                readonly TaskCompletionSource opened = new();
                public void Open() => opened.TrySetResult();
                public TaskAwaiter GetAwaiter() => opened.Task.GetAwaiter();
            }

            public sealed class Door : INotifyCompletion
            {
                readonly List<Action> waiting = [];
                bool isOpen;
                public Door GetAwaiter() => this;
                public bool IsCompleted => isOpen;
                public int GetResult() => isOpen ? 5 : throw new InvalidOperationException();
                public void OnCompleted(Action next) { if (isOpen) next(); else waiting.Add(next); }
                public void Open() { isOpen = true; foreach (var next in waiting) next(); }
            }

            public sealed class Seat : IValueTaskSource<int>
            {
                ManualResetValueTaskSourceCore<int> source = new();
                public void Take(int price) => source.SetResult(price);
                public int GetResult(short token) => source.GetResult(token);
                public ValueTaskSourceStatus GetStatus(short token) => source.GetStatus(token);
                public void OnCompleted(Action<object?> next, object? state, short token, ValueTaskSourceOnCompletedFlags flags) => source.OnCompleted(next, state, token, flags);
            }
            """);
        AssertAnswers(product, stub,
        [
            ("a task of .NET", "var gate = new Gate(); gate.Open(); await gate; return \"over\";", "over", "over"),
            ("an awaiter of the product", "var door = new Door(); door.Open(); return $\"{await door}\";", "5", Number(stub)),
            ("a source of the product", "var seat = new Seat(); seat.Take(5); return $\"{await new ValueTask<int>(seat, 0)}\";", "5", Number(stub)),
        ]);
    }

    /// <summary>
    /// .NET의 await 도구를 돌려주는 메서드도 틀린 답을 준다: 기다리면 끝나고, 값은 빈 값이고, 목록은 비어 있다. 그대로 두면 아무 테스트도 그 답을 보지 않는다는 사실을 알릴 수 없다. 값이 없는 도구는 실패한 일을 담아 본다: 원래는 그
    /// 예외로 끝나고, 틀린 것은 그냥 끝난다. <c>ConfiguredAsyncDisposable</c>은 받은 것을 닫지 않는다. 값을 스스로 만드는 <c>GetAwaiter</c>(<c>Sum</c>)도 같다: 다른 제품 메서드가 틀린 값을 대신 넣어 주지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Await_tools_of_dotnet_give_wrong_answers(string stub)
    {
        var product = StubbedProduct.Compile("Tools", """
            namespace Shop;

            using System.Linq;
            using System.Runtime.CompilerServices;

            public static class Tools
            {
                public static int Size(int width) => width;
                public static TaskAwaiter<int> Done() => Task.FromResult(5).GetAwaiter();
                public static ValueTaskAwaiter<int> Ready() => new ValueTask<int>(5).GetAwaiter();
                public static ConfiguredTaskAwaitable<int> Add(int a, int b) => Task.FromResult(a + b).ConfigureAwait(false);
                public static ConfiguredValueTaskAwaitable<int> AddQuickly(int a, int b) => new ValueTask<int>(a + b).ConfigureAwait(false);
                public static TaskAwaiter<T> Same<T>(T value) => Task.FromResult(value).GetAwaiter();
                public static ValueTaskAwaiter<T> SameQuickly<T>(T value) => new ValueTask<T>(value).GetAwaiter();
                public static ConfiguredTaskAwaitable<T> SameLater<T>(T value) => Task.FromResult(value).ConfigureAwait(false);
                public static ConfiguredValueTaskAwaitable<T> SameLaterQuickly<T>(T value) => new ValueTask<T>(value).ConfigureAwait(false);
                public static TaskAwaiter Fail() => Task.FromException(new InvalidOperationException()).GetAwaiter();
                public static ValueTaskAwaiter FailQuickly() => ValueTask.FromException(new InvalidOperationException()).GetAwaiter();
                public static ConfiguredTaskAwaitable FailLater() => Task.FromException(new InvalidOperationException()).ConfigureAwait(false);
                public static ConfiguredValueTaskAwaitable FailLaterQuickly() => ValueTask.FromException(new InvalidOperationException()).ConfigureAwait(false);
                public static ConfiguredCancelableAsyncEnumerable<int> UpTo(int last) => AsyncEnumerable.Range(1, last).ConfigureAwait(false);
                public static ConfiguredAsyncDisposable Close(IAsyncDisposable paper) => paper.ConfigureAwait(false);
            }

            public sealed class Sum(int a, int b)
            {
                public ValueTaskAwaiter<int> GetAwaiter() => new ValueTask<int>(a + b).GetAwaiter();
            }
            """);
        AssertAnswers(product, stub,
        [
            ("TaskAwaiter<int>", "return $\"{Tools.Done().GetResult()}\";", "5", Number(stub)),
            ("ValueTaskAwaiter<int>", "return $\"{Tools.Ready().GetResult()}\";", "5", Number(stub)),
            ("ConfiguredTaskAwaitable<int>", "return $\"{await Tools.Add(2, 3)}\";", "5", Number(stub)),
            ("ConfiguredValueTaskAwaitable<int>", "return $\"{await Tools.AddQuickly(2, 3)}\";", "5", Number(stub)),
            ("TaskAwaiter<T>", "return $\"{Tools.Same(\"a\").GetResult()}\";", "a", ""),
            ("ValueTaskAwaiter<T>", "return $\"{Tools.SameQuickly(\"a\").GetResult()}\";", "a", ""),
            ("ConfiguredTaskAwaitable<T>", "return $\"{await Tools.SameLater(\"a\")}\";", "a", ""),
            ("ConfiguredValueTaskAwaitable<T>", "return $\"{await Tools.SameLaterQuickly(\"a\")}\";", "a", ""),
            ("TaskAwaiter", "Tools.Fail().GetResult(); return \"over\";", nameof(InvalidOperationException), "over"),
            ("ValueTaskAwaiter", "Tools.FailQuickly().GetResult(); return \"over\";", nameof(InvalidOperationException), "over"),
            ("ConfiguredTaskAwaitable", "await Tools.FailLater(); return \"over\";", nameof(InvalidOperationException), "over"),
            ("ConfiguredValueTaskAwaitable", "await Tools.FailLaterQuickly(); return \"over\";", nameof(InvalidOperationException), "over"),
            ("ConfiguredCancelableAsyncEnumerable<int>", "var count = 0; await foreach (var item in Tools.UpTo(2)) count++; return $\"{count}\";", "2", "0"),
            ("ConfiguredAsyncDisposable", "var paper = new System.IO.MemoryStream(); await using (Tools.Close(paper)) { } return paper.CanRead ? \"open\" : \"closed\";", "closed", "open"),
            ("GetAwaiter that makes the value itself", "return $\"{await new Sum(2, 3)}\";", "5", Number(stub)),
        ]);
    }

    /// <summary>await 도구의 안쪽 도구(<c>ConfigureAwait</c>의 답이 주는 awaiter와 열거자)를 돌려주는 메서드도 같다.</summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Inner_await_tools_of_dotnet_give_wrong_answers(string stub)
    {
        var product = StubbedProduct.Compile("Inner", """
            namespace Shop;

            using System.Linq;
            using System.Runtime.CompilerServices;

            public static class Inner
            {
                public static int Size(int width) => width;
                public static ConfiguredTaskAwaitable<int>.ConfiguredTaskAwaiter Later() => Task.FromResult(5).ConfigureAwait(false).GetAwaiter();
                public static ConfiguredValueTaskAwaitable<int>.ConfiguredValueTaskAwaiter LaterQuickly() => new ValueTask<int>(5).ConfigureAwait(false).GetAwaiter();
                public static ConfiguredTaskAwaitable.ConfiguredTaskAwaiter Fail() => Task.FromException(new InvalidOperationException()).ConfigureAwait(false).GetAwaiter();
                public static ConfiguredValueTaskAwaitable.ConfiguredValueTaskAwaiter FailQuickly() => ValueTask.FromException(new InvalidOperationException()).ConfigureAwait(false).GetAwaiter();
                public static ConfiguredCancelableAsyncEnumerable<int>.Enumerator UpTo(int last) => AsyncEnumerable.Range(1, last).ConfigureAwait(false).GetAsyncEnumerator();
            }
            """);
        AssertAnswers(product, stub,
        [
            ("ConfiguredTaskAwaitable<int>.ConfiguredTaskAwaiter", "return $\"{Inner.Later().GetResult()}\";", "5", Number(stub)),
            ("ConfiguredValueTaskAwaitable<int>.ConfiguredValueTaskAwaiter", "return $\"{Inner.LaterQuickly().GetResult()}\";", "5", Number(stub)),
            ("ConfiguredTaskAwaitable.ConfiguredTaskAwaiter", "Inner.Fail().GetResult(); return \"over\";", nameof(InvalidOperationException), "over"),
            ("ConfiguredValueTaskAwaitable.ConfiguredValueTaskAwaiter", "Inner.FailQuickly().GetResult(); return \"over\";", nameof(InvalidOperationException), "over"),
            ("ConfiguredCancelableAsyncEnumerable<int>.Enumerator", "var count = 0; var items = Inner.UpTo(2); while (await items.MoveNextAsync()) count++; await items.DisposeAsync(); return $\"{count}\";", "2", "0"),
        ]);
    }

    /// <summary><c>Task.Yield()</c>의 답에는 값이 없어, 틀린 코드인지는 본문이 하지 않은 일로만 보인다. 기다림은 어느 쪽이든 끝난다. 답 바꾸기는 본문을 돌리므로 원래와 같다.</summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void A_blank_yield_skips_the_body_and_ends(string stub)
    {
        var product = StubbedProduct.Compile("Turns", """
            namespace Shop;

            using System.Runtime.CompilerServices;

            public static class Turns
            {
                public static int Taken;
                public static int Size(int width) => width;
                public static YieldAwaitable Take() { Taken++; return Task.Yield(); }
                public static YieldAwaitable.YieldAwaiter TakeInside() { Taken++; return Task.Yield().GetAwaiter(); }
            }
            """);
        var driver = Driver([product], "Wait(async _ => { await Turns.Take(); Turns.TakeInside().GetResult(); return $\"{Turns.Taken}\"; })");
        var made = StubbedProduct.StubsOf(product)[stub];

        foreach (var (way, taken) in ((int, string)[])[(ResultFormat.WayOriginal, "2"), (ResultFormat.WayKept, "2"), (ResultFormat.WayBlank, "0"), (ResultFormat.WaySwapped, "2")])
            Assert.AreEqual(taken, Run(made, driver, way), $"way {way}");
    }

    /// <summary>정규식의 ref struct 열거자도 빈 목록의 것이다. 그 기본값을 돌면 NullReferenceException이다.</summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Regex_enumerators_are_empty(string stub)
    {
        var product = StubbedProduct.Compile("Words", """
            namespace Shop;

            using System.Text.RegularExpressions;

            public static class Words
            {
                public static int Size(string text) => text.Length;
                public static Regex.ValueMatchEnumerator Find(string text) => Regex.EnumerateMatches(text, "[a-z]");
                public static Regex.ValueSplitEnumerator Split(string text) => Regex.EnumerateSplits(text, ",");
            }
            """);
        AssertTwoOrNone(product, stub,
        [
            ("Regex.ValueMatchEnumerator", "foreach (var word in Words.Find(\"a b\")) count++;"),
            ("Regex.ValueSplitEnumerator", "foreach (var part in Words.Split(\"a,b\")) count++;"),
        ]);
    }

    /// <summary>await가 쓰는 멤버와 이름만 같은 메서드는 여느 메서드처럼 틀린 값을 준다. 인자가 다르면 await가 부르는 것이 아니다. 작업의 원천에 든 것도 같다.</summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Methods_that_only_share_a_name_with_await_are_wrong(string stub)
    {
        var product = StubbedProduct.Compile("Cafes", """
            namespace Shop;

            using System.Threading.Tasks.Sources;

            public sealed class Cafe
            {
                public string GetAwaiter(int chair) => $"waiter {chair}";
                public string GetStatus(int seat) => seat > 0 ? "taken" : "free";
            }

            public sealed class Seat : IValueTaskSource<int>
            {
                ManualResetValueTaskSourceCore<int> source = new();
                public string GetStatus(int seat) => seat > 0 ? "taken" : "free";
                public int GetResult(short token) => source.GetResult(token);
                public ValueTaskSourceStatus GetStatus(short token) => source.GetStatus(token);
                public void OnCompleted(Action<object?> next, object? state, short token, ValueTaskSourceOnCompletedFlags flags) => source.OnCompleted(next, state, token, flags);
            }
            """);
        AssertAnswers(product, stub,
        [
            ("GetAwaiter(int)", "return new Cafe().GetAwaiter(1);", "waiter 1", ""),
            ("GetStatus(int)", "return new Cafe().GetStatus(1);", "taken", ""),
            ("GetStatus(int) of a source", "return new Seat().GetStatus(1);", "taken", ""),
        ]);
    }

    /// <summary>
    /// 값 없는 작업의 원천(<c>IValueTaskSource</c>), 필드에 둔 람다가 주는 awaiter, 다른 제품 어셈블리의 형식을 물려받은 awaiter를 기다려도 끝난다. 어느 것이든 여느 메서드로 보고 비우면 기다림이 끝나지 않거나 예외로 끝난다.
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Waits_on_sources_lambdas_and_inherited_awaiters_end(string stub)
    {
        var domain = StubbedProduct.Compile("Domain", """
            namespace Domain;

            using System.Runtime.CompilerServices;

            public abstract class Waiting : INotifyCompletion
            {
                public abstract bool IsCompleted { get; }
                public abstract void OnCompleted(Action next);
            }
            """);
        var shop = StubbedProduct.Compile("Bells", """
            namespace Shop;

            using System.Runtime.CompilerServices;
            using System.Threading.Tasks.Sources;

            public sealed class Later(Task<int> work) : Domain.Waiting
            {
                public Later GetAwaiter() => this;
                public override bool IsCompleted => work.IsCompleted;
                public int GetResult() => work.GetAwaiter().GetResult();
                public override void OnCompleted(Action next) => work.GetAwaiter().OnCompleted(next);
            }

            public sealed class Bell : IValueTaskSource
            {
                ManualResetValueTaskSourceCore<int> source = new();
                public Bell() => source.SetResult(0);
                public void GetResult(short token) => source.GetResult(token);
                public ValueTaskSourceStatus GetStatus(short token) => source.GetStatus(token);
                public void OnCompleted(Action<object?> next, object? state, short token, ValueTaskSourceOnCompletedFlags flags) => source.OnCompleted(next, state, token, flags);
            }

            public static class Rules
            {
                public static readonly Func<Task<int>, TaskAwaiter<int>> Wait = work => work.GetAwaiter();
            }
            """, references: domain);
        (string Shape, string Line, string Right, string Wrong)[] shapes =
        [
            ("an awaiter over a base in another assembly", "return $\"{await new Later(work)}\";", "5", Number(stub)),
            ("a source without a value", "await new ValueTask(new Bell(), 0); return \"over\";", "over", "over"),
            ("a lambda in a field", "Rules.Wait(Task.FromResult(5)).GetResult(); return \"over\";", "over", "over"),
        ];
        var driver = Driver([domain, shop], shapes.Select(Line));
        var made = EngineStubs.Of([domain, shop]).Single(s => s.Name == stub).Assemblies.Select(a => a.Image).ToArray();

        AssertWays(shapes, way => Run(made[0], driver, way, made[1..]));
    }

    /// <summary>
    /// 빈 답을 만들 때 하나라도 잘못 고르면 원래 본문까지 돌지 않는 .NET의 형식들: 상수만 든 enum, 안에 든 ref struct 열거자, 답이 없는 out 인자(여기서는 부르기만 한다), 빈 생성자를 스스로 찾는 사전.
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Rare_answers_of_dotnet_leave_the_body_running(string stub)
    {
        var product = StubbedProduct.Compile("Shapes", """
            namespace Shop;

            using System.Collections.Generic;
            using System.Text.RegularExpressions;

            public static class Shapes
            {
                public static int Size(int width) => width;
                public static TypeCode Kind() => TypeCode.Int32;
                public static Span<int>.Enumerator Walk(int[] all) => all.AsSpan().GetEnumerator();
                public static ReadOnlySpan<char>.Enumerator Letters(string text) => text.AsSpan().GetEnumerator();
                public static OrderedDictionary<string, int> Ordered() => new() { ["a"] = 1, ["b"] = 2 };
                public static void Find(string text, out Regex.ValueMatchEnumerator words) => words = Regex.EnumerateMatches(text, "[a-z]");
            }
            """);
        AssertAnswers(product, stub,
        [
            ("TypeCode", "return $\"{Shapes.Kind()}\";", "Int32", "Empty"),
            ("Span<int>.Enumerator", "var count = 0; var items = Shapes.Walk([1, 2]); while (items.MoveNext()) count++; return $\"{count}\";", "2", "0"),
            ("ReadOnlySpan<char>.Enumerator", "var count = 0; var items = Shapes.Letters(\"ab\"); while (items.MoveNext()) count++; return $\"{count}\";", "2", "0"),
            ("OrderedDictionary", "var count = 0; foreach (var item in Shapes.Ordered()) count++; return $\"{count}\";", "2", "0"),
            ("out Regex.ValueMatchEnumerator", "Shapes.Find(\"a b\", out _); return \"called\";", "called", "called"),
        ]);

        var walking = Driver([product], "Try(() => { var count = 0; Shapes.Find(\"a b\", out var words); while (words.MoveNext()) count++; return $\"{count}\"; })");
        foreach (var way in (int[])[ResultFormat.WayOriginal, ResultFormat.WayKept]) Assert.AreEqual("2", Run(StubbedProduct.StubsOf(product)[stub], walking, way), $"out Regex.ValueMatchEnumerator, way {way}");
    }

    /// <summary>수의 틀린 값.</summary>
    static string Number(string stub) => stub == EngineStubs.Default ? "0" : "-1";

    /// <summary>모양 하나를 기다리는 식. 예외로 끝나면 그 형식의 이름이 답이다. 식 안의 <c>work</c>는 기다린 뒤에 답 5로 끝나는 일이다.</summary>
    static string Line((string Shape, string Line, string Right, string Wrong) shape) => $"\"{shape.Shape}: \" + Try(() => Wait(async work => {{ {shape.Line} }}))";

    /// <summary>줄마다 원래와 대조에서는 <c>Right</c>, 비우기와 답 바꾸기에서는 <c>Wrong</c>이다.</summary>
    static void AssertAnswers(byte[] product, string stub, (string Shape, string Line, string Right, string Wrong)[] shapes)
    {
        var driver = Driver([product], shapes.Select(Line));
        var made = StubbedProduct.StubsOf(product)[stub];
        AssertWays(shapes, way => Run(made, driver, way));
    }

    static void AssertWays((string Shape, string Line, string Right, string Wrong)[] shapes, Func<int, string> run)
    {
        foreach (var way in (int[])[ResultFormat.WayOriginal, ResultFormat.WayKept, ResultFormat.WayBlank, ResultFormat.WaySwapped])
        {
            var isRight = way is ResultFormat.WayOriginal or ResultFormat.WayKept;
            Assert.AreEqual(string.Join('\n', shapes.Select(s => $"{s.Shape}: {(isRight ? s.Right : s.Wrong)}")), run(way), $"way {way}");
        }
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

    /// <summary>
    /// 제약에 쓴 형식을 불러올 수 없어도, 그 메서드를 부르지 않으면 제품은 돈다(골라 쓰는 패키지를 넣지 않은 앱이 그렇다). 틀린 코드도 그래야 한다. 런타임은 형식을 불러올 때 그 안의 제네릭 메서드의 제약과,
    /// 제약에 쓴 형식이 물려받고 담은 것까지 불러온다. 그래서 CLI가 더한 형식에 그런 제약이 하나라도 있으면 제품의 메서드가 하나도 돌지 못한다. 줄마다 제약에서 없는 어셈블리로 가는 길이 다르다.
    /// </summary>
    [TestMethod]
    [DataRow("", "Gone.I")]
    [DataRow("", "Gone.Outer.Inner")]
    [DataRow("", "IEnumerable<Gone.S[]>")]
    [DataRow("public interface IUses : Gone.I;", "IUses")]
    [DataRow("public class First : Gone.C; public class Uses : First;", "Uses")]
    [DataRow("public class Uses { public void Use<U>() where U : Gone.I { } }", "Uses")]
    [DataRow("public class Uses { public Gone.S Field; }", "Uses")]
    [DataRow("public class Uses { public (int, Gone.C?) Field; }", "Uses")]
    [DataRow("public class Uses { public volatile Gone.E Field; }", "Uses")]
    [DataRow("public struct Uses { public Gone.S Field; }", "IEnumerable<Uses>")]
    public void Constraint_that_cannot_be_loaded_leaves_the_rest_running(string types, string constraint)
    {
        var gone = StubbedProduct.Compile("Gone", "namespace Gone; public interface I; public class C; public struct S { public int Field; } public enum E { None } public class Outer { public interface Inner; }");
        var product = StubbedProduct.Compile("Store", $$"""
            namespace Shop;

            using System.Collections.Generic;

            {{types}}

            public static class Rare
            {
                public static T Same<T>(T item) where T : {{constraint}} => item;
            }

            public static class Store
            {
                public static int Next(int x) => x + 1;
            }
            """, references: gone);

        foreach (var (stub, image) in StubbedProduct.StubsOf(product))
            foreach (var (way, answer) in ((int, int)[])[(ResultFormat.WayOriginal, 2), (ResultFormat.WayBlank, stub == EngineStubs.Default ? 0 : -1)])
            {
                using StubbedProduct loaded = new(image) { Way = _ => way };
                Assert.AreEqual(answer, loaded.Call("Shop.Store", "Next", 1), $"{stub}, way {way}");
            }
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
