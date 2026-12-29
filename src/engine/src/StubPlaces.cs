using System.Net;
using System.Net.NetworkInformation;

#if PROOFMARK_CLI
namespace Proofmark.Cli;
#else
namespace Proofmark;
#endif

/// <summary>
/// 테스트 프로젝트가 허락으로 적을 수 있는 자리의 규칙(#236). CLI는 이것으로 받을지 정하고, 엔진은 막으면서 이것으로 권할지 정한다: 권한 대로 적은 것을 명령이 거절하면 사용자가 할 수 있는 일이 없다.
/// </summary>
internal static class StubPlaces
{
    static readonly Environment.SpecialFolder[] Special =
    [
        Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.MyDocuments,
        Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.System,
    ];

    /// <summary>
    /// 다른 프로그램이 쓰는 폴더(홈, 시스템)나 <paramref name="own"/>(빌드 출력, 임시 폴더)이거나 그런 것을 담았는가. 허락하면 호스트마다 통째로 베끼게 된다. 링크를 거쳐 적어도 같은 폴더다: macOS의 임시 폴더는 늘 링크를 거친다.
    /// </summary>
    public static bool IsShared(string folder, params IEnumerable<string> own)
    {
        folder = FolderCopy.Real(Path.GetFullPath(folder));
        return own.Concat(Special.Select(Environment.GetFolderPath).Where(static one => one.Length > 0)).Select(FolderCopy.Real)
            .Any(one => Path.GetRelativePath(folder, one) is var inside && inside != one && inside.Split(Path.DirectorySeparatorChar)[0] != "..");
    }

    /// <summary>포트 없이 적으면 이 컴퓨터에서 개발에 쓰는 데이터베이스와 서비스까지 모두 허락하는 이름인가: localhost, 이 컴퓨터의 이름, 이 컴퓨터의 주소.</summary>
    public static bool IsHere(string name)
    {
        try
        {
            if (!IPAddress.TryParse(name, out var address)) return Names().Contains(name, StringComparer.OrdinalIgnoreCase);
            return IPAddress.IsLoopback(address) || NetworkInterface.GetAllNetworkInterfaces().Any(one => one.GetIPProperties().UnicastAddresses.Any(own => own.Address.Equals(address)));
        }
        catch (Exception error) when (error is NetworkInformationException or System.Net.Sockets.SocketException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    /// <summary>운영 체제가 아는 이 컴퓨터의 이름들. 서로 다를 수 있다: macOS의 이름에는 .local이 붙지만 MachineName에는 없고, 도메인을 붙인 이름도 있다.</summary>
    public static IEnumerable<string> Names()
    {
        var network = IPGlobalProperties.GetIPGlobalProperties();
        return ["localhost", Dns.GetHostName(), Environment.MachineName, network.HostName, $"{network.HostName}.{network.DomainName}".TrimEnd('.')];
    }
}
