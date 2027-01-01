using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 답이 null이 아닌지만 묻는 property는 약하다: 아무 답이나 내는 틀린 제품에서도 통과한다. 답의 형식이 무엇이든 증명되지 않아야 한다. 틀린 답이 null인 형식에서는 그 단언 하나로 틀린 코드를 모두 거부한 것이 된다.
/// 짝이 되는 맞는 property는 같은 답을 기대하는 답과 견준다. 이것은 지금처럼 증명된다: null인 답을 거부한 것을 모두 세지 않거나, 그런 형식을 고르지 않는 것으로 위의 것을 막으면 여기서 떨어진다.
/// 답의 멤버를 바로 읽는 맞는 property가 어떻게 되는지는 여기서 정하지 않는다(<see cref="FreshRunAnswerTests"/>).
/// 초안 밖 가정(테스트 에이전트): 약한 것은 고르지 않아도 된다. 골랐으면 default도 negative도 거부하지 못한 것이다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunNotNullTests
{
    /// <summary>제품의 메서드와, 그 답(@)을 기대하는 답과 견주는 단언.</summary>
    static readonly Dictionary<string, (string Member, string Strong)> Answers = new(StringComparer.Ordinal)
    {
        // 지금도 막는 것. 여기 있는 것만 막으면 아래가 떨어진다.
        ["a class of the product"] = ("Rate At(int x) => new(x);", "AreEqual(new Rate(x), @)"),
        ["a class of .NET"] = ("Uri At(int x) => new(\"http://a/\" + x);", "AreEqual(new Uri(\"http://a/\" + x), @)"),
        // 생성자만으로는 만들 수 없어, 틀린 답이 null이 되기 쉬운 것
        ["an interface of the product"] = ("IRate At(int x) => new Rate(x);", "AreEqual<object>(new Rate(x), @)"),
        ["an interface of the product in a task"] = ("Task<IRate> At(int x) => Task.FromResult<IRate>(new Rate(x));", "AreEqual<object>(new Rate(x), await @)"),
        ["an abstract class of the product"] = ("Shape At(int x) => new Square(x);", "AreEqual<object>(new Square(x), @)"),
        ["an interface of .NET"] = ("IFormatProvider At(int x) => System.Globalization.CultureInfo.InvariantCulture;", "AreEqual<object>(System.Globalization.CultureInfo.InvariantCulture, @)"),
        ["an abstract class of .NET"] = ("System.Text.Encoding At(int x) => System.Text.Encoding.UTF8;", "AreEqual(System.Text.Encoding.UTF8, @)"),
        ["a class of .NET that needs arguments"] = ("System.IO.StreamReader At(int x) => new(new System.IO.MemoryStream([65]));", "AreEqual(\"A\", @?.ReadToEnd())"),
        ["a generic class of .NET"] = ("Tuple<int, int> At(int x) => Tuple.Create(x, x + 1);", "AreEqual(Tuple.Create(x, x + 1), @)"),
        ["a function"] = ("Func<int> At(int x) => () => x;", "AreEqual(x, @?.Invoke())"),
        ["a class of a package"] = ("Acme.Part At(int x) => new(x);", "AreEqual(x, @?.Size)"),
        ["an interface of a package"] = ("Acme.IPart At(int x) => new Acme.Part(x);", "AreEqual(x, @?.Size)"),
    };

    static string Weak(string name) => name + ", only whether there is one";

    static string Strong(string name) => name + ", compared";

    static readonly Lazy<FreshApp> App = new(() =>
    {
        var package = TestApps.Compile("Acme", "namespace Acme; public interface IPart { int Size { get; } } public sealed class Part(int size) : IPart { public int Size => size; }");
        var product = TestApps.Compile("Makers", """
            using System;
            using System.Threading.Tasks;

            namespace Makers;

            public interface IRate { int Percent { get; } }
            public sealed record Rate(int Percent) : IRate;
            public abstract record Shape;
            public sealed record Square(int Side) : Shape;

            """ + string.Join("\n", Answers.Values.Select(static (row, i) => $"public static class Make{i} {{ public static {row.Member} }}")), [package]);
        return new(TestFramework.MSTest, "using Makers;\n" + CodeOf(Answers.SelectMany(static (row, i) => ((string, string)[])
        [
            (Weak(row.Key), Check(row.Value.Member.StartsWith("Task<", StringComparison.Ordinal) ? $"Assert.IsNotNull(await Make{i}.At(x));" : $"Assert.IsNotNull(Make{i}.At(x));")),
            (Strong(row.Key), Check($"Assert.{row.Value.Strong.Replace("@", $"Make{i}.At(x)", StringComparison.Ordinal)};")),
        ])), added: [new("Makers", product, IsProduct: true), new("Acme", package, IsProduct: false, IsPackage: true)]);
    });

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    [ClassCleanup]
    public static void Delete()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> Names => Answers.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(Names))]
    public void A_property_that_only_asks_whether_there_is_an_answer_is_not_proven(string name)
    {
        if (App.Value.With(Weak(name)).Properties.Single().LeftOut is null) AssertVerdict(Verdicts.Value, Weak(name), Expected.Both(Unrejected.Passed));
    }

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(Names))]
    public void A_property_that_compares_the_answer_is_still_proven(string name)
    {
        Assert.IsNull(App.Value.With(Strong(name)).Properties.Single().LeftOut);
        AssertVerdict(Verdicts.Value, Strong(name), Expected.Rejected);
    }
}
