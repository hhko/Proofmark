using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LlmRun;

/// <summary>평가 대상(모델과 effort). 실험마다 실험 폴더의 subjects.json이 원본이다. 분석은 대상마다 따로 한다.</summary>
public sealed record Subject(string Model, string Effort, string Since, string? Note = null);

/// <param name="CheckedFor">`llm outdated`가 지금 대상이 최신임을 확인한 마일스톤(도구가 기록). release check가 닫기 의무로 본다.</param>
public sealed record SubjectsFile(string ModelsSource, Subject Current, List<Subject> Evaluated, string? CheckedFor = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SubjectsFile))]
internal sealed partial class SubjectsJson : JsonSerializerContext;

public static partial class Subjects
{
    public const string FileName = "subjects.json";

    public static SubjectsFile Load(string path) =>
        JsonSerializer.Deserialize(File.ReadAllText(path), SubjectsJson.Default.SubjectsFile) ?? throw new InvalidOperationException(path + " is empty");

    public static void Save(string path, SubjectsFile file) =>
        File.WriteAllText(path, JsonSerializer.Serialize(file, SubjectsJson.Default.SubjectsFile).ReplaceLineEndings("\n") + "\n");

    [GeneratedRegex(@"claude-(?<family>[a-z]+)-(?<major>\d+)(-(?<minor>\d{1,2}))?(?![\d-])")]
    private static partial Regex ModelId();

    /// <summary>모델 ID를 계열과 버전으로 나눈다. 날짜가 붙은 옛 ID(claude-sonnet-4-20250514)는 날짜를 버전으로 읽지 않는다(순수 함수).</summary>
    public static (string Family, int Major, int Minor)? Parse(string id)
    {
        var m = ModelId().Match(id);
        if (!m.Success || m.Index != 0) return null;
        return (m.Groups["family"].Value, int.Parse(m.Groups["major"].Value, System.Globalization.CultureInfo.InvariantCulture),
            m.Groups["minor"].Success ? int.Parse(m.Groups["minor"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0);
    }

    /// <summary>문서에 나온 모델 ID 가운데 계열마다 가장 새 버전(순수 함수).</summary>
    public static Dictionary<string, (int Major, int Minor, string Id)> Latest(string page)
    {
        Dictionary<string, (int Major, int Minor, string Id)> latest = [];
        foreach (Match m in ModelId().Matches(page))
        {
            if (Parse(m.Value) is not { } v) continue;
            if (!latest.TryGetValue(v.Family, out var cur) || (v.Major, v.Minor).CompareTo((cur.Major, cur.Minor)) > 0)
                latest[v.Family] = (v.Major, v.Minor, m.Value);
        }
        return latest;
    }

    /// <summary>지금 대상보다 새 모델이 문서에 있으면 그 ID(순수 함수).</summary>
    public static string? Newer(SubjectsFile file, string page)
    {
        var latest = Latest(page);
        if (Parse(file.Current.Model) is not { } v) return null;
        return latest.TryGetValue(v.Family, out var l) && (l.Major, l.Minor).CompareTo((v.Major, v.Minor)) > 0 ? l.Id : null;
    }

    /// <summary>모델 문서를 받는다(네트워크). 실패하면 null.</summary>
    public static string? Fetch(string url)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            return http.GetStringAsync(url).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return null; }
    }
}
