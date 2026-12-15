using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Proofmark.Generators;

namespace Proofmark.Tests;

/// <summary>
/// 소스 생성기가 [Proposition] 메서드마다 property ID를 만든다(`ADR draft-product-identifiers`).
/// ID는 네임스페이스를 포함한 형식 이름과 메서드 이름이고, 이름이 바뀌면 바뀌며, 본문과 위치가 바뀌어도 그대로다.
/// </summary>
[TestClass]
public sealed partial class GeneratorTests
{
    static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p)),
        MetadataReference.CreateFromFile(typeof(Prop).Assembly.Location),
    ];

    sealed record Registration(string FileName, string Member, int FirstLine, int LastLine, string Id);

    [GeneratedRegex("""Register\("(?<file>[^"]*)", "(?<member>[^"]*)", (?<first>\d+), (?<last>\d+), "(?<id>[^"]*)"\)""")]
    private static partial Regex RegisterCall();

    /// <summary>소스 하나에 생성기를 돌려, 생성된 코드가 컴파일되는지 보고 등록 호출을 읽는다.</summary>
    static List<Registration> Generate(string source, string path = "/repo/tests/Props.cs")
    {
        // 생성된 코드도 같은 언어 버전으로 파싱해야 컴파일에 함께 넣을 수 있다.
        var parse = new CSharpParseOptions(LanguageVersion.Preview);
        var tree = CSharpSyntaxTree.ParseText("using System.Threading.Tasks;\nusing Proofmark;\n" + source, parse, path);
        var compilation = CSharpCompilation.Create("Sample", [tree], References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create([new PropositionGenerator().AsSourceGenerator()], parseOptions: parse)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorErrors);

        Assert.IsEmpty(generatorErrors, string.Join("\n", generatorErrors));
        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.IsEmpty(errors, string.Join("\n", errors));

        var generated = string.Concat(driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()));
        return
        [
            .. RegisterCall().Matches(generated).Select(m => new Registration(
                m.Groups["file"].Value, m.Groups["member"].Value, int.Parse(m.Groups["first"].Value), int.Parse(m.Groups["last"].Value), m.Groups["id"].Value)),
        ];
    }

    /// <summary>여러 파일을 함께 컴파일해 생성기가 낸 진단을 돌려준다.</summary>
    static List<Diagnostic> GeneratorDiagnostics(params (string Path, string Source)[] files)
    {
        var parse = new CSharpParseOptions(LanguageVersion.Preview);
        var trees = files.Select(f => CSharpSyntaxTree.ParseText("using Proofmark;\n" + f.Source, parse, f.Path)).ToList();
        var compilation = CSharpCompilation.Create("Sample", trees, References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var result = CSharpGeneratorDriver.Create([new PropositionGenerator().AsSourceGenerator()], parseOptions: parse).RunGenerators(compilation).GetRunResult();
        return [.. result.Diagnostics];
    }

    static string PropertiesIn(string ns, string blankLines = "") => $$"""
        namespace {{ns}};
        {{blankLines}}
        public class Properties
        {
            [Proposition]
            public void Total() => Prop.Check(d => { });
        }
        """;

    /// <summary>
    /// 실행할 때 Prop.Check는 파일 이름, 메서드 이름, 줄 번호로 ID를 찾는다. 폴더만 다르고 이름이 같은 파일 둘에 같은 이름의 메서드가
    /// 겹치는 줄에 있으면 어느 property인지 가를 수 없으므로, 다른 property의 seed와 이름으로 증거가 남지 않게 빌드를 막는다.
    /// </summary>
    [TestMethod]
    public void Same_file_name_member_and_lines_in_two_folders_fail_the_build()
    {
        var diagnostics = GeneratorDiagnostics(("/repo/tests/Orders/Properties.cs", PropertiesIn("Shop.Orders")), ("/repo/tests/Carts/Properties.cs", PropertiesIn("Shop.Carts")));

        var error = diagnostics.Single();
        Assert.AreEqual("PMG001", error.Id);
        Assert.AreEqual(DiagnosticSeverity.Error, error.Severity);
        StringAssert.Contains(error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), "Shop.Orders.Properties.Total");
        StringAssert.Contains(error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), "Shop.Carts.Properties.Total");
    }

    [TestMethod]
    public void Same_file_name_and_member_on_lines_that_do_not_overlap_build()
    {
        var diagnostics = GeneratorDiagnostics(
            ("/repo/tests/Orders/Properties.cs", PropertiesIn("Shop.Orders")),
            ("/repo/tests/Carts/Properties.cs", PropertiesIn("Shop.Carts", "\n\n\n\n\n\n\n\n\n")));

        Assert.IsEmpty(diagnostics);
    }

    static string IdOf(string source, string member = "P", string path = "/repo/tests/Props.cs") =>
        Generate(source, path).Single(r => r.Member == member).Id;

    const string Basic = """
        namespace Shop.Tests;

        public class OrderProperties
        {
            [Proposition]
            public void P() => Prop.Check(d => { });
        }
        """;

    [TestMethod]
    public void ID_is_the_full_type_name_and_the_method_name()
    {
        Assert.AreEqual("Shop.Tests.OrderProperties.P", IdOf(Basic));
    }

    [TestMethod]
    public void Nested_and_generic_types_are_spelled_out()
    {
        const string source = """
            namespace Shop.Tests;

            public class Outer
            {
                public class Inner<T>
                {
                    [Proposition]
                    public void P() => Prop.Check(d => { });
                }
            }
            """;

        Assert.AreEqual("Shop.Tests.Outer+Inner`1.P", IdOf(source));
    }

    [TestMethod]
    public void Parameters_join_the_ID_only_when_there_are_any()
    {
        const string source = """
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                public void P(int count, string name) => Prop.Check(d => { });
            }
            """;

        Assert.AreEqual("Shop.Tests.OrderProperties.P(System.Int32,System.String)", IdOf(source));
    }

    [TestMethod]
    public void Explicit_ID_replaces_the_generated_one()
    {
        Assert.AreEqual("orders.total", IdOf(Basic.Replace("[Proposition]", """[Proposition(Id = "orders.total")]""")));
    }

    [TestMethod]
    public void Methods_without_the_attribute_get_no_ID()
    {
        Assert.IsEmpty(Generate(Basic.Replace("[Proposition]", "")));
    }

    [TestMethod]
    public void Registration_covers_the_lines_of_the_method_in_the_file()
    {
        var registration = Generate(Basic, "/repo/tests/Props.cs").Single();

        Assert.AreEqual("Props.cs", registration.FileName);
        // 머리에 using 두 줄을 붙이므로 특성을 포함한 메서드 선언은 7~8행이다. Prop.Check는 8행에서 불린다.
        Assert.AreEqual(7, registration.FirstLine);
        Assert.AreEqual(8, registration.LastLine);
    }

    public static IEnumerable<object[]> ChangesThatKeepTheId() =>
    [
        ["body edited", Basic.Replace("d => { }", "d => { d.Draw(Gen.Int(0, 9)); }"), "/repo/tests/Props.cs"],
        ["lines added above", "\n\n// moved down\n\n" + Basic, "/repo/tests/Props.cs"],
        ["file renamed and moved", Basic, "/elsewhere/Renamed.cs"],
        ["another method placed before it", Basic.Replace("    [Proposition]", "    public void Before() { }\n\n    [Proposition]"), "/repo/tests/Props.cs"],
        ["overload added", Basic.Replace("public void P() =>", "public void P(int x) => Prop.Check(d => { });\n\n    [Proposition]\n    public void P() =>"), "/repo/tests/Props.cs"],
        ["another attribute added", Basic.Replace("[Proposition]", "[System.Obsolete]\n    [Proposition]"), "/repo/tests/Props.cs"],
        ["made async", Basic.Replace("public void P() => Prop.Check(d => { });", "public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask);"), "/repo/tests/Props.cs"],
        ["made static", Basic.Replace("public void P()", "public static void P()"), "/repo/tests/Props.cs"],
    ];

    [TestMethod]
    [DynamicData(nameof(ChangesThatKeepTheId))]
    public void ID_stays_when(string change, string source, string path)
    {
        // 오버로드를 더하면 이름이 P인 property가 둘이 되므로, 원래 ID가 그대로 남아 있는지 본다.
        CollectionAssert.Contains(Generate(source, path).Select(r => r.Id).ToList(), IdOf(Basic), change);
    }

    public static IEnumerable<object[]> ChangesThatChangeTheId() =>
    [
        ["method renamed", Basic.Replace("void P()", "void Q()"), "Q"],
        ["class renamed", Basic.Replace("class OrderProperties", "class CartProperties"), "P"],
        ["namespace changed", Basic.Replace("namespace Shop.Tests;", "namespace Store.Tests;"), "P"],
        ["moved into a nested class", Basic.Replace("    [Proposition]\n    public void P() => Prop.Check(d => { });", "    public class Inner\n    {\n        [Proposition]\n        public void P() => Prop.Check(d => { });\n    }"), "P"],
        ["parameters added", Basic.Replace("void P()", "void P(int x)"), "P"],
    ];

    [TestMethod]
    [DynamicData(nameof(ChangesThatChangeTheId))]
    public void ID_changes_when(string change, string source, string member)
    {
        Assert.AreNotEqual(IdOf(Basic), IdOf(source, member), change);
    }

    [TestMethod]
    public void Explicit_ID_survives_a_rename()
    {
        var fixedId = Basic.Replace("[Proposition]", """[Proposition(Id = "orders.total")]""");

        Assert.AreEqual(IdOf(fixedId), IdOf(fixedId.Replace("void P()", "void Q()").Replace("class OrderProperties", "class CartProperties"), "Q"));
    }
}
