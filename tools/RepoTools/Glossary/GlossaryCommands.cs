using RepoTools.Core;

namespace RepoTools.Glossary;

/// <summary>용어집(ssot/glossary.json) 검사와 문서 생성.</summary>
internal static class GlossaryCommands
{
    /// <summary>
    /// 검사 범위의 파일(git이 추적하거나 무시하지 않는 파일)에서 사용 금지어를 찾는다.
    /// 파일과 줄 순서로 보고하므로 같은 저장소 상태면 같은 출력이다. 생성 문서가 원본과 다르면 문제로 센다.
    /// </summary>
    public static int Check(Args a)
    {
        a.Only();
        var file = Glossary.Load();
        var include = file.Scope.Include.Select(Glossary.Glob).ToList();
        var exclude = (file.Scope.Exclude ?? []).Select(Glossary.Glob).ToList();
        var rules = Glossary.AvoidList(file).Select(x => (x.Word, x.Term, Regex: Glossary.Pattern(x.Word))).ToList();

        var (code, output, err) = Proc.Capture("git", ["-C", Repo.Root, "ls-files", "--cached", "--others", "--exclude-standard"]);
        if (code != 0) throw new ToolException(Msg.T("git.lsFilesFailed") + err.Trim());
        var files = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            // 수락한 ADR은 동결되어 고칠 수 없으므로 보지 않는다. 새 쓰지 않을 말이 동결된 ADR과 부딪히면 어느 쪽도 고칠 수 없다(ADR 0019).
            .Where(p => include.Any(g => g.IsMatch(p)) && !exclude.Any(g => g.IsMatch(p)) && !Ids.Ids.IsAcceptedAdr(p))
            .Order(StringComparer.Ordinal)
            .ToList();

        var problems = 0;
        foreach (var path in files)
        {
            var full = Repo.P(path);
            if (!File.Exists(full)) continue;
            var lines = File.ReadAllLines(full);
            var isCode = path.EndsWith(".cs", StringComparison.Ordinal);
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains(Glossary.IgnoreMarker, StringComparison.Ordinal)) continue;
                foreach (var (word, term, regex) in rules)
                    if (regex.Match(lines[i]) is { Success: true } m && !(isCode && IsQualifiedName(lines[i], m)))
                    {
                        problems++;
                        Console.WriteLine($"✗ {path}:{i + 1}:{m.Index + 1} '{m.Value}' → '{term.TermName}' ({term.Id})");
                    }
            }
        }

        var rendered = Repo.P(Glossary.RenderedPath);
        var upToDate = File.Exists(rendered) && File.ReadAllText(rendered).ReplaceLineEndings("\n") == Glossary.Render(file);
        if (!upToDate)
        {
            problems++;
            Console.WriteLine(Msg.T("glossary.renderStale", ("renderedPath", Glossary.RenderedPath)));
        }

        Console.WriteLine(problems == 0
            ? Msg.T("glossary.ok", ("termsCount", file.Terms.Count), ("filesCount", files.Count))
            : Msg.T("glossary.problems", ("problems", problems), ("ignoreMarker", Glossary.IgnoreMarker)));
        return problems == 0 ? 0 : 1;
    }

    /// <summary>코드에서 점이나 경로로 이어진 이름(RepoTools.Core.Repo, tools/RepoTools/Core/Args.cs)의 일부는 용어가 아니라 식별자다. 사람이 읽는 문자열과 주석만 용어 검사 대상이다.</summary>
    static bool IsQualifiedName(string line, System.Text.RegularExpressions.Match m) =>
        (m.Index > 0 && line[m.Index - 1] is '.' or '/') || (m.Index + m.Length < line.Length && line[m.Index + m.Length] is '.' or '/');

    public static int Render(Args a)
    {
        a.Only("dry-run");
        Console.WriteLine("> write " + Glossary.RenderedPath);
        if (a.Has("dry-run")) return 0;
        var path = Repo.P(Glossary.RenderedPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Glossary.Render(Glossary.Load()));
        return 0;
    }
}
