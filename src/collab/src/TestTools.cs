using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// stub 실행에서 감싸지 않을 테스트 도구의 파일(#226): 테스트 프레임워크, 어댑터, 플랫폼, 커버리지, Proofmark. 감싸면 도구가 제 일로 여는 파일을 stub의 일로 알고 막는다.
/// 이름의 앞부분으로 가리면 이름만 비슷한 패키지(Microsoft.VisualStudio.Services.Client 등)를 지켜보지 못하므로, 앱의 deps.json이 그 파일을 실었다고 적은 패키지의 ID로 가린다.
/// 목록에 없는 도구는 감싼다. 그래서 망가지면 stub 실행의 결과가 없어 증명되지 않을 뿐이다.
/// </summary>
internal static class TestTools
{
    /// <summary>패키지의 ID(대소문자 무시).</summary>
    static readonly HashSet<string> Packages =
    [
        with(StringComparer.OrdinalIgnoreCase),
        "Proofmark",
        "MSTest.TestFramework", "MSTest.TestAdapter",
        "NUnit", "NUnit3TestAdapter",
        "TUnit", "TUnit.Assertions", "TUnit.Core", "TUnit.Engine",
        "xunit.v3.assert", "xunit.v3.common", "xunit.v3.core", "xunit.v3.core.mtp-v1", "xunit.v3.core.mtp-v2", "xunit.v3.extensibility.core", "xunit.v3.runner.common", "xunit.v3.runner.inproc.console",
        "xunit.abstractions", "xunit.assert", "xunit.core", "xunit.extensibility.core", "xunit.extensibility.execution", "xunit.runner.utility", "xunit.runner.visualstudio",
        "Microsoft.Testing.Platform", "Microsoft.Testing.Platform.MSBuild", "Microsoft.Testing.Extensions.CodeCoverage", "Microsoft.Testing.Extensions.CrashDump", "Microsoft.Testing.Extensions.HangDump",
        "Microsoft.Testing.Extensions.HotReload", "Microsoft.Testing.Extensions.Retry", "Microsoft.Testing.Extensions.Telemetry", "Microsoft.Testing.Extensions.TrxReport",
        "Microsoft.Testing.Extensions.TrxReport.Abstractions", "Microsoft.Testing.Extensions.VSTestBridge",
        "Microsoft.TestPlatform.AdapterUtilities", "Microsoft.TestPlatform.ObjectModel", "Microsoft.TestPlatform.TestHost", "Microsoft.CodeCoverage",
        "coverlet.collector", "coverlet.msbuild", "coverlet.MTP",
    ];

    /// <summary>
    /// 빌드가 직접 복사해 deps.json이 어느 패키지의 것인지 적지 않은(없거나 reference로 적은) 파일. 그 패키지가 deps.json에 있을 때만 도구다.
    /// </summary>
    static readonly (string Package, string[] Files)[] Copied =
    [
        ("MSTest.TestAdapter", ["MSTest.TestAdapter.dll", "MSTestAdapter.PlatformServices.dll"]),
        ("MSTest.TestFramework", ["MSTest.TestFramework.Extensions.dll"]),
        ("NUnit3TestAdapter", ["NUnit3.TestAdapter.dll", "nunit.engine.dll", "nunit.engine.api.dll", "nunit.engine.core.dll", "testcentric.engine.metadata.dll"]),
        ("xunit.v3.core", ["xunit.abstractions.dll", "xunit.v3.runner.utility.netcore.dll"]),
        ("xunit.v3.core.mtp-v1", ["xunit.abstractions.dll", "xunit.v3.runner.utility.netcore.dll"]),
        ("xunit.v3.core.mtp-v2", ["xunit.abstractions.dll", "xunit.v3.runner.utility.netcore.dll"]),
        ("xunit.runner.visualstudio", ["xunit.runner.visualstudio.testadapter.dll", "xunit.abstractions.dll"]),
        ("Microsoft.TestPlatform.TestHost", ["testhost.dll", "testhost.x86.dll"]),
    ];

    /// <summary>
    /// 바깥을 네이티브 코드로 여는 드라이버의 패키지. 감싸되, 네이티브 호출은 막지 않고 드라이버가 파일을 여는 관리 코드에서 막는다. 여기 없는 드라이버는 네이티브 호출에서 막힌다.
    /// </summary>
    static DriverPart PartOf(string package) => package.ToUpperInvariant() switch
    {
        "MICROSOFT.DATA.SQLITE.CORE" => DriverPart.Sqlite,
        "SQLITEPCLRAW.PROVIDER.E_SQLITE3" => DriverPart.SqliteNative,
        "NPGSQL" => DriverPart.Postgres,
        _ => DriverPart.None,
    };

    /// <summary>출력 폴더에서 본 경로. deps.json이 없거나 읽지 못하면 무엇이 도구인지 알 수 없으므로 던진다.</summary>
    public static (HashSet<string> Tools, Dictionary<string, DriverPart> Drivers) In(string folder, string app)
    {
        var deps = Path.Combine(folder, app + ".deps.json");
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(deps));
            var types = document.RootElement.GetProperty("libraries").EnumerateObject().ToDictionary(l => l.Name, l => l.Value.GetProperty("type").GetString(), StringComparer.Ordinal);
            HashSet<string> tools = [with(StringComparer.OrdinalIgnoreCase), "Proofmark.dll"], others = [with(StringComparer.OrdinalIgnoreCase)];
            Dictionary<string, DriverPart> drivers = [with(StringComparer.OrdinalIgnoreCase)];
            foreach (var library in document.RootElement.GetProperty("targets").EnumerateObject().SelectMany(target => target.Value.EnumerateObject()))
            {
                var type = types.GetValueOrDefault(library.Name);
                // reference는 어느 패키지의 것인지 적지 않으므로 아래의 표로만 본다.
                if (type == "reference") continue;
                if (type == "package" && PartOf(IdOf(library.Name)) is not DriverPart.None and var part)
                {
                    foreach (var file in Files(library.Value)) drivers[file] = part;
                    continue;
                }

                (type == "package" && Packages.Contains(IdOf(library.Name)) ? tools : others).UnionWith(Files(library.Value));
            }

            HashSet<string> packages = [with(StringComparer.OrdinalIgnoreCase), .. types.Where(l => l.Value == "package").Select(l => IdOf(l.Key))];
            tools.UnionWith(Copied.Where(c => packages.Contains(c.Package)).SelectMany(c => c.Files));
            // 다른 패키지나 사용자의 프로젝트도 실은 파일이면 감싼다.
            tools.ExceptWith(others.Where(file => file != "Proofmark.dll"));
            foreach (var file in others) drivers.Remove(file);
            return (tools, drivers);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            // 그 앱의 이름은 deps.json이 없다고 알리는 다른 줄(Report)에 있다.
            if (error is FileNotFoundException)
                throw new InvalidOperationException("The test app has no .deps.json file next to it, and Proofmark needs that file to tell your code and its packages from the test framework. "
                    + "Build the app without <GenerateDependencyFile>false</GenerateDependencyFile>, and test the build output instead of a single file or a NativeAOT app.", error);
            throw new InvalidOperationException($"Proofmark needs {deps} to tell your code and its packages from the test framework, and could not read it: {error.Message}", error);
        }
    }

    static string IdOf(string library) => library.Split('/')[0];

    /// <summary>라이브러리의 어셈블리가 출력 폴더에 놓이는 경로. runtime은 이름만, runtimeTargets는 폴더까지다.</summary>
    static IEnumerable<string> Files(JsonElement library) =>
        [
            .. library.TryGetProperty("runtime", out var assets) ? assets.EnumerateObject().Select(a => Path.GetFileName(a.Name)) : [], // glossary-ignore: deps.json의 키
            .. library.TryGetProperty("runtimeTargets", out var targets) ? targets.EnumerateObject().Select(a => a.Name.Replace('/', Path.DirectorySeparatorChar)) : [],
        ];
}

/// <summary>어셈블리 하나가 맡은 일(<see cref="TestTools"/>). 드라이버마다 보는 곳이 다르다.</summary>
internal enum DriverPart
{
    None,

    /// <summary>파일을 여는 관리 코드. 여기서 파일 이름을 본다.</summary>
    Sqlite,

    /// <summary>네이티브 SQLite를 부르기만 하는 코드. 부르는 쪽에서 막으므로 그 네이티브 호출은 둔다.</summary>
    SqliteNative,

    /// <summary>PostgreSQL에 붙는 관리 코드. 접속하는 DB의 이름을 바꾸고 보내는 SQL을 본다.</summary>
    Postgres,

    /// <summary>테스트 도구. 드라이버가 아니다. 프로세스를 끝내는 것만 본다.</summary>
    Tool,
}
