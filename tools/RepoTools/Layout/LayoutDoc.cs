using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RepoTools.Core;

namespace RepoTools.Layout;

/// <summary>docs/repo-layout.md 생성. 저장소 문서를 쓰는 코드라 문장은 저장소 문서 언어로 고정이다(출력 언어와 무관, Msg.cs 머리 주석).</summary>
internal static partial class Layout
{
    /// <summary>docs/repo-layout.md 내용. layout.json만으로 결정되므로 같은 입력이면 같은 출력이다.</summary>
    public static string Render(LayoutFile file)
    {
        var sb = new StringBuilder();
        sb.Append("<!-- 생성됨: ssot/layout.json → dotnet tasks.cs -- layout render. 직접 편집하지 마세요. -->\n");
        sb.Append("# 저장소 폴더 정책\n\n");
        sb.Append("원칙은 지역성입니다. 관련된 것은 함께 두고, 두 컴포넌트 이상에 걸치는 것만 루트로 올립니다.\n");
        sb.Append("원본(결정, 사실 데이터)은 `ssot/`에, 설명은 `docs/`에 두며, 같은 규칙을 컴포넌트 안(`src/<컴포넌트>/ssot`, `docs`)에도 적용합니다.\n");
        sb.Append("`dotnet tasks.cs -- layout check`가 실제 폴더, `.gitignore`, 이 문서가 정책과 일치하는지 검사합니다.\n");
        (string Kind, string Title, string Rule)[] groups =
        [
            ("source", "원본", "git으로 추적합니다. 사람이 편집하고 리뷰합니다."),
            ("generated", "생성물", "git으로 추적하지만 직접 편집하지 않습니다. 원본에서 다시 생성합니다."),
            ("experiment", "실험", "git으로 추적하지만 제품 빌드에서 빠지고, 제품 프로젝트가 참조하면 안 됩니다. 결론이 나면 판정을 experiment.json에 남기고, 결정이 바뀌면 ADR을 씁니다. 보관할 때는 코드가 있던 마지막 커밋에 exp/<slug> 태그를 달고 같은 컴포넌트의 experiments/archive/<slug>/로 옮겨 README와 experiment.json만 남깁니다."),
            ("record", "기록", "추가만 할 수 있습니다. 마지막 커밋에 있던 기록 파일은 수정, 삭제할 수 없습니다."),
            ("regenerable", "재생성 가능", "git이 무시합니다. 언제든 지우고 다시 만들 수 있습니다."),
            ("machine-local", "머신 로컬", "git이 무시하거나 저장소 밖에 있습니다. 사람과 머신마다 다릅니다."),
        ];
        foreach (var (kind, title, rule) in groups)
        {
            var entries = file.Entries.Where(e => e.Kind == kind).ToList();
            if (entries.Count == 0) continue;
            sb.Append($"\n## {title} (`{kind}`)\n\n{rule}\n\n| 경로 | 목적 | 원천 · 재생성 |\n|---|---|---|\n");
            foreach (var e in entries)
            {
                var path = e.External ? (e.Default is null ? $"`{e.Path}` (저장소 밖)" : $"`{e.Path}` (저장소 밖, 기본값 `{e.Default}`)") : $"`{e.Path}`";
                var origin = string.Join(" · ", new[] { e.Origin is null ? null : $"`{e.Origin}`", e.Regenerate is null ? null : $"`{e.Regenerate}`" }.OfType<string>());
                sb.Append($"| {path} | {e.Purpose.Replace("|", "\\|")} | {origin} |\n");
            }
        }
        return sb.ToString();
    }
}
