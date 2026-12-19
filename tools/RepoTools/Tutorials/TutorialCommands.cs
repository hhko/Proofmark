using RepoTools.Core;

namespace RepoTools.Tutorials;

/// <summary>
/// 튜토리얼 검사(`crit:ux.tutorial-runs`의 측정 장비). tutorial check는 빌드 없이 README의 코드 조각과 명령 줄을 보고(doctor에 든다),
/// tutorial run은 튜토리얼과 예제의 테스트 프로젝트를 실제로 돌려 red 기록 재현과 green 판정을 본다(CI).
/// </summary>
internal static class TutorialCommands
{
    const string CliProject = "src/collab/src/Proofmark.Cli.csproj";
    const string CliDll = "src/collab/src/bin/Debug/net11.0/Proofmark.Cli.dll";
    const string RecordsDir = ".proofmark";
    const int TailLines = 40;

    /// <summary>proofmark test가 실패(테스트의 실패, 빌드 실패 포함)를 알리는 종료 코드.</summary>
    const int FailedExit = 1;

    /// <summary>tutorials/*/README.md마다 코드 조각, 지역성, 표식 없는 C# 블록, CLI 명령 인자를 검사한다.</summary>
    public static int Check(Args a)
    {
        a.Only();
        List<string> problems = [];
        int tutorials = 0, snippets = 0, commands = 0;
        foreach (var readme in Readmes())
        {
            tutorials++;
            problems.AddRange(Tutorials.CheckReadme(readme, File.ReadAllText(Repo.P(readme)), ReadRepoFile, out var s, out var c));
            snippets += s;
            commands += c;
        }
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        Console.WriteLine(problems.Count == 0
            ? Msg.T("tutorial.ok", ("tutorials", tutorials), ("snippets", snippets), ("commands", commands))
            : Msg.T("tutorial.problems", ("count", problems.Count)));
        return problems.Count == 0 ? 0 : 1;
    }

    static IEnumerable<string> Readmes()
    {
        var root = Repo.P(Tutorials.Root);
        if (!Directory.Exists(root)) return [];
        return Directory.GetDirectories(root).Select(d => Tutorials.Root + "/" + Path.GetFileName(d) + "/README.md")
            .Where(r => File.Exists(Repo.P(r))).Order(StringComparer.Ordinal);
    }

    static string? ReadRepoFile(string rel) => File.Exists(Repo.P(rel)) ? File.ReadAllText(Repo.P(rel)) : null;

    /// <summary>
    /// tutorials/*/tests/와 examples/*/tests/의 테스트 프로젝트마다: stub별 proofmark test --record, red 기록이 커밋한 것과 같은지,
    /// 구현의 proofmark test가 0이고 모두 proven인지, README의 CLI 명령이 사용법 오류 없이 도는지. 모두 통과하면 0, 아니면 1.
    /// proofmark test는 호출마다 새 세션과 빈 결과 폴더로 돌고 그 세션만 판정하므로(Q444), 앞 단계의 결과가 다음 단계의 증거가 되지 않는다.
    /// </summary>
    public static int Run(Args a)
    {
        a.Only();
        var projects = TestProjects();
        if (projects.Count == 0) throw new ToolException(Msg.T("tutorial.noProjects"));
        if (Proc.Run("dotnet", ["build", CliProject, "-nologo", "-v", "q"], dryRun: false) != 0)
            throw new ToolException(Msg.T("tutorial.cliBuildFailed", ("p", CliProject)));
        var dll = Path.GetFullPath(Repo.P(CliDll));

        List<(string Project, List<string> Stubs, List<string> Problems)> results = [];
        foreach (var project in projects)
        {
            Console.WriteLine();
            var (stubs, problems) = RunProject(project, dll);
            results.Add((project, stubs, problems));
        }

        Console.WriteLine();
        foreach (var (project, stubs, problems) in results)
        {
            Console.WriteLine((problems.Count == 0 ? "✓ " : "✗ ") + Msg.T("tutorial.runProject", ("project", project), ("stubs", string.Join(", ", stubs))));
            foreach (var p in problems) Console.WriteLine("    " + p);
        }
        var failed = results.Count(r => r.Problems.Count > 0);
        Console.WriteLine(failed == 0
            ? Msg.T("tutorial.runPass", ("count", results.Count))
            : Msg.T("tutorial.runFail", ("failed", failed), ("count", results.Count)));
        return failed == 0 ? 0 : 1;
    }

    /// <summary>테스트 프로젝트 폴더(저장소 기준, /로 구분), 경로 순.</summary>
    static List<string> TestProjects() =>
    [
        .. Tutorials.RunRoots.Where(r => Directory.Exists(Repo.P(r)))
            .SelectMany(r => Directory.GetDirectories(Repo.P(r)))
            .Select(d => Path.Combine(d, "tests"))
            .Where(Directory.Exists)
            .SelectMany(t => Directory.EnumerateFiles(t, "*.Tests.csproj", SearchOption.AllDirectories))
            .Select(f => Repo.Rel(Path.GetDirectoryName(f)!))
            .Where(p => !p.Split('/').Any(s => s is "bin" or "obj"))
            .Order(StringComparer.Ordinal),
    ];

    static (List<string> Stubs, List<string> Problems) RunProject(string project, string dll)
    {
        List<string> problems = [];
        var csproj = Directory.GetFiles(Repo.P(project), "*.Tests.csproj").Single();
        var stubs = Tutorials.RedStubs(File.ReadAllText(csproj));
        if (stubs.Count == 0) problems.Add(Rules.Tag(Rules.TutorialRed, Msg.T("tutorial.noStubs", ("project", project))));
        // 1) stub마다: proofmark test --record(통과도 실패도 괜찮다). 종료 코드 1만 테스트의 실패이고, 2는 반증하지 못한 property가 남은 것이다.
        List<(string Stub, string ReportJson)> stubRuns = [];
        foreach (var stub in stubs)
        {
            var red = Step("dotnet", [dll, .. Tutorials.TestArgs(project, stub)]);
            problems.AddRange(Show(Tutorials.RedProblems(project, stub, red.Code == FailedExit ? red.Code : 0, red.Output, red.Code), red.Output));
            stubRuns.Add((stub, red.Out));
        }

        // 2) 커밋한 red 기록이 바이트 그대로 다시 만들어지고, 새 기록이 없다.
        problems.AddRange(Show(Tutorials.RecordProblems(project, Porcelain(project)), ""));

        // 3) 구현: proofmark test가 0이고 모든 property가 proven. 테스트의 실패는 1로 끝나므로 같은 종료 코드를 두 자리에 넘긴다.
        var green = Step("dotnet", [dll, .. Tutorials.TestArgs(project, null)]);
        problems.AddRange(Show(Tutorials.GreenProblems(project, green.Code == FailedExit ? green.Code : 0, green.Code, green.Out), green.Output));

        // 3a) 구현이 보고한 property마다 어느 stub이 반증했다. 같은 codeHash의 기록은 다시 쓰지 않으므로 기록 폴더만으로는 알 수 없다.
        problems.AddRange(Show(Tutorials.RefutedProblems(project, stubRuns, green.Out), ""));

        // 4) README의 CLI 명령을 튜토리얼 폴더에서 돌린다. 사용법 오류(64)가 아니면 된다.
        var folder = string.Join('/', project.Split('/').Take(2));
        var readme = folder + "/README.md";
        if (File.Exists(Repo.P(readme)))
        {
            var lines = File.ReadAllText(Repo.P(readme)).ReplaceLineEndings("\n").Split('\n');
            foreach (var f in Tutorials.Fences(lines))
                for (var k = 0; k < f.Body.Count; k++)
                    if (Tutorials.CommandArgs(f.Body[k]) is { } args)
                    {
                        var run = Step("dotnet", [dll, .. args], Repo.P(folder));
                        if (Tutorials.ReadmeCommandProblem($"{readme}:{f.Line + 1 + k}", run.Code) is { } p) problems.AddRange(Show([p], run.Output));
                    }
            // README의 명령에 --record가 있어도 기록 폴더는 그대로여야 한다.
            problems.AddRange(Show(Tutorials.RecordProblems(project, Porcelain(project)), ""));
        }
        return (stubs, problems);
    }

    static string Porcelain(string project) =>
        Proc.Capture("git", ["-C", Repo.Root, "status", "--porcelain", "--untracked-files=all", "--", project + "/" + RecordsDir]).Out;

    sealed record StepResult(int Code, string Out, string Output);

    /// <summary>명령을 출력하고 돌린다. Out은 표준 출력, Output은 표준 출력과 오류를 합친 것.</summary>
    static StepResult Step(string exe, IReadOnlyList<string> args, string? workDir = null)
    {
        Console.WriteLine("> " + Proc.Format(exe, args));
        Console.Out.Flush();
        var (code, output, error) = Proc.Capture(exe, args, workDir);
        return new(code, output, output + error);
    }

    /// <summary>문제가 있으면 그 단계 출력의 끝부분을 보인다.</summary>
    static List<string> Show(List<string> problems, string output)
    {
        if (problems.Count == 0) return problems;
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        var tail = output.ReplaceLineEndings("\n").TrimEnd().Split('\n').TakeLast(TailLines).ToList();
        if (tail.Count > 0 && tail.Any(l => l.Length > 0))
        {
            Console.WriteLine(Msg.T("tutorial.outputTail", ("count", tail.Count)));
            foreach (var l in tail) Console.WriteLine("    " + l);
        }
        return problems;
    }
}
