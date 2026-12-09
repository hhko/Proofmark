// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
using System.Globalization;
using System.Text;

namespace Kata;

public static class Solution
{
    public static string Format(long cents)
    {
        var abs = cents < 0 ? (ulong)(-(cents + 1)) + 1UL : (ulong)cents;
        var whole = (abs / 100).ToString(CultureInfo.InvariantCulture);
        var sb = new StringBuilder();
        if (cents < 0) sb.Append('-');
        for (var i = 0; i < whole.Length; i++)
        {
            if (i > 0 && (whole.Length - i) % 3 == 0) sb.Append(',');
            sb.Append(whole[i]);
        }
        return sb.Append('.').Append((abs % 100).ToString("00", CultureInfo.InvariantCulture)).ToString();
    }

    public static long Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var negative = text.StartsWith('-');
        var body = negative ? text[1..] : text;
        if (body.Length < 4 || body[^3] != '.') throw new FormatException("not a formatted amount");
        var digits = body[..^3].Replace(",", "", StringComparison.Ordinal) + body[^2..];
        if (digits.Length == 0 || !digits.All(char.IsAsciiDigit)) throw new FormatException("not a formatted amount");
        if (!decimal.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var abs)) throw new FormatException("amount out of range");
        var value = negative ? -abs : abs;
        if (value < long.MinValue || value > long.MaxValue) throw new FormatException("amount out of range");
        var result = (long)value;
        if (Format(result) != text) throw new FormatException("not in canonical form");
        return result;
    }
}
