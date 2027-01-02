using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 프로세스마다 하나로 정해지는 값이 답에 드러날 수 있는 property는 고르지 않는다(#268, Q683). 한 프로세스 안에서는 몇 번을 되풀이해도 같은 값이라, 거기에 기댄 약한 property가 틀린 코드에서만 떨어진 것처럼 보일 수 있다.
/// 같은 물건을 써도 그 값이 드러나지 않는 맞는 property는 골라야 한다. 부를 때마다 새로 정해지는 값에 닿는 것만 <see cref="PropertyReach.Varies"/>이고, 그것만 되풀이한다. 컴파일만 하고 앱을 돌리지 않는다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>되풀이할지는 지금 있는 표시 <see cref="PropertyReach.Varies"/>로 안다. 고르지 않은 것의 표시는 보지 않는다.</item>
/// <item>까닭은 <see cref="PlannedProperty.LeftOut"/>에 <see cref="Sees"/>로 나오고, 해시와 컬렉션이면 그 멤버나 형식의 이름이 함께 나온다. 리포트의 이름은 지금처럼 unsupported다.</item>
/// <item>같은지만 견주는 해시(a와 b의 해시가 같다)도 해시를 읽은 것이므로 고르지 않는다.</item>
/// <item>객체의 주소와 형식의 핸들도 프로세스마다 하나인 값으로 본다.</item>
/// <item>정하지 않은 것: 글이 키이고 견주개가 없는 ConcurrentDictionary와 Frozen*을 늘어놓는 것.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class ClosedCodeSettledTests
{
    const string Sees = "can see a value that is set once per process";

    const string Usings = "using System.Collections;\nusing System.Collections.Concurrent;\nusing System.Collections.Frozen;\nusing System.Collections.Immutable;\nusing System.Collections.Specialized;\nusing System.Runtime.InteropServices;\n";

    const string Product = """
        using System.Collections;
        using System.Collections.Generic;
        using System.Collections.Immutable;

        namespace Store;

        public sealed class Shelf
        {
            readonly Dictionary<Guid, string> all = [];

            public Guid Add(string text) { var id = Guid.NewGuid(); all[id] = text; return id; }

            public string Find(Guid id) => all[id];
        }

        public static class Server { public static readonly Guid Id = Guid.NewGuid(); public static readonly DateTime Started = DateTime.UtcNow; }

        public sealed class Session { public int Number { get; } = Random.Shared.Next(2); public static Session Current { get; } = new(); }

        public sealed class Catalog { public IReadOnlyCollection<string> Tags { get; } = ImmutableHashSet.Create("a", "b", "c"); }

        public sealed class Ring : DictionaryBase { public void Add(string key) => Dictionary.Add(key, key); }

        public static class Dice { static readonly Random random = new(); public static int Roll() => random.Next(6); }

        public static class Codes { static readonly Hashtable all = new() { ["a"] = 1, ["b"] = 2 }; public static int Of(string name) => (int)all[name]!; }
        """;

    /// <summary>프로세스마다 하나인 값이 드러난다.</summary>
    static readonly Dictionary<string, string> Settled = new(StringComparer.Ordinal)
    {
        // ---- 해시와 주소 ----
        ["hash of a text"] = Check("""Assert.AreEqual(0, "a".GetHashCode() & 1);"""),
        ["hash through an object"] = Check("""object one = "a"; Assert.AreEqual(0, one.GetHashCode() & 1);"""),
        ["hash of two numbers"] = Check("Assert.AreEqual(0, HashCode.Combine(1, 2) & 1);"),
        // 컴파일러가 만든 GetHashCode는 제품의 메서드라, 그 안만 보면 "해시를 정의하는 것"이다.
        ["hash of a record of the product"] = Check("Assert.AreEqual(0, new Line(1m, 1).GetHashCode() & 1);"),
        ["hash from a comparer"] = Check("""Assert.AreEqual(0, EqualityComparer<string>.Default.GetHashCode("a") & 1);"""),
        ["identity of an object"] = Check("Assert.AreEqual(0, RuntimeHelpers.GetHashCode(new object()) & 1);"),
        ["handle of a type"] = Check("Assert.AreEqual(0, typeof(int).TypeHandle.Value & 64);"),
        ["handle of a type as a number"] = Check("Assert.AreEqual(0, RuntimeTypeHandle.ToIntPtr(typeof(int).TypeHandle) & 64);"),
        ["handle of an object"] = Check("var held = GCHandle.Alloc(new int[1]); Assert.AreEqual(0, GCHandle.ToIntPtr(held) & 64); held.Free();"),
        ["address of an array"] = Check("var held = GCHandle.Alloc(new int[1], GCHandleType.Pinned); Assert.AreEqual(0, held.AddrOfPinnedObject() & 64); held.Free();"),
        ["distance of two arrays"] = Check("int[] a = [1], b = [2]; Assert.AreEqual(0, Unsafe.ByteOffset(ref a[0], ref b[0]) & 64);"),
        // ---- 해시의 차례로 늘어서는 것 ----
        ["Hashtable listed"] = Check("""foreach (DictionaryEntry one in new Hashtable { ["a"] = 1, ["b"] = 2 }) { Assert.AreEqual("a", one.Key); break; }"""),
        ["HybridDictionary listed"] = Check("""var all = new HybridDictionary(); for (var i = 0; i < 20; i++) all["k" + i] = i; Assert.AreEqual("k0", all.Keys.Cast<string>().First());"""),
        ["StringDictionary listed"] = Check("""var all = new StringDictionary { ["a"] = "1", ["b"] = "2" }; Assert.AreEqual("a", all.Keys.Cast<string>().First());"""),
        ["case-insensitive Hashtable listed"] = Check("""var all = CollectionsUtil.CreateCaseInsensitiveHashtable(); all["a"] = 1; all["b"] = 2; Assert.AreEqual("a", all.Keys.Cast<string>().First());"""),
        ["DictionaryBase listed"] = Check("""var all = new Store.Ring(); all.Add("a"); all.Add("b"); foreach (DictionaryEntry one in all) { Assert.AreEqual("a", one.Key); break; }"""),
        ["ImmutableDictionary listed"] = Check("""var all = ImmutableDictionary<string, int>.Empty.Add("a", 1).Add("b", 2); Assert.AreEqual("a", all.Keys.First());"""),
        ["ImmutableHashSet joined"] = Check("""Assert.AreEqual("a,b", string.Join(",", ImmutableHashSet.Create("a", "b")));"""),
        ["ConcurrentDictionary of records listed"] = Check("var all = new ConcurrentDictionary<Line, int>(); all[new(1m, 1)] = 1; all[new(2m, 2)] = 2; Assert.AreEqual(1, all.Values.First());"),
        ["FrozenDictionary of records listed"] = Check("var all = new[] { new Line(1m, 1), new Line(2m, 2) }.ToFrozenDictionary(one => one, one => one.Count); Assert.AreEqual(1, all.Values[0]);"),
        ["FrozenSet of records listed"] = Check("var all = new[] { new Line(1m, 1), new Line(2m, 2) }.ToFrozenSet(); Assert.AreEqual(1, all.Items[0].Count);"),
        // 만드는 곳과 늘어놓는 곳이 다른 메서드에 있다.
        ["listed by a helper"] = "static string First(IEnumerable<string> all) => all.First(); " + Check("""Assert.AreEqual("a", First(ImmutableHashSet.Create("a", "b")));"""),
        // 생성자와 자동 속성은 틀린 코드에서도 그대로다.
        ["made by a constructor of the product"] = Check("""Assert.AreEqual("a", new Store.Catalog().Tags.First());"""),
        // ---- 담아 둔 값 ----
        ["random kept in a static field"] = "static readonly int coin = Random.Shared.Next(2); " + Check("Assert.AreEqual(0, coin);"),
        // 뽑는 것과 달리, 뽑은 결과는 하나다.
        ["draw of a static Random kept in a static field"] = "static readonly Random random = new(); static readonly int coin = random.Next(2); " + Check("Assert.AreEqual(0, coin);"),
        ["random kept by a static constructor"] = "static readonly int coin; static SELF() { coin = Random.Shared.Next(2); } " + Check("Assert.AreEqual(0, coin);"),
        ["random kept lazily"] = "static readonly Lazy<int> coin = new(() => Random.Shared.Next(2)); " + Check("Assert.AreEqual(0, coin.Value);"),
        ["random kept at the first case"] = "static int? coin; " + Check("coin ??= Random.Shared.Next(2); Assert.AreEqual(0, coin);"),
        ["random kept in a static table"] = "static readonly Dictionary<string, int> kept = []; " + Check("""if (!kept.ContainsKey("coin")) kept["coin"] = Random.Shared.Next(2); Assert.AreEqual(0, kept["coin"]);"""),
        ["GUID kept by the product"] = Check("Assert.AreEqual(0, Store.Server.Id.ToByteArray()[0] & 1);"),
        ["random kept in the one object of the product"] = Check("Assert.AreEqual(0, Store.Session.Current.Number);"),
        ["time kept by the product"] = Check("Assert.AreEqual(0, Store.Server.Started.Second & 1);"),
    };

    /// <summary>값이 늘 같거나, 프로세스마다 하나인 값이 드러나지 않는다. 되풀이하지 않는다.</summary>
    static readonly Dictionary<string, string> Same = new(StringComparer.Ordinal)
    {
        ["hash of a number"] = Check("Assert.AreEqual(x, x.GetHashCode());"),
        ["key with its own hash"] = "sealed class Key(string name) { readonly string name = name; public override bool Equals(object? other) => other is Key key && key.name == name; public override int GetHashCode() => HashCode.Combine(name, 1); } "
            + Check("""var all = new Dictionary<Key, int> { [new("a")] = x }; Assert.AreEqual(x, all[new("a")]);"""),
        // 해시로 넣고 찾기만 한다.
        ["old tables only find"] = Check("""var a = new Hashtable { ["a"] = x }; var b = new HybridDictionary { ["a"] = x }; var c = new StringDictionary { ["a"] = "1" }; Assert.AreEqual(a["a"], b["a"]); Assert.IsTrue(c.ContainsKey("a"));"""),
        ["immutable tables only find"] = Check("""var a = ImmutableDictionary<string, int>.Empty.Add("a", x).SetItem("b", 2); var b = ImmutableHashSet.Create("a", "b"); Assert.AreEqual(x, a["a"]); Assert.IsTrue(b.Contains("a") && b.Count == 2);"""),
        ["concurrent table only finds"] = Check("""var all = new ConcurrentDictionary<string, int>(); Assert.AreEqual(x, all.GetOrAdd("a", x)); Assert.IsTrue(all.TryGetValue("a", out var found) && found == x);"""),
        ["frozen tables only find"] = Check("""var a = new Dictionary<string, int> { ["a"] = x }.ToFrozenDictionary(); var b = new[] { "a", "b" }.ToFrozenSet(); Assert.AreEqual(x, a["a"]); Assert.IsTrue(b.Contains("a"));"""),
        ["table inside the product only finds"] = Check("""Assert.AreEqual(1, Store.Codes.Of("a"));"""),
        // 늘어놓아도 차례가 늘 같다.
        ["generic collections listed"] = Check("""
            var a = new Dictionary<string, int> { ["b"] = 1, ["a"] = 2 }; HashSet<string> b = ["b", "a"]; var c = new OrderedDictionary<string, int> { ["b"] = 1 }; var e = new PriorityQueue<string, int>(); e.Enqueue("b", 1);
            Assert.AreEqual("b", a.Keys.First()); Assert.AreEqual("b", b.First()); Assert.AreEqual("b", c.Keys.First()); Assert.AreEqual("b", e.Dequeue()); Assert.AreEqual("a", new SortedSet<string>(b).First()); Assert.AreEqual("a", new SortedDictionary<string, int>(a).Keys.First());
            """),
        ["concurrent queue, stack and bag listed"] = Check("""var a = new ConcurrentQueue<string>(["a", "b"]); var b = new ConcurrentStack<string>(["a", "b"]); var c = new ConcurrentBag<string>(["a", "b"]); Assert.AreEqual("a", a.First()); Assert.AreEqual("b", b.First()); Assert.HasCount(2, c.ToArray());"""),
        ["immutable collections listed"] = Check("""
            string[] all = ["b", "a"];
            Assert.AreEqual("b", all.ToImmutableArray().First()); Assert.AreEqual("b", all.ToImmutableList().First()); Assert.AreEqual("b", ImmutableQueue.Create(all).First()); Assert.AreEqual("a", ImmutableStack.Create(all).First());
            Assert.AreEqual("a", all.ToImmutableSortedSet().First()); Assert.AreEqual("a", all.ToImmutableSortedDictionary(one => one, one => 1).Keys.First());
            """),
        ["LINQ by key listed"] = Check("""string[] all = ["b", "a", "b"]; Assert.AreEqual("b", all.ToLookup(one => one).First().Key); Assert.AreEqual("b", all.GroupBy(one => one).First().Key); Assert.AreEqual("b", all.Distinct().Union(["c"]).First()); Assert.AreEqual(2, all.CountBy(one => one).First().Value);"""),
        // 키의 해시가 늘 같다.
        ["tables of numbers listed"] = Check("""
            int[] all = [1, 2]; var a = new ConcurrentDictionary<int, int>(); a[1] = x;
            Assert.AreEqual(1, a.Keys.First()); Assert.AreEqual(1, all.ToImmutableHashSet().First()); Assert.AreEqual(1, all.ToImmutableDictionary(one => one).Keys.First()); Assert.HasCount(2, all.ToFrozenSet().Items);
            """),
        ["fixed value kept lazily"] = "static readonly Lazy<int> kept = new(() => Numbers.Twice(21)); " + Check("Assert.AreEqual(42, kept.Value);"),
    };

    /// <summary>부를 때마다 새로 정해지는 값에 닿는다. 고르고 되풀이한다.</summary>
    static readonly Dictionary<string, string> Fresh = new(StringComparer.Ordinal)
    {
        ["finds by a new GUID"] = Check("var id = Guid.NewGuid(); var all = new Dictionary<Guid, int> { [id] = Numbers.Twice(x) }; Assert.AreEqual(x + x, all[id]);"),
        ["finds by a GUID of the product"] = Check("""var shelf = new Store.Shelf(); Assert.AreEqual("a", shelf.Find(shelf.Add("a")));"""),
        ["finds by a new GUID in a concurrent table"] = Check("var id = Guid.NewGuid(); var all = new ConcurrentDictionary<Guid, int>(); all[id] = x; Assert.AreEqual(x, all[id]);"),
        ["random input"] = Check("var n = Random.Shared.Next(100) + new Random().Next(100) + System.Security.Cryptography.RandomNumberGenerator.GetInt32(100); Assert.AreEqual(n + n, Numbers.Twice(n));"),
        ["shuffled input"] = Check("int[] all = [1, 2, 3]; Assert.AreEqual(6, all.Shuffle().Sum());"),
        // 정적 필드가 있다는 것만으로 빠지면 안 된다.
        ["new GUID beside a static table"] = "static readonly int[] sizes = [1, 2]; " + Check("Assert.AreNotEqual(Guid.NewGuid(), Guid.NewGuid()); Assert.AreEqual(2, sizes.Length);"),
        // 정적 필드에 둔 것은 뽑는 물건이고, 값은 뽑을 때마다 새로 정해진다. 씨앗을 정해도 부를 때마다 다르다.
        ["draws from a static Random"] = "static readonly Random random = new(); " + Check("var n = random.Next(100); Assert.AreEqual(n + n, Numbers.Twice(n));"),
        ["draws from a static Random with a seed"] = "static readonly Random random = new(7); " + Check("var n = random.Next(100); Assert.AreEqual(n + n, Numbers.Twice(n));"),
        ["draws from a static Random of the product"] = Check("var n = Store.Dice.Roll(); Assert.AreEqual(n + n, Numbers.Twice(n));"),
        // 테스트 클래스는 부를 때마다 새로 만든다.
        ["new GUID in a field of the instance"] = "readonly Guid id = Guid.NewGuid(); " + Check("Assert.AreNotEqual(Guid.Empty, id);"),
    };

    static readonly Lazy<IReadOnlyDictionary<string, PlannedProperty>> Plan = new(() => TestApps.Plan(TestFramework.MSTest,
        [TestApps.Source(TestFramework.MSTest, Usings + CodeOf(Settled.Concat(Same).Concat(Fresh).Select(static r => (r.Key, r.Value))))], product: Product).ToDictionary(static p => p.Id!, StringComparer.Ordinal));

    public static IEnumerable<string> SettledNames => Settled.Keys;

    public static IEnumerable<string> SameNames => Same.Keys;

    public static IEnumerable<string> FreshNames => Fresh.Keys;

    [TestMethod]
    [DynamicData(nameof(SettledNames))]
    public void A_value_set_once_per_process_is_not_judged(string name) => Assert.IsNotNull(Plan.Value[name].LeftOut, $"It can be proven by chance: {Plan.Value[name].Reach}.");

    [TestMethod]
    [DataRow("hash of a text", "GetHashCode")]
    [DataRow("Hashtable listed", "Hashtable")]
    [DataRow("random kept in a static field", "")]
    public void The_reason_tells_what_is_set_once(string name, string what)
    {
        StringAssert.Contains(Plan.Value[name].LeftOut ?? "", Sees);
        StringAssert.Contains(Plan.Value[name].LeftOut, what);
    }

    [TestMethod]
    [DynamicData(nameof(SameNames))]
    public void What_is_always_the_same_is_judged_once(string name) => AssertChosen(name, isRepeated: false);

    [TestMethod]
    [DynamicData(nameof(FreshNames))]
    public void A_value_new_at_each_call_is_judged_again_and_again(string name) => AssertChosen(name, isRepeated: true);

    static void AssertChosen(string name, bool isRepeated)
    {
        var property = Plan.Value[name];
        Assert.IsNull(property.LeftOut);
        Assert.AreEqual(isRepeated, property.Reach.HasFlag(PropertyReach.Varies), $"{property.Reach}");
    }
}
