using System.Text.Json;
using System.Text.Json.Serialization;
using RepoTools.Core;

namespace RepoTools.Quality;

/// <summary>ssot/roadmap.json: 고객과 마일스톤(순서가 곧 진행 순서)의 단일 원천.</summary>
internal sealed record RoadmapFile(int SchemaVersion, List<Promise> Promises, List<Customer> Customers, List<Milestone> Milestones, List<string>? Later = null, string? Current = null, List<GoalMeasure>? GoalMeasures = null, List<Design>? Designs = null);

/// <summary>
/// 함께 설계해야 하는 결정의 묶음. 묶음에 든 기능은 ssot/feature-matrix.json의 design이 가리킨다.
/// Adrs는 ADR 번호 표기 또는 초안 표기(접두어 draft-)이고, 묶음의 첫 마일스톤을 닫기 전에 모두 수락되어야 한다(ADR 0017).
/// </summary>
internal sealed record Design(string Id, string Name, List<string> Adrs);

/// <summary>README의 미션이나 비전을 재는 출시 기준. 판정은 results/에서 계산한다.</summary>
internal sealed record GoalMeasure(string Goal, List<string> Criteria);

/// <summary>README "세 가지 약속"의 식별자. 문장은 README가 소유하고, 이름과 순서가 README와 같은지 refs check가 본다.</summary>
internal sealed record Promise(string Id, string Name);

/// <summary>마일스톤의 튜토리얼. 표시 번호(T1…)는 마일스톤 순서에서 계산하며 식별자가 아니다.</summary>
internal sealed record Tutorial(string Id, string Title, string Summary);

internal sealed record Customer(string Id, string Name, string Success);

/// <summary>마일스톤 하나. Goal은 이 증분이 늘리는 증거이고, 범위(새 기능)는 feature-matrix.json에서 계산한다.</summary>
internal sealed record Milestone(string Id, string Name, string Goal, List<string> Promises, List<string> Customers, Tutorial? Tutorial = null, List<string>? Experiments = null);

/// <summary>ssot/release-criteria.json: 무엇을 왜 재고 어디까지를 통과로 보는지의 단일 원천.</summary>
internal sealed record CriteriaFile(int SchemaVersion, List<Criterion> Criteria);

internal sealed record Criterion(
    string Id,
    string Category,
    string? Promise,
    string Milestone,
    string Question,
    string Definition,
    int DefinitionVersion,
    string? Instrument,
    string? Baseline,
    bool SubjectRequired,
    string Rule,
    string Threshold,
    string Status,
    List<string> Sources,
    string? ReviewWhen,
    string Cadence,
    CostBudget? CostBudget,
    List<HistoryEntry> History);

/// <summary>측정 결과 한 건. results/&lt;milestone&gt;.json에 추가만 한다. 같은 기준의 마지막 기록이 현재 판정이다.</summary>
internal sealed record Result(string Criterion, string Verdict, string Commit, string Date, string? InstrumentHash = null, string? Note = null);

internal sealed record ResultsFile(int SchemaVersion, List<Result> Results);

internal sealed record CostBudget(int? Tokens = null, int? Minutes = null);

internal sealed record HistoryEntry(string Date, string Field, string From, string To, string Reason);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(RoadmapFile))]
[JsonSerializable(typeof(CriteriaFile))]
[JsonSerializable(typeof(ResultsFile))]
internal sealed partial class QualityJson : JsonSerializerContext;

internal static partial class Quality
{
    public const string RoadmapPath = "ssot/roadmap.json";
    public const string CriteriaPath = "ssot/release-criteria.json";
    public const string RoadmapDocPath = "ssot/roadmap.md";

    public static readonly string[] Statuses = ["proposed", "hypothesis", "evidenced", "retired"];
    public static readonly string[] Cadences = ["on_commit", "on_milestone", "on_release"];
    public static readonly string[] Rules = ["absolute", "relative"];

    public static RoadmapFile LoadRoadmap(string? text = null) =>
        Parse(text ?? Read(RoadmapPath), RoadmapPath, QualityJson.Default.RoadmapFile);

    public const string ResultsDir = "results";

    /// <summary>results/*.json의 기록 전부, 파일 이름 순(마일스톤 순서가 아니라 기록이 쌓인 파일 순서).</summary>
    public static List<Result> LoadResults() =>
        !Directory.Exists(Repo.P(ResultsDir)) ? [] :
        [.. Directory.GetFiles(Repo.P(ResultsDir), "*.json").Order(StringComparer.Ordinal)
            .SelectMany(f => Parse(File.ReadAllText(f), Repo.Rel(f), QualityJson.Default.ResultsFile).Results)];

    public static CriteriaFile LoadCriteria(string? text = null) =>
        Parse(text ?? Read(CriteriaPath), CriteriaPath, QualityJson.Default.CriteriaFile);

    static string Read(string rel)
    {
        var path = Repo.P(rel);
        return File.Exists(path) ? File.ReadAllText(path) : throw new ToolException(rel + Msg.T("file.missing"));
    }

    static T Parse<T>(string text, string rel, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info)
    {
        try { return JsonSerializer.Deserialize(text, info) ?? throw new ToolException(rel + Msg.T("file.cannotRead")); }
        catch (JsonException e) { throw new ToolException(rel + Msg.T("file.badFormat") + e.Message); }
    }

    /// <summary>마일스톤 순서. 기준은 자기 마일스톤부터 이후 모든 마일스톤에서 유지된다.</summary>
    public static int Order(RoadmapFile r, string milestone) => r.Milestones.FindIndex(m => m.Id == milestone);

    /// <summary>튜토리얼의 표시 번호 T1…: 튜토리얼이 있는 마일스톤의 순서.</summary>
    public static string TutorialLabel(RoadmapFile r, string id) =>
        "T" + (r.Milestones.Where(m => m.Tutorial is not null).ToList().FindIndex(m => m.Tutorial!.Id == id) + 1);

    /// <summary>
    /// 기준 파일 자체의 규칙(현재 상태만 보고 판정)과, 마지막 커밋과 비교한 변경 규칙을 검사한다.
    public static List<string> Lint(RoadmapFile roadmap, CriteriaFile file, CriteriaFile? previous)
    {
        List<string> problems = [];
        static string F(string m) => Core.Rules.Tag(Core.Rules.CriteriaFile, m);
        if (file.SchemaVersion != 2) problems.Add(F(Msg.T("criteria.schemaVersion", ("schemaVersion", file.SchemaVersion))));
        if (roadmap.SchemaVersion != 3) problems.Add(F(Msg.T("criteria.roadmapSchemaVersion", ("schemaVersion", roadmap.SchemaVersion))));
        var promiseIds = roadmap.Promises.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var g in roadmap.Promises.GroupBy(p => p.Id).Where(g => g.Count() > 1)) problems.Add(F(Msg.T("criteria.duplicatePromise", ("gKey", g.Key))));
        foreach (var g in roadmap.Milestones.Where(m => m.Tutorial is not null).GroupBy(m => m.Tutorial!.Id).Where(g => g.Count() > 1)) problems.Add(F(Msg.T("criteria.duplicateTutorial", ("gKey", g.Key))));
        foreach (var m in roadmap.Milestones)
            foreach (var p in m.Promises.Where(p => !promiseIds.Contains(p)))
                problems.Add(F(Msg.T("criteria.unknownPromiseInMilestone", ("mId", m.Id), ("p", p))));

        var milestoneIds = roadmap.Milestones.Select(m => m.Id).ToList();
        var customerIds = roadmap.Customers.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var m in roadmap.Milestones)
            foreach (var c in m.Customers.Where(c => !customerIds.Contains(c)))
                problems.Add(F(Msg.T("criteria.unknownCustomer", ("mId", m.Id), ("c", c))));
        if (roadmap.Current is not { } current || !milestoneIds.Contains(current)) problems.Add(F(Msg.T("criteria.unknownCurrent", ("current", roadmap.Current ?? ""))));
        foreach (var g in (roadmap.Designs ?? []).GroupBy(d => d.Id).Where(g => g.Count() > 1))
            problems.Add(F(Msg.T("criteria.duplicateDesign", ("id", g.Key))));
        foreach (var d in milestoneIds.GroupBy(x => x).Where(g => g.Count() > 1))
            problems.Add(F(Msg.T("criteria.duplicateMilestone", ("dKey", d.Key))));

        foreach (var g in file.Criteria.GroupBy(c => c.Id, StringComparer.Ordinal).Where(g => g.Count() > 1))
            problems.Add(F(Msg.T("criteria.duplicateId", ("gKey", g.Key))));

        var criterionIds = file.Criteria.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var g in roadmap.GoalMeasures ?? [])
            foreach (var id in g.Criteria.Where(id => !criterionIds.Contains(id)))
                problems.Add(F(Msg.T("criteria.unknownGoalCriterion", ("goal", g.Goal), ("id", id))));

        foreach (var c in file.Criteria)
        {
            void P(string m) => problems.Add(F($"{c.Id}: {m}"));
            if (!milestoneIds.Contains(c.Milestone)) P(Msg.T("criteria.unknownMilestone", ("milestone", c.Milestone)));
            if (c.Promise is { } pr && !promiseIds.Contains(pr)) P(Msg.T("criteria.unknownPromise", ("pr", pr)));
            if (!Statuses.Contains(c.Status)) P(Msg.T("criteria.unknownStatus", ("status", c.Status)));
            if (!Cadences.Contains(c.Cadence)) P(Msg.T("criteria.unknownCadence", ("cadence", c.Cadence)));
            if (!Rules.Contains(c.Rule)) P(Msg.T("criteria.unknownRule", ("rule", c.Rule)));
            if (c.DefinitionVersion < 1) P(Msg.T("criteria.definitionVersionMin"));
            if (c.Rule == "relative" && string.IsNullOrWhiteSpace(c.Baseline)) P(Msg.T("criteria.baselineMissing"));
            if (c.Status is "proposed" or "hypothesis" && string.IsNullOrWhiteSpace(c.ReviewWhen)) P(Msg.T("criteria.reviewWhenMissing", ("status", c.Status)));
            if (c.Status == "evidenced" && c.Sources.Count == 0) P(Msg.T("criteria.sourcesMissing"));
            if (c.SubjectRequired && c.Cadence == "on_commit") P(Msg.T("criteria.llmOnCommit"));
            if (c.SubjectRequired && c.CostBudget is null) P(Msg.T("criteria.llmBudget"));
            if (c.Instrument is { } inst && (Path.IsPathRooted(inst) || inst.Contains('\\') || inst.Contains("..", StringComparison.Ordinal)))
                P(Msg.T("criteria.instrumentPath", ("inst", inst)));
        }

        if (previous is not null) problems.AddRange(LintChanges(previous, file).Select(m => Core.Rules.Tag(Core.Rules.CriteriaChange, m)));
        return problems;
    }

    /// <summary>
    /// 마지막 커밋 대비 변경 규칙:
    /// id는 지우지 않는다(retired로 둔다) · 의미(definition, instrument, baseline)가 바뀌면 definitionVersion을 올린다 ·
    /// threshold, status, baseline을 바꾸면 그 변경을 history에 남긴다.
    /// </summary>
    static IEnumerable<string> LintChanges(CriteriaFile previous, CriteriaFile current)
    {
        var accepted = Ids.Ids.LoadAdrs([]).Where(a => !a.IsDraft).ToDictionary(a => a.Slug, a => a.Number, StringComparer.Ordinal);
        string AcceptedRefs(string text) => DraftRef().Replace(text, m => accepted.TryGetValue(m.Groups["s"].Value, out var n) ? "ADR " + n : m.Value);
        var now = current.Criteria.ToDictionary(c => c.Id, StringComparer.Ordinal);
        foreach (var old in previous.Criteria)
        {
            if (!now.TryGetValue(old.Id, out var c))
            {
                yield return Msg.T("criteria.deleted", ("oldId", old.Id));
                continue;
            }
            // adr accept가 초안 참조를 번호로 바꾼 것은 의미의 변경이 아니다. 옛 판의 참조를 지금 이름으로 맞춘 뒤 비교한다.
            string? Same(string? text) => text is null ? null : AcceptedRefs(text);
            var meaningChanged = Same(old.Definition) != c.Definition || Same(old.Instrument) != c.Instrument || Same(old.Baseline) != c.Baseline;
            if (meaningChanged && c.DefinitionVersion <= old.DefinitionVersion)
                yield return Msg.T("criteria.definitionVersion", ("cId", c.Id), ("definitionVersion", old.DefinitionVersion));
            foreach (var (field, from, to) in new[] { ("threshold", old.Threshold, c.Threshold), ("status", old.Status, c.Status), ("baseline", old.Baseline ?? "", c.Baseline ?? "") })
                if (from != to && !c.History.Skip(old.History.Count).Any(h => h.Field == field && h.From == from && h.To == to))
                    yield return Msg.T("criteria.historyMissing", ("cId", c.Id), ("field", field), ("from", from), ("to", to));
            HistoryEntry Canon(HistoryEntry h) => h with { Reason = AcceptedRefs(h.Reason) };
            if (c.History.Count < old.History.Count || !c.History.Take(old.History.Count).Select(Canon).SequenceEqual(old.History.Select(Canon)))
                yield return Msg.T("criteria.historyAppendOnly", ("cId", c.Id));
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"ADR draft-(?<s>[a-z0-9-]+)")]
    private static partial System.Text.RegularExpressions.Regex DraftRef();
}
