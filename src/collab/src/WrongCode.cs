using System.Diagnostics.CodeAnalysis;

namespace Proofmark.Cli;

/// <summary>
/// 새 프로세스에서 틀리게 한 제품의 본문이 돌았는가(#245). 돌지 않았으면 그 실행은 틀린 코드에 대한 답이 아니다. 엔진 stub의 본문이 맨 먼저 참을 적으므로(<see cref="EngineStubs"/>) 공개 형식이다. 사용자가 쓰는 것이 아니다.
/// 초기화할 것이 없는 형식이라, 적는 일이 다른 코드를 돌리지 않는다.
/// </summary>
public static class WrongCode
{
    /// <summary>참이 된 뒤에는 그대로다.</summary>
    [SuppressMessage("Usage", "CA2211:Non-constant fields should not be visible", Justification = "The code Proofmark puts into the product writes it; a call could be observed as a deeper stack.")]
    public static bool HasRun;

    /// <summary>
    /// 답으로 만들지 못해 null을 준 형식 가운데 처음 것(<see cref="BlankObjects"/>). 있으면 그 뒤에 떨어진 것은 거부로 세지 않는다(Q717): 답이 있는지만 묻는 약한 property도 null이면 떨어진다.
    /// </summary>
    internal static string? Unmade;

    /// <summary>만드는 중인 형식을 다시 만나 null로 끊은 자리가 있는가(<see cref="BlankObjects.Filled"/>). 있으면 그 실행의 거부는 아직 답이 아니다: 그 자리가 있는지만 묻는 약한 property도 떨어진다.</summary>
    internal static bool IsCut;

    /// <summary>끊지 않고 만들고 있는 바로 그 물건을 담게 한다. 사슬에 끝이 없으므로, 몇 겹을 묻든 거기에 물건이 있다.</summary>
    internal static bool IsEndless;
}
