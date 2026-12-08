using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Ids;

/// <summary>docs/decisions.md와 옛 ADR의 대체·보완 표시 생성. 저장소 문서를 쓰는 코드라 문장은 저장소 문서 언어로 고정이다(출력 언어와 무관, Msg.cs 머리 주석).</summary>
internal static partial class Ids
{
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
