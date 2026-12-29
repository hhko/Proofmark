using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Generators;

/// <summary>
/// 본문이 닿는, 다른 소스 생성기가 쓰는 코드의 이름(#205). 생성기는 그 코드를 보지 못하므로 그것이 바뀌어 본문의 뜻이 달라져도 코드 해시(<see cref="CodeHashes"/>)는 그대로다.
/// 그 범위를 리포트가 이름으로 알린다. 생성기의 눈에 그런 코드는 구현이 없는 부분 멤버이거나 풀리지 않는 이름이다. 컴파일 오류인 이름도 풀리지 않지만, 그런 코드는 빌드되지 않는다.
/// 이름은 "형식의 전체 이름.멤버"다. 형식도 다른 생성기가 쓰면 형식을 알 수 없으므로 본문에 적힌 이름 그대로이고, 다른 어셈블리의 형식에 쓴 확장 메서드면 멤버 이름만이다.
/// 이름 없이 닿는 코드(더해진 겹지정, 연산자, 변환, 인터페이스 구현)는 대지 못한다.
/// </summary>
internal static class GeneratedMembers
{
    /// <summary>
    /// 참조 하나가 닿는 생성된 코드의 이름과, 그 코드가 사용자의 형식에 들어가면 그 형식. 닿지 않으면 null.
    /// </summary>
    public static (string Name, INamedTypeSymbol? Type)? Of(SyntaxNode reference, SymbolInfo info, SemanticModel model, CancellationToken cancellationToken)
    {
        if (info.Symbol is { } symbol) return PartialWithoutBody(symbol) is { } member ? MemberOf(member.ContainingType, member.MetadataName) : null;
        if (reference is not SimpleNameSyntax name || !IsUnresolved(name, info)) return null;

        var receiver = ReceiverOf(name);
        if (receiver is null) return (AsWritten(name), null);
        if (model.GetSymbolInfo(receiver, cancellationToken).Symbol is INamespaceSymbol ns) return (ns.IsGlobalNamespace ? AsWritten(name) : ns.ToDisplayString() + "." + AsWritten(name), null);
        return TypeOf(receiver, model, cancellationToken) switch
        {
            // 받는 쪽부터 풀리지 않는다. 그 이름을 이미 댄다.
            null or { TypeKind: TypeKind.Error } => null,
            INamedTypeSymbol type when SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, model.Compilation.Assembly) => MemberOf(type, name.Identifier.ValueText),
            _ => (name.Identifier.ValueText, null),
        };
    }

    static (string Name, INamedTypeSymbol? Type) MemberOf(INamedTypeSymbol type, string member) => (PropertyIds.NameOf(type) + "." + member, type.OriginalDefinition);

    /// <summary>
    /// 풀리지 않는 값에 쓴 이름이면 true. 다른 생성기의 코드가 그 형식을 정하면 사용자의 선언 가운데 어느 것인지 알 수 없다.
    /// </summary>
    public static bool IsOnUnknownType(SimpleNameSyntax name, SymbolInfo info, SemanticModel model, CancellationToken cancellationToken) =>
        IsUnresolved(name, info) && ReceiverOf(name) is { } receiver && model.GetSymbolInfo(receiver, cancellationToken).Symbol is not INamespaceSymbol
        && TypeOf(receiver, model, cancellationToken) is null or { TypeKind: TypeKind.Error };

    /// <summary>구현이 보이지 않는 부분 멤버. 접근자는 그 속성이나 이벤트로 본다.</summary>
    static ISymbol? PartialWithoutBody(ISymbol symbol) => symbol.OriginalDefinition switch
    {
        IMethodSymbol { AssociatedSymbol: { } owner } => PartialWithoutBody(owner),
        IMethodSymbol { IsPartialDefinition: true, PartialImplementationPart: null } method => method,
        IPropertySymbol { IsPartialDefinition: true, PartialImplementationPart: null } property => property,
        IEventSymbol { IsPartialDefinition: true, PartialImplementationPart: null } declared => declared,
        _ => null,
    };

    /// <summary>
    /// 기호도 후보도 없는 이름인가. 맞는 코드에도 그런 이름이 있다: nameof와 그 안의 이름, 제약의 unmanaged와 notnull, 형식을 정하지 못한 var. dynamic의 멤버는 까닭이 따로 있다.
    /// 특성의 이름은 본문의 뜻에 들지 않고, 이름 붙인 인자는 부른 메서드의 이름이 이미 댄다.
    /// </summary>
    static bool IsUnresolved(SimpleNameSyntax name, SymbolInfo info) =>
        info.Symbol is null && info.CandidateSymbols.IsEmpty && info.CandidateReason == CandidateReason.None
        && !name.IsVar && name.Parent is not (TypeConstraintSyntax or NameColonSyntax { Parent: ArgumentSyntax })
        && !name.Ancestors().Any(a => a is AttributeListSyntax or InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } });

    /// <summary>이름을 멤버로 찾은 쪽: 멤버 접근과 조건부 접근의 왼쪽, 초기화하는 객체, 속성 패턴이 보는 값. 이름만 적었으면 null이다.</summary>
    static SyntaxNode? ReceiverOf(SimpleNameSyntax name) => name.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
        QualifiedNameSyntax qualified when qualified.Right == name => qualified.Left,
        MemberBindingExpressionSyntax => name.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault(a => a.WhenNotNull.Span.Contains(name.Span))?.Expression,
        AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax { RawKind: (int)SyntaxKind.ObjectInitializerExpression or (int)SyntaxKind.WithInitializerExpression } initializer } assignment
            when assignment.Left == name => initializer.Parent,
        NameColonSyntax { Parent: SubpatternSyntax { Parent.Parent: RecursivePatternSyntax pattern } } => pattern,
        _ => null,
    };

    static ITypeSymbol? TypeOf(SyntaxNode receiver, SemanticModel model, CancellationToken cancellationToken)
    {
        if (model.GetSymbolInfo(receiver, cancellationToken).Symbol is ITypeSymbol named) return named;
        var info = model.GetTypeInfo(receiver, cancellationToken);
        var type = receiver is PatternSyntax ? info.ConvertedType : info.Type;
        return type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;
    }

    /// <summary>이름과 그 뒤에 점으로 이은 이름들.</summary>
    static string AsWritten(SimpleNameSyntax name)
    {
        var text = new StringBuilder(name.Identifier.ValueText);
        // 이름이 다른 이름의 멤버이면 그 둘을 합친 것부터 본다.
        var whole = ReceiverOf(name) is not null || name.Parent is AliasQualifiedNameSyntax ? name.Parent! : name;
        while (Next(whole) is { } next)
        {
            text.Append('.').Append(next.Identifier.ValueText);
            whole = whole.Parent!;
        }

        return text.ToString();
    }

    static SimpleNameSyntax? Next(SyntaxNode name) => name.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Expression == name => access.Name,
        QualifiedNameSyntax qualified when qualified.Left == name => qualified.Right,
        _ => null,
    };
}
