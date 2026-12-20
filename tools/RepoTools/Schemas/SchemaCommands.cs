using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Schemas;

/// <summary>
/// ssot validate: 원본 JSON(ssot/*.json, experiment.json, 그리고 interview check가 넘기는 결정)을 각자의 "$schema"가 가리키는 스키마로 검증한다.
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
        List<string> problems = [];
        var instances = Directory.GetFiles(Repo.P("ssot"), "*.json")
            .Concat(Directory.EnumerateFiles(Repo.Root, "experiment.json", SearchOption.AllDirectories)
                .Where(f => !Repo.Rel(f).StartsWith("reference/", StringComparison.Ordinal) && !Repo.Rel(f).StartsWith("artifacts/", StringComparison.Ordinal)))
            .Select(Repo.Rel)
            .Order(StringComparer.Ordinal)
            .ToList();
        foreach (var rel in instances)
        {
            CheckText(rel, File.ReadAllText(Repo.P(rel)), problems);
        }
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        Console.WriteLine(problems.Count == 0 ? Msg.T("schema.ok", ("instancesCount", instances.Count)) : Msg.T("schema.problems", ("problemsCount", problems.Count)));
        return problems.Count == 0 ? 0 : 1;
    }

    /// <summary>원본 하나(저장소 경로와 내용)를 자기 $schema로 검증한다. 인터뷰 결정(ssot/interview/)은 interview check가 이것으로 본다.</summary>
    internal static void CheckText(string rel, string text, List<string> problems)
    {
        using var doc = Parse(rel, text, problems);
        if (doc is null) return;
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("$schema", out var s) || s.ValueKind != JsonValueKind.String)
        {
            problems.Add(Msg.T("schema.missingSchema", ("rel", rel)));
            return;
        }
        var schemaPath = Repo.Rel(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Repo.P(rel))!, s.GetString()!)));
        if (!schemaPath.StartsWith("ssot/schemas/", StringComparison.Ordinal) || !File.Exists(Repo.P(schemaPath)))
        {
            problems.Add(Msg.T("schema.badSchemaPath", ("rel", rel), ("p", s.GetString())));
            return;
        }
        using var schema = Parse(schemaPath, File.ReadAllText(Repo.P(schemaPath)), problems);
        if (schema is null) return;
        Check(schema.RootElement, doc.RootElement, "$", rel, schemaPath, problems);
    }

    static JsonDocument? Parse(string rel, string text, List<string> problems)
    {
        try { return JsonDocument.Parse(text, new() { CommentHandling = JsonCommentHandling.Skip }); }
        catch (JsonException e) { problems.Add(Msg.T("schema.badJson", ("rel", rel), ("message", e.Message))); return null; }
    }

    internal static void Check(JsonElement schema, JsonElement value, string at, string rel, string schemaPath, List<string> problems)
    {
        void P(string m) => problems.Add(Rules.Tag(Rules.Schema, $"{rel} {at}: {m}"));
        if (schema.ValueKind == JsonValueKind.True) return;
        if (schema.ValueKind != JsonValueKind.Object) { problems.Add(Msg.T("schema.notObject", ("schemaPath", schemaPath), ("at", at))); return; }
        foreach (var k in schema.EnumerateObject())
            if (!Annotations.Contains(k.Name) && !Supported.Contains(k.Name))
                problems.Add(Msg.T("schema.unknownKeyword", ("schemaPath", schemaPath), ("kName", k.Name), ("at", at)));

        if (schema.TryGetProperty("type", out var type))
        {
            var types = type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString()!).ToList() : [type.GetString()!];
            if (!types.Any(t => Is(t, value))) { P(Msg.T("schema.type", ("p", string.Join("|", types)), ("valueKind", value.ValueKind))); return; }
        }
        if (schema.TryGetProperty("const", out var c) && !JsonElement.DeepEquals(c, value)) P(Msg.T("schema.const", ("p", c.GetRawText())));
        if (schema.TryGetProperty("enum", out var e) && !e.EnumerateArray().Any(x => JsonElement.DeepEquals(x, value)))
            P(Msg.T("schema.enum", ("p", value.GetRawText()), ("p2", e.GetRawText())));
        if (value.ValueKind == JsonValueKind.String)
        {
            var str = value.GetString()!;
            if (schema.TryGetProperty("pattern", out var pat) && !Regex.IsMatch(str, pat.GetString()!)) P(Msg.T("schema.pattern", ("str", str), ("p", pat.GetString())));
            if (schema.TryGetProperty("format", out var fmt) && fmt.GetString() == "date"
                && !DateOnly.TryParseExact(str, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                P(Msg.T("schema.date", ("str", str)));
        }
        if (value.ValueKind == JsonValueKind.Number && schema.TryGetProperty("minimum", out var min) && value.GetDouble() < min.GetDouble())
            P(Msg.T("schema.minimum", ("p", value.GetRawText()), ("p2", min.GetRawText())));
        if (value.ValueKind == JsonValueKind.Array)
        {
            if (schema.TryGetProperty("minItems", out var mi) && value.GetArrayLength() < mi.GetInt32()) P(Msg.T("schema.minItems", ("p", mi.GetInt32())));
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
                    if (!value.TryGetProperty(r.GetString()!, out _)) P(Msg.T("schema.required", ("p", r.GetString())));
            schema.TryGetProperty("properties", out var props);
            schema.TryGetProperty("additionalProperties", out var additional);
            foreach (var p in value.EnumerateObject())
            {
                if (props.ValueKind == JsonValueKind.Object && props.TryGetProperty(p.Name, out var ps)) Check(ps, p.Value, $"{at}.{p.Name}", rel, schemaPath, problems);
                else if (additional.ValueKind == JsonValueKind.False) P(Msg.T("schema.additional", ("pName", p.Name)));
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
        _ => throw new ToolException(Msg.T("schema.unknownType", ("type", type))),
    };
}
