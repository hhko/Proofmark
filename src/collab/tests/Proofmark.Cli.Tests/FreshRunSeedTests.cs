using System.Globalization;
using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 실행마다 새 seed를 고르는 property(<see cref="PropertyOptions.Explore"/>)는 첫 실행이 고른 seed로 다시 부른다(Q606). 새로 고르면 첫 실행이 보지 않은 사례로 판정하고, 부를 때마다 답이 달라진다.
/// 여기의 property는 사례가 하나이고, 뽑은 값이 아는 값일 때만 답이 다르다. 다른 seed에서 그 값이 나올 일은 백만에 하나이므로 맞는 seed로 돌았는지가 답에 드러난다.
/// 초안 밖 가정(테스트 에이전트): seed는 property ID마다 따로 <see cref="ClosedApp.Seeds"/>로 받고, 거기에는 첫 실행이 무작위로 고른 것만 있다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunSeedTests
{
    static readonly Picked Weak = After(1), Right = After(Weak.Seed + 1), Written = After(Right.Seed + 1), Usual = At(Prop.SeedFor("a property with its usual seed"));

    static readonly Dictionary<string, (string Options, string Body, ulong? Seed, Expected Expected)> Rows = new(StringComparer.Ordinal)
    {
        // 첫 실행의 사례에서는 약하다. 다른 사례로 보면 거부했다고 잘못 답한다.
        ["weak in the cases that ran"] = ("Explore = true, ", string.Create(CultureInfo.InvariantCulture, $"Assert.IsTrue(x == {Weak.Value} || Numbers.Twice(x) == x + x);"), Weak.Seed, Expected.Both(Unrejected.Passed)),
        // 원래 코드도 그 사례로 돈다. 다른 사례로 부르면 준비가 필요한 property처럼 보인다.
        ["right in the cases that ran"] = ("Explore = true, ", OnlyAt(Right), Right.Seed, Expected.Rejected),
        // 코드에 적힌 seed와, 아무것도 적지 않은 property의 seed는 그대로다.
        ["a property with a written seed"] = (string.Create(CultureInfo.InvariantCulture, $"Seed = {Written.Seed}, "), OnlyAt(Written), null, Expected.Rejected),
        ["a property with its usual seed"] = ("", OnlyAt(Usual), null, Expected.Rejected),
    };

    /// <summary>그 값에서만 원래 코드가 통과하고, 틀린 코드는 그 값에서도 떨어진다.</summary>
    static string OnlyAt(Picked at) => string.Create(CultureInfo.InvariantCulture, $"Assert.AreEqual(x == {at.Value} ? x + x : -5, Numbers.Twice(x));");

    sealed record Picked(ulong Seed, int Value);

    static Picked At(ulong seed)
    {
        var value = 0;
        Prop.Check("Sample.Seed", d => value = d.Draw(Gen.Int(1, 1_000_000)), new() { Seed = seed, Examples = 1 });
        return new(seed, value);
    }

    /// <summary>작은 값과 양 끝은 다른 seed에서도 자주 나오므로 건너뛴다.</summary>
    static Picked After(ulong seed) => At(seed) is { Value: > 1_000 and < 999_000 } picked ? picked : After(seed + 1);

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() =>
    {
        using var app = FreshApp.Of(Rows.Select(static r => (r.Key, $"{Mark} public void P() => Prop.Check(d => {{ var x = d.Draw(Gen.Int(1, 1_000_000)); {r.Value.Body} }}, new PropertyOptions {{ {r.Value.Options}Examples = 1 }});")));
        return Judge(app.With() with { Seeds = Rows.Where(static r => r.Value.Seed is not null).ToDictionary(static r => r.Key, static r => r.Value.Seed!.Value, StringComparer.Ordinal) }, app.Temporary);
    });

    public static IEnumerable<string> Names => Rows.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void A_property_is_called_with_the_cases_that_ran(string id) => AssertVerdict(Verdicts.Value, id, Rows[id].Expected);
}
