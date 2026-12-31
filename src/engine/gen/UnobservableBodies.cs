using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Generators;

/// <summary>
/// 동기 진입점 Prop.Check가 끝을 볼 수 없는 본문(PMG009, Q369, Q374, Q375, Q377~Q379). 컴파일 어디서든(필드, 속성, 도우미 메서드,
/// 다른 파일) Action&lt;Drawer&gt;로 바뀌는 다음 본문이 해당한다: async 람다와 async 익명 메서드, 식이 awaitable인 식 람다,
/// 문장 본문(안쪽 블록 포함, 안쪽 함수 제외)에서 awaitable 값을 식 문장, _ = , 본문 밖의 자리(필드, 속성, 배열 원소, 바깥 지역 변수)에 담는
/// 대입으로 버리는 람다, 본문(블록이나 식)에 선언한 awaitable 지역 변수를 한 번도 읽지 않는 람다(Q427), async 메서드의 메서드 그룹.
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
    public static ValueLocation? Find(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken)
    {
        var unobservable = node switch
        {
            AnonymousFunctionExpressionSyntax function => IsUnobservable(function, model, cancellationToken),
            _ => model.GetSymbolInfo(node, cancellationToken).Symbol is IMethodSymbol method && IsAsync(method),
        };
        return unobservable && IsDrawerAction(model.GetTypeInfo(node, cancellationToken).ConvertedType) ? ValueLocation.Of(node.GetLocation()) : null;
    }

    /// <summary>
    /// async 메서드인가. 부분 메서드의 async는 구현 쪽에만 적는데, 이름이 가리키는 것은 정의 쪽이다. 정의 쪽이 그것을 알려 주는지는 컴파일러의 판에 따라 다르다(5.12는 알려 주고 5.0은 아니다).
    /// </summary>
    public static bool IsAsync(IMethodSymbol method) => method.IsAsync || method.PartialImplementationPart is { IsAsync: true };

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
        || (function.Body is { } body && (DropsAwaitable(body, model, cancellationToken) || LeavesAwaitableUnread(body, model, cancellationToken)));

    /// <summary>본문(블록이나 식)의 노드. 안쪽 블록은 들고 안쪽 함수(람다, 익명 메서드, 로컬 함수)의 안은 뺀다.</summary>
    static IEnumerable<SyntaxNode> OwnNodes(SyntaxNode body) =>
        body.DescendantNodes(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax));

    /// <summary>본문(안쪽 함수 제외)에 선언한 지역 변수와 그 선언 노드: 지역 변수 선언, using, for 초기화, foreach 변수, out var, 패턴 변수, 분해.</summary>
    static IEnumerable<(SyntaxNode Node, ILocalSymbol Local)> DeclaredLocals(SyntaxNode body, SemanticModel model, CancellationToken cancellationToken) =>
        OwnNodes(body)
            .Where(n => n is VariableDeclaratorSyntax or SingleVariableDesignationSyntax or ForEachStatementSyntax)
            .Select(n => (Node: n, Local: model.GetDeclaredSymbol(n, cancellationToken) as ILocalSymbol))
            .Where(x => x.Local is not null)
            .Select(x => (x.Node, x.Local!));

    /// <summary>
    /// 본문(안쪽 블록 포함, 안쪽 함수 제외)이 awaitable 값을 식 문장으로 버리는가. 대입 문장(=, ??=, 복합 대입)은 오른쪽이 awaitable이면 버림이다.
    /// 필드, 속성, 배열 원소, 바깥(property 메서드)의 지역 변수는 사례마다 덮어써 앞 사례의 작업을 누구도 기다리지 못한다. 다만 본문에 선언한
    /// 지역 변수에 담거나 그것을 옮겨 담는 대입은 그 지역 변수를 읽는지로 본다(<see cref="LeavesAwaitableUnread"/>). _ = 는 무엇이든 버림이다.
    /// </summary>
    static bool DropsAwaitable(SyntaxNode body, SemanticModel model, CancellationToken cancellationToken)
    {
        var statements = OwnNodes(body).OfType<ExpressionStatementSyntax>().ToList();
        if (statements.Count == 0) return false;

        HashSet<ILocalSymbol> own = [with(SymbolEqualityComparer.Default), .. DeclaredLocals(body, model, cancellationToken).Select(x => x.Local)];
        bool IsOwn(ExpressionSyntax expression) =>
            Unparenthesized(expression) is IdentifierNameSyntax && model.GetSymbolInfo(expression, cancellationToken).Symbol is ILocalSymbol local && own.Contains(local);

        return statements.Any(statement => statement.Expression switch
        {
            AssignmentExpressionSyntax { Left: var left, Right: var right } assignment => IsAwaitable(right, model, cancellationToken)
                && ((assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && model.GetSymbolInfo(left, cancellationToken).Symbol is IDiscardSymbol) || !(IsOwn(left) || IsOwn(right))),
            var expression => IsAwaitable(expression, model, cancellationToken),
        });
    }

    static ExpressionSyntax Unparenthesized(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax { Expression: var inner }) expression = inner;
        return expression;
    }

    /// <summary>
    /// 본문(블록이나 식, 안쪽 블록 포함, 안쪽 함수 제외)에 선언한 awaitable 형식의 지역 변수 가운데 본문 어디서도(안쪽 함수 포함) 읽지 않는 것이
    /// 있는가(Q427). 선언은 <see cref="DeclaredLocals"/>다. 선언 형식이 awaitable이 아니면 초기값이나 대입(=, ??=)한 값의 형식으로 본다. 대입, 분해 대입, out 인자는 쓰기이고,
    /// nameof는 읽기가 아니며, _ = 로 버리는 것은 awaitable을 버리는 것과 같아 읽기가 아니다. 그 밖의 쓰임(인자, 멤버 접근, 필드에 담기, 캡처)은
    /// 관찰했을 수 있으므로 읽기로 본다.
    /// </summary>
    static bool LeavesAwaitableUnread(SyntaxNode body, SemanticModel model, CancellationToken cancellationToken)
    {
        var declared = DeclaredLocals(body, model, cancellationToken).ToList();
        if (declared.Count == 0) return false;

        // 선언 형식이 awaitable이 아니면(object 등) 담은 값의 형식으로 본다: 초기값이나 =, ??= 의 오른쪽이 awaitable이다.
        HashSet<ILocalSymbol> holding = [with(SymbolEqualityComparer.Default)];
        foreach (var assignment in body.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            if (assignment.Kind() is not (SyntaxKind.SimpleAssignmentExpression or SyntaxKind.CoalesceAssignmentExpression)) continue;
            if (Unparenthesized(assignment.Left) is IdentifierNameSyntax && model.GetSymbolInfo(assignment.Left, cancellationToken).Symbol is ILocalSymbol target
                && IsAwaitable(assignment.Right, model, cancellationToken))
                holding.Add(target);
        }

        var locals = declared
            .Where(x => IsAwaitable(x.Local.Type, x.Node.SpanStart, model) || holding.Contains(x.Local)
                || (x.Node is VariableDeclaratorSyntax { Initializer.Value: var value } && IsAwaitable(value, model, cancellationToken)))
            .Select(x => x.Local)
            .ToList();
        if (locals.Count == 0) return false;

        HashSet<ILocalSymbol> read = [with(SymbolEqualityComparer.Default)];
        foreach (var name in body.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (!locals.Any(l => l.Name == name.Identifier.ValueText)) continue;
            if (model.GetSymbolInfo(name, cancellationToken).Symbol is ILocalSymbol local && IsRead(name, model, cancellationToken)) read.Add(local);
        }

        return locals.Any(l => !read.Contains(l));
    }

    /// <summary>지역 변수를 가리키는 이름이 그 값을 읽는 자리인가. 쓰기(대입, 분해 대입, out 인자), _ = 의 오른쪽, nameof는 읽기가 아니다.</summary>
    static bool IsRead(IdentifierNameSyntax name, SemanticModel model, CancellationToken cancellationToken)
    {
        ExpressionSyntax self = name;
        while (self.Parent is ParenthesizedExpressionSyntax outer) self = outer;
        var notRead = self.Parent switch
        {
            AssignmentExpressionSyntax { Left: var left, Right: var right } assignment when assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) =>
                left == self || (right == self && model.GetSymbolInfo(left, cancellationToken).Symbol is IDiscardSymbol),
            ArgumentSyntax { RefKindKeyword.RawKind: (int)SyntaxKind.OutKeyword } => true,
            ArgumentSyntax { Parent: TupleExpressionSyntax tuple } => IsDeconstructionTarget(tuple),
            _ => false,
        };
        return !notRead && !name.Ancestors().OfType<InvocationExpressionSyntax>().Any(call =>
            call.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" } && model.GetSymbolInfo(call, cancellationToken).Symbol is null
            && call.ArgumentList.Span.Contains(name.Span));
    }

    /// <summary>튜플이 분해 대입의 왼쪽(안쪽 튜플 포함)인가.</summary>
    static bool IsDeconstructionTarget(TupleExpressionSyntax tuple)
    {
        ExpressionSyntax target = tuple;
        while (target.Parent is ArgumentSyntax { Parent: TupleExpressionSyntax outer }) target = outer;
        return target.Parent is AssignmentExpressionSyntax { Left: var left } assignment && assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) && left == target;
    }

    /// <summary>
    /// 식의 형식이 awaitable인가(Q379): 그 자리에서 보이는 인자 없는 GetAwaiter(인스턴스나 확장)가 있고, 그 결과에 IsCompleted 속성과
    /// GetResult 메서드가 있다. Task, ValueTask, 그 제네릭, ConfiguredTaskAwaitable, 사용자 awaitable이 해당한다.
    /// </summary>
    static bool IsAwaitable(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetTypeInfo(expression, cancellationToken).Type is { } type && IsAwaitable(type, expression.SpanStart, model);

    /// <summary>형식이 <paramref name="position"/>에서 awaitable인가. 확장 GetAwaiter는 그 자리에서 보이는 것만 센다.</summary>
    static bool IsAwaitable(ITypeSymbol type, int position, SemanticModel model)
    {
        if (type.SpecialType == SpecialType.System_Void || type.TypeKind is TypeKind.Dynamic or TypeKind.Error) return false;
        return model.LookupSymbols(position, type, "GetAwaiter", includeReducedExtensionMethods: true)
            .OfType<IMethodSymbol>()
            .Any(getAwaiter => getAwaiter.Parameters.Length == 0 && getAwaiter.TypeParameters.Length == 0 && IsAwaiter(getAwaiter.ReturnType));
    }

    static bool IsAwaiter(ITypeSymbol awaiter) =>
        Members(awaiter, "IsCompleted").Any(m => m is IPropertySymbol) && Members(awaiter, "GetResult").Any(m => m is IMethodSymbol { Parameters.Length: 0 });

    /// <summary>형식과 그 기반 형식의 이름이 name인 멤버.</summary>
    static IEnumerable<ISymbol> Members(ITypeSymbol type, string name)
    {
        for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
            foreach (var member in current.GetMembers(name))
                yield return member;
    }

    public static bool IsDrawerAction(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "Action", Arity: 1, ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } action
        && action.TypeArguments[0] is INamedTypeSymbol { Name: "Drawer", ContainingType: null, ContainingNamespace: { Name: "Proofmark", ContainingNamespace.IsGlobalNamespace: true } };
}
