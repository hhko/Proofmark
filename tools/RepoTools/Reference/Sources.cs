using System.Text.Json;
using System.Text.Json.Serialization;
using RepoTools.Core;

namespace RepoTools.Reference;

/// <summary>ssot/references.json: 참조 저장소 목록의 단일 원천(SSOT). 고정 커밋과 라이선스 분류를 담는다.</summary>
internal sealed record SourcesFile(string Snapshot, List<SourceEntry> Repos);

internal sealed record SourceEntry(
    string Dir,
    string Category,
    string Repo,
    string Commit,
    string License,
    string? LicenseFile,
    string? Note = null,
    List<string>? SkipPaths = null)
{
    /// <summary>폴더 위치 = 라이선스 분류(reference/&lt;category&gt;/&lt;dir&gt;). 인덱스 프로젝트 이름에도 분류가 드러난다.</summary>
    public string Path => Core.Repo.P("reference", Category, Dir);
    public string Url => $"https://github.com/{Repo}.git";
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(SourcesFile))]
internal sealed partial class SourcesJson : JsonSerializerContext;

internal static class Sources
{
    public static readonly string[] Categories = ["permissive", "copyleft", "no-license"];

    public static SourcesFile Load()
    {
        var path = Core.Repo.P("ssot", "references.json");
        if (!File.Exists(path)) throw new ToolException(Msg.T("references.missing"));
        SourcesFile? parsed;
        try { parsed = JsonSerializer.Deserialize(File.ReadAllText(path), SourcesJson.Default.SourcesFile); }
        catch (JsonException e) { throw new ToolException(Msg.T("references.badFormat") + e.Message); }
        var file = parsed ?? throw new ToolException(Msg.T("references.cannotRead"));
        foreach (var r in file.Repos)
        {
            if (!Categories.Contains(r.Category)) throw new ToolException(Msg.T("references.unknownCategory", ("dir", r.Dir), ("category", r.Category), ("p", string.Join(", ", Categories))));
            if (r.Commit.Length != 40) throw new ToolException(Msg.T("references.commitLength", ("dir", r.Dir)));
        }
        var dup = file.Repos.GroupBy(r => r.Dir, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        return dup is null ? file : throw new ToolException(Msg.T("references.duplicateDir", ("dupKey", dup.Key)));
    }

    /// <summary>--only a,b 로 고른 저장소. 없으면 전체.</summary>
    public static List<SourceEntry> Select(SourcesFile file, string? only)
    {
        if (string.IsNullOrEmpty(only)) return file.Repos;
        var names = only.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var missing = names.Where(n => !file.Repos.Any(r => r.Dir.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
        if (missing.Count > 0) throw new ToolException(Msg.T("references.unknownRepo") + string.Join(", ", missing));
        return [.. file.Repos.Where(r => names.Contains(r.Dir, StringComparer.OrdinalIgnoreCase))];
    }

    public static string PolicyRule(string category) => category switch
    {
        "permissive" => "PERMISSIVE: code may be ported/adapted. Keep upstream copyright notice, add entry to our THIRD-PARTY-NOTICES, and note the source path+commit in a comment at the ported code.",
        "copyleft" => "COPYLEFT — IDEAS ONLY. Do NOT copy, translate, or closely paraphrase code, comments, or docs into our package. Write a design note in your own words first and implement from the note. This is an independent implementation, not a legal clean room (an LLM may already know this code), so code that solves the same problem gets a similarity check by a separate, non-coding agent before it merges (AGENTS.md).",
        _ => "REFERENCE ONLY. Cite as a source; do not copy content.",
    };

    /// <summary>각 저장소 루트에 두는 라이선스 표식. 인덱스에도 함께 들어가 검색 결과 옆에 정책이 보인다.</summary>
    public static string PolicyText(SourceEntry r) =>
        $"""
        # LICENSE POLICY — {r.Dir} — {r.License}

        - Category: **{r.Category.ToUpperInvariant()}**
        - Upstream: {r.Repo} @ {r.Commit}
        - License file: {r.LicenseFile ?? "(none)"} · Full table: ../../SOURCES.md
        - Rule for our package: **{PolicyRule(r.Category)}**
        {(r.Note is null ? "" : "- Note: " + r.Note)}
        """.TrimEnd() + "\n";

    public const string PolicyFileName = "_LICENSE_POLICY.md";
}
