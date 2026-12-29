using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// dotnet test가 여기서 테스트를 Microsoft.Testing.Platform으로 돌리는가(#226). stub마다 테스트 앱을 직접 띄우므로 그것만 지원한다. 아니면 테스트를 돌리기 전에 멈추고 고치는 방법을 알린다.
/// </summary>
internal static class TestRunner
{
    public const string Platform = "Microsoft.Testing.Platform";

    /// <summary>.NET 11부터 이 변수가 global.json보다 앞선다. 비었거나 모르는 값이면 global.json을 본다.</summary>
    const string Variable = "DOTNET_TEST_RUNNER";

    const string Guide = "https://learn.microsoft.com/dotnet/core/testing/unit-testing-with-dotnet-test";

    /// <summary>테스트 앱이 VSTest로 돈 것을 돌린 뒤에 알았을 때의 까닭.</summary>
    public const string Unsupported = "ran under VSTest. proofmark test supports only " + Platform + ", so its properties are not proven. See " + Guide + ".";

    /// <summary>돌릴 수 없으면 까닭을 적고 참이다.</summary>
    public static bool Refuse(TextWriter stderr)
    {
        var chosen = Environment.GetEnvironmentVariable(Variable);
        if (Is(chosen, Platform)) return false;
        var (file, runner) = InGlobalJson();
        var overridden = Is(chosen, "VSTest");
        if (!overridden && Is(runner, Platform)) return false;
        stderr.Write($"proofmark: dotnet test would use VSTest here, and proofmark test supports only {Platform}. No test was run.\n");
        if (overridden) stderr.Write($"proofmark: the environment variable {Variable} is {chosen}, and it comes before global.json. Remove it, or set it to {Platform}.\n");
        if (!Is(runner, Platform))
        {
            stderr.Write((file is null ? $"proofmark: put this in a new file {Path.Combine(Directory.GetCurrentDirectory(), "global.json")}, or in one in a folder above it" : $"proofmark: add this \"test\" member to {file}")
                + $":\n{{\n  \"test\": {{ \"runner\": \"{Platform}\" }}\n}}\n");
        }

        stderr.Write("proofmark: a test project that uses MSTest also needs <EnableMSTestRunner>true</EnableMSTestRunner>, and one that uses NUnit needs <EnableNUnitRunner>true</EnableNUnitRunner>, "
            + $"both with <OutputType>Exe</OutputType>. MSTest.Sdk, xUnit v3 and TUnit need nothing more. See {Guide}\n");
        return true;
    }

    static bool Is(string? value, string name) => string.Equals(value, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>dotnet처럼 현재 폴더에서 위로 처음 만나는 global.json과, 그 test.runner. 읽지 못하면 러너는 null이다.</summary>
    static (string? File, string? Runner) InGlobalJson()
    {
        for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder is not null; folder = folder.Parent)
        {
            var path = Path.Combine(folder.FullName, "global.json");
            if (!File.Exists(path)) continue;
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                return (path, document.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("test", out var test) && test.ValueKind == JsonValueKind.Object
                    && test.TryGetProperty("runner", out var runner) && runner.ValueKind == JsonValueKind.String ? runner.GetString() : null);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                return (path, null);
            }
        }

        return (null, null);
    }
}
