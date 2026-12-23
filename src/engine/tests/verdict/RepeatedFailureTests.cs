using System.Text.Json;
using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// stub 실행에서 다시 실패하지 않은 실패는 거부가 아니다(Q484, #226). 뽑지 않은 것(시계, 난수, 공유 상태)에 기대는 코드는 운으로 실패하고 운으로
/// 통과한다. 운으로 실패한 stub을 거부로 세면, property가 그 stub을 막지 못하는데도 증명됨이 된다. 엔진은 보일 반례를 같은 값으로 한 번 더 돌려
/// 같은 방식으로 실패할 때만 단언으로 반증된 실패로 적는다.
/// 시계나 난수 대신 부른 횟수로 갈리는 제품과 본문을 쓴다.
/// 초안 밖 가정(테스트 에이전트): 반복이 끝나기 전에 취소되면 반증을 확인하지 못했으므로 "assertion"을 적지 않고 거부도 아니다. 다시 실패하지 않은 것도 아니므로
/// "reproduced"도 적지 않는다. 반복이 async void를 시작한 실패도 그렇다(그 property는 async void의 실패로 끝난다).
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RepeatedFailureTests
{
    const string CallsKey = "proofmark-test-lucky-calls";

    /// <summary>프로세스에서 처음 부를 때만 틀린 답을 내는 stub. 부른 횟수는 어셈블리를 다시 불러와도 이어진다.</summary>
    const string LuckyStub = $$"""
        public static int Add(int a, int b)
            {
                var calls = (AppContext.GetData("{{CallsKey}}") as int? ?? 0) + 1;
                AppContext.SetData("{{CallsKey}}", calls);
                return calls == 1 ? 0 : a + b;
            }
        """;

    /// <summary>
    /// 운으로 실패한 stub: stub 실행의 첫 사례만 틀리고 반복은 맞는다. 다시 실패하지 않았으므로 거부가 아니고, 구현의 통과는 증명 아님이고 2다.
    /// </summary>
    [TestMethod]
    public void Stub_that_fails_by_luck_is_not_rejected() => WithRepository((results, project) =>
    {
        using var build = Of(Impl, (SumId, SumBody));
        Pass(build, results);
        AppContext.SetData(CallsKey, null);

        var failure = RunStubs(build, results, [("default", LuckyStub)])["default"][SumId];
        var run = Report(results.FullName, project.FullName);

        Assert.IsInstanceOfType<PropertyFailedException>(failure, "Precondition: the stub run fails once by luck.");
        Assert.AreEqual(NotProven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual((0, 1), run.StubsOf(SumId), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    const string Hooks = """

        public static class Hooks
        {
            static readonly int[] calls = new int[64];
            public static int Call(int property) => System.Threading.Interlocked.Increment(ref calls[property]);
        }
        """;

    /// <summary>
    /// (이름, 본문의 문장, 거부인가, 다시 실패하지 않았다고 표시하는가). call은 그 property의 본문을 부른 횟수다. 아무것도 뽑지 않으므로 줄일 것이
    /// 없어, 1은 실패를 찾은 사례이고 2는 그 반복이다.
    /// </summary>
    static readonly (string Name, string Statement, bool Rejects, bool Marked)[] Cases =
    [
        ("always fails", """Assert.Fail("always");""", true, false),
        ("always fails with another message", """Assert.Fail("attempt " + call);""", true, false),
        ("passes the second time", """if (call == 1) Assert.Fail("lucky");""", false, true),
        ("fails with another type the second time", """if (call == 1) Assert.Fail("lucky"); throw new InvalidOperationException("second");""", false, true),
        ("is discarded the second time", """if (call > 1) d.Draw(Gen.Int(0, 9)); Assert.Fail("lucky");""", false, true),
        ("starts an async void method the second time", """if (call > 1) Product.Notify(); Assert.Fail("always");""", false, false),
        ("always fails without an assertion", """throw new InvalidOperationException("always");""", false, false),
    ];

    static string IdOf(int index) => $"Sample.Verdict.Repeat.R{index}";

    /// <summary>property마다 멤버 하나. <paramref name="guarded"/>이면 문장(과 호출 세기)은 Product.Add가 틀릴 때만, 곧 stub 실행에서만 돈다.</summary>
    static string Members(bool async, bool guarded) => string.Concat(Cases.Select((c, i) =>
    {
        var statement = $"var call = Hooks.Call({i});\n            {c.Statement}";
        if (guarded) statement = "if (Product.Add(1, 1) == 2) return;\n            " + statement;
        return async
            ? $$"""
                [Proposition(Id = "{{IdOf(i)}}")]
                public static async Task P{{i}}() => await Prop.CheckAsync(async (d, _) =>
                {
                    await Task.Yield();
                    {{statement}}
                });

            """
            : Member(i, IdOf(i), $"d =>\n        {{\n            {statement}\n        }}");
    }));

    const string Notify = "public static async void Notify() => await Task.Yield();";

    /// <summary>
    /// 다시 실패하지 않은 실패만 리포트에 표시된다. 동시에 돌려도 서로의 표시를 바꾸지 않는다. 판정은 모두 실패다. 표준 오류의 안내(red를 다시
    /// 기록하라는 것)는 red 기록과 함께 없어졌으므로 보지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow(1, false, DisplayName = "Check, one at a time")]
    [DataRow(8, false, DisplayName = "Check, eight at a time")]
    [DataRow(8, true, DisplayName = "CheckAsync, eight at a time")]
    public void Only_failures_that_do_not_repeat_are_marked(int parallelism, bool async) => WithRepository((results, project) =>
    {
        using var build = Compile(Notify, [(Sample.DefaultPath, Props(Members(async, guarded: false), Hooks))], [.. Cases.Select((_, i) => IdOf(i))]);

        var outcomes = build.RunInto(results.FullName, parallelism: parallelism);
        foreach (var (id, outcome) in outcomes) Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"{id} fails its test.");
        var run = Report(results.FullName, project.FullName);

        Assert.AreEqual(1, run.ExitCode, run.Stderr);
        List<string> wrong = [];
        for (var i = 0; i < Cases.Length; i++)
        {
            var (name, _, _, marked) = Cases[i];
            if (run.Verdict(IdOf(i)) != "failed") wrong.Add($"{name}: verdict {run.Verdict(IdOf(i))}");
            if (IsMarked(run.Entry(IdOf(i))) != marked) wrong.Add(marked ? $"{name}: not marked \"reproduced\": false" : $"{name}: marked as not reproduced");
        }

        Assert.IsEmpty(wrong, $"{string.Join("\n", wrong)}\n{run.Stdout}\n{run.Stderr}");
    });

    /// <summary>
    /// stub 실행에서 다시 실패한 단언만 stub을 거부한다. 구현에서는 문장이 돌지 않아 모두 통과하고, stub 실행에서만 실패한다. 동시에 돌려도 서로의
    /// 판정을 바꾸지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow(1, false, DisplayName = "Check, one at a time")]
    [DataRow(8, false, DisplayName = "Check, eight at a time")]
    [DataRow(8, true, DisplayName = "CheckAsync, eight at a time")]
    public void Only_stub_failures_that_repeat_reject_the_stub(int parallelism, bool async) => WithRepository((results, project) =>
    {
        using var build = Compile(Notify + "\n    " + Impl, [(Sample.DefaultPath, Props(Members(async, guarded: true), Hooks))], [.. Cases.Select((_, i) => IdOf(i))]);
        Pass(build, results);

        var outcomes = RunStubs(build, results, [("default", Notify + "\n    " + Stub)], parallelism: parallelism)["default"];
        foreach (var (id, outcome) in outcomes) Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"Precondition: {id} fails on the stub.");
        var run = Report(results.FullName, project.FullName);

        List<string> wrong = [];
        for (var i = 0; i < Cases.Length; i++)
        {
            var (name, _, rejects, _) = Cases[i];
            var stubs = run.StubsOf(IdOf(i));
            if (stubs != (rejects ? 1 : 0, 1)) wrong.Add(rejects ? $"{name}: not counted as a rejection {stubs}" : $"{name}: counted as a rejection {stubs}");
            if (run.Verdict(IdOf(i)) != (rejects ? Proven : NotProven)) wrong.Add($"{name}: verdict {run.Verdict(IdOf(i))}");
        }

        Assert.IsEmpty(wrong, $"{string.Join("\n", wrong)}\n{run.Stdout}\n{run.Stderr}");
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>필드가 있으면 값은 늘 false다. 다시 실패한 실패와 통과에는 필드가 없다.</summary>
    static bool IsMarked(JsonElement entry)
    {
        if (!entry.TryGetProperty("reproduced", out var reproduced)) return false;
        Assert.AreEqual(JsonValueKind.False, reproduced.ValueKind, entry.ToString());
        return true;
    }

    /// <summary>
    /// 취소 사례의 작업대. 사례 수, 취소할 사례, 뽑은 값은 AppContext에 둔다. stub 실행은 테스트 어셈블리를 새 문맥에 다시 불러오므로 정적 필드로는
    /// 넘길 수 없다. 취소는 그 문맥의 Hooks.Cancel로 한다.
    /// </summary>
    const string CancelHooks = """

        public static class Hooks
        {
            public static readonly System.Threading.CancellationTokenSource Cancel = new();
            public static System.Collections.Generic.List<string> Drawn => (System.Collections.Generic.List<string>)AppContext.GetData("proofmark-test-drawn")!;
            public static bool Count()
            {
                var cases = (AppContext.GetData("proofmark-test-cases") as int? ?? 0) + 1;
                AppContext.SetData("proofmark-test-cases", cases);
                return cases == AppContext.GetData("proofmark-test-cancel-at") as int?;
            }
        }
        """;

    /// <summary>사례 수와 뽑은 값을 비우고 취소할 사례를 정한다(없으면 취소하지 않는다).</summary>
    static void ResetCases(int? cancelAt)
    {
        AppContext.SetData("proofmark-test-cases", null);
        List<string> drawn = [];
        AppContext.SetData("proofmark-test-drawn", drawn);
        AppContext.SetData("proofmark-test-cancel-at", cancelAt);
    }

    /// <summary>취소 사례의 property. 뽑은 값이 제품의 Limit 이상이면 단언으로 실패하고, 정한 호출에서 취소한다.</summary>
    const string CancelledId = "Sample.Verdict.Cancelled";
    const string CancelledSource = """
            [Proposition(Id = "Sample.Verdict.Cancelled")]
            public static async Task P0() => await Prop.CheckAsync((d, cancellation) =>
            {
                var x = d.Draw(Gen.Int(0, 1_000_000));
                Hooks.Drawn.Add(x.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (Hooks.Count()) Hooks.Cancel.Cancel();
                if (x < Product.Limit()) return Task.CompletedTask;
                if (cancellation.IsCancellationRequested && AppContext.GetData("proofmark-test-stops") is true) cancellation.ThrowIfCancellationRequested();
                Assert.Fail("too big");
                return Task.CompletedTask;
            }, null, Hooks.Cancel.Token);

        """;
    const string CancelledLimit = "public static int Limit() => 1000;";

    /// <summary>
    /// 취소와 거부. 반복이 끝나기 전에 취소된 stub의 실패는 다시 실패하는지 확인하지 못했으므로 거부가 아니다. 반복이 취소 뒤에도 같은 방식으로
    /// 실패했으면 확인한 것이므로 거부다. stub 실행은 첫 실패에서 멈추고 줄이지 않으므로(<c>StubRunCostTests</c>) 반복은 첫 실패 바로 다음 호출이다.
    /// 같은 stub 제품을 구현으로 돌린 실행은 취소돼도 실패로 남고, 다시 실패하지 않았다고 표시하지 않는다. 축소 도중의 취소는 구현 실행에만 있으므로
    /// <see cref="Implementation_failure_cancelled_while_shrinking_stays_failed_and_unmarked"/>가 본다.
    /// </summary>
    [TestMethod]
    [DataRow("failing case", false)]
    [DataRow("repeat that stops", false)]
    [DataRow("repeat that fails again", true)]
    [DataRow("replayed case", false)]
    public void Stub_failure_cancelled_before_its_repeat_ends_is_not_a_rejection(string when, bool rejects) => WithRepository((results, project) =>
    {
        using var build = Compile("public static int Limit() => int.MaxValue;", [(Sample.DefaultPath, Props(CancelledSource, CancelHooks))], [CancelledId]);
        string token;
        int found, calls;
        var scratch = NewDirectory();
        try
        {
            ResetCases(null);
            var plain = build.RunStubInto(scratch.FullName, "default", StubImage(CancelledLimit))[CancelledId] as PropertyFailedException;
            token = plain!.ReplayToken!;
            calls = (int)AppContext.GetData("proofmark-test-cases")!;
            found = ((List<string>)AppContext.GetData("proofmark-test-drawn")!).FindIndex(x => int.Parse(x, System.Globalization.CultureInfo.InvariantCulture) >= 1000) + 1;
        }
        finally
        {
            Delete(scratch);
        }

        Assert.AreEqual(found + 1, calls, "Precondition: the stub run stops at its first failure and repeats it once without shrinking, so the call after the failing case is the repeat.");
        var cancelAt = when switch { "failing case" => found, "replayed case" => 1, _ => calls };
        AppContext.SetData("proofmark-test-stops", when == "repeat that stops");
        ResetCases(null);
        Pass(build, results);
        DeclareStubs(results.FullName, build, "default");
        ResetCases(cancelAt);
        Exception? outcome = null;
        WithVariable(ReplayVariable, when == "replayed case" ? token : null, () => outcome = build.RunStubInto(results.FullName, "default", StubImage(CancelledLimit))[CancelledId]);
        var drawn = string.Join(", ", (List<string>)AppContext.GetData("proofmark-test-drawn")!);
        Assert.IsInstanceOfType<PropertyFailedException>(outcome, "A failure that was found is not lost to the cancellation.");
        var run = Report(results.FullName, project.FullName);

        Assert.AreEqual((rejects ? 1 : 0, 1), run.StubsOf(CancelledId), $"Cancelled in the {when}: {drawn}\n{run.Stdout}");

        using var bug = Compile(CancelledLimit, [(Sample.DefaultPath, Props(CancelledSource, CancelHooks))], [CancelledId]);
        var bugScratch = NewDirectory();
        string bugToken;
        try
        {
            ResetCases(null);
            bugToken = (bug.RunInto(bugScratch.FullName)[CancelledId] as PropertyFailedException)!.ReplayToken!;
        }
        finally
        {
            Delete(bugScratch);
        }

        using var cancelled = bug.Rerun();
        ResetCases(cancelAt);
        WithVariable(ReplayVariable, when == "replayed case" ? bugToken : null, () => outcome = cancelled.RunInto(results.FullName)[CancelledId]);
        Assert.IsInstanceOfType<PropertyFailedException>(outcome, "A failure that was found is not lost to the cancellation.");
        var plainRun = Report(results.FullName, project.FullName);

        Assert.AreEqual("failed", plainRun.Verdict(CancelledId), plainRun.Stdout);
        Assert.AreEqual(1, plainRun.ExitCode);
        Assert.IsFalse(IsMarked(plainRun.Entry(CancelledId)), $"The failure was not shown to pass either.\n{plainRun.Stdout}");
    });

    /// <summary>
    /// 구현 실행의 실패는 축소하는 도중에 취소돼도 그때까지 줄인 실패로 남는다: failed, 1, 다시 실패하지 않았다는 표시 없음. 예전에는 stub 실행의 "shrinking" 행이
    /// 이것을 함께 봤지만 stub 실행은 이제 줄이지 않는다.
    /// </summary>
    [TestMethod]
    public void Implementation_failure_cancelled_while_shrinking_stays_failed_and_unmarked() => WithRepository((results, project) =>
    {
        using var bug = Compile(CancelledLimit, [(Sample.DefaultPath, Props(CancelledSource, CancelHooks))], [CancelledId]);
        int found, calls;
        var scratch = NewDirectory();
        try
        {
            ResetCases(null);
            Assert.IsInstanceOfType<PropertyFailedException>(bug.RunInto(scratch.FullName)[CancelledId], "Precondition: the bug fails.");
            calls = (int)AppContext.GetData("proofmark-test-cases")!;
            found = ((List<string>)AppContext.GetData("proofmark-test-drawn")!).FindIndex(x => int.Parse(x, System.Globalization.CultureInfo.InvariantCulture) >= 1000) + 1;
        }
        finally
        {
            Delete(scratch);
        }

        Assert.IsGreaterThan(found + 2, calls, "Precondition: the failure shrinks in several steps, so a run cancelled right after the failing case is still shrinking.");
        AppContext.SetData("proofmark-test-stops", false);
        using var cancelled = bug.Rerun();
        ResetCases(found + 1);
        var outcome = cancelled.RunInto(results.FullName)[CancelledId];
        Assert.IsInstanceOfType<PropertyFailedException>(outcome, "A failure that was found is not lost to the cancellation.");
        var run = Report(results.FullName, project.FullName);

        Assert.AreEqual("failed", run.Verdict(CancelledId), run.Stdout);
        Assert.AreEqual(1, run.ExitCode);
        Assert.IsFalse(IsMarked(run.Entry(CancelledId)), $"The failure was not shown to pass either.\n{run.Stdout}");
    });
}
