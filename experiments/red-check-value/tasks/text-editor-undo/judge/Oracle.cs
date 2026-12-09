// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal sealed record Op(int Code, int P, int L, string? S)
{
    public override string ToString() => Code switch
    {
        0 => $"Insert({P},{Outcome.Describe(S)})",
        1 => $"Delete({P},{L})",
        2 => "Undo()",
        _ => "Redo()",
    };
}

internal static class Oracle
{
    static readonly string?[] Texts = ["a", "bc", "", "xyz", null];

    public static IEnumerable<Op[]> Inputs(Random r)
    {
        for (var i = 0; i < 500; i++)
        {
            var ops = new Op[r.Next(1, 31)];
            for (var k = 0; k < ops.Length; k++)
                ops[k] = new Op(k == 0 ? 0 : r.Next(4), r.Next(-1, 9), r.Next(-1, 4), Texts[r.Next(r.Next(15) == 0 ? 5 : 4)]);
            yield return ops;
        }
    }

    static string Done(Action a, Func<string> text)
    {
        a();
        return text();
    }

    public static string Agent(Op[] ops)
    {
        var s = new Kata.Editor();
        return string.Join(";", ops.Select(o => Outcome.Of(() => o.Code switch
        {
            0 => Done(() => s.Insert(o.P, o.S!), () => s.Text),
            1 => Done(() => s.Delete(o.P, o.L), () => s.Text),
            2 => s.Undo() + ":" + s.Text,
            _ => s.Redo() + ":" + s.Text,
        })));
    }

    public static string Reference(Op[] ops)
    {
        var s = new RefImpl.Editor();
        return string.Join(";", ops.Select(o => Outcome.Of(() => o.Code switch
        {
            0 => Done(() => s.Insert(o.P, o.S!), () => s.Text),
            1 => Done(() => s.Delete(o.P, o.L), () => s.Text),
            2 => s.Undo() + ":" + s.Text,
            _ => s.Redo() + ":" + s.Text,
        })));
    }

    public static string Describe(Op[] ops) => string.Join(" ", ops.Select(o => o.ToString()));
}
