// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<int> Inputs(Random r)
    {
        for (var s = -10; s <= 110; s++) yield return s;
    }

    public static string Agent(int x) => Outcome.Of(() => { var v = Kata.Solution.Grade(x); return Show(v.ToString()); });

    public static string Reference(int x) => Outcome.Of(() => { var v = RefImpl.Solution.Grade(x); return Show(v.ToString()); });

    public static string Describe(int x) => Outcome.Describe(x);

    static string Show(string s) => s;
}
