using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 엔진 stub 하나(용어집 Engine stub, `ADR draft-evidence-by-rejection`). 제품 어셈블리 묶음 전체에서 사용자가 쓴 메서드 본문을 한 방식으로 바꾼 틀린 코드다.
/// <see cref="Name"/>은 묶음 안에서 유일한 이름(<see cref="EngineStubs.Default"/>, <see cref="EngineStubs.Negative"/>)이고 리포트에 그대로 나온다.
/// <see cref="Assemblies"/>는 본문을 바꾼 제품 어셈블리이고, 받은 제품과 같은 순서, 같은 어셈블리 이름이다.
/// </summary>
internal sealed record EngineStub(string Name, IReadOnlyList<StubbedAssembly> Assemblies);

/// <summary>본문을 바꾼 제품 어셈블리 하나. <see cref="Name"/>은 단순 이름(AssemblyName.Name)이고 <see cref="Image"/>는 PE 바이트다.</summary>
internal sealed record StubbedAssembly(string Name, byte[] Image);

/// <summary>
/// 판정마다 제품 IL에서 엔진 stub 묶음을 만든다(`ADR draft-evidence-by-rejection`의 "틀린 코드는 판정마다 만든다"). 같은 바이트에서는 늘 같은 묶음, 같은 바이트다.
/// stub은 CLI가 만들므로 런타임 엔진의 AOT 원칙(`ADR 0012`)에 닿지 않는다.
/// 초안 밖 가정(테스트 에이전트, #226):
/// <list type="bullet">
/// <item>묶음은 방식마다 stub 하나다: <see cref="Default"/>(모든 본문이 빈 값을 돌려준다)와 <see cref="Negative"/>(부호 있는 수는 -1, 나머지는 빈 값).
/// 한 stub이 제품 어셈블리 모두를 함께 바꾼다. 순서는 default, negative다.</item>
/// <item>빈 값은 형식에 맞는 틀린 값이다: 수와 구조체는 기본값, Nullable은 빈 값을 담은 것, string은 "", 배열과 흔한 컬렉션은 빈 것, 스스로 정한 빈 것(Empty)이 있는 .NET의 형식은 그것, .NET의 다른 형식 안에 든
/// 것(구조체 열거자, 사전의 키와 값의 모음)은 빈 바깥 형식에서 얻은 것, 만들 수 있는 클래스와 record는
/// 생성자를 돌리지 않아 필드가 모두 기본값인 객체다. null이면 맞는 property도 단언 전에 NullReferenceException으로 끝나 증명되지 않는다. 형식을 여기서 알 수
/// 없으면(제네릭 T, 인터페이스, 추상 클래스, 대리자, 패키지의 클래스) 도는 순간의 형식을 보고 만들고(<see cref="BlankObjects"/>), 그것도 안 되면 기본값(null)이다. nullable 표시(string?)는 보지 않는다.</item>
/// <item>negative가 default와 같은 코드면(부호 있는 수를 돌려주는 메서드가 없으면) 묶음에 넣지 않는다. 바꿀 본문이 하나도 없으면 묶음은 비고, 빈 묶음으로는 증명되지 않는다.</item>
/// <item>바꾸는 것: 사용자가 쓴 메서드, 연산자, 속성 접근자, 인터페이스의 기본 구현, 제네릭 메서드. Task와 ValueTask(제네릭 포함)는 그런 값으로 이미 끝난 작업을,
/// void는 아무것도 하지 않고 끝나는 본문을 돌려준다. out 인자는 두 stub 모두 default의 빈 값이다.</item>
/// <item>기다림은 끝나고 값만 틀린다: .NET의 await 도구(TaskAwaiter, ConfigureAwait의 답 등)는 그런 값으로 이미 끝난 것이고, 제품이 쓴 awaiter와 작업의 원천은 끝났느냐는 물음에 늘 그렇다고 답한다(<see cref="TellsEnd"/>).</item>
/// <item>바꾸지 않는 것: 생성자, 정적 생성자, 최상위 문(테스트가 만든 상태를 지킨다. 그 안에 쓴 람다와 지역 함수는 나중에 따로 불리는 코드라 바꾼다), 컴파일러가 만든 멤버(자동 속성 접근자, record의
/// Equals, GetHashCode, ToString 등, 상태 기계), 다른 소스 생성기가 표시를 단 형식과 멤버([GeneratedCode]), 본문이 없는 메서드(abstract, extern), 자신을 다시 부를 수 없는 메서드
/// ([UnmanagedCallersOnly], __arglist), COM 생성기가 쓴 file 형식(<see cref="IsForCom"/>), await가 쓰는데 이미 끝난 것으로 답할 길이 없는 것(<see cref="IsKept"/>).</item>
/// <item>어셈블리 이름, 버전, 형식과 메서드의 서명은 그대로라 테스트 어셈블리를 다시 빌드하지 않고 바꿔 넣을 수 있다.</item>
/// </list>
/// </summary>
internal static partial class EngineStubs
{
    /// <summary>모든 본문이 반환 형식의 빈 값을 돌려주는 stub의 이름.</summary>
    public const string Default = "default";

    /// <summary>부호 있는 수(sbyte, short, int, long, nint, float, double, decimal과 그 Nullable, Task, ValueTask)는 -1을, 나머지는 빈 값을 돌려주는 stub의 이름.</summary>
    public const string Negative = "negative";

    /// <summary>제품 어셈블리 <paramref name="product"/>(PE 바이트)에서 stub 묶음을 만든다. 같은 바이트면 늘 같은 이름, 같은 순서, 같은 바이트다.</summary>
    /// <param name="definitions">제품이 쓰는 다른 어셈블리의 정의. 없으면 .NET의 것만 안다.</param>
    /// <param name="tellsRun">틀린 본문이 돌 때마다 <see cref="WrongCode.HasRun"/>에 적게 한다. 이 CLI가 띄운 프로세스에서만 돌 수 있다.</param>
    public static IReadOnlyList<EngineStub> Of(IReadOnlyList<byte[]> product, Definitions? definitions = null, bool tellsRun = false)
    {
        ArgumentNullException.ThrowIfNull(product);
        var (makeable, parents) = (Makeable(product), Parents(product));
        definitions ??= new(Definitions.Shared);
        List<(StubbedAssembly Default, StubbedAssembly Negative, bool Changed, bool Signed)> made = [.. product.Select(image => Make(image, makeable, parents, definitions, tellsRun))];
        List<EngineStub> stubs = [];
        if (made.Any(m => m.Changed)) stubs.Add(new(Default, [.. made.Select(m => m.Default)]));
        if (made.Any(m => m.Signed)) stubs.Add(new(Negative, [.. made.Select(m => m.Negative)]));
        return stubs;
    }

    /// <summary>어셈블리마다 틀리게 할 메서드.</summary>
    internal static IReadOnlyList<IReadOnlyList<MethodDefinitionHandle>> WrittenIn(IReadOnlyList<byte[]> product, Definitions? definitions = null)
    {
        var (makeable, parents) = (Makeable(product), Parents(product));
        return
        [
            .. product.Select(image =>
            {
                using var pe = new PEReader(new MemoryStream(image, writable: false));
                return (MethodDefinitionHandle[])[.. Written(pe.GetMetadataReader(), makeable, parents, definitions ?? new(Definitions.Shared)).Select(static w => w.Method)];
            }),
        ];
    }

    /// <summary>어셈블리 하나의 두 stub과, 바꾼 본문이 있는지, 두 stub이 다른지.</summary>
    static (StubbedAssembly Default, StubbedAssembly Negative, bool Changed, bool Signed) Make(byte[] image, HashSet<string> makeable, Dictionary<string, List<string>> parents, Definitions definitions, bool tellsRun)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        var reader = pe.GetMetadataReader();
        var name = reader.GetString(reader.GetAssemblyDefinition().Name);
        var written = Written(reader, makeable, parents, definitions);
        var signed = false;
        StubbedAssembly Stub(bool negative)
        {
            var stub = new StubImage(image, pe) { TellsRun = tellsRun };
            foreach (var (method, tellsEnd) in written) signed |= new StubBody(reader, stub, method, negative, definitions) { Pe = pe, TellsEnd = tellsEnd }.Write(stub);
            return new(name, stub.Build());
        }

        var zero = written.Count == 0 ? new(name, image) : Stub(negative: false);
        return (zero, signed ? Stub(negative: true) : zero, written.Count > 0, signed);
    }

    /// <summary>생성자 없이 객체를 만들 수 있는 제품의 클래스(<see cref="IsMakeable"/>). 이름은 <see cref="NameOf(MetadataReader, EntityHandle)"/>이다.</summary>
    static HashSet<string> Makeable(IReadOnlyList<byte[]> product)
    {
        HashSet<string> names = [with(StringComparer.Ordinal)];
        foreach (var image in product)
        {
            using var pe = new PEReader(new MemoryStream(image, writable: false));
            var reader = pe.GetMetadataReader();
            foreach (var handle in reader.TypeDefinitions)
                if (IsMakeable(reader, handle)) names.Add(NameOf(reader, handle));
        }

        return names;
    }

    /// <summary>생성자 없이 객체를 만들 수 있는 클래스인가: 인터페이스, 구조체, 추상 클래스, 대리자가 아닌 것.</summary>
    internal static bool IsMakeable(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        return (type.Attributes & (TypeAttributes.Interface | TypeAttributes.Abstract)) == 0
            && !(type.BaseType is { IsNil: false, Kind: HandleKind.TypeReference } parent && Unscoped(NameOf(reader, parent)) is "System.ValueType" or "System.Enum" or "System.MulticastDelegate");
    }

    /// <summary>제품의 형식마다 그것이 곧장 물려받은 것(기반 형식과 인터페이스)의 이름. 이름은 <see cref="NameOf(MetadataReader, EntityHandle)"/>이다.</summary>
    static Dictionary<string, List<string>> Parents(IReadOnlyList<byte[]> product)
    {
        Dictionary<string, List<string>> parents = [with(StringComparer.Ordinal)];
        foreach (var image in product)
        {
            using var pe = new PEReader(new MemoryStream(image, writable: false));
            var reader = pe.GetMetadataReader();
            foreach (var handle in reader.TypeDefinitions)
            {
                var type = reader.GetTypeDefinition(handle);
                parents[NameOf(reader, handle)] = [NameOf(reader, type.BaseType), .. type.GetInterfaceImplementations().Select(i => NameOf(reader, reader.GetInterfaceImplementation(i).Interface))];
            }
        }

        return parents;
    }

    /// <summary>형식이 .NET의 이 인터페이스들 가운데 하나를 구현하는가. 제품의 다른 형식에서 물려받은 것도 찾는다.</summary>
    static bool Implements(Dictionary<string, List<string>> parents, string type, params ReadOnlySpan<string> interfaces)
    {
        if (interfaces.Contains(Unscoped(type))) return true;
        foreach (var parent in parents.GetValueOrDefault(type) ?? [])
            if (Implements(parents, parent, interfaces)) return true;
        return false;
    }

    /// <summary>어셈블리를 뺀 이름.</summary>
    internal static string Unscoped(string name) => name[(name.IndexOf('!') + 1)..];

    /// <summary>형식의 이름: 어셈블리!네임스페이스.바깥+안. 제네릭은 형식 인자를 뺀 이름이다. 제품 어셈블리끼리 서로의 형식을 알아보는 데 쓴다. 알 수 없으면 빈 문자열이다.</summary>
    internal static string NameOf(MetadataReader reader, EntityHandle handle)
    {
        if (handle.IsNil) return "";
        if (handle.Kind == HandleKind.TypeDefinition)
        {
            var type = reader.GetTypeDefinition((TypeDefinitionHandle)handle);
            return type.GetDeclaringType() is { IsNil: false } outer
                ? NameOf(reader, outer) + "+" + reader.GetString(type.Name)
                : reader.GetString(reader.GetAssemblyDefinition().Name) + "!" + reader.GetString(type.Namespace) + "." + reader.GetString(type.Name);
        }

        if (handle.Kind == HandleKind.TypeSpecification) return reader.GetBlobBytes(reader.GetTypeSpecification((TypeSpecificationHandle)handle).Signature) is [0x15, _, .. var open] ? NameOf(reader, StubBody.Named(open)) : "";
        if (handle.Kind != HandleKind.TypeReference) return "";
        var reference = reader.GetTypeReference((TypeReferenceHandle)handle);
        return reference.ResolutionScope.Kind switch
        {
            HandleKind.TypeReference => NameOf(reader, reference.ResolutionScope) + "+" + reader.GetString(reference.Name),
            HandleKind.AssemblyReference => reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name) + "!"
                + reader.GetString(reference.Namespace) + "." + reader.GetString(reference.Name),
            _ => "",
        };
    }

    /// <summary>컴파일러나 다른 생성기가 만든 형식(상태 기계, 람다의 닫힘 등)인가. 그 안에 든 형식도 그렇다.</summary>
    internal static bool IsGenerated(MetadataReader reader, TypeDefinitionHandle handle)
    {
        for (var at = handle; !at.IsNil; at = reader.GetTypeDefinition(at).GetDeclaringType())
        {
            var type = reader.GetTypeDefinition(at);
            if ((reader.GetString(type.Name) is ['<', ..] and var name && (!IsFileLocal(name) || IsForCom(reader, type))) || IsMarkedGenerated(reader, type.GetCustomAttributes())) return true;
        }

        return false;
    }

    /// <summary>C#의 file 형식인가. 사용자가 쓴 것이지만 컴파일러가 `<파일 이름>F<해시 64자리>__이름`으로 적는다.</summary>
    static bool IsFileLocal(string name) =>
        name.IndexOf('>') is var end && name.Length > end + 68 && name[end + 1] == 'F' && !name.AsSpan(end + 2, 64).ContainsAnyExcept("0123456789ABCDEF") && name.AsSpan(end + 66).StartsWith("__");

    /// <summary>
    /// COM 생성기([GeneratedComInterface], [GeneratedComClass])가 쓴 file 형식인가. 표시([GeneratedCode])가 없는 멤버가 있어서, 런타임이 COM 객체를 만들 때 묻는 인터페이스나 특성으로 알아본다. 그 멤버가 비면 객체를 COM으로
    /// 내보내거나 받는 일이 예외로 끝난다.
    /// </summary>
    static bool IsForCom(MetadataReader reader, TypeDefinition type) =>
        type.GetInterfaceImplementations().Select(i => NameOf(reader, reader.GetInterfaceImplementation(i).Interface))
            .Any(static name => Unscoped(name) is "System.Runtime.InteropServices.Marshalling.IComExposedClass" or "System.Runtime.InteropServices.Marshalling.IIUnknownInterfaceType")
        || type.GetCustomAttributes().Any(a => AttributeType(reader, reader.GetCustomAttribute(a)) == ("System.Runtime.InteropServices", "DynamicInterfaceCastableImplementationAttribute"));

    /// <summary>틀리게 할 메서드와, 그것이 기다리는 일이 끝났는지 답하는 것(<see cref="TellsEnd"/>)인가.</summary>
    static List<(MethodDefinitionHandle Method, bool TellsEnd)> Written(MetadataReader reader, HashSet<string> makeable, Dictionary<string, List<string>> parents, Definitions definitions)
    {
        var generated = GeneratedAccessors(reader);
        List<(MethodDefinitionHandle, bool)> written = [];
        foreach (var type in reader.TypeDefinitions)
        {
            var (isWritten, name) = (!IsGenerated(reader, type), NameOf(reader, type));
            var isAwaiter = IsAwaiter(parents, name);
            var isSource = Implements(parents, name, "System.Threading.Tasks.Sources.IValueTaskSource", "System.Threading.Tasks.Sources.IValueTaskSource`1");
            foreach (var handle in reader.GetTypeDefinition(type).GetMethods())
            {
                var method = reader.GetMethodDefinition(handle);
                if (method.RelativeVirtualAddress == 0 || (method.ImplAttributes & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL || !CanCallItself(reader, method)) continue;
                // 자동 속성으로 쓴 IsCompleted는 컴파일러가 만든 접근자지만, 그것을 참으로 바꾸는 제품 메서드도 비어 있다.
                var tellsEnd = isWritten && !generated.Contains(handle) && TellsEnd(reader, method, isAwaiter, isSource);
                if (tellsEnd || (IsOwn(reader, type, isWritten, handle, generated) && !IsKept(reader, method, isAwaiter, isSource, makeable, parents, definitions))) written.Add((handle, tellsEnd));
            }
        }

        return written;
    }

    /// <summary>사용자가 쓴 메서드이거나, 틀리게 하지 않는 시작 코드 안에 쓴 람다인가. <paramref name="isWritten"/>은 그 형식이 사용자가 쓴 것인가다.</summary>
    static bool IsOwn(MetadataReader reader, TypeDefinitionHandle type, bool isWritten, MethodDefinitionHandle handle, HashSet<MethodDefinitionHandle> generated)
    {
        var method = reader.GetMethodDefinition(handle);
        var name = reader.GetString(method.Name);
        return (isWritten && name is not (".ctor" or ".cctor" or ['<', ..]) && !IsMarkedGenerated(reader, method.GetCustomAttributes()) && !generated.Contains(handle)) || IsInStart(reader, type, name);
    }

    /// <summary>본문이 있는 이 제품 메서드를 틀리게 하는가. 원래대로 두는 것(<see cref="IsKept"/>)은 가리지 않는다: 그 답을 만드는 것으로 보아도 더 살필 뿐이다.</summary>
    /// <param name="generated">이 어셈블리에서 생성기가 만든 접근자(<see cref="GeneratedAccessors"/>).</param>
    internal static bool IsWrong(MetadataReader reader, MethodDefinitionHandle handle, HashSet<MethodDefinitionHandle> generated)
    {
        var method = reader.GetMethodDefinition(handle);
        var type = method.GetDeclaringType();
        return CanCallItself(reader, method) && IsOwn(reader, type, !IsGenerated(reader, type), handle, generated);
    }

    static bool IsAwaiter(Dictionary<string, List<string>> parents, string type) =>
        Implements(parents, type, "System.Runtime.CompilerServices.INotifyCompletion", "System.Runtime.CompilerServices.ICriticalNotifyCompletion");

    /// <summary>
    /// 기다리는 일이 끝났는지 답하는 메서드인가: 제품이 쓴 awaiter(INotifyCompletion)의 IsCompleted와 작업의 원천(IValueTaskSource)의 GetStatus. 이것들은 늘 끝났다고 답한다(true, Succeeded). 그 일을 끝내는 제품 메서드도 비어 있어,
    /// 아니라고 답하면 아무도 기다리는 쪽을 깨우지 않는다. 기다린 답을 주는 GetResult는 여느 메서드처럼 틀린다. 값이 없어도 그렇다: 기다린 일이 실패했는지가 답이다.
    /// </summary>
    static bool TellsEnd(MetadataReader reader, MethodDefinition method, bool isAwaiter, bool isSource)
    {
        if (!(isAwaiter || isSource) || method.Attributes.HasFlag(MethodAttributes.Static)) return false;
        var (returned, parameters) = StubBody.TypesOf(reader, method);
        return (isAwaiter && PlainName(reader, method) == "get_IsCompleted" && returned is [0x02] && parameters.Count == 0)
            || (isSource && PlainName(reader, method) == "GetStatus" && parameters is [[0x06]] && Unscoped(StubBody.NameOf(reader, returned)) == "System.Threading.Tasks.Sources.ValueTaskSourceStatus");
    }

    /// <summary>
    /// 원래대로 두는 메서드인가. 기다리는 쪽이 쓰는데 이미 끝난 것으로 답할 길이 없는 것이라, 비우면 기다림이 끝나지 않거나 단언 앞에서 예외가 난다. 이름만 같고 서명이 다른 것은 여느 메서드다.
    /// <list type="bullet">
    /// <item>awaiter와 작업의 원천의 OnCompleted: 이을 일을 버리면 아무도 그것을 하지 않는다. await는 이미 끝난 것에는 이것을 부르지 않으므로, 스스로 부르는 코드만 쓴다.</item>
    /// <item>awaiter를 만들 줄 모르는 GetAwaiter(<see cref="IsUnmade"/>).</item>
    /// <item>WPF의 Dispatcher.Yield의 답이나 그 awaiter를 주는 메서드: 그 기본값은 늘 끝나지 않았다고 답하고, 이을 일을 받으면 예외를 던진다.</item>
    /// </list>
    /// </summary>
    static bool IsKept(MetadataReader reader, MethodDefinition method, bool isAwaiter, bool isSource, HashSet<string> makeable, Dictionary<string, List<string>> parents, Definitions definitions)
    {
        var (returned, parameters) = StubBody.TypesOf(reader, method);
        if (Unscoped(StubBody.NameOf(reader, returned)) is "System.Windows.Threading.DispatcherPriorityAwaitable" or "System.Windows.Threading.DispatcherPriorityAwaiter") return true;
        var isInstance = !method.Attributes.HasFlag(MethodAttributes.Static);
        return PlainName(reader, method) switch
        {
            // 정적인 것은 확장 메서드다.
            "GetAwaiter" => parameters.Count == (isInstance ? 0 : 1) && IsUnmade(reader, returned, makeable, parents, definitions),
            "OnCompleted" or "UnsafeOnCompleted" when isInstance && returned is [0x01] =>
                (isAwaiter && parameters is [var next] && Unscoped(StubBody.NameOf(reader, next)) == "System.Action") || (isSource && parameters is [_, [0x1C], [0x06], _]),
            _ => false,
        };
    }

    /// <summary>이미 끝난 것을 만들 줄 모르는 awaiter인가: 형식 변수, 패키지의 형식, 제품의 인터페이스와 추상 클래스.</summary>
    static bool IsUnmade(MetadataReader reader, byte[] type, HashSet<string> makeable, Dictionary<string, List<string>> parents, Definitions definitions)
    {
        if (type[0] is 0x13 or 0x1E) return true; // T
        if (StubBody.NameOf(reader, type) is not { Length: > 0 } name) return false;
        byte[] plain = type[0] == 0x15 ? type[1..] : type; // 클래스(0x12)인지 구조체인지와 그 이름
        if (!parents.ContainsKey(name)) return StubBody.Named(plain.AsSpan(1)) is { Kind: HandleKind.TypeReference } named && definitions.EmptySourceOf(reader, (TypeReferenceHandle)named) is null;
        return plain[0] == 0x12 && !makeable.Contains(name) && IsAwaiter(parents, name);
    }

    /// <summary>메서드의 이름. 명시적으로 구현한 것의 이름 앞에 붙는 인터페이스는 뺀다.</summary>
    static string PlainName(MetadataReader reader, MethodDefinition method) => reader.GetString(method.Name).Split('.')[^1];

    /// <summary>
    /// 생성자, 정적 생성자, 최상위 문 안에 쓴 람다나 지역 함수인가. 그 셋은 틀리게 하지 않지만, 이것들은 나중에 따로 불리는 사용자의 코드다(최소 API의 처리기, 필드에 담은 규칙). 컴파일러는
    /// `<.ctor>b__0_0`처럼 이름 짓고 자기가 만들었다는 표시를 단다. 다른 메서드 안의 람다는 그 메서드가 틀리므로 그대로 둔다.
    /// </summary>
    static bool IsInStart(MetadataReader reader, TypeDefinitionHandle type, string name)
    {
        var from = name.StartsWith("<.ctor>", StringComparison.Ordinal) ? 7 : name.StartsWith("<.cctor>", StringComparison.Ordinal) ? 8 : name.StartsWith("<<Main>$>", StringComparison.Ordinal) ? 9 : 0;
        if (from == 0 || !(name.AsSpan(from).StartsWith("b__") || name.AsSpan(from).StartsWith("g__"))) return false;
        // 최상위 문의 형식(Program)은 컴파일러가 만든 것이다.
        if (from == 9) return true;
        while (reader.GetString(reader.GetTypeDefinition(type).Name).StartsWith("<>c", StringComparison.Ordinal)) type = reader.GetTypeDefinition(type).GetDeclaringType();
        return !IsGenerated(reader, type);
    }

    /// <summary>자신을 다시 불러 원래 본문을 돌릴 수 있는가. 네이티브 코드만 부르는 것은 부르면 프로세스가 끝나고, 인자의 수가 정해지지 않은 것(__arglist)은 받은 인자를 넘겨줄 수 없다.</summary>
    static bool CanCallItself(MetadataReader reader, MethodDefinition method) =>
        reader.GetBlobReader(method.Signature).ReadSignatureHeader().CallingConvention != SignatureCallingConvention.VarArgs
        && !method.GetCustomAttributes().Any(a => AttributeType(reader, reader.GetCustomAttribute(a)) == ("System.Runtime.InteropServices", "UnmanagedCallersOnlyAttribute"));

    /// <summary>생성기가 만든 속성과 이벤트의 접근자. 표시는 속성이나 이벤트에만 있다([GeneratedRegex]의 속성 등).</summary>
    internal static HashSet<MethodDefinitionHandle> GeneratedAccessors(MetadataReader reader)
    {
        HashSet<MethodDefinitionHandle> found = [];
        foreach (var property in reader.PropertyDefinitions.Select(reader.GetPropertyDefinition).Where(p => IsMarkedGenerated(reader, p.GetCustomAttributes())))
            found.UnionWith([property.GetAccessors().Getter, property.GetAccessors().Setter]);
        foreach (var made in reader.EventDefinitions.Select(reader.GetEventDefinition).Where(e => IsMarkedGenerated(reader, e.GetCustomAttributes())))
            found.UnionWith([made.GetAccessors().Adder, made.GetAccessors().Remover, made.GetAccessors().Raiser]);
        return found;
    }

    static bool IsMarkedGenerated(MetadataReader reader, CustomAttributeHandleCollection attributes)
    {
        foreach (var handle in attributes)
        {
            if (AttributeType(reader, reader.GetCustomAttribute(handle)) is ("System.Runtime.CompilerServices", "CompilerGeneratedAttribute") or ("System.CodeDom.Compiler", "GeneratedCodeAttribute"))
                return true;
        }

        return false;
    }

    /// <summary>특성의 형식(네임스페이스, 이름). 다른 어셈블리의 형식만 안다. 그 밖에는 빈 이름이다.</summary>
    internal static (string Namespace, string Name) AttributeType(MetadataReader reader, CustomAttribute attribute)
    {
        if (attribute.Constructor.Kind != HandleKind.MemberReference) return ("", "");
        var parent = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
        if (parent.Kind != HandleKind.TypeReference) return ("", "");
        var type = reader.GetTypeReference((TypeReferenceHandle)parent);
        return (reader.GetString(type.Namespace), reader.GetString(type.Name));
    }
}

/// <summary>
/// 메서드 하나의 stub 본문: out 인자에 빈 값을 두고 반환 형식의 빈 값이나 -1을 돌려준다. 형식은 메서드 서명의 바이트 그대로 다룬다(II.23.2). 기본값은 초기화한
/// 지역 변수를 읽어 만들므로 어떤 형식(제네릭 T, ref struct, 포인터)이든 같은 방법이다. ref 반환은 빈 값을 담은 새 자리를 가리킨다. 배열에 담을 수 없는 형식(ref struct)이면 null 참조라, 읽으면
/// NullReferenceException이다.
/// </summary>
internal sealed partial class StubBody(MetadataReader reader, ITokens image, MethodDefinitionHandle handle, bool negative, Definitions definitions)
{
    const string Generic = "System.Collections.Generic", Tasks = "System.Threading.Tasks", Compiler = "System.Runtime.CompilerServices";

    /// <summary>
    /// 빈 컬렉션을 대신 돌려줄 인터페이스와 그 컬렉션. 형식 인자는 그대로 옮긴다. 형식 인자가 없는 인터페이스는 object의 빈 목록이다.
    /// </summary>
    static readonly Dictionary<string, string> Implementations = new(StringComparer.Ordinal)
    {
        [Generic + ".IEnumerable`1"] = "List`1",
        [Generic + ".ICollection`1"] = "List`1",
        [Generic + ".IList`1"] = "List`1",
        [Generic + ".IReadOnlyCollection`1"] = "List`1",
        [Generic + ".IReadOnlyList`1"] = "List`1",
        [Generic + ".ISet`1"] = "HashSet`1",
        [Generic + ".IReadOnlySet`1"] = "HashSet`1",
        [Generic + ".IDictionary`2"] = "Dictionary`2",
        [Generic + ".IReadOnlyDictionary`2"] = "Dictionary`2",
        ["System.Collections.IEnumerable"] = "List`1",
        ["System.Collections.ICollection"] = "List`1",
        ["System.Collections.IList"] = "List`1",
        ["System.Collections.IDictionary"] = "Dictionary`2",
    };

    /// <summary>인자 없는 공개 생성자가 빈 컬렉션을 만드는 프레임워크의 클래스.</summary>
    static readonly HashSet<string> Collections =
    [
        with(StringComparer.Ordinal), Generic + ".List`1", Generic + ".Dictionary`2", Generic + ".HashSet`1", Generic + ".Queue`1", Generic + ".Stack`1", Generic + ".LinkedList`1",
        Generic + ".SortedSet`1", Generic + ".SortedDictionary`2", Generic + ".SortedList`2", Generic + ".OrderedDictionary`2", Generic + ".PriorityQueue`2", "System.Collections.ObjectModel.Collection`1",
        "System.Collections.ObjectModel.ObservableCollection`1", "System.Collections.Concurrent.ConcurrentBag`1", "System.Collections.Concurrent.ConcurrentDictionary`2",
        "System.Collections.Concurrent.ConcurrentQueue`1", "System.Collections.Concurrent.ConcurrentStack`1", "System.Collections.ArrayList", "System.Collections.Hashtable",
    ];

    /// <summary>
    /// 작업에서 얻는 .NET의 await 도구와, 그 작업과 멤버. 값이 없는 ValueTask의 도구와 Task.Yield()의 답은 없다: 그 기본값이 그대로 끝나는 것이다.
    /// </summary>
    static readonly Dictionary<string, (string Work, string Member)> Waits = new(StringComparer.Ordinal)
    {
        ["TaskAwaiter"] = ("Task", "GetAwaiter"),
        ["TaskAwaiter`1"] = ("Task`1", "GetAwaiter"),
        ["ValueTaskAwaiter`1"] = ("ValueTask`1", "GetAwaiter"),
        ["ConfiguredTaskAwaitable"] = ("Task", "ConfigureAwait"),
        ["ConfiguredTaskAwaitable`1"] = ("Task`1", "ConfigureAwait"),
        ["ConfiguredValueTaskAwaitable`1"] = ("ValueTask`1", "ConfigureAwait"),
    };

    const byte Void = 0x01, ByRef = 0x10, ValueType = 0x11, Class = 0x12, TypeVariable = 0x13, GenericInstance = 0x15, MethodVariable = 0x1E, RequiredModifier = 0x1F, OptionalModifier = 0x20;

    readonly byte[] signature = reader.GetBlobBytes(reader.GetMethodDefinition(handle).Signature);
    readonly List<byte> code = [];
    readonly List<byte[]> locals = [];
    public PEReader? Pe { get; init; }

    /// <summary>기다리는 일이 끝났는지 답하는 메서드(<see cref="EngineStubs.TellsEnd"/>)인가. 그러면 빈 값이 아니라 끝났다고 답한다.</summary>
    public bool TellsEnd { get; init; }

    byte[] localsBefore = [];
    int countBefore;

    /// <summary>negative가 만드는 물건의 멤버가 default의 것과 다른 수를 낸다.</summary>
    bool differs;

    /// <summary>빈 배열 하나를 만들며 한꺼번에 쌓는 차원의 수.</summary>
    int depth;

    /// <summary><paramref name="to"/>의 본문을 바꾼다. negative가 default와 다른 값을 돌려주는 메서드이면 참이다.</summary>
    public bool Write(StubImage to)
    {
        var definition = reader.GetMethodDefinition(handle);
        var body = Pe!.GetMethodBody(definition.RelativeVirtualAddress);
        (localsBefore, countBefore) = LocalsOf(reader, body);
        var (returned, types) = TypesOf(reader, definition);
        if (MethodPlace is not null && !TellsEnd) ReadReceived(definition, types);
        var awaited = PushAnswer(definition, returned, types);
        var value = awaited ?? returned;
        if (MethodPlace is not null && !TellsEnd) ChangeReceived(definition, body, types, value is [Void] || IsNamed(value, Tasks, "Task") || IsNamed(value, Tasks, "ValueTask"));
        code.Add(0x2A); // ret
        to.Prepend(handle, body, [.. code], depth, locals, localsBefore, countBefore, AnswerOf(definition, returned, types, awaited));
        return differs || IsSigned(returned);
    }

    /// <summary>out 인자를 채우고 답을 쌓는다. 런타임이 async를 맡는 메서드면 그 작업이 담는 값의 형식을 돌려준다.</summary>
    byte[]? PushAnswer(MethodDefinition definition, byte[] returned, List<byte[]> types)
    {
        foreach (var (at, target) in OutsOf(reader, definition, types)) Clear(at + ((signature[0] & 0x20) != 0 ? 1 : 0), target);

        // 런타임이 async를 맡는 메서드의 본문은 작업이 아니라 그 값을 돌려준다.
        var async = ((int)definition.ImplAttributes & 0x2000) != 0;
        var value = async ? Argument(returned, "System.Threading.Tasks", "Task`1") ?? Argument(returned, "System.Threading.Tasks", "ValueTask`1") ?? [Void] : returned;
        if (TellsEnd) code.Add(0x17); // true이고 ValueTaskSourceStatus.Succeeded다
        else if (value is not [Void]) Push(value, negative);
        return async ? value : null;
    }

    /// <summary>out 인자마다 그 차례와 형식.</summary>
    static IEnumerable<(int At, byte[] Type)> OutsOf(MetadataReader reader, MethodDefinition method, List<byte[]> types) => method.GetParameters().Select(reader.GetParameter)
        .Where(static one => one.SequenceNumber > 0 && (one.Attributes & (ParameterAttributes.In | ParameterAttributes.Out)) == ParameterAttributes.Out)
        .Select(one => (At: one.SequenceNumber - 1, Type: types[one.SequenceNumber - 1])).Where(static one => one.Type[0] == ByRef).Select(static one => (one.At, one.Type[1..]));

    /// <summary>메서드가 답으로 주는 형식들: 돌려주는 것이 맨 앞이고, 나머지는 out 인자의 것이다.</summary>
    internal static List<byte[]> AnswersOf(MetadataReader reader, MethodDefinition method)
    {
        var (returned, types) = TypesOf(reader, method);
        return [returned, .. OutsOf(reader, method, types).Select(static one => one.Type)];
    }

    /// <summary>
    /// 답의 형식에서, 빈 값을 만들면 물건이 생기는 형식들의 정의나 참조(형식 인자까지). 배열과 컬렉션은 비어 있으므로 원소의 형식은 <paramref name="isMade"/>가 거짓이다: 적기만 한다.
    /// </summary>
    internal static IEnumerable<(EntityHandle Type, bool IsMade)> MadeIn(MetadataReader reader, byte[] type, bool isMade = true)
    {
        switch (type[0])
        {
            case ByRef or 0x1D or 0x0F or 0x45:
                return MadeIn(reader, type[1..], isMade && type[0] is ByRef or 0x45);
            case 0x14:
                return MadeIn(reader, type[1..], isMade: false);
            case RequiredModifier or OptionalModifier:
                var after = 1;
                Number(type, ref after);
                return MadeIn(reader, type[after..], isMade);
            case Class or ValueType:
                return [(Named(type.AsSpan(1)), isMade)];
            case GenericInstance:
                var named = Named(type.AsSpan(2));
                var name = named.Kind == HandleKind.TypeReference ? EngineStubs.Unscoped(EngineStubs.NameOf(reader, named)) : "";
                var isHeld = isMade && !(Implementations.ContainsKey(name) || Collections.Contains(name) || name is Generic + ".IEnumerator`1" or Generic + ".IAsyncEnumerable`1" or Generic + ".IAsyncEnumerator`1" || name.StartsWith("System.Collections.Immutable.", StringComparison.Ordinal));
                List<(EntityHandle, bool)> found = [(named, isMade)];
                var at = ArgumentsAt(type);
                for (var left = Number(type, ref at); left > 0; left--) found.AddRange(MadeIn(reader, Type(type, ref at), isHeld));
                return found;
            default:
                return [];
        }
    }

    /// <summary>지역 변수들의 서명과 그 수.</summary>
    internal static (byte[] Locals, int Count) LocalsOf(MetadataReader reader, MethodBodyBlock body)
    {
        if (body.LocalSignature.IsNil) return ([], 0);
        var before = reader.GetBlobBytes(reader.GetStandaloneSignature(body.LocalSignature).Signature);
        var start = 1;
        var count = Number(before, ref start);
        return (before[start..], count);
    }

    /// <summary>메서드가 돌려주는 형식과 받는 형식들.</summary>
    internal static (byte[] Returned, List<byte[]> Parameters) TypesOf(MetadataReader reader, MethodDefinition method)
    {
        var signature = reader.GetBlobBytes(method.Signature);
        var at = 1;
        if ((signature[0] & 0x10) != 0) Number(signature, ref at);
        var count = Number(signature, ref at);
        var returned = Type(signature, ref at);
        List<byte[]> parameters = [];
        for (var i = 0; i < count; i++) parameters.Add(Type(signature, ref at));
        return (returned, parameters);
    }

    /// <summary>형식의 이름(<see cref="EngineStubs.NameOf"/>). 이름 있는 형식이 아니면 빈 문자열이다.</summary>
    internal static string NameOf(MetadataReader reader, byte[] type) =>
        type[0] is Class or ValueType or GenericInstance ? EngineStubs.NameOf(reader, Named(type.AsSpan(type[0] == GenericInstance ? 2 : 1))) : "";

    /// <summary>형식 인자가 하나인 제네릭 형식의 그 인자.</summary>
    internal static byte[] OnlyArgument(byte[] type) => type[(ArgumentsAt(type) + 1)..];

    static byte[] Variables(byte kind, int count) => [.. Compressed(count), .. Enumerable.Range(0, count).SelectMany(i => (byte[])[kind, .. Compressed(i)])];

    /// <summary>제네릭 형식이 자기 안에서 자신을 가리키는 서명: 형식 인자가 제 형식 변수다.</summary>
    internal static byte[] Itself(MetadataReader reader, TypeDefinitionHandle handle, int arguments)
    {
        var type = reader.GetTypeDefinition(handle);
        var value = !type.BaseType.IsNil && EngineStubs.NameOf(reader, type.BaseType).EndsWith("!System.ValueType", StringComparison.Ordinal);
        return [GenericInstance, value ? ValueType : Class, .. Compressed(MetadataTokens.GetRowNumber(handle) << 2), .. Variables(TypeVariable, arguments)];
    }

    /// <summary>답만 바꿀 때 쓸 것. 인터페이스의 정적 가상 메서드도 본문이 있으면 constrained 없이 자신을 부를 수 있다: 런타임은 추상인 것만 막는다.</summary>
    StubImage.Answer AnswerOf(MethodDefinition definition, byte[] returned, List<byte[]> types, byte[]? awaited)
    {
        var owner = reader.GetTypeDefinition(definition.GetDeclaringType());
        var self = MetadataTokens.GetToken(handle);
        if (owner.GetGenericParameters().Count is > 0 and var outer)
            self = image.MemberRef(image.TypeSpec(Itself(reader, definition.GetDeclaringType(), outer)), reader.GetString(definition.Name), signature);

        if (definition.GetGenericParameters().Count is > 0 and var inner) self = image.MethodSpec(self, [0x0A, .. Variables(MethodVariable, inner)]);
        var instance = (signature[0] & 0x20) != 0 ? 1 : 0;
        // out은 stub의 값이 지우고, in은 아무도 바꾸지 않는다. 둘 다 적은 것([In, Out] ref)은 보통의 ref다. 로컬 함수가 바깥 변수에 남긴 것은 답이 아니라 한 일이므로 되돌리지 않는다.
        HashSet<int> fixed_ = [.. definition.GetParameters().Select(reader.GetParameter).Where(p => (p.Attributes & (ParameterAttributes.In | ParameterAttributes.Out)) is ParameterAttributes.In or ParameterAttributes.Out).Select(p => p.SequenceNumber - 1)];
        List<(int, int, byte[])> saves = [.. types.Index().Where(t => t.Item is [ByRef, .. var place] && !fixed_.Contains(t.Index) && !IsClosure(place)).Select(t => (t.Index + instance, TokenOf(t.Item[1..]), t.Item[1..]))];
        var later = IsNamed(returned, "System.Threading.Tasks", "Task") || IsNamed(returned, "System.Threading.Tasks", "ValueTask")
            || Argument(returned, "System.Threading.Tasks", "Task`1") is not null || Argument(returned, "System.Threading.Tasks", "ValueTask`1") is not null;
        if (awaited is not null)
        {
            // 런타임이 맡는 async의 본문은 값을 돌려준다. 자신이 돌려준 작업을 여기서 기다린다: AsyncHelpers.Await
            var helpers = Framework("System.Runtime.CompilerServices", "AsyncHelpers");
            var wait = awaited is [Void] ? image.MemberRef(helpers, "Await", [0x00, 0x01, Void, .. returned])
                : image.MethodSpec(image.MemberRef(helpers, "Await", [0x10, 0x01, 0x01, MethodVariable, 0x00, .. returned[..^awaited.Length], MethodVariable, 0x00]), [0x0A, 0x01, .. awaited]);
            return new(self, types.Count + instance, awaited, 0, false, saves, wait, awaited is [Void]);
        }

        return new(self, types.Count + instance, returned, later ? TokenOf(returned) : 0, later, saves,
            Silent: returned is [Void] || IsNamed(returned, "System.Threading.Tasks", "Task") || IsNamed(returned, "System.Threading.Tasks", "ValueTask"));
    }

    /// <summary>out 인자: ldarg, 빈 값, stobj. 반환값과 같은 빈 값이고, 수는 negative에서도 0이다.</summary>
    void Clear(int argument, byte[] type)
    {
        code.AddRange([0xFE, 0x09, (byte)argument, (byte)(argument >> 8)]); // ldarg
        Push(type, minus: false);
        Emit([0x81], TokenOf(type)); // stobj
    }

    /// <summary>
    /// 값 하나를 쌓는다. Task와 ValueTask는 그 값으로 끝난 작업이고 Nullable은 그 값을 담은 것이다. <paramref name="minus"/>면 부호 있는 수(와 그 Nullable, 그것을 담은 작업)는 -1이다.
    /// </summary>
    void Push(byte[] type, bool minus)
    {
        if (type is [ByRef, .. var place] && IsByRefLike(place) == false)
        {
            // 칸이 하나인 새 배열의 자리: 읽으면 빈 값이고 쓴 것은 아무도 보지 않는다. 배열에 담지 못할 수 있으면 하지 않는다: 원래 본문까지 돌지 못한다.
            var token = TokenOf(place);
            code.Add(0x17);
            Emit([0x8D], token); // newarr
            code.AddRange([0x25, 0x16]); // dup, 0
            Push(place, minus);
            Emit([0xA4], token); // stelem
            code.Add(0x16);
            Emit([0x8F], token); // ldelema
            return;
        }

        if ((Argument(type, Generic, "IAsyncEnumerable`1") ?? Argument(type, Generic, "IAsyncEnumerator`1")) is { } item && IsByRefLike(item) != true)
        {
            var many = PushNone(item);
            byte[] cancel = [ValueType, .. Coded(Framework("System.Threading", "CancellationToken"))];
            if (IsReference(type.AsSpan(2), Generic, "IAsyncEnumerable`1"))
            {
                Scramble(type);
                return;
            }

            LoadDefault(cancel);
            Emit([0x6F], image.MemberRef(image.TypeSpec([.. many, .. item]), "GetAsyncEnumerator", [0x20, 0x01, GenericInstance, Class, .. Coded(Framework(Generic, "IAsyncEnumerator`1")), 0x01, TypeVariable, 0x00, .. cancel]));
            return;
        }

        if (IsNamed(type, "System.Threading.Tasks", "Task"))
        {
            Emit([0x28], image.MemberRef(TokenOf(type), "get_CompletedTask", [0x00, 0x00, .. type]));
            return;
        }

        if (Argument(type, "System.Threading.Tasks", "Task`1") is { } result)
        {
            Push(result, minus);
            FromResult(image.TypeRefNear(TypeReference(type[2..])!.Value, "System.Threading.Tasks", "Task"), type[..^result.Length], result);
            return;
        }

        if ((Argument(type, "System.Threading.Tasks", "ValueTask`1") ?? Argument(type, "System", "Nullable`1")) is { } inner)
        {
            Push(inner, minus);
            Emit([0x73], image.MemberRef(image.TypeSpec(type), ".ctor", [0x20, 0x01, Void, TypeVariable, 0x00])); // newobj instance void .ctor(!0)
            return;
        }

        if ((!minus || !PushMinusOne(type)) && !PushEmpty(type, minus)) LoadDefault(type);
        Scramble(type);
    }

    /// <summary>쌓은 값을 그 값으로 끝난 작업으로 바꾼다: static Task&lt;!!0&gt; FromResult&lt;T&gt;(!!0). <paramref name="open"/>은 Task&lt;T&gt;의 서명에서 형식 인자의 앞까지다.</summary>
    void FromResult(int task, byte[] open, byte[] result) =>
        Emit([0x28], image.MethodSpec(image.MemberRef(task, "FromResult", [0x10, 0x01, 0x01, .. open, MethodVariable, 0x00, MethodVariable, 0x00]), [0x0A, 0x01, .. result]));

    /// <summary>빈 비동기 열거를 쌓고(static IAsyncEnumerable&lt;!!0&gt; AsyncEnumerable.Empty&lt;T&gt;()), 그 서명에서 형식 인자의 앞까지를 돌려준다.</summary>
    byte[] PushNone(byte[] item)
    {
        byte[] many = [GenericInstance, Class, .. Coded(Framework(Generic, "IAsyncEnumerable`1")), 0x01];
        var empty = image.MemberRef(image.FrameworkTypeRef("System.Linq.AsyncEnumerable", "System.Linq", "AsyncEnumerable"), "Empty", [0x10, 0x01, 0x00, .. many, MethodVariable, 0x00]);
        Emit([0x28], image.MethodSpec(empty, [0x0A, 0x01, .. item]));
        return many;
    }

    /// <summary>
    /// 기다리면 곧바로 끝나는 .NET의 await 도구면 쌓는다. 작업의 도구는 빈 값(<paramref name="minus"/>면 -1)으로 끝난 작업의 것이고(<see cref="Waits"/>), ConfigureAwait를 한 비동기 열거는 빈 것의, 버릴 것은 버려도 아무 일이 없는
    /// Stream.Null의 것이다. 이것들의 기본값은 안에 든 것이 없어 기다리는 순간 NullReferenceException이다.
    /// </summary>
    bool PushWait(byte[] type, bool minus)
    {
        var generic = type[0] == GenericInstance;
        if (TypeReference(type.AsSpan(generic ? 2 : 1)) is not { } named || !reader.StringComparer.Equals(reader.GetTypeReference(named).Namespace, Compiler)) return false;
        var name = reader.GetString(reader.GetTypeReference(named).Name);
        byte[] item = generic ? type[(ArgumentsAt(type) + 1)..] : [];
        if (name == "ConfiguredCancelableAsyncEnumerable`1")
        {
            // static ConfiguredCancelableAsyncEnumerable<!!0> ConfigureAwait<T>(IAsyncEnumerable<!!0>, bool)
            var many = PushNone(item);
            code.Add(0x16); // false
            Emit([0x28], image.MethodSpec(image.MemberRef(Framework(Tasks, "TaskAsyncEnumerableExtensions"), "ConfigureAwait",
                [0x10, 0x01, 0x02, .. type[..^item.Length], MethodVariable, 0x00, .. many, MethodVariable, 0x00, 0x02]), [0x0A, 0x01, .. item]));
            return true;
        }

        if (name == "ConfiguredAsyncDisposable")
        {
            // static ConfiguredAsyncDisposable ConfigureAwait(IAsyncDisposable, bool)
            var stream = Framework("System.IO", "Stream");
            Emit([0x7E], image.MemberRef(stream, "Null", [0x06, Class, .. Coded(stream)])); // ldsfld
            code.Add(0x16); // false
            Emit([0x28], image.MemberRef(Framework(Tasks, "TaskAsyncEnumerableExtensions"), "ConfigureAwait", [0x00, 0x02, .. type, Class, .. Coded(Framework("System", "IAsyncDisposable")), 0x02]));
            return true;
        }

        if (!Waits.TryGetValue(name, out var wait)) return false;
        var task = Framework(Tasks, "Task");
        var isValue = wait.Work == "ValueTask`1";
        byte[] work = generic ? [GenericInstance, isValue ? ValueType : Class, .. Coded(Framework(Tasks, wait.Work)), 0x01, .. item] : [Class, .. Coded(task)];
        if (generic) PushResult(item, minus);
        if (isValue)
        {
            Emit([0x73], image.MemberRef(TokenOf(work), ".ctor", [0x20, 0x01, Void, TypeVariable, 0x00])); // newobj instance void .ctor(!0)
            Place(work);
        }
        else if (generic)
        {
            FromResult(task, work[..^item.Length], item);
        }
        else
        {
            Emit([0x28], image.MemberRef(task, "get_CompletedTask", [0x00, 0x00, .. work]));
        }

        // 멤버의 서명은 작업의 정의에서 본 것이다: 형식 인자가 그 형식 변수다.
        byte[] answer = generic ? [.. type[..^item.Length], TypeVariable, 0x00] : type;
        var configures = wait.Member == "ConfigureAwait";
        if (configures) code.Add(0x16); // false
        Emit([isValue ? (byte)0x28 : (byte)0x6F], image.MemberRef(TokenOf(work), wait.Member, configures ? [0x20, 0x01, .. answer, 0x02] : [0x20, 0x00, .. answer]));
        return true;
    }

    /// <summary>쌓은 구조체를 그것이 놓인 자리로 바꾼다: box, unbox. 구조체의 메서드는 그 자리를 받는다.</summary>
    void Place(byte[] type)
    {
        Emit([0x8C], TokenOf(type));
        Emit([0x79], TokenOf(type));
    }

    /// <summary>
    /// 기다리면 나올 값을 쌓는다. 여기서 알 수 없는 형식 T는 negative면 도는 순간에 보고, 부호 있는 수에 -1을 준다: 제네릭 awaitable(AsyncLazy&lt;T&gt;)은 다른 제품 메서드가 만든 값을 건네는데, 0을 주면 그 메서드의 -1이 가려져
    /// 답이 0인 property가 증명되지 않는다. nint와 enum은 기본값이다.
    /// </summary>
    void PushResult(byte[] type, bool minus)
    {
        if (!minus || type[0] is not (TypeVariable or MethodVariable))
        {
            Push(type, minus);
            return;
        }

        const int Signed = 1 << (int)TypeCode.SByte | 1 << (int)TypeCode.Int16 | 1 << (int)TypeCode.Int32 | 1 << (int)TypeCode.Int64 | 1 << (int)TypeCode.Single | 1 << (int)TypeCode.Double | 1 << (int)TypeCode.Decimal;
        var (of, token) = (Framework("System", "Type"), TokenOf(type));
        List<int> toDefault = [];
        void Skip(byte operation)
        {
            code.AddRange([operation, 0]);
            toDefault.Add(code.Count);
        }

        // ((1 << Type.GetTypeCode(typeof(T))) & Signed) != 0 && !typeof(T).IsEnum ? (T)Convert.ChangeType(-1, typeof(T)) : default(T)
        code.Add(0x17); // 1
        PushTypeOf(token);
        Emit([0x28], image.MemberRef(of, "GetTypeCode", [0x00, 0x01, ValueType, .. Coded(Framework("System", "TypeCode")), Class, .. Coded(of)]));
        code.Add(0x62); // shl
        Emit([0x20], Signed); // ldc.i4
        code.Add(0x5F); // and
        Skip(0x2C); // brfalse.s
        PushTypeOf(token);
        Emit([0x6F], image.MemberRef(of, "get_IsEnum", [0x20, 0x00, 0x02]));
        Skip(0x2D); // brtrue.s
        code.Add(0x15); // -1
        Emit([0x8C], Framework("System", "Int32")); // box
        PushTypeOf(token);
        Emit([0x28], image.MemberRef(Framework("System", "Convert"), "ChangeType", [0x00, 0x02, 0x1C, 0x1C, Class, .. Coded(of)]));
        Emit([0xA5], token); // unbox.any
        code.AddRange([0x2B, 0]); // br.s
        var end = code.Count;
        foreach (var from in toDefault) code[from - 1] = (byte)(code.Count - from);
        Push(type, minus);
        code[end - 1] = (byte)(code.Count - end);
    }

    /// <summary>typeof</summary>
    void PushTypeOf(int token)
    {
        Emit([0xD0], token); // ldtoken
        Emit([0x28], image.MemberRef(Framework("System", "Type"), "GetTypeFromHandle",
            [0x00, 0x01, Class, .. Coded(Framework("System", "Type")), ValueType, .. Coded(Framework("System", "RuntimeTypeHandle"))]));
    }

    /// <summary>배열과 목록에 담을 수 없는 형식(ref struct, 포인터)인가. 정의를 찾지 못한 구조체면 null이다.</summary>
    bool? IsByRefLike(byte[] type)
    {
        if (type[0] is 0x0F or 0x1B or 0x16) return true;
        if (type[0] is TypeVariable or MethodVariable)
        {
            var number = 1;
            var method = reader.GetMethodDefinition(handle);
            var parameters = type[0] == MethodVariable ? method.GetGenericParameters() : reader.GetTypeDefinition(method.GetDeclaringType()).GetGenericParameters();
            return (reader.GetGenericParameter(parameters[Number(type, ref number)]).Attributes & GenericParameterAttributes.AllowByRefLike) != 0;
        }

        var at = type[0] == GenericInstance ? 1 : 0;
        if (type[at] != ValueType) return false;
        var named = Named(type.AsSpan(at + 1));
        return named.Kind switch
        {
            HandleKind.TypeDefinition => Definitions.IsByRefLike(reader, (TypeDefinitionHandle)named),
            HandleKind.TypeReference => definitions.IsByRefLike(reader, (TypeReferenceHandle)named),
            _ => null,
        };
    }

    /// <summary>
    /// 형식 인자 가운데 목록에 담을 수 없는 것이 있는가. 그러면 빈 목록도 만들 수 없다. 모르는 구조체는 담을 수 있다고 본다: 패키지의 보통 구조체를 담은 목록은 흔하고, 패키지의 ref struct를 담은 열거는 거의 없다.
    /// </summary>
    bool TakesByRefLike(byte[] type)
    {
        if (type[0] != GenericInstance) return false;
        var at = ArgumentsAt(type);
        for (var left = Number(type, ref at); left > 0; left--)
            if (IsByRefLike(Type(type, ref at)) == true) return true;
        return false;
    }

    /// <summary>컴파일러가 로컬 함수의 바깥 변수를 담아 ref로 넘기는 구조체인가.</summary>
    bool IsClosure(byte[] type)
    {
        var at = type[0] == GenericInstance ? 1 : 0;
        return type[at] == ValueType && Named(type.AsSpan(at + 1)) is { Kind: HandleKind.TypeDefinition } named
            && reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)named).Name).StartsWith("<>c__DisplayClass", StringComparison.Ordinal);
    }

    /// <summary>기본값 말고 줄 빈 값이 있으면 그것을 쌓는다. <paramref name="minus"/>는 await 도구에 담을 값에만 쓴다.</summary>
    bool PushEmpty(byte[] type, bool minus)
    {
        switch (type[0])
        {
            case TypeVariable or MethodVariable when IsByRefLike(type) == false:
                PushBlank(nameof(BlankObjects.Variable), type, minus);
                return true;
            case 0x0E: // string: 빈 char 배열로 만들면 ""다
                code.Add(0x14); // ldnull
                Emit([0x73], image.MemberRef(Framework("System", "String"), ".ctor", [0x20, 0x01, Void, 0x1D, 0x03])); // newobj string(char[])
                return true;
            case 0x1D: // 배열
                code.Add(0x16);
                Emit([0x8D], TokenOf(type[1..])); // newarr
                return true;
            case 0x14: // 다차원 배열: 차원마다 길이 0
                var at = 1;
                Skip(type, ref at);
                var rank = Number(type, ref at);
                depth = Math.Max(depth, rank);
                code.AddRange(Enumerable.Repeat((byte)0x16, rank));
                Emit([0x73], image.MemberRef(image.TypeSpec(type), ".ctor", [0x20, (byte)rank, Void, .. Enumerable.Repeat((byte)0x08, rank)]));
                return true;
            case 0x1C: // object
                PushBlank(nameof(BlankObjects.Value), type, minus);
                return true;
            case Class or ValueType or GenericInstance:
                break;
            default:
                return false;
        }

        var generic = type[0] == GenericInstance;
        var named = Named(type.AsSpan(generic ? 2 : 1));
        if (named.Kind == HandleKind.TypeReference && !TakesByRefLike(type))
        {
            var reference = reader.GetTypeReference((TypeReferenceHandle)named);
            var name = reader.GetString(reference.Namespace) + "." + reader.GetString(reference.Name);
            if (Implementations.TryGetValue(name, out var implementation))
            {
                byte[] arguments = generic ? type[ArgumentsAt(type)..] : implementation == "List`1" ? [0x01, 0x1C] : [0x02, 0x1C, 0x1C];
                New(image.TypeSpec([GenericInstance, Class, .. Coded(Framework(Generic, implementation)), .. arguments]));
                return true;
            }

            if (name is Generic + ".IEnumerator`1" or "System.Collections.IEnumerator")
            {
                // 빈 목록의 열거자
                byte[] item = generic ? type[ArgumentsAt(type)..] : [0x01, 0x1C];
                New(image.TypeSpec([GenericInstance, Class, .. Coded(Framework(Generic, "List`1")), .. item]));
                Emit([0x6F], generic
                    ? image.MemberRef(image.TypeSpec([GenericInstance, Class, .. Coded(Framework(Generic, "IEnumerable`1")), .. item]), "GetEnumerator", [0x20, 0x00, GenericInstance, Class, .. Coded(Framework(Generic, "IEnumerator`1")), 0x01, TypeVariable, 0x00])
                    : image.MemberRef(Framework("System.Collections", "IEnumerable"), "GetEnumerator", [0x20, 0x00, Class, .. Coded(Framework("System.Collections", "IEnumerator"))]));
                return true;
            }

            if (Collections.Contains(name))
            {
                New(TokenOf(type));
                return true;
            }

            // 다른 형식 안에 들지 않은 열거자: 빈 글자의 EnumerateRunes()
            if (name == "System.Text.StringRuneEnumerator")
            {
                PushEmpty([0x0E], minus);
                Emit([0x28], image.MemberRef(Framework("System", "String"), "EnumerateRunes", [0x20, 0x00, .. type]));
                return true;
            }

            if (name == "System.Text.StringBuilderRuneEnumerator")
            {
                New(Framework("System.Text", "StringBuilder"));
                Emit([0x28], image.MemberRef(Framework("System.Text", "StringBuilder"), "EnumerateRunes", [0x20, 0x00, .. type]));
                return true;
            }

            // 정규식의 두 열거자 가운데 이것만 기본값을 돌면 예외다: 빈 글자의 Regex.EnumerateMatches("", "a"). 빈 무늬는 빈 글자에서도 하나를 찾는다.
            if (EngineStubs.Unscoped(EngineStubs.NameOf(reader, named)) == "System.Text.RegularExpressions.Regex+ValueMatchEnumerator")
            {
                byte[] text = [GenericInstance, ValueType, .. Coded(Framework("System", "ReadOnlySpan`1")), 0x01, 0x03];
                LoadDefault(text);
                Emit([0x72], image.UserString("a")); // ldstr
                Emit([0x28], image.MemberRef(MetadataTokens.GetToken(reference.ResolutionScope), "EnumerateMatches", [0x00, 0x02, .. type, .. text, 0x0E]));
                return true;
            }

            if (PushFrameworkEmpty(type, minus, isOuter: false)) return true;
        }

        if (type[generic ? 1 : 0] == ValueType ? !HoldsMore(type, named) : IsByRefLike(type) == true) return false;
        differs |= minus && type[generic ? 1 : 0] == Class && IsOpen(named);
        PushBlank(nameof(BlankObjects.Value), type, minus);
        return true;
    }

    /// <summary>기본값 말고 담을 것이 있을 수 있는 구조체인가: 튜플이거나, 수가 아닌 필드가 있는 제품과 패키지의 것. 정의를 찾지 못했으면 기본값이다.</summary>
    bool HoldsMore(byte[] type, EntityHandle named)
    {
        if (named.Kind == HandleKind.TypeReference && EngineStubs.Unscoped(EngineStubs.NameOf(reader, named)) is var name && (name == Generic + ".KeyValuePair`2" || name.StartsWith("System.ValueTuple`", StringComparison.Ordinal))) return !TakesByRefLike(type);
        if (IsByRefLike(type) != false || (named.Kind == HandleKind.TypeDefinition ? (reader, (TypeDefinitionHandle)named) : definitions.OfUser(reader, (TypeReferenceHandle)named)) is not var (other, found)) return false;
        return other.GetTypeDefinition(found).GetFields().Select(other.GetFieldDefinition).Any(field => (field.Attributes & FieldAttributes.Static) == 0 && other.GetBlobBytes(field.Signature)[1] is not (>= 0x02 and <= 0x0D or 0x18 or 0x19));
    }

    /// <summary>
    /// .NET의 형식의 빈 것(<see cref="Definitions.EmptySource"/>)을 쌓는다: 스스로 정한 빈 것(ImmutableArray.Empty, ArraySegment.Empty)이거나, 다른 형식 안에 든 것이면 빈 바깥 형식에서 얻은 것(빈 목록의 GetEnumerator(), 빈 사전의 Keys)이다. 그런
    /// 형식의 기본값은 어느 모음의 것도 아니어서 쓰는 순간 예외다. <paramref name="isOuter"/>면 바깥 형식을 만드는 것이라 인자 없는 생성자도 부른다. 길이 없으면 아무것도 쌓지 않고 거짓이다.
    /// </summary>
    bool PushFrameworkEmpty(byte[] type, bool minus, bool isOuter)
    {
        if (PushWait(type, minus)) return true;
        var generic = type[0] == GenericInstance;
        if (TypeReference(type.AsSpan(generic ? 2 : 1)) is not { } named || definitions.EmptySourceOf(reader, named) is not { } source) return false;
        byte[] arguments = generic ? type[ArgumentsAt(type)..] : [];
        // 멤버의 서명은 그 형식의 정의에서 본 자신이다: 형식 인자가 제 형식 변수다.
        byte[] self = generic ? [.. type[..ArgumentsAt(type)], .. Variables(TypeVariable, arguments[0])] : type;
        if (source.Own is { } own)
        {
            if (own == "Empty") Emit([0x7E], image.MemberRef(TokenOf(type), own, [0x06, .. self])); // ldsfld
            else Emit([0x28], image.MemberRef(TokenOf(type), own, [0x00, 0x00, .. self])); // call
            return true;
        }

        if (source.Member is { } member)
        {
            byte[] outer = [source.InStruct ? ValueType : Class, .. Coded(MetadataTokens.GetToken(reader.GetTypeReference(named).ResolutionScope)), .. arguments];
            if (generic) outer = [GenericInstance, .. outer];
            if (!PushFrameworkEmpty(outer, minus, isOuter: true)) return false;
            if (source.InStruct) Place(outer);
            Emit([source.InStruct ? (byte)0x28 : (byte)0x6F], image.MemberRef(TokenOf(outer), member, [0x20, 0x00, .. self]));
            return true;
        }

        if (!isOuter || !source.HasConstructor) return false;
        New(TokenOf(type));
        return true;
    }

    /// <summary>멤버마다 stub의 답을 내는 물건(<see cref="BlankTypes"/>)을 만들 형식인가: 인터페이스, 추상 클래스, 대리자. 정의를 찾지 못하면 아니라고 본다.</summary>
    bool IsOpen(EntityHandle named) => named.Kind == HandleKind.TypeDefinition ? !EngineStubs.IsMakeable(reader, (TypeDefinitionHandle)named)
        : definitions.IsOpen(reader, (TypeReferenceHandle)named) == true && !BlankObjects.IsKnown(EngineStubs.Unscoped(EngineStubs.NameOf(reader, named)));

    /// <summary>도는 순간의 형식을 보고 만드는 빈 값: static !!0 BlankObjects.<paramref name="name"/>&lt;T&gt;(bool)</summary>
    void PushBlank(string name, byte[] type, bool minus)
    {
        code.Add(minus ? (byte)0x17 : (byte)0x16);
        Emit([0x28], image.MethodSpec(image.MemberRef(image.ToolTypeRef(typeof(BlankObjects)), name, [0x10, 0x01, 0x01, MethodVariable, 0x00, 0x02]), [0x0A, 0x01, .. type]));
    }

    /// <summary>newobj instance void .ctor()</summary>
    void New(int type) => Emit([0x73], image.MemberRef(type, ".ctor", [0x20, 0x00, Void]));

    /// <summary>런타임의 핵심 어셈블리에 있는 형식의 참조. 제품이 참조하지 않는 형식(List 등)도 이름으로 닿는다.</summary>
    int Framework(string space, string name) => image.CoreTypeRef(space, name);

    /// <summary>TypeRef 토큰을 서명 안의 TypeDefOrRef로(II.23.2.8).</summary>
    internal static byte[] Coded(int typeRef) => Compressed((typeRef & 0xFFFFFF) << 2 | 1);

    /// <summary>제네릭 형식의 서명에서 형식 인자의 수가 있는 자리.</summary>
    internal static int ArgumentsAt(byte[] type)
    {
        var at = 2;
        Number(type, ref at);
        return at;
    }

    bool PushMinusOne(byte[] type)
    {
        switch (type)
        {
            case [0x04 or 0x06 or 0x08]: // sbyte, short, int
                code.Add(0x15);
                return true;
            case [0x0A]: // long
                code.AddRange([0x15, 0x6A]);
                return true;
            case [0x18]: // nint
                code.AddRange([0x15, 0xD3]);
                return true;
            case [0x0C]: // float
                code.Add(0x22);
                code.AddRange(Bytes(BitConverter.SingleToInt32Bits(-1f)));
                return true;
            case [0x0D]: // double
                code.Add(0x23);
                code.AddRange(BitConverter.IsLittleEndian ? BitConverter.GetBytes(-1.0) : [.. BitConverter.GetBytes(-1.0).Reverse()]);
                return true;
            case var _ when IsDecimal(type):
                code.Add(0x15);
                Emit([0x73], image.MemberRef(TokenOf(type), ".ctor", [0x20, 0x01, Void, 0x08])); // new decimal(int)
                return true;
            default:
                return false;
        }
    }

    /// <summary>negative에서 기본값과 다른 값을 내는 형식인가. await 도구의 값이 T면 그럴 수 있다(<see cref="PushResult"/>).</summary>
    bool IsSigned(byte[] type) =>
        type is [0x04 or 0x06 or 0x08 or 0x0A or 0x0C or 0x0D or 0x18] || IsDecimal(type) || (type is [ByRef, .. var place] && IsByRefLike(place) == false && IsSigned(place))
        || ((Argument(type, "System", "Nullable`1") ?? Argument(type, "System.Threading.Tasks", "Task`1") ?? Argument(type, "System.Threading.Tasks", "ValueTask`1")) is { } inner && IsSigned(inner))
        || (WaitedOf(type) is { } waited && (waited[0] is TypeVariable or MethodVariable || IsSigned(waited)));

    /// <summary>작업에서 얻는 await 도구(<see cref="Waits"/>)나 그 안쪽 것을 기다리면 나오는 값의 형식. 다른 형식이거나 값이 없으면 null이다.</summary>
    byte[]? WaitedOf(byte[] type)
    {
        if (type[0] != GenericInstance) return null;
        var name = EngineStubs.Unscoped(NameOf(reader, type)).Split('+')[0];
        return name.StartsWith(Compiler + ".", StringComparison.Ordinal) && Waits.ContainsKey(name[(Compiler.Length + 1)..]) ? type[(ArgumentsAt(type) + 1)..] : null;
    }

    bool IsDecimal(byte[] type) => type[0] == ValueType && IsNamed(type, "System", "Decimal");

    void LoadDefault(byte[] type)
    {
        var local = locals.FindIndex(l => l.AsSpan().SequenceEqual(type));
        if (local < 0)
        {
            local = locals.Count;
            locals.Add(type);
        }

        code.AddRange([0xFE, 0x0C, (byte)(local + countBefore), (byte)((local + countBefore) >> 8)]); // ldloc
    }

    void Emit(ReadOnlySpan<byte> operation, int token)
    {
        code.AddRange(operation);
        code.AddRange(Bytes(token));
    }

    static byte[] Bytes(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    // ---- 서명의 형식 ----

    /// <summary>형식 하나의 토큰: 이름 있는 형식이면 그 정의나 참조이고, 그 밖에는 TypeSpec이다.</summary>
    int TokenOf(byte[] type) => type[0] is Class or ValueType ? MetadataTokens.GetToken(Named(type[1..])) : image.TypeSpec(type);

    internal static EntityHandle Named(ReadOnlySpan<byte> coded)
    {
        var at = 0;
        var value = Number(coded, ref at);
        return (value & 3) switch
        {
            0 => MetadataTokens.TypeDefinitionHandle(value >> 2),
            1 => MetadataTokens.TypeReferenceHandle(value >> 2),
            _ => MetadataTokens.TypeSpecificationHandle(value >> 2),
        };
    }

    static TypeReferenceHandle? TypeReference(ReadOnlySpan<byte> coded) => Named(coded) is { Kind: HandleKind.TypeReference } named ? (TypeReferenceHandle)named : null;

    bool IsNamed(byte[] type, string space, string name) => type[0] is Class or ValueType && IsReference(type.AsSpan(1), space, name);

    bool IsReference(ReadOnlySpan<byte> coded, string space, string name)
    {
        if (TypeReference(coded) is not { } found) return false;
        var reference = reader.GetTypeReference(found);
        return reader.StringComparer.Equals(reference.Name, name) && reader.StringComparer.Equals(reference.Namespace, space);
    }

    /// <summary>형식 인자가 하나인 그 이름의 제네릭이면 형식 인자, 아니면 null.</summary>
    byte[]? Argument(byte[] type, string space, string name)
    {
        if (type[0] != GenericInstance || !IsReference(type.AsSpan(2), space, name)) return null;
        var at = 2;
        Number(type, ref at);
        return Number(type, ref at) == 1 ? type[at..] : null;
    }

    /// <summary>다음 형식 하나의 바이트. 앞의 사용자 지정 수식자(init 접근자의 modreq 등)는 뺀다.</summary>
    internal static byte[] Type(byte[] blob, ref int at)
    {
        while (blob[at] is RequiredModifier or OptionalModifier)
        {
            at++;
            Number(blob, ref at);
        }

        var start = at;
        Skip(blob, ref at);
        return blob[start..at];
    }

    internal static void Skip(byte[] blob, ref int at)
    {
        switch (blob[at++])
        {
            case Class or ValueType or TypeVariable or MethodVariable:
                Number(blob, ref at);
                break;
            case RequiredModifier or OptionalModifier:
                Number(blob, ref at);
                Skip(blob, ref at);
                break;
            case ByRef or 0x0F or 0x1D or 0x45: // ref, 포인터, 배열, pinned
                Skip(blob, ref at);
                break;
            case 0x14: // 다차원 배열: 형식, 차원, 크기들, 하한들
                Skip(blob, ref at);
                Number(blob, ref at);
                for (var list = 0; list < 2; list++)
                    for (var left = Number(blob, ref at); left > 0; left--) Number(blob, ref at);
                break;
            case GenericInstance:
                at++;
                Number(blob, ref at);
                for (var left = Number(blob, ref at); left > 0; left--) Skip(blob, ref at);
                break;
            case 0x1B: // 함수 포인터: 메서드 서명
                if ((blob[at++] & 0x10) != 0) Number(blob, ref at);
                for (var left = Number(blob, ref at) + 1; left > 0; left--) Skip(blob, ref at);
                break;
        }
    }

    /// <summary>압축한 정수(II.23.2).</summary>
    internal static int Number(ReadOnlySpan<byte> blob, ref int at)
    {
        int first = blob[at++];
        if ((first & 0x80) == 0) return first;
        if ((first & 0x40) == 0) return (first & 0x3F) << 8 | blob[at++];
        var value = (first & 0x1F) << 24 | blob[at] << 16 | blob[at + 1] << 8 | blob[at + 2];
        at += 3;
        return value;
    }

    internal static byte[] Compressed(int value)
    {
        var bytes = new BlobBuilder();
        bytes.WriteCompressedInteger(value);
        return bytes.ToArray();
    }
}
