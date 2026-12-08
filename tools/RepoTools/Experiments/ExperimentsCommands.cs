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
        var problems = new List<string>();
        var warnings = new List<string>();
        var all = Experiments.LoadAll(problems);
        var criteriaIds = QualityData.LoadCriteria().Criteria.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        Experiments.Lint(all, criteriaIds, DateOnly.FromDateTime(DateTime.Today), problems, warnings);

        var ids = all.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var m in QualityData.LoadRoadmap().Milestones)
            foreach (var x in (m.Experiments ?? []).Where(x => !ids.Contains(x)))
                problems.Add($"roadmap {m.Id}: 없는 실험 '{x}'");

        var rendered = Repo.P(Experiments.RenderedPath);
        if (!File.Exists(rendered) || File.ReadAllText(rendered).ReplaceLineEndings("\n") != Experiments.Render(all))
            problems.Add($"{Experiments.RenderedPath}가 원본과 다릅니다 (experiments render)");

        foreach (var p in problems) Console.WriteLine("✗ " + p);
        foreach (var w in warnings) Console.WriteLine("⚠ " + w);
        var byStatus = string.Join(", ", all.GroupBy(e => e.Status).Select(g => $"{g.Key} {g.Count()}"));
        Console.WriteLine(problems.Count == 0
            ? $"experiments: 모두 정상 (실험 {all.Count}개{(all.Count > 0 ? ": " + byStatus : "")}, 다음 번호 {NextNumber(all):D4})"
            : $"experiments: 문제 {problems.Count}건");
        return problems.Count == 0 ? 0 : 1;
    }

    public static int Render(Args a)
    {
        a.Only("dry-run");
        var problems = new List<string>();
        var all = Experiments.LoadAll(problems);
        if (problems.Count > 0) throw new ToolException("실험을 읽지 못했습니다: " + string.Join("; ", problems));
        Console.WriteLine("> write " + Experiments.RenderedPath);
        if (!a.Has("dry-run")) File.WriteAllText(Repo.P(Experiments.RenderedPath), Experiments.Render(all));
        return 0;
    }

    static int NextNumber(List<Experiment> all) =>
        all.Count == 0 ? 1 : all.Max(e => int.Parse(Path.GetFileName(e.Folder)[..4])) + 1;
}
