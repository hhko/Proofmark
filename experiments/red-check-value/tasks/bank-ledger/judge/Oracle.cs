// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal sealed record Op(int Code, string A, string B, long N)
{
    public override string ToString() => Code switch
    {
        0 => $"Open({A},{N})",
        1 => $"Deposit({A},{N})",
        2 => $"Withdraw({A},{N})",
        3 => $"Transfer({A},{B},{N})",
        4 => $"Close({A})",
        _ => $"Balance({A})",
    };
}

internal static class Oracle
{
    static readonly string[] Ids = ["a", "b", "c"];
    static readonly long[] Amounts = [-1, 0, 1, 2, 3, 5, 10, 20, 50];

    public static IEnumerable<Op[]> Inputs(Random r)
    {
        for (var i = 0; i < 400; i++)
        {
            var ops = new Op[r.Next(1, 25)];
            for (var k = 0; k < ops.Length; k++)
                ops[k] = new Op(k < 2 ? 0 : r.Next(6), Ids[r.Next(k < 2 ? 2 : 3)], Ids[r.Next(3)], Amounts[r.Next(Amounts.Length)]);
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
        var s = new Kata.Ledger();
        return string.Join(";", ops.Select(o => Outcome.Of(() => o.Code switch
        {
            0 => Done(() => s.Open(o.A, o.N)),
            1 => Done(() => s.Deposit(o.A, o.N)),
            2 => s.Withdraw(o.A, o.N).ToString(),
            3 => s.Transfer(o.A, o.B, o.N).ToString(),
            4 => Done(() => s.Close(o.A)),
            _ => s.Balance(o.A).ToString(),
        })));
    }

    public static string Reference(Op[] ops)
    {
        var s = new RefImpl.Ledger();
        return string.Join(";", ops.Select(o => Outcome.Of(() => o.Code switch
        {
            0 => Done(() => s.Open(o.A, o.N)),
            1 => Done(() => s.Deposit(o.A, o.N)),
            2 => s.Withdraw(o.A, o.N).ToString(),
            3 => s.Transfer(o.A, o.B, o.N).ToString(),
            4 => Done(() => s.Close(o.A)),
            _ => s.Balance(o.A).ToString(),
        })));
    }

    public static string Describe(Op[] ops) => string.Join(" ", ops.Select(o => o.ToString()));
}
