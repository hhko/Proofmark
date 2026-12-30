using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace Proofmark.Cli;

/// <summary>
/// 사용자의 테스트와 함께 도는 stub 호스트가 그 테스트를 방해하지 않게 한다.
/// <list type="bullet">
/// <item>사용자가 쓴 코드가 이 컴퓨터의 프로세스를 나열하면 늘어난 호스트가 보인다(<see cref="Of"/>). 그런 앱이 하나라도 있으면 어느 앱의 호스트도 테스트가 끝난 뒤에 세운다. 다른 프로그램을 띄우기만 하는
/// 앱은 제 호스트만 나중에 세운다: 그 프로그램이 프로세스를 나열할 수도 있지만, 찾는다면 저를 띄운 앱이다. 패키지가 하는 것은 보지 않는다.</item>
/// <item>남은 메모리가 도는 호스트 하나보다 작으면 더 자랄 자리가 없다(<see cref="Free"/>).</item>
/// </list>
/// </summary>
internal static partial class Neighbours
{
    /// <summary>프로세스를 나열하는 운영 체제의 함수. Windows의 것은 끝에 A나 W가 더 붙을 수 있다.</summary>
    static readonly HashSet<string> Natives = [with(StringComparer.Ordinal), "EnumProcesses", "K32EnumProcesses", "CreateToolhelp32Snapshot", "NtQuerySystemInformation", "ZwQuerySystemInformation", "WTSEnumerateProcesses",
        "WTSEnumerateProcessesEx", "proc_listallpids", "proc_listpids", "sysctl"];

    /// <summary>사용자가 쓴 어셈블리 하나가 프로세스를 나열하는가, 다른 프로그램을 띄우는가.</summary>
    public static (bool Lists, bool Starts) Of(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        if (!pe.HasMetadata) return default;
        var reader = pe.GetMetadataReader();
        var (lists, starts) = (reader.TypeReferences.Any(t => reader.StringComparer.StartsWith(reader.GetTypeReference(t).Namespace, "System.Management")), false);
        foreach (var handle in reader.MemberReferences)
        {
            var member = reader.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference) continue;
            var type = reader.GetTypeReference((TypeReferenceHandle)member.Parent);
            if (!reader.StringComparer.StartsWith(type.Namespace, "System.Diagnostics") && !reader.StringComparer.StartsWith(type.Namespace, "System.Runtime.InteropServices") && !reader.StringComparer.StartsWith(type.Namespace, "Microsoft.")) continue;
            var name = reader.GetString(member.Name);
            lists |= name is "GetProcesses" or "GetProcessesByName" && reader.StringComparer.Equals(type.Name, "Process");
            starts |= ResultFormat.StartsProcess(reader.GetString(type.Namespace), reader.GetString(type.Name), name);
        }

        foreach (var import in reader.MethodDefinitions.Select(m => reader.GetMethodDefinition(m).GetImport()).Where(static import => !import.Module.IsNil))
            lists |= reader.GetString(import.Name) is var name && (Natives.Contains(name) || (name[^1] is 'A' or 'W' && Natives.Contains(name[..^1])));
        if (lists) return (true, starts);
        for (var text = reader.GetHeapSize(HeapIndex.UserString) > 1 ? MetadataTokens.UserStringHandle(1) : default; !text.IsNil; text = reader.GetNextHandle(text))
        {
            var value = reader.GetUserString(text);
            if (value == "/proc" || value.StartsWith("/proc/", StringComparison.Ordinal) || (starts && Listing.IsMatch(value))) return (true, starts);
        }

        return (false, starts);
    }

    /// <summary>프로세스를 나열하거나 이름으로 찾아 끝내는 프로그램과 명령.</summary>
    [GeneratedRegex(@"(?<![\w-])(?:ps|(?i:tasklist|taskkill|wmic|pgrep|pkill|pidof|killall|gps|spps|(?:Get|Stop)-Process|Win32_Process))(?![\w-])")]
    private static partial Regex Listing { get; }

    /// <summary>이 컴퓨터나 컨테이너에 남은 메모리. .NET은 쓰레기를 모을 때 다시 읽는다.</summary>
    public static long Free()
    {
        GC.Collect(0, GCCollectionMode.Forced, blocking: true);
        var now = GC.GetGCMemoryInfo(GCKind.Any);
        return now.TotalAvailableMemoryBytes - now.MemoryLoadBytes;
    }

    /// <summary>
    /// 프로세스 하나가 가장 많이 쓴 메모리. 끝났으면 0이다. Windows의 .NET은 이것을 물을 때마다 컴퓨터의 모든 프로세스를 훑는다. 그래서 그 프로세스에만 묻는다.
    /// </summary>
    public static long PeakOf(Process? process)
    {
        try
        {
            if (process is null || process.HasExited) return 0;
            if (OperatingSystem.IsWindows()) return GetMemory(process.SafeHandle, out var used, Marshal.SizeOf<MemoryCounters>()) ? (long)used.PeakWorkingSetSize : 0;
            process.Refresh();
            return process.PeakWorkingSet64;
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // 그 사이에 끝났다.
            return 0;
        }
    }

    [DllImport("kernel32", EntryPoint = "K32GetProcessMemoryInfo", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetMemory(SafeProcessHandle process, out MemoryCounters counters, int size);

    [StructLayout(LayoutKind.Sequential)]
    readonly struct MemoryCounters
    {
        readonly uint size, faults;
        public readonly nuint PeakWorkingSetSize;
        readonly nuint workingSet, peakPaged, paged, peakNonPaged, nonPaged, pageFile, peakPageFile;
    }
}
