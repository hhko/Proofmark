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
    /// 이 제품 메서드가 틀릴 때 더 닿는 것. 닫히지 않은 것이면 까닭을 돌려준다.
    /// <list type="bullet">
    /// <item>답으로 만드는 물건은 코드가 그 클래스를 가리킨 것과 같이 본다. 정적 생성자가 돌고, 물건을 받은 쪽이 가상 메서드를 부른다. 그 본문은 원래 것으로 본다: 메서드 하나만 틀리고 나머지는 원래대로 도는 일이 있다.</item>
    /// <item>답의 형식을 적기만 해도 그 형식이 든 어셈블리의 모듈 초기화가 돈다(<see cref="AddStarts"/>).</item>
    /// </list>
    /// </summary>
    string? WhenWrong(Code code, MethodDefinitionHandle method, List<Node> next)
    {
        var reader = code.Reader;
        var signature = reader.GetBlobReader(reader.GetMethodDefinition(method).Signature);
        // 이름 있는 형식(0x11, 0x12)이 없으면 만들 물건도, 깨울 어셈블리도 없다.
        if (signature.IndexOf(0x11) < 0 && signature.IndexOf(0x12) < 0) return null;
        if (!generated.TryGetValue(code, out var accessors)) generated[code] = accessors = EngineStubs.GeneratedAccessors(reader);
        if (EngineStubs.MadeBy(reader, method, accessors, IsMakeable) is not { } answer) return null;
        foreach (var type in answer.Made.SelectMany(made => Types(reader, made, Blob.Type)))
            if (Touch(code, type, next) is { } wrong) return wrong;
        HashSet<Node> met = [];
        // 빈 배열은 원소의 형식이 든 어셈블리를 깨우지 않고 만들어진다. 다만 돌려주는 것(맨 앞)은 원래 코드에서도 답을 보는 제네릭 메서드(Answers.Tell)의 형식 인자가 되고, 그때는 배열이어도 깨운다.
        foreach (var type in answer.Types.Where(static (one, at) => at == 0 || one is not ([0x1D, ..] or [0x10, 0x1D, ..])).SelectMany(one => Types(reader, one, Blob.Type)))
            if (AddStarts(code, type, met, next) is { } wrong) return wrong;
        return null;

        bool IsMakeable(EntityHandle type) => NodeOf(code, type) is { } found && products.Contains(found.Code.Name) && EngineStubs.IsMakeable(found.Code.Reader, (TypeDefinitionHandle)found.Handle);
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
