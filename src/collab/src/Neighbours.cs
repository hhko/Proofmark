using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 사용자의 테스트와 함께 도는 stub 호스트가 그 테스트를 방해하지 않게 한다.
/// <list type="bullet">
/// <item>사용자가 쓴 코드가 이 컴퓨터의 프로세스를 세거나 다른 프로그램을 띄우면(tasklist, ps) 늘어난 호스트가 보인다. 그런 앱은 테스트가 끝난 뒤에 시작한다(<see cref="Counted"/>). 패키지가 세는 것은 보지 않는다.</item>
/// <item>남은 메모리가 도는 호스트 하나보다 작으면 더 자랄 자리가 없다(<see cref="Free"/>).</item>
/// </list>
/// </summary>
internal static class Neighbours
{
    static readonly HashSet<string> Natives = [with(StringComparer.Ordinal), "EnumProcesses", "K32EnumProcesses", "CreateToolhelp32Snapshot", "NtQuerySystemInformation", "ZwQuerySystemInformation", "WTSEnumerateProcessesW",
        "WTSEnumerateProcessesA", "WTSEnumerateProcessesExW", "proc_listallpids", "proc_listpids", "sysctl"];

    public static bool Counted(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        if (!pe.HasMetadata) return false;
        var reader = pe.GetMetadataReader();
        foreach (var handle in reader.MemberReferences)
        {
            var member = reader.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference) continue;
            var type = reader.GetTypeReference((TypeReferenceHandle)member.Parent);
            if (reader.StringComparer.Equals(type.Namespace, "System.Diagnostics") && reader.StringComparer.Equals(type.Name, "Process") && reader.GetString(member.Name) is "GetProcesses" or "GetProcessesByName" or "Start") return true;
        }

        if (reader.TypeReferences.Any(t => reader.StringComparer.StartsWith(reader.GetTypeReference(t).Namespace, "System.Management"))) return true;
        if (reader.MethodDefinitions.Select(m => reader.GetMethodDefinition(m).GetImport()).Any(import => !import.Module.IsNil && Natives.Contains(reader.GetString(import.Name)))) return true;
        for (var text = reader.GetHeapSize(HeapIndex.UserString) > 1 ? MetadataTokens.UserStringHandle(1) : default; !text.IsNil; text = reader.GetNextHandle(text))
            if (reader.GetUserString(text).StartsWith("/proc", StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>이 컴퓨터나 컨테이너에 남은 메모리. .NET은 쓰레기를 모을 때 다시 읽는다.</summary>
    public static long Free()
    {
        if (long.TryParse(Environment.GetEnvironmentVariable("PM_AVAILABLE"), out var given)) return given << 20;
        GC.Collect(0, GCCollectionMode.Forced, blocking: true);
        var now = GC.GetGCMemoryInfo(GCKind.Any);
        return now.TotalAvailableMemoryBytes - now.MemoryLoadBytes;
    }
}
