using System.Diagnostics;
using System.Text.Json;

namespace Harness;

/// <summary>
/// 실제 에이전트 실행(Claude Code `claude -p`). 사용자가 승인하기 전에는 --live 없이 명령만 출력한다.
/// 과금: API 키를 쓰지 않고 Claude 구독(로그인)으로 돈다. 자식 프로세스 환경에서 API 키 변수를 지우고, --bare는 쓰지 않는다(--bare는 API 키 인증만 받는다).
/// 격리: 사용자 설정(훅, 플러그인, apiKeyHelper)을 읽지 않고(--setting-sources project,local), MCP 서버와 스킬을 끈다. 작업 폴더는 OS 임시 폴더, 도구는 파일 편집과 dotnet만.
/// </summary>
internal static class Live
{
    /// <summary>평가 대상. 기본은 subjects.json의 current이고, run --model/--effort로 바꿀 수 있다(기록에 남는다).</summary>
    public static string Model { get; set; } = Subjects.Load().Current.Model;

    public static string Effort { get; set; } = Subjects.Load().Current.Effort;
    /// <summary>실행 하나의 사용량 상한(Claude Code가 계산한 금액 기준). 구독 과금이라 청구액이 아니라 폭주를 막는 상한이다.</summary>
    public const int MaxBudgetUsd = 5;
    public static readonly TimeSpan WallClock = TimeSpan.FromMinutes(20);

    const string Prompt = "INSTRUCTIONS.md와 REQUIREMENT.md를 읽고 지시대로 작업하세요.";

    public static string[] Arguments() =>
    [
        "-p", Prompt,
        "--setting-sources", "project,local",
        "--strict-mcp-config",
        "--disable-slash-commands",
        "--output-format", "json",
        "--model", Model,
        "--effort", Effort,
        "--permission-mode", "dontAsk",
        "--allowedTools", "Read", "Edit", "Write", "Glob", "Grep", "Bash(dotnet:*)", "PowerShell(dotnet:*)",
        // 작업 폴더를 오가고 파일을 읽고 쓰는 흔한 셸 명령. 방법 비교에서 이것이 거부된 뒤 멈춘 실행이 있었다(README).
        "Bash(cd:*)", "Bash(ls:*)", "Bash(cat:*)", "Bash(mkdir:*)", "PowerShell(cd:*)", "PowerShell(Set-Location:*)", "PowerShell(Get-ChildItem:*)", "PowerShell(Get-Content:*)", "PowerShell(Set-Content:*)",
        "--no-session-persistence",
        "--max-budget-usd", MaxBudgetUsd.ToString(System.Globalization.CultureInfo.InvariantCulture),
    ];

    /// <summary>구독 로그인으로만 돌게 API 키 관련 변수를 자식 환경에서 지운다.</summary>
    public static readonly Dictionary<string, string?> NoApiKey = new() { ["ANTHROPIC_API_KEY"] = null, ["ANTHROPIC_AUTH_TOKEN"] = null, ["CLAUDE_CODE_USE_BEDROCK"] = null, ["CLAUDE_CODE_USE_VERTEX"] = null };

    /// <summary>
    /// 구독 확인: API 키 변수를 지운 환경에서 `claude auth status`가 claude.ai 로그인(firstParty)을 보고해야 한다.
    /// 아니면 문제 문장을 돌려주고, 실행하지 않는다. 출력의 다른 필드(계정 정보)는 읽지도 저장하지도 않는다.
    /// </summary>
    public static string? SubscriptionProblem()
    {
        var status = Shell.Run(Directory.GetCurrentDirectory(), "claude", ["auth", "status"], TimeSpan.FromMinutes(1), NoApiKey);
        try
        {
            using var doc = JsonDocument.Parse(status.Output);
            var root = doc.RootElement;
            string? Field(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var loggedIn = root.TryGetProperty("loggedIn", out var l) && l.ValueKind == JsonValueKind.True;
            return loggedIn && Field("authMethod") == "claude.ai" && Field("apiProvider") == "firstParty"
                ? null
                : $"not a Claude subscription login (authMethod {Field("authMethod") ?? "?"}, apiProvider {Field("apiProvider") ?? "?"}); run `claude auth login` with your subscription";
        }
        catch (JsonException) { return "could not read `claude auth status`"; }
    }

    public static string Version() => Shell.Run(Directory.GetCurrentDirectory(), "claude", ["--version"], TimeSpan.FromMinutes(1)).Output.Trim();

    /// <summary>에이전트를 돌리고 기록을 만든다. 대화 기록은 artifacts/…/transcripts/에 남긴다.</summary>
    public static RunRecord Run(Workspace w, int rep, string seed, int mutants)
    {
        var watch = Stopwatch.StartNew();
        var result = Shell.Run(w.Dir, "claude", Arguments(), WallClock, NoApiKey);
        watch.Stop();
        var name = $"{w.Task.Slug}-{w.Condition}-{rep}";
        Directory.CreateDirectory(Path.Combine(Shell.Artifacts, "transcripts"));
        File.WriteAllText(Path.Combine(Shell.Artifacts, "transcripts", name + ".json"), result.Output);

        bool done = false, budget = result.TimedOut, error = false;
        long? input = null, output = null;
        decimal? cost = null;
        int? turns = null;
        try
        {
            using var doc = JsonDocument.Parse(result.Output);
            var root = doc.RootElement;
            var text = root.TryGetProperty("result", out var r) ? r.GetString() ?? "" : "";
            var subtype = root.TryGetProperty("subtype", out var st) ? st.GetString() ?? "" : "";
            done = !(root.TryGetProperty("is_error", out var e) && e.GetBoolean()) && text.TrimEnd().EndsWith("DONE", StringComparison.Ordinal);
            budget |= subtype.Contains("budget", StringComparison.OrdinalIgnoreCase) || subtype.Contains("max_turns", StringComparison.OrdinalIgnoreCase);
            if (root.TryGetProperty("usage", out var u))
            {
                input = Sum(u, "input_tokens", "cache_read_input_tokens", "cache_creation_input_tokens");
                output = Sum(u, "output_tokens");
            }
            if (root.TryGetProperty("total_cost_usd", out var c)) cost = c.GetDecimal();
            if (root.TryGetProperty("num_turns", out var t)) turns = t.GetInt32();
            // 허용한 dotnet 명령이 거부됐으면 에이전트가 아니라 실행 환경의 문제다(Windows의 셸 도구 등). 그 실행은 하니스 오류로 본다.
            if (root.TryGetProperty("permission_denials", out var denials) && denials.ValueKind == JsonValueKind.Array)
                error |= denials.EnumerateArray().Any(d =>
                    d.TryGetProperty("tool_input", out var ti) && ti.TryGetProperty("command", out var cmd)
                    && (cmd.GetString() ?? "").TrimStart().StartsWith("dotnet", StringComparison.Ordinal));
        }
        catch (JsonException) { error = !budget; }

        var record = RunRecord.Decide(w, "claude", rep, done, error, budget, seed, mutants);
        return record with
        {
            Model = Model, Effort = Effort, ClaudeVersion = Version(),
            InputTokens = input, OutputTokens = output, CostUsd = cost, Turns = turns, Seconds = watch.Elapsed.TotalSeconds,
        };
    }

    static long Sum(JsonElement e, params string[] names) =>
        names.Sum(n => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0);
}
