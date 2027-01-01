using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Text;

namespace Proofmark.Cli;

/// <summary>
/// 사용자에게 보일 제품 메서드의 이름(#226). C#에서 읽는 대로 <c>네임스페이스.형식.메서드(인자의 형식)</c>이고, 속성은 이름만이다. 안쪽 형식도 점으로 잇는다.
/// 인자의 형식에는 네임스페이스를 붙이지 않는다. 그래서 두 메서드의 이름이 같아지면 붙이고, 그래도 같으면 돌려주는 형식(형식을 바꾸는 연산자)과 파일을 붙인다(<see cref="Distinct"/>): 이름이 같으면
/// 한 메서드가 낸 답이 다른 메서드의 것으로 읽힌다.
/// </summary>
internal static class MethodNames
{
    /// <summary>메서드마다 이름 하나. 받은 순서대로이고 서로 다르다.</summary>
    public static IReadOnlyList<string> Of(IReadOnlyList<(MetadataReader Reader, MethodDefinitionHandle Method)> methods)
    {
        Dictionary<MetadataReader, Dictionary<MethodDefinitionHandle, PropertyDefinitionHandle>> getters = [];
        foreach (var reader in methods.Select(static m => m.Reader).Distinct())
        {
            var own = getters[reader] = [];
            foreach (var handle in reader.PropertyDefinitions)
                if (reader.GetPropertyDefinition(handle).GetAccessors().Getter is { IsNil: false } getter) own[getter] = handle;
        }

        string[] names = [.. methods.Select(m => Name(m, isLong: false))];
        Distinct(names, i => Name(methods[i], isLong: true));
        // 돌려주는 형식만 다를 수 있는 것은 형식을 바꾸는 연산자뿐이다.
        Distinct(names, i => names[i] + (methods[i].Reader.GetString(methods[i].Reader.GetMethodDefinition(methods[i].Method).Name) is "op_Implicit" or "op_Explicit" ? ": " + Signature(methods[i], isLong: false).ReturnType : ""));
        Distinct(names, i => names[i] + " in " + methods[i].Reader.GetString(methods[i].Reader.GetAssemblyDefinition().Name) + ".dll");
        return names;

        string Name((MetadataReader Reader, MethodDefinitionHandle Method) one, bool isLong)
        {
            var (reader, definition) = (one.Reader, one.Reader.GetMethodDefinition(one.Method));
            var name = new StringBuilder(TypeName(reader, definition.GetDeclaringType())).Append('.');
            var types = Signature(one, isLong).ParameterTypes;
            var property = getters[reader].TryGetValue(one.Method, out var own) ? reader.GetString(reader.GetPropertyDefinition(own).Name) : ExtensionOf(reader, definition);
            name.Append(property ?? reader.GetString(definition.Name));
            if (property is null || types.Length > 0) name.Append(Arguments(reader, definition.GetGenericParameters(), 0)).Append('(').AppendJoin(", ", Marked(reader, definition, types)).Append(')');
            return name.ToString();
        }
    }

    /// <summary>확장 속성의 getter면 속성의 이름. 본문은 바깥 클래스의 정적 메서드에 있고, 속성은 컴파일러가 만든 안쪽 형식에 적혀 있다.</summary>
    static string? ExtensionOf(MetadataReader reader, MethodDefinition method) => reader.GetString(method.Name) is ['g', 'e', 't', '_', .. var name]
        && reader.GetTypeDefinition(method.GetDeclaringType()).GetNestedTypes().Select(reader.GetTypeDefinition).Any(inner => reader.GetString(inner.Name).StartsWith('<') && inner.GetProperties().Any(p => reader.StringComparer.Equals(reader.GetPropertyDefinition(p).Name, name)))
            ? name : null;

    /// <summary>같은 이름이 둘 이상이면 그것들을 모두 <paramref name="other"/>로 바꾼다. 바꿔도 그대로 같으면 두고, 다음 것이 가른다.</summary>
    static void Distinct(string[] names, Func<int, string> other)
    {
        foreach (var same in names.Index().GroupBy(static n => n.Item, static n => n.Index, StringComparer.Ordinal).Where(static g => g.Skip(1).Any()).ToList())
        {
            string[] others = [.. same.Select(other)];
            if (others.Any(name => name != others[0])) foreach (var (at, name) in same.Zip(others)) names[at] = name;
        }
    }

    static MethodSignature<string> Signature((MetadataReader Reader, MethodDefinitionHandle Method) one, bool isLong)
    {
        var method = one.Reader.GetMethodDefinition(one.Method);
        return method.DecodeSignature(isLong ? Types.Long : Types.Short, new(one.Reader, method.GetDeclaringType(), method.GetGenericParameters()));
    }

    /// <summary>ref 인자에 쓴 대로 out이나 in을 붙인다. 서명에는 참조라는 것만 있다.</summary>
    static IEnumerable<string> Marked(MetadataReader reader, MethodDefinition method, ImmutableArray<string> types)
    {
        var flags = method.GetParameters().Select(reader.GetParameter).ToDictionary(static p => p.SequenceNumber, static p => p.Attributes & (ParameterAttributes.In | ParameterAttributes.Out));
        return types.Index().Select(t => !t.Item.StartsWith("ref ", StringComparison.Ordinal) ? t.Item : flags.GetValueOrDefault(t.Index + 1) switch
        {
            ParameterAttributes.Out => "out" + t.Item[3..],
            ParameterAttributes.In => "in" + t.Item[3..],
            _ => t.Item,
        });
    }

    /// <summary>제품의 형식: 네임스페이스.바깥.안. 형식 인자는 그것을 적은 형식에 붙는다.</summary>
    static string TypeName(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        var outer = type.GetDeclaringType();
        var name = Plain(reader.GetString(type.Name)) + Arguments(reader, type.GetGenericParameters(), outer.IsNil ? 0 : reader.GetTypeDefinition(outer).GetGenericParameters().Count);
        return outer.IsNil ? (type.Namespace.IsNil ? "" : reader.GetString(type.Namespace) + ".") + name : TypeName(reader, outer) + "." + name;
    }

    /// <summary>제 형식 인자의 이름들. 안쪽 형식은 바깥의 것 <paramref name="skipped"/>개를 앞에 되풀이해 갖는다.</summary>
    static string Arguments(MetadataReader reader, GenericParameterHandleCollection parameters, int skipped) =>
        parameters.Count <= skipped ? "" : "<" + string.Join(", ", parameters.Skip(skipped).Select(p => reader.GetString(reader.GetGenericParameter(p).Name))) + ">";

    /// <summary>제네릭의 이름 끝에 붙는 형식 인자의 수와, 파일 전용 형식에 컴파일러가 붙인 앞부분을 뺀 이름.</summary>
    static string Plain(string name)
    {
        if (name.StartsWith('<') && name.IndexOf(">F", StringComparison.Ordinal) is > 0 and var mark && name.IndexOf("__", mark, StringComparison.Ordinal) is > 0 and var end) name = name[(end + 2)..];
        return name.IndexOf('`') is >= 0 and var count ? name[..count] : name;
    }

    /// <summary>형식 변수의 이름을 찾을 곳.</summary>
    readonly record struct Scope(MetadataReader Reader, TypeDefinitionHandle Type, GenericParameterHandleCollection Method);

    /// <summary>서명의 형식을 C#의 이름으로. Long이면 네임스페이스를 붙인다.</summary>
    sealed class Types(bool isLong) : ISignatureTypeProvider<string, Scope>
    {
        public static Types Short { get; } = new(isLong: false);

        public static Types Long { get; } = new(isLong: true);

        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
        {
            PrimitiveTypeCode.Boolean => "bool",
            PrimitiveTypeCode.Byte => "byte",
            PrimitiveTypeCode.SByte => "sbyte",
            PrimitiveTypeCode.Char => "char",
            PrimitiveTypeCode.Int16 => "short",
            PrimitiveTypeCode.UInt16 => "ushort",
            PrimitiveTypeCode.Int32 => "int",
            PrimitiveTypeCode.UInt32 => "uint",
            PrimitiveTypeCode.Int64 => "long",
            PrimitiveTypeCode.UInt64 => "ulong",
            PrimitiveTypeCode.Single => "float",
            PrimitiveTypeCode.Double => "double",
            PrimitiveTypeCode.IntPtr => "nint",
            PrimitiveTypeCode.UIntPtr => "nuint",
            PrimitiveTypeCode.String => "string",
            PrimitiveTypeCode.Object => "object",
            PrimitiveTypeCode.Void => "void",
            _ => typeCode.ToString(),
        };

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeDefinition(handle);
            return Written(reader, type.Namespace, type.GetDeclaringType() is { IsNil: false } outer ? GetTypeFromDefinition(reader, outer, 0) : null, type.Name);
        }

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);
            var name = Written(reader, type.Namespace, type.ResolutionScope.Kind == HandleKind.TypeReference ? GetTypeFromReference(reader, (TypeReferenceHandle)type.ResolutionScope, 0) : null, type.Name);
            return reader.StringComparer.Equals(type.Name, "Decimal") && reader.StringComparer.Equals(type.Namespace, "System") ? "decimal" : name;
        }

        /// <summary>제네릭이면 형식 인자의 수가 이름에 남는다. 그 수로 인자를 나눈 뒤에 지운다(<see cref="GetGenericInstantiation"/>).</summary>
        string Written(MetadataReader reader, StringHandle space, string? outer, StringHandle name) =>
            outer is not null ? outer + "." + reader.GetString(name) : (isLong && !space.IsNil ? reader.GetString(space) + "." : "") + reader.GetString(name);

        public string GetTypeFromSpecification(MetadataReader reader, Scope genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
        {
            if (genericType is "Nullable`1" or "System.Nullable`1") return typeArguments[0] + "?";
            if (typeArguments.Length > 1 && (genericType.StartsWith("ValueTuple`", StringComparison.Ordinal) || genericType.StartsWith("System.ValueTuple`", StringComparison.Ordinal))) return "(" + string.Join(", ", typeArguments) + ")";
            var (name, used) = (new StringBuilder(), 0);
            foreach (var part in genericType.Split('.'))
            {
                if (name.Length > 0) name.Append('.');
                name.Append(Plain(part));
                if (part.IndexOf('`') is not (>= 0 and var mark) || !int.TryParse(part.AsSpan(mark + 1), out var count)) continue;
                name.Append('<').AppendJoin(", ", typeArguments.Skip(used).Take(count)).Append('>');
                used += count;
            }

            return name.ToString();
        }

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetArrayType(string elementType, ArrayShape shape) => $"{elementType}[{new string(',', shape.Rank - 1)}]";

        public string GetByReferenceType(string elementType) => "ref " + elementType;

        public string GetPointerType(string elementType) => elementType + "*";

        public string GetPinnedType(string elementType) => elementType;

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;

        public string GetFunctionPointerType(MethodSignature<string> signature) => $"delegate*<{string.Join(", ", [.. signature.ParameterTypes, signature.ReturnType])}>";

        public string GetGenericMethodParameter(Scope genericContext, int index) => genericContext.Reader.GetString(genericContext.Reader.GetGenericParameter(genericContext.Method[index]).Name);

        public string GetGenericTypeParameter(Scope genericContext, int index) =>
            genericContext.Reader.GetString(genericContext.Reader.GetGenericParameter(genericContext.Reader.GetTypeDefinition(genericContext.Type).GetGenericParameters()[index]).Name);
    }
}
