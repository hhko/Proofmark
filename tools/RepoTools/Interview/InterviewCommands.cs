using System.Globalization;
using RepoTools.Core;
using RepoTools.Github;
using RepoTools.Ids;
using RepoTools.Schemas;

namespace RepoTools.Interview;

/// <summary>인터뷰에서 정한 것(ssot/interview/)의 검사, 문서 생성, 새 번호 더하기.</summary>
internal static class InterviewCommands
{
    public static int Check(Args a)
    {
        a.Only();
        var items = Load(out var problems);
        var cited = 0;
        // 원본을 다 읽지 못했거나 관계가 틀리면 멈춘다. 그 뒤의 문제(인용, 생성 문서)는 대부분 그 탓에 생긴 되풀이다.
        if (problems.Count == 0)
        {
            var adrs = AdrPaths();
            problems.AddRange(Interview.LinkProblems(items, Links.Tracked, adrs.Keys.ToHashSet(StringComparer.Ordinal), IdsCommands.CommitExists));
            var files = CitingFiles();
            cited = files.Count;
            problems.AddRange(Interview.CitedProblems(files, items.Select(i => i.Id).ToHashSet()));
            problems.AddRange(Interview.GeneratedProblems(Render(items, files), Actual()));
        }
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        Console.WriteLine(problems.Count == 0
            ? Msg.T("interview.ok", ("count", items.Count), ("files", cited))
            : Msg.T("interview.problems", ("count", problems.Count)));
        return problems.Count == 0 ? 0 : 1;
    }

    public static int Render(Args a)
    {
        a.Only("dry-run");
        var items = Load(out var problems);
        if (problems.Count > 0) throw new ToolException(Msg.T("interview.fixSourceFirst") + Environment.NewLine + string.Join(Environment.NewLine, problems));
        WriteDocs(items, a.Has("dry-run"));
        return 0;
    }

    /// <summary>interview add: 다음 번호의 파일을 쓰고 문서를 다시 만든다. 문제가 있으면 아무것도 쓰지 않는다.</summary>
    public static int Add(Args a)
    {
        a.Only("topic", "question", "decision", "by", "by-note", "title", "date", "milestone", "round", "background", "recommended", "reason",
            "replaces", "amends", "related", "issues", "pulls", "files", "commits", "adrs", "dry-run");
        var items = Load(out var problems);
        if (problems.Count > 0) throw new ToolException(Msg.T("interview.fixSourceFirst") + Environment.NewLine + string.Join(Environment.NewLine, problems));
        string Required(string key) => string.IsNullOrWhiteSpace(a.Get(key)) ? throw new ToolException(Msg.T("interview.addMissing", ("key", key), ("topics", TopicNames()))) : a.Get(key)!;
        List<string>? Texts(string key) => a.Get(key)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList() is { Count: > 0 } list ? list : null;
        // 번호는 473, Q473, #144 모두 받는다.
        int Number(string key, string text) => int.TryParse(text.TrimStart('Q', '#'), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : throw new ToolException(Msg.T("interview.addNumber", ("key", key), ("value", text)));
        List<int>? Numbers(string key) => Texts(key)?.Select(t => Number(key, t)).ToList();

        var item = new InterviewItem(Interview.SchemaRef, Interview.NextId(items.Select(i => i.Id)),
            a.Get("date") ?? DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            a.Get("milestone") ?? Quality.Quality.LoadRoadmap().Current, a.Get("title"), Required("question"), Required("decision"), Required("by"), a.Get("by-note"), null, Required("topic"),
            a.Get("round") is { } round ? Number("round", round) : null,
            Numbers("replaces"), Numbers("amends"), Numbers("related"), a.Get("background"), null, a.Get("recommended"), null, a.Get("reason"),
            Numbers("issues"), Numbers("pulls"), Texts("files"), Texts("commits"), Texts("adrs"));
        var path = Interview.PathOf(item.Id);
        var text = Interview.Write(item);
        SchemaCommands.CheckText(path, text, problems);
        Interview.Parse([(path[(Interview.SourceDir.Length + 1)..], text)], Topics().Select(t => t.Title), IdsCommands.MilestoneIds(), problems);
        items.Add(item);
        problems.AddRange(Interview.RelationProblems(items));
        problems.AddRange(Interview.LinkProblems([item], Links.Tracked, AdrPaths().Keys.ToHashSet(StringComparer.Ordinal), IdsCommands.CommitExists));
        if (problems.Count > 0) throw new ToolException(Msg.T("interview.addRejected") + Environment.NewLine + string.Join(Environment.NewLine, problems));
        Console.WriteLine("> write " + path);
        if (!a.Has("dry-run"))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Repo.P(path))!);
            File.WriteAllText(Repo.P(path), text);
        }
        WriteDocs(items, a.Has("dry-run"));
        Console.WriteLine(Msg.T("interview.added", ("id", item.Id), ("path", path)));
        return 0;
    }

    /// <summary>원본을 읽는다. 파일, 스키마, 관계의 문제는 problems에 담는다.</summary>
    static List<InterviewItem> Load(out List<string> problems)
    {
        problems = [];
        var files = Interview.ReadSource();
        var items = Interview.Parse(files, Topics().Select(t => t.Title), IdsCommands.MilestoneIds(), problems);
        foreach (var (name, text) in files.Where(f => !Interview.Conflicted(f.Text))) SchemaCommands.CheckText($"{Interview.SourceDir}/{name}", text, problems);
        if (problems.Count == 0) problems.AddRange(Interview.RelationProblems(items));
        return items;
    }

    /// <summary>번호의 결정. 없으면 null. 원본의 문제는 interview check가 알린다.</summary>
    internal static InterviewItem? Find(int id) => Load(out _).FirstOrDefault(i => i.Id == id);

    static IReadOnlyList<ItemTopic> Topics() => Ids.Ids.LoadItemTypes().Types.FirstOrDefault(t => t.Id == "interview")?.Topics ?? [];

    static string TopicNames() => string.Join(", ", Topics().Select(t => t.Title));

    static Dictionary<string, string> AdrPaths() => Ids.Ids.LoadAdrs([]).Where(x => !x.IsDraft).GroupBy(x => x.Number).ToDictionary(g => g.Key, g => g.First().Path, StringComparer.Ordinal);

    internal static SortedDictionary<string, string> Render(IReadOnlyList<InterviewItem> items, IEnumerable<(string Path, string Text)> files) =>
        Interview.Render(items, new(Topics(), Quality.Quality.LoadRoadmap().Milestones, GithubCommands.Load().Repo, AdrPaths(), Links.Tracked, CitedIn(files)));

    /// <summary>번호마다 그 번호를 인용한 파일. 원본끼리의 관계는 원본이 적으므로 뺀다.</summary>
    static ILookup<int, string> CitedIn(IEnumerable<(string Path, string Text)> files) =>
        Interview.Mentions(files.Where(f => !f.Path.StartsWith(Interview.SourceDir + "/", StringComparison.Ordinal))).Select(m => (m.Id, m.Path)).Distinct().ToLookup(m => m.Id, m => m.Path);

    static void WriteDocs(IReadOnlyList<InterviewItem> items, bool dryRun)
    {
        foreach (var (path, text) in Render(items, CitingFiles()))
        {
            if (File.Exists(Repo.P(path)) && File.ReadAllText(Repo.P(path)) == text) continue;
            Console.WriteLine("> write " + path);
            if (dryRun) continue;
            Directory.CreateDirectory(Repo.P(Interview.DocDir));
            File.WriteAllText(Repo.P(path), text);
        }
    }

    static Dictionary<string, string> Actual() =>
        Directory.Exists(Repo.P(Interview.DocDir))
            ? Directory.GetFiles(Repo.P(Interview.DocDir), "*", SearchOption.AllDirectories).ToDictionary(Repo.Rel, f => File.ReadAllText(f).ReplaceLineEndings("\n"), StringComparer.Ordinal)
            : [];

    /// <summary>번호를 인용할 수 있는 파일: git이 추적하는(또는 새) 글 파일. 생성 문서는 원본에서 나오므로 뺀다.</summary>
    internal static List<(string Path, string Text)> CitingFiles() =>
        [.. Links.Tracked.Where(f => !f.EndsWith('/') && !f.StartsWith(Interview.DocDir + "/", StringComparison.Ordinal) && !f.StartsWith("reference/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).Select(f => (f, File.ReadAllText(Repo.P(f)))).Where(f => !f.Item2.Contains('\0'))];
}
