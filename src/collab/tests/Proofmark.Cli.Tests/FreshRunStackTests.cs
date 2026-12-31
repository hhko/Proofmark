using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 스택의 바닥에 닿은 실행은 거부가 아니다. 틀린 답 때문에 끝없이 내려간 것은 끝나지 않는 것과 같고, 틀린 답을 단언이 본 것이 아니다. 본문이나 테스트 도구가 .NET의 예외(<see cref="InsufficientExecutionStackException"/>)를 단언의 실패로 바꿔도 그렇다.
/// 프로세스가 죽는 재귀는 <see cref="FreshRunDeadlyTests"/>가 본다. 여기 것은 스택이 바닥나기 전에 .NET이 예외를 던지므로 이 컴퓨터에서 돌려도 된다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>까닭은 끝나지 않는 재귀와 같은 <see cref="Unrejected.Ended"/>(리포트의 crashed)다. 프로세스가 죽은 것이 아니므로 글에 예외의 이름이 있다. 본문이 잡지 않은 것도 같다.</item>
/// <item>예외 없이 묻는 <c>TryEnsureSufficientExecutionStack</c>과, 바닥에 닿은 사례와 단언으로 떨어진 사례가 따로 있는 property는 정하지 않았다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunStackTests
{
    const string Guard = "RuntimeHelpers.EnsureSufficientExecutionStack(); ";

    /// <summary>제품이 200을 넘었다고 할 때까지 저를 다시 부른다. 원래 코드에서는 100번 안에 끝난다.</summary>
    const string Climb = "static int Climb(int x) { " + Guard + "return Numbers.Twice(x) >= 200 ? 0 : 1 + Climb(x + 1); } ";

    static readonly Dictionary<string, (string Members, Expected Expected)> Rows = new(StringComparer.Ordinal)
    {
        ["lets it through"] = (Climb + Check("Assert.AreEqual(100 - x, Climb(x));"), Expected.Both(Unrejected.Ended)),
        ["turns it into an assertion"] = (Climb + Check("var ended = true; try { Climb(x); } catch (InsufficientExecutionStackException) { ended = false; } Assert.IsTrue(ended);"), Expected.Both(Unrejected.Ended)),
        // 테스트 도구가 "다른 예외가 났다"는 단언의 실패로 바꾼다.
        ["expects another exception"] = ("static int Fall(int x) { " + Guard + "return Numbers.Positive(x) + Fall(x - 1); } " + Check("Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Fall(x));"), Expected.Both(Unrejected.Ended)),
        // 같은 모양이지만 내려가는 길에 답을 본다. 바닥에 닿지 않는다.
        ["asserts on the way down"] = ("static int Climb(int x) { " + Guard + "Assert.AreEqual(x + x, Numbers.Twice(x)); return Numbers.Twice(x) >= 200 ? 0 : 1 + Climb(x + 1); } " + Check("try { Climb(x); } catch (InsufficientExecutionStackException) { Assert.Fail(\"too deep\"); }"), Expected.Rejected),
        // 틀린 코드가 부른 것이 아니다. 원래 코드에서도 바닥에 닿고, 잡고, 통과한다.
        ["measures the stack in the original too"] = ("static int Depth() { try { " + Guard + "return 1 + Depth(); } catch (InsufficientExecutionStackException) { return 0; } } " + Check("Assert.IsGreaterThan(100, Depth()); Assert.AreEqual(x + x, Numbers.Twice(x));"), Expected.Rejected),
    };

    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() =>
    {
        using var app = Of(Rows.Select(static r => (r.Key, r.Value.Members)));
        return app.Judge();
    });

    public static IEnumerable<string> Names => Rows.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Only_an_assertion_before_the_end_of_the_stack_is_a_rejection(string id)
    {
        AssertVerdict(Verdicts.Value, id, Rows[id].Expected);
        foreach (var stub in Verdicts.Value.Single(v => v.Id == id).Stubs.Where(static s => !s.IsRejected))
        {
            Assert.IsTrue(stub.WrongCodeRan, "It called the product.");
            Assert.Contains(nameof(InsufficientExecutionStackException), stub.Text);
        }
    }
}
