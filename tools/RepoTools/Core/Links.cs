using System.Text.RegularExpressions;

namespace RepoTools.Core;

/// <summary>
/// 문서 안의 저장소 경로 링크(ADR draft-path-links). 링크는 git이 추적하는 파일이나 폴더만 가리킨다.
/// 안내 문서(Guides)에서는 백틱으로 쓴 경로가 실재하면 링크로 건다. 링크 여부는 저장소 상태에서 계산하므로 손으로 고르지 않는다.
/// </summary>
internal static partial class Links
{
    /// <summary>처음 온 사람이 읽는 안내 문서. 경로를 쓰면 링크로 건다. ADR처럼 동결되는 문서는 넣지 않는다.</summary>
    public static readonly string[] Guides = ["README.md", "docs/how-we-work.md"];

    [GeneratedRegex(@"\]\((?<t>[^)\s]+)\)")]
    private static partial Regex Target();

    [GeneratedRegex(@"(?<!\[)`(?<p>[A-Za-z0-9_.][A-Za-z0-9_./-]*)`(?!\])")]
    private static partial Regex CodePath();

    /// <summary>git이 추적하는(또는 무시되지 않은 새) 파일과 그 상위 폴더. 폴더는 '/'로 끝난다.</summary>
    public static HashSet<string> Tracked => field ??= Load();

    static HashSet<string> Load()
    {
        var (code, output, err) = Proc.Capture("git", ["-C", Repo.Root, "ls-files", "--cached", "--others", "--exclude-standard"]);
        if (code != 0) throw new ToolException(Msg.T("git.lsFilesFailed") + err.Trim());
        return Expand(output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => File.Exists(Repo.P(p))));
    }

    /// <summary>파일 목록에 상위 폴더('dir/')를 더한다(순수 함수).</summary>
    public static HashSet<string> Expand(IEnumerable<string> files)
    {
        HashSet<string> set = [with(StringComparer.Ordinal)];
        foreach (var f in files)
        {
            set.Add(f);
            for (var i = f.IndexOf('/'); i >= 0; i = f.IndexOf('/', i + 1)) set.Add(f[..(i + 1)]);
        }
        return set;
    }

    /// <summary>문서 위치(저장소 상대 경로)에서 저장소 루트로 가는 접두어. README.md는 "", docs/x.md는 "../".</summary>
    public static string Up(string doc) => string.Concat(Enumerable.Repeat("../", doc.Count(c => c == '/')));

    /// <summary>저장소 경로를 링크로. 추적하지 않는 경로는 백틱만 둔다.</summary>
    public static string Link(string path, string doc, HashSet<string> tracked) =>
        Exists(path, tracked) ? $"[`{path}`]({Up(doc)}{path})" : $"`{path}`";

    static bool Exists(string path, HashSet<string> tracked) =>
        tracked.Contains(path) || (!path.EndsWith('/') && tracked.Contains(path + "/"));

    /// <summary>백틱 안의 글자가 저장소 경로로 보이고(폴더를 포함하거나 .md) 실재하는가.</summary>
    static bool Candidate(string p, HashSet<string> tracked) =>
        (p.Contains('/') || p.EndsWith(".md", StringComparison.Ordinal)) && Exists(p, tracked);

    /// <summary>문서 위치에서 상대 링크 대상을 저장소 상대 경로로. 저장소 밖이면 null.</summary>
    static string? Resolve(string doc, string target)
    {
        var parts = (doc.Contains('/') ? doc[..doc.LastIndexOf('/')].Split('/') : []).ToList();
        foreach (var s in target.Split('/'))
        {
            if (s is "" or ".") continue;
            if (s == "..") { if (parts.Count == 0) return null; parts.RemoveAt(parts.Count - 1); }
            else parts.Add(s);
        }
        return string.Join('/', parts) + (target.EndsWith('/') ? "/" : "");
    }

    /// <summary>
    /// 문서 하나의 링크 문제와 고친 줄들(순수 함수). 코드 블록 안은 보지 않는다.
    /// 모든 문서: 상대 링크는 추적하는 경로를 가리킨다. 안내 문서: 백틱으로 쓴 실재 경로는 링크로 건다.
    /// </summary>
    public static List<string> Problems(string doc, string[] lines, HashSet<string> tracked, out string[] fixedLines)
    {
        List<string> problems = [];
        fixedLines = [.. lines];
        var guide = Guides.Contains(doc);
        var fence = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal)) { fence = !fence; continue; }
            if (fence) continue;
            foreach (Match m in Target().Matches(line))
            {
                var t = m.Groups["t"].Value;
                if (t.Contains(':') || t.StartsWith('#')) continue; // 외부 주소, 문서 안 앵커
                var hash = t.IndexOf('#');
                var path = Resolve(doc, hash < 0 ? t : t[..hash]);
                if (path is null || !Exists(path, tracked))
                    problems.Add(Rules.Tag(Rules.PathLink, $"{doc}:{i + 1}: " + Msg.T("links.broken", ("target", t))));
            }
            if (!guide) continue;
            foreach (Match m in CodePath().Matches(line).Where(m => Candidate(m.Groups["p"].Value, tracked)))
                problems.Add(Rules.Tag(Rules.PathLink, $"{doc}:{i + 1}: " + Msg.T("links.unlinked", ("path", m.Groups["p"].Value))));
            fixedLines[i] = CodePath().Replace(line, m => Candidate(m.Groups["p"].Value, tracked) ? Link(m.Groups["p"].Value, doc, tracked) : m.Value);
        }
        return problems;
    }
}
