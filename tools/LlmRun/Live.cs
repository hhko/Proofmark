using System.Diagnostics;
using System.Text.Json;

namespace LlmRun;

/// <summary>
/// 실제 에이전트 실행(Claude Code `claude -p`)의 유일한 입구. 실험 하니스는 claude를 직접 띄우지 않고 이것을 부른다.
/// 과금: Claude 구독(claude.ai 로그인)으로만 돈다. 실행 전에 구독 로그인을 확인하고, 자식 프로세스 환경에서 API 키 변수를 지운다.
/// 그래서 API 키 인증만 받는 실행 방식(--bare)은 이 입구로는 돌 수 없고, 인자로 넘겨도 거부한다.
/// 이 규칙은 실험 하나의 코드가 아니라 여기에 있으므로 실험을 보관해도 사라지지 않는다(ADR 0019).
/// </summary>
public static class Live
{
    /// <summary>구독 로그인으로만 돌게 자식 환경에서 지우는 변수.</summary>
    public static readonly IReadOnlyDictionary<string, string?> NoApiKey = new Dictionary<string, string?>
    {
        ["ANTHROPIC_API_KEY"] = null,
        ["ANTHROPIC_AUTH_TOKEN"] = null,
        ["CLAUDE_CODE_USE_BEDROCK"] = null,
        ["CLAUDE_CODE_USE_VERTEX"] = null,
    };

    /// <summary>이 입구가 받지 않는 인자. --bare는 API 키 인증만 받는다.</summary>
    public static readonly IReadOnlySet<string> Forbidden = (HashSet<string>)[with(StringComparer.Ordinal), "--bare"];

    public sealed record Result(int Code, string Output, bool TimedOut);

    /// <summary>
    /// 구독 확인: API 키 변수를 지운 환경에서 `claude auth status`가 claude.ai 로그인(firstParty)을 보고해야 한다.
    /// 아니면 문제 문장을 돌려준다. 출력의 다른 필드(계정 정보)는 읽지도 저장하지도 않는다.
    /// </summary>
    public static string? SubscriptionProblem() => SubscriptionProblem(Start(Directory.GetCurrentDirectory(), "claude", ["auth", "status"], TimeSpan.FromMinutes(1)).Output);

    /// <summary>`claude auth status` 출력에서 문제(순수 함수).</summary>
    public static string? SubscriptionProblem(string statusJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(statusJson);
            var root = doc.RootElement;
            string? Field(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var loggedIn = root.TryGetProperty("loggedIn", out var l) && l.ValueKind == JsonValueKind.True;
            return loggedIn && Field("authMethod") == "claude.ai" && Field("apiProvider") == "firstParty"
                ? null
                : $"not a Claude subscription login (authMethod {Field("authMethod") ?? "?"}, apiProvider {Field("apiProvider") ?? "?"}); run `claude auth login` with your subscription";
        }
        catch (JsonException) { return "could not read `claude auth status`"; }
    }

    /// <summary>인자 문제(순수 함수). 금지 인자가 있으면 문장, 없으면 null.</summary>
    public static string? ArgumentProblem(IEnumerable<string> args) =>
        args.FirstOrDefault(Forbidden.Contains) is { } bad ? $"argument {bad} is not allowed: it only accepts API-key authentication" : null;

    /// <summary>claude를 실행한다. 구독 로그인이 아니거나 금지 인자가 있으면 실행하지 않고 예외를 던진다.</summary>
    public static Result Claude(string workDir, IReadOnlyList<string> args, TimeSpan timeout)
    {
        if (ArgumentProblem(args) is { } bad) throw new InvalidOperationException(bad);
        if (SubscriptionProblem() is { } problem) throw new InvalidOperationException(problem);
        return Start(workDir, "claude", args, timeout);
    }

    static Result Start(string dir, string exe, IEnumerable<string> args, TimeSpan timeout)
    {
        ProcessStartInfo s = new(exe) { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args) s.ArgumentList.Add(a);
        foreach (var k in NoApiKey.Keys) s.Environment.Remove(k);
        using var p = Process.Start(s) ?? throw new InvalidOperationException("cannot start " + exe);
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeout))
        {
            p.Kill(entireProcessTree: true);
            return new(-1, "", true);
        }
        return new(p.ExitCode, output.Result + error.Result, false);
    }
}
