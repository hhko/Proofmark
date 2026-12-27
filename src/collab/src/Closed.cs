using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 시제품(성능): 닫힌 앱인가. 앱의 코드(테스트, 제품, 패키지)가 부를 수 있는 것이 메모리 안의 일뿐이면 닫혔다. 그러면 구현과 함께 돌려도 서로 방해할 길이 없고, 테스트 플랫폼이 떠 있는지도 알 수 없다.
/// 아는 것만 허락한다: 목록에 없는 멤버를 하나라도 가리키면 닫히지 않은 것이고, 그 까닭을 돌려준다.
/// </summary>
internal static class Closed
{
    /// <summary>모든 형식을 허락하는 네임스페이스(그 아래까지).</summary>
    static readonly string[] Spaces = ["System.Collections", "System.Text.RegularExpressions", "System.Text.Unicode", "System.Text.Encodings", "System.Numerics", "System.Globalization", "System.Buffers", "System.Threading.Tasks", "System.Threading.Channels",
        "System.Runtime.Intrinsics", "System.Diagnostics.CodeAnalysis", "System.Runtime.ExceptionServices", "System.Diagnostics.Metrics", "System.Diagnostics.Contracts"];

    /// <summary>네임스페이스에서 허락하는 형식. 별표는 그 앞까지만 본다.</summary>
    static readonly Dictionary<string, string[]> Types = new(StringComparer.Ordinal)
    {
        ["System.Linq"] = ["*"],
        ["System.Text"] = ["*"],
        ["System.Runtime.CompilerServices"] = ["Async*", "Task*", "Value*", "Configured*", "IAsync*", "INotify*", "ICritical*", "Default*", "Defensive*", "Iterator*", "Unsafe", "Runtime*", "Is*", "Inline*", "ConditionalWeakTable", "StrongBox", "ITuple", "Tuple*", "Switch*", "Compiler*", "YieldAwaitable", "FormattableStringFactory"],
        ["System.Diagnostics"] = ["Stopwatch", "Debug", "UnreachableException", "Activity", "ActivitySource", "TagList", "ActivityContext"],
        ["System.Runtime.InteropServices"] = ["MemoryMarshal", "CollectionsMarshal", "ImmutableCollectionsMarshal", "GCHandle"],
        ["System.Security.Cryptography"] = ["SHA*", "MD5", "HMAC*", "RandomNumberGenerator", "CryptographicOperations", "HashAlgorithm", "IncrementalHash"],
        ["System.IO"] = ["MemoryStream", "StringReader", "StringWriter", "TextReader", "TextWriter", "Stream", "BinaryReader", "BinaryWriter", "IOException", "EndOfStreamException", "InvalidDataException", "FileNotFoundException", "DirectoryNotFoundException"],
        ["System.ComponentModel"] = ["INotifyPropertyChanged", "PropertyChangedEventArgs", "PropertyChangedEventHandler", "InvalidEnumArgumentException", "Win32Exception"],
            };

    /// <summary>멤버까지 보아야 하는 형식. 적은 것만 허락한다.</summary>
    static readonly Dictionary<string, string[]> Members = new(StringComparer.Ordinal)
    {
        ["System.Environment"] = ["get_NewLine", "get_ProcessorCount", "get_CurrentManagedThreadId", "get_TickCount", "get_TickCount64", "get_Is64BitProcess"],
        ["System.Activator"] = ["CreateInstance`1"],
        ["System.Type"] = ["GetTypeFromHandle", "op_Equality", "op_Inequality", "Equals", "GetHashCode", "ToString", "get_FullName", "get_Namespace", "get_IsValueType", "get_IsEnum", "get_IsClass", "get_IsGenericType", "GetTypeCode", "IsAssignableFrom", "IsInstanceOfType", "get_BaseType", "get_TypeHandle", "get_Assembly"],
        ["System.Console"] = ["Write", "WriteLine", "get_Out", "get_Error", "SetOut", "SetError"],
        ["System.Reflection.MemberInfo"] = ["get_Name", "op_Equality", "op_Inequality"],
        ["System.Runtime.CompilerServices.RuntimeHelpers"] = ["InitializeArray", "GetHashCode", "Equals", "EnsureSufficientExecutionStack", "TryEnsureSufficientExecutionStack", "IsReferenceOrContainsReferences", "CreateSpan", "GetSubArray", "get_OffsetToStringData"],
        ["System.IO.Path"] = ["Combine", "Join", "GetFileName", "GetFileNameWithoutExtension", "GetExtension", "GetDirectoryName", "ChangeExtension", "GetInvalidFileNameChars", "GetInvalidPathChars", "IsPathRooted"],
    };

    /// <summary>System 네임스페이스에서 허락하지 않는 형식.</summary>
    static readonly string[] Unknown = ["AppDomain", "AppContext", "Delegate", "MulticastDelegate", "RuntimeMethodHandle", "RuntimeFieldHandle", "ArgIterator", "TypedReference", "Environment", "Activator", "Type", "Console", "OperatingSystem"];

    /// <summary>System.Threading에서 이름을 주면 다른 프로세스와 함께 쓰는 형식.</summary>
    static readonly string[] Named = ["Mutex", "Semaphore", "EventWaitHandle"];

    /// <summary>닫혔으면 null, 아니면 처음 만난 까닭. <paramref name="own"/>은 함께 보는 어셈블리의 이름, <paramref name="tools"/>는 테스트 도구의 것이다.</summary>
    public static string? Reason(byte[] image, IReadOnlySet<string> own, IReadOnlySet<string> tools)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        if (!pe.HasMetadata) return "is not a .NET assembly";
        if ((pe.PEHeaders.CorHeader!.Flags & CorFlags.ILOnly) == 0 && pe.PEHeaders.CorHeader.ManagedNativeHeaderDirectory.Size == 0) return "holds native code";
        var reader = pe.GetMetadataReader();
        foreach (var handle in reader.MethodDefinitions)
            if (reader.GetMethodDefinition(handle) is var method && ((method.Attributes & MethodAttributes.PinvokeImpl) != 0 || (method.ImplAttributes & (MethodImplAttributes.InternalCall | MethodImplAttributes.Native)) != 0)) return "calls native code in " + reader.GetString(method.Name);
        HashSet<EntityHandle> attributes = [.. reader.CustomAttributes.Select(a => reader.GetCustomAttribute(a).Constructor)];
        // 만들어진 진입점은 테스트 플랫폼을 띄우는 것뿐이다. 직접 부를 때는 부르지 않는다.
        var entry = EntryOf(reader, pe);
        foreach (var handle in reader.MemberReferences)
        {
            var member = reader.GetMemberReference(handle);
            if (attributes.Contains(handle)) continue;
            var parent = member.Parent;
            if (parent.Kind == HandleKind.TypeSpecification)
            {
                var blob = reader.GetBlobBytes(reader.GetTypeSpecification((TypeSpecificationHandle)parent).Signature);
                // 배열과 형식 매개 변수의 멤버는 런타임의 것이다.
                if (blob[0] != 0x15) continue;
                parent = StubBody.Named(blob.AsSpan(2));
            }

            if (parent.Kind != HandleKind.TypeReference) continue;
            var type = reader.GetTypeReference((TypeReferenceHandle)parent);
            var (space, name) = (reader.GetString(type.Namespace), reader.GetString(type.Name));
            EntityHandle scope = type.ResolutionScope;
            var outer = name;
            while (scope.Kind == HandleKind.TypeReference)
            {
                var above = reader.GetTypeReference((TypeReferenceHandle)scope);
                (space, outer, scope) = (reader.GetString(above.Namespace), reader.GetString(above.Name), above.ResolutionScope);
            }

            if (scope.Kind != HandleKind.AssemblyReference) continue;
            var assembly = reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name);
            if (own.Contains(assembly) || assembly == "Proofmark") continue;
            var called = reader.GetString(member.Name);
            if (tools.Contains(assembly))
            {
                if (outer.EndsWith("Assert", StringComparison.Ordinal) || outer.StartsWith("Assert", StringComparison.Ordinal) || IsOnlyIn(reader, pe, handle, entry)) continue;
                return $"uses {space}.{outer}.{called} of the test framework";
            }

            if (!Allows(reader, space, outer, name, called, member)) return $"uses {space}.{outer}{(name == outer ? "" : "+" + name)}.{called}";
        }

        return null;
    }

    /// <summary>앱 하나: 제품과 테스트와 패키지 가운데 닫히지 않은 것들의 까닭.</summary>
    public static List<(string File, string Reason)> Of(string folder, string app)
    {
        var (tools, drivers) = TestTools.In(folder, app);
        List<string> files = [.. Directory.EnumerateFiles(folder, "*.dll", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f)).Where(f => !tools.Contains(f) && !f.EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase))];
        HashSet<string> own = [with(StringComparer.OrdinalIgnoreCase), .. files.Select(f => Path.GetFileNameWithoutExtension(f))], toolNames = [with(StringComparer.OrdinalIgnoreCase), .. tools.Select(f => Path.GetFileNameWithoutExtension(f))];
        return [.. files.AsParallel().AsOrdered().Select(f => (f, Reason(File.ReadAllBytes(Path.Combine(folder, f)), own, toolNames))).Where(r => r.Item2 is not null).Select(r => (r.f, r.Item2!))];
    }

    public static int Show(IReadOnlyList<string> args, TextWriter stdout)
    {
        if (args is [_, var where, _, "app"] && Directory.Exists(where))
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var open = Of(args[1], args[2]);
            stdout.Write($"{args[2]}: {(open.Count == 0 ? "closed" : "open")} ({clock.ElapsedMilliseconds} ms)\n");
            foreach (var (file, reason) in open) stdout.Write($"  {file} {reason}\n");
            return 0;
        }

        if (args.Count == 3 && Directory.Exists(args[1])) return ClosedCode.Show(args, stdout);
        foreach (var file in args.Skip(1))
        {
            string? reason;
            try
            {
                HashSet<string> none = [];
                reason = Reason(File.ReadAllBytes(file), none, none);
            }
            catch (Exception error)
            {
                reason = error.GetType().Name;
            }

            stdout.Write($"{Path.GetFileName(file)}: {reason ?? "closed"}\n");
        }

        return 0;
    }

    /// <summary>.NET이나 테스트 프레임워크의 멤버 하나. 허락한 것이면 null이다.</summary>
    public static string? OfFramework(MetadataReader reader, MemberReference member, TypeReferenceHandle parent, IReadOnlySet<string> tools)
    {
        var (space, outer, name, assembly) = Of(reader, parent);
        if (assembly == "Proofmark") return null;
        var called = reader.GetString(member.Name);
        if (assembly is not null && tools.Contains(assembly)) return outer.EndsWith("Assert", StringComparison.Ordinal) || outer.StartsWith("Assert", StringComparison.Ordinal) ? null : $"uses {space}.{outer}.{called} of the test framework";
        return Allows(reader, space, outer, name, called, member) ? null : $"uses {space}.{outer}{(name == outer ? "" : "+" + name)}.{called}";
    }

    /// <summary>
    /// 같은 코드를 다시 돌려도 결과가 달라질 수 있는 멤버인가. T는 시간이나 함께 도는 것에서 알 수 있는 것, L은 난수와 해시처럼 시간은 아닌 것, 둘 다 아니면 null이다.
    /// 해시는 <c>GetHashCode</c>를 정의하는 데 쓰면 세지 않는다(<paramref name="hashes"/>): 그 값은 표를 찾는 데만 쓰이고, 표의 순서에 드러나는 형식은 따로 센다.
    /// </summary>
    public static char? Varies(MetadataReader reader, MemberReference member, TypeReferenceHandle parent, bool hashes)
    {
        var (space, outer, _, _) = Of(reader, parent);
        var called = reader.GetString(member.Name);
        bool Empty() => member.GetKind() == MemberReferenceKind.Method && reader.GetBlobBytes(member.Signature) is [0x20, 0, ..];
        if (called == "GetHashCode" || (space == "System" && outer == "HashCode")) return hashes ? null : 'L';
        return (space, outer, called) switch
        {
            ("System.Diagnostics", "Stopwatch" or "Activity" or "ActivitySource", _) => 'T',
            ("System", "DateTime" or "DateTimeOffset", "get_Now" or "get_UtcNow" or "get_Today") => 'T',
            ("System", "TimeProvider" or "GC" or "WeakReference" or "WeakReference`1" or "Progress`1", _) => 'T',
            ("System", "Environment", "get_TickCount" or "get_TickCount64" or "get_CurrentManagedThreadId") => 'T',
            ("System", "Random", ".ctor") when Empty() => 'L',
            ("System", "Random", "get_Shared") => 'L',
            ("System", "Guid", "NewGuid" or "CreateVersion7") => 'L',
            ("System.Threading", "Interlocked" or "Volatile" or "Lock" or "AsyncLocal`1" or "ThreadLocal`1" or "CancellationToken" or "LazyInitializer", _) => null,
            ("System.Threading", "Monitor", "Enter" or "Exit") => null,
            ("System.Threading.Tasks", "TaskCompletionSource" or "TaskCompletionSource`1", _) => null,
            ("System.Threading.Tasks", "Task" or "Task`1" or "ValueTask" or "ValueTask`1", "GetAwaiter" or "ConfigureAwait" or "FromResult" or "FromException" or "get_CompletedTask" or "get_Result" or "get_IsCompleted" or "get_IsCompletedSuccessfully" or "get_IsFaulted" or "get_Exception" or "AsTask" or "WhenAll" or ".ctor") => null,
            ("System.Threading" or "System.Threading.Tasks" or "System.Threading.Channels" or "System.Diagnostics.Metrics", _, _) => 'T',
            ("System.Runtime.CompilerServices", "YieldAwaitable", _) => 'T',
            ("System.Linq", "ParallelEnumerable" or "ParallelQuery" or "ParallelQuery`1", _) => 'T',
            ("System.Linq", "Enumerable", "Shuffle") => 'L',
            ("System.Security.Cryptography", "RandomNumberGenerator", _) => 'L',
            ("System.Security.Cryptography", _, ".ctor") when outer.StartsWith("HMAC", StringComparison.Ordinal) && Empty() => 'L',
            ("System.Collections.Concurrent" or "System.Collections.Frozen", _, _) => 'L',
            ("System.Collections", "Hashtable", _) => 'L',
            ("System.Collections.Immutable", _, _) when outer.StartsWith("ImmutableDictionary", StringComparison.Ordinal) || outer.StartsWith("ImmutableHashSet", StringComparison.Ordinal) => 'L',
            ("System.Buffers", _, _) when outer.StartsWith("ArrayPool", StringComparison.Ordinal) || outer.StartsWith("MemoryPool", StringComparison.Ordinal) => 'L',
            ("System.Runtime.CompilerServices", _, _) when outer.StartsWith("ConditionalWeakTable", StringComparison.Ordinal) => 'L',
            _ => null,
        };
    }

    /// <summary>.NET의 기반 형식이 물려준 멤버를 부르는 것.</summary>
    public static bool IsAllowed(MetadataReader reader, TypeReferenceHandle parent, string called)
    {
        var (space, outer, _, _) = Of(reader, parent);
        if (Members.TryGetValue(space + "." + outer, out var known)) return known.Contains(called);
        return Spaces.Any(s => space.StartsWith(s, StringComparison.Ordinal) && (space.Length == s.Length || space[s.Length] == '.')) || (Types.TryGetValue(space, out var types) && types.Any(t => t[^1] == '*' ? outer.StartsWith(t[..^1], StringComparison.Ordinal) : outer == t)) || (space == "System" && !Unknown.Contains(outer));
    }

    static (string Space, string Outer, string Name, string? Assembly) Of(MetadataReader reader, TypeReferenceHandle handle)
    {
        var type = reader.GetTypeReference(handle);
        var (space, name) = (type.Namespace.IsNil ? "" : reader.GetString(type.Namespace), reader.GetString(type.Name));
        var (scope, outer) = (type.ResolutionScope, name);
        while (scope.Kind == HandleKind.TypeReference)
        {
            var above = reader.GetTypeReference((TypeReferenceHandle)scope);
            (space, outer, scope) = (above.Namespace.IsNil ? "" : reader.GetString(above.Namespace), reader.GetString(above.Name), above.ResolutionScope);
        }

        return (space, outer, name, scope.Kind == HandleKind.AssemblyReference ? reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name) : null);
    }

    static bool Allows(MetadataReader reader, string space, string outer, string name, string called, MemberReference member)
    {
        if (Members.TryGetValue(space + "." + outer, out var known)) return known.Contains(called) || (known.Contains(called + "`1") && member.GetKind() == MemberReferenceKind.Method && reader.GetBlobBytes(member.Signature)[0] == 0x10);
        if (Spaces.Any(s => space.StartsWith(s, StringComparison.Ordinal) && (space.Length == s.Length || space[s.Length] == '.'))) return true;
        if (Types.TryGetValue(space, out var types)) return types.Any(t => t[^1] == '*' ? outer.StartsWith(t[..^1], StringComparison.Ordinal) : outer == t || outer.StartsWith(t + "`", StringComparison.Ordinal)) || (space == "System.IO" && outer is "StreamReader" or "StreamWriter" && !TakesText(reader, member));
        if (space == "System.Threading") return !outer.EndsWith("Acl", StringComparison.Ordinal) && outer != "ThreadPoolBoundHandle" && !(Named.Contains(outer) && TakesText(reader, member));
        // 대리자의 형식 자신과 그 Invoke는 괜찮다. Delegate의 정적 메서드는 리플렉션이다.
        if (space == "System") return !Unknown.Contains(outer) || (outer is "Delegate" && called is "Combine" or "Remove" or "op_Equality" or "op_Inequality" or "Equals" or "get_Target");
        return false;
    }

    static bool TakesText(MetadataReader reader, MemberReference member) => reader.GetBlobBytes(member.Signature).Contains((byte)0x0E);

    /// <summary>어셈블리의 진입점이 있는 형식과 그 안에 만들어진 형식의 메서드들. 테스트 플랫폼이 만들어 넣은 것일 때만이다.</summary>
    static HashSet<MethodDefinitionHandle> EntryOf(MetadataReader reader, PEReader pe)
    {
        HashSet<MethodDefinitionHandle> found = [];
        foreach (var handle in reader.TypeDefinitions)
        {
            var type = reader.GetTypeDefinition(handle);
            var outer = type;
            while (outer.GetDeclaringType() is { IsNil: false } above) outer = reader.GetTypeDefinition(above);
            if (reader.GetString(outer.Name) is "AutoGeneratedEntryPoint" or "SelfRegisteredExtensions" or "MicrosoftTestingPlatformEntryPoint") foreach (var method in type.GetMethods()) found.Add(method);
        }

        return found;
    }

    /// <summary>이 멤버를 부르는 자리가 모두 그 메서드들 안인가.</summary>
    static bool IsOnlyIn(MetadataReader reader, PEReader pe, MemberReferenceHandle member, HashSet<MethodDefinitionHandle> entry)
    {
        var token = BitConverter.GetBytes(MetadataTokens.GetToken(member));
        HashSet<int> tokens = [MetadataTokens.GetToken(member), .. Enumerable.Range(1, reader.GetTableRowCount(TableIndex.MethodSpec)).Select(MetadataTokens.MethodSpecificationHandle).Where(s => reader.GetMethodSpecification(s).Method == (EntityHandle)member).Select(s => MetadataTokens.GetToken(s))];
        foreach (var handle in reader.MethodDefinitions)
        {
            var method = reader.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0 || entry.Contains(handle)) continue;
            var code = pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
            for (var at = 0; at + 4 <= code.Length; at++) if (tokens.Contains(BitConverter.ToInt32(code, at))) return false;
        }

        return true;
    }
}
