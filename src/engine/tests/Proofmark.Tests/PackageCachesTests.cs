namespace Proofmark.Tests;

/// <summary>
/// 패키지는 제품에서 받은 답을 정적 필드에 모아 두기도 한다(제품이 정한 모델, 형식마다의 규칙). 틀린 코드를 바꿀 때 그것을 비우지 않으면, 앞의 코드에서 받은 답이 남는다. 제품을 부른 패키지에서 태어날 때 비어 있던 모음만 비운다.
/// 처음부터 차 있던 것은 상수 표다. 비우지 못하는 것이 있어도 던지지 않는다: 던지면 상관없는 property까지 모두 증명을 잃는다.
/// 태어날 때의 모습을 보려고 패키지를 디스크에서 한 번 더 불러오므로, 자식 프로세스의 폴더에 패키지를 두고 본다.
/// </summary>
[TestClass]
public sealed class PackageCachesTests
{
    /// <summary>제품을 부른 패키지. 모음마다 앱이 하나씩 담는다.</summary>
    const string Vendor = """
        namespace Vendor;

        using System.Collections;
        using System.Collections.Concurrent;
        using System.Collections.Frozen;
        using System.Collections.Generic;
        using System.Collections.Immutable;
        using System.Collections.ObjectModel;
        using System.Runtime.CompilerServices;

        public static class Models
        {
            static readonly Dictionary<string, int> Hidden = [];
            public static readonly ConcurrentDictionary<string, int> Concurrent = new();
            public static readonly List<int> List = [];
            public static HashSet<int> Set = [];
            public static readonly Queue<int> Queue = new();
            public static readonly ConcurrentBag<int> Bag = [];
            public static readonly SortedList<int, int> Sorted = [];
            public static readonly Hashtable Table = [];
            public static readonly ConditionalWeakTable<object, string> Weak = new();
            public static IDictionary<string, int> ByInterface = new Dictionary<string, int>();
            static readonly Registry Own = new();

            public static readonly Dictionary<string, int> Constants = new() { ["one"] = 1 };
            public static readonly int[] Array = new int[1];
            public static ImmutableList<int> Immutable = [];
            public static FrozenSet<int> Frozen = FrozenSet<int>.Empty;
            public static string Text = "";
            public static List<int>? Missing;
            static readonly object behind = new List<int>();
            public static readonly ReadOnlyCollection<int> ReadOnly = new((List<int>)behind);
            public static readonly BlockingCollection<int> Blocking = [];

            public static class Inner
            {
                public static readonly List<int> List = [];
            }

            public static readonly object Key = new();

            public static void Fill()
            {
                Hidden["a"] = Concurrent["a"] = ByInterface["a"] = Constants["a"] = Array[0] = 1;
                List.Add(1);
                Set.Add(1);
                Queue.Enqueue(1);
                Bag.Add(1);
                Sorted[1] = 1;
                Table[1] = 1;
                Weak.AddOrUpdate(Key, "a");
                Own.Fill();
                Immutable = [1];
                Frozen = ((int[])[1]).ToFrozenSet();
                Text = "a";
                Inner.List.Add(1);
                if (behind is not List<int> { Count: 0 } list) return;
                list.Add(1);
                Blocking.Add(1);
            }

            public static int HiddenCount => Hidden.Count;

            public static int OwnCount => Own.Count;
        }

        /// <summary>패키지의 개체 안에 있는 모음.</summary>
        sealed class Registry
        {
            readonly Dictionary<string, int> known = [];

            public int Count => known.Count;

            public void Fill() => known["a"] = 1;
        }
        """;

    /// <summary>제품을 부르지 않은 패키지.</summary>
    const string Other = """
        namespace Other;

        using System.Collections.Generic;

        public static class Names
        {
            public static readonly List<int> List = [];
        }
        """;

    /// <summary>패키지에 있는, 비우려 하면 던지는 모음. 그 앞과 뒤에 비울 수 있는 것이 있다.</summary>
    static string Odd(string name, string clear) => $$"""
        namespace {{name}};

        using System.Collections;
        using System.Collections.Generic;

        public static class Before
        {
            public static readonly List<int> List = [];
        }

        public static class Between
        {
            public static readonly Stubborn List = new();
        }

        public static class Then
        {
            public static readonly List<int> List = [];
        }

        public sealed class Stubborn : IList
        {
            public bool IsReadOnly => false;

            public bool IsFixedSize => false;

            public bool IsSynchronized => false;

            public int Count => 0;

            public object SyncRoot => this;

            public object? this[int index] { get => null; set { } }

            public void Clear() => {{clear}};

            public int Add(object? value) => 0;

            public bool Contains(object? value) => false;

            public int IndexOf(object? value) => -1;

            public void Insert(int index, object? value) { }

            public void Remove(object? value) { }

            public void RemoveAt(int index) { }

            public void CopyTo(Array array, int index) { }

            /// <summary>무엇이 들어 있는가.</summary>
            public static bool Holds;

            public IEnumerator GetEnumerator() => (Holds ? new object[1] : []).GetEnumerator();
        }
        """;

    /// <summary>앱이 쓰지 않는 기능의 형식이, 앱에 두지 않은 어셈블리의 것을 물려받는 패키지. 그 형식을 쓰지 않으면 앱은 잘 돈다.</summary>
    const string Optional = """
        namespace Optional;

        using System.Collections.Generic;

        public static class Before
        {
            public static readonly List<int> List = [];
        }

        public sealed class Integration : Absent.Plugin;

        public static class Then
        {
            public static readonly List<int> List = [];
        }
        """;

    const string Program = """
        namespace Proofmark.Tests;

        using System.Collections.Generic;
        using System.IO;
        using System.Linq;
        using System.Reflection;
        using Vendor;

        static class Program
        {
            static void Main(string[] args)
            {
                if (args is [var package])
                {
                    if (package == "Memory") Unseen();
                    else Told.Try("odd", () => Odd(package));
                    return;
                }

                Told.Say("any at first", PackageCaches.Any);
                Told.Try("nothing to clear", static () =>
                {
                    PackageCaches.Clear();
                    return "went on";
                });

                PackageCaches.Add(typeof(Models).Assembly);
                PackageCaches.Add(typeof(Models).Assembly);
                Told.Say("any", PackageCaches.Any);
                Told.Say("any left at first", PackageCaches.AnyLeft);
                Models.Fill();
                Other.Names.List.Add(1);
                Look("before");
                Told.Try("clear", static () =>
                {
                    PackageCaches.Clear();
                    return "went on";
                });
                Look("after");
                Told.Say("any left", PackageCaches.AnyLeft);

                Models.Fill();
                PackageCaches.Clear();
                Look("after again");
            }

            /// <summary>이 패키지의 비울 수 있는 두 목록에 하나씩 담고 비운다. 남은 수를 돌려준다.</summary>
            static object Odd(string package)
            {
                var vendor = Assembly.Load(package);
                var lists = ((string[])["Before", "Then"]).Select(name => (List<int>)vendor.GetType($"{package}.{name}")!.GetField("List")!.GetValue(null)!).ToList();
                lists.ForEach(static list => list.Add(1));
                PackageCaches.Add(vendor);
                PackageCaches.Clear();
                Told.Say("any left", PackageCaches.AnyLeft);
                if (vendor.GetType($"{package}.Stubborn")?.GetField("Holds") is { } holds)
                {
                    foreach (var isHeld in (bool[])[true, false])
                    {
                        holds.SetValue(null, isHeld);
                        PackageCaches.Clear();
                        Told.Say(isHeld ? "any left when it holds one" : "any left when it is empty again", PackageCaches.AnyLeft);
                    }
                }

                return string.Join(' ', lists.Select(static list => list.Count));
            }

            /// <summary>파일이 아니라 메모리에서 불러온 패키지. 따로 한 번 더 불러와 볼 수 없다.</summary>
            static void Unseen()
            {
                PackageCaches.Add(Assembly.Load(File.ReadAllBytes(typeof(Other.Names).Assembly.Location)));
                PackageCaches.Clear();
                Told.Say("any left", PackageCaches.AnyLeft);
                PackageCaches.Clear();
                Told.Say("any left again", PackageCaches.AnyLeft);
            }

            static void Look(string when)
            {
                foreach (var (name, value) in ((string, object?)[])[
                    ("private dictionary", Models.HiddenCount), ("concurrent dictionary", Models.Concurrent.Count), ("list", Models.List.Count), ("set", Models.Set.Count), ("queue", Models.Queue.Count), ("bag", Models.Bag.Count),
                    ("sorted list", Models.Sorted.Count), ("hashtable", Models.Table.Count), ("weak table", Models.Weak.Count()), ("dictionary by its interface", Models.ByInterface.Count), ("collection of its own object", Models.OwnCount),
                    ("list of an inner class", Models.Inner.List.Count), ("constants", Models.Constants.Count), ("array", Models.Array[0]), ("immutable list", Models.Immutable.Count), ("frozen set", Models.Frozen.Count), ("text", Models.Text),
                    ("missing list", Models.Missing), ("read-only list", Models.ReadOnly.Count), ("blocking collection", Models.Blocking.Count), ("list of another package", Other.Names.List.Count)])
                    Told.Say($"{when}: {name}", value);
            }
        }
        """;

    static readonly Lazy<(string Name, byte[] Image)[]> Images = new(static () =>
    {
        var absent = ChildProgram.Library("Absent", "namespace Absent; public abstract class Plugin;");
        (string Name, byte[] Image)[] packages =
        [
            ("Vendor", ChildProgram.Library("Vendor", Vendor)), ("Other", ChildProgram.Library("Other", Other)), ("Refuses", ChildProgram.Library("Refuses", Odd("Refuses", "throw new NotSupportedException()"))),
            ("Unwritten", ChildProgram.Library("Unwritten", Odd("Unwritten", "throw new NotImplementedException()"))), ("Optional", ChildProgram.Library("Optional", Optional, absent)),
        ];
        return [.. packages, ("Proofmark.Tests", ChildProgram.Compile("Proofmark.Tests", Program, packages.Select(static one => one.Image)))];
    });

    /// <summary>이상한 패키지는 저마다 제 프로세스에서 본다. 하나가 던지면 뒤의 것까지 비우지 못한다.</summary>
    static readonly Dictionary<string, Lazy<ChildProgram>> Runs = ((string[])["", "Refuses", "Unwritten", "Optional", "Memory"]).ToDictionary(static name => name, static name => new Lazy<ChildProgram>(() => new ChildProgram("Proofmark.Tests", Images.Value).Run(null, name.Length == 0 ? [] : [name])));

    static ChildProgram Run => Runs[""].Value;

    [ClassInitialize]
    public static void Start(TestContext context) => ChildProgram.StartAll(Runs.Values);

    [ClassCleanup]
    public static void Delete() => ChildProgram.DeleteAll(Runs.Values);

    /// <summary>담아 둔 답은 비고, 다시 담으면 다시 빈다.</summary>
    [TestMethod]
    [DataRow("private dictionary")]
    [DataRow("concurrent dictionary")]
    [DataRow("list")]
    [DataRow("set")]
    [DataRow("queue")]
    [DataRow("bag")]
    [DataRow("sorted list")]
    [DataRow("hashtable")]
    [DataRow("weak table")]
    [DataRow("dictionary by its interface")]
    [DataRow("collection of its own object")]
    [DataRow("list of an inner class")]
    public void Kept_answers_are_forgotten(string name)
    {
        Assert.AreEqual("1", Run["before: " + name]);
        Assert.AreEqual("0", Run["after: " + name]);
        Assert.AreEqual("0", Run["after again: " + name]);
    }

    /// <summary>상수 표, 배열, 바뀌지 않는 모음, 비우는 방법이 없는 것, 제품을 부르지 않은 패키지의 것은 그대로다.</summary>
    [TestMethod]
    [DataRow("constants", "2")]
    [DataRow("array", "1")]
    [DataRow("immutable list", "1")]
    [DataRow("frozen set", "1")]
    [DataRow("text", "a")]
    [DataRow("missing list", "null")]
    [DataRow("read-only list", "1")]
    [DataRow("blocking collection", "1")]
    [DataRow("list of another package", "1")]
    public void Other_state_stays(string name, string value)
    {
        Assert.AreEqual(value, Run["before: " + name]);
        Assert.AreEqual(value, Run["after: " + name]);
        Assert.AreEqual(value, Run["after again: " + name]);
    }

    [TestMethod]
    public void Package_that_called_the_product_is_known()
    {
        Assert.AreEqual("False", Run["any at first"]);
        Assert.AreEqual("went on", Run["nothing to clear"]);
        Assert.AreEqual("True", Run["any"]);
        Assert.AreEqual("went on", Run["clear"]);
    }

    /// <summary>비울 수 없는 모음이 있어도 나머지는 비운다.</summary>
    [TestMethod]
    [DataRow("Refuses", DisplayName = "A collection that says it cannot be emptied")]
    [DataRow("Unwritten", DisplayName = "A collection whose Clear is not written")]
    [DataRow("Optional", DisplayName = "A package with a type that cannot be loaded")]
    public void Collection_that_cannot_be_emptied_does_not_stop_the_rest(string package) => Assert.AreEqual("0 0", Runs[package].Value["odd"]);

    /// <summary>
    /// 비운 뒤에도 옛 답이 남았을 수 있으면 그렇다고 말한다: 비우는 방법이 없거나 비우다 던져 무엇이 남은 모음이 있거나, 무엇이 캐시인지 알 수 없는 패키지가 있다. 말하지 않으면 원래 코드의 답을 본 결과를 틀린 코드의 것으로 읽는다.
    /// 던져도 남은 것이 없으면 아니다.
    /// </summary>
    [TestMethod]
    [DataRow("", "any left at first", "False")]
    [DataRow("", "any left", "True")]
    [DataRow("Optional", "any left", "False")]
    [DataRow("Refuses", "any left", "False")]
    [DataRow("Refuses", "any left when it holds one", "True")]
    [DataRow("Refuses", "any left when it is empty again", "False")]
    [DataRow("Memory", "any left", "True")]
    [DataRow("Memory", "any left again", "True")]
    public void Answers_that_may_be_left_are_told(string package, string when, string isLeft) => Assert.AreEqual(isLeft, Runs[package].Value[when]);
}
