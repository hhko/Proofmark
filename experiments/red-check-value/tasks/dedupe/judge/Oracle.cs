// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<List<string>> Inputs(Random r)
    {
        yield return null!;
        yield return ["a", null!];
        const string alphabet = "aAbB";
        for (var i = 0; i < 4000; i++)
        {
            var n = r.Next(0, 9);
            List<string> xs = [];
            for (var k = 0; k < n; k++)
            {
                var len = r.Next(0, 4);
                var cs = new char[len];
                for (var j = 0; j < len; j++) cs[j] = alphabet[r.Next(alphabet.Length)];
                xs.Add(new string(cs));
            }
            yield return xs;
        }
    }

    public static string Agent(List<string> x) => Outcome.Of(() => { var v = Kata.Solution.Dedupe(x); return Show(string.Join(",", v.Select(s => "[" + s + "]"))); });

    public static string Reference(List<string> x) => Outcome.Of(() => { var v = RefImpl.Solution.Dedupe(x); return Show(string.Join(",", v.Select(s => "[" + s + "]"))); });

    public static string Describe(List<string> x) => Outcome.Describe(x);

    static string Show(string s) => s;
}
