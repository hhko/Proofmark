using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Generators;

/// <summary>
/// property의 코드 해시(`ADR 0023`, 결과 파일과 red 기록의 codeHash, Q411). red 기록은 이 값에 묶이므로 property의 뜻이 바뀌면 바뀌고, 뜻이 같은 고침에는 그대로다.
/// 덮는 코드는 Prop.Check 호출을 담은 [Proposition] 메서드의 본문(블록이나 =&gt; 식, 부분 메서드는 호출이 있는 구현 쪽)과, 그 본문이 테스트
/// 컴파일 안에서 닿는 코드 전부다(Q406). 닿는 코드는 이름이 가리키는 메서드(넘긴 메서드 그룹, 도우미, 확장 메서드, 로컬 함수), 생성자, 연산자,
/// 속성과 인덱서(접근자와 초기화 식), 이벤트, 필드(형식과 초기화 식, 상수 포함)이고, 그 선언 안에서 다시 닿는 코드를 재귀로 따라간다. 한 기호는
/// 한 번만 덮으므로 재귀와 순환에서도 끝난다. 다른 어셈블리의 코드(제품 코드, 라이브러리)는 구현이므로 들지 않는다. 형식 이름만으로는 그
/// 형식을 덮지 않으므로, 본문이 닿지 않는 이웃 멤버의 고침은 해시를 바꾸지 않는다.
/// 다른 소스 생성기가 쓴 코드는 보이지 않으므로 들지 않는다(#205). 그 이름을 함께 모아 알린다(<see cref="GeneratedMembers"/>). 사용자가 그 생성기에 준 것은 든다: 부분 멤버의
/// 선언과 특성(정규식의 패턴 등), 생성된 코드가 들어가는 사용자 형식에 붙인 특성(JsonSourceGenerationOptions 등).
/// 덮는 선언마다 토큰 텍스트만 쓴다. 공백, 주석, 전처리 지시문(#region), 비활성 코드는 트리비아라 들지 않고, 리터럴은 그대로 든다. 토큰 안의
/// CRLF는 LF로 바꾼다. 파일 경로, 위치, 빌드하는 머신의 문화권은 들지 않는다. 순서는 본문에서 처음 닿은 순서다.
/// 값은 선언마다 표지와, 토큰마다 "글자 수:텍스트"를 이어 붙인 UTF-8의 SHA-256, 소문자 16진수다.
/// 해시가 토큰으로 정해지므로 뜻이 같은 다시 쓰기도 기록을 무효로 만들 수 있다(Q407).
/// </summary>
internal static class CodeHashes
{
    /// <summary>선언 하나의 시작 표지. 토큰은 "글자 수:텍스트"로 적으므로 토큰과 섞이지 않는다.</summary>
    const string DeclarationMark = "#";

    /// <summary>
    /// 호출을 담은 메서드 선언의 코드 해시와, 그 코드가 닿는 생성된 코드의 이름(서수 순). 메서드 선언 안이 아니면(필드, 접근자 등) 해시가 null이다.
    /// </summary>
    public static (string? Hash, IReadOnlyCollection<string> Generated) Of(SyntaxNode call, Compilation compilation, CancellationToken cancellationToken)
    {
        SortedSet<string> generated = [with(StringComparer.Ordinal)];
        var declaration = call.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        SyntaxNode? body = (SyntaxNode?)declaration?.Body ?? declaration?.ExpressionBody;
        if (declaration is null || body is null || !compilation.ContainsSyntaxTree(declaration.SyntaxTree)) return (null, generated);

        Dictionary<SyntaxTree, SemanticModel> models = [];
        SemanticModel ModelOf(SyntaxTree tree)
        {
            if (!models.TryGetValue(tree, out var model)) models[tree] = model = compilation.GetSemanticModel(tree);
            return model;
        }

        HashSet<ISymbol> visited = [with(SymbolEqualityComparer.Default)];
        if (ModelOf(declaration.SyntaxTree).GetDeclaredSymbol(declaration, cancellationToken) is { } root)
        {
            visited.Add(root);
            if (root is IMethodSymbol method)
            {
                if (method.PartialDefinitionPart is { } definition) visited.Add(definition);
                if (method.PartialImplementationPart is { } implementation) visited.Add(implementation);
            }
        }

        var text = new StringBuilder();
        var pending = new Queue<SyntaxNode>();
        pending.Enqueue(body);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = pending.Dequeue();
            text.Append(DeclarationMark);
            foreach (var token in node.DescendantTokens())
            {
                var value = token.Text.Replace("\r\n", "\n");
                text.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value);
            }

            var model = ModelOf(node.SyntaxTree);
            foreach (var reference in node.DescendantNodesAndSelf())
            {
                if (reference is not (SimpleNameSyntax or BaseObjectCreationExpressionSyntax or BinaryExpressionSyntax or PrefixUnaryExpressionSyntax
                    or PostfixUnaryExpressionSyntax or ElementAccessExpressionSyntax or AssignmentExpressionSyntax or ConstructorInitializerSyntax)) continue;
                var info = model.GetSymbolInfo(reference, cancellationToken);
                if (GeneratedMembers.Of(reference, info, model, cancellationToken) is var (name, extended))
                {
                    generated.Add(name);
                    if (extended is not null && visited.Add(extended))
                        foreach (var attributes in AttributesOf(extended, cancellationToken)) pending.Enqueue(attributes);
                }

                // 후보가 여럿인 이름은 다른 생성기의 코드가 정하므로 모두 덮는다. 형식을 모르는 값에 쓴 이름은 어느 선언인지 모르므로 이 파일에서 보이는, 이름이 같은 멤버를
                // 모두 덮는다.
                IEnumerable<ISymbol> symbols = info.Symbol is { } symbol ? [symbol]
                    : InStableOrder(reference is SimpleNameSyntax used && GeneratedMembers.IsOnUnknownType(used, info, model, cancellationToken)
                        ? compilation.GetSymbolsWithName(used.Identifier.ValueText, SymbolFilter.Member, cancellationToken).Where(m => IsVisibleIn(node.SyntaxTree, m))
                        : info.CandidateSymbols);
                foreach (var found in symbols)
                    foreach (var target in Targets(found))
                    {
                        if (!SymbolEqualityComparer.Default.Equals(target.ContainingAssembly, compilation.Assembly) || !visited.Add(target)) continue;
                        foreach (var syntax in target.DeclaringSyntaxReferences.Select(r => r.GetSyntax(cancellationToken)))
                            if (compilation.ContainsSyntaxTree(syntax.SyntaxTree)) pending.Enqueue(Declaration(syntax));
                    }
            }
        }

        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()));
        var hex = new StringBuilder(hash.Length * 2);
        foreach (var b in hash) hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        return (hex.ToString(), generated);
    }

    /// <summary>다른 파일의 파일 전용 형식에 든 멤버가 아니다.</summary>
    static bool IsVisibleIn(SyntaxTree tree, ISymbol member) =>
        PropositionGenerator.FileLocalType(member) is not { } type || type.DeclaringSyntaxReferences.Any(r => r.SyntaxTree == tree);

    /// <summary>파일을 컴파일러에 넘기는 순서는 운영체제에 따라 다를 수 있다. 해시가 그 순서를 따르지 않게 기호의 이름으로 세운다.</summary>
    static IEnumerable<ISymbol> InStableOrder(IEnumerable<ISymbol> symbols) =>
        symbols.OrderBy(s => ((s as IMethodSymbol)?.ReducedFrom ?? s).GetDocumentationCommentId() ?? s.ToDisplayString(), StringComparer.Ordinal);

    /// <summary>형식의 모든 선언에 붙인 특성, 글의 서수 순.</summary>
    static IEnumerable<SyntaxNode> AttributesOf(INamedTypeSymbol type, CancellationToken cancellationToken) => type.DeclaringSyntaxReferences
        .Select(r => r.GetSyntax(cancellationToken)).OfType<MemberDeclarationSyntax>().SelectMany(d => d.AttributeLists)
        .OrderBy(l => string.Join(" ", l.DescendantTokens().Select(t => t.Text)), StringComparer.Ordinal);

    /// <summary>
    /// 이름이 가리키는 기호에서 덮을 선언의 기호. 람다, 지역 변수, 매개변수, 형식, 네임스페이스는 이미 덮은 선언 안에 있거나 덮지 않는다.
    /// 제네릭은 원래 정의로, 확장 메서드는 줄이기 전으로, 부분 멤버는 두 쪽 모두로 모은다.
    /// </summary>
    static IEnumerable<ISymbol> Targets(ISymbol symbol)
    {
        switch (symbol)
        {
            case IMethodSymbol { MethodKind: MethodKind.AnonymousFunction }:
                yield break;
            case IMethodSymbol method:
                var original = (method.ReducedFrom ?? method).OriginalDefinition;
                if (original.AssociatedSymbol is { } owner)
                {
                    yield return owner.OriginalDefinition;
                    yield break;
                }

                yield return original;
                if (original.PartialDefinitionPart is { } definition) yield return definition;
                if (original.PartialImplementationPart is { } implementation) yield return implementation;
                break;
            case IPropertySymbol property:
                yield return property.OriginalDefinition;
                if (property.PartialDefinitionPart is { } propertyDefinition) yield return propertyDefinition;
                if (property.PartialImplementationPart is { } propertyImplementation) yield return propertyImplementation;
                break;
            case IFieldSymbol { AssociatedSymbol: { } backed }:
                yield return backed.OriginalDefinition;
                break;
            case IFieldSymbol or IEventSymbol:
                yield return symbol.OriginalDefinition;
                break;
        }
    }

    /// <summary>덮을 구문. 필드의 선언자(이름과 초기화 식)는 그 형식이 함께 들도록 필드 선언 전체로 넓힌다.</summary>
    static SyntaxNode Declaration(SyntaxNode syntax) =>
        syntax is VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Parent: BaseFieldDeclarationSyntax field } } ? field : syntax;
}
