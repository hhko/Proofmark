// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static decimal Rate(int weightGrams)
    {
        if (weightGrams <= 0) throw new ArgumentOutOfRangeException(nameof(weightGrams));
        if (weightGrams <= 500) return 3.00m;
        if (weightGrams <= 1000) return 4.50m;
        if (weightGrams <= 2000) return 6.00m;
        var extra = (weightGrams - 2000 + 999) / 1000;
        return 6.00m + (1.50m * extra);
    }
}
