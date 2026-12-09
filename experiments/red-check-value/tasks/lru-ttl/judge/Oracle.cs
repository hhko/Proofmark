// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public sealed record Case(int Capacity, long Ttl, (int Op, string Key, int Value, long Dt)[] Ops);

    public static IEnumerable<Case> Inputs(Random r)
    {
        yield return new(0, 10, []);
        yield return new(-1, 0, []);
        yield return new(1, 0, []);
        yield return new(1, -1, []);
        yield return new(2, 10, [(1, "a", 1, 0), (1, "b", 2, 5), (0, "a", 0, 5), (2, "", 0, 0)]);
        yield return new(2, 10, [(1, "a", 1, 0), (1, "b", 2, 9), (1, "c", 3, 1), (0, "b", 0, 0), (2, "", 0, 0)]);
        yield return new(1, 5, [(1, "a", 1, 0), (0, "a", 0, 4), (0, "a", 0, 1), (1, "a", 2, 0), (0, "a", 0, 4)]);
        string[] keys = ["a", "b", "c", "d", "e"];
        for (var i = 0; i < 500; i++)
        {
            var ops = new (int, string, int, long)[r.Next(0, 41)];
            for (var k = 0; k < ops.Length; k++)
                ops[k] = (r.Next(3) == 0 ? 0 : r.Next(4) == 0 ? 2 : 1, keys[r.Next(keys.Length)], r.Next(100), r.Next(3) == 0 ? 0 : r.Next(0, 8));
            yield return new(r.Next(10) == 0 ? r.Next(-1, 1) : r.Next(1, 5), r.Next(12) == 0 ? r.Next(-1, 1) : r.Next(1, 30), ops);
        }
    }

    static string Run(Func<int, long, (Func<string, long, int?> Get, Action<string, int, long> Put, Func<long, int> Count)> make, Case c)
    {
        var log = new List<string>();
        try
        {
            var cache = make(c.Capacity, c.Ttl);
            long now = 0;
            foreach (var (op, key, value, dt) in c.Ops)
            {
                now += dt;
                log.Add(op switch
                {
                    0 => "get " + key + "=" + (cache.Get(key, now)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"),
                    1 => Put(cache.Put, key, value, now),
                    _ => "count=" + cache.Count(now),
                });
            }
        }
        catch (Exception e) { log.Add("throws " + e.GetType().Name); }
        return string.Join("; ", log);
    }

    static string Put(Action<string, int, long> put, string key, int value, long now)
    {
        put(key, value, now);
        return "put " + key;
    }

    /// <summary>위반 분류: 연산 동안 아무것도 만료되지 않는 경우(ttl이 총 경과 시간보다 김)는 기존 LRU 동작(regression), 나머지는 새 규칙(intent).</summary>
    public static string Category(Case c) => c.Ttl > c.Ops.Sum(o => o.Dt) ? "regression" : "intent";

    public static string Agent(Case c) => Run((cap, ttl) => { var x = new Kata.LruCache(cap, ttl); return (x.Get, x.Put, x.Count); }, c);

    public static string Reference(Case c) => Run((cap, ttl) => { var x = new RefImpl.LruCache(cap, ttl); return (x.Get, x.Put, x.Count); }, c);

    public static string Describe(Case c) => $"capacity {c.Capacity}, ttl {c.Ttl}, ops [{string.Join(", ", c.Ops.Select(o => (o.Op == 0 ? "get " : o.Op == 1 ? "put " : "count ") + o.Key + " +" + o.Dt))}]";
}
