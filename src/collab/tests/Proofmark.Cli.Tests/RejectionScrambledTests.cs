using static Proofmark.Cli.Tests.HandMade;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 엔진 stub을 하나도 거부하지 못한 property에만 더 돌린 틀린 코드(#368)를 판정과 리포트가 어떻게 세는가. 결과는 손으로 만들어(<see cref="HandMade"/>) 넣고 프로세스는 띄우지 않는다.
/// 더 돌리지 않은 property의 리포트가 바이트까지 그대로인 것은 고치지 않은 <see cref="RejectionTests"/>와 <see cref="RejectionReportTests"/>가 본다.
/// 초안 밖 가정(테스트 에이전트). 이름과 글은 사용자에게 하는 약속이다:
/// <list type="bullet">
/// <item>새 필드는 없다. stubs의 total은 엔진 stub의 수에 더 돌린 것을 더한 수이고, rejected도 그것을 거부했으면 하나 는다. 그 property의 항목에서만 그렇다.</item>
/// <item>notRejected에서 scrambled는 엔진 stub 뒤에 오고, 까닭의 이름은 엔진 stub의 것과 같다(passed, threw, not-called, endless, crashed, out-of-memory).</item>
/// <item>결과는 이미 있는 자리인 <see cref="FreshVerdict.More"/>로 받는다.</item>
/// <item>표준 오류는 증명되지 않은 property가 scrambled를 돌렸고 까닭에 passed가 있을 때만 scrambled의 뜻을 말한다. 거부했어도 그렇다: total이 셋인데 까닭은 둘뿐이라, 나머지 하나가 무엇인지 알아야 한다. 돌리지 않았거나 그것으로 증명됐으면 말하지 않는다.</item>
/// <item>뜻의 글은 "scrambled"(따옴표까지)와 "computed from"을 담는다: 받은 값에서 셈한 엉뚱한 답이라는 뜻이다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RejectionScrambledTests
{
    const string Alone = "Sort.Alone";
    const string Ascending = "Sort.Ascending";
    const string Matches = "Sort.Matches";
    const string Sum = "Sort.Sum";

    /// <summary>요구사항이 없는 것 하나와, 같은 요구사항의 셋.</summary>
    static readonly string[] Ids = [Alone, Ascending, Matches, Sum];

    static readonly Lazy<Build> Sort = new(() => Build.Of([.. Ids.Select(id => new Spec(id, Passes, Covers: id == Alone ? null : ["req~sort~1"]))], "Rejection.Scrambled.Tests"));

    /// <summary>적지 않은 property는 엔진 stub 둘을 모두 거부했다.</summary>
    static CliRun Decide(params IReadOnlyList<FreshVerdict> given)
    {
        var results = NewDirectory();
        using var run = Sort.Value.Rerun();
        try
        {
            run.RunInto(results.FullName);
            return HandMade.Decide(results.FullName, [new(run.Mvid, [.. Ids.Select(id => given.FirstOrDefault(v => v.Id == id) ?? Rejects(id, "dn"))])]);
        }
        finally
        {
            Delete(results);
        }
    }

    static void AssertNotProven(CliRun run, params IReadOnlyList<string> notProven)
    {
        foreach (var id in Ids) Assert.AreEqual(notProven.Contains(id) ? NotProven : Proven, run.Verdict(id), $"{id}:\n{run.Stdout}");
        Assert.AreEqual(notProven.Count == 0 ? 0 : 2, run.ExitCode, run.Stderr);
    }

    // ---- 규칙 ----

    /// <summary>Answers의 글자는 <see cref="Rejects"/>의 것이다.</summary>
    sealed record Row((string Id, string Which)[] Answers, params string[] NotProven);

    static readonly Dictionary<string, Row> Rows = new(StringComparer.Ordinal)
    {
        // 세지 않으면 나눠 쓴 정렬의 "오름차순이다"가 증명을 잃는다. 요구사항이 scrambled까지 거부하라고 하는 구현은 이웃을 떨어뜨린다.
        ["it is the one that the property has to reject"] = new([(Ascending, "s")]),
        // 엔진 stub의 거부처럼 요구사항에 보태면 아무도 거부하지 않은 negative가 요구사항에 남은 채 증명된다.
        ["it does not stand in for a stub that the requirement misses"] = new([(Ascending, "s"), (Matches, "d"), (Sum, "d")], Ascending, Matches, Sum),
        // 요구사항이 없는 "오름차순이다"는 빈 목록을 내는 코드를 거부하지 못한다.
        ["it does not stand in for a stub that a property without a requirement misses"] = new([(Alone, "s")], Alone),
        // 요구사항에 모으면 결과를 보지 않는 property가 이웃의 거부로 증명된다.
        ["a neighbour that rejects it proves nothing for a weak one"] = new([(Ascending, "s"), (Sum, "p")], Sum),
    };

    public static IEnumerable<string> RowNames => Rows.Keys;

    [TestMethod]
    [DynamicData(nameof(RowNames))]
    public void Rejecting_scrambled_fills_only_the_part_of_the_property_itself(string name)
    {
        var (answers, notProven) = Rows[name];

        var run = Decide([.. answers.Select(a => Rejects(a.Id, a.Which))]);

        AssertNotProven(run, notProven);
        foreach (var id in Ids)
        {
            var which = answers.FirstOrDefault(a => a.Id == id).Which ?? "dn";
            var ran = which.Contains('s') || which.Contains('p');
            Assert.AreEqual((which.Count(c => c != 'p'), ran ? 3 : 2), StubsOf(run.Entry(id)), $"{id}:\n{run.Stdout}");
            string[] left = [.. which.Contains('d') ? (string[])[] : [EngineStubs.Default], .. which.Contains('n') ? (string[])[] : [EngineStubs.Negative], .. which.Contains('p') ? [Scrambled] : (string[])[]];
            CollectionAssert.AreEqual(left, NotRejectedOf(run.Entry(id)).Select(s => s.Stub).ToArray(), $"{id}:\n{run.Stdout}");
        }
    }

    /// <summary>목록만 돌려주는 제품에서는 negative가 default와 같은 코드라 묶음에 하나뿐이다. 나눠 쓴 정렬이 바로 이것이다. 엔진 stub이 둘이라고 여기고 세는 구현이 여기서 떨어진다.</summary>
    [TestMethod]
    public void A_sort_split_in_two_is_proven_when_the_set_has_one_stub()
    {
        FreshVerdict One(string id, StubResult stub) => new(id, null, "", [stub]);

        var run = Decide(One(Alone, Refuted(EngineStubs.Default)), One(Matches, Refuted(EngineStubs.Default)), One(Sum, Refuted(EngineStubs.Default)), One(Ascending, Passed(EngineStubs.Default)) with { More = [Refuted(Scrambled)] });

        AssertNotProven(run);
        Assert.AreEqual((1, 2), StubsOf(run.Entry(Ascending)), run.Stdout);
        Assert.AreEqual((1, 1), StubsOf(run.Entry(Matches)), run.Stdout);
    }

    /// <summary>엔진 stub과 같은 잣대다. Why만 보면 틀린 코드가 한 번도 돌지 않은 실패로 증명되고, 단언이 아닌 끝을 거부로 세면 답을 보지 않는 property가 증명된다.</summary>
    [TestMethod]
    [DataRow(null, false, "not-called")]
    [DataRow(Unrejected.NotByAssertion, true, "threw")]
    public void Only_an_assertion_that_scrambled_broke_is_a_rejection(object? why, bool ran, string reason)
    {
        var run = Decide(Rejects(Ascending, "") with { More = [new(Scrambled, (Unrejected?)why, "THE REASON") { WrongCodeRan = ran }] });

        AssertNotProven(run, Ascending);
        Assert.AreEqual((0, 3), StubsOf(run.Entry(Ascending)), run.Stdout);
        Assert.AreEqual((Scrambled, reason, "THE REASON"), NotRejectedOf(run.Entry(Ascending)).Last(), run.Stdout);
    }

    /// <summary>아직 구현하지 않은 메서드를 부르는 property는 scrambled를 거부할 수 있다(#368의 실험에서 본 약한 둘). 거부했다고 빈 값만 낸 메서드를 넘어가면 그것이 증명된다.</summary>
    [TestMethod]
    public void Rejecting_scrambled_does_not_excuse_a_method_that_only_gave_blank_values()
    {
        const string Unwritten = "Shop.Sorter.Sort(int[])";

        var run = Decide(Rejects(Ascending, "s") with { Called = [new(Unwritten, false)] });

        AssertNotProven(run, Ascending);
        Assert.AreEqual((1, 3), StubsOf(run.Entry(Ascending)), run.Stdout);
        CollectionAssert.AreEqual((string[])[Unwritten], AlwaysBlankOf(run.Entry(Ascending)), run.Stdout);
    }

    // ---- 리포트의 바이트 ----

    const string Expected = """
        {
          "session": "harness-session",
          "properties": [
            {
              "id": "Sort.Alone",
              "verdict": "proven",
              "stubs": {
                "rejected": 2,
                "total": 2
              }
            },
            {
              "id": "Sort.Ascending",
              "covers": [
                "req~sort~1"
              ],
              "verdict": "proven",
              "stubs": {
                "rejected": 1,
                "total": 3
              },
              "notRejected": [
                {
                  "stub": "default",
                  "reason": "passed",
                  "detail": "passed"
                },
                {
                  "stub": "negative",
                  "reason": "passed",
                  "detail": "passed"
                }
              ]
            },
            {
              "id": "Sort.Matches",
              "covers": [
                "req~sort~1"
              ],
              "verdict": "proven",
              "stubs": {
                "rejected": 2,
                "total": 2
              }
            },
            {
              "id": "Sort.Sum",
              "covers": [
                "req~sort~1"
              ],
              "verdict": "not-proven",
              "stubs": {
                "rejected": 0,
                "total": 3
              },
              "notRejected": [
                {
                  "stub": "default",
                  "reason": "passed",
                  "detail": "passed"
                },
                {
                  "stub": "negative",
                  "reason": "passed",
                  "detail": "passed"
                },
                {
                  "stub": "scrambled",
                  "reason": "passed",
                  "detail": "passed"
                }
              ]
            }
          ]
        }

        """;

    /// <summary>리포트를 읽는 도구가 기대는 모양이다. 새 필드를 만들거나, 거부한 scrambled를 notRejected에 싣거나, 차례를 바꾸는 구현이 여기서 떨어진다.</summary>
    [TestMethod]
    public void The_report_counts_scrambled_where_it_ran()
    {
        var run = Decide(Rejects(Ascending, "s"), Rejects(Sum, "p"));

        Assert.AreEqual(Expected.ReplaceLineEndings("\n"), run.Stdout);
    }

    // ---- 표준 오류 ----

    /// <summary>
    /// 리포트에서 이름을 본 사람이 뜻을 알 수 있어야 한다. 셋째 줄은 지금도 통과한다: 더 돌리지 않은 사람에게까지 늘 덧붙이는 구현을 막는다.
    /// </summary>
    [TestMethod]
    [DataRow(Sum, "p", true, true, DisplayName = "it also passed on scrambled")]
    [DataRow(Alone, "s", true, true, DisplayName = "it rejected only scrambled")]
    [DataRow(Alone, "d", true, false, DisplayName = "scrambled did not run")]
    [DataRow(Ascending, "s", false, false, DisplayName = "scrambled proved it")]
    public void Standard_error_says_what_scrambled_is_when_it_matters(string id, string which, bool isWeak, bool explains)
    {
        var run = Decide(Rejects(id, which));

        AssertNotProven(run, isWeak ? [id] : []);
        Assert.AreEqual(isWeak, run.Stderr.Contains("blank value"), run.Stderr);
        Assert.AreEqual(explains, run.Stderr.Contains("\"scrambled\""), run.Stderr);
        if (explains) StringAssert.Contains(run.Stderr, "computed from");
    }
}
