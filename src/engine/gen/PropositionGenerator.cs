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
/// 규칙(PMG001~PMG008, PMG010, PMG012, <see cref="Judgement"/>)을 어긴 property는 가로채지 않는다. 사용자 코드가 숨긴 진입점을 직접 쓰면 분석기(HiddenEntryAnalyzer)가 PMG011을 낸다. 빌드가 오류로 멈추고, 분석기를 끄고 빌드해도 그 호출은 실행할 때 거부된다.
/// 생성기는 다른 소스 생성기가 쓴 코드를 보지 못한다. 본문이 그런 코드를 써도 등록하고, 규칙에 맞는지는 분석기가 완성된 코드로 다시 본다(#205).
/// 파이프라인의 값은 모두 값으로 비교되는 레코드다. 기호, 구문, Location을 담으면 증분 캐시가 컴파일을 붙잡는다.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class PropositionGenerator : IIncrementalGenerator
{
    const string AttributeName = "Proofmark.PropositionAttribute";
    const string GeneratedNamespace = "Proofmark.Generated";

    /// <summary>만든 형식마다 적는 표시. 이것이 없으면 CLI가 만든 형식을 제품의 코드로 보고 틀리게 만든다.</summary>
    static readonly string Mark = $"    [global::System.CodeDom.Compiler.GeneratedCode(\"Proofmark.Generators\", {Literal(typeof(PropositionGenerator).Assembly.GetName().Version.ToString())})]";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var suppressed = Suppressions.Register(context);

        var propositions = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeName,
            static (_, _) => true,
            static (target, _) => Describe(target.TargetSymbol, target.Attributes[0], target.TargetNode));

        var calls = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => IsEntryCall(node),
                static (syntax, cancellationToken) => DescribeCall((InvocationExpressionSyntax)syntax.Node, syntax.SemanticModel, cancellationToken))
            .Where(static call => call is not null)
            .Select(static (call, _) => call!);

        var baseTypes = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => IsDerivedClass(node),
                static (syntax, cancellationToken) => DerivedFrom(syntax.Node, syntax.SemanticModel, cancellationToken))
            .Where(static key => key is not null)
            .Select(static (key, _) => key!);

        // PMG009는 [Proposition] 밖(필드, 도우미, 다른 파일)의 본문도 Prop.Check로 넘어올 수 있어 컴파일 전체에서 본다(Q378).
        var unobservable = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => UnobservableBodies.IsCandidate(node),
                static (syntax, cancellationToken) => UnobservableBodies.Find(syntax.Node, syntax.SemanticModel, cancellationToken))
            .Where(static where => where is not null)
            .Select(static (where, _) => where!);
        context.RegisterSourceOutput(unobservable.Combine(suppressed), static (output, found) =>
        {
            if (!Suppressions.Hides(found.Right, Rules.AsyncBodyToCheck)) output.ReportDiagnostic(Diagnostic.Create(Rules.AsyncBodyToCheck, found.Left.ToLocation()));
        });

        // 코드 해시는 본문이 닿는 다른 파일의 코드도 덮으므로(Q406) 컴파일 전체에서 계산한다. 호출 하나의 구문 트리만 보면 다른 파일의 고침에
        // 증분 캐시가 낡은 해시를 내준다.
        // Q442: 분석기를 끈 빌드에서도 생성기는 돈다. 패키지의 targets가 CompilerVisibleProperty로 넘긴 두 속성을 읽어 그 빌드임을 엔진에 알린다.
        var analyzersOff = context.AnalyzerConfigOptionsProvider.Select(static (options, _) => AnalyzersOff(options.GlobalOptions));
        // NUnit을 참조하는 프로젝트에서만 사례마다 NUnit의 기록을 떼어 놓는다(#130). 기호가 아니라 쓸 수 있는지만 값으로 넘긴다.
        var nunit = context.CompilationProvider.Select(static (compilation, _) => NUnitIsolation.IsUsable(compilation));
        var libraries = context.CompilationProvider.Select(static (compilation, _) => LibraryBlocks.ReferencedBy(compilation));
        var anyUnobservable = unobservable.Collect().Select(static (found, _) => !found.IsEmpty);
        var settings = analyzersOff.Combine(nunit).Combine(libraries).Combine(suppressed.Combine(anyUnobservable));
        var all = propositions.Collect().Combine(calls.Collect()).Combine(baseTypes.Collect()).Combine(context.CompilationProvider).Combine(settings);
        context.RegisterSourceOutput(all, static (output, found) =>
            Emit(output, found.Left.Left.Left.Left, found.Left.Left.Left.Right, found.Left.Left.Right, found.Left.Right, found.Right.Left.Left.Left, found.Right.Left.Left.Right, found.Right.Left.Right,
                found.Right.Right.Left, found.Right.Right.Right));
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

    /// <summary>진입점을 부르는 것일 수 있는 구문.</summary>
    internal static bool IsEntryCall(SyntaxNode node) => node is InvocationExpressionSyntax call && CalledName(call.Expression) is "Check" or "CheckAsync";

    /// <summary>다른 클래스를 상속할 수 있는 선언.</summary>
    internal static bool IsDerivedClass(SyntaxNode node) =>
        node is ClassDeclarationSyntax { BaseList: not null } or RecordDeclarationSyntax { BaseList: not null, ClassOrStructKeyword.RawKind: not (int)SyntaxKind.StructKeyword };

    /// <summary>[Proposition]이 붙은 대상 하나.</summary>
    internal static PropositionModel Describe(ISymbol target, AttributeData attribute, SyntaxNode node)
    {
        var where = ValueLocation.Of(target.Locations.FirstOrDefault(l => l.IsInSource) ?? node.GetLocation());
        if (target is not IMethodSymbol symbol)
            return new(where.ToString(), target.ToDisplayString(), null, null, "not a method", null, null, false, null, where, Requirements.None);

        var method = symbol.PartialDefinitionPart ?? symbol;
        var display = method.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
        if (NotAMethod(method) is { } kind) return new(Key(method) ?? where.ToString(), display, null, null, kind, null, null, false, null, where, Requirements.None);

        // Id가 없는 것과 값을 모르는 것을 가른다. 없으면 생성된 ID이고, 모르면(다른 생성기의 상수) 어느 ID도 아니다.
        var givenId = attribute.NamedArguments.Where(a => a.Key == "Id").Select(a => a.Value).ToList();
        var explicitId = givenId.Count == 0 ? null : givenId[0].Value as string;
        var id = explicitId ?? PropertyIds.Generated(method);
        var invalidId = explicitId is not null && PropertyIds.IsUnusable(explicitId) ? SymbolDisplay.FormatLiteral(explicitId, quote: true) : null;
        var disallowed = DisallowedParameter(method, out var unknownParameter);
        var requirements = CoversOf(method, out var unknownRequirement);
        var unresolved = givenId.Any(IsUnknown) ? Parts.Id : unknownRequirement ? Parts.Requirement : unknownParameter ? Parts.Parameter : null;
        return new(Key(method)!, display, id, Key(method.ContainingType), null, SharedBy(method.ContainingType), invalidId, method.ReturnsVoid && UnobservableBodies.IsAsync(method),
            disallowed, where, requirements, unresolved, BodyElsewhere: method is { IsPartialDefinition: true, PartialImplementationPart: null });
    }

    /// <summary>특성 인자의 값을 모르는가. 풀리지 않는 이름이 있거나 상수가 아니다.</summary>
    static bool IsUnknown(TypedConstant value) => value.Kind == TypedConstantKind.Error;

    /// <summary>
    /// property가 받을 수 없는 첫 매개변수의 이름, 없으면 null(Q426). 받을 수 있는 것은 System.Threading.CancellationToken을 값으로 받는
    /// 매개변수 하나뿐이다(기본값은 있어도 된다). 둘째 토큰, ref, in, out, nullable, params 배열, 같은 이름의 다른 형식은 받을 수 없다.
    /// 가변 인자(__arglist)는 기호의 매개변수에 없으므로 그 키워드를 이름으로 댄다.
    /// 형식이 풀리지 않는 매개변수는 판정하지 않고 <paramref name="unknown"/>으로 알린다.
    /// </summary>
    static string? DisallowedParameter(IMethodSymbol method, out bool unknown)
    {
        unknown = false;
        var tokens = 0;
        foreach (var parameter in method.Parameters)
        {
            if (parameter is { RefKind: RefKind.None, IsParams: false })
            {
                if (IsCancellationToken(parameter.Type) && tokens++ == 0) continue;
                if (parameter.Type.TypeKind == TypeKind.Error)
                {
                    unknown = true;
                    continue;
                }
            }

            return parameter.Name;
        }

        return method.IsVararg ? "__arglist" : null;
    }

    static bool IsCancellationToken(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "CancellationToken", Arity: 0, ContainingType: null, ContainingNamespace: { Name: "Threading", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } };

    /// <summary>
    /// [Requirement]가 표시한 요구사항 ID(#89): 부분 메서드는 두 부분을 모으고, 서수 순으로 정렬해 겹친 것을 줄인다. 특성의 순서와 적은 모양에는
    /// 뜻이 없다. 문자열은 받은 그대로이고 null은 건너뛴다. 다른 네임스페이스의 같은 이름 특성은 Proofmark의 것이 아니다.
    /// 값을 모르는 것이 있으면 <paramref name="unknown"/>으로 알린다. 인자가 풀리지 않으면 컴파일러는 생성자도 인자도 주지 않는다.
    /// </summary>
    static Requirements CoversOf(IMethodSymbol definition, out bool unknown)
    {
        var attributes = definition.GetAttributes().AsEnumerable();
        if (definition.PartialImplementationPart is { } implementation) attributes = attributes.Concat(implementation.GetAttributes());
        var marks = attributes.Where(a => a.AttributeClass is { Name: "RequirementAttribute", ContainingType: null } type && IsProofmark(type.ContainingNamespace)).ToList();
        unknown = marks.Any(a => a.AttributeConstructor is null || a.ConstructorArguments.Any(IsUnknown));
        var requirements = marks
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
    /// 기호를 가리키는 값. 부분 메서드는 정의 쪽 기호로 모은다. 문서 주석 ID는 형식, 이름, 매개변수를 담는다. 이름이 같은 두 파일 전용 형식은 그것이 같으므로, 파일마다 다른
    /// 메타데이터 이름을 앞에 붙인다.
    /// </summary>
    static string? Key(ISymbol symbol) =>
        symbol.OriginalDefinition.GetDocumentationCommentId() is { } id ? FileLocalType(symbol)?.MetadataName + id : null;

    /// <summary>기호가 든 파일 전용 형식, 없으면 null. 다른 형식 안에는 둘 수 없으므로 가장 바깥 형식만 본다.</summary>
    internal static INamedTypeSymbol? FileLocalType(ISymbol symbol)
    {
        var type = symbol as INamedTypeSymbol ?? symbol.ContainingType;
        while (type?.ContainingType is { } outer) type = outer;
        return type is { IsFileLocal: true } ? type : null;
    }

    /// <summary>
    /// 진입점 호출 하나, 아니면 null. 바인딩되지 않은 호출은 컴파일 오류이거나(#84) 다른 생성기의 코드를 쓴 것이다(#205). 후보가 공개 진입점이면(인자나 본문의 이름이 풀리지
    /// 않는다) 가로챌 위치와 자리까지 알 수 있다. 그것은 구문으로 정해진다.
    /// </summary>
    internal static CallModel? DescribeCall(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken)
    {
        var info = model.GetSymbolInfo(call, cancellationToken);
        var entry = info.Symbol as IMethodSymbol ?? info.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault(IsPublicEntry);
        if (entry is null ? !IsUnknownEntry(call, info, model, cancellationToken) : !IsPublicEntry(entry)) return null;

        var owner = Owner(model, call, cancellationToken);
        var ownerKey = owner is not null && IsProposition(owner) ? Key(owner) : null;
        var ownerElsewhere = owner is not null && LacksDefinition(owner, cancellationToken);
        var where = ValueLocation.Of(call.GetLocation());
        if (entry is null) return new(CalledName(call.Expression)!, ownerKey, ownerElsewhere, null, 0, null, where, Binding.Unknown);

        var misplaced = ownerKey is null ? null : CallPlacement.Misplacement(call, entry.Name == "CheckAsync", model, cancellationToken);
        // dynamic 인자가 있으면 컴파일러는 다른 인자에 오류가 있어도(CS1976, CS1977) 부를 메서드를 알려 준다. 오류가 있는 호출은 컴파일러가 설명한다(#84).
        var late = info.CandidateReason == CandidateReason.LateBound;
        var resolved = late ? !HasErrors(call, model, cancellationToken) : info.Symbol is not null;
        var binding = !resolved ? Binding.Candidate : late ? Binding.Late : Binding.Bound;
        var interceptable = model.GetInterceptableLocation(call, cancellationToken);
        return new(entry.Name, ownerKey, ownerElsewhere, misplaced, interceptable?.Version ?? 0, interceptable?.Data, where, binding);
    }

    /// <summary>구문 안에 컴파일 오류가 있는가. 생성기의 눈에는 다른 생성기가 쓸 이름도 오류다. 다시 바인딩하므로 드문 구문에만 쓴다.</summary>
    internal static bool HasErrors(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetDiagnostics(node.Span, cancellationToken).Any(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>정의가 보이지 않는 부분 메서드의 구현인가. 정의를 다른 생성기가 쓰면 거기에 [Proposition]이 있을 수 있다.</summary>
    static bool LacksDefinition(IMethodSymbol method, CancellationToken cancellationToken) => method is { IsPartialDefinition: false, PartialDefinitionPart: null }
        && method.DeclaringSyntaxReferences.Any(r => r.GetSyntax(cancellationToken) is MethodDeclarationSyntax declaration && declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

    /// <summary>
    /// 이름이 풀리지 않아 진입점인지 알 수 없는 호출(#84): 받는 쪽 이름이 풀리지 않거나(Prop을 모르거나 모호하다), 받는 쪽 없는 이름이 아무것도 찾지
    /// 못한다(using static이 없다, Q413). 이름이 찾은 것이 Proofmark의 것이 아니면(사용자 Check, dynamic 변수) 진입점 호출로 보지 않는다.
    /// </summary>
    static bool IsUnknownEntry(InvocationExpressionSyntax call, SymbolInfo info, SemanticModel model, CancellationToken cancellationToken)
    {
        if (call.Expression is SimpleNameSyntax name) return info.CandidateSymbols.IsEmpty && model.GetSymbolInfo(name, cancellationToken).Symbol is null;
        return call.Expression is MemberAccessExpressionSyntax { Expression: var receiver }
            && model.GetSymbolInfo(receiver, cancellationToken).Symbol is null
            && model.GetTypeInfo(receiver, cancellationToken).Type is null or { TypeKind: TypeKind.Error };
    }

    /// <summary>공개 진입점 Proofmark.Prop.Check와 CheckAsync. 엔진 테스트가 쓰는 internal 겹지정은 ID를 직접 받으므로 대상이 아니다.</summary>
    internal static bool IsPublicEntry(IMethodSymbol method) =>
        method is { Name: "Check" or "CheckAsync", DeclaredAccessibility: Accessibility.Public, ContainingType: { Name: "Prop", ContainingType: null } type }
        && IsProofmark(type.ContainingNamespace);

    internal static bool IsProposition(IMethodSymbol method) => PropositionAttributeOf(method) is not null;

    /// <summary>메서드에 붙은 [Proposition], 없으면 null. 부분 메서드는 어느 쪽에 붙었어도 된다.</summary>
    internal static AttributeData? PropositionAttributeOf(IMethodSymbol method) =>
        (method.PartialDefinitionPart ?? method).GetAttributes().FirstOrDefault(a => a.AttributeClass is { Name: "PropositionAttribute", ContainingType: null } attribute && IsProofmark(attribute.ContainingNamespace));

    internal static bool IsProofmark(INamespaceSymbol? ns) => ns is { Name: "Proofmark", ContainingNamespace.IsGlobalNamespace: true };

    /// <summary>호출을 담은 멤버. 람다와 로컬 함수는 건너뛰고 그것을 담은 메서드나 접근자까지 올라간다. 메서드가 아니면 null.</summary>
    internal static IMethodSymbol? Owner(SemanticModel model, InvocationExpressionSyntax call, CancellationToken cancellationToken)
    {
        var symbol = model.GetEnclosingSymbol(call.SpanStart, cancellationToken);
        while (symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction }) symbol = symbol.ContainingSymbol;
        return symbol is IMethodSymbol method ? method.PartialDefinitionPart ?? method : null;
    }

    /// <summary>이 클래스가 상속하는 이 컴파일의 클래스. 그 클래스의 property는 파생 클래스에도 생겨 구체 형식 하나에 묶이지 않는다.</summary>
    internal static string? DerivedFrom(SyntaxNode declaration, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetDeclaredSymbol(declaration, cancellationToken) is INamedTypeSymbol { BaseType: { } baseType } && baseType.Locations.Any(l => l.IsInSource)
            ? Key(baseType)
            : null;

    static void Emit(SourceProductionContext output, ImmutableArray<PropositionModel> propositions, ImmutableArray<CallModel> calls, ImmutableArray<string> baseTypes, Compilation compilation,
        string analyzersOff, bool nunit, string libraries, string suppressed, bool unobservable)
    {
        // Q516: 엔진을 쓰는 어셈블리는 제 property도 컴파일이 본 라이브러리도 없어도 등록 코드를 낸다. 빌드가 배포한 라이브러리를 엔진이 읽을 기회가 그것뿐이다.
        var engine = compilation.GetTypeByMetadataName("Proofmark.PropertyRegistry") is not null;
        if (propositions.IsEmpty && calls.IsEmpty && libraries.Length == 0 && !engine) return;

        var judged = Judgement.Of(propositions, calls, baseTypes, complete: false);
        foreach (var violation in judged.Violations.Where(v => !Suppressions.Hides(suppressed, v.Rule)))
            output.ReportDiagnostic(violation.At(violation.Rule == Rules.ParameterizedProposition ? InSource(violation.Where, compilation) : violation.Where.ToLocation()));

        var ids = judged.Valid.Select(v => v.Property.Id!).ToList();
        // 자기 property가 없어도 참조한 라이브러리는 알린다. 계약 테스트를 이어받기만 하는 프로젝트가 그렇다. 엔진을 쓰면 빌드가 배포한 라이브러리도 알린다.
        if (ids.Count == 0 && libraries.Length == 0 && !engine) return;
        var hashes = new CodeHashes(compilation, output.CancellationToken);
        var codes = judged.Valid.ToDictionary(v => v.Property.Id!, v => CodeOf(v.Call, hashes, compilation, output.CancellationToken), StringComparer.Ordinal);
        var codeHashes = codes.ToDictionary(c => c.Key, c => c.Value.Hash, StringComparer.Ordinal);
        var covers = judged.Valid.ToDictionary(v => v.Property.Id!, v => v.Property.Covers, StringComparer.Ordinal);

        var variant = LibraryBlocks.VariantOf(compilation, ids, codeHashes, covers, analyzersOff);
        var ownBlock = ids.Count == 0 ? null : LibraryBlocks.Of(compilation.AssemblyName ?? string.Empty, variant, ids, covers);

        output.AddSource(GeneratorOutput.HintName, Code(GeneratorOutput.Notes(judged.Violations.Count > 0 || unobservable, judged.Unresolved), ids, codes, covers,
            [.. judged.Valid.Select(v => (v.Property.Id, v.Call))], analyzersOff.Split([';'], StringSplitOptions.RemoveEmptyEntries), nunit && ids.Count > 0,
            variant, ownBlock, libraries.Split([LibraryBlocks.Separator], StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>호출 하나의 코드 해시와 닿는 생성된 코드(<see cref="CodeHashes"/>). 값으로 담아 둔 위치로 컴파일에서 그 호출을 다시 찾는다.</summary>
    static (string? Hash, IReadOnlyCollection<string> Generated) CodeOf(CallModel call, CodeHashes hashes, Compilation compilation, CancellationToken cancellationToken)
    {
        foreach (var tree in compilation.SyntaxTrees.Where(t => t.FilePath == call.Where.Path))
        {
            if (call.Where.Span.End > tree.Length) continue;
            var node = tree.GetRoot(cancellationToken).FindNode(call.Where.Span, getInnermostNodeForTie: true);
            if (node.AncestorsAndSelf().OfType<InvocationExpressionSyntax>().FirstOrDefault(i => i.Span == call.Where.Span) is { } found)
                return hashes.Of(found);
        }

        return (null, []);
    }

    /// <summary>값으로 담아 둔 위치를 컴파일의 구문 트리 위치로 되돌린다. 그 트리를 찾지 못하면 경로와 줄만 담은 위치다.</summary>
    internal static Location InSource(ValueLocation where, Compilation compilation) =>
        compilation.SyntaxTrees.FirstOrDefault(t => t.FilePath == where.Path && where.Span.End <= t.Length) is { } tree
            ? Location.Create(tree, where.Span)
            : where.ToLocation();

    static string Code(string notes, List<string> ids, Dictionary<string, (string? Hash, IReadOnlyCollection<string> Generated)> codes, Dictionary<string, Requirements> covers, List<(string? Id, CallModel Call)> intercepted,
        string[] analyzersOff, bool nunit, string variant, string? ownBlock, string[] libraries)
    {
        var code = new StringBuilder()
            .AppendLine("// <auto-generated/>")
            .Append(notes)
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
            .AppendLine("        /// <summary>이 어셈블리의 모든 property ID와 코드 해시, [Requirement]의 요구사항 ID, 본문이 닿는 생성된 코드. ID는 일부만 돌린 실행에서도 stale 판정에, 코드 해시는 red 기록을 맞춰 보는 데 쓴다.</summary>")
            .AppendLine("        [global::System.Runtime.CompilerServices.ModuleInitializer]")
            .AppendLine("        internal static void Register()")
            .AppendLine("        {");
        foreach (var id in ids)
        {
            code.Append("            global::Proofmark.PropertyRegistry.Register(").Append(OwnAssembly).Append(", ").Append(Literal(id));
            var requirements = covers[id].Items;
            var (hash, generated) = codes[id];
            if (requirements.Length > 0)
            {
                code.Append(", ").Append(hash is not null ? Literal(hash) : "null")
                    .Append(", new string[] { ").Append(string.Join(", ", requirements.Select(Literal))).Append(" }");
            }
            else if (hash is not null)
            {
                code.Append(", ").Append(Literal(hash));
            }

            code.AppendLine(");");
            if (generated.Count > 0) code.Append("            global::Proofmark.PropertyRegistry.UsesGenerated(").Append(string.Join(", ", [OwnAssembly, Literal(id), .. generated.Select(Literal)])).AppendLine(");");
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
/// Unresolved는 이름이 풀리지 않아 값을 모르는 부분(<see cref="Parts"/>), BodyElsewhere는 구현이 보이지 않는 부분 메서드인지다(#205).
/// </summary>
internal sealed record PropositionModel(
    string Key, string Display, string? Id, string? TypeKey, string? NotAMethod, string? SharedBy, string? InvalidId, bool AsyncVoid, string? DisallowedParameter,
    ValueLocation Where, Requirements Covers, string? Unresolved = null, bool BodyElsewhere = false);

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
/// OwnerElsewhere는 그 메서드가 정의가 보이지 않는 부분 메서드의 구현인지다. Misplaced는 PMG008의 이유다.
/// Version과 Data는 컴파일러가 정한 가로챌 위치이고 파일 내용의 체크섬을 담는다. 부르는 이름이 풀리지 않으면 Data가 null이다.
/// </summary>
internal sealed record CallModel(string Entry, string? OwnerKey, bool OwnerElsewhere, string? Misplaced, int Version, string? Data, ValueLocation Where, Binding Binding)
{
    /// <summary>공개 진입점을 부르는 것이 분명한가.</summary>
    public bool IsBound => Binding is Binding.Bound or Binding.Late;
}

/// <summary>진입점 호출이 어디까지 바인딩되었는가.</summary>
internal enum Binding
{
    /// <summary>공개 진입점에 바인딩되었다.</summary>
    Bound,

    /// <summary>공개 진입점을 부르지만 인자가 dynamic이라 실행할 때 바인딩된다. 컴파일러는 이런 호출을 가로채지 않는다.</summary>
    Late,

    /// <summary>공개 진입점이 후보이지만 인자나 본문의 이름이 풀리지 않는다.</summary>
    Candidate,

    /// <summary>부르는 이름 자체가 풀리지 않는다.</summary>
    Unknown,
}
