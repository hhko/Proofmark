using System.Reflection;
using System.Reflection.Metadata;

namespace Proofmark.Cli;

/// <summary>
/// 정적 필드 가운데 바뀔 수 있는 것을 가린다(<see cref="PropertyReach.Shares"/>). 그런 필드에 닿는 property는 나란히 돌리지 않는다: 서로가 남긴 것을 볼 수 있다. 바뀌지 않는다고 아는 것만 뺀다. 모르는 것을
/// 바뀐다고 보면 하나씩 돌리느라 느릴 뿐이다.
/// </summary>
internal static class SharedFields
{
    /// <summary>정적 읽기 전용 필드에 담기면 바뀌지 않는 .NET과 엔진의 형식. 별표는 그 앞까지만 본다. 제네릭은 인자도 그래야 한다.</summary>
    static readonly Dictionary<string, string[]> Constant = new(StringComparer.Ordinal)
    {
        ["System"] = ["Version", "Uri", "Type", "StringComparer", "Nullable`1", "ValueTuple*", "Tuple*"],
        ["System.Buffers"] = ["SearchValues`1"],
        ["System.Collections.Frozen"] = ["Frozen*"],
        ["System.Collections.Immutable"] = ["Immutable*"],
        ["System.Numerics"] = ["BigInteger", "Complex"],
        ["System.Text"] = ["Rune", "CompositeFormat"],
        ["System.Text.RegularExpressions"] = ["Regex", "RegexOptions"],
        ["System.Threading"] = ["Lock"],
        ["Proofmark"] = ["Gen`1"],
    };

    /// <summary>컴파일러가 만든 형식인가: 람다와 대리자의 캐시, 상수 표. 거기에는 사용자의 상태가 없다.</summary>
    public static bool IsGenerated(string type) => type.StartsWith("<>", StringComparison.Ordinal) || type.StartsWith("<PrivateImplementationDetails>", StringComparison.Ordinal);

    /// <summary>
    /// 이 정적 필드에 닿는 property들이 서로를 볼 수 있는가. <paramref name="resolve"/>는 우리가 보는 어셈블리의 형식을 찾아 주고, 모르는 것이면 null이다.
    /// </summary>
    public static bool IsShared(MetadataReader reader, FieldDefinition field, Func<MetadataReader, EntityHandle, (MetadataReader Reader, TypeDefinitionHandle Type)?> resolve)
    {
        if ((field.Attributes & (FieldAttributes.Literal | FieldAttributes.HasFieldRVA)) != 0 || IsGenerated(reader.GetString(reader.GetTypeDefinition(field.GetDeclaringType()).Name))) return false;
        return (field.Attributes & FieldAttributes.InitOnly) == 0 || !new Reading(resolve).IsConstant(reader, field);
    }

    sealed class Reading(Func<MetadataReader, EntityHandle, (MetadataReader Reader, TypeDefinitionHandle Type)?> resolve)
    {
        /// <summary>보고 있는 형식. 제 형식의 필드를 가진 것(연결 목록)은 나머지 필드가 정한다.</summary>
        readonly HashSet<(MetadataReader, TypeDefinitionHandle)> met = [];

        public bool IsConstant(MetadataReader reader, FieldDefinition field)
        {
            var blob = reader.GetBlobBytes(field.Signature);
            var at = 1;
            return One(reader, blob, ref at);
        }

        bool One(MetadataReader reader, byte[] blob, ref int at)
        {
            var kind = blob[at++];
            switch (kind)
            {
                // 숫자, 문자, 참거짓, 문자열, 주소
                case >= 0x02 and <= 0x0E or 0x18 or 0x19:
                    return true;
                // volatile 같은 꾸밈
                case 0x1F or 0x20:
                    StubBody.Number(blob, ref at);
                    return One(reader, blob, ref at);
                case 0x11 or 0x12:
                    return Named(reader, Token(blob, ref at), kind == 0x11);
                case 0x15:
                    var isValue = blob[at++] == 0x11;
                    var constant = Named(reader, Token(blob, ref at), isValue, isGeneric: true);
                    for (var left = StubBody.Number(blob, ref at); left > 0; left--) constant &= One(reader, blob, ref at);
                    return constant;
                default:
                    // 배열, object, 형식 매개 변수, 함수 포인터. 뒤의 바이트를 다 읽지 않으므로 바깥도 거짓이어야 한다.
                    at = blob.Length;
                    return false;
            }
        }

        static EntityHandle Token(byte[] blob, ref int at)
        {
            var coded = StubBody.Number(blob, ref at);
            return (coded & 3) switch
            {
                0 => System.Reflection.Metadata.Ecma335.MetadataTokens.TypeDefinitionHandle(coded >> 2),
                1 => System.Reflection.Metadata.Ecma335.MetadataTokens.TypeReferenceHandle(coded >> 2),
                _ => System.Reflection.Metadata.Ecma335.MetadataTokens.TypeSpecificationHandle(coded >> 2),
            };
        }

        bool Named(MetadataReader reader, EntityHandle type, bool isValue, bool isGeneric = false)
        {
            if (resolve(reader, type) is { } found) return !isGeneric && Holds(found.Reader, found.Type);
            if (type.Kind != HandleKind.TypeReference) return false;
            var named = reader.GetTypeReference((TypeReferenceHandle)type);
            var (space, name) = (reader.GetString(named.Namespace), reader.GetString(named.Name));
            // System의 제네릭 아닌 구조체는 값이거나 열거형이다.
            if (isValue && !isGeneric && space == "System") return true;
            return Constant.TryGetValue(space, out var names) && Array.Exists(names, one => one[^1] == '*' ? name.StartsWith(one[..^1], StringComparison.Ordinal) : name == one);
        }

        /// <summary>사용자나 패키지의 형식이 바뀌지 않는가: 모든 필드가 읽기 전용이고 바뀌지 않는 형식이다.</summary>
        bool Holds(MetadataReader reader, TypeDefinitionHandle handle)
        {
            if (!met.Add((reader, handle))) return true;
            var type = reader.GetTypeDefinition(handle);
            foreach (var one in type.GetFields())
            {
                var field = reader.GetFieldDefinition(one);
                // 열거형의 값 하나는 읽기 전용이 아니다. 담은 필드가 읽기 전용이면 바뀌지 않는다.
                if ((field.Attributes & (FieldAttributes.Static | FieldAttributes.SpecialName)) != 0) continue;
                if ((field.Attributes & FieldAttributes.InitOnly) == 0 || !IsConstant(reader, field)) return false;
            }

            var above = type.BaseType;
            if (above.IsNil) return false;
            if (resolve(reader, above) is { } found) return Holds(found.Reader, found.Type);
            return above.Kind == HandleKind.TypeReference && reader.GetTypeReference((TypeReferenceHandle)above) is var root && reader.StringComparer.Equals(root.Namespace, "System")
                && reader.GetString(root.Name) is "Object" or "ValueType" or "Enum";
        }
    }
}
