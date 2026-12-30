using System.Xml.Linq;
using static Proofmark.Cli.Tests.EngineStubCommandTests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 테스트가 만드는 앱이 참조하는 패키지. 버전은 src/engine/tests/app-packages/Versions.props에만 있고, 테스트의 코드에는 적지 않는다. 이 프로젝트가 스스로 참조하는 것(MSTest, Roslyn)은
/// 앱도 같은 버전을 쓴다: NuGet 캐시에 그것만 있다.
/// </summary>
internal static class AppPackages
{
    static readonly XElement own = Load("src/collab/tests/Proofmark.Cli.Tests/Proofmark.Cli.Tests.csproj");

    static readonly Dictionary<string, string> shared = Load("src/engine/tests/app-packages/Versions.props").Elements("PropertyGroup").Elements().ToDictionary(e => e.Name.LocalName, e => e.Value);

    /// <summary>MSTest 앱의 SDK: 이름과 버전.</summary>
    public static string MSTestSdk { get; } = (string)own.Attribute("Sdk")!;

    /// <summary>최신판과 함께 보는 앞선 NUnit의 버전.</summary>
    public static string NUnit4 => shared["NUnit4Version"];

    public static string Version(string id) => shared.TryGetValue(id.Replace(".", "", StringComparison.Ordinal) + "Version", out var version) ? version
        : id.StartsWith("MSTest.", StringComparison.Ordinal) ? MSTestSdk.Split('/')[1]
        : (string)own.Descendants("PackageReference").Single(e => (string?)e.Attribute("Include") == id).Attribute("Version")!;

    /// <summary>프로젝트 파일의 참조 한 줄. <paramref name="version"/>을 주지 않으면 <see cref="Version"/>이다.</summary>
    public static string Reference(string id, string attributes = "", string? version = null) => $"""<PackageReference Include="{id}" Version="{version ?? Version(id)}" {attributes} />""";

    static XElement Load(string path) => XElement.Load(Path.Combine(RepositoryRoot(), path));
}
