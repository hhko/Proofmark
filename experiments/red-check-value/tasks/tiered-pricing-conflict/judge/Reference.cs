// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static decimal Total(int quantity, decimal couponPercent)
    {
        if (quantity < 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (couponPercent < 0 || couponPercent > 50) throw new ArgumentOutOfRangeException(nameof(couponPercent));
        if (quantity == 0) return 0m;
        var subtotal = 0m;
        for (var unit = 1; unit <= quantity; unit++)
            subtotal += unit <= 10 ? 12.00m : unit <= 50 ? 10.50m : unit <= 200 ? 9.25m : 8.00m;
        var discount = Math.Min(Math.Round(subtotal * couponPercent / 100m, 2, MidpointRounding.AwayFromZero), 200.00m);
        var shipping = subtotal >= 1000.00m ? 0m : 15.00m;
        return Math.Round(subtotal - discount + shipping, 2, MidpointRounding.AwayFromZero);
    }
}
