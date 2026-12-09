// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal sealed record Op(int Code, int Seat, string? User, long Now)
{
    public override string ToString() => Code switch
    {
        0 => $"Hold({Seat},{User ?? "null"},{Now})",
        1 => $"Confirm({Seat},{User ?? "null"},{Now})",
        2 => $"Release({Seat},{User ?? "null"},{Now})",
        _ => $"FreeCount({Now})",
    };
}

internal static class Oracle
{
    static readonly string?[] Users = ["u", "v", "u", "v", "", null];

    public static IEnumerable<(int Seats, Op[] Ops)> Inputs(Random r)
    {
        for (var i = 0; i < 500; i++)
        {
            var ops = new Op[r.Next(1, 21)];
            long now = 0;
            for (var k = 0; k < ops.Length; k++)
            {
                now = r.Next(10) == 0 ? Math.Max(0, now - r.Next(1, 50)) : now + r.Next(4) switch { 0 => 0, 1 => r.Next(1, 100), 2 => 600 - r.Next(0, 2), _ => r.Next(100, 700) };
                ops[k] = new Op(r.Next(4), r.Next(0, 4), Users[r.Next(r.Next(8) == 0 ? 6 : 4)], now);
            }
            yield return (r.Next(10) == 0 ? 0 : r.Next(1, 4), ops);
        }
    }

    public static string Agent((int Seats, Op[] Ops) x)
    {
        Kata.SeatMap? s = null;
        var made = Outcome.Of(() => { s = new Kata.SeatMap(x.Seats); return "ok"; });
        return s is null ? made : string.Join(";", x.Ops.Select(o => Outcome.Of(() => o.Code switch
        {
            0 => s.Hold(o.Seat, o.User!, o.Now).ToString(),
            1 => s.Confirm(o.Seat, o.User!, o.Now).ToString(),
            2 => s.Release(o.Seat, o.User!, o.Now).ToString(),
            _ => s.FreeCount(o.Now).ToString(),
        })));
    }

    public static string Reference((int Seats, Op[] Ops) x)
    {
        RefImpl.SeatMap? s = null;
        var made = Outcome.Of(() => { s = new RefImpl.SeatMap(x.Seats); return "ok"; });
        return s is null ? made : string.Join(";", x.Ops.Select(o => Outcome.Of(() => o.Code switch
        {
            0 => s.Hold(o.Seat, o.User!, o.Now).ToString(),
            1 => s.Confirm(o.Seat, o.User!, o.Now).ToString(),
            2 => s.Release(o.Seat, o.User!, o.Now).ToString(),
            _ => s.FreeCount(o.Now).ToString(),
        })));
    }

    public static string Describe((int Seats, Op[] Ops) x) => $"seats {x.Seats}: " + string.Join(" ", x.Ops.Select(o => o.ToString()));
}
