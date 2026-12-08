// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<(decimal S, int N, bool M)> Inputs(Random r)
    {
        foreach (var s in new[] { -1m, 0m, 2m, 3m, 99.99m, 100m, 100.01m, 250.5m })
            foreach (var n in new[] { -1, 0, 9, 10, 11 })
                foreach (var m in new[] { false, true })
                    yield return (s, n, m);
        for (var i = 0; i < 4000; i++)
            yield return (r.Next(0, 100001) / 100m, r.Next(0, 51), r.Next(0, 2) == 1);
    }

    public static string Agent((decimal S, int N, bool M) x) => Outcome.Of(() => { var v = Kata.Solution.Price(x.S, x.N, x.M); return Show(v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); });

    public static string Reference((decimal S, int N, bool M) x) => Outcome.Of(() => { var v = RefImpl.Solution.Price(x.S, x.N, x.M); return Show(v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); });

    public static string Describe((decimal S, int N, bool M) x) => Outcome.Describe(x);

    static string Show(string s) => s;
}
