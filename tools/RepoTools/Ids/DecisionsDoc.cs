using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Ids;

/// <summary>docs/decisions.md와 옛 ADR의 대체·보완 표시 생성. 저장소 문서를 쓰는 코드라 문장은 저장소 문서 언어로 고정이다(출력 언어와 무관, Msg.cs 머리 주석).</summary>
internal static partial class Ids
{
    /// <summary>
    /// 수락한 ADR에 들어갈 생성 구역(넣을 말이 없으면 null). 세 가지를 계산해 보인다.
    /// 수락한 ADR이 대체·보완했는지, 초안 ADR이 보완하려는지(수락 전이라도 읽는 사람이 옛 결정을 믿지 않게),
    /// 본문에 마일스톤 번호가 있는지(동결된 본문의 번호는 수락 당시의 계획이고, 지금 배정은 로드맵이 원본이다).
    /// </summary>
    public static string? Banner(Adr a, List<Adr> all, string text = "", IReadOnlySet<string>? milestones = null)
    {
        if (a.IsDraft) return null;
        var by = all.Where(o => !o.IsDraft && o.Supersedes.Contains(a.Number)).Select(o => $"`{o.Ref}`").ToList();
        var am = all.Where(o => !o.IsDraft && o.Amends.Contains(a.Number)).Select(o => $"`{o.Ref}`").ToList();
        var pending = all.Where(o => o.IsDraft && (o.Amends.Contains(a.Number) || o.Supersedes.Contains(a.Number))).Select(o => $"`{o.Ref}`").ToList();
        var numbers = milestones is not null && StripBanner(text).Split('\n').Any(l => MilestoneMentions(l, milestones).Any());
        List<string> parts = [];
        if (by.Count > 0) parts.Add($"이 결정은 {string.Join(", ", by)}이 대체했습니다. 지금 유효한 결정은 그쪽을 봅니다.");
        if (am.Count > 0) parts.Add($"{string.Join(", ", am)}이 이 결정의 일부를 바꿨습니다.");
        if (pending.Count > 0) parts.Add($"초안 {string.Join(", ", pending)}이 이 결정을 바꾸려 합니다(수락 전).");
        if (numbers) parts.Add("본문의 마일스톤 번호는 수락 당시의 계획입니다. 지금 배정은 `ssot/roadmap.md`를 봅니다.");
        if (parts.Count == 0) return null;
        return $"{BannerStart}\n> {string.Join(" ", parts)}\n{BannerEnd}\n";
    }

    /// <summary>한 줄에서 마일스톤 식별자로 읽히는 토큰(맨 번호, `ms:` 표기). 버전 표기 v0.1.0, v1.0.0, MPL-2.0 같은 것은 아니다(순수 함수).</summary>
    public static IEnumerable<string> MilestoneMentions(string line, IReadOnlySet<string> milestones) =>
        MilestoneToken().Matches(line).Select(m => m.Groups["id"].Value).Where(milestones.Contains);

    [GeneratedRegex(@"(?<![A-Za-z0-9_.\-/])(?<id>pre-\d+\.\d+\.\d+|\d+\.\d+\.\d+)(?![A-Za-z0-9_.%]|\.\d)")]
    private static partial Regex MilestoneToken();

    /// <summary>docs/decisions.md: ADR 목록과 관계. 지금 지킬 규칙은 AGENTS.md와 ssot/가 소유하므로 여기에는 주제 색인을 두지 않는다.</summary>
    /// <summary>수락 사건의 설명. 사건을 판정하는 코드가 갖는다(Ids.AcceptEvents).</summary>
    static readonly Dictionary<string, string> AcceptText = new(StringComparer.Ordinal)
    {
        [EvidenceClose] = "초안은 증거 항목 하나를 갖고, 그 항목의 마일스톤을 닫을 때 수락합니다. 증거 항목은 `ssot/roadmap.json`의 설계 묶음(묶음의 첫 마일스톤)이거나, 머리말 `evidence`가 가리키는 기준(`crit:<id>`) 또는 기능(`feature:<id>`)입니다.",
        [FirstEnforcement] = "그 결정을 처음 강제하는 커밋에서 수락합니다. 마일스톤을 닫을 때 남은 초안은 `release check`가 남은 일로 보입니다.",
    };

    public static string RenderDecisions(List<Adr> adrs, IReadOnlyList<AdrScope> scopes)
    {
        static string Cell(string s) => s.Replace("|", "\\|");
        var label = new Dictionary<string, string> { ["proposed"] = "초안", ["accepted"] = "유효", ["superseded"] = "대체됨" };
        var sb = new StringBuilder();
        sb.Append("<!-- 생성됨: ssot/adr/*.md → dotnet tasks.cs -- refs render. 직접 편집하지 마세요. -->\n");
        sb.Append("# 결정 색인\n\n");
        sb.Append("ADR(결정 기록)의 목록입니다. ADR은 결정의 이유만 담습니다. 지금 지킬 규칙은 `AGENTS.md`와 `ssot/`에 있습니다. 상태는 파일 이름과 관계에서 계산하고, 날짜는 git 기록을 봅니다.\n");
        // 범주는 ADR 머리말의 scope이고, 이름과 뜻은 item-types.json의 adr.scopes가 갖는다(ADR 0019). 수락 사건의 설명은 판정하는 코드가 갖는다.
        var kinds = scopes.Select(s => (Title: $"{s.Title}(`{s.Id}`)", Rule: s.Meaning + " " + AcceptText.GetValueOrDefault(s.Accept, ""), In: (Func<Adr, bool>)(a => a.Scope == s.Id))).ToList();
        string[] states = ["accepted", "proposed", "superseded"];
        sb.Append("\n## 건수\n\n범주는 ADR 머리말의 `scope`이고, 목록과 뜻은 `ssot/item-types.json`의 `adr.scopes`에 있습니다. 범주가 수락 시점을 정합니다.\n\n| 범주 | 유효 | 초안 | 대체됨 | 합계 |\n|---|---|---|---|---|\n");
        foreach (var (title, _, inKind) in kinds)
        {
            var n = states.Select(st => adrs.Count(a => inKind(a) && Status(a, adrs) == st)).ToArray();
            sb.Append($"| {title} | {n[0]} | {n[1]} | {n[2]} | {n.Sum()} |\n");
        }
        var total = states.Select(st => adrs.Count(a => Status(a, adrs) == st)).ToArray();
        sb.Append($"| 합계 | {total[0]} | {total[1]} | {total[2]} | {total.Sum()} |\n");
        foreach (var (title, rule, inKind) in kinds)
        {
            sb.Append($"\n## {title}\n\n{rule}\n\n| ADR | 제목 | 상태 | 관계 | 위치 |\n|---|---|---|---|---|\n");
            foreach (var a in adrs.Where(inKind))
            {
                List<string> rel = [];
                rel.AddRange(a.Supersedes.Select(x => $"`ADR {x}`을 대체"));
                rel.AddRange(a.Amends.Select(x => $"`ADR {x}`을 보완"));
                rel.AddRange(adrs.Where(o => !o.IsDraft && o.Supersedes.Contains(a.Number) && !a.IsDraft).Select(o => $"`{o.Ref}`이 대체"));
                rel.AddRange(adrs.Where(o => !o.IsDraft && o.Amends.Contains(a.Number) && !a.IsDraft).Select(o => $"`{o.Ref}`이 보완"));
                sb.Append($"| `{a.Ref}` | {Cell(a.Title)} | {label[Status(a, adrs)]} | {string.Join(", ", rel)} | {a.Path} |\n");
            }
        }
        return sb.ToString();
    }
}
