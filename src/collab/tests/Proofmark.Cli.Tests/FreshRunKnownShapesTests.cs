using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 답의 형식이 추상이고 제품에 그 하위 형식이 둘뿐이면, "없거나 그 둘 가운데 하나다"는 제품의 본문이 어떻게 틀려도 참이라 약하다. 틀린 코드가 제품에 없는 하위 형식의 물건을 주면 이 단언 하나로 틀린 코드를 모두 거부한 것이 된다.
/// 짝이 되는 맞는 property는 거부를 잃지 않는다: 둘 가운데 어느 것이어야 하는지, 값이 얼마인지 보는 것.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>약한 것은 고르지 않아도 된다. 골랐으면 틀린 코드를 하나도 거부하지 못한다. 까닭의 이름은 정하지 않는다.</item>
/// <item>어느 하나여야 한다는 맞는 것은 하나만 거부해도 된다: 하위 형식이 둘뿐이라, 틀린 코드 하나는 맞는 형식을 낼 수 있다. 값을 보는 것은 지금처럼 둘 다 거부한다.</item>
/// <item>밖에서 누구나 구현할 수 있는 공개 인터페이스는 정하지 않아 시험하지 않는다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunKnownShapesTests
{
    const string Records = "public sealed record Circle(int Size) : Shape; public sealed record Box(int Size) : Shape;";

    const string Classes = "public sealed class Circle(int size) : Shape { public int Size { get; } = size; } public sealed class Box(int size) : Shape { public int Size { get; } = size; }";

    /// <summary>제품에서 형식들을 담은 클래스의 이름, 그 안의 형식들, 추상 형식의 이름, 하위 형식들이 있는 곳.</summary>
    static readonly (string Name, string Types, string Shape, string Within)[] Families =
    [
        ("OpenRecord", $"public abstract record Shape; {Records}", "Shape", ""),
        ("OpenClass", $"public abstract class Shape; {Classes}", "Shape", ""),
        // 아래는 밖에서 물려받을 수 없다.
        ("PrivateRecord", $"public abstract record Shape {{ Shape() {{ }} {Records} }}", "Shape", "Shape."),
        ("PrivateClass", $"public abstract class Shape {{ Shape() {{ }} {Classes} }}", "Shape", "Shape."),
        ("InternalClass", $"public abstract class Shape {{ internal Shape() {{ }} }} {Classes}", "Shape", ""),
        ("PrivateProtectedClass", $"public abstract class Shape {{ private protected Shape() {{ }} }} {Classes}", "Shape", ""),
        ("InternalMember", "public abstract class Shape { internal abstract int Key { get; } } public sealed class Circle(int size) : Shape { public int Size { get; } = size; internal override int Key => 1; } public sealed class Box(int size) : Shape { public int Size { get; } = size; internal override int Key => 2; }", "Shape", ""),
        ("InternalInterface", "public interface Shape { internal int Key { get; } } public sealed record Circle(int Size) : Shape { int Shape.Key => 1; } public sealed record Box(int Size) : Shape { int Shape.Key => 2; }", "Shape", ""),
        ("Generic", "public abstract record Shape<T> { Shape() { } public sealed record Circle(T Size) : Shape<T>; public sealed record Box(T Size) : Shape<T>; }", "Shape<int>", "Shape<int>."),
    ];

    static readonly string Product = "using System.Threading.Tasks;\nnamespace Shapes;\n" + string.Join("\n", Families.Select(static f => $$"""
        public static class {{f.Name}}
        {
            {{f.Types}}
            public static {{f.Shape}} Circled(int x) => new {{f.Within}}Circle(x);
            public static {{f.Shape}} Boxed(int x) => new {{f.Within}}Box(x);
            public static {{f.Shape}} Either(int x) => x % 2 == 0 ? new {{f.Within}}Circle(x) : new {{f.Within}}Box(x);
            public static Task<{{f.Shape}}> Later(int x) => Task.FromResult(Either(x));
            public static int Area({{f.Shape}} shape) => shape switch { {{f.Within}}Circle c => 3 * c.Size * c.Size, {{f.Within}}Box b => b.Size * b.Size, _ => 0 };
        }
        """)) + "\npublic interface IRate { int Percent { get; } } public sealed record Rate(int Percent) : IRate; public static class Rates { public static IRate At(int x) => new Rate(x); }";

    const string Circle = "PrivateRecord.Shape.Circle", Box = "PrivateRecord.Shape.Box";

    static readonly Dictionary<string, string> Weak = ((KeyValuePair<string, string>[])
    [
        .. Families.Select(static f => KeyValuePair.Create("one of the two: " + f.Name, $"Assert.IsTrue({f.Name}.Either(x) is null or {f.Name}.{f.Within}Circle or {f.Name}.{f.Within}Box);")),
        new("one of the two, in a task", $"Assert.IsTrue(await PrivateRecord.Later(x) is null or {Circle} or {Box});"),
        new("one of the two, by a switch expression", $"Assert.IsTrue(PrivateRecord.Either(x) switch {{ null => true, {Circle} => true, {Box} => true, _ => false }});"),
        new("one of the two, by a switch that fails", $"switch (PrivateRecord.Either(x)) {{ case null: case {Circle}: case {Box}: break; default: Assert.Fail(\"unknown\"); break; }}"),
        new("one of the two, by GetType", $"var type = PrivateRecord.Either(x)?.GetType(); Assert.IsTrue(type is null || type == typeof({Circle}) || type == typeof({Box}));"),
        // 기본 줄이 단언이 아닌 예외로 끝나, 지금도 거부로 세지 않는다.
        new("one of the two, by a switch that throws", $"Assert.IsGreaterThanOrEqualTo(0, PrivateRecord.Either(x) switch {{ null => 0, {Circle} c => c.Size, {Box} b => b.Size, _ => throw new InvalidOperationException() }});"),
    ]).ToDictionary(StringComparer.Ordinal);

    /// <summary>맞는 property와, 적어도 거부해야 하는 틀린 코드의 수.</summary>
    static readonly Dictionary<string, (string Body, int AtLeast)> Strong = ((KeyValuePair<string, (string, int)>[])
    [
        // 늘 같은 하위 형식을 주는 구현은 circle이나 box 가운데 한쪽을 잃는다.
        .. Families.Select(static (f, i) => KeyValuePair.Create($"has to be a {(i % 2 == 0 ? "circle" : "box")}: {f.Name}",
            (i % 2 == 0 ? $"Assert.IsInstanceOfType<{f.Name}.{f.Within}Circle>({f.Name}.Circled(x));" : $"Assert.IsInstanceOfType<{f.Name}.{f.Within}Box>({f.Name}.Boxed(x));", 1))),
        new("has to be a box: PrivateRecord", ($"Assert.AreEqual(typeof({Box}), PrivateRecord.Boxed(x)?.GetType());", 1)),
        new("which of the two", ($"Assert.AreEqual(x % 2 == 0, PrivateRecord.Either(x) is {Circle});", 2)),
        new("the size", ($"Assert.AreEqual(x, (PrivateRecord.Circled(x) as {Circle})?.Size);", 2)),
        new("the area", ($"Assert.AreEqual(3 * x * x, PrivateRecord.Area(new {Circle}(x)));", 2)),
        new("the value of an interface", ("Assert.AreEqual(x, Rates.At(x).Percent);", 2)),
    ]).ToDictionary(StringComparer.Ordinal);

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, "using Shapes;\n" + CodeOf([.. Weak.Select(static r => (r.Key, Check(r.Value))), .. Strong.Select(static r => (r.Key, Check(r.Value.Body)))]),
        added: new AddedAssembly("Shapes", TestApps.Compile("Shapes", Product), IsProduct: true)));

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
    public void A_property_that_every_body_of_the_product_satisfies_is_not_proven(string name)
    {
        if (LeftOut(name) is not null) return;
        var verdict = Verdicts.Value.Single(v => v.Id == name);
        Assert.IsNull(verdict.Why, Shown([verdict]));
        Assert.HasCount(2, verdict.Stubs, Shown([verdict]));
        Assert.AreEqual(0, verdict.Rejected, Shown([verdict]));
    }

    public static IEnumerable<string> StrongNames => Strong.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(StrongNames))]
    public void A_property_that_asks_for_one_of_them_or_a_value_still_rejects(string name)
    {
        Assert.IsNull(LeftOut(name));
        var verdict = Verdicts.Value.Single(v => v.Id == name);
        Assert.IsNull(verdict.Why, Shown([verdict]));
        Assert.IsGreaterThanOrEqualTo(Strong[name].AtLeast, verdict.Rejected, Shown([verdict]));
    }
}
