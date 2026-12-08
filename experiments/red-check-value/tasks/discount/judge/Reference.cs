// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static decimal Price(decimal subtotal, int items, bool member)
    {
        if (subtotal < 0 || items < 0) throw new ArgumentOutOfRangeException(nameof(subtotal));
        var p = subtotal;
        if (subtotal >= 100) p *= 0.90m;
        if (member) p *= 0.95m;
        if (items >= 10) p -= 3;
        if (p < 0) p = 0;
        return Math.Round(p, 2, MidpointRounding.AwayFromZero);
    }
}
