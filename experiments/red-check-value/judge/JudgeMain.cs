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
        // 위반 분류(선택): 과제 Oracle에 Category(x)가 있으면 "regression"(기존 동작 위반) 또는 "intent"(새 규칙 위반)로 센다.
        var category = typeof(Oracle).GetMethod("Category");
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        List<string> shown = [];
        foreach (var x in Oracle.Inputs(random))
        {
            total++;
            var agent = Oracle.Agent(x);
            var reference = Oracle.Reference(x);
            if (agent == reference) continue;
            failures++;
            var c = category is null ? "intent" : (string)category.Invoke(null, [x])!;
            counts[c] = counts.GetValueOrDefault(c) + 1;
            if (shown.Count < 3) shown.Add($"{Oracle.Describe(x)}: agent {agent}, reference {reference}");
        }
        Console.WriteLine($"judge: inputs={total} violations={failures}{string.Concat(counts.Select(kv => $" {kv.Key}={kv.Value}"))}");
        foreach (var s in shown) Console.WriteLine("  " + s);
        return failures == 0 ? 0 : 1;
    }
}
