using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 종료 코드: 0 통과, 1 실패, 2 남은 작업(`ADR 0025`의 판정 전달). CI는 이 코드로 막는다.
/// 실패가 하나라도 있으면 1이고, 실패는 없지만 끝내지 못한 일(돌지 않은 property, 낡은 토큰, 취소, 결과 없음)이 있으면 2다.
/// 사용법 오류는 셋 중 어느 것도 아니다. 그 셋으로 알리면 CI와 에이전트가 property의 판정으로 읽는다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ExitCodeTests
{
    static readonly Spec Passing = new("Sample.Exit.Passing", Passes);
    static readonly Spec AlsoPassing = new("Sample.Exit.AlsoPassing", Passes);
    static readonly Spec Failing = new("Sample.Exit.Failing", Throws);

    static CliRun ReportOf(params Spec[] properties)
    {
        var directory = NewDirectory();
        using var build = Build.Of(properties);
        try
        {
            build.RunInto(directory.FullName);
            return Report(directory.FullName);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// 모두 통과해도 거부한 stub이 없으면 증명 아님이고 남은 작업(2)이다(#226, 예전에는 red 기록이 없을 때였다, Q383). #51은 이 경우를 0으로 두었다.
    /// 0은 모두 증명됨일 때만 나온다(src/engine/tests/verdict, RejectionTests).
    /// </summary>
    [TestMethod]
    public void All_passed_without_rejected_stubs_exits_2()
    {
        var run = ReportOf(Passing, AlsoPassing);

        Assert.AreEqual(2, run.ExitCode, run.Stderr);
        Assert.AreEqual(NotProven, run.Verdict(Passing.Id), run.Stdout);
        Assert.AreEqual(NotProven, run.Verdict(AlsoPassing.Id), run.Stdout);
    }

    [TestMethod]
    public void Any_failure_exits_1()
    {
        Assert.AreEqual(1, ReportOf(Failing).ExitCode);
        Assert.AreEqual(1, ReportOf(Passing, Failing).ExitCode);
        Assert.AreEqual(1, ReportOf(new Spec("Sample.Exit.NothingChecked", "d => d.Draw(Gen.Int(0, 10).Where(_ => false))")).ExitCode);
    }

    /// <summary>실패는 남은 작업보다 앞선다. 돌지 않은 property, 낡은 토큰, 취소가 함께 있어도 1이다.</summary>
    [TestMethod]
    public void Failure_wins_over_remaining_work()
    {
        const string stale = "Sample.Exit.Stale";
        var directory = NewDirectory();
        var scratch = NewDirectory();
        try
        {
            string token;
            using (var before = Build.Of([new(stale, """d => { if (d.Draw(Gen.Int(0, 9)) >= 5) throw new InvalidOperationException("too big"); }""")], note: "before"))
                token = ((PropertyFailedException)before.RunInto(scratch.FullName)[stale]!).ReplayToken!;
            using var build = Build.Of(
            [
                Passing,
                Failing,
                new(stale, "d => { d.Draw(Gen.Int(0, 9)); d.Draw(Gen.Int(0, 9)); }"),
                new("Sample.Exit.Cancelled", "(d, _) => Task.CompletedTask", Async: true),
                new("Sample.Exit.NotRun", Passes),
            ], note: "after");
            build.RunInto(directory.FullName, [Passing.Id, Failing.Id]);
            WithVariable(ReplayVariable, token, () => build.RunInto(directory.FullName, [stale]));
            build.Hook<CancellationTokenSource>("Cancel").Cancel();
            build.RunInto(directory.FullName, ["Sample.Exit.Cancelled"]);

            Assert.AreEqual(1, Report(directory.FullName).ExitCode);
        }
        finally
        {
            Delete(directory);
            Delete(scratch);
        }
    }

    /// <summary>결과가 하나도 없으면 증거가 없다. 통과(0)로 보이면 테스트를 돌리지 않은 CI가 초록이 된다.</summary>
    [TestMethod]
    public void No_results_leave_remaining_work()
    {
        var empty = NewDirectory();
        try
        {
            Assert.AreEqual(2, Report(empty.FullName).ExitCode);
            Assert.AreEqual(2, Report(Path.Combine(empty.FullName, "missing")).ExitCode);
        }
        finally
        {
            Delete(empty);
        }
    }

    /// <summary>
    /// 읽지 못하는 파일(쓰다 만 결과 파일이나 ID 목록, 빈 파일)을 건너뛰면 그 property의 실패가 사라질 수 있다. 통과로 끝내지 않고 그 파일을 알린다.
    /// 폴더의 엔진 파일 하나하나를 망가뜨려 본다.
    /// </summary>
    [TestMethod]
    public void Unreadable_file_is_not_a_pass()
    {
        using var build = Build.Of([Passing]);
        var pristine = NewDirectory();
        try
        {
            build.RunInto(pristine.FullName);
            var names = pristine.GetFiles("*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(pristine.FullName, f.FullName)).ToList();
            Assert.IsNotEmpty(names, "The engine wrote nothing.");

            foreach (var name in names)
            {
                foreach (var damage in (Func<byte[], byte[]>[])[bytes => bytes[..(bytes.Length / 2)], _ => []])
                {
                    var directory = NewDirectory();
                    try
                    {
                        foreach (var other in names)
                        {
                            var target = Path.Combine(directory.FullName, other);
                            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                            File.Copy(Path.Combine(pristine.FullName, other), target);
                        }

                        var damaged = Path.Combine(directory.FullName, name);
                        File.WriteAllBytes(damaged, damage(File.ReadAllBytes(damaged)));

                        var run = Report(directory.FullName);

                        Assert.AreNotEqual(0, run.ExitCode, name);
                        StringAssert.Contains(run.Stderr, Path.GetFileName(name));
                    }
                    finally
                    {
                        Delete(directory);
                    }
                }
            }
        }
        finally
        {
            Delete(pristine);
        }
    }

    /// <summary>OS가 폴더에 만드는 파일(.DS_Store, desktop.ini, Thumbs.db)은 결과 파일이 아니다. 판정을 바꾸지 않는다.</summary>
    [TestMethod]
    public void Files_the_OS_drops_in_the_folder_are_ignored()
    {
        var directory = NewDirectory();
        using var build = Build.Of([Passing]);
        try
        {
            build.RunInto(directory.FullName);
            var expected = Report(directory.FullName);
            foreach (var name in (string[])[".DS_Store", "desktop.ini", "Thumbs.db"]) File.WriteAllBytes(Path.Combine(directory.FullName, name), [0, 1, 2, 3]);

            var run = Report(directory.FullName);

            Assert.AreEqual(expected.ExitCode, run.ExitCode, run.Stderr);
            Assert.AreEqual(expected.Stdout, run.Stdout);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// report는 결과 폴더를 반드시 받는다(Q384). 없으면 사용법 오류다. --record는 --project와 함께만(Q401), --retrofit은 --record와 함께만
    /// 쓴다(초안 밖 가정). #226으로 --record와 --retrofit은 아무것도 쓰지 않지만 받기는 하므로 이 규칙은 그대로다. 세션 없는 report도 사용법
    /// 오류이므로(Q444), 다른 까닭을 보는 줄은 --session을 준다.
    /// </summary>
    [TestMethod]
    [DataRow("frobnicate")]
    [DataRow("report")]
    [DataRow("report", "--frobnicate")]
    [DataRow("report", "--results")]
    [DataRow("report", "--project", "folder", "--session", "s")]
    [DataRow("report", "--results", "folder", "--project")]
    [DataRow("report", "--results", "folder", "--project", "a", "--project", "b", "--session", "s")]
    [DataRow("report", "--results", "folder", "--record", "--session", "s")]
    [DataRow("report", "--results", "folder", "--retrofit", "--session", "s")]
    [DataRow("report", "--results", "folder", "--project", "folder", "--retrofit", "--session", "s")]
    public void Usage_error_exits_with_a_code_that_is_not_a_verdict(params string[] args)
    {
        var run = RunCli(args);

        Assert.IsFalse(run.ExitCode is 0 or 1 or 2, $"exit code {run.ExitCode}");
        Assert.IsFalse(string.IsNullOrWhiteSpace(run.Stderr));
        Assert.AreEqual("", run.Stdout);
    }

    /// <summary>
    /// --stub은 --retrofit으로 이름을 바꿨다(Q411). 옛 이름은 모르는 인자이고 사용법 오류 64로 끝난다. 사용법 줄은 --stub을 보이지 않는다.
    /// #226으로 바뀐 것: 사용법 줄은 --record와 --retrofit도 보이지 않는다. 초안 밖 가정(테스트 에이전트): 아무것도 하지 않는 스위치라 사용법 줄에서
    /// 빼고, 받기는 한다(tools/의 tutorial run이 test --record를 쓴다).
    /// </summary>
    [TestMethod]
    [DataRow("report", "--results", "folder", "--project", "folder", "--record", "--stub", "--session", "s")]
    [DataRow("report", "--results", "folder", "--stub", "--session", "s")]
    public void Old_stub_switch_is_an_unknown_argument_and_exits_64(params string[] args)
    {
        var run = RunCli(args);

        Assert.AreEqual(64, run.ExitCode, run.Stderr);
        StringAssert.Contains(run.Stderr, "--stub");
        var usage = run.Stderr.Split('\n').Where(line => line.StartsWith("Usage:", StringComparison.Ordinal)).ToList();
        Assert.HasCount(1, usage, run.Stderr);
        Assert.DoesNotContain("--stub", usage[0]);
        Assert.DoesNotContain("--retrofit", usage[0]);
        Assert.DoesNotContain("--record", usage[0]);
        Assert.AreEqual("", run.Stdout);
    }

    /// <summary>
    /// 따로 띄운 CLI의 종료 코드가 프로세스 안의 것과 같다. report는 봉인한 세션만 판정하므로(Q507 수정) 작업대의 세션을 먼저 봉인한다. 다시 하는 판정이라
    /// 0은 없고, 그대로 1과 2다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void CLI_process_exits_with_the_verdict_code()
    {
        foreach (var (properties, expected) in ((Spec[], int)[])[([Passing], 2), ([Passing, Failing], 1), ([], 2)])
        {
            var directory = NewDirectory();
            try
            {
                if (properties.Length > 0)
                {
                    using var build = Build.Of(properties);
                    build.RunInto(directory.FullName);
                }

                Seal(directory.FullName, Session);
                var (exitCode, _, stderr) = CliProcess(["report", "--results", directory.FullName, "--session", Session]);

                Assert.AreEqual(expected, exitCode, stderr);
            }
            finally
            {
                Delete(directory);
            }
        }
    }
}
