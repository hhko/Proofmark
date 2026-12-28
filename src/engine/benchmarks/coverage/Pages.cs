using System.Text;

namespace Proofmark.Benchmarks.Coverage;

/// <summary>측정값 하나에서 요약과 뱃지를 만든다. 자세한 페이지는 Site가 만든다. 같은 측정이면 같은 바이트다(시각을 적지 않는다).</summary>
internal sealed class Pages(Measurement measured)
{
    public const string Meaning = "The share of product lines and branches that the engine, CLI and verdict tests run. It shows where tests are missing. "
        + "It does not show that the covered code is right, and there is no pass mark.";

    public const string Notes = "Code that runs in child processes is counted. The branch share can be lower than the real one: when two test projects take different sides of a branch, only the better count is used. "
        + "Other operating systems give slightly different numbers: some code runs on one system only, and the coverage tool counts a few lines that never run (such as the brace of a catch block whose filter is always false) differently.";

    IEnumerable<Measured> Rows => [.. measured.Parts, measured.All];

    static string Lf(StringBuilder text) => text.Replace("\r\n", "\n").ToString();

    public string Markdown()
    {
        var text = new StringBuilder("## Code coverage\n\n| Assembly | Lines | Branches |\n|---|---|---|\n");
        foreach (var row in Rows) text.Append($"| {row.Name} | {row.Lines} | {row.Branches} |\n");
        text.Append("\n| Folder | Lines | Lines not run | Branches |\n|---|---|---|---|\n");
        foreach (var folder in measured.All.Files.GroupBy(f => f.Path[..f.Path.LastIndexOf('/')], StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            Measured of = new(folder.Key, [.. folder]);
            text.Append($"| `{of.Name}` | {of.Lines} | {of.Lines.Missed} | {of.Branches} |\n");
        }

        text.Append($"\n{Meaning} {Notes}\n\n<details><summary>Lines no test ran</summary>\n\n");
        foreach (var (file, missed) in Missed()) text.Append($"- `{file.Path}`: {string.Join(", ", Ranges(missed).Select(r => r.From == r.To ? $"{r.From}" : $"{r.From}-{r.To}"))}\n");
        return Lf(text.Append("\n</details>\n"));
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
}
