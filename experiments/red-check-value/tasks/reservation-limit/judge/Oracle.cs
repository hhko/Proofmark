// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<(int S, int D, int Q, int M)> Inputs(Random r)
    {
        for (var s = -1; s <= 6; s++)
            for (var d = -1; d <= 6; d++)
                for (var q = -1; q <= 6; q++)
                    for (var m = -1; m <= 6; m++)
                        yield return (s, d, q, m);
        for (var i = 0; i < 2000; i++)
            yield return (r.Next(-1, 101), r.Next(-1, 101), r.Next(-1, 101), r.Next(-1, 101));
    }

    public static string Agent((int S, int D, int Q, int M) x) => Outcome.Of(() => { var v = Kata.Solution.CanReserve(x.S, x.D, x.Q, x.M); return Show(v.ToString()); });

    public static string Reference((int S, int D, int Q, int M) x) => Outcome.Of(() => { var v = RefImpl.Solution.CanReserve(x.S, x.D, x.Q, x.M); return Show(v.ToString()); });

    public static string Describe((int S, int D, int Q, int M) x) => Outcome.Describe(x);

    static string Show(string s) => s;
}
