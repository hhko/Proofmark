// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<(long V, long S)> Inputs(Random r)
    {
        for (long v = -30; v <= 30; v++)
            for (long s = -1; s <= 12; s++)
                yield return (v, s);
        for (var i = 0; i < 4000; i++)
            yield return (r.Next(-1000, 1001), r.Next(-1, 26));
    }

    public static string Agent((long V, long S) x) => Outcome.Of(() => { var v = Kata.Solution.RoundToStep(x.V, x.S); return Show(v.ToString()); });

    public static string Reference((long V, long S) x) => Outcome.Of(() => { var v = RefImpl.Solution.RoundToStep(x.V, x.S); return Show(v.ToString()); });

    public static string Describe((long V, long S) x) => Outcome.Describe(x);

    static string Show(string s) => s;
}
