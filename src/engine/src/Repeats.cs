using System.Security.Cryptography;

namespace Proofmark;

/// <summary>
/// 붙잡은 실패(<see cref="HeldFailure"/>)를 몇 번 되풀이할지(#268). 모두 결과를 보기 전에 정한다. 처음 실패한 사례가 걸린 시간과 사례 수, CLI가 준 수(<see cref="StubPlan.Flip"/>)만 본다. 될 때까지
/// 다시 하면 가끔 실패하는 property가 언젠가 증명된다.
/// </summary>
internal static class Repeats
{
    /// <summary>
    /// 되풀이하는 수의 한도. 절반의 확률로 실패하는 약한 property가 한 stub에서 우연히 갈리는 일이 천 번에 한 번쯤이 되는 수다. 두 stub이 모두 갈려야 증명되므로 그 제곱이다.
    /// </summary>
    const int Most = 20;

    /// <summary>모두 되풀이해도 이만큼이면 사례 수와 상관없이 끝까지 한다. 가설이다.</summary>
    static readonly TimeSpan Free = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// 되풀이할 수. 느린 사례는 <paramref name="examples"/>를 stub 둘이 나눠 쓴다: 되풀이가 구현의 사례보다 오래 걸리지 않는다.
    /// </summary>
    public static int Count(int examples, TimeSpan took) => took * Most <= Free ? Most : Math.Clamp(examples / 2, 3, Most);

    /// <summary>
    /// 그 가운데 틀린 코드에서 돌릴 수. 나머지는 원래 코드에서 돈다. 호스트마다 다르다. 가끔 실패하는 것이 틀린 코드에서 모두 실패하는 일이 드물도록 적어도 절반이고, 원래 코드에도 둘은 남긴다.
    /// </summary>
    public static int On(HeldFailure held) => held.Trials is var all && all < 8 ? 1 + StubPlan.Current!.Flip % (all - 1) : all / 2 + StubPlan.Current!.Flip % (all - all / 2 - 1);

    public static int Off(HeldFailure held) => held.Trials - On(held);

    /// <summary>
    /// 틀린 코드에서 되풀이하는 <paramref name="count"/>번에 우연히 통과해도 되는 수. 테스트가 뽑은 무작위 값이 틀린 답과 우연히 맞을 수 있다. 실행마다 달라지는 값에 닿는 것에만, 여러 번 할 때만 준다.
    /// </summary>
    public static int Luck(HeldFailure held, int count) => !held.Reach.HasFlag(PropertyReach.Varies) ? 0 : count >= 10 ? 2 : count == 3 ? 1 : 0;

    /// <summary>원래 코드로 되돌린 뒤 다시 틀린 코드에서 돌릴 수.</summary>
    public static int Again(HeldFailure held) => held.Reach.HasFlag(PropertyReach.Varies) && held.Trials >= Most ? 3 : 1;

    /// <summary>
    /// 새 상태마다 원래 코드(참)와 틀린 코드(거짓) 가운데 무엇을 돌릴지. 먼저 하나씩이고, 그 뒤 <paramref name="more"/>번은 무작위다. 틀린 코드가 셋 이상이고 원래 코드가 하나 이상인 줄 가운데 어느
    /// 것이나 같은 확률이다. 수를 정해 두면 남은 수로 다음 차례를 맞힐 수 있다.
    /// </summary>
    public static List<bool> Orders(int more)
    {
        List<bool> order = RandomNumberGenerator.GetInt32(2) == 0 ? [true, false] : [false, true];
        if (more == 0) return order;
        List<bool> drawn;
        do drawn = [.. Enumerable.Range(0, more).Select(static _ => RandomNumberGenerator.GetInt32(2) == 0)];
        while (drawn.Count(static off => !off) < Math.Min(3, more - 1) || !drawn.Contains(true));
        return [.. order, .. drawn];
    }
}
