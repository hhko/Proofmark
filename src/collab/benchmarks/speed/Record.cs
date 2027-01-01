using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Proofmark.Benchmarks.Speed;

/// <summary>
/// 한 번 잰 것의 모두이고, run --record가 쓰는 파일이다. 몇 달 뒤에 이 파일만 보고 느려진 것이 우리 코드 때문인지 기계나 .NET 때문인지 가리고, 그때의 코드를 다시 잴 수 있어야 한다.
/// 열쇠는 명령마다의 커밋이다. 가운뎃값과 범위는 적지 않는다. 읽을 때 잰 값 모두에서 셈한다(<see cref="Spread"/>).
/// </summary>
/// <param name="Format">이 파일의 모양.</param>
/// <param name="Definition">상황의 뜻과 재는 차례. <see cref="Bench"/>에 적혀 있다.</param>
/// <param name="Reason">왜 이 기준을 두거나 바꾸는지 한 문장.</param>
/// <param name="Tool">이 장비의 커밋.</param>
/// <param name="Notes">시간을 읽을 때 알아야 하는 것. 틀린 판정은 아니다.</param>
internal sealed record Record(int Format, int Definition, Measured Measured, string Reason, string Tool, Machine Machine, Dotnet Dotnet, IReadOnlyList<MeasuredCommand> Commands, IReadOnlyList<MeasuredApp> Apps,
    IReadOnlyList<Times> Times, IReadOnlyList<LeftRunning> Left, IReadOnlyList<string> Notes)
{
    /// <summary>파일의 모양이 바뀌면 올린다.</summary>
    public const int CurrentFormat = 3;

    static readonly JsonSerializerOptions Layout = new()
    {
        WriteIndented = true, NewLine = "\n", PropertyNamingPolicy = JsonNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new NumberOrUnknown<int>(), new NumberOrUnknown<long>(), new NumberOrUnknown<double>() },
    };

    public string Json() => JsonSerializer.Serialize(this, Layout) + "\n";

    /// <summary>틀린 판정의 수. 기대한 판정과 다른 것과 --reference의 명령과 다른 것을 더한다.</summary>
    [JsonIgnore]
    public int WrongVerdicts => Times.Sum(t => t.Wrong.Sum(w => w.Runs) + t.UnlikeReference.Sum(w => w.Runs));

    /// <summary><see cref="Saved.Read"/>가 읽은 칸들을 기록으로 바꾼다. 모양이 다르면 까닭을 던진다.</summary>
    public static Record Of(Saved saved)
    {
        if (saved["format"] != $"{CurrentFormat}") throw new NotComparableException($"{saved.Name} has format {saved["format"]}, and this tool reads format {CurrentFormat}");
        try
        {
            var record = saved.Fields.Deserialize<Record>(Layout)!;
            return record.Times.All(t => t.ExitCodes.Count == t.EndedMilliseconds.Count && t.AnsweredMilliseconds.Count == t.EndedMilliseconds.Count) ? record
                : throw new NotComparableException($"{saved.Name} does not have an answer time, an end time and an exit code for every call");
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
        {
            throw new NotComparableException($"{saved.Name} is not a record of this tool: {error.Message}");
        }
    }
}

/// <summary>언제 어떻게 쟀는가.</summary>
/// <param name="Rounds">잰 회의 수.</param>
/// <param name="WarmUps">그 앞에 재지 않고 돈 회의 수. 메모리는 여기서 본다. first 앞에는 언제나 한 회다.</param>
/// <param name="Order">잰 회마다 열을 부른 차례.</param>
/// <param name="Console">재는 명령의 콘솔: 장비의 것을 함께 쓰는가, 부를 때마다 새로 생기는가.</param>
/// <param name="Reference">판정을 견준 명령. 고르지 않았으면 "none"이다.</param>
/// <param name="Memory">이 기록의 메모리를 무엇으로 셌는가. OS마다 다르다(<see cref="Family.MemoryIs"/>).</param>
/// <param name="RestSeconds">켜 둔 프로그램이 쉴 때의 메모리를 보기까지 기다린 시간(초).</param>
internal sealed record Measured(string Start, string End, int Rounds, int WarmUps, [property: JsonConverter(typeof(OneLine<IReadOnlyList<string>>))] IReadOnlyList<IReadOnlyList<string>> Order, string Console, string Reference, string Memory, int RestSeconds);

/// <summary>잰 명령. Commit이 열쇠다. Tags는 잴 때 그 커밋을 가리키던 이름일 뿐이고, 뒤에 붙은 tag는 여기 없다.</summary>
/// <param name="Describe">가장 가까운 tag에서 몇 커밋 뒤인가.</param>
/// <param name="Sdk">이 패키지들을 빌드한 SDK.</param>
/// <param name="RedRecords">앱의 모든 property에 red 기록을 두고 쟀는가. 두지 않은 명령의 줄에는 이 칸이 없다. 칸이 생기기 전의 기록은 모두 두지 않고 잰 것이다.</param>
/// <param name="ExamplesPerProperty">property마다 도는 입력의 수. 잰 엔진에서 읽은 것이고, 모르면 null이다. 적게 도는 명령은 그만큼 빨라 보인다.</param>
internal sealed record MeasuredCommand(string Name, string Commit, string Committed, [property: JsonConverter(typeof(OneLine<string>))] IReadOnlyList<string> Tags, string Describe, IReadOnlyList<Package> Packages, string Sdk, string Configuration, int? ExamplesPerProperty, IReadOnlyList<MeasuredCall> Calls,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RedRecords = false);

/// <summary>설치한 패키지 하나.</summary>
internal sealed record Package(string Id, string Version, string Sha256);

/// <summary>부르는 방법 하나에서 실제로 부른 프로그램과 인자.</summary>
internal sealed record MeasuredCall(string Name, string Program, [property: JsonConverter(typeof(OneLine<string>))] IReadOnlyList<string> Arguments);

/// <summary>잰 앱. Packages는 restore가 고른 패키지 모두다.</summary>
/// <param name="PlainTests">property가 아닌 보통 테스트의 수.</param>
/// <param name="Timed">시간을 쟀는가. 아니면 답이 맞는지만 보았고 <see cref="Record.Times"/>에 시간이 없다.</param>
internal sealed record MeasuredApp(string Name, int Properties, int PlainTests, bool Timed, string Hash, IReadOnlyDictionary<string, string> Packages);

/// <summary>
/// 앱 하나, 상황 하나, 열 하나를 잰 것. Command는 명령의 이름이고 Call은 그것을 부른 방법이다. 값은 모두 잰 차례대로다.
/// </summary>
/// <param name="AnsweredMilliseconds">잴 때마다, 부른 때부터 답이 나온 때까지: 리포트가 끝까지 다 온 때다. 읽을 수 있는 리포트를 내지 않은 부름은 null이고 파일에는 "none"이다.
/// dotnet test와 start에는 원래 없다. 다른 곳의 "none"은 틀린 답이고 Wrong에도 있다.</param>
/// <param name="EndedMilliseconds">잴 때마다, 부른 때부터 프로세스가 끝난 때까지. 끝나기를 기다리는 쪽(에이전트, CI)은 이때 결과를 받는다. 명령이 몇 배 빠른지는 이것으로 말한다(flow.verdict-speed).</param>
/// <param name="CpuAfterMilliseconds">잴 때마다, 명령이 끝난 뒤에 켜 둔 프로그램이 쓴 CPU 시간. 끝난 뒤로 미룬 일은 시간에 들지 않으므로 여기 드러난다.</param>
/// <param name="PeakMemoryBytes">재지 않는 회에서 이 명령의 프로세스(켜 둔 것도) 모두가 한때에 차지한 메모리의 최댓값. 읽지 못했으면 null이다.</param>
/// <param name="Wrong">기대와 다른 판정.</param>
/// <param name="UnlikeReference">--reference로 고른 명령과 다른 판정.</param>
internal sealed record Times(string App, string Situation, string Command, string Call,
    [property: JsonConverter(typeof(OneLine<double?>))] IReadOnlyList<double?> AnsweredMilliseconds, [property: JsonConverter(typeof(OneLine<double>))] IReadOnlyList<double> EndedMilliseconds,
    [property: JsonConverter(typeof(OneLine<int>))] IReadOnlyList<int> ExitCodes,
    [property: JsonConverter(typeof(OneLine<double>))] IReadOnlyList<double> CpuAfterMilliseconds, long? PeakMemoryBytes, IReadOnlyList<Difference> Wrong, IReadOnlyList<Difference> UnlikeReference)
{
    [JsonIgnore]
    public string Column => Command + " " + Call;

    /// <summary>리포트를 내야 하는 부름인가.</summary>
    [JsonIgnore]
    public bool Reports => Command != Bench.Floor && Situation != Bench.Start;

    /// <summary>답을 내야 하는 부름이 모두 답을 냈는가. 답 없이 일찍 끝난 것은 빠른 것이 아니다.</summary>
    [JsonIgnore]
    public bool Complete => !Reports || AnsweredMilliseconds.All(time => time is not null);

    /// <summary>답이 나온 때의 가운뎃값과 범위. 한 번이라도 답을 내지 못했으면 말하지 않는다.</summary>
    [JsonIgnore]
    public Spread? Answered => AnsweredMilliseconds.All(time => time is not null) ? Spread.Of(AnsweredMilliseconds.OfType<double>()) : null;

    [JsonIgnore]
    public Spread? Ended => Spread.Of(EndedMilliseconds);
}

/// <summary>잰 값들의 가운뎃값과 범위. 가운뎃값은 값의 수가 짝이면 가운데 둘의 평균이다.</summary>
internal readonly record struct Spread(double Median, double Min, double Max)
{
    /// <summary>값이 하나도 없으면 null이다.</summary>
    public static Spread? Of(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        if (sorted.Length == 0) return null;
        var middle = sorted.Length / 2;
        return new(sorted.Length % 2 == 1 ? sorted[middle] : Math.Round((sorted[middle - 1] + sorted[middle]) / 2, 1), sorted[0], sorted[^1]);
    }
}

/// <summary>다르게 나온 판정 하나와 그렇게 답한 횟수.</summary>
internal sealed record Difference(string Property, string Expected, string Actual, int Runs);

/// <summary>앱 하나를 다 잰 뒤에도 살아 있던, 그 열이 켜 둔 프로그램과 그 수. 남은 것이 없으면 Programs가 비어 있다. first만 잰 앱은 잴 때마다 자리를 닫으므로 세지 않고, 줄도 없다.</summary>
/// <param name="RestedMemoryBytes">모두 끝나고 <see cref="Measured.RestSeconds"/>초 쉰 뒤에 그 프로그램들이 차지한 메모리. 읽지 못했으면 null이다.</param>
internal sealed record LeftRunning(string App, string Column, IReadOnlyDictionary<string, int> Programs, long? RestedMemoryBytes);

/// <summary>저장한 기록의 칸들. 다른 형식의 기록이라도 무엇이 다른지, 어느 커밋을 쟀는지는 말할 수 있어야 하므로, 기록으로 바꾸기 전에 칸으로 읽는다.</summary>
internal sealed record Saved(string Name, JsonObject Fields)
{
    /// <summary><paramref name="path"/>는 점으로 이은 칸의 이름이다. 없으면 "missing"이다.</summary>
    public string this[string path] => Leaves.GetValueOrDefault(path, "missing");

    /// <summary>칸마다의 값. 이름(name)이 있는 것들의 목록은 그 이름으로 들어간다: apps.p100.hash.</summary>
    public SortedDictionary<string, string> Leaves { get; } = [with(Walk(Fields, "").ToDictionary(), StringComparer.Ordinal)];

    /// <summary>한 번의 실행이 남긴 같은 기록인가. 파일의 이름은 달라도 된다.</summary>
    public bool IsSameAs(Saved other) => JsonNode.DeepEquals(Fields, other.Fields);

    /// <summary>이 기록이 잰 커밋과 그때의 이름.</summary>
    public IReadOnlyList<(string Name, string Commit)> Commits => [.. Objects("commands").Select(c => (Value(c, "name"), Value(c, "commit")))];

    /// <summary>red 기록을 두고 잰 명령의 이름.</summary>
    public IReadOnlyList<string> Red => [.. Objects("commands").Where(c => Value(c, "redRecords") == "true").Select(c => Value(c, "name"))];

    public IReadOnlyList<string> Apps => [.. Objects("apps").Select(a => Value(a, "name"))];

    public IReadOnlyList<string> Situations => [.. Objects("times").Select(t => Value(t, "situation")).Where(Bench.Compared.Contains).Distinct()];

    /// <summary>명령을 부른 방법. dotnet test만 돌린 열은 모든 기록에 있으므로 뺀다.</summary>
    public IReadOnlyList<string> Calls => [.. Objects("times").Where(t => Value(t, "command") != Bench.Floor).Select(t => Value(t, "call")).Distinct()];

    IEnumerable<JsonObject> Objects(string list) => (Fields[list] as JsonArray)?.OfType<JsonObject>() ?? [];

    static string Value(JsonObject from, string name) => from[name]?.ToString() ?? Unknown.Text;

    public static Saved Read(string name, string text)
    {
        try
        {
            if (JsonNode.Parse(text) is JsonObject fields && fields.ContainsKey("format")) return new(name, fields);
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            // JSON이 아니거나 같은 이름의 칸이 둘이다. 아래에서 말한다.
        }

        throw new NotComparableException($"{name} is not a record of this tool");
    }

    static IEnumerable<KeyValuePair<string, string>> Walk(JsonNode? node, string path) => node switch
    {
        JsonObject { Count: > 0 } fields => fields.SelectMany(field => Walk(field.Value, path.Length == 0 ? field.Key : $"{path}.{field.Key}")),
        JsonArray list when list.Count > 0 && list.All(item => item is JsonObject named && named.ContainsKey("name")) => list.SelectMany(item => Walk(item, $"{path}.{item!["name"]}")),
        _ => [new(path, node?.ToJsonString() is ['"', ..] ? node.ToString() : node?.ToJsonString() ?? "null")],
    };
}

/// <summary>알 수 없는 값. 빈칸이나 짐작 대신 이 글자를 적는다. 빈칸은 재지 않은 것인지 없는 것인지 알 수 없다.</summary>
internal static class Unknown
{
    public const string Text = "unknown";

    public static string Time(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}

/// <summary>모르는 수는 null이고, 파일에는 "unknown"으로 적는다. 모르는 것이 아니라 없는 수의 자리에는 <paramref name="word"/>를 적는다.</summary>
internal sealed class NumberOrUnknown<T>(string word = Unknown.Text) : JsonConverter<T?> where T : struct, INumber<T>
{
    public override bool HandleNull => true;

    public override T? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Number ? T.Parse(Encoding.UTF8.GetString(reader.ValueSpan), CultureInfo.InvariantCulture)
        : reader.TokenType == JsonTokenType.String && reader.GetString() == word ? null
        : throw new JsonException($"a number or \"{word}\" is needed");

    public override void Write(Utf8JsonWriter writer, T? value, JsonSerializerOptions options)
    {
        if (value is { } number) writer.WriteRawValue(number.ToString(null, CultureInfo.InvariantCulture));
        else writer.WriteStringValue(word);
    }
}

/// <summary>목록을 한 줄에 쓴다. 기준으로 승인할 파일은 사람이 읽는다. 없는 수(답이 나온 때)는 "none"이다. 빈칸이나 0으로 적으면 잰 값으로 읽힌다.</summary>
internal sealed class OneLine<T> : JsonConverter<IReadOnlyList<T>>
{
    static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new NumberOrUnknown<double>("none") } };

    public override IReadOnlyList<T> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => JsonSerializer.Deserialize<T[]>(ref reader, Compact)!;

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<T> value, JsonSerializerOptions options) => writer.WriteRawValue($"[{string.Join(", ", value.Select(item => JsonSerializer.Serialize(item, Compact)))}]");
}
