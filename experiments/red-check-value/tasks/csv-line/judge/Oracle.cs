// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    static readonly string[] Pieces = ["a", "bc", " ", ",", "\"", "\"\"", "\"x,y\"", "\"q\"\"r\"", " \"s\"", "\"t\"u", ",,"];

    public static IEnumerable<string?> Inputs(Random r)
    {
        yield return null;
        yield return "";
        yield return ",";
        yield return "\"\"";
        yield return "\"\"\"\"";
        yield return "a,\"";
        for (var i = 0; i < 600; i++)
            yield return string.Concat(Enumerable.Range(0, r.Next(1, 7)).Select(_ => Pieces[r.Next(Pieces.Length)]));
    }

    public static string Agent(string? x) => Outcome.Of(() => Outcome.Describe(Kata.Solution.Parse(x!)));

    public static string Reference(string? x) => Outcome.Of(() => Outcome.Describe(RefImpl.Solution.Parse(x!)));

    public static string Describe(string? x) => Outcome.Describe(x);
}
