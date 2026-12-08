// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static bool CanReserve(int stock, int reserved, int request, int maxPerOrder)
    {
        if (stock < 0 || reserved < 0 || maxPerOrder < 0) throw new ArgumentOutOfRangeException(nameof(stock));
        return request >= 1 && request <= maxPerOrder && reserved + request <= stock;
    }
}
