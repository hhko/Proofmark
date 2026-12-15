using RepoTools.Core;
using RepoTools.Quality;

namespace RepoTools.Matrix;

/// <summary>
/// 마일스톤을 나누는 규칙(ADR 0017). 마일스톤은 손으로 고르는 목록이 아니라
/// 미션에서 기능까지의 연결(serves, requires, design, risks)에서 따라 나오는 결과이고, 이 검사가 그 연결을 지킨다.
/// R1 한 곳에서 정한다 · R2 의존 순서 · R3 설계는 함께 · R4 위험 먼저 · R5 증거로 닫는다 · R6 크기 예산 · R7 첫 마일스톤은 골격.
/// </summary>
internal static class Plan
{
    /// <summary>
    /// R6: 마일스톤 하나가 새로 여는 설계 묶음(수락되지 않은 ADR이 있는 묶음)의 최대 수.
    /// 측정한 값이 아니라 출발 가설이다. 0.2.0를 닫을 때 0.1.0과 0.2.0에 실제로 든 기간을 기준선으로 다시 정한다.
    /// </summary>
    public const int MaxOpenDesigns = 1;

    /// <summary>Serves에 쓸 수 있는 목표. 약속 ID는 roadmap.json promises에서 온다.</summary>
    public static readonly string[] Goals = ["mission", "vision", "parity"];

    static string Tag(string message) => Rules.Tag(Rules.MilestonePlan, message);

    public static IEnumerable<Feature> Planned(MatrixFile m) => m.Features.Where(f => f.Scope == "planned" && f.Milestone is not null);

    /// <summary>설계 묶음의 첫 마일스톤: 묶음에 든 기능 가운데 가장 이른 것. 기능이 없으면 null.</summary>
    public static string? Earliest(Design d, MatrixFile m, RoadmapFile r) =>
        Planned(m).Where(f => f.Design == d.Id).Select(f => f.Milestone!).OrderBy(x => Quality.Quality.Order(r, x)).FirstOrDefault();

    /// <summary>아직 열린 설계: 결정이 없거나, 수락되지 않은 초안이 하나라도 있다.</summary>
    public static bool IsOpen(Design d) => d.Adrs.Count == 0 || d.Adrs.Any(a => a.StartsWith("ADR draft-", StringComparison.Ordinal));

    /// <summary>experiments는 실험 ID에서 상태로. 실험 파일을 읽지 못한 문제는 experiments check가 따로 낸다.</summary>
    public static List<string> Lint(MatrixFile m, RoadmapFile r, CriteriaFile c, IReadOnlyDictionary<string, string> experiments)
    {
        List<string> problems = [];
        void P(string message) => problems.Add(Tag(message));
        int Order(string ms) => Quality.Quality.Order(r, ms);
        var planned = Planned(m).ToDictionary(f => f.Id, StringComparer.Ordinal);
        var criteria = c.Criteria.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var designs = (r.Designs ?? []).ToDictionary(d => d.Id, StringComparer.Ordinal);
        var goals = Goals.Concat(r.Promises.Select(p => p.Id)).ToHashSet(StringComparer.Ordinal);
        var current = r.Current is null ? -1 : Order(r.Current);

        foreach (var f in planned.Values)
        {
            void F(string message) => P($"{f.Id}: {message}");
            var at = Order(f.Milestone!);
            // R1: 기능의 마일스톤은 기능이 처음 생기는 때다. 연결한 기준은 그보다 이르게 요구할 수 없다.
            foreach (var id in f.Criteria ?? [])
                if (criteria.TryGetValue(id, out var x) && Order(x.Milestone) < at)
                    F(Msg.T("plan.criterionBeforeFeature", ("id", id), ("criterion", x.Milestone), ("milestone", f.Milestone)));
            // R2
            foreach (var id in f.Requires ?? [])
                if (!planned.TryGetValue(id, out var need)) F(Msg.T("plan.unknownRequire", ("id", id)));
                else if (Order(need.Milestone!) > at) F(Msg.T("plan.requireLater", ("id", id), ("required", need.Milestone), ("milestone", f.Milestone)));
            // R3
            if (f.Design is { } d && !designs.ContainsKey(d)) F(Msg.T("plan.unknownDesign", ("id", d)));
            // R4
            foreach (var id in f.Risks ?? [])
                if (!experiments.TryGetValue(id, out var status)) F(Msg.T("plan.unknownRisk", ("id", id)));
                else if (at <= current && status is not ("concluded" or "archived")) F(Msg.T("plan.riskOpen", ("id", id), ("status", status), ("milestone", f.Milestone)));
            // R5
            if (f.Serves is not { Count: > 0 }) F(Msg.T("plan.servesNothing"));
            foreach (var g in (f.Serves ?? []).Where(g => !goals.Contains(g))) F(Msg.T("plan.unknownGoal", ("goal", g), ("p", string.Join(", ", goals))));
        }

        foreach (var d in designs.Values.Where(d => Earliest(d, m, r) is null)) P(Msg.T("plan.emptyDesign", ("id", d.Id)));

        foreach (var ms in r.Milestones)
        {
            var added = planned.Values.Where(f => f.Milestone == ms.Id).ToList();
            if (added.Count == 0) continue;
            // R5: 새 기능을 내는 마일스톤은 고객 하나의 튜토리얼로 닫는다.
            if (ms.Tutorial is null || ms.Customers.Count == 0) P(Msg.T("plan.noTutorial", ("milestone", ms.Id)));
            // R6
            var open = designs.Values.Where(d => IsOpen(d) && Earliest(d, m, r) == ms.Id).Select(d => d.Id).ToList();
            if (open.Count > MaxOpenDesigns) P(Msg.T("plan.tooManyDesigns", ("milestone", ms.Id), ("count", open.Count), ("max", MaxOpenDesigns), ("p", string.Join(", ", open))));
        }

        // R7: 첫 마일스톤은 모든 약속과 미션을 얇게 관통한다.
        if (r.Milestones.FirstOrDefault(ms => planned.Values.Any(f => f.Milestone == ms.Id)) is { } first)
        {
            var served = planned.Values.Where(f => f.Milestone == first.Id).SelectMany(f => f.Serves ?? []).ToHashSet(StringComparer.Ordinal);
            foreach (var g in r.Promises.Select(p => p.Id).Prepend("mission").Where(g => !served.Contains(g)))
                P(Msg.T("plan.skeletonGap", ("milestone", first.Id), ("goal", g)));
        }
        return problems;
    }

    /// <summary>
    /// 머리말 evidence가 가리키는 항목의 마일스톤. crit:&lt;id&gt;는 폐기되지 않은 기준, feature:&lt;id&gt;는 계획된 기능이다.
    /// 항목이 없거나 마일스톤이 없으면 null(ADR 0020).
    /// </summary>
    public static string? EvidenceMilestone(string evidence, MatrixFile m, CriteriaFile c)
    {
        if (evidence.StartsWith(Ids.Ids.EvidenceCriterion, StringComparison.Ordinal))
            return c.Criteria.FirstOrDefault(x => x.Id == evidence[Ids.Ids.EvidenceCriterion.Length..] && x.Status != "retired")?.Milestone;
        if (evidence.StartsWith(Ids.Ids.EvidenceFeature, StringComparison.Ordinal))
            return Planned(m).FirstOrDefault(f => f.Id == evidence[Ids.Ids.EvidenceFeature.Length..])?.Milestone;
        return null;
    }

    /// <summary>출시 판정: 증거 항목의 마일스톤이 대상 마일스톤까지인 초안은 수락해야 한다. 남은 초안마다 한 줄.</summary>
    public static List<string> OpenEvidence(IEnumerable<Ids.Adr> adrs, MatrixFile m, CriteriaFile c, RoadmapFile r, string target)
    {
        var limit = Quality.Quality.Order(r, target);
        return [.. adrs
            .Where(a => a.IsDraft && a.Evidence.Length > 0 && EvidenceMilestone(a.Evidence, m, c) is { } e && Quality.Quality.Order(r, e) <= limit)
            .Select(a => Tag(Msg.T("plan.evidenceOpen", ("ref", a.Ref), ("evidence", a.Evidence), ("milestone", EvidenceMilestone(a.Evidence, m, c)))))];
    }

    /// <summary>그 마일스톤을 닫을 때 수락할 초안의 수: 그때 시작하는 묶음의 초안과, 증거 항목이 그 마일스톤에 있는 초안. 크기 예산의 기준선을 다시 잴 때 쓴다.</summary>
    public static int DraftsToAccept(IEnumerable<Ids.Adr> adrs, MatrixFile m, CriteriaFile c, RoadmapFile r, string milestone)
    {
        var drafts = adrs.Where(a => a.IsDraft).ToList();
        var bundled = (r.Designs ?? []).Where(d => Earliest(d, m, r) == milestone).SelectMany(d => d.Adrs).ToHashSet(StringComparer.Ordinal);
        return drafts.Count(a => bundled.Contains(a.Ref) || (a.Evidence.Length > 0 && EvidenceMilestone(a.Evidence, m, c) == milestone));
    }

    /// <summary>R3 출시 판정: 대상 마일스톤까지 시작한 설계 묶음은 결정이 모두 수락되어 있어야 한다. 남은 묶음마다 한 줄.</summary>
    public static List<string> OpenDesigns(MatrixFile m, RoadmapFile r, string target)
    {
        var limit = Quality.Quality.Order(r, target);
        return [.. (r.Designs ?? [])
            .Where(d => IsOpen(d) && Earliest(d, m, r) is { } e && Quality.Quality.Order(r, e) <= limit)
            .Select(d => Tag(Msg.T("plan.designOpen", ("id", d.Id), ("milestone", Earliest(d, m, r)), ("p", d.Adrs.Count == 0 ? "-" : string.Join(", ", d.Adrs)))))];
    }
}
