using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Harness;

/// <summary>
/// 과제 하나와 그 숨은 판정 장비. 에이전트에게 보이는 것은 REQUIREMENT.md와 Solution.stub.cs뿐이고,
/// judge/(참조 구현, 오라클)와 fakes/(LLM 없는 시험 실행용)는 작업 폴더에 복사하지 않는다.
/// </summary>
internal sealed record TaskSpec(string Slug)
{
    public string Dir => Path.Combine(Shell.Experiment, "tasks", Slug);
    public string Requirement => File.ReadAllText(Path.Combine(Dir, "REQUIREMENT.md"));
    public string Stub => File.ReadAllText(Path.Combine(Dir, "Solution.stub.cs"));
    public string Reference => File.ReadAllText(Path.Combine(Dir, "judge", "Reference.cs"));
    public string Oracle => File.ReadAllText(Path.Combine(Dir, "judge", "Oracle.cs"));
    public string ExampleTests => File.ReadAllText(Path.Combine(Dir, "fakes", "ExampleTests.cs"));

    /// <summary>난이도(L1~L3). task.json의 측정값에서 정한 값이다(README의 난이도 정의). 에이전트에게는 보이지 않는다.</summary>
    public string Level
    {
        get
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Dir, "task.json")));
            return doc.RootElement.GetProperty("level").GetString()!;
        }
    }

    /// <summary>과제 해시: 에이전트가 보는 것과 판정 장비 전부. 실행 기록에 남겨 사후 변경을 드러낸다.</summary>
    public string Hash => Shell.Sha256(Requirement + Stub + Reference + Oracle);

    public static List<TaskSpec> All() =>
        [.. Directory.GetDirectories(Path.Combine(Shell.Experiment, "tasks")).Select(d => new TaskSpec(Path.GetFileName(d))).OrderBy(t => t.Slug, StringComparer.Ordinal)];

    public static List<TaskSpec> Select(string? only) =>
        only is null ? All() : [.. All().Where(t => only.Split(',').Contains(t.Slug))];
}

/// <summary>
/// 숨은 변이: 참조 구현의 한 자리(연산자, 정수 리터럴, 참·거짓, 조건 부정, 문장 삭제, 열거형 멤버, 비교·변환 메서드 이름)를 바꾼 버전. 어떤 자리를 바꿀지는 seed로 정한다.
/// 판정에서는 오라클이 잡는 변이만 센다(같은 뜻의 변이를 거르기 위해).
/// </summary>
internal static class Mutants
{
    static readonly Dictionary<string, string> Swap = new()
    {
        ["<"] = "<=", ["<="] = "<", [">"] = ">=", [">="] = ">", ["=="] = "!=", ["!="] = "==",
        ["+"] = "-", ["-"] = "+", ["*"] = "/", ["&&"] = "||", ["||"] = "&&",
    };

    public sealed record Mutant(string Id, string Source);

    static readonly Dictionary<string, string> Rename = new()
    {
        ["OrdinalIgnoreCase"] = "Ordinal", ["Ordinal"] = "OrdinalIgnoreCase", ["ToLowerInvariant"] = "ToUpperInvariant",
        ["Max"] = "Min", ["Min"] = "Max", ["Trim"] = "TrimStart", ["AwayFromZero"] = "ToEven",
        ["OrderBy"] = "OrderByDescending", ["ThenBy"] = "ThenByDescending",
    };

    public static List<Mutant> Make(string source, string seed, int count)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        List<(TextSpan Span, string Text, string Label)> sites = [];
        foreach (var token in root.DescendantTokens())
        {
            if (token.Parent is BinaryExpressionSyntax or RelationalPatternSyntax && Swap.TryGetValue(token.Text, out var to))
                sites.Add((token.Span, to, $"{token.Text}->{to}"));
            else if (token.IsKind(SyntaxKind.NumericLiteralToken) && token.Value is int n)
                sites.Add((token.Span, (n + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), $"{n}->{n + 1}"));
            else if (token.IsKind(SyntaxKind.TrueKeyword) || token.IsKind(SyntaxKind.FalseKeyword))
                sites.Add((token.Span, token.IsKind(SyntaxKind.TrueKeyword) ? "false" : "true", "bool flip"));
            else if (token.IsKind(SyntaxKind.IdentifierToken) && token.Parent is IdentifierNameSyntax { Parent: MemberAccessExpressionSyntax } && Rename.TryGetValue(token.Text, out var renamed))
                sites.Add((token.Span, renamed, $"{token.Text}->{renamed}"));
        }
        var enums = root.DescendantNodes().OfType<EnumDeclarationSyntax>()
            .ToDictionary(e => e.Identifier.Text, e => e.Members.Select(m => m.Identifier.Text).ToList());
        foreach (var node in root.DescendantNodes())
        {
            switch (node)
            {
                case IfStatementSyntax i:
                    sites.Add((i.Condition.Span, "!(" + i.Condition + ")", "negate if"));
                    break;
                case ExpressionStatementSyntax or ContinueStatementSyntax:
                    sites.Add((node.Span, "{ }", "delete statement"));
                    break;
                case MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax type, Name: var name }
                    when enums.TryGetValue(type.Identifier.Text, out var members) && members.IndexOf(name.Identifier.Text) is var k and >= 0 && node.Parent is not MemberAccessExpressionSyntax:
                    var next = members[(k + 1) % members.Count];
                    sites.Add((name.Span, next, $"{name.Identifier.Text}->{next}"));
                    break;
            }
        }
        var random = new Random(Shell.IntSeed(seed, "mutants"));
        return [.. sites.OrderBy(_ => random.Next()).Take(count).Select(s =>
        {
            var line = root.SyntaxTree.GetLineSpan(s.Span).StartLinePosition.Line + 1;
            return new Mutant($"L{line}:{s.Label}", source[..s.Span.Start] + s.Text + source[s.Span.End..]);
        })];
    }
}
