using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Tests;

/// <summary>
/// 패키지와 함께 내는 API 요약 llms.txt(`crit:pkg.llms-txt`). 공개 API의 시그니처와 요약 첫 문장을 싣고, 숨긴 진입점
/// (EditorBrowsable(Never))은 뺀다(Q429). 커밋한 llms.txt가 공개 API와 어긋나면 엔진 빌드가 오류로 멈추고, 그 메시지가
/// 다시 생성하는 명령을 알려 준다(Q430).
/// 공개 API의 기준은 엔진 소스를 Roslyn으로 읽어 테스트가 따로 만든다. 생성기 구현을 부르지 않는다.
/// 어긋남 검사는 엔진 프로젝트를 임시 폴더(--artifacts-path)에 빌드하고, MSBuild의 CustomBeforeMicrosoftCommonTargets로
/// 컴파일 항목만 바꿔 저장소 파일을 건드리지 않는다. 세 빌드가 그 폴더를 함께 쓰므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class LlmsTxtTests
{
    const string EngineProject = "src/engine/src/Proofmark.csproj";

    /// <summary>XML 요소(see, paramref, c 등) 자리. 요소를 어떤 글자로 옮기는지는 생성기가 정하므로, 그 사이의 글만 비교한다.</summary>
    const char ElementMark = '\u0001';

    /// <summary>라틴 문자 블록(기본, 보충, 확장 A와 B) 밖의 글자. naïve 같은 영어 낱말은 걸리지 않는다.</summary>
    static readonly Regex NonLatinLetter = new(@"[\p{L}-[\u0000-\u024F]]");

    static readonly string EngineSource = Path.Combine(PackageTests.RepositoryRoot(), "src", "engine", "src");

    static readonly string LlmsTxt = Path.Combine(EngineSource, "llms.txt");

    static DirectoryInfo? work;

    [ClassInitialize]
    public static void CreateWork(TestContext _) => work = Directory.CreateTempSubdirectory("proofmark-llms-");

    [ClassCleanup]
    public static void DeleteWork()
    {
        try
        {
            work?.Delete(recursive: true);
        }
        catch (IOException)
        {
            // 임시 폴더다. 지우지 못해도 결과에 영향이 없다.
        }
    }

    /// <summary>Q429: 숨기지 않은 공개 형식과 멤버마다 시그니처가 한 줄에 있고, 요약이 있으면 그 첫 문장이 같은 줄이나 다음 줄에 있다.</summary>
    [TestMethod]
    public void Committed_llms_txt_lists_every_public_member_with_its_signature_and_first_summary_sentence()
    {
        Assert.IsTrue(File.Exists(LlmsTxt), $"{LlmsTxt} does not exist. It must be committed next to {EngineProject}.");
        var lines = File.ReadAllLines(LlmsTxt).Select(Normalize).ToArray();
        var visible = PublicApi().Where(e => !e.Hidden).ToList();
        Assert.IsGreaterThan(10, visible.Count, "The public API scan found too few entries; the scan itself is broken.");

        List<string> problems = [];
        foreach (var entry in visible)
        {
            var pattern = SignaturePattern(entry.Signature);
            var at = Enumerable.Range(0, lines.Length).Where(i => pattern.IsMatch(lines[i])).ToList();
            if (at.Count == 0)
            {
                problems.Add($"missing signature: {entry.Signature}");
                continue;
            }

            if (entry.FirstSentence is null) continue;
            var fragments = Fragments(entry.FirstSentence);
            if (!at.Any(i => fragments.All(f => EntryText(lines, i).Contains(f, StringComparison.Ordinal))))
                problems.Add($"first summary sentence not on or right after the line of {entry.Signature}: {entry.FirstSentence.Replace(ElementMark, '…')}");
        }

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    /// <summary>Q429: 생성된 코드만 부르는 숨긴 진입점(EditorBrowsable(Never))은 형식 이름도 멤버 시그니처도 싣지 않는다.</summary>
    [TestMethod]
    public void Committed_llms_txt_leaves_out_hidden_entry_points()
    {
        Assert.IsTrue(File.Exists(LlmsTxt), $"{LlmsTxt} does not exist. It must be committed next to {EngineProject}.");
        var text = File.ReadAllText(LlmsTxt);
        var lines = text.Split('\n').Select(Normalize).ToArray();
        var hidden = PublicApi().Where(e => e.Hidden).ToList();
        Assert.Contains("PropertyEntry", hidden.Select(e => e.TypeName).ToList(), "The scan must see the hidden PropertyEntry; otherwise this test checks nothing.");

        List<string> problems = [];
        foreach (var entry in hidden)
        {
            var pattern = SignaturePattern(entry.Signature);
            if (lines.Any(pattern.IsMatch)) problems.Add($"hidden signature listed: {entry.Signature}");
        }

        foreach (var name in hidden.Where(e => e.IsType).Select(e => e.TypeName).Distinct())
            if (Regex.IsMatch(text, $@"\b{Regex.Escape(name)}\b")) problems.Add($"hidden type named: {name}");

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    /// <summary>
    /// Q458: 패키지에 싣는 요약은 영어다. 라틴 문자가 아닌 글자(한글, 한자, 가나, 키릴 등)가 든 요약 줄을 모두 알려 준다. 코드 표기 안의
    /// 글자도 본다. 라틴 문자로 쓴 다른 언어와 로마자로 적은 한국어, 틀린 영어는 잡지 못한다. 그것은 리뷰가 본다.
    /// llms.txt에 오지 않는 요약의 둘째 문장부터도 보지 않는다.
    /// </summary>
    [TestMethod]
    public void Committed_llms_txt_summaries_have_no_letters_outside_the_latin_script()
    {
        var lines = File.ReadAllLines(LlmsTxt);
        var summaries = Enumerable.Range(0, lines.Length).Where(i => lines[i].StartsWith("  ", StringComparison.Ordinal)).ToList();
        Assert.IsGreaterThan(10, summaries.Count, "The scan found too few summary lines; the scan itself is broken.");

        var problems = summaries.Where(i => NonLatinLetter.IsMatch(lines[i])).Select(i => $"llms.txt({i + 1}): {lines[i].Trim()}").ToList();

        Assert.IsEmpty(problems, "Summaries in llms.txt must be in English. Rewrite the XML summary in the source and regenerate the file:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    /// <summary>Q430: 공개 형식을 하나 더하고 llms.txt를 그대로 두면 엔진 빌드가 오류로 멈추고, 오류가 다시 생성하는 명령을 알려 준다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Build_fails_naming_the_regeneration_command_when_a_public_signature_is_missing()
    {
        var probe = WriteProbe("added", """
            namespace Proofmark;

            /// <summary>Drift probe for the llms.txt test.</summary>
            public static class LlmsDriftProbe
            {
                /// <summary>Returns zero.</summary>
                public static int Zero() => 0;
            }
            """);

        var (exitCode, log) = BuildEngine(Targets(include: [probe]));

        Assert.AreNotEqual(0, exitCode, "The build passed although llms.txt lacks the new public type LlmsDriftProbe." + Environment.NewLine + log);
        AssertDriftError(log);
    }

    /// <summary>Q429, Q430: 요약 첫 문장은 llms.txt의 내용이므로, 첫 문장만 바꿔도 어긋남이다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Build_fails_naming_the_regeneration_command_when_a_first_summary_sentence_changes()
    {
        var covers = CopyWithSummaryChange("first", summary => "Drift probe. " + summary);

        var (exitCode, log) = BuildEngine(Targets(include: [covers], remove: ["CoversAttribute.cs"]));

        Assert.AreNotEqual(0, exitCode, "The build passed although the first summary sentence of CoversAttribute.Requirement changed." + Environment.NewLine + log);
        AssertDriftError(log);
    }

    /// <summary>
    /// Q429: llms.txt는 숨긴 진입점과 요약의 둘째 문장부터를 싣지 않으므로, 그것만 바뀐 빌드는 어긋남이 아니다.
    /// 첫 두 테스트가 오류의 원인을 llms.txt로 좁히는 기준선이기도 하다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Build_passes_when_only_hidden_members_or_later_summary_sentences_change()
    {
        var hidden = WriteProbe("hidden", """
            using System.ComponentModel;

            namespace Proofmark;

            /// <summary>Hidden probe for the llms.txt test.</summary>
            [EditorBrowsable(EditorBrowsableState.Never)]
            public static class LlmsHiddenProbe
            {
                /// <summary>Returns zero.</summary>
                [EditorBrowsable(EditorBrowsableState.Never)]
                public static int Zero() => 0;
            }
            """);
        var covers = CopyWithSummaryChange("later", summary => summary + " Drift probe.");

        var (exitCode, log) = BuildEngine(Targets(include: [hidden, covers], remove: ["CoversAttribute.cs"]));

        Assert.AreEqual(0, exitCode, log);
    }

    /// <summary>오류 줄 하나가 llms.txt를 말하고, 다시 생성하는 dotnet 명령을 담는다.</summary>
    static void AssertDriftError(string log)
    {
        var errors = log.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Contains(": error ", StringComparison.Ordinal))
            .Select(ErrorMessage)
            .ToList();
        Assert.IsTrue(
            errors.Any(m => m.Contains("llms.txt", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(m, @"\bdotnet\s+\S")),
            "No build error names llms.txt together with the dotnet command that regenerates it. Errors:" + Environment.NewLine + string.Join(Environment.NewLine, errors));
    }

    /// <summary>MSBuild 오류 줄에서 앞의 위치("파일(줄,열): error 코드:")와 뒤의 프로젝트(" [경로]")를 뗀 메시지.</summary>
    static string ErrorMessage(string line)
    {
        var message = line[(line.IndexOf(": error ", StringComparison.Ordinal) + ": error ".Length)..];
        var project = message.LastIndexOf(" [", StringComparison.Ordinal);
        return project >= 0 && message.EndsWith(']') ? message[..project] : message;
    }

    /// <summary>엔진 프로젝트만 컴파일 항목을 바꾸는 targets. 전역 속성은 참조 프로젝트(생성기, 문법 분석기)에도 가므로 이름으로 거른다.</summary>
    static string Targets(string[] include, string[]? remove = null)
    {
        var items = new StringBuilder();
        foreach (var path in remove ?? []) items.AppendLine($"""    <Compile Remove="{path}" />""");
        foreach (var path in include) items.AppendLine($"""    <Compile Include="{path}" />""");
        var targets = Path.Combine(Work(), $"probe-{Guid.NewGuid():N}.targets");
        File.WriteAllText(targets, $"""
            <Project>
              <ItemGroup Condition="'$(MSBuildProjectName)' == 'Proofmark'">
            {items}  </ItemGroup>
            </Project>
            """);
        return targets;
    }

    static string WriteProbe(string name, string source)
    {
        var directory = Directory.CreateDirectory(Path.Combine(Work(), "probe-" + name));
        var path = Path.Combine(directory.FullName, "LlmsProbe.cs");
        File.WriteAllText(path, source + "\n");
        return path;
    }

    /// <summary>CoversAttribute.Requirement의 요약만 바꾼 사본. 요약의 글(언어, 문장 수)에 기대지 않고 자리로 찾는다.</summary>
    static string CopyWithSummaryChange(string name, Func<string, string> change)
    {
        var original = File.ReadAllText(Path.Combine(EngineSource, "CoversAttribute.cs"));
        var declaration = original.IndexOf("public string Requirement", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, declaration, "The probe changes the summary of CoversAttribute.Requirement; update the test if it moved.");
        const string open = "<summary>", close = "</summary>";
        var start = original.LastIndexOf(open, declaration, StringComparison.Ordinal) + open.Length;
        var end = original.IndexOf(close, start, StringComparison.Ordinal);
        var summary = original[start..end];
        Assert.EndsWith(".", summary, "The probe adds a sentence after this one-line summary, so the summary must end with a period.");
        var directory = Directory.CreateDirectory(Path.Combine(Work(), "covers-" + name));
        var path = Path.Combine(directory.FullName, "CoversAttribute.cs");
        File.WriteAllText(path, original[..start] + change(summary) + original[end..]);
        return path;
    }

    static (int ExitCode, string Log) BuildEngine(string targets)
    {
        var artifacts = Path.Combine(Work(), "artifacts");
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = PackageTests.RepositoryRoot(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // 오류 줄을 읽으므로 SDK 메시지를 영어로 고정한다.
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        foreach (var argument in (string[])["build", EngineProject, "--artifacts-path", artifacts, $"-p:CustomBeforeMicrosoftCommonTargets={targets}", "--disable-build-servers", "-nodeReuse:false"])
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, stdout.Result + stderr);
    }

    static string Work() => (work ?? throw new InvalidOperationException("ClassInitialize did not run.")).FullName;

    /// <summary>시그니처 줄의 글과 다음 비지 않은 줄의 글.</summary>
    static string EntryText(string[] lines, int at)
    {
        var next = lines.Skip(at + 1).FirstOrDefault(l => l.Length > 0) ?? string.Empty;
        return lines[at] + " " + next;
    }

    /// <summary>시그니처가 더 긴 이름의 일부로 맞지 않게(Replay와 ReplayToken, class Gen과 class Gen&lt;T&gt;) 앞뒤를 식별자 경계로 막는다.</summary>
    static Regex SignaturePattern(string signature) => new($@"(?<![\w.]){Regex.Escape(signature)}(?![\w<])");

    /// <summary>요소 자리로 나눈 첫 문장의 글 조각. 마지막 마침표는 생성기가 뗄 수 있으므로 비교하지 않는다.</summary>
    static List<string> Fragments(string sentence)
    {
        List<string> fragments = [.. sentence.Split(ElementMark).Select(f => f.Trim()).Where(f => f.Any(char.IsLetterOrDigit))];
        if (fragments.Count > 0 && fragments[^1].EndsWith('.')) fragments[^1] = fragments[^1][..^1];
        return fragments;
    }

    static string Normalize(string text)
    {
        var collapsed = Regex.Replace(text, @"\s+", " ").Trim();
        return collapsed.Replace("( ", "(", StringComparison.Ordinal).Replace(" )", ")", StringComparison.Ordinal);
    }

    /// <summary>공개 API 항목 하나. Signature는 소스에 쓴 그대로의 선언 머리(공백 정리)다.</summary>
    sealed record ApiEntry(string Signature, string? FirstSentence, bool Hidden, string TypeName, bool IsType);

    /// <summary>엔진 소스(bin, obj 제외)의 공개 형식과 그 공개 멤버. 숨김은 형식에서 멤버로 이어진다.</summary>
    static List<ApiEntry> PublicApi()
    {
        List<ApiEntry> entries = [];
        var files = Directory.EnumerateFiles(EngineSource, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(EngineSource, f).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(s => s is "bin" or "obj"))
            .Order(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file), new CSharpParseOptions(LanguageVersion.Preview)).GetRoot();
            foreach (var type in root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Where(t => t.Parent is not BaseTypeDeclarationSyntax))
                AddType(entries, type, parentHidden: false);
        }

        return entries;
    }

    static void AddType(List<ApiEntry> entries, BaseTypeDeclarationSyntax type, bool parentHidden)
    {
        if (!type.Modifiers.Any(SyntaxKind.PublicKeyword)) return;
        var hidden = parentHidden || IsHidden(type.AttributeLists);
        var name = type.Identifier.Text;
        var keyword = type switch
        {
            TypeDeclarationSyntax t => t.Keyword.Text,
            EnumDeclarationSyntax e => e.EnumKeyword.Text,
            _ => throw new InvalidOperationException("Unknown type declaration: " + type.Kind()),
        };
        var typeParameters = (type as TypeDeclarationSyntax)?.TypeParameterList?.ToString() ?? string.Empty;
        entries.Add(new(Normalize($"{keyword} {name}{typeParameters}"), FirstSentence(type), hidden, name, IsType: true));

        if (type is EnumDeclarationSyntax enumeration)
        {
            foreach (var member in enumeration.Members)
                entries.Add(new(member.Identifier.Text, FirstSentence(member), hidden || IsHidden(member.AttributeLists), name, IsType: false));
            return;
        }

        var declaration = (TypeDeclarationSyntax)type;
        if (declaration.ParameterList is { } primary && !declaration.Modifiers.Any(SyntaxKind.AbstractKeyword))
            entries.Add(new(Normalize(name + primary), null, hidden, name, IsType: false));

        foreach (var member in declaration.Members)
        {
            if (member is BaseTypeDeclarationSyntax nested)
            {
                AddType(entries, nested, hidden);
                continue;
            }

            if (!member.Modifiers.Any(SyntaxKind.PublicKeyword)) continue;
            var memberHidden = hidden || IsHidden(member.AttributeLists);
            var sentence = FirstSentence(member);
            switch (member)
            {
                case MethodDeclarationSyntax m:
                    entries.Add(new(Normalize($"{m.ReturnType} {m.Identifier.Text}{m.TypeParameterList}{m.ParameterList}"), sentence, memberHidden, name, IsType: false));
                    break;
                case ConstructorDeclarationSyntax c:
                    entries.Add(new(Normalize($"{c.Identifier.Text}{c.ParameterList}"), sentence, memberHidden, name, IsType: false));
                    break;
                case PropertyDeclarationSyntax p:
                    entries.Add(new(Normalize($"{p.Type} {p.Identifier.Text}"), sentence, memberHidden, name, IsType: false));
                    break;
                case FieldDeclarationSyntax f:
                    foreach (var variable in f.Declaration.Variables)
                        entries.Add(new(Normalize($"{f.Declaration.Type} {variable.Identifier.Text}"), sentence, memberHidden, name, IsType: false));
                    break;
                default:
                    throw new InvalidOperationException($"The llms.txt test does not know how to read the public member kind {member.Kind()} in {name}; extend the scan.");
            }
        }
    }

    static bool IsHidden(SyntaxList<AttributeListSyntax> lists) =>
        lists.SelectMany(l => l.Attributes).Any(a =>
            (a.Name.ToString().EndsWith("EditorBrowsable", StringComparison.Ordinal) || a.Name.ToString().EndsWith("EditorBrowsableAttribute", StringComparison.Ordinal))
            && a.ArgumentList is { } arguments
            && arguments.Arguments.Any(x => x.ToString().Contains("Never", StringComparison.Ordinal)));

    /// <summary>
    /// 요약(summary)의 첫 문장: 공백 뒤나 끝에 오는 첫 마침표까지. XML 요소는 <see cref="ElementMark"/>로 남긴다. 요약이 없으면 null.
    /// </summary>
    static string? FirstSentence(SyntaxNode declaration)
    {
        var documentation = declaration.GetLeadingTrivia()
            .Select(t => t.GetStructure())
            .OfType<DocumentationCommentTriviaSyntax>()
            .FirstOrDefault();
        var summary = documentation?.Content.OfType<XmlElementSyntax>().FirstOrDefault(e => e.StartTag.Name.ToString() == "summary");
        if (summary is null) return null;

        var text = new StringBuilder();
        foreach (var node in summary.Content)
        {
            if (node is XmlTextSyntax plain)
            {
                foreach (var token in plain.TextTokens)
                    text.Append(token.IsKind(SyntaxKind.XmlTextLiteralNewLineToken) ? " " : token.ValueText);
            }
            else
            {
                text.Append(' ').Append(ElementMark).Append(' ');
            }
        }

        var rendered = Regex.Replace(text.ToString(), @"\s+", " ").Trim();
        var end = Regex.Match(rendered, @"\.(\s|$)");
        return end.Success ? rendered[..(end.Index + 1)] : rendered;
    }
}
