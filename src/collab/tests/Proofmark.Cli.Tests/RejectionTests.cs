using System.Text.Json;
using static Proofmark.Cli.Tests.HandMade;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 증명됨의 규칙(#226, Q537): property마다 엔진 stub을 하나 이상 단언으로 거부하고, 같은 요구사항의 property가 합쳐 모두 거부하고, 테스트가 직접 부른 제품 메서드가 빈 값만 돌려주지 않았어야 한다.
/// 원래 코드의 결과는 엔진으로 진짜로 돌려 만들고, 틀린 코드의 결과(<see cref="FreshVerdict"/>)는 손으로 만들어(<see cref="HandMade"/>) 리포트에 넣는다. 프로세스는 띄우지 않는다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>자리는 <see cref="Report.Run"/>이고, 결과는 빌드마다 <see cref="JudgedBuild"/> 하나로 <see cref="ReportOptions"/>의 Judged에 넣는다. null이면 지금의 판정이다. 비어 있으면 새 판정이고 아무것도 증명되지 않는다.</item>
/// <item>property의 요구사항이 여럿이면 모두 채워져야 한다. 요구사항 ID는 서수로 견준다.</item>
/// <item>이웃의 거부는 그 이웃이 이번에 돌아 원래 코드에서 통과했을 때만 센다. 그 이웃이 증명됐는지는 묻지 않는다.</item>
/// <item>빈 값이 아닌 답은 이번에 돌린 property라면 누가 봤든 센다. 혼자 부르면 떨어지는 property가 본 것도 그렇다. 메서드의 이름은 서수로 견준다.</item>
/// <item>원래 코드에서 통과했는데 틀린 코드의 결과가 없는 빌드가 하나라도 있으면 증명됨이 아니다. 리포트가 모르는 property나 빌드의 결과는 버린다.</item>
/// <item>한 property의 결과가 여럿이면 하나를 통째로 싣는다: 증명 아님이 먼저고, 그 가운데 거부한 수가 적은 것이 먼저다. 수까지 같으면 어느 것인지는 정하지 않지만, 넣은 차례에 달리지 않는다.</item>
/// <item>틀리게 한 본문이 한 번도 돌지 않은 실행은 어떻게 끝났든 까닭이 not-called다(#245).</item>
/// </list>
/// 리포트의 필드와 까닭의 이름은 <see cref="RejectionReportTests"/>에 적는다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RejectionTests
{
    const string Matches = "Sort.Matches";
    const string Ascending = "Sort.Ascending";
    const string Fee = "Order.Fee";
    const string Total = "Order.Total";
    const string Capital = "Order.Capital";
    const string Alone = "Alone.A";
    const string AlsoAlone = "Alone.B";

    /// <summary>모두 통과한다. Hooks.Cases가 1이면 Alone.A만 실패한다.</summary>
    static readonly Spec[] Specs =
    [
        new(Matches, Passes, Covers: ["req~sort~1"]),
        new(Ascending, Passes, Covers: ["req~sort~1"]),
        new(Fee, Passes, Covers: ["req~fee~1", "req~total~1"]),
        new(Total, Passes, Covers: ["req~total~1"]),
        // req~fee~1과 대소문자만 다른 요구사항이다. 하나로 묶으면 Order.Fee가 이웃의 거부를 빌린다.
        new(Capital, Passes, Covers: ["req~Fee~1"]),
        new(Alone, """d => { d.Draw(Gen.Int(0, 10)); if (Hooks.Cases == 1) throw new InvalidOperationException("no"); }"""),
        new(AlsoAlone, Passes),
    ];

    static readonly string[] Ids = [.. Specs.Select(s => s.Id)];

    /// <summary>
    /// 이름이 같은 두 빌드(대상 프레임워크 둘). 둘째 빌드에서는 Order.Fee가 req~total~1을 검사하지 않고(#if로 [Requirement]가 다르다), Order.Capital은 아예 없다.
    /// </summary>
    static readonly Lazy<Build> First = new(() => Build.Of(Specs, "Rejection.Tests", "net11.0"));
    static readonly Lazy<Build> Second = new(() => Build.Of([.. Specs.Where(s => s.Id != Capital).Select(s => s.Id == Fee ? s with { Covers = ["req~fee~1"] } : s)], "Rejection.Tests", "net11.0-windows"));

    /// <summary>모든 property의 결과. 적지 않은 것은 두 stub을 모두 거부했다.</summary>
    static FreshVerdict[] All(params IEnumerable<FreshVerdict> given)
    {
        var some = given.ToDictionary(v => v.Id, StringComparer.Ordinal);
        return [.. Ids.Select(id => some.GetValueOrDefault(id) ?? Rejects(id, "dn"))];
    }

    /// <summary>첫 빌드 하나를 돌려 판정한다.</summary>
    static CliRun Decide(IReadOnlyList<FreshVerdict> verdicts, IEnumerable<string>? which = null)
    {
        var results = NewDirectory();
        using var run = First.Value.Rerun();
        try
        {
            run.RunInto(results.FullName, which);
            return HandMade.Decide(results.FullName, [new(run.Mvid, verdicts)]);
        }
        finally
        {
            Delete(results);
        }
    }

    /// <summary>적은 것만 증명 아님이고 나머지는 증명됨이며, 종료 코드가 그것과 맞는다.</summary>
    static void AssertNotProven(CliRun run, params IReadOnlyList<string> notProven)
    {
        CollectionAssert.AreEqual(notProven.Order(StringComparer.Ordinal).ToArray(), run.Ids.Where(id => run.Verdict(id) == NotProven).ToArray(), run.Stdout);
        CollectionAssert.AreEqual(Ids.Except(notProven).Order(StringComparer.Ordinal).ToArray(), run.Ids.Where(id => run.Verdict(id) == Proven).ToArray(), run.Stdout);
        Assert.AreEqual(notProven.Count == 0 ? 0 : 2, run.ExitCode, run.Stderr);
    }

    // ---- 규칙 1, 2: property마다 하나 이상, 요구사항마다 모두 ----

    /// <summary>Rejects는 property마다 거부한 stub(d는 default, n은 negative)이고, 적지 않은 것은 둘 다 거부했다.</summary>
    sealed record Row((string Id, string Rejects)[] Rejects, params string[] NotProven);

    static readonly Dictionary<string, Row> Rows = new(StringComparer.Ordinal)
    {
        // property마다 모든 stub을 거부하라고 하면 "합계는 음수가 아니다"처럼 맞는 property가 떨어진다.
        ["each rejects one and together they reject all"] = new([(Matches, "d"), (Ascending, "n")]),
        // 요구사항만 보면 약한 property가 이웃의 거부로 증명된다.
        ["a strong neighbour proves nothing for a weak one"] = new([(Ascending, "")], Ascending),
        // property마다 하나만 보면 틀린 코드 하나가 요구사항에 남는다.
        ["one stub is left in the requirement"] = new([(Matches, "n"), (Ascending, "n")], Matches, Ascending),
        // 요구사항이 없는 것끼리 한 묶음으로 보면 서로를 채운다.
        ["without a requirement each stands alone"] = new([(Alone, "d"), (AlsoAlone, "n")], Alone, AlsoAlone),
        // 요구사항 가운데 하나만 채워도 된다고 하면 req~fee~1에 negative가 남는다. req~total~1은 둘이 채우므로 Order.Total은 증명된다.
        ["every requirement of a property has to be complete"] = new([(Fee, "d"), (Total, "n")], Fee),
    };

    public static IEnumerable<string> RowNames => Rows.Keys;

    [TestMethod]
    [DynamicData(nameof(RowNames))]
    public void Each_property_rejects_one_and_each_requirement_rejects_all(string name)
    {
        var (rejects, notProven) = Rows[name];

        var run = Decide(All(rejects.Select(r => Rejects(r.Id, r.Rejects))));

        AssertNotProven(run, notProven);
        var counts = rejects.ToDictionary(r => r.Id, r => r.Rejects.Length);
        foreach (var id in Ids) Assert.AreEqual((counts.GetValueOrDefault(id, 2), 2), StubsOf(run.Entry(id)), run.Stdout);
    }

    /// <summary>negative가 default와 같은 코드이면 묶음에 없다. 있는 것만 본다. 늘 둘을 바라면 정렬처럼 부호 있는 수를 돌려주지 않는 제품은 아무것도 증명되지 않는다.</summary>
    [TestMethod]
    public void A_set_of_one_stub_is_complete_with_that_one()
    {
        FreshVerdict Only(string id, bool rejects) => new(id, null, "", [rejects ? Refuted(EngineStubs.Default) : Passed(EngineStubs.Default)]);

        var run = Decide([.. Ids.Select(id => Only(id, rejects: id != Alone))]);

        AssertNotProven(run, Alone);
        Assert.AreEqual((1, 1), StubsOf(run.Entry(Matches)), run.Stdout);
        Assert.AreEqual((0, 1), StubsOf(run.Entry(Alone)), run.Stdout);
    }

    /// <summary>거부할 것이 없으면 "모두 거부했다"가 저절로 참이 된다. 그렇게 읽는 구현은 아무것도 돌리지 않고 0으로 끝낸다.</summary>
    [TestMethod]
    [DataRow("the product has no body to change")]
    [DataRow("the set of stubs is empty")]
    [DataRow("no build was asked")]
    [DataRow("another build was asked")]
    public void Nothing_is_proven_without_an_answer(string why)
    {
        var results = NewDirectory();
        using var build = First.Value.Rerun();
        try
        {
            build.RunInto(results.FullName);

            var run = HandMade.Decide(results.FullName, why switch
            {
                "the product has no body to change" => [new(build.Mvid, [.. Ids.Select(id => NotTried(id, Unasked.NoWrongCode, "nothing to change"))])],
                "the set of stubs is empty" => [new(build.Mvid, [.. Ids.Select(id => new FreshVerdict(id, null, "", []))])],
                "no build was asked" => [],
                _ => [new(Guid.NewGuid(), All())],
            });

            AssertNotProven(run, Ids);
            foreach (var id in Ids) Assert.AreEqual((0, 0), StubsOf(run.Entry(id)), run.Stdout);
        }
        finally
        {
            Delete(results);
        }
    }

    // ---- 규칙 7: 거부가 아닌 끝 ----

    /// <summary>
    /// default를 거부한 property가 negative에서 낸 결과. 단언으로 떨어지지 않은 것은 거부로 세지 않고 까닭이 이름으로 나온다. 까닭의 글은 받은 그대로다.
    /// 틀리게 한 본문이 돌지 않았으면(ran이 거짓) 단언으로 떨어졌어도 거부가 아니다: 시각이나 난수에 기대어 떨어진 것이다.
    /// 거부로 세지 않을 뿐이다. 같은 결과라도 이웃이 그 stub을 거부한 Sort.Matches는 증명된다: 끊기거나 죽은 것은 약하다는 증거가 아니다.
    /// </summary>
    [TestMethod]
    [DataRow(Unrejected.Passed, true, "passed")]
    [DataRow(Unrejected.NotByAssertion, true, "threw")]
    [DataRow(Unrejected.Stopped, true, "endless")]
    [DataRow(Unrejected.Ended, true, "crashed")]
    [DataRow(Unrejected.OutOfMemory, true, "out-of-memory")]
    [DataRow(null, false, "not-called")]
    [DataRow(Unrejected.Passed, false, "not-called")]
    [DataRow(Unrejected.NotByAssertion, false, "not-called")]
    public void Only_an_assertion_that_wrong_code_broke_is_a_rejection(object? why, bool ran, string reason)
    {
        FreshVerdict Ends(string id) => new(id, null, "", [Refuted(EngineStubs.Default), new(EngineStubs.Negative, (Unrejected?)why, "THE REASON") { WrongCodeRan = ran }]);

        var run = Decide(All(Ends(Alone), Ends(Matches)));

        AssertNotProven(run, Alone);
        foreach (var entry in (JsonElement[])[run.Entry(Alone), run.Entry(Matches)])
        {
            Assert.AreEqual((1, 2), StubsOf(entry), run.Stdout);
            CollectionAssert.AreEqual(((string, string, string)[])[(EngineStubs.Negative, reason, "THE REASON")], NotRejectedOf(entry), run.Stdout);
        }
    }

    // ---- 규칙 8: 틀린 코드로 물어보지 못한 것 ----

    /// <summary>
    /// 물어보지 못한 property는 증명됨이 아니고 까닭이 약한 것과 다른 자리에 있다(Q666). 같은 요구사항의 이웃도, 다른 property도 그대로다: 하나 때문에 요구사항 전체를 막으면 파일을 읽는 테스트 하나가 이웃의 증명을 빼앗는다.
    /// </summary>
    [TestMethod]
    [DataRow(Unasked.LeftOut, "unsupported")]
    [DataRow(Unasked.FailsAlone, "fails-alone")]
    [DataRow(Unasked.NoWrongCode, "no-stub")]
    [DataRow(null, "no-result")]
    public void A_property_that_was_not_tried_has_its_own_reason(object? why, string reason)
    {
        var run = Decide([.. All().Where(v => v.Id != Ascending), .. why is Unasked unasked ? [NotTried(Ascending, unasked, "THE REASON")] : (FreshVerdict[])[]]);

        AssertNotProven(run, Ascending);
        var entry = run.Entry(Ascending);
        Assert.AreEqual((0, 0), StubsOf(entry), run.Stdout);
        Assert.IsEmpty(NotRejectedOf(entry), "It did not pass on wrong code: nobody asked.\n" + run.Stdout);
        var (found, detail) = NotTriedOf(entry) ?? throw new AssertFailedException("It has no reason.\n" + run.Stdout);
        Assert.AreEqual(reason, found, run.Stdout);
        if (why is null) Assert.IsFalse(string.IsNullOrWhiteSpace(detail), run.Stdout);
        else Assert.AreEqual("THE REASON", detail, run.Stdout);
        Assert.IsNull(NotTriedOf(run.Entry(Matches)), run.Stdout);
    }

    // ---- 규칙 3: 빈 값만 돌려준 제품 메서드 ----

    const string Shipping = "Shop.Order.Shipping(int)";
    const string Rate = "Shop.Order.Rate()";

    /// <summary>Called의 표시: 메서드 이름 앞의 +는 빈 값이 아닌 답을 낸 적이 있다는 뜻이다.</summary>
    sealed record Blank((string Id, string[] Called)[] Called, (string Id, string[] AlwaysBlank)[] Expected, string? FailsAlone = null, string? NotRun = null);

    static readonly Dictionary<string, Blank> Blanks = new(StringComparer.Ordinal)
    {
        // 아직 쓰지 않은 메서드(늘 0)를 부른 property는 다른 값으로 stub을 모두 거부해도 증명되지 않는다. 이름은 그것을 부른 property에만 나온다.
        ["nobody saw a value"] = new([(Alone, [Shipping, Rate]), (AlsoAlone, [Rate, "+Shop.Order.Total(int)"])], [(Alone, [Rate, Shipping]), (AlsoAlone, [Rate])]),
        // property마다 따로 보면 "빈 목록이면 비었다"와 "담으면 비지 않았다"가 서로를 막는다.
        ["another property saw a value"] = new([(Alone, [Shipping]), (AlsoAlone, ["+" + Shipping])], []),
        // 물어볼 수 없던 property를 건너뛰면 그것이 본 답도 사라져 맞는 property가 증명을 잃는다.
        ["a property that fails alone saw a value"] = new([(Alone, [Shipping]), (AlsoAlone, ["+" + Shipping])], [(AlsoAlone, [])], FailsAlone: AlsoAlone),
        // 이번에 돌린 것만 본다(규칙 4).
        ["a property that did not run saw a value"] = new([(Alone, [Shipping]), (AlsoAlone, ["+" + Shipping])], [(Alone, [Shipping])], NotRun: AlsoAlone),
        // 이름을 대소문자 없이 견주면 다른 메서드의 답을 본 것으로 센다.
        ["a method with another case saw a value"] = new([(Alone, [Shipping]), (AlsoAlone, ["+shop.order.shipping(int)"])], [(Alone, [Shipping])]),
    };

    public static IEnumerable<string> BlankNames => Blanks.Keys;

    [TestMethod]
    [DynamicData(nameof(BlankNames))]
    public void A_method_that_only_gave_blank_values_is_named_and_its_callers_are_not_proven(string name)
    {
        var (called, expected, failsAlone, notRun) = Blanks[name];

        var run = Decide(
            All(called.Select(c => (c.Id == failsAlone ? NotTried(c.Id, Unasked.FailsAlone, "THE REASON") : Rejects(c.Id, "dn")) with { Called = [.. c.Called.Select(m => new CalledMethod(m.TrimStart('+'), m.StartsWith('+')))] })),
            Ids.Where(id => id != notRun));

        CollectionAssert.AreEqual(expected.Select(e => e.Id).ToArray(), run.Ids.Where(id => run.Verdict(id) == NotProven).ToArray(), run.Stdout);
        foreach (var id in Ids) CollectionAssert.AreEqual(expected.FirstOrDefault(e => e.Id == id).AlwaysBlank ?? [], AlwaysBlankOf(run.Entry(id)), $"{id}:\n{run.Stdout}");
        Assert.AreEqual(expected.Length == 0 ? 0 : 2, run.ExitCode, run.Stderr);
    }

    // ---- 규칙 4, 6: 원래 코드의 결과가 먼저다 ----

    /// <summary>
    /// 원래 코드에서 통과하지 않은 property의 항목은 틀린 코드를 모두 거부했다고 받아도 지금의 리포트와 글자까지 같다. 그 거부는 통과한 이웃에게도 보태지 않는다: 하나라도 보태면 negative가 채워져 이웃이 증명된다.
    /// </summary>
    [TestMethod]
    public void A_property_that_did_not_pass_keeps_its_entry_and_lends_nothing()
    {
        const string Passing = "Outcome.Passing";
        string[] others = ["Outcome.Cancelled", "Outcome.Failed", "Outcome.NoCase", "Outcome.NotRun"];
        string[] same = ["req~one~1"];
        using var build = Build.Of(
        [
            new(Passing, Passes, Covers: same),
            new(others[0], "(d, _) => Task.CompletedTask", Async: true, Covers: same),
            new(others[1], Throws, Covers: same),
            new(others[2], "d => d.Draw(Gen.Int(0, 10).Where(_ => false))", Covers: same),
            new(others[3], Passes, Covers: same),
        ]);
        var results = NewDirectory();
        try
        {
            build.Hook<CancellationTokenSource>("Cancel").Cancel();
            build.RunInto(results.FullName, [Passing, .. others[..3]]);
            var now = Peek(results.FullName);

            var run = HandMade.Decide(results.FullName, [new(build.Mvid, [Rejects(Passing, "d"), .. others.Select(id => Rejects(id, "dn"))])]);

            CollectionAssert.AreEqual((string[])["cancelled", "failed", Rejected, NotRun], others.Select(now.Verdict).ToArray(), "Precondition:\n" + now.Stdout);
            foreach (var id in others) Assert.AreEqual(now.Entry(id).GetRawText(), run.Entry(id).GetRawText(), id);
            Assert.AreEqual(NotProven, run.Verdict(Passing), run.Stdout);
            Assert.AreEqual(1, run.ExitCode, run.Stderr);
        }
        finally
        {
            Delete(results);
        }
    }

    // ---- 규칙 5: 빌드마다 ----

    /// <summary>이름이 같은 두 빌드의 결과를 넣는다. 적지 않은 property는 두 빌드에서 모두 거부했다. Second가 null이면 둘째 빌드의 결과가 없다. Order.Capital은 첫 빌드에만 있으므로 어느 줄에서나 증명된다. Counts는 <see cref="Alone"/>에 기대하는 수다.</summary>
    sealed record Pair(FreshVerdict[] First, FreshVerdict[]? Second, (int, int) Counts, params string[] NotProven);

    static readonly Dictionary<string, Pair> Pairs = new(StringComparer.Ordinal)
    {
        ["both reject all"] = new([], [], (2, 2)),
        // 가장 좋은 것이나 처음 것을 실으면 증명된다.
        ["one build passes on wrong code"] = new([], [Rejects(Alone, "")], (0, 2), Alone),
        // 두 빌드의 거부를 합치면 증명된다.
        ["each build leaves another stub"] = new([Rejects(Alone, "d")], [Rejects(Alone, "n")], (1, 2), Alone),
        ["the worse of two builds is shown"] = new([Rejects(Alone, "d")], [Rejects(Alone, "")], (0, 2), Alone),
        // 빌드의 차례는 우리가 정하지 못한다. 한쪽만 두면 거부한 수를 보지 않고 먼저 온 것을 싣는 구현이 통과한다.
        ["the worse of two builds is shown wherever it is"] = new([Rejects(Alone, "")], [Rejects(Alone, "d")], (0, 2), Alone),
        // 더 돌린 틀린 코드(#368)의 거부를 세지 않고 견주면 둘이 똑같이 나빠 보여, 그것을 거부한 빌드의 답이 실린다.
        ["scrambled is rejected in one build only"] = new([Rejects(Alone, "s")], [Rejects(Alone, "p")], (0, 3), Alone),
        // 요구사항도 빌드마다 채운다.
        ["a requirement is complete in one build only"] = new([Rejects(Matches, "d"), Rejects(Ascending, "n")], [Rejects(Matches, "n"), Rejects(Ascending, "n")], (2, 2), Matches, Ascending),
        // 누가 그 요구사항을 검사하는지도 빌드마다 다르다. 리포트의 covers(두 빌드의 것을 합친 목록)로 묶으면 둘째 빌드에서 Order.Fee의 거부를 빌린다.
        ["a neighbour covers the requirement in one build only"] = new([Rejects(Total, "d")], [Rejects(Total, "d")], (2, 2), Total),
        // 제품이 빌드마다 다를 수 있다(#if). 한 빌드에서 쓴 메서드가 다른 빌드에서는 아직 비어 있다.
        ["a method is blank in one build only"] = new(
            [Rejects(Alone, "dn") with { Called = [new(Shipping, true)] }], [Rejects(Alone, "dn") with { Called = [new(Shipping, false)] }], (2, 2), Alone),
        // 결과가 있는 빌드만 보면 물어보지 않은 빌드가 증명된다.
        ["one build was not asked"] = new([], null, (0, 0), [.. Ids.Where(id => id != Capital)]),
    };

    public static IEnumerable<string> PairNames => Pairs.Keys;

    /// <summary>넣은 차례를 뒤집어도 같은 바이트다.</summary>
    [TestMethod]
    [DynamicData(nameof(PairNames))]
    public void Each_build_is_judged_on_its_own_and_the_worst_is_shown(string name)
    {
        var (first, second, counts, notProven) = Pairs[name];
        var results = NewDirectory();
        using var one = First.Value.Rerun();
        using var two = Second.Value.Rerun();
        try
        {
            one.RunInto(results.FullName);
            two.RunInto(results.FullName);
            Assert.AreNotEqual(one.Mvid, two.Mvid, "Precondition: two builds.");
            JudgedBuild[] judged = [new(one.Mvid, All(first)), .. second is null ? (JudgedBuild[])[] : [new(two.Mvid, [.. All(second).Where(v => v.Id != Capital)])]];

            var run = HandMade.Decide(results.FullName, judged);

            AssertNotProven(run, notProven);
            Assert.AreEqual(counts, StubsOf(run.Entry(Alone)), run.Stdout);
            Assert.AreEqual(run.Stdout, HandMade.Decide(results.FullName, [.. judged.Reverse()]).Stdout);
        }
        finally
        {
            Delete(results);
        }
    }

    /// <summary>두 앱이 property가 있는 라이브러리 하나를 함께 쓰면 같은 빌드의 결과가 둘이다. 하나로 덮으면 한 앱에서 약한 것이 사라지고, 열쇠가 겹쳐 던지면 리포트가 없다. 똑같이 나쁜 둘(AlsoAlone)도 받은 차례와 상관없이 같은 것을 싣는다.</summary>
    [TestMethod]
    public void Two_answers_for_the_same_build_are_both_judged()
    {
        var results = NewDirectory();
        using var build = First.Value.Rerun();
        try
        {
            build.RunInto(results.FullName);
            JudgedBuild[] judged = [new(build.Mvid, All(Rejects(AlsoAlone, "d"))), new(build.Mvid, All(Rejects(Alone, "d"), Rejects(AlsoAlone, "n")))];

            var run = HandMade.Decide(results.FullName, judged);

            AssertNotProven(run, Alone, AlsoAlone);
            Assert.AreEqual((1, 2), StubsOf(run.Entry(Alone)), run.Stdout);
            Assert.AreEqual(run.Stdout, HandMade.Decide(results.FullName, [.. judged.Reverse()]).Stdout);
        }
        finally
        {
            Delete(results);
        }
    }

    /// <summary>한 빌드에서 원래 코드가 떨어지면 다른 빌드에서 증명됐어도 실패다.</summary>
    [TestMethod]
    public void A_failure_in_one_build_wins_over_a_proof_in_the_other()
    {
        var results = NewDirectory();
        using var one = First.Value.Rerun();
        using var two = Second.Value.Rerun();
        try
        {
            two.SetHook("Cases", 1);
            one.RunInto(results.FullName);
            two.RunInto(results.FullName);

            var run = HandMade.Decide(results.FullName, [new(one.Mvid, All()), new(two.Mvid, All())]);

            Assert.AreEqual("failed", run.Verdict(Alone), run.Stdout);
            Assert.AreEqual(Proven, run.Verdict(AlsoAlone), run.Stdout);
            Assert.AreEqual(1, run.ExitCode, run.Stderr);
        }
        finally
        {
            Delete(results);
        }
    }
}
