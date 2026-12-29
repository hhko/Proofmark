using Microsoft.CodeAnalysis;

namespace Proofmark.Generators;

/// <summary>
/// 생성기가 내는 빌드 오류. property ID가 메서드 하나, 호출 하나, 구체 형식 하나에 묶여야 회귀 기억과 red 기록이 다른 property를
/// 가리키지 않는다(`ADR 0025`, `ADR 0022`). 바꾸면 AnalyzerReleases.Unshipped.md도 고친다.
/// </summary>
internal static class Rules
{
    const string Category = "Proofmark";

    /// <summary>
    /// 규칙은 끌 수 없다(Q368). NoWarn, 심각도 설정, #pragma로 PMG003을 끄면 Prop.Check 없는 property가 증거 없이 통과한다.
    /// 다른 규칙도 같이 묶어, 규칙마다 끌 수 있는지 따로 따지지 않게 한다.
    /// SuppressMessage 특성은 이 표시와 관계없이 진단을 지우므로 <see cref="Suppressions"/>가 따로 막는다(#188).
    /// </summary>
    static readonly string[] NotConfigurable = [WellKnownDiagnosticTags.NotConfigurable];

    public static readonly DiagnosticDescriptor CallOutsideProposition = new(
        "PMG001",
        "Prop.Check is called outside a [Proposition] method",
        "Prop.{0} is called outside a [Proposition] method, so it has no property ID. Mark the method that calls it with [Proposition], or move the call into one.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);

    public static readonly DiagnosticDescriptor SecondCall = new(
        "PMG002",
        "A property calls Prop.Check more than once",
        "Property {0} calls Prop.Check or Prop.CheckAsync more than once. A [Proposition] method checks one property: move each further call into its own [Proposition] method.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);

    public static readonly DiagnosticDescriptor NoCall = new(
        "PMG003",
        "A property never calls Prop.Check",
        "Property {0} never calls Prop.Check or Prop.CheckAsync, so it would pass without evidence. Call one of them in the body of the method.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);

    public static readonly DiagnosticDescriptor NotAMethod = new(
        "PMG004",
        "[Proposition] is not on an ordinary method",
        "[Proposition] marks {0}, which is {1}. Put it on an ordinary named method of a type.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);

    public static readonly DiagnosticDescriptor SharedType = new(
        "PMG005",
        "A property is in a type that other types share",
        "Property {0} is in type {1}, which {2}, so the property would not belong to one concrete type. Move it to a concrete, non-generic type that no class in this project derives from.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);

    public static readonly DiagnosticDescriptor DuplicateId = new(
        "PMG006",
        "Two properties have the same ID",
        "Property ID {0} equals ID {1} of another property when case is ignored. Give one of them another explicit Id.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);

    public static readonly DiagnosticDescriptor InvalidId = new(
        "PMG007",
        "An explicit property ID cannot be used",
        "The explicit ID {0} of {1} cannot be used. An ID must not be empty, begin or end with white space, or contain a line break.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);

    public static readonly DiagnosticDescriptor NotTopLevel = new(
        "PMG008",
        "Prop.Check may not run exactly once",
        "Prop.{0} in property {1} might not run exactly once with its failure passed on: {2}. Call it as a statement of the method body. Only blocks, using, lock and try/finally may surround it.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);

    public static readonly DiagnosticDescriptor AsyncBodyToCheck = new(
        "PMG009",
        "An async body is used as a Prop.Check body",
        "This body converts to Action<Drawer> but is async, returns an awaitable or drops one, so Prop.Check returns before it finishes and its failure escapes the property. Pass it to Prop.CheckAsync as a task-returning body and await the call.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);

    public static readonly DiagnosticDescriptor AsyncVoidProposition = new(
        "PMG010",
        "A property is async void",
        "Property {0} is async void, so its caller cannot see the failure. Make it return Task.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);

    /// <summary>
    /// 매개변수가 있는 property(Q426). 매개변수 테스트는 행마다 같은 property ID로 돌아 회귀 기억과 red 기록이 행을 가르지 못한다.
    /// 특성 이름으로 가리지 않는다. 프레임워크가 넣는 CancellationToken 하나만 허용한다. 서술자는 테스트 에이전트가 정했다(#77).
    /// </summary>
    public static readonly DiagnosticDescriptor ParameterizedProposition = new(
        "PMG012",
        "A property has parameters",
        "Property {0} has parameter {1}, so a data-driven test would run it once per row under one property ID. Draw the inputs in the Prop.Check body instead. A property may take only a single CancellationToken parameter.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);

    /// <summary>
    /// 규칙에 맞지만 등록되지 않은 property(#205). 다른 소스 생성기가 쓴 코드에 등록에 드는 것이 있으면 생성기가 보지 못한다. 돌리면 ID 없이 멈추므로 빌드에서 까닭을 알린다.
    /// 분석기가 낸다. 생성기가 오류를 내면 컴파일러는 거기서 멈춘다. 풀리지 않는 이름이 사용자의 오타일 때 그 오류를 가리게 된다.
    /// </summary>
    public static readonly DiagnosticDescriptor NotRegistered = new(
        "PMG013",
        "A property is not registered",
        "Property {0} is not registered, so it would run without its ID and leave no evidence. {1}.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: [.. NotConfigurable, WellKnownDiagnosticTags.CompilationEnd]);

    public static readonly DiagnosticDescriptor HiddenEntry = new(
        "PMG011",
        "User code uses an entry point that only generated code may call",
        "{0} is called only by code that the Proofmark source generator writes, because it takes a property ID as given and records evidence under it. Call Prop.Check or Prop.CheckAsync in a [Proposition] method instead.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: NotConfigurable);
}
