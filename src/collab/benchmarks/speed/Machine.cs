using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace Proofmark.Benchmarks.Speed;

/// <summary>
/// 잰 기계에서 속도를 바꾸는 것. 몇 달 뒤에 이 값만 보고, 느려진 것이 우리 코드 때문인지 기계 때문인지 가린다. 알 수 없으면 짐작하지 않고 "unknown"이다.
/// 컴퓨터의 이름, 사용자의 이름, 제품의 이름은 적지 않는다.
/// </summary>
/// <param name="OsBuild">Windows는 갱신 번호까지의 판, Linux는 커널의 판. OS의 판이 같아도 갱신마다 바뀐다.</param>
/// <param name="FileSystem">앱과 도구를 둔 작업 폴더의 파일 시스템.</param>
/// <param name="Antivirus">파일을 열 때마다 검사하는 백신이 켜졌나: on, off.</param>
/// <param name="MemoryIntegrity">Windows의 메모리 무결성(HVCI). 켜져 있으면 프로세스를 띄우고 DLL을 읽는 것이 느려진다.</param>
/// <param name="PowerPlan">Windows의 전원 계획, Linux의 CPU governor.</param>
/// <param name="PowerSource">mains 또는 battery. 노트북은 배터리에서 느리다.</param>
/// <param name="Priority">이 장비의 우선순위. 재는 명령이 물려받는다.</param>
/// <param name="Language">화면의 언어. 영어가 아니면 .NET CLI와 MSBuild가 번역 DLL을 더 읽는다.</param>
/// <param name="FreeMemoryBytes">재기 직전에 비어 있던 메모리. 모자라면 디스크를 쓰느라 느려진다.</param>
/// <param name="CpuBusyPercent">재기 직전 1초 동안 이 컴퓨터 전체의 CPU 사용률.</param>
internal sealed record Machine(string Os, string OsVersion, string OsBuild, string OsArchitecture, string ProcessArchitecture, string Cpu, int? PhysicalCores, int? LogicalCores, int? BaseClockMhz,
    long? MemoryBytes, string Virtualization, string FileSystem, string Antivirus, string MemoryIntegrity, string PowerPlan, string PowerSource, string Priority, string Language, long? FreeMemoryBytes, double? CpuBusyPercent, GitHubRun GitHub)
{
    /// <summary><paramref name="work"/>는 앱과 도구를 두는 폴더다. 부르는 데 1초 넘게 걸린다(CPU 사용률).</summary>
    public static Machine Here(string work)
    {
        var (os, version, build) = OperatingSystem.IsWindows() ? Windows.System() : Linux.System();
        return new(os, version, build, Lower(RuntimeInformation.OSArchitecture), Lower(RuntimeInformation.ProcessArchitecture),
            Text(OperatingSystem.IsWindows() ? Windows.Cpu : Linux.Cpu),
            Number<int>(OperatingSystem.IsWindows() ? Windows.PhysicalCores : Linux.PhysicalCores),
            Environment.ProcessorCount,
            Number<int>(OperatingSystem.IsWindows() ? Windows.BaseClock : Linux.BaseClock),
            Number<long>(OperatingSystem.IsWindows() ? static () => Windows.Memory(Windows.TotalMemory) : static () => Linux.Memory("MemTotal:")),
            Text(OperatingSystem.IsWindows() ? Windows.Virtualization : Linux.Virtualization),
            Text(OperatingSystem.IsWindows() ? () => new DriveInfo(Path.GetPathRoot(work)!).DriveFormat : () => Linux.FileSystem(work)),
            Text(OperatingSystem.IsWindows() ? Windows.Antivirus : static () => null),
            Text(OperatingSystem.IsWindows() ? Windows.MemoryIntegrity : static () => null),
            Text(OperatingSystem.IsWindows() ? Windows.PowerPlan : Linux.Governor),
            Text(OperatingSystem.IsWindows() ? Windows.PowerSource : Linux.PowerSource),
            Text(static () => { using var self = Process.GetCurrentProcess(); return self.PriorityClass.ToString(); }),
            CultureInfo.CurrentUICulture.Name is { Length: > 0 } language ? language : "invariant",
            Number<long>(OperatingSystem.IsWindows() ? static () => Windows.Memory(Windows.FreeMemory) : static () => Linux.Memory("MemAvailable:")),
            Number<double>(static () => Busy(TimeSpan.FromSeconds(1))),
            GitHubRun.Here());
    }

    static string Lower(Architecture architecture) => architecture.ToString().ToLowerInvariant();

    /// <summary>이 컴퓨터 전체의 CPU 사용률(%).</summary>
    static double? Busy(TimeSpan time)
    {
        Func<(ulong Idle, ulong All)?> read = OperatingSystem.IsWindows() ? Windows.Times : Linux.Times;
        var before = read();
        Thread.Sleep(time);
        return before is { } one && read() is { } other && other.All > one.All ? Math.Round(100.0 * (1 - (double)(other.Idle - one.Idle) / (other.All - one.All)), 1) : null;
    }

    static string Text(Func<string?> read) => Read(read) is { Length: > 0 } text ? text.Trim() : Unknown.Text;

    static T? Number<T>(Func<T?> read) where T : struct => Read(read);

    /// <summary>이 OS에 없거나 볼 권한이 없으면 모르는 것이다.</summary>
    static T? Read<T>(Func<T?> read)
    {
        try
        {
            return read();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException or FormatException)
        {
            return default;
        }
    }

    /// <summary>제조사와 제품의 이름으로 안다. 가상 머신은 스스로를 이렇게 부른다. 제품의 이름은 기록에 적지 않는다.</summary>
    static string? Hypervisor(string? vendor, string? product) => $"{vendor} {product}" switch
    {
        var name when name.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) && name.Contains("Virtual Machine", StringComparison.OrdinalIgnoreCase) => "virtual machine (Hyper-V)",
        var name when name.Contains("VMware", StringComparison.OrdinalIgnoreCase) => "virtual machine (VMware)",
        var name when name.Contains("VirtualBox", StringComparison.OrdinalIgnoreCase) => "virtual machine (VirtualBox)",
        var name when name.Contains("QEMU", StringComparison.OrdinalIgnoreCase) || name.Contains("KVM", StringComparison.OrdinalIgnoreCase) => "virtual machine (KVM)",
        var name when name.Contains("Amazon EC2", StringComparison.OrdinalIgnoreCase) || name.Contains("Google Compute Engine", StringComparison.OrdinalIgnoreCase) => "virtual machine (cloud)",
        var name when string.IsNullOrWhiteSpace(name) => null,
        _ => "none",
    };

    static class Windows
    {
        const string Processor = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", Bios = @"HARDWARE\DESCRIPTION\System\BIOS";

        public static (string, string, string) System()
        {
            var version = Environment.OSVersion.Version;
            var update = Text(static () => Value(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR")?.ToString());
            return ("windows", version.ToString(3), $"{version.ToString(3)}.{update}");
        }

        public static string? Cpu() => Value(Processor, "ProcessorNameString") as string;

        public static int? BaseClock() => Value(Processor, "~MHz") as int?;

        public static string? Virtualization() => Hypervisor(Value(Bios, "SystemManufacturer") as string, Value(Bios, "SystemProductName") as string);

        public static string? MemoryIntegrity() => Value(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled") switch { 1 => "on", 0 => "off", _ => null };

        /// <summary>
        /// 어느 회사의 백신이든 Windows 보안 센터가 안다. Windows Server에는 보안 센터가 없으므로 Microsoft Defender의 설정과 프로세스를 본다.
        /// </summary>
        public static string? Antivirus()
        {
            const int AnyAntivirus = 4, Good = 0;
            var known = Read<int?>(static () => WscGetSecurityProviderHealth(AnyAntivirus, out var health) == 0 ? health : null);
            if (known is { } state) return state == Good ? "on" : "off";
            if (Value(@"SOFTWARE\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring") is 1) return "off";
            var running = Process.GetProcessesByName("MsMpEng");
            foreach (var process in running) process.Dispose();
            return running.Length > 0 ? "on" : null;
        }

        /// <summary>계획의 이름은 언어를 타므로 GUID로 가린다. 사용자가 만든 계획은 GUID 그대로다.</summary>
        public static string? PowerPlan()
        {
            if (PowerGetActiveScheme(0, out var found) != 0) return null;
            var plan = Marshal.PtrToStructure<Guid>(found).ToString();
            Marshal.FreeHGlobal(found);
            return plan switch
            {
                "381b4222-f694-41f0-9685-ff5bb260df2e" => "Balanced",
                "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c" => "High performance",
                "a1841308-3541-4fab-bc81-f71556f20b4a" => "Power saver",
                "e9a42b02-d5df-448d-aa00-03f14749eb61" => "Ultimate performance",
                _ => plan,
            };
        }

        public static string? PowerSource()
        {
            var status = new byte[12];
            return GetSystemPowerStatus(status) ? status[0] switch { 0 => "battery", 1 => "mains", _ => null } : null;
        }

        /// <summary>MEMORYSTATUSEX에서 물리 메모리의 전체와 빈 것이 시작하는 바이트.</summary>
        public const int TotalMemory = 8, FreeMemory = 16;

        public static long? Memory(int at)
        {
            // 앞의 4바이트에 크기를 적어 보낸다.
            var status = new byte[64];
            BitConverter.TryWriteBytes(status, status.Length);
            return GlobalMemoryStatusEx(status) ? BitConverter.ToInt64(status, at) : null;
        }

        public static int? PhysicalCores()
        {
            // SYSTEM_LOGICAL_PROCESSOR_INFORMATION: 64비트에서 32바이트이고 8번째 바이트부터가 종류다. 0이 물리 코어 하나다.
            const int Size = 32, KindAt = 8, OneCore = 0;
            var length = 0;
            GetLogicalProcessorInformation([], ref length);
            var list = new byte[length];
            return length > 0 && GetLogicalProcessorInformation(list, ref length) ? Enumerable.Range(0, length / Size).Count(i => BitConverter.ToInt32(list, i * Size + KindAt) == OneCore) : null;
        }

        /// <summary>커널 시간에는 쉰 시간도 들어 있다.</summary>
        public static (ulong, ulong)? Times() => GetSystemTimes(out var idle, out var kernel, out var user) ? (idle, kernel + user) : null;

        static object? Value(string key, string name)
        {
            if (!OperatingSystem.IsWindows()) return null;
            using var opened = Registry.LocalMachine.OpenSubKey(key);
            return opened?.GetValue(name);
        }

        [DllImport("wscapi", ExactSpelling = true)]
        static extern int WscGetSecurityProviderHealth(int providers, out int health);

        [DllImport("powrprof", ExactSpelling = true)]
        static extern uint PowerGetActiveScheme(nint root, out nint scheme);

        [DllImport("kernel32", ExactSpelling = true)]
        static extern bool GetSystemPowerStatus(byte[] status);

        [DllImport("kernel32", ExactSpelling = true)]
        static extern bool GlobalMemoryStatusEx(byte[] status);

        [DllImport("kernel32", ExactSpelling = true)]
        static extern bool GetLogicalProcessorInformation(byte[] list, ref int length);

        [DllImport("kernel32", ExactSpelling = true)]
        static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    }

    static class Linux
    {
        const string Cpus = "/sys/devices/system/cpu";

        public static (string, string, string) System() => (Text(static () => Release("ID")), Text(static () => Release("VERSION_ID")), Text(static () => File.ReadAllText("/proc/sys/kernel/osrelease")));

        static string? Release(string name) => File.ReadLines("/etc/os-release").FirstOrDefault(line => line.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..].Trim('"');

        /// <summary>ARM의 cpuinfo에는 이름이 없고 만든 곳과 부품의 번호만 있다.</summary>
        public static string? Cpu() => Info("model name") ?? (Info("CPU implementer") is { } maker && Info("CPU part") is { } part ? $"ARM {maker} {part}" : null);

        public static int? PhysicalCores() =>
            Directory.EnumerateDirectories(Cpus, "cpu*").Where(cpu => File.Exists(cpu + "/topology/core_id"))
                .Select(cpu => (File.ReadAllText(cpu + "/topology/physical_package_id"), File.ReadAllText(cpu + "/topology/core_id"))).Distinct().Count() is > 0 and var cores ? cores : null;

        /// <summary>클록이 변하는 기계에서 cpuinfo의 값은 지금의 클록이라 쓰지 않는다. 가상 머신에서는 변하지 않는 값이다.</summary>
        public static int? BaseClock() =>
            File.Exists(Cpus + "/cpu0/cpufreq/base_frequency") ? int.Parse(File.ReadAllText(Cpus + "/cpu0/cpufreq/base_frequency"), CultureInfo.InvariantCulture) / 1000
            : !Directory.Exists(Cpus + "/cpu0/cpufreq") && double.TryParse(Info("cpu MHz"), CultureInfo.InvariantCulture, out var clock) ? (int)clock
            : null;

        public static long? Memory(string name) =>
            File.ReadLines("/proc/meminfo").FirstOrDefault(line => line.StartsWith(name, StringComparison.Ordinal))?.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_, var size, ..]
                ? long.Parse(size, CultureInfo.InvariantCulture) * 1024 : null;

        public static string? Virtualization() =>
            File.Exists("/.dockerenv") || File.Exists("/run/.containerenv") ? "container"
            : Hypervisor(Line("/sys/class/dmi/id/sys_vendor"), Line("/sys/class/dmi/id/product_name")) is { } found && found != "none" ? found
            : Info("flags")?.Split(' ').Contains("hypervisor") switch { true => "virtual machine", false => "none", null => null };

        /// <summary>작업 폴더를 품은 마운트 가운데 가장 깊은 것의 종류. 줄의 다섯째 칸이 마운트한 자리이고 " - " 뒤가 종류다.</summary>
        public static string? FileSystem(string work) =>
            File.ReadLines("/proc/self/mountinfo").Select(line => line.Split(" - ") is [var left, var right] ? (At: left.Split(' ')[4], Kind: right.Split(' ')[0]) : (At: "", Kind: ""))
                .Where(mount => mount.At == "/" || work == mount.At || work.StartsWith(mount.At + "/", StringComparison.Ordinal) && mount.At.Length > 0).OrderBy(mount => mount.At.Length).LastOrDefault().Kind;

        public static string? Governor() => Line(Cpus + "/cpu0/cpufreq/scaling_governor");

        public static string? PowerSource()
        {
            if (!Directory.Exists("/sys/class/power_supply")) return null;
            var mains = Directory.EnumerateDirectories("/sys/class/power_supply").Where(supply => Line(supply + "/type") == "Mains").Select(supply => Line(supply + "/online")).ToArray();
            return mains.Length == 0 ? null : mains.Contains("1") ? "mains" : "battery";
        }

        /// <summary>/proc/stat의 첫 줄: 모드마다의 시간. 넷째와 다섯째가 쉰 시간이다.</summary>
        public static (ulong, ulong)? Times()
        {
            ulong[] times = [.. File.ReadLines("/proc/stat").First().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(time => ulong.Parse(time, CultureInfo.InvariantCulture))];
            return (times[3] + times[4], times.Aggregate((sum, time) => sum + time));
        }

        static string? Info(string name) =>
            File.ReadLines("/proc/cpuinfo").Select(line => line.Split(':', 2)).FirstOrDefault(part => part.Length == 2 && part[0].Trim() == name)?[1].Trim();

        static string? Line(string file) => File.Exists(file) ? File.ReadAllText(file).Trim() : null;
    }
}

/// <summary>GitHub의 러너에서 쟀으면 그 이미지와 실행. 같은 이미지라도 CPU는 실행마다 다를 수 있다. GitHub가 아니면 모두 "none"이다.</summary>
internal sealed record GitHubRun(string Image, string ImageVersion, string Run)
{
    public static GitHubRun Here()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return new("none", "none", "none");
        static string Value(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : Unknown.Text;
        return new(Value("ImageOS"), Value("ImageVersion"), $"{Value("GITHUB_SERVER_URL")}/{Value("GITHUB_REPOSITORY")}/actions/runs/{Value("GITHUB_RUN_ID")}/attempts/{Value("GITHUB_RUN_ATTEMPT")}");
    }
}
