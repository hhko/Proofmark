// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
using System.Numerics;

namespace Kata;

public static class Solution
{
    public static long[] Split(long totalCents, int[] weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (totalCents < 0 || weights.Length == 0 || weights.Any(w => w < 0) || weights.All(w => w == 0)) throw new ArgumentException("invalid split");
        BigInteger sum = weights.Sum(w => (long)w);
        var shares = new long[weights.Length];
        var remainders = new BigInteger[weights.Length];
        long given = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            var exact = (BigInteger)totalCents * weights[i];
            shares[i] = (long)(exact / sum);
            remainders[i] = exact % sum;
            given += shares[i];
        }
        foreach (var i in Enumerable.Range(0, weights.Length).OrderByDescending(i => remainders[i]).ThenBy(i => i).Take((int)(totalCents - given)))
            shares[i]++;
        return shares;
    }
}
