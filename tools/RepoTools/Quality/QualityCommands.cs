using RepoTools.Core;

namespace RepoTools.Quality;

/// <summary>로드맵 문서 생성과 검사, 기준 lint, 출시 판정(release check).</summary>
internal static class QualityCommands
{
    public static int RoadmapRender(Args a)
    {
        a.Only("dry-run");
        var path = Repo.P(Quality.RoadmapDocPath);
        var filled = RoadmapDoc.Fill(File.ReadAllText(path), Quality.LoadRoadmap(), Quality.LoadCriteria(), Matrix.Matrix.Load());
        Console.WriteLine("> write " + Quality.RoadmapDocPath + Msg.T("roadmap.renderRegions"));
        if (!a.Has("dry-run")) File.WriteAllText(path, filled);
        return 0;
    }

    public static int RoadmapCheck(Args a)
    {
        a.Only();
        var path = Repo.P(Quality.RoadmapDocPath);
        var current = File.ReadAllText(path).ReplaceLineEndings("\n");
        var problem = RoadmapProblem(current, Quality.LoadRoadmap(), Quality.LoadCriteria(), Matrix.Matrix.Load());
        Console.WriteLine(problem is null ? Msg.T("roadmap.ok") : "✗ " + problem);
        return problem is null ? 0 : 1;
    }

    /// <summary>roadmap.md의 생성 구역이 원본과 같은가(순수 함수).</summary>
    internal static string? RoadmapProblem(string doc, RoadmapFile roadmap, CriteriaFile criteria, Matrix.MatrixFile matrix) =>
        RoadmapDoc.Fill(doc, roadmap, criteria, matrix) == doc ? null : Rules.Tag(Rules.RoadmapGenerated, Msg.T("roadmap.stale", ("roadmapDocPath", Quality.RoadmapDocPath)));

    /// <summary>
    /// 출시 판정(순수 함수). 기준마다 results/의 마지막 기록이 판정이다.
    /// 반환: 0 모두 pass · 1 fail이 하나라도 있음 · 2 측정되지 않은 기준이 있음(fail은 없음).
    /// </summary>
    internal static (int Code, List<string> Lines) Verdict(List<Criterion> due, List<Result> results)
    {
        Dictionary<string, Result> last = [with(StringComparer.Ordinal)];
        foreach (var r in results) last[r.Criterion] = r;
        var lines = due.Select(c => last.TryGetValue(c.Id, out var r)
            ? Msg.T("release.resultLine", ("cId", c.Id), ("milestone", c.Milestone), ("verdict", r.Verdict), ("date", r.Date), ("commit", r.Commit))
            : Msg.T("release.notMeasured", ("cId", c.Id), ("milestone", c.Milestone), ("instrument", c.Instrument ?? Msg.T("release.noInstrument")))).ToList();
        var fails = due.Where(c => last.TryGetValue(c.Id, out var r) && r.Verdict == "fail").Select(c => c.Id).ToList();
        if (fails.Count > 0)
        {
            lines.Add(Rules.Tag(Rules.ReleaseVerdict, Msg.T("release.failed", ("p", string.Join(", ", fails)))));
            return (1, lines);
        }
        return (due.All(c => last.ContainsKey(c.Id)) ? 0 : 2, lines);
    }

    /// <summary>기준 파일 규칙 + 마지막 커밋 대비 변경 규칙. 커밋이 없으면 변경 규칙은 건너뛴다.</summary>
    public static int CriteriaLint(Args a)
    {
        a.Only();
        var roadmap = Quality.LoadRoadmap();
        var current = Quality.LoadCriteria();
        var (code, previousText, _) = Proc.Capture("git", ["-C", Repo.Root, "show", "HEAD:" + Quality.CriteriaPath]);
        // 형식을 옮긴 커밋(schemaVersion 변경)에서는 이전 파일을 새 형식으로 읽을 수 없으므로 변경 규칙을 이번 한 번 건너뛴다.
        CriteriaFile? previous = null;
        var skipped = "";
        if (code == 0)
            try { previous = Quality.LoadCriteria(previousText); }
            catch (ToolException) { skipped = Msg.T("criteria.formatMigration"); }
        var problems = Quality.Lint(roadmap, current, previous);
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        var byStatus = string.Join(", ", current.Criteria.GroupBy(c => c.Status).OrderBy(g => Array.IndexOf(Quality.Statuses, g.Key)).Select(g => $"{g.Key} {g.Count()}"));
        Console.WriteLine(problems.Count == 0
            ? Msg.T("criteria.ok", ("criteriaCount", current.Criteria.Count), ("byStatus", byStatus), ("p", (code != 0 ? Msg.T("criteria.noPreviousCommit") : skipped)))
            : Msg.T("criteria.problems", ("problemsCount", problems.Count)));
        return problems.Count == 0 ? 0 : 1;
    }

    /// <summary>
    /// 출시 판정. 대상 마일스톤까지 통과해야 할 기준마다 판정을 낸다.
    /// 측정 결과는 results/&lt;milestone&gt;.json(추가만 하는 기록)에 있고, 기준 파일의 status는 문턱값의 근거 수준일 뿐 결과가 아니다(ADR 0010).
    /// exit: 0 모두 통과 · 1 실패 있음 · 2 남은 작업(측정 안 됨)
    /// </summary>
    /// <summary>
    /// 마일스톤을 닫는 의무(순수 함수). 사람이 기억할 절차가 아니라, 도구가 남긴 기록과 git 태그에서 계산한다.
    /// 비교표 재확인(reference outdated가 기록), LLM 평가 대상 재확인(llm outdated가 기록), 마지막으로 v&lt;마일스톤&gt;.&lt;patch&gt; 태그.
    /// </summary>
    /// <summary>
    /// 마일스톤의 출시 태그(순수 함수). 출시 태그는 SemVer `v&lt;major&gt;.&lt;minor&gt;.&lt;patch&gt;`이고 마일스톤은 그 앞 두 자리다(ADR draft-release-publishing).
    /// 그래서 마일스톤 0.1은 v0.1.0, v0.1.1처럼 패치까지 붙은 태그로 닫힌다. 릴리스 워크플로와 MinVer가 같은 형식을 쓴다.
    /// </summary>
    internal static IEnumerable<string> MilestoneTags(string target, IEnumerable<string> tags) =>
        tags.Where(t => System.Text.RegularExpressions.Regex.IsMatch(t, $@"^v{System.Text.RegularExpressions.Regex.Escape(target)}\.(0|[1-9]\d*)$"));

    internal static IEnumerable<string> CloseObligations(string target, bool tagExists, string? matrixCheckedFor, IEnumerable<(string Id, string? CheckedFor)> llm, IEnumerable<string>? repoDrafts = null, bool tagOnMain = true, IEnumerable<string>? branches = null, string? githubCheckedFor = null)
    {
        // GitHub 설정은 저장소 밖에 있으므로, 이 마일스톤에서 github check로 원본과 같음을 확인했어야 한다.
        if (githubCheckedFor != target) yield return Rules.Tag(Rules.ReleaseClose, Msg.T("release.closeGithub", ("target", target)));
        // 열린 브랜치는 main 밖의 일이다. 병합하거나 닫아서 지운 뒤에 닫는다.
        foreach (var b in branches ?? []) yield return Rules.Tag(Rules.ReleaseClose, Msg.T("release.closeBranch", ("target", target), ("branch", b)));
        // 저장소(repo) 초안은 강제되기 전의 제안이다. 마일스톤을 넘겨 남지 않게, 닫기 전에 수락하거나 지운다.
        foreach (var d in repoDrafts ?? []) yield return Rules.Tag(Rules.ReleaseClose, Msg.T("release.closeDraft", ("target", target), ("draft", d)));
        if (matrixCheckedFor != target) yield return Rules.Tag(Rules.ReleaseClose, Msg.T("release.closeMatrix", ("target", target)));
        foreach (var (id, checkedFor) in llm.Where(x => x.CheckedFor != target))
            yield return Rules.Tag(Rules.ReleaseClose, Msg.T("release.closeLlm", ("target", target), ("id", id)));
        if (!tagExists) yield return Rules.Tag(Rules.ReleaseClose, Msg.T("release.closeTag", ("target", target)));
        // 출시는 main의 태그다. 브랜치에서 건 태그는 main의 역사에 없을 수 있다.
        else if (!tagOnMain) yield return Rules.Tag(Rules.ReleaseClose, Msg.T("release.closeTagOffMain", ("target", target)));
    }

    public static int ReleaseCheck(Args a)
    {
        a.Only("milestone");
        var roadmap = Quality.LoadRoadmap();
        var criteria = Quality.LoadCriteria();
        // 기본은 지금 마일스톤이다. 옵션 없이 돌린 사람과 에이전트가 같은 대상을 판정한다.
        var target = a.Get("milestone") ?? roadmap.Current ?? "";
        var targetOrder = Quality.Order(roadmap, target);
        if (targetOrder < 0) throw new ToolException(Msg.T("release.unknownMilestone", ("target", target), ("p", string.Join(", ", roadmap.Milestones.Select(m => m.Id)))));

        var due = criteria.Criteria
            .Where(c => c.Status != "retired" && Quality.Order(roadmap, c.Milestone) <= targetOrder)
            .OrderBy(c => Quality.Order(roadmap, c.Milestone)).ThenBy(c => c.Id, StringComparer.Ordinal)
            .ToList();
        var results = Quality.LoadResults();
        var (verdict, lines) = Verdict(due, results);
        var open = Matrix.Plan.OpenDesigns(Matrix.Matrix.Load(), roadmap, target);
        open.AddRange(Matrix.Plan.OpenEvidence(Ids.Ids.LoadAdrs([]), Matrix.Matrix.Load(), criteria, roadmap, target));
        lines.AddRange(open);
        if (open.Count > 0 && verdict == 0) verdict = 2;
        var matrix = Matrix.Matrix.Load();
        var tags = MilestoneTags(target, Proc.Capture("git", ["-C", Repo.Root, "tag", "--list", "v*"]).Out.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList();
        var tag = tags.Count > 0;
        var firstEnforcement = Ids.Ids.LoadAdrScopes().Where(s => s.Accept == Ids.Ids.FirstEnforcement).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var repoDrafts = Ids.Ids.LoadAdrs([]).Where(x => x.IsDraft && firstEnforcement.Contains(x.Scope)).Select(x => x.Path);
        var baseRef = Proc.Capture("git", ["-C", Repo.Root, "rev-parse", "-q", "--verify", "refs/remotes/origin/main"]).Code == 0 ? "refs/remotes/origin/main" : "refs/heads/main";
        var tagOnMain = tags.Any(t => Proc.Capture("git", ["-C", Repo.Root, "merge-base", "--is-ancestor", $"refs/tags/{t}^{{commit}}", baseRef]).Code == 0);
        var close = CloseObligations(target, tag, matrix.Assessment.CheckedFor, Llm.LlmCommands.SubjectsCheckedFor(), repoDrafts, tagOnMain, Hooks.RemoteBranches(), Github.GithubCommands.Load().CheckedFor).ToList();
        lines.AddRange(close);
        if (close.Count > 0 && verdict == 0) verdict = 2;
        Console.WriteLine(Msg.T("release.header", ("target", target), ("dueCount", due.Count), ("resultsCount", results.Count)));
        foreach (var l in lines) Console.WriteLine("  · " + l);
        Console.WriteLine(verdict switch { 0 => Msg.T("release.pass"), 1 => Msg.T("release.fail"), _ => Msg.T("release.workLeft") });
        return verdict;
    }
}
