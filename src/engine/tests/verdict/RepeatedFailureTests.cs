using System.Text.Json;
using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// 다시 실패하지 않은 실패는 red가 아니다(Q484). 뽑지 않은 것(시계, 난수, 공유 상태)에 기대는 코드는 운으로 실패하고 운으로 통과한다. 운으로 실패한
/// 것을 red로 세면, 구현을 고치지 않았는데 다음 통과가 증명됨이 된다. 엔진은 보일 반례를 같은 값으로 한 번 더 돌려 같은 방식으로 실패할 때만
/// 단언으로 반증된 실패로 적는다.
/// 시계나 난수 대신 부른 횟수로 갈리는 제품과 본문을 쓴다.
/// 초안 밖 가정(테스트 에이전트): 반복이 끝나기 전에 취소되면 반증을 확인하지 못했으므로 "assertion"을 적지 않는다. 다시 실패하지 않은 것도 아니므로
/// "reproduced"도 적지 않는다. 반복이 async void를 시작한 실패도 그렇다(그 property는 async void의 실패로 끝난다).
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RepeatedFailureTests
{
    const string CallsKey = "proofmark-test-lucky-calls";

    /// <summary>프로세스에서 처음 부를 때만 틀린 답을 내는 구현. 부른 횟수는 어셈블리를 다시 불러와도 이어진다.</summary>
    const string LuckyProduct = $$"""
        public static int Add(int a, int b)
            {
                var calls = (AppContext.GetData("{{CallsKey}}") as int? ?? 0) + 1;
                AppContext.SetData("{{CallsKey}}", calls);
                return calls == 1 ? 0 : a + b;
            }
        """;

    /// <summary>
    /// 문제의 흐름 그대로: 구현을 한 글자도 고치지 않고 같은 빌드를 두 번 돌린다. 첫 실행은 운으로 실패하고 둘째는 운으로 통과한다. red가 남지
    /// 않으므로 통과는 증명 아님이고 2다.
    /// </summary>
    [TestMethod]
    public void Lucky_failure_then_lucky_pass_of_the_same_build_is_not_proven() => WithRepository((results, project) =>
    {
        AppContext.SetData(CallsKey, null);
        using var build = Of(LuckyProduct, (SumId, SumBody));
        Red(build, results, project);
        var recorded = RecordFiles(project).Count;

        using var again = build.Rerun();
        var run = Green(again, results, project);

        Assert.AreEqual(0, recorded, "A failure that did not fail again was recorded as red.");
        Assert.AreEqual(NotProven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual("missing", run.RedOf(SumId), run.Stdout);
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
    /// (이름, 본문의 문장, red인가, 다시 실패하지 않았다고 표시하는가). call은 그 property의 본문을 부른 횟수다. 아무것도 뽑지 않으므로 줄일 것이
    /// 없어, 1은 실패를 찾은 사례이고 2는 그 반복이다.
    /// </summary>
    static readonly (string Name, string Statement, bool Red, bool Marked)[] Cases =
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

    /// <summary>
    /// 한 빌드에서 다시 실패한 단언만 red다. 동시에 돌려도 서로의 판정을 바꾸지 않는다. 다시 실패하지 않은 property만 리포트에 표시되고, 표준 오류가
    /// 그 ID를 알린다.
    /// </summary>
    [TestMethod]
    [DataRow(1, false, DisplayName = "Check, one at a time")]
    [DataRow(8, false, DisplayName = "Check, eight at a time")]
    [DataRow(8, true, DisplayName = "CheckAsync, eight at a time")]
    public void Only_failures_that_repeat_are_recorded_as_red(int parallelism, bool async) => WithRepository((results, project) =>
    {
        var members = string.Concat(Cases.Select((c, i) => async
            ? $$"""
                [Proposition(Id = "{{IdOf(i)}}")]
                public static async Task P{{i}}() => await Prop.CheckAsync(async (d, _) =>
                {
                    var call = Hooks.Call({{i}});
                    await Task.Yield();
                    {{c.Statement}}
                });

            """
            : Member(i, IdOf(i), $"d =>\n        {{\n            var call = Hooks.Call({i});\n            {c.Statement}\n        }}")));
        using var build = Compile("public static async void Notify() => await Task.Yield();", [(Sample.DefaultPath, Props(members, Hooks))], [.. Cases.Select((_, i) => IdOf(i))]);

        var outcomes = build.RunInto(results.FullName, parallelism: parallelism);
        foreach (var (id, outcome) in outcomes) Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"{id} fails its test.");
        var run = Report(results.FullName, project.FullName, Record);

        Assert.AreEqual(1, run.ExitCode, run.Stderr);
        var recorded = Records(project).Keys.ToHashSet(StringComparer.Ordinal);
        List<string> wrong = [];
        for (var i = 0; i < Cases.Length; i++)
        {
            var (name, _, red, marked) = Cases[i];
            if (run.Verdict(IdOf(i)) != "failed") wrong.Add($"{name}: verdict {run.Verdict(IdOf(i))}");
            if (recorded.Contains(IdOf(i)) != red) wrong.Add(red ? $"{name}: not recorded as red" : $"{name}: recorded as red");
            if (IsMarked(run.Entry(IdOf(i))) != marked) wrong.Add(marked ? $"{name}: not marked \"reproduced\": false" : $"{name}: marked as not reproduced");
            if (marked && !run.Stderr.Contains(IdOf(i), StringComparison.Ordinal)) wrong.Add($"{name}: the standard error does not name {IdOf(i)}");
        }

        Assert.IsEmpty(wrong, $"{string.Join("\n", wrong)}\n{run.Stdout}\n{run.Stderr}");
    });

    /// <summary>필드가 있으면 값은 늘 false다. 다시 실패한 실패와 통과에는 필드가 없다.</summary>
    static bool IsMarked(JsonElement entry)
    {
        if (!entry.TryGetProperty("reproduced", out var reproduced)) return false;
        Assert.AreEqual(JsonValueKind.False, reproduced.ValueKind, entry.ToString());
        return true;
    }

    /// <summary>
    /// 취소와 red. 반복이 끝나기 전에 취소된 실패는 지금처럼 failed로 남지만, 다시 실패하는지 확인하지 못했으므로 red가 아니다. 반복이 취소 뒤에도
    /// 같은 방식으로 실패했으면 확인한 것이므로 red다. 몇 번째 호출이 반복인지는 취소하지 않은 실행에서 센다.
    /// </summary>
    [TestMethod]
    [DataRow("failing case", false)]
    [DataRow("shrinking", false)]
    [DataRow("repeat that stops", false)]
    [DataRow("repeat that fails again", true)]
    [DataRow("replayed case", false)]
    public void Failure_cancelled_before_its_repeat_ends_is_not_a_red(string when, bool red) => WithRepository((results, project) =>
    {
        const string Id = "Sample.Verdict.Cancelled";
        using var build = Build.Of([new(Id, """
            (d, cancellation) =>
            {
                var x = d.Draw(Gen.Int(0, 1_000_000));
                Hooks.Drawn.Add(x.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (++Hooks.Cases == (int?)Hooks.Seed) Hooks.Cancel.Cancel();
                if (x < 1000) return Task.CompletedTask;
                if (cancellation.IsCancellationRequested && AppContext.GetData("proofmark-test-stops") is true) cancellation.ThrowIfCancellationRequested();
                Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail("too big");
                return Task.CompletedTask;
            }
            """, Async: true)]);
        string token;
        int found, calls;
        var scratch = NewDirectory();
        try
        {
            var plain = build.RunInto(scratch.FullName)[Id] as PropertyFailedException;
            token = plain!.ReplayToken!;
            calls = build.Hook<int>("Cases");
            found = build.Hook<List<string>>("Drawn").FindIndex(x => int.Parse(x, System.Globalization.CultureInfo.InvariantCulture) >= 1000) + 1;
        }
        finally
        {
            Delete(scratch);
        }

        Assert.IsGreaterThan(found + 2, calls, "Precondition: the failure shrinks in several steps, so a run cancelled right after the failing case is still shrinking.");
        using var cancelled = build.Rerun();
        cancelled.SetHook("Seed", (ulong?)(when switch { "failing case" => found, "replayed case" => 1, "shrinking" => found + 1, _ => calls }));
        AppContext.SetData("proofmark-test-stops", when == "repeat that stops");
        Exception? outcome = null;
        WithVariable(ReplayVariable, when == "replayed case" ? token : null, () => outcome = cancelled.RunInto(results.FullName)[Id]);
        Assert.IsInstanceOfType<PropertyFailedException>(outcome, "A failure that was found is not lost to the cancellation.");
        var run = Report(results.FullName, project.FullName, Record);

        Assert.AreEqual("failed", run.Verdict(Id), run.Stdout);
        Assert.AreEqual(1, run.ExitCode);
        Assert.IsFalse(IsMarked(run.Entry(Id)), $"The failure was not shown to pass either.\n{run.Stdout}");
        Assert.AreEqual(red, Records(project).ContainsKey(Id), $"Cancelled in the {when}: {string.Join(", ", cancelled.Hook<List<string>>("Drawn"))}");
    });
}
