using RepoTools.Core;

namespace RepoTools.Quality;

/// <summary>로드맵 문서 생성과 검사, 기준 lint, 출시 판정(release check).</summary>
internal static class QualityCommands
{
    public static int RoadmapRender(Args a)
    {
        a.Only("dry-run");
        var path = Repo.P(Quality.RoadmapDocPath);
        var filled = RoadmapDoc.Fill(File.ReadAllText(path), Quality.LoadRoadmap(), Quality.LoadCriteria());
        Console.WriteLine("> write " + Quality.RoadmapDocPath + " (생성 구역만)");
        if (!a.Has("dry-run")) File.WriteAllText(path, filled);
        return 0;
    }

    public static int RoadmapCheck(Args a)
    {
        a.Only();
        var path = Repo.P(Quality.RoadmapDocPath);
        var current = File.ReadAllText(path).ReplaceLineEndings("\n");
        var ok = RoadmapDoc.Fill(current, Quality.LoadRoadmap(), Quality.LoadCriteria()) == current;
        Console.WriteLine(ok ? "roadmap: 생성 구역이 원본과 일치" : $"✗ {Quality.RoadmapDocPath}의 생성 구역이 원본과 다릅니다 (roadmap render)");
        return ok ? 0 : 1;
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
            catch (ToolException) { skipped = " · 마지막 커밋의 형식이 달라 변경 규칙은 이번만 건너뜀(형식 이전)"; }
        var problems = Quality.Lint(roadmap, current, previous);
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        var byStatus = string.Join(", ", current.Criteria.GroupBy(c => c.Status).OrderBy(g => Array.IndexOf(Quality.Statuses, g.Key)).Select(g => $"{g.Key} {g.Count()}"));
        Console.WriteLine(problems.Count == 0
            ? $"criteria: 모두 정상 (기준 {current.Criteria.Count}개: {byStatus}){(code != 0 ? " · 마지막 커밋이 없어 변경 규칙은 건너뜀" : skipped)}"
            : $"criteria: 문제 {problems.Count}건");
        return problems.Count == 0 ? 0 : 1;
    }

    /// <summary>
    /// 출시 판정. 대상 마일스톤까지 통과해야 할 기준마다 판정을 낸다.
    /// 지금은 측정 장비가 없으므로 모든 기준이 not-measured다. 판정 형태 {id, verdict, evidence[]}는 0.2 JSON 리포트의 초안이다.
    /// exit: 0 모두 통과 · 1 실패 있음 · 2 남은 작업(측정 안 됨)
    /// </summary>
    public static int ReleaseCheck(Args a)
    {
        a.Only("milestone");
        var roadmap = Quality.LoadRoadmap();
        var criteria = Quality.LoadCriteria();
        var target = a.Get("milestone") ?? "1.0";
        var targetOrder = Quality.Order(roadmap, target);
        if (targetOrder < 0) throw new ToolException($"없는 마일스톤: {target} ({string.Join(", ", roadmap.Milestones.Select(m => m.Id))})");

        var due = criteria.Criteria
            .Where(c => c.Status != "retired" && Quality.Order(roadmap, c.Milestone) <= targetOrder)
            .OrderBy(c => Quality.Order(roadmap, c.Milestone)).ThenBy(c => c.Id, StringComparer.Ordinal)
            .ToList();
        Console.WriteLine($"release check: {target}까지 통과해야 할 기준 {due.Count}개");
        foreach (var c in due)
            Console.WriteLine($"  · {c.Id,-30} {c.Milestone,-6} {c.Status,-10} not-measured ({(c.Instrument is null ? "측정 장비 미정" : "측정 장비 미구현: " + c.Instrument)})");
        var hypotheses = due.Count(c => c.Status is "proposed" or "hypothesis");
        Console.WriteLine($"판정: 남은 작업 (측정 0/{due.Count}, 가설·제안 상태 {hypotheses}개)");
        return due.Count == 0 ? 0 : 2;
    }
}
