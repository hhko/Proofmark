namespace Proofmark;

/// <summary>
/// 엔진이 가리는 동안 property의 것이 아닌 코드가 프로세스를 끝내려 했다. 그 코드만 돌려보낸다(<see cref="Judge.End"/>). 누구의 실패로도 세지 않는다: xUnit의 실행기는 앱이 끝나고 11초 뒤에도 프로세스가 살아 있으면 늘
/// 끝내려 한다.
/// </summary>
internal sealed class StillJudgingException() : OperationCanceledException("Proofmark still judges the properties of this app, so the test process does not end yet.");
