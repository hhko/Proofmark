// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static int Count(DateOnly start, DateOnly end, IReadOnlyCollection<DateOnly> holidays)
    {
        ArgumentNullException.ThrowIfNull(holidays);
        if (end < start) return -Count(end, start, holidays);
        var off = holidays.ToHashSet();
        var count = 0;
        for (var d = start.AddDays(1); d <= end; d = d.AddDays(1))
            if (d.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday && !off.Contains(d))
                count++;
        return count;
    }
}
