using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Ids;

/// <summary>
/// 리뷰로만 지키던 규칙 가운데 기계가 판정할 수 있는 부분(ADR 0019). 판단이 필요한 나머지는 AGENTS.md에 (검사: 리뷰)로 남는다.
/// </summary>
internal static partial class IdsCommands
{
    /// <summary>
    /// 연구 문서 동결의 시작. 이 규칙보다 먼저 있던 문서는 이 커밋(규칙을 들인 PR의 바로 앞 main)의 판부터 고칠 수 없다.
    /// 그 뒤에 더한 문서는 처음 커밋한 판부터다.
    /// </summary>
    const string ResearchFreezeStart = "8455996";

    /// <summary>ADR 초안이 갖춰야 할 절(이유만 담는다: 배경, 결정, 기각한 안, 결과).</summary>
    internal static IEnumerable<string> AdrSectionProblems(IEnumerable<(string Path, string Text)> drafts)
    {
        foreach (var (path, text) in drafts)
        {
            var headings = text.ReplaceLineEndings("\n").Split('\n').Where(l => l.StartsWith("## ", StringComparison.Ordinal)).Select(l => l[3..].Trim()).ToHashSet(StringComparer.Ordinal);
            var missing = DocSyntax.AdrSections.Where(s => !headings.Contains(s)).ToList();
            if (missing.Count > 0) yield return Rules.Tag(Rules.AdrSections, Msg.T("adr.sectionsMissing", ("rel", path), ("p", string.Join(", ", missing))));
        }
    }

    /// <summary>연구 문서는 그날의 스냅숏이다. 동결 판에서 바뀌었으면 문제(순수 함수). 정정 줄은 더할 수 있다.</summary>
    internal static string? ResearchFrozenProblem(string path, string frozen, string baseText, string current)
    {
        static string Norm(string t) => string.Join("\n", t.ReplaceLineEndings("\n").Split('\n').Where(l => !l.StartsWith(Ids.ErrataPrefix, StringComparison.Ordinal))).Trim('\n');
        return Norm(baseText) == Norm(current) ? null : Rules.Tag(Rules.ResearchFrozen, Msg.T("snapshot.frozenChanged", ("rel", path), ("frozen", frozen), ("errataPrefix", Ids.ErrataPrefix)));
    }

    static void CheckResearchFrozen(IEnumerable<string> researchDocs, List<string> problems)
    {
        foreach (var rel in researchDocs)
        {
            var (_, log, _) = Proc.Capture("git", ["-C", Repo.Root, "log", "--diff-filter=A", "--format=%h", "--", rel]);
            var added = log.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
            if (added is null) continue; // 아직 커밋하지 않은 새 문서
            if (Proc.Capture("git", ["-C", Repo.Root, "merge-base", "--is-ancestor", added, ResearchFreezeStart]).Code == 0) added = ResearchFreezeStart;
            var (code, baseText, _) = Proc.Capture("git", ["-C", Repo.Root, "show", $"{added}:{rel}"]);
            if (code != 0) continue;
            if (ResearchFrozenProblem(rel, added, baseText, File.ReadAllText(Repo.P(rel))) is { } p) problems.Add(p);
        }
    }

    [GeneratedRegex(@"reference/permissive/(?<d>[A-Za-z0-9._-]+)")]
    private static partial Regex PermissivePath();

    public const string NoticesPath = "THIRD-PARTY-NOTICES.md";

    /// <summary>
    /// permissive 참조 소스에서 옮긴 코드의 증거(순수 함수): 원본 경로를 적은 줄에 커밋 해시가 있고, THIRD-PARTY-NOTICES에 그 라이브러리가 있다.
    /// 옮긴 범위와 저작권 표시가 맞는지는 리뷰가 본다.
    /// </summary>
    internal static IEnumerable<string> PermissiveEvidenceProblems(IEnumerable<(string Path, string Text)> code, string? notices)
    {
        foreach (var (path, text) in code)
        {
            var lines = text.ReplaceLineEndings("\n").Split('\n').Where(l => PermissivePath().IsMatch(l)).ToList();
            if (lines.Count == 0) continue;
            if (!lines.Any(l => CommitHash().IsMatch(l))) yield return Rules.Tag(Rules.PermissiveEvidence, Msg.T("refs.permissiveCommit", ("path", path)));
            foreach (var lib in lines.Select(l => PermissivePath().Match(l).Groups["d"].Value).Distinct(StringComparer.Ordinal))
                if (notices is null || !notices.Contains(lib, StringComparison.Ordinal))
                    yield return Rules.Tag(Rules.PermissiveEvidence, Msg.T("refs.permissiveNotice", ("path", path), ("lib", lib), ("notices", NoticesPath)));
        }
    }

    [GeneratedRegex(@"(Include|Project|Update)\s*=\s*""[^""]*\breference[/\\]|#:(project|include)\s+\S*\breference[/\\]|^Project\(.*\breference[/\\]", RegexOptions.Multiline)]
    private static partial Regex ReferenceBuildItem();

    /// <summary>빌드 정의(csproj, props, targets, 솔루션, 파일 기반 앱 지시문)가 reference/를 빌드에 넣는가(순수 함수). 내려받은 소스는 빌드하거나 실행하지 않는다.</summary>
    internal static IEnumerable<string> ReferenceBuildProblems(IEnumerable<(string Path, string Text)> buildFiles) =>
        buildFiles.Where(f => !f.Path.StartsWith("reference/", StringComparison.Ordinal) && ReferenceBuildItem().IsMatch(f.Text))
            .Select(f => Rules.Tag(Rules.ReferenceBuild, Msg.T("reference.buildItem", ("path", f.Path))));

    /// <summary>빌드 정의 파일인가. .cs는 파일 기반 앱(첫 줄이 #! 또는 #:)만 본다.</summary>
    internal static bool IsBuildFile(string path, string text) =>
        path.EndsWith(".csproj", StringComparison.Ordinal) || path.EndsWith(".props", StringComparison.Ordinal) || path.EndsWith(".targets", StringComparison.Ordinal)
        || path.EndsWith(".sln", StringComparison.Ordinal) || path.EndsWith(".slnx", StringComparison.Ordinal)
        || (path.EndsWith(".cs", StringComparison.Ordinal) && (text.StartsWith("#!", StringComparison.Ordinal) || text.StartsWith("#:", StringComparison.Ordinal)));

    /// <summary>저장소에서 추적하는 빌드 정의 파일 전체(reference/ 밖).</summary>
    internal static IEnumerable<(string Path, string Text)> BuildFiles() =>
        Links.Tracked.Where(f => !f.StartsWith("reference/", StringComparison.Ordinal) && File.Exists(Repo.P(f)))
            .Select(f => (f, File.ReadAllText(Repo.P(f)))).Where(x => IsBuildFile(x.f, x.Item2));
}
