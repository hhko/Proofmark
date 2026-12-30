using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Generators;

/// <summary>
/// 선언 하나가 이름 없이 부르는 사용자의 코드(#205). 연산자, 인덱서, new(...), 변환, foreach나 await가 부르는 것은 값의 형식이 정한다. 그 형식을 다른 소스 생성기의 코드가 정하면 무엇이 도는지 모른다.
/// 구문마다 무엇을 부르는지 찾지 않고 거꾸로 묻는다. 형식을 모르는 값을 이름으로 짚거나 옮기기만 하는 자리가 아니면 무엇이든 부를 수 있다고 본다. 적어 두지 않은 구문이 있어도 해시가 더 자주 바뀔 뿐이다.
/// </summary>
internal sealed class UnnamedCalls
{
    readonly SemanticModel model;
    readonly CancellationToken cancellationToken;

    /// <summary>처음 값의 형식을 다시 물어 알아낸 var 변수. 적힌 순서로 채우므로, 쓰는 자리에서는 이미 들어 있다.</summary>
    readonly Dictionary<SyntaxNode, ITypeSymbol> variables = [];

    public UnnamedCalls(SyntaxNode declaration, SemanticModel model, CancellationToken cancellationToken)
    {
        (this.model, this.cancellationToken) = (model, cancellationToken);
        var values = declaration.DescendantNodesAndSelf(RunsCode).OfType<ExpressionSyntax>().Where(v => v is not (IdentifierNameSyntax { IsVar: true } or OmittedArraySizeExpressionSyntax)).ToList();
        HasUnknown = values.Any(v => IsUnknown(model.GetTypeInfo(v, cancellationToken).Type));
        if (!HasUnknown) return;
        foreach (var value in values)
        {
            if (!IsNamedOrMoved(value) && IsUnknown(TypeOf(value)))
            {
                CanCallAnything = true;
                return;
            }

            if (value.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Type.IsVar: true } } variable } && TypeOf(value) is { } type && !IsUnknown(type)) variables[variable] = type;
            if (value is BinaryExpressionSyntax or AssignmentExpressionSyntax or PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax or ElementAccessExpressionSyntax
                && !IsRestOfConditionalAccess(value) && model.GetSymbolInfo(value, cancellationToken) is { Symbol: null, CandidateSymbols.IsEmpty: true }
                && model.GetSpeculativeSymbolInfo(value.SpanStart, WithKnownResults(value), SpeculativeBindingOption.BindAsExpression).Symbol is { } found) Operators.Add(found);
        }
    }

    /// <summary>선언에 형식을 모르는 것이 있는가.</summary>
    public bool HasUnknown { get; }

    /// <summary>형식을 모르는 값으로 무엇이든 부를 수 있는가.</summary>
    public bool CanCallAnything { get; }

    /// <summary>값의 형식은 알지만 그 안의 식이 풀리지 않아 컴파일러가 정하지 못한 연산자와 인덱서.</summary>
    public List<ISymbol> Operators { get; } = [];

    /// <summary>안을 볼 구문인가. 특성과 nameof의 안은 돌지 않는다.</summary>
    static bool RunsCode(SyntaxNode node) => node is not (AttributeListSyntax or InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } });

    /// <summary>
    /// 값을 이름으로 짚거나(a.X, a?.X, a()) 옮기기만 하는 자리인가. 옮기는 자리에서 언어가 부르는 것은 <see cref="CodeHashes"/>가 따로 덮는다. new(...)와 ?[0]은 그 자체가 이름 없이 부른다.
    /// </summary>
    static bool IsNamedOrMoved(ExpressionSyntax value) => value is not (ImplicitObjectCreationExpressionSyntax or ElementBindingExpressionSyntax or ImplicitElementAccessSyntax) && value.Parent switch
    {
        MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or InvocationExpressionSyntax or QualifiedNameSyntax or AliasQualifiedNameSyntax or NameColonSyntax => true,
        ConditionalAccessExpressionSyntax access when access.WhenNotNull == value => value is not AssignmentExpressionSyntax,
        ConditionalAccessExpressionSyntax access => !access.WhenNotNull.GetFirstToken().IsKind(SyntaxKind.OpenBracketToken),
        ParenthesizedExpressionSyntax or CheckedExpressionSyntax or SwitchExpressionArmSyntax or LambdaExpressionSyntax or ArrowExpressionClauseSyntax or ReturnStatementSyntax or ExpressionStatementSyntax => true,
        ArgumentSyntax argument => argument.Parent is not BracketedArgumentListSyntax,
        ConditionalExpressionSyntax choice => choice.Condition != value,
        // 사용자가 쓴 union이면 is가 그 Value를 부른다. 오른쪽은 형식이다.
        BinaryExpressionSyntax binary => binary.Kind() is SyntaxKind.CoalesceExpression or SyntaxKind.AsExpression || binary.IsKind(SyntaxKind.IsExpression) && binary.Right == value,
        PostfixUnaryExpressionSyntax postfix => postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression),
        InitializerExpressionSyntax initializer => initializer.Kind() is SyntaxKind.ObjectInitializerExpression or SyntaxKind.WithInitializerExpression,
        // 왼쪽이 (x, y)면 분해다.
        AssignmentExpressionSyntax assignment => assignment.Kind() is SyntaxKind.SimpleAssignmentExpression or SyntaxKind.CoalesceAssignmentExpression && assignment.Left is not (TupleExpressionSyntax or DeclarationExpressionSyntax),
        EqualsValueClauseSyntax initial => initial.Parent?.Parent?.Parent is not (UsingStatementSyntax or FixedStatementSyntax or LocalDeclarationStatementSyntax { UsingKeyword.RawKind: not 0 }),
        CastExpressionSyntax or CommonForEachStatementSyntax => false,
        _ => value is TypeSyntax && SyntaxFacts.IsInTypeOnlyContext(value),
    };

    /// <summary>형식에 모르는 것이 있는가: 형식 자체, 밑 형식, 배열의 원소, 형식 인자.</summary>
    static bool IsUnknown(ITypeSymbol? type)
    {
        if (type is IArrayTypeSymbol array) return IsUnknown(array.ElementType);
        for (var based = type; based is not null; based = based.BaseType)
            if (based.TypeKind == TypeKind.Error) return true;
        return type is INamedTypeSymbol named && named.TypeArguments.Any(IsUnknown);
    }

    /// <summary>값의 형식. 인자의 형식을 몰라 고르지 못한 호출이 들어 있어도 그 결과의 형식을 알면 안다.</summary>
    ITypeSymbol? TypeOf(ExpressionSyntax value)
    {
        var type = model.GetTypeInfo(value, cancellationToken).Type;
        if (!IsUnknown(type) || IsRestOfConditionalAccess(value)) return type;
        var known = WithKnownResults(value);
        return known == value ? type : model.GetSpeculativeTypeInfo(value.SpanStart, known, SpeculativeBindingOption.BindAsExpression).Type ?? type;
    }

    /// <summary>컴파일러가 고르지 못한 호출과 그 값을 담은 변수를 형식이 같은 값으로 바꾼 식. 컴파일러에 다시 물을 때 쓴다.</summary>
    ExpressionSyntax WithKnownResults(ExpressionSyntax value) => value.ReplaceNodes(
        value.DescendantNodesAndSelf().OfType<ExpressionSyntax>().Where(v => ResultOf(v) is not null),
        (v, _) => SyntaxFactory.ParseExpression("default(" + ResultOf(v)!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ")"));

    /// <summary>
    /// 컴파일러가 고르지 못한 호출이나 인덱서의 형식과, 그런 값에서 온 변수의 형식. 값을 돌려주는 후보가 모두 같은 형식을 돌려주면 그 형식이다(JsonSerializer.Serialize의 string 등). 모르면 null이다.
    /// </summary>
    ITypeSymbol? ResultOf(ExpressionSyntax value)
    {
        if (value is not (InvocationExpressionSyntax or ElementAccessExpressionSyntax or IdentifierNameSyntax) || IsRestOfConditionalAccess(value)) return null;
        var info = model.GetSymbolInfo(value, cancellationToken);
        if (value is IdentifierNameSyntax)
            return info.Symbol is ILocalSymbol { DeclaringSyntaxReferences: { Length: > 0 } declared } && variables.TryGetValue(declared[0].GetSyntax(cancellationToken), out var known) ? known : null;

        if (info.Symbol is not null) return null;
        var types = info.CandidateSymbols.Select(c => c switch { IMethodSymbol method => method.ReturnType, IPropertySymbol property => property.Type, _ => null })
            .Where(t => t is not { SpecialType: SpecialType.System_Void }).Distinct(SymbolEqualityComparer.Default).ToList();
        // 제네릭이면 형식 인자까지는 모른다.
        return types.Count == 1 && ((types[0] as IArrayTypeSymbol)?.ElementType ?? types[0]) is INamedTypeSymbol { IsGenericType: false, TypeKind: not TypeKind.Error } ? types[0] as ITypeSymbol : null;
    }

    /// <summary>?. 뒤의 부분인가. 앞의 값 없이 따로 묻지 못한다.</summary>
    static bool IsRestOfConditionalAccess(ExpressionSyntax value) => value.GetFirstToken().Parent is MemberBindingExpressionSyntax or BracketedArgumentListSyntax;
}
