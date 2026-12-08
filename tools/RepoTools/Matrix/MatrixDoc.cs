using System.Text;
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
    public const string RegionStart = "<!-- generated:features -->";
    public const string RegionEnd = "<!-- /generated:features -->";

    static string Cell(string? s) => (s ?? "").Replace("|", "\\|").Replace("\n", " ");

    static string Target(Feature f) => f.Scope switch
    {
        "planned" => f.Milestone!,
        "later" => "1.0 이후",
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

    static string Legend(MatrixFile m) =>
        $"기호: ● 충실 · ◐ 부분이나 제약 · ○ 없음 · – 해당 없음. Proofmark 칸은 연결된 출시 기준 가운데 `results/`에 통과로 기록된 수이고(손으로 쓰지 않음), 다른 패키지 칸은 {m.Assessment.Date}의 정성 판단입니다(`{m.Assessment.Source}`).\n";

    static void Table(StringBuilder sb, MatrixFile m, List<MatrixPackage> packages, List<Result> results, SourcesFile sources, bool full)
    {
        sb.Append("| 기능 | Proofmark 지금 | 1.0 목표 |");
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
        sb.Append($"지금 마일스톤: {Current(roadmap)}. 생성 구역입니다. 원본은 `{Matrix.Path}`이고 `dotnet tasks.cs -- matrix render`로 만듭니다.\n\n");
        Table(sb, m, [.. m.Packages.Where(p => p.Summary)], results, sources, full: false);
        sb.Append('\n').Append(Legend(m));
        sb.Append("\n측정값:\n\n");
        Measurements(sb, m, full: false);
        sb.Append($"\n패키지 {m.Packages.Count}개 전체, 비교 버전과 고정 커밋, 기준 연결: `{DocPath}`.\n");
        return sb.ToString();
    }

    /// <summary>docs/feature-matrix.md 전체.</summary>
    public static string Full(MatrixFile m, RoadmapFile roadmap, List<Result> results, SourcesFile sources)
    {
        var sb = new StringBuilder("# 기능 비교\n\n");
        sb.Append($"생성 문서입니다. 고치지 말고 `{Matrix.Path}`를 고친 뒤 `dotnet tasks.cs -- matrix render`를 돌립니다. 지금 마일스톤: {Current(roadmap)}.\n\n");
        sb.Append("## 비교 버전\n\n평가 방법: ").Append(m.Assessment.Method).Append("\n\n| 패키지 | 언어 | 버전 | 고정 커밋 | 참조 폴더 |\n|---|---|---|---|---|\n");
        foreach (var p in m.Packages)
            sb.Append($"| {Cell(p.Name)} | {Cell(p.Language)} | {p.Version ?? "기록 없음"} | {Commit(p, sources)} | `{p.Reference}` |\n");
        sb.Append("\n상류에 새 버전이 나왔는지는 `dotnet tasks.cs -- reference outdated`로 봅니다(네트워크 필요, doctor에 들지 않음). 재평가는 마일스톤을 닫을 때 합니다.\n\n## 기능\n\n");
        Table(sb, m, m.Packages, results, sources, full: true);
        sb.Append('\n').Append(Legend(m));
        sb.Append("\n## 측정값\n\n");
        Measurements(sb, m, full: true);
        return sb.ToString();
    }

    /// <summary>README의 생성 구역을 채운다. 구역 표식이 없으면 null.</summary>
    public static string? FillReadme(string doc, string body)
    {
        var a = doc.IndexOf(RegionStart, StringComparison.Ordinal);
        var b = doc.IndexOf(RegionEnd, StringComparison.Ordinal);
        if (a < 0 || b < a) return null;
        return doc[..(a + RegionStart.Length)] + "\n" + body + doc[b..];
    }
}
