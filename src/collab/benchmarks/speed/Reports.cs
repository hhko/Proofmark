using System.Text.Json;

namespace Proofmark.Benchmarks.Speed;

/// <summary>리포트의 답 하나. Red는 통과한 property에 붙는 red 기록의 상태이고, 기록을 쓰지 않는 명령에는 없다.</summary>
internal readonly record struct Answer(string Verdict, string? Red = null)
{
    /// <summary>red 기록이 없어 증명하지 않은 통과. 기록을 쓰는 명령은 이 앱의 모든 통과에 이렇게 답한다.</summary>
    public bool NoRecord => this is { Verdict: Speed.Verdict.NotProven, Red: "missing" };

    /// <summary>red 기록을 만든 뒤에 property의 본문이 달라져 증명하지 않은 통과.</summary>
    public bool OldRecord => this is { Verdict: Speed.Verdict.NotProven, Red: "outdated" };
}

/// <summary>명령이 표준 출력에 낸 JSON 리포트. 읽지 못하면 Problem이 까닭이고 답은 없다. Session은 명령이 그 실행에 붙인 이름이다.</summary>
internal sealed record Report(IReadOnlyDictionary<string, Answer> Answers, string? Session = null, string? Problem = null)
{
    public static Report Read(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Unreadable("an empty report");
        try
        {
            using var json = JsonDocument.Parse(text);
            var root = json.RootElement;
            Dictionary<string, Answer> answers = [with(StringComparer.Ordinal)];
            foreach (var property in root.GetProperty("properties").EnumerateArray())
            {
                var id = property.GetProperty("id").GetString()!;
                if (!answers.TryAdd(id, new(property.GetProperty("verdict").GetString()!, property.TryGetProperty("red", out var red) ? red.GetString() : null)))
                    return Unreadable($"two answers for {id}");
            }

            return new(answers, root.TryGetProperty("session", out var session) ? session.GetString() : null);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return Unreadable("a report that is not in Proofmark's JSON format");
        }
    }

    static Report Unreadable(string problem)
    {
        Dictionary<string, Answer> none = [];
        return new(none, Problem: problem);
    }
}

/// <summary>
/// 한 번 부른 것에서 읽은 것. State는 그때 앱의 고침이고, 원본 그대로면 null이다. Red이면 앱의 모든 property에 red 기록이 있었다. Report가 null이면 판정하지 않는 열(dotnet test)이고, 종료 코드만 본다.
/// </summary>
internal sealed record Reading(App App, string Situation, string Column, Edit? State, int ExitCode, Report? Report, bool Red = false);

/// <summary>
/// 견준 결과. Wrong은 앱이 기대하는 판정과 다른 것이고, UnlikeReference는 --reference로 고른 명령의 판정과 다른 것이다. Unproving은 아무것도 증명하지 않는 열이고, Repeating은 앞서 낸 실행의 이름을 다시 낸
/// 열과 그 횟수다.
/// </summary>
internal sealed record Judged(ILookup<(string App, string Situation, string Column), Difference> Wrong, ILookup<(string App, string Situation, string Column), Difference> UnlikeReference,
    IReadOnlyList<string> Unproving, IReadOnlyDictionary<string, int> Repeating);

/// <summary>읽은 판정을 앱이 기대하는 판정, 그리고 --reference로 고른 명령의 판정과 견준다.</summary>
internal static class Judge
{
    /// <summary>판정이 아니라 종료 코드나 리포트 전체가 다를 때 property의 자리에 적는 이름.</summary>
    const string ExitCode = "(exit code)", Whole = "(report)";

    const string Nothing = "no answer";

    /// <summary>아무것도 증명하지 않은 열의 note가 시작하는 말. 견주는 글도 기록의 이 말을 보고 빠르다는 말 뒤에 그렇다고 붙인다.</summary>
    public static string ProvesNothing(string column) => $"{column} proves nothing: ";

    public static Judged Of(IReadOnlyList<Reading> readings, string? reference)
    {
        // red 기록을 쓰는 명령은 기록이 없는 이 앱에서 아무것도 증명하지 않는다. 틀린 판정이 아니라 그 명령의 성질이므로 따로 적는다.
        // 하나라도 증명하는 명령이 다른 것만 이렇게 답하면 틀린 것이다. 기록을 만들어 준 열에서도 틀린 것이다.
        HashSet<string> unproving = [.. readings.GroupBy(r => r.Column).Where(column => column.All(r => !r.Red)).Where(column =>
        {
            var answers = column.SelectMany(r => r.Report?.Answers.Values ?? []).ToArray();
            return answers.Any(a => a.NoRecord) && !answers.Any(a => a.Verdict == Verdict.Proven);
        }).Select(column => column.Key)];

        var known = readings.Where(r => r.Column == reference && r.Report is { Problem: null }).ToLookup(r => (r.App.Name, r.State));
        return new(
            Count(readings, reading => AgainstExpected(reading, unproving.Contains(reading.Column))),
            Count(readings.Where(r => r.Column != reference && r.Report is { Problem: null }), reading => known[(reading.App.Name, reading.State)].FirstOrDefault() is { } other
                ? AgainstReference(reading.Report!, other.Report!, unproving.Contains(reading.Column) || unproving.Contains(reference!)) : []),
            [.. unproving.Order(StringComparer.Ordinal)],
            Repeats(readings));
    }

    /// <summary>같은 상황에서 같은 것을 같게 답한 횟수를 센다.</summary>
    static ILookup<(string App, string Situation, string Column), Difference> Count(IEnumerable<Reading> readings, Func<Reading, IEnumerable<(string Property, string Expected, string Actual)>> differences) =>
        readings.SelectMany(reading => differences(reading).Select(d => (Where: (reading.App.Name, reading.Situation, reading.Column), What: d))).GroupBy(d => d)
            .ToLookup(g => g.Key.Where, g => new Difference(g.Key.What.Property, g.Key.What.Expected, g.Key.What.Actual, g.Count()));

    static IEnumerable<(string Property, string Expected, string Actual)> AgainstExpected(Reading reading, bool unproving)
    {
        if (reading.Report is not { } report)
        {
            // dotnet test는 property가 약한지 모른다. 실패만 안다.
            var expected = reading.App.DotnetExit(reading.State);
            if (reading.ExitCode != expected) yield return (ExitCode, $"{expected}", $"{reading.ExitCode}");
            yield break;
        }

        if (report.Problem is { } problem)
        {
            yield return (Whole, "a report", $"{problem} (exit code {reading.ExitCode})");
            yield break;
        }

        foreach (var property in reading.App.Expected.Keys)
        {
            var verdict = reading.App.ExpectedAfter(reading.State, property);
            if (!report.Answers.TryGetValue(property, out var answer)) yield return (property, verdict, Nothing);
            // 본문을 고친 property의 기록은 낡았으므로, 통과해도 증명이 아니다. 실패는 그대로 실패다.
            else if (reading.Red && reading.State?.Property == property && verdict != Verdict.Failed)
            {
                if (!answer.OldRecord) yield return (property, $"{Verdict.NotProven} with an outdated red", answer.Red is { } red ? $"{answer.Verdict} with red {red}" : answer.Verdict);
            }
            else if (answer.Verdict != verdict && !(unproving && answer.NoRecord && verdict == Verdict.Proven)) yield return (property, verdict, answer.Verdict);
        }

        foreach (var (property, answer) in report.Answers)
            if (!reading.App.Expected.ContainsKey(property)) yield return (property, Nothing, answer.Verdict);
        // 리포트는 property만 안다. 보통 테스트의 실패는 종료 코드로만 말한다.
        var (exit, reason) = reading.App.FailsPlainTest(reading.State) ? (1, "because a plain test fails") : (ExitOf(report), "from its own report");
        if (reading.ExitCode != exit) yield return (ExitCode, $"{exit}, {reason}", $"{reading.ExitCode}");
    }

    static IEnumerable<(string Property, string Expected, string Actual)> AgainstReference(Report report, Report reference, bool unproving)
    {
        foreach (var property in report.Answers.Keys.Union(reference.Answers.Keys))
        {
            var (here, there) = (report.Answers.GetValueOrDefault(property), reference.Answers.GetValueOrDefault(property));
            if (here.Verdict == there.Verdict || unproving && (here.NoRecord || there.NoRecord) && Verdict.Proven == (here.NoRecord ? there : here).Verdict) continue;
            yield return (property, there.Verdict ?? Nothing, here.Verdict ?? Nothing);
        }
    }

    /// <summary>명령이 약속한 종료 코드: 실패가 있으면 1, 모두 증명했으면 0, 아니면 2.</summary>
    static int ExitOf(Report report) =>
        report.Answers.Values.Any(a => a.Verdict is Verdict.Failed or Verdict.Rejected) ? 1
        : report.Answers.Count > 0 && report.Answers.Values.All(a => a.Verdict == Verdict.Proven) ? 0
        : 2;

    /// <summary>같은 앱에서 앞서 낸 실행의 이름을 다시 낸 횟수. 시험을 새로 돌리지 않고 앞의 리포트를 다시 냈다는 뜻이다. 고친 것이 없으면 틀린 답은 아니므로 알리기만 한다.</summary>
    static Dictionary<string, int> Repeats(IReadOnlyList<Reading> readings) =>
        readings.Where(r => r.Report?.Session is not null).GroupBy(r => r.Column)
            .Select(column => (column.Key, Runs: column.Count() - column.DistinctBy(r => (r.App.Name, r.Report!.Session)).Count()))
            .Where(c => c.Runs > 0).ToDictionary(c => c.Key, c => c.Runs);
}
