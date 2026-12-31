using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Proofmark.Benchmarks.Speed;

/// <summary>앱을 빌드하고 돌린 .NET. 느려진 것이 .NET의 판이나 설정 때문인지 가린다.</summary>
/// <param name="RuntimeCommit">테스트 앱이 도는 런타임의 커밋. 그 판은 앱이 고른 net11.0 가운데 설치된 가장 높은 것이다.</param>
/// <param name="Host">dotnet과 설치한 명령을 켜는 host의 판. 설치된 것 가운데 가장 높은 것이라, 다른 판의 .NET을 함께 설치하면 앱의 런타임과 다르다.</param>
/// <param name="Rid">재는 명령이 도는 dotnet의 OS와 아키텍처.</param>
/// <param name="Settings">테스트 앱의 runtimeconfig.json에 적힌 설정. GC와 단계별 컴파일의 설정은 적혀 있지 않아도 "default"로 적는다.</param>
/// <param name="Environment">재는 명령에 준 환경 변수 가운데 속도를 바꿀 수 있는 것.</param>
internal sealed partial record Dotnet(string Sdk, string SdkCommit, string Runtime, string RuntimeCommit, string Host, string Rid, IReadOnlyDictionary<string, string> Settings, IReadOnlyDictionary<string, string> Environment) // glossary-ignore: .NET의 런타임
{
    static readonly string[] Usual =
    [
        "System.GC.Concurrent", "System.GC.Server", "System.Runtime.TieredCompilation", "System.Runtime.TieredCompilation.QuickJit", "System.Runtime.TieredCompilation.QuickJitForLoops", "System.Runtime.TieredPGO",
    ];

    /// <summary>
    /// <paramref name="info"/>는 영어로 받은 <c>dotnet --info</c>의 출력, <paramref name="config"/>는 테스트 앱의 runtimeconfig.json이다. 출력에는 커밋이 줄어 있으므로 설치한 폴더의 .version 파일에서 읽는다
    /// (<paramref name="firstLine"/>은 파일의 첫 줄이고, 파일이 없으면 null이다).
    /// </summary>
    public static Dotnet Read(string info, string config, Func<string, string?> firstLine, IReadOnlyDictionary<string, string> environment)
    {
        string? Field(string name) => Regex.Match(info, $@"^\s+{name}:\s+(.+?)\s*$", RegexOptions.Multiline) is { Success: true } line ? line.Groups[1].Value : null;
        using var json = JsonDocument.Parse(config);
        var options = json.RootElement.GetProperty("runtimeOptions");
        var asked = options.GetProperty("framework").GetProperty("version").GetString()!;
        var installed = Runtimes().Matches(info).Select(line => (Version: line.Groups[1].Value, Folder: line.Groups[2].Value)).Where(r => Line(r.Version) == Line(asked)).OrderBy(r => Patch(r.Version)).LastOrDefault();

        SortedDictionary<string, string> settings = [with(Usual.ToDictionary(name => name, _ => "default"), StringComparer.Ordinal)];
        if (options.TryGetProperty("configProperties", out var properties))
            foreach (var property in properties.EnumerateObject()) settings[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()! : property.Value.GetRawText();

        return new(
            Field("Version") ?? Unknown.Text,
            (Field("Base Path") is { } sdk ? firstLine(Path.Combine(sdk, ".version")) : null) ?? Unknown.Text,
            installed.Version ?? Unknown.Text,
            (installed.Folder is { } shared ? firstLine(Path.Combine(shared, installed.Version!, ".version")) : null) ?? Unknown.Text,
            Regex.Match(info, @"^Host:\s+Version:\s+(\S+)", RegexOptions.Multiline) is { Success: true } host ? host.Groups[1].Value : Unknown.Text,
            Field("RID") ?? Unknown.Text,
            settings,
            environment);
    }

    /// <summary>주 판과 부 판(11.0).</summary>
    static string Line(string version) => string.Join('.', version.Split('.').Take(2));

    /// <summary>같은 11.0 안의 차례. 미리 보기 판(11.0.0-rc.1)은 정식 판보다 앞이다.</summary>
    static (int, bool) Patch(string version) => version.Split('-') is [var release, .. var rest] && int.TryParse(release.Split('.')[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var patch) ? (patch, rest.Length == 0) : (-1, false);

    [GeneratedRegex(@"^\s+Microsoft\.NETCore\.App (\S+) \[(.+)\]\s*$", RegexOptions.Multiline)]
    private static partial Regex Runtimes();

    /// <summary>restore가 고른 패키지 모두의 이름과 판(project.assets.json). 앱의 다른 프로젝트는 패키지가 아니다.</summary>
    public static IReadOnlyDictionary<string, string> Packages(string assets)
    {
        using var json = JsonDocument.Parse(assets);
        SortedDictionary<string, string> packages = [with(StringComparer.Ordinal)];
        foreach (var library in json.RootElement.GetProperty("libraries").EnumerateObject())
            if (library.Value.GetProperty("type").GetString() == "package" && library.Name.Split('/') is [var name, var version]) packages[name] = version;
        return packages;
    }
}
