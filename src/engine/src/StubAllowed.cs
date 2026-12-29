using System.Net;
using System.Net.Sockets;

namespace Proofmark;

/// <summary>
/// 테스트 프로젝트가 적은 시험용 자리(#236): 호스트(포트는 선택)와 폴더. 원본에 쓰게 한다는 뜻이 아니다. 전부터 있던 내용을 읽어도 된다는 뜻이고, stub은 호스트마다의 사본을 쓴다: 폴더는
/// <see cref="StubShadow"/>, PostgreSQL은 <see cref="PostgresClones"/>. 사본을 만들 수 없는 서버는 적어도 막는다. 주소로 바꾸지 못하거나 확실하지 않으면 허락하지 않은 것이다.
/// </summary>
internal static class StubAllowed
{
    static readonly (string Host, int? Port)[] Hosts;
    static readonly string[] Folders;
    static readonly Lazy<(IPAddress Address, int? Port)[]> Addresses = new(static () => [.. Hosts!.SelectMany(h => AddressesOf(h.Host).Select(a => (a, h.Port)))]);

    static StubAllowed()
    {
        var lines = RunVariables.Get(ResultFormat.StubAllowVariable)?.Split('\n') ?? [];
        Hosts = lines.Length < 1 ? [] : [.. lines[0].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Split)];
        Folders = lines.Length < 2 ? [] : lines[1].Split(';', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>적은 호스트가 하나라도 있는가.</summary>
    public static bool HasHosts => Hosts.Length > 0;

    /// <summary>링크를 모두 푼 경로가 허락한 폴더이거나 그 안이면 그 폴더(링크를 푼 것). 겹치면 가장 위의 것이다.</summary>
    public static string? RootOf(string path) => Folders.Select(OutsideGuard.Real).Where(folder => OutsideGuard.IsIn(path, folder)).MinBy(folder => folder.Length);

    /// <summary>허락한 폴더가 그 경로 안에 있는가.</summary>
    public static bool IsInside(string path) => Folders.Any(folder => OutsideGuard.IsIn(OutsideGuard.Real(folder), path));

    /// <summary>적은 곳인가. 참이면 그곳에 닿는다고 적는다.</summary>
    public static bool Host(string host, int? port) => Reached(Hosts.Any(h => string.Equals(h.Host, host.TrimEnd('.'), StringComparison.OrdinalIgnoreCase) && Port(h.Port, port)), host, port) || (IPAddress.TryParse(host, out var address) && Address(address, port));

    /// <summary>적은 서버의 이름인가. 이름을 푸는 것만이면 포트는 뜻이 없다.</summary>
    public static bool Knows(string host) => Hosts.Any(h => string.Equals(h.Host, host.TrimEnd('.'), StringComparison.OrdinalIgnoreCase));

    /// <summary>적은 서버의 주소인가.</summary>
    public static bool Knows(IPAddress address) => Addresses.Value.Any(a => a.Address.Equals(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address));

    static bool Reached(bool allowed, string host, int? port)
    {
        if (allowed) StubRun.Reached($"{ResultFormat.StubHosts}={host}{(port is null ? "" : ":" + port)}");
        return allowed;
    }

    /// <summary>localhost를 적었으면 127.0.0.0/8과 ::1이 모두 그것이다.</summary>
    public static bool Address(IPAddress address, int? port)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return Reached(Addresses.Value.Any(a => (a.Address.Equals(address) || (IPAddress.IsLoopback(a.Address) && IPAddress.IsLoopback(address))) && Port(a.Port, port)),
            IPAddress.IsLoopback(address) ? "localhost" : address.ToString(), port);
    }

    /// <summary>적은 포트가 있는데 닿으려는 포트를 모르면 허락하지 않는다.</summary>
    static bool Port(int? allowed, int? wanted) => allowed is null || allowed == wanted;

    /// <summary>"이름", "이름:포트", "[::1]:포트". 끝의 점은 이름이 다 적혔다는 뜻일 뿐이다.</summary>
    static (string Host, int? Port) Split(string text)
    {
        var colon = text.LastIndexOf(':');
        var single = colon >= 0 && (text.IndexOf(':') == colon || text[colon - 1] == ']');
        return single && int.TryParse(text[(colon + 1)..], out var port) ? (text[..colon].Trim('[', ']').TrimEnd('.'), port) : (text.Trim('[', ']').TrimEnd('.'), null);
    }

    static IPAddress[] AddressesOf(string host)
    {
        if (host == "localhost") return [IPAddress.Loopback, IPAddress.IPv6Loopback];
        if (IPAddress.TryParse(host, out var address)) return [address];
        try
        {
            return Dns.GetHostAddresses(host);
        }
        catch (SocketException)
        {
            return [];
        }
    }

    /// <summary>DbConnection.DataSource에서 서버와 포트. 공급자마다 모양이 다르다: "db", "tcp:db,1433", "tcp://db:5432", "db\\SQLEXPRESS", ".". 모르는 모양이면 null.</summary>
    public static (string Host, int? Port)? Server(string? source)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        source = source.Trim();
        foreach (var prefix in (string[])["tcp://", "tcp:"])
            if (source.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) source = source[prefix.Length..];
        int? port = null;
        if (source.IndexOf(',') is >= 0 and var comma)
        {
            if (!int.TryParse(source[(comma + 1)..], out var given)) return null;
            (source, port) = (source[..comma], given);
        }

        if (source.IndexOf('\\') is > 0 and var instance) source = source[..instance];
        var (host, tail) = Split(source is "." or "(local)" ? "localhost" : source);
        return host.Length > 0 && host.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or ':') ? (host, port ?? tail) : null;
    }

    /// <summary>소켓의 사건이 적는 주소: "InterNetwork:16:{포트 두 바이트,주소 네 바이트,...}". IPv6는 포트 뒤에 흐름 번호 네 바이트가 있다.</summary>
    public static IPEndPoint? EndPoint(string? text)
    {
        if (text?.Split('{', '}') is not [var family, var list, ..]) return null;
        List<byte> bytes = [];
        foreach (var part in list.Split(','))
            if (byte.TryParse(part, out var value)) bytes.Add(value);
            else return null;
        var address = family.StartsWith("InterNetworkV6:", StringComparison.Ordinal) && bytes.Count >= 22 ? new IPAddress([.. bytes[6..22]])
            : family.StartsWith("InterNetwork:", StringComparison.Ordinal) && bytes.Count >= 6 ? new IPAddress([.. bytes[2..6]]) : null;
        return address is null ? null : new(address, (bytes[0] << 8) | bytes[1]);
    }
}
