using System.Reflection;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>사용자의 테스트 앱이 쓰는 테스트 프레임워크 하나. 진짜 패키지의 어셈블리와 생성기를 쓴다.</summary>
/// <param name="Usings">프레임워크가 켜 주는 using.</param>
/// <param name="Class">테스트 클래스에 붙이는 특성. 없으면 빈 글이다.</param>
/// <param name="Test">property 메서드에 붙이는 특성.</param>
/// <param name="Files">출력 폴더에 놓이는 프레임워크의 어셈블리.</param>
/// <param name="Packages">출력 폴더에 함께 놓이지만 프레임워크가 아닌 어셈블리.</param>
/// <param name="Sources">프레임워크의 패키지가 앱에 더하는 소스.</param>
/// <param name="Generators">프레임워크의 생성기.</param>
internal sealed record TestFramework(string Name, string Usings, string Class, string Test, IReadOnlyList<string> Files, IReadOnlyList<string> Packages, IReadOnlyList<string> Sources, IReadOnlyList<ISourceGenerator> Generators)
{
    static readonly XElement versions = XElement.Load(Path.Combine(TestApps.RepositoryRoot(), "src", "engine", "tests", "app-packages", "Versions.props"));

    static readonly string nunit = Version("NUnit"), tunit = Version("TUnit"), xunit = Version("xunit.v3");

    public static TestFramework MSTest { get; } = new("MSTest", "using Microsoft.VisualStudio.TestTools.UnitTesting;", "[TestClass]", "[TestMethod, Proposition]",
        [typeof(TestClassAttribute).Assembly.Location, typeof(TestContext).Assembly.Location, Path.Combine(AppContext.BaseDirectory, "MSTest.TestFramework.Extensions.dll")], [], [], []);

    public static TestFramework XUnit { get; } = new("xUnit", "using Xunit;", "", "[Fact, Proposition]",
        [
            OfPackage("xunit.v3.assert", xunit, "lib/net8.0/xunit.v3.assert.dll"), OfPackage("xunit.v3.common", xunit, "lib/netstandard2.0/xunit.v3.common.dll"),
            OfPackage("xunit.v3.extensibility.core", xunit, "lib/netstandard2.0/xunit.v3.core.dll"), OfPackage("xunit.v3.runner.common", xunit, "lib/netstandard2.0/xunit.v3.runner.common.dll"),
        ],
        [OfPackage("microsoft.bcl.asyncinterfaces", Version("Microsoft.Bcl.AsyncInterfaces"), "lib/netstandard2.1/Microsoft.Bcl.AsyncInterfaces.dll")],
        // 어셈블리에 보고 방식의 특성을 붙인다.
        [OfPackage("xunit.v3.core.mtp-v2", xunit, "_content/DefaultResultWriters.cs"), OfPackage("xunit.v3.core.mtp-v2", xunit, "_content/DefaultRunnerReporters.cs")], []);

    public static TestFramework NUnit { get; } = new("NUnit", "using NUnit.Framework;", "[TestFixture]", "[Test, Proposition]",
        [OfPackage("nunit", nunit, "lib/net10.0/nunit.framework.dll"), OfPackage("nunit", nunit, "lib/net10.0/nunit.framework.legacy.dll")], [], [], []);

    public static TestFramework TUnit { get; } = new("TUnit", "using static TUnit.Core.HookType;\nusing TUnit.Core;\nusing TUnit.Assertions;\nusing TUnit.Assertions.Extensions;", "", "[Test, Proposition]",
        [
            OfPackage("tunit", tunit, "lib/net11.0/TUnit.dll"), OfPackage("tunit.core", tunit, "lib/net11.0/TUnit.Core.dll"),
            OfPackage("tunit.assertions", tunit, "lib/net11.0/TUnit.Assertions.dll"), OfPackage("tunit.engine", tunit, "lib/net11.0/TUnit.Engine.dll"),
        ],
        [],
        [OfPackage("tunit.core", tunit, "buildTransitive/net11.0/TUnit.Core.GeneratedNamespace.cs")],
        [
            .. TestApps.GeneratorsIn(OfPackage("tunit.core", tunit, "analyzers/dotnet/roslyn4.14/cs/TUnit.Core.SourceGenerator.dll")),
            .. TestApps.GeneratorsIn(OfPackage("tunit.assertions", tunit, "analyzers/dotnet/cs/TUnit.Assertions.SourceGenerator.dll")),
        ]);

    public static TestFramework Named(string name) => name switch { "MSTest" => MSTest, "xUnit" => XUnit, "NUnit" => NUnit, "TUnit" => TUnit, _ => throw new ArgumentOutOfRangeException(nameof(name), name, null) };

    /// <summary>Versions.props에 적힌 패키지의 버전.</summary>
    public static string Version(string id) => (string)versions.Descendants(id.Replace(".", "", StringComparison.Ordinal) + "Version").Single();

    /// <summary>csproj의 PackageDownload가 내려받아 둔 패키지 안의 파일.</summary>
    static string OfPackage(string id, string version, string file) => Path.Combine(
        Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } given ? given : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages"), id, version, file);
}

/// <summary>
/// 사용자의 테스트 앱을 컴파일해 고르기(<see cref="ClosedCode"/>)만 부른다. 앱을 돌리지 않으므로, 파일을 지우는 코드를 넣어도 아무 일도 일어나지 않는다.
/// 우리 생성기와 프레임워크의 생성기가 만든 코드도 함께 컴파일한다.
/// </summary>
internal static class TestApps
{
    /// <summary>모든 앱이 참조하는 제품. 계산만 한다.</summary>
    public const string Shop = """
        using System.Collections.Generic;
        using System.Linq;

        namespace Shop;

        public sealed record Line(decimal Price, int Count);

        public sealed class Cart(IReadOnlyList<Line> lines)
        {
            public decimal Total => lines.Sum(line => line.Price * line.Count);

            public IReadOnlyList<Line> Lines => lines;

            public async Task<decimal> TotalAsync()
            {
                await Task.CompletedTask;
                return Total;
            }
        }

        public static class Numbers
        {
            public static int Twice(int x) => x * 2;

            public static int Positive(int x) => x > 0 ? x : throw new ArgumentOutOfRangeException(nameof(x));

            public static async Task<int> PositiveAsync(int x)
            {
                await Task.CompletedTask;
                return Positive(x);
            }
        }
        """;

    /// <summary>SDK가 모든 앱에 붙이는 특성.</summary>
    const string AssemblyInfo = """
        [assembly: System.Runtime.Versioning.TargetFramework(".NETCoreApp,Version=v11.0")]
        [assembly: System.Reflection.AssemblyCompany("App")]
        [assembly: System.Reflection.AssemblyMetadata("Configuration", "Debug")]
        """;

    static readonly Lazy<byte[]> shop = new(() => Compile("Shop", Shop));

    /// <summary>컴파일한 제품 Shop.</summary>
    public static byte[] ShopImage => shop.Value;

    /// <summary>한 property의 본문. <c>x</c>는 0에서 100까지의 정수다.</summary>
    public static string Body(TestFramework framework, string body, string members = "") => $$"""
        {{framework.Class}}
        public sealed class Props
        {
            {{framework.Test}}
            public void P() => Prop.Check(d =>
            {
                var x = d.Draw(Gen.Int(0, 100));
                {{body}}
            });
            {{members}}
        }
        """;

    /// <summary>한 property의 비동기 본문.</summary>
    public static string AsyncBody(TestFramework framework, string body) => $$"""
        {{framework.Class}}
        public sealed class Props
        {
            {{framework.Test}}
            public Task P() => Prop.CheckAsync(async (d, stop) =>
            {
                var x = d.Draw(Gen.Int(0, 100));
                {{body}}
            });
        }
        """;

    /// <summary>클래스 Props의 메서드 P인 property가 닿는 것.</summary>
    public static PropertyReach Reach(TestFramework framework, string code, string assembly = "", string product = "", string package = "", bool optimized = false, string missing = "", IEnumerable<ISourceGenerator>? generators = null) =>
        Property(framework, code, assembly, product, package, optimized, missing, generators).Reach;

    /// <summary>클래스 Props의 메서드 P인 property의 계획.</summary>
    public static PlannedProperty Property(TestFramework framework, string code, string assembly = "", string product = "", string package = "", bool optimized = false, string missing = "", IEnumerable<ISourceGenerator>? generators = null, IReadOnlyList<string>? references = null, IReadOnlyList<string>? beside = null) =>
        Plan(framework, [Source(framework, code, assembly)], product, package, optimized, missing, generators, references, beside).Single(p => p.Id == "App.Tests.Props.P");

    /// <summary>
    /// property마다의 계획. <paramref name="product"/>는 제품 프로젝트 하나를, <paramref name="package"/>는 그것이 쓰는 패키지 하나를 더한다. <paramref name="missing"/>은 폴더에 놓지 않는 어셈블리이고, <paramref name="generators"/>는 제품의 생성기다.
    /// <paramref name="references"/>는 앱과 제품이 더 참조하는 어셈블리의 파일이고, <paramref name="beside"/>는 출력 폴더에 더 놓는 파일이다. 공유 프레임워크의 것은 참조만 하고, 패키지의 것은 놓기도 한다.
    /// </summary>
    public static IReadOnlyList<PlannedProperty> Plan(TestFramework framework, IReadOnlyList<string> sources, string product = "", string package = "", bool optimized = false, string missing = "", IEnumerable<ISourceGenerator>? generators = null, IReadOnlyList<string>? references = null, IReadOnlyList<string>? beside = null)
    {
        List<(string Name, byte[] Image)> made = [("Shop", shop.Value)];
        byte[][] others = [.. (references ?? []).Select(File.ReadAllBytes)];
        if (package.Length > 0) made.Add(("Acme.Tools", Compile("Acme.Tools", package)));
        if (product.Length > 0) made.Add(("Store", Compile("Store", product, [.. made.Select(m => m.Image), .. others], generators)));
        var app = Build(framework, sources, [.. made.Select(m => m.Image), .. others], optimized);
        var folder = Directory.CreateTempSubdirectory("proofmark-closed-");
        try
        {
            using var image = new MemoryStream();
            var emitted = app.Emit(image);
            Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
            foreach (var (name, bytes) in made.Where(m => m.Name != missing).Append(("App.Tests", image.ToArray()))) File.WriteAllBytes(Path.Combine(folder.FullName, name + ".dll"), bytes);
            string[] tools = [.. framework.Files, typeof(Prop).Assembly.Location];
            foreach (var file in tools.Concat(framework.Packages).Concat(beside ?? [])) File.Copy(file, Path.Combine(folder.FullName, Path.GetFileName(file)), overwrite: true);
            return ClosedCode.Of(folder.FullName, tools.Select(t => Path.GetFileName(t)), ["App.Tests.dll"], ["Shop.dll", "Store.dll"], []).Properties;
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    /// <summary>사용자의 테스트 파일 하나. <paramref name="assembly"/>는 어셈블리에 붙이는 특성이다.</summary>
    public static string Source(TestFramework framework, string code, string assembly = "") => $"""
        using System.Collections.Generic;
        using System.Globalization;
        using System.IO;
        using System.Linq;
        using System.Runtime.CompilerServices;
        using System.Text;
        using Shop;
        {framework.Usings}
        {assembly}
        namespace App.Tests;

        {code}
        """;

    /// <summary>도구들이 앱에 더한 것: 모듈 초기화가 있는 형식과, 어셈블리에 붙은 특성.</summary>
    public static (IReadOnlyList<string> Starts, IReadOnlyList<string> Attributes) Added(TestFramework framework, string source)
    {
        var assembly = Build(framework, [source], [shop.Value], optimized: false).Assembly;
        return ([.. Members(assembly.GlobalNamespace).Where(m => m.GetAttributes().Any(a => a.AttributeClass?.Name == "ModuleInitializerAttribute")).Select(m => m.ContainingType.ToDisplayString())],
            [.. assembly.GetAttributes().Select(a => a.AttributeClass!.ToDisplayString())]);

        static IEnumerable<IMethodSymbol> Members(INamespaceOrTypeSymbol at) => at.GetMembers().SelectMany(m => m switch
        {
            INamespaceOrTypeSymbol inner => Members(inner),
            IMethodSymbol method => [method],
            _ => [],
        });
    }

    /// <summary>앱이나 property가 있는 라이브러리 하나를 컴파일한다. 우리 생성기와 프레임워크의 생성기를 붙인다.</summary>
    public static Compilation Build(TestFramework framework, IReadOnlyList<string> sources, IEnumerable<byte[]> references, bool optimized, string assembly = "App.Tests", params IReadOnlyList<string> symbols)
    {
        List<(string Path, string Source)> files = [("/repo/tests/AssemblyInfo.cs", AssemblyInfo), .. framework.Sources.Select(f => ("/nuget/" + Path.GetFileName(f), File.ReadAllText(f))), .. sources.Select((s, i) => ($"/repo/tests/Props{i}.cs", s))];
        var compilation = Sample.Compilation(files, assembly, [.. references.Select(r => MetadataReference.CreateFromImage(r)), .. framework.Name == "MSTest" ? [] : framework.Files.Concat(framework.Packages).Select(f => MetadataReference.CreateFromFile(f))]);
        // 전처리 기호(DEBUG)를 주면 Debug.Assert 같은 조건부 부름이 남는다.
        if (symbols.Count > 0) compilation = compilation.RemoveAllSyntaxTrees().AddSyntaxTrees(compilation.SyntaxTrees.Select(t => CSharpSyntaxTree.ParseText(t.GetText(), Sample.ParseOptions.WithPreprocessorSymbols(symbols), t.FilePath)));
        if (optimized) compilation = compilation.WithOptions(compilation.Options.WithOptimizationLevel(OptimizationLevel.Release));
        var build = Sample.Run(Sample.Driver().AddGenerators([.. framework.Generators]), compilation).Build;
        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        return build.Output;
    }

    /// <summary>제품 어셈블리 하나를 컴파일한다. <paramref name="resources"/>는 어셈블리에 넣는 자료다.</summary>
    public static byte[] Compile(string name, string source, IEnumerable<byte[]>? references = null, IEnumerable<ISourceGenerator>? generators = null, params IReadOnlyList<(string Name, byte[] Data)> resources)
    {
        var compilation = Sample.Compilation([($"/repo/src/{name}.cs", source)], name, references?.Select(r => MetadataReference.CreateFromImage(r)));
        using var image = new MemoryStream();
        CSharpGeneratorDriver.Create(generators ?? [], parseOptions: Sample.ParseOptions).RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        var emitted = output.Emit(image, manifestResources: resources.Select(r => new ResourceDescription(r.Name, () => new MemoryStream(r.Data), isPublic: true)));
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return image.ToArray();
    }

    /// <summary>생성기 어셈블리 안의 C# 생성기들.</summary>
    public static IEnumerable<ISourceGenerator> GeneratorsIn(string file)
    {
        List<ISourceGenerator> found = [];
        foreach (var type in Types().Where(t => !t.IsAbstract && t.GetCustomAttribute<GeneratorAttribute>() is { } mark && mark.Languages.Contains(LanguageNames.CSharp)))
            found.Add(Activator.CreateInstance(type, nonPublic: true) is IIncrementalGenerator made ? made.AsSourceGenerator() : throw new InvalidOperationException($"{type} is not an incremental generator."));
        return found.Count > 0 ? found : throw new InvalidOperationException($"{file} has no source generator.");

        // 분석기만 쓰는 것을 참조한 형식은 그 어셈블리가 없어 불러오지 못한다. 생성기가 그 가운데 하나면 뒤에서 드러난다: 찾은 것이 없거나 생성된 코드가 없다.
        IEnumerable<Type> Types()
        {
            try
            {
                return Assembly.LoadFrom(file).GetTypes();
            }
            catch (ReflectionTypeLoadException some)
            {
                return some.Types.OfType<Type>();
            }
        }
    }

    /// <summary>[GeneratedRegex]의 생성기. SDK에 들어 있다.</summary>
    public static IEnumerable<ISourceGenerator> RegexGenerators() => GeneratorsOfSdk("System.Text.RegularExpressions.Generator");

    /// <summary>[LoggerMessage]의 생성기. SDK에 들어 있다.</summary>
    public static IEnumerable<ISourceGenerator> LoggingGenerators() => GeneratorsOfSdk("Microsoft.Extensions.Logging.Generators");

    static IEnumerable<ISourceGenerator> GeneratorsOfSdk(string name)
    {
        var dotnet = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "..", "..", ".."));
        var pack = Directory.EnumerateDirectories(Path.Combine(dotnet, "packs", "Microsoft.NETCore.App.Ref"), Environment.Version.Major + ".*").Order(StringComparer.Ordinal).Last();
        return GeneratorsIn(Path.Combine(pack, "analyzers", "dotnet", "cs", name + ".dll"));
    }

    public static string RepositoryRoot()
    {
        for (var at = new DirectoryInfo(AppContext.BaseDirectory); at is not null; at = at.Parent)
            if (File.Exists(Path.Combine(at.FullName, "global.json"))) return at.FullName;
        throw new InvalidOperationException("The tests must run inside the repository.");
    }
}
