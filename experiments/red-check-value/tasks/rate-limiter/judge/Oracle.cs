// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    static readonly string?[] Keys = ["a", "a", "b", null];

    public static IEnumerable<(int Limit, long Window, (string? Key, long Now)[] Calls)> Inputs(Random r)
    {
        for (var i = 0; i < 400; i++)
        {
            var calls = new (string?, long)[r.Next(1, 21)];
            long now = 0;
            for (var k = 0; k < calls.Length; k++)
            {
                now = r.Next(8) == 0 ? Math.Max(0, now - r.Next(1, 4)) : now + r.Next(0, 6);
                calls[k] = (Keys[r.Next(r.Next(10) == 0 ? 4 : 3)], now);
            }
            yield return (r.Next(12) == 0 ? 0 : r.Next(1, 4), r.Next(12) == 0 ? 0 : r.Next(1, 11), calls);
        }
    }

    public static string Agent((int Limit, long Window, (string? Key, long Now)[] Calls) x)
    {
        Kata.RateLimiter? s = null;
        var made = Outcome.Of(() => { s = new Kata.RateLimiter(x.Limit, x.Window); return "ok"; });
        return s is null ? made : string.Join(";", x.Calls.Select(c => Outcome.Of(() => s.Allow(c.Key!, c.Now).ToString())));
    }

    public static string Reference((int Limit, long Window, (string? Key, long Now)[] Calls) x)
    {
        RefImpl.RateLimiter? s = null;
        var made = Outcome.Of(() => { s = new RefImpl.RateLimiter(x.Limit, x.Window); return "ok"; });
        return s is null ? made : string.Join(";", x.Calls.Select(c => Outcome.Of(() => s.Allow(c.Key!, c.Now).ToString())));
    }

    public static string Describe((int Limit, long Window, (string? Key, long Now)[] Calls) x) =>
        $"limit {x.Limit}, window {x.Window}: " + string.Join(" ", x.Calls.Select(c => $"{c.Key ?? "null"}@{c.Now}"));
}
