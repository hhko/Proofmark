using System.Text.Json;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Tutorials;

/// <summary>
/// 튜토리얼 검사의 순수 판정(`crit:ux.tutorial-runs`의 측정 장비). 파일과 프로세스는 TutorialCommands가 다루고, 여기는 문자열만 본다.
/// 코드 조각 표식은 펜스 바로 앞 줄의 &lt;!-- snippet: &lt;README 폴더 기준 경로&gt;[#&lt;region&gt;] --&gt;이다.
/// </summary>
internal static partial class Tutorials
{
    /// <summary>튜토리얼 폴더들의 부모. 폴더 하나가 튜토리얼 하나다(tutorials/&lt;ID&gt;/README.md와 그 코드).</summary>
    public const string Root = "tutorials";

    /// <summary>tutorial run이 테스트 프로젝트를 찾는 부모 폴더. &lt;부모&gt;/&lt;ID&gt;/tests/ 아래의 *.Tests.csproj를 돌린다.</summary>
    public static readonly string[] RunRoots = [Root, "examples"];

    /// <summary>README의 CLI 명령 줄 머리. 사용자는 dotnet tool로 설치한 CLI를 이렇게 부른다.</summary>
    public const string CliCommand = "dotnet proofmark";

    /// <summary>
    /// `proofmark report`가 받는 인자(src/collab/src/Program.cs). 도구 안에서 이 목록이 유일한 사본이고,
    /// tutorial run이 README의 명령을 실제 CLI로 돌려 이 목록이 낡았는지 드러낸다.
    /// </summary>
    internal static readonly ReportOption[] ReportOptions =
    [
        new("--results", TakesValue: true, Required: true),
        new("--project", TakesValue: true, Required: false),
        new("--record", TakesValue: false, Required: false),
        new("--retrofit", TakesValue: false, Required: false),
        new("--no-gates", TakesValue: false, Required: false),
        new("--session", TakesValue: true, Required: true),
    ];

    internal sealed record ReportOption(string Name, bool TakesValue, bool Required);

    /// <summary>
    /// `proofmark test`가 `--` 앞에서 받는 인자(Q444, src/collab/src/Program.cs). `--` 뒤는 dotnet test의 인자라 보지 않는다.
    /// </summary>
    internal static readonly ReportOption[] TestOptions =
    [
        new("--record", TakesValue: false, Required: false),
        new("--results", TakesValue: true, Required: false),
    ];

    /// <summary>
    /// tutorial run이 테스트 프로젝트 하나에 돌리는 CLI 인자(dotnet &lt;CLI&gt; 뒤, Q444). stub이 있으면 그 stub으로 빌드해 red를 기록하고(-p:RedStub=&lt;stub&gt;),
    /// 없으면 구현으로 판정한다. 결과 폴더는 CLI가 호출마다 만드는 빈 폴더다.
    /// </summary>
    internal static List<string> TestArgs(string project, string? stub) =>
        stub is null ? ["test", "--", "--project", project] : ["test", "--record", "--", "--project", project, "-p:RedStub=" + stub];

    /// <summary>표식이 있어야 하는 펜스 언어. 튜토리얼의 C# 코드는 모두 폴더의 코드에서 와야 한다.</summary>
    static readonly string[] CodeLanguages = ["csharp", "cs"];

    /// <summary>red stub으로 실패한 테스트가 출력에 남기는 재현 명령의 머리(엔진의 실패 메시지).</summary>
    public const string ReplayLine = "Replay: dotnet test -e PROOFMARK_REPLAY=pm1.";

    /// <summary>판정이 아닌 CLI 종료 코드: 사용법 오류 64, 믿을 수 없는 결과 65, 없는 프로젝트 66, 기록 실패 73.</summary>
    public const int UsageExit = 64;
    static readonly int[] UntrustedExits = [UsageExit, 65, 66, 73];

    [GeneratedRegex(@"^<!--\s*snippet:\s*(?<path>[^#\s]+)(?:#(?<region>[^\s]+))?\s*-->$")]
    private static partial Regex Marker();

    [GeneratedRegex(@"^#region\s+(?<name>\S+)\s*$")]
    private static partial Regex RegionStart();

    /// <summary>펜스 코드 블록 하나. Line은 여는 펜스의 줄 번호(1부터), Marker는 바로 앞 줄의 표식(없으면 null).</summary>
    internal sealed record Fence(int Line, string Language, List<string> Body, Match? Marker);

    /// <summary>마크다운의 펜스 블록(``` 또는 ~~~, 닫는 펜스는 같은 글자로 여는 길이 이상). 닫히지 않은 블록은 문서 끝까지다.</summary>
    internal static List<Fence> Fences(IReadOnlyList<string> lines)
    {
        List<Fence> fences = [];
        for (var i = 0; i < lines.Count; i++)
        {
            var open = lines[i].TrimStart();
            if (FenceLength(open) is not (var ch, var n and >= 3)) continue;
            var info = open[n..].Trim();
            var language = info.Split(' ', 2)[0].ToLowerInvariant();
            var marker = i > 0 && Marker().Match(lines[i - 1].Trim()) is { Success: true } m ? m : null;
            List<string> body = [];
            var j = i + 1;
            for (; j < lines.Count; j++)
            {
                var t = lines[j].Trim();
                if (FenceLength(t) is var (c, k) && c == ch && k >= n && k == t.Length) break;
                body.Add(lines[j]);
            }
            fences.Add(new(i + 1, language, body, marker));
            i = j;
        }
        return fences;
    }

    static (char, int) FenceLength(string trimmed)
    {
        if (trimmed.Length == 0 || trimmed[0] is not ('`' or '~')) return (' ', 0);
        var n = 0;
        while (n < trimmed.Length && trimmed[n] == trimmed[0]) n++;
        return (trimmed[0], n);
    }

    /// <summary>
    /// 폴더(저장소 기준, 예: tutorials/red-proof) 안의 상대 경로를 저장소 기준 경로로 바꾼다. 폴더를 벗어나거나(.., 절대 경로, 드라이브, \)
    /// 폴더 자신을 가리키면 null. 지역성: 튜토리얼의 코드는 그 튜토리얼 폴더 안에 있다.
    /// </summary>
    internal static string? Resolve(string folder, string path)
    {
        if (path.Length == 0 || path.Contains('\\') || path.Contains(':') || path.StartsWith('/')) return null;
        List<string> parts = [.. folder.Split('/', StringSplitOptions.RemoveEmptyEntries)];
        var depth = 0;
        foreach (var segment in path.Split('/'))
        {
            if (segment is "" or ".") continue;
            if (segment == "..")
            {
                if (depth == 0) return null;
                depth--;
                parts.RemoveAt(parts.Count - 1);
                continue;
            }
            parts.Add(segment);
            depth++;
        }
        return depth == 0 ? null : string.Join('/', parts);
    }

    /// <summary>
    /// 소스에서 코드 조각이 가리키는 줄들. region이 없으면 파일 전체(끝의 빈 줄 제외), 있으면 #region &lt;이름&gt;과 짝 #endregion 사이를
    /// 그 줄들의 공통 들여쓰기만큼 내어 쓴 것. 찾지 못하면 Lines가 null이고 Problem이 메시지 키다.
    /// </summary>
    internal static (List<string>? Lines, string? Problem) Extract(string source, string? region)
    {
        var lines = source.TrimStart('﻿').ReplaceLineEndings("\n").Split('\n').ToList();
        if (region is null) return (TrimTrailingBlank(lines), null);
        var starts = lines.Select((l, i) => (l, i)).Where(x => RegionStart().Match(x.l.Trim()) is { Success: true } m && m.Groups["name"].Value == region).Select(x => x.i).ToList();
        if (starts.Count == 0) return (null, "tutorial.regionMissing");
        if (starts.Count > 1) return (null, "tutorial.regionTwice");
        var depth = 1;
        for (var i = starts[0] + 1; i < lines.Count; i++)
        {
            var t = lines[i].Trim();
            if (t.StartsWith("#region", StringComparison.Ordinal)) depth++;
            else if (t.StartsWith("#endregion", StringComparison.Ordinal) && --depth == 0)
                return (Dedent(lines[(starts[0] + 1)..i]), null);
        }
        return (null, "tutorial.regionOpen");
    }

    /// <summary>빈 줄을 뺀 줄들의 공통 들여쓰기를 걷어 낸다. 빈 줄은 빈 문자열이 된다.</summary>
    internal static List<string> Dedent(List<string> lines)
    {
        var indents = lines.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart().Length).ToList();
        var common = indents.Count == 0 ? 0 : indents.Min();
        return [.. lines.Select(l => l.Trim().Length == 0 ? "" : l[common..])];
    }

    static List<string> TrimTrailingBlank(List<string> lines)
    {
        var n = lines.Count;
        while (n > 0 && lines[n - 1].Trim().Length == 0) n--;
        return lines[..n];
    }

    /// <summary>
    /// README 한 편의 검사(순수 함수): 표식 블록과 소스의 일치, 표식 경로의 지역성, 표식 없는 C# 블록, CLI 명령 줄의 인자.
    /// readme는 저장소 기준 경로(예: tutorials/red-proof/README.md), read는 저장소 기준 경로의 파일 내용(없으면 null).
    /// </summary>
    internal static List<string> CheckReadme(string readme, string text, Func<string, string?> read, out int snippets, out int commands)
    {
        var folder = readme.Contains('/') ? readme[..readme.LastIndexOf('/')] : "";
        var lines = text.TrimStart('﻿').ReplaceLineEndings("\n").Split('\n');
        var fences = Fences(lines);
        List<string> problems = [];
        snippets = 0;
        commands = 0;

        // 펜스 밖의 표식은 바로 다음 줄이 펜스여야 한다.
        var inside = new bool[lines.Length];
        foreach (var f in fences)
            for (var i = f.Line - 1; i <= Math.Min(lines.Length - 1, f.Line + f.Body.Count); i++) inside[i] = true;
        var fenceStarts = fences.Select(f => f.Line - 1).ToHashSet();
        for (var i = 0; i < lines.Length; i++)
            if (!inside[i] && Marker().IsMatch(lines[i].Trim()) && !fenceStarts.Contains(i + 1))
                problems.Add(Rules.Tag(Rules.TutorialSnippet, Msg.T("tutorial.snippetNoBlock", ("where", $"{readme}:{i + 1}"))));

        foreach (var f in fences)
        {
            var where = $"{readme}:{f.Line}";
            if (f.Marker is { } m)
            {
                snippets++;
                problems.AddRange(SnippetProblems(where, folder, m.Groups["path"].Value, m.Groups["region"].Success ? m.Groups["region"].Value : null, f.Body, read));
            }
            else if (CodeLanguages.Contains(f.Language))
                problems.Add(Rules.Tag(Rules.TutorialMarker, Msg.T("tutorial.unmarked", ("where", where), ("language", f.Language))));

            for (var k = 0; k < f.Body.Count; k++)
                if (CommandArgs(f.Body[k]) is { } args)
                {
                    commands++;
                    problems.AddRange(ReportArgProblems($"{readme}:{f.Line + 1 + k}", args));
                }
        }
        return problems;
    }

    /// <summary>표식 하나가 가리키는 소스와 블록 본문을 비교한다. 줄 끝 공백은 보지 않는다.</summary>
    internal static IEnumerable<string> SnippetProblems(string where, string folder, string path, string? region, List<string> body, Func<string, string?> read)
    {
        var source = Resolve(folder, path);
        if (source is null)
        {
            yield return Rules.Tag(Rules.TutorialLocal, Msg.T("tutorial.outside", ("where", where), ("path", path), ("folder", folder)));
            yield break;
        }
        var label = region is null ? source : source + "#" + region;
        if (read(source) is not { } text)
        {
            yield return Rules.Tag(Rules.TutorialSnippet, Msg.T("tutorial.sourceMissing", ("where", where), ("source", source)));
            yield break;
        }
        var (expected, problem) = Extract(text, region);
        if (expected is null)
        {
            yield return Rules.Tag(Rules.TutorialSnippet, Msg.T(problem!, ("where", where), ("source", source), ("region", region ?? "")));
            yield break;
        }
        var found = TrimTrailingBlank(body);
        for (var i = 0; i < Math.Max(expected.Count, found.Count); i++)
        {
            var e = i < expected.Count ? expected[i].TrimEnd() : null;
            var f = i < found.Count ? found[i].TrimEnd() : null;
            if (e == f) continue;
            yield return Rules.Tag(Rules.TutorialSnippet, Msg.T("tutorial.snippetDiffers", ("where", where), ("source", label), ("n", i + 1),
                ("expected", e ?? Msg.T("tutorial.endOfBlock")), ("found", f ?? Msg.T("tutorial.endOfBlock"))));
            yield break;
        }
    }

    /// <summary>줄이 CLI 명령(dotnet proofmark …)이면 그 뒤 인자들, 아니면 null.</summary>
    internal static List<string>? CommandArgs(string line)
    {
        var tokens = Tokens(line.Trim());
        return tokens.Count >= 2 && tokens[0] == "dotnet" && tokens[1] == "proofmark" ? tokens[2..] : null;
    }

    /// <summary>셸 명령 줄을 공백으로 나눈다. 큰따옴표와 작은따옴표 안의 공백은 나누지 않는다.</summary>
    internal static List<string> Tokens(string line)
    {
        List<string> tokens = [];
        var current = new System.Text.StringBuilder();
        var started = false;
        char? quote = null;
        foreach (var c in line)
        {
            if (quote is { } q)
            {
                if (c == q) quote = null;
                else current.Append(c);
                continue;
            }
            if (c is '"' or '\'') { quote = c; started = true; continue; }
            if (char.IsWhiteSpace(c))
            {
                if (started) tokens.Add(current.ToString());
                current.Clear();
                started = false;
                continue;
            }
            current.Append(c);
            started = true;
        }
        if (started) tokens.Add(current.ToString());
        return tokens;
    }

    /// <summary>
    /// CLI 인자(dotnet proofmark 뒤)가 test나 report 명령이 받는 것뿐인가(순수 함수). test는 `--` 앞만 보고, 그 뒤는 dotnet test의 인자라 보지 않는다(Q444).
    /// 명령의 실제 동작은 tutorial run이 본다.
    /// </summary>
    internal static List<string> ReportArgProblems(string where, IReadOnlyList<string> args)
    {
        List<string> problems = [];
        string P(string key, params (string, object?)[] values) => Rules.Tag(Rules.TutorialReportArgs, Msg.T(key, [("where", where), .. values]));
        if (args.Count == 0 || args[0] is not ("report" or "test"))
        {
            problems.Add(P("tutorial.reportCommand", ("found", args.Count == 0 ? "" : args[0])));
            return problems;
        }
        var test = args[0] == "test";
        var options = test ? TestOptions : ReportOptions;
        var end = test && args.Skip(1).ToList().IndexOf("--") is var separator and >= 0 ? separator + 1 : args.Count;
        HashSet<string> seen = [];
        for (var i = 1; i < end; i++)
        {
            var option = options.FirstOrDefault(o => o.Name == args[i]);
            if (option is null)
            {
                problems.Add(P(test ? "tutorial.testUnknown" : "tutorial.reportUnknown", ("arg", args[i]), ("accepted", string.Join(", ", options.Select(o => o.Name)))));
                continue;
            }
            if (!seen.Add(option.Name)) problems.Add(P("tutorial.reportTwice", ("arg", option.Name)));
            if (!option.TakesValue) continue;
            if (i + 1 >= end || args[i + 1].StartsWith("--", StringComparison.Ordinal) || args[i + 1].Length == 0) problems.Add(P("tutorial.reportValue", ("arg", option.Name)));
            else i++;
        }
        foreach (var o in options.Where(o => o.Required && !seen.Contains(o.Name)))
            problems.Add(P("tutorial.reportRequired", ("arg", o.Name)));
        return problems;
    }

    [GeneratedRegex(@"<RedStubs>(?<v>[^<]*)</RedStubs>")]
    private static partial Regex RedStubsElement();

    /// <summary>테스트 프로젝트가 선언한 red stub 이름들(&lt;RedStubs&gt;zero;negative&lt;/RedStubs&gt;), 선언 순서대로.</summary>
    internal static List<string> RedStubs(string csproj) =>
        RedStubsElement().Match(csproj) is { Success: true } m
            ? [.. m.Groups["v"].Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]
            : [];

    /// <summary>
    /// stub 하나로 돌린 결과(순수 함수): 실패했다면 재현 명령이 출력에 있고, 판정(test --record, 예전에는 report --record)이 사용법이나 신뢰 오류로 끝나지 않았다.
    /// </summary>
    internal static List<string> RedProblems(string project, string stub, int testExit, string testOutput, int reportExit)
    {
        List<string> problems = [];
        if (testExit != 0 && !testOutput.Contains(ReplayLine, StringComparison.Ordinal))
            problems.Add(Rules.Tag(Rules.TutorialRed, Msg.T("tutorial.noReplay", ("project", project), ("stub", stub), ("exit", testExit), ("replay", ReplayLine))));
        if (UntrustedExits.Contains(reportExit))
            problems.Add(Rules.Tag(Rules.TutorialRed, Msg.T("tutorial.reportUntrusted", ("project", project), ("stub", stub), ("exit", reportExit))));
        return problems;
    }

    /// <summary>red 기록 폴더의 git status --porcelain(순수 함수): 비어 있어야 커밋한 기록이 바이트 그대로 다시 만들어지고 새 기록이 없다.</summary>
    internal static List<string> RecordProblems(string project, string porcelain)
    {
        var changes = porcelain.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return changes.Length == 0 ? [] : [Rules.Tag(Rules.TutorialRecords, Msg.T("tutorial.recordsChanged", ("project", project), ("changes", string.Join("; ", changes))))];
    }

    /// <summary>구현으로 돌린 결과(순수 함수): 테스트가 통과하고, report가 0으로 끝나고, 리포트의 모든 property가 proven이다.</summary>
    internal static List<string> GreenProblems(string project, int testExit, int reportExit, string reportJson)
    {
        List<string> problems = [];
        string P(string key, params (string, object?)[] values) => Rules.Tag(Rules.TutorialGreen, Msg.T(key, [("project", project), .. values]));
        if (testExit != 0) problems.Add(P("tutorial.greenTest", ("exit", testExit)));
        if (reportExit != 0) problems.Add(P("tutorial.greenReport", ("exit", reportExit)));
        try
        {
            using var doc = JsonDocument.Parse(reportJson);
            List<JsonElement> properties = doc.RootElement.TryGetProperty("properties", out var p) && p.ValueKind == JsonValueKind.Array ? [.. p.EnumerateArray()] : [];
            if (properties.Count == 0) problems.Add(P("tutorial.greenEmpty"));
            foreach (var e in properties)
            {
                var verdict = e.TryGetProperty("verdict", out var v) ? v.GetString() : null;
                if (verdict != "proven")
                    problems.Add(P("tutorial.greenVerdict", ("id", e.TryGetProperty("id", out var id) ? id.GetString() : "?"), ("verdict", verdict ?? "?")));
            }
        }
        catch (JsonException ex) { problems.Add(P("tutorial.greenJson", ("error", ex.Message))); }
        return problems;
    }

    /// <summary>리포트 JSON의 property ID와 판정. JSON이 아니거나 모양이 다르면 빈 목록이다(green 판정이 따로 문제로 보인다).</summary>
    internal static Dictionary<string, string> Verdicts(string reportJson)
    {
        Dictionary<string, string> verdicts = [with(StringComparer.Ordinal)];
        try
        {
            using var doc = JsonDocument.Parse(reportJson);
            if (!doc.RootElement.TryGetProperty("properties", out var p) || p.ValueKind != JsonValueKind.Array) return verdicts;
            foreach (var e in p.EnumerateArray())
                if (e.TryGetProperty("id", out var id) && id.GetString() is { } name)
                    verdicts[name] = e.TryGetProperty("verdict", out var v) ? v.GetString() ?? "" : "";
        }
        catch (JsonException) { }
        return verdicts;
    }

    /// <summary>
    /// 구현의 리포트에 있는 property마다 어느 stub의 리포트에서 failed인가(순수 함수). report --record는 같은 codeHash의 유효한 기록이 있으면
    /// 다시 쓰지 않으므로, stub이 더는 반증하지 못해도 기록 폴더는 그대로이고 구현은 옛 기록으로 proven이 된다. 이 검사가 그 틈을 막는다.
    /// stub 하나가 혼자 통과하는 것은 괜찮다(그 property를 다른 stub이 반증하면 된다).
    /// </summary>
    internal static List<string> RefutedProblems(string project, IReadOnlyList<(string Stub, string ReportJson)> stubRuns, string greenReportJson)
    {
        var refuted = stubRuns.SelectMany(r => Verdicts(r.ReportJson).Where(v => v.Value == "failed").Select(v => v.Key)).ToHashSet(StringComparer.Ordinal);
        var stubs = string.Join(", ", stubRuns.Select(r => r.Stub));
        return [.. Verdicts(greenReportJson).Keys.Where(id => !refuted.Contains(id)).Order(StringComparer.Ordinal)
            .Select(id => Rules.Tag(Rules.TutorialStubRefutes, Msg.T("tutorial.notRefuted", ("project", project), ("id", id), ("stubs", stubs.Length == 0 ? "-" : stubs))))];
    }

    /// <summary>README의 CLI 명령을 튜토리얼 폴더에서 돌린 종료 코드(순수 함수). 64면 README가 CLI가 받지 않는 인자를 쓴다.</summary>
    internal static string? ReadmeCommandProblem(string where, int exit) =>
        exit == UsageExit ? Rules.Tag(Rules.TutorialReadme, Msg.T("tutorial.readmeUsage", ("where", where), ("exit", exit))) : null;
}
