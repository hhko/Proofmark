using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Proofmark;

/// <summary>
/// 어느 property의 것도 아닌 사용자의 테스트 코드에서 난 예외들. 온 프로그램이 틀린 데서는 보통의 테스트와 다른 클래스의 픽스처가 도중에 끝나, 치우지 못한 것을 남긴다. 그것 때문에 실패한 property는 제품의
/// 답을 본 것이 아니다. 원래 코드에서는 나지 않던 것이 틀린 코드에서 났으면 그 결과를 쓰지 않는다(<see cref="Replays.RepeatAlone"/>).
/// </summary>
/// <param name="tests">사용자의 테스트 어셈블리들.</param>
internal sealed class Strays(IReadOnlyList<Assembly> tests)
{
    /// <summary>예외의 형식과, 그것이 나거나 지나간 가장 안쪽의 테스트 메서드.</summary>
    readonly ConcurrentDictionary<string, byte> found = [with(StringComparer.Ordinal)];

    /// <summary>누가 깨워 끝난 스레드가 있었는가. 그 예외가 난 자리는 보지 않는다: 스택을 읽고 적는 일은 기다릴 수 있고, 거기서는 기다리면 안 된다(<see cref="StubRun.Observe"/>).</summary>
    volatile bool isInterrupted;

    /// <summary>예외가 막 던져졌다. 아직 잡히지 않았으므로 스택에 부른 쪽이 모두 있다.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = StubRun.NotTrimmed)]
    public void See(Exception exception)
    {
        if (exception is ThreadInterruptedException) isInterrupted = true;
        else if (new StackTrace(1, fNeedFileInfo: false).GetFrames().Select(static frame => frame.GetMethod()).FirstOrDefault(method => method is not null && tests.Contains(method.Module.Assembly)) is { } method)
            found[$"{exception.GetType()} {method.DeclaringType}.{method.Name}"] = 0;
    }

    /// <summary><paramref name="other"/>에 없는 것이 있는가.</summary>
    public bool Exceeds(Strays other) => (isInterrupted && !other.isInterrupted) || found.Keys.Any(one => !other.found.ContainsKey(one));
}
