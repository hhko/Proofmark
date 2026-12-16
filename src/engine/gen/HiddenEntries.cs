using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Proofmark.Generators;

/// <summary>
/// 생성된 코드만 부르는 숨긴 공개 진입점(PMG011, Q389): Proofmark.PropertyEntry의 Check와 CheckAsync, Proofmark.PropertyRegistry의
/// Register. 사용자 코드가 이것을 부르거나 메서드 그룹, 대리자로 잡으면 아무 ID에나 결과를 쓰고 목록을 바꿀 수 있다. 생성기가 만든
/// 코드는 생성기의 구문 공급자에 보이지 않으므로, 컴파일의 사용자 소스에서 이 메서드를 가리키는 이름은 모두 사용자 코드다.
/// 리플렉션은 막지 못한다. 부르지도 잡지도 않는 nameof는 대상이 아니다. 엔진이 internal을 열어 준 어셈블리(엔진 테스트)도 대상이
/// 아니다. 그 어셈블리는 ID를 직접 받는 internal 진입점을 이미 부를 수 있어서, 막아도 지키는 것이 없다.
/// </summary>
internal static class HiddenEntries
{
    /// <summary>후보 구문: 진입점 이름(Check, CheckAsync, Register)인 이름. 멤버 접근의 이름 쪽, using static으로 부른 이름, 메서드 그룹이 모두 해당한다.</summary>
    public static bool IsCandidate(SyntaxNode node) =>
        node is IdentifierNameSyntax { Identifier.ValueText: "Check" or "CheckAsync" or "Register" };

    /// <summary>이름이 숨긴 진입점을 가리키면 그 진입점과 위치(멤버 접근이면 접근 식 전체), 아니면 null.</summary>
    public static HiddenEntryUse? Find(GeneratorSyntaxContext syntax, CancellationToken cancellationToken)
    {
        var info = syntax.SemanticModel.GetSymbolInfo(syntax.Node, cancellationToken);
        var entry = IsHidden(info.Symbol) ? (IMethodSymbol)info.Symbol! : null;
        foreach (var candidate in info.CandidateSymbols)
            if (entry is null && IsHidden(candidate)) entry = (IMethodSymbol)candidate;
        if (entry is null || entry.ContainingAssembly.GivesAccessTo(syntax.SemanticModel.Compilation.Assembly)) return null;

        var node = syntax.Node.Parent is MemberAccessExpressionSyntax access && access.Name == syntax.Node ? access : syntax.Node;
        if (InNameOf(node, syntax.SemanticModel, cancellationToken)) return null;
        return new(entry.ContainingType.Name + "." + entry.Name, ValueLocation.Of(node.GetLocation()));
    }

    /// <summary>식이 nameof의 인자인가.</summary>
    static bool InNameOf(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken) =>
        node.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax call } }
        && model.GetOperation(call, cancellationToken) is INameOfOperation;

    static bool IsHidden(ISymbol? symbol) => symbol is IMethodSymbol method && method.ContainingType is { ContainingType: null } type
        && type.ContainingNamespace is { Name: "Proofmark", ContainingNamespace.IsGlobalNamespace: true }
        && (type.Name, method.Name) is ("PropertyEntry", "Check" or "CheckAsync") or ("PropertyRegistry", "Register");
}

/// <summary>숨긴 진입점을 가리키는 사용자 코드 하나: 진입점 이름(형식.메서드)과 위치.</summary>
internal sealed record HiddenEntryUse(string Entry, ValueLocation Where);
