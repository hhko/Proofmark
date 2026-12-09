// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static long[] Split(long totalCents, int[] weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (totalCents < 0) throw new ArgumentOutOfRangeException(nameof(totalCents));
        if (weights.Length == 0) throw new ArgumentException("no people", nameof(weights));
        if (weights.Any(w => w < 0)) throw new ArgumentOutOfRangeException(nameof(weights));
        long sum = weights.Sum(w => (long)w);
        if (sum == 0) throw new ArgumentException("all weights are zero", nameof(weights));
        var shares = new long[weights.Length];
        var rest = new long[weights.Length];
        for (var i = 0; i < weights.Length; i++)
        {
            shares[i] = totalCents * weights[i] / sum;
            rest[i] = totalCents * weights[i] % sum;
        }
        var left = totalCents - shares.Sum();
        foreach (var i in Enumerable.Range(0, weights.Length).OrderByDescending(i => rest[i]).ThenBy(i => i).Take((int)left))
            shares[i] += 1;
        return shares;
    }
}
