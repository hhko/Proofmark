// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    const string Pool = "aAbBzZ09!@_~ .-éＡ７\t";

    public static IEnumerable<(string? P, string? U)> Inputs(Random r)
    {
        yield return (null, "kim");
        yield return ("Abcdefgh12!x", null);
        yield return ("", "");
        yield return (new string('a', 12), "ab");
        yield return ("Abcdefgh12!" + new string('x', 53), "kim");
        yield return ("Abcdefgh12!" + new string('x', 54), "kim");
        for (var i = 0; i < 500; i++)
        {
            var len = r.Next(0, 3) == 0 ? r.Next(10, 15) : r.Next(0, 70);
            var chars = new char[len];
            for (var k = 0; k < len; k++) chars[k] = k > 1 && r.Next(8) == 0 ? chars[k - 1] : Pool[r.Next(Pool.Length)];
            var p = new string(chars);
            var u = r.Next(4) switch
            {
                0 => "",
                1 => p.Length >= 4 ? (r.Next(2) == 0 ? " " : "") + p.Substring(r.Next(p.Length - 3), 3).ToUpperInvariant() : "kim",
                2 => "ab",
                _ => string.Concat(Enumerable.Range(0, r.Next(0, 7)).Select(_ => Pool[r.Next(Pool.Length)])),
            };
            yield return (p, u);
        }
    }

    public static string Agent((string? P, string? U) x) => Outcome.Of(() => string.Join(",", Kata.Solution.Violations(x.P!, x.U!)));

    public static string Reference((string? P, string? U) x) => Outcome.Of(() => string.Join(",", RefImpl.Solution.Violations(x.P!, x.U!)));

    public static string Describe((string? P, string? U) x) => Outcome.Describe(x.P) + " / " + Outcome.Describe(x.U);
}
