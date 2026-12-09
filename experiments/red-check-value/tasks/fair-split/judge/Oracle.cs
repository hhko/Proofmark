// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클(성질 판정): 덜 명세된 과제라 참조 구현과 같은 값을 요구하지 않고, 요구사항의 목적과 예시가 하나로 정하는 성질만 본다.
using System.Numerics;

namespace Judge;

internal static class Oracle
{
    public static IEnumerable<(long T, int[] W)> Inputs(Random r)
    {
        yield return (100, [1, 1, 1]);
        yield return (1000, [1, 3]);
        yield return (5, [0, 1]);
        yield return (0, [1, 2]);
        yield return (1, [1, 1, 1, 1]);
        yield return (1_000_000_000_000_000, [1_000_000, 999_999, 1]);
        yield return (999_999_999_999_999, [1_000_000, 1_000_000, 1_000_000]);
        yield return (7, [0, 3, 0]);
        for (var i = 0; i < 600; i++)
        {
            var w = new int[r.Next(1, 21)];
            for (var k = 0; k < w.Length; k++) w[k] = r.Next(5) == 0 ? 0 : r.Next(1, r.Next(2) == 0 ? 10 : 1_000_001);
            if (w.All(x => x == 0)) w[0] = 1;
            yield return (r.Next(3) == 0 ? r.Next(0, 50) : r.NextInt64(0, 1_000_000_000_000_001), w);
        }
    }

    // 판정하는 성질: 예시 그대로, 몫의 합 = 총액, 몫마다 정확한 비례값의 내림 또는 올림, 가중치 0이면 0, 길이 유지. 잘못된 입력은 판정하지 않는다.
    static string Check(Func<long, int[], long[]> split, (long T, int[] W) x)
    {
        var examples = Outcome.Of(() => string.Join(" ", split(100, [1, 1, 1]))) + "|" + Outcome.Of(() => string.Join(" ", split(1000, [1, 3]))) + "|" + Outcome.Of(() => string.Join(" ", split(5, [0, 1])));
        if (examples != "34 33 33|250 750|0 5") return "examples differ: " + examples;
        return Outcome.Of(() =>
        {
            var s = split(x.T, [.. x.W]);
            if (s.Length != x.W.Length) return "length differs";
            if (s.Aggregate(BigInteger.Zero, (a, v) => a + v) != x.T) return "sum differs from total";
            BigInteger sum = x.W.Sum(w => (long)w);
            for (var i = 0; i < s.Length; i++)
            {
                var exact = (BigInteger)x.T * x.W[i];
                var low = exact / sum;
                var high = exact % sum == 0 ? low : low + 1;
                if (s[i] < low || s[i] > high) return $"share {i} = {s[i]} is not floor or ceiling of the exact share";
            }
            return "ok";
        });
    }

    public static string Agent((long T, int[] W) x) => Check(Kata.Solution.Split, x);

    public static string Reference((long T, int[] W) x) => Check(RefImpl.Solution.Split, x);

    public static string Describe((long T, int[] W) x) => $"{x.T}, {Outcome.Describe(x.W)}";
}
