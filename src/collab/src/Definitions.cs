using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 다른 어셈블리의 멤버를, 그것이 정의된 자리에서 읽는다. 참조에는 형식이 구조체인지와 그 멤버가 공개인지가 적혀 있지 않은데, 감싼 메서드는 둘 다 맞아야 돈다: 구조체를 클래스로 적으면 형식을
/// 불러오지 못하고, 보호된 멤버(Stream의 생성자 등)는 상속한 형식 밖에서 부르지 못한다.
/// </summary>
internal sealed class Definitions(params IEnumerable<string> folders)
{
    readonly string[] folders = [.. folders];
    readonly ConcurrentDictionary<string, Lazy<Image?>> images = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>이 CLI가 도는 .NET과 같은 판의 ASP.NET Core. 없으면 null이다.</summary>
    public static string? Web { get; } = Path.TrimEndingDirectorySeparator(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory()) is { } here && Path.Combine(here, "..", "..", "Microsoft.AspNetCore.App", Path.GetFileName(here)) is var folder && Directory.Exists(folder) ? Path.GetFullPath(folder) : null;

    /// <summary>이 CLI가 도는 .NET의 공유 프레임워크들.</summary>
    public static IEnumerable<string> Shared { get; } = [.. ((string?[])[System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), Web]).OfType<string>()];

    /// <summary>정의를 찾지 못하면 null이다.</summary>
    public (bool IsStruct, bool IsPublic)? Of(MetadataReader user, MemberReference member)
    {
        if (member.Parent.Kind != HandleKind.TypeReference) return null;
        return Find(user, user.GetTypeReference((TypeReferenceHandle)member.Parent)) is var (reader, found) ? Of(user, member, reader, reader.GetTypeDefinition(found)) : null;
    }

    /// <summary>매개 변수의 이름. 정의를 찾지 못하거나, 상속한 멤버여서 그 형식에 없으면 null이다.</summary>
    public string[]? NamesOf(MetadataReader user, MemberReference member)
    {
        if (member.Parent.Kind != HandleKind.TypeReference || Find(user, user.GetTypeReference((TypeReferenceHandle)member.Parent)) is not var (reader, found)) return null;
        if (MethodOf(user, member, reader, reader.GetTypeDefinition(found)) is not { } method) return null;
        var names = new string[method.DecodeSignature(Names.Instance, null).ParameterTypes.Length];
        foreach (var parameter in method.GetParameters().Select(reader.GetParameter))
            if (parameter.SequenceNumber > 0) names[parameter.SequenceNumber - 1] = reader.GetString(parameter.Name);
        return names;
    }

    (MetadataReader Reader, TypeDefinitionHandle Type)? Find(MetadataReader user, TypeReference reference)
    {
        if (reference.ResolutionScope.Kind != HandleKind.AssemblyReference) return null;
        var assembly = user.GetString(user.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name);
        var name = (user.GetString(reference.Namespace), user.GetString(reference.Name));
        // 넘겨주는 어셈블리(System.Runtime 등)를 따라간다. 서로 넘겨주는 것은 없지만 끝없이 돌지는 않게 한다.
        for (var step = 0; step < 8 && Open(assembly) is { } image; step++)
        {
            if (image.Types.TryGetValue(name, out var found)) return (image.Reader, found);
            if (!image.Forwards.TryGetValue(name, out assembly!)) return null;
        }

        return null;
    }

    /// <summary>COM 부품을 만드는 클래스([ComImport])인가. .NET의 것은 표로 본다.</summary>
    public bool IsImported(MetadataReader user, TypeReference type) =>
        !user.StringComparer.StartsWith(type.Namespace, "System") && Find(user, type) is var (reader, found) && (reader.GetTypeDefinition(found).Attributes & TypeAttributes.Import) != 0;

    /// <summary>ref struct인가. 정의를 찾지 못하면(다른 형식 안의 형식도) null이다.</summary>
    public bool? IsByRefLike(MetadataReader user, TypeReferenceHandle type)
    {
        var reference = user.GetTypeReference(type);
        return Find(user, reference) is var (reader, found) ? IsByRefLike(reader, found) : null;
    }

    /// <summary>어디서나 쓸 수 있는 형식인가. 서명에 쓴 것이면, 다른 형식 안에 들지 않은 것은 그렇다. 안에 든 것은 정의를 보아야 알고, 찾지 못하면 거짓이다.</summary>
    public bool IsVisible(MetadataReader user, TypeReferenceHandle type)
    {
        if (user.GetTypeReference(type).ResolutionScope.Kind != HandleKind.TypeReference) return true;
        if (FindInside(user, type) is not var (reader, found)) return false;
        for (var at = found; reader.GetTypeDefinition(at) is var one && one.GetDeclaringType() is { IsNil: false } outer; at = outer)
            if ((one.Attributes & TypeAttributes.VisibilityMask) != TypeAttributes.NestedPublic) return false;
        return true;
    }

    /// <summary>불러올 수 있는 형식인가: 그 정의와, 런타임이 그것을 불러오며 함께 불러오는 것들의 정의가 모두 있다.</summary>
    public bool IsWhole(MetadataReader user, EntityHandle type) => IsWhole(user, type, []);

    bool IsWhole(MetadataReader user, EntityHandle type, HashSet<(MetadataReader, EntityHandle)> seen)
    {
        if (type.IsNil || !seen.Add((user, type))) return true;
        if (type.Kind == HandleKind.TypeReference) return FindInside(user, (TypeReferenceHandle)type) is var (reader, found) && IsWhole(reader, found, seen);
        var needed = type.Kind == HandleKind.TypeSpecification ? StubBody.NamedIn(user.GetBlobBytes(user.GetTypeSpecification((TypeSpecificationHandle)type).Signature)) : NeededBy(user, user.GetTypeDefinition((TypeDefinitionHandle)type));
        return needed.All(one => IsWhole(user, one, seen));
    }

    /// <summary>형식을 불러오며 함께 불러오는 것: 물려받고 구현하는 것, 제 메서드의 제약, 구조체인 필드. 형식 자신의 제약은 형식 인자가 지키므로 그 인자에서 본다.</summary>
    static List<EntityHandle> NeededBy(MetadataReader reader, TypeDefinition type) =>
    [
        type.BaseType, .. type.GetInterfaceImplementations().Select(i => reader.GetInterfaceImplementation(i).Interface),
        .. type.GetMethods().SelectMany(m => reader.GetMethodDefinition(m).GetGenericParameters()).SelectMany(p => reader.GetGenericParameter(p).GetConstraints()).Select(c => reader.GetGenericParameterConstraint(c).Type),
        .. type.GetFields().Select(f => TypeOf(reader.GetBlobBytes(reader.GetFieldDefinition(f).Signature))).Where(static f => f is [0x11, ..] or [0x15, 0x11, ..]).SelectMany(StubBody.NamedIn),
    ];

    /// <summary>필드의 서명에서 형식만. volatile인 필드처럼 앞에 수식자가 붙은 것도 있다.</summary>
    static byte[] TypeOf(byte[] field)
    {
        var at = 1;
        return StubBody.Type(field, ref at);
    }

    /// <summary>JIT가 최적화하지 않게 빌드한 어셈블리인가(Debug 빌드). DebuggableAttribute의 두 생성자(DebuggingModes나 bool 둘) 모두 넷째 바이트가 말한다(ECMA-335 II.23.3).</summary>
    public static bool IsUnoptimized(MetadataReader reader) => reader.IsAssembly && reader.GetAssemblyDefinition().GetCustomAttributes().Select(reader.GetCustomAttribute)
        .Any(a => Names.Instance.Of(reader, a) == "System.Diagnostics.DebuggableAttribute" && reader.GetBlobBytes(a.Value) is [_, _, _, var optimizer, ..] && (optimizer & 1) != 0);

    public static bool IsByRefLike(MetadataReader reader, TypeDefinitionHandle type) =>
        reader.GetTypeDefinition(type).GetCustomAttributes().Any(a => Names.Instance.Of(reader, reader.GetCustomAttribute(a)) == "System.Runtime.CompilerServices.IsByRefLikeAttribute");

    /// <summary>
    /// 형식 하나의 빈 것을 얻는 길. Own은 스스로 정한 빈 것(공개 정적 Empty)을 주는 필드나 접근자의 이름이다. Member는 다른 형식 안에 든 것일 때 바깥 형식의 것에서 이것을 얻는 인자 없는 공개 메서드의 이름(목록의
    /// GetEnumerator, 사전의 get_Keys)이고, InStruct는 그 바깥 형식이 구조체인가다. HasConstructor는 인자 없는 공개 생성자로 만들 수 있는가다.
    /// </summary>
    public sealed record EmptySource(string? Own, string? Member, bool InStruct, bool HasConstructor);

    /// <summary>.NET의 형식에서 빈 것을 얻는 길. 제품과 패키지의 형식이면 null이다: 그 생성자와 멤버가 무슨 일을 하는지 모른다.</summary>
    public EmptySource? EmptySourceOf(MetadataReader user, TypeReferenceHandle type)
    {
        if (FindInside(user, type) is not var (reader, handle) || !Frameworks.Value.Contains(reader.GetString(reader.GetAssemblyDefinition().Name))) return null;
        var found = reader.GetTypeDefinition(handle);
        var arity = found.GetGenericParameters().Count;
        // 멤버의 서명에 적힌 자신은 형식 인자가 제 형식 변수다.
        var self = Names.Instance.Of(reader, handle);
        if (arity > 0) self = Names.Instance.GetGenericInstantiation(self, [.. Enumerable.Range(0, arity).Select(static i => Names.Instance.GetGenericTypeParameter(null, i))]);

        // 상수는 읽을 자리가 없다: TypeCode.Empty 같은 enum의 멤버
        var isField = found.GetFields().Select(reader.GetFieldDefinition).Any(f => f.Attributes.HasFlag(FieldAttributes.Public | FieldAttributes.Static) && !f.Attributes.HasFlag(FieldAttributes.Literal)
            && reader.StringComparer.Equals(f.Name, "Empty") && f.DecodeSignature(Names.Instance, null) == self);
        var own = isField ? "Empty" : Plain(found, isStatic: true).Contains(("get_Empty", self)) ? "get_Empty" : null;
        var hasConstructor = !found.Attributes.HasFlag(TypeAttributes.Abstract) && Plain(found, isStatic: false).Contains((".ctor", "Void"));

        // 형식 인자를 더 받는 것(AlternateLookup)은 바깥 형식만으로 얻을 수 없고, ref struct는 자리에 담아 그 멤버를 부를 수 없다.
        if (found.GetDeclaringType() is not { IsNil: false } outer || reader.GetTypeDefinition(outer).GetGenericParameters().Count != arity || IsByRefLike(reader, outer)) return new(own, null, false, hasConstructor);
        var by = reader.GetTypeDefinition(outer);
        return new(own, Plain(by, isStatic: false).FirstOrDefault(m => m.Answer == self).Name, !by.BaseType.IsNil && Names.Instance.Of(reader, by.BaseType) == "System.ValueType", hasConstructor);

        // 인자도 형식 인자도 없는 공개 메서드의 이름과 답
        IEnumerable<(string Name, string Answer)> Plain(TypeDefinition of, bool isStatic) => of.GetMethods().Select(reader.GetMethodDefinition)
            .Where(m => m.Attributes.HasFlag(MethodAttributes.Public) && m.Attributes.HasFlag(MethodAttributes.Static) == isStatic && reader.GetBlobBytes(m.Signature) is [_, 0, ..])
            .Select(m => (reader.GetString(m.Name), m.DecodeSignature(Names.Instance, null).ReturnType));
    }

    /// <summary>이 CLI가 도는 .NET의 어셈블리들의 이름.</summary>
    static readonly Lazy<HashSet<string>> Frameworks = new(static () => [with(StringComparer.OrdinalIgnoreCase), .. Shared.SelectMany(static folder => Directory.EnumerateFiles(folder, "*.dll")).Select(static file => Path.GetFileNameWithoutExtension(file))]);

    /// <summary>다른 형식 안에 든 형식까지 찾는다.</summary>
    (MetadataReader Reader, TypeDefinitionHandle Type)? FindInside(MetadataReader user, TypeReferenceHandle type)
    {
        var reference = user.GetTypeReference(type);
        if (reference.ResolutionScope.Kind != HandleKind.TypeReference) return Find(user, reference);
        if (FindInside(user, (TypeReferenceHandle)reference.ResolutionScope) is not var (reader, outer)) return null;
        var name = user.GetString(reference.Name);
        foreach (var inner in reader.GetTypeDefinition(outer).GetNestedTypes())
            if (reader.StringComparer.Equals(reader.GetTypeDefinition(inner).Name, name)) return (reader, inner);
        return null;
    }

    static (bool IsStruct, bool IsPublic) Of(MetadataReader user, MemberReference member, MetadataReader reader, TypeDefinition type)
    {
        // System.Enum은 System.ValueType을 물려받지만 클래스다.
        var value = !type.BaseType.IsNil && Names.Instance.Of(reader, type.BaseType) is "System.ValueType" or "System.Enum" && !(reader.StringComparer.Equals(type.Name, "Enum") && reader.StringComparer.Equals(type.Namespace, "System"));
        // 없으면 상속한 멤버를 물려받은 형식의 것으로 적은 참조다.
        return (value, MethodOf(user, member, reader, type) is not { } method || (method.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public);
    }

    static MethodDefinition? MethodOf(MetadataReader user, MemberReference member, MetadataReader reader, TypeDefinition type)
    {
        var wanted = member.DecodeMethodSignature(Names.Instance, null);
        var name = user.GetString(member.Name);
        foreach (var method in type.GetMethods().Select(reader.GetMethodDefinition))
            if (reader.StringComparer.Equals(method.Name, name) && method.DecodeSignature(Names.Instance, null) is var signature && signature.Header.IsInstance == wanted.Header.IsInstance
                && signature.GenericParameterCount == wanted.GenericParameterCount && signature.ParameterTypes.SequenceEqual(wanted.ParameterTypes))
                return method;
        return null;
    }

    Image? Open(string assembly) => images.GetOrAdd(assembly, name => new(() => folders.Select(folder => Path.Combine(folder, name + ".dll")).FirstOrDefault(File.Exists) is { } file ? Image.Of(file) : null)).Value;

    sealed record Image(MetadataReader Reader, Dictionary<(string Space, string Name), TypeDefinitionHandle> Types, Dictionary<(string Space, string Name), string> Forwards)
    {
        public static Image? Of(string file)
        {
            var pe = new PEReader(ImmutableCollectionsMarshalled(File.ReadAllBytes(file)));
            if (!pe.HasMetadata) return null;
            var reader = pe.GetMetadataReader();
            Dictionary<(string, string), TypeDefinitionHandle> types = [];
            foreach (var handle in reader.TypeDefinitions)
                if (reader.GetTypeDefinition(handle) is var type && (type.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public) types[(reader.GetString(type.Namespace), reader.GetString(type.Name))] = handle;
            Dictionary<(string, string), string> forwards = [];
            foreach (var type in reader.ExportedTypes.Select(reader.GetExportedType))
                if (type.Implementation.Kind == HandleKind.AssemblyReference) forwards[(reader.GetString(type.Namespace), reader.GetString(type.Name))] = reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)type.Implementation).Name);
            return new(reader, types, forwards);
        }

        static ImmutableArray<byte> ImmutableCollectionsMarshalled(byte[] bytes) => System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(bytes);
    }

    /// <summary>서명의 형식을 이름으로. 어셈블리마다 토큰이 달라 이름으로 견준다.</summary>
    sealed class Names : ISignatureTypeProvider<string, object?>
    {
        public static Names Instance { get; } = new();

        public string Of(MetadataReader reader, EntityHandle handle) => handle.Kind switch
        {
            HandleKind.TypeReference => GetTypeFromReference(reader, (TypeReferenceHandle)handle, 0),
            HandleKind.TypeDefinition => GetTypeFromDefinition(reader, (TypeDefinitionHandle)handle, 0),
            _ => "",
        };

        /// <summary>특성의 형식. 특성을 정의한 어셈블리 자신이 쓴 것도 안다.</summary>
        public string Of(MetadataReader reader, CustomAttribute attribute) => attribute.Constructor.Kind == HandleKind.MethodDefinition
            ? Of(reader, reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType()) : Of(reader, reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent);

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) =>
            reader.GetTypeReference(handle) is var type && type.ResolutionScope.Kind == HandleKind.TypeReference ? GetTypeFromReference(reader, (TypeReferenceHandle)type.ResolutionScope, 0) + "/" + reader.GetString(type.Name)
                : reader.GetString(type.Namespace) + "." + reader.GetString(type.Name);

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
            reader.GetTypeDefinition(handle) is var type && type.GetDeclaringType() is { IsNil: false } outer ? GetTypeFromDefinition(reader, outer, 0) + "/" + reader.GetString(type.Name) : reader.GetString(type.Namespace) + "." + reader.GetString(type.Name);

        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + shape.Rank.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]";

        public string GetByReferenceType(string elementType) => elementType + "&";

        public string GetPointerType(string elementType) => elementType + "*";

        public string GetPinnedType(string elementType) => elementType;

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => genericType + "<" + string.Join(",", typeArguments) + ">";

        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public string GetFunctionPointerType(MethodSignature<string> signature) => signature.ReturnType + "(" + string.Join(",", signature.ParameterTypes) + ")";
    }
}
