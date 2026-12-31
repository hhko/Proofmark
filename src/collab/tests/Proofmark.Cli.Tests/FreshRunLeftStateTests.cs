using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 앞의 맞는 property가 부른 제품이 .NET의 상태를 바꾸고, 뒤의 약한 property는 제품의 답을 버린 채 그 상태만 단언한다. 사용자의 <c>dotnet test</c>에서는 통과한다.
/// 틀린 코드에서는 앞의 것이 상태를 바꾸지 않아 뒤의 것이 떨어질 수 있지만, 그것은 뒤의 것이 제 제품의 답을 본 증거가 아니다.
/// 앱의 정적 필드를 함께 쓰지 않으므로 계획의 <see cref="PropertyReach.Shares"/>로는 가려지지 않는다(Console만 붙는다).
/// 초안 밖 가정(테스트 에이전트): 뒤의 것은 혼자 부르면 원래 코드에서도 떨어지는 것(<see cref="Unasked.FailsAlone"/>)이거나, 모든 stub에서 통과한 것(<see cref="Unrejected.Passed"/>)이다. 둘 다 맞는 답이다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunLeftStateTests
{
    const string First = "a changes the state";
    const string Weak = "b looks at the state only";
    const string Alone = "c changes the state and checks its answer";

    /// <summary>상태마다: 바꾸는 제품 메서드, 그 상태만 보는 단언, 스스로 상태를 바꾸고 제품의 답을 단언하는 글.</summary>
    static readonly Dictionary<string, (string Change, string Look, string Own)> States = new(StringComparer.Ordinal)
    {
        ["culture"] = ("Germanize", "Assert.AreEqual(\"1,5\", 1.5.ToString());",
            "CultureInfo.CurrentCulture = new CultureInfo(\"de-DE\"); Assert.AreEqual(\"1,5\", Store.Ambient.Show(1.5));"),
        ["regex cache"] = ("Cache", "Assert.AreEqual(77, System.Text.RegularExpressions.Regex.CacheSize);",
            "System.Text.RegularExpressions.Regex.CacheSize = 77; Assert.AreEqual(77, Store.Ambient.Cached());"),
        ["array pool"] = ("GiveBack", "var rented = System.Buffers.ArrayPool<decimal>.Shared.Rent(1000); var first = rented[0]; System.Buffers.ArrayPool<decimal>.Shared.Return(rented); Assert.AreEqual(7m, first);",
            "var rented = System.Buffers.ArrayPool<decimal>.Shared.Rent(1000); Array.Fill(rented, 7m); System.Buffers.ArrayPool<decimal>.Shared.Return(rented); Assert.AreEqual(7m, Store.Ambient.Found());"),
        ["console"] = ("Redirect", "Assert.AreEqual(\"!\", Console.Out.NewLine);",
            "Console.SetOut(new StringWriter { NewLine = \"!\" }); Assert.AreEqual(\"!\", Store.Ambient.NewLine());"),
    };

    public static IEnumerable<string> Names => States.Keys;

    static FreshApp Build(string state)
    {
        var (change, look, own) = States[state];
        return Of((First, Check($"Assert.IsTrue(Store.Ambient.{change}());")), (Weak, Check($"_ = Numbers.Twice(x); {look}")), (Alone, Check(own)));
    }

    static void AssertNoEvidence(IReadOnlyList<FreshVerdict> verdicts)
    {
        var weak = verdicts.Single(v => v.Id == Weak);
        AssertVerdict(verdicts, Weak, weak.Why == Unasked.FailsAlone ? Expected.FailsAlone : Expected.Both(Unrejected.Passed));
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void A_state_the_product_left_is_no_evidence_for_the_next_property(string state)
    {
        using var app = Build(state);
        var verdicts = app.Judge(First, Weak);
        AssertVerdict(verdicts, First, Expected.Rejected);
        AssertNoEvidence(verdicts);
        app.AssertNothingLeft();
    }

    /// <summary>스스로 상태를 바꾸고 제품의 답을 단언하는 맞는 property는 거부한다. 혼자일 때도, 이웃과 함께일 때도 같다.</summary>
    [TestMethod]
    [DynamicData(nameof(Names))]
    public void A_property_that_changes_the_state_itself_still_rejects(string state)
    {
        using var app = Build(state);
        AssertVerdict(app.Judge(Alone), Alone, Expected.Rejected);

        var together = app.Judge();
        AssertVerdict(together, First, Expected.Rejected);
        AssertVerdict(together, Alone, Expected.Rejected);
        AssertNoEvidence(together);
    }
}
