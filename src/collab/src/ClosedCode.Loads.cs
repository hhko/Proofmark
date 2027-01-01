using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Proofmark.Cli;

/// <summary>
/// 형식을 싣거나 처음 쓸 때 도는 다른 어셈블리의 모듈 초기화(#362). 정적 필드가 구조체이면 .NET은 그 클래스를 처음 쓸 때 빈 값을 담을 물건부터 만들고, 그때 구조체와 그 형식 인자가 든 어셈블리의 모듈 초기화가 돈다
/// (.NET 11.0.1의 MethodTable::AllocateStaticBox). 필드를 읽지 않아도 돌고, 최적화를 끄고 빌드한 어셈블리의 클래스는 코드가 그 형식을 싣기만 해도 돈다(MethodTable::DoFullyLoad).
/// 어느 쪽으로 빌드했는지는 가리지 않고 싣기만 하는 것까지 센다: 최적화는 프로파일러나 환경 변수로도 꺼진다.
/// </summary>
internal sealed partial class ClosedCode
{
    /// <summary>토큰과 서명마다, 그것을 지나는 코드가 싣는 형식 때문에 도는 모듈 초기화. 알 수 없으면 까닭이다.</summary>
    readonly Dictionary<(Code, int), (string? Reason, HashSet<Node> Starts)> loadedAt = [];

    /// <summary>형식마다, 그것을 실을 때 도는 모듈 초기화. 알 수 없으면 까닭이다.</summary>
    readonly Dictionary<Node, (string? Reason, HashSet<Node> Starts)> loadedWith = [];

    /// <summary>
    /// 물건의 필드를 이름으로 읽는 단언. 그러면 클래스인 필드의 형식도 실린다. MSTest 4.5.3과 NUnit 5.0.0은 이것들뿐이고, xUnit 4.0.4와 TUnit 1.96.0은 거의 모든 단언이 견주거나 떨어진 글을 적으며 읽는다(IL에서 확인).
    /// </summary>
    static readonly HashSet<string> FieldReaders = ["AreEquivalent", "AreNotEquivalent", "By"];

    bool? readsFields;

    /// <summary>이 앱의 단언이 물건의 필드를 읽을 수 있는가. 어느 물건을 넘기는지는 따지지 않는다.</summary>
    bool ReadsFields => readsFields ??= tools.Overlaps(["xunit.assert", "xunit.v3.assert", "TUnit.Assertions"])
        || own.Select(Load).OfType<Code>().Any(static code => code.Reader.MemberReferences.Any(one => IsFieldReader(code.Reader, code.Reader.GetMemberReference(one))));

    static bool IsFieldReader(MetadataReader reader, MemberReference member) => FieldReaders.Contains(reader.GetString(member.Name));

    /// <summary>토큰을 지나는 코드가 싣는 것.</summary>
    string? AddLoaded(Code code, int token, List<Node> next)
    {
        if (!loadedAt.TryGetValue((code, token), out var known))
        {
            HashSet<Node> starts = [];
            loadedAt[(code, token)] = known = (LoadedBy(code, MetadataTokens.EntityHandle(token), starts), starts);
        }

        next.AddRange(known.Starts);
        return known.Reason;
    }

    /// <summary>메서드를 부르거나 돌릴 때 싣는 것: 받는 것과 돌려주는 것, 지역 변수, 잡는 예외의 형식.</summary>
    string? AddLoaded(Code code, MethodDefinition method, List<Node> next)
    {
        var reader = code.Reader;
        if (AddSigned(method.Signature, Blob.Method) is { } wrong) return wrong;
        if (method.RelativeVirtualAddress == 0 || (method.ImplAttributes & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL) return null;
        var body = code.Pe.GetMethodBody(method.RelativeVirtualAddress);
        // 지역 변수의 서명은 형식 인자의 서명과 모양이 같다: 머리 하나, 수, 형식들
        if (!body.LocalSignature.IsNil && AddSigned(reader.GetStandaloneSignature(body.LocalSignature).Signature, Blob.Arguments) is { } other) return other;
        foreach (var region in body.ExceptionRegions)
            if (region.Kind == ExceptionRegionKind.Catch && AddLoaded(code, MetadataTokens.GetToken(region.CatchType), next) is { } last) return last;
        return null;

        string? AddSigned(BlobHandle signature, Blob kind)
        {
            // 토큰은 표의 번호(0x01에서 0x2C)로 시작하므로 음수와 겹치지 않는다.
            var key = ~MetadataTokens.GetHeapOffset(signature);
            if (!loadedAt.TryGetValue((code, key), out var known))
            {
                HashSet<Node> starts = [];
                loadedAt[(code, key)] = known = (LoadedBy(code, Types(reader, reader.GetBlobBytes(signature), kind), starts), starts);
            }

            next.AddRange(known.Starts);
            return known.Reason;
        }
    }

    string? LoadedBy(Code code, EntityHandle handle, HashSet<Node> starts)
    {
        var reader = code.Reader;
        switch (handle.Kind)
        {
            case HandleKind.MethodDefinition:
                return LoadedBy(code, reader.GetMethodDefinition((MethodDefinitionHandle)handle).GetDeclaringType(), starts);
            case HandleKind.FieldDefinition:
                var field = reader.GetFieldDefinition((FieldDefinitionHandle)handle);
                return LoadedBy(code, field.GetDeclaringType(), starts) ?? LoadedBy(code, Types(reader, reader.GetBlobBytes(field.Signature), Blob.Field), starts) ?? StartedByThread(new(code, field.GetDeclaringType()), field, starts);
            case HandleKind.TypeDefinition or HandleKind.TypeReference or HandleKind.TypeSpecification:
                return LoadedBy(code, [handle], starts);
            case HandleKind.MethodSpecification:
                var made = reader.GetMethodSpecification((MethodSpecificationHandle)handle);
                return LoadedBy(code, Types(reader, reader.GetBlobBytes(made.Signature), Blob.Arguments), starts) ?? LoadedBy(code, made.Method, starts);
            case HandleKind.MemberReference:
                var member = reader.GetMemberReference((MemberReferenceHandle)handle);
                if (LoadedBy(code, member.Parent, starts) is { } wrong) return wrong;
                if (member.GetKind() != MemberReferenceKind.Field)
                    return IsFieldReader(reader, member) && !IsOwn(code) && ParentOf(reader, member) is { } parent && IsTool(reader, parent) ? "reads the fields of objects through the test framework in a package" : null;
                if (LoadedBy(code, Types(reader, reader.GetBlobBytes(member.Signature), Blob.Field), starts) is { } other) return other;
                for (var at = NodeOf(code, member.Parent); at is { } type; at = NodeOf(type.Code, Definition(type).BaseType))
                    foreach (var one in Definition(type).GetFields().Select(type.Code.Reader.GetFieldDefinition))
                        if (type.Code.Reader.StringComparer.Equals(one.Name, reader.GetString(member.Name))) return StartedByThread(type, one, starts);
                return null;
            default:
                return null;
        }
    }

    string? LoadedBy(Code code, IEnumerable<EntityHandle> types, HashSet<Node> starts)
    {
        foreach (var type in types)
        {
            if (type.Kind == HandleKind.TypeSpecification)
            {
                if (LoadedBy(code, Types(code.Reader, code.Reader.GetBlobBytes(code.Reader.GetTypeSpecification((TypeSpecificationHandle)type).Signature), Blob.Type), starts) is { } inner) return inner;
            }
            else if (NodeOf(code, type) is { } found)
            {
                var (reason, more) = LoadedWith(found);
                if (reason is not null) return reason;
                starts.UnionWith(more);
            }
            else if (type.Kind == HandleKind.TypeReference && IsLost(code, (TypeReferenceHandle)type)) return Lost;
        }

        return null;
    }

    /// <summary>형식 하나를 실을 때 도는 것. 기반 형식, 인터페이스, 구조체인 필드의 형식, 형식 인자까지 함께 싣는다.</summary>
    (string? Reason, HashSet<Node> Starts) LoadedWith(Node root)
    {
        if (loadedWith.TryGetValue(root, out var before)) return before;
        HashSet<Node> met = [root], starts = [], started = [];
        Stack<Node> left = new(met);
        string? reason = null;
        while (reason is null && left.TryPop(out var type))
        {
            if (loadedWith.TryGetValue(type, out var known))
            {
                reason = known.Reason;
                starts.UnionWith(known.Starts);
            }
            else reason = Look(type);
        }

        // 아무것도 돌지 않으면 지나온 형식도 모두 그렇다.
        if (reason is null && starts.Count == 0) foreach (var type in met) loadedWith.TryAdd(type, (null, starts));
        return loadedWith[root] = (reason, starts);

        string? Look(Node node)
        {
            var (code, reader, type) = (node.Code, node.Code.Reader, Definition(node));
            if (code.Beside is { } beside && beside.Types.TryGetValue(NameOf(reader, (TypeDefinitionHandle)node.Handle), out var twin) && met.Add(new(beside, twin))) left.Push(new(beside, twin));
            foreach (var above in type.GetInterfaceImplementations().Select(i => reader.GetInterfaceImplementation(i).Interface).Append(type.BaseType))
                if (!above.IsNil && Enter(code, above) is { } wrong) return wrong;
            var isStruct = IsOfFramework(code, type.BaseType, "System", "ValueType");
            foreach (var field in type.GetFields().Select(reader.GetFieldDefinition))
            {
                // 상수는 자리가 없다. 열거형의 값들도 그렇다.
                if ((field.Attributes & FieldAttributes.Literal) != 0) continue;
                var (isStatic, signature) = ((field.Attributes & FieldAttributes.Static) != 0, reader.GetBlobBytes(field.Signature));
                var isInline = IsStruct(code, signature);
                // 클래스인 필드는 싣지 않는다. 구조체의 필드는 .NET이 구조체를 견줄 때 하나씩 읽는다.
                if (!isInline && (isStatic || !isStruct)) continue;
                foreach (var held in Types(reader, signature, Blob.Field))
                {
                    if (Enter(code, held) is { } wrong) return wrong;
                    if (isStatic && !IsOfThread(reader, field) && AddStarts(code, held, started, starts) is { } other) return other;
                }
            }

            return null;
        }

        string? Enter(Code code, EntityHandle type)
        {
            if (type.Kind == HandleKind.TypeSpecification)
            {
                foreach (var inner in Types(code.Reader, code.Reader.GetBlobBytes(code.Reader.GetTypeSpecification((TypeSpecificationHandle)type).Signature), Blob.Type)) if (Enter(code, inner) is { } wrong) return wrong;
                return null;
            }

            if (NodeOf(code, type) is { } found)
            {
                if (met.Add(found)) left.Push(found);
                return null;
            }

            return type.Kind == HandleKind.TypeReference && IsLost(code, (TypeReferenceHandle)type) ? Lost : null;
        }
    }

    /// <summary>스레드마다 따로인 필드의 자리는 싣거나 처음 쓸 때가 아니라, 그 클래스의 그런 필드를 처음 쓸 때 한꺼번에 잡는다.</summary>
    string? StartedByThread(Node type, FieldDefinition used, HashSet<Node> starts)
    {
        var reader = type.Code.Reader;
        if ((used.Attributes & FieldAttributes.Static) == 0 || !IsOfThread(reader, used)) return null;
        HashSet<Node> met = [];
        foreach (var field in Definition(type).GetFields().Select(reader.GetFieldDefinition).Where(field => (field.Attributes & FieldAttributes.Static) != 0 && IsOfThread(reader, field)))
            if (reader.GetBlobBytes(field.Signature) is var signature && IsStruct(type.Code, signature))
                foreach (var held in Types(reader, signature, Blob.Field)) if (AddStarts(type.Code, held, met, starts) is { } wrong) return wrong;
        return null;
    }

    static bool IsOfThread(MetadataReader reader, FieldDefinition field) => field.GetCustomAttributes().Any(a => EngineStubs.AttributeType(reader, reader.GetCustomAttribute(a)) == ("System", "ThreadStaticAttribute"));

    /// <summary>필드의 서명이 구조체인가. 열거형은 수이다.</summary>
    bool IsStruct(Code code, byte[] signature)
    {
        var at = 1;
        while (signature[at] is 0x1F or 0x20)
        {
            at++;
            StubBody.Number(signature, ref at);
        }

        if (signature[at] == 0x15) return signature[at + 1] == 0x11;
        return signature[at] == 0x11 && !(NodeOf(code, StubBody.Named(signature.AsSpan(at + 1))) is { } found && IsOfFramework(found.Code, Definition(found).BaseType, "System", "Enum"));
    }
}
