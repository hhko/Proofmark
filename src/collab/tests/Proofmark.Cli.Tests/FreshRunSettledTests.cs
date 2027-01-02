using System.Globalization;
using static Proofmark.Cli.Tests.FreshApp;
using static Proofmark.Cli.Tests.HandMade;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 부를 때마다 새로 정해지는 값에 닿는 property는 원래 코드와 틀린 코드를 번갈아 20번 돌려, 원래 코드가 모두 통과하고 틀린 코드가 모두 단언으로 실패할 때만 거부로 센다(#268, Q683).
/// 몇 번째에 달라지는지는 우연에 맡기지 않는다: 앱이 밖의 파일로 부른 차례를 세고(<c>Notes.Next</c>), 그 차례에 답을 바꾼다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>되풀이하는 동안 결과가 갈려 거부로 세지 않은 까닭의 이름은 <c>varied</c>이고, 표준 오류가 뜻을 설명한다. 틀린 코드에서 늘 통과한 것은 지금처럼 <c>passed</c>다.</item>
/// <item>20번은 틀린 코드마다이고, 원래 코드의 첫 실행이 20번에 드는지는 정하지 않는다. 답이 갈린 뒤에 더 돌리는지도 정하지 않는다.</item>
/// <item>되풀이마다 테스트 클래스를 새로 만든다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunSettledTests
{
    const int Times = 20;

    /// <summary>부른 차례 n(1부터, 지금 도는 코드마다 따로)을 센 뒤 property를 부른다. 수첩이 빈 앱에서도 달라지는 값에 닿는 것으로 읽히게 새 GUID를 만든다.</summary>
    static string Counted(string key, string body, bool isFresh = true) =>
        $"{Mark} public void P() {{ var n = Notes.Next(\"{key} \" + Numbers.Twice(1)); {(isFresh ? "_ = Guid.NewGuid();" : "")} Prop.Check(d => {{ {body} }}); }}";

    const string Answer = "Assert.AreEqual(2, Numbers.Twice(1));";

    /// <summary>맞는 property. 달라지는 값에 닿아도 증명을 잃지 않는다.</summary>
    static readonly Dictionary<string, string> Right = new(StringComparer.Ordinal)
    {
        ["finds by a new GUID"] = Check("var id = Guid.NewGuid(); var all = new Dictionary<Guid, int> { [id] = Numbers.Twice(x) }; Assert.AreEqual(x + x, all[id]);"),
        ["finds by a GUID of the product"] = Check("""var shelf = new Shelves.Shelf(); Assert.AreEqual("a" + x, shelf.Find(shelf.Add("a" + x)));"""),
        ["random input"] = Check("var n = Random.Shared.Next(1, 1000); Assert.AreEqual(n + n, Numbers.Twice(n));"),
        ["finds by a draw of a static Random"] = "static readonly Random random = new(); " + Check("var n = random.Next(1, 1000); var all = new Dictionary<int, int> { [n] = Numbers.Twice(x) }; Assert.AreEqual(x + x, all[n]);"),
        ["counted, with a new GUID"] = Counted("fresh", Answer),
        ["counted, always the same"] = Counted("same", Answer, isFresh: false),
    };

    /// <summary>약한 property와, 거부로 세지 않은 까닭. null이면 까닭의 이름은 묻지 않는다.</summary>
    static readonly Dictionary<string, (string Members, string? Reason)> Weak = new(StringComparer.Ordinal)
    {
        // 20번보다 적게 돌리면 거부로 센다.
        ["the original fails at last"] = (Counted("original", $"Assert.IsTrue(Numbers.Twice(1) == 2 && n < {Times});"), "varied"),
        ["wrong code passes at last"] = (Counted("wrong", $"Assert.IsTrue(Numbers.Twice(1) == 2 || n >= {Times});"), "varied"),
        ["wrong code throws at last"] = (Counted("throws", $"if (Numbers.Twice(1) != 2 && n >= {Times}) throw new InvalidOperationException(\"late\"); {Answer}"), null),
        // 번갈아 돌리지 않고 원래 코드를 먼저 모두 돌리면 거부로 센다.
        ["everything fails once wrong code has run"] = ($"{Mark} public void P() {{ _ = Guid.NewGuid(); var isWrong = Numbers.Twice(1) != 2; var isLate = isWrong ? Notes.Next(\"late\") > 0 : Notes.Count(\"late\") > 0; Prop.Check(d => Assert.IsFalse(isLate)); }}", null),
        // 인스턴스를 다시 쓰면 필드의 값이 그대로라 거부로 센다.
        ["a field of the instance changes at last"] = ("readonly Guid id = Guid.NewGuid(); readonly int n = Notes.Next(\"field \" + Numbers.Twice(1)); " + Check($"Assert.IsTrue(Numbers.Twice(1) == 2 || n >= {Times});"), "varied"),
        // 큰 값만 기다리는 동전. 원래 코드는 큰 값을, 틀린 코드는 작은 값을 뽑다가 20번째부터 거꾸로 뽑는다.
        ["a draw of a static Random is large"] = ($$"""
            static readonly Random random = new Steps();
            sealed class Steps : Random { public override int Next(int most) => (Numbers.Twice(1) == 2) == (Notes.Next("drawn " + Numbers.Twice(1)) < {{Times}}) ? most - 1 : 0; }
            {{Mark}} public void P() { var n = random.Next(100); Prop.Check(d => { _ = Numbers.Twice(1); Assert.IsGreaterThanOrEqualTo(50, n); }); }
            """, "varied"),
        ["ignores the answer"] = (Check("_ = Numbers.Twice(x); Assert.AreNotEqual(Guid.Empty, Guid.NewGuid());"), "passed"),
    };

    /// <summary>제품과 상관없이 떨어지는 것. 맞는 구현이 하나라도 거부로 셀 확률은 많아야 2의 35제곱분의 1쯤이다(틀린 코드 하나에 (p(1-p))의 20제곱, 절반인 것 16개와 틀린 코드 둘).</summary>
    static IEnumerable<(string Id, string Members)> Coins =>
        from coin in new[] { (Name: "half", Of: 2, Count: 16), (Name: "nine of ten", Of: 10, Count: 8) }
        from i in Enumerable.Range(1, coin.Count)
        select (string.Create(CultureInfo.InvariantCulture, $"coin {coin.Name} {i}"), $"{Mark} public void P() {{ var isUp = Random.Shared.Next({coin.Of}) == 0; Prop.Check(d => {{ _ = Numbers.Twice(1); Assert.IsTrue(isUp); }}); }}");

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, CodeOf([.. Right.Select(static r => (r.Key, r.Value)), .. Weak.Select(static r => (r.Key, r.Value.Members)), .. Coins]),
        added: new AddedAssembly("Shelves", TestApps.Compile("Shelves", """
            namespace Shelves;

            public sealed class Shelf
            {
                readonly System.Collections.Generic.Dictionary<Guid, string> all = [];

                public Guid Add(string text) { var id = Guid.NewGuid(); all[id] = text; return id; }

                public string Find(Guid id) => all[id];
            }
            """), IsProduct: true)));

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    static readonly Lazy<CliRun> Run = new(() =>
    {
        using var build = Build.Of([.. Verdicts.Value.Select(static v => new Spec(v.Id, Passes))]);
        var results = NewDirectory();
        try
        {
            build.RunInto(results.FullName);
            return Decide(results.FullName, [new(build.Mvid, Verdicts.Value)]);
        }
        finally
        {
            Harness.Delete(results);
        }
    });

    [ClassCleanup]
    public static void Delete()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> RightNames => Right.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(RightNames))]
    public void A_right_property_keeps_its_rejections(string id) => AssertVerdict(Verdicts.Value, id, Expected.Rejected);

    public static IEnumerable<string> WeakNames => Weak.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(WeakNames))]
    public void A_failure_that_varies_rejects_nothing(string id)
    {
        Assert.AreEqual(0, Verdicts.Value.Single(v => v.Id == id).Rejected, Shown(Verdicts.Value.Where(v => v.Id == id)));
        if (Weak[id].Reason is not { } reason) return;
        var entry = Run.Value.Entry(id);
        CollectionAssert.AreEqual(new[] { reason, reason }, NotRejectedOf(entry).Select(static one => one.Reason).ToArray(), $"{entry}");
    }

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void The_reason_is_explained() => StringAssert.Contains(Run.Value.Stderr, "\"varied\" means");

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void A_coin_rejects_nothing()
    {
        var coins = Verdicts.Value.Where(static v => v.Id.StartsWith("coin ", StringComparison.Ordinal)).ToList();
        Assert.HasCount(24, coins);
        Assert.IsEmpty(coins.Where(static v => v.Rejected > 0), Shown(coins));
    }

    /// <summary>달라지는 값을 읽지 않으면 코드마다 한 번이다(지금과 같다). 읽으면 코드마다 적어도 20번이다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Only_a_property_with_a_fresh_value_is_called_again()
    {
        _ = Verdicts.Value;
        foreach (var answer in (int[])[2, 0, -1])
        {
            Assert.AreEqual(1, App.Value.Counted($"same {answer}"), $"The same value, answer {answer}");
            Assert.IsGreaterThanOrEqualTo(Times, App.Value.Counted($"fresh {answer}"), $"A fresh value, answer {answer}");
        }
    }
}
