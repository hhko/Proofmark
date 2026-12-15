using System.Text;
using RepoTools.Core;
using RepoTools.Quality;
using RepoTools.Reference;

namespace RepoTools.Matrix;

/// <summary>
/// README의 기능 비교 구역과 docs/feature-matrix.md 생성. 저장소 문서를 쓰는 코드라 문장은 한국어로 고정이다(Msg.cs 머리 주석).
/// </summary>
internal static class MatrixDoc
{
    public const string ReadmePath = "README.md";
    public const string DocPath = "docs/feature-matrix.md";
    public const string RegionStart = "<!-- generated:features 원본: ssot/feature-matrix.json, results/ → dotnet tasks.cs -- matrix render. 직접 편집하지 마세요. -->";
    public const string RegionEnd = "<!-- /generated:features -->";
    public const string GoalStart = "<!-- generated:goal-measures 원본: ssot/roadmap.json, ssot/release-criteria.json, results/ → dotnet tasks.cs -- matrix render. 직접 편집하지 마세요. -->";
    public const string GoalEnd = "<!-- /generated:goal-measures -->";

    static string Cell(string? s) => (s ?? "").Replace("|", "\\|").Replace("\n", " ");

    static string Target(Feature f) => f.Scope switch
    {
        "planned" => f.Milestone!,
        "later" => "1.0.0 이후",
        "out" => "범위 밖",
        _ => "**미정**",
    };

    static string Ours(Feature f, List<Result> results)
    {
        var (passed, linked) = Matrix.Ours(f, results);
        if (linked == 0) return f.Scope == "planned" ? "○ 기준 없음" : "○";
        var mark = passed == linked ? "●" : passed > 0 ? "◐" : "○";
        return $"{mark} {passed}/{linked}";
    }

    static string Head(MatrixPackage p, SourcesFile sources) =>
        p.Version is { } v ? $"{p.Name} {v}" : $"{p.Name} @{Commit(p, sources)}";

    static string Commit(MatrixPackage p, SourcesFile sources) =>
        sources.Repos.FirstOrDefault(r => r.Dir == p.Reference)?.Commit[..7] ?? "?";

    static string Current(RoadmapFile r) =>
        r.Milestones.FirstOrDefault(m => m.Id == r.Current) is { } m ? $"`{m.Id}` {m.Name}" : $"`{r.Current}`";

    static string Legend(MatrixFile m, string doc) =>
        $"기호: ● 충실, ◐ 일부만 또는 제약 있음, ○ 없음, – 해당 없음. Proofmark 칸은 연결된 출시 기준 가운데 {Links.Link("results/", doc, Links.Tracked)}가 통과로 기록한 기준의 수입니다. 다른 패키지 칸은 {m.Assessment.Date}에 메인테이너가 조사해 판단했습니다({Links.Link(m.Assessment.Source, doc, Links.Tracked)}).\n";

    static void Table(StringBuilder sb, MatrixFile m, List<MatrixPackage> packages, List<Result> results, SourcesFile sources, bool full)
    {
        sb.Append("| 기능 | Proofmark 지금 | Proofmark 1.0.0 목표 |");
        foreach (var p in packages) sb.Append($" {Cell(Head(p, sources))} |");
        if (full) sb.Append(" 기준 | 메모 |");
        sb.Append('\n').Append("|---|---|---|").Append(string.Concat(packages.Select(_ => "---|")));
        if (full) sb.Append("---|---|");
        sb.Append('\n');
        foreach (var f in m.Features)
        {
            var name = f.Catalog is { } c ? $"{f.Name} ({c})" : $"{f.Name} (신규)";
            sb.Append($"| {Cell(name)} | {Ours(f, results)} | {Target(f)} |");
            foreach (var p in packages) sb.Append($" {Cell(f.Cells.GetValueOrDefault(p.Reference))} |");
            if (full) sb.Append($" {string.Join(", ", (f.Criteria ?? []).Select(x => $"`crit:{x}`"))} | {Cell(f.Note)} |");
            sb.Append('\n');
        }
    }

    static void Measurements(StringBuilder sb, MatrixFile m, bool full)
    {
        if (m.Measurements.Count == 0) return;
        sb.Append(full ? "| 측정 | 대상 | Proofmark | 비교 | 출처 | 메모 |\n|---|---|---|---|---|---|\n" : "| 측정 | 대상 | Proofmark | 비교 | 출처 |\n|---|---|---|---|---|\n");
        foreach (var x in m.Measurements)
        {
            var subject = x.Subject == "experiment" ? "실험 엔진(제품 아님)" : "제품";
            var others = x.Others.Count == 0 ? "–" : string.Join("; ", x.Others.Select(o => $"{o.Package} {o.Version}{(o.Settings is null ? "" : $" ({o.Settings})")}: {o.Value}"));
            sb.Append($"| {Cell(x.Question)} | {subject} | {Cell(x.Proofmark)} | {Cell(others)} | `exp:{x.Experiment}` · {x.Commit} · {x.Date} |");
            if (full) sb.Append($" {Cell(x.Note)} |");
            sb.Append('\n');
        }
    }

    /// <summary>README의 요약 구역 본문: 지금 마일스톤, 요약 패키지만의 비교표, 측정값.</summary>
    public static string Summary(MatrixFile m, RoadmapFile roadmap, List<Result> results, SourcesFile sources)
    {
        var sb = new StringBuilder();
        sb.Append($"지금 마일스톤: {Current(roadmap)}.\n\n");
        Table(sb, m, [.. m.Packages.Where(p => p.Summary)], results, sources, full: false);
        sb.Append('\n').Append(Legend(m, ReadmePath));
        sb.Append("\n측정한 값과 그 출처입니다.\n\n");
        Measurements(sb, m, full: false);
        sb.Append($"\n패키지 {m.Packages.Count}개 전체와 비교 버전, 고정 커밋, 기준 연결은 {Links.Link(DocPath, ReadmePath, Links.Tracked)}에 있습니다.\n");
        return sb.ToString();
    }

    /// <summary>docs/feature-matrix.md 전체.</summary>
    public static string Full(MatrixFile m, RoadmapFile roadmap, List<Result> results, SourcesFile sources)
    {
        var sb = new StringBuilder($"<!-- 생성됨: {Matrix.Path}, results/ → dotnet tasks.cs -- matrix render. 직접 편집하지 마세요. -->\n# 기능 비교\n\n");
        sb.Append($"지금 마일스톤: {Current(roadmap)}.\n\n");
        sb.Append("## 비교 버전\n\n평가 방법: ").Append(m.Assessment.Method).Append("\n\n| 패키지 | 언어 | 버전 | 고정 커밋 | 참조 폴더 |\n|---|---|---|---|---|\n");
        foreach (var p in m.Packages)
            sb.Append($"| {Cell(p.Name)} | {Cell(p.Language)} | {p.Version ?? "기록 없음"} | {Commit(p, sources)} | `{p.Reference}` |\n");
        sb.Append("\n상류에 새 버전이 나왔는지는 `dotnet tasks.cs -- reference outdated`로 봅니다(네트워크 필요, doctor에 들지 않음). 재평가는 마일스톤을 닫을 때 합니다.\n\n## 기능\n\n");
        Table(sb, m, m.Packages, results, sources, full: true);
        sb.Append('\n').Append(Legend(m, DocPath));
        sb.Append("\n## 측정값\n\n");
        Measurements(sb, m, full: true);
        return sb.ToString();
    }

    /// <summary>README의 생성 구역 하나를 채운다. 구역 표식이 없으면 null.</summary>
    public static string? Fill(string doc, string start, string end, string body)
    {
        var a = doc.IndexOf(start, StringComparison.Ordinal);
        var b = doc.IndexOf(end, StringComparison.Ordinal);
        if (a < 0 || b < a) return null;
        return doc[..(a + start.Length)] + "\n" + body + doc[b..];
    }

    /// <summary>README의 두 생성 구역(목표 지표, 기능 비교)을 채운다. 어느 하나라도 표식이 없으면 null.</summary>
    public static string? FillReadme(string doc, MatrixFile m, RoadmapFile roadmap, CriteriaFile criteria, List<Result> results, SourcesFile sources) =>
        Fill(doc, GoalStart, GoalEnd, Goals(roadmap, criteria, results)) is { } withGoals
            ? Fill(withGoals, RegionStart, RegionEnd, Summary(m, roadmap, results, sources))
            : null;

    /// <summary>미션, 비전, 세 가지 약속을 재는 기준과 그 현재 판정(results/의 마지막 기록).
    /// 미션과 비전은 roadmap.json의 goalMeasures가, 약속은 각 기준의 promise가 연결을 소유한다.</summary>
    public static string Goals(RoadmapFile roadmap, CriteriaFile criteria, List<Result> results)
    {
        Dictionary<string, Result> last = [with(StringComparer.Ordinal)];
        foreach (var r in results) last[r.Criterion] = r;
        var status = new Dictionary<string, string> { ["proposed"] = "제안", ["hypothesis"] = "가설", ["evidenced"] = "근거 있음", ["retired"] = "폐기" };
        var sb = new StringBuilder("| 목표 | 기준 | 질문 | 마일스톤 | 통과 기준 | 문턱 근거 | 지금 판정 |\n|---|---|---|---|---|---|---|\n");
        void Row(string goal, Criterion c)
        {
            var verdict = last.TryGetValue(c.Id, out var r) ? $"{r.Verdict} ({r.Date}, {r.Commit})" : "측정 안 함";
            sb.Append($"| {goal} | `crit:{c.Id}` | {Cell(c.Question)} | {c.Milestone} | {Cell(c.Threshold)} | {status.GetValueOrDefault(c.Status, c.Status)} | {verdict} |\n");
        }
        foreach (var g in roadmap.GoalMeasures ?? [])
            foreach (var c in g.Criteria.Select(id => criteria.Criteria.First(x => x.Id == id)))
                Row(g.Goal == "mission" ? "미션" : "비전", c);
        for (var n = 0; n < roadmap.Promises.Count; n++)
            foreach (var c in criteria.Criteria.Where(x => x.Promise == roadmap.Promises[n].Id && x.Status != "retired"))
                Row($"약속 {n + 1}", c);
        return sb.ToString();
    }
}
