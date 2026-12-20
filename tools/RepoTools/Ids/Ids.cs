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
    List<AdrScope>? Scopes = null,
    List<ItemTopic>? Topics = null);

/// <summary>ADR 범주 하나(item-types.json의 adr.scopes). Accept는 문장이 아니라 코드가 판정하는 수락 사건의 키다(Ids.AcceptEvents).</summary>
internal sealed record AdrScope(string Id, string Title, string Meaning, string Accept);

/// <summary>인터뷰 결정의 주제 하나(item-types.json의 interview.topics). Id는 생성 문서의 파일 이름이고, 결정은 Title로 주제를 적는다.</summary>
internal sealed record ItemTopic(string Id, string Title);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(ItemTypesFile))]
internal sealed partial class ItemTypesJson : JsonSerializerContext;

/// <summary>
/// ADR 파일 하나. 번호가 있으면 병합된 결정(accepted), draft-&lt;slug&gt;.md는 초안(proposed)이다. 상태는 손으로 쓰지 않고 파일 이름과 관계에서 계산한다.
/// 머리말에는 새 ADR 쪽의 관계(supersedes, amends)만 둔다. 옛 ADR의 "대체됨" 표시와 색인은 도구가 만든다(ADR 0009).
/// </summary>
/// <param name="Scope">영향 범위(머리말 scope): product는 Proofmark를 쓰는 사람과 엔진, repo는 이 저장소가 일하는 방식. 수락 사건의 종류를 정한다(ADR 0019).</param>
/// <param name="Evidence">설계 묶음에 들지 않은 초안의 증거 항목(머리말 evidence, 문서 표기처럼 백틱으로 감싼다): crit:&lt;id&gt; 또는 feature:&lt;id&gt;. 수락할 마일스톤은 그 항목의 마일스톤이다(ADR 0020).</param>
internal sealed record Adr(string Number, string Slug, string Path, string Title, List<string> Supersedes, List<string> Amends, string Scope = "", string Evidence = "")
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

    /// <summary>옛 ADR 파일 안에서 도구가 쓰는 구역(대체·보완 표시). 표식은 DocSyntax.</summary>
    public const string BannerStart = DocSyntax.BannerStart;
    public const string BannerEnd = DocSyntax.BannerEnd;

    /// <summary>동결 뒤에도 더할 수 있는 정정 줄의 머리.</summary>
    public const string ErrataPrefix = DocSyntax.ErrataPrefix;

    public static readonly string[] Classes = ["append-only", "lifecycle", "living"];

    public static ItemTypesFile LoadItemTypes()
    {
        var path = Repo.P(ItemTypesPath);
        if (!File.Exists(path)) throw new ToolException(ItemTypesPath + Msg.T("file.missing"));
        try { return JsonSerializer.Deserialize(File.ReadAllText(path), ItemTypesJson.Default.ItemTypesFile) ?? throw new ToolException(ItemTypesPath + Msg.T("file.cannotRead")); }
        catch (JsonException e) { throw new ToolException(ItemTypesPath + Msg.T("file.badFormat") + e.Message); }
    }

    /// <summary>수락한(번호 있는) ADR 파일인가. 동결 검사와 같은 기준이다.</summary>
    public static bool IsAcceptedAdr(string rel) =>
        rel.StartsWith(AdrDir + "/", StringComparison.Ordinal) && AdrFileName().Match(Path.GetFileName(rel)) is { Success: true } m && m.Groups["num"].Success;

    [GeneratedRegex(@"^(?:(?<num>\d{4})|draft)-(?<slug>[a-z0-9]+(?:-[a-z0-9]+)*)\.md$")]
    internal static partial Regex AdrFileName();

    public static List<Adr> LoadAdrs(List<string> problems)
    {
        List<Adr> adrs = [];
        foreach (var file in Directory.GetFiles(Repo.P(AdrDir), "*.md").Order(StringComparer.Ordinal))
        {
            var name = System.IO.Path.GetFileName(file);
            var rel = AdrDir + "/" + name;
            var m = AdrFileName().Match(name);
            if (!m.Success) { problems.Add(Rules.Tag(Rules.AdrFile, Msg.T("adr.badFileName", ("rel", rel)))); continue; }
            adrs.Add(ParseAdr(m.Groups["num"].Value, m.Groups["slug"].Value, rel, File.ReadAllText(file).ReplaceLineEndings("\n"), problems));
        }
        return [.. adrs.OrderBy(a => a.IsDraft).ThenBy(a => a.Number, StringComparer.Ordinal).ThenBy(a => a.Slug, StringComparer.Ordinal)];
    }

    internal static Adr ParseAdr(string number, string slug, string rel, string text, List<string> problems)
    {
        Dictionary<string, string> meta = [with(StringComparer.Ordinal)];
        var body = text;
        if (text.StartsWith("---\n", StringComparison.Ordinal))
        {
            var end = text.IndexOf("\n---\n", 3, StringComparison.Ordinal);
            if (end < 0) problems.Add(Rules.Tag(Rules.AdrFile, Msg.T("adr.frontMatterOpen", ("rel", rel))));
            else
            {
                foreach (var line in text[4..end].Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var colon = line.IndexOf(':');
                    if (colon < 0) { problems.Add(Rules.Tag(Rules.AdrFile, Msg.T("adr.frontMatterLine", ("rel", rel), ("line", line)))); continue; }
                    meta[line[..colon].Trim()] = line[(colon + 1)..].Trim();
                }
                body = text[(end + 5)..];
            }
        }
        var title = body.Split('\n').FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal))?[2..].Trim() ?? "";
        if (title.Length == 0) problems.Add(Rules.Tag(Rules.AdrFile, Msg.T("adr.titleMissing", ("rel", rel))));
        foreach (var key in meta.Keys.Where(k => k is not ("supersedes" or "amends" or "scope" or "evidence")))
            problems.Add(Rules.Tag(Rules.AdrFile, Msg.T("adr.unknownKey", ("rel", rel), ("key", key))));
        var scope = meta.GetValueOrDefault("scope") ?? "";
        return new Adr(number, slug, rel, title, List(meta, "supersedes"), List(meta, "amends"), scope, (meta.GetValueOrDefault("evidence") ?? "").Trim('`'));
    }

    /// <summary>
    /// 코드가 판정하는 수락 사건(ADR 0019). 범주의 이름과 뜻은 item-types.json이 갖고, 범주는 이 가운데 하나를 고른다.
    /// 두 사건 모두 결정이 현실에서 처음 확인되는 때다(ADR 0020).
    /// evidence-close: 초안은 증거 항목 하나를 갖는다. 설계 묶음에 들거나, 머리말 evidence로 기준이나 기능을 가리킨다.
    /// 그 항목의 마일스톤(묶음은 첫 마일스톤)을 닫을 때 수락한다.
    /// first-enforcement: 처음 강제하는 커밋에서 수락하고, 마일스톤을 닫을 때 남은 초안은 남은 일이다.
    /// </summary>
    public const string EvidenceClose = "evidence-close";
    public const string FirstEnforcement = "first-enforcement";
    public static readonly string[] AcceptEvents = [EvidenceClose, FirstEnforcement];

    /// <summary>머리말 evidence에 쓸 수 있는 항목의 접두어. 기준은 문서 표기(crit:)를 그대로 쓰고, 기능은 문서 표기가 없어 feature:를 쓴다.</summary>
    public const string EvidenceCriterion = "crit:";
    public const string EvidenceFeature = "feature:";

    /// <summary>ADR 범주 등록부(item-types.json의 adr.scopes).</summary>
    public static List<AdrScope> LoadAdrScopes() => LoadItemTypes().Types.FirstOrDefault(t => t.Id == "adr")?.Scopes ?? [];

    static List<string> List(Dictionary<string, string> meta, string key) =>
        meta.TryGetValue(key, out var v)
            ? [.. v.Trim('[', ']').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.Trim('"', '\''))]
            : [];

    /// <summary>ADR 번호 하나가 실제로 있는가. 다른 도구(experiments)가 adr 필드를 검사할 때 쓴다.</summary>
    public static bool AdrExists(string number) => LoadAdrs([]).Any(a => a.Number == number);

    /// <summary>계산한 상태: 초안은 proposed, 번호가 있으면 accepted, 다른 ADR이 supersedes로 가리키면 superseded.</summary>
    public static string Status(Adr a, List<Adr> all) =>
        a.IsDraft ? "proposed" : all.Any(o => !o.IsDraft && o.Supersedes.Contains(a.Number)) ? "superseded" : "accepted";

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

}
