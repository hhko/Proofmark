using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Experiments;

/// <summary>docs/experiments.md 생성. 저장소 문서를 쓰는 코드라 문장은 저장소 문서 언어로 고정이다(출력 언어와 무관, Msg.cs 머리 주석).</summary>
internal static partial class Experiments
{
    /// <summary>docs/experiments.md: 흩어진 실험의 색인. 실험 원본만으로 결정된다.</summary>
    public static string Render(List<Experiment> all)
    {
        var sb = new StringBuilder();
        sb.Append("<!-- 생성됨: */experiments/*/experiment.json → dotnet tasks.cs -- experiments render. 직접 편집하지 마세요. -->\n");
        sb.Append("# 실험 색인\n\n");
        sb.Append("가설을 반증하는 버리는 실험의 목록입니다. 원본은 각 폴더의 `experiment.json`이고, 규칙은 `ADR 0007`과 `ADR 0008`에 있습니다.\n");
        if (all.Count == 0) return sb.Append("\n아직 실험이 없습니다.\n").ToString();
        sb.Append("\n| 만든 날 | ID | 제목 | 상태 | 판정 | 기간 | 관련 기준 | 위치 |\n|---|---|---|---|---|---|---|---|\n");
        foreach (var e in all.OrderBy(e => e.Created, StringComparer.Ordinal).ThenBy(e => e.Id, StringComparer.Ordinal))
        {
            var period = e.Started is null ? "" : $"{e.Started} ~ {e.Deadline}";
            var aliases = e.Aliases is { Count: > 0 } ? $" (옛 이름 {string.Join(", ", e.Aliases)})" : "";
            sb.Append($"| {e.Created} | `exp:{e.Id}`{aliases} | {e.Title.Replace("|", "\\|")} | {e.Status} | {e.Verdict ?? ""} | {period} | {string.Join(", ", e.Criteria.Select(c => $"`crit:{c}`"))} | {e.Folder} |\n");
        }
        return sb.ToString();
    }
}
