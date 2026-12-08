// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static long RoundToStep(long value, long step)
    {
        if (step <= 0) throw new ArgumentOutOfRangeException(nameof(step));
        var q = Math.DivRem(Math.Abs(value), step, out var rem);
        var down = q * step;
        var abs = rem * 2 >= step ? down + step : down;
        return value < 0 ? -abs : abs;
    }
}
