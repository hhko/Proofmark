using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Proofmark.Choices;

namespace Proofmark;

/// <summary>
/// 해석한 재현 토큰: 주인 property의 확인값, 실행 seed, 실패한 사례의 선택 기록(갈래마다 값).
/// 선택의 상한은 담지 않는다. 재생은 값만 쓰고, 값이 지금의 상한을 넘으면 기록이 맞지 않는 것이다(<see cref="Fits"/>).
/// </summary>
internal sealed class ReplayToken(uint owner, ulong seed, IReadOnlyList<(int Lane, ulong[] Values)> lanes)
{
    /// <summary>토큰을 만든 실행의 seed. 기록이 맞지 않으면 이 seed로 다시 찾는다.</summary>
    public ulong Seed { get; } = seed;

    /// <summary>재생할 선택 기록.</summary>
    public ChoiceRecord Record => new(Lanes.ToDictionary(l => l.Lane, l => (IReadOnlyList<Choice>)[.. l.Values.Select(v => new Choice(v, ulong.MaxValue))]));

    internal uint Owner { get; } = owner;

    internal IReadOnlyList<(int Lane, ulong[] Values)> Lanes { get; } = lanes;

    public bool BelongsTo(string propertyId) => Owner == ReplayTokens.OwnerOf(propertyId);

    /// <summary>재생한 사례가 기록을 그대로 썼는가: 갈래마다 같은 수의 선택을 같은 값으로. 모자라거나 남거나 상한에 잘렸으면 아니다.</summary>
    public bool Fits(ChoiceRecord used) => ReplayTokens.SameValues(ReplayTokens.LanesOf(used), Lanes);
}

/// <summary>
/// 재현 토큰의 형식(버전 1). 토큰은 <c>pm1.</c> 뒤에 바이트열을 소문자 base32(RFC 4648 알파벳, 채움 없음)로 쓴 한 줄이다.
/// 영문 소문자, 숫자 2~7, 점만 쓰므로 셸, 환경 변수, C# 문자열에 그대로 들어가고 하이픈이나 점으로 끝나지 않는다.
/// 바이트열: 주인 확인값(4바이트), seed(8바이트, 리틀 엔디언), 갈래 수(varint), 갈래마다 번호·선택 수·값(varint), 무결성 검사(4바이트).
/// 검사값은 버전 문자열과 앞의 바이트를 SHA-256으로 해시한 앞 4바이트다. 읽을 때는 다시 써서 글자가 같은지도 본다.
/// 그래서 잘린 토큰, 글자 하나가 틀린 토큰, 버려지는 꼬리 비트만 다른 토큰은 다른 기록으로 읽히지 않고 거부된다.
/// 확인값과 검사값의 길이(4바이트)는 근거 없는 가설이다. 토큰 길이와 오인 확률을 함께 잴 때 다시 본다.
/// </summary>
internal static class ReplayTokens
{
    /// <summary>실행 전체에 재현 토큰을 주는 환경 변수.</summary>
    public const string Variable = "PROOFMARK_REPLAY";

    const string Version = "1";
    const string Prefix = "pm" + Version + ".";
    const string Alphabet = "abcdefghijklmnopqrstuvwxyz234567";
    const int OwnerBytes = 4;
    const int SeedBytes = 8;
    const int CheckBytes = 4;

    public static string Encode(string propertyId, ulong seed, ChoiceRecord record) => Encode(OwnerOf(propertyId), seed, LanesOf(record));

    /// <summary>property ID와 재현 토큰에서 계산한 실패 서명: 16자리 소문자 16진수.</summary>
    public static string Signature(string propertyId, string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("proofmark-signature\n" + propertyId + "\n" + token)).AsSpan(0, 8));

    internal static uint OwnerOf(string propertyId) =>
        BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes("proofmark-token-owner\n" + propertyId)));

    /// <summary>선택이 있는 갈래, 번호 순.</summary>
    internal static List<(int Lane, ulong[] Values)> LanesOf(ChoiceRecord record) =>
        [.. record.Lanes.Select(lane => (lane, record.Lane(lane).Select(c => c.Value).ToArray())).Where(l => l.Item2.Length > 0)];

    /// <summary>두 사례가 쓴 선택이 같은가: 갈래마다 같은 수의 선택이 같은 값이다. 상한은 보지 않는다.</summary>
    internal static bool SameValues(ChoiceRecord a, ChoiceRecord b) => SameValues(LanesOf(a), LanesOf(b));

    internal static bool SameValues(IReadOnlyList<(int Lane, ulong[] Values)> a, IReadOnlyList<(int Lane, ulong[] Values)> b) =>
        a.Count == b.Count && a.Zip(b).All(pair => pair.First.Lane == pair.Second.Lane && pair.First.Values.AsSpan().SequenceEqual(pair.Second.Values));

    static string Encode(uint owner, ulong seed, IReadOnlyList<(int Lane, ulong[] Values)> lanes)
    {
        List<byte> bytes = [];
        Span<byte> fixedPart = stackalloc byte[SeedBytes];
        BinaryPrimitives.WriteUInt32BigEndian(fixedPart, owner);
        bytes.AddRange(fixedPart[..OwnerBytes]);
        BinaryPrimitives.WriteUInt64LittleEndian(fixedPart, seed);
        bytes.AddRange(fixedPart);
        WriteVarint(bytes, (ulong)lanes.Count);
        foreach (var (lane, values) in lanes)
        {
            WriteVarint(bytes, (ulong)lane);
            WriteVarint(bytes, (ulong)values.Length);
            foreach (var value in values) WriteVarint(bytes, value);
        }

        bytes.AddRange(Check([.. bytes]));
        return Prefix + Base32([.. bytes]);
    }

    /// <summary>
    /// 토큰을 읽는다. 앞뒤 공백은 무시한다. 읽지 못하면 이유를 돌려준다. 다른 형식 버전이면 그 버전을 알린다.
    /// </summary>
    public static bool TryParse(string text, [NotNullWhen(true)] out ReplayToken? token, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(text);
        token = null;
        var trimmed = text.Trim();
        var dot = trimmed.IndexOf('.', StringComparison.Ordinal);
        var head = dot < 0 ? trimmed : trimmed[..dot];
        if (head != "pm" + Version)
        {
            problem = head.Length > 2 && head.StartsWith("pm", StringComparison.Ordinal) && head[2..].All(char.IsAsciiDigit)
                ? string.Create(CultureInfo.InvariantCulture, $"it uses token format version {head[2..]}, but this Proofmark reads version {Version} only")
                : "it is not a Proofmark replay token (it must start with " + Prefix + ")";
            return false;
        }

        if (dot < 0 || !TryDecodeBase32(trimmed[(dot + 1)..], out var bytes) || !TryRead(bytes, out token) || Encode(token.Owner, token.Seed, token.Lanes) != trimmed)
        {
            token = null;
            problem = "it is damaged or incomplete (copy the whole token from the failure message)";
            return false;
        }

        problem = null;
        return true;
    }

    static bool TryRead(byte[] bytes, [NotNullWhen(true)] out ReplayToken? token)
    {
        token = null;
        if (bytes.Length < OwnerBytes + SeedBytes + 1 + CheckBytes) return false;
        var body = bytes.AsSpan(0, bytes.Length - CheckBytes);
        if (!Check(body).AsSpan().SequenceEqual(bytes.AsSpan(body.Length))) return false;

        var owner = BinaryPrimitives.ReadUInt32BigEndian(body);
        var seed = BinaryPrimitives.ReadUInt64LittleEndian(body[OwnerBytes..]);
        var position = OwnerBytes + SeedBytes;
        if (!TryReadVarint(body, ref position, out var laneCount) || laneCount > (ulong)(body.Length - position)) return false;

        List<(int Lane, ulong[] Values)> lanes = [];
        for (var i = 0UL; i < laneCount; i++)
        {
            if (!TryReadVarint(body, ref position, out var lane) || lane > int.MaxValue) return false;
            if (!TryReadVarint(body, ref position, out var count) || count == 0 || count > (ulong)(body.Length - position)) return false;
            var values = new ulong[count];
            for (var j = 0; j < values.Length; j++)
            {
                if (!TryReadVarint(body, ref position, out values[j])) return false;
            }

            if (lanes.Count > 0 && lanes[^1].Lane >= (int)lane) return false;
            lanes.Add(((int)lane, values));
        }

        if (position != body.Length) return false;
        token = new(owner, seed, lanes);
        return true;
    }

    static byte[] Check(ReadOnlySpan<byte> body)
    {
        var input = new byte[Version.Length + body.Length];
        Encoding.ASCII.GetBytes(Version, input);
        body.CopyTo(input.AsSpan(Version.Length));
        return SHA256.HashData(input)[..CheckBytes];
    }

    static void WriteVarint(List<byte> bytes, ulong value)
    {
        while (value >= 0x80)
        {
            bytes.Add((byte)(value | 0x80));
            value >>= 7;
        }

        bytes.Add((byte)value);
    }

    static bool TryReadVarint(ReadOnlySpan<byte> bytes, ref int position, out ulong value)
    {
        value = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            if (position >= bytes.Length) return false;
            var b = bytes[position++];
            if (shift == 63 && b > 1) return false;
            value |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return true;
        }

        return false;
    }

    static string Base32(byte[] bytes)
    {
        var text = new StringBuilder((bytes.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;
        foreach (var b in bytes)
        {
            buffer = ((buffer << 8) | b) & 0xFFFF;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                text.Append(Alphabet[(buffer >> bits) & 31]);
            }
        }

        if (bits > 0) text.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return text.ToString();
    }

    /// <summary>알파벳 밖의 글자가 있으면 실패한다. 꼬리 비트가 0인지는 보지 않는다. 다시 써서 비교하는 쪽이 잡는다.</summary>
    static bool TryDecodeBase32(string text, out byte[] bytes)
    {
        List<byte> decoded = [];
        var buffer = 0;
        var bits = 0;
        foreach (var c in text)
        {
            var value = Alphabet.IndexOf(c, StringComparison.Ordinal);
            if (value < 0)
            {
                bytes = [];
                return false;
            }

            buffer = ((buffer << 5) | value) & 0xFFFF;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                decoded.Add((byte)(buffer >> bits));
            }
        }

        bytes = [.. decoded];
        return true;
    }
}
