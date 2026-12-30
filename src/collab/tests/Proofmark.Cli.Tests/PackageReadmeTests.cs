using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #146(Q476): 두 패키지의 README. 게시한 버전의 README는 고칠 수 없으므로, 따라 할 수 없는 예제나 끊긴 링크가 나가지 않게 한다. 파일은 패키지 프로젝트
/// 옆의 README.md이고, 패키지에 들어가는지는 pack하는 테스트(<see cref="CliPackageTests"/>, 엔진의 PackageTests)가 본다. 여기서는 글만 읽는다.
/// 문구는 고정하지 않는다. 예제는 실제로 컴파일해 돌리고, 명령은 실제 CLI에 준다. 네트워크는 쓰지 않는다.
/// 예제를 돌릴 때 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed partial class PackageReadmeTests
{
    const string Engine = "src/engine/src/README.md";
    const string Cli = "src/collab/src/README.md";
    const string Repository = "https://github.com/hhko/Proofmark";

    /// <summary>
    /// 사용자의 프로젝트가 SDK와 MSTest 템플릿에서 받는 전역 using. Proofmark는 없으므로 예제가 스스로 적어야 한다(작업대의 Sample은 그 using을 앞에
    /// 붙이기 때문에 쓰지 않는다).
    /// </summary>
    const string SdkUsings = "global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; global using System.Net.Http; "
        + "global using System.Threading; global using System.Threading.Tasks;\n";
    const string MSTestUsings = SdkUsings + "global using Microsoft.VisualStudio.TestTools.UnitTesting;\n";

    /// <summary>
    /// 엔진 README의 예제를 따라 한다. csharp 블록은 둘이다: 제품 코드(stub)와 MSTest property. 사용자처럼 다른 어셈블리로 컴파일해, stub에서는 단언이
    /// 반증하고 red가 기록되며(1), 글 속의 구현 식(<c>=&gt; …;</c> 모양의 인라인 코드 하나)으로 stub의 본문을 바꾸면 증명됨이다(0). 사용자는
    /// <c>proofmark test</c>를 두 번 부르므로 red와 green은 세션 둘이다(Q444).
    /// </summary>
    [TestMethod]
    public void Example_is_refuted_on_the_stub_and_proven_by_the_implementation_in_the_text()
    {
        var readme = Markdown.Read(Engine);
        var blocks = readme.Fences.Where(f => f.Language == "csharp").Select(f => f.Text).ToList();
        Assert.HasCount(2, blocks, "The README shows two csharp blocks: the stub and the property.");
        var property = Assert.ContainsSingle(b => b.Contains("Proposition", StringComparison.Ordinal), blocks, "One of the two blocks is the property.");
        var stub = blocks.Single(b => b != property);
        var expressions = readme.InlineCode.Where(code => code.StartsWith("=>", StringComparison.Ordinal) && code.EndsWith(';')).ToList();
        Assert.HasCount(1, expressions, "The README names the implementation once, as inline code like `=> prices.Sum();`.");

        var results = NewDirectory();
        var project = Directory.CreateTempSubdirectory("proofmark-project-");
        try
        {
            var failure = RunExample(stub, property, results.FullName);
            Assert.IsInstanceOfType<PropertyFailedException>(failure, "The property must fail on the stub.");
            Assert.IsInstanceOfType<AssertFailedException>(failure.InnerException, "An assertion must refute the stub; anything else is no red.\n" + failure);
            var red = Report(results.FullName, project.FullName, "--record");
            Assert.AreEqual(1, red.ExitCode, red.Stderr);

            var passed = RunExample(Implement(stub, expressions[0]), property, results.FullName);
            Assert.IsNull(passed, $"The property must pass with the implementation {expressions[0]}\n{passed}");
            var green = Report(results.FullName, project.FullName);
            Assert.AreEqual(0, green.ExitCode, green.Stdout + green.Stderr);
            Assert.AreEqual(Proven, green.Properties.Single().GetProperty("verdict").GetString(), green.Stdout);
        }
        finally
        {
            Delete(results);
            Delete(project);
        }
    }

    /// <summary>
    /// #202(Q531): 엔진 README는 기본 사례 수를 말하고, 느린 property에서 호출마다 줄이는 방법을 보인다. 기본 수는 글(코드 밖)에 숫자로 있고
    /// <see cref="PropertyOptions.DefaultExamples"/>와 같다. 줄이는 방법은 <c>new PropertyOptions { Examples = n }</c> 모양의 인라인 코드 하나이고,
    /// n은 기본값보다 작다. 그 식을 사용자처럼 property의 옵션으로 컴파일해 돌리면 본문이 정확히 n번 불린다. 문구는 고정하지 않는다.
    /// 초안 밖 가정: 안내하는 문서는 이 README다(nuget.org가 보여 주고, 사용자가 처음 읽는 곳). 코드 블록을 더하지 않고 인라인 코드로 보인다
    /// (위 예제 테스트가 csharp 블록을 둘로 센다).
    /// </summary>
    [TestMethod]
    public void Engine_readme_states_the_default_case_count_and_how_to_reduce_it()
    {
        var readme = Markdown.Read(Engine);
        var defaultCount = PropertyOptions.DefaultExamples.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.IsTrue(Regex.IsMatch(readme.Prose, $@"(?<![\w.,]){defaultCount}(?![\w.,])"), $"The README does not state the default number of cases, {defaultCount}.");

        var reductions = readme.InlineCode.Select(code => ReduceCases().Match(code)).Where(m => m.Success).ToList();
        Assert.HasCount(1, reductions, "The README shows once, as inline code like `new PropertyOptions { Examples = 50 }`, how to run fewer cases.");
        var expression = reductions[0].Value;
        var examples = int.Parse(reductions[0].Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.IsLessThan(PropertyOptions.DefaultExamples, examples, $"{expression} does not reduce the default of {defaultCount} cases.");

        var results = NewDirectory();
        try
        {
            Assert.AreEqual(examples, CountCases(expression, results.FullName), $"A property given {expression} must run {examples} cases.");
        }
        finally
        {
            Delete(results);
        }
    }

    /// <summary>
    /// README가 적은 <c>dotnet proofmark</c> 명령은 모두 CLI가 받는 것이다(코드 블록과 인라인 코드). dotnet test를 돌리지 않으려고 뒤에 CLI가 모르는 인자를
    /// 붙인다. 앞의 인자를 모두 받았으면 오류는 붙인 첫 인자를 가리킨다. 둘을 붙이는 까닭은, 값이 빠진 스위치가 첫 인자를 값으로 삼켜도 dotnet test를 돌리지
    /// 않고 실패로 보이게 하려는 것이다. <c>--</c> 뒤는 dotnet test의 인자라 보지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow(Engine)]
    [DataRow(Cli)]
    public void Commands_are_ones_the_CLI_accepts(string path)
    {
        const string First = "--not-an-argument-1";
        const string Second = "--not-an-argument-2";
        var readme = Markdown.Read(path);
        var commands = readme.Fences.SelectMany(f => f.Text.Split('\n')).Concat(readme.InlineCode)
            .Select(line => ProofmarkCommand().Match(line)).Where(m => m.Success)
            .Select(m => m.Groups[1].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).TakeWhile(arg => arg != "--").ToArray()).ToList();

        foreach (var args in commands)
        {
            var run = RunCli([.. args, First, Second]);

            Assert.AreEqual(64, run.ExitCode, run.Stderr);
            Assert.Contains($"'{First}'", run.Stderr.Split('\n')[0], $"The CLI does not accept: dotnet proofmark {string.Join(' ', args)}");
        }

        var shown = commands.Select(args => string.Join(' ', args)).ToList();
        Assert.Contains("test --record", shown, "The README shows how to record the red.");
        Assert.Contains("test", shown, "The README shows how to judge the implementation.");
    }

    /// <summary>설치 명령과 튜토리얼 링크가 있다. 설치 명령과 nuget.org 링크가 부르는 패키지는 우리가 내는 둘뿐이다(ADR 0021).</summary>
    [TestMethod]
    [DataRow(Engine, new[] { "Proofmark", "Proofmark.Cli" })]
    [DataRow(Cli, new[] { "Proofmark.Cli" })]
    public void Shows_how_to_install_and_where_the_tutorial_is(string path, string[] installs)
    {
        var readme = Markdown.Read(path);
        var installed = readme.Fences.SelectMany(f => InstallCommand().Matches(f.Text)).Select(m => m.Groups[1].Value + m.Groups[2].Value).ToList();
        var linked = NuGetLink().Matches(readme.Text).Select(m => m.Groups[1].Value);

        CollectionAssert.IsSubsetOf(installs, installed, "Install commands: " + string.Join(", ", installed));
        CollectionAssert.IsSubsetOf(installed.Concat(linked).Distinct().ToArray(), (string[])["Proofmark", "Proofmark.Cli"]);
        Assert.IsTrue(RepositoryPaths(readme).Any(link => link.Path.StartsWith("tutorials/", StringComparison.Ordinal)), "The README links to a tutorial.");
    }

    /// <summary>
    /// nuget.org는 상대 링크를 풀지 않으므로 링크는 모두 https 전체 주소이고, 이미지는 없다. 저장소의 파일을 가리키는 주소는 main의 것이고, 작업 트리에 그
    /// 파일(blob)이나 폴더(tree)가 대소문자까지 같은 이름으로 있다.
    /// 예외는 releases/ 폴더 하나다. 첫 출시의 PR에서 생기므로 아직 없을 수 있다. 그래도 끊긴 채 나가지 않는다: release.yml이 pack하기 전에
    /// releases/&lt;버전&gt;/notes.md가 있는지 본다. 폴더만 예외이고 그 안의 파일을 가리키는 링크는 예외가 아니다.
    /// </summary>
    [TestMethod]
    [DataRow(Engine)]
    [DataRow(Cli)]
    public void Links_are_absolute_and_point_to_files_that_exist(string path)
    {
        var readme = Markdown.Read(path);

        Assert.DoesNotContain("![", readme.Prose, "The README has no images.");
        Assert.DoesNotMatchRegex(HtmlLink(), readme.Prose, "nuget.org does not render HTML, so write links in Markdown.");
        foreach (var target in LinkTarget().Matches(readme.Prose).Select(m => m.Groups[1].Value + m.Groups[2].Value))
            StringAssert.StartsWith(target, "https://", "nuget.org does not resolve relative links.");
        foreach (var (kind, file) in RepositoryPaths(readme))
        {
            if (kind == "tree" && file == "releases") continue;
            Assert.IsTrue(Exists(file, folder: kind == "tree"), $"{Repository}/{kind}/main/{file} points to no {(kind == "tree" ? "folder" : "file")} in the repository.");
        }
    }

    /// <summary>README에 있는 이 저장소의 주소. 저장소 첫 화면과 issues 말고는 모두 blob/main/이나 tree/main/ 아래의 경로여야 한다.</summary>
    static List<(string Kind, string Path)> RepositoryPaths(Markdown readme)
    {
        List<(string, string)> paths = [];
        foreach (var rest in RepositoryLink().Matches(readme.Text).Select(m => m.Groups[1].Value.TrimEnd('.', ',', ';', ':')))
        {
            if (rest.Trim('/') is "" or "issues") continue;
            var file = RepositoryFile().Match(rest);
            Assert.IsTrue(file.Success, $"{Repository}{rest} is neither /blob/main/<file> nor /tree/main/<folder>.");
            paths.Add((file.Groups[1].Value, Uri.UnescapeDataString(file.Groups[2].Value).TrimEnd('/')));
        }

        return paths;
    }

    /// <summary>작업 트리에 있는가. Windows와 macOS는 대소문자를 가리지 않지만 GitHub의 주소는 가리므로, 이름을 서수로 대조한다.</summary>
    static bool Exists(string path, bool folder)
    {
        var at = RepositoryRoot();
        var parts = path.Split('/');
        for (var i = 0; i < parts.Length; i++)
        {
            var isFolder = i < parts.Length - 1 || folder;
            var found = (isFolder ? Directory.EnumerateDirectories(at) : Directory.EnumerateFiles(at)).SingleOrDefault(entry => Path.GetFileName(entry) == parts[i]);
            if (found is null) return false;
            at = found;
        }

        return true;
    }

    /// <summary>stub의 하나뿐인 메서드의 본문을 구현 식으로 바꾼다.</summary>
    static string Implement(string stub, string expression)
    {
        var method = CSharpSyntaxTree.ParseText(stub, Sample.ParseOptions).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
        var body = (SyntaxNode?)method.ExpressionBody ?? method.Body!;
        return stub[..body.SpanStart] + expression + stub[method.Span.End..];
    }

    /// <summary>예제를 제품 어셈블리와 테스트 어셈블리로 컴파일해 property를 한 번 돌린다. 통과하면 null, 아니면 던진 예외.</summary>
    static Exception? RunExample(string product, string tests, string results)
    {
        var productImage = Compile("Shop", SdkUsings, product);
        var testImage = Compile("Shop.Tests", MSTestUsings, tests, MetadataReference.CreateFromImage(productImage));
        var context = new AssemblyLoadContext("proofmark-readme", isCollectible: true);
        var shop = context.LoadFromStream(new MemoryStream(productImage));
        context.Resolving += (_, wanted) => wanted.Name == "Shop" ? shop : null;
        using var loaded = new LoadedSample(context, context.LoadFromStream(new MemoryStream(testImage)));
        DeployedLibraries.Declare(loaded.Assembly, testImage, productImage);
        loaded.Initialize();
        var method = loaded.Assembly.GetTypes().SelectMany(t => t.GetMethods()).Single(m => m.IsDefined(typeof(PropositionAttribute)));
        Assert.IsTrue(method.IsDefined(typeof(TestMethodAttribute)) && method.DeclaringType!.IsDefined(typeof(TestClassAttribute)), "MSTest runs the property only in a [TestClass] as a [TestMethod].");

        Exception? thrown = null;
        InSession(results, () => WithVariable(ResultsVariable, results, () =>
        {
            try
            {
                method.Invoke(Activator.CreateInstance(method.DeclaringType!), null);
            }
            catch (TargetInvocationException wrapped)
            {
                thrown = wrapped.InnerException;
            }
        }));
        return thrown;
    }

    /// <summary>README가 보인 옵션 식을 MSTest property의 옵션으로 컴파일해 한 번 돌리고, 본문이 불린 횟수를 센다. property는 통과해야 한다.</summary>
    static int CountCases(string options, string results)
    {
        var source = $$"""
            using Proofmark;

            public static class Counted
            {
                public static int Cases;
            }

            [TestClass]
            public sealed class SlowTests
            {
                [TestMethod, Proposition]
                public void Slow_property() => Prop.Check(d =>
                {
                    var x = d.Draw(Gen.Int(0, 9));
                    Counted.Cases++;
                    Assert.IsInRange(0, 9, x);
                }, {{options}});
            }
            """;
        var image = Compile("Shop.Tests", MSTestUsings, source);
        var context = new AssemblyLoadContext("proofmark-readme-cases", isCollectible: true);
        using var loaded = new LoadedSample(context, context.LoadFromStream(new MemoryStream(image)));
        loaded.Initialize();
        var method = loaded.Assembly.GetTypes().SelectMany(t => t.GetMethods()).Single(m => m.IsDefined(typeof(PropositionAttribute)));
        WithVariable(ResultsVariable, results, () => method.Invoke(Activator.CreateInstance(method.DeclaringType!), null));
        return (int)loaded.Assembly.GetType("Counted")!.GetField("Cases")!.GetValue(null)!;
    }

    static byte[] Compile(string name, string usings, string source, params MetadataReference[] references)
    {
        SyntaxTree[] trees =
        [
            CSharpSyntaxTree.ParseText(usings, Sample.ParseOptions, $"/repo/{name}/Usings.cs", Encoding.UTF8),
            CSharpSyntaxTree.ParseText(source, Sample.ParseOptions, $"/repo/{name}/Example.cs", Encoding.UTF8),
        ];
        var (_, build) = Sample.Run(Sample.Driver(), Sample.Compilation([], name, references).AddSyntaxTrees(trees));
        Assert.IsEmpty(build.Errors, $"The example in the README does not compile:\n{string.Join("\n", build.Errors)}\n{source}");
        using var image = new MemoryStream();
        Assert.IsTrue(build.Output.Emit(image).Success);
        return image.ToArray();
    }

    static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Proofmark.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Proofmark.slnx was not found above " + AppContext.BaseDirectory);
    }

    /// <summary>README의 글에서 코드 블록과 나머지를 가른다. Prose는 코드 블록과 인라인 코드를 뺀 글이다. 블록은 목록 안에 들여 쓸 수 있고, 그 들여쓰기를 뺀다.</summary>
    sealed record Markdown(string Text, string Prose, IReadOnlyList<(string Language, string Text)> Fences, IReadOnlyList<string> InlineCode)
    {
        public static Markdown Read(string path)
        {
            var file = Path.Combine(RepositoryRoot(), path);
            Assert.IsTrue(File.Exists(file), $"The package has no README: {path} does not exist.");
            var text = File.ReadAllText(file).ReplaceLineEndings("\n");
            var fences = Fence().Matches(text)
                .Select(m => (m.Groups["language"].Value, string.Join("\n", m.Groups["code"].Value.Split('\n').Select(line => Dedent(line, m.Groups["indent"].Length))))).ToList();
            var rest = Fence().Replace(text, "");
            return new(text, Code().Replace(rest, ""), fences, [.. Code().Matches(rest).Select(m => m.Groups[1].Value)]);
        }

        static string Dedent(string line, int indent) => line[Math.Min(indent, line.Length - line.TrimStart(' ').Length)..];
    }

    [GeneratedRegex(@"^(?<indent> *)```(?<language>[^\n`]*)\n(?<code>.*?)^ *```[ ]*$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Fence();

    [GeneratedRegex("`([^`\n]+)`")]
    private static partial Regex Code();

    /// <summary>호출 하나의 사례 수를 정하는 옵션 식. 인라인 코드 안 어디에 있어도 된다.</summary>
    [GeneratedRegex(@"new PropertyOptions\s*\{\s*Examples\s*=\s*(\d+)\s*\}")]
    private static partial Regex ReduceCases();

    [GeneratedRegex(@"^\s*dotnet proofmark\b(.*)$")]
    private static partial Regex ProofmarkCommand();

    [GeneratedRegex(@"dotnet (?:add .*?package (\S+)|tool install (\S+))")]
    private static partial Regex InstallCommand();

    [GeneratedRegex(@"nuget\.org/packages/([\w.-]*\w)")]
    private static partial Regex NuGetLink();

    /// <summary>Markdown 링크의 주소: <c>](주소)</c>와 참조 정의 <c>[이름]: 주소</c>.</summary>
    [GeneratedRegex(@"\]\(\s*<?([^)\s>]*)|^ {0,3}\[[^\]]+\]:\s*<?(\S+)", RegexOptions.Multiline)]
    private static partial Regex LinkTarget();

    [GeneratedRegex("<(a|img)\\b", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlLink();

    [GeneratedRegex(@"https?://(?:www\.)?github\.com/hhko/Proofmark(?![\w-])([^\s)>\]]*)", RegexOptions.IgnoreCase)]
    private static partial Regex RepositoryLink();

    [GeneratedRegex("^/(blob|tree)/main/([^#?]+)")]
    private static partial Regex RepositoryFile();
}
