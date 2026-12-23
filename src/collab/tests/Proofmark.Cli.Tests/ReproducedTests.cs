using System.Text.RegularExpressions;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 다시 실패하지 않은 실패(Q484)의 표시. 엔진은 보일 반례를 같은 값으로 한 번 더 돌리고, 다시 실패하지 않으면 결과 파일에 <c>"reproduced": false</c>를
/// 적는다. CLI는 그것을 리포트 항목에 옮긴다. 그 밖의 결과 파일과 리포트에는 이 필드가 없고 글자가 그대로다. 반례, 예외, 토큰이 같은 두 실행(늘
/// 실패하는 것과 다시 실패하지 않는 것)을 같은 빌드에서 견준다. stub 실행에서 다시 실패하지 않은 실패는 그 stub의 거부가 아니다(#226). 예전에는
/// --record가 그런 실패를 red로 기록하지 않고 까닭을 알렸다. 이제 기록이 없으므로 그 안내도 보지 않는다.
/// 초안 밖 가정(테스트 에이전트): 필드가 놓이는 자리는 고정하지 않는다. 결과 파일에 codeHash가 남는지는 정하지 않는다(견줄 때 뺀다).
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed partial class ReproducedTests
{
    const string Id = "Sample.Reproduced.TooBig";

    /// <summary>
    /// 1000 이상이면 단언이 실패한다. Hooks.Seed를 정하면 값마다 처음 볼 때만 실패한다. 축소는 같은 기록을 두 번 돌리지 않으므로 두 실행은 같은
    /// 반례로 줄고, 그 반례를 다시 돌릴 때만 갈린다.
    /// </summary>
    const string Body = """
            var x = d.Draw(Gen.Int(0, 1_000_000));
            if (x < 1000) return;
            var text = x.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (Hooks.Seed is not null && Hooks.Drawn.Contains(text)) return;
            Hooks.Drawn.Add(text);
            Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail("too big");
        """;

    static Build Compile(bool async) => Build.Of([
        async
            ? new(Id, "async (d, _) =>\n    {\n        await Task.Yield();\n" + Body + "\n    }", Async: true)
            : new(Id, "d =>\n    {\n" + Body + "\n    }"),
    ]);

    [GeneratedRegex("\"run\":\"[^\"]+\"", RegexOptions.CultureInvariant)]
    private static partial Regex RunId();

    [GeneratedRegex(",\"codeHash\":\"[^\"]+\"", RegexOptions.CultureInvariant)]
    private static partial Regex CodeHash();

    /// <summary>
    /// 같은 빌드의 새 실행을 돌리고 실패, 결과 파일의 글자(실행마다 다른 run과, 남아 있으면 codeHash는 뺀다), 리포트를 받는다.
    /// </summary>
    static (PropertyFailedException Failure, string Result, CliRun Run) RunOnce(Build build, bool steady)
    {
        var results = NewDirectory();
        using var run = build.Rerun();
        if (!steady) run.SetHook("Seed", (ulong?)1);
        try
        {
            var failure = run.RunInto(results.FullName)[Id] as PropertyFailedException;
            Assert.IsNotNull(failure, "The test fails whether or not the failure repeats.");
            var result = CodeHash().Replace(RunId().Replace(File.ReadAllText(results.GetFiles("*.result.json").Single().FullName), "\"run\":\"\""), "");
            return (failure, result, Report(results.FullName));
        }
        finally
        {
            Delete(results);
        }
    }

    /// <summary>
    /// 다시 실패하지 않은 실패도 failed이고 종료 코드는 1이다. 결과 파일에는 "reproduced": false가 있고 "assertion"이 없으며, 리포트에는
    /// "reproduced": false가 있다. 그것을 빼면 늘 실패한 실행의 글자와 같다.
    /// </summary>
    [TestMethod]
    [DataRow(false, DisplayName = "Check")]
    [DataRow(true, DisplayName = "CheckAsync")]
    public void Failure_that_does_not_fail_again_is_failed_and_marked(bool async)
    {
        using var build = Compile(async);
        var steady = RunOnce(build, steady: true);
        var once = RunOnce(build, steady: false);

        Assert.AreEqual(steady.Failure.ReplayToken, once.Failure.ReplayToken, "Precondition: both runs shrink to the same counterexample.");
        Assert.AreEqual(1, once.Run.ExitCode, once.Run.Stderr);
        Assert.AreEqual("failed", once.Run.Verdict(Id), once.Run.Stdout);
        Assert.Contains("\"reproduced\":false", once.Result, once.Result);
        Assert.DoesNotContain("\"assertion\"", once.Result, once.Result);
        Assert.Contains("\n      \"reproduced\": false", once.Run.Stdout, once.Run.Stdout);
        Assert.AreEqual(steady.Result.Replace(",\"assertion\":true", "", StringComparison.Ordinal), once.Result.Replace(",\"reproduced\":false", "", StringComparison.Ordinal));
        Assert.AreEqual(steady.Run.Stdout, once.Run.Stdout.Replace(",\n      \"reproduced\": false", "", StringComparison.Ordinal));
    }

    /// <summary>늘 실패하는 실패의 결과 파일과 리포트에는 "reproduced"가 없다. 결과 파일에 수(#157)를 어디에 적는지는 정하지 않는다.</summary>
    [TestMethod]
    [DataRow(false, DisplayName = "Check")]
    [DataRow(true, DisplayName = "CheckAsync")]
    public void Failure_that_always_fails_keeps_its_result_and_report(bool async)
    {
        using var build = Compile(async);
        var (failure, result, run) = RunOnce(build, steady: true);

        Assert.AreEqual($$"""
            {
              "session": "{{Session}}",
              "properties": [
                {
                  "id": "{{Id}}",
                  "verdict": "failed",
                  "inputs": {
                    "requested": {{PropertyOptions.DefaultExamples}},
                    "checked": {{failure.Case + 1}},
                    "discarded": 0
                  },
                  "counterexample": [
                    "1000"
                  ],
                  "exception": "Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException",
                  "replay": "{{failure.ReplayToken}}",
                  "signature": "{{failure.Signature}}"
                }
              ]
            }

            """.ReplaceLineEndings("\n"), run.Stdout);
        Assert.Contains($$""","outcome":"failed","assertion":true,"counterexample":["1000"],"exception":"Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException","replay":"{{failure.ReplayToken}}","signature":"{{failure.Signature}}" """.TrimEnd(), result);
    }

    /// <summary>
    /// 구현에서는 통과하고, stub 실행에서만 1000 이상의 값에서 단언이 실패한다. 값마다 처음 볼 때만 실패하면(<paramref name="steady"/>가 false) 그 실패는
    /// 다시 실패하지 않으므로 stub의 거부가 아니다. 증명 아님이고 2이며 거부하지 못한 stub으로 "default"를 부른다. 늘 실패하면 거부이고 증명됨이다.
    /// 구현의 항목에는 "reproduced"가 없다(구현은 통과했다).
    /// </summary>
    [TestMethod]
    [DataRow(false, false, DisplayName = "Check, fails once on the stub")]
    [DataRow(true, false, DisplayName = "CheckAsync, fails once on the stub")]
    [DataRow(false, true, DisplayName = "Check, fails every time on the stub")]
    public void Stub_run_failure_that_does_not_fail_again_is_no_rejection(bool async, bool steady)
    {
        var body = $$"""
                var x = d.Draw(Gen.Int(0, 1_000_000));
                if (System.Environment.GetEnvironmentVariable("{{StubVariable}}") is null || x < 1000) return;
                var text = x.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if ({{(steady ? "false" : "true")}} && Hooks.Drawn.Contains(text)) return;
                Hooks.Drawn.Add(text);
                Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail("too big");
            """;
        using var build = Build.Of([
            async
                ? new(Id, "async (d, _) =>\n    {\n        await Task.Yield();\n" + body + "\n    }", Async: true)
                : new(Id, "d =>\n    {\n" + body + "\n    }"),
        ]);
        var results = NewDirectory();
        try
        {
            Assert.IsNull(build.RunInto(results.FullName)[Id], "Precondition: the implementation passes.");
            DeclareStubs(results.FullName, build, EngineStubs.Default);
            Assert.IsInstanceOfType<PropertyFailedException>(build.RunStubInto(results.FullName, EngineStubs.Default)[Id], "Precondition: the property fails on the stub.");

            var run = Report(results.FullName);

            Assert.AreEqual(steady ? Proven : NotProven, run.Verdict(Id), run.Stdout + run.Stderr);
            Assert.AreEqual(steady ? 0 : 2, run.ExitCode, run.Stderr);
            Assert.AreEqual(steady ? (1, 1) : (0, 1), RejectionTests.Counts(run, Id), run.Stdout);
            CollectionAssert.AreEqual(steady ? (string[])[] : [EngineStubs.Default], RejectionTests.NotRejected(run, Id).Select(n => n.Stub).ToList(), run.Stdout);
            Assert.IsFalse(run.Entry(Id).TryGetProperty("reproduced", out _), run.Stdout);
        }
        finally
        {
            Delete(results);
        }
    }
}
