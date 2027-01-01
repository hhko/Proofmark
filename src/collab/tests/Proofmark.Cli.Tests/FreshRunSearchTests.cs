using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 틀린 코드에서는 단언으로 떨어지는 사례를 찾는다(#226). 단언이 아닌 예외로 끝난 사례는 건너뛰고 다음 사례를 본다. 처음 떨어진 사례에서 끝내면 같은 property가 seed에 따라 거부로 세어지기도 하고 아니기도 한다.
/// 사례 100개까지 찾고, 하나도 없을 때만 단언이 아닌 실패(<see cref="Unrejected.NotByAssertion"/>)다. 원래 코드에서는 지금처럼 첫 실패에서 끝난다.
/// 초안 밖 가정(테스트 에이전트): 100은 property가 검사하는 사례의 기본 수이고, 건너뛴 사례도 거기에 든다. property가 다른 수를 정했을 때는 여기서 보지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunSearchTests
{
    /// <summary>사례마다 다른 값. 정수 하나는 범위가 넓어도 작은 값과 양 끝이 자주 나와 겹치므로 넷을 잇는다.</summary>
    const string Key = "var key = string.Join(' ', d.Draw(Gen.List(Gen.Int(1, 1_000_000), 4, 4))); ";

    /// <summary>답이 틀리면 앞의 사례 count개가 예외로 끝난다. 나머지 사례는 then이다.</summary>
    static string Throws(int count, string then) => $"{Key}if (Numbers.Twice(x) != x + x && Cases.Of(key) < {count}) throw new InvalidOperationException(\"wrong\"); {then}";

    const string Answer = "Assert.AreEqual(x + x, Numbers.Twice(x));";

    static readonly Dictionary<string, (string Members, Expected Expected)> Rows = new(StringComparer.Ordinal)
    {
        // 맞는 property다. 앞에서 멈추거나 몇 개만 더 보면 증명을 잃는다.
        ["an assertion after ninety exceptions"] = (Check(Throws(90, Answer)), Expected.Rejected),
        ["an assertion after ninety exceptions, async"] = (Check("await Task.Yield(); " + Throws(90, Answer)), Expected.Rejected),
        // 백 개를 넘겨 찾지 않는다.
        ["an assertion after a hundred exceptions"] = (Check(Throws(100, Answer)), Expected.Both(Unrejected.NotByAssertion)),
        // 건너뛴 것을 잊으면 "통과했다", 곧 단언이 약하다고 알린다.
        ["an exception and then only passes"] = (Check(Throws(1, "Assert.IsTrue(x > 0);")), Expected.Both(Unrejected.NotByAssertion)),
        ["an exception and then an assertion with the original code"] = (Check(Key + "if (Cases.Of(key) == 0) throw new InvalidOperationException(\"first\"); Assert.Fail(\"later\");"), Expected.FailsAlone),
    };

    /// <summary>뽑은 값이 이 프로세스에서 몇 번째 사례의 것인가. 같은 값을 다시 돌리면 같은 번호이므로, 엔진이 실패를 한 번 더 돌려 확인해도 끝이 같다.</summary>
    const string Beside = """

        public static class Cases
        {
            static readonly List<string> drawn = [];
            public static int Of(string key) { if (!drawn.Contains(key)) drawn.Add(key); return drawn.IndexOf(key); }
        }
        """;

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() =>
    {
        using var app = new FreshApp(TestFramework.MSTest, CodeOf(Rows.Select(static r => (r.Key, r.Value.Members))) + Beside);
        return app.Judge();
    });

    public static IEnumerable<string> Names => Rows.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Wrong_code_is_searched_for_an_assertion(string id)
    {
        var (_, expected) = Rows[id];
        AssertVerdict(Verdicts.Value, id, expected);
        if (expected.Why is not null) StringAssert.Contains(Verdicts.Value.Single(v => v.Id == id).Text, nameof(InvalidOperationException), "The run with the original code ends at its first failure.");
    }
}
