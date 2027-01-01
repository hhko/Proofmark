using static Proofmark.Cli.Tests.FreshApp;
using static Proofmark.Cli.Tests.HandMade;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 한 메서드의 답을 property 둘이 본 실행(#226). 앞의 것은 제품이 받은 바로 그 열거를 돌려주는지도 묻는다. 그런 property에는 답을 감싸 보여 줄 수 없지만, 그렇다고 그것이 본 답을 지어내면 안 된다: 빈 값이 아니었다고 하면 이웃의 약한 property까지 증명되고, 빈 값이었다고 하면 맞는 이웃이 증명을 잃는다.
/// 답은 실제 앱에서 얻고, 리포트까지 이어 본다. 메서드 하나가 낸 답을 어떻게 적는지는 <see cref="FreshRunCalledTests"/>가, 규칙은 <see cref="RejectionTests"/>가 본다.
/// 초안 밖 가정(테스트 에이전트): 늘 빈 값인 메서드의 이름은 받은 열거인지 묻는 property에도 나온다. 그것도 그 메서드를 불렀다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunAlwaysBlankTests
{
    const string Asks = "Lists.AsksForTheSame", Neighbor = "Lists.Neighbor";

    const string Product = """
        using System.Collections.Generic;

        namespace Walks;

        public static class Lists
        {
            public static IEnumerable<int> Same(IEnumerable<int> given) => given;
            public static IEnumerable<int> Upto(int count) { for (var i = 0; i < count; i++) yield return i; }
            public static int Next(int x) => x + 1;
        }
        """;

    [TestMethod]
    // 약한 쪽: 누구도 Upto에서 하나도 받지 못했다. 이웃은 Next로 틀린 코드를 모두 거부하므로, 막는 것은 이것뿐이다.
    [DataRow("0", "Walks.Lists.Upto(int)")]
    // 맞는 쪽: 받은 열거인지 묻는 property가 Upto에서 여럿을 받았다.
    [DataRow("x", null)]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void A_sequence_counts_as_what_it_gave_even_to_a_property_that_asks_for_the_same_one(string count, string? alwaysBlank)
    {
        using var app = new FreshApp(TestFramework.MSTest, "using Walks;\n" + CodeOf(
            (Asks, "static IEnumerable<int> Own(int n) { for (var i = 1; i <= n; i++) yield return i; } " + Check($"var own = Own(x); Assert.AreSame(own, Lists.Same(own)); Assert.AreEqual(x, Lists.Same(own).Count()); Assert.AreEqual({count}, Lists.Upto({count}).Count());")),
            (Neighbor, Check("Assert.AreEqual(x + 1, Lists.Next(x)); Assert.AreEqual(0, Lists.Upto(0).Count());"))),
            added: new AddedAssembly("Walks", TestApps.Compile("Walks", Product), IsProduct: true));
        var verdicts = app.Judge();
        foreach (var id in (string[])[Asks, Neighbor]) AssertVerdict(verdicts, id, Expected.Rejected);

        using var build = Build.Of([new(Asks, Passes), new(Neighbor, Passes)]);
        var results = NewDirectory();
        try
        {
            build.RunInto(results.FullName);
            var run = Decide(results.FullName, [new(build.Mvid, verdicts)]);

            foreach (var id in (string[])[Asks, Neighbor])
            {
                CollectionAssert.AreEqual(alwaysBlank is null ? [] : new[] { alwaysBlank }, AlwaysBlankOf(run.Entry(id)), $"{id}:\n{run.Stdout}");
                Assert.AreEqual(alwaysBlank is null, run.Verdict(id) == Proven, $"{id}:\n{run.Stdout}");
            }
        }
        finally
        {
            Delete(results);
        }
    }
}
