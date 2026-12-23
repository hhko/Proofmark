using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 테스트 앱 하나의 stub들을 프로세스 하나에서 차례로 돌려도 되는지 정한다(#226의 비용). 그런 실행은 stub마다 테스트 앱의 어셈블리 전부(테스트, 제품, 테스트
/// 프레임워크, 패키지)를 새 AssemblyLoadContext에 다시 올린다(StartupHook). 그래서 앱의 정적 필드는 stub마다 새것이고, 앞 stub의 답을 담아 둔 필드가 뒤 stub의 판정에
/// 닿지 않는다. 남는 것은 .NET 자신이 프로세스에 하나씩 두는 상태(환경 변수, AppContext, 이름 있는 뮤텍스, 소켓, 추적 리스너 등)다. 앞 stub의 답이 거기 남아 뒤 stub에서
/// 단언이 실패하면 틀린 거부이고 틀린 증명됨이 된다.
/// 그래서 앱의 IL이 그런 상태에 닿을 수 있으면 함께 돌리지 않고 stub마다 프로세스를 띄운다. 확인하지 못한 앱도 그렇다. 느려질 뿐이다.
/// <list type="bullet">
/// <item>보는 것: deps.json에서 테스트 앱이 의존하는 어셈블리 전부. 테스트 프레임워크와 Proofmark, 그것들만 의존하는 것은 뺀다.</item>
/// <item>막는 것: P/Invoke, <see cref="Types"/>와 <see cref="Namespaces"/>의 형식, <see cref="Members"/>, 프레임워크 형식의 정적 setter와 정적 이벤트의 추가,
/// Set이나 Register로 시작하는 정적 메서드. Microsoft.NETCore.App 말고 다른 공유 프레임워크(ASP.NET, WPF 등)를 쓰는 앱도 그렇다. 그 정적 상태는 하나뿐이다.</item>
/// <item>못 보는 것: 문자열 이름으로 부르는 리플렉션. 일부러 하지 않으면 생기지 않고, 그렇게 하는 테스트는 지금도 파일로 stub 사이에 값을 남길 수 있다.</item>
/// </list>
/// </summary>
internal static class SharedHost
{
    /// <summary>의존 관계를 따라가지 않는 테스트 도구의 패키지. '.'으로 끝나면 그 앞부분이 같은 모든 이름이다.</summary>
    static readonly string[] Tools =
    [
        "Proofmark", "MSTest", "MSTest.", "MSTestAdapter.", "NUnit", "NUnit.", "NUnit3TestAdapter", "NUnit3.TestAdapter", "testcentric.", "xunit", "xunit.", "TUnit", "TUnit.", "Microsoft.Testing.", "Microsoft.TestPlatform", "Microsoft.TestPlatform.",
        "Microsoft.NET.Test.Sdk", "Microsoft.CodeCoverage",
    ];

    static readonly string[] Namespaces = ["System.Net.Sockets", "System.Net.Quic", "System.IO.MemoryMappedFiles", "System.IO.Pipes", "System.Runtime.Loader"];

    /// <summary>프로세스 전체의 상태를 갖거나 엿보거나, 닫지 않으면 프로세스가 끝날 때까지 자원을 붙잡는 형식.</summary>
    static readonly HashSet<string> Types =
    [
        with(StringComparer.Ordinal), "System.AppDomain", "System.Threading.Mutex", "System.Threading.MutexAcl", "System.Threading.Semaphore", "System.Threading.SemaphoreAcl",
        "System.Threading.EventWaitHandle", "System.Threading.EventWaitHandleAcl", "System.Net.HttpListener", "System.ComponentModel.TypeDescriptor", "System.Diagnostics.Process",
        "System.Diagnostics.Trace", "System.Diagnostics.TraceSource", "System.Diagnostics.ActivityListener", "System.Diagnostics.DiagnosticListener", "System.Diagnostics.Metrics.MeterListener",
        "System.Diagnostics.Tracing.EventListener", "System.Runtime.InteropServices.NativeLibrary", "System.IO.FileStream", "System.IO.StreamWriter", "System.IO.FileSystemWatcher",
    ];

    /// <summary>프로세스 전체를 재거나 다른 문맥에 어셈블리를 올리는 멤버.</summary>
    static readonly HashSet<string> Members =
    [
        with(StringComparer.Ordinal), "System.GC.GetTotalMemory", "System.GC.CollectionCount", "System.GC.GetTotalAllocatedBytes", "System.GC.GetGCMemoryInfo", "System.Environment.get_WorkingSet",
        "System.String.IsInterned", "System.Threading.Thread.GetNamedDataSlot", "System.Threading.Thread.AllocateNamedDataSlot", "System.Threading.Thread.AllocateDataSlot",
        "System.Reflection.Assembly.LoadFrom", "System.Reflection.Assembly.LoadFile", "System.Reflection.Assembly.UnsafeLoadFrom",
    ];

    /// <summary>이름은 상태를 바꾸는 것 같지만 그 스레드나 인자, 파일에만 닿는 멤버. 파일은 프로세스를 갈라도 stub 사이에 남는다.</summary>
    static readonly HashSet<string> Harmless =
        [with(StringComparer.Ordinal), "System.Globalization.CultureInfo.set_CurrentCulture", "System.Globalization.CultureInfo.set_CurrentUICulture"];

    /// <summary>모든 정적 멤버가 <see cref="Harmless"/>인 형식.</summary>
    static readonly HashSet<string> HarmlessTypes =
        [with(StringComparer.Ordinal), "System.IO.File", "System.Runtime.InteropServices.CollectionsMarshal", "System.Runtime.ExceptionServices.ExceptionDispatchInfo"];

    /// <summary>
    /// 함께 돌릴 수 없는 까닭. 돌릴 수 있으면 null이다. 앱의 파일을 읽지 못했으면 빈 문자열이다: 그런 앱은 배포를 모른다고 리포트가 이미 알리므로 한 번 더 말하지 않는다.
    /// </summary>
    public static string? Obstacle(TestHost host)
    {
        try
        {
            if (host.IsVsTest) return "VSTest starts the test host itself";
            if (!string.Equals(host.Entry, host.App, StringComparison.OrdinalIgnoreCase)) return "another program loads the test app";
            if (host.Environment.TryGetValue("DOTNET_STARTUP_HOOKS", out var hooks) && hooks.Length > 0) return "DOTNET_STARTUP_HOOKS is set";
            if (!OnlyCoreFramework(Path.Combine(host.Folder, host.App + ".runtimeconfig.json"))) return "it uses more than the Microsoft.NETCore.App framework";
            // NUnit의 어댑터는 테스트 어셈블리를 제 문맥에 다시 올리고, 그 문맥은 의존 어셈블리를 기본 문맥에서 찾는다. 그러면 stub이 아니라 구현이 불린다.
            if (File.Exists(Path.Combine(host.Folder, "nunit.framework.dll"))) return "NUnit loads the test assembly in its own way";
            foreach (var file in Dependencies(Path.Combine(host.Folder, host.App + ".deps.json"), host.App))
                if (Obstacle(host.Folder, file) is { } found) return $"{file} uses {found}, which every stub in one process would share";
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or BadImageFormatException or ArgumentException)
        {
            return "";
        }
    }

    static bool OnlyCoreFramework(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(file));
        var options = document.RootElement.GetProperty("runtimeOptions"); // glossary-ignore: runtimeconfig.json의 키
        List<string?> frameworks = [];
        if (options.TryGetProperty("framework", out var one)) frameworks.Add(one.GetProperty("name").GetString());
        if (options.TryGetProperty("frameworks", out var many)) frameworks.AddRange(many.EnumerateArray().Select(f => f.GetProperty("name").GetString()));
        return frameworks is ["Microsoft.NETCore.App"];
    }

    /// <summary>앱에서 시작해 테스트 도구를 지나지 않고 닿는 어셈블리의 파일 이름, 서수 순.</summary>
    static IReadOnlyList<string> Dependencies(string deps, string app)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(deps));
        Dictionary<string, JsonElement> libraries = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (var library in document.RootElement.GetProperty("targets").EnumerateObject().SelectMany(target => target.Value.EnumerateObject()))
            libraries[library.Name.Split('/')[0]] = library.Value;
        if (!libraries.ContainsKey(app)) throw new InvalidOperationException($"{Path.GetFileName(deps)} does not list {app}.");
        SortedSet<string> files = [with(StringComparer.Ordinal)];
        HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase), app];
        Queue<string> next = new([app]);
        while (next.TryDequeue(out var name))
        {
            if (!libraries.TryGetValue(name, out var library)) continue;
            foreach (var assets in (string[])["runtime", "runtimeTargets"]) // glossary-ignore: deps.json의 키
                if (library.TryGetProperty(assets, out var listed)) files.UnionWith(listed.EnumerateObject().Select(asset => Path.GetFileName(asset.Name)).Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)));
            if (!library.TryGetProperty("dependencies", out var dependencies)) continue;
            foreach (var dependency in dependencies.EnumerateObject())
                if (!IsTool(dependency.Name) && seen.Add(dependency.Name)) next.Enqueue(dependency.Name);
        }

        return [.. files];
    }

    static bool IsTool(string name) => Tools.Any(tool => tool.EndsWith('.') ? name.StartsWith(tool, StringComparison.OrdinalIgnoreCase) : string.Equals(name, tool, StringComparison.OrdinalIgnoreCase));

    static string? Obstacle(string folder, string file)
    {
        var path = Path.Combine(folder, file);
        // 다른 RID의 자산이거나 배포하지 않은 것이다.
        if (!File.Exists(path)) return null;
        using var pe = new PEReader(new MemoryStream(File.ReadAllBytes(path), writable: false));
        if (!pe.HasMetadata || (pe.PEHeaders.CorHeader!.Flags & CorFlags.ILOnly) == 0 && pe.PEHeaders.CorHeader.ManagedNativeHeaderDirectory.Size == 0) return "native code";
        var reader = pe.GetMetadataReader();
        if (reader.MethodDefinitions.Any(m => (reader.GetMethodDefinition(m).Attributes & MethodAttributes.PinvokeImpl) != 0)) return "native code";

        // 앱의 다른 어셈블리에 있는 형식은 stub마다 새로 올라가므로 거르지 않는다. 그 안은 따로 본다.
        Dictionary<TypeReferenceHandle, string> framework = [];
        foreach (var handle in reader.TypeReferences)
        {
            var name = EngineStubs.NameOf(reader, handle);
            var mark = name.IndexOf('!');
            if (mark < 0 || File.Exists(Path.Combine(folder, name[..mark] + ".dll"))) continue;
            name = name[(mark + 1)..];
            framework[handle] = name;
            if (Types.Contains(name.Split('+')[0]) || Namespaces.Any(space => name.StartsWith(space + ".", StringComparison.Ordinal))) return name;
        }

        foreach (var handle in reader.MemberReferences)
        {
            var member = reader.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference || !framework.TryGetValue((TypeReferenceHandle)member.Parent, out var type)) continue;
            var name = type + "." + reader.GetString(member.Name);
            if (Members.Contains(name)) return name;
            if (member.GetKind() != MemberReferenceKind.Method || reader.GetBlobReader(member.Signature).ReadSignatureHeader().IsInstance || Harmless.Contains(name) || HarmlessTypes.Contains(type)) continue;
            if (((string[])["set_", "add_", "Set", "Register"]).Any(reader.GetString(member.Name).StartsWith)) return name;
        }

        return null;
    }
}
