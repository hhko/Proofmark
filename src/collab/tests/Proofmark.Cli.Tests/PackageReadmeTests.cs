using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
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
    /// 엔진 README의 예제를 따라 한다. csharp 블록은 둘이다: 제품 코드(구현)와 MSTest property. 사용자처럼 다른 어셈블리로 컴파일해 구현으로 돌리면
    /// 통과하고, proofmark test가 하듯 같은 세션에서 엔진이 제품으로 만든 stub(<see cref="EngineStubs.Of"/>)마다 stub 실행을 돌리면 모두 단언으로
    /// 실패해 증명됨이다(0). #226으로 바뀐 것: 예전에는 사용자가 쓴 stub으로 red를 기록하는 세션과 구현의 세션 둘이었고, 글 속의 구현 식으로 stub의
    /// 본문을 바꿨다. 이제 사용자는 stub을 쓰지 않고 proofmark test를 한 번 부른다.
    /// </summary>
    [TestMethod]
    public void Example_is_proven_by_rejecting_every_engine_stub()
    {
        var readme = Markdown.Read(Engine);
        var blocks = readme.Fences.Where(f => f.Language == "csharp").Select(f => f.Text).ToList();
        Assert.HasCount(2, blocks, "The README shows two csharp blocks: the product code and the property.");
        var property = Assert.ContainsSingle(b => b.Contains("Proposition", StringComparison.Ordinal), blocks, "One of the two blocks is the property.");
        var product = blocks.Single(b => b != property);
        var productImage = Compile("Shop", SdkUsings, product);
        var testImage = Compile("Shop.Tests", MSTestUsings, property, MetadataReference.CreateFromImage(productImage));

        var results = NewDirectory();
        try
        {
            var passed = RunExample(productImage, testImage, results.FullName);
            Assert.IsNull(passed, $"The property must pass with the product code of the README.\n{passed}");
            var stubs = EngineStubs.Of([productImage]);
            Assert.IsNotEmpty(stubs, "The engine makes stubs from the product code of the README.");
            InSession(results.FullName, () => HarnessEntry.DeclareStubs(results.FullName, Environment.GetEnvironmentVariable(SessionVariable) ?? Session, MvidOf(testImage),
                [.. stubs.Select(stub => stub.Name)]));
            foreach (var stub in stubs)
            {
                var failure = RunExample(stub.Assemblies.Single().Image, testImage, results.FullName, stub.Name);
                Assert.IsInstanceOfType<PropertyFailedException>(failure, $"The property must fail on the stub {stub.Name}.");
                Assert.IsInstanceOfType<AssertFailedException>(failure.InnerException, $"An assertion must reject the stub {stub.Name}; anything else is no rejection.\n{failure}");
            }

            var run = Report(results.FullName);

            Assert.AreEqual(0, run.ExitCode, run.Stdout + run.Stderr);
            Assert.AreEqual(Proven, run.Properties.Single().GetProperty("verdict").GetString(), run.Stdout);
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
        Assert.Contains("test", shown, "The README shows how to judge the implementation.");
    }

    /// <summary>
    /// #226: 증거는 stub 실행의 거부이고 저장하는 것은 승인 커밋뿐이다. 그래서 패키지 README는 --record, --retrofit, .proofmark, red 기록을 말하지 않는다.
    /// 그 스위치는 아무것도 쓰지 않으므로, 알리면 사용자가 하지 않아도 될 단계를 밟는다. 초안 밖 가정(테스트 에이전트): CLI가 --record와 --retrofit을
    /// 받기는 한다(tools/의 tutorial run이 test --record와 테스트 프로젝트의 &lt;RedStubs&gt;를 쓴다). 문서가 말하지 않을 뿐이다.
    /// </summary>
    [TestMethod]
    [DataRow(Engine)]
    [DataRow(Cli)]
    public void Readme_does_not_mention_red_records(string path)
    {
        var readme = Markdown.Read(path);

        foreach (var word in (string[])["--record", "--retrofit", ".proofmark", "red record"])
            Assert.DoesNotContain(word, readme.Text, StringComparison.OrdinalIgnoreCase, $"{path} mentions {word}.");
    }

    /// <summary>
    /// #226: 튜토리얼과 예제의 글은 .proofmark/red나 red 기록을 증거로 말하지 않고, 그 아래에 커밋한 red 기록이 없다. 증거는 판정마다 엔진이 만드는
    /// stub의 거부이기 때문이다. 빌드 산출물(bin, obj)은 보지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("tutorials")]
    [DataRow("examples")]
    public void Tutorials_and_examples_keep_no_red_records(string folder)
    {
        var root = Path.Combine(RepositoryRoot(), folder);
        List<string> wrong = [];
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(RepositoryRoot(), file).Replace('\\', '/');
            if (relative.Split('/') is var parts && (parts.Contains("bin") || parts.Contains("obj"))) continue;
            if (relative.Contains("/.proofmark/red/", StringComparison.Ordinal)) wrong.Add($"{relative}: a committed red record");
            if (!relative.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) continue;
            var text = File.ReadAllText(file);
            foreach (var word in (string[])[".proofmark/red", "red record", "red 기록"])
                if (text.Contains(word, StringComparison.OrdinalIgnoreCase)) wrong.Add($"{relative}: mentions {word}");
        }

        Assert.IsEmpty(wrong, string.Join("\n", wrong));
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

    /// <summary>어셈블리 이미지의 MVID. stub 묶음을 그 빌드에 적을 때 쓴다.</summary>
    static Guid MvidOf(byte[] image)
    {
        using var reader = new System.Reflection.PortableExecutable.PEReader(new MemoryStream(image));
        var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(reader);
        return metadata.GetGuid(metadata.GetModuleDefinition().Mvid);
    }

    /// <summary>
    /// 컴파일한 예제의 제품 어셈블리와 테스트 어셈블리를 불러와 property를 한 번 돌린다. <paramref name="stub"/>이 있으면 PROOFMARK_STUB을 그 이름으로 둔
    /// stub 실행이다. 통과하면 null, 아니면 던진 예외.
    /// </summary>
    static Exception? RunExample(byte[] productImage, byte[] testImage, string results, string? stub = null)
    {
        Exception? thrown = null;
        WithVariable(StubVariable, stub, () => thrown = RunLoaded(productImage, testImage, results));
        return thrown;
    }

    static Exception? RunLoaded(byte[] productImage, byte[] testImage, string results)
    {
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
