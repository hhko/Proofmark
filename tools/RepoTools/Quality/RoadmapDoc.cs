using System.Text;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Quality;

/// <summary>
/// ssot/roadmap.md는 부분 생성 문서다. 사람이 쓴 문장은 그대로 두고,
/// &lt;!-- generated:NAME --&gt; 와 &lt;!-- /generated:NAME --&gt; 사이만 roadmap.json, release-criteria.json에서 채운다.
/// </summary>
internal static partial class RoadmapDoc
{
    [GeneratedRegex(@"<!-- generated:(?<name>[a-z-]+) -->\n(?<body>.*?)<!-- /generated:\k<name> -->", RegexOptions.Singleline)]
    private static partial Regex Region();

    public static readonly string[] Sections = ["customers", "milestones", "designs", "criteria"];

    /// <summary>문서의 생성 구역을 모두 다시 채운 결과. 없는 구역이나 모르는 구역은 오류.</summary>
    public static string Fill(string document, RoadmapFile roadmap, CriteriaFile criteria, Matrix.MatrixFile matrix)
    {
        var text = document.ReplaceLineEndings("\n");
        var found = Region().Matches(text).Select(m => m.Groups["name"].Value).ToList();
        var missing = Sections.Except(found).ToList();
        if (missing.Count > 0) throw new ToolException($"{Quality.RoadmapDocPath}에 생성 구역이 없습니다: {string.Join(", ", missing)}");
        var unknown = found.Except(Sections).ToList();
        if (unknown.Count > 0) throw new ToolException($"{Quality.RoadmapDocPath}에 모르는 생성 구역: {string.Join(", ", unknown)}");
        return Region().Replace(text, m =>
        {
            var name = m.Groups["name"].Value;
            var body = name switch
            {
                "customers" => Customers(roadmap),
                "milestones" => Milestones(roadmap, criteria, matrix),
                "designs" => Designs(roadmap, matrix),
                _ => Criteria(roadmap, criteria),
            };
            return $"<!-- generated:{name} -->\n{body}<!-- /generated:{name} -->";
        });
    }

    static string Cell(string? s) => (s ?? "").Replace("|", "\\|").Replace("\n", " ");

    static string Customers(RoadmapFile r)
    {
        var sb = new StringBuilder("| ID | 고객 | 무엇으로 성공을 판단하나 |\n|---|---|---|\n");
        foreach (var c in r.Customers) sb.Append($"| `cust:{c.Id}` | {Cell(c.Name)} | {Cell(c.Success)} |\n");
        return sb.ToString();
    }

    static string Feature(Matrix.Feature f) => f.Catalog is null ? f.Name : $"{f.Name}({f.Catalog})";

    /// <summary>
    /// 범위는 손으로 쓰지 않는다. 새 기능은 feature-matrix.json에서 그 마일스톤에 처음 생기는 기능이고,
    /// 크기는 새 기능, 새 기준, 새로 여는 설계 묶음의 수다(ADR 0017의 R6). 그 마일스톤에서 수락할 결정의 수도 보인다.
    /// 판정은 묶음 수로만 하고, 결정 수는 크기 예산을 다시 잴 때의 기록이다(ADR 0020).
    /// </summary>
    static string Milestones(RoadmapFile r, CriteriaFile cf, Matrix.MatrixFile mf)
    {
        var adrs = Ids.Ids.LoadAdrs([]);
        var sb = new StringBuilder("| 버전 | 이름 | 늘리는 증거 | 새 기능 | 튜토리얼 | 약속 | 고객 | 새 기준 | 크기 |\n|---|---|---|---|---|---|---|---|---|\n");
        foreach (var m in r.Milestones)
        {
            var ids = cf.Criteria.Where(c => c.Milestone == m.Id && c.Status != "retired").Select(c => $"`{c.Id}`").ToList();
            var features = Matrix.Plan.Planned(mf).Where(f => f.Milestone == m.Id).ToList();
            var open = (r.Designs ?? []).Count(d => Matrix.Plan.IsOpen(d) && Matrix.Plan.Earliest(d, mf, r) == m.Id);
            var promises = string.Join(", ", m.Promises.Select(p => $"`promise:{p}`"));
            var tutorial = m.Tutorial is { } t ? $"{Quality.TutorialLabel(r, t.Id)} `tut:{t.Id}` {t.Title}: {t.Summary}" : "";
            var added = string.Join(", ", features.Select(Feature).Concat((m.Experiments ?? []).Select(x => $"`exp:{x}`")));
            var size = features.Count + ids.Count == 0 ? "" : $"기능 {features.Count} · 기준 {ids.Count} · 새 설계 {open} · 수락할 결정 {Matrix.Plan.DraftsToAccept(adrs, mf, cf, r, m.Id)}";
            sb.Append($"| {m.Id} | {Cell(m.Name)} | {Cell(m.Goal)} | {Cell(added)} | {Cell(tutorial)} | {promises} | {string.Join(", ", m.Customers.Select(c => $"`cust:{c}`"))} | {string.Join(", ", ids)} | {size} |\n");
        }
        if (r.Later is { Count: > 0 }) sb.Append($"\n1.0.0 이후 후보: {string.Join(", ", r.Later)}.\n");
        return sb.ToString();
    }

    /// <summary>설계 묶음: 결정(ADR), 묶음에 든 기능, 첫 마일스톤. 결정은 첫 마일스톤을 닫기 전에 수락한다(R3).</summary>
    static string Designs(RoadmapFile r, Matrix.MatrixFile mf)
    {
        var sb = new StringBuilder("| ID | 설계 묶음 | 결정 | 기능 | 첫 마일스톤 |\n|---|---|---|---|---|\n");
        foreach (var d in (r.Designs ?? []).OrderBy(d => Quality.Order(r, Matrix.Plan.Earliest(d, mf, r) ?? "")))
        {
            var features = Matrix.Plan.Planned(mf).Where(f => f.Design == d.Id).OrderBy(f => Quality.Order(r, f.Milestone!)).Select(f => $"{Feature(f)} {f.Milestone}");
            var adrs = d.Adrs.Count == 0 ? "아직 없음" : string.Join(", ", d.Adrs.Select(a => $"`{a}`"));
            sb.Append($"| `{d.Id}` | {Cell(d.Name)} | {adrs} | {Cell(string.Join(", ", features))} | {Matrix.Plan.Earliest(d, mf, r)} |\n");
        }
        return sb.ToString();
    }

    static string Criteria(RoadmapFile r, CriteriaFile cf)
    {
        var sb = new StringBuilder();
        var statusLabel = new Dictionary<string, string> { ["proposed"] = "제안", ["hypothesis"] = "가설", ["evidenced"] = "근거 있음", ["retired"] = "폐기" };
        foreach (var group in cf.Criteria.GroupBy(c => c.Category))
        {
            sb.Append($"\n### {group.Key}\n\n| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |\n|---|---|---|---|---|---|\n");
            foreach (var c in group.OrderBy(c => Quality.Order(r, c.Milestone)).ThenBy(c => c.Id, StringComparer.Ordinal))
            {
                var threshold = c.Rule == "relative" ? $"{c.Threshold} (대비 {c.Baseline})" : c.Threshold;
                var status = statusLabel.GetValueOrDefault(c.Status, c.Status) + (c.ReviewWhen is null ? "" : $" · 재검토: {c.ReviewWhen}");
                var where = (c.Instrument is null ? "" : $"`{c.Instrument}` · ") + c.Cadence + (c.SubjectRequired ? " · LLM" : "");
                sb.Append($"| `{c.Id}` | {c.Milestone} | {Cell(c.Question)} | {Cell(threshold)} | {Cell(status)} | {Cell(where)} |\n");
            }
        }
        return sb.ToString().TrimStart('\n');
    }
}
