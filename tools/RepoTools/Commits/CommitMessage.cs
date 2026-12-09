using System.Globalization;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Commits;

/// <summary>
/// 커밋 메시지 규칙(Conventional Commits 1.0.0과 cbea.ms 일곱 규칙 가운데 기계로 판정할 수 있는 것).
/// 규칙의 주인은 이 코드이고, 명령형인지, 무엇과 왜를 썼는지는 리뷰로 본다(AGENTS.md).
/// </summary>
internal static partial class CommitMessage
{
    public static readonly string[] Types = ["feat", "fix", "docs", "refactor", "test", "perf", "build", "ci", "chore"];

    /// <summary>scope는 폴더를 따른다. 목록에 없는 폴더에 걸치거나 여러 폴더에 걸치면 생략한다.</summary>
    public static readonly string[] Scopes = ["engine", "collab", "ssot", "docs", "tools", "reference"];

    /// <summary>cbea.ms: 제목은 50자를 권하고 72자가 한도다. 본문은 72열에서 줄바꿈한다.</summary>
    public const int SubjectSoft = 50, SubjectHard = 72, BodyWidth = 72;

    [GeneratedRegex(@"^(?<type>[a-z]+)(\((?<scope>[a-z0-9-]+)\))?!?: (?<desc>\S.*)$")]
    private static partial Regex Header();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z-]*: \S")]
    private static partial Regex TrailerLine();

    [GeneratedRegex(@"\p{IsHangulSyllables}")]
    private static partial Regex Hangul();

    /// <summary>git이 만드는 메시지(병합, 되돌리기, fixup)는 검사하지 않는다.</summary>
    public static bool Exempt(string subject) =>
        subject.StartsWith("Merge ", StringComparison.Ordinal) || subject.StartsWith("Revert \"", StringComparison.Ordinal)
        || subject.StartsWith("fixup! ", StringComparison.Ordinal) || subject.StartsWith("squash! ", StringComparison.Ordinal) || subject.StartsWith("amend! ", StringComparison.Ordinal);

    /// <summary>메시지 파일 내용을 git의 기본 정리처럼 다듬는다: 주석 줄과 가위 줄 아래를 버리고, 끝의 빈 줄을 지운다.</summary>
    public static List<string> Clean(string text)
    {
        List<string> lines = [];
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.StartsWith("# ------------------------ >8", StringComparison.Ordinal)) break;
            if (raw.StartsWith('#')) continue;
            lines.Add(raw.TrimEnd());
        }
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        while (lines.Count > 0 && lines[0].Length == 0) lines.RemoveAt(0);
        return lines;
    }

    /// <summary>표시 폭: 동아시아 넓은 문자(한글 등)는 2열로 센다.</summary>
    public static int Width(string s)
    {
        var w = 0;
        foreach (var rune in s.EnumerateRunes())
            w += IsWide(rune.Value) ? 2 : 1;
        return w;
    }

    static bool IsWide(int c) =>
        c is >= 0x1100 and <= 0x115F or >= 0x2E80 and <= 0xA4CF or >= 0xAC00 and <= 0xD7A3 or >= 0xF900 and <= 0xFAFF
            or >= 0xFE30 and <= 0xFE4F or >= 0xFF00 and <= 0xFF60 or >= 0xFFE0 and <= 0xFFE6 or >= 0x1F300 and <= 0x1FAFF or >= 0x20000 and <= 0x3FFFD;

    /// <summary>문제(규칙 키 태그)와 경고(실패 아님)를 돌려준다.</summary>
    public static (List<string> Problems, List<string> Warnings) Lint(string text)
    {
        List<string> problems = [], warnings = [];
        var lines = Clean(text);
        if (lines.Count == 0)
        {
            problems.Add(Rules.Tag(Rules.CommitSubject, Msg.T("commits.empty")));
            return (problems, warnings);
        }
        var subject = lines[0];
        if (Exempt(subject)) return (problems, warnings);

        var m = Header().Match(subject);
        if (!m.Success)
            problems.Add(Rules.Tag(Rules.CommitSubject, Msg.T("commits.header", ("subject", subject))));
        else
        {
            var type = m.Groups["type"].Value;
            var scope = m.Groups["scope"].Success ? m.Groups["scope"].Value : null;
            if (!Types.Contains(type))
                problems.Add(Rules.Tag(Rules.CommitSubject, Msg.T("commits.type", ("type", type), ("types", string.Join(", ", Types)))));
            if (scope is not null && !Scopes.Contains(scope))
                problems.Add(Rules.Tag(Rules.CommitSubject, Msg.T("commits.scope", ("scope", scope), ("scopes", string.Join(", ", Scopes)))));
            if (m.Groups["desc"].Value.EndsWith('.'))
                problems.Add(Rules.Tag(Rules.CommitSubject, Msg.T("commits.period")));
        }
        var length = subject.Length.ToString(CultureInfo.InvariantCulture);
        if (subject.Length > SubjectHard)
            problems.Add(Rules.Tag(Rules.CommitSubject, Msg.T("commits.subjectHard", ("length", length), ("limit", SubjectHard))));
        else if (subject.Length > SubjectSoft)
            warnings.Add(Msg.T("commits.subjectSoft", ("length", length), ("limit", SubjectSoft)));

        if (lines.Count == 1) return (problems, warnings);
        if (lines[1].Length != 0)
            problems.Add(Rules.Tag(Rules.CommitBody, Msg.T("commits.blankLine")));

        var body = lines.Skip(1).ToList();
        foreach (var (i, line) in body.Index())
        {
            // 공백 없는 긴 줄(주소 등)은 나눌 수 없으므로 넘어간다.
            if (Width(line) > BodyWidth && line.Contains(' '))
                problems.Add(Rules.Tag(Rules.CommitBody, Msg.T("commits.wrap", ("line", i + 2), ("width", Width(line)), ("limit", BodyWidth))));
        }

        // 꼬리말: 마지막 문단이 모두 "Key: value" 줄이면 꼬리말이다.
        var lastBlank = body.FindLastIndex(l => l.Length == 0);
        var lastParagraph = body.Skip(lastBlank + 1).ToList();
        var prose = lastParagraph.Count > 0 && lastParagraph.All(l => TrailerLine().IsMatch(l))
            ? [.. body.Take(lastBlank < 0 ? 0 : lastBlank)]
            : body;
        if (prose.Any(l => l.Length > 0) && !prose.Any(l => Hangul().IsMatch(l)))
            problems.Add(Rules.Tag(Rules.CommitLanguage, Msg.T("commits.language")));
        return (problems, warnings);
    }
}
