using RepoTools.Core;

namespace RepoTools.Commits;

/// <summary>
/// commits check: --file이면 메시지 파일 하나(commit-msg hook, 증거는 staged 변경과 대조),
/// 없으면 HEAD에 닿는 모든 커밋(doctor, 증거는 첫 부모와의 차이와 대조).
/// hook은 머신 로컬이라 설치하지 않은 클론에서는 건너뛰므로, doctor가 이력 전체를 다시 본다.
/// </summary>
internal static class CommitsCommands
{
    const char Separator = '\u001e';

    public static int Check(Args a)
    {
        a.Only("file");
        var registry = Evidence.Registry.Load();
        var file = a.Get("file");
        if (file is not null)
        {
            var text = File.ReadAllText(file);
            var (problems, warnings) = CommitMessage.Lint(text);
            var (_, staged, _) = Git("diff", "--cached", "--name-only");
            var change = Evidence.Diff(Paths(staged), (path, before) => Show((before ? "HEAD:" : ":") + path));
            problems.AddRange(Evidence.Problems(CommitMessage.Clean(text), change, registry));
            foreach (var w in warnings) Console.WriteLine("! " + w);
            foreach (var p in problems) Console.WriteLine("✗ " + p);
            if (problems.Count > 0) Console.WriteLine(Msg.T("commits.rejected"));
            return problems.Count == 0 ? 0 : 1;
        }

        // 병합 커밋은 건너뛴다. 메시지는 GitHub가 만들고, 그 안의 커밋들이 이미 이 검사를 통과했다(ADR 0019).
        var (code, log, _) = Git("log", "--no-merges", "--format=%H%n%B" + Separator);
        if (code != 0)
        {
            // git 저장소가 아니거나 아직 커밋이 없으면 볼 이력이 없다.
            Console.WriteLine(Msg.T("commits.noHistory"));
            return 0;
        }
        var evidenceFrom = EvidenceCommits();
        var count = 0;
        var problemCount = 0;
        foreach (var entry in log.Split(Separator, StringSplitOptions.RemoveEmptyEntries))
        {
            var text = entry.TrimStart('\n');
            var newline = text.IndexOf('\n');
            if (newline < 0) continue;
            var hash = text[..newline];
            var message = text[(newline + 1)..];
            count++;
            List<string> problems = [.. CommitMessage.Lint(message).Problems];
            if (evidenceFrom.Contains(hash))
                problems.AddRange(Evidence.Problems(CommitMessage.Clean(message), CommitChange(hash), registry));
            foreach (var p in problems)
            {
                Console.WriteLine($"✗ {hash[..7]} {p}");
                problemCount++;
            }
        }
        Console.WriteLine(problemCount == 0 ? Msg.T("commits.ok", ("count", count)) : Msg.T("commits.problems", ("count", problemCount)));
        return problemCount == 0 ? 0 : 1;
    }

    /// <summary>증거 규칙 파일이 들어온 커밋과 그 뒤의 커밋. 파일이 아직 커밋되지 않았으면 빈 집합.</summary>
    static HashSet<string> EvidenceCommits()
    {
        var (_, added, _) = Git("log", "--format=%H", "--diff-filter=A", "--", Evidence.RuleFile);
        var first = Paths(added).LastOrDefault();
        if (first is null) return [];
        var (_, after, _) = Git("rev-list", "--no-merges", first + "..HEAD");
        return [.. Paths(after), first];
    }

    static Evidence.Change CommitChange(string hash)
    {
        var (_, parents, _) = Git("rev-list", "--parents", "-n", "1", hash);
        var parent = parents.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(1).FirstOrDefault();
        var (_, changed, _) = Git("diff-tree", "--no-commit-id", "--name-only", "-r", "--root", hash);
        return Evidence.Diff(Paths(changed), (path, before) => before ? parent is null ? null : Show(parent + ":" + path) : Show(hash + ":" + path));
    }

    static string? Show(string spec)
    {
        var (code, text, _) = Git("show", spec);
        return code == 0 ? text : null;
    }

    static List<string> Paths(string output) => [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    static (int Code, string Out, string Err) Git(params string[] args) => Proc.Capture("git", ["-C", Repo.Root, .. args]);
}
