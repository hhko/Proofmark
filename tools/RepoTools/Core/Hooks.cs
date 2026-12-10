namespace RepoTools.Core;

/// <summary>
/// git hook 설치와 실행. hook 파일(.git/hooks/pre-commit, commit-msg)은 머신 로컬이고 이 명령을 부르는 한 줄뿐이다.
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
        (string Name, string Command)[] all = [("pre-commit", "hooks pre-commit"), ("commit-msg", "hooks commit-msg \"$1\"")];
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

    /// <summary>커밋 메시지 검사(commit-msg hook). 인자는 git이 넘기는 메시지 파일 경로.</summary>
    public static int CommitMsg(Args a)
    {
        a.Only();
        var file = a.Sub(1);
        if (file.Length == 0) throw new ToolException(Msg.T("hooks.commitMsgFile"));
        return Commits.CommitsCommands.Check(new Args(["check", "--file", file]));
    }

    /// <summary>커밋 전: doctor(참조 소스 검사 제외), 그리고 tools/가 바뀐 커밋이면 도구 테스트(테스트 프로젝트가 있을 때).</summary>
    public static int PreCommit(Args a)
    {
        a.Only();
        var doctor = Cli.Doctor(a, includeReference: false);
        if (doctor != 0) return doctor;
        if (!Directory.Exists(Repo.P(TestProject))) return 0;
        var (_, staged, _) = Proc.Capture("git", ["-C", Repo.Root, "diff", "--cached", "--name-only"]);
        if (!staged.Split('\n').Any(f => f.StartsWith("tools/", StringComparison.Ordinal) || f.Trim() == "tasks.cs")) return 0;
        Console.WriteLine();
        Console.WriteLine("> dotnet test --project " + TestProject);
        return Proc.Run("dotnet", ["test", "--project", Repo.P(TestProject)], dryRun: false);
    }
}
