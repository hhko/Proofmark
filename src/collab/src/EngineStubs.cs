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
/// <item>빈 값은 형식에 맞는 틀린 값이다: 수와 구조체는 기본값, Nullable은 빈 값을 담은 것, string은 "", 배열과 흔한 컬렉션은 빈 것, 만들 수 있는 클래스와 record는
/// 생성자를 돌리지 않아 필드가 모두 기본값인 객체다. null이면 맞는 property도 단언 전에 NullReferenceException으로 끝나 증명되지 않는다. 형식을 여기서 알 수
/// 없거나(제네릭 T, 패키지의 클래스) 만들 수 없으면(다른 인터페이스, 추상 클래스, 대리자) 기본값(null)이다. nullable 표시(string?)는 보지 않는다.</item>
/// <item>negative가 default와 같은 코드면(부호 있는 수를 돌려주는 메서드가 없으면) 묶음에 넣지 않는다. 바꿀 본문이 하나도 없으면 묶음은 비고, 빈 묶음으로는 증명되지 않는다.</item>
/// <item>바꾸는 것: 사용자가 쓴 메서드, 연산자, 속성 접근자, 인터페이스의 기본 구현, 제네릭 메서드. Task와 ValueTask(제네릭 포함)는 그런 값으로 이미 끝난 작업을,
/// void는 아무것도 하지 않고 끝나는 본문을 돌려준다. out 인자는 기본값이다.</item>
/// <item>바꾸지 않는 것: 생성자, 정적 생성자, 최상위 문(테스트가 만든 상태를 지킨다. 그 안에 쓴 람다와 지역 함수는 나중에 따로 불리는 코드라 바꾼다), 컴파일러가 만든 멤버(자동 속성 접근자, record의
/// Equals, GetHashCode, ToString 등, 상태 기계), 다른 소스 생성기가 표시를 단 형식과 멤버([GeneratedCode]), 본문이 없는 메서드(abstract, extern), 자신을 다시 부를 수 없는 메서드
/// ([UnmanagedCallersOnly], __arglist).</item>
/// <item>어셈블리 이름, 버전, 형식과 메서드의 서명은 그대로라 테스트 어셈블리를 다시 빌드하지 않고 바꿔 넣을 수 있다.</item>
/// </list>
/// </summary>
internal static class EngineStubs
{
    /// <summary>모든 본문이 반환 형식의 빈 값을 돌려주는 stub의 이름.</summary>
    public const string Default = "default";

    /// <summary>부호 있는 수(sbyte, short, int, long, nint, float, double, decimal과 그 Nullable, Task, ValueTask)는 -1을, 나머지는 빈 값을 돌려주는 stub의 이름.</summary>
    public const string Negative = "negative";

    /// <summary>제품 어셈블리 <paramref name="product"/>(PE 바이트)에서 stub 묶음을 만든다. 같은 바이트면 늘 같은 이름, 같은 순서, 같은 바이트다.</summary>
    /// <param name="definitions">제품이 쓰는 다른 어셈블리의 정의. 없으면 .NET의 것만 안다.</param>
    public static IReadOnlyList<EngineStub> Of(IReadOnlyList<byte[]> product, Definitions? definitions = null)
    {
        ArgumentNullException.ThrowIfNull(product);
        var makeable = Makeable(product);
        definitions ??= new(Definitions.Shared);
        List<(StubbedAssembly Default, StubbedAssembly Negative, bool Changed, bool Signed)> made = [.. product.Select(image => Make(image, makeable, definitions))];
        List<EngineStub> stubs = [];
        if (made.Any(m => m.Changed)) stubs.Add(new(Default, [.. made.Select(m => m.Default)]));
        if (made.Any(m => m.Signed)) stubs.Add(new(Negative, [.. made.Select(m => m.Negative)]));
        return stubs;
    }

    /// <summary>어셈블리 하나의 두 stub과, 바꾼 본문이 있는지, 두 stub이 다른지.</summary>
    static (StubbedAssembly Default, StubbedAssembly Negative, bool Changed, bool Signed) Make(byte[] image, HashSet<string> makeable, Definitions definitions)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        var reader = pe.GetMetadataReader();
        var name = reader.GetString(reader.GetAssemblyDefinition().Name);
        var written = Written(reader);
        var signed = false;
        StubbedAssembly Stub(bool negative)
        {
            var stub = new StubImage(image, pe);
            foreach (var method in written) signed |= new StubBody(reader, stub, method, negative, makeable, definitions) { Pe = pe }.Write();
            return new(name, stub.Build());
        }

        var zero = written.Count == 0 ? new(name, image) : Stub(negative: false);
        return (zero, signed ? Stub(negative: true) : zero, written.Count > 0, signed);
    }

    /// <summary>생성자 없이 객체를 만들 수 있는 제품의 클래스: 인터페이스, 구조체, 추상 클래스, 대리자가 아닌 것. 이름은 <see cref="NameOf(MetadataReader, EntityHandle)"/>이다.</summary>
    static HashSet<string> Makeable(IReadOnlyList<byte[]> product)
    {
        HashSet<string> names = [with(StringComparer.Ordinal)];
        foreach (var image in product)
        {
            using var pe = new PEReader(new MemoryStream(image, writable: false));
            var reader = pe.GetMetadataReader();
            foreach (var handle in reader.TypeDefinitions)
            {
                var type = reader.GetTypeDefinition(handle);
                if ((type.Attributes & (TypeAttributes.Interface | TypeAttributes.Abstract)) != 0) continue;
                if (type.BaseType is { IsNil: false, Kind: HandleKind.TypeReference } parent
                    && Unscoped(reader, parent) is "System.ValueType" or "System.Enum" or "System.MulticastDelegate") continue;
                names.Add(NameOf(reader, handle));
            }
        }

        return names;

        static string Unscoped(MetadataReader reader, EntityHandle handle) => NameOf(reader, handle) is var name ? name[(name.IndexOf('!') + 1)..] : "";
    }

    /// <summary>형식의 이름: 어셈블리!네임스페이스.바깥+안. 제품 어셈블리끼리 서로의 형식을 알아보는 데 쓴다. 알 수 없으면 빈 문자열이다.</summary>
    internal static string NameOf(MetadataReader reader, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.TypeDefinition)
        {
            var type = reader.GetTypeDefinition((TypeDefinitionHandle)handle);
            return type.GetDeclaringType() is { IsNil: false } outer
                ? NameOf(reader, outer) + "+" + reader.GetString(type.Name)
                : reader.GetString(reader.GetAssemblyDefinition().Name) + "!" + reader.GetString(type.Namespace) + "." + reader.GetString(type.Name);
        }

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
            if ((reader.GetString(type.Name) is ['<', ..] and var name && !IsFileLocal(name)) || IsMarkedGenerated(reader, type.GetCustomAttributes())) return true;
        }

        return false;
    }

    /// <summary>C#의 file 형식인가. 사용자가 쓴 것이지만 컴파일러가 `<파일 이름>F<해시 64자리>__이름`으로 적는다.</summary>
    static bool IsFileLocal(string name) =>
        name.IndexOf('>') is var end && name.Length > end + 68 && name[end + 1] == 'F' && !name.AsSpan(end + 2, 64).ContainsAnyExcept("0123456789ABCDEF") && name.AsSpan(end + 66).StartsWith("__");

    /// <summary>틀리게 할 메서드.</summary>
    static List<MethodDefinitionHandle> Written(MetadataReader reader)
    {
        var generated = GeneratedAccessors(reader);
        List<MethodDefinitionHandle> written = [];
        foreach (var type in reader.TypeDefinitions)
        {
            var isWritten = !IsGenerated(reader, type);
            foreach (var handle in reader.GetTypeDefinition(type).GetMethods())
            {
                var method = reader.GetMethodDefinition(handle);
                if (method.RelativeVirtualAddress == 0 || (method.ImplAttributes & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL || !CanCallItself(reader, method)) continue;
                var isOwn = isWritten && reader.GetString(method.Name) is not (".ctor" or ".cctor" or ['<', ..]) && !IsMarkedGenerated(reader, method.GetCustomAttributes()) && !generated.Contains(handle);
                if (isOwn || IsInStart(reader, type, reader.GetString(method.Name))) written.Add(handle);
            }
        }

        return written;
    }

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
    static HashSet<MethodDefinitionHandle> GeneratedAccessors(MetadataReader reader)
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
/// 메서드 하나의 stub 본문: out 인자를 기본값으로 두고 반환 형식의 빈 값이나 -1을 돌려준다. 형식은 메서드 서명의 바이트 그대로 다룬다(II.23.2). 기본값은 초기화한
/// 지역 변수를 읽어 만들므로 어떤 형식(제네릭 T, ref struct, 포인터)이든 같은 방법이다. ref 반환은 빈 값을 담은 새 자리를 가리킨다. 배열에 담을 수 없는 형식(ref struct)이면 null 참조라, 읽으면
/// NullReferenceException이다.
/// </summary>
internal sealed class StubBody(MetadataReader reader, StubImage image, MethodDefinitionHandle handle, bool negative, HashSet<string> makeable, Definitions definitions)
{
    const string Generic = "System.Collections.Generic";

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
        Generic + ".SortedSet`1", Generic + ".SortedDictionary`2", Generic + ".SortedList`2", Generic + ".PriorityQueue`2", "System.Collections.ObjectModel.Collection`1",
        "System.Collections.ObjectModel.ObservableCollection`1", "System.Collections.Concurrent.ConcurrentBag`1", "System.Collections.Concurrent.ConcurrentDictionary`2",
        "System.Collections.Concurrent.ConcurrentQueue`1", "System.Collections.Concurrent.ConcurrentStack`1", "System.Collections.ArrayList", "System.Collections.Hashtable",
    ];

    /// <summary>정적 필드 Empty가 빈 컬렉션인 불변 형식. ImmutableArray의 기본값은 쓰면 예외라 이것도 필요하다.</summary>
    static readonly HashSet<string> Immutable =
    [
        with(StringComparer.Ordinal), .. ((string[])["ImmutableArray`1", "ImmutableList`1", "ImmutableHashSet`1", "ImmutableSortedSet`1", "ImmutableDictionary`2", "ImmutableSortedDictionary`2"])
            .Select(name => "System.Collections.Immutable." + name),
    ];

    const byte Void = 0x01, ByRef = 0x10, ValueType = 0x11, Class = 0x12, TypeVariable = 0x13, GenericInstance = 0x15, MethodVariable = 0x1E, RequiredModifier = 0x1F, OptionalModifier = 0x20;

    readonly byte[] signature = reader.GetBlobBytes(reader.GetMethodDefinition(handle).Signature);
    readonly List<byte> code = [];
    readonly List<byte[]> locals = [];
    public PEReader? Pe { get; init; }
    byte[] localsBefore = [];
    int countBefore;

    /// <summary>빈 배열 하나를 만들며 한꺼번에 쌓는 차원의 수.</summary>
    int depth;

    /// <summary>본문을 바꾼다. negative가 default와 다른 값을 돌려주는 메서드이면 참이다.</summary>
    public bool Write()
    {
        var body = Pe!.GetMethodBody(reader.GetMethodDefinition(handle).RelativeVirtualAddress);
        (localsBefore, countBefore) = LocalsOf(reader, body);
        var async = ((int)reader.GetMethodDefinition(handle).ImplAttributes & 0x2000) != 0;
        var at = 1;
        if ((signature[0] & 0x10) != 0) Number(signature, ref at);
        var parameters = Number(signature, ref at);
        var returned = Type(signature, ref at);
        List<byte[]> types = [];
        for (var i = 0; i < parameters; i++) types.Add(Type(signature, ref at));

        var definition = reader.GetMethodDefinition(handle);
        foreach (var parameterHandle in definition.GetParameters())
        {
            var parameter = reader.GetParameter(parameterHandle);
            if (parameter.SequenceNumber == 0 || (parameter.Attributes & (ParameterAttributes.In | ParameterAttributes.Out)) != ParameterAttributes.Out) continue;
            if (types[parameter.SequenceNumber - 1] is [ByRef, .. var target]) Clear(parameter.SequenceNumber - 1 + ((signature[0] & 0x20) != 0 ? 1 : 0), target);
        }

        // 런타임이 async를 맡는 메서드의 본문은 작업이 아니라 그 값을 돌려준다.
        var value = async ? Argument(returned, "System.Threading.Tasks", "Task`1") ?? Argument(returned, "System.Threading.Tasks", "ValueTask`1") ?? [Void] : returned;
        if (value is not [Void]) Push(value);
        code.Add(0x2A); // ret
        image.Prepend(handle, body, [.. code], depth, locals, localsBefore, countBefore, AnswerOf(definition, returned, types, async ? value : null));
        return IsSigned(returned);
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

    /// <summary>out 인자: ldarg, 기본값, stobj. 어떤 형식이든 같다.</summary>
    void Clear(int argument, byte[] type)
    {
        code.AddRange([0xFE, 0x09, (byte)argument, (byte)(argument >> 8)]); // ldarg
        LoadDefault(type);
        Emit([0x81], TokenOf(type)); // stobj
    }

    /// <summary>
    /// 반환값 하나를 쌓는다. Task와 ValueTask는 그 값으로 끝난 작업이고 Nullable은 그 값을 담은 것이다. negative면 부호 있는 수(와 그 Nullable, 그것을 담은 작업)는 -1이다.
    /// </summary>
    void Push(byte[] type)
    {
        if (type is [ByRef, .. var place] && IsByRefLike(place) == false)
        {
            // 칸이 하나인 새 배열의 자리: 읽으면 빈 값이고 쓴 것은 아무도 보지 않는다. 배열에 담지 못할 수 있으면 하지 않는다: 원래 본문까지 돌지 못한다.
            var token = TokenOf(place);
            code.Add(0x17);
            Emit([0x8D], token); // newarr
            code.AddRange([0x25, 0x16]); // dup, 0
            Push(place);
            Emit([0xA4], token); // stelem
            code.Add(0x16);
            Emit([0x8F], token); // ldelema
            return;
        }

        if ((Argument(type, Generic, "IAsyncEnumerable`1") ?? Argument(type, Generic, "IAsyncEnumerator`1")) is { } item && IsByRefLike(item) != true)
        {
            // static IAsyncEnumerable<!!0> AsyncEnumerable.Empty<T>()
            byte[] many = [GenericInstance, Class, .. Coded(Framework(Generic, "IAsyncEnumerable`1")), 0x01], cancel = [ValueType, .. Coded(Framework("System.Threading", "CancellationToken"))];
            var empty = image.MemberRef(image.FrameworkTypeRef("System.Linq.AsyncEnumerable", "System.Linq", "AsyncEnumerable"), "Empty", [0x10, 0x01, 0x00, .. many, MethodVariable, 0x00]);
            Emit([0x28], image.MethodSpec(empty, [0x0A, 0x01, .. item]));
            if (IsReference(type.AsSpan(2), Generic, "IAsyncEnumerable`1")) return;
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
            Push(result);
            var open = TypeReference(type[2..])!.Value;
            var task = image.TypeRefNear(open, "System.Threading.Tasks", "Task");
            // static Task<!!0> FromResult<T>(!!0)
            var from = image.MemberRef(task, "FromResult", [0x10, 0x01, 0x01, .. type[..^result.Length], MethodVariable, 0x00, MethodVariable, 0x00]);
            Emit([0x28], image.MethodSpec(from, [0x0A, 0x01, .. result]));
            return;
        }

        if ((Argument(type, "System.Threading.Tasks", "ValueTask`1") ?? Argument(type, "System", "Nullable`1")) is { } inner)
        {
            Push(inner);
            Emit([0x73], image.MemberRef(image.TypeSpec(type), ".ctor", [0x20, 0x01, Void, TypeVariable, 0x00])); // newobj instance void .ctor(!0)
            return;
        }

        if ((!negative || !PushMinusOne(type)) && !PushEmpty(type)) LoadDefault(type);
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

    /// <summary>참조 형식의 빈 값을 쌓는다. null 말고 줄 것이 없거나 참조 형식이 아니면 거짓이다.</summary>
    bool PushEmpty(byte[] type)
    {
        switch (type[0])
        {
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
                New(Framework("System", "Object"));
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

            if (Immutable.Contains(name))
            {
                // 필드의 서명은 그 형식의 정의에서 본 자신이다: 형식 인자가 제 형식 변수다.
                List<byte> self = [0x06, .. type[..ArgumentsAt(type)], (byte)(name.EndsWith('2') ? 2 : 1), TypeVariable, 0x00];
                if (name.EndsWith('2')) self.AddRange([TypeVariable, 0x01]);
                Emit([0x7E], image.MemberRef(image.TypeSpec(type), "Empty", [.. self])); // ldsfld
                return true;
            }
        }

        if (type[generic ? 1 : 0] != Class || !makeable.Contains(EngineStubs.NameOf(reader, named))) return false;
        // 생성자를 돌리지 않는다: 어떤 인자가 필요한지 모르고, 제품의 생성자는 그대로라 예외를 던질 수 있다. 반쯤 만든 객체의 종료자도 돌리지 않는다.
        var token = TokenOf(type);
        Emit([0xD0], token); // ldtoken
        Emit([0x28], image.MemberRef(Framework("System", "Type"), "GetTypeFromHandle",
            [0x00, 0x01, Class, .. Coded(Framework("System", "Type")), ValueType, .. Coded(Framework("System", "RuntimeTypeHandle"))]));
        Emit([0x28], image.MemberRef(Framework("System.Runtime.CompilerServices", "RuntimeHelpers"), "GetUninitializedObject", [0x00, 0x01, 0x1C, Class, .. Coded(Framework("System", "Type"))]));
        code.Add(0x25); // dup
        Emit([0x28], image.MemberRef(Framework("System", "GC"), "SuppressFinalize", [0x00, 0x01, Void, 0x1C]));
        Emit([0x74], token); // castclass
        return true;
    }

    /// <summary>newobj instance void .ctor()</summary>
    void New(int type) => Emit([0x73], image.MemberRef(type, ".ctor", [0x20, 0x00, Void]));

    /// <summary>런타임의 핵심 어셈블리에 있는 형식의 참조. 제품이 참조하지 않는 형식(List 등)도 이름으로 닿는다.</summary>
    int Framework(string space, string name) => image.CoreTypeRef(space, name);

    /// <summary>TypeRef 토큰을 서명 안의 TypeDefOrRef로(II.23.2.8).</summary>
    internal static byte[] Coded(int typeRef) => Compressed((typeRef & 0xFFFFFF) << 2 | 1);

    /// <summary>제네릭 형식의 서명에서 형식 인자의 수가 있는 자리.</summary>
    static int ArgumentsAt(byte[] type)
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

    /// <summary>negative에서 기본값과 다른 값을 내는 형식인가.</summary>
    bool IsSigned(byte[] type) =>
        type is [0x04 or 0x06 or 0x08 or 0x0A or 0x0C or 0x0D or 0x18] || IsDecimal(type) || (type is [ByRef, .. var place] && IsByRefLike(place) == false && IsSigned(place))
        || ((Argument(type, "System", "Nullable`1") ?? Argument(type, "System.Threading.Tasks", "Task`1") ?? Argument(type, "System.Threading.Tasks", "ValueTask`1")) is { } inner && IsSigned(inner));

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
    static byte[] Type(byte[] blob, ref int at)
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

    /// <param name="lifts">형식의 인자(!0)를 메서드의 인자(!!0)로 바꿔 적는가.</param>
    internal static void Skip(byte[] blob, ref int at, bool lifts = false)
    {
        if (lifts && blob[at] == TypeVariable) blob[at] = MethodVariable;
        switch (blob[at++])
        {
            case Class or ValueType or TypeVariable or MethodVariable:
                Number(blob, ref at);
                break;
            case RequiredModifier or OptionalModifier:
                Number(blob, ref at);
                Skip(blob, ref at, lifts);
                break;
            case ByRef or 0x0F or 0x1D or 0x45: // ref, 포인터, 배열, pinned
                Skip(blob, ref at, lifts);
                break;
            case 0x14: // 다차원 배열: 형식, 차원, 크기들, 하한들
                Skip(blob, ref at, lifts);
                Number(blob, ref at);
                for (var list = 0; list < 2; list++)
                    for (var left = Number(blob, ref at); left > 0; left--) Number(blob, ref at);
                break;
            case GenericInstance:
                at++;
                Number(blob, ref at);
                for (var left = Number(blob, ref at); left > 0; left--) Skip(blob, ref at, lifts);
                break;
            case 0x1B: // 함수 포인터: 메서드 서명
                if ((blob[at++] & 0x10) != 0) Number(blob, ref at);
                for (var left = Number(blob, ref at) + 1; left > 0; left--) Skip(blob, ref at, lifts);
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
