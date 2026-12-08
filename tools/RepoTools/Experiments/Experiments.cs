using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Experiments;

/// <summary>
/// 실험 하나의 원본(experiment.json). 위치는 지역성 원칙을 따른다:
/// 한 컴포넌트의 가설이면 src/&lt;컴포넌트&gt;/experiments/&lt;id&gt;/, 여러 컴포넌트에 걸치면 루트 experiments/&lt;id&gt;/,
/// 보관하면 그 아래 archive/&lt;id&gt;/. 식별자는 폴더 이름과 같은 slug이고 저장소 전체에서 유일하다(ADR 0008).
/// 날짜는 정보용 필드일 뿐 순서 판단에 쓰지 않는다.
/// </summary>
internal sealed record Experiment(
    int SchemaVersion,
    string Id,
    string Title,
    string Created,
    string Hypothesis,
    string Falsification,
    string Status,
    string? Started,
    string? Deadline,
    List<string> Criteria,
    string? Verdict,
    string? Result,
    string? Adr,
    string? ArchiveTag,
    List<string>? Aliases = null)
{
    /// <summary>저장소 상대 폴더(도구가 채움).</summary>
    [JsonIgnore] public string Folder { get; init; } = "";
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(Experiment))]
internal sealed partial class ExperimentJson : JsonSerializerContext;

internal static partial class Experiments
{
    public const string FileName = "experiment.json";
    public const string RenderedPath = "docs/experiments.md";
    public static readonly string[] Statuses = ["proposed", "running", "concluded", "archived"];
    public static readonly string[] Verdicts = ["confirmed", "refuted", "inconclusive"];

    public const string ArchiveFolder = "archive";

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    public static partial Regex Slug();

    /// <summary>experiments 폴더(루트, 컴포넌트)와 그 아래 archive 폴더를 모두 찾는다. 경로 순서로 정렬해 결정적이다.</summary>
    public static List<string> Roots()
    {
        var roots = new List<string>();
        void Add(string rel)
        {
            if (!Directory.Exists(Repo.P(rel))) return;
            roots.Add(rel);
            if (Directory.Exists(Repo.P(rel, ArchiveFolder))) roots.Add(rel + "/" + ArchiveFolder);
        }
        Add("experiments");
        if (Directory.Exists(Repo.P("src")))
            foreach (var comp in Directory.GetDirectories(Repo.P("src")).Order(StringComparer.Ordinal))
                Add(Repo.Rel(Path.Combine(comp, "experiments")));
        return roots;
    }

    static bool InArchive(Experiment e) => e.Folder.Split('/')[^2] == ArchiveFolder;

    /// <summary>모든 실험을 읽는다. 형식 오류는 문제 목록에 넣고 그 실험은 건너뛴다.</summary>
    public static List<Experiment> LoadAll(List<string> problems)
    {
        var list = new List<Experiment>();
        foreach (var root in Roots())
            foreach (var dir in Directory.GetDirectories(Repo.P(root)).Order(StringComparer.Ordinal))
            {
                var folder = Repo.Rel(dir);
                var name = Path.GetFileName(dir);
                if (name == ArchiveFolder && !root.EndsWith("/" + ArchiveFolder, StringComparison.Ordinal)) continue;
                if (!Slug().IsMatch(name)) { problems.Add($"{folder}: 폴더 이름은 slug(소문자, 숫자, 하이픈)여야 합니다."); continue; }
                var file = Path.Combine(dir, FileName);
                if (!File.Exists(file)) { problems.Add($"{folder}: {FileName}이 없습니다."); continue; }
                try
                {
                    var e = JsonSerializer.Deserialize(File.ReadAllText(file), ExperimentJson.Default.Experiment);
                    if (e is null) { problems.Add($"{folder}/{FileName}을 읽지 못했습니다."); continue; }
                    list.Add(e with { Folder = folder });
                }
                catch (JsonException ex) { problems.Add($"{folder}/{FileName} 형식 오류: {ex.Message}"); }
            }
        return list;
    }

    /// <summary>
    /// 실험 규칙. problems는 실패, warnings는 경고(기한 초과 등 사람 판단이 필요한 것).
    /// today는 인자로 받아 같은 입력이면 같은 결과가 나오게 한다.
    /// </summary>
    public static void Lint(List<Experiment> all, ISet<string> criteriaIds, DateOnly today, List<string> problems, List<string> warnings)
    {
        // 식별자와 별칭은 저장소 전체에서 유일하다. 위치가 달라도(컴포넌트, 루트, archive) 같은 이름을 쓸 수 없다.
        var names = all.SelectMany(e => new[] { (Name: e.Id, e.Folder) }.Concat((e.Aliases ?? []).Select(a => (Name: a, e.Folder))));
        foreach (var g in names.GroupBy(x => x.Name, StringComparer.Ordinal).Where(g => g.Count() > 1))
            problems.Add($"실험 식별자·별칭 중복 '{g.Key}': {string.Join(", ", g.Select(x => x.Folder))}");

        foreach (var e in all)
        {
            void P(string m) => problems.Add($"{e.Id} ({e.Folder}): {m}");
            var name = Path.GetFileName(e.Folder);
            if (e.SchemaVersion != 2) P($"schemaVersion {e.SchemaVersion}은 지원하지 않습니다(2).");
            if (e.Id != name) P($"id는 폴더 이름 '{name}'과 같아야 합니다.");
            if (!DateOnly.TryParse(e.Created, out _)) P("created(만든 날, YYYY-MM-DD)가 필요합니다.");
            if (e.Status == "archived" != InArchive(e)) P($"archived 상태와 {ArchiveFolder}/ 폴더 위치가 맞지 않습니다(보관하면 옮기고, 아니면 두지 않음).");
            if (!Statuses.Contains(e.Status)) P($"알 수 없는 status '{e.Status}' ({string.Join(", ", Statuses)})");
            if (string.IsNullOrWhiteSpace(e.Hypothesis) || string.IsNullOrWhiteSpace(e.Falsification)) P("가설과 반증 조건은 비울 수 없습니다.");
            foreach (var c in e.Criteria.Where(c => !criteriaIds.Contains(c))) P($"없는 기준 '{c}'");
            if (!File.Exists(Repo.P(e.Folder, "README.md"))) P("README.md(설계 노트와 서술)가 없습니다.");

            if (e.Status is "running" or "concluded" or "archived")
            {
                if (!DateOnly.TryParse(e.Started, out _)) P("진행을 시작한 실험에는 started(YYYY-MM-DD)가 필요합니다.");
                if (!DateOnly.TryParse(e.Deadline, out var deadline)) P("진행을 시작한 실험에는 deadline(YYYY-MM-DD)이 필요합니다.");
                else if (e.Status == "running" && deadline < today) warnings.Add($"{e.Id}: 기한 {e.Deadline}이 지났는데 running입니다. 결론을 내거나 기한을 고칩니다.");
            }
            if (e.Status is "concluded" or "archived")
            {
                if (e.Verdict is null || !Verdicts.Contains(e.Verdict)) P($"결론이 난 실험에는 verdict({string.Join(", ", Verdicts)})가 필요합니다.");
                if (string.IsNullOrWhiteSpace(e.Result)) P("결론이 난 실험에는 result(결과 요약)가 필요합니다.");
                if (e.Adr is { } adr && !RepoTools.Ids.Ids.AdrExists(adr)) P($"adr '{adr}'는 없는 ADR 번호입니다(NNNN).");
            }
            else if (e.Verdict is not null) P("verdict는 결론이 난 뒤에만 씁니다.");

            if (e.Status == "archived")
            {
                if (e.ArchiveTag != "exp/" + e.Id) P($"보관한 실험의 archiveTag는 exp/{e.Id}(코드가 있던 마지막 커밋의 태그)여야 합니다.");
                else if (Proc.Capture("git", ["-C", Repo.Root, "rev-parse", "--verify", "--quiet", "refs/tags/" + e.ArchiveTag]).Code != 0) P($"태그 '{e.ArchiveTag}'가 없습니다.");
                var extra = Directory.EnumerateFileSystemEntries(Repo.P(e.Folder)).Select(Path.GetFileName).Where(n => n is not ("README.md" or FileName)).ToList();
                if (extra.Count > 0) P($"보관한 실험에는 README.md와 {FileName}만 남깁니다: {string.Join(", ", extra)}");
            }
        }
    }

    /// <summary>docs/experiments.md: 흩어진 실험의 색인. 실험 원본만으로 결정된다.</summary>
    public static string Render(List<Experiment> all)
    {
        var sb = new StringBuilder();
        sb.Append("<!-- 생성됨: */experiments/*/experiment.json → dotnet tasks.cs -- experiments render. 직접 편집하지 마세요. -->\n");
        sb.Append("# 실험 색인\n\n");
        sb.Append("가설을 반증하는 버리는 실험의 목록입니다. 원본은 각 폴더의 `experiment.json`이고, 규칙은 `ADR 0007`과 `ADR 0008`에 있습니다.\n");
        if (all.Count == 0) return sb.Append("\n아직 실험이 없습니다.\n").ToString();
        sb.Append("\n| 만든 날 | ID | 제목 | 상태 | 판정 | 기간 | 관련 기준 | 위치 |\n|---|---|---|---|---|---|---|---|\n");
        foreach (var e in all.OrderBy(e => e.Created, StringComparer.Ordinal).ThenBy(e => e.Id, StringComparer.Ordinal))
        {
            var period = e.Started is null ? "" : $"{e.Started} ~ {e.Deadline}";
            var aliases = e.Aliases is { Count: > 0 } ? $" (옛 이름 {string.Join(", ", e.Aliases)})" : "";
            sb.Append($"| {e.Created} | `exp:{e.Id}`{aliases} | {e.Title.Replace("|", "\\|")} | {e.Status} | {e.Verdict ?? ""} | {period} | {string.Join(", ", e.Criteria.Select(c => $"`crit:{c}`"))} | {e.Folder} |\n");
        }
        return sb.ToString();
    }
}
