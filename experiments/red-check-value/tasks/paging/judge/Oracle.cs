// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<(int T, int S, int P)> Inputs(Random r)
    {
        for (var t = -1; t <= 25; t++)
            for (var s = -1; s <= 11; s++)
                for (var p = -1; p <= 8; p++)
                    yield return (t, s, p);
        for (var i = 0; i < 2000; i++)
            yield return (r.Next(-1, 101), r.Next(-1, 21), r.Next(-1, 31));
    }

    public static string Agent((int T, int S, int P) x) => Outcome.Of(() => { var v = Kata.Solution.Page(x.T, x.S, x.P); return Show(v.Offset + "/" + v.Count); });

    public static string Reference((int T, int S, int P) x) => Outcome.Of(() => { var v = RefImpl.Solution.Page(x.T, x.S, x.P); return Show(v.Offset + "/" + v.Count); });

    public static string Describe((int T, int S, int P) x) => Outcome.Describe(x);

    static string Show(string s) => s;
}
