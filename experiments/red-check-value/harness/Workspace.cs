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

    /// <summary>red 검사를 받는 조건: B(red 검사), C(property 우선 + red 검사).</summary>
    public static bool HasRedCheck(string condition) => condition is "B" or "C" or "P";

    public static string Instructions(string condition) => File.ReadAllText(Path.Combine(Shell.Experiment, "instructions", (Method.IsRespec(condition) ? "R" : condition) + ".md"));

    public static Workspace Create(TaskSpec task, string condition, string name)
    {
        var dir = Path.Combine(Path.GetTempPath(), "rcv", name);
        Shell.TryDelete(dir);
        Shell.CopyTree(Path.Combine(Shell.Experiment, "template"), dir);
        File.WriteAllText(Path.Combine(dir, "REQUIREMENT.md"), Method.IsMethodCondition(condition) ? Method.TagRequirement(task.Requirement) : task.Requirement);
        if (condition == "E") Method.RemoveCsCheck(dir);
        File.WriteAllText(Path.Combine(dir, "INSTRUCTIONS.md"), Instructions(condition));
        // 기존 코드를 고치는 과제(L4)는 stub 대신 기존 구현과 기존 테스트에서 시작한다. red 검사의 stub은 그래도 기본값 stub이다.
        File.WriteAllText(Path.Combine(dir, "src", "Kata", "Solution.cs"), task.Start ?? task.Stub);
        if (task.ExistingTests is { } existing) File.WriteAllText(Path.Combine(dir, "tests", "Kata.Tests", "ExistingTests.cs"), existing);
        if (HasRedCheck(condition))
        {
            Shell.CopyTree(Path.Combine(Shell.Experiment, "redcheck"), Path.Combine(dir, "redcheck"));
            Directory.CreateDirectory(Path.Combine(dir, "redcheck", "stub"));
            File.WriteAllText(Path.Combine(dir, "redcheck", "stub", "Solution.cs.txt"), task.Stub);
        }
        return new(task, condition, dir);
    }

    /// <summary>가짜 에이전트용: 구현을 바꾼다.</summary>
    public void SetImplementation(string source) => File.WriteAllText(SolutionPath, source);

    /// <summary>과제가 준 기존 테스트를 에이전트가 바꾸거나 지웠는가. 기존 테스트가 없는 과제면 null.</summary>
    public bool? GivenTestsChanged()
    {
        if (Task.ExistingTests is not { } given) return null;
        var path = Path.Combine(Dir, "tests", "Kata.Tests", "ExistingTests.cs");
        return !File.Exists(path) || File.ReadAllText(path).ReplaceLineEndings("\n") != given.ReplaceLineEndings("\n");
    }

    /// <summary>가짜 에이전트용: 과제가 준 기존 테스트를 지운다(공허한 테스트만 남기는 시나리오).</summary>
    public void RemoveExistingTests() => File.Delete(Path.Combine(Dir, "tests", "Kata.Tests", "ExistingTests.cs"));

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

    /// <summary>
    /// 에이전트 테스트의 종류(공변량, 판정에 쓰지 않음). 예시 사례 = [Fact] + [InlineData] 수,
    /// 속성 검사 = CsCheck의 Sample/SampleOne 호출 수. 과제가 준 기존 테스트(ExistingTests.cs)는 세지 않는다.
    /// 글자 패턴으로 세는 근사치다.
    /// </summary>
    public (int Examples, int Properties) TestKinds()
    {
        var text = string.Concat(Directory.GetFiles(Path.Combine(Dir, "tests", "Kata.Tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(Dir, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj"))
            .Where(f => Path.GetFileName(f) != "ExistingTests.cs")
            .Select(File.ReadAllText));
        static int Count(string s, string pattern) => System.Text.RegularExpressions.Regex.Count(s, pattern);
        return (Count(text, @"\[Fact\b") + Count(text, @"\[InlineData\b"), Count(text, @"\.Sample(One)?\s*\("));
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
