using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 같은 seed와 같은 코드라면 리포트가 바이트 단위로 같다(`crit:det.same-seed`, `crit:det.no-ambient`). 문화권, 시간대, 스레드 수,
/// 실행 순서, 시각, 프로세스가 달라도, 그리고 OS마다 줄바꿈과 콘솔 인코딩이 달라도 같은 바이트다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ReportBytesTests
{
    const string ChildVariable = "PROOFMARK_TEST_CHILD";

    /// <summary>문화권, 병렬 정도, 순서를 짝지어 바꾼다. 작업 스레드의 문화권도 함께 바뀐다.</summary>
    [TestMethod]
    public void Culture_parallelism_and_order_do_not_change_the_report()
    {
        var expected = MixedReport("en-US", 1, reverse: false).Stdout;

        foreach (var (culture, parallelism, reverse) in ((string, int, bool)[])[("de-DE", 4, true), ("tr-TR", 16, false), ("ko-KR", 1, true), ("ar-SA", 16, true), ("", 4, false)])
            Assert.AreEqual(expected, MixedReport(culture, parallelism, reverse).Stdout, $"{culture} x{parallelism} reverse={reverse}");
    }

    /// <summary>시각이 리포트에 들어가면 1초 뒤의 실행이 다른 바이트를 낸다.</summary>
    [TestMethod]
    public void Running_later_gives_the_same_report()
    {
        var first = MixedReport().Stdout;
        Thread.Sleep(1100);

        Assert.AreEqual(first, MixedReport().Stdout);
    }

    /// <summary>LF만 쓰고 줄바꿈 하나로 끝난다. Windows의 Environment.NewLine(CRLF)이 들어가면 OS마다 바이트가 다르다. 값에 든 CR도 이스케이프된다.</summary>
    [TestMethod]
    public void Report_uses_LF_only_and_ends_with_one_newline()
    {
        var text = MixedReport().Stdout;

        Assert.IsFalse(text.Contains('\r', StringComparison.Ordinal), "The report contains a carriage return.");
        Assert.IsTrue(text.EndsWith('\n') && !text.EndsWith("\n\n", StringComparison.Ordinal), "The report ends with exactly one LF.");
    }

    /// <summary>
    /// 따로 띄운 CLI의 표준 출력은 BOM 없는 UTF-8이고, 프로세스 안에서 만든 리포트와 같은 바이트다. 콘솔의 코드 페이지(Windows의 OEM 코드 페이지),
    /// 시간대, 문화권 설정, 프로세서 수를 바꿔도 같다. 결과 폴더 경로에 공백과 한글이 있어도 된다. report는 봉인한 세션만 판정하므로(Q507 수정) 세션을 먼저
    /// 봉인하고, 프로세스 안에서도 같은 report와 견준다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void CLI_process_writes_the_same_UTF8_bytes_in_any_environment()
    {
        var parent = NewDirectory();
        try
        {
            var directory = parent.CreateSubdirectory("결과 폴더 with space").FullName;
            RunMixed(directory);
            var session = SessionOf(directory);
            Seal(directory, session);
            var expected = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(RunCli("report", "--results", directory, "--session", session).Stdout);

            List<Dictionary<string, string?>> environments =
            [
                new() { ["TZ"] = "UTC", ["DOTNET_PROCESSOR_COUNT"] = "1" },
                new() { ["TZ"] = "Asia/Seoul", ["LANG"] = "tr_TR.UTF-8", ["LC_ALL"] = "tr_TR.UTF-8", ["DOTNET_PROCESSOR_COUNT"] = "16" },
                new() { ["TZ"] = "America/St_Johns", ["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1" },
            ];
            foreach (var environment in environments)
            {
                var (exitCode, stdout, stderr) = CliProcess(["report", "--results", directory, "--session", session], environment);
                var described = string.Join(", ", environment.Select(e => $"{e.Key}={e.Value}"));

                Assert.AreEqual(1, exitCode, $"{described}: {stderr}");
                Assert.IsFalse(stdout.AsSpan().StartsWith((byte[])[0xEF, 0xBB, 0xBF]), $"{described}: the report starts with a BOM.");
                CollectionAssert.AreEqual(expected, stdout, $"{described}:\n{Encoding.UTF8.GetString(stdout)}");
            }
        }
        finally
        {
            Delete(parent);
        }
    }

    /// <summary>
    /// 엔진을 따로 띄운 프로세스에서 돌린다. 프로세스마다 다른 것(문자열 해시의 무작위화, 시간대, 문화권 설정, 프로세서 수, 그리고
    /// 자식마다 새로 컴파일해 달라지는 빌드의 MVID)이 리포트에 스며들면 바이트가 달라진다. 자식은 이 테스트 어셈블리이고, 아래의 자식
    /// 테스트 하나만 돈다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Separate_processes_in_different_environments_give_the_same_report()
    {
        List<(string Child, Dictionary<string, string?> Environment)> variants =
        [
            ("en-US|1|false", new() { ["TZ"] = "UTC", ["DOTNET_PROCESSOR_COUNT"] = "1" }),
            ("tr-TR|16|true", new() { ["TZ"] = "Asia/Seoul", ["LANG"] = "tr_TR.UTF-8", ["LC_ALL"] = "tr_TR.UTF-8", ["DOTNET_PROCESSOR_COUNT"] = "16" }),
            ("|4|false", new() { ["TZ"] = "America/St_Johns", ["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1" }),
        ];

        List<string> reports = [];
        foreach (var (child, environment) in variants)
        {
            var directory = NewDirectory();
            var testResults = NewDirectory();
            try
            {
                environment[ChildVariable] = child;
                environment[ResultsVariable] = directory.FullName;
                environment[ReplayVariable] = null;
                var (exitCode, stdout, stderr) = Process("dotnet",
                [
                    "exec", typeof(ReportBytesTests).Assembly.Location,
                    "--filter", $"FullyQualifiedName={typeof(ReportBytesTests).FullName}.{nameof(Child_runs_the_mixed_properties)}",
                    "--results-directory", testResults.FullName,
                ], environment);
                Assert.AreEqual(0, exitCode, $"{child}: {Encoding.UTF8.GetString(stdout)}\n{stderr}");
                Assert.IsNotEmpty(directory.GetFiles("*", SearchOption.AllDirectories), $"{child}: the child wrote no result file.");
                reports.Add(Report(directory.FullName).Stdout);
            }
            finally
            {
                Delete(directory);
                Delete(testResults);
            }
        }

        foreach (var report in reports.Skip(1)) Assert.AreEqual(reports[0], report);
    }

    /// <summary>
    /// 위 테스트가 띄운 자식 프로세스에서만 일한다. 평소 실행에서는 아무것도 하지 않고 통과한다.
    /// PROOFMARK_TEST_CHILD는 "문화권|병렬 정도|역순"이다.
    /// </summary>
    [TestMethod]
    public void Child_runs_the_mixed_properties()
    {
        if (Environment.GetEnvironmentVariable(ChildVariable) is not { } child) return;
        var parts = child.Split('|');
        var directory = Environment.GetEnvironmentVariable(ResultsVariable)!;

        WithCulture(parts[0], () =>
        {
            RunMixed(directory, int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), bool.Parse(parts[2]));
            return 0;
        });
    }
}
