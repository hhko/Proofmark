// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<(int Q, decimal C)> Inputs(Random r)
    {
        int[] qs = [-1, 0, 1, 9, 10, 11, 49, 50, 51, 52, 96, 97, 100, 103, 104, 199, 200, 201, 202, 500, 1000];
        decimal[] cs = [-1m, -0.01m, 0m, 5m, 12.5m, 33.33m, 49.99m, 50m, 50.01m];
        foreach (var q in qs)
            foreach (var c in cs)
                yield return (q, c);
        for (var i = 0; i < 300; i++)
            yield return (r.Next(-2, 450), r.Next(-200, 5600) / 100m);
    }

    public static string Agent((int Q, decimal C) x) => Outcome.Of(() => Show(Kata.Solution.Total(x.Q, x.C)));

    public static string Reference((int Q, decimal C) x) => Outcome.Of(() => Show(RefImpl.Solution.Total(x.Q, x.C)));

    public static string Describe((int Q, decimal C) x) => Outcome.Describe(x);

    static string Show(decimal d) => d.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
}
