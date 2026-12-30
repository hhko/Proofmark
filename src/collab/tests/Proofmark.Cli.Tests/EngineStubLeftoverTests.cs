using System.Diagnostics;
using System.Globalization;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 도구가 임시 폴더에 만든 것(<c>pm-*</c>, <c>proofmark-*</c>)은 명령이 끝나면 남지 않는다. 도중에 죽은 명령이 남긴 것은 다음 명령이 치운다(#275). 앱 옆에는 다음 명령이 다시 쓸 사본만 남는다(Q540).
/// 앱 하나(Tidy)를 한 번 빌드하고 명령을 차례로 부른다: 끝까지 간 것, 사용자의 테스트가 도는 동안 죽인 것, stub이 도는 동안 죽인 것, 그것이 남긴 파일을 누가 쥐고 있는 동안의 것,
/// 놓은 뒤에 함께 부른 둘. 명령마다 무엇이 남았는지 적어 두고 테스트마다 나눠 본다.
/// 도구의 임시 폴더는 따로 준다. 끝까지 가는 명령은 이 프로세스 안에서 다시 빌드하지 않고 부르고, 죽일 명령은 프로세스로 띄운다. 죽일 때는 제가 띄운 것과 그 자식만 죽인다. 함께 쓰는
/// 빌드 서버가 그 자식이 되지 않게 끈다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubLeftoverTests
{
    static DirectoryInfo root = null!;
    static DirectoryInfo temporary = null!;
    static Ran whole = null!;
    static Ran killedInTests = null!;
    static Ran killedInStubs = null!;

    /// <summary>stub이 도는 동안 죽은 명령이 남긴 폴더와 앱 옆의 사본마다 파일 하나. <see cref="whileHeld"/>가 도는 동안 이 테스트가 쥔다. 그 앞에 죽은 명령의 것은 쥐지 않는다.</summary>
    static string[] held = [];
    static Ran whileHeld = null!;
    static Ran[] together = [];

    /// <summary>함께 부른 두 명령의 앱이 쪽지를 남긴 차례와, 그 가운데 같은 폴더의 앞선 앱이 아직 살아 있던 것. <see cref="met"/>는 두 명령의 첫 stub 실행이 서로를 만났는가다.</summary>
    static readonly List<string> order = [];
    static readonly List<string> shared = [];
    static bool met;

    /// <summary>명령 하나. During은 앱이 도는 동안 있던 도구의 폴더와 파일, Left는 명령이 끝난 뒤에 남은 것, Places는 앱이 돈 폴더다.</summary>
    sealed record Ran(CliRun Cli, IReadOnlyCollection<string> During, IReadOnlyList<string> Left, IReadOnlyList<string> Places, TimeSpan Took)
    {
        /// <summary>남은 폴더마다 그 안에 있던 것 몇 개. 뒤의 명령이 치우기 전에 적어 둔다.</summary>
        readonly string[] inside = [.. Left.Select(path => path + (Directory.Exists(path) ? ": " + string.Join(", ", Directory.EnumerateFileSystemEntries(path, "*", SearchOption.AllDirectories).Take(8).Select(entry => Path.GetRelativePath(path, entry))) : ""))];

        public override string ToString() => $"exit {Cli.ExitCode}, left:\n{string.Join("\n", inside)}\n{Cli.Stdout}\n{Cli.Stderr}";
    }

    /// <summary>준비의 한도. 이 컴퓨터에서 길어야 1분 43초였다. 그 세 배를 조금 못 미치는 5분은 가설이다.</summary>
    static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    /// <summary>준비가 스스로 멈춘 적이 있다: Linux에서 죽은 앱이 남긴 이름 있는 파이프를 열어 CI가 세 번 30분을 다 썼다. 그래서 정말로 끊는 한도를 둔다(<see cref="Within"/>).</summary>
    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Run_the_commands_one_after_another(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Within(Limit, RunTheCommands);
    }

    static void RunTheCommands()
    {
        // 앱이 알리는 폴더와 견주므로 링크를 푼 경로로 쓴다. macOS의 임시 폴더는 링크다.
        root = new(CliPackageTests.RealPath(Directory.CreateTempSubdirectory("proofmark-tidy-").FullName));
        // macOS의 임시 폴더는 길어서, 그 아래에 하나 더 만들면 이름 있는 파이프의 경로가 한도(104자)를 넘는다.
        temporary = OperatingSystem.IsMacOS() ? Directory.CreateDirectory("/tmp/" + Path.GetRandomFileName()) : Directory.CreateTempSubdirectory("tidy-");
        StubApps.Solution(root.FullName, "Tidy.slnx", ["Tidy"]);
        Create(root.FullName);
        using var notes = new StubNotes(StubApps.Telling(root.FullName));
        var (exit, stdout, stderr) = Harness.Process("dotnet", ["build", Path.Combine(root.FullName, "Tidy.slnx")], workingDirectory: root.FullName);
        Assert.AreEqual(0, exit, System.Text.Encoding.UTF8.GetString(stdout) + stderr);

        whole = Watched("whole", _ => Here("whole"));
        killedInTests = Watched("killed-in-tests", killing => Apart("killed-in-tests", killing), killAt: "build");
        killedInStubs = Watched("killed-in-stubs", killing => Apart("killed-in-stubs", killing), killAt: "copy");
        // 읽기로 연 파일은 Windows에서는 닫을 때까지 지워지지 않는다. Unix에서 죽은 앱은 이름 있는 파이프와 소켓도 남긴다. 파이프를 열면 상대가 올 때까지 멈추므로, 내용이 있는 보통 파일만 연다.
        held = [.. killedInStubs.Left.Except(LeftInTests).Where(Directory.Exists).Select(folder => new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).FirstOrDefault(file => file.Length > 0)?.FullName).OfType<string>()];
        var holding = held.Select(file => new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)).ToList();
        try
        {
            whileHeld = Watched("while-held", _ => Here("while-held"));
        }
        finally
        {
            foreach (var file in holding) file.Dispose();
        }

        together = Together();
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        if (temporary is not null) Delete(temporary);
        if (root is not null) Delete(root);
    }

    static IEnumerable<string> LeftInTests => killedInTests.Left.Except(whole.Left);

    static IEnumerable<string> LeftInStubs => killedInStubs.Left.Except(LeftInTests).Except(whole.Left);

    static string Output => Path.Combine(root.FullName, "tests", "Tidy.Tests", "bin", "Debug", "net11.0");

    /// <summary>지금 있는 도구의 폴더와 파일. 앱의 출력 폴더 옆에는 다른 것이 없어야 한다.</summary>
    static List<string> Tools() =>
    [
        .. Directory.EnumerateFileSystemEntries(temporary.FullName).Where(p => Path.GetFileName(p) is var name && (name.StartsWith("pm-", StringComparison.Ordinal) || name.StartsWith("proofmark-", StringComparison.Ordinal))),
        .. Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(Output)!).Where(p => p != Output),
    ];

    /// <summary>
    /// 명령을 하나 부르고, 앱이 쪽지를 남기고 기다리는 동안과 명령이 끝난 뒤에 도구의 폴더를 적는다. <paramref name="killAt"/>이 있으면, 그 자리(build나 copy)에서 도는 앱이 처음 기다리는
    /// 동안 명령과 그 자식을 모두 죽인다. 죽은 앱이 파일을 놓을 때까지 기다린 뒤에 돌려준다.
    /// </summary>
    static Ran Watched(string name, Func<Action<int>, CliRun> run, string? killAt = null)
    {
        var command = 0;
        HashSet<string> during = [];
        List<string> places = [];
        List<int> apps = [];
        var clock = Stopwatch.StartNew();
        using var started = new ManualResetEventSlim(initialState: killAt is null);
        CliRun cli;
        using (var notes = new StubNotes(Path.Combine(root.FullName, name), (note, place) =>
        {
            started.Wait();
            places.Add(place);
            during.UnionWith(Tools());
            apps.Add(int.Parse(note.Split('_')[1], CultureInfo.InvariantCulture));
            if (note.Split('_')[0] != killAt) return;
            using var process = System.Diagnostics.Process.GetProcessById(command);
            process.Kill(entireProcessTree: true);
        }))
        {
            cli = run(id =>
            {
                command = id;
                started.Set();
            });
            _ = notes.Finish();
        }

        foreach (var id in apps) WaitForEnd(id);
        return new(cli, during, Tools(), places, clock.Elapsed);
    }

    static void WaitForEnd(int id)
    {
        try
        {
            using var app = System.Diagnostics.Process.GetProcessById(id);
            Assert.IsTrue(app.WaitForExit(TimeSpan.FromMinutes(1)), $"Process {id} did not end.");
        }
        catch (ArgumentException)
        {
            // 이미 없다.
        }
    }

    /// <summary>
    /// 같은 프로젝트에 두 명령을 함께 부른다. 둘째는 첫째의 빌드가 끝난 뒤(사용자의 테스트가 돌 때) 부르고, 두 쪽의 첫 stub 실행은 서로를 기다린다. 그래서 두 명령의 stub 실행이 정말 겹친다.
    /// 한 명령이 놓은 사본을 다른 명령이 뒤에 이어 쓰는 것은 맞는 일이다(Q540). 그래서 폴더의 이름이 아니라, 새 앱이 도는 폴더에 앞의 앱이 아직 살아 있는지를 본다.
    /// </summary>
    static Ran[] Together()
    {
        using var built = new ManualResetEventSlim();
        using var both = new Barrier(2);
        List<string>[] places = [[], []];
        HashSet<string> during = [];
        Dictionary<string, ProcessOrder> users = [with(StringComparer.Ordinal)];
        var clock = Stopwatch.StartNew();
        using var ofApart = new StubNotes(Path.Combine(root.FullName, "apart"), (note, place) => Take(0, note, place));
        using var ofHere = new StubNotes(Path.Combine(root.FullName, "here"), (note, place) => Take(1, note, place));
        var apart = Task.Factory.StartNew(() => Apart("apart", _ => { }), TaskCreationOptions.LongRunning);
        Assert.IsTrue(built.Wait(TimeSpan.FromMinutes(5)), "Precondition: the first command builds and runs the tests.");
        CliRun[] runs = [null!, Here("here")];
        runs[0] = apart.GetAwaiter().GetResult();
        _ = ofApart.Finish();
        _ = ofHere.Finish();
        foreach (var one in users.Values) one.Dispose();
        var left = Tools();
        return [.. runs.Select((run, i) => new Ran(run, during, left, places[i], clock.Elapsed))];

        void Take(int which, string note, string place)
        {
            lock (during)
            {
                during.UnionWith(Tools());
                order.Add(string.Create(CultureInfo.InvariantCulture, $"{clock.Elapsed.TotalSeconds:0.00} s: {note} of command {which} in {Path.GetFileName(place)}"));
                if (place != Output && User(place).StillRunning(int.Parse(note.Split('_')[1], CultureInfo.InvariantCulture)) is { Count: > 0 } running)
                    shared.Add($"{note} of command {which} started in {place} beside an earlier process: {string.Join(", ", running)}");
            }

            if (note.StartsWith("build_", StringComparison.Ordinal)) built.Set();
            else if (!places[which].Exists(p => p != Output) && both.SignalAndWait(TimeSpan.FromSeconds(50))) met = true;
            places[which].Add(place);
        }

        ProcessOrder User(string place) => users.TryGetValue(place, out var known) ? known : users[place] = new();
    }

    /// <summary>도구의 임시 폴더와, 앱이 쪽지를 남길 폴더.</summary>
    static Dictionary<string, string?> Around(string name) => new()
    {
        ["TMPDIR"] = temporary.FullName, ["TMP"] = temporary.FullName, ["TEMP"] = temporary.FullName, ["TIDY_NOTES"] = Path.Combine(root.FullName, name),
    };

    /// <summary>이 프로세스 안에서, 다시 빌드하지 않고 부른 명령.</summary>
    static CliRun Here(string name) => TestBuilt(root.FullName, Around(name), "--", "--solution", Path.Combine(root.FullName, "Tidy.slnx"));

    /// <summary>프로세스로 띄운 명령. 다시 빌드한다. 띄우자마자 그 번호를 알린다.</summary>
    static CliRun Apart(string name, Action<int> started)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = root.FullName };
        foreach (var arg in (string[])["exec", Path.Combine(AppContext.BaseDirectory, "Proofmark.Cli.dll"), "test", "--", "--solution", Path.Combine(root.FullName, "Tidy.slnx")]) start.ArgumentList.Add(arg);
        foreach (var variable in (string[])[SessionVariable, ResultsVariable]) start.Environment.Remove(variable);
        foreach (var (variable, value) in Around(name)) start.Environment[variable] = value;
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        start.Environment["UseSharedCompilation"] = "false";
        using var process = System.Diagnostics.Process.Start(start)!;
        started(process.Id);
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        var limit = ChildTime;
        if (!process.WaitForExit(limit))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"The command {name} did not end within {limit}."));
        }

        return new(process.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
    }

    static void AssertJudged(Ran ran)
    {
        Assert.AreEqual(Proven, ran.Cli.Verdict("Tidy.Right"), ran.ToString());
        Assert.AreEqual(NotProven, ran.Cli.Verdict("Tidy.Weak"), ran.ToString());
        Assert.IsTrue(ran.During.Any(path => path.StartsWith(temporary.FullName, StringComparison.Ordinal)), $"Precondition: the tool uses the temporary folder of this test.\n{ran}");
    }

    /// <summary>
    /// 끝까지 간 명령은 임시 폴더에 아무것도 남기지 않는다. 앱 옆에는 다음 명령이 다시 쓸 사본만 남고(Q540), 그 사본은 늘지 않는다: 도중에 죽은 명령, 그 뒤의 명령, 함께 부른 둘이 모두 끝나도 처음과 같다.
    /// </summary>
    [TestMethod]
    public void Command_leaves_only_the_copies_that_the_next_one_uses()
    {
        AssertJudged(whole);
        Assert.IsEmpty(whole.Left.Where(IsTemporary).ToArray(), whole.ToString());
        Assert.IsEmpty(together[0].Left.Where(path => !IsTemporary(path)).Except(whole.Left).ToArray(), $"{whole}\n{together[0]}");

        static bool IsTemporary(string path) => path.StartsWith(temporary.FullName, StringComparison.Ordinal);
    }

    /// <summary>사용자의 테스트가 도는 동안 죽은 명령이 남긴 것은 뒤의 명령이 치운다.</summary>
    [TestMethod]
    public void What_a_command_killed_in_the_tests_of_the_user_left_is_cleaned_up_later()
    {
        Assert.IsNotEmpty(killedInTests.Places, $"Precondition: the command was killed while the app ran.\n{killedInTests}");
        AssertJudged(whileHeld);
        Assert.IsEmpty(whileHeld.Left.Intersect(LeftInTests).ToArray(), whileHeld.ToString());
    }

    /// <summary>
    /// stub이 도는 동안 죽은 명령이 남긴 것도 뒤의 명령이 치운다. 그 파일을 누가 쥐고 있으면 Windows에서는 지우지 못한다. 그동안의 명령도 제대로 판정하고, 놓은 뒤의 명령이 치운다: 일부만 지우다
    /// 임자를 알 수 없게 된 폴더가 끝내 남지 않는다.
    /// </summary>
    [TestMethod]
    public void What_a_command_killed_in_a_stub_run_left_is_cleaned_up_once_nobody_holds_it()
    {
        Assert.IsTrue(killedInStubs.Places.Any(place => place != Output), $"Precondition: the command was killed while a stub ran.\n{killedInStubs}");
        Assert.IsNotEmpty(held, $"Precondition: a file that it left was held.\n{killedInStubs}");
        AssertJudged(whileHeld);
        Assert.IsEmpty(together[0].Left.Intersect(LeftInStubs).ToArray(), together[0].ToString());
    }

    /// <summary>같은 프로젝트에 함께 부른 두 명령은 한 사본을 함께 쓰지 않고, 둘 다 맞게 판정하고, 아무것도 남기지 않는다.</summary>
    [TestMethod]
    public void Two_commands_at_once_judge_alike_and_leave_nothing_behind()
    {
        foreach (var ran in together) AssertJudged(ran);
        Assert.IsTrue(met, $"Precondition: a stub run of each command waited for the other.\n{string.Join("\n", order)}");
        Assert.IsEmpty(shared, $"Two stub runs were in the same folder at once:\n{string.Join("\n", shared)}\nAll of them:\n{string.Join("\n", order)}");
        Assert.IsEmpty(together[0].Left.Except(whileHeld.Left).ToArray(), together[0].ToString());
    }

    // ---- 앱 ----

    static void Create(string root)
    {
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }
            """);
        Write(root, "tests/Tidy.Tests/Tidy.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions));
        Write(root, "tests/Tidy.Tests/Tests.cs", """
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace TidyTests;

            [TestClass]
            public sealed class Tests
            {
                /// 어디서 도는지 이 명령의 쪽지 폴더에 알리고, 받아 갈 때까지 기다린다.
                [AssemblyInitialize]
                public static void Start(TestContext context) =>
                    StubNote.Leave(Environment.GetEnvironmentVariable("TIDY_NOTES")!, $"{(Here.Copy ? "copy" : "build")}_{Environment.ProcessId}", AppContext.BaseDirectory.TrimEnd('/', '\\'));

                [TestMethod, Proposition(Id = "Tidy.Right")]
                public void Right() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Calc.Add(a, 1));
                }, new PropertyOptions { Examples = 5 });

                [TestMethod, Proposition(Id = "Tidy.Weak")]
                public void Weak() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    _ = Calc.Add(a, 1);
                    Assert.IsGreaterThan(0, a);
                }, new PropertyOptions { Examples = 5 });
            }
            """);
    }
}
