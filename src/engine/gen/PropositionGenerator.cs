using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Proofmark.Generators;

/// <summary>
/// [Proposition] 메서드마다 property ID를 만들고(`ADR draft-product-identifiers`), 그 안의 Prop.Check와 Prop.CheckAsync 호출을
/// 인터셉터로 가로채 컴파일할 때 정한 ID를 숨긴 진입점(PropertyEntry)에 넘긴다(`ADR draft-engine-entry`의 ID 전달).
/// 실행할 때 호출 위치로 ID를 찾지 않는다. 모듈 초기화는 전체 ID 목록을 등록한다.
/// 규칙(PMG001~PMG008)을 어긴 호출은 가로채지 않는다. 빌드가 오류로 멈추고, 분석기를 끄고 빌드해도 그 호출은 실행할 때 거부된다.
/// 파이프라인의 값은 모두 값으로 비교되는 레코드다. 기호, 구문, Location을 담으면 증분 캐시가 컴파일을 붙잡는다.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class PropositionGenerator : IIncrementalGenerator
{
    const string AttributeName = "Proofmark.PropositionAttribute";
    const string GeneratedNamespace = "Proofmark.Generated";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var propositions = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeName,
            static (_, _) => true,
            static (target, _) => DescribeProposition(target));

        var calls = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is InvocationExpressionSyntax call && CalledName(call.Expression) is "Check" or "CheckAsync",
                static (syntax, cancellationToken) => DescribeCall(syntax, cancellationToken))
            .Where(static call => call is not null)
            .Select(static (call, _) => call!);

        var baseTypes = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList: not null } or RecordDeclarationSyntax { BaseList: not null, ClassOrStructKeyword.RawKind: not (int)SyntaxKind.StructKeyword },
                static (syntax, cancellationToken) => DerivedFrom(syntax, cancellationToken))
            .Where(static key => key is not null)
            .Select(static (key, _) => key!);

        var all = propositions.Collect().Combine(calls.Collect()).Combine(baseTypes.Collect());
        context.RegisterSourceOutput(all, static (output, found) => Emit(output, found.Left.Left, found.Left.Right, found.Right));
    }

    static string? CalledName(ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax name => name.Identifier.ValueText,
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        _ => null,
    };

    static PropositionModel DescribeProposition(GeneratorAttributeSyntaxContext target)
    {
        var where = ValueLocation.Of(target.TargetSymbol.Locations.FirstOrDefault(l => l.IsInSource) ?? target.TargetNode.GetLocation());
        if (target.TargetSymbol is not IMethodSymbol symbol)
            return new(where.ToString(), target.TargetSymbol.ToDisplayString(), null, null, "not a method", null, null, false, null, where);

        var method = symbol.PartialDefinitionPart ?? symbol;
        var display = method.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
        if (NotAMethod(method) is { } kind) return new(Key(method) ?? where.ToString(), display, null, null, kind, null, null, false, null, where);

        var explicitId = target.Attributes[0].NamedArguments.FirstOrDefault(a => a.Key == "Id").Value.Value as string;
        var id = explicitId ?? PropertyIds.Generated(method);
        var invalidId = explicitId is not null && PropertyIds.IsUnusable(explicitId) ? SymbolDisplay.FormatLiteral(explicitId, quote: true) : null;
        return new(Key(method)!, display, id, Key(method.ContainingType), null, SharedBy(method.ContainingType), invalidId, method.IsAsync && method.ReturnsVoid,
            AsyncBodyIn(method, target.SemanticModel), where);
    }

    /// <summary>
    /// 메서드 본문 어디서든(지역 변수, 대입, 형 변환, ?:, 인자) Action&lt;Drawer&gt;로 바뀌는 비동기 본문의 첫 위치, 없으면 null
    /// (Q369, Q374, Q375, Q377). 그런 본문은 동기 Prop.Check가 실패를 보기 전에 돌아온다. 다음이 해당한다:
    /// async 람다와 async 익명 메서드, 식이 Task 계열인 식 람다, 문장 본문(안쪽 블록 포함)에서 Task 계열 값을 식 문장이나 _ = 로
    /// 버리는 람다, async 메서드의 메서드 그룹. Task 계열은 Task, Task&lt;T&gt;, ValueTask, ValueTask&lt;T&gt;이고,
    /// .GetAwaiter().GetResult()로 기다리면 값이 남지 않으므로 해당하지 않는다. 다른 대리자 형식으로 바뀌는 본문은 보지 않는다.
    /// 부분 메서드는 구현 쪽 본문도 본다.
    /// </summary>
    static ValueLocation? AsyncBodyIn(IMethodSymbol method, SemanticModel model)
    {
        IEnumerable<SyntaxReference> parts = method.PartialImplementationPart is { } implementation
            ? [.. method.DeclaringSyntaxReferences, .. implementation.DeclaringSyntaxReferences]
            : method.DeclaringSyntaxReferences;
        foreach (var part in parts)
        {
            var syntax = part.GetSyntax();
            var partModel = syntax.SyntaxTree == model.SyntaxTree ? model : model.Compilation.GetSemanticModel(syntax.SyntaxTree);
            foreach (var node in syntax.DescendantNodes())
            {
                var asyncBody = node switch
                {
                    AnonymousFunctionExpressionSyntax function => IsAsyncFunction(function, partModel),
                    IdentifierNameSyntax or MemberAccessExpressionSyntax when node.Parent is not InvocationExpressionSyntax call || call.Expression != node =>
                        partModel.GetSymbolInfo(node).Symbol is IMethodSymbol { IsAsync: true },
                    _ => false,
                };
                if (asyncBody && IsDrawerAction(partModel.GetTypeInfo(node).ConvertedType)) return ValueLocation.Of(node.GetLocation());
            }
        }

        return null;
    }

    static bool IsAsyncFunction(AnonymousFunctionExpressionSyntax function, SemanticModel model) =>
        function.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword)
        || (function.ExpressionBody is { } expression && IsTask(model.GetTypeInfo(expression).Type))
        || (function.Block is { } block && DropsTask(block, model));

    /// <summary>블록(안쪽 블록 포함, 안쪽 함수 제외)이 Task 계열 값을 식 문장이나 _ = 로 버리는가.</summary>
    static bool DropsTask(BlockSyntax block, SemanticModel model) =>
        block.DescendantNodes(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
            .OfType<ExpressionStatementSyntax>()
            .Any(statement => statement.Expression switch
            {
                AssignmentExpressionSyntax { Left: var left, Right: var right } discard when discard.IsKind(SyntaxKind.SimpleAssignmentExpression)
                    && model.GetSymbolInfo(left).Symbol is IDiscardSymbol => IsTask(model.GetTypeInfo(right).Type),
                var expression => IsTask(model.GetTypeInfo(expression).Type),
            });

    static bool IsDrawerAction(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "Action", Arity: 1, ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } action
        && action.TypeArguments[0] is INamedTypeSymbol { Name: "Drawer", ContainingType: null } drawer
        && IsProofmark(drawer.ContainingNamespace);

    static bool IsTask(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "Task" or "ValueTask", ContainingType: null } task
        && task.ContainingNamespace is { Name: "Tasks", ContainingNamespace: { Name: "Threading", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } };

    /// <summary>일반 메서드가 아니면 무엇인지, 일반 메서드면 null.</summary>
    static string? NotAMethod(IMethodSymbol method) => method.MethodKind switch
    {
        MethodKind.Ordinary => null,
        MethodKind.LocalFunction => "a local function",
        MethodKind.AnonymousFunction => "a lambda",
        MethodKind.ExplicitInterfaceImplementation => "an explicit interface implementation",
        MethodKind.PropertyGet or MethodKind.PropertySet => "a property accessor",
        MethodKind.EventAdd or MethodKind.EventRemove or MethodKind.EventRaise => "an event accessor",
        MethodKind.UserDefinedOperator => "an operator",
        MethodKind.Conversion => "a conversion operator",
        MethodKind.Destructor => "a finalizer",
        MethodKind.Constructor or MethodKind.StaticConstructor => "a constructor",
        _ => "not an ordinary method",
    };

    /// <summary>여러 형식이 함께 쓰는 형식이면 그 이유. 상속은 컴파일 전체를 봐야 하므로 Emit에서 따로 본다.</summary>
    static string? SharedBy(INamedTypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Interface) return "is an interface";
        if (type.IsAbstract) return "is abstract";
        if (type.IsGenericType) return "is generic";
        for (var outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
            if (outer.IsGenericType) return "is nested in a generic type";
        return null;
    }

    /// <summary>
    /// 기호를 가리키는 값. 부분 메서드는 정의 쪽 기호로 모은다. 문서 주석 ID는 형식, 이름, 매개변수를 담고 파일 전용 형식도 가른다.
    /// </summary>
    static string? Key(ISymbol symbol) => symbol.OriginalDefinition.GetDocumentationCommentId();

    static CallModel? DescribeCall(GeneratorSyntaxContext syntax, CancellationToken cancellationToken)
    {
        var call = (InvocationExpressionSyntax)syntax.Node;
        if (syntax.SemanticModel.GetSymbolInfo(call, cancellationToken).Symbol is not IMethodSymbol entry || !IsPublicEntry(entry)) return null;

        var owner = Owner(syntax.SemanticModel, call, cancellationToken);
        var ownerKey = owner is not null && IsProposition(owner) ? Key(owner) : null;
        var misplaced = ownerKey is null ? null : CallPlacement.Misplacement(call, entry.Name == "CheckAsync", syntax.SemanticModel, cancellationToken);
        var interceptable = syntax.SemanticModel.GetInterceptableLocation(call, cancellationToken);
        return new(entry.Name, ownerKey, misplaced, interceptable?.Version ?? 0, interceptable?.Data, ValueLocation.Of(call.GetLocation()));
    }

    /// <summary>공개 진입점 Proofmark.Prop.Check와 CheckAsync. 엔진 테스트가 쓰는 internal 겹지정은 ID를 직접 받으므로 대상이 아니다.</summary>
    static bool IsPublicEntry(IMethodSymbol method) =>
        method is { Name: "Check" or "CheckAsync", DeclaredAccessibility: Accessibility.Public, ContainingType: { Name: "Prop", ContainingType: null } type }
        && IsProofmark(type.ContainingNamespace);

    static bool IsProposition(IMethodSymbol method) =>
        (method.PartialDefinitionPart ?? method).GetAttributes().Any(a => a.AttributeClass is { Name: "PropositionAttribute", ContainingType: null } attribute && IsProofmark(attribute.ContainingNamespace));

    static bool IsProofmark(INamespaceSymbol? ns) => ns is { Name: "Proofmark", ContainingNamespace.IsGlobalNamespace: true };

    /// <summary>호출을 담은 멤버. 람다와 로컬 함수는 건너뛰고 그것을 담은 메서드나 접근자까지 올라간다. 메서드가 아니면 null.</summary>
    static IMethodSymbol? Owner(SemanticModel model, InvocationExpressionSyntax call, CancellationToken cancellationToken)
    {
        var symbol = model.GetEnclosingSymbol(call.SpanStart, cancellationToken);
        while (symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction }) symbol = symbol.ContainingSymbol;
        return symbol is IMethodSymbol method ? method.PartialDefinitionPart ?? method : null;
    }

    /// <summary>이 클래스가 상속하는 이 컴파일의 클래스. 그 클래스의 property는 파생 클래스에도 생겨 구체 형식 하나에 묶이지 않는다.</summary>
    static string? DerivedFrom(GeneratorSyntaxContext syntax, CancellationToken cancellationToken) =>
        syntax.SemanticModel.GetDeclaredSymbol(syntax.Node, cancellationToken) is INamedTypeSymbol { BaseType: { } baseType } && baseType.Locations.Any(l => l.IsInSource)
            ? Key(baseType)
            : null;

    static void Emit(SourceProductionContext output, ImmutableArray<PropositionModel> propositions, ImmutableArray<CallModel> calls, ImmutableArray<string> baseTypes)
    {
        if (propositions.IsEmpty && calls.IsEmpty) return;

        HashSet<string> derived = [with(StringComparer.Ordinal), .. baseTypes];
        var callsByOwner = calls.Where(c => c.OwnerKey is not null).GroupBy(c => c.OwnerKey!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(c => c.Where.Path, StringComparer.Ordinal).ThenBy(c => c.Where.Span.Start).ToList(), StringComparer.Ordinal);

        foreach (var call in calls.Where(c => c.OwnerKey is null))
            output.ReportDiagnostic(Diagnostic.Create(Rules.CallOutsideProposition, call.Where.ToLocation(), call.Entry));

        Dictionary<string, PropositionModel> valid = [with(StringComparer.Ordinal)];
        foreach (var proposition in propositions)
        {
            if (proposition.NotAMethod is { } kind)
            {
                output.ReportDiagnostic(Diagnostic.Create(Rules.NotAMethod, proposition.Where.ToLocation(), proposition.Display, kind));
                continue;
            }

            var ok = true;
            var shared = proposition.SharedBy ?? (derived.Contains(proposition.TypeKey!) ? "is a base class of another class in this project" : null);
            if (shared is not null)
            {
                output.ReportDiagnostic(Diagnostic.Create(Rules.SharedType, proposition.Where.ToLocation(), proposition.Id, TypeOf(proposition.TypeKey!), shared));
                ok = false;
            }

            if (proposition.InvalidId is { } literal)
            {
                output.ReportDiagnostic(Diagnostic.Create(Rules.InvalidId, proposition.Where.ToLocation(), literal, proposition.Display));
                ok = false;
            }

            if (proposition.AsyncVoid)
            {
                output.ReportDiagnostic(Diagnostic.Create(Rules.AsyncVoidProposition, proposition.Where.ToLocation(), proposition.Id));
                ok = false;
            }

            if (proposition.AsyncBody is { } asyncBody)
            {
                output.ReportDiagnostic(Diagnostic.Create(Rules.AsyncBodyToCheck, asyncBody.ToLocation()));
                ok = false;
            }

            var own = callsByOwner.TryGetValue(proposition.Key, out var found) ? found : [];
            if (own.Count == 0)
            {
                output.ReportDiagnostic(Diagnostic.Create(Rules.NoCall, proposition.Where.ToLocation(), proposition.Id));
                ok = false;
            }

            foreach (var extra in own.Skip(1))
            {
                output.ReportDiagnostic(Diagnostic.Create(Rules.SecondCall, extra.Where.ToLocation(), proposition.Id));
                ok = false;
            }

            foreach (var misplaced in own.Where(c => c.Misplaced is not null))
            {
                output.ReportDiagnostic(Diagnostic.Create(Rules.NotTopLevel, misplaced.Where.ToLocation(), misplaced.Entry, proposition.Id, misplaced.Misplaced));
                ok = false;
            }

            if (ok) valid[proposition.Key] = proposition;
        }

        // 대소문자만 다른 ID도 같다고 본다. 회귀 기억의 파일 이름이 대소문자를 무시하는 파일 시스템에서 겹치기 때문이다.
        var withIds = propositions.Where(p => p.Id is not null && p.InvalidId is null)
            .OrderBy(p => p.Id, StringComparer.Ordinal).ThenBy(p => p.Where.Path, StringComparer.Ordinal).ThenBy(p => p.Where.Span.Start);
        foreach (var same in withIds.GroupBy(p => p.Id!, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            var members = same.ToList();
            for (var i = 0; i < members.Count; i++)
            {
                var other = members[i == 0 ? 1 : 0];
                output.ReportDiagnostic(Diagnostic.Create(Rules.DuplicateId, members[i].Where.ToLocation(),
                    SymbolDisplay.FormatLiteral(members[i].Id!, quote: true), SymbolDisplay.FormatLiteral(other.Id!, quote: true)));
                valid.Remove(members[i].Key);
            }
        }

        var intercepted = valid.Values
            .Select(p => (p.Id, Call: callsByOwner[p.Key][0]))
            .Where(x => x.Call.Data is not null)
            .OrderBy(x => x.Id, StringComparer.Ordinal)
            .ToList();
        var ids = valid.Values.Select(p => p.Id!).OrderBy(id => id, StringComparer.Ordinal).ToList();
        if (ids.Count == 0) return;

        output.AddSource("Proofmark.Propositions.g.cs", Code(ids, intercepted));
    }

    /// <summary>문서 주석 ID("T:Shop.Tests.OrderProperties")에서 진단에 보일 형식 이름.</summary>
    static string TypeOf(string key) => key.Substring(key.IndexOf(':') + 1);

    static string Code(List<string> ids, List<(string? Id, CallModel Call)> intercepted)
    {
        var code = new StringBuilder()
            .AppendLine("// <auto-generated/>")
            .AppendLine("#nullable enable")
            .AppendLine()
            .Append("namespace ").AppendLine(GeneratedNamespace)
            .AppendLine("{")
            .AppendLine("    file static class Propositions")
            .AppendLine("    {")
            .AppendLine("        /// <summary>이 어셈블리의 모든 property ID. 일부만 돌린 실행에서도 stale 판정에 쓴다.</summary>")
            .AppendLine("        [global::System.Runtime.CompilerServices.ModuleInitializer]")
            .AppendLine("        internal static void Register()")
            .AppendLine("        {");
        foreach (var id in ids)
            code.Append("            global::Proofmark.PropertyRegistry.Register(").Append(Literal(id)).AppendLine(");");
        code.AppendLine("        }");

        for (var i = 0; i < intercepted.Count; i++)
        {
            var (id, call) = intercepted[i];
            code.AppendLine()
                .Append("        [global::System.Runtime.CompilerServices.InterceptsLocation(").Append(call.Version).Append(", ").Append(Literal(call.Data!)).AppendLine(")]");
            if (call.Entry == "Check")
            {
                code.Append("        internal static void Check").Append(i)
                    .AppendLine("(global::System.Action<global::Proofmark.Drawer> body, global::Proofmark.PropertyOptions? options) =>")
                    .Append("            global::Proofmark.PropertyEntry.Check(").Append(Literal(id!)).AppendLine(", body, options);");
            }
            else
            {
                code.Append("        internal static global::System.Threading.Tasks.Task CheckAsync").Append(i)
                    .AppendLine("(global::System.Func<global::Proofmark.Drawer, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task> body, global::Proofmark.PropertyOptions? options, global::System.Threading.CancellationToken cancellationToken) =>")
                    .Append("            global::Proofmark.PropertyEntry.CheckAsync(").Append(Literal(id!)).AppendLine(", body, options, cancellationToken);");
            }
        }

        code.AppendLine("    }")
            .AppendLine("}");
        if (intercepted.Count > 0)
        {
            // 컴파일러는 이름으로 이 특성을 찾는다. 파일 전용으로 두어 사용자나 다른 생성기가 선언한 같은 이름과 부딪히지 않게 한다.
            code.AppendLine()
                .AppendLine("namespace System.Runtime.CompilerServices")
                .AppendLine("{")
                .AppendLine("    [global::System.AttributeUsage(global::System.AttributeTargets.Method, AllowMultiple = true)]")
                .AppendLine("    file sealed class InterceptsLocationAttribute : global::System.Attribute")
                .AppendLine("    {")
                .AppendLine("        public InterceptsLocationAttribute(int version, string data)")
                .AppendLine("        {")
                .AppendLine("        }")
                .AppendLine("    }")
                .AppendLine("}");
        }

        return code.ToString();
    }

    static string Literal(string value) => SymbolDisplay.FormatLiteral(value, quote: true);
}

/// <summary>
/// 진단을 낼 위치를 값으로 담는다. Location은 구문 트리와 컴파일을 붙잡아 증분 캐시를 깨므로, 진단을 낼 때 다시 만든다.
/// 줄은 #line을 따르지 않은 실제 줄이다.
/// </summary>
internal sealed record ValueLocation(string Path, TextSpan Span, LinePositionSpan Lines)
{
    public static ValueLocation Of(Location location) => new(location.SourceTree?.FilePath ?? string.Empty, location.SourceSpan, location.GetLineSpan().Span);

    public Location ToLocation() => Location.Create(Path, Span, Lines);

    public override string ToString() => $"{Path}({Span.Start},{Span.Length})";
}

/// <summary>
/// [Proposition]이 붙은 대상 하나. Key는 호출과 잇는 값이다. 일반 메서드가 아니면 NotAMethod에 무엇인지 담고 Id는 null이다.
/// SharedBy는 형식 자체로 알 수 있는 공유 이유, InvalidId는 쓸 수 없는 명시적 ID의 C# 리터럴, AsyncVoid는 async void 메서드인지,
/// AsyncBody는 본문에서 Action&lt;Drawer&gt;로 바뀌는 첫 비동기 본문의 위치다(PMG009).
/// </summary>
internal sealed record PropositionModel(
    string Key, string Display, string? Id, string? TypeKey, string? NotAMethod, string? SharedBy, string? InvalidId, bool AsyncVoid,
    ValueLocation? AsyncBody, ValueLocation Where);

/// <summary>
/// 공개 진입점 호출 하나. OwnerKey는 호출을 담은 [Proposition] 메서드의 Key이고, [Proposition] 밖이면 null이다.
/// Misplaced는 PMG008의 이유다. Version과 Data는 컴파일러가 정한 가로챌 위치이고 파일 내용의 체크섬을 담는다.
/// </summary>
internal sealed record CallModel(string Entry, string? OwnerKey, string? Misplaced, int Version, string? Data, ValueLocation Where);
