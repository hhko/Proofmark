using System.Diagnostics;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 결과 폴더를 여럿이 함께 쓸 때(#226): 앱이 여럿이면 엔진과 CLI가 같은 폴더에 동시에 적고 읽는다.
/// <list type="bullet">
/// <item>도는 중에 파일 하나가 잠깐 읽히지 않아도 stub을 말없이 건너뛰지 않는다.</item>
/// <item>CLI가 같은 property에 대해 동시에 적은 기록이 사라지지 않는다. 견주지 못했다는 기록(WriteMissing)이나 바뀐 실행을 버리는 기록(WriteChanged)이 사라지면 세지 말아야 할
/// 거부를 센다.</item>
/// </list>
/// 끝까지 읽히지 않는 파일은 여기서 보지 않는다: 마지막 판정이 65로 끝나며 그 파일을 대는 것은 <see cref="EmptyResultFileTests"/>가 본다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class BusyResultsTests
{
    const string Works = "Disk.Tests.Works";

    /// <summary>파일을 만든 순간과 지운 순간에 있던 stub 결과 파일.</summary>
    sealed record Busy(string File, string[] Before, string[] After);

    /// <summary>
    /// 다른 앱의 엔진이 목록 파일의 이름을 빈 파일로 잡고 아직 쓰지 않은 순간(EmptyResultFileTests)을 3초로 늘린다: 견주는 실행의 결과 파일이 나타나면 같은 세션의 빈 목록 파일을 만들고
    /// 3초 뒤 지운다. 견주는 실행이 끝난 때 폴더에 읽지 못하는 파일이 있지만 곧 사라지므로, 두 stub이 모두 돌고 property는 증명된다.
    /// 어느 앱에서든 저절로도 생기는 일이다: 대상 프레임워크가 둘인 앱에서 가끔 stub이 돌지 않았다. 3초는 가설이다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void File_that_cannot_be_read_for_a_moment_does_not_skip_the_stubs()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            var tests = DiskRepo(root.FullName, "");
            var results = Directory.CreateDirectory(Path.Combine(root.FullName, "results")).FullName;
            using var stop = new CancellationTokenSource();
            var holding = Task.Factory.StartNew(() => Hold(results, stop.Token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

            var run = RunCli("test", "--results", results, "--", "--project", tests);
            stop.Cancel();

            var output = run.Stdout + run.Stderr;
            var busy = holding.GetAwaiter().GetResult();
            Assert.IsNotNull(busy, "Precondition: the list file was made while the command ran.\n" + output);
            var told = $"made {busy.File} when there was [{string.Join(", ", busy.Before)}], deleted it when there was [{string.Join(", ", busy.After)}]\n{output}";
            Assert.HasCount(1, busy.Before, "Precondition: no stub had run yet.\n" + told);
            Assert.StartsWith(ResultFormat.Stem(ResultFormat.Original) + ".", busy.Before[0], "Precondition: only the run that compares had started.\n" + told);

            Assert.AreEqual(Proven, run.Verdict(Works), "Both stubs run although one file could not be read for a moment.\n" + told);
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, Works), told);
            Assert.AreEqual(0, run.ExitCode, told);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>stub 결과 파일이 처음 나타나면 그 세션의 목록 파일 이름에서 번호만 99인 빈 파일을 만들고 3초 뒤 지운다. 명령이 그 전에 stub 실행을 끝냈으면 바로 지운다: 마지막 판정까지
    /// 읽히지 않으면 65라, 건너뛴 것이 보이지 않는다. 결과 파일이 나타나기 전에 멈추라고 하면 null이다.</summary>
    static Busy? Hold(string results, CancellationToken stop)
    {
        string[] Logs() => [.. Directory.GetFiles(results, "*" + ResultFormat.StubResultsSuffix).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

        while (Logs().Length == 0)
        {
            if (stop.IsCancellationRequested) return null;
            Thread.Sleep(2);
        }

        var list = Path.GetFileName(Directory.GetFiles(results, "*" + ResultFormat.ListSuffix)[0]);
        var (stem, session, _) = ResultFormat.PartsOf(list, ResultFormat.ListSuffix);
        var name = $"{stem}.{session}.99{ResultFormat.ListSuffix}";
        var path = Path.Combine(results, name);
        using (new FileStream(path, FileMode.CreateNew))
        {
        }

        var before = Logs();
        // 봉인은 stub을 다 돌린 뒤, 마지막 판정 전에 생긴다. 잠들면 늦으므로 양보만 한다.
        var seal = Path.Combine(results, session + ResultFormat.SealSuffix);
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(3) && !File.Exists(seal);) Thread.Sleep(0);
        var after = Logs();
        File.Delete(path);
        return new(name, before, after);
    }

    /// <summary>
    /// 같은 세션, 같은 property를 스레드 여덟이 스무 번씩 동시에 적는다. 앞에서 비어 있던 이름을 다른 스레드가 먼저 잡아도 예외 없이 다음 번호에 적으므로, 적은 수만큼 파일이 있고
    /// 임시 파일은 남지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("missing", DisplayName = "WriteMissing")]
    [DataRow("changed", DisplayName = "WriteChanged")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Records_written_at_once_are_all_kept(string kind)
    {
        const int Writers = 8, Rounds = 20;
        var results = NewDirectory();
        try
        {
            var build = Guid.NewGuid();
            using var together = new Barrier(Writers);
            List<string> errors = [];
            Thread[] threads = [.. Enumerable.Range(0, Writers).Select(writer => new Thread(() =>
            {
                for (var round = 0; round < Rounds; round++)
                {
                    together.SignalAndWait();
                    try
                    {
                        if (kind == "missing") StubDeclarations.WriteMissing(results.FullName, "busy-session", build, Works, EngineStubs.Default, 0);
                        else StubDeclarations.WriteChanged(results.FullName, "busy-session", build, Works, EngineStubs.Default, 0, $"file-{writer}-{round}");
                    }
                    catch (Exception error)
                    {
                        lock (errors) errors.Add($"{error.GetType().Name}: {error.Message}");
                    }
                }
            }))];
            foreach (var thread in threads) thread.Start();
            foreach (var thread in threads) thread.Join();

            var files = Directory.GetFiles(results.FullName);
            Assert.IsEmpty(errors, $"{errors.Count} of {Writers * Rounds} records were lost ({files.Length} files):\n" + string.Join("\n", errors.Distinct().Take(5)));
            Assert.HasCount(Writers * Rounds, files, "Each record has its own file.");
            Assert.IsTrue(files.All(f => f.EndsWith(ResultFormat.ResultSuffix, StringComparison.Ordinal)), "No temporary file is left.");
            Assert.HasCount(Writers * Rounds, files.Select(File.ReadAllText).Distinct().ToList(), "No record was written over another.");
        }
        finally
        {
            Delete(results);
        }
    }
}
