using System.Diagnostics;
using System.Text;
using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 틀린 코드를 돌린 뒤의 자리(Q669): 사용자의 출력 폴더와 결과 폴더는 그대로이고, 띄운 프로세스와 임시 파일은 남지 않는다. 취소하거나 이 명령이 죽어도 같다. 결과를 읽지 못하면 실패로 알린다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>임시 파일은 받은 폴더 아래에만 둔다. 취소되면 <see cref="OperationCanceledException"/>을, 읽지 못하면 <see cref="FreshRunException"/>을 던지고, 던지기 전에 치운다.</item>
/// <item>이 명령이 갑자기 죽으면 앱의 프로세스는 <see cref="Orphans"/> 안에 스스로 끝난다. 임시 파일은 그때 지우지 못했으면 같은 폴더를 쓰는 다음 판정이 지운다.</item>
/// <item>시작할 때 지우지 못한 버려진 폴더는, 판정이 끝날 때까지 놓였으면 그 판정이 지운다. 놓이지 않았으면 남기고 넘긴다.</item>
/// <item>앱이 표준 출력에 쓴 것은 이 명령의 표준 출력에 나오지 않는다. 거기에는 리포트 JSON만 있어야 한다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunCleanupTests
{
    const string Answer = "Assert.AreEqual(x + x, Numbers.Twice(x));";
    const string ChildVariable = "PROOFMARK_TEST_FRESH_RUN_CHILD";

    /// <summary>앱이 표준 출력에 쓰는 말.</summary>
    const string Said = "said-by-the-app";

    /// <summary>부모가 죽은 뒤 앱의 프로세스가 스스로 끝나기를 기다리는 한도. 값은 가설이다.</summary>
    static readonly TimeSpan Orphans = TimeSpan.FromMinutes(1);

    /// <summary>앱의 프로세스가 틀린 코드에 닿기를 기다리는 한도. 값은 가설이다.</summary>
    static readonly TimeSpan Meeting = TimeSpan.FromMinutes(3);

    static readonly Dictionary<string, string> Endless = new(StringComparer.Ordinal)
    {
        ["loop"] = Check($"if {Wrong} {{ Notes.Write(\"wrong\"); while (true) {{ }} }} {Answer}"),
        ["loop that swallows everything"] = Check($"while {Wrong} {{ try {{ Notes.Write(\"wrong\"); System.Threading.Thread.Sleep(10); }} catch (Exception) {{ }} }} {Answer}"),
        ["await"] = Check($"if {Wrong} {{ Notes.Write(\"wrong\"); await new TaskCompletionSource().Task; }} {Answer}"),
    };

    static FreshApp Quick() => Of(("a answer", Check($"Console.WriteLine(\"{Said}\"); {Answer}")), ("b weak", Check("_ = Numbers.Twice(x);")), ("c answer", Check(Answer)));

    static void AssertQuick(IReadOnlyList<FreshVerdict> verdicts)
    {
        Assert.HasCount(3, verdicts, Shown(verdicts));
        AssertVerdict(verdicts, "a answer", Expected.Rejected);
        AssertVerdict(verdicts, "b weak", Expected.Both(Unrejected.Passed));
        AssertVerdict(verdicts, "c answer", Expected.Rejected);
    }

    [TestMethod]
    public void The_build_output_stays_as_it_was()
    {
        using var app = Quick();
        var before = app.Output();
        AssertQuick(app.Judge());
        Assert.AreEqual(before, app.Output());
        app.AssertNothingLeft();
    }

    /// <summary>출력 폴더에 쓸 수 없어도 된다. 다른 프로그램이 제품을 열어 두었거나 읽기 전용인 곳이다.</summary>
    [TestMethod]
    public void A_read_only_build_output_is_enough()
    {
        using var app = Quick();
        foreach (var file in Directory.EnumerateFiles(app.Folder)) File.SetAttributes(file, FileAttributes.ReadOnly);
        try
        {
            AssertQuick(app.Judge());
            app.AssertNothingLeft();
        }
        finally
        {
            foreach (var file in Directory.EnumerateFiles(app.Folder)) File.SetAttributes(file, FileAttributes.Normal);
        }
    }

    [TestMethod]
    public void A_folder_with_spaces_and_other_letters_works()
    {
        using var app = new FreshApp(TestFramework.MSTest, CodeOf(("a answer", Check(Answer))), name: "내 앱 #1 %41 'é' (x)");
        AssertVerdict(app.Judge(), "a answer", Expected.Rejected);
        app.AssertNothingLeft();
    }

    /// <summary>proofmark test가 연 세션의 결과 폴더. 틀린 코드의 실패가 거기에 적히면 맞는 구현이 실패로 보고된다.</summary>
    [TestMethod]
    public void Wrong_code_writes_nothing_to_the_results_of_the_session()
    {
        using var app = Quick();
        var results = Harness.NewDirectory();
        try
        {
            Harness.WithVariable(Harness.ResultsVariable, results.FullName, () => Harness.WithVariable(Harness.SessionVariable, "fresh runs", () => AssertQuick(app.Judge())));
            Assert.IsEmpty(Directory.GetFileSystemEntries(results.FullName));
        }
        finally
        {
            Harness.Delete(results);
        }
    }

    /// <summary>솔루션의 두 프로젝트를 함께 판정할 수 있다. 서로의 임시 파일을 버려진 것으로 보고 지우지 않는다.</summary>
    [TestMethod]
    public void Two_judgments_at_once_do_not_disturb_each_other()
    {
        using var app = Quick();
        var both = Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => app.Judge()))).GetAwaiter().GetResult();
        foreach (var verdicts in both) AssertQuick(verdicts);
        app.AssertNothingLeft();
    }

    // ---- 앞의 판정이 남긴 폴더 ----

    /// <summary>앞의 판정이 죽으며 남긴 폴더. 이름은 판정이 짓는 꼴이고, 옆에 표지가 없다.</summary>
    static string Abandoned(FreshApp app)
    {
        var folder = Directory.CreateDirectory(Path.Combine(app.Temporary, "proofmark-fresh-0123456789abcdef")).FullName;
        File.WriteAllText(Path.Combine(folder, "file"), "");
        return folder;
    }

    /// <summary>앱이 틀린 코드를 돌리며 기다리는 동안 일을 하나 하고 보낸다. 앱이 도는 때면 시작할 때의 치우기는 이미 끝났다.</summary>
    static IReadOnlyList<FreshVerdict> JudgeWhile(FreshApp app, Action during)
    {
        var judging = Task.Run(() => app.Judge());
        try
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => judging.IsCompleted || app.Noted.Contains("waiting"), Meeting), "The app never started.");
            Assert.IsFalse(judging.IsCompleted, "Precondition: the judgment waits for the app.");
            during();
        }
        finally
        {
            app.Release();
        }

        return judging.GetAwaiter().GetResult();
    }

    static FreshApp Waiting() => Of(("a answer", Check($"Notes.Wait(); {Answer}")));

    /// <summary>막 끝난 프로세스의 파일은 Windows가 잠시 잡고 있을 수 있다. 다른 OS에서는 열린 파일도 지워진다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void A_leftover_that_is_released_during_the_judgment_is_cleared()
    {
        using var app = Waiting();
        using var held = new FileStream(Path.Combine(Abandoned(app), "file"), FileMode.Open, FileAccess.Read, FileShare.None);
        AssertVerdict(JudgeWhile(app, held.Dispose), "a answer", Expected.Rejected);
        app.AssertNothingLeft();
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void A_leftover_that_is_never_released_does_not_change_the_judgment()
    {
        using var app = Waiting();
        var folder = Abandoned(app);
        using (new FileStream(Path.Combine(folder, "file"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            AssertVerdict(JudgeWhile(app, static () => { }), "a answer", Expected.Rejected);
            Assert.AreEqual(folder, Assert.ContainsSingle(Directory.GetFileSystemEntries(app.Temporary)));
        }
    }

    /// <summary>같은 곳을 쓰는 다른 판정이 이 판정보다 먼저 시작했든 도중에 시작했든, 도는 동안에는 그 폴더를 지우지 않는다.</summary>
    [TestMethod]
    public void The_folder_of_another_running_judgment_is_not_cleared()
    {
        using var app = Waiting();
        using var earlier = new FreshFolder(app.Temporary);
        FreshFolder? later = null;
        try
        {
            File.WriteAllText(Path.Combine(earlier.Path, "file"), "");
            AssertVerdict(JudgeWhile(app, () =>
            {
                later = new(app.Temporary);
                File.WriteAllText(Path.Combine(later.Path, "file"), "");
            }), "a answer", Expected.Rejected);
            Assert.IsTrue(File.Exists(Path.Combine(earlier.Path, "file")), "The folder of a judgment that started earlier is gone.");
            Assert.IsTrue(File.Exists(Path.Combine(later!.Path, "file")), "The folder of a judgment that started later is gone.");
        }
        finally
        {
            later?.Dispose();
        }
    }

    // ---- 취소와 중단 ----

    [TestMethod]
    public void A_cancelled_judgment_never_starts_the_app()
    {
        using var app = Quick();
        AssertCancelled(() => FreshApp.Judge(app.With(), app.Temporary, new CancellationToken(canceled: true)));
        Assert.IsEmpty(app.Noted);
        app.AssertNothingLeft();
    }

    public static IEnumerable<string> EndlessNames => Endless.Keys;

    [TestMethod]
    [DynamicData(nameof(EndlessNames))]
    [CICondition(ConditionMode.Include, IgnoreMessage = OnlyInCiTests.Reason)]
    public void Cancelling_leaves_nothing_behind(string endless)
    {
        using var app = Of(("a answer", Check(Answer)), ("b endless", Endless[endless]));
        var output = app.Output();
        using var stop = new CancellationTokenSource();
        var judging = Task.Run(() => FreshApp.Judge(app.With(), app.Temporary, stop.Token));
        Assert.IsTrue(SpinWait.SpinUntil(() => judging.IsCompleted || app.Noted.Contains("wrong"), Meeting), "The app never met the wrong code.");
        stop.Cancel();
        AssertCancelled(() => judging.GetAwaiter().GetResult());
        app.AssertNothingLeft();
        Assert.AreEqual(output, app.Output());
    }

    static void AssertCancelled(Action judge)
    {
        try
        {
            judge();
        }
        catch (OperationCanceledException)
        {
            return;
        }

        Assert.Fail("It was cancelled, but it returned verdicts.");
    }

    /// <summary>명령이 치울 틈 없이 죽는다: 창을 닫거나, CI가 작업을 끊거나, 누가 프로세스를 끝낸다. 그 프로세스만 끝내고 자식은 건드리지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(EndlessNames))]
    [CICondition(ConditionMode.Include, IgnoreMessage = OnlyInCiTests.Reason)]
    public void A_killed_command_leaves_no_process_and_the_next_one_clears_its_files(string endless)
    {
        using var app = Of(("a answer", Check(Answer)), ("b endless", Endless[endless]));
        var output = app.Output();
        using var command = Child(app);
        var said = new StringBuilder();
        void Listen(object sender, DataReceivedEventArgs line)
        {
            lock (said) said.AppendLine(line.Data);
        }

        command.OutputDataReceived += Listen;
        command.ErrorDataReceived += Listen;
        command.Start();
        try
        {
            command.BeginOutputReadLine();
            command.BeginErrorReadLine();
            SpinWait.SpinUntil(() => command.HasExited || app.Noted.Contains("wrong"), Meeting);
            string before;
            lock (said) before = said.ToString();
            Assert.Contains("wrong", app.Noted, "Precondition: the app of the command met the wrong code.\n" + before);
        }
        finally
        {
            if (!command.HasExited) command.Kill(entireProcessTree: false);
            command.WaitForExit();
        }

        Assert.IsTrue(SpinWait.SpinUntil(() => app.Living().Count == 0, Orphans), "The processes of the app outlived the command.");
        AssertVerdict(app.Judge("a answer"), "a answer", Expected.Rejected);
        app.AssertNothingLeft();
        Assert.AreEqual(output, app.Output());
    }

    [TestMethod]
    public void What_the_app_prints_does_not_reach_the_output_of_the_command()
    {
        using var app = Quick();
        using var command = Child(app);
        var (exitCode, stdout, stderr) = Harness.Process(command.StartInfo.FileName, command.StartInfo.ArgumentList, new Dictionary<string, string?> { [ChildVariable] = app.Root });
        var text = Encoding.UTF8.GetString(stdout);
        Assert.AreEqual(0, exitCode, text + stderr);
        Assert.IsNotEmpty(app.Noted, "Precondition: the app ran.\n" + text + stderr);
        Assert.DoesNotContain(Said, text);
    }

    /// <summary>이 테스트 실행 파일로 띄우는 명령 하나: <see cref="Child_judges"/>만 돌린다.</summary>
    static Process Child(FreshApp app)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        foreach (var argument in (string[])["exec", typeof(FreshRunCleanupTests).Assembly.Location, "--filter", $"FullyQualifiedName={typeof(FreshRunCleanupTests).FullName}.{nameof(Child_judges)}",
            "--results-directory", Path.Combine(app.Root, "test-results")]) start.ArgumentList.Add(argument);
        start.Environment[ChildVariable] = app.Root;
        return new() { StartInfo = start };
    }

    /// <summary>위의 테스트가 띄운 프로세스에서만 하는 일. 여느 실행에서는 아무것도 하지 않는다.</summary>
    [TestMethod]
    public void Child_judges()
    {
        if (Environment.GetEnvironmentVariable(ChildVariable) is not { Length: > 0 } root) return;
        Assert.IsNotEmpty(FreshApp.Open(root).Judge());
    }

    // ---- 읽지 못한 결과 ----

    /// <summary>앱을 망가뜨리는 것들. 어느 것이든 한 property도 부르지 못한다.</summary>
    static readonly Dictionary<string, Func<FreshApp, ClosedApp>> Broken = new(StringComparer.Ordinal)
    {
        ["the app is not an assembly"] = Written("App.Tests.dll", "not an assembly"),
        ["the product is not an assembly"] = Written("Shop.dll", "not an assembly"),
        ["the engine is not an assembly"] = Written("Proofmark.dll", "not an assembly"),
        ["the app is gone"] = static app => { File.Delete(Path.Combine(app.Folder, "App.Tests.dll")); return app.With(); },
        ["the product is gone"] = static app => { File.Delete(Path.Combine(app.Folder, "Shop.dll")); return app.With(); },
        ["the settings are broken"] = Written("App.Tests.runtimeconfig.json", "{"),
        ["the version of .NET is not installed"] = Written("App.Tests.runtimeconfig.json", """{ "runtimeOptions": { "framework": { "name": "Microsoft.NETCore.App", "version": "99.0.0" } } }"""),
        ["the folder is gone"] = static app => app.With() with { Folder = app.Folder + "-gone" },
        ["a property is not in this build"] = static app => app.With() with { Properties = [app.With("a answer").Properties[0], app.With("c answer").Properties[0] with { Token = 0x06FFFFFF }] },
        ["the assembly of a property is not there"] = static app => app.With() with { Properties = [app.With("a answer").Properties[0], app.With("c answer").Properties[0] with { Assembly = "Other.Tests" }] },
    };

    static Func<FreshApp, ClosedApp> Written(string file, string text) => app =>
    {
        File.WriteAllText(Path.Combine(app.Folder, file), text);
        return app.With();
    };

    public static IEnumerable<string> BrokenNames => Broken.Keys;

    [TestMethod]
    [DynamicData(nameof(BrokenNames))]
    public void An_app_that_cannot_run_is_an_error_and_not_a_verdict(string how)
    {
        using var app = Quick();
        var broken = Broken[how](app);
        var error = Assert.ThrowsExactly<FreshRunException>(() => FreshApp.Judge(broken, app.Temporary));
        Assert.IsFalse(string.IsNullOrWhiteSpace(error.Message));
        app.AssertNothingLeft();
    }

    [TestMethod]
    public void A_temporary_folder_that_cannot_be_written_is_an_error()
    {
        using var app = Quick();
        var file = Path.Combine(app.Root, "file");
        File.WriteAllText(file, "");
        Assert.ThrowsExactly<FreshRunException>(() => FreshApp.Judge(app.With(), Path.Combine(file, "below")));
        app.AssertNothingLeft();
    }
}
