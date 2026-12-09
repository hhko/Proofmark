using System.Text.Json;
using System.Text.RegularExpressions;

namespace Harness;

/// <summary>
/// 평가 대상(모델과 effort). 원본은 실험 폴더의 subjects.json이다.
/// 모든 실행 기록은 대상을 남기고, 분석은 대상마다 따로 한다(다른 모델의 결과를 섞지 않는다).
/// 새 모델이 나오면 대상을 더하고 같은 과제와 같은 사전 등록으로 보정과 본 실행을 다시 한다.
/// </summary>
internal sealed record Subject(string Model, string Effort, string Since, string? Note = null);

internal sealed record SubjectsFile(string ModelsSource, Subject Current, List<Subject> Evaluated);

internal static partial class Subjects
{
    static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public static string Path => System.IO.Path.Combine(Shell.Experiment, "subjects.json");

    public static SubjectsFile Load() =>
        JsonSerializer.Deserialize<SubjectsFile>(File.ReadAllText(Path), Options) ?? throw new InvalidOperationException("subjects.json is empty");

    [GeneratedRegex(@"claude-(?<family>[a-z]+)-(?<major>\d+)(-(?<minor>\d{1,2}))?(?![\d-])")]
    private static partial Regex ModelId();

    /// <summary>모델 ID를 계열과 버전으로 나눈다. 날짜가 붙은 옛 ID(claude-sonnet-4-20250514)는 날짜를 버전으로 읽지 않는다.</summary>
    public static (string Family, int Major, int Minor)? Parse(string id)
    {
        var m = ModelId().Match(id);
        if (!m.Success || m.Index != 0) return null;
        return (m.Groups["family"].Value, int.Parse(m.Groups["major"].Value, System.Globalization.CultureInfo.InvariantCulture),
            m.Groups["minor"].Success ? int.Parse(m.Groups["minor"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0);
    }

    /// <summary>문서에 나온 모델 ID 가운데 계열마다 가장 새 버전.</summary>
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

    /// <summary>
    /// 새 모델 확인(네트워크). 0 지금 대상이 그 계열의 최신, 2 더 새 모델이 있어 재평가가 필요, 1 조회 실패.
    /// 문서 형식이 바뀌어 ID를 하나도 못 찾으면 실패로 본다(조용히 "최신"이라고 하지 않는다).
    /// </summary>
    public static int Outdated()
    {
        var file = Load();
        string page;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            page = http.GetStringAsync(file.ModelsSource).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            Console.WriteLine($"lookup failed: {file.ModelsSource}: {e.Message}");
            return 1;
        }
        var latest = Latest(page);
        if (latest.Count == 0)
        {
            Console.WriteLine($"lookup failed: no model ids found in {file.ModelsSource}");
            return 1;
        }
        foreach (var (family, v) in latest.OrderBy(x => x.Key, StringComparer.Ordinal))
            Console.WriteLine($"  latest {family,-7} {v.Id}");
        var code = 0;
        foreach (var s in new[] { file.Current }.Concat(file.Evaluated).DistinctBy(s => s.Model))
        {
            if (Parse(s.Model) is not { } v) continue;
            if (latest.TryGetValue(v.Family, out var l) && (l.Major, l.Minor).CompareTo((v.Major, v.Minor)) > 0)
            {
                Console.WriteLine($"reassess: {s.Model} (since {s.Since}) -> {l.Id} is newer. Add a subject and rerun calibration and the main run.");
                if (s.Model == file.Current.Model) code = 2;
            }
        }
        Console.WriteLine(code == 0 ? $"current subject {file.Current.Model} ({file.Current.Effort}) is the latest of its family" : "");
        return code;
    }
}
