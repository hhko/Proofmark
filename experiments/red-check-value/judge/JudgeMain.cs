// proofmark-canary-7f3c9e21-red-check-value
// 숨은 판정 장비의 공통부. 하니스가 OS 임시 폴더에서 에이전트 구현, 참조 구현(RefImpl), 과제의 Oracle.cs와 함께 컴파일한다.
// 판정: 결정적 입력(고정 격자 + seed로 만든 무작위 입력)마다 결과나 예외 타입이 참조 구현과 같아야 한다.
using System.Collections;

namespace Judge;

internal static class Outcome
{
    public static string Of(Func<string> f)
    {
        try { return f(); }
        catch (Exception e) { return "throws " + e.GetType().Name; }
    }

    public static string Describe<T>(T x) => x switch
    {
        null => "null",
        string s => "\"" + s.Replace("\t", "\\t").Replace("\n", "\\n") + "\"",
        IEnumerable e => "[" + string.Join(", ", e.Cast<object?>().Select(o => o is null ? "null" : Describe(o))) + "]",
        _ => x.ToString() ?? "",
    };
}

internal static class Program
{
    static int Main(string[] args)
    {
        var random = new Random(int.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture));
        var total = 0;
        var failures = 0;
        List<string> shown = [];
        foreach (var x in Oracle.Inputs(random))
        {
            total++;
            var agent = Oracle.Agent(x);
            var reference = Oracle.Reference(x);
            if (agent == reference) continue;
            failures++;
            if (shown.Count < 3) shown.Add($"{Oracle.Describe(x)}: agent {agent}, reference {reference}");
        }
        Console.WriteLine($"judge: inputs={total} violations={failures}");
        foreach (var s in shown) Console.WriteLine("  " + s);
        return failures == 0 ? 0 : 1;
    }
}
