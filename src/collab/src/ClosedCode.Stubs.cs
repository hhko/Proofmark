using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Proofmark.Cli;

/// <summary>
/// 틀린 코드(<see cref="EngineStubs"/>)에서만 도는 것(#362). 고른 property는 틀린 코드로도 돌린다. 틀린 코드는 원래 코드가 한 번도 만들지 않던 제품의 물건을 만들어 돌려주는데, 그 클래스의 이름이 서명에만 있을 수 있다.
/// </summary>
internal sealed partial class ClosedCode
{
    /// <summary>제품마다, 생성기가 만든 접근자. 틀리게 하지 않는다.</summary>
    readonly Dictionary<Code, HashSet<MethodDefinitionHandle>> generated = [];

    /// <summary>
    /// 이 제품 메서드가 틀릴 때 더 닿는 것: 답의 형식들. 닫히지 않은 것이면 까닭을 돌려준다.
    /// </summary>
    string? WhenWrong(Code code, MethodDefinitionHandle method, List<Node> next)
    {
        var reader = code.Reader;
        var definition = reader.GetMethodDefinition(method);
        var signature = reader.GetBlobReader(definition.Signature);
        // 이름 있는 형식(0x11, 0x12)이 없으면 만들 물건도, 깨울 어셈블리도 없다.
        if (signature.IndexOf(0x11) < 0 && signature.IndexOf(0x12) < 0) return null;
        if (!generated.TryGetValue(code, out var accessors)) generated[code] = accessors = EngineStubs.GeneratedAccessors(reader);
        return EngineStubs.IsWrong(reader, method, accessors) ? AddAnswers(code, StubBody.AnswersOf(reader, definition), next) : null;
    }

    /// <summary>
    /// 틀린 코드가 빈 물건을 만드는 형식이 더 닿는 것. 물건이 생기는 길(답, out 인자, 형식 인자, 대리자, 본문이 없는 멤버, 다른 물건의 필드)은 많지만 모두 이 한 곳을 지난다. 만드는 쪽(<see cref="BlankObjects"/>)이 만드는 것이 늘면 여기에 더한다.
    /// <list type="bullet">
    /// <item>코드가 그 형식을 가리킨 것과 같다: 정적 생성자가 돌고, 물건을 받은 쪽이 가상 메서드를 부른다. 그 본문은 원래 것으로 본다. 메서드 하나만 틀리고 나머지는 원래대로 도는 일이 있다.</item>
    /// <item>물려받은 것까지, 필드마다 그 형식의 물건이 생긴다.</item>
    /// <item>대리자는 부르면 답을 만든다. 본문이 없는 멤버도 그렇고, 인터페이스에서는 본문이 있는 것까지 그렇다. 누가 부르는지는 가리지 않는다.</item>
    /// </list>
    /// </summary>
    string? WhenBlank(Node node, List<Node> next)
    {
        next.Add(node with { IsBlank = false });
        var isOpen = (Definition(node).Attributes & (TypeAttributes.Interface | TypeAttributes.Abstract)) != 0;
        for (var at = node; ;)
        {
            var (code, reader, type) = (at.Code, at.Code.Reader, Definition(at));
            foreach (var field in type.GetFields().Select(reader.GetFieldDefinition))
                if ((field.Attributes & FieldAttributes.Static) == 0 && AddAnswers(code, [reader.GetBlobBytes(field.Signature)[1..]], next) is { } wrong) return wrong;
            var isDelegate = IsOfFramework(code, type.BaseType, "System", "MulticastDelegate");
            var isInterface = (type.Attributes & TypeAttributes.Interface) != 0;
            foreach (var method in type.GetMethods().Select(reader.GetMethodDefinition))
            {
                if (!(isDelegate ? reader.StringComparer.Equals(method.Name, "Invoke") : isOpen && ((method.Attributes & MethodAttributes.Abstract) != 0 || (isInterface && (method.Attributes & MethodAttributes.Virtual) != 0)))) continue;
                if (AddAnswers(code, StubBody.AnswersOf(reader, method), next) is { } wrong) return wrong;
            }

            foreach (var above in isInterface ? type.GetInterfaceImplementations().Select(i => reader.GetInterfaceImplementation(i).Interface) : type.BaseType.IsNil ? [] : [type.BaseType])
            {
                // 제네릭 기반 형식의 필드와 멤버는 형식 인자를 형식으로 쓴다.
                if (above.Kind == HandleKind.TypeSpecification && reader.GetBlobBytes(reader.GetTypeSpecification((TypeSpecificationHandle)above).Signature) is [0x15, ..] and var whole && AddArguments(code, whole, StubBody.ArgumentsAt(whole), next) is { } wrong) return wrong;
                if (isInterface && NodeOf(code, above) is { } one) next.Add(one with { IsBlank = true });
            }

            if (isInterface || type.BaseType.IsNil || NodeOf(code, type.BaseType) is not { } parent) return null;
            at = parent;
        }
    }

    /// <summary>형식 인자마다(<paramref name="at"/>은 그 수가 있는 자리) 빈 물건이 생길 수 있다: 답의 형식이 T면 부를 때의 형식을 만든다.</summary>
    string? AddArguments(Code code, byte[] signature, int at, List<Node> next)
    {
        List<byte[]> types = [];
        for (var left = StubBody.Number(signature, ref at); left > 0; left--) types.Add(StubBody.Type(signature, ref at));
        return AddAnswers(code, types, next);
    }

    /// <summary>빈 값을 만들 형식들. 형식을 적기만 해도 그 형식이 든 어셈블리의 모듈 초기화가 돈다(<see cref="AddStarts"/>).</summary>
    string? AddAnswers(Code code, IReadOnlyList<byte[]> types, List<Node> next)
    {
        HashSet<Node> met = [];
        foreach (var (at, one) in types.Index())
        {
            foreach (var (type, isMade) in StubBody.MadeIn(code.Reader, one))
            {
                if (isMade && NodeOf(code, type) is { } found) next.Add(found with { IsBlank = true });
                // 빈 배열은 원소의 형식이 든 어셈블리를 깨우지 않고 만들어진다. 다만 돌려주는 것(맨 앞)은 원래 코드에서도 답을 보는 제네릭 메서드(Answers.Tell)의 형식 인자가 되고, 그때는 배열이어도 깨운다.
                if ((at == 0 || one is not ([0x1D, ..] or [0x10, 0x1D, ..])) && AddStarts(code, type, met, next) is { } wrong) return wrong;
            }
        }

        return null;
    }

    /// <summary>
    /// 형식을 적은 코드가 컴파일될 때 도는 모듈 초기화들: 그 형식과, 기반 형식과, 형식 인자가 든 어셈블리의 것(.NET 11.0.1의 MethodTable::EnsureInstanceActive). 그 형식의 정적 생성자는 이때 돌지 않는다.
    /// </summary>
    string? AddStarts(Code code, EntityHandle type, HashSet<Node> met, ICollection<Node> next)
    {
        if (type.Kind == HandleKind.TypeSpecification)
        {
            foreach (var inner in Types(code.Reader, code.Reader.GetBlobBytes(code.Reader.GetTypeSpecification((TypeSpecificationHandle)type).Signature), Blob.Type)) if (AddStarts(code, inner, met, next) is { } wrong) return wrong;
            return null;
        }

        if (NodeOf(code, type) is not { } found) return type.Kind == HandleKind.TypeReference && IsLost(code, (TypeReferenceHandle)type) ? Lost : null;
        if (!met.Add(found)) return null;
        var module = MetadataTokens.TypeDefinitionHandle(1);
        foreach (var one in found.Code.Beside is { } beside ? [found.Code, beside] : (Code[])[found.Code])
            if (one.Reader.GetTypeDefinition(module).GetMethods().Count > 0 && met.Add(new(one, module))) next.Add(new(one, module));
        return Definition(found).BaseType is { IsNil: false } above ? AddStarts(found.Code, above, met, next) : null;
    }
}
