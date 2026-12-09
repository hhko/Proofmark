using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Harness;

/// <summary>
/// 방법 비교(README의 설계 변경 3): 조건 E(예시 기반만), PBT(속성만, 요구사항 연결과 red 검사 없음),
/// P(Proofmark 방법 대용품: 요구사항 ID마다 속성, 테스트 이름에 ID, red 검사와 ID 추적 검사).
/// 그리고 명세 충분성(C3): 구현 실행의 테스트만 주석을 지워 새 세션에 주고 재구현하게 한 뒤 숨은 오라클로 판정한다(조건 이름 뒤에 -R).
/// </summary>
internal static partial class Method
{
    public static bool IsMethodCondition(string condition) => condition is "E" or "PBT" or "P";

    public static bool IsRespec(string condition) => condition.EndsWith("-R", StringComparison.Ordinal);

    [GeneratedRegex(@"^(Domain:|Examples:)")]
    private static partial Regex SectionStart();

    /// <summary>
    /// 요구사항 문장에 ID를 붙인다. `Domain:` 앞의 "- " 줄마다 [R1], [R2]… 규칙 줄이 없는 과제(덜 된 명세)는 첫 설명 문단에 [R1].
    /// 세 조건 모두 같은 글을 받는다(조건 사이의 차이는 지시문뿐).
    /// </summary>
    public static string TagRequirement(string text)
    {
        var lines = text.Split('\n');
        var n = 0;
        for (var i = 0; i < lines.Length && !SectionStart().IsMatch(lines[i]); i++)
            if (lines[i].StartsWith("- ", StringComparison.Ordinal)) lines[i] = $"- [R{++n}] " + lines[i][2..];
        if (n == 0)
        {
            var i = Array.FindIndex(lines, l => l.Length > 0 && !l.StartsWith('#') && !l.StartsWith("<!--", StringComparison.Ordinal));
            if (i >= 0) lines[i] = "[R1] " + lines[i];
        }
        return string.Join('\n', lines);
    }

    /// <summary>조건 E: 테스트 프로젝트에서 CsCheck를 뺀다.</summary>
    public static void RemoveCsCheck(string dir)
    {
        var csproj = Path.Combine(dir, "tests", "Kata.Tests", "Kata.Tests.csproj");
        var lines = File.ReadAllLines(csproj).Where(l => !l.Contains("CsCheck", StringComparison.Ordinal));
        File.WriteAllLines(csproj, lines);
    }

    /// <summary>주석(문서 주석 포함)을 지운다. 식별자와 문자열은 남긴다. 요구사항 원문을 베끼지 못하게 하려는 것이다.</summary>
    public static string StripComments(string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var comments = root.DescendantTrivia(descendIntoTrivia: true).Where(t =>
            t.IsKind(SyntaxKind.SingleLineCommentTrivia) || t.IsKind(SyntaxKind.MultiLineCommentTrivia)
            || t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) || t.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia));
        return root.ReplaceTrivia(comments, (_, _) => default).ToFullString();
    }

    /// <summary>
    /// 재구현 작업 폴더: 요구사항 문서 없이, 구현 실행이 남긴 테스트(주석 제거)와 처음 상태의 Solution.cs만 준다.
    /// </summary>
    public static Workspace CreateRespec(TaskSpec task, string fromDir, string condition, string name)
    {
        var dir = Path.Combine(Path.GetTempPath(), "rcv", name);
        Shell.TryDelete(dir);
        Shell.CopyTree(Path.Combine(Shell.Experiment, "template"), dir);
        File.WriteAllText(Path.Combine(dir, "INSTRUCTIONS.md"), Workspace.Instructions(condition));
        File.WriteAllText(Path.Combine(dir, "src", "Kata", "Solution.cs"), task.Start ?? task.Stub);
        var from = Path.Combine(fromDir, "tests", "Kata.Tests");
        foreach (var f in Directory.GetFiles(from, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(from, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")))
        {
            var target = Path.Combine(dir, "tests", "Kata.Tests", Path.GetRelativePath(from, f));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, StripComments(File.ReadAllText(f)));
        }
        return new(task, condition, dir);
    }
}
