using System.Text.Json;
using System.Text.RegularExpressions;
using RepoTools.Core;
using RepoTools.Quality;
using ExperimentsData = RepoTools.Experiments.Experiments;
using QualityData = RepoTools.Quality.Quality;

namespace RepoTools.Commits;

/// <summary>
/// 증거 꼬리말: 커밋이 주장하는 활동을 저장소 안의 기록과 잇는 고리.
/// `Criterion: crit:이름`, `Experiment: exp:이름`, `Requirement: req~이름~리비전`.
/// 두 방향을 모두 본다: 꼬리말이 가리키는 항목이 실재하고 그 커밋의 변경에 들어 있어야 하며,
/// 판정 기록을 더하거나 실험 판정을 바꾼 커밋은 꼬리말을 가져야 한다.
/// 테스트 통과 같은 주장은 꼬리말로 받지 않는다(검증할 수 없고, pre-commit hook이 이미 막는다).
/// </summary>
internal static partial class Evidence
{
    /// <summary>이 파일이 들어온 커밋 뒤부터 이력에 적용한다(규칙이 없던 때의 커밋에 소급하지 않는다).</summary>
    public const string RuleFile = "tools/RepoTools/Commits/Evidence.cs";

    public const string CriterionKey = "Criterion", ExperimentKey = "Experiment", RequirementKey = "Requirement";

    /// <summary>실험 실행 기록(추가만): experiments/&lt;이름&gt;/results/ 아래의 .jsonl(한 줄에 실행 하나)이나 .json. 실험이 여러 컴포넌트면 루트, 하나면 src/&lt;컴포넌트&gt;/experiments 아래.</summary>
    [GeneratedRegex(@"(^|/)experiments/(?<slug>[a-z0-9-]+)/results/.+\.jsonl?$")]
    private static partial Regex RunRecordPath();

    [GeneratedRegex(@"(^|/)experiments/(archive/)?(?<slug>[a-z0-9-]+)/experiment\.json$")]
    private static partial Regex ExperimentPath();

    [GeneratedRegex(@"^results/[^/]+\.json$")]
    private static partial Regex ResultsPath();

    [GeneratedRegex(@"^req~[a-z0-9.-]+~[0-9]+$")]
    private static partial Regex RequirementForm();

    [GeneratedRegex(@"^(?<key>[A-Za-z][A-Za-z-]*): (?<value>\S.*)$")]
    private static partial Regex TrailerLine();

    /// <summary>커밋의 변경 가운데 증거가 필요한 것.</summary>
    internal sealed record Change(HashSet<string> AddedCriteria, HashSet<string> VerdictExperiments, HashSet<string> RunExperiments)
    {
        public static Change None => new([], [], []);
    }

    /// <summary>꼬리말이 가리킬 수 있는 항목.</summary>
    internal sealed record Registry(HashSet<string> Criteria, HashSet<string> Experiments)
    {
        public static Registry Load() => new(
            QualityData.LoadCriteria().Criteria.Select(c => c.Id).ToHashSet(StringComparer.Ordinal),
            ExperimentsData.LoadAll([]).Select(e => e.Id).ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>마지막 문단이 모두 "Key: value" 줄이면 꼬리말이다.</summary>
    public static List<(string Key, string Value)> Trailers(IReadOnlyList<string> lines)
    {
        var lastBlank = -1;
        for (var i = lines.Count - 1; i > 0; i--)
            if (lines[i].Length == 0) { lastBlank = i; break; }
        if (lastBlank < 0) return [];
        var paragraph = lines.Skip(lastBlank + 1).ToList();
        if (paragraph.Count == 0 || !paragraph.All(l => TrailerLine().IsMatch(l))) return [];
        return [.. paragraph.Select(l => TrailerLine().Match(l)).Select(m => (m.Groups["key"].Value, m.Groups["value"].Value.Trim()))];
    }

    public static List<string> Problems(IReadOnlyList<string> lines, Change change, Registry registry)
    {
        List<string> problems = [];
        var trailers = Trailers(lines);
        HashSet<string> criteria = [with(StringComparer.Ordinal)], experiments = [with(StringComparer.Ordinal)];
        foreach (var (key, value) in trailers)
        {
            switch (key)
            {
                case CriterionKey when value.StartsWith("crit:", StringComparison.Ordinal) && registry.Criteria.Contains(value[5..]):
                    criteria.Add(value[5..]);
                    break;
                case ExperimentKey when value.StartsWith("exp:", StringComparison.Ordinal) && registry.Experiments.Contains(value[4..]):
                    experiments.Add(value[4..]);
                    break;
                case RequirementKey when RequirementForm().IsMatch(value):
                    // 요구사항 등록부(*.req.md)는 0.3.0에서 생긴다. 그때까지는 형식만 본다.
                    break;
                case CriterionKey or ExperimentKey or RequirementKey:
                    problems.Add(Rules.Tag(Rules.CommitEvidenceRef, Msg.T("commits.evidenceUnknown", ("key", key), ("value", value))));
                    break;
            }
        }

        foreach (var c in change.AddedCriteria.Where(c => !criteria.Contains(c)).Order(StringComparer.Ordinal))
            problems.Add(Rules.Tag(Rules.CommitEvidence, Msg.T("commits.evidenceMissingCriterion", ("id", c))));
        foreach (var c in criteria.Where(c => !change.AddedCriteria.Contains(c)).Order(StringComparer.Ordinal))
            problems.Add(Rules.Tag(Rules.CommitEvidence, Msg.T("commits.evidenceNoRecord", ("id", c))));
        var needed = change.VerdictExperiments.Union(change.RunExperiments).ToHashSet(StringComparer.Ordinal);
        foreach (var e in needed.Where(e => !experiments.Contains(e)).Order(StringComparer.Ordinal))
            problems.Add(Rules.Tag(Rules.CommitEvidence, Msg.T("commits.evidenceMissingExperiment", ("id", e))));
        foreach (var e in experiments.Where(e => !needed.Contains(e)).Order(StringComparer.Ordinal))
            problems.Add(Rules.Tag(Rules.CommitEvidence, Msg.T("commits.evidenceNoExperimentChange", ("id", e))));
        return problems;
    }

    /// <summary>
    /// 두 시점의 파일을 비교해 변경을 만든다. read(path, before)는 그 시점의 파일 내용(없으면 null).
    /// 판정 기록과 실행 기록은 추가만 하므로 뒤에 붙은 것만 새 기록이다(줄이거나 고친 것은 layout check가 막는다).
    /// </summary>
    public static Change Diff(IEnumerable<string> changedPaths, Func<string, bool, string?> read)
    {
        var change = Change.None;
        foreach (var path in changedPaths)
        {
            if (ResultsPath().IsMatch(path))
            {
                var before = ResultsOf(read(path, true));
                foreach (var r in ResultsOf(read(path, false)).Skip(before.Count)) change.AddedCriteria.Add(r.Criterion);
            }
            else if (RunRecordPath().Match(path) is { Success: true } run)
            {
                var before = Lines(read(path, true));
                if (Lines(read(path, false)) > before) change.RunExperiments.Add(run.Groups["slug"].Value);
            }
            else if (ExperimentPath().Match(path) is { Success: true } exp)
            {
                var before = VerdictOf(read(path, true));
                var after = VerdictOf(read(path, false));
                if (after is not null && after != before) change.VerdictExperiments.Add(exp.Groups["slug"].Value);
            }
        }
        return change;
    }

    static List<Result> ResultsOf(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : JsonSerializer.Deserialize(text, QualityJson.Default.ResultsFile)?.Results ?? [];

    static int Lines(string? text) => text is null ? 0 : text.Split('\n').Count(l => l.Trim().Length > 0);

    static string? VerdictOf(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.TryGetProperty("verdict", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }
}
