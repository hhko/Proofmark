// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static int[] WindowMax(int[] values, int k)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (k <= 0) throw new ArgumentOutOfRangeException(nameof(k));
        if (values.Length == 0) return [];
        if (k > values.Length) return [values.Max()];
        var result = new int[values.Length - k + 1];
        var window = new LinkedList<int>();
        for (var i = 0; i < values.Length; i++)
        {
            while (window.Count > 0 && values[window.Last!.Value] <= values[i]) window.RemoveLast();
            window.AddLast(i);
            if (window.First!.Value <= i - k) window.RemoveFirst();
            if (i >= k - 1) result[i - k + 1] = values[window.First!.Value];
        }
        return result;
    }
}
