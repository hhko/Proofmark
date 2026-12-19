using System.Globalization;
using System.Text;

namespace Proofmark.Benchmarks.Determinism;

/// <summary>
/// 실패에서 비교할 값을 읽는다. 엔진은 선택 기록을 공개하지 않으므로, 재현 토큰(형식 버전 1, 엔진의 ReplayTokens 주석)에서 실패한 사례의
/// 선택 기록을 직접 읽고, 실패 메시지에서 반례 줄을 읽는다. 토큰 형식이 바뀌면 이 장비도 고친다.
/// </summary>
public static class Tokens
{
    const string Prefix = "pm1.";
    const string Alphabet = "abcdefghijklmnopqrstuvwxyz234567";
    const int OwnerBytes = 4;
    const int SeedBytes = 8;
    const int CheckBytes = 4;

    /// <summary>토큰의 선택 기록: 갈래마다 "lane 번호: 값 값 ...". 읽지 못하면 그렇다고 쓴다.</summary>
    public static string Choices(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (!token.StartsWith(Prefix, StringComparison.Ordinal)) return "unreadable";
        var bytes = Base32(token[Prefix.Length..]);
        var body = bytes.AsSpan(0, Math.Max(0, bytes.Length - CheckBytes));
        var position = OwnerBytes + SeedBytes;
        if (body.Length < position || !TryVarint(body, ref position, out var lanes)) return "unreadable";
        var text = new StringBuilder();
        for (var i = 0UL; i < lanes; i++)
        {
            if (!TryVarint(body, ref position, out var lane) || !TryVarint(body, ref position, out var count)) return "unreadable";
            if (i > 0) text.Append("; ");
            text.Append(CultureInfo.InvariantCulture, $"lane {lane}:");
            for (var j = 0UL; j < count; j++)
            {
                if (!TryVarint(body, ref position, out var value)) return "unreadable";
                text.Append(CultureInfo.InvariantCulture, $" {value}");
            }
        }

        return text.ToString();
    }

    /// <summary>실패 메시지의 반례 줄(엔진이 쓴 글자 그대로). 아무것도 뽑지 않았으면 빈 목록.</summary>
    public static IReadOnlyList<string> Counterexample(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var lines = message.Split('\n');
        var start = Array.IndexOf(lines, "Counterexample:");
        if (start < 0) return [];
        return [.. lines.Skip(start + 1).TakeWhile(l => l.StartsWith("  ", StringComparison.Ordinal)).Select(l => l[2..])];
    }

    static byte[] Base32(string text)
    {
        List<byte> decoded = [];
        var buffer = 0;
        var bits = 0;
        foreach (var c in text)
        {
            var value = Alphabet.IndexOf(c, StringComparison.Ordinal);
            if (value < 0) return [];
            buffer = ((buffer << 5) | value) & 0xFFFF;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                decoded.Add((byte)(buffer >> bits));
            }
        }

        return [.. decoded];
    }

    static bool TryVarint(ReadOnlySpan<byte> bytes, ref int position, out ulong value)
    {
        value = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            if (position >= bytes.Length) return false;
            var b = bytes[position++];
            value |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return true;
        }

        return false;
    }
}
