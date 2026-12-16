using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Proofmark.Generators;

/// <summary>
/// 생성된 코드만 부르는 숨긴 공개 진입점(PMG011, Q389): Proofmark.PropertyEntry의 Check와 CheckAsync, Proofmark.PropertyRegistry의
/// Register. 사용자 코드가 이것을 부르거나 메서드 그룹, 대리자로 잡으면 아무 ID에나 결과를 쓰고 목록을 바꿀 수 있다.
/// 생성기의 구문 공급자는 다른 소스 생성기의 출력을 보지 못하므로 분석기로 본다. 분석기는 사용자 소스와 모든 생성기의 출력을 함께 보고,
/// 한 곳에서만 알리므로 같은 코드를 두 번 알리지 않는다. Proofmark 생성기 자신의 출력(인터셉터와 모듈 초기화)만 뺀다.
/// 대상이 아닌 것: 리플렉션(막지 못한다), 부르지도 잡지도 않는 nameof(연산이 메서드를 가리키지 않는다), 엔진이 internal을 열어 준
/// 어셈블리(엔진 테스트. ID를 직접 받는 internal 진입점을 이미 부를 수 있어서 막아도 지키는 것이 없다).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HiddenEntryAnalyzer : DiagnosticAnalyzer
{
    /// <summary>Proofmark 생성기 출력의 경로 끝: 컴파일러가 생성된 파일에 주는 경로는 &lt;생성기 어셈블리&gt;/&lt;생성기 형식&gt;/&lt;파일 이름&gt;로 끝난다.</summary>
    static readonly string[] OwnOutput =
    [
        typeof(PropositionGenerator).Assembly.GetName().Name ?? string.Empty,
        typeof(PropositionGenerator).FullName ?? string.Empty,
        PropositionGenerator.GeneratedHintName,
    ];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rules.HiddenEntry];

    public override void Initialize(AnalysisContext context)
    {
        // 다른 생성기의 출력은 대개 생성된 코드로 표시되므로 그것도 분석하고 알린다.
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(
            static operation => Check(operation, ((IInvocationOperation)operation.Operation).TargetMethod,
                operation.Operation.Syntax is InvocationExpressionSyntax call ? call.Expression : operation.Operation.Syntax),
            OperationKind.Invocation);
        context.RegisterOperationAction(
            static operation => Check(operation, ((IMethodReferenceOperation)operation.Operation).Method, operation.Operation.Syntax),
            OperationKind.MethodReference);
    }

    static void Check(OperationAnalysisContext context, IMethodSymbol method, SyntaxNode where)
    {
        if (!IsHidden(method) || method.ContainingAssembly.GivesAccessTo(context.Compilation.Assembly) || IsOwnOutput(where.SyntaxTree.FilePath)) return;
        context.ReportDiagnostic(Diagnostic.Create(Rules.HiddenEntry, where.GetLocation(), method.ContainingType.Name + "." + method.Name));
    }

    static bool IsHidden(IMethodSymbol method) => method.ContainingType is { ContainingType: null } type
        && type.ContainingNamespace is { Name: "Proofmark", ContainingNamespace.IsGlobalNamespace: true }
        && (type.Name, method.Name) is ("PropertyEntry", "Check" or "CheckAsync") or ("PropertyRegistry", "Register");

    static bool IsOwnOutput(string path)
    {
        var parts = path.Split('/', '\\');
        if (parts.Length < OwnOutput.Length) return false;
        for (var i = 0; i < OwnOutput.Length; i++)
            if (!string.Equals(parts[parts.Length - OwnOutput.Length + i], OwnOutput[i], StringComparison.Ordinal)) return false;
        return true;
    }
}
