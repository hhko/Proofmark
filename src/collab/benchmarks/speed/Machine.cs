using System.Runtime.InteropServices;

namespace Proofmark.Benchmarks.Speed;

/// <summary>잰 기계. Os는 이름, 판, CPU의 종류다. 컴퓨터의 이름이나 사용자의 이름은 적지 않는다.</summary>
internal sealed record Machine(string Os, int Cores, string Cpu, string Sdk)
{
    public static Machine Here(string sdk) =>
        new($"{System()} {RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}", Environment.ProcessorCount, Processor() ?? "unknown CPU", sdk);

    static string System()
    {
        if (OperatingSystem.IsWindows()) return "windows " + Environment.OSVersion.Version.ToString(3);
        var release = Lines("/etc/os-release").Select(line => line.Split('=', 2)).Where(part => part.Length == 2).ToLookup(part => part[0], part => part[1].Trim('"'));
        return $"{release["ID"].FirstOrDefault() ?? "linux"} {release["VERSION_ID"].FirstOrDefault()}".Trim();
    }

    static string? Processor()
    {
        if (!OperatingSystem.IsWindows()) return Lines("/proc/cpuinfo").FirstOrDefault(line => line.StartsWith("model name", StringComparison.Ordinal))?.Split(':', 2)[1].Trim();
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return (key?.GetValue("ProcessorNameString") as string)?.Trim();
    }

    static string[] Lines(string file) => File.Exists(file) ? File.ReadAllLines(file) : [];
}
