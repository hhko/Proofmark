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

    /// <summary>시간의 길이를 받는 메서드인가. <paramref name="counts"/>면 수도 밀리초나 초로 본다.</summary>
    public static bool TakesTime(MemberReference member, bool counts) => member.DecodeMethodSignature(Names.Instance, null).ParameterTypes.Any(type => type.Contains("System.TimeSpan", StringComparison.Ordinal) || (counts && type is "Int32" or "Int64" or "Double"));

    /// <summary>COM 부품을 만드는 클래스([ComImport])인가. .NET의 것은 표로 본다.</summary>
    public bool IsImported(MetadataReader user, TypeReference type) =>
        !user.StringComparer.StartsWith(type.Namespace, "System") && Find(user, type) is var (reader, found) && (reader.GetTypeDefinition(found).Attributes & TypeAttributes.Import) != 0;

    /// <summary>ref struct인가. 정의를 찾지 못하면(다른 형식 안의 형식도) null이다.</summary>
    public bool? IsByRefLike(MetadataReader user, TypeReferenceHandle type)
    {
        var reference = user.GetTypeReference(type);
        return Find(user, reference) is var (reader, found) ? IsByRefLike(reader, found) : null;
    }

    public static bool IsByRefLike(MetadataReader reader, TypeDefinitionHandle type) =>
        reader.GetTypeDefinition(type).GetCustomAttributes().Any(a => Names.Instance.Of(reader, reader.GetCustomAttribute(a)) == "System.Runtime.CompilerServices.IsByRefLikeAttribute");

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
