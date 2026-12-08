// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<(int S, int E)> Inputs(Random r)
    {
        for (var s = 0; s < 5; s++)
            for (var e = 0; e < 4; e++)
                yield return (s, e);
    }

    public static string Agent((int S, int E) x) => Outcome.Of(() => { var v = Kata.Solution.Next((Kata.Status)x.S, (Kata.Event)x.E); return Show(v.ToString()); });

    public static string Reference((int S, int E) x) => Outcome.Of(() => { var v = RefImpl.Solution.Next((RefImpl.Status)x.S, (RefImpl.Event)x.E); return Show(v.ToString()); });

    public static string Describe((int S, int E) x) => Outcome.Describe(x);

    static string Show(string s) => s;
}
