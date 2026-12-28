using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Proofmark.Benchmarks.Coverage;

/// <summary>
/// 게시하는 페이지. 첫 화면은 이력, 폴더와 파일, 다음에 테스트할 곳의 순서로 보이고, 소스 파일마다 전체 소스를 보이는 페이지가 하나씩 있다.
/// 색은 종류만 나타낸다(파랑 줄, 주황 분기, 보라 지나가지 않음). 값이 좋고 나쁨을 뜻하지 않는다(Q502, Q503). 같은 측정과 이력이면 같은 바이트다.
/// </summary>
internal sealed class Site(Measurement measured, IReadOnlyList<Point> history, string? commit, string root)
{
    const string Repository = "https://github.com/hhko/Proofmark";

    static readonly (GapKind Kind, string Title, string Text)[] Kinds =
    [
        (GapKind.Other, "Ordinary code", "Code that is neither in a catch block nor a throw. A test with the right input can usually reach it."),
        (GapKind.Throws, "Throws", "A test that expects the exception reaches these."),
        (GapKind.Handles, "Catch blocks", "These run when something outside the code fails, such as a locked file. A test has to cause that failure."),
    ];

    readonly Dictionary<string, string> sources = measured.All.Files.ToDictionary(f => f.Path, f => File.ReadAllText(Path.Combine(root, f.Path)).ReplaceLineEndings("\n"), StringComparer.Ordinal);

    public void Write(string folder)
    {
        var files = Path.Combine(folder, "files");
        if (Directory.Exists(files)) Directory.Delete(files, recursive: true);
        Directory.CreateDirectory(files);
        foreach (var name in (string[])["page.css", "page.js"])
        {
            using var reader = new StreamReader(typeof(Site).Assembly.GetManifestResourceStream(name)!);
            File.WriteAllText(Path.Combine(folder, name), reader.ReadToEnd().ReplaceLineEndings("\n"));
        }

        var gaps = measured.All.Files.ToDictionary(f => f.Path, f => Gap.Of(f, sources[f.Path]), StringComparer.Ordinal);
        File.WriteAllText(Path.Combine(folder, "index.html"), Index([.. gaps.Values.SelectMany(g => g)]));
        foreach (var file in measured.All.Files) File.WriteAllText(Path.Combine(files, PageOf(file.Path)), Source(file, gaps[file.Path]));
    }

    static string PageOf(string path) => path.Replace('/', '.') + ".html";

    string Index(IReadOnlyList<Gap> gaps)
    {
        var text = new StringBuilder();
        var (lines, branches) = (measured.All.Lines, measured.All.Branches);
        text.Append("<header><h1>Proofmark code coverage</h1>\n");
        text.Append($"<p class=\"meta\">Engine, source generator and CLI{At()}</p></header>\n");

        text.Append($"<section class=\"lead\"><p class=\"hero\"><strong>{N(lines.Missed)}</strong> <span>of {N(lines.Total)} lines never ran in a test</span></p>\n<dl>");
        Stat(text, "lines", "Lines run", lines.Percent, $"{N(lines.Hit)} of {N(lines.Total)}");
        Stat(text, "branches", "Branches taken", branches.Percent, $"{N(branches.Hit)} of {N(branches.Total)}");
        text.Append("</dl>\n");
        if (commit is not null && Before() is { } before) text.Append($"<p class=\"change\">{Change(before)}</p>\n");
        text.Append("</section>\n");

        Trend(text);
        Tree(text);
        Next(text, gaps);
        text.Append($"<section class=\"notes\"><h2>How to read this</h2>\n<p>{E(Pages.Meaning)}</p>\n<p>{E(Pages.Notes)}</p>\n");
        text.Append("<details><summary>Coverage by assembly</summary><p>The CLI also compiles a few engine files, so the assemblies add up to more than the total.</p>\n<table class=\"plain\"><tr><th>Assembly<th>Lines<th>Branches</tr>\n");
        foreach (var part in measured.Parts) text.Append($"<tr><td>{E(part.Name)}<td>{part.Lines}<td>{part.Branches}</tr>\n");
        text.Append("</table></details></section>\n");
        return Page("Proofmark code coverage", "", text);
    }

    string At()
    {
        if (commit is null) return "";
        var date = history.First(p => p.Commit == commit).Date.UtcDateTime;
        return $" at commit <a href=\"{Repository}/commit/{E(commit)}\"><code>{E(Short(commit))}</code></a>, {Day(date)}";
    }

    Point? Before() => history.TakeWhile(p => p.Commit != commit).LastOrDefault();

    /// <summary>바로 앞 측정과의 차이. 비율만 보면 코드가 늘어서 바뀐 것과 테스트가 빠져서 바뀐 것이 갈리지 않으므로 줄 수로 적는다.</summary>
    string Change(Point before)
    {
        var (size, missed) = (measured.All.Lines.Total - before.Lines.Total, measured.All.Lines.Missed - before.Lines.Missed);
        var code = size == 0 ? "the same number of lines" : $"{N(Math.Abs(size))} {(size > 0 ? "more" : "fewer")} lines of code";
        var gap = missed == 0 ? "as many that never ran" : $"{N(Math.Abs(missed))} {(missed > 0 ? "more" : "fewer")} that never ran";
        return $"Since the previous measurement (<a href=\"{Repository}/commit/{E(before.Commit)}\"><code>{E(Short(before.Commit))}</code></a>): {code}, {gap}.";
    }

    static void Stat(StringBuilder text, string kind, string name, string value, string detail) =>
        text.Append($"<div><dt><i class=\"key {kind}\"></i>{name}</dt><dd>{value}<small>{detail}</small></dd></div>");

    /// <summary>펼치지 않고 보이는 멤버의 수. 나머지는 한 번 더 눌러 본다.</summary>
    const int First = 10;

    static void Next(StringBuilder text, IReadOnlyList<Gap> gaps)
    {
        text.Append("<section id=\"next\"><h2>Where tests are missing</h2>\n<p>The members with code that no test ran, most lines first.</p>\n");
        foreach (var (kind, title, about) in Kinds)
        {
            var some = gaps.Where(g => g.Kind == kind).GroupBy(g => (g.Path, g.Member)).Select(g => (g.Key.Path, g.Key.Member, Places: g.ToList(), Lines: g.Sum(x => x.Lines)))
                .OrderByDescending(m => m.Lines).ThenBy(m => m.Path, StringComparer.Ordinal).ThenBy(m => m.Places[0].From).ToList();
            if (some.Count == 0) continue;
            text.Append($"<details class=\"kind\"{(kind == GapKind.Other ? " open" : "")}><summary><b>{title}</b> <span>{Lines(some.Sum(g => g.Lines))} in {some.Count} {(some.Count == 1 ? "member" : "members")}</span></summary>\n<p>{about}</p>\n<ol>\n");
            for (var i = 0; i < some.Count; i++)
            {
                if (i == First && some.Count > First + 2) text.Append($"</ol><details class=\"rest\"><summary>{some.Count - First} more</summary><ol>\n");
                var (path, member, places, lines) = some[i];
                var page = E(PageOf(path));
                var ranges = string.Join(", ", places.Select(g => $"<a href=\"files/{page}#L{g.From}\">{g.Range}</a>"));
                text.Append($"<li><a href=\"files/{page}#L{places[0].From}\"><code>{E(member)}</code></a> <span class=\"where\">{E(path["src/".Length..])}: {ranges}</span> <span class=\"size\">{Lines(lines)}</span></li>\n");
            }

            text.Append(some.Count > First + 2 ? "</ol></details></details>\n" : "</ol></details>\n");
        }

        text.Append("</section>\n");
    }

    void Trend(StringBuilder text)
    {
        if (history.Count < 2) return;
        text.Append("<section id=\"history\"><h2>History</h2>\n<p>One point for each measured commit on main, evenly spaced. The share alone can fall because the code grew, so the count is beside it.</p>\n<div class=\"charts\">\n");
        var low = (int)(Math.Floor(history.Min(p => Math.Min(Share(p.Lines), Share(p.Branches))) / 5) * 5);
        if (low == 100) low = 95;
        Chart(text, "Share that ran", $"Percent, axis from {low}%", low, 100, (100 - low) / 5 <= 5 ? 5 : 10, "%",
            ("lines", "Lines", p => Share(p.Lines)), ("branches", "Branches", p => Share(p.Branches)));
        var most = Math.Max(1, history.Max(p => p.Lines.Missed));
        var step = Step(most);
        Chart(text, "Lines no test ran", "Number of lines", 0, (int)Math.Ceiling(most / (double)step) * step, step, "", ("gap", "Not run", p => p.Lines.Missed));
        text.Append("</div>\n<details><summary>History as a table</summary><div class=\"scroll\"><table class=\"plain\"><tr><th>Commit<th>Date<th>Lines<th>Lines not run<th>Branches</tr>\n");
        foreach (var point in history.Reverse())
            text.Append($"<tr><td><a href=\"{Repository}/commit/{E(point.Commit)}\"><code>{E(Short(point.Commit))}</code></a><td>{Day(point.Date.UtcDateTime)}<td>{point.Lines}<td>{N(point.Lines.Missed)}<td>{point.Branches}</tr>\n");
        text.Append("</table></div></details></section>\n");
    }

    /// <summary>눈금 사이. 1, 2, 5에 10의 거듭제곱을 곱한 수 가운데 눈금이 다섯 칸을 넘지 않는 가장 작은 것.</summary>
    static int Step(int most)
    {
        for (var ten = 1; ; ten *= 10)
            foreach (var part in (int[])[1, 2, 5])
                if (most <= part * ten * 5) return part * ten;
    }

    void Chart(StringBuilder text, string title, string axis, int low, int high, int step, string unit, params (string Kind, string Name, Func<Point, double> Value)[] series)
    {
        const int width = 480, height = 250, left = 44, right = 76, top = 14, bottom = 30;
        double X(int i) => left + (i * (width - left - right) / (double)(history.Count - 1));
        double Y(double value) => height - bottom - ((value - low) * (height - top - bottom) / (high - low));
        text.Append($"<figure><figcaption><b>{title}</b> <span>{axis}</span>");
        if (series.Length > 1) foreach (var (kind, name, _) in series) text.Append($" <span class=\"legend\"><i class=\"key {kind}\"></i>{name}</span>");
        text.Append($"</figcaption>\n<svg viewBox=\"0 0 {width} {height}\" role=\"img\" aria-label=\"{title}, {history.Count} commits. The table below has every value.\">\n");
        for (var tick = low; tick <= high; tick += step)
            text.Append($"<line class=\"grid\" x1=\"{left}\" x2=\"{width - right}\" y1=\"{D(Y(tick))}\" y2=\"{D(Y(tick))}\"/><text class=\"tick\" x=\"{left - 8}\" y=\"{D(Y(tick) + 4)}\" text-anchor=\"end\">{N(tick)}{unit}</text>\n");
        text.Append($"<text class=\"tick\" x=\"{left}\" y=\"{height - 8}\">{Day(history[0].Date.UtcDateTime)}</text><text class=\"tick\" x=\"{width - right}\" y=\"{height - 8}\" text-anchor=\"end\">{Day(history[^1].Date.UtcDateTime)}</text>\n");
        text.Append($"<line class=\"cross\" y1=\"{top}\" y2=\"{height - bottom}\"/>\n");
        foreach (var (kind, _, value) in series)
        {
            text.Append($"<polyline class=\"line {kind}\" points=\"{string.Join(' ', history.Select((p, i) => $"{D(X(i))},{D(Y(value(p)))}"))}\"/>");
            var last = value(history[^1]);
            text.Append($"<circle class=\"dot {kind}\" cx=\"{D(X(history.Count - 1))}\" cy=\"{D(Y(last))}\" r=\"4.5\"/><text class=\"end\" x=\"{width - right + 10}\" y=\"{D(Y(last) + 4)}\">{Shown(last, unit)}</text>\n");
        }

        var half = (X(1) - X(0)) / 2;
        for (var i = 0; i < history.Count; i++)
        {
            var rows = string.Join('|', series.Select(s => $"{s.Kind};{Shown(s.Value(history[i]), unit)};{s.Name}"));
            text.Append($"<rect class=\"hit\" x=\"{D(X(i) - half)}\" y=\"{top}\" width=\"{D(half * 2)}\" height=\"{height - top - bottom}\" data-x=\"{D(X(i))}\" data-title=\"{E(Short(history[i].Commit))}, {Day(history[i].Date.UtcDateTime)}\" data-rows=\"{rows}\" data-foot=\"{N(history[i].Lines.Total)} lines of code\"/>\n");
        }

        text.Append("</svg></figure>\n");
    }

    void Tree(StringBuilder text)
    {
        text.Append("<section id=\"files\"><h2>Folders and files</h2>\n<p>The bar is the part of all lines not run that sits in that folder or file. Open a folder, then a file, to see them in the source.</p>\n");
        text.Append("<div class=\"tree\"><div class=\"row head\"><span>Name</span><span>Lines not run</span><span>Lines run</span><span>Branches taken</span></div>\n");
        foreach (var layer in measured.All.Files.GroupBy(f => f.Path.Split('/')[1], StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            text.Append("<details open class=\"layer\"><summary>");
            Row(text, $"<b>{E(layer.Key)}</b>", new(layer.Key, [.. layer]));
            text.Append("</summary>\n");
            foreach (var folder in layer.GroupBy(f => f.Path[..f.Path.LastIndexOf('/')], StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var part = measured.Parts.First(p => p.Files.Any(f => f.Path == folder.First().Path));
                text.Append("<details class=\"folder\"><summary>");
                Row(text, $"{E(folder.Key["src/".Length..])} <small>{E(part.Name)}</small>", new(folder.Key, [.. folder]));
                text.Append("</summary>\n");
                foreach (var file in folder.OrderByDescending(f => Of(f).Lines.Missed).ThenByDescending(f => Of(f).Branches.Missed).ThenBy(f => f.Path, StringComparer.Ordinal))
                    Row(text, $"<a href=\"files/{E(PageOf(file.Path))}\">{E(Path.GetFileName(file.Path))}</a>", Of(file));
                text.Append("</details>\n");
            }

            text.Append("</details>\n");
        }

        text.Append("<div class=\"total\">");
        Row(text, "<b>All product code</b>", measured.All);
        text.Append("</div></div></section>\n");
    }

    static Measured Of(SourceFile file) => new(file.Path, [file]);

    void Row(StringBuilder text, string name, Measured of)
    {
        var (lines, branches) = (of.Lines, of.Branches);
        var bar = lines.Missed == 0 ? "" : $"<i style=\"width:{D(100.0 * lines.Missed / measured.All.Lines.Missed)}%\"></i>";
        text.Append($"<div class=\"row\"><span class=\"name\">{name}</span><span class=\"missed\"><b>{N(lines.Missed)}</b><span class=\"track\">{bar}</span></span>");
        text.Append($"<span class=\"share\">{lines.Percent}<small>{N(lines.Hit)}/{N(lines.Total)}</small></span><span class=\"share\">{branches.Percent}<small>{(branches.Total == 0 ? "no branches" : $"{N(branches.Hit)}/{N(branches.Total)}")}</small></span></div>\n");
    }

    string Source(SourceFile file, IReadOnlyList<Gap> gaps)
    {
        var (all, counted) = (Of(file), file.Lines.ToDictionary(l => l.Number));
        var partial = file.Lines.Count(l => l.Hit && l.BranchesHit < l.Branches);
        var text = new StringBuilder($"<header><p class=\"crumbs\"><a href=\"../index.html\">Coverage</a> / {E(file.Path[..file.Path.LastIndexOf('/')])}</p>\n<h1>{E(Path.GetFileName(file.Path))}</h1>\n");
        text.Append($"<p class=\"meta\">Lines {all.Lines}, branches {all.Branches}");
        if (commit is not null) text.Append($", <a href=\"{Repository}/blob/{E(commit)}/{E(file.Path)}\">source on GitHub</a>");
        text.Append("</p></header>\n<div class=\"bar\"><span><i class=\"mark miss\"></i>Never ran: ").Append(all.Lines.Missed);
        text.Append($"</span><span><i class=\"mark part\"></i>Ran, but not every branch: {partial}</span>");
        if (gaps.Count > 0) text.Append("<span class=\"jump\"><button type=\"button\" data-step=\"-1\">Previous gap <kbd>p</kbd></button> <button type=\"button\" data-step=\"1\">Next gap <kbd>n</kbd></button></span>");
        text.Append("</div>\n<div class=\"code\"><table>\n");
        var starts = gaps.Select(g => g.From).ToHashSet();
        var number = 0;
        foreach (var line in Highlighted(sources[file.Path]))
        {
            number++;
            var state = !counted.TryGetValue(number, out var c) ? "" : !c.Hit ? "miss" : c.BranchesHit < c.Branches ? "part" : "";
            var note = state == "miss" ? "never ran" : state == "part" ? $"{c!.BranchesHit} of {c.Branches} branches" : "";
            text.Append($"<tr id=\"L{number}\"{(state.Length == 0 ? "" : $" class=\"{state}\"")}{(starts.Contains(number) ? " data-gap" : "")}><td class=\"no\"><a href=\"#L{number}\">{number}</a></td><td class=\"note\">{note}</td><td class=\"src\">{line}</td></tr>\n");
        }

        text.Append("</table></div>\n");
        return Page($"{Path.GetFileName(file.Path)}: Proofmark code coverage", "../", text);
    }

    /// <summary>소스를 줄마다 HTML로. 주석과 키워드만 먹의 짙기와 굵기로 가른다. 색은 커버리지 표시에만 쓴다.</summary>
    static IEnumerable<string> Highlighted(string source)
    {
        var kinds = new char[source.Length];
        void Mark(TextSpan span, char kind) => Array.Fill(kinds, kind, span.Start, span.Length);
        foreach (var token in CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview)).GetRoot().DescendantTokens(descendIntoTrivia: false))
        {
            foreach (var trivia in token.LeadingTrivia.Concat(token.TrailingTrivia))
                if (!trivia.IsKind(SyntaxKind.WhitespaceTrivia) && !trivia.IsKind(SyntaxKind.EndOfLineTrivia)) Mark(trivia.FullSpan, 'c');
            if (token.IsKeyword()) Mark(token.Span, 'k');
        }

        var start = 0;
        foreach (var line in source.TrimEnd('\n').Split('\n'))
        {
            var html = new StringBuilder();
            for (var i = 0; i < line.Length;)
            {
                var (from, kind) = (i, kinds[start + i]);
                while (i < line.Length && kinds[start + i] == kind) i++;
                html.Append(kind == '\0' ? E(line[from..i]) : $"<span class=\"{kind}\">{E(line[from..i])}</span>");
            }

            start += line.Length + 1;
            yield return html.ToString();
        }
    }

    static string Page(string title, string up, StringBuilder body) => $"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{E(title)}</title>
        <link rel="stylesheet" href="{up}page.css">
        <script src="{up}page.js" defer></script>
        </head>
        <body>
        {body}</body>
        </html>

        """.ReplaceLineEndings("\n");

    static double Share(Count count) => count.Total == 0 ? 100 : 100.0 * count.Hit / count.Total;

    static string Shown(double value, string unit) => unit.Length == 0 ? N((int)value) : (Math.Floor(value * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture) + unit;

    static string Lines(int count) => count == 1 ? "1 line" : $"{N(count)} lines";

    static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    static string Short(string sha) => sha[..Math.Min(7, sha.Length)];

    static string N(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    static string D(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    static string E(string text) => WebUtility.HtmlEncode(text);
}
