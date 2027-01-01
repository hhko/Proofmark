using RepoTools.Core;

namespace RepoTools.Commits;

/// <summary>
/// commits check: --file이면 메시지 파일 하나(commit-msg hook, 증거는 staged 변경과 대조),
/// 없으면 HEAD에 닿는 모든 커밋(doctor, 증거는 첫 부모와의 차이와 대조).
/// hook은 머신 로컬이라 설치하지 않은 클론에서는 건너뛰므로, doctor가 이력 전체를 다시 본다.
/// </summary>
internal static class CommitsCommands
{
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
            problems.AddRange(Rounds.Problems([.. Unmerged(Git), new("this commit", null, text, Paths(staged))], Ruling));
            foreach (var w in warnings) Console.WriteLine("! " + w);
            foreach (var p in problems) Console.WriteLine("✗ " + p);
            if (problems.Count > 0) Console.WriteLine(Msg.T("commits.rejected"));
            return problems.Count == 0 ? 0 : 1;
        }

        // 병합 커밋은 건너뛴다. 메시지는 GitHub가 만들고, 그 안의 커밋들이 이미 이 검사를 통과했다(ADR 0019).
        if (History(Git) is not { } history)
        {
            // git 저장소가 아니거나 아직 커밋이 없으면 볼 이력이 없다.
            Console.WriteLine(Msg.T("commits.noHistory"));
            return 0;
        }
        var evidenceFrom = EvidenceCommits();
        var problemCount = 0;
        foreach (var commit in history)
        {
            List<string> problems = [.. CommitMessage.Lint(commit.Message).Problems];
            if (evidenceFrom.Contains(commit.Hash))
                problems.AddRange(Evidence.Problems(CommitMessage.Clean(commit.Message), ChangeOf(commit), registry));
            foreach (var p in problems)
            {
                Console.WriteLine($"✗ {commit.Hash[..7]} {p}");
                problemCount++;
            }
        }
        foreach (var p in Rounds.Problems(Unmerged(Git), Ruling))
        {
            Console.WriteLine("✗ " + p);
            problemCount++;
        }
        Console.WriteLine(problemCount == 0 ? Msg.T("commits.ok", ("count", history.Count)) : Msg.T("commits.problems", ("count", problemCount)));
        return problemCount == 0 ? 0 : 1;
    }

    /// <summary>
    /// main에 아직 없는 커밋을 오래된 것부터. GitHub는 PR을 main과 합친 커밋에서 검사하므로 거기서도 그 PR의 커밋만 남는다.
    /// origin/main이 없는 클론에서는 견줄 것이 없어 비운다.
    /// </summary>
    internal static List<Commit> Unmerged(Func<string[], (int Code, string Out, string Err)> git)
    {
        var commits = History(git, "refs/remotes/origin/main..HEAD") ?? [];
        commits.Reverse();
        return commits;
    }

    static Rounds.Ruling? Ruling(int id) => Interview.InterviewCommands.Find(id) is { } item ? new(item.By, item.Issues ?? []) : null;

    /// <summary>증거 규칙 파일이 들어온 커밋과 그 뒤의 커밋. 파일이 아직 커밋되지 않았으면 빈 집합.</summary>
    static HashSet<string> EvidenceCommits()
    {
        var (_, added, _) = Git("log", "--format=%H", "--diff-filter=A", "--", Evidence.RuleFile);
        var first = Paths(added).LastOrDefault();
        if (first is null) return [];
        var (_, after, _) = Git("rev-list", "--no-merges", first + "..HEAD");
        return [.. Paths(after), first];
    }

    /// <summary>이력의 커밋 하나. 부모는 첫 부모이고, Changed는 그 부모와 다른 파일이다(이름을 바꾼 파일은 앞뒤 이름이 모두 든다).</summary>
    internal sealed record Commit(string Hash, string? Parent, string Message, List<string> Changed);

    /// <summary>
    /// 병합이 아닌 커밋을 새것부터 모두 읽는다. git 저장소가 아니거나 커밋이 없으면 null.
    /// 커밋마다 git을 부르면 이력이 길어지는 만큼 느려진다(커밋 489개에 105~277초). 그래서 바뀐 파일까지 한 번에 읽는다.
    /// 사용자의 git 설정이 답을 바꾸지 않게, 첫 커밋의 파일을 보이고 이름 바꾸기를 하나로 합치지 않게 한다.
    /// </summary>
    internal static List<Commit>? History(Func<string[], (int Code, string Out, string Err)> git, string range = "HEAD")
    {
        const char entryStart = '\u001e', messageEnd = '\u001f';
        var (code, log, _) = git(["-c", "log.showRoot=true", "log", "--no-merges", "--no-renames", "--name-only", "--format=%x1e%H %P%n%B%x1f", range]);
        if (code != 0) return null;
        return [.. log.Split(entryStart, StringSplitOptions.RemoveEmptyEntries).Select(entry =>
        {
            var newline = entry.IndexOf('\n');
            var end = entry.LastIndexOf(messageEnd);
            var ids = entry[..newline].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return new Commit(ids[0], ids.Skip(1).FirstOrDefault(), entry[(newline + 1)..end], Paths(entry[(end + 1)..]));
        })];
    }

    static Evidence.Change ChangeOf(Commit commit) =>
        Evidence.Diff(commit.Changed, (path, before) => before ? commit.Parent is null ? null : Show(commit.Parent + ":" + path) : Show(commit.Hash + ":" + path));

    static string? Show(string spec)
    {
        var (code, text, _) = Git("show", spec);
        return code == 0 ? text : null;
    }

    static List<string> Paths(string output) => [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    static (int Code, string Out, string Err) Git(params string[] args) => Proc.Capture("git", ["-C", Repo.Root, .. args]);
}
