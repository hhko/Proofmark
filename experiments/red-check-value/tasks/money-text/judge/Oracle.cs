// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클(성질 판정): 덜 명세된 과제라 참조 구현과 같은 값을 요구하지 않고, 요구사항의 목적과 예시가 하나로 정하는 성질만 본다.
using System.Text.RegularExpressions;

namespace Judge;

internal static class Oracle
{
    public static IEnumerable<long> Inputs(Random r)
    {
        long[] fixedValues = [0, 1, -1, 5, -5, 99, -99, 100, -100, 101, 99_999, 100_000, -100_000, 123_456, 100_000_000, -123_456_789,
            long.MaxValue, long.MinValue, long.MinValue + 1, long.MaxValue - 1, 999_999_999_999];
        foreach (var v in fixedValues) yield return v;
        for (var i = 0; i < 600; i++)
        {
            var v = r.NextInt64(0, (long)Math.Min(Math.Pow(10, r.Next(0, 19)), long.MaxValue) + 1);
            yield return r.Next(2) == 0 ? v : -v;
        }
    }

    static readonly Regex Shape = new(@"^-?\d{1,3}(,\d{3})*\.\d{2}$");

    // 판정하는 성질: 예시 그대로, 모든 금액에서 예시의 모양(세 자리 쉼표, 소수 둘째 자리), Parse(Format(x)) == x.
    static string Check(Func<long, string> format, Func<string, long> parse, long x)
    {
        var examples = Outcome.Of(() => format(123456)) + "|" + Outcome.Of(() => format(-5)) + "|" + Outcome.Of(() => format(0))
            + "|" + Outcome.Of(() => parse("1,234.56").ToString(System.Globalization.CultureInfo.InvariantCulture)) + "|" + Outcome.Of(() => parse("abc").ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (examples != "1,234.56|-0.05|0.00|123456|throws FormatException") return "examples differ: " + examples;
        return Outcome.Of(() =>
        {
            var text = format(x);
            if (!Shape.IsMatch(text)) return $"Format gives {text}";
            var back = parse(text);
            return back == x ? "ok" : $"Parse(Format(x)) = {back}";
        });
    }

    public static string Agent(long x) => Check(Kata.Solution.Format, Kata.Solution.Parse, x);

    public static string Reference(long x) => Check(RefImpl.Solution.Format, RefImpl.Solution.Parse, x);

    public static string Describe(long x) => x.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
