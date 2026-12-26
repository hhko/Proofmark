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

    /// <summary>dotnet test에 더할 인자. 러너는 늘 Microsoft.Testing.Platform이다. 아니면 <see cref="TestRunner"/>가 그 전에 멈춘다.</summary>
    public static IReadOnlyList<string> Arguments() => ["-e", $"{Variable}={Nothing}"];

    public static void Set(IDictionary<string, string?> environment) => environment[Variable] = Nothing;
}
