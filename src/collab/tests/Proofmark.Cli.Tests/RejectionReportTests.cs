using static Proofmark.Cli.Tests.HandMade;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 거부로 내린 판정을 알리는 말(#226): 리포트의 바이트, 표준 오류, 종료 코드. 규칙은 <see cref="RejectionTests"/>가 본다.
/// 초안 밖 가정(테스트 에이전트). 이름은 모두 사용자에게 하는 약속이다:
/// <list type="bullet">
/// <item>새 필드 넷은 verdict 바로 뒤에 이 차례로 온다: stubs, notRejected, notTried, alwaysBlank. 원래 코드에서 통과한 항목에만 있고, red는 없다.</item>
/// <item>stubs는 거부한 수(rejected)와 돌린 수(total)이고 늘 있다. 돌리지 않았으면 둘 다 0이다.</item>
/// <item>notRejected는 거부하지 못한 stub마다 stub(이름), reason, detail이다. 묶음의 차례대로이고, 없으면 필드도 없다. 증명된 항목에도 있을 수 있다: 이웃이 나머지를 거부했다.</item>
/// <item>notTried는 틀린 코드로 돌리지 않은 까닭 하나(reason, detail)이고, 돌렸으면 필드도 없다.</item>
/// <item>alwaysBlank는 이 property가 직접 불렀고 이번 실행에서 빈 값만 돌려준 제품 메서드의 이름, 서수 순이다. 없으면 필드도 없다.</item>
/// <item>notRejected의 reason은 여섯이다: passed, threw, not-called, endless, crashed(Q579), 그리고 메모리의 한도에 닿은 out-of-memory. 검사한 사례가 없는 것과 한 번만 떨어진 것도 threw이고 detail이 가른다.</item>
/// <item>notTried의 reason은 넷이다: unsupported(고르기에서 빠졌다. Q666의 "이 판이 아직 다루지 않는다"), fails-alone(혼자 부르면 원래 코드에서도 통과하지 않는다), no-stub(제품에 틀리게 할 본문이 없다), no-result(결과를 받지 못했다).</item>
/// <item>detail은 <see cref="StubResult.Text"/>나 <see cref="FreshVerdict.Text"/> 그대로다. no-result의 것만 리포트가 짓는다.</item>
/// <item>표준 오류는 증명을 막은 까닭의 뜻과 할 일을 종류마다 말로 알리고, 막지 않은 종류는 말하지 않는다. 약하다는 말(passed)은 "blank value"와 "an empty list"를 담는다: 맞는 property가 여기 걸리는 까닭은 늘 빈 답에서도 참이기 때문이다.</item>
/// <item>이웃이 대신 거부한 stub의 까닭은 증명을 막지 않으므로 리포트에만 있다. 증명된 항목에서도, 빈 값만 낸 메서드 때문에 막힌 항목에서도 그렇다.</item>
/// </list>
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RejectionReportTests
{
    static readonly Lazy<Build> Shown = new(() => Build.Of(
    [
        new("Sort.Matches", Passes, Covers: ["req~sort~1"]),
        new("Sort.AscendingAndCount", Passes, Covers: ["req~sort~1"]),
        new("Sort.Ascending", Passes),
        new("Sort.FromFile", Passes),
        new("Order.Fee", Passes),
        new("Order.NoCase", "d => d.Draw(Gen.Int(0, 10).Where(_ => false))"),
        new("Order.NotRun", Passes),
        new("Order.Quiet", Passes),
        new("Order.Throws", Passes),
    ], "Rejection.Report.Tests"));

    /// <summary>항목의 모양마다 하나. 메서드의 이름은 문화권으로 정렬하면 차례가 달라진다. 까닭의 글에는 이스케이프할 글자가 있다.</summary>
    static readonly FreshVerdict[] Verdicts =
    [
        new("Order.Fee", null, "", [Refuted(EngineStubs.Default), Passed(EngineStubs.Negative)]) { Called = [new("Shop.Order.icon()", false), new("Shop.Order.Total(int)", true), new("Shop.Order.Zone()", false), new("Shop.Order.Icon()", false)] },
        Rejects("Order.NoCase", "dn"),
        new("Order.Quiet", null, "", [new(EngineStubs.Default, null, "it called nothing") { WrongCodeRan = false }, new(EngineStubs.Negative, Unrejected.Passed, "it called nothing") { WrongCodeRan = false }]),
        new("Order.Throws", null, "", [new(EngineStubs.Default, Unrejected.NotByAssertion, "failed with \"X\\Y\"\n주문"), new(EngineStubs.Negative, Unrejected.Stopped, "did not end in time")]),
        Rejects("Sort.Ascending", ""),
        Rejects("Sort.AscendingAndCount", "d"),
        NotTried("Sort.FromFile", Unasked.LeftOut, "it reads a file"),
        Rejects("Sort.Matches", "dn"),
    ];

    const string Expected = """
        {
          "session": "harness-session",
          "properties": [
            {
              "id": "Order.Fee",
              "verdict": "not-proven",
              "stubs": {
                "rejected": 1,
                "total": 2
              },
              "notRejected": [
                {
                  "stub": "negative",
                  "reason": "passed",
                  "detail": "passed"
                }
              ],
              "alwaysBlank": [
                "Shop.Order.Icon()",
                "Shop.Order.Zone()",
                "Shop.Order.icon()"
              ]
            },
            {
              "id": "Order.NoCase",
              "verdict": "rejected"
            },
            {
              "id": "Order.NotRun",
              "verdict": "not-run"
            },
            {
              "id": "Order.Quiet",
              "verdict": "not-proven",
              "stubs": {
                "rejected": 0,
                "total": 2
              },
              "notRejected": [
                {
                  "stub": "default",
                  "reason": "not-called",
                  "detail": "it called nothing"
                },
                {
                  "stub": "negative",
                  "reason": "not-called",
                  "detail": "it called nothing"
                }
              ]
            },
            {
              "id": "Order.Throws",
              "verdict": "not-proven",
              "stubs": {
                "rejected": 0,
                "total": 2
              },
              "notRejected": [
                {
                  "stub": "default",
                  "reason": "threw",
                  "detail": "failed with \"X\\Y\"\n주문"
                },
                {
                  "stub": "negative",
                  "reason": "endless",
                  "detail": "did not end in time"
                }
              ]
            },
            {
              "id": "Sort.Ascending",
              "verdict": "not-proven",
              "stubs": {
                "rejected": 0,
                "total": 2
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
              "id": "Sort.AscendingAndCount",
              "covers": [
                "req~sort~1"
              ],
              "verdict": "proven",
              "stubs": {
                "rejected": 1,
                "total": 2
              },
              "notRejected": [
                {
                  "stub": "negative",
                  "reason": "passed",
                  "detail": "passed"
                }
              ]
            },
            {
              "id": "Sort.FromFile",
              "verdict": "not-proven",
              "stubs": {
                "rejected": 0,
                "total": 0
              },
              "notTried": {
                "reason": "unsupported",
                "detail": "it reads a file"
              }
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
            }
          ]
        }

        """;

    /// <summary>
    /// 리포트의 바이트를 그대로 못 박는다. 문화권, 병렬, 도는 차례, 결과를 받은 차례가 달라도 같고, 리포트가 모르는 property와 빌드의 결과는 항목이 되지 않는다. 표준 오류의 셈도 같다.
    /// </summary>
    [TestMethod]
    [DataRow("en-US", 1, false)]
    [DataRow("tr-TR", 16, true)]
    [DataRow("ar-SA", 4, false)]
    [DataRow("", 2, true)]
    public void The_same_results_give_the_same_bytes(string culture, int parallelism, bool reverse) => WithCulture(culture, () =>
    {
        var results = NewDirectory();
        using var build = Shown.Value.Rerun();
        try
        {
            build.RunInto(results.FullName, build.Ids.Where(id => id != "Order.NotRun"), parallelism, reverse);
            FreshVerdict[] verdicts = reverse ? [Rejects("Sort.Ghost", "dn"), .. Verdicts.Reverse().Select(v => v with { Called = [.. v.Called.Reverse()] })] : Verdicts;
            JudgedBuild[] judged = [new(build.Mvid, verdicts), .. reverse ? [new(Guid.NewGuid(), [Rejects("Sort.Ascending", "dn")])] : (JudgedBuild[])[]];

            var run = Decide(results.FullName, judged);

            Assert.AreEqual(Expected.ReplaceLineEndings("\n"), run.Stdout);
            Assert.AreEqual(1, run.ExitCode, run.Stderr);
            StringAssert.Contains(run.Stderr, "proofmark: 9 properties: 2 proven, 5 not proven, 0 failed, 1 rejected (no case checked), 0 cancelled, 1 not run in session harness-session, 0 with a stale replay token.\n");
        }
        finally
        {
            Delete(results);
        }

        return true;
    });

    // ---- red 기록 ----

    /// <summary>
    /// 지금의 판정이 증명됨이라고 하는 유효한 red 기록이 있어도, 틀린 코드에서 통과하면 증명 아님이다. 기록이 없어도 거부했으면 증명됨이다. --record를 주어도 쓰지 않는다.
    /// </summary>
    [TestMethod]
    public void Red_records_neither_prove_nor_are_written()
    {
        const string Id = "Red.Kept";
        using var build = Build.Of([new(Id, """d => { d.Draw(Gen.Int(0, 10)); if (Hooks.Cases == 1) Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail("refuted"); }""")]);
        DirectoryInfo red = NewDirectory(), green = NewDirectory(), project = NewDirectory(), bare = NewDirectory();
        try
        {
            using var before = build.Rerun();
            before.SetHook("Cases", 1);
            before.RunInto(red.FullName);
            var failing = Decide(red.FullName, [new(before.Mvid, [Rejects(Id, "dn")])], project: bare.FullName, record: true);
            Report(red.FullName, project.FullName, "--record");
            build.RunInto(green.FullName);
            var now = Judge("--results", green.FullName, "--session", SessionOf(green.FullName), "--project", project.FullName);
            Assert.AreEqual(Proven, now.Verdict(Id), "Precondition: the record proves it today.\n" + now.Stdout + now.Stderr);

            var weak = Decide(green.FullName, [new(build.Mvid, [Rejects(Id, "")])], project: project.FullName);
            var strong = Decide(green.FullName, [new(build.Mvid, [Rejects(Id, "dn")])], project: bare.FullName);

            Assert.AreEqual("failed", failing.Verdict(Id), failing.Stdout);
            Assert.IsEmpty(bare.GetFileSystemInfos(), "A red was recorded.");
            Assert.AreEqual(NotProven, weak.Verdict(Id), weak.Stdout);
            Assert.AreEqual(2, weak.ExitCode, weak.Stderr);
            Assert.AreEqual(Proven, strong.Verdict(Id), strong.Stdout);
            Assert.AreEqual(0, strong.ExitCode, strong.Stderr);
            foreach (var run in (CliRun[])[failing, weak, strong])
            {
                Assert.IsFalse(run.Entry(Id).TryGetProperty("red", out _), run.Stdout);
                Assert.DoesNotContain("--record", run.Stderr, "Nobody has to record anything now.");
            }
        }
        finally
        {
            foreach (var directory in (DirectoryInfo[])[red, green, project, bare]) Delete(directory);
        }
    }

    // ---- 종료 코드 ----

    /// <summary>종료 코드는 지금 그대로다: 실패와 검사 0회는 1, 모두 증명됨일 때만 0, 나머지는 2. 결과는 모두 두 stub을 거부했다고 넣는다.</summary>
    [TestMethod]
    [DataRow("all proven", 0, Proven)]
    [DataRow("a failure beside", 1, Proven)]
    [DataRow("no case checked beside", 1, Proven)]
    [DataRow("another one did not run", 2, Proven)]
    // 낡은 토큰으로 통과한 것은 이번 값을 검사하지 않았을 수 있다.
    [DataRow("a stale replay token", 2, Proven)]
    // 돌린 빌드가 지금의 소스에서 나오지 않았다(#188). 거부한 수는 그대로 보인다.
    [DataRow("the build is not the current source", 2, NotProven)]
    public void The_exit_code_keeps_its_meaning(string situation, int expected, string verdict)
    {
        const string Id = "Exit.One", Other = "Exit.Other";
        using var build = Build.Of(
        [
            new(Id, situation == "a stale replay token" ? "d => { d.Draw(Gen.Int(0, 9)); d.Draw(Gen.Int(0, 9)); }" : Passes),
            new(Other, situation switch { "a failure beside" => Throws, "no case checked beside" => "d => d.Draw(Gen.Int(0, 10).Where(_ => false))", _ => Passes }),
        ]);
        var results = NewDirectory();
        try
        {
            if (situation == "a stale replay token") WithVariable(ReplayVariable, TokenOf(Id), () => build.RunInto(results.FullName, [Id]));
            build.RunInto(results.FullName, situation switch { "another one did not run" => [Id], "a stale replay token" => [Other], _ => [Id, Other] });

            var run = Decide(results.FullName, [new(build.Mvid, [Rejects(Id, "dn"), Rejects(Other, "dn")])], proves: situation != "the build is not the current source");

            Assert.AreEqual(expected, run.ExitCode, run.Stderr);
            Assert.AreEqual(verdict, run.Verdict(Id), run.Stdout);
            Assert.AreEqual((2, 2), StubsOf(run.Entry(Id)), run.Stdout);
        }
        finally
        {
            Delete(results);
        }
    }

    /// <summary>같은 ID의 다른 본문이 남긴 재현 토큰.</summary>
    static string TokenOf(string id)
    {
        var scratch = NewDirectory();
        using var before = Build.Of([new(id, """d => { if (d.Draw(Gen.Int(0, 9)) >= 5) throw new InvalidOperationException("too big"); }""")]);
        try
        {
            return ((PropertyFailedException)before.RunInto(scratch.FullName)[id]!).ReplayToken!;
        }
        finally
        {
            Delete(scratch);
        }
    }

    /// <summary>결과가 하나도 없으면 "모두 증명됨"이 저절로 참이다. 0으로 끝내면 테스트를 돌리지 않은 CI가 초록이 된다.</summary>
    [TestMethod]
    public void No_results_leave_remaining_work()
    {
        var empty = NewDirectory();
        try
        {
            Assert.AreEqual(2, Decide(empty.FullName, []).ExitCode);
        }
        finally
        {
            Delete(empty);
        }
    }

    // ---- 표준 오류 ----

    const string One = "Says.One";

    /// <summary>Says.One의 결과와, 그 실행의 표준 오류에 있어야 하는 말과 없어야 하는 말.</summary>
    sealed record Saying(FreshVerdict Verdict, string[] Has, string[] HasNot);

    static readonly Dictionary<string, Saying> Sayings = new(StringComparer.Ordinal)
    {
        // "오름차순이다"를 쓴 사람은 맞는 것을 썼다. 무엇이 통과했는지(빈 목록)를 말해야 고칠 것을 안다.
        ["it passed on wrong code"] = new(Rejects(One, ""), ["\"passed\"", "blank value", "an empty list", "-1"], ["notTried", "not-called", "alwaysBlank"]),
        // 단언이 약하다고 하면 엉뚱한 곳을 고친다(#245). 생성자나 자동 속성만 부른 사람은 제품을 불렀다: 그것은 틀리게 하지 않는다고 말해야 고칠 것을 안다.
        ["it calls no product"] = new(Rejects(One, "") with { Stubs = [.. Rejects(One, "").Stubs.Select(s => s with { WrongCodeRan = false })] }, ["\"not-called\"", "constructors", "auto-properties"], ["blank value", "notTried", "alwaysBlank"]),
        // 사용자의 테스트에 틀린 것이 없다(Q666).
        ["it was left out"] = new(NotTried(One, Unasked.LeftOut, "it reads a file"), ["notTried", "\"unsupported\""], ["blank value", "not-called", "alwaysBlank"]),
        ["it fails alone"] = new(NotTried(One, Unasked.FailsAlone, "called on its own with the original code, it checked no case"), ["notTried", "\"fails-alone\""], ["\"unsupported\"", "not-called", "alwaysBlank"]),
        // 까닭이 여럿이다: 다른 프로젝트를 참조하지 않거나, 뺀 프로젝트만 참조하거나, 제품에 본문이 없다. 하나로 단정하지 않고 detail을 보라고 한다.
        ["it has no product"] = new(NotTried(One, Unasked.NoWrongCode, "the test project references no other project"), ["notTried", "\"no-stub\"", "detail"], ["your product has no method", "\"unsupported\"", "not-called", "alwaysBlank"]),
        ["a method gave only blank values"] = new(Rejects(One, "d") with { Called = [new("Shop.Order.Shipping()", false)] }, ["alwaysBlank"], ["notTried", "not-called", "\"passed\""]),
        ["everything is proven"] = new(Rejects(One, "dn"), [], ["blank value", "notTried", "not-called", "alwaysBlank"]),
    };

    public static IEnumerable<string> SayingNames => Sayings.Keys;

    /// <summary>Says.One 옆에는 늘 증명된 둘이 있다. 셋의 요구사항이 같고 둘이 하나씩 거부해 채우므로, 둘의 항목에도 "passed"가 남는다. 그것을 약하다고 하면 고칠 것이 없는 사람이 고치러 간다.</summary>
    static readonly Lazy<Build> Beside = new(() => Build.Of([new(One, Passes, Covers: ["req~says~1"]), new(Left, Passes, Covers: ["req~says~1"]), new(Right, Passes, Covers: ["req~says~1"])]));

    const string Left = "Says.Left", Right = "Says.Right";

    [TestMethod]
    [DynamicData(nameof(SayingNames))]
    public void Standard_error_explains_the_reasons_that_are_there(string name)
    {
        var (verdict, has, hasNot) = Sayings[name];
        var results = NewDirectory();
        using var build = Beside.Value.Rerun();
        try
        {
            build.RunInto(results.FullName);

            var run = Decide(results.FullName, [new(build.Mvid, [verdict, Rejects(Left, "d"), Rejects(Right, "n")])]);

            foreach (var id in (string[])[Left, Right])
            {
                Assert.AreEqual(Proven, run.Verdict(id), run.Stdout);
                Assert.AreEqual("passed", NotRejectedOf(run.Entry(id)).Single().Reason, run.Stdout);
            }

            foreach (var word in has) StringAssert.Contains(run.Stderr, word);
            foreach (var word in hasNot) Assert.DoesNotContain(word, run.Stderr);
            Assert.DoesNotContain("--record", run.Stderr, "Nobody has to record anything now.");
        }
        finally
        {
            Delete(results);
        }
    }
}
