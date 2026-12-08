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
                if (!Slug().IsMatch(name)) { problems.Add(Msg.T("exp.folderNotSlug", ("folder", folder))); continue; }
                var file = Path.Combine(dir, FileName);
                if (!File.Exists(file)) { problems.Add(Msg.T("exp.fileMissing", ("folder", folder), ("fileName", FileName))); continue; }
                try
                {
                    var e = JsonSerializer.Deserialize(File.ReadAllText(file), ExperimentJson.Default.Experiment);
                    if (e is null) { problems.Add(Msg.T("exp.cannotRead", ("folder", folder), ("fileName", FileName))); continue; }
                    list.Add(e with { Folder = folder });
                }
                catch (JsonException ex) { problems.Add(Msg.T("exp.badFormat", ("folder", folder), ("fileName", FileName), ("message", ex.Message))); }
            }
        return list;
    }

    /// <summary>
    /// 실험 규칙. problems는 실패, warnings는 경고(기한 초과 등 사람 판단이 필요한 것).
    /// today는 인자로 받아 같은 입력이면 같은 결과가 나오게 한다.
    /// </summary>
    public const string LifecycleRule = "experiments check#lifecycle";

    public static void Lint(List<Experiment> all, ISet<string> criteriaIds, DateOnly today, List<string> problems, List<string> warnings, Func<string, bool>? readmeExists = null)
    {
        readmeExists ??= folder => File.Exists(Repo.P(folder, "README.md"));
        // 식별자와 별칭은 저장소 전체에서 유일하다. 위치가 달라도(컴포넌트, 루트, archive) 같은 이름을 쓸 수 없다.
        var names = all.SelectMany(e => new[] { (Name: e.Id, e.Folder) }.Concat((e.Aliases ?? []).Select(a => (Name: a, e.Folder))));
        foreach (var g in names.GroupBy(x => x.Name, StringComparer.Ordinal).Where(g => g.Count() > 1))
            problems.Add(Rules.Tag(LifecycleRule, Msg.T("exp.duplicateName", ("gKey", g.Key), ("p", string.Join(", ", g.Select(x => x.Folder))))));

        foreach (var e in all)
        {
            void P(string m) => problems.Add(Rules.Tag(LifecycleRule, $"{e.Id} ({e.Folder}): {m}"));
            var name = Path.GetFileName(e.Folder);
            if (e.SchemaVersion != 2) P(Msg.T("exp.schemaVersion", ("schemaVersion", e.SchemaVersion)));
            if (e.Id != name) P(Msg.T("exp.idFolder", ("name", name)));
            if (!DateOnly.TryParse(e.Created, out _)) P(Msg.T("exp.createdMissing"));
            if (e.Status == "archived" != InArchive(e)) P(Msg.T("exp.archiveLocation", ("archiveFolder", ArchiveFolder)));
            if (!Statuses.Contains(e.Status)) P(Msg.T("exp.unknownStatus", ("status", e.Status), ("p", string.Join(", ", Statuses))));
            if (string.IsNullOrWhiteSpace(e.Hypothesis) || string.IsNullOrWhiteSpace(e.Falsification)) P(Msg.T("exp.hypothesisEmpty"));
            foreach (var c in e.Criteria.Where(c => !criteriaIds.Contains(c))) P(Msg.T("exp.unknownCriterion", ("c", c)));
            if (!readmeExists(e.Folder)) P(Msg.T("exp.readmeMissing"));

            if (e.Status is "running" or "concluded" or "archived")
            {
                if (!DateOnly.TryParse(e.Started, out _)) P(Msg.T("exp.startedMissing"));
                if (!DateOnly.TryParse(e.Deadline, out var deadline)) P(Msg.T("exp.deadlineMissing"));
                else if (e.Status == "running" && deadline < today) warnings.Add(Msg.T("exp.deadlinePassed", ("eId", e.Id), ("deadline", e.Deadline)));
            }
            if (e.Status is "concluded" or "archived")
            {
                if (e.Verdict is null || !Verdicts.Contains(e.Verdict)) P(Msg.T("exp.verdictMissing", ("p", string.Join(", ", Verdicts))));
                if (string.IsNullOrWhiteSpace(e.Result)) P(Msg.T("exp.resultMissing"));
                if (e.Adr is { } adr && !RepoTools.Ids.Ids.AdrExists(adr)) P(Msg.T("exp.unknownAdr", ("adr", adr)));
            }
            else if (e.Verdict is not null) P(Msg.T("exp.verdictEarly"));

            if (e.Status == "archived")
            {
                if (e.ArchiveTag != "exp/" + e.Id) P(Msg.T("exp.archiveTag", ("eId", e.Id)));
                else if (Proc.Capture("git", ["-C", Repo.Root, "rev-parse", "--verify", "--quiet", "refs/tags/" + e.ArchiveTag]).Code != 0) P(Msg.T("exp.tagMissing", ("archiveTag", e.ArchiveTag)));
                var extra = Directory.EnumerateFileSystemEntries(Repo.P(e.Folder)).Select(Path.GetFileName).Where(n => n is not ("README.md" or FileName)).ToList();
                if (extra.Count > 0) P(Msg.T("exp.archiveExtra", ("fileName", FileName), ("p", string.Join(", ", extra))));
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
