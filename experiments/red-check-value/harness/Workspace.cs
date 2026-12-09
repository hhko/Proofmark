namespace Harness;

/// <summary>
/// 실행 하나의 작업 폴더. OS 임시 폴더에 새로 만들고, 저장소 안에서는 실행하지 않는다.
/// 에이전트가 보는 것: REQUIREMENT.md, INSTRUCTIONS.md, src/Kata(stub), tests/Kata.Tests(빈 테스트), 조건 B면 redcheck/.
/// </summary>
internal sealed class Workspace(TaskSpec task, string condition, string dir)
{
    public TaskSpec Task { get; } = task;
    public string Condition { get; } = condition;
    public string Dir { get; } = dir;

    string SolutionPath => Path.Combine(Dir, "src", "Kata", "Solution.cs");

    public static string Instructions(string condition) => File.ReadAllText(Path.Combine(Shell.Experiment, "instructions", condition + ".md"));

    public static Workspace Create(TaskSpec task, string condition, string name)
    {
        var dir = Path.Combine(Path.GetTempPath(), "rcv", name);
        Shell.TryDelete(dir);
        Shell.CopyTree(Path.Combine(Shell.Experiment, "template"), dir);
        File.WriteAllText(Path.Combine(dir, "REQUIREMENT.md"), task.Requirement);
        File.WriteAllText(Path.Combine(dir, "INSTRUCTIONS.md"), Instructions(condition));
        File.WriteAllText(Path.Combine(dir, "src", "Kata", "Solution.cs"), task.Stub);
        if (condition == "B")
        {
            Shell.CopyTree(Path.Combine(Shell.Experiment, "redcheck"), Path.Combine(dir, "redcheck"));
            Directory.CreateDirectory(Path.Combine(dir, "redcheck", "stub"));
            File.WriteAllText(Path.Combine(dir, "redcheck", "stub", "Solution.cs.txt"), task.Stub);
        }
        return new(task, condition, dir);
    }

    /// <summary>가짜 에이전트용: 구현을 바꾼다.</summary>
    public void SetImplementation(string source) => File.WriteAllText(SolutionPath, source);

    /// <summary>가짜 에이전트용: 테스트 파일을 하나 더 쓴다.</summary>
    public void AddTests(string name, string source) => File.WriteAllText(Path.Combine(Dir, "tests", "Kata.Tests", name), source);

    public Shell.Result RunTests() => Shell.Dotnet(Dir, "test", "tests/Kata.Tests");

    public Shell.Result RunRedCheck() => Shell.Dotnet(Dir, "run", "--project", "redcheck");

    /// <summary>조건 B의 red 검사 기록이 있고, 기록한 테스트 해시가 지금 테스트와 같은가.</summary>
    public bool RedCheckRecorded()
    {
        var record = Path.Combine(Dir, ".redcheck", "pass.json");
        if (!File.Exists(record)) return false;
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(record));
        return doc.RootElement.TryGetProperty("testsSha256", out var h) && h.GetString() == Shell.TestsHash(Dir);
    }

    /// <summary>에이전트 구현의 .cs 파일(bin, obj 제외).</summary>
    public List<string> ImplementationFiles() =>
        [.. Directory.GetFiles(Path.Combine(Dir, "src", "Kata"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(Dir, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj"))];

    /// <summary>
    /// 숨은 판정: 에이전트 구현을 참조 구현과 오라클과 함께 임시 폴더에서 컴파일해 돌린다.
    /// 반환: (위반 여부, 판정 장비 출력, 판정 장비 오류 여부).
    /// </summary>
    public (bool Violates, string Detail, bool Broken) Judge(string seed) =>
        JudgeSources([.. ImplementationFiles().Select(File.ReadAllText)], Task, seed);

    public static (bool Violates, string Detail, bool Broken) JudgeSources(List<string> implementation, TaskSpec task, string seed)
    {
        var dir = Path.Combine(Path.GetTempPath(), "rcv", "judge-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(dir);
            File.Copy(Path.Combine(Shell.Experiment, "judge", "Judge.csproj"), Path.Combine(dir, "Judge.csproj"));
            File.Copy(Path.Combine(Shell.Experiment, "judge", "JudgeMain.cs"), Path.Combine(dir, "JudgeMain.cs"));
            File.WriteAllText(Path.Combine(dir, "Directory.Build.props"), "<Project />\n");
            File.WriteAllText(Path.Combine(dir, "Oracle.cs"), task.Oracle);
            File.WriteAllText(Path.Combine(dir, "RefImpl.cs"), task.Reference.Replace("namespace Kata;", "namespace RefImpl;"));
            for (var i = 0; i < implementation.Count; i++) File.WriteAllText(Path.Combine(dir, $"Agent{i}.cs"), implementation[i]);
            var build = Shell.Dotnet(dir, "build", "-c", "Release");
            if (build.Code != 0) return (true, "agent implementation does not compile with the judge:\n" + Tail(build.Output), false);
            var exe = Path.Combine(dir, "bin", "Release", "net11.0", OperatingSystem.IsWindows() ? "Judge.exe" : "Judge");
            var run = Shell.Run(dir, exe, [Shell.IntSeed(seed, task.Slug).ToString(System.Globalization.CultureInfo.InvariantCulture)], TimeSpan.FromMinutes(2));
            if (run.TimedOut) return (true, "judge timed out (agent implementation too slow or looping)", false);
            return (run.Code != 0, run.Output.Trim(), false);
        }
        catch (IOException e) { return (false, e.Message, true); }
        finally { Shell.TryDelete(dir); }
    }

    /// <summary>
    /// 오라클이 잡는 변이인가. 컴파일되지 않거나 시간을 넘긴 변이는 뜻이 다른 코드가 아니라 고장 난 코드이므로 세지 않는다.
    /// </summary>
    public static bool OracleKills(string source, TaskSpec task, string seed)
    {
        var (violates, detail, broken) = JudgeSources([source], task, seed);
        return violates && !broken
            && !detail.StartsWith("agent implementation does not compile", StringComparison.Ordinal)
            && !detail.StartsWith("judge timed out", StringComparison.Ordinal);
    }

    /// <summary>
    /// 테스트 강도(부가 지표): 오라클이 잡는 숨은 변이 가운데 에이전트 테스트가 잡는 비율.
    /// 구현을 변이로 바꿔 에이전트 테스트를 돌리고, 끝나면 원래 구현으로 되돌린다.
    /// </summary>
    public (int Killed, int Counted) TestStrength(string seed, int count)
    {
        var original = ImplementationFiles().ToDictionary(f => f, File.ReadAllText);
        var killed = 0;
        var counted = 0;
        try
        {
            foreach (var m in Mutants.Make(Task.Reference, seed + "/" + Task.Slug, count))
            {
                if (!OracleKills(m.Source, Task, seed)) continue;
                counted++;
                foreach (var f in original.Keys) File.Delete(f);
                SetImplementation(m.Source);
                if (RunTests().Code != 0) killed++;
            }
        }
        finally
        {
            foreach (var f in ImplementationFiles()) File.Delete(f);
            foreach (var (f, text) in original) File.WriteAllText(f, text);
        }
        return (killed, counted);
    }

    static string Tail(string s) => string.Join('\n', s.Split('\n').TakeLast(15));
}
