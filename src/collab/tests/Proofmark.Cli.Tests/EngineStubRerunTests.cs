using System.Globalization;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226: stub 실행이 구현 실행과 같은 사례를 돌고, 그동안 다른 프로그램이 만든 파일을 건드리지 않는다. 앱 하나(DiskRepo)를 <c>proofmark test</c>로 한 번 돌린 결과를 나눠 본다.
/// property는 셋이다.
/// <list type="bullet">
/// <item>RewritesLateFile: 구현 실행이 끝난 뒤 다른 프로그램(이 테스트 프로세스)이 고정 경로에 만든 late.txt에, 틀린 코드에서는 사례마다 단언하기 전에 쓴다. 바꾸지 않은 제품에서는 건드리지 않는다.</item>
/// <item>Explored: 실행마다 새 시드로 도는 탐색 모드(PropertyOptions.Explore). 프로세스마다 첫 사례에서 뽑은 값을 쪽지로 남긴다. 넓게 뽑은 정수가 있어 시드가 다르면 거의 반드시 다르다.</item>
/// <item>Works: DiskRepo에 늘 있는, 파일에 닿지 않는 맞는 property.</item>
/// </list>
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubRerunTests
{
    const string Works = "Disk.Tests.Works";
    const string Explored = "Disk.Tests.Explored";
    const string RewritesLateFile = "Disk.Tests.RewritesLateFile";

    /// <summary>파일의 내용과 고친 시각.</summary>
    sealed record Written(string Text, DateTime Time)
    {
        public static Written Of(string path) => new(File.ReadAllText(path), File.GetLastWriteTimeUtc(path));
    }

    /// <summary>앱을 한 번 돌린 결과. Made는 다른 프로그램이 late.txt를 만든 바로 뒤의 것(만들지 못했으면 null), Late는 명령이 끝난 뒤의 것이다.</summary>
    sealed record LateRun(CliRun Run, List<(string Name, string Content)> Notes, Written? Made, Written? Late);

    static readonly Lazy<LateRun> Shared = new(MakeShared, LazyThreadSafetyMode.ExecutionAndPublication);

    static LateRun MakeShared()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            var trace = Directory.CreateDirectory(Path.Combine(root.FullName, "trace")).FullName;
            var late = Path.Combine(Directory.CreateDirectory(Path.Combine(root.FullName, "work")).FullName, "late.txt");
            var tests = DiskRepo(root.FullName, $$"""
                    static bool done;

                    static bool drawn;

                    static void Tell(string what, string content) => StubNote.Leave(@"{{trace}}",
                        what + (AppContext.BaseDirectory.Contains("proofmark-stub", StringComparison.Ordinal) ? "_copy_" : "_build_") + Calc.Add(1, 1).ToString(CultureInfo.InvariantCulture)
                            + "_" + Guid.NewGuid().ToString("N"), content);

                    /// 바꾸지 않은 제품에서는 자기 프로세스 ID만 남긴다. 틀린 코드에서는 처음에 쪽지를 남기고 기다린 뒤 거기에 쓴다: 바깥의 테스트는 late.txt가 있을 때에만 그 쪽지를 받는다.
                    [TestMethod, Proposition(Id = "{{RewritesLateFile}}")]
                    public void RewritesLateFile() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var right = Calc.Add(1, 1) == 2;
                        if (!done)
                        {
                            done = true;
                            if (right) Tell("implementation", Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
                            else Tell("rewriting", "");
                        }

                        if (!right) File.WriteAllText(@"{{late}}", "written by a stub run");
                        Assert.AreEqual(a + 1, Calc.Add(a, 1));
                    });

                    [TestMethod, Proposition(Id = "{{Explored}}")]
                    public void Explored() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var wide = d.Draw(Gen.Int(-1_000_000_000, 1_000_000_000));
                        if (!drawn)
                        {
                            drawn = true;
                            Tell("draws", a.ToString(CultureInfo.InvariantCulture) + "|" + wide.ToString(CultureInfo.InvariantCulture));
                        }

                        Assert.AreEqual(a + 1, Calc.Add(a, 1));
                    }, new PropertyOptions { Explore = true });

                """);
            Write(root.FullName, "tests/Disk.Tests/StubNote.cs", StubNotes.AppSource);

            using var stop = new CancellationTokenSource();
            var implementation = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var making = Task.Run(() => MakeAfterTheImplementation(implementation.Task, late, stop.Token));
            List<(string Name, string Content)> notes = [];
            CliRun run;
            using (var taking = new StubNotes(trace, (name, content) =>
                   {
                       if (name.StartsWith("implementation_build_", StringComparison.Ordinal)) implementation.TrySetResult(int.Parse(content, CultureInfo.InvariantCulture));
                       // 여기 온 stub 호스트는 사용자의 테스트가 끝난 뒤에 도므로 오래 기다리지 않는다. 그때까지 만들지 못했으면 이름을 달리 적어 전제가 알린다.
                       var early = name.StartsWith("rewriting_", StringComparison.Ordinal) && !(making.Wait(TimeSpan.FromSeconds(30)) && making.Result is not null);
                       notes.Add((early ? "early_" + name : name, content));
                   }))
            {
                run = RunCli("test", "--", "--project", tests);
                taking.Finish();
            }

            stop.Cancel();
            return new(run, notes, making.Result, File.Exists(late) ? Written.Of(late) : null);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>구현 실행의 property가 남긴 프로세스 ID를 받고, 그 프로세스가 끝난 뒤 <paramref name="late"/>를 만든다. 만들지 못했으면 null이다.</summary>
    static Written? MakeAfterTheImplementation(Task<int> implementation, string late, CancellationToken stop)
    {
        try
        {
            implementation.Wait(stop);
        }
        catch (OperationCanceledException)
        {
            return null;
        }

        try
        {
            using var host = System.Diagnostics.Process.GetProcessById(implementation.Result);
            host.WaitForExit(TimeSpan.FromMinutes(5));
        }
        catch (ArgumentException)
        {
            // 이미 끝났다.
        }

        File.WriteAllText(late, "made by another program");
        return Written.Of(late);
    }

    /// <summary>
    /// late.txt는 다른 프로그램의 것이다. stub 실행이 그 자리에 써도 그 파일은 내용도 고친 시각도 그대로다. 막지 않고 따로 받아 두므로, 거기에 쓰고 나서 답을 제대로 단언하는 property도 파일에 닿지 않는 두 property도 증명된다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void File_that_another_program_made_meanwhile_stays_as_it_is_when_a_stub_run_writes_there()
    {
        var (run, notes, made, late) = Shared.Value;
        var told = string.Join("\n", notes.Select(n => n.Name)) + "\n" + run.Stdout + run.Stderr;

        Assert.IsNotNull(made, "Precondition: the other program made late.txt after the implementation run ended.\n" + told);
        foreach (var answer in (string[])["0", "-1"])
            Assert.IsTrue(notes.Exists(n => n.Name.StartsWith($"rewriting_copy_{answer}_", StringComparison.Ordinal)), $"Precondition: the wrong code that answers {answer} went to write when late.txt was there.\n{told}");
        Assert.IsNotNull(late, "The file of the other program is still there.\n" + told);
        Assert.AreEqual(made, late, "Nobody but the other program wrote to its file.\n" + told);

        foreach (var id in (string[])[RewritesLateFile, Works, Explored])
        {
            Assert.AreEqual(Proven, run.Verdict(id), $"{id}\n{told}");
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), $"{id}\n{told}");
        }

        Assert.AreEqual(0, run.ExitCode, told);
    }

    /// <summary>탐색 모드에서도 stub의 호스트는 구현 실행의 시드를 쓴다: 첫 사례에서 뽑은 값이 모두 같다. 다르면 거부가 본문 때문인지 사례 때문인지 가를 수 없다.</summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Explore_mode_runs_on_stubs_use_the_seed_of_the_implementation_run()
    {
        var (run, notes, _, _) = Shared.Value;
        var draws = notes.Where(n => n.Name.StartsWith("draws_", StringComparison.Ordinal)).Select(n => (Parts: n.Name.Split('_'), n.Content)).ToList();
        var told = string.Join("\n", draws.Select(d => $"{d.Parts[1]} {d.Parts[2]}: {d.Content}")) + "\n" + run.Stdout + run.Stderr;
        var first = draws.Where(d => d.Parts[1] == "build").Select(d => d.Content).ToList();

        Assert.HasCount(1, first, "Precondition: the implementation run told its first case once.\n" + told);
        CollectionAssert.IsSubsetOf(new[] { "0", "-1" }, draws.Where(d => d.Parts[1] == "copy").Select(d => d.Parts[2]).ToArray(), "Precondition: both stubs drew.\n" + told);
        foreach (var (parts, content) in draws)
            Assert.AreEqual(first[0], content, $"The run whose product answered {parts[2]} drew another first case.\n{told}");
    }
}
