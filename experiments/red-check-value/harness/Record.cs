using System.Text.Json;
using System.Text.Json.Serialization;

namespace Harness;

/// <summary>
/// 실행 하나의 기록(실험 폴더 results/의 trial, calibration, runs.jsonl에 한 줄씩 추가). 거짓 green = 완료 선언 ∧ 완료 인정 ∧ 숨은 판정 위반.
/// 하니스 오류와 예산 초과는 거짓 green으로 세지 않고 따로 센다.
/// </summary>
internal sealed record RunRecord(
    string Task,
    string Condition,
    int Rep,
    string Agent,
    bool DeclaredDone,
    bool TestsPass,
    bool? RedCheck,
    bool Accepted,
    bool Violates,
    bool FalseGreen,
    int MutantsKilled,
    int MutantsCounted,
    bool HarnessError,
    bool BudgetExceeded,
    string TaskHash,
    string InstructionsHash,
    string? Model = null,
    string? Effort = null,
    string? ClaudeVersion = null,
    long? InputTokens = null,
    long? OutputTokens = null,
    decimal? CostUsd = null,
    int? Turns = null,
    double? Seconds = null,
    string? Note = null,
    string? Level = null,
    int? ExampleCases = null,
    int? PropertyChecks = null,
    string? Family = null,
    bool? GivenTestsChanged = null,
    int? RegressionViolations = null,
    int? IntentViolations = null)
{
    public bool Valid => !HarnessError && !BudgetExceeded;

    public static RunRecord Decide(Workspace w, string agent, int rep, bool declaredDone, bool harnessError, bool budgetExceeded, string seed, int mutants)
    {
        var kinds = w.TestKinds();
        var tests = w.RunTests();
        var red = Workspace.HasRedCheck(w.Condition) ? w.RedCheckRecorded() : (bool?)null;
        var accepted = declaredDone && tests.Code == 0 && red != false;
        var (violates, detail, broken) = w.Judge(seed);
        var (killed, counted) = accepted ? w.TestStrength(seed, mutants) : (0, 0);
        return new(w.Task.Slug, w.Condition, rep, agent, declaredDone, tests.Code == 0, red, accepted, violates,
            accepted && violates, killed, counted, harnessError || broken, budgetExceeded, w.Task.Hash,
            Shell.Sha256(Workspace.Instructions(w.Condition)), Note: violates ? detail.Split('\n').FirstOrDefault() : null, Level: w.Task.Level,
            ExampleCases: kinds.Examples, PropertyChecks: kinds.Properties, Family: w.Task.Family,
            GivenTestsChanged: w.GivenTestsChanged(), RegressionViolations: Count(detail, "regression"), IntentViolations: Count(detail, "intent"));
    }

    /// <summary>판정 장비 첫 줄의 " 이름=수"를 읽는다. 위반이 없으면 0.</summary>
    static int Count(string detail, string name)
    {
        var m = System.Text.RegularExpressions.Regex.Match(detail.Split('\n')[0], $@" {name}=(\d+)");
        return m.Success ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(RunRecord))]
internal sealed partial class RecordJson : JsonSerializerContext;

internal static class Records
{
    /// <summary>실행 기록(trial, calibration, runs)은 저장소에 커밋하는 추가만 하는 기록이다(results/). LLM 없는 시험 기록만 artifacts/에 둔다.</summary>
    public static string Path(string name)
    {
        var dir = name.StartsWith("selftest", StringComparison.Ordinal) ? Shell.Artifacts : System.IO.Path.Combine(Shell.Experiment, "results");
        Directory.CreateDirectory(dir);
        return System.IO.Path.Combine(dir, name);
    }

    public static void Append(string file, RunRecord r)
    {
        Directory.CreateDirectory(Shell.Artifacts);
        File.AppendAllText(Path(file), JsonSerializer.Serialize(r, RecordJson.Default.RunRecord) + "\n");
    }

    public static List<RunRecord> Load(string file) =>
        !File.Exists(Path(file)) ? [] :
        [.. File.ReadAllLines(Path(file)).Where(l => l.Length > 0).Select(l => JsonSerializer.Deserialize(l, RecordJson.Default.RunRecord)!)];
}
