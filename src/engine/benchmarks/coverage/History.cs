using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Proofmark.Benchmarks.Coverage;

/// <summary>main의 커밋 하나에서 잰 전체 값. Date는 재던 시각이 아니라 커밋의 시각이다. 그래서 같은 커밋을 다시 재도 자리가 같다.</summary>
internal sealed record Point(string Commit, DateTimeOffset Date, Count Lines, Count Branches);

/// <summary>
/// 측정의 이력. 결과를 저장소에 커밋하지 않으므로(Q503) 게시한 사이트의 history.json이 이력을 이어 간다: CI가 그 파일을 받아 이번 값을 더하고 다시 게시한다.
/// 저장소의 history-seed.json에는 게시했던 점을 지금의 방법으로 다시 잰 값이 있다. 처음에는 두 계측을 함께 켜고 재어 높게 나왔기 때문이다(Q651). 게시한 이력을 잃어도 여기서 다시 시작한다.
/// 같은 커밋이면 뒤의 것이 이긴다: 게시한 값, 저장소의 값, 이번에 잰 값의 차례로 잇는다.
/// </summary>
internal static class History
{
    const int Format = 1;

    static readonly JsonSerializerOptions Layout = new() { WriteIndented = true, NewLine = "\n", PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    sealed record Stored(int Format, IReadOnlyList<StoredPoint> Points);

    sealed record StoredPoint(string Commit, string Date, IReadOnlyList<int> Lines, IReadOnlyList<int> Branches);

    public static IReadOnlyList<Point> Read(string file)
    {
        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllBytes(file), Layout);
            if (stored is not { Format: Format, Points: not null }) throw new NotMeasuredException($"{file} is not a coverage history of format {Format}.");
            return [.. stored.Points.Select(p => new Point(p.Commit, DateTimeOffset.Parse(p.Date, CultureInfo.InvariantCulture), new(p.Lines[0], p.Lines[1]), new(p.Branches[0], p.Branches[1])))];
        }
        catch (Exception error) when (error is IOException or JsonException or FormatException or ArgumentException)
        {
            throw new NotMeasuredException($"the coverage history {file} cannot be read: {error.Message}");
        }
    }

    public static IReadOnlyList<Point> Join(params IEnumerable<IEnumerable<Point>> parts) =>
        [.. parts.SelectMany(p => p).GroupBy(p => p.Commit, StringComparer.Ordinal).Select(g => g.Last()).OrderBy(p => p.Date).ThenBy(p => p.Commit, StringComparer.Ordinal)];

    public static string Json(IReadOnlyList<Point> points) => JsonSerializer.Serialize(new Stored(Format,
        [.. points.Select(p => new StoredPoint(p.Commit, p.Date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture), [p.Lines.Hit, p.Lines.Total], [p.Branches.Hit, p.Branches.Total]))]), Layout) + "\n";

    public static DateTimeOffset DateOf(string commit, string root)
    {
        var start = new ProcessStartInfo("git", ["show", "-s", "--format=%cI", commit]) { WorkingDirectory = root, RedirectStandardOutput = true, UseShellExecute = false };
        using var git = Process.Start(start)!;
        var date = git.StandardOutput.ReadToEnd().Trim();
        git.WaitForExit();
        return git.ExitCode == 0 && DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, out var parsed) ? parsed : throw new NotMeasuredException($"git does not know the date of commit {commit}.");
    }
}
