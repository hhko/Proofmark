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
    string? Note = null,
    string? FrozenAt = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(ItemTypesFile))]
internal sealed partial class ItemTypesJson : JsonSerializerContext;

/// <summary>
/// ADR 파일 하나. 번호가 있으면 병합된 결정(accepted), draft-&lt;slug&gt;.md는 초안(proposed)이다. 상태는 손으로 쓰지 않고 파일 이름과 관계에서 계산한다.
/// 머리말에는 새 ADR 쪽의 관계(supersedes, amends)만 둔다. 옛 ADR의 "대체됨" 표시와 색인은 도구가 만든다(ADR 0009).
/// </summary>
internal sealed record Adr(string Number, string Slug, string Path, string Title, List<string> Supersedes, List<string> Amends)
{
    public bool IsDraft => Number.Length == 0;
    /// <summary>문서에서 부르는 이름: `ADR 0008` 또는 `ADR draft-&lt;slug&gt;`.</summary>
    public string Ref => IsDraft ? "ADR draft-" + Slug : "ADR " + Number;
}

internal static partial class Ids
{
    public const string ItemTypesPath = "ssot/item-types.json";
    public const string DecisionsPath = "docs/decisions.md";
    public const string AdrDir = "ssot/adr";

    /// <summary>줄 어디에든 이 표식이 있으면 그 줄의 참조는 검사하지 않는다(옛 이름을 일부러 인용할 때).</summary>
    public const string IgnoreMarker = "refs-ignore";

    /// <summary>옛 ADR 파일 안에서 도구가 쓰는 구역(대체·보완 표시). 동결 검사는 이 구역을 빼고 비교한다.</summary>
    public const string BannerStart = "<!-- 생성: refs render. 직접 고치지 마세요 -->";
    public const string BannerEnd = "<!-- /생성 -->";

    /// <summary>동결 뒤에도 더할 수 있는 정정 줄의 머리.</summary>
    public const string ErrataPrefix = "> 정정(";

    public static readonly string[] Classes = ["append-only", "lifecycle", "living"];

    public static ItemTypesFile LoadItemTypes()
    {
        var path = Repo.P(ItemTypesPath);
        if (!File.Exists(path)) throw new ToolException(ItemTypesPath + Msg.T("file.missing"));
        try { return JsonSerializer.Deserialize(File.ReadAllText(path), ItemTypesJson.Default.ItemTypesFile) ?? throw new ToolException(ItemTypesPath + Msg.T("file.cannotRead")); }
        catch (JsonException e) { throw new ToolException(ItemTypesPath + Msg.T("file.badFormat") + e.Message); }
    }

    [GeneratedRegex(@"^(?:(?<num>\d{4})|draft)-(?<slug>[a-z0-9]+(?:-[a-z0-9]+)*)\.md$")]
    internal static partial Regex AdrFileName();

    /// <summary>ADR 파일 전부(번호 순, 초안은 뒤). 파일 이름 규칙에 맞지 않는 .md는 problems에 넣는다.</summary>
    public const string AdrFile = "refs check#adr-file";

    public static List<Adr> LoadAdrs(List<string> problems)
    {
        var adrs = new List<Adr>();
        foreach (var file in Directory.GetFiles(Repo.P(AdrDir), "*.md").Order(StringComparer.Ordinal))
        {
            var name = System.IO.Path.GetFileName(file);
            var rel = AdrDir + "/" + name;
            var m = AdrFileName().Match(name);
            if (!m.Success) { problems.Add(Rules.Tag(AdrFile, Msg.T("adr.badFileName", ("rel", rel)))); continue; }
            adrs.Add(ParseAdr(m.Groups["num"].Value, m.Groups["slug"].Value, rel, File.ReadAllText(file).ReplaceLineEndings("\n"), problems));
        }
        return [.. adrs.OrderBy(a => a.IsDraft).ThenBy(a => a.Number, StringComparer.Ordinal).ThenBy(a => a.Slug, StringComparer.Ordinal)];
    }

    internal static Adr ParseAdr(string number, string slug, string rel, string text, List<string> problems)
    {
        var meta = new Dictionary<string, string>(StringComparer.Ordinal);
        var body = text;
        if (text.StartsWith("---\n", StringComparison.Ordinal))
        {
            var end = text.IndexOf("\n---\n", 3, StringComparison.Ordinal);
            if (end < 0) problems.Add(Rules.Tag(AdrFile, Msg.T("adr.frontMatterOpen", ("rel", rel))));
            else
            {
                foreach (var line in text[4..end].Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var colon = line.IndexOf(':');
                    if (colon < 0) { problems.Add(Rules.Tag(AdrFile, Msg.T("adr.frontMatterLine", ("rel", rel), ("line", line)))); continue; }
                    meta[line[..colon].Trim()] = line[(colon + 1)..].Trim();
                }
                body = text[(end + 5)..];
            }
        }
        var title = body.Split('\n').FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal))?[2..].Trim() ?? "";
        if (title.Length == 0) problems.Add(Rules.Tag(AdrFile, Msg.T("adr.titleMissing", ("rel", rel))));
        foreach (var key in meta.Keys.Where(k => k is not ("supersedes" or "amends")))
            problems.Add(Rules.Tag(AdrFile, Msg.T("adr.unknownKey", ("rel", rel), ("key", key))));
        return new Adr(number, slug, rel, title, List(meta, "supersedes"), List(meta, "amends"));
    }

    static List<string> List(Dictionary<string, string> meta, string key) =>
        meta.TryGetValue(key, out var v)
            ? [.. v.Trim('[', ']').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.Trim('"', '\''))]
            : [];

    /// <summary>ADR 번호 하나가 실제로 있는가. 다른 도구(experiments)가 adr 필드를 검사할 때 쓴다.</summary>
    public static bool AdrExists(string number) => LoadAdrs([]).Any(a => a.Number == number);

    /// <summary>계산한 상태: 초안은 proposed, 번호가 있으면 accepted, 다른 ADR이 supersedes로 가리키면 superseded.</summary>
    public static string Status(Adr a, List<Adr> all) =>
        a.IsDraft ? "proposed" : all.Any(o => !o.IsDraft && o.Supersedes.Contains(a.Number)) ? "superseded" : "accepted";

    /// <summary>옛 ADR에 들어갈 생성 구역(들어오는 관계가 없으면 null). 병합된 ADR이 가리킬 때만 표시한다.</summary>
    public static string? Banner(Adr a, List<Adr> all)
    {
        var by = all.Where(o => !o.IsDraft && o.Supersedes.Contains(a.Number)).Select(o => $"`{o.Ref}`").ToList();
        var am = all.Where(o => !o.IsDraft && o.Amends.Contains(a.Number)).Select(o => $"`{o.Ref}`").ToList();
        if (a.IsDraft || by.Count + am.Count == 0) return null;
        var parts = new List<string>();
        if (by.Count > 0) parts.Add($"이 결정은 {string.Join(", ", by)}이 대체했습니다. 지금 유효한 결정은 그쪽을 봅니다.");
        if (am.Count > 0) parts.Add($"{string.Join(", ", am)}이 이 결정의 일부를 바꿨습니다.");
        return $"{BannerStart}\n> {string.Join(" ", parts)}\n{BannerEnd}\n";
    }

    /// <summary>파일 텍스트에 생성 구역을 넣거나 바꾸거나 뺀다. 위치는 머리말 바로 뒤(머리말이 없으면 맨 앞).</summary>
    public static string WithBanner(string text, string? banner)
    {
        // 정규형: [머리말 + 빈 줄] [구역 + 빈 줄] 본문. 같은 입력이면 몇 번을 돌려도 같은 결과다.
        text = StripBanner(text);
        var at = 0;
        if (text.StartsWith("---\n", StringComparison.Ordinal) && text.IndexOf("\n---\n", 3, StringComparison.Ordinal) is var end and > 0) at = end + 5;
        var head = at > 0 ? text[..at] + "\n" : "";
        return head + (banner is null ? "" : banner + "\n") + text[at..].TrimStart('\n');
    }

    public static string StripBanner(string text)
    {
        var s = text.IndexOf(BannerStart, StringComparison.Ordinal);
        if (s < 0) return text;
        var e = text.IndexOf(BannerEnd, s, StringComparison.Ordinal);
        if (e < 0) return text;
        e += BannerEnd.Length;
        while (e < text.Length && text[e] == '\n') e++;
        return text[..s] + text[e..];
    }

    /// <summary>docs/decisions.md: ADR 목록과 관계. 지금 지킬 규칙은 AGENTS.md와 ssot/가 소유하므로 여기에는 주제 색인을 두지 않는다.</summary>
    public static string RenderDecisions(List<Adr> adrs)
    {
        static string Cell(string s) => s.Replace("|", "\\|");
        var label = new Dictionary<string, string> { ["proposed"] = "초안", ["accepted"] = "유효", ["superseded"] = "대체됨" };
        var sb = new StringBuilder();
        sb.Append("<!-- 생성됨: ssot/adr/*.md → dotnet tasks.cs -- refs render. 직접 편집하지 마세요. -->\n");
        sb.Append("# 결정 색인\n\n");
        sb.Append("ADR(결정 기록)의 목록입니다. ADR은 결정의 이유만 담습니다. 지금 지킬 규칙은 `AGENTS.md`와 `ssot/`에 있습니다. 상태는 파일 이름과 관계에서 계산하고, 날짜는 git 기록을 봅니다.\n");
        sb.Append("\n| ADR | 제목 | 상태 | 관계 | 위치 |\n|---|---|---|---|---|\n");
        foreach (var a in adrs)
        {
            var rel = new List<string>();
            rel.AddRange(a.Supersedes.Select(x => $"`ADR {x}`을 대체"));
            rel.AddRange(a.Amends.Select(x => $"`ADR {x}`을 보완"));
            rel.AddRange(adrs.Where(o => !o.IsDraft && o.Supersedes.Contains(a.Number) && !a.IsDraft).Select(o => $"`{o.Ref}`이 대체"));
            rel.AddRange(adrs.Where(o => !o.IsDraft && o.Amends.Contains(a.Number) && !a.IsDraft).Select(o => $"`{o.Ref}`이 보완"));
            sb.Append($"| `{a.Ref}` | {Cell(a.Title)} | {label[Status(a, adrs)]} | {string.Join(", ", rel)} | {a.Path} |\n");
        }
        return sb.ToString();
    }
}
