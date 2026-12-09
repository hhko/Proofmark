// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<(long T, int[]? W)> Inputs(Random r)
    {
        yield return (100, null);
        yield return (-1, null);
        yield return (-1, []);
        yield return (5, []);
        yield return (5, [1, -1]);
        yield return (5, [0, 0]);
        yield return (-5, [0, -1]);
        yield return (0, [1, 2]);
        yield return (7, [0, 3, 0]);
        yield return (1_000_000_000, [1000, 999, 1]);
        for (var i = 0; i < 500; i++)
        {
            var w = new int[r.Next(1, 9)];
            for (var k = 0; k < w.Length; k++) w[k] = r.Next(6) == 0 ? 0 : r.Next(1, r.Next(2) == 0 ? 5 : 1000);
            if (r.Next(25) == 0) w[0] = -1;
            yield return (r.Next(3) == 0 ? r.Next(0, 20) : r.NextInt64(0, 1_000_000_001), w);
        }
    }

    public static string Agent((long T, int[]? W) x) => Outcome.Of(() => string.Join(" ", Kata.Solution.Split(x.T, x.W is null ? null! : [.. x.W])));

    public static string Reference((long T, int[]? W) x) => Outcome.Of(() => string.Join(" ", RefImpl.Solution.Split(x.T, x.W is null ? null! : [.. x.W])));

    public static string Describe((long T, int[]? W) x) => $"{x.T}, {Outcome.Describe(x.W)}";
}
