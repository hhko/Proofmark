using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace StyleAnalyzers;

/// <summary>
/// IDE 분석기가 다루지 않는 C# 14, 15 문법을 구문 트리로 검사한다. 위반은 오류다.
/// 출처: cscheck-book의 CSharpLintCommand(커밋 879eca6, 같은 저자)의 CB001~003, CB005, CB104를 분석기로 옮겼다.
/// 프로젝트 파일 규칙(언어 버전, 대상 프레임워크, 규칙 끄기)은 Directory.Build.props의 MSBuild 검사가 맡는다.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ModernSyntaxAnalyzer : DiagnosticAnalyzer
{
    const string Category = "Style";
    const string Help = "Directory.Build.props, .editorconfig";

    public static readonly DiagnosticDescriptor Goto = new("PMS001", "Use labeled break or continue",
        "Use a labeled break or continue instead of goto (C# 15)", Category, DiagnosticSeverity.Error, true, helpLinkUri: Help);

    public static readonly DiagnosticDescriptor ThisExtension = new("PMS002", "Use an extension block",
        "Declare extension method '{0}' in an extension(...) block (C# 14)", Category, DiagnosticSeverity.Error, true, helpLinkUri: Help);

    public static readonly DiagnosticDescriptor CollectionConstructor = new("PMS003", "Use a collection expression",
        "Use a collection expression with optional with(arguments) instead of constructing {0} (C# 15)", Category, DiagnosticSeverity.Error, true, helpLinkUri: Help);

    public static readonly DiagnosticDescriptor NullConditionalAssignment = new("PMS004", "Use null-conditional assignment",
        "Assign through {0}?.{1} instead of checking for null first (C# 14)", Category, DiagnosticSeverity.Error, true, helpLinkUri: Help);

    public static readonly DiagnosticDescriptor RuleSuppression = new("PMS005", "Do not turn off style rules",
        "Do not turn off IDE or PMS rules in source ({0})", Category, DiagnosticSeverity.Error, true, helpLinkUri: Help);

    /// <summary>용량·비교자 인자를 받는 컬렉션 형식. 컬렉션 식과 with(...)로 대신 쓸 수 있다.</summary>
    static readonly ImmutableHashSet<string> CollectionTypes = ImmutableHashSet.Create(StringComparer.Ordinal,
        "List", "HashSet", "SortedSet", "Dictionary", "SortedDictionary", "ConcurrentDictionary", "ConcurrentBag");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Goto, ThisExtension, CollectionConstructor, NullConditionalAssignment, RuleSuppression);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(c => c.ReportDiagnostic(Diagnostic.Create(Goto, c.Node.GetLocation())), SyntaxKind.GotoStatement);
        context.RegisterSyntaxNodeAction(AnalyzeMethod, SyntaxKind.MethodDeclaration);
        context.RegisterSyntaxNodeAction(AnalyzeCreation, SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeIf, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(AnalyzeAttribute, SyntaxKind.Attribute);
        context.RegisterSyntaxTreeAction(AnalyzePragmas);
    }

    static void AnalyzeMethod(SyntaxNodeAnalysisContext c)
    {
        var m = (MethodDeclarationSyntax)c.Node;
        if (m.ParameterList.Parameters.FirstOrDefault()?.Modifiers.Any(SyntaxKind.ThisKeyword) == true)
            c.ReportDiagnostic(Diagnostic.Create(ThisExtension, m.Identifier.GetLocation(), m.Identifier.Text));
    }

    static void AnalyzeCreation(SyntaxNodeAnalysisContext c)
    {
        var name = c.Node switch
        {
            ObjectCreationExpressionSyntax { Type: GenericNameSyntax g } => g.Identifier.Text,
            ObjectCreationExpressionSyntax { Type: QualifiedNameSyntax { Right: GenericNameSyntax q } } => q.Identifier.Text,
            ImplicitObjectCreationExpressionSyntax => c.SemanticModel.GetTypeInfo(c.Node, c.CancellationToken).Type?.Name,
            _ => null,
        };
        // 인덱서 초기화({ [k] = v })는 예외다. C# 15에는 딕셔너리 식이 없어서 대신 쓸 컬렉션 식이 [new(k, v)]뿐이고 더 읽기 어렵다.
        var indexerInit = ((BaseObjectCreationExpressionSyntax)c.Node).Initializer?.Expressions.FirstOrDefault() is AssignmentExpressionSyntax { Left: ImplicitElementAccessSyntax };
        if (name is not null && CollectionTypes.Contains(name) && !indexerInit)
            c.ReportDiagnostic(Diagnostic.Create(CollectionConstructor, c.Node.GetLocation(), name));
    }

    static void AnalyzeIf(SyntaxNodeAnalysisContext c)
    {
        var ifs = (IfStatementSyntax)c.Node;
        if (ifs.Else is not null) return;
        var checkedExpr = NullChecked(ifs.Condition);
        if (checkedExpr is null) return;
        var stmt = ifs.Statement is BlockSyntax { Statements.Count: 1 } b ? b.Statements[0] : ifs.Statement;
        if (stmt is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression, Left: MemberAccessExpressionSyntax ma } }
            && ma.Expression.ToString() == checkedExpr)
            c.ReportDiagnostic(Diagnostic.Create(NullConditionalAssignment, ifs.GetLocation(), checkedExpr, ma.Name.ToString()));
    }

    static string? NullChecked(ExpressionSyntax condition) => condition switch
    {
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.NotEqualsExpression, Right: LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NullLiteralExpression } } b => b.Left.ToString(),
        IsPatternExpressionSyntax { Pattern: UnaryPatternSyntax { Pattern: ConstantPatternSyntax { Expression: LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NullLiteralExpression } } } } p => p.Expression.ToString(),
        _ => null,
    };

    static void AnalyzeAttribute(SyntaxNodeAnalysisContext c)
    {
        var attr = (AttributeSyntax)c.Node;
        if (attr.Name.ToString().EndsWith("SuppressMessage", StringComparison.Ordinal) && TurnsOffStyle(attr.ToString()))
            c.ReportDiagnostic(Diagnostic.Create(RuleSuppression, attr.GetLocation(), "SuppressMessage"));
    }

    static void AnalyzePragmas(SyntaxTreeAnalysisContext c)
    {
        foreach (var t in c.Tree.GetRoot(c.CancellationToken).DescendantTrivia(descendIntoTrivia: true))
            if (t.GetStructure() is PragmaWarningDirectiveTriviaSyntax p && p.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword) && TurnsOffStyle(p.ToString()))
                c.ReportDiagnostic(Diagnostic.Create(RuleSuppression, p.GetLocation(), "#pragma warning disable"));
    }

    static bool TurnsOffStyle(string text) => text.Contains("IDE") || text.Contains("PMS");
}
