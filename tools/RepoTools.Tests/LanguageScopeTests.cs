using System.Text;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Tests;

/// <summary>
/// 다국어 범위(Msg.cs 머리 주석)를 강제한다. 도구 소스를 훑어, 출력 문장이 Msg.T를 거치지 않고 코드에 박히는 실수를 잡는다.
/// </summary>
[TestClass]
public sealed partial class LanguageScopeTests
{
    /// <summary>
    /// 콘솔 출력과 ToolException에 직접 쓸 수 있는, 글자가 든 리터럴. 문장이 아닌 것만 둔다.
    /// 새 출력 문장은 여기 더하지 말고 Messages/*.json에 키로 더한다.
    /// </summary>
    static readonly Dictionary<string, string> ConsoleLiteralAllowlist = new()
    {
        ["> write "] = "명령 반향: 쓰는 파일",
        ["> fix "] = "명령 반향: 고치는 파일",
        ["checkedFor"] = "필드 이름(명령 반향의 일부, llm outdated)",
        ["assessment.checkedFor"] = "필드 이름(명령 반향의 일부, reference outdated)",
        ["> GET "] = "명령 반향: 조회하는 주소",
        [" → ADR "] = "명령 반향의 일부(adr accept)",
        ["> dotnet test --project "] = "명령 반향: 실행하는 명령",
        ["ok"] = "reference status의 상태 코드(✓와 함께)",
        [" nodes="] = "codebase-memory-mcp 결과 필드",
        [" edges="] = "codebase-memory-mcp 결과 필드",
        [" status="] = "codebase-memory-mcp 결과 필드",
        ["Error: "] = "언어 파일을 읽지 못한 때(MessagesException): 문장 파일을 쓸 수 없다",
        ["' is not one of "] = "REPOTOOLS_LANG 경고: 언어를 정하기 전",
        ["; using "] = "REPOTOOLS_LANG 경고: 언어를 정하기 전",
    };

    static string SourceDir => Repo.P("tools", "RepoTools");

    static IEnumerable<(string Rel, string Text)> Sources() =>
        Directory.GetFiles(SourceDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(f => (Repo.Rel(f), File.ReadAllText(f)));

    static bool IsDocumentFile(string rel) => rel.EndsWith("Doc.cs", StringComparison.Ordinal) || rel.EndsWith("/DocSyntax.cs", StringComparison.Ordinal);

    [GeneratedRegex(@"[가-힣]")]
    private static partial Regex Hangul();

    [GeneratedRegex(@"\p{L}")]
    private static partial Regex Letter();

    [TestMethod]
    public void HangulLiteralsOnlyInDocumentFiles()
    {
        var found = Sources().Where(s => !IsDocumentFile(s.Rel))
            .SelectMany(s => CSharpLiterals.Scan(s.Text).Where(l => Hangul().IsMatch(l.Text)).Select(l => $"{s.Rel}:{l.Line} \"{l.Text}\""))
            .ToList();
        Assert.IsEmpty(found, "출력 문장은 Messages/*.json에, 문서 문장은 *Doc.cs나 DocSyntax.cs에 둡니다:\n" + string.Join("\n", found));
    }

    [TestMethod]
    public void ConsoleAndToolErrorLiteralsGoThroughMessages()
    {
        List<string> found = [];
        foreach (var (rel, text) in Sources().Where(s => !IsDocumentFile(s.Rel)))
        {
            var literals = CSharpLiterals.Scan(text);
            foreach (var call in CSharpLiterals.CallSpans(text, ["Console.WriteLine(", "Console.Write(", "Console.Error.WriteLine(", "Console.Error.Write(", "new ToolException(", "Fail("]))
                foreach (var l in literals.Where(l => l.Start > call.Start && l.Start < call.End && !l.IsMessageKey && Letter().IsMatch(l.Text) && !ConsoleLiteralAllowlist.ContainsKey(l.Text)))
                    found.Add($"{rel}:{l.Line} \"{l.Text}\"");
        }
        Assert.IsEmpty(found, "콘솔 출력 문장은 Msg.T(\"키\")로 씁니다(문장이 아니면 허용 목록에 이유와 함께):\n" + string.Join("\n", found));
    }

    [TestMethod]
    public void AllowlistEntriesAreStillUsed()
    {
        var all = Sources().SelectMany(s => CSharpLiterals.Scan(s.Text)).Select(l => l.Text).ToHashSet();
        var stale = ConsoleLiteralAllowlist.Keys.Where(k => !all.Contains(k)).ToList();
        Assert.IsEmpty(stale, "쓰이지 않는 허용 항목: " + string.Join(", ", stale));
    }

    [TestMethod]
    public void ScannerFindsTheKindsOfLiteralsWeUse()
    {
        const string code = """"
            var a = "plain \" quote";
            var b = $"head {x} tail {(y ? "in" : "out")}";
            var c = @"verbatim ""q""";
            var d = Msg.T("key.name", ("n", 1));
            // "comment" is not a literal
            var e = '"';
            """";
        var texts = CSharpLiterals.Scan(code).Select(l => (l.Text, l.IsMessageKey)).ToList();
        CollectionAssert.AreEqual(
            new[] { ("plain \\\" quote", false), ("head ", false), (" tail ", false), ("in", false), ("out", false), ("verbatim \"\"q\"\"", false), ("key.name", true), ("n", true) },
            texts);
    }
}

/// <summary>테스트용 최소 C# 리터럴 스캐너. 주석과 문자 리터럴을 건너뛰고, 보간 문자열은 글자 부분만, 구멍 안의 문자열은 따로 낸다.</summary>
internal static partial class CSharpLiterals
{
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex Identifier();

    internal sealed record Literal(int Start, int Line, string Text, bool IsMessageKey);

    public static List<Literal> Scan(string s)
    {
        List<Literal> result = [];
        Scan(s, 0, s.Length, result);
        return result;
    }

    static int LineOf(string s, int i) => s.AsSpan(0, i).Count('\n') + 1;

    static void Scan(string s, int from, int to, List<Literal> result)
    {
        var i = from;
        while (i < to)
        {
            if (s[i] == '/' && i + 1 < to && s[i + 1] == '/') { i = s.IndexOf('\n', i) is var n and >= 0 ? n : to; continue; }
            if (s[i] == '/' && i + 1 < to && s[i + 1] == '*') { i = s.IndexOf("*/", i + 2, StringComparison.Ordinal) + 2; continue; }
            if (s[i] == '\'') { i = s.IndexOf('\'', i + (s[i + 1] == '\\' ? 3 : 2)) + 1; continue; }
            var interp = s[i] == '$';
            var j = i;
            while (j < to && s[j] is '$' or '@') j++;
            if (j >= to || s[j] != '"' || (j > i && !s.AsSpan(i, j - i).ToString().All(c => c is '$' or '@')))
            {
                if (s[i] == '"') { } else { i++; continue; }
            }
            var prefix = s.AsSpan(i, j - i).ToString();
            var verbatim = prefix.Contains('@');
            interp = prefix.Contains('$');
            var key = IsKeyPosition(s, i);
            if (s.AsSpan(j).StartsWith("\"\"\""))
            {
                var end = s.IndexOf("\"\"\"", j + 3, StringComparison.Ordinal);
                result.Add(new(i, LineOf(s, i), s[(j + 3)..end], false));
                i = end + 3;
                continue;
            }
            var k = j + 1;
            var sb = new StringBuilder();
            void Flush() { if (sb.Length > 0) { result.Add(new(i, LineOf(s, i), sb.ToString(), key)); sb.Clear(); } }
            while (k < to)
            {
                var c = s[k];
                if (verbatim && c == '"' && k + 1 < to && s[k + 1] == '"') { sb.Append("\"\""); k += 2; continue; }
                if (!verbatim && c == '\\') { sb.Append(s, k, 2); k += 2; continue; }
                if (c == '"') { k++; break; }
                if (interp && c == '{')
                {
                    if (s[k + 1] == '{') { sb.Append('{'); k += 2; continue; }
                    Flush();
                    var depth = 1;
                    var h = k + 1;
                    while (depth > 0)
                    {
                        if (s[h] == '"') { h = SkipString(s, h); continue; }
                        if (s[h] == '{') depth++;
                        else if (s[h] == '}') depth--;
                        h++;
                    }
                    Scan(s, k + 1, h - 1, result);
                    k = h;
                    continue;
                }
                if (interp && c == '}' && s[k + 1] == '}') { sb.Append('}'); k += 2; continue; }
                sb.Append(c);
                k++;
            }
            Flush();
            // ("이름", 값)의 이름은 문장이 아니라 자리표시자 이름이다.
            if (result.Count > 0 && result[^1].Start == i && s.AsSpan(0, i).TrimEnd().EndsWith("(") && s.AsSpan(k).TrimStart().StartsWith(",") && Identifier().IsMatch(result[^1].Text))
                result[^1] = result[^1] with { IsMessageKey = true };
            i = k;
        }
    }

    static int SkipString(string s, int h)
    {
        var k = h + 1;
        while (s[k] != '"') k += s[k] == '\\' ? 2 : 1;
        return k + 1;
    }

    /// <summary>Msg.T( 바로 뒤(첫 인자)의 리터럴은 문장이 아니라 키다. IsMessageKey는 \"문장이 아님\"(키 또는 자리표시자 이름)을 뜻한다.</summary>
    static bool IsKeyPosition(string s, int i)
    {
        var before = s.AsSpan(0, i).TrimEnd();
        return before.EndsWith("Msg.T(") || before.EndsWith("GetProperty(") || before.EndsWith(" T(") || before.EndsWith("(T(") || before.EndsWith("? T(") || before.EndsWith(": T(");
    }

    /// <summary>호출 이름부터 짝이 맞는 닫는 괄호까지의 범위.</summary>
    public static IEnumerable<(int Start, int End)> CallSpans(string s, string[] names)
    {
        foreach (var name in names)
            for (var i = s.IndexOf(name, StringComparison.Ordinal); i >= 0; i = s.IndexOf(name, i + 1, StringComparison.Ordinal))
            {
                if (i > 0 && (char.IsLetterOrDigit(s[i - 1]) || s[i - 1] == '.') && !name.StartsWith("new ", StringComparison.Ordinal) && !name.StartsWith("Console", StringComparison.Ordinal)) continue;
                var depth = 0;
                var k = i + name.Length - 1;
                for (; k < s.Length; k++)
                {
                    if (s[k] == '"') { k = SkipString(s, k) - 1; continue; }
                    if (s[k] == '(') depth++;
                    else if (s[k] == ')' && --depth == 0) break;
                }
                yield return (i, k);
            }
    }
}
