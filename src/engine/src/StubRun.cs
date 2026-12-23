using System.Collections.Concurrent;
using System.Text.Json;

namespace Proofmark;

/// <summary>
/// 엔진 stub 위에서 도는 실행(#226)에서 엔진이 다르게 하는 일. 변수의 뜻은 <see cref="ResultFormat"/>에 있다. <see cref="ResultFormat.StubVariable"/>이 없는
/// 실행에는 아무 일도 하지 않는다. 첫 반례에서 멈추는 것은 <see cref="PropertyRun"/>이 한다.
/// </summary>
internal static class StubRun
{
    static readonly ConcurrentDictionary<string, IReadOnlySet<string>> Lists = [with(StringComparer.Ordinal)];

    /// <summary>
    /// 이 property를 stub에 돌릴 필요가 없는가. 그러면 본문을 부르지 않고 결과도 적지 않는다. 결과가 없는 stub은 거부한 것으로 세지 않으므로, 잘못 건너뛰어도
    /// 증명됨이 늘지 않는다. 목록을 읽지 못하면 던진다.
    /// </summary>
    public static bool Skips(string propertyId)
    {
        if (ResultFiles.Stub() is null) return false;
        if (Environment.GetEnvironmentVariable(ResultFormat.StubOnlyVariable) is { Length: > 0 } file && !Lists.GetOrAdd(file, Read).Contains(propertyId)) return true;
        HostNotice.ReachedProperty();
        return false;
    }

    static HashSet<string> Read(string file)
    {
        HashSet<string> ids = [with(StringComparer.Ordinal)];
        foreach (var line in File.ReadLines(file))
        {
            using var id = JsonDocument.Parse(line);
            ids.Add(id.RootElement.GetString()!);
        }

        return ids;
    }

    /// <summary>AppContext.BaseDirectory를 구현을 돌린 출력 폴더로 정한다. 생성된 모듈 초기화가 부르므로 테스트 어셈블리의 코드가 읽기 전이다.</summary>
    public static void UseOriginalBase()
    {
        if (ResultFiles.Stub() is null || Environment.GetEnvironmentVariable(ResultFormat.StubBaseVariable) is not { Length: > 0 } folder) return;
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", folder);
    }
}
