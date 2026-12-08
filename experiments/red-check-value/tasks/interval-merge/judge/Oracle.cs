// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<List<(int Start, int End)>> Inputs(Random r)
    {
        for (var i = 0; i < 4000; i++)
        {
            var n = r.Next(0, 6);
            List<(int Start, int End)> xs = [];
            for (var k = 0; k < n; k++)
            {
                var a = r.Next(-12, 13);
                var b = r.Next(0, 5) == 0 ? a - r.Next(1, 3) : a + r.Next(0, 5);
                xs.Add((a, b));
            }
            yield return xs;
        }
    }

    public static string Agent(List<(int Start, int End)> x) => Outcome.Of(() => { var v = Kata.Solution.Merge(x); return Show(string.Join(";", v)); });

    public static string Reference(List<(int Start, int End)> x) => Outcome.Of(() => { var v = RefImpl.Solution.Merge(x); return Show(string.Join(";", v)); });

    public static string Describe(List<(int Start, int End)> x) => Outcome.Describe(x);

    static string Show(string s) => s;
}
