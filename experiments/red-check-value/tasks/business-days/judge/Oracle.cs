// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    static readonly DateOnly Origin = new(2026, 1, 1);

    public static IEnumerable<(int S, int E, int[]? H)> Inputs(Random r)
    {
        yield return (3, 9, null);
        yield return (5, 5, []);
        yield return (9, 3, [4, 5]);
        for (var i = 0; i < 400; i++)
        {
            var s = r.Next(0, 60);
            var e = s + r.Next(-20, 40);
            var h = new int[r.Next(0, 7)];
            for (var k = 0; k < h.Length; k++) h[k] = Math.Min(s, e) + r.Next(-2, Math.Abs(e - s) + 3);
            if (h.Length > 1 && r.Next(3) == 0) h[1] = h[0];
            yield return (s, e, h);
        }
    }

    static IReadOnlyCollection<DateOnly>? Days(int[]? h) => h?.Select(Origin.AddDays).ToList();

    public static string Agent((int S, int E, int[]? H) x) => Outcome.Of(() => Kata.Solution.Count(Origin.AddDays(x.S), Origin.AddDays(x.E), Days(x.H)!).ToString());

    public static string Reference((int S, int E, int[]? H) x) => Outcome.Of(() => RefImpl.Solution.Count(Origin.AddDays(x.S), Origin.AddDays(x.E), Days(x.H)!).ToString());

    public static string Describe((int S, int E, int[]? H) x) => $"{Origin.AddDays(x.S):yyyy-MM-dd} -> {Origin.AddDays(x.E):yyyy-MM-dd}, holidays {(x.H is null ? "null" : string.Join(" ", x.H.Select(d => Origin.AddDays(d).ToString("MM-dd"))))}";
}
