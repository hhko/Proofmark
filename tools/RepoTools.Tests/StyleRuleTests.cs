using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using RepoTools.Core;
using StyleAnalyzers;

namespace RepoTools.Tests;

/// <summary>
/// 빌드가 강제하는 C# 15 규칙(PMS: tools/StyleAnalyzers, PMB: Directory.Build.props)마다 어기는 사례와 지키는 사례(`ADR 0010`).
/// </summary>
[TestClass]
public sealed class StyleRuleTests
{
    static readonly CSharpParseOptions Parse = new(LanguageVersion.CSharp15);

    static readonly ImmutableArray<MetadataReference> References =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p))];

    static async Task<List<string>> Analyze(string source)
    {
        var compilation = CSharpCompilation.Create("Sample", [CSharpSyntaxTree.ParseText(source, Parse)], References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        var compileErrors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.IsEmpty(compileErrors, "사례 코드가 C# 15로 컴파일되어야 합니다: " + string.Join(" / ", compileErrors));
        var diagnostics = await compilation.WithAnalyzers([new ModernSyntaxAnalyzer()]).GetAnalyzerDiagnosticsAsync();
        return [.. diagnostics.Select(d => d.Id)];
    }

    public static IEnumerable<object[]> SourceCases() =>
    [
        ["PMS001", true, "goto", "class C { void M() { goto end; end: ; } }"],
        ["PMS001", false, "labeled break", "class C { void M(int[][] g) { outer: foreach (var r in g) foreach (var v in r) if (v < 0) break outer; } }"],
        ["PMS002", true, "this extension method", "static class E { public static int Twice(this int x) => x * 2; }"],
        ["PMS002", false, "extension block", "static class E { extension(int x) { public int Twice => x * 2; } }"],
        ["PMS003", true, "new List", "using System.Collections.Generic; class C { List<int> M() { var xs = new List<int>(); return xs; } }"],
        ["PMS003", true, "target-typed new with comparer", "using System; using System.Collections.Generic; class C { HashSet<string> S = new(StringComparer.Ordinal); }"],
        ["PMS003", false, "collection expression with comparer", "using System; using System.Collections.Generic; class C { HashSet<string> S = [with(StringComparer.Ordinal), \"a\"]; }"],
        ["PMS003", false, "indexer initializer", "using System.Collections.Generic; class C { Dictionary<string, int> D = new() { [\"a\"] = 1 }; }"],
        ["PMS004", true, "null check then assign", "class H { public int P { get; set; } } class C { void M(H? h) { if (h != null) h.P = 1; } }"],
        ["PMS004", false, "null-conditional assignment", "class H { public int P { get; set; } } class C { void M(H? h) { h?.P = 1; } }"],
        ["PMS004", false, "null check with else", "class H { public int P { get; set; } } class C { void M(H? h) { if (h != null) h.P = 1; else System.Console.WriteLine(); } }"],
        ["PMS005", true, "pragma disables IDE rule", "#pragma warning disable IDE0028\nclass C { }"],
        ["PMS005", true, "SuppressMessage for IDE rule", "[System.Diagnostics.CodeAnalysis.SuppressMessage(\"Style\", \"IDE0028\")] class C { }"],
        ["PMS005", false, "pragma disables compiler warning", "#pragma warning disable CS0168\nclass C { }"],
    ];

    public static string CaseName(System.Reflection.MethodInfo _, object[] row) => $"{row[0]} / {row[2]}";

    [TestMethod]
    [DynamicData(nameof(SourceCases), DynamicDataDisplayName = nameof(CaseName))]
    public async Task SourceRule(string id, bool violates, string name, string source)
    {
        var ids = await Analyze(source);
        if (violates) Assert.Contains(id, ids, $"{name}: {id}가 나와야 합니다. 실제: {string.Join(", ", ids)}");
        else Assert.DoesNotContain(id, ids, $"{name}: {id}가 나오면 안 됩니다");
    }

    [TestMethod]
    public void EverySourceRuleHasViolatingAndValidCases()
    {
        var cases = SourceCases().ToList();
        foreach (var d in new ModernSyntaxAnalyzer().SupportedDiagnostics)
        {
            Assert.IsTrue(cases.Any(c => (string)c[0] == d.Id && (bool)c[1]), d.Id + ": 어기는 사례가 없습니다");
            Assert.IsTrue(cases.Any(c => (string)c[0] == d.Id && !(bool)c[1]), d.Id + ": 지키는 사례가 없습니다");
        }
    }

    /// <summary>Directory.Build.props의 MSBuild 검사. 저장소 안(테스트 bin 아래)에 시험 프로젝트를 두고 검사 타깃만 돌린다.</summary>
    static string[] Policy(string name, string properties)
    {
        var dir = Repo.P("tools", "RepoTools.Tests", "bin", "policy-probe", name);
        Directory.CreateDirectory(dir);
        var project = Path.Combine(dir, "Probe.csproj");
        File.WriteAllText(project, $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>{properties}</PropertyGroup></Project>");
        var (_, output, error) = Proc.Capture("dotnet", ["msbuild", project, "-t:ProofmarkBuildPolicy", "-nologo", "-v:q"]);
        return [.. System.Text.RegularExpressions.Regex.Matches(output + error, @"PMB\d{3}").Select(m => m.Value).Distinct().Order(StringComparer.Ordinal)];
    }

    [TestMethod]
    public void BuildPolicyCatchesEveryOverride() =>
        CollectionAssert.AreEqual(new[] { "PMB001", "PMB002", "PMB003", "PMB004", "PMB005" },
            Policy("violating", "<LangVersion>14</LangVersion><TargetFramework>net10.0</TargetFramework><EnforceCodeStyleInBuild>false</EnforceCodeStyleInBuild><TreatWarningsAsErrors>false</TreatWarningsAsErrors><NoWarn>CS1591;IDE0028</NoWarn>"));

    [TestMethod]
    public void BuildPolicyAcceptsDefaultsAndRoslynComponents()
    {
        Assert.IsEmpty(Policy("defaults", "<NoWarn>CS1591</NoWarn>"));
        Assert.IsEmpty(Policy("roslyn-component", "<TargetFramework>netstandard2.0</TargetFramework><IsRoslynComponent>true</IsRoslynComponent>"));
        CollectionAssert.AreEqual(new[] { "PMB002" }, Policy("netstandard-runtime", "<TargetFramework>netstandard2.0</TargetFramework>"));
    }
}
