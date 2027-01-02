using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 틀린 코드가 낸 물건의 안에 남은 null은, 그것이 있는지만 묻는 약한 property를 증명해서는 안 된다. 남는 자리는 둘이다.
/// 저를 담는 형식의 안쪽(#412)과, 만들지 못한 값이 든 private 필드(#414). 뒤의 것은 생성기 표시가 붙은 멤버나 패키지의 멤버처럼 틀린 코드에서도 원래 본문이 도는 것이 내준다.
/// 짝이 되는 맞는 property는 지금처럼 증명된다: 안쪽의 값을 견주는 것, 사슬을 끝까지 걷는 것, 그 필드를 읽지 않는 것.
/// 초안 밖 가정(테스트 에이전트): 약한 것은 고르지 않아도 된다. 골랐으면 틀린 코드를 하나도 거부하지 못하고, 까닭은 통과했다는 것이나 답을 만들지 못했다는 것이다. 둘 가운데 무엇인지는 정하지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunNullInsideTests
{
    const string Package = """
        using System.Threading;

        namespace Acme;

        public class Link(int size, Link? next)
        {
            readonly Link? next = next;
            public int Size { get; } = size;
            public Link? Next => next;
        }

        public class Part(int size, Mutex held)
        {
            readonly Mutex held = held;
            public int Size { get; } = size;
            public Mutex Held => held;
            public Mutex Give() => held;
        }

        public abstract class Base(int size, Mutex held)
        {
            readonly Mutex held = held;
            public int Size { get; } = size;
            public Mutex Held => held;
        }

        public class Box(Part part)
        {
            readonly Part part = part;
            public int Size => part.Size;
            public Mutex Held => part.Held;
        }
        """;

    const string Product = """
        using System;
        using System.CodeDom.Compiler;
        using System.Threading;

        namespace Walks;

        public sealed class Node(int size, Node? next) { public int Size { get; } = size; public Node? Next { get; } = next; }
        public sealed record Link(int Size, Link? Next);
        public sealed record Order(int Size, Customer? By);
        public sealed record Customer(int Size, Order? Last);
        public sealed record Late(int Size, Lazy<Late?>? Next);

        public sealed class Marked(int size)
        {
            readonly Mutex held = new();
            public int Size { get; } = size;
            [GeneratedCode("a", "1")] public Mutex Held => held;
            [GeneratedCode("a", "1")] public Mutex Give() => held;
        }

        public sealed class Derived(int size, Mutex held) : Acme.Base(size, held);
        public sealed record Holder(int Size, Acme.Part One);

        public static class Make
        {
            public static Node Node(int x) => new(x, new(x + 1, null));
            public static Link Link(int x) => new(x, new(x + 1, new(x + 2, null)));
            public static Order Order(int x) => new(x, new(x + 1, new(x + 2, null)));
            public static Late Late(int x) => new(x, new(new Late(x + 1, null)));
            public static Acme.Link Chain(int x) => new(x, new(x + 1, null));
            public static Marked Marked(int x) => new(x);
            public static Acme.Part Part(int x) => new(x, new());
            public static Derived Derived(int x) => new(x, new());
            public static Holder Holder(int x) => new(x, new(x, new()));
            public static Acme.Box Box(int x) => new(new(x, new()));
        }
        """;

    /// <summary>있는지만 묻는 자리.</summary>
    static readonly Dictionary<string, string> Weak = new(StringComparer.Ordinal)
    {
        // 저를 담는 형식(#412)
        ["linked: a class"] = "Make.Node(x).Next",
        ["linked: a record"] = "Make.Link(x).Next",
        // 첫 겹만 채우고 둘째 겹이 null이어도 증명되지 않아야 한다.
        ["linked: two deep"] = "Make.Link(x).Next?.Next",
        ["linked: two types that hold each other"] = "Make.Order(x).By?.Last",
        ["linked: a lazy value"] = "Make.Late(x).Next?.Value",
        ["linked: a private field of a package class"] = "Make.Chain(x).Next",
        // private 필드의 만들지 못한 값(#414). 앞의 넷이 이슈가 재현한 모양이다.
        ["private: a generated property"] = "Make.Marked(x).Held",
        ["private: a package class"] = "Make.Part(x).Held",
        ["private: a package base"] = "Make.Derived(x).Held",
        ["private: a package class in a record"] = "Make.Holder(x).One.Held",
        ["private: a generated method"] = "Make.Marked(x).Give()",
        ["private: a method of a package"] = "Make.Part(x).Give()",
        ["private: a package class in a package class"] = "Make.Box(x).Held",
    };

    static readonly Dictionary<string, string> Strong = new(StringComparer.Ordinal)
    {
        // 안쪽의 값을 견준다.
        ["reads inside: a class"] = "Assert.AreEqual(x + 1, Make.Node(x).Next?.Size);",
        ["reads inside: a record"] = "Assert.AreEqual(x + 1, Make.Link(x).Next?.Size);",
        ["reads inside: two deep"] = "Assert.AreEqual(x + 2, Make.Link(x).Next?.Next?.Size);",
        ["reads inside: two types that hold each other"] = "Assert.AreEqual(x + 2, Make.Order(x).By?.Last?.Size);",
        ["reads inside: a lazy value"] = "Assert.AreEqual(x + 1, Make.Late(x).Next?.Value?.Size);",
        ["reads inside: a private field of a package class"] = "Assert.AreEqual(x + 1, Make.Chain(x).Next?.Size);",
        // 틀린 코드가 준 사슬에 끝이 없으면 걷기가 끝나지 않아 증명을 잃는다.
        ["walks the chain"] = "var sum = 0; for (var at = Make.Link(x); at is not null; at = at.Next) sum += at.Size; Assert.AreEqual(3 * x + 3, sum);",
        ["compares the chain"] = "Assert.AreEqual(new Link(x, new(x + 1, new(x + 2, null))), Make.Link(x));",
        // 안쪽도 그 필드도 읽지 않는다. 그런 자리가 있다는 것만으로 거부를 세지 않으면 떨어진다.
        ["reads beside: a class"] = "Assert.AreEqual(x, Make.Node(x).Size);",
        ["reads beside: a private field of a package class"] = "Assert.AreEqual(x, Make.Chain(x).Size);",
        ["reads beside: generated members"] = "Assert.AreEqual(x, Make.Marked(x).Size);",
        ["reads beside: a package class"] = "Assert.AreEqual(x, Make.Part(x).Size);",
        ["reads beside: a package base"] = "Assert.AreEqual(x, Make.Derived(x).Size);",
        ["reads beside: a package class in a record"] = "Assert.AreEqual(x, Make.Holder(x).One.Size);",
        ["reads beside: a package class in a package class"] = "Assert.AreEqual(x, Make.Box(x).Size);",
    };

    static readonly Lazy<FreshApp> App = new(() =>
    {
        var package = TestApps.Compile("Acme", Package);
        return new(TestFramework.MSTest, "using Walks;\n" + CodeOf([.. Weak.Select(static r => (r.Key, Check($"Assert.IsNotNull({r.Value});"))), .. Strong.Select(static r => (r.Key, Check(r.Value)))]),
            added: [new("Walks", TestApps.Compile("Walks", Product, [package]), IsProduct: true), new("Acme", package, IsProduct: false, IsPackage: true)]);
    });

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    static string? LeftOut(string name) => App.Value.With(name).Properties.Single().LeftOut;

    [ClassCleanup]
    public static void Delete()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> WeakNames => Weak.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(WeakNames))]
    public void A_property_that_only_asks_whether_there_is_something_inside_is_not_proven(string name)
    {
        if (LeftOut(name) is not null) return;
        var verdict = Verdicts.Value.Single(v => v.Id == name);
        var shown = Shown([verdict]);
        Assert.IsNull(verdict.Why, shown);
        Assert.HasCount(2, verdict.Stubs, shown);
        foreach (var stub in verdict.Stubs) Assert.IsTrue(stub.Why is Unrejected.Passed or Unrejected.NoAnswer, shown);
    }

    public static IEnumerable<string> StrongNames => Strong.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(StrongNames))]
    public void A_property_that_reads_a_value_is_still_proven(string name)
    {
        Assert.IsNull(LeftOut(name));
        AssertVerdict(Verdicts.Value, name, Expected.Rejected);
    }
}
