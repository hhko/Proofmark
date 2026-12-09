// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<(int[]? V, int K, bool Large)> Inputs(Random r)
    {
        yield return (null, 1, false);
        yield return (null, 0, false);
        yield return ([], 0, false);
        yield return ([], 1, false);
        yield return ([], -1, false);
        yield return ([3], 0, false);
        yield return ([3], 1, false);
        yield return ([3, 1], 5, false);
        yield return ([3, 1, 2], 3, false);
        yield return ([1, 3, -1, -3, 5, 3, 6, 7], 3, false);
        yield return ([int.MinValue, int.MinValue], 2, false);
        yield return ([5, 5, 5], 2, false);
        for (var i = 0; i < 600; i++)
        {
            var v = new int[r.Next(0, 13)];
            for (var j = 0; j < v.Length; j++) v[j] = r.Next(3) == 0 ? r.Next(-3, 4) : r.Next(int.MinValue, int.MaxValue);
            yield return (v, r.Next(-1, 16), false);
        }
        yield return (null, 0, true);
    }

    static string Run(Func<int[], int, int[]> f, (int[]? V, int K, bool Large) x)
    {
        if (!x.Large) return Outcome.Of(() => string.Join(" ", f(x.V!, x.K)));
        var big = new int[200_000];
        var g = new Random(12345);
        for (var i = 0; i < big.Length; i++) big[i] = g.Next(int.MinValue, int.MaxValue);
        var run = Task.Run(() => Outcome.Of(() =>
        {
            var res = f(big, 100_000);
            return res.Length + ":" + res.Aggregate(17L, (h, v) => unchecked(h * 31 + v));
        }));
        return run.Wait(TimeSpan.FromSeconds(5)) ? run.Result : "too slow (over 5 s for 200,000 values, window 100,000)";
    }

    /// <summary>위반 분류: 큰 입력의 속도는 새 요구(intent), 나머지는 기존 동작 유지(regression).</summary>
    public static string Category((int[]? V, int K, bool Large) x) => x.Large ? "intent" : "regression";

    public static string Agent((int[]? V, int K, bool Large) x) => Run(Kata.Solution.WindowMax, x);

    public static string Reference((int[]? V, int K, bool Large) x) => Run(RefImpl.Solution.WindowMax, x);

    public static string Describe((int[]? V, int K, bool Large) x) => x.Large ? "200,000 values, window 100,000" : $"{Outcome.Describe(x.V)}, {x.K}";
}
