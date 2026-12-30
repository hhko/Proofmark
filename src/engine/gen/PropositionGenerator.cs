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
/// [Proposition] 메서드마다 property ID를 만들고(`ADR 0022`), 그 안의 Prop.Check와 Prop.CheckAsync 호출을
/// 인터셉터로 가로채 컴파일할 때 정한 ID를 숨긴 진입점(PropertyEntry)에 넘긴다(`ADR 0025`의 ID 전달).
/// 실행할 때 호출 위치로 ID를 찾지 않는다. 모듈 초기화는 전체 ID 목록을 자기 어셈블리와 함께 등록하고, 인터셉터도 자기 어셈블리를 넘긴다.
/// property 목록은 어셈블리의 메타데이터에도 싣고, 참조한 라이브러리의 목록은 모듈 초기화가 엔진에 넘긴다(<see cref="LibraryBlocks"/>).
/// 컴파일러는 쓰지 않은 참조를 어셈블리에 적지 않으므로 컴파일할 때만 알 수 있다(Q490).
/// 규칙(PMG001~PMG008, PMG010, PMG012)을 어긴 property는 가로채지 않는다. 사용자 코드가 숨긴 진입점을 직접 쓰면 분석기(HiddenEntryAnalyzer)가 PMG011을 낸다. 빌드가 오류로 멈추고, 분석기를 끄고 빌드해도 그 호출은 실행할 때 거부된다.
/// 파이프라인의 값은 모두 값으로 비교되는 레코드다. 기호, 구문, Location을 담으면 증분 캐시가 컴파일을 붙잡는다.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class PropositionGenerator : IIncrementalGenerator
{
    const string AttributeName = "Proofmark.PropositionAttribute";
    const string GeneratedNamespace = "Proofmark.Generated";

    /// <summary>만든 형식마다 적는 표시. 이것이 없으면 CLI가 만든 형식을 제품의 코드로 보고 틀리게 만든다.</summary>
    static readonly string Mark = $"    [global::System.CodeDom.Compiler.GeneratedCode(\"Proofmark.Generators\", {Literal(typeof(PropositionGenerator).Assembly.GetName().Version.ToString())})]";

    /// <summary>생성기가 더하는 파일 하나의 이름. 분석기(PMG011)가 이 생성기의 출력을 알아보는 데 쓴다.</summary>
    internal const string GeneratedHintName = "Proofmark.Propositions.g.cs";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var suppressed = Suppressions.Register(context);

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

        // 코드 해시는 본문이 닿는 다른 파일의 코드도 덮으므로(Q406) 컴파일 전체에서 계산한다. 호출 하나의 구문 트리만 보면 다른 파일의 고침에
        // 증분 캐시가 낡은 해시를 내준다.
        // Q442: 분석기를 끈 빌드에서도 생성기는 돈다. 패키지의 targets가 CompilerVisibleProperty로 넘긴 두 속성을 읽어 그 빌드임을 엔진에 알린다.
        var analyzersOff = context.AnalyzerConfigOptionsProvider.Select(static (options, _) => AnalyzersOff(options.GlobalOptions));
        // NUnit을 참조하는 프로젝트에서만 사례마다 NUnit의 기록을 떼어 놓는다(#130). 기호가 아니라 쓸 수 있는지만 값으로 넘긴다.
        var nunit = context.CompilationProvider.Select(static (compilation, _) => NUnitIsolation.IsUsable(compilation));
        var libraries = context.CompilationProvider.Select(static (compilation, _) => LibraryBlocks.ReferencedBy(compilation));
        var settings = analyzersOff.Combine(nunit).Combine(libraries).Combine(suppressed);
        var all = propositions.Collect().Combine(calls.Collect()).Combine(baseTypes.Collect()).Combine(context.CompilationProvider).Combine(settings);
        context.RegisterSourceOutput(all, static (output, found) =>
            Emit(output, found.Left.Left.Left.Left, found.Left.Left.Left.Right, found.Left.Left.Right, found.Left.Right, found.Right.Left.Left.Left, found.Right.Left.Left.Right, found.Right.Left.Right, found.Right.Right));

        // PMG009는 [Proposition] 밖(필드, 도우미, 다른 파일)의 본문도 Prop.Check로 넘어올 수 있어 컴파일 전체에서 본다(Q378).
        var unobservable = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => UnobservableBodies.IsCandidate(node),
                static (syntax, cancellationToken) => UnobservableBodies.Find(syntax, cancellationToken))
            .Where(static where => where is not null)
            .Select(static (where, _) => where!);
        context.RegisterSourceOutput(unobservable.Combine(suppressed), static (output, found) =>
        {
            if (!Suppressions.Hides(found.Right, Rules.AsyncBodyToCheck)) output.ReportDiagnostic(Diagnostic.Create(Rules.AsyncBodyToCheck, found.Left.ToLocation()));
        });
    }

    /// <summary>MSBuild가 분석기를 컴파일러에 넘기지 않게 하는 속성. 값이 대소문자를 가리지 않고 'false'일 때만 끈 것이다(MSBuild의 비교와 같다).</summary>
    static readonly string[] AnalyzerSwitches = ["RunAnalyzers", "RunAnalyzersDuringBuild"];

    /// <summary>분석기를 끈 속성 이름을 ';'로 이은 값. 끈 속성이 없거나 속성이 넘어오지 않았으면(빈 값 포함) 빈 문자열이다.</summary>
    static string AnalyzersOff(Microsoft.CodeAnalysis.Diagnostics.AnalyzerConfigOptions options) =>
        string.Join(";", AnalyzerSwitches.Where(name =>
            options.TryGetValue("build_property." + name, out var value) && string.Equals(value?.Trim(), "false", StringComparison.OrdinalIgnoreCase)));

    internal static string? CalledName(ExpressionSyntax expression) => expression switch
    {
        SimpleNameSyntax name => name.Identifier.ValueText,
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        _ => null,
    };

    static PropositionModel DescribeProposition(GeneratorAttributeSyntaxContext target)
    {
        var where = ValueLocation.Of(target.TargetSymbol.Locations.FirstOrDefault(l => l.IsInSource) ?? target.TargetNode.GetLocation());
        if (target.TargetSymbol is not IMethodSymbol symbol)
            return new(where.ToString(), target.TargetSymbol.ToDisplayString(), null, null, "not a method", null, null, false, null, where, Requirements.None);

        var method = symbol.PartialDefinitionPart ?? symbol;
        var display = method.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
        if (NotAMethod(method) is { } kind) return new(Key(method) ?? where.ToString(), display, null, null, kind, null, null, false, null, where, Requirements.None);

        var explicitId = target.Attributes[0].NamedArguments.FirstOrDefault(a => a.Key == "Id").Value.Value as string;
        var id = explicitId ?? PropertyIds.Generated(method);
        var invalidId = explicitId is not null && PropertyIds.IsUnusable(explicitId) ? SymbolDisplay.FormatLiteral(explicitId, quote: true) : null;
        return new(Key(method)!, display, id, Key(method.ContainingType), null, SharedBy(method.ContainingType), invalidId, method.IsAsync && method.ReturnsVoid,
            DisallowedParameter(method), where, CoversOf(method));
    }

    /// <summary>
    /// property가 받을 수 없는 첫 매개변수의 이름, 없으면 null(Q426). 받을 수 있는 것은 System.Threading.CancellationToken을 값으로 받는
    /// 매개변수 하나뿐이다(기본값은 있어도 된다). 둘째 토큰, ref, in, out, nullable, params 배열, 같은 이름의 다른 형식은 받을 수 없다.
    /// 가변 인자(__arglist)는 기호의 매개변수에 없으므로 그 키워드를 이름으로 댄다.
    /// </summary>
    static string? DisallowedParameter(IMethodSymbol method)
    {
        var tokens = 0;
        foreach (var parameter in method.Parameters)
        {
            if (parameter is { RefKind: RefKind.None, IsParams: false } && IsCancellationToken(parameter.Type) && tokens++ == 0) continue;
            return parameter.Name;
        }

        return method.IsVararg ? "__arglist" : null;
    }

    static bool IsCancellationToken(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "CancellationToken", Arity: 0, ContainingType: null, ContainingNamespace: { Name: "Threading", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } };

    /// <summary>
    /// [Requirement]가 표시한 요구사항 ID(#89): 부분 메서드는 두 부분을 모으고, 서수 순으로 정렬해 겹친 것을 줄인다. 특성의 순서와 적은 모양에는
    /// 뜻이 없다. 문자열은 받은 그대로이고 null은 건너뛴다. 다른 네임스페이스의 같은 이름 특성은 Proofmark의 것이 아니다.
    /// </summary>
    static Requirements CoversOf(IMethodSymbol definition)
    {
        var attributes = definition.GetAttributes().AsEnumerable();
        if (definition.PartialImplementationPart is { } implementation) attributes = attributes.Concat(implementation.GetAttributes());
        var requirements = attributes
            .Where(a => a.AttributeClass is { Name: "RequirementAttribute", ContainingType: null } type && IsProofmark(type.ContainingNamespace))
            .Select(a => a.ConstructorArguments.Length == 1 ? a.ConstructorArguments[0].Value as string : null)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .OrderBy(r => r, StringComparer.Ordinal);
        return new([.. requirements]);
    }

    /// <summary>일반 메서드가 아니면 무엇인지, 일반 메서드면 null.</summary>
    static string? NotAMethod(IMethodSymbol method) => method.MethodKind switch
    {
        // extension 블록의 멤버는 블록 형식에 속해 형식 이름에 빈 조각이 생기고, 인스턴스도 없다(Q381).
        _ when method.ContainingType is { IsExtension: true } => "a member of an extension block",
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
        var model = syntax.SemanticModel;
        var info = model.GetSymbolInfo(call, cancellationToken);
        var owner = Owner(model, call, cancellationToken);
        var ownerKey = owner is not null && IsProposition(owner) ? Key(owner) : null;
        if (info.Symbol is not IMethodSymbol entry)
        {
            return IsUnboundEntry(call, info, model, cancellationToken)
                ? new(CalledName(call.Expression)!, ownerKey, null, 0, null, ValueLocation.Of(call.GetLocation()), Unbound: true)
                : null;
        }

        if (!IsPublicEntry(entry)) return null;
        var misplaced = ownerKey is null ? null : CallPlacement.Misplacement(call, entry.Name == "CheckAsync", model, cancellationToken);
        var interceptable = model.GetInterceptableLocation(call, cancellationToken);
        return new(entry.Name, ownerKey, misplaced, interceptable?.Version ?? 0, interceptable?.Data, ValueLocation.Of(call.GetLocation()), Unbound: false);
    }

    /// <summary>
    /// 컴파일 오류로 바인딩되지 않은 진입점 호출(#84): 후보에 공개 진입점이 있거나(인자, 본문, 형식 인자의 오류), 받는 쪽 이름이 풀리지
    /// 않는다(Prop을 모르거나 모호하다). 받는 쪽 없는 이름이 아무것도 찾지 못해도(using static이 없다, Q413) 같다. 컴파일러 오류가 이미
    /// 그 호출을 설명하므로 PMG 진단을 덧붙이지 않는다. 이름이 찾은 후보가 Proofmark의 것이 아니면(사용자 Check) 진입점 호출로 보지 않는다.
    /// </summary>
    static bool IsUnboundEntry(InvocationExpressionSyntax call, SymbolInfo info, SemanticModel model, CancellationToken cancellationToken)
    {
        if (info.CandidateSymbols.OfType<IMethodSymbol>().Any(IsPublicEntry)) return true;
        if (call.Expression is SimpleNameSyntax) return info.CandidateSymbols.IsEmpty;
        return call.Expression is MemberAccessExpressionSyntax { Expression: var receiver }
            && model.GetSymbolInfo(receiver, cancellationToken).Symbol is null
            && model.GetTypeInfo(receiver, cancellationToken).Type is null or { TypeKind: TypeKind.Error };
    }

    /// <summary>공개 진입점 Proofmark.Prop.Check와 CheckAsync. 엔진 테스트가 쓰는 internal 겹지정은 ID를 직접 받으므로 대상이 아니다.</summary>
    internal static bool IsPublicEntry(IMethodSymbol method) =>
        method is { Name: "Check" or "CheckAsync", DeclaredAccessibility: Accessibility.Public, ContainingType: { Name: "Prop", ContainingType: null } type }
        && IsProofmark(type.ContainingNamespace);

    internal static bool IsProposition(IMethodSymbol method) =>
        (method.PartialDefinitionPart ?? method).GetAttributes().Any(a => a.AttributeClass is { Name: "PropositionAttribute", ContainingType: null } attribute && IsProofmark(attribute.ContainingNamespace));

    internal static bool IsProofmark(INamespaceSymbol? ns) => ns is { Name: "Proofmark", ContainingNamespace.IsGlobalNamespace: true };

    /// <summary>호출을 담은 멤버. 람다와 로컬 함수는 건너뛰고 그것을 담은 메서드나 접근자까지 올라간다. 메서드가 아니면 null.</summary>
    internal static IMethodSymbol? Owner(SemanticModel model, InvocationExpressionSyntax call, CancellationToken cancellationToken)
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

    static void Emit(SourceProductionContext output, ImmutableArray<PropositionModel> propositions, ImmutableArray<CallModel> calls, ImmutableArray<string> baseTypes, Compilation compilation,
        string analyzersOff, bool nunit, string libraries, string suppressed)
    {
        void Report(Diagnostic diagnostic)
        {
            if (!Suppressions.Hides(suppressed, diagnostic.Descriptor)) output.ReportDiagnostic(diagnostic);
        }

        // Q516: 엔진을 쓰는 어셈블리는 제 property도 컴파일이 본 라이브러리도 없어도 등록 코드를 낸다. 빌드가 배포한 라이브러리를 엔진이 읽을 기회가 그것뿐이다.
        var engine = compilation.GetTypeByMetadataName("Proofmark.PropertyRegistry") is not null;
        if (propositions.IsEmpty && calls.IsEmpty && libraries.Length == 0 && !engine) return;

        HashSet<string> derived = [with(StringComparer.Ordinal), .. baseTypes];
        // 바인딩되지 않은 호출은 컴파일러 오류가 설명하므로 PMG001, PMG002, PMG008을 내지 않고, 그 property의 PMG003만 끈다(#84).
        HashSet<string> unboundOwners = [with(StringComparer.Ordinal), .. calls.Where(c => c.Unbound && c.OwnerKey is not null).Select(c => c.OwnerKey!)];
        calls = [.. calls.Where(c => !c.Unbound)];
        var callsByOwner = calls.Where(c => c.OwnerKey is not null).GroupBy(c => c.OwnerKey!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(c => c.Where.Path, StringComparer.Ordinal).ThenBy(c => c.Where.Span.Start).ToList(), StringComparer.Ordinal);

        foreach (var call in calls.Where(c => c.OwnerKey is null))
            Report(Diagnostic.Create(Rules.CallOutsideProposition, call.Where.ToLocation(), call.Entry));

        Dictionary<string, PropositionModel> valid = [with(StringComparer.Ordinal)];
        foreach (var proposition in propositions)
        {
            if (proposition.NotAMethod is { } kind)
            {
                Report(Diagnostic.Create(Rules.NotAMethod, proposition.Where.ToLocation(), proposition.Display, kind));
                continue;
            }

            var ok = true;
            var shared = proposition.SharedBy ?? (derived.Contains(proposition.TypeKey!) ? "is a base class of another class in this project" : null);
            if (shared is not null)
            {
                Report(Diagnostic.Create(Rules.SharedType, proposition.Where.ToLocation(), proposition.Id, TypeOf(proposition.TypeKey!), shared));
                ok = false;
            }

            if (proposition.InvalidId is { } literal)
            {
                Report(Diagnostic.Create(Rules.InvalidId, proposition.Where.ToLocation(), literal, proposition.Display));
                ok = false;
            }

            if (proposition.AsyncVoid)
            {
                Report(Diagnostic.Create(Rules.AsyncVoidProposition, proposition.Where.ToLocation(), proposition.Id));
                ok = false;
            }

            if (proposition.DisallowedParameter is { } parameter)
            {
                Report(Diagnostic.Create(Rules.ParameterizedProposition, InSource(proposition.Where, compilation), proposition.Id, parameter));
                ok = false;
            }

            var own = callsByOwner.TryGetValue(proposition.Key, out var found) ? found : [];
            if (own.Count == 0 && unboundOwners.Contains(proposition.Key))
            {
                ok = false;
            }
            else if (own.Count == 0)
            {
                Report(Diagnostic.Create(Rules.NoCall, proposition.Where.ToLocation(), proposition.Id));
                ok = false;
            }

            foreach (var extra in own.Skip(1))
            {
                Report(Diagnostic.Create(Rules.SecondCall, extra.Where.ToLocation(), proposition.Id));
                ok = false;
            }

            foreach (var misplaced in own.Where(c => c.Misplaced is not null))
            {
                Report(Diagnostic.Create(Rules.NotTopLevel, misplaced.Where.ToLocation(), misplaced.Entry, proposition.Id, misplaced.Misplaced));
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
                Report(Diagnostic.Create(Rules.DuplicateId, members[i].Where.ToLocation(),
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
        // 자기 property가 없어도 참조한 라이브러리는 알린다. 계약 테스트를 이어받기만 하는 프로젝트가 그렇다. 엔진을 쓰면 빌드가 배포한 라이브러리도 알린다.
        if (ids.Count == 0 && libraries.Length == 0 && !engine) return;
        var codeHashes = valid.Values.ToDictionary(p => p.Id!, p => CodeHashOf(callsByOwner[p.Key][0], compilation, output.CancellationToken), StringComparer.Ordinal);
        var covers = valid.Values.ToDictionary(p => p.Id!, p => p.Covers, StringComparer.Ordinal);

        var variant = LibraryBlocks.VariantOf(compilation, ids, codeHashes, covers, analyzersOff);
        var ownBlock = ids.Count == 0 ? null : LibraryBlocks.Of(compilation.AssemblyName ?? string.Empty, variant, ids, covers);

        output.AddSource(GeneratedHintName, Code(ids, codeHashes, covers, intercepted, analyzersOff.Split([';'], StringSplitOptions.RemoveEmptyEntries), nunit && ids.Count > 0,
            variant, ownBlock, libraries.Split([LibraryBlocks.Separator], StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>호출 하나의 코드 해시(<see cref="CodeHashes"/>). 값으로 담아 둔 위치로 컴파일에서 그 호출을 다시 찾는다.</summary>
    static string? CodeHashOf(CallModel call, Compilation compilation, CancellationToken cancellationToken)
    {
        foreach (var tree in compilation.SyntaxTrees.Where(t => t.FilePath == call.Where.Path))
        {
            if (call.Where.Span.End > tree.Length) continue;
            var node = tree.GetRoot(cancellationToken).FindNode(call.Where.Span, getInnermostNodeForTie: true);
            if (node.AncestorsAndSelf().OfType<InvocationExpressionSyntax>().FirstOrDefault(i => i.Span == call.Where.Span) is { } found)
                return CodeHashes.Of(found, compilation, cancellationToken);
        }

        return null;
    }

    /// <summary>값으로 담아 둔 위치를 컴파일의 구문 트리 위치로 되돌린다. 그 트리를 찾지 못하면 경로와 줄만 담은 위치다.</summary>
    static Location InSource(ValueLocation where, Compilation compilation) =>
        compilation.SyntaxTrees.FirstOrDefault(t => t.FilePath == where.Path && where.Span.End <= t.Length) is { } tree
            ? Location.Create(tree, where.Span)
            : where.ToLocation();

    /// <summary>문서 주석 ID("T:Shop.Tests.OrderProperties")에서 진단에 보일 형식 이름.</summary>
    static string TypeOf(string key) => key.Substring(key.IndexOf(':') + 1);

    static string Code(List<string> ids, Dictionary<string, string?> codeHashes, Dictionary<string, Requirements> covers, List<(string? Id, CallModel Call)> intercepted,
        string[] analyzersOff, bool nunit, string variant, string? ownBlock, string[] libraries)
    {
        var code = new StringBuilder()
            .AppendLine("// <auto-generated/>")
            .AppendLine("#nullable enable")
            .AppendLine();
        // 옮겨 온 블록도 싣는다. 이 어셈블리를 참조하는 프로젝트가 그 라이브러리를 보지 못할 수 있다(PrivateAssets 등). 키는 겹치지 않는다(Q508).
        if (ownBlock is not null) code.Append("[assembly: global::System.Reflection.AssemblyMetadata(").Append(Literal(LibraryBlocks.Key)).Append(", ").Append(Literal(ownBlock)).AppendLine(")]");
        foreach (var (key, block) in LibraryBlocks.Keyed(libraries))
            code.Append("[assembly: global::System.Reflection.AssemblyMetadata(").Append(Literal(key)).Append(", ").Append(Literal(block)).AppendLine(")]");
        code.AppendLine()
            .Append("namespace ").AppendLine(GeneratedNamespace)
            .AppendLine("{")
            .AppendLine(Mark)
            .AppendLine("    [global::System.Diagnostics.StackTraceHidden]")
            .AppendLine("    file static class Propositions")
            .AppendLine("    {")
            .AppendLine("        /// <summary>이 어셈블리의 모든 property ID와 코드 해시, [Requirement]의 요구사항 ID. ID는 일부만 돌린 실행에서도 stale 판정에, 코드 해시는 red 기록을 맞춰 보는 데 쓴다.</summary>")
            .AppendLine("        [global::System.Runtime.CompilerServices.ModuleInitializer]")
            .AppendLine("        internal static void Register()")
            .AppendLine("        {");
        foreach (var id in ids)
        {
            code.Append("            global::Proofmark.PropertyRegistry.Register(").Append(OwnAssembly).Append(", ").Append(Literal(id));
            var requirements = covers[id].Items;
            if (requirements.Length > 0)
            {
                code.Append(", ").Append(codeHashes[id] is { } hash ? Literal(hash) : "null")
                    .Append(", new string[] { ").Append(string.Join(", ", requirements.Select(Literal))).Append(" }");
            }
            else if (codeHashes[id] is { } codeHash)
            {
                code.Append(", ").Append(Literal(codeHash));
            }

            code.AppendLine(");");
        }

        foreach (var property in analyzersOff)
            code.Append("            global::Proofmark.PropertyRegistry.MarkAnalyzersOff(").Append(OwnAssembly).Append(", ").Append(Literal(property)).AppendLine(");");
        if (nunit) code.Append("            global::Proofmark.PropertyRegistry.IsolateCases(").Append(OwnAssembly).Append(", ").Append(NUnitIsolation.MethodName).AppendLine(");");
        code.Append("            global::Proofmark.PropertyRegistry.Loaded(").Append(string.Join(", ", [OwnAssembly, Literal(variant), .. libraries.Select(Literal)])).AppendLine(");");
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
                    .Append("            global::Proofmark.PropertyEntry.Check(").Append(Literal(id!)).Append(", body, options, ").Append(OwnAssembly).AppendLine(");");
            }
            else
            {
                code.Append("        internal static global::System.Threading.Tasks.Task CheckAsync").Append(i)
                    .AppendLine("(global::System.Func<global::Proofmark.Drawer, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task> body, global::Proofmark.PropertyOptions? options, global::System.Threading.CancellationToken cancellationToken) =>")
                    .Append("            global::Proofmark.PropertyEntry.CheckAsync(").Append(Literal(id!)).Append(", body, options, cancellationToken, ").Append(OwnAssembly).AppendLine(");");
            }
        }

        if (nunit)
        {
            code.AppendLine()
                .AppendLine("        /// <summary>사례 하나 동안 NUnit의 테스트 문맥을 떼어 놓는다. 돌려준 대리자가 되돌리고, 적혔지만 던져지지 않은 실패를 돌려준다.</summary>")
                .Append("        ");
            foreach (var line in NUnitIsolation.Method.Replace("\r\n", "\n").Split('\n')) code.AppendLine(line);
        }

        code.AppendLine("    }")
            .AppendLine("}");
        if (intercepted.Count > 0)
        {
            // 컴파일러는 이름으로 이 특성을 찾는다. 파일 전용으로 두어 사용자나 다른 생성기가 선언한 같은 이름과 부딪히지 않게 한다.
            code.AppendLine()
                .AppendLine("namespace System.Runtime.CompilerServices")
                .AppendLine("{")
                .AppendLine(Mark)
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

    /// <summary>
    /// 생성된 코드가 엔진에 넘기는 자기 어셈블리. 엔진은 이것으로 결과 파일에 빌드(MVID)를 적고 어셈블리마다 ID 목록을 쓴다.
    /// 생성된 파일 전용 형식에서 얻으므로 사용자 코드의 이름에 가려지지 않는다.
    /// </summary>
    const string OwnAssembly = "typeof(Propositions).Assembly";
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
/// SharedBy는 형식 자체로 알 수 있는 공유 이유, InvalidId는 쓸 수 없는 명시적 ID의 C# 리터럴, AsyncVoid는 async void 메서드인지다.
/// DisallowedParameter는 property가 받을 수 없는 첫 매개변수의 이름이다(PMG012). Covers는 [Requirement]가 표시한 요구사항 ID다.
/// </summary>
internal sealed record PropositionModel(
    string Key, string Display, string? Id, string? TypeKey, string? NotAMethod, string? SharedBy, string? InvalidId, bool AsyncVoid, string? DisallowedParameter,
    ValueLocation Where, Requirements Covers);

/// <summary>[Requirement]가 표시한 요구사항 ID, 서수 순이고 겹치지 않는다. 파이프라인 값이므로 원소로 비교한다.</summary>
internal sealed class Requirements(ImmutableArray<string> items) : IEquatable<Requirements>
{
    public static Requirements None { get; } = new([]);

    public ImmutableArray<string> Items { get; } = items;

    public bool Equals(Requirements? other) => other is not null && Items.SequenceEqual(other.Items, StringComparer.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as Requirements);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var item in Items) hash = unchecked((hash * 31) + StringComparer.Ordinal.GetHashCode(item));
        return hash;
    }
}

/// <summary>
/// 공개 진입점 호출 하나. OwnerKey는 호출을 담은 [Proposition] 메서드의 Key이고, [Proposition] 밖이면 null이다.
/// Misplaced는 PMG008의 이유다. Version과 Data는 컴파일러가 정한 가로챌 위치이고 파일 내용의 체크섬을 담는다.
/// Unbound는 컴파일 오류로 바인딩되지 않은 호출인지다. 그런 호출은 PMG003만 끄고 가로채지 않는다.
/// </summary>
internal sealed record CallModel(string Entry, string? OwnerKey, string? Misplaced, int Version, string? Data, ValueLocation Where, bool Unbound);
