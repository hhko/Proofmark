namespace RepoTools.Core;

/// <summary>
/// git hook 설치와 실행. hook 파일(.git/hooks/pre-commit, commit-msg, pre-push)은 머신 로컬이고 이 명령을 부르는 한 줄뿐이다.
/// 검사 로직은 모두 여기(C#)에 있어서 OS마다 같게 돈다.
/// </summary>
internal static class Hooks
{
    const string Marker = "# RepoTools hook";
    public const string TestProject = "tools/RepoTools.Tests";

    public static int Install(Args a)
    {
        a.Only("dry-run");
        var (code, dir, err) = Proc.Capture("git", ["-C", Repo.Root, "rev-parse", "--git-path", "hooks"]);
        if (code != 0) throw new ToolException(Msg.T("hooks.revParseFailed") + err.Trim());
        var hooks = Path.GetFullPath(Path.Combine(Repo.Root, dir.Trim()));
        var all = All;
        foreach (var (name, _) in all)
        {
            var path = Path.Combine(hooks, name);
            if (File.Exists(path) && !File.ReadAllText(path).Contains(Marker, StringComparison.Ordinal))
                throw new ToolException(path + Msg.T("hooks.otherHook"));
        }
        foreach (var (name, command) in all)
        {
            var path = Path.Combine(hooks, name);
            Console.WriteLine("> write " + path);
            if (a.Has("dry-run")) continue;
            Directory.CreateDirectory(hooks);
            File.WriteAllText(path, $"#!/bin/sh\n{Marker} (written by: dotnet tasks.cs -- hooks install)\nexec dotnet tasks.cs -- {command}\n");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, (UnixFileMode)0b111_101_101);
        }
        // 보관 태그(주석 달린 exp/<id>)가 git push에 따라 올라가게 한다. 빠지면 원격의 doctor가 실패한다.
        if (Proc.Run("git", ["-C", Repo.Root, "config", "push.followTags", "true"], a.Has("dry-run")) != 0)
            throw new ToolException(Msg.T("hooks.followTagsFailed"));
        return 0;
    }

    /// <summary>설치하는 hook과 그 hook이 부르는 명령.</summary>
    static readonly (string Name, string Command)[] All = [("pre-commit", "hooks pre-commit"), ("commit-msg", "hooks commit-msg \"$1\""), ("pre-push", "hooks pre-push \"$1\" \"$2\"")];

    /// <summary>
    /// 이 머신이 관문을 갖췄는지(hook 셋, push.followTags). 관문이 빠진 머신에서는 검사를 건너뛴 커밋과 태그 없는 push가 조용히 나간다.
    /// CI는 hook을 쓰지 않으므로 보지 않는다.
    /// </summary>
    public static List<string> SetupProblems()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" || Environment.GetEnvironmentVariable("CI") == "true") return [];
        var (code, dir, _) = Proc.Capture("git", ["-C", Repo.Root, "rev-parse", "--git-common-dir"]);
        if (code != 0) return [];
        var hooks = Path.Combine(Path.GetFullPath(Path.Combine(Repo.Root, dir.Trim())), "hooks");
        var (_, follow, _) = Proc.Capture("git", ["-C", Repo.Root, "config", "--get", "push.followTags"]);
        return SetupProblems(All.Select(h => (h.Name, File.Exists(Path.Combine(hooks, h.Name)) ? File.ReadAllText(Path.Combine(hooks, h.Name)) : null)), follow.Trim());
    }

    public const string CiPath = ".github/workflows/ci.yml";

    /// <summary>
    /// CI 워크플로가 관문으로 돌릴 것(ADR 0019). GitHub는 PR 브랜치의 워크플로로 CI를 돌리므로, PR 하나가 검사를 빼고 스스로 green을 받지 못하게
    /// 로컬 doctor와 CI 둘 다 이 목록을 본다. 돌 OS는 ssot/github.json의 필수 검사 이름("check (&lt;os&gt;)")에서 온다.
    /// </summary>
    internal static readonly string[] CiRequired =
    [
        "pull_request:",
        "fetch-depth: 0",
        "dotnet tasks.cs -- reference fetch",
        "dotnet tasks.cs -- doctor",
        "dotnet build Proofmark.slnx",
        "dotnet test --project tools/RepoTools.Tests",
        "dotnet tasks.cs -- tutorial run",
    ];

    /// <summary>CI 워크플로 본문에서 빠진 관문(순수 함수). 주석 줄은 보지 않는다.</summary>
    internal static List<string> CiProblems(string? text, IEnumerable<string> operatingSystems)
    {
        if (text is null) return [Rules.Tag(Rules.CiGate, Msg.T("hooks.ciMissing", ("p", CiPath)))];
        var code = string.Join("\n", text.ReplaceLineEndings("\n").Split('\n').Where(l => !l.TrimStart().StartsWith('#')));
        return [.. CiRequired.Concat(operatingSystems).Where(r => !code.Contains(r, StringComparison.Ordinal)).Select(r => Rules.Tag(Rules.CiGate, Msg.T("hooks.ciStep", ("p", CiPath), ("step", r))))];
    }

    /// <summary>
    /// 끝났는데 남은 로컬 브랜치(경고). 지금 브랜치와 main은 빼고, origin/main에 이미 들어갔거나 원격에서 사라진 브랜치를 보인다.
    /// 브랜치는 일회용 그릇이므로 끝나면 지운다(ADR 0019).
    /// </summary>
    internal static IEnumerable<string> StaleBranches(IEnumerable<(string Name, bool Current, bool Merged, bool Gone)> branches) =>
        branches.Where(b => !b.Current && b.Name != "main" && (b.Merged || b.Gone)).Select(b => Msg.T(b.Gone ? "hooks.branchGone" : "hooks.branchMerged", ("name", b.Name)));

    static IEnumerable<(string, bool, bool, bool)> LocalBranches()
    {
        var (code, list, _) = Proc.Capture("git", ["-C", Repo.Root, "for-each-ref", "refs/heads", "--format=%(HEAD)|%(refname:short)|%(upstream:track)"]);
        if (code != 0) yield break;
        var hasBase = Proc.Capture("git", ["-C", Repo.Root, "rev-parse", "-q", "--verify", "refs/remotes/origin/main"]).Code == 0;
        foreach (var line in list.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = line.Split('|');
            if (p.Length < 3) continue;
            var merged = hasBase && Proc.Capture("git", ["-C", Repo.Root, "merge-base", "--is-ancestor", "refs/heads/" + p[1], "refs/remotes/origin/main"]).Code == 0;
            yield return (p[1], p[0] == "*", merged, p[2].Contains("gone", StringComparison.Ordinal));
        }
    }

    /// <summary>origin의 브랜치 가운데 main이 아닌 것(fetch한 기준). 마일스톤을 닫을 때 남아 있으면 끝나지 않은 일이다.</summary>
    public static List<string> RemoteBranches()
    {
        var (code, list, _) = Proc.Capture("git", ["-C", Repo.Root, "for-each-ref", "refs/remotes/origin", "--format=%(refname:short)"]);
        return code != 0 ? [] : [.. list.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(n => n is not ("origin/main" or "origin/HEAD" or "origin"))];
    }

    public static int Check(Args a)
    {
        a.Only();
        var problems = SetupProblems();
        problems.AddRange(CiProblems(File.Exists(Repo.P(CiPath)) ? File.ReadAllText(Repo.P(CiPath)) : null, Github.GithubCommands.CiOperatingSystems(Github.GithubCommands.Load())));
        foreach (var w in StaleBranches(LocalBranches())) Console.WriteLine("! " + w);
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        Console.WriteLine(problems.Count == 0 ? Msg.T("hooks.setupOk") : Msg.T("hooks.setupHint"));
        return problems.Count == 0 ? 0 : 1;
    }

    /// <summary>hook 파일 내용과 설정 값에서 문제(순수 함수).</summary>
    internal static List<string> SetupProblems(IEnumerable<(string Name, string? Text)> hooks, string followTags)
    {
        List<string> problems = [];
        foreach (var (name, text) in hooks)
            if (text is null || !text.Contains(Marker, StringComparison.Ordinal) || !text.Contains("hooks " + name, StringComparison.Ordinal))
                problems.Add(Rules.Tag(Rules.LocalSetup, Msg.T("hooks.missing", ("name", name))));
        if (followTags != "true") problems.Add(Rules.Tag(Rules.LocalSetup, Msg.T("hooks.followTagsOff")));
        return problems;
    }

    /// <summary>
    /// push 전(pre-push hook): main에 바로 올리지 않는다. 변경은 브랜치로 올리고 PR에서 CI를 통과한 뒤 병합한다.
    /// git이 표준 입력으로 넘기는 줄 "&lt;로컬 ref&gt; &lt;sha&gt; &lt;원격 ref&gt; &lt;sha&gt;"에서 원격 ref를 본다.
    /// </summary>
    public static int PrePush(Args a)
    {
        var refs = Console.In.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(' ')).Where(p => p.Length >= 3).Select(p => p[2]);
        var problem = PushProblem(refs);
        if (problem is null) return 0;
        Console.Error.WriteLine("✗ " + problem);
        return 1;
    }

    /// <summary>보호하는 브랜치로 가는 push면 문제(순수 함수).</summary>
    internal static string? PushProblem(IEnumerable<string> remoteRefs) =>
        remoteRefs.Any(r => r == "refs/heads/main") ? Rules.Tag(Rules.PushBranch, Msg.T("hooks.pushMain")) : null;

    /// <summary>커밋 메시지 검사(commit-msg hook). 인자는 git이 넘기는 메시지 파일 경로.</summary>
    public static int CommitMsg(Args a)
    {
        a.Only();
        var file = a.Sub(1);
        if (file.Length == 0) throw new ToolException(Msg.T("hooks.commitMsgFile"));
        return Commits.CommitsCommands.Check(new Args(["check", "--file", file]));
    }

    /// <summary>커밋 전: 스테이징한 내용으로 doctor(참조 소스 검사 제외), 그리고 tools/가 바뀐 커밋이면 도구 테스트(테스트 프로젝트가 있을 때).</summary>
    public static int PreCommit(Args a)
    {
        a.Only();
        var doctor = StagedDoctor(a);
        if (doctor != 0) return doctor;
        if (!Directory.Exists(Repo.P(TestProject))) return 0;
        var (_, staged, _) = Proc.Capture("git", ["-C", Repo.Root, "diff", "--cached", "--name-only"]);
        if (!staged.Split('\n').Any(f => f.StartsWith("tools/", StringComparison.Ordinal) || f.Trim() == "tasks.cs")) return 0;
        Console.WriteLine();
        Console.WriteLine("> dotnet test --project " + TestProject);
        return Proc.Run("dotnet", ["test", "--project", Repo.P(TestProject)], dryRun: false);
    }

    /// <summary>
    /// 커밋될 내용은 작업 트리가 아니라 인덱스다. 인덱스를 임시 작업 트리(HEAD는 같음)에 꺼내 그곳에서 doctor를 돌린다.
    /// 스테이징하지 않은 고침이 작업 트리에 있어도, 깨진 커밋이 통과하지 않는다.
    /// </summary>
    static int StagedDoctor(Args a)
    {
        var root = Repo.Root;
        var (code, tree, err) = Proc.Capture("git", ["-C", root, "write-tree"]);
        if (code != 0) throw new ToolException(Msg.T("hooks.stagedFailed") + err.Trim());
        // git이 hook에 넘긴 인덱스 위치(GIT_INDEX_FILE)는 위 write-tree에만 쓴다. 임시 작업 트리는 자기 인덱스를 쓴다.
        string[] gitVars = ["GIT_INDEX_FILE", "GIT_DIR", "GIT_WORK_TREE"];
        var saved = gitVars.ToDictionary(v => v, Environment.GetEnvironmentVariable);
        foreach (var v in gitVars) Environment.SetEnvironmentVariable(v, null);
        var dir = Path.Combine(Path.GetTempPath(), "repotools-staged-" + Guid.NewGuid().ToString("N")[..12]);
        try
        {
            if (Proc.Capture("git", ["-C", root, "worktree", "add", "--detach", "--no-checkout", dir, "HEAD"]) is { Code: not 0 } add) throw new ToolException(Msg.T("hooks.stagedFailed") + add.Err.Trim());
            if (Proc.Capture("git", ["-C", dir, "read-tree", tree.Trim()]) is { Code: not 0 } read) throw new ToolException(Msg.T("hooks.stagedFailed") + read.Err.Trim());
            if (Proc.Capture("git", ["-C", dir, "checkout-index", "-a", "-f"]) is { Code: not 0 } co) throw new ToolException(Msg.T("hooks.stagedFailed") + co.Err.Trim());
            Console.WriteLine(Msg.T("hooks.staged"));
            Repo.Root = dir;
            return Cli.Doctor(a, includeReference: false);
        }
        finally
        {
            Repo.Root = root;
            Proc.Capture("git", ["-C", root, "worktree", "remove", "--force", dir]);
            foreach (var (k, v) in saved) Environment.SetEnvironmentVariable(k, v);
        }
    }
}
