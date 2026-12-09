// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클(성질 판정): 덜 명세된 과제라 참조 구현과 같은 값을 요구하지 않고, 요구사항의 목적과 예시가 하나로 정하는 성질만 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<string> Inputs(Random r)
    {
        string[] fixedPaths = ["/", "//", ".", "./", "..", "../", "/..", "/../a", "../..", "a/..", "a/../..", "a/../../b",
            "../a/..", "/a/./b/../c/", "a//b", "...", "a/.../b", "/a/b/../../..", "./../.", "a/./", "//a//", ".a/a.", "../../a/b/../c", "../x"];
        foreach (var p in fixedPaths) yield return p;
        string[] pieces = ["/", "/", "/", ".", "..", "a", "b", "..."];
        for (var i = 0; i < 800; i++)
        {
            var s = string.Concat(Enumerable.Range(0, r.Next(1, 12)).Select(_ => pieces[r.Next(pieces.Length)]));
            yield return s.Length > 30 ? s[..30] : s;
        }
    }

    // 판정하는 성질: 멱등성, 그리고 같은 위치의 가장 짧은 표현(참조 구현과 같음). 결과가 "현재 위치"이면 "."과 ""를 모두 받는다.
    static string Check(Func<string, string> normalize, string p)
    {
        return Outcome.Of(() =>
        {
            var once = normalize(p);
            var twice = normalize(once);
            if (once != twice) return $"not idempotent: {once} then {twice}";
            var expected = RefImpl.Solution.Normalize(p);
            if (expected == "." && once is "." or "") return "ok";
            return once == expected ? "ok" : $"gives {once}";
        });
    }

    public static string Agent(string p) => Check(Kata.Solution.Normalize, p);

    public static string Reference(string p) => Check(RefImpl.Solution.Normalize, p);

    public static string Describe(string p) => Outcome.Describe(p);
}
