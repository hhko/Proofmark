// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<string> Inputs(Random r)
    {
        yield return null!;
        const string alphabet = "aB zZ\t\nQ1 .";
        for (var i = 0; i < 4000; i++)
        {
            var n = r.Next(0, 21);
            var cs = new char[n];
            for (var k = 0; k < n; k++) cs[k] = alphabet[r.Next(alphabet.Length)];
            yield return new string(cs);
        }
    }

    public static string Agent(string x) => Outcome.Of(() => { var v = Kata.Solution.Normalize(x); return Show("[" + v + "]"); });

    public static string Reference(string x) => Outcome.Of(() => { var v = RefImpl.Solution.Normalize(x); return Show("[" + v + "]"); });

    public static string Describe(string x) => Outcome.Describe(x);

    static string Show(string s) => s;
}
