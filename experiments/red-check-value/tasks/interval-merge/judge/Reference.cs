// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static IReadOnlyList<(int Start, int End)> Merge(IReadOnlyList<(int Start, int End)> intervals)
    {
        foreach (var (s, e) in intervals)
            if (s > e) throw new ArgumentException("start > end");
        List<(int Start, int End)> result = [];
        foreach (var (s, e) in intervals.OrderBy(i => i.Start).ThenBy(i => i.End))
        {
            if (result.Count > 0 && s <= result[^1].End + 1)
                result[^1] = (result[^1].Start, Math.Max(result[^1].End, e));
            else
                result.Add((s, e));
        }
        return result;
    }
}
