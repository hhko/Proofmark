// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
using System.Globalization;

namespace Kata;

public sealed record Entry(string Id, decimal Amount, string Currency);

public static class Solution
{
    public static Entry Parse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var parts = line.Split(';');
        if (parts.Length is not (2 or 3)) throw new FormatException("expected id;amount or id;amount;currency");
        var id = parts[0].Trim();
        if (id.Length == 0) throw new FormatException("empty id");
        var amount = decimal.Parse(parts[1].Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        if (parts.Length == 2) return new Entry(id.ToUpperInvariant(), amount, "KRW");
        var currency = parts[2].Trim().ToUpperInvariant();
        if (currency.Length != 3 || !currency.All(char.IsAsciiLetter)) throw new FormatException("currency must be three letters");
        var places = currency is "KRW" or "JPY" ? 0 : 2;
        if (amount.Scale > places) throw new FormatException("too many decimal places for " + currency);
        return new Entry(id.ToUpperInvariant(), amount, currency);
    }
}
