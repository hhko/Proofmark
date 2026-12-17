using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>엔진이 쓴 ID 목록 파일 하나: 테스트 어셈블리 하나의 빌드, 마지막 실행, 그 빌드의 모든 property ID.</summary>
internal sealed record IdList(string File, string Assembly, Guid Build, Guid Run, IReadOnlyList<string> Ids);

/// <summary>엔진이 쓴 결과 파일 하나.</summary>
internal sealed record PropertyOutcome(
    string Id, Guid Build, Guid Run, string Verdict, IReadOnlyList<string>? Counterexample, string? Exception, string? Replay, string? Signature, bool Stale, string? Seed);

/// <summary>
/// 결과 폴더를 리포트 하나로 모은다(Q384). ID 목록에 있는 property마다 항목 하나를 ID의 서수 순으로 싣는다.
/// 그 목록과 같은 빌드(MVID), 같은 실행의 결과만 증거로 센다(Q387). 목록은 그 어셈블리의 마지막 실행이 쓴 것이다. 결과가 없거나 다른 빌드나
/// 앞 실행의 것이면 "not-run"이다. 목록에 없는 ID의 결과는 싣지 않는다.
/// 리포트에는 결정적인 값만 둔다. 빌드, 어셈블리 이름, 경로, 메시지, 시각은 두지 않는다.
/// 종료 코드는 실패(1)가 남은 작업(2: 돌지 않음, 취소, 낡은 토큰, 결과 없음)보다 앞선다.
/// </summary>
internal static class Report
{
    const string NotRun = "not-run";

    public static int Run(string folder, TextWriter stdout, TextWriter stderr)
    {
        var path = Path.GetFullPath(folder);
        List<IdList> lists = [];
        List<PropertyOutcome> outcomes = [];
        List<string> problems = [];
        if (Directory.Exists(path))
        {
            foreach (var file in Directory.EnumerateFiles(path).Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                // 엔진이 쓰는 두 종류만 읽는다. OS가 만드는 파일(.DS_Store, desktop.ini, Thumbs.db)과 쓰는 중인 임시 파일은 건너뛴다.
                var isList = name.EndsWith(ResultFormat.ListSuffix, StringComparison.Ordinal);
                if (!isList && !name.EndsWith(ResultFormat.ResultSuffix, StringComparison.Ordinal)) continue;
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllBytes(file));
                    if (isList) lists.Add(ReadList(name, document.RootElement));
                    else outcomes.Add(ReadOutcome(document.RootElement));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
                {
                    problems.Add($"cannot read {name}: {error.Message}");
                }
            }
        }

        foreach (var (id, owners) in lists.SelectMany(l => l.Ids.Distinct(StringComparer.Ordinal).Select(id => (Id: id, l.Assembly)))
                     .GroupBy(x => x.Id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => (g.Key, g.Select(x => x.Assembly).Order(StringComparer.Ordinal))))
            problems.Add($"property ID {id} is listed by more than one test assembly ({string.Join(", ", owners)}), so the report cannot tell whose evidence it is. Give one of them another ID with [Proposition(Id = ...)]");

        if (problems.Count > 0)
        {
            foreach (var problem in problems) stderr.Write($"proofmark: {problem}.\n");
            stderr.Write($"proofmark: no report, because the results in {path} cannot be trusted.\n");
            return ExitCodes.BadResults;
        }

        var byId = outcomes.ToLookup(o => o.Id, StringComparer.Ordinal);
        List<(string Id, PropertyOutcome? Outcome)> entries =
        [
            .. lists.SelectMany(l => l.Ids.Select(id => (Id: id, Outcome: byId[id].FirstOrDefault(o => o.Build == l.Build && o.Run == l.Run))))
                .DistinctBy(e => e.Id, StringComparer.Ordinal)
                .OrderBy(e => e.Id, StringComparer.Ordinal),
        ];

        stdout.Write(Json(entries));

        var failed = entries.Count(e => e.Outcome?.Verdict == "failed");
        var notRun = entries.Count(e => e.Outcome is null);
        var cancelled = entries.Count(e => e.Outcome?.Verdict == "cancelled");
        var stale = entries.Count(e => e.Outcome?.Stale == true);
        if (entries.Count == 0) stderr.Write($"proofmark: no results in {path}. Run the tests first; without results there is no evidence.\n");
        else
            stderr.Write(string.Create(CultureInfo.InvariantCulture,
                $"proofmark: {entries.Count} properties: {entries.Count - failed - notRun - cancelled} passed, {failed} failed, {cancelled} cancelled, {notRun} not run in the last run, {stale} with a stale replay token.\n"));

        return failed > 0 ? ExitCodes.Failed
            : entries.Count == 0 || notRun > 0 || cancelled > 0 || stale > 0 ? ExitCodes.Remaining
            : ExitCodes.Passed;
    }

    static IdList ReadList(string file, JsonElement root)
    {
        CheckFormat(root);
        var ids = Member(root, "ids", JsonValueKind.Array).EnumerateArray().Select(NonEmptyString).ToList();
        return new(file, String(root, "assembly"), Build(root), RunId(root), ids);
    }

    static PropertyOutcome ReadOutcome(JsonElement root)
    {
        CheckFormat(root);
        var verdict = String(root, "verdict");
        if (verdict is not ("passed" or "failed" or "cancelled")) throw new InvalidDataException($"unknown verdict '{verdict}'");
        var seed = OptionalString(root, "seed");
        if (seed is not null && !ulong.TryParse(seed, NumberStyles.None, CultureInfo.InvariantCulture, out _)) throw new InvalidDataException($"seed '{seed}' is not a 64-bit number");
        var counterexample = root.TryGetProperty("counterexample", out _)
            ? Member(root, "counterexample", JsonValueKind.Array).EnumerateArray().Select(StringValue).ToList()
            : null;
        var stale = root.TryGetProperty("stale", out var flag) && (flag.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? flag.GetBoolean()
            : throw new InvalidDataException("stale is not true or false"));
        return new(NonEmptyString(Member(root, "id", JsonValueKind.String)), Build(root), RunId(root), verdict, counterexample,
            OptionalString(root, "exception"), OptionalString(root, "replay"), OptionalString(root, "signature"), stale, seed);
    }

    static void CheckFormat(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("the file is not a JSON object");
        if (!Member(root, "format", JsonValueKind.Number).TryGetInt32(out var format) || format != ResultFormat.Format)
            throw new InvalidDataException($"it has an unknown format; this Proofmark reads format {ResultFormat.Format}");
    }

    static Guid Build(JsonElement root) => GuidOf(root, "build");

    static Guid RunId(JsonElement root) => GuidOf(root, "run");

    static Guid GuidOf(JsonElement root, string name) =>
        Guid.TryParseExact(String(root, name), "D", out var value) ? value : throw new InvalidDataException($"{name} is not a GUID");

    static JsonElement Member(JsonElement root, string name, JsonValueKind kind) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == kind ? value : throw new InvalidDataException($"{name} is missing or not a {kind.ToString().ToLowerInvariant()}");

    static string String(JsonElement root, string name) => StringValue(Member(root, name, JsonValueKind.String));

    static string? OptionalString(JsonElement root, string name) => root.TryGetProperty(name, out _) ? String(root, name) : null;

    static string StringValue(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw new InvalidDataException("a value is not a string");

    static string NonEmptyString(JsonElement value) =>
        StringValue(value) is { Length: > 0 } text ? text : throw new InvalidDataException("a property ID is empty");

    /// <summary>
    /// 리포트의 바이트: 두 칸 들여쓰기, LF만, 줄바꿈 하나로 끝. 필드 순서는 id, verdict, counterexample, exception, replay, signature, stale, seed.
    /// 문자열은 따옴표, 역슬래시, 제어 문자, 짝 없는 서로게이트만 이스케이프한다. ID의 '+'나 한글은 그대로 둔다.
    /// </summary>
    static string Json(List<(string Id, PropertyOutcome? Outcome)> entries)
    {
        var json = new StringBuilder("{\n  \"properties\": [");
        for (var i = 0; i < entries.Count; i++)
        {
            var (id, outcome) = entries[i];
            json.Append(i == 0 ? "\n" : ",\n").Append("    {\n");
            List<string> fields = [Field("id", Quote(id)), Field("verdict", Quote(outcome?.Verdict ?? NotRun))];
            if (outcome is not null)
            {
                if (outcome.Counterexample is { } values)
                    fields.Add(Field("counterexample", values.Count == 0 ? "[]" : "[\n" + string.Join(",\n", values.Select(v => "        " + Quote(v))) + "\n      ]"));
                if (outcome.Exception is { } exception) fields.Add(Field("exception", Quote(exception)));
                if (outcome.Replay is { } replay) fields.Add(Field("replay", Quote(replay)));
                if (outcome.Signature is { } signature) fields.Add(Field("signature", Quote(signature)));
                if (outcome.Stale) fields.Add(Field("stale", "true"));
                if (outcome.Seed is { } seed) fields.Add(Field("seed", Quote(seed)));
            }

            json.Append(string.Join(",\n", fields)).Append("\n    }");
        }

        return json.Append(entries.Count == 0 ? "]\n}\n" : "\n  ]\n}\n").ToString();
    }

    static string Field(string name, string value) => "      " + Quote(name) + ": " + value;

    static string Quote(string text)
    {
        var quoted = new StringBuilder(text.Length + 2).Append('"');
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var lone = (char.IsHighSurrogate(c) && !(i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])))
                || (char.IsLowSurrogate(c) && !(i > 0 && char.IsHighSurrogate(text[i - 1])));
            quoted.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\b' => "\\b",
                '\f' => "\\f",
                _ when c < ' ' || lone => string.Create(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}"),
                _ => c.ToString(),
            });
        }

        return quoted.Append('"').ToString();
    }
}
