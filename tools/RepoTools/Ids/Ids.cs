using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Ids;

/// <summary>
/// ssot/item-types.json: 항목 유형 등록부. 유형마다 부류, 산문 표기, 원본 위치(layout.json 항목), 용어집 용어를 적는다.
/// 경로는 여기서 다시 적지 않고 layout.json의 항목 경로를 가리키기만 한다(ADR 0008).
/// </summary>
internal sealed record ItemTypesFile(int SchemaVersion, List<ItemType> Types);

internal sealed record ItemType(
    string Id,
    string? Term,
    string Class,
    string Identifier,
    string Prose,
    List<string> Layout,
    string? Versioning = null,
    string? Note = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(ItemTypesFile))]
internal sealed partial class ItemTypesJson : JsonSerializerContext;

/// <summary>ADR 파일 하나. 머리말(--- 사이의 key: value)에 상태, 주제, 대체·보완 관계를 둔다.</summary>
internal sealed record Adr(string Number, string Path, string Title, string? Status, List<string> Topics, List<string> SupersededBy, List<string> AmendedBy);

internal static partial class Ids
{
    public const string ItemTypesPath = "ssot/item-types.json";
    public const string DecisionsPath = "docs/decisions.md";

    /// <summary>줄 어디에든 이 표식이 있으면 그 줄의 참조는 검사하지 않는다(옛 이름을 일부러 인용할 때).</summary>
    public const string IgnoreMarker = "refs-ignore";

    public static readonly string[] Classes = ["append-only", "lifecycle", "living"];
    public static readonly string[] AdrStatuses = ["proposed", "accepted", "superseded", "deprecated"];
    public static readonly string[] AdrRoots = ["ssot/adr", "src/*/ssot/adr"];

    public static ItemTypesFile LoadItemTypes()
    {
        var path = Repo.P(ItemTypesPath);
        if (!File.Exists(path)) throw new ToolException(ItemTypesPath + "이 없습니다.");
        try { return JsonSerializer.Deserialize(File.ReadAllText(path), ItemTypesJson.Default.ItemTypesFile) ?? throw new ToolException(ItemTypesPath + "을 읽지 못했습니다."); }
        catch (JsonException e) { throw new ToolException(ItemTypesPath + " 형식 오류: " + e.Message); }
    }

    [GeneratedRegex(@"^(?<num>\d{4})-[a-z0-9]+(?:-[a-z0-9]+)*\.md$")]
    private static partial Regex AdrFileName();

    /// <summary>ADR 파일 전부(전역, 컴포넌트). 파일 이름 규칙에 맞지 않는 .md는 problems에 넣는다.</summary>
    public static List<Adr> LoadAdrs(List<string> problems)
    {
        var adrs = new List<Adr>();
        foreach (var dir in AdrRoots.SelectMany(RepoTools.Layout.Layout.Expand).Order(StringComparer.Ordinal))
            foreach (var file in Directory.GetFiles(Repo.P(dir), "*.md").Order(StringComparer.Ordinal))
            {
                var rel = dir + "/" + System.IO.Path.GetFileName(file);
                var m = AdrFileName().Match(System.IO.Path.GetFileName(file));
                if (!m.Success) { problems.Add($"{rel}: ADR 파일 이름은 NNNN-slug.md여야 합니다."); continue; }
                adrs.Add(ParseAdr(m.Groups["num"].Value, rel, File.ReadAllText(file).ReplaceLineEndings("\n"), problems));
            }
        return adrs;
    }

    static Adr ParseAdr(string number, string rel, string text, List<string> problems)
    {
        var meta = new Dictionary<string, string>(StringComparer.Ordinal);
        var body = text;
        if (text.StartsWith("---\n", StringComparison.Ordinal) && text.IndexOf("\n---\n", 3, StringComparison.Ordinal) is var end and > 0)
        {
            foreach (var line in text[4..end].Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var colon = line.IndexOf(':');
                if (colon < 0) { problems.Add($"{rel}: 머리말 줄 '{line}'은 key: value 형식이 아닙니다."); continue; }
                meta[line[..colon].Trim()] = line[(colon + 1)..].Trim();
            }
            body = text[(end + 5)..];
        }
        else problems.Add($"{rel}: 머리말(--- status, topics ---)이 없습니다.");
        var title = body.Split('\n').FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal))?[2..].Trim() ?? "";
        if (title.Length == 0) problems.Add($"{rel}: 제목(# ...)이 없습니다.");
        foreach (var key in meta.Keys.Where(k => k is not ("status" or "date" or "topics" or "superseded-by" or "amended-by")))
            problems.Add($"{rel}: 알 수 없는 머리말 키 '{key}'(status, date, topics, superseded-by, amended-by).");
        return new Adr(number, rel, title, meta.GetValueOrDefault("status"), List(meta, "topics"), List(meta, "superseded-by"), List(meta, "amended-by"));
    }

    static List<string> List(Dictionary<string, string> meta, string key) =>
        meta.TryGetValue(key, out var v)
            ? [.. v.Trim('[', ']').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.Trim('"', '\''))]
            : [];

    /// <summary>ADR 번호 하나가 실제로 있는가. 다른 도구(experiments)가 adr 필드를 검사할 때 쓴다.</summary>
    public static bool AdrExists(string number) => LoadAdrs([]).Any(a => a.Number == number);

    /// <summary>docs/decisions.md: 주제별 현재 결정과 전체 목록. ADR 머리말만으로 결정된다. 역방향 관계(대체함, 보완함)는 여기서 만든다.</summary>
    public static string RenderDecisions(List<Adr> adrs)
    {
        static string Cell(string s) => s.Replace("|", "\\|");
        var sb = new StringBuilder();
        sb.Append("<!-- 생성됨: ADR 머리말 → dotnet tasks.cs -- refs render. 직접 편집하지 마세요. -->\n");
        sb.Append("# 결정 색인\n\n");
        sb.Append("ADR(결정 기록)의 목록입니다. 원본은 각 ADR 파일의 머리말이고, 규칙은 `ADR 0008`에 있습니다. 지금 유효한 결정은 주제별 표에서 찾습니다.\n");
        sb.Append("\n## 주제별 현재 결정\n\n| 주제 | ADR |\n|---|---|\n");
        var current = adrs.Where(a => a.Status == "accepted").ToList();
        foreach (var topic in current.SelectMany(a => a.Topics).Distinct().Order(StringComparer.Ordinal))
            sb.Append($"| {topic} | {string.Join(", ", current.Where(a => a.Topics.Contains(topic)).Select(a => $"`ADR {a.Number}` {Cell(a.Title)}"))} |\n");
        sb.Append("\n## 전체\n\n| ADR | 제목 | 상태 | 주제 | 관계 | 위치 |\n|---|---|---|---|---|---|\n");
        foreach (var a in adrs.OrderBy(a => a.Number, StringComparer.Ordinal))
        {
            var rel = new List<string>();
            rel.AddRange(a.SupersededBy.Select(x => $"`ADR {x}`이 대체"));
            rel.AddRange(a.AmendedBy.Select(x => $"`ADR {x}`이 보완"));
            rel.AddRange(adrs.Where(o => o.SupersededBy.Contains(a.Number)).Select(o => $"`ADR {o.Number}`을 대체"));
            rel.AddRange(adrs.Where(o => o.AmendedBy.Contains(a.Number)).Select(o => $"`ADR {o.Number}`을 보완"));
            sb.Append($"| `ADR {a.Number}` | {Cell(a.Title)} | {a.Status} | {string.Join(", ", a.Topics)} | {string.Join(", ", rel)} | {a.Path} |\n");
        }
        return sb.ToString();
    }
}
