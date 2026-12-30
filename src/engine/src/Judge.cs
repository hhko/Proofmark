namespace Proofmark;

/// <summary>
/// 틀린 코드와 원래 코드를 한 프로세스에서 견주는 판정의 자리. 그 코드는 아직 들어오지 않았다(#275). 그래서 늘 꺼져 있고, 막는 코드(<see cref="OutsideGuard"/>)는 판정하지 않는 실행의 규칙을 따른다.
/// </summary>
internal static class Judge
{
    public static bool On => false;

    /// <summary>앱의 코드가 돌기 전에 부른다. 켜면 여기서 제품의 스위치(<see cref="BodySwitch.Watch"/>)를 받기 시작한다.</summary>
    public static void Start()
    {
    }

    /// <summary>앱이 끝난 뒤 엔진이 property를 다시 돌리는 중인가.</summary>
    public static bool IsJudging => false;

    /// <summary>앱이 프로세스를 끝내려 한다. 그 전에 판정을 마친다.</summary>
    public static void End()
    {
    }
}
