using System.Net;
using System.Text;

namespace Proofmark.Benchmarks.Coverage;

/// <summary>측정값 하나에서 요약, 자세한 페이지, 뱃지를 만든다. 같은 측정이면 같은 바이트다(시각을 적지 않는다).</summary>
internal sealed class Pages(Measurement measured, string? commit, string root)
{
    const string Meaning = "The share of product lines and branches that the engine, CLI and verdict tests run. It shows where tests are missing. "
        + "It does not show that the covered code is right, and there is no pass mark.";

    const string Notes = "Code that runs in child processes is counted. The branch share can be lower than the real one: when two test projects take different sides of a branch, only the better count is used. "
        + "Other operating systems give slightly different numbers: some code runs on one system only, and the coverage tool counts a few lines that never run (such as the brace of a catch block whose filter is always false) differently.";

    IEnumerable<Measured> Rows => [.. measured.Parts, measured.All];

    static string Lf(StringBuilder text) => text.Replace("\r\n", "\n").ToString();

    public string Markdown()
    {
        var text = new StringBuilder("## Code coverage\n\n| Assembly | Lines | Branches |\n|---|---|---|\n");
        foreach (var row in Rows) text.Append($"| {row.Name} | {row.Lines} | {row.Branches} |\n");
        text.Append($"\n{Meaning} {Notes}\n\n<details><summary>Lines no test ran</summary>\n\n");
        foreach (var (file, missed) in Missed()) text.Append($"- `{file.Path}`: {string.Join(", ", Ranges(missed).Select(r => r.From == r.To ? $"{r.From}" : $"{r.From}-{r.To}"))}\n");
        return Lf(text.Append("\n</details>\n"));
    }

    public string Html()
    {
        var text = new StringBuilder("""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Proofmark code coverage</title>
            <style>
            :root { color-scheme: light dark; }
            body { font: 16px/1.5 system-ui, sans-serif; max-width: 60rem; margin: 2rem auto; padding: 0 1rem; }
            table { border-collapse: collapse; }
            th, td { text-align: left; padding: .3rem 1.2rem .3rem 0; border-bottom: 1px solid #8886; }
            td { font-variant-numeric: tabular-nums; }
            pre { overflow-x: auto; padding: .6rem; border: 1px solid #8886; font-size: .85rem; }
            summary { cursor: pointer; overflow-wrap: anywhere; }
            </style>
            </head>
            <body>
            <h1>Proofmark code coverage</h1>

            """);
        text.Append($"<p>{Meaning}</p>\n<p>{Notes}</p>\n");
        if (commit is not null) text.Append($"<p>Measured at commit <a href=\"https://github.com/hhko/Proofmark/commit/{E(commit)}\"><code>{E(commit[..Math.Min(7, commit.Length)])}</code></a>.</p>\n");
        text.Append("<table>\n<tr><th>Assembly</th><th>Lines</th><th>Branches</th></tr>\n");
        foreach (var row in Rows) text.Append($"<tr><td>{row.Name}</td><td>{row.Lines}</td><td>{row.Branches}</td></tr>\n");
        text.Append("</table>\n<h2>Lines no test ran</h2>\n");
        foreach (var (file, missed) in Missed())
        {
            var source = File.ReadAllLines(Path.Combine(root, file.Path));
            text.Append($"<details><summary><code>{E(file.Path)}</code>: {missed.Count} of {file.Lines.Count}</summary>\n<pre>");
            foreach (var line in missed) text.Append($"{line.Number,5}  {E(source[line.Number - 1])}\n");
            text.Append("</pre></details>\n");
        }

        return Lf(text.Append("</body>\n</html>\n"));
    }

    /// <summary>README의 뱃지. 색은 늘 같다. 값이 좋고 나쁨을 뜻하지 않는다(Q503).</summary>
    public string Badge()
    {
        const string label = "line coverage";
        var value = measured.All.Lines.Percent;
        int left = (label.Length * 6) + 14, right = (value.Length * 7) + 12, width = left + right;
        return Lf(new StringBuilder($"""
            <svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="20" role="img" aria-label="{label}: {value}">
            <title>{label} of the engine, source generator and CLI: {value}</title>
            <clipPath id="r"><rect width="{width}" height="20" rx="3"/></clipPath>
            <g clip-path="url(#r)"><rect width="{left}" height="20" fill="#555"/><rect x="{left}" width="{right}" height="20" fill="#0969da"/></g>
            <g fill="#fff" text-anchor="middle" font-family="Verdana,Geneva,DejaVu Sans,sans-serif" font-size="11">
            <text x="{left / 2}" y="14" textLength="{left - 12}">{label}</text>
            <text x="{left + (right / 2)}" y="14" textLength="{right - 12}">{value}</text>
            </g>
            </svg>

            """));
    }

    IEnumerable<(SourceFile File, List<Line> Missed)> Missed() =>
        measured.All.Files.Select(f => (f, f.Lines.Where(l => !l.Hit).ToList())).Where(x => x.Item2.Count > 0);

    static List<(int From, int To)> Ranges(List<Line> lines)
    {
        List<(int From, int To)> ranges = [];
        foreach (var line in lines)
        {
            if (ranges.Count > 0 && ranges[^1].To == line.Number - 1) ranges[^1] = (ranges[^1].From, line.Number);
            else ranges.Add((line.Number, line.Number));
        }

        return ranges;
    }

    static string E(string text) => WebUtility.HtmlEncode(text);
}
