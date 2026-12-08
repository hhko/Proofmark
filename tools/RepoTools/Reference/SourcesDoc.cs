using System.Text.Json;
using System.Text.Json.Serialization;
using RepoTools.Core;

namespace RepoTools.Reference;

/// <summary>reference/SOURCES.md의 목록 표와 _LICENSE_POLICY.md 생성. reference/의 문서는 영어다. 저장소 문서를 쓰는 코드라 문장은 저장소 문서 언어로 고정이다(출력 언어와 무관, Msg.cs 머리 주석).</summary>
internal static partial class Sources
{
    /// <summary>분류의 짧은 이름표. 규칙 문장은 AGENTS.md(참조 코드와 라이선스)가 소유하고, 여기서는 가리키기만 한다(ADR 0010).</summary>
    public static string PolicyLabel(string category) => category switch
    {
        "permissive" => "PERMISSIVE: may be ported, with notices",
        "copyleft" => "COPYLEFT: ideas only, never copy, translate or closely paraphrase",
        _ => "NO LICENSE: cite only, copy nothing",
    };
    /// <summary>각 저장소 루트에 두는 라이선스 표식. 인덱스에도 함께 들어가 검색 결과 옆에 분류가 보인다.</summary>
    public static string PolicyText(SourceEntry r) =>
        $"""
        # LICENSE POLICY: {r.Dir} ({r.License})

        - **{PolicyLabel(r.Category)}**
        - Rules: AGENTS.md, section "참조 코드와 라이선스" (repository root)
        - Upstream: {r.Repo} @ {r.Commit}
        - License file: {r.LicenseFile ?? "(none)"} · All sources: ../../SOURCES.md
        {(r.Note is null ? "" : "- Note: " + r.Note)}
        """.TrimEnd() + "\n";
    public const string SourcesDocPath = "reference/SOURCES.md";
    public const string TableStart = "<!-- generated:sources -->";
    public const string TableEnd = "<!-- /generated:sources -->";
    /// <summary>SOURCES.md의 고정 목록 표(생성 구역). 원본은 references.json 하나다.</summary>
    public static string RenderTable(SourcesFile file)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"Snapshot date: {file.Snapshot}. Generated from `ssot/references.json` by `dotnet tasks.cs -- reference render`; do not edit this table.\n\n");
        sb.Append("| Dir | Category | Repository | Commit | License | License file |\n|---|---|---|---|---|---|\n");
        foreach (var r in file.Repos.OrderBy(r => Array.IndexOf(Categories, r.Category)).ThenBy(r => r.Dir, StringComparer.OrdinalIgnoreCase))
            sb.Append($"| {r.Dir} | {r.Category} | https://github.com/{r.Repo} | {r.Commit} | {r.License} | {(r.LicenseFile is null ? "(none)" : "`" + r.LicenseFile + "`")} |\n");
        return sb.ToString();
    }
    /// <summary>문서의 생성 구역을 채운다. 구역 표식이 없으면 null.</summary>
    public static string? FillTable(string doc, SourcesFile file)
    {
        var a = doc.IndexOf(TableStart, StringComparison.Ordinal);
        var b = doc.IndexOf(TableEnd, StringComparison.Ordinal);
        if (a < 0 || b < a) return null;
        return doc[..(a + TableStart.Length)] + "\n" + RenderTable(file) + doc[b..];
    }
}
