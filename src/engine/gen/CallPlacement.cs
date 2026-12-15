using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Generators;

/// <summary>
/// [Proposition] 메서드 안의 진입점 호출이 한 번 돌고 실패를 그대로 전하는 자리에 있는지 본다(PMG008, `ADR draft-engine-entry`의 ID 전달).
/// 호출에서 메서드 본문까지 올라가며 지나는 문법을 허용 목록과 대조한다. 허용: 문장으로 쓴 호출, 식 본문, 맨 블록, using, lock,
/// checked, unsafe, fixed, catch 없는 try의 본문, finally 블록. CheckAsync는 await(ConfigureAwait를 붙여도 됨),
/// .GetAwaiter().GetResult(), 또는 async가 아닌 메서드에서 그 Task를 돌려줄 때만 허용한다. 목록에 없는 문법은 모두 오류다.
/// </summary>
internal static class CallPlacement
{
    const string NotAwaited = "its task is not awaited";

    /// <summary>허용하는 자리면 null, 아니면 진단 메시지에 넣을 이유.</summary>
    public static string? Misplacement(InvocationExpressionSyntax call, bool isAsync)
    {
        var node = Unparenthesized(call);
        var awaited = !isAsync;
        if (isAsync)
        {
            node = AfterConfigureAwait(node);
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
                    break;
                case ArrowExpressionClauseSyntax arrow:
                    if (!awaited && arrow.Parent is MethodDeclarationSyntax method && !ReturnsTheTask(method)) return NotAwaited;
                    break;
                case BlockSyntax or CheckedStatementSyntax or UnsafeStatementSyntax or FinallyClauseSyntax:
                    break;
                case UsingStatementSyntax usingStatement when child == usingStatement.Statement:
                    break;
                case LockStatementSyntax lockStatement when child == lockStatement.Statement:
                    break;
                case FixedStatementSyntax fixedStatement when child == fixedStatement.Statement:
                    break;
                case TryStatementSyntax tryStatement:
                    if (child == tryStatement.Block && tryStatement.Catches.Count > 0) return "it is inside a try block that has a catch";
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
                    return null;
                default:
                    return awaited ? "it is not a statement of the method body" : NotAwaited;
            }
        }

        return null;
    }

    static SyntaxNode Unparenthesized(SyntaxNode node)
    {
        while (node.Parent is ParenthesizedExpressionSyntax parenthesized) node = parenthesized;
        return node;
    }

    /// <summary>call.ConfigureAwait(...)이면 그 호출, 아니면 그대로.</summary>
    static SyntaxNode AfterConfigureAwait(SyntaxNode node) =>
        node.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } access && access.Expression == node
            && access.Parent is InvocationExpressionSyntax configured
            ? Unparenthesized(configured)
            : node;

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
