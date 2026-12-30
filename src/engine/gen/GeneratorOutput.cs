using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Generators;

/// <summary>
/// 완성된 코드에 든 Proofmark 생성기의 출력. 생성기와 분석기가 서로 넘길 수 있는 것은 생성된 코드뿐이다(#205). 분석기는 무엇을 등록하고 가로챘는지를 그 코드에서 읽고,
/// 등록하지 못한 까닭과 생성기가 이미 오류를 냈는지는 맨 위의 주석에서 읽는다.
/// 파일은 이름으로 찾는다. 이름은 사용자도 정할 수 있지만(Q394), 엔진을 쓰는 컴파일에는 생성기의 파일이 늘 있으므로 같은 이름의 파일을 더하면 둘이 된다. 그러면 어느 것이
/// 생성기의 것인지 알 수 없으므로 어느 쪽의 주석도 믿지 않고(<see cref="Reported"/>), 어느 쪽도 생성기가 썼다고 보지 않는다(<see cref="Wrote"/>). 더하면 더 엄격해질 뿐이다.
/// </summary>
internal sealed class GeneratorOutput
{
    /// <summary>생성기가 더하는 파일의 이름.</summary>
    public const string HintName = "Proofmark.Propositions.g.cs";

    const string ReportedNote = "// Proofmark reported errors in this project.";
    const string UnregisteredNote = "// Not registered: ";
    const string Separator = " | ";

    readonly List<SyntaxTree> files = [];
    readonly Dictionary<string, string> unresolved = [with(StringComparer.Ordinal)];
    readonly Dictionary<string, Requirements> registered = [with(StringComparer.Ordinal)];
    readonly Dictionary<(int Version, string Data), string> intercepted = [];

    /// <summary>생성기의 출력이 있는가. 없으면 생성기가 끝나지 못했다(CS8785).</summary>
    public bool Exists => files.Count > 0;

    /// <summary>생성기가 이 컴파일에 규칙의 오류를 냈는가. 컴파일러는 그 오류에서 멈추므로 분석기까지 오지 않지만, 편집기는 둘을 함께 돌린다.</summary>
    public bool Reported { get; private set; }

    /// <summary>생성기가 쓴 트리인가.</summary>
    public bool Wrote(SyntaxTree tree) => files.Count == 1 && files[0] == tree;

    /// <summary>생성기가 풀지 못해 property를 등록하지 못한 부분(<see cref="Parts"/>), 그런 기록이 없으면 null.</summary>
    public string? UnresolvedPart(string key) => unresolved.TryGetValue(key, out var part) ? part : null;

    /// <summary>property의 등록에서 빠지거나 다른 부분(<see cref="Parts"/>). 같은 ID와 요구사항으로 등록되고 그 호출이 같은 ID로 가로채졌으면 null이다.</summary>
    public string? MissingPart(PropositionModel property, CallModel call)
    {
        if (UnresolvedPart(property.Key) is { } part) return part;
        if (!registered.TryGetValue(property.Id!, out var requirements)) return Parts.Attribute;
        if (!requirements.Equals(property.Covers)) return Parts.Requirement;
        if (call.Data is null || !intercepted.TryGetValue((call.Version, call.Data), out var id)) return Parts.Call;
        return id == property.Id ? null : Parts.Id;
    }

    /// <summary>생성된 파일의 맨 위에 적을 주석.</summary>
    public static string Notes(bool reported, IReadOnlyDictionary<string, string> unresolved)
    {
        var notes = new StringBuilder();
        if (reported) notes.AppendLine(ReportedNote);
        foreach (var property in unresolved.OrderBy(u => u.Key, StringComparer.Ordinal)) notes.Append(UnregisteredNote).Append(property.Key).Append(Separator).AppendLine(property.Value);
        return notes.ToString();
    }

    public static GeneratorOutput Of(Compilation compilation, CancellationToken cancellationToken)
    {
        var output = new GeneratorOutput();
        output.files.AddRange(compilation.SyntaxTrees.Where(t => Path.GetFileName(t.FilePath) == HintName));
        foreach (var file in output.files) output.Read(file.GetRoot(cancellationToken));
        output.Reported &= output.files.Count == 1;
        return output;
    }

    void Read(SyntaxNode root)
    {
        foreach (var note in root.GetLeadingTrivia().Where(t => t.IsKind(SyntaxKind.SingleLineCommentTrivia)).Select(t => t.ToString()))
        {
            if (note == ReportedNote) Reported = true;
            if (!note.StartsWith(UnregisteredNote, StringComparison.Ordinal)) continue;
            var parts = note.Substring(UnregisteredNote.Length).Split([Separator], StringSplitOptions.None);
            if (parts.Length == 2) unresolved[parts[0]] = parts[1];
        }

        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            foreach (var call in method.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(c => PropositionGenerator.CalledName(c.Expression) == "Register"))
            {
                var arguments = call.ArgumentList.Arguments;
                if (arguments.Count < 2 || Text(arguments[1].Expression) is not { } id) continue;
                var requirements = arguments.Count > 3 && arguments[3].Expression is ArrayCreationExpressionSyntax { Initializer.Expressions: var items } ? items.Select(Text).OfType<string>() : [];
                registered[id] = new([.. requirements]);
            }

            if (method.ExpressionBody?.Expression is not InvocationExpressionSyntax { ArgumentList.Arguments: { Count: > 0 } passed } || Text(passed[0].Expression) is not { } interceptedId) continue;
            foreach (var location in method.AttributeLists.SelectMany(l => l.Attributes).Where(a => a.Name.ToString().EndsWith("InterceptsLocation", StringComparison.Ordinal)))
            {
                if (location.ArgumentList is { Arguments: { Count: 2 } at } && at[0].Expression is LiteralExpressionSyntax { Token.Value: int version } && Text(at[1].Expression) is { } data)
                    intercepted[(version, data)] = interceptedId;
            }
        }
    }

    static string? Text(ExpressionSyntax expression) => expression is LiteralExpressionSyntax { Token.Value: string text } ? text : null;
}
