using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Benchmarks.Coverage;

/// <summary>지나가지 않은 코드가 하는 일. 구문만 보고 가른다.</summary>
internal enum GapKind
{
    /// <summary>catch 절 안.</summary>
    Handles,

    /// <summary>catch 절 밖의 throw.</summary>
    Throws,

    /// <summary>나머지.</summary>
    Other,
}

/// <summary>한 멤버 안에서 이어진, 지나가지 않은 줄. 사이에 셀 수 없는 줄(빈 줄, 주석)이 있어도 이어진 것으로 본다. Lines는 셀 수 있는 줄의 수다.</summary>
internal sealed record Gap(string Path, string Member, GapKind Kind, int From, int To, int Lines)
{
    public string Range => From == To ? $"{From}" : $"{From}–{To}";

    public static IReadOnlyList<Gap> Of(SourceFile file, string source)
    {
        var text = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview));
        var (root, lines) = (text.GetRoot(), text.GetText().Lines);
        List<Gap> gaps = [];
        var open = false;
        foreach (var line in file.Lines)
        {
            if (line.Hit)
            {
                open = false;
                continue;
            }

            var span = lines[line.Number - 1];
            var node = root.FindToken(span.Start + (span.ToString().Length - span.ToString().TrimStart().Length)).Parent!;
            var (member, kind) = (MemberOf(node), KindOf(node));
            // catch 뒤에 남는 닫는 괄호는 따로 테스트할 코드가 아니다. 앞의 줄에 붙인다.
            if (open && gaps[^1].Member == member && (gaps[^1].Kind == kind || span.ToString().Trim() == "}")) gaps[^1] = gaps[^1] with { To = line.Number, Lines = gaps[^1].Lines + 1 };
            else gaps.Add(new(file.Path, member, kind, line.Number, line.Number, 1));
            open = true;
        }

        return gaps;
    }

    static GapKind KindOf(SyntaxNode node)
    {
        var inside = node.AncestorsAndSelf().TakeWhile(n => n is not MemberDeclarationSyntax).ToList();
        if (inside.Any(n => n is CatchClauseSyntax)) return GapKind.Handles;
        return inside.Any(n => n is ThrowStatementSyntax or ThrowExpressionSyntax) ? GapKind.Throws : GapKind.Other;
    }

    /// <summary>형식과 멤버의 이름. 로컬 함수와 람다는 그것을 담은 멤버로 본다.</summary>
    static string MemberOf(SyntaxNode node)
    {
        var type = node.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text;
        var name = node.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault() switch
        {
            MethodDeclarationSyntax method => method.Identifier.Text,
            ConstructorDeclarationSyntax => "constructor",
            PropertyDeclarationSyntax property => property.Identifier.Text,
            FieldDeclarationSyntax field => field.Declaration.Variables[0].Identifier.Text,
            OperatorDeclarationSyntax @operator => "operator " + @operator.OperatorToken.Text,
            _ => null,
        };
        return name is null ? type ?? "" : type is null ? name : $"{type}.{name}";
    }
}
