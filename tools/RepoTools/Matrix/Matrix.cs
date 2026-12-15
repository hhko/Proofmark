using System.Text.Json;
using System.Text.Json.Serialization;
using RepoTools.Core;
using RepoTools.Quality;
using RepoTools.Reference;

namespace RepoTools.Matrix;

/// <summary>ssot/feature-matrix.json: 기능마다 Proofmark의 계획과 다른 PBT 패키지의 제공 수준, 그리고 측정값의 단일 원천.</summary>
internal sealed record MatrixFile(int SchemaVersion, Assessment Assessment, List<MatrixPackage> Packages, List<Feature> Features, List<Measurement> Measurements);

/// <summary>다른 패키지 칸을 언제, 무엇으로 평가했는지. 칸 하나하나가 아니라 평가 한 번에 근거가 붙는다.</summary>
/// <param name="CheckedFor">reference outdated가 모든 비교 대상이 최신임을 확인한 마일스톤(도구가 기록). release check가 닫기 의무로 본다.</param>
internal sealed record Assessment(string Date, string Source, string Method, string? CheckedFor = null);

/// <summary>
/// 비교 대상. Reference는 ssot/references.json의 dir이고, 고정 커밋은 거기서 온다. Version은 패키지 관리자의 버전(모르면 없음).
/// Registry는 새 버전을 조회할 곳(nuget:Id, pypi:id, crates:id, npm:id). 없으면 상류 git 태그로 조회한다.
/// Dotnet이면 .NET 동등성 규칙에 든다.
/// </summary>
internal sealed record MatrixPackage(string Reference, string Name, string Language, bool Summary, bool Dotnet, string? Version = null, string? Registry = null);

/// <summary>
/// 기능 하나. Scope: planned(Milestone 필수) · later(roadmap.json later의 항목) · undecided(결정 없음) · out(범위 밖, 이유 필수).
/// Milestone은 기능이 처음(얇게라도) 생기는 마일스톤이고, 깊이는 연결한 기준의 마일스톤이 정한다.
/// 계획 연결(Plan이 검사): Serves는 기여하는 목표(mission, vision, parity, 약속 ID), Requires는 먼저 있어야 하는 기능,
/// Design은 함께 설계하는 묶음(roadmap.json designs), Risks는 먼저 결론 나야 하는 실험.
/// </summary>
internal sealed record Feature(
    string Id,
    string Name,
    string Scope,
    Dictionary<string, string> Cells,
    string? Catalog = null,
    string? Milestone = null,
    string? RoadmapLater = null,
    List<string>? Criteria = null,
    string? Note = null,
    List<string>? Serves = null,
    List<string>? Requires = null,
    string? Design = null,
    List<string>? Risks = null);

/// <summary>정량 비교 한 건. Subject가 experiment면 실험 엔진(Experiment slug)의 값이고 제품의 값이 아니다.</summary>
internal sealed record Measurement(string Id, string Question, string Subject, string Experiment, string Commit, string Date, string Proofmark, List<MeasuredOther> Others, string? Note = null);

internal sealed record MeasuredOther(string Package, string Version, string Value, string? Settings = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(MatrixFile))]
internal sealed partial class MatrixJson : JsonSerializerContext;

internal static class Matrix
{
    public const string Path = "ssot/feature-matrix.json";
    public static readonly string[] Scopes = ["planned", "later", "undecided", "out"];
    static readonly string[] Levels = ["●", "◐", "○", "–"];

    /// <summary>
    /// .NET 동등성 규칙: .NET 패키지 가운데 이만큼이 충실(●)한 기능은 1.0.0 범위(planned)여야 한다.
    /// "협업 기능이 없어도 독립 PBT로서 제값을 한다"(README)의 정량 정의다(ADR 0014).
    /// </summary>
    public const int ParityMinimum = 2;

    public static MatrixFile Load(string? text = null)
    {
        var file = Repo.P(Path);
        if (text is null && !File.Exists(file)) throw new ToolException(Path + Msg.T("file.missing"));
        try { return JsonSerializer.Deserialize(text ?? File.ReadAllText(file), MatrixJson.Default.MatrixFile) ?? throw new ToolException(Path + Msg.T("file.cannotRead")); }
        catch (JsonException e) { throw new ToolException(Path + Msg.T("file.badFormat") + e.Message); }
    }

    /// <summary>
    /// Proofmark 칸: 연결된 기준 가운데 results/의 마지막 기록이 pass인 수. 손으로 쓰지 않는다.
    /// 반환 (통과 수, 연결된 기준 수).
    /// </summary>
    public static (int Passed, int Linked) Ours(Feature f, List<Result> results)
    {
        Dictionary<string, string> last = [with(StringComparer.Ordinal)];
        foreach (var r in results) last[r.Criterion] = r.Verdict;
        var linked = f.Criteria ?? [];
        return (linked.Count(c => last.GetValueOrDefault(c) == "pass"), linked.Count);
    }

    /// <summary>원본 자체의 규칙. 다른 원본(로드맵, 기준, 참조 소스)과 맞는지도 본다.</summary>
    public static List<string> Lint(MatrixFile m, RoadmapFile roadmap, CriteriaFile criteria, SourcesFile sources)
    {
        List<string> problems = [];
        void P(string message) => problems.Add(Core.Rules.Tag(Core.Rules.MatrixData, message));
        if (m.SchemaVersion != 1) P(Msg.T("matrix.schemaVersion", ("schemaVersion", m.SchemaVersion)));
        var refs = sources.Repos.Select(r => r.Dir).ToHashSet(StringComparer.Ordinal);
        var packages = m.Packages.Select(p => p.Reference).ToList();
        foreach (var g in packages.GroupBy(x => x).Where(g => g.Count() > 1)) P(Msg.T("matrix.duplicatePackage", ("id", g.Key)));
        foreach (var p in packages.Where(p => !refs.Contains(p))) P(Msg.T("matrix.unknownReference", ("id", p)));
        foreach (var g in m.Features.GroupBy(f => f.Id).Where(g => g.Count() > 1)) P(Msg.T("matrix.duplicateFeature", ("id", g.Key)));

        var dotnet = m.Packages.Where(p => p.Dotnet).Select(p => p.Reference).ToList();
        var milestones = roadmap.Milestones.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var later = (roadmap.Later ?? []).ToHashSet(StringComparer.Ordinal);
        var criterionIds = criteria.Criteria.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var f in m.Features)
        {
            void F(string message) => P($"{f.Id}: {message}");
            if (!Scopes.Contains(f.Scope)) F(Msg.T("matrix.unknownScope", ("scope", f.Scope)));
            if (f.Scope == "planned" && (f.Milestone is null || !milestones.Contains(f.Milestone))) F(Msg.T("matrix.plannedMilestone", ("milestone", f.Milestone ?? "")));
            if (f.Scope != "planned" && f.Milestone is not null) F(Msg.T("matrix.milestoneOnlyPlanned"));
            if (f.Scope == "later" && (f.RoadmapLater is null || !later.Contains(f.RoadmapLater))) F(Msg.T("matrix.laterItem", ("item", f.RoadmapLater ?? "")));
            if (f.Scope != "later" && f.RoadmapLater is not null) F(Msg.T("matrix.laterOnlyLater"));
            if (f.Scope == "out" && string.IsNullOrWhiteSpace(f.Note)) F(Msg.T("matrix.outReason"));
            if (f.Scope != "planned" && f.Criteria is { Count: > 0 }) F(Msg.T("matrix.criteriaOnlyPlanned"));
            foreach (var c in (f.Criteria ?? []).Where(c => !criterionIds.Contains(c))) F(Msg.T("matrix.unknownCriterion", ("id", c)));
            foreach (var p in packages.Where(p => !f.Cells.ContainsKey(p))) F(Msg.T("matrix.missingCell", ("id", p)));
            foreach (var p in f.Cells.Keys.Where(p => !packages.Contains(p))) F(Msg.T("matrix.unknownCell", ("id", p)));
            foreach (var (p, v) in f.Cells.Where(kv => !Levels.Any(l => kv.Value.StartsWith(l, StringComparison.Ordinal)))) F(Msg.T("matrix.badLevel", ("id", p), ("value", v)));
            var full = dotnet.Count(p => f.Cells.GetValueOrDefault(p)?.StartsWith('●') == true);
            if (full >= ParityMinimum && f.Scope != "planned") F(Msg.T("matrix.parity", ("full", full), ("count", dotnet.Count), ("scope", f.Scope)));
        }
        foreach (var x in m.Measurements)
            foreach (var o in x.Others.Where(o => !packages.Contains(o.Package)))
                P(Msg.T("matrix.unknownMeasuredPackage", ("id", x.Id), ("package", o.Package)));
        return problems;
    }
}
