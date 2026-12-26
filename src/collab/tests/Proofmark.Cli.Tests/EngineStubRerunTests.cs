using System.Globalization;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226: stub 실행이 구현 실행과 같은 사례를 돌고, 한 property가 막혀도 관계없는 property의 증명이 남는다. 앱 하나(DiskRepo)를 <c>proofmark test</c>로 한 번 돌린 결과를 나눠 본다.
/// property는 셋이다.
/// <list type="bullet">
/// <item>RewritesLateFile: 구현 실행이 끝난 뒤 다른 프로그램(이 테스트 프로세스)이 고정 경로에 만든 late.txt를 stub 실행이 덮어쓰려 한다. 구현과 견주는 실행은 건드리지 않는다.</item>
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

    /// <summary>앱을 한 번 돌린 결과. Late는 명령이 끝난 뒤의 late.txt의 내용이고, 다른 프로그램이 만들지 못했으면 null이다.</summary>
    sealed record LateRun(CliRun Run, List<(string Name, string Content)> Notes, string? Late);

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

                    /// 구현 실행은 자기 프로세스 ID만 남긴다. stub 실행은 late.txt가 생길 때까지(최대 60초) 기다렸다가 덮어쓴다.
                    [TestMethod, Proposition(Id = "{{RewritesLateFile}}")]
                    public void RewritesLateFile() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        if (!done)
                        {
                            done = true;
                            if (Calc.Add(1, 1) == 2) Tell("implementation", Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
                            else
                            {
                                const string late = @"{{late}}";
                                for (var i = 0; i < 600 && !File.Exists(late); i++) Thread.Sleep(100);
                                File.WriteAllText(late, "written by a stub run");
                            }
                        }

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
                       notes.Add((name, content));
                       if (name.StartsWith("implementation_build_", StringComparison.Ordinal)) implementation.TrySetResult(int.Parse(content, CultureInfo.InvariantCulture));
                   }))
            {
                run = RunCli("test", "--", "--project", tests);
                taking.Finish();
            }

            stop.Cancel();
            return new(run, notes, making.Result ? File.ReadAllText(late) : null);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>구현 실행의 property가 남긴 프로세스 ID를 받고, 그 프로세스가 끝난 뒤 <paramref name="late"/>를 만든다. 만들었으면 true.</summary>
    static bool MakeAfterTheImplementation(Task<int> implementation, string late, CancellationToken stop)
    {
        try
        {
            implementation.Wait(stop);
        }
        catch (OperationCanceledException)
        {
            return false;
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
        return true;
    }

    /// <summary>
    /// late.txt는 이번 명령의 구현 실행이 만든 것이 아니므로 stub 실행이 바꾸지 못하고, 그 property는 두 stub에서 막힌다. 파일에 닿지 않는 두 property는 그대로 증명된다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Blocked_file_of_another_program_does_not_take_the_proof_of_the_others()
    {
        var (run, _, late) = Shared.Value;
        var output = run.Stdout + run.Stderr;

        Assert.IsNotNull(late, "Precondition: the other program made late.txt after the implementation run ended.\n" + output);
        Assert.AreEqual("made by another program", late, output);
        Assert.AreEqual(NotProven, run.Verdict(RewritesLateFile), output);
        var items = run.Entry(RewritesLateFile).GetProperty("notRejected").EnumerateArray().ToList();
        Assert.HasCount(2, items, output);
        foreach (var item in items)
        {
            Assert.AreEqual("blocked", item.GetProperty("reason").GetString(), output);
            Assert.Contains("late.txt", item.GetProperty("attempt").GetString()!, output);
        }

        foreach (var id in (string[])[Works, Explored])
        {
            Assert.AreEqual(Proven, run.Verdict(id), $"{id} does not touch late.txt.\n{output}");
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), $"{id}\n{output}");
        }

        Assert.AreEqual(2, run.ExitCode, output);
    }

    /// <summary>탐색 모드에서도 견주는 실행과 stub 실행은 구현 실행의 시드를 쓴다: 첫 사례에서 뽑은 값이 모두 같다. 다르면 거부가 본문 때문인지 사례 때문인지 가를 수 없다.</summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Explore_mode_runs_on_stubs_use_the_seed_of_the_implementation_run()
    {
        var (run, notes, _) = Shared.Value;
        var draws = notes.Where(n => n.Name.StartsWith("draws_", StringComparison.Ordinal)).Select(n => (Parts: n.Name.Split('_'), n.Content)).ToList();
        var told = string.Join("\n", draws.Select(d => $"{d.Parts[1]} {d.Parts[2]}: {d.Content}")) + "\n" + run.Stdout + run.Stderr;
        var first = draws.Where(d => d.Parts[1] == "build").Select(d => d.Content).ToList();

        Assert.HasCount(1, first, "Precondition: the implementation run told its first case once.\n" + told);
        CollectionAssert.IsSubsetOf(new[] { "2", "0", "-1" }, draws.Where(d => d.Parts[1] == "copy").Select(d => d.Parts[2]).ToArray(), "Precondition: the original and both stubs drew.\n" + told);
        foreach (var (parts, content) in draws)
            Assert.AreEqual(first[0], content, $"The run whose product answered {parts[2]} drew another first case.\n{told}");
    }
}
