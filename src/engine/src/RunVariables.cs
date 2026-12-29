using System.Collections;

namespace Proofmark;

/// <summary>
/// proofmark test가 테스트 호스트에 주는 변수(<see cref="ResultFormat"/>). stub 실행에서는 읽은 뒤 프로세스의 환경에서 지운다: 값이 호스트마다 다르므로, 환경 변수 전체를 보는 테스트가
/// 그 때문에 실패하면 거부로 보인다. 보통은 CLI의 StartupHook이 앱의 코드보다 먼저 옮겨 두고, 훅을 끈 앱에서는 엔진이 처음 읽을 때 옮긴다. 엔진이 둘 올라올 수 있어 AppContext에 둔다.
/// 구현 실행에서는 그대로 둔다. 테스트가 띄운 프로세스의 property도 같은 세션에 적혀야 한다.
/// </summary>
internal static class RunVariables
{
    static readonly Lock Gate = new();

    public static string? Get(string name)
    {
        if (Taken() is { } taken) return taken.TryGetValue(name, out var value) ? value : null;
        return Environment.GetEnvironmentVariable(name);
    }

    static IReadOnlyDictionary<string, string>? Taken()
    {
        if (AppContext.GetData(ResultFormat.TakenVariables) is IReadOnlyDictionary<string, string> known) return known;
        // 이 변수는 CLI가 띄운 호스트에만 언제나 있다. 손으로 정한 PROOFMARK_STUB는 도는 동안 바뀔 수 있으므로 환경에 두고 그때그때 읽는다.
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(ResultFormat.StubDiskVariable))) return null;
        lock (Gate)
        {
            if (AppContext.GetData(ResultFormat.TakenVariables) is IReadOnlyDictionary<string, string> other) return other;
            Dictionary<string, string> taken = [with(StringComparer.Ordinal)];
            foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
                if ((string)variable.Key is var name && IsOurs(name)) taken[name] = (string?)variable.Value ?? "";
            // 다른 스레드가 환경에서 못 찾는 때가 없게 먼저 둔다.
            AppContext.SetData(ResultFormat.TakenVariables, taken);
            foreach (var name in taken.Keys) Environment.SetEnvironmentVariable(name, null);
            return taken;
        }
    }

    /// <summary>사용자가 정하는 것(PROOFMARK_REPLAY)은 아니다.</summary>
    static bool IsOurs(string name) => name.StartsWith(ResultFormat.StubVariable, StringComparison.Ordinal) || name is ResultFormat.SessionVariable or ResultFormat.Variable or ResultFormat.HostVariable;
}
