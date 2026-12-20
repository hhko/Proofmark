using System.Text.RegularExpressions;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 다시 실패하지 않은 실패(Q484)의 표시. 엔진은 보일 반례를 같은 값으로 한 번 더 돌리고, 다시 실패하지 않으면 결과 파일에 <c>"reproduced": false</c>를
/// 적는다. CLI는 그것을 리포트 항목에 옮기고, red로 기록하지 않았다는 것과 까닭을 표준 오류로 알린다. 그 밖의 결과 파일과 리포트에는 이 필드가
/// 없고 글자가 그대로다. 반례, 예외, 토큰이 같은 두 실행(늘 실패하는 것과 다시 실패하지 않는 것)을 같은 빌드에서 견준다.
/// 초안 밖 가정(테스트 에이전트): 필드가 놓이는 자리와 안내의 문장은 고정하지 않는다. 안내는 --record를 준 report가 쓰고, property ID와
/// "not recorded", "did not fail again"을 담는다. --record가 없을 때 안내를 쓰는지는 정하지 않는다.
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

    /// <summary>
    /// 같은 빌드의 새 실행을 돌리고 실패, 결과 파일의 글자(실행마다 다른 run은 뺀다), report --record의 결과, red 기록이 남았는지를 받는다.
    /// </summary>
    static (PropertyFailedException Failure, string Result, CliRun Run, bool Recorded) RunOnce(Build build, bool steady)
    {
        var results = NewDirectory();
        var project = Directory.CreateTempSubdirectory("proofmark-project-");
        using var run = build.Rerun();
        if (!steady) run.SetHook("Seed", (ulong?)1);
        try
        {
            var failure = run.RunInto(results.FullName)[Id] as PropertyFailedException;
            Assert.IsNotNull(failure, "The test fails whether or not the failure repeats.");
            var result = RunId().Replace(File.ReadAllText(results.GetFiles("*.result.json").Single().FullName), "\"run\":\"\"");
            var report = Report(results.FullName, project.FullName, "--record");
            var red = Path.Combine(project.FullName, ".proofmark", "red");
            return (failure, result, report, Directory.Exists(red) && Directory.EnumerateFiles(red).Any());
        }
        finally
        {
            Delete(results);
            Delete(project);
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

    /// <summary>늘 실패하는 실패의 결과 파일과 리포트는 이 기능 전과 글자 하나 다르지 않다.</summary>
    [TestMethod]
    [DataRow(false, DisplayName = "Check")]
    [DataRow(true, DisplayName = "CheckAsync")]
    public void Failure_that_always_fails_keeps_its_result_and_report(bool async)
    {
        using var build = Compile(async);
        var (failure, result, run, recorded) = RunOnce(build, steady: true);

        Assert.AreEqual($$"""
            {
              "session": "{{Session}}",
              "properties": [
                {
                  "id": "{{Id}}",
                  "verdict": "failed",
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
        Assert.EndsWith($$""","outcome":"failed","codeHash":"{{CodeHash().Match(result).Groups["hash"].Value}}","assertion":true,"counterexample":["1000"],"exception":"Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException","replay":"{{failure.ReplayToken}}","signature":"{{failure.Signature}}"}""" + "\n", result);
        Assert.IsTrue(recorded, run.Stderr);
        Assert.DoesNotContain("did not fail again", run.Stderr, run.Stderr);
    }

    [GeneratedRegex("\"codeHash\":\"(?<hash>[^\"]+)\"", RegexOptions.CultureInvariant)]
    private static partial Regex CodeHash();

    /// <summary>
    /// red로 기록하려는 사용자는 기록이 남지 않은 까닭을 안다. 알리지 않으면 --record를 주었는데도 기록이 없는 까닭을 테스트 출력에서 찾아야 하고,
    /// 다음 통과가 증명 아님인 것을 이해하지 못한다.
    /// </summary>
    [TestMethod]
    [DataRow(false, DisplayName = "Check")]
    [DataRow(true, DisplayName = "CheckAsync")]
    public void Record_says_that_the_failure_was_not_recorded_and_why(bool async)
    {
        using var build = Compile(async);

        var (_, _, run, recorded) = RunOnce(build, steady: false);

        Assert.IsFalse(recorded, "A failure that did not fail again was recorded as red.");
        foreach (var part in (string[])[Id, "not recorded", "did not fail again"]) Assert.Contains(part, run.Stderr, StringComparison.OrdinalIgnoreCase, run.Stderr);
    }
}
