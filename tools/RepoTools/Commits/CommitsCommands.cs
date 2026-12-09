using RepoTools.Core;

namespace RepoTools.Commits;

/// <summary>
/// commits check: --file이면 메시지 파일 하나(commit-msg hook), 없으면 HEAD에 닿는 모든 커밋(doctor).
/// hook은 머신 로컬이라 설치하지 않은 클론에서는 건너뛰므로, doctor가 이력 전체를 다시 본다.
/// </summary>
internal static class CommitsCommands
{
    const char Separator = '\u001e';

    public static int Check(Args a)
    {
        a.Only("file");
        var file = a.Get("file");
        if (file is not null)
        {
            var (problems, warnings) = CommitMessage.Lint(File.ReadAllText(file));
            foreach (var w in warnings) Console.WriteLine("! " + w);
            foreach (var p in problems) Console.WriteLine("✗ " + p);
            if (problems.Count > 0) Console.WriteLine(Msg.T("commits.rejected"));
            return problems.Count == 0 ? 0 : 1;
        }

        var (code, log, _) = Proc.Capture("git", ["-C", Repo.Root, "log", "--format=%h%n%B" + Separator]);
        if (code != 0)
        {
            // git 저장소가 아니거나 아직 커밋이 없으면 볼 이력이 없다.
            Console.WriteLine(Msg.T("commits.noHistory"));
            return 0;
        }
        var count = 0;
        var problemCount = 0;
        foreach (var entry in log.Split(Separator, StringSplitOptions.RemoveEmptyEntries))
        {
            var text = entry.TrimStart('\n');
            if (text.Length == 0) continue;
            var newline = text.IndexOf('\n');
            if (newline < 0) continue;
            var hash = text[..newline];
            count++;
            foreach (var p in CommitMessage.Lint(text[(newline + 1)..]).Problems)
            {
                Console.WriteLine($"✗ {hash} {p}");
                problemCount++;
            }
        }
        Console.WriteLine(problemCount == 0 ? Msg.T("commits.ok", ("count", count)) : Msg.T("commits.problems", ("count", problemCount)));
        return problemCount == 0 ? 0 : 1;
    }
}
