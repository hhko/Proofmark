using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Generators;

/// <summary>
/// 동기 진입점 Prop.Check가 끝을 볼 수 없는 본문(PMG009, Q369, Q374, Q375, Q377~Q379). 컴파일 어디서든(필드, 속성, 도우미 메서드,
/// 다른 파일) Action&lt;Drawer&gt;로 바뀌는 다음 본문이 해당한다: async 람다와 async 익명 메서드, 식이 awaitable인 식 람다,
/// 문장 본문(안쪽 블록 포함, 안쪽 함수 제외)에서 awaitable 값을 식 문장이나 _ = 로 버리는 람다, async 메서드의 메서드 그룹.
/// 그런 본문은 Prop.Check가 실패를 보기 전에 돌아오므로 property가 증거 없이 통과한다. 다른 대리자 형식으로 바뀌는 본문은 보지 않는다.
/// 구문 필터는 람다와, 대리자로 바뀔 수 있는 자리의 이름(메서드 그룹 후보)만 고른다. 컴파일 전체를 편집마다 훑지 않는다.
/// </summary>
internal static class UnobservableBodies
{
    /// <summary>후보 구문. 람다와 익명 메서드, 또는 호출되지 않고 값으로 쓰이는 이름(메서드 그룹이 될 수 있는 자리).</summary>
    public static bool IsCandidate(SyntaxNode node) => node switch
    {
        AnonymousFunctionExpressionSyntax => true,
        IdentifierNameSyntax or MemberAccessExpressionSyntax => IsValuePosition(node),
        _ => false,
    };

    /// <summary>본문이 Action&lt;Drawer&gt;로 바뀌고 관찰할 수 없으면 그 위치, 아니면 null.</summary>
    public static ValueLocation? Find(GeneratorSyntaxContext syntax, CancellationToken cancellationToken)
    {
        var model = syntax.SemanticModel;
        var node = syntax.Node;
        var unobservable = node switch
        {
            AnonymousFunctionExpressionSyntax function => IsUnobservable(function, model, cancellationToken),
            _ => model.GetSymbolInfo(node, cancellationToken).Symbol is IMethodSymbol { IsAsync: true },
        };
        return unobservable && IsDrawerAction(model.GetTypeInfo(node, cancellationToken).ConvertedType) ? ValueLocation.Of(node.GetLocation()) : null;
    }

    /// <summary>
    /// 이름이 값으로 쓰이는 자리인가. 호출되는 이름, 멤버 접근의 일부(A.B의 A와 B는 A.B 하나로 본다), 형식과 선언 자리의 이름은 빼고,
    /// 식이 대리자로 바뀔 수 있는 자리만 남긴다.
    /// </summary>
    static bool IsValuePosition(SyntaxNode node) => node.Parent switch
    {
        InvocationExpressionSyntax call => call.Expression != node,
        MemberAccessExpressionSyntax or QualifiedNameSyntax or AliasQualifiedNameSyntax or MemberBindingExpressionSyntax or ConditionalAccessExpressionSyntax => false,
        ArgumentSyntax or EqualsValueClauseSyntax or ReturnStatementSyntax or ArrowExpressionClauseSyntax or CastExpressionSyntax
            or ConditionalExpressionSyntax or ParenthesizedExpressionSyntax or SwitchExpressionArmSyntax or ExpressionElementSyntax
            or InitializerExpressionSyntax or YieldStatementSyntax or AnonymousFunctionExpressionSyntax => true,
        AssignmentExpressionSyntax assignment => assignment.Right == node,
        BinaryExpressionSyntax binary => binary.IsKind(SyntaxKind.CoalesceExpression),
        _ => false,
    };

    static bool IsUnobservable(AnonymousFunctionExpressionSyntax function, SemanticModel model, CancellationToken cancellationToken) =>
        function.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword)
        || (function.ExpressionBody is { } expression && IsAwaitable(expression, model, cancellationToken))
        || (function.Block is { } block && DropsAwaitable(block, model, cancellationToken));

    /// <summary>블록(안쪽 블록 포함, 안쪽 함수 제외)이 awaitable 값을 식 문장이나 _ = 로 버리는가.</summary>
    static bool DropsAwaitable(BlockSyntax block, SemanticModel model, CancellationToken cancellationToken) =>
        block.DescendantNodes(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
            .OfType<ExpressionStatementSyntax>()
            .Any(statement => statement.Expression switch
            {
                AssignmentExpressionSyntax { Left: var left, Right: var right } discard when discard.IsKind(SyntaxKind.SimpleAssignmentExpression)
                    && model.GetSymbolInfo(left, cancellationToken).Symbol is IDiscardSymbol => IsAwaitable(right, model, cancellationToken),
                var expression => IsAwaitable(expression, model, cancellationToken),
            });

    /// <summary>
    /// 식의 형식이 awaitable인가(Q379): 그 자리에서 보이는 인자 없는 GetAwaiter(인스턴스나 확장)가 있고, 그 결과에 IsCompleted 속성과
    /// GetResult 메서드가 있다. Task, ValueTask, 그 제네릭, ConfiguredTaskAwaitable, 사용자 awaitable이 해당한다.
    /// </summary>
    static bool IsAwaitable(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken)
    {
        if (model.GetTypeInfo(expression, cancellationToken).Type is not { SpecialType: not SpecialType.System_Void } type || type.TypeKind == TypeKind.Dynamic) return false;
        return model.LookupSymbols(expression.SpanStart, type, "GetAwaiter", includeReducedExtensionMethods: true)
            .OfType<IMethodSymbol>()
            .Any(getAwaiter => getAwaiter.Parameters.Length == 0 && getAwaiter.TypeParameters.Length == 0 && IsAwaiter(getAwaiter.ReturnType));
    }

    static bool IsAwaiter(ITypeSymbol awaiter) =>
        Members(awaiter, "IsCompleted").Any(m => m is IPropertySymbol) && Members(awaiter, "GetResult").Any(m => m is IMethodSymbol { Parameters.Length: 0 });

    /// <summary>형식과 그 기반 형식의 이름이 name인 멤버.</summary>
    static System.Collections.Generic.IEnumerable<ISymbol> Members(ITypeSymbol type, string name)
    {
        for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
            foreach (var member in current.GetMembers(name))
                yield return member;
    }

    static bool IsDrawerAction(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "Action", Arity: 1, ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } action
        && action.TypeArguments[0] is INamedTypeSymbol { Name: "Drawer", ContainingType: null, ContainingNamespace: { Name: "Proofmark", ContainingNamespace.IsGlobalNamespace: true } };
}
