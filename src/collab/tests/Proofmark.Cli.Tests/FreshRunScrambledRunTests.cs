using static Proofmark.Cli.Tests.FreshApp;
using static Proofmark.Cli.Tests.HandMade;

namespace Proofmark.Cli.Tests;

/// <summary>scrambled(#368)를 언제 몇 번 돌리고, 떨어진 사례를 다시 돌려 무엇을 얻고, 그것이 늘 같은가.</summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunScrambledRunTests
{
    /// <summary>엔진 stub에서는 통과하고 엉뚱한 답에서만 참인 식.</summary>
    const string IsScrambled = "(Numbers.Twice(x) is not (0 or -1) && Numbers.Twice(x) != x + x)";

    /// <summary>More만 비우고 프로세스는 띄우는 구현은 결과로는 보이지 않고 앱만 느려진다. 그래서 property마다 저를 부른 프로세스를 센다.</summary>
    [TestMethod]
    public void A_property_that_rejected_an_engine_stub_starts_no_more_processes()
    {
        static string Once(string note, string body) => $"{Mark} public void P() => Prop.Check(d => {{ var x = d.Draw(Gen.Int(1, 100)); Notes.Write(\"{note}\"); {body} }}, new PropertyOptions {{ Examples = 1 }});";
        using var app = Of(("both", Once("both", "Assert.AreEqual(x + x, Numbers.Twice(x));")), ("one", Once("one", "Assert.IsGreaterThanOrEqualTo(0, Numbers.Twice(x));")), ("none", Once("none", "_ = Numbers.Twice(x);")));

        var verdicts = app.Judge();

        int Processes(string note) => app.Noted.Count(n => n == note);
        CollectionAssert.AreEqual((int[])[0, 1, 0], verdicts.Select(v => v.More.Count).ToArray(), Shown(verdicts));
        Assert.AreEqual(Processes("both"), Processes("one"));
        Assert.AreEqual(Processes("both") + 1, Processes("none"));
        app.AssertNothingLeft();
    }

    /// <summary>떨어진 사례를 처음부터 다시 돌렸을 때 단언이 아닌 것으로 끝나면 거부가 아니고, 까닭은 그것이다. 여기서는 프로세스의 첫 사례만 예외를 던진다.</summary>
    [TestMethod]
    public void A_failure_that_ends_otherwise_on_its_own_is_no_rejection_and_says_how()
    {
        using var app = Of(("first throws", "static int seen; " + Check($"if (++seen == 1 && {IsScrambled}) throw new InvalidOperationException(\"first\"); Assert.IsFalse({IsScrambled});")));

        var verdicts = app.Judge();

        AssertVerdict(verdicts, "first throws", Expected.Both(Unrejected.Passed));
        var more = verdicts.Single().More.Single();
        Assert.AreEqual(Unrejected.NotByAssertion, more.Why, more.Text);
        StringAssert.Contains(more.Text, "InvalidOperationException");
    }

    /// <summary>같은 빌드면 부르는 쪽의 문화권, 준 차례, 나란히 도는 이웃이 달라도 까닭의 글까지 같다.</summary>
    [TestMethod]
    public void The_same_build_gets_the_same_answer_again()
    {
        (string Id, string Members)[] rows =
        [
            ("rejected", Check($"Assert.IsFalse({IsScrambled});")), ("weak", Check("_ = Numbers.Twice(x);")), ("throws", Check($"if ({IsScrambled}) throw new InvalidOperationException(\"wrong\");")),
            ("kept", "static int? kept; " + Check("kept ??= Numbers.Twice(7); Assert.AreEqual(kept, Numbers.Twice(7));")),
        ];
        using var app = Of(rows);
        static string All(IReadOnlyList<FreshVerdict> verdicts) => Shown(verdicts) + "\n" + string.Join('\n', verdicts.Select(v => $"{v.Id}: {string.Join("; ", v.More)}"));

        var first = All(app.Judge());
        var second = Harness.WithCulture("tr-TR", () => All(app.Judge([.. rows.Select(r => r.Id).Reverse()])));

        Assert.AreEqual(first, second);
        CollectionAssert.AreEqual((Unrejected?[])[Unrejected.NotByAssertion, null, Unrejected.NotByAssertion, Unrejected.Passed], app.Judge().Select(v => v.More.Single().Why).ToArray(), first);
    }
}

/// <summary>엉뚱한 답에서만 끝나지 않거나, 메모리를 다 쓰거나, 프로세스를 끝내는 property. 다른 틀린 코드와 같은 한도에서 끊기고 까닭이 남는다.</summary>
[TestClass]
[DoNotParallelize]
[CICondition(ConditionMode.Include, IgnoreMessage = OnlyInCiTests.Reason)]
public sealed class FreshRunScrambledDeadlyTests
{
    const string If = "if (Numbers.Twice(x) is not (0 or -1) && Numbers.Twice(x) != x + x) ";

    [TestMethod]
    [DataRow("while (true) { }", Unrejected.Stopped)]
    [DataRow("{ List<byte[]> all = []; while (true) { var one = new byte[1 << 20]; Array.Fill(one, (byte)1); all.Add(one); } }", Unrejected.OutOfMemory)]
    [DataRow("Environment.Exit(0);", Unrejected.Ended)]
    [DataRow("Down(x);", Unrejected.Ended)]
    public void Scrambled_has_the_limits_of_the_other_wrong_code(string deadly, object why)
    {
        using var app = Of(("deadly", "static int Down(int from) => from == int.MinValue ? 0 : 1 + Down(from ^ 1); " + Check(If + deadly)), ("weak", Check("_ = Numbers.Twice(x);")));

        var verdicts = app.Judge();

        AssertVerdict(verdicts, "deadly", Expected.Both(Unrejected.Passed));
        Assert.AreEqual((Unrejected)why, verdicts.Single(v => v.Id == "deadly").More.Single().Why, verdicts.Single(v => v.Id == "deadly").More.Single().Text);
        Assert.AreEqual(Unrejected.Passed, verdicts.Single(v => v.Id == "weak").More.Single().Why, "The neighbour loses its answer.");
        app.AssertNothingLeft();
    }

    /// <summary>끝없는 열거를 끝까지 읽으려는 구현은 여기서 끊기거나 메모리를 다 쓴다. 한도를 넘은 부름은 엉뚱한 답을 내지 않으므로 통과다.</summary>
    [TestMethod]
    public void A_sequence_without_an_end_is_not_read_to_its_end()
    {
        const string Product = "using System.Collections.Generic; using System.Linq; namespace Flow; public static class Work { public static int First(IEnumerable<int> items) => items.First(); }";
        using var app = new FreshApp(TestFramework.MSTest, CodeOf([("endless", Check("IEnumerable<int> Endless() { for (var i = x; ; i++) yield return i; } Assert.AreEqual(Flow.Work.First(Endless()), Flow.Work.First(Endless()));"))]),
            added: new AddedAssembly("Flow", TestApps.Compile("Flow", Product), IsProduct: true));

        var verdicts = app.Judge();

        AssertVerdict(verdicts, "endless", Expected.Both(Unrejected.Passed));
        Assert.AreEqual(Unrejected.Passed, verdicts.Single().More.Single().Why, verdicts.Single().More.Single().Text);
    }
}
