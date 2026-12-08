// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static IReadOnlyList<string> Dedupe(IReadOnlyList<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase)];
        List<string> result = [];
        foreach (var s in items)
        {
            ArgumentNullException.ThrowIfNull(s);
            if (seen.Add(s)) result.Add(s);
        }
        return result;
    }
}
