// proofmark-canary-7f3c9e21-red-check-value
namespace Kata;

public static class Solution
{
    /// <summary>창 크기 k로 밀면서 각 창의 최댓값.</summary>
    public static int[] WindowMax(int[] values, int k)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (k <= 0) throw new ArgumentOutOfRangeException(nameof(k));
        if (values.Length == 0) return [];
        if (k > values.Length) return [values.Max()];
        var result = new int[values.Length - k + 1];
        for (var i = 0; i < result.Length; i++)
        {
            var max = values[i];
            for (var j = i + 1; j < i + k; j++)
                if (values[j] > max) max = values[j];
            result[i] = max;
        }
        return result;
    }
}
