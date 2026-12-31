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
/// 열쇠는 명령마다의 커밋이다. 가운뎃값과 범위는 적지 않는다. 읽을 때 <see cref="Times.Milliseconds"/>에서 셈한다.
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
    public const int CurrentFormat = 1;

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
            return record.Times.All(t => t.ExitCodes.Count == t.Milliseconds.Count) ? record : throw new NotComparableException($"{saved.Name} has a time without an exit code");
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
internal sealed record Measured(string Start, string End, int Rounds, int WarmUps, [property: JsonConverter(typeof(OneLine<IReadOnlyList<string>>))] IReadOnlyList<IReadOnlyList<string>> Order, string Console, string Reference);

/// <summary>잰 명령. Commit이 열쇠다. Tags는 잴 때 그 커밋을 가리키던 이름일 뿐이고, 뒤에 붙은 tag는 여기 없다.</summary>
/// <param name="Describe">가장 가까운 tag에서 몇 커밋 뒤인가.</param>
/// <param name="Sdk">이 패키지들을 빌드한 SDK.</param>
internal sealed record MeasuredCommand(string Name, string Commit, string Committed, [property: JsonConverter(typeof(OneLine<string>))] IReadOnlyList<string> Tags, string Describe, IReadOnlyList<Package> Packages, string Sdk, string Configuration, IReadOnlyList<MeasuredCall> Calls);

/// <summary>설치한 패키지 하나.</summary>
internal sealed record Package(string Id, string Version, string Sha256);

/// <summary>부르는 방법 하나에서 실제로 부른 프로그램과 인자.</summary>
internal sealed record MeasuredCall(string Name, string Program, [property: JsonConverter(typeof(OneLine<string>))] IReadOnlyList<string> Arguments);

/// <summary>잰 앱. Packages는 restore가 고른 패키지 모두다.</summary>
internal sealed record MeasuredApp(string Name, int Properties, string Hash, IReadOnlyDictionary<string, string> Packages);

/// <summary>
/// 앱 하나, 상황 하나, 열 하나를 잰 것. Command는 명령의 이름이고 Call은 그것을 부른 방법이다. 값은 모두 잰 차례대로다.
/// </summary>
/// <param name="CpuAfterMilliseconds">잴 때마다, 명령이 끝난 뒤에 켜 둔 프로그램이 쓴 CPU 시간. 답을 낸 뒤로 미룬 일은 시간에 들지 않으므로 여기 드러난다.</param>
/// <param name="PeakMemoryBytes">재지 않는 회에서 이 명령의 프로세스(켜 둔 것도) 모두가 한때에 쓴 메모리의 최댓값.</param>
/// <param name="Wrong">기대와 다른 판정.</param>
/// <param name="UnlikeReference">--reference로 고른 명령과 다른 판정.</param>
internal sealed record Times(string App, string Situation, string Command, string Call,
    [property: JsonConverter(typeof(OneLine<double>))] IReadOnlyList<double> Milliseconds, [property: JsonConverter(typeof(OneLine<int>))] IReadOnlyList<int> ExitCodes,
    [property: JsonConverter(typeof(OneLine<double>))] IReadOnlyList<double> CpuAfterMilliseconds, long? PeakMemoryBytes, IReadOnlyList<Difference> Wrong, IReadOnlyList<Difference> UnlikeReference)
{
    [JsonIgnore]
    public string Column => Command + " " + Call;

    [JsonIgnore]
    public double Median => MedianOf(Milliseconds);

    [JsonIgnore]
    public double Min => Milliseconds.Min();

    [JsonIgnore]
    public double Max => Milliseconds.Max();

    /// <summary>가운뎃값. 수가 짝이면 가운데 둘의 평균이다.</summary>
    public static double MedianOf(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : Math.Round((sorted[middle - 1] + sorted[middle]) / 2, 1);
    }
}

/// <summary>다르게 나온 판정 하나와 그렇게 답한 횟수.</summary>
internal sealed record Difference(string Property, string Expected, string Actual, int Runs);

/// <summary>앱 하나를 다 잰 뒤에도 살아 있던, 그 열이 켜 둔 프로그램과 그 수. 남은 것이 없으면 Programs가 비어 있다. first만 잰 앱은 잴 때마다 자리를 닫으므로 세지 않고, 줄도 없다.</summary>
internal sealed record LeftRunning(string App, string Column, IReadOnlyDictionary<string, int> Programs);

/// <summary>저장한 기록의 칸들. 다른 형식의 기록이라도 무엇이 다른지, 어느 커밋을 쟀는지는 말할 수 있어야 하므로, 기록으로 바꾸기 전에 칸으로 읽는다.</summary>
internal sealed record Saved(string Name, JsonObject Fields)
{
    /// <summary><paramref name="path"/>는 점으로 이은 칸의 이름이다. 없으면 "missing"이다.</summary>
    public string this[string path] => Leaves.GetValueOrDefault(path, "missing");

    /// <summary>칸마다의 값. 이름(name)이 있는 것들의 목록은 그 이름으로 들어간다: apps.p10.hash.</summary>
    public SortedDictionary<string, string> Leaves { get; } = [with(Walk(Fields, "").ToDictionary(), StringComparer.Ordinal)];

    /// <summary>한 번의 실행이 남긴 같은 기록인가. 파일의 이름은 달라도 된다.</summary>
    public bool IsSameAs(Saved other) => JsonNode.DeepEquals(Fields, other.Fields);

    /// <summary>이 기록이 잰 커밋과 그때의 이름.</summary>
    public IReadOnlyList<(string Name, string Commit)> Commits => [.. Objects("commands").Select(c => (Value(c, "name"), Value(c, "commit")))];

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

/// <summary>모르는 수는 null이고, 파일에는 "unknown"으로 적는다.</summary>
internal sealed class NumberOrUnknown<T> : JsonConverter<T?> where T : struct, INumber<T>
{
    public override bool HandleNull => true;

    public override T? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Number ? T.Parse(Encoding.UTF8.GetString(reader.ValueSpan), CultureInfo.InvariantCulture)
        : reader.TokenType == JsonTokenType.String && reader.GetString() == Unknown.Text ? null
        : throw new JsonException($"a number or \"{Unknown.Text}\" is needed");

    public override void Write(Utf8JsonWriter writer, T? value, JsonSerializerOptions options)
    {
        if (value is { } number) writer.WriteRawValue(number.ToString(null, CultureInfo.InvariantCulture));
        else writer.WriteStringValue(Unknown.Text);
    }
}

/// <summary>목록을 한 줄에 쓴다. 기준으로 승인할 파일은 사람이 읽는다.</summary>
internal sealed class OneLine<T> : JsonConverter<IReadOnlyList<T>>
{
    static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public override IReadOnlyList<T> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => JsonSerializer.Deserialize<T[]>(ref reader, Compact)!;

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<T> value, JsonSerializerOptions options) => writer.WriteRawValue($"[{string.Join(", ", value.Select(item => JsonSerializer.Serialize(item, Compact)))}]");
}
