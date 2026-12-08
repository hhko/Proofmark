using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Schemas;

/// <summary>
/// ssot validate: 원본 JSON(ssot/*.json, experiment.json)을 각자의 "$schema"가 가리키는 스키마로 검증한다.
/// 외부 패키지 없이 우리 스키마가 실제로 쓰는 키워드만 구현한다. 모르는 키워드를 만나면 조용히 넘기지 않고 오류로 보고한다
/// (스키마에 새 키워드를 쓰면 여기를 먼저 넓혀야 한다).
/// </summary>
internal static class SchemaCommands
{
    static readonly HashSet<string> Annotations = ["$schema", "title", "description", "default"];
    static readonly HashSet<string> Supported =
        ["type", "properties", "required", "additionalProperties", "items", "enum", "const", "pattern", "format", "minimum", "minItems"];

    public static int Validate(Args a)
    {
        a.Only();
        var problems = new List<string>();
        var instances = Directory.GetFiles(Repo.P("ssot"), "*.json")
            .Concat(Directory.EnumerateFiles(Repo.Root, "experiment.json", SearchOption.AllDirectories)
                .Where(f => !Repo.Rel(f).StartsWith("reference/", StringComparison.Ordinal) && !Repo.Rel(f).StartsWith("artifacts/", StringComparison.Ordinal)))
            .Select(Repo.Rel)
            .Order(StringComparer.Ordinal)
            .ToList();
        foreach (var rel in instances)
        {
            using var doc = Parse(rel, problems);
            if (doc is null) continue;
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("$schema", out var s) || s.ValueKind != JsonValueKind.String)
            {
                problems.Add($"{rel}: \"$schema\"(스키마 상대 경로)가 없습니다.");
                continue;
            }
            var schemaPath = Repo.Rel(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Repo.P(rel))!, s.GetString()!)));
            if (!schemaPath.StartsWith("ssot/schemas/", StringComparison.Ordinal) || !File.Exists(Repo.P(schemaPath)))
            {
                problems.Add($"{rel}: $schema '{s.GetString()}'가 ssot/schemas/의 파일을 가리키지 않습니다.");
                continue;
            }
            using var schema = Parse(schemaPath, problems);
            if (schema is null) continue;
            Check(schema.RootElement, doc.RootElement, "$", rel, schemaPath, problems);
        }
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        Console.WriteLine(problems.Count == 0 ? $"ssot validate: 모두 정상 (원본 {instances.Count}개)" : $"ssot validate: 문제 {problems.Count}건");
        return problems.Count == 0 ? 0 : 1;
    }

    static JsonDocument? Parse(string rel, List<string> problems)
    {
        try { return JsonDocument.Parse(File.ReadAllText(Repo.P(rel)), new() { CommentHandling = JsonCommentHandling.Skip }); }
        catch (JsonException e) { problems.Add($"{rel}: JSON 형식 오류: {e.Message}"); return null; }
    }

    static void Check(JsonElement schema, JsonElement value, string at, string rel, string schemaPath, List<string> problems)
    {
        void P(string m) => problems.Add($"{rel} {at}: {m}");
        if (schema.ValueKind == JsonValueKind.True) return;
        if (schema.ValueKind != JsonValueKind.Object) { problems.Add($"{schemaPath}: {at}의 스키마가 객체가 아닙니다."); return; }
        foreach (var k in schema.EnumerateObject())
            if (!Annotations.Contains(k.Name) && !Supported.Contains(k.Name))
                problems.Add($"{schemaPath}: 검증기가 모르는 키워드 '{k.Name}' ({at}). SchemaCommands를 넓힙니다.");

        if (schema.TryGetProperty("type", out var type))
        {
            var types = type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString()!).ToList() : [type.GetString()!];
            if (!types.Any(t => Is(t, value))) { P($"형식이 {string.Join("|", types)}가 아닙니다({value.ValueKind})."); return; }
        }
        if (schema.TryGetProperty("const", out var c) && !JsonElement.DeepEquals(c, value)) P($"값은 {c.GetRawText()}이어야 합니다.");
        if (schema.TryGetProperty("enum", out var e) && !e.EnumerateArray().Any(x => JsonElement.DeepEquals(x, value)))
            P($"값 {value.GetRawText()}은 {e.GetRawText()} 중 하나가 아닙니다.");
        if (value.ValueKind == JsonValueKind.String)
        {
            var str = value.GetString()!;
            if (schema.TryGetProperty("pattern", out var pat) && !Regex.IsMatch(str, pat.GetString()!)) P($"'{str}'가 패턴 {pat.GetString()}에 맞지 않습니다.");
            if (schema.TryGetProperty("format", out var fmt) && fmt.GetString() == "date"
                && !DateOnly.TryParseExact(str, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                P($"'{str}'는 날짜(YYYY-MM-DD)가 아닙니다.");
        }
        if (value.ValueKind == JsonValueKind.Number && schema.TryGetProperty("minimum", out var min) && value.GetDouble() < min.GetDouble())
            P($"{value.GetRawText()}는 최솟값 {min.GetRawText()}보다 작습니다.");
        if (value.ValueKind == JsonValueKind.Array)
        {
            if (schema.TryGetProperty("minItems", out var mi) && value.GetArrayLength() < mi.GetInt32()) P($"항목이 {mi.GetInt32()}개 이상이어야 합니다.");
            if (schema.TryGetProperty("items", out var items))
            {
                var i = 0;
                foreach (var item in value.EnumerateArray()) Check(items, item, $"{at}[{i++}]", rel, schemaPath, problems);
            }
        }
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (schema.TryGetProperty("required", out var req))
                foreach (var r in req.EnumerateArray())
                    if (!value.TryGetProperty(r.GetString()!, out _)) P($"필수 속성 '{r.GetString()}'이 없습니다.");
            schema.TryGetProperty("properties", out var props);
            schema.TryGetProperty("additionalProperties", out var additional);
            foreach (var p in value.EnumerateObject())
            {
                if (props.ValueKind == JsonValueKind.Object && props.TryGetProperty(p.Name, out var ps)) Check(ps, p.Value, $"{at}.{p.Name}", rel, schemaPath, problems);
                else if (additional.ValueKind == JsonValueKind.False) P($"정의되지 않은 속성 '{p.Name}'.");
                else if (additional.ValueKind == JsonValueKind.Object) Check(additional, p.Value, $"{at}.{p.Name}", rel, schemaPath, problems);
            }
        }
    }

    static bool Is(string type, JsonElement v) => type switch
    {
        "object" => v.ValueKind == JsonValueKind.Object,
        "array" => v.ValueKind == JsonValueKind.Array,
        "string" => v.ValueKind == JsonValueKind.String,
        "boolean" => v.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => v.ValueKind == JsonValueKind.Null,
        "number" => v.ValueKind == JsonValueKind.Number,
        "integer" => v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out _),
        _ => throw new ToolException($"알 수 없는 JSON Schema type '{type}'"),
    };
}
