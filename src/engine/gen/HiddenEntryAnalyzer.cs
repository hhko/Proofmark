using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Proofmark.Generators;

/// <summary>
/// 완성된 코드(사용자 소스와 모든 소스 생성기의 출력)를 보는 분석기. 생성기는 다른 생성기의 출력을 보지 못하므로 그것까지 보아야 아는 것을 여기서 본다. 분석기 하나가 모두
/// 함께 보므로 같은 코드를 두 번 알리지 않는다.
/// 하나는 규칙의 다시 보기다(#205). 생성기는 본문이 다른 생성기의 코드를 써도 property를 등록한다. 그 코드까지 보아도 규칙에 맞는지, 맞는 property가 모두
/// 등록되었는지(PMG013) 본다(<see cref="CompleteCode"/>).
/// 하나는 생성된 코드만 부르는 숨긴 공개 진입점이다(PMG011, Q389): Proofmark.PropertyEntry의 Check와 CheckAsync, Proofmark.PropertyRegistry의
/// Register와 IsolateCases. 사용자 코드가 이것을 부르거나 메서드 그룹, 대리자로 잡으면 아무 ID에나 결과를 쓰고 목록을 바꿀 수 있다.
/// 어셈블리 이름(Q394)과 파일 경로는 사용자가 정할 수 있어서 예외의 근거로 쓰지 않는다. 예외는 Proofmark 생성기가 쓰는 모양 그대로인 호출뿐이고, 그 모양은 증거를 위조할 수 없다.
/// <list type="bullet">
/// <item>Check, CheckAsync: 식 본문이 그 호출 하나인 메서드가 InterceptsLocation 하나로 이 컴파일의 [Proposition] 메서드 안의 실제
/// Prop.Check(같은 이름) 호출을 가로채고, 그 메서드의 ID를 상수로, 자기 매개변수(본문, 옵션, 취소 토큰)를 그대로, 자기 어셈블리를 넘긴다.
/// 가로챈 본문을 그대로 돌리고 그 property의 ID로만 적으므로 위조가 아니다. 같은 호출을 Proofmark 생성기도 가로채므로, 사용자가 같은
/// 모양을 따로 쓰면 컴파일러가 두 인터셉터를 거부한다.</item>
/// <item>Register: 모듈 초기화 메서드가 자기 어셈블리와, 이 컴파일의 [Proposition] 메서드의 쓸 수 있는 ID를 상수로 넘긴다. 실제 ID를
/// 등록할 뿐이다. 코드 해시를 함께 넘기면 그 property의 실제 코드 해시와 같은 상수(또는 해시 없음인 null)여야 한다. 다른 값은 red 기록을
/// 다른 본문에 묶는다. 요구사항 ID(covers)는 검사하지 않는다. 사용자가 [Requirement]로 적을 수 있는 것 이상을 주지 않기 때문이다.</item>
/// <item>IsolateCases: 모듈 초기화 메서드가 자기 어셈블리와, 생성기가 쓴 글자 그대로인 떼어 놓는 메서드(<see cref="NUnitIsolation"/>)를 넘기고, 이
/// 컴파일이 생성기가 그것을 쓰는 컴파일이다. 다른 메서드나 람다는 본문에 없는 실패를 지어낼 수 있으므로 받아들이지 않는다.</item>
/// </list>
/// 코드 해시는 여기서 다시 계산해 견주지 않고, 생성기가 쓴 파일에 있는 것만 실제 해시로 본다(<see cref="GeneratorOutput.Wrote"/>). 다른 생성기의 코드가 보이면 같은 본문도 닿는
/// 코드가 달라져, 맞는 등록까지 막게 된다(#205).
/// 리플렉션은 막지 못한다. nameof는 메서드를 부르거나 잡는 연산이 아니므로 대상이 아니다.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HiddenEntryAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [
        Rules.HiddenEntry, Rules.NotRegistered, Rules.CallOutsideProposition, Rules.SecondCall, Rules.NoCall, Rules.NotAMethod, Rules.SharedType, Rules.DuplicateId, Rules.InvalidId,
        Rules.NotTopLevel, Rules.AsyncBodyToCheck, Rules.AsyncVoidProposition, Rules.ParameterizedProposition,
    ];

    public override void Initialize(AnalysisContext context)
    {
        // 다른 생성기의 출력은 대개 생성된 코드로 표시되므로 그것도 분석하고 알린다.
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            var code = new Lazy<CompleteCode>(() => new(start.Compilation, start.CancellationToken), LazyThreadSafetyMode.ExecutionAndPublication);
            var output = new Lazy<GeneratorOutput>(() => GeneratorOutput.Of(start.Compilation, start.CancellationToken), LazyThreadSafetyMode.ExecutionAndPublication);
            start.RegisterCompilationEndAction(end =>
            {
                foreach (var diagnostic in code.Value.Check(output.Value)) end.ReportDiagnostic(diagnostic);
            });
            start.RegisterOperationAction(operation =>
            {
                // PMG009는 [Proposition] 밖의 본문도 보므로(Q378) 대리자로 바뀌는 자리마다 본다.
                var created = (IDelegateCreationOperation)operation.Operation;
                if (!UnobservableBodies.IsDrawerAction(created.Type) || created.SemanticModel is not { } model) return;
                var body = created.Target.Syntax;
                if (UnobservableBodies.IsCandidate(body) && UnobservableBodies.Find(body, model, operation.CancellationToken) is not null && !output.Value.Reported)
                    operation.ReportDiagnostic(Diagnostic.Create(Rules.AsyncBodyToCheck, body.GetLocation()));
            }, OperationKind.DelegateCreation);
            start.RegisterOperationAction(operation =>
            {
                var call = (IInvocationOperation)operation.Operation;
                if (!IsHidden(call.TargetMethod) || IsGeneratedShape(call, operation.ContainingSymbol, operation.Compilation, code, output)) return;
                Report(operation, call.TargetMethod, call.Syntax is InvocationExpressionSyntax invocation ? invocation.Expression : call.Syntax);
            }, OperationKind.Invocation);
            start.RegisterOperationAction(static operation =>
            {
                var reference = (IMethodReferenceOperation)operation.Operation;
                if (IsHidden(reference.Method)) Report(operation, reference.Method, reference.Syntax);
            }, OperationKind.MethodReference);
        });
    }

    static void Report(OperationAnalysisContext context, IMethodSymbol method, SyntaxNode where) =>
        context.ReportDiagnostic(Diagnostic.Create(Rules.HiddenEntry, where.GetLocation(), method.ContainingType.Name + "." + method.Name));

    static bool IsHidden(IMethodSymbol method) => method.ContainingType is { ContainingType: null } type
        && PropositionGenerator.IsProofmark(type.ContainingNamespace)
        && (type.Name, method.Name) is ("PropertyEntry", "Check" or "CheckAsync") or ("PropertyRegistry", "Register" or "IsolateCases");

    static bool IsGeneratedShape(IInvocationOperation call, ISymbol container, Compilation compilation, Lazy<CompleteCode> code, Lazy<GeneratorOutput> output)
    {
        if (container is not IMethodSymbol { MethodKind: MethodKind.Ordinary } method) return false;
        if (call.TargetMethod.Name == "Register") return IsRegistration(call, method, compilation, code, output);
        if (call.TargetMethod.Name == "IsolateCases") return IsIsolation(call, method, compilation);
        return IsInterceptor(call, method, compilation, code);
    }

    /// <summary>모듈 초기화가 자기 어셈블리에 생성기가 쓴 떼어 놓는 메서드를 그대로 등록한다.</summary>
    static bool IsIsolation(IInvocationOperation call, IMethodSymbol method, Compilation compilation) =>
        method.GetAttributes().Any(a => IsCompilerServices(a.AttributeClass, "ModuleInitializerAttribute"))
        && IsOwnAssembly(Argument(call, 0), compilation)
        && Unwrap(Argument(call, 1)) is IDelegateCreationOperation { Target: IMethodReferenceOperation { Method: { MethodKind: MethodKind.Ordinary, DeclaringSyntaxReferences: { Length: 1 } declarations } } }
        && NUnitIsolation.IsGenerated(declarations[0].GetSyntax())
        && NUnitIsolation.IsUsable(compilation);

    /// <summary>모듈 초기화가 자기 어셈블리와 실제 property의 ID를 등록한다.</summary>
    static bool IsRegistration(IInvocationOperation call, IMethodSymbol method, Compilation compilation, Lazy<CompleteCode> code, Lazy<GeneratorOutput> output) =>
        method.GetAttributes().Any(a => IsCompilerServices(a.AttributeClass, "ModuleInitializerAttribute"))
        && IsOwnAssembly(Argument(call, 0), compilation)
        && Argument(call, 1)?.ConstantValue is { HasValue: true, Value: string id }
        && !PropertyIds.IsUnusable(id)
        && code.Value.Ids.Contains(id)
        && (Argument(call, 2) is not { } codeHash || codeHash.ConstantValue is { HasValue: true, Value: null } || (codeHash.ConstantValue.HasValue && output.Value.Wrote(call.Syntax.SyntaxTree)));

    /// <summary>Proofmark 생성기가 쓰는 인터셉터 모양: 가로챈 호출의 property ID, 자기 매개변수, 자기 어셈블리를 넘기는 식 본문 하나.</summary>
    static bool IsInterceptor(IInvocationOperation call, IMethodSymbol method, Compilation compilation, Lazy<CompleteCode> code)
    {
        var async = call.TargetMethod.Name == "CheckAsync";
        var forwarded = async ? 3 : 2;
        if (method.Parameters.Length != forwarded || method.DeclaringSyntaxReferences.Length != 1) return false;
        if (method.DeclaringSyntaxReferences[0].GetSyntax() is not MethodDeclarationSyntax { ExpressionBody.Expression: var body } || body != call.Syntax) return false;

        var locations = method.GetAttributes().Where(a => IsCompilerServices(a.AttributeClass, "InterceptsLocationAttribute")).ToList();
        if (locations.Count != 1 || locations[0].ConstructorArguments is not { Length: 2 } arguments
            || arguments[0].Value is not int version || arguments[1].Value is not string data) return false;
        if (!code.Value.Interceptable.TryGetValue((version, data), out var target) || target.Entry != call.TargetMethod.Name) return false;

        if (Argument(call, 0)?.ConstantValue is not { HasValue: true, Value: string id } || id != target.Id) return false;
        for (var i = 0; i < forwarded; i++)
            if (Unwrap(Argument(call, i + 1)) is not IParameterReferenceOperation parameter || !SymbolEqualityComparer.Default.Equals(parameter.Parameter, method.Parameters[i])) return false;
        return IsOwnAssembly(Argument(call, forwarded + 1), compilation);
    }

    /// <summary>순서(매개변수 위치)로 찾은 인자의 값. 생략한 선택 인자는 null.</summary>
    static IOperation? Argument(IInvocationOperation call, int ordinal) =>
        call.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == ordinal && a.ArgumentKind == ArgumentKind.Explicit)?.Value;

    static IOperation? Unwrap(IOperation? operation)
    {
        while (operation is IConversionOperation { IsImplicit: true } conversion) operation = conversion.Operand;
        return operation;
    }

    /// <summary>typeof(T).Assembly이고 T가 이 컴파일의 형식이다.</summary>
    static bool IsOwnAssembly(IOperation? operation, Compilation compilation) =>
        Unwrap(operation) is IPropertyReferenceOperation { Property.Name: "Assembly", Instance: ITypeOfOperation { TypeOperand: var type } }
        && SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly);

    static bool IsCompilerServices(INamedTypeSymbol? attribute, string name) =>
        attribute is { ContainingType: null } && attribute.Name == name
        && attribute.ContainingNamespace.ToDisplayString() == "System.Runtime.CompilerServices";
}
