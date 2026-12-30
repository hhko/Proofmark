using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Proofmark.Generators;

/// <summary>
/// 생성된 코드만 부르는 숨긴 공개 진입점(PMG011, Q389): Proofmark.PropertyEntry의 Check와 CheckAsync, Proofmark.PropertyRegistry의
/// Register와 IsolateCases. 사용자 코드가 이것을 부르거나 메서드 그룹, 대리자로 잡으면 아무 ID에나 결과를 쓰고 목록을 바꿀 수 있다.
/// 생성기의 구문 공급자는 다른 소스 생성기의 출력을 보지 못하므로 분석기로 본다. 분석기 하나가 사용자 소스와 모든 생성기의 출력을
/// 함께 보므로 같은 코드를 두 번 알리지 않는다. 어셈블리 이름(Q394)과 파일 경로는 사용자가 정할 수 있어서 예외의 근거로 쓰지 않는다.
/// 예외는 Proofmark 생성기가 쓰는 모양 그대로인 호출뿐이고, 그 모양은 증거를 위조할 수 없다.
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
/// 리플렉션은 막지 못한다. nameof는 메서드를 부르거나 잡는 연산이 아니므로 대상이 아니다.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HiddenEntryAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rules.HiddenEntry];

    public override void Initialize(AnalysisContext context)
    {
        // 다른 생성기의 출력은 대개 생성된 코드로 표시되므로 그것도 분석하고 알린다.
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            var propositions = new Lazy<Propositions>(() => Propositions.Of(start.Compilation, start.CancellationToken), LazyThreadSafetyMode.ExecutionAndPublication);
            start.RegisterOperationAction(operation =>
            {
                var call = (IInvocationOperation)operation.Operation;
                if (!IsHidden(call.TargetMethod) || IsGeneratedShape(call, operation.ContainingSymbol, operation.Compilation, propositions)) return;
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

    static bool IsGeneratedShape(IInvocationOperation call, ISymbol container, Compilation compilation, Lazy<Propositions> propositions)
    {
        if (container is not IMethodSymbol { MethodKind: MethodKind.Ordinary } method) return false;
        if (call.TargetMethod.Name == "Register") return IsRegistration(call, method, compilation, propositions);
        if (call.TargetMethod.Name == "IsolateCases") return IsIsolation(call, method, compilation);
        return IsInterceptor(call, method, compilation, propositions);
    }

    /// <summary>모듈 초기화가 자기 어셈블리에 생성기가 쓴 떼어 놓는 메서드를 그대로 등록한다.</summary>
    static bool IsIsolation(IInvocationOperation call, IMethodSymbol method, Compilation compilation) =>
        method.GetAttributes().Any(a => IsCompilerServices(a.AttributeClass, "ModuleInitializerAttribute"))
        && IsOwnAssembly(Argument(call, 0), compilation)
        && Unwrap(Argument(call, 1)) is IDelegateCreationOperation { Target: IMethodReferenceOperation { Method: { MethodKind: MethodKind.Ordinary, DeclaringSyntaxReferences: { Length: 1 } declarations } } }
        && NUnitIsolation.IsGenerated(declarations[0].GetSyntax())
        && NUnitIsolation.IsUsable(compilation);

    /// <summary>모듈 초기화가 자기 어셈블리와 실제 property의 ID를 등록한다.</summary>
    static bool IsRegistration(IInvocationOperation call, IMethodSymbol method, Compilation compilation, Lazy<Propositions> propositions) =>
        method.GetAttributes().Any(a => IsCompilerServices(a.AttributeClass, "ModuleInitializerAttribute"))
        && IsOwnAssembly(Argument(call, 0), compilation)
        && Argument(call, 1)?.ConstantValue is { HasValue: true, Value: string id }
        && !PropertyIds.IsUnusable(id)
        && propositions.Value.Ids.Contains(id)
        && (Argument(call, 2) is not { } codeHash || codeHash.ConstantValue is { HasValue: true, Value: null }
            || (codeHash.ConstantValue is { HasValue: true, Value: string hash } && propositions.Value.CodeHashes.TryGetValue(id, out var real) && hash == real));

    /// <summary>Proofmark 생성기가 쓰는 인터셉터 모양: 가로챈 호출의 property ID, 자기 매개변수, 자기 어셈블리를 넘기는 식 본문 하나.</summary>
    static bool IsInterceptor(IInvocationOperation call, IMethodSymbol method, Compilation compilation, Lazy<Propositions> propositions)
    {
        var async = call.TargetMethod.Name == "CheckAsync";
        var forwarded = async ? 3 : 2;
        if (method.Parameters.Length != forwarded || method.DeclaringSyntaxReferences.Length != 1) return false;
        if (method.DeclaringSyntaxReferences[0].GetSyntax() is not MethodDeclarationSyntax { ExpressionBody.Expression: var body } || body != call.Syntax) return false;

        var locations = method.GetAttributes().Where(a => IsCompilerServices(a.AttributeClass, "InterceptsLocationAttribute")).ToList();
        if (locations.Count != 1 || locations[0].ConstructorArguments is not { Length: 2 } arguments
            || arguments[0].Value is not int version || arguments[1].Value is not string data) return false;
        if (!propositions.Value.Intercepted.TryGetValue((version, data), out var target) || target.Entry != call.TargetMethod.Name) return false;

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

    /// <summary>
    /// 이 컴파일의 [Proposition] 메서드: 그 ID들과, 그 안의 Prop.Check와 Prop.CheckAsync 호출마다 컴파일러가 정한 가로챌 위치와 ID.
    /// 숨긴 진입점 호출을 처음 만날 때 한 번 만든다.
    /// </summary>
    sealed class Propositions(HashSet<string> ids, Dictionary<(int Version, string Data), (string Entry, string Id)> intercepted, Dictionary<string, string> codeHashes)
    {
        public HashSet<string> Ids { get; } = ids;

        /// <summary>property ID마다 그 Prop.Check 호출을 담은 본문의 해시(<see cref="CodeHashes"/>).</summary>
        public Dictionary<string, string> CodeHashes { get; } = codeHashes;

        public Dictionary<(int Version, string Data), (string Entry, string Id)> Intercepted { get; } = intercepted;

        public static Propositions Of(Compilation compilation, CancellationToken cancellationToken)
        {
            HashSet<string> ids = [with(StringComparer.Ordinal)];
            Dictionary<(int, string), (string, string)> intercepted = [];
            Dictionary<string, string> codeHashes = [with(StringComparer.Ordinal)];
            foreach (var tree in compilation.SyntaxTrees)
            {
                var root = tree.GetRoot(cancellationToken);
                SemanticModel? model = null;
                foreach (var node in root.DescendantNodes())
                {
                    if (node is MethodDeclarationSyntax { AttributeLists.Count: > 0 } declaration)
                    {
                        model ??= compilation.GetSemanticModel(tree);
                        if (model.GetDeclaredSymbol(declaration, cancellationToken) is { } declared && PropositionGenerator.IsProposition(declared) && IdOf(declared) is { } id)
                            ids.Add(id);
                    }
                    else if (node is InvocationExpressionSyntax call && PropositionGenerator.CalledName(call.Expression) is "Check" or "CheckAsync")
                    {
                        model ??= compilation.GetSemanticModel(tree);
                        if (model.GetSymbolInfo(call, cancellationToken).Symbol is not IMethodSymbol entry || !PropositionGenerator.IsPublicEntry(entry)) continue;
                        if (PropositionGenerator.Owner(model, call, cancellationToken) is not { } owner || !PropositionGenerator.IsProposition(owner) || IdOf(owner) is not { } ownerId) continue;
                        if (model.GetInterceptableLocation(call, cancellationToken) is { } location) intercepted[(location.Version, location.Data)] = (entry.Name, ownerId);
                        if (!codeHashes.ContainsKey(ownerId) && Proofmark.Generators.CodeHashes.Of(call, compilation, cancellationToken) is { } codeHash) codeHashes[ownerId] = codeHash;
                    }
                }
            }

            return new(ids, intercepted, codeHashes);
        }

        /// <summary>[Proposition] 메서드의 ID: 명시적 Id가 있으면 그것, 없으면 생성된 ID. 부분 메서드는 정의 쪽으로 모은다.</summary>
        static string? IdOf(IMethodSymbol method)
        {
            var definition = method.PartialDefinitionPart ?? method;
            var attribute = definition.GetAttributes().First(a => a.AttributeClass is { Name: "PropositionAttribute", ContainingType: null } type && PropositionGenerator.IsProofmark(type.ContainingNamespace));
            // 생성기와 같이 읽는다: Id가 없거나 null이면 생성된 ID다.
            return attribute.NamedArguments.FirstOrDefault(a => a.Key == "Id").Value.Value as string ?? PropertyIds.Generated(definition);
        }
    }
}
