using RepoTools.Core;
using QualityData = RepoTools.Quality.Quality;

namespace RepoTools.Experiments;

/// <summary>실험 검사와 색인 생성.</summary>
internal static class ExperimentsCommands
{
    /// <summary>실험 규칙, 로드맵이 가리키는 실험 ID의 존재, 생성 색인의 일치를 검사한다. 경고는 실패로 세지 않는다.</summary>
    public static int Check(Args a)
    {
        a.Only();
        List<string> problems = [];
        List<string> warnings = [];
        var all = Experiments.LoadAll(problems);
        var criteriaIds = QualityData.LoadCriteria().Criteria.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        Experiments.Lint(all, criteriaIds, DateOnly.FromDateTime(DateTime.Today), problems, warnings);

        var ids = all.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var m in QualityData.LoadRoadmap().Milestones)
            foreach (var x in (m.Experiments ?? []).Where(x => !ids.Contains(x)))
                problems.Add(Msg.T("exp.roadmapUnknown", ("mId", m.Id), ("x", x)));

        foreach (var e in all.Where(e => !e.Folder.Contains("/archive/", StringComparison.Ordinal)))
            problems.AddRange(Llm.LlmCommands.HarnessProblems(e.Id, e.Llm, Llm.LlmCommands.CodeFiles(e.Folder)));

        var rendered = Repo.P(Experiments.RenderedPath);
        if (!File.Exists(rendered) || File.ReadAllText(rendered).ReplaceLineEndings("\n") != Experiments.Render(all))
            problems.Add(Msg.T("exp.renderStale", ("renderedPath", Experiments.RenderedPath)));

        foreach (var p in problems) Console.WriteLine("✗ " + p);
        foreach (var w in warnings) Console.WriteLine("⚠ " + w);
        var byStatus = string.Join(", ", all.GroupBy(e => e.Status).Select(g => $"{g.Key} {g.Count()}"));
        Console.WriteLine(problems.Count == 0
            ? Msg.T("exp.ok", ("allCount", all.Count), ("p", (all.Count > 0 ? ": " + byStatus : "")))
            : Msg.T("exp.problems", ("problemsCount", problems.Count)));
        return problems.Count == 0 ? 0 : 1;
    }

    public static int Render(Args a)
    {
        a.Only("dry-run");
        List<string> problems = [];
        var all = Experiments.LoadAll(problems);
        if (problems.Count > 0) throw new ToolException(Msg.T("exp.loadFailed") + string.Join("; ", problems));
        Console.WriteLine("> write " + Experiments.RenderedPath);
        if (!a.Has("dry-run")) File.WriteAllText(Repo.P(Experiments.RenderedPath), Experiments.Render(all));
        return 0;
    }

}
