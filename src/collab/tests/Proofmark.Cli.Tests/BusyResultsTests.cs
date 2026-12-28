using System.Diagnostics;
using System.Globalization;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 결과 폴더를 여럿이 함께 쓸 때(#226): 앱이 여럿이면 엔진과 CLI가 같은 폴더에 동시에 적고 읽는다.
/// <list type="bullet">
/// <item>도는 중에 파일 하나가 잠깐 읽히지 않아도 stub을 말없이 건너뛰지 않는다.</item>
/// <item>CLI가 같은 property에 대해 동시에 적은 기록이 사라지지 않는다. 바뀐 실행을 버리는 기록(WriteChanged)이 사라지면 세지 말아야 할 거부를 센다.</item>
/// </list>
/// 끝까지 읽히지 않는 파일은 여기서 보지 않는다: 마지막 판정이 65로 끝나며 그 파일을 대는 것은 <see cref="EmptyResultFileTests"/>가 본다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class BusyResultsTests
{
    const string Works = "Disk.Tests.Works";

    const string Tells = "Disk.Tests.Tells";

    /// <summary>
    /// 다른 앱의 엔진이 목록 파일의 이름을 빈 파일로 잡고 아직 쓰지 않은 순간(EmptyResultFileTests)을 늘린다. stub이 도는 동안 폴더에 읽지 못하는 파일이 있지만 곧 사라지므로, 두 stub이 모두 돌고
    /// property는 증명된다. 도구가 폴더를 언제 읽는지는 정하지 않는다. 어느 앱에서든 저절로도 생기는 일이다: 대상 프레임워크가 둘인 앱에서 가끔 stub이 돌지 않았다.
    /// 파일을 두는 때는 시간이 아니라 일의 차례로 정한다(<see cref="Unreadable"/>). property 하나(Tells)가 프로세스마다 쪽지를 남긴다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void File_that_cannot_be_read_for_a_moment_does_not_skip_the_stubs()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            var meet = Path.Combine(root.FullName, "meet");
            var tests = DiskRepo(root.FullName, $$"""
                    static bool told;

                    [TestMethod, Proposition(Id = "{{Tells}}")]
                    public void Tells() => Prop.Check(d =>
                    {
                        if (!told)
                        {
                            told = true;
                            var place = AppContext.BaseDirectory.Contains("proofmark-stub", StringComparison.Ordinal) ? "copy_" : "build_";
                            StubNote.Leave(@"{{meet}}", place + Environment.ProcessId.ToString(CultureInfo.InvariantCulture), Environment.GetEnvironmentVariable("{{SessionVariable}}") ?? "");
                        }

                        var a = d.Draw(Gen.Int(1, 100));
                        Assert.AreEqual(a + 1, Calc.Add(a, 1));
                    });

                """);
            Write(root.FullName, "tests/Disk.Tests/StubNote.cs", StubNotes.AppSource);
            var results = Directory.CreateDirectory(Path.Combine(root.FullName, "results")).FullName;
            var file = new Unreadable(results);
            CliRun run;
            using (var notes = new StubNotes(meet, file.Take))
            {
                run = RunCli("test", "--results", results, "--", "--project", tests);
                notes.Finish();
            }

            var output = run.Stdout + run.Stderr;
            Assert.AreEqual(true, file.WaitUntilGone(), "Precondition: the file was there when the first stub run ended.\n" + output);
            foreach (var id in (string[])[Works, Tells])
            {
                Assert.AreEqual(Proven, run.Verdict(id), $"Both stubs run although one file could not be read for a moment: {id}\n{output}");
                Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), output);
            }

            Assert.AreEqual(0, run.ExitCode, output);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 세션의 다른 앱이 이름만 잡은 빈 목록 파일 하나를 두었다가 지운다. 앱은 프로세스마다 쪽지를 남기고 받아 갈 때까지 기다린다. 쪽지는 밖에서 보이는 것이므로 stub 호스트는 사용자의 테스트가 끝난 뒤 하나씩 온다(Q547).
    /// <list type="bullet">
    /// <item>첫 stub 호스트의 쪽지를 받을 때 만든다. 그 호스트는 아직 끝나지 않았으므로, 도구가 그 결과를 읽을 때 파일이 있다.</item>
    /// <item>첫 호스트가 끝나고 둘째의 쪽지가 오면 지운다. 마지막 판정까지 두면 65라, 건너뛴 것이 보이지 않는다.</item>
    /// <item>도구가 파일이 읽히기를 기다리느라 둘째를 시작하지 않을 수 있으므로, 첫 호스트가 끝나고 3초가 지나도 지운다. 3초는 가설이다.</item>
    /// </list>
    /// </summary>
    sealed class Unreadable(string results)
    {
        readonly TaskCompletionSource second = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string session = "";
        int first;
        Task<bool>? holding;

        /// <summary>파일이 없어질 때까지 기다린다. 첫 stub 호스트가 끝났을 때 파일이 있었으면 true, 호스트가 오지 않았으면 null이다.</summary>
        public bool? WaitUntilGone() => holding?.GetAwaiter().GetResult();

        /// <summary>쪽지 하나(자리_프로세스, 구현 실행이면 세션). 이것이 끝날 때까지 그 앱은 기다린다.</summary>
        public void Take(string note, string content)
        {
            var process = int.Parse(note.Split('_')[1], CultureInfo.InvariantCulture);
            if (note.StartsWith("build_", StringComparison.Ordinal))
            {
                session = content;
            }
            else if (holding is null)
            {
                first = process;
                var path = Path.Combine(results, ResultFormat.FileName("Another.Tests", session, 1, ResultFormat.ListSuffix));
                File.WriteAllBytes(path, []);
                var host = System.Diagnostics.Process.GetProcessById(process);
                holding = Task.Factory.StartNew(() => Hold(path, host), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
            else if (process != first)
            {
                second.TrySetResult();
                holding.Wait(TimeSpan.FromSeconds(30));
            }
        }

        bool Hold(string path, Process host)
        {
            using (host) host.WaitForExit(TimeSpan.FromMinutes(1));
            var there = File.Exists(path);
            second.Task.Wait(TimeSpan.FromSeconds(3));
            File.Delete(path);
            return there;
        }
    }

    /// <summary>
    /// 같은 세션, 같은 property를 스레드 여덟이 스무 번씩 동시에 적는다. 앞에서 비어 있던 이름을 다른 스레드가 먼저 잡아도 예외 없이 다음 번호에 적으므로, 적은 수만큼 파일이 있고
    /// 임시 파일은 남지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Records_written_at_once_are_all_kept()
    {
        const int Writers = 8, Each = 20;
        var results = NewDirectory();
        try
        {
            var build = Guid.NewGuid();
            using var together = new Barrier(Writers);
            List<string> errors = [];
            Thread[] threads = [.. Enumerable.Range(0, Writers).Select(writer => new Thread(() =>
            {
                for (var record = 0; record < Each; record++)
                {
                    together.SignalAndWait();
                    try
                    {
                        StubDeclarations.WriteChanged(results.FullName, "busy-session", build, Works, EngineStubs.Default, $"file-{writer}-{record}");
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
            Assert.IsEmpty(errors, $"{errors.Count} of {Writers * Each} records were lost ({files.Length} files):\n" + string.Join("\n", errors.Distinct().Take(5)));
            Assert.HasCount(Writers * Each, files, "Each record has its own file.");
            Assert.IsTrue(files.All(f => f.EndsWith(ResultFormat.ResultSuffix, StringComparison.Ordinal)), "No temporary file is left.");
            Assert.HasCount(Writers * Each, files.Select(File.ReadAllText).Distinct().ToList(), "No record was written over another.");
        }
        finally
        {
            Delete(results);
        }
    }
}
