using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Glossary;

/// <summary>ssot/glossary.json: 용어의 단일 원천. 정의와 사용 금지어, 검사 범위를 담는다.</summary>
internal sealed record GlossaryFile(GlossaryScope Scope, List<Term> Terms);

internal sealed record GlossaryScope(List<string> Include, List<string>? Exclude = null);

internal sealed record Term(
    string Id,
    [property: JsonPropertyName("term")] string TermName,
    List<string> Context,
    string Definition,
    List<string>? Avoid = null,
    List<string>? Related = null,
    string? Status = null,
    string? ReplacedBy = null)
{
    /// <summary>폐기된 용어는 그 이름 자체가 "쓰지 않을 말"이 되고, ReplacedBy가 대신 쓸 말이다.</summary>
    public bool Deprecated => Status == "deprecated";
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(GlossaryFile))]
internal sealed partial class GlossaryJson : JsonSerializerContext;

internal static class Glossary
{
    public const string RenderedPath = "docs/glossary.md";

    /// <summary>줄 끝에 이 표식이 있으면 그 줄의 사용 금지어는 허용한다(다른 라이브러리 용어 인용 등).</summary>
    public const string IgnoreMarker = "glossary-ignore";

    static readonly string[] Contexts = ["engine", "collab", "repo"];
    static readonly string[] Statuses = ["active", "deprecated"];

    public static GlossaryFile Load()
    {
        var path = Repo.P("ssot", "glossary.json");
        if (!File.Exists(path)) throw new ToolException("ssot/glossary.json이 없습니다.");
        GlossaryFile? parsed;
        try { parsed = JsonSerializer.Deserialize(File.ReadAllText(path), GlossaryJson.Default.GlossaryFile); }
        catch (JsonException e) { throw new ToolException("ssot/glossary.json 형식 오류: " + e.Message); }
        var file = parsed ?? throw new ToolException("ssot/glossary.json을 읽지 못했습니다.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in file.Terms)
        {
            if (!ids.Add(t.Id)) throw new ToolException($"용어 id 중복: {t.Id}");
            if (t.Context.Count == 0 || t.Context.Any(c => !Contexts.Contains(c))) throw new ToolException($"{t.Id}: context는 {string.Join(", ", Contexts)} 중 하나 이상");
            if (t.Status is { } st && !Statuses.Contains(st)) throw new ToolException($"{t.Id}: status는 {string.Join(", ", Statuses)} 중 하나");
        }
        foreach (var t in file.Terms.Where(t => t.Deprecated))
            if (t.ReplacedBy is null || !file.Terms.Any(x => x.Id == t.ReplacedBy && !x.Deprecated))
                throw new ToolException($"{t.Id}: 폐기된 용어에는 살아 있는 용어를 가리키는 replacedBy가 필요합니다.");
        foreach (var t in file.Terms)
            foreach (var r in t.Related ?? [])
                if (!ids.Contains(r)) throw new ToolException($"{t.Id}: related '{r}'는 없는 용어입니다.");
        var avoidOwner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in file.Terms)
            foreach (var w in t.Avoid ?? [])
            {
                if (avoidOwner.TryGetValue(w, out var other)) throw new ToolException($"사용 금지어 '{w}'가 {other}와 {t.Id}에 중복됩니다.");
                if (file.Terms.Any(x => !x.Deprecated && x.TermName.Equals(w, StringComparison.OrdinalIgnoreCase))) throw new ToolException($"{t.Id}: '{w}'는 용어 자체라서 금지할 수 없습니다.");
                avoidOwner[w] = t.Id;
            }
        return file;
    }

    /// <summary>검사할 금지어: 살아 있는 용어의 avoid 목록 + 폐기된 용어의 이름(대신 replacedBy를 쓴다).</summary>
    public static List<(string Word, Term Term)> AvoidList(GlossaryFile file)
    {
        var byId = file.Terms.ToDictionary(t => t.Id, StringComparer.Ordinal);
        return
        [
            .. file.Terms.Where(t => !t.Deprecated).SelectMany(t => (t.Avoid ?? []).Select(w => (w, t))),
            .. file.Terms.Where(t => t.Deprecated).Select(t => (t.TermName, byId[t.ReplacedBy!])),
        ];
    }

    /// <summary>영문은 단어 경계, 대소문자 무시. 한글 등 단어 경계가 없는 문자는 부분 문자열로 찾는다.</summary>
    public static Regex Pattern(string word)
    {
        var escaped = Regex.Escape(word).Replace("\\ ", "\\s+");
        var ascii = word.All(char.IsAscii);
        return new Regex(ascii ? $@"(?<![\w-]){escaped}(?![\w-])" : escaped, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    /// <summary>glob을 정규식으로: ** 는 / 를 넘고, * 는 넘지 않는다. 경로 구분자는 항상 /.</summary>
    public static Regex Glob(string glob)
    {
        var sb = new StringBuilder("^");
        for (var i = 0; i < glob.Length; i++)
        {
            if (glob[i] == '*' && i + 1 < glob.Length && glob[i + 1] == '*')
            {
                var slash = i + 2 < glob.Length && glob[i + 2] == '/';
                sb.Append(slash ? "(?:.*/)?" : ".*");
                i += slash ? 2 : 1;
            }
            else if (glob[i] == '*') sb.Append("[^/]*");
            else sb.Append(Regex.Escape(glob[i].ToString()));
        }
        return new Regex(sb.Append('$').ToString(), RegexOptions.CultureInvariant);
    }

    /// <summary>docs/glossary.md 내용. glossary.json만으로 결정된다.</summary>
    public static string Render(GlossaryFile file)
    {
        var byId = file.Terms.ToDictionary(t => t.Id, StringComparer.Ordinal);
        var sb = new StringBuilder();
        sb.Append("<!-- 생성됨: ssot/glossary.json → dotnet tasks.cs -- glossary render. 직접 편집하지 마세요. -->\n");
        sb.Append("# 용어집\n\n");
        sb.Append("Proofmark에서 쓰는 말의 정의입니다. 사용 금지어는 `dotnet tasks.cs -- glossary check`가 검사합니다.\n");
        foreach (var t in file.Terms.OrderBy(t => t.TermName, StringComparer.OrdinalIgnoreCase))
        {
            sb.Append($"\n## {t.TermName}\n\n");
            var deprecated = t.Deprecated ? $" · **폐기됨**, 대신: {byId[t.ReplacedBy!].TermName}" : "";
            sb.Append($"`{t.Id}` · {string.Join(", ", t.Context)}{deprecated}\n\n{t.Definition}\n");
            if (t.Avoid is { Count: > 0 }) sb.Append($"\n_쓰지 않는 말_: {string.Join(", ", t.Avoid)}\n");
            if (t.Related is { Count: > 0 }) sb.Append($"\n_관련_: {string.Join(", ", t.Related.Select(r => byId[r].TermName))}\n");
        }
        return sb.ToString();
    }
}
