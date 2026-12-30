using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Proofmark.Benchmarks.Speed;

/// <summary>잰 명령. Changed면 커밋하지 않은 고침이 든 것이라 Commit만으로 다시 만들 수 없다.</summary>
internal sealed record MeasuredCommand(string Name, string? Commit, bool Changed, string Version);

internal sealed record MeasuredApp(string Name, int Properties, string Hash);

/// <summary>
/// 앱 하나, 상황 하나, 열 하나의 시간(ms). Values는 잰 차례대로다. Command는 명령의 이름이고, Call은 그것을 부른 방법이다. After는 잴 때마다 명령이 끝난 뒤에 켜 둔 프로그램이 쓴 CPU 시간이다.
/// 답을 낸 뒤로 미룬 일은 Values에 들지 않으므로 여기 드러난다.
/// </summary>
internal sealed record Times(string App, string Situation, string Command, string Call,
    [property: JsonConverter(typeof(OneLine))] IReadOnlyList<double> Values, [property: JsonConverter(typeof(OneLine))] IReadOnlyList<double> After)
{
    [JsonIgnore]
    public string Column => Command + " " + Call;

    public double Median => MedianOf(Values);

    public double Min => Values.Min();

    public double Max => Values.Max();

    public override string ToString() => $"{Shown(Median)} [{Shown(Min)}-{Shown(Max)}]";

    /// <summary>가운뎃값. 수가 짝이면 가운데 둘의 평균이다.</summary>
    public static double MedianOf(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : Math.Round((sorted[middle - 1] + sorted[middle]) / 2, 1);
    }

    /// <summary>100ms보다 짧으면 소수 한 자리까지 보인다.</summary>
    static string Shown(double time) => time.ToString(time < 100 ? "F1" : "F0", CultureInfo.InvariantCulture);
}

/// <summary>수의 목록을 한 줄에 쓴다. 출발점으로 승인할 파일은 사람이 읽는다.</summary>
internal sealed class OneLine : JsonConverter<IReadOnlyList<double>>
{
    public override IReadOnlyList<double> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => JsonSerializer.Deserialize<double[]>(ref reader)!;

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<double> value, JsonSerializerOptions options) =>
        writer.WriteRawValue($"[{string.Join(", ", value.Select(number => number.ToString("R", CultureInfo.InvariantCulture)))}]");
}

/// <summary>앱 하나를 다 잰 뒤에도 살아 있던, 그 열이 켜 둔 프로그램과 그 수.</summary>
internal sealed record LeftRunning(string App, string Column, IReadOnlyDictionary<string, int> Programs);

/// <summary>한 번 잰 것의 모두. 이 파일이 그대로 결과이고, 승인하면 그대로 출발점(baselines/)이 된다. 경로, 컴퓨터의 이름, 사용자의 이름은 들어가지 않는다.</summary>
/// <param name="Format">재는 방법이나 이 파일의 모양을 바꾸면 올린다. 다른 둘은 견주지 않는다.</param>
/// <param name="Tool">이 장비의 커밋.</param>
internal sealed record Result(int Format, string? Tool, Machine Machine, int Rounds, IReadOnlyList<MeasuredCommand> Commands, IReadOnlyList<MeasuredApp> Apps, IReadOnlyList<Times> Times,
    IReadOnlyList<LeftRunning> Left, IReadOnlyList<string> Notes, string? Reference, IReadOnlyList<Difference> Wrong)
{
    public const int CurrentFormat = 1;

    static readonly JsonSerializerOptions Layout = new()
    {
        WriteIndented = true, NewLine = "\n", PropertyNamingPolicy = JsonNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Json() => JsonSerializer.Serialize(this, Layout) + "\n";

    /// <summary>저장한 결과를 읽는다. 이 장비의 결과가 아니거나 형식이 다르면 까닭을 던진다.</summary>
    public static Result Read(string text, string name)
    {
        try
        {
            using (var json = JsonDocument.Parse(text))
            {
                var format = json.RootElement.TryGetProperty("format", out var found) && found.TryGetInt32(out var number) ? number : throw new NotComparableException($"{name} is not a result of this tool");
                if (format != CurrentFormat) throw new NotComparableException($"{name} has format {format}, but this tool compares format {CurrentFormat}. The way of measuring may differ, so measure again");
            }

            var result = JsonSerializer.Deserialize<Result>(text, Layout)!;
            return result.Times.All(t => t.Values.Count > 0) ? result : throw new NotComparableException($"{name} has a situation without times");
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            throw new NotComparableException($"{name} is not a result of this tool: {error.Message}");
        }
    }
}

/// <summary>사람이 읽는 글. 틀린 판정이 있으면 맨 앞에 온다. 빠른데 틀린 명령을 빠른 명령으로 읽지 않게 하기 위해서다.</summary>
internal static class Text
{
    /// <summary>표에 이름을 적는 틀린 판정의 수. 나머지는 JSON 파일에 있다.</summary>
    const int ShownNames = 10;

    /// <summary>표에 적는 차례. start는 --version만 부른 것이라 켜지는 시간의 몫이다.</summary>
    static readonly string[] Situations = ["start", "again", "edit", "first"];

    public static string Of(Result result)
    {
        StringBuilder text = new();
        text.Append(Wrong(result, ""));
        foreach (var note in result.Notes) text.Append("note: ").Append(note).Append('\n');
        text.Append(CultureInfo.InvariantCulture, $"time in ms: median [min-max] of {result.Rounds} rounds on {result.Machine.Os}, {result.Machine.Cores} cores, {result.Machine.Cpu}, SDK {result.Machine.Sdk}\n");
        string[] columns = [.. result.Times.Select(t => t.Column).Distinct()];
        text.Append(Table([["app", "situation", .. columns], .. result.Times.GroupBy(t => (t.App, t.Situation))
            .OrderBy(row => result.Apps.Select(a => a.Name).ToList().IndexOf(row.Key.App)).ThenBy(row => Array.IndexOf(Situations, row.Key.Situation))
            .Select(row => (string[])[row.Key.App, row.Key.Situation, .. columns.Select(c => row.FirstOrDefault(t => t.Column == c)?.ToString() ?? "-")])]));
        text.Append("start is the same call with --version, which does no work: the part of each time that starting takes\n");
        foreach (var left in result.Left.Where(l => l.Programs.Count > 0))
            text.Append(CultureInfo.InvariantCulture, $"left running after {left.App}: {left.Column}: {string.Join(", ", left.Programs.Select(p => $"{p.Value} {p.Key}"))}; CPU time of these programs after an answer: {After(result, left):F0} ms (median)\n");
        return text.ToString();
    }

    static double After(Result result, LeftRunning left) =>
        Times.MedianOf(result.Times.Where(t => t.App == left.App && t.Column == left.Column && t.Situation != "start").SelectMany(t => t.After).DefaultIfEmpty());

    /// <summary>틀린 판정의 수와 이름. 없으면 없다고 적는다.</summary>
    public static string Wrong(Result result, string from)
    {
        if (result.Wrong.Count == 0) return $"{from}wrong verdicts: 0\n";
        StringBuilder text = new();
        text.Append($"{from}WRONG VERDICTS: {result.Wrong.Sum(w => w.Runs)}\n");
        foreach (var column in result.Wrong.GroupBy(w => (w.Column, w.Against)))
        {
            text.Append($"  {column.Key.Column} differs from {(column.Key.Against is { } other ? other : "the expected verdicts")}: {column.Sum(w => w.Runs)}\n");
            foreach (var one in column.Take(ShownNames)) text.Append($"    {one.App} {one.Property}: expected {one.Expected}, got {one.Actual} ({one.Runs} times, first in {one.First})\n");
            if (column.Count() > ShownNames) text.Append($"    and {column.Count() - ShownNames} more names\n");
        }

        return text.ToString();
    }

    public static string Table(IReadOnlyList<string[]> rows)
    {
        int[] widths = [.. Enumerable.Range(0, rows[0].Length).Select(i => rows.Max(r => r[i].Length))];
        return string.Concat(rows.Select(row => string.Join("  ", row.Select((cell, i) => cell.PadRight(widths[i]))).TrimEnd() + "\n"));
    }
}

/// <summary>
/// 두 결과를 견준다. 같은 앱(해시), 같은 OS, 같은 코어 수에서 같은 방법으로 부른 것끼리만이다. 배수는 앞의 가운뎃값을 뒤의 가운뎃값으로 나눈 것이다.
/// 얼마나 빨라야 하는지는 정하지 않는다. 두 범위가 겹치는지만 말한다.
/// </summary>
internal static class Comparison
{
    /// <summary>견줄 수 없으면 까닭을 던진다.</summary>
    public static string Of(Result before, Result after)
    {
        List<string> problems = [];
        if (before.Machine.Os != after.Machine.Os) problems.Add($"the OS differs ({before.Machine.Os}, then {after.Machine.Os})");
        if (before.Machine.Cores != after.Machine.Cores) problems.Add($"the number of cores differs ({before.Machine.Cores}, then {after.Machine.Cores})");
        problems.AddRange(from one in before.Apps join other in after.Apps on one.Name equals other.Name where one.Hash != other.Hash
            select $"the app {one.Name} differs ({one.Hash[..Math.Min(8, one.Hash.Length)]}, then {other.Hash[..Math.Min(8, other.Hash.Length)]})");
        if (problems.Count > 0) throw new NotComparableException(string.Join("; ", problems));

        List<string[]> rows = [["app", "situation", "call", "before", "after", "before / after", "ranges"]];
        foreach (var one in before.Times)
            foreach (var other in after.Times.Where(t => (t.App, t.Situation, t.Call) == (one.App, one.Situation, one.Call)))
                rows.Add([one.App, one.Situation, one.Call, $"{one.Command} {one}", $"{other.Command} {other}", Ratio(one.Median, other.Median), one.Min <= other.Max && other.Min <= one.Max ? "overlap" : "apart"]);
        if (rows.Count == 1) throw new NotComparableException("no app, situation and calling method is in both results");

        StringBuilder text = new();
        text.Append(Text.Wrong(before, "before: ")).Append(Text.Wrong(after, "after: "));
        foreach (var (what, one, other) in ((string, string, string)[])[("CPU", before.Machine.Cpu, after.Machine.Cpu), ("SDK", before.Machine.Sdk, after.Machine.Sdk), ("tool", before.Tool ?? "unknown", after.Tool ?? "unknown")])
            if (one != other) text.Append($"note: the {what} differs ({one}, then {other}), so the ratios hold that difference too\n");
        foreach (var note in before.Notes) text.Append("note: before: ").Append(note).Append('\n');
        foreach (var note in after.Notes) text.Append("note: after: ").Append(note).Append('\n');
        return text.Append(Text.Table(rows)).ToString();
    }

    static string Ratio(double before, double after) => string.Create(CultureInfo.InvariantCulture, $"{before / after:F2}");
}

/// <summary>두 결과를 견줄 수 없다. 메시지는 까닭이다.</summary>
internal sealed class NotComparableException(string message) : Exception(message);
