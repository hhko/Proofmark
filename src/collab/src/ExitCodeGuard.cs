using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 실패한 테스트가 dotnet test의 종료 코드에 남게 한다(#188). 리포트는 property만 알므로, 보통 테스트의 실패는 이 종료 코드로만 안다. Microsoft.Testing.Platform은
/// 무시할 종료 코드를 환경 변수, 인자, testconfig.json, MSBuild 속성, launchSettings.json에서 받는다. 변수에 값이 있으면 나머지를 보지 않고(실측, 2.5.3), dotnet test의
/// 마지막 <c>-e</c>는 launchSettings.json과 앞의 <c>-e</c>를 이긴다(실측, SDK 11.0.100). 그래서 길을 하나씩 막지 않고, 변수를 아무 종료 코드도 가리키지 않는 값으로
/// 정한다.
/// </summary>
internal static class ExitCodeGuard
{
    const string Variable = "TESTINGPLATFORM_EXITCODE_IGNORE";

    /// <summary>Microsoft.Testing.Platform의 종료 코드(0부터 13까지)가 아닌 수.</summary>
    const string Nothing = "999999";

    /// <summary>러너가 Microsoft.Testing.Platform일 때 dotnet test에 더할 인자. VSTest는 launchSettings.json도 이 변수도 읽지 않으므로 더하지 않는다.</summary>
    public static IReadOnlyList<string> Arguments() => RunsOnTestingPlatform() ? ["-e", $"{Variable}={Nothing}"] : [];

    public static void Set(IDictionary<string, string?> environment) => environment[Variable] = Nothing;

    /// <summary>dotnet처럼 현재 폴더에서 위로 처음 만나는 global.json의 test.runner를 본다.</summary>
    static bool RunsOnTestingPlatform()
    {
        for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder is not null; folder = folder.Parent)
        {
            var path = Path.Combine(folder.FullName, "global.json");
            if (!File.Exists(path)) continue;
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                return document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("test", out var test) && test.ValueKind == JsonValueKind.Object
                    && test.TryGetProperty("runner", out var runner) && runner.ValueKind == JsonValueKind.String
                    && string.Equals(runner.GetString(), "Microsoft.Testing.Platform", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                return false;
            }
        }

        return false;
    }
}
