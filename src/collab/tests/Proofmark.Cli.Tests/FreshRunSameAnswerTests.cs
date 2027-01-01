using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 두 번 부른 답이 같은지만 묻는 property는 약하다(#226): 무엇을 부르든 같은 답을 내는 틀린 제품에서도 통과한다. 수나 record가 답이면 지금도 그렇다. 틀린 코드가 부를 때마다 새로 만든 물건끼리 같지 않으면, 이 단언 하나로 틀린 코드를 모두 거부한 것이 된다.
/// 초안 밖 가정(테스트 에이전트): 원래 코드의 답이 서로 같다면(Equals), 빈 물건끼리도 같다. 바로 그 물건인지(AreSame) 묻는 것은 정하지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunSameAnswerTests
{
    static readonly Dictionary<string, (string Member, string Body)> Weak = new(StringComparer.Ordinal)
    {
        // 지금도 막는 것
        ["a class of the product"] = ("Rate At(int x) => new(x);", "AreEqual(@, @)"),
        ["an interface of the product"] = ("IRate At(int x) => new Rate(x);", "AreEqual(@, @)"),
        ["an interface of the product in a task"] = ("Task<IRate> At(int x) => Task.FromResult<IRate>(new Rate(x));", "AreEqual(await @, await @)"),
        ["an interface of the product in a tuple"] = ("Tuple<int, IRate> At(int x) => Tuple.Create(x, (IRate)new Rate(x));", "AreEqual(@, @)"),
        ["an abstract class that is not a record"] = ("Fee At(int x) => new Fixed(x);", "AreEqual(@, @)"),
        ["an interface of .NET"] = ("IFormatProvider At(int x) => System.Globalization.CultureInfo.InvariantCulture;", "AreEqual(@, @)"),
        ["an object"] = ("object At(int x) => x;", "AreEqual(@, @)"),
        ["the hash of an interface"] = ("IRate At(int x) => new Rate(x);", "AreEqual(@.GetHashCode(), @.GetHashCode())"),
        // 부를 때마다 새것인지만 묻는 것도 약하다. 늘 한 물건을 주어 위의 것을 막으면 여기서 떨어진다.
        ["a new one each time"] = ("IRate At(int x) => new Rate(x);", "AreNotSame(@, @)"),
    };

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, "using Makers;\n" + CodeOf(Weak.Select(static (row, i) => (row.Key, Check($"Assert.{row.Value.Body.Replace("@", $"Make{i}.At(x)", StringComparison.Ordinal)};")))),
        added: new AddedAssembly("Makers", TestApps.Compile("Makers", """
            using System;
            using System.Threading.Tasks;

            namespace Makers;

            public interface IRate { int Percent { get; } }
            public sealed record Rate(int Percent) : IRate;
            public abstract class Fee { public abstract int Amount { get; } }
            public sealed class Fixed(int amount) : Fee
            {
                public override int Amount => amount;
                public override bool Equals(object? other) => other is Fixed one && one.Amount == Amount;
                public override int GetHashCode() => Amount;
            }

            """ + string.Join("\n", Weak.Values.Select(static (row, i) => $"public static class Make{i} {{ public static {row.Member} }}"))), IsProduct: true)));

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    [ClassCleanup]
    public static void Delete()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> Names => Weak.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(Names))]
    public void A_property_that_only_asks_twice_is_not_proven(string name) => AssertVerdict(Verdicts.Value, name, Expected.Both(Unrejected.Passed));
}
