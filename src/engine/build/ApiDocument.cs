using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.LlmsTxt;

/// <summary>컴파일 항목 하나: 경로와 내용.</summary>
sealed record SourceFile(string Path, string Text);

/// <summary>
/// 엔진 소스의 공개 API를 llms.txt로 옮긴다(Q429). 공개 형식마다 절 하나를 두고, 형식과 그 공개 멤버마다 소스에 쓴 그대로의
/// 선언 머리 한 줄과 요약 첫 문장 한 줄을 싣는다. EditorBrowsable(Never)로 숨긴 형식과 멤버는 뺀다(형식의 숨김은 멤버로 이어진다).
/// 구문만 읽으므로 컴파일하지 않는다. 출력은 OS와 관계없이 같은 바이트다(줄 끝 \n, 형식은 이름의 서수 순, 멤버는 선언 순).
/// </summary>
static partial class ApiDocument
{
    /// <summary>요약에서 XML 요소가 있던 자리. 요소 안의 마침표는 문장의 끝이 아니다.</summary>
    const char ElementMark = '\0';

    static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Preview);

    /// <summary>선언 머리에서 빼는 한정자. 구현의 세부이고 호출하는 쪽이 보는 API가 아니다.</summary>
    static readonly string[] ImplementationModifiers = ["partial", "async", "extern"];

    public static string Render(string description, IReadOnlyList<SourceFile> sources)
    {
        Dictionary<string, ApiType> types = [];
        foreach (var source in sources.OrderBy(s => s.Path.Replace('\\', '/'), StringComparer.Ordinal))
        {
            var root = CSharpSyntaxTree.ParseText(source.Text, ParseOptions, source.Path).GetRoot();
            foreach (var member in root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<MemberDeclarationSyntax>())
                AddType(types, member, NamespaceOf(member), hidden: false);
        }

        var text = new StringBuilder();
        text.Append("# Proofmark\n\n");
        text.Append("> ").Append(Collapse(description)).Append("\n\n");
        text.Append("Public API of the Proofmark package. Each public type and member is listed with its declaration as written in the source ");
        text.Append("and the first sentence of its summary. Entry points hidden from IntelliSense are left out.\n");
        foreach (var type in types.Values.OrderBy(t => t.Display, StringComparer.Ordinal).ThenBy(t => t.Key, StringComparer.Ordinal))
        {
            text.Append("\n## ").Append(type.Display).Append("\n\n");
            foreach (var entry in type.Entries)
            {
                text.Append("- `").Append(entry.Declaration).Append("`\n");
                if (entry.Summary is { Length: > 0 } summary) text.Append("  ").Append(summary).Append('\n');
            }
        }

        return text.ToString();
    }

    /// <summary>형식 하나와 그 공개 멤버, 중첩 형식. 부분 형식은 같은 키로 모은다.</summary>
    static void AddType(Dictionary<string, ApiType> types, MemberDeclarationSyntax declaration, string container, bool hidden)
    {
        if (declaration is not (BaseTypeDeclarationSyntax or DelegateDeclarationSyntax) || !IsPublic(declaration, inInterface: false)) return;
        hidden = hidden || IsHidden(declaration.AttributeLists);
        if (hidden) return;

        var (name, arity, typeParameters) = declaration switch
        {
            TypeDeclarationSyntax t => (t.Identifier.Text, t.Arity, t.TypeParameterList?.ToString() ?? string.Empty),
            DelegateDeclarationSyntax d => (d.Identifier.Text, d.Arity, d.TypeParameterList?.ToString() ?? string.Empty),
            EnumDeclarationSyntax e => (e.Identifier.Text, 0, string.Empty),
            _ => throw new InvalidOperationException("Unknown type declaration: " + declaration.Kind()),
        };
        var display = Join(container, name + Collapse(typeParameters));
        var key = Join(container, name) + "`" + arity;
        if (!types.TryGetValue(key, out var type))
        {
            type = new(key, display);
            types.Add(key, type);
            type.Entries.Add(new(TypeHead(declaration), FirstSentence(declaration)));
        }
        else if (type.Entries[0].Summary is null && FirstSentence(declaration) is { } summary)
        {
            type.Entries[0] = type.Entries[0] with { Summary = summary };
        }

        switch (declaration)
        {
            case EnumDeclarationSyntax enumeration:
                foreach (var member in enumeration.Members.Where(m => !IsHidden(m.AttributeLists)))
                    type.Entries.Add(new(Normalize(member.Identifier.Text + (member.EqualsValue is { } value ? " " + value : string.Empty)), FirstSentence(member)));
                break;
            case TypeDeclarationSyntax body:
                var inInterface = body is InterfaceDeclarationSyntax;
                foreach (var member in body.Members)
                {
                    if (member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
                    {
                        AddType(types, member, Join(container, name + Collapse(typeParameters)), hidden);
                        continue;
                    }

                    if (!IsPublic(member, inInterface) || IsHidden(member.AttributeLists)) continue;
                    foreach (var head in MemberHeads(member))
                        type.Entries.Add(new(head, FirstSentence(member)));
                }

                break;
        }
    }

    /// <summary>형식의 선언 머리: 한정자, 키워드, 이름, 형식 매개변수, 주 생성자, 기반 형식, 제약.</summary>
    static string TypeHead(MemberDeclarationSyntax declaration) => Normalize(declaration switch
    {
        TypeDeclarationSyntax t => string.Join(' ', [
            Modifiers(t.Modifiers),
            t is RecordDeclarationSyntax { ClassOrStructKeyword.Text: { Length: > 0 } kind } ? $"{t.Keyword.Text} {kind}" : t.Keyword.Text,
            $"{t.Identifier.Text}{t.TypeParameterList}{t.ParameterList}",
            t.BaseList?.ToString() ?? string.Empty,
            t.ConstraintClauses.ToString()]),
        EnumDeclarationSyntax e => string.Join(' ', [Modifiers(e.Modifiers), "enum", e.Identifier.Text, e.BaseList?.ToString() ?? string.Empty]),
        DelegateDeclarationSyntax d => string.Join(' ', [
            Modifiers(d.Modifiers), "delegate", d.ReturnType.ToString(), $"{d.Identifier.Text}{d.TypeParameterList}{d.ParameterList}", d.ConstraintClauses.ToString()]),
        _ => throw new InvalidOperationException("Unknown type declaration: " + declaration.Kind()),
    });

    /// <summary>멤버의 선언 머리. 필드는 변수마다 한 줄이고, 상수는 값을 싣는다. 본문과 초기값은 싣지 않는다.</summary>
    static IEnumerable<string> MemberHeads(MemberDeclarationSyntax member)
    {
        var modifiers = Modifiers(member.Modifiers);
        switch (member)
        {
            case MethodDeclarationSyntax m:
                yield return Normalize($"{modifiers} {m.ReturnType} {m.Identifier.Text}{m.TypeParameterList}{m.ParameterList} {m.ConstraintClauses}");
                break;
            case ConstructorDeclarationSyntax c:
                yield return Normalize($"{modifiers} {c.Identifier.Text}{c.ParameterList}");
                break;
            case PropertyDeclarationSyntax p:
                yield return Normalize($"{modifiers} {p.Type} {p.Identifier.Text} {Accessors(p.AccessorList)}");
                break;
            case IndexerDeclarationSyntax i:
                yield return Normalize($"{modifiers} {i.Type} this{i.ParameterList} {Accessors(i.AccessorList)}");
                break;
            case FieldDeclarationSyntax f:
                var constant = f.Modifiers.Any(SyntaxKind.ConstKeyword);
                foreach (var variable in f.Declaration.Variables)
                    yield return Normalize($"{modifiers} {f.Declaration.Type} {variable.Identifier.Text}{(constant && variable.Initializer is { } value ? " " + value : string.Empty)}");
                break;
            case EventFieldDeclarationSyntax e:
                foreach (var variable in e.Declaration.Variables)
                    yield return Normalize($"{modifiers} event {e.Declaration.Type} {variable.Identifier.Text}");
                break;
            case EventDeclarationSyntax e:
                yield return Normalize($"{modifiers} event {e.Type} {e.Identifier.Text}");
                break;
            case OperatorDeclarationSyntax o:
                yield return Normalize($"{modifiers} {o.ReturnType} operator {o.OperatorToken.Text}{o.ParameterList}");
                break;
            case ConversionOperatorDeclarationSyntax o:
                yield return Normalize($"{modifiers} {o.ImplicitOrExplicitKeyword.Text} operator {o.Type}{o.ParameterList}");
                break;
            default:
                throw new InvalidDataException($"llms.txt does not know how to list the public member kind {member.Kind()} at {member.GetLocation().GetLineSpan()}.");
        }
    }

    /// <summary>바깥에서 보이는 접근자만: { get; init; }. 식 본문 속성은 { get; }이다.</summary>
    static string Accessors(AccessorListSyntax? list) =>
        list is null
            ? "{ get; }"
            : "{ " + string.Concat(list.Accessors
                .Where(a => !a.Modifiers.Any(m => m.IsKind(SyntaxKind.PrivateKeyword) || m.IsKind(SyntaxKind.InternalKeyword)))
                .Select(a => string.Join(' ', [.. a.Modifiers.Select(m => m.Text), a.Keyword.Text]) + "; ")) + "}";

    static string Modifiers(SyntaxTokenList modifiers) =>
        string.Join(' ', modifiers.Select(m => m.Text).Where(m => !ImplementationModifiers.Contains(m)));

    /// <summary>
    /// 소스에 public으로 쓴 선언. 인터페이스 멤버는 접근 한정자가 없어도 public이다. 테스트와 생성된 코드가 아닌 사용자가 부르는
    /// 범위만 싣는다.
    /// </summary>
    static bool IsPublic(MemberDeclarationSyntax member, bool inInterface) =>
        member.Modifiers.Any(SyntaxKind.PublicKeyword)
        || (inInterface && !member.Modifiers.Any(m => m.IsKind(SyntaxKind.PrivateKeyword) || m.IsKind(SyntaxKind.ProtectedKeyword) || m.IsKind(SyntaxKind.InternalKeyword)));

    /// <summary>[EditorBrowsable(EditorBrowsableState.Never)]: 생성된 코드만 부르는 진입점.</summary>
    static bool IsHidden(SyntaxList<AttributeListSyntax> lists) =>
        lists.SelectMany(l => l.Attributes).Any(a =>
            (a.Name.ToString().EndsWith("EditorBrowsable", StringComparison.Ordinal) || a.Name.ToString().EndsWith("EditorBrowsableAttribute", StringComparison.Ordinal))
            && a.ArgumentList is { } arguments
            && arguments.Arguments.Any(x => x.ToString().Contains("Never", StringComparison.Ordinal)));

    static string NamespaceOf(SyntaxNode node) =>
        string.Join('.', node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString()));

    static string Join(string container, string name) => container.Length == 0 ? name : container + "." + name;

    /// <summary>
    /// 요약의 첫 문장: 공백이나 요소 앞, 또는 끝에 오는 첫 마침표까지. 요소는 글로 옮기고(cref와 c는 코드 표기), 요소 안의 마침표는
    /// 문장을 끝내지 않는다. 요약이 없으면 null.
    /// </summary>
    static string? FirstSentence(SyntaxNode declaration)
    {
        var summary = declaration.GetLeadingTrivia()
            .Select(t => t.GetStructure())
            .OfType<DocumentationCommentTriviaSyntax>()
            .FirstOrDefault()?
            .Content.OfType<XmlElementSyntax>()
            .FirstOrDefault(e => e.StartTag.Name.ToString() == "summary");
        if (summary is null) return null;

        var marked = new StringBuilder();
        List<string> elements = [];
        foreach (var node in summary.Content)
        {
            if (node is XmlTextSyntax plain)
            {
                AppendText(marked, plain);
            }
            else
            {
                marked.Append(ElementMark);
                elements.Add(Element(node));
            }
        }

        var end = marked.Length;
        for (var i = 0; i < marked.Length; i++)
        {
            if (marked[i] == '.' && (i + 1 == marked.Length || char.IsWhiteSpace(marked[i + 1]) || marked[i + 1] == ElementMark))
            {
                end = i + 1;
                break;
            }
        }

        var sentence = new StringBuilder();
        var next = 0;
        foreach (var c in marked.ToString(0, end))
            sentence.Append(c == ElementMark ? elements[next++] : c.ToString());
        return Collapse(sentence.ToString());
    }

    static void AppendText(StringBuilder text, XmlTextSyntax plain)
    {
        foreach (var token in plain.TextTokens)
            text.Append(token.IsKind(SyntaxKind.XmlTextLiteralNewLineToken) ? " " : token.ValueText);
    }

    /// <summary>요약 안의 XML 요소 하나를 글로: cref와 langword, 매개변수 이름, c는 코드 표기, 나머지는 안의 글.</summary>
    static string Element(XmlNodeSyntax node)
    {
        switch (node)
        {
            case XmlEmptyElementSyntax empty:
                foreach (var attribute in empty.Attributes)
                {
                    switch (attribute)
                    {
                        case XmlCrefAttributeSyntax cref:
                            return Code(cref.Cref.ToString().Replace('{', '<').Replace('}', '>'));
                        case XmlNameAttributeSyntax name:
                            return Code(name.Identifier.ToString());
                        case XmlTextAttributeSyntax { Name.LocalName.Text: "langword" } langword:
                            return Code(string.Concat(langword.TextTokens.Select(t => t.ValueText)));
                    }
                }

                return string.Empty;
            case XmlElementSyntax element:
                var inner = new StringBuilder();
                foreach (var child in element.Content)
                {
                    if (child is XmlTextSyntax plain)
                        AppendText(inner, plain);
                    else
                        inner.Append(Element(child));
                }

                var text = Collapse(inner.ToString());
                return element.StartTag.Name.ToString() is "c" or "code" ? Code(text) : text;
            case XmlCDataSectionSyntax data:
                return string.Concat(data.TextTokens.Select(t => t.ValueText));
            default:
                return string.Empty;
        }
    }

    static string Code(string text) => text.Length == 0 ? text : "`" + text + "`";

    static string Collapse(string text) => Whitespace().Replace(text, " ").Trim();

    /// <summary>공백을 하나로 줄이고 괄호 안쪽 공백을 뗀다. 여러 줄에 쓴 매개변수 목록도 한 줄이 된다.</summary>
    static string Normalize(string text) =>
        Collapse(text).Replace("( ", "(", StringComparison.Ordinal).Replace(" )", ")", StringComparison.Ordinal);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    sealed record Entry(string Declaration, string? Summary);

    sealed record ApiType(string Key, string Display)
    {
        public List<Entry> Entries { get; } = [];
    }
}
