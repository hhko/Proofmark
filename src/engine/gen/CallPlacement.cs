using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Generators;

/// <summary>
/// [Proposition] 메서드 안의 진입점 호출이 한 번 돌고 실패를 그대로 전하는 자리에 있는지 본다(PMG008, `ADR 0025`의 ID 전달).
/// 호출에서 메서드 본문까지 올라가며 지나는 문법을 허용 목록과 대조한다. 허용: 문장으로 쓴 호출, 식 본문, 맨 블록, using, lock,
/// checked, unsafe, fixed, catch 없는 try의 본문, finally 블록. CheckAsync는 await, .GetAwaiter().GetResult(), 또는 async가 아닌
/// 메서드에서 정리 범위 밖에서 그 Task를 돌려줄 때만 허용한다. ConfigureAwait는 bool이나 SuppressThrowing이 없는 상수 옵션만 받는다.
/// 목록에 없는 문법은 모두 오류다. 메서드 본문에 호출을 건너뛸 수 있는 점프(호출 앞의 return, goto, yield)가 있어도 오류다(Q367).
/// </summary>
internal static class CallPlacement
{
    const string NotAwaited = "its task is not awaited";

    /// <summary>허용하는 자리면 null, 아니면 진단 메시지에 넣을 이유.</summary>
    public static string? Misplacement(InvocationExpressionSyntax call, bool isAsync, SemanticModel model, CancellationToken cancellationToken)
    {
        var node = Unparenthesized(call);
        var awaited = !isAsync;
        if (isAsync)
        {
            if (ConfiguredAwait(node) is { } configured)
            {
                // 인자의 이름이 풀리지 않으면(다른 생성기의 상수, 컴파일 오류) 판정하지 않는다. 분석기가 완성된 코드로 다시 본다(#205).
                if (SwallowedBy(configured, model, cancellationToken) is { } swallowed && !PropositionGenerator.HasErrors(configured.ArgumentList, model, cancellationToken)) return swallowed;
                node = Unparenthesized(configured);
            }

            if (node.Parent is AwaitExpressionSyntax awaitExpression)
            {
                node = Unparenthesized(awaitExpression);
                awaited = true;
            }
            else if (WaitedSynchronously(node) is { } result)
            {
                node = Unparenthesized(result);
                awaited = true;
            }
        }

        // 기다리지 않고 돌려준 Task. 정리 범위 안에서 돌려주면 property가 끝나기 전에 정리가 돈다(Q371).
        var returned = false;
        var child = node;
        for (var parent = node.Parent; parent is not null; child = parent, parent = parent.Parent)
        {
            switch (parent)
            {
                case ExpressionStatementSyntax:
                    if (!awaited) return NotAwaited;
                    break;
                case ReturnStatementSyntax:
                    if (!awaited && NearestFunction(parent) is MethodDeclarationSyntax returning && IsAsync(returning)) return NotAwaited;
                    returned = !awaited;
                    break;
                case ArrowExpressionClauseSyntax arrow:
                    if (!awaited && arrow.Parent is MethodDeclarationSyntax method && !ReturnsTheTask(method)) return NotAwaited;
                    break;
                case BlockSyntax block:
                    if (returned && UsingDeclarationBefore(block, child)) return InsideCleanup;
                    break;
                case CheckedStatementSyntax or UnsafeStatementSyntax or FinallyClauseSyntax:
                    break;
                case UsingStatementSyntax usingStatement when child == usingStatement.Statement:
                    if (returned) return InsideCleanup;
                    break;
                case LockStatementSyntax lockStatement when child == lockStatement.Statement:
                    if (returned) return InsideCleanup;
                    break;
                case FixedStatementSyntax fixedStatement when child == fixedStatement.Statement:
                    if (returned) return InsideCleanup;
                    break;
                case TryStatementSyntax tryStatement:
                    if (child == tryStatement.Block && tryStatement.Catches.Count > 0) return "it is inside a try block that has a catch";
                    if (returned && child == tryStatement.Block && tryStatement.Finally is not null) return InsideCleanup;
                    break;
                case CatchClauseSyntax:
                    return "it is inside a catch block";
                case AnonymousFunctionExpressionSyntax:
                    return "it is inside a lambda";
                case LocalFunctionStatementSyntax:
                    return "it is inside a local function";
                case CommonForEachStatementSyntax or ForStatementSyntax or WhileStatementSyntax or DoStatementSyntax:
                    return "it is inside a loop";
                case IfStatementSyntax or ElseClauseSyntax or SwitchStatementSyntax or SwitchSectionSyntax
                    or SwitchExpressionSyntax or SwitchExpressionArmSyntax or ConditionalExpressionSyntax or ConditionalAccessExpressionSyntax:
                    return "it is inside a condition";
                case BinaryExpressionSyntax binary when binary.Kind() is SyntaxKind.CoalesceExpression or SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression:
                    return "it is inside a condition";
                case AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression):
                    return "it is inside a condition";
                case MemberDeclarationSyntax or AccessorDeclarationSyntax:
                    return JumpThatCanSkip(parent, call);
                default:
                    return awaited ? "it is not a statement of the method body" : NotAwaited;
            }
        }

        return null;
    }

    const string InsideCleanup = "its task is returned from inside a using, lock, fixed or try/finally scope, so the cleanup runs before the property finishes";

    /// <summary>
    /// 메서드 본문에서 호출을 건너뛸 수 있는 점프. 호출보다 앞에서 끝나는 return, 레이블로 가는 goto(앞으로든 뒤로든), yield(반복기는
    /// 열거하기 전에는 본문이 돌지 않는다). 람다와 로컬 함수 안은 그 함수만 끝내므로 보지 않는다. throw는 실패로 보이므로 허용하고,
    /// break, continue, goto case는 반복문이나 switch 안에서만 움직인다.
    /// </summary>
    static string? JumpThatCanSkip(SyntaxNode member, InvocationExpressionSyntax call)
    {
        foreach (var node in member.DescendantNodes(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)))
        {
            switch (node)
            {
                case ReturnStatementSyntax ret when ret.Span.End <= call.SpanStart:
                    return "a return statement before it can skip it";
                case GotoStatementSyntax jump when jump.IsKind(SyntaxKind.GotoStatement):
                    return "a goto statement in the method can skip or repeat it";
                case YieldStatementSyntax:
                    return "the method is an iterator, which runs only when it is enumerated";
            }
        }

        return null;
    }

    /// <summary>block 안에서 child보다 앞에 있는 using 선언(using var). 블록이 끝날 때 정리된다.</summary>
    static bool UsingDeclarationBefore(BlockSyntax block, SyntaxNode child) =>
        block.Statements.TakeWhile(s => s != child).Any(s => s is LocalDeclarationStatementSyntax declaration && declaration.UsingKeyword.IsKind(SyntaxKind.UsingKeyword));

    static SyntaxNode Unparenthesized(SyntaxNode node)
    {
        while (node.Parent is ParenthesizedExpressionSyntax parenthesized) node = parenthesized;
        return node;
    }

    /// <summary>call.ConfigureAwait(...)이면 그 호출, 아니면 null.</summary>
    static InvocationExpressionSyntax? ConfiguredAwait(SyntaxNode node) =>
        node.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } access && access.Expression == node
            && access.Parent is InvocationExpressionSyntax configured
            ? configured
            : null;

    /// <summary>
    /// ConfigureAwait가 실패를 삼킬 수 있으면 그 이유(Q372, Q376). 부른 메서드가 System.Threading.Tasks.Task의 ConfigureAwait여야
    /// 한다(같은 이름의 확장 메서드는 무엇을 할지 모른다). 인자 하나가 bool이면 어떤 값이든 실패를 전한다. 형식이 정확히
    /// System.Threading.Tasks.ConfigureAwaitOptions이면 컴파일할 때 값을 알아야 하고, 그 값에 SuppressThrowing이 없어야 한다.
    /// 그 밖의 인자는 알 수 없으므로 막는다.
    /// </summary>
    static string? SwallowedBy(InvocationExpressionSyntax configured, SemanticModel model, CancellationToken cancellationToken)
    {
        const string Unknown = "its ConfigureAwait call cannot be checked";
        if (model.GetSymbolInfo(configured, cancellationToken).Symbol is not IMethodSymbol { IsExtensionMethod: false, ContainingType: var owner }
            || !IsTasksType(owner, "Task")
            || configured.ArgumentList.Arguments.Count != 1)
            return Unknown;

        var argument = configured.ArgumentList.Arguments[0].Expression;
        var type = model.GetTypeInfo(argument, cancellationToken).ConvertedType;
        if (type?.SpecialType == SpecialType.System_Boolean) return null;
        if (!IsTasksType(type, "ConfigureAwaitOptions")
            || ((INamedTypeSymbol)type!).GetMembers("SuppressThrowing").OfType<IFieldSymbol>().FirstOrDefault() is not { HasConstantValue: true } suppress)
            return Unknown;

        var value = model.GetConstantValue(argument, cancellationToken);
        if (!value.HasValue) return "its ConfigureAwait options are not a constant, so they may suppress its failure";
        return (System.Convert.ToInt64(value.Value, System.Globalization.CultureInfo.InvariantCulture) & System.Convert.ToInt64(suppress.ConstantValue, System.Globalization.CultureInfo.InvariantCulture)) != 0
            ? "ConfigureAwaitOptions.SuppressThrowing turns its failure into success"
            : null;
    }

    static bool IsTasksType(ITypeSymbol? type, string name) =>
        type is INamedTypeSymbol { ContainingType: null } named && named.Name == name
        && named.ContainingNamespace is { Name: "Tasks", ContainingNamespace: { Name: "Threading", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } };

    /// <summary>task.GetAwaiter().GetResult()이면 GetResult 호출, 아니면 null.</summary>
    static InvocationExpressionSyntax? WaitedSynchronously(SyntaxNode node) =>
        node.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetAwaiter" } awaiter && awaiter.Expression == node
            && awaiter.Parent is InvocationExpressionSyntax getAwaiter
            && Unparenthesized(getAwaiter).Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetResult" } result
            && result.Parent is InvocationExpressionSyntax getResult
            ? getResult
            : null;

    static SyntaxNode? NearestFunction(SyntaxNode node) =>
        node.Ancestors().FirstOrDefault(a => a is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or BaseMethodDeclarationSyntax or AccessorDeclarationSyntax);

    static bool IsAsync(MethodDeclarationSyntax method) => method.Modifiers.Any(SyntaxKind.AsyncKeyword);

    /// <summary>식 본문이 값을 돌려주는 메서드인가. async이거나 void이면 식의 Task가 버려진다.</summary>
    static bool ReturnsTheTask(MethodDeclarationSyntax method) =>
        !IsAsync(method) && method.ReturnType is not PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.VoidKeyword };
}
