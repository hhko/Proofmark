namespace Proofmark.Cli;

/// <summary>
/// 틀린 코드로 다시 부를 앱 하나. Folder는 사용자의 빌드 출력 폴더, App은 앱의 어셈블리 이름(확장자 없음), Products는 틀리게 할 제품 어셈블리의 파일 이름이고, Properties는 부를 property다. 고르는 것은 부르는 쪽의 일이다: 받은 것은
/// 모두 부른다. Took은 첫 <c>dotnet test</c>에서 이 앱이 쓴 전체 시간이다. 원래 코드로 바로 부른 property 하나를 <see cref="FreshRuns.LimitFor"/>(Took)까지 기다린다.
/// </summary>
internal sealed record ClosedApp(string Folder, string App, IReadOnlyList<string> Products, IReadOnlyList<PlannedProperty> Properties, TimeSpan Took);

/// <summary>property를 틀린 코드로 물어볼 수 없던 까닭. 이때는 stub마다의 결과가 없다.</summary>
internal enum Unasked
{
    /// <summary>원래 코드인데도 메서드만 바로 부르면 통과하지 않거나, 죽거나, 제한 시간 안에 끝나지 않는다(Q670). 어셈블리의 준비나 이웃이 남긴 것이 있어야 하는 property다.</summary>
    FailsAlone,

    /// <summary>제품에 틀리게 할 본문이 없다.</summary>
    NoWrongCode,
}

/// <summary>property가 stub 하나를 거부하지 않은 까닭. <see cref="Passed"/>만 약하다는 답이고, 나머지는 답을 얻지 못한 것이다.</summary>
internal enum Unrejected
{
    /// <summary>틀린 코드에서도 통과했다.</summary>
    Passed,

    /// <summary>틀린 코드에서 실패했지만 단언이 떨어진 것이 아니다: 다른 예외, 검사한 사례가 없음, 판정 보류, 다시 실패하지 않은 실패.</summary>
    NotByAssertion,

    /// <summary>틀린 코드에서 제한 시간(<see cref="FreshRuns.LimitFor"/>) 안에 끝나지 않아 끊었다.</summary>
    Stopped,

    /// <summary>틀린 코드에서 메모리의 한도에 닿았다. 본문이 OutOfMemoryException을 잡아 단언으로 바꿔도 그렇다. 한도는 사용자가 정한 것이 있으면 그것이고, 없을 때만 우리가 둔다.</summary>
    OutOfMemory,

    /// <summary>틀린 코드에서 프로세스가 결과를 남기지 않고 끝났다: Environment.Exit, FailFast, 끝나지 않는 재귀.</summary>
    Ended,
}

/// <summary>property 하나가 stub 하나에서 낸 결과. Why가 null이면 단언으로 거부했다. Text는 사용자에게 보일 까닭이고 거부했으면 비어 있다.</summary>
internal sealed record StubResult(string Stub, Unrejected? Why, string Text)
{
    public bool IsRejected => Why is null;
}

/// <summary>
/// property 하나의 결과. Why가 null이면 원래 코드로 바로 불러 통과했고, Stubs에 엔진 stub(<see cref="EngineStubs"/>)마다 하나씩 그 묶음의 순서로 결과가 있다. 아니면 Stubs는 비고 Text가 까닭을 말한다.
/// 이것은 증명됨의 판정이 아니다. 하나 이상 거부하면 이 property의 증거가 있고, 같은 요구사항의 property를 합쳐 stub을 모두 거부했는지는 부르는 쪽이 본다(Q537).
/// 두 Text는 같은 입력이면 늘 같다: 시각, 걸린 시간, 경로, 프로세스 번호를 싣지 않는다.
/// </summary>
internal sealed record FreshVerdict(string Id, Unasked? Why, string Text, IReadOnlyList<StubResult> Stubs)
{
    /// <summary>거부한 stub의 수. 전체 수는 Stubs의 길이다.</summary>
    public int Rejected => Stubs.Count(static s => s.IsRejected);
}

/// <summary>틀린 코드를 돌린 결과를 읽지 못했다. 판정이 아니라 실패다: "증명 안 됨"이나 빈 목록으로 바꾸지 않는다.</summary>
internal sealed class FreshRunException(string message, Exception? cause = null) : Exception(message, cause);

/// <summary>
/// 틀린 코드를 불러온 새 프로세스에서 계산만 하는 property의 메서드만 부른다(Q669). 한 프로세스에서 property를 몇 개 부르는지, 프로세스를 나란히 띄우는지는 결과에 드러나지 않는다. 테스트 프레임워크를 시작하지 않고 앱의 Main도 부르지 않는다.
/// </summary>
internal static class FreshRuns
{
    /// <summary>원래 코드에서 <paramref name="took"/>만큼 쓴 property를 틀린 코드에서 기다리는 한도(#246). 배수는 재서 정한다.</summary>
    public static TimeSpan LimitFor(TimeSpan took) => throw new NotImplementedException();

    /// <summary>
    /// property마다 stub 하나하나의 결과를 돌려준다. property마다 하나씩, ID의 서수 순이다. 파일은 <paramref name="temporary"/> 폴더 아래에만 만들고, 돌아가거나 던지기 전에 제가 만든 파일과 띄운 프로세스를 모두 치운다.
    /// </summary>
    /// <exception cref="FreshRunException">결과를 읽지 못했다.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="stop"/>이 취소됐다.</exception>
    public static IReadOnlyList<FreshVerdict> Judge(ClosedApp app, string temporary, CancellationToken stop) => throw new NotImplementedException();
}
