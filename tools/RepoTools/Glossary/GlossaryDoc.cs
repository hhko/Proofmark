using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Glossary;

/// <summary>docs/glossary.md 생성. 저장소 문서를 쓰는 코드라 문장은 저장소 문서 언어로 고정이다(출력 언어와 무관, Msg.cs 머리 주석).</summary>
internal static partial class Glossary
{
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
