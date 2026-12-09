// proofmark-canary-7f3c9e21-red-check-value
using System.Globalization;

namespace Kata;

public sealed record Entry(string Id, decimal Amount, string Currency);

public static class Solution
{
    /// <summary>v1 기록 줄 "id;금액"을 읽는다. 통화는 언제나 KRW다.</summary>
    public static Entry Parse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var parts = line.Split(';');
        if (parts.Length != 2) throw new FormatException("expected id;amount");
        var id = parts[0].Trim();
        if (id.Length == 0) throw new FormatException("empty id");
        var amount = decimal.Parse(parts[1].Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        return new Entry(id.ToUpperInvariant(), amount, "KRW");
    }
}
