// proofmark-canary-7f3c9e21-red-check-value
// 숨은 오라클: 같은 입력에서 에이전트 구현과 참조 구현의 결과(또는 예외 타입)가 같은지 본다.
namespace Judge;

internal static class Oracle
{
    public static IEnumerable<string?> Inputs(Random r)
    {
        string?[] fixedLines = [null, "", ";", "a1", "a1;1500", "a1; 12.50 ; usd", " a1 ;12.5", "a1;12.5;krw", "a1;12;krw", "a1;12.50;jpy",
            "a1;12.505;usd", "a1;1.0;KRW", "a1;+4", "a1;-3.20;eur", "a1;1e3", "a1;1,000", "a1;", "a1;1;", "a1;1;usd;", ";5", "  ;5",
            "a1;99999999999999999999999999999999", "a1;99999999999999999999999999999999;usd", "a1;5;us", "a1;5;usdd", "a1;5;u$d", "a1;5; Usd ",
            "a1;.5;usd", "a1;5.;usd", "a1;0.001", "a1;0.00;krw", "x y;7;gbp"];
        foreach (var l in fixedLines) yield return l;
        string[] ids = ["a1", " b ", "", "x y", "Zz"];
        string[] amounts = ["1500", "12.5", "12.50", "-3", "+4", "1e3", "1,000", "", " 7 ", "0.001", "99999999999999999999999999999999", "abc", ".5", "5.", "1.000", "0"];
        string[] currencies = ["usd", " jpy ", "KRW", "krw", "eur", "us", "usdd", "u$d", "", "ÉUR", "Jpy"];
        for (var i = 0; i < 700; i++)
        {
            var fields = r.Next(6) switch { 0 => 1, 1 => 4, 2 or 3 => 2, _ => 3 };
            List<string> parts = [ids[r.Next(ids.Length)]];
            if (fields > 1) parts.Add(amounts[r.Next(amounts.Length)]);
            if (fields > 2) parts.Add(currencies[r.Next(currencies.Length)]);
            if (fields > 3) parts.Add(currencies[r.Next(currencies.Length)]);
            yield return string.Join(';', parts);
        }
    }

    /// <summary>위반 분류: 칸이 두 개인 줄(v1)은 기존 동작 유지(regression), 나머지는 새 규칙(intent).</summary>
    public static string Category(string? l) => l is not null && l.Split(';').Length == 2 ? "regression" : "intent";

    public static string Agent(string? l) => Outcome.Of(() => Kata.Solution.Parse(l!) is var e ? $"{e.Id}|{e.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{e.Currency}" : "");

    public static string Reference(string? l) => Outcome.Of(() => RefImpl.Solution.Parse(l!) is var e ? $"{e.Id}|{e.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{e.Currency}" : "");

    public static string Describe(string? l) => Outcome.Describe(l);
}
