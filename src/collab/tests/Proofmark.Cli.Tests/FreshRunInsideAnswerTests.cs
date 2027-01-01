using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 답이 담고 있는 것도 답이다(#226). 틀린 코드가 낸 물건이나 구조체나 튜플 안의 글과 목록이 null이면 두 가지가 틀어진다. 안의 것이 있는지만 묻는 약한 property가 증명되고, 안의 것을 읽어 견주는 맞는 property는 단언에 닿기 전에 예외로 끝나 증명을 잃는다.
/// 초안 밖 가정(테스트 에이전트): 안의 것이 만들 수 있는 형식이면 그것도 같은 stub의 빈 값이다. 형식이 저를 담는 것(나무의 부모)을 어디까지 만드는지는 정하지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunInsideAnswerTests
{
    /// <summary>제품의 메서드, 안의 것이 있는지만 묻는 단언, 그것을 읽어 견주는 단언(@는 답).</summary>
    static readonly Dictionary<string, (string Member, string Weak, string Strong)> Answers = new(StringComparer.Ordinal)
    {
        ["a text in a record"] = ("Order At(int x) => new(\"a\" + x, [x], new Rate(x));", "@.Name", "AreEqual(1 + x.ToString().Length, @.Name.Length)"),
        ["a list in a record"] = ("Order At(int x) => new(\"a\" + x, [x], new Rate(x));", "@.Lines", "AreEqual(1, @.Lines.Count)"),
        ["an interface in a record"] = ("Order At(int x) => new(\"a\" + x, [x], new Rate(x));", "@.Rate", "AreEqual(x, @.Rate.Percent)"),
        ["a text in a class with a default"] = ("Plain At(int x) => new() { Name = \"a\" + x };", "@.Name", "AreEqual(1 + x.ToString().Length, @.Name.Length)"),
        ["a text in a struct"] = ("Money At(int x) => new(\"a\" + x, x);", "@.Currency", "AreEqual(1 + x.ToString().Length, @.Currency.Length)"),
        ["a text in a value tuple"] = ("(string Name, int Size) At(int x) => (\"a\" + x, x);", "@.Name", "AreEqual(1 + x.ToString().Length, @.Name.Length)"),
    };

    static string Weak(string name) => name + ", only whether there is one";

    static string Strong(string name) => name + ", read";

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, "using Makers;\n" + CodeOf(Answers.SelectMany(static (row, i) => ((string, string)[])
        [
            (Weak(row.Key), Check($"Assert.IsNotNull({row.Value.Weak.Replace("@", $"Make{i}.At(x)", StringComparison.Ordinal)});")),
            (Strong(row.Key), Check($"Assert.{row.Value.Strong.Replace("@", $"Make{i}.At(x)", StringComparison.Ordinal)};")),
        ])),
        added: new AddedAssembly("Makers", TestApps.Compile("Makers", """
            using System.Collections.Generic;

            namespace Makers;

            public interface IRate { int Percent { get; } }
            public sealed record Rate(int Percent) : IRate;
            public sealed record Order(string Name, List<int> Lines, IRate Rate);
            public sealed class Plain { public string Name { get; init; } = ""; }
            public readonly record struct Money(string Currency, int Amount);

            """ + string.Join("\n", Answers.Values.Select(static (row, i) => $"public static class Make{i} {{ public static {row.Member} }}"))), IsProduct: true)));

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
    public void A_property_that_only_asks_whether_there_is_something_inside_is_not_proven(string name) => AssertVerdict(Verdicts.Value, Weak(name), Expected.Both(Unrejected.Passed));

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(Names))]
    public void A_property_that_reads_what_is_inside_is_proven(string name) => AssertVerdict(Verdicts.Value, Strong(name), Expected.Rejected);
}
