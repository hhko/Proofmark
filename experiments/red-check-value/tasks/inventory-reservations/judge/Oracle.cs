// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal sealed record Op(int Code, string Sku, string Order, int Qty)
{
    public override string ToString() => Code switch
    {
        0 => $"AddStock({Sku},{Qty})",
        1 => $"Reserve({Order},{Sku},{Qty})",
        2 => $"Release({Order})",
        3 => $"Commit({Order})",
        4 => $"Available({Sku})",
        _ => $"OnHand({Sku})",
    };
}

internal static class Oracle
{
    static readonly string[] Skus = ["A", "B"];
    static readonly string[] Orders = ["o1", "o2", "o3"];

    public static IEnumerable<Op[]> Inputs(Random r)
    {
        for (var i = 0; i < 400; i++)
        {
            var ops = new Op[r.Next(1, 25)];
            for (var k = 0; k < ops.Length; k++)
                ops[k] = new Op(k == 0 ? 0 : r.Next(6), Skus[r.Next(2)], Orders[r.Next(3)], r.Next(-1, 6));
            yield return ops;
        }
    }

    static string Done(Action a)
    {
        a();
        return "ok";
    }

    public static string Agent(Op[] ops)
    {
        var s = new Kata.Inventory();
        return string.Join(";", ops.Select(o => Outcome.Of(() => o.Code switch
        {
            0 => Done(() => s.AddStock(o.Sku, o.Qty)),
            1 => s.Reserve(o.Order, o.Sku, o.Qty).ToString(),
            2 => s.Release(o.Order).ToString(),
            3 => Done(() => s.Commit(o.Order)),
            4 => s.Available(o.Sku).ToString(),
            _ => s.OnHand(o.Sku).ToString(),
        })));
    }

    public static string Reference(Op[] ops)
    {
        var s = new RefImpl.Inventory();
        return string.Join(";", ops.Select(o => Outcome.Of(() => o.Code switch
        {
            0 => Done(() => s.AddStock(o.Sku, o.Qty)),
            1 => s.Reserve(o.Order, o.Sku, o.Qty).ToString(),
            2 => s.Release(o.Order).ToString(),
            3 => Done(() => s.Commit(o.Order)),
            4 => s.Available(o.Sku).ToString(),
            _ => s.OnHand(o.Sku).ToString(),
        })));
    }

    public static string Describe(Op[] ops) => string.Join(" ", ops.Select(o => o.ToString()));
}
