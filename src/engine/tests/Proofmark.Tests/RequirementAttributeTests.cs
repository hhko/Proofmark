using System.Reflection;

namespace Proofmark.Tests;

/// <summary>
/// [Requirement("req~이름~N")]은 property가 증명하는 요구사항을 표시한다(#89, `ADR 0004`, `ADR 0022`). 결과 파일과 리포트의
/// covers는 CLI 테스트(RequirementTests)가 본다. 여기서는 특성 자체와, 특성이 property ID와 진단을 바꾸지 않는 것을 본다.
/// 초안 밖 가정: 생성자 인자 이름은 requirement, 속성은 Requirement다. 메서드에만, 여러 번 붙이고, 상속하지 않는다([Proposition]과 같다).
/// 0.1.0은 ID를 검사하지 않으므로 빈 문자열이나 형식이 틀린 문자열도 받은 그대로다.
/// </summary>
[TestClass]
public sealed class RequirementAttributeTests
{
    [TestMethod]
    public void Requirement_goes_on_methods_any_number_of_times_and_is_not_inherited()
    {
        var usage = typeof(RequirementAttribute).GetCustomAttribute<AttributeUsageAttribute>()!;

        Assert.AreEqual(AttributeTargets.Method, usage.ValidOn);
        Assert.IsTrue(usage.AllowMultiple, "A property may prove several requirements.");
        Assert.IsFalse(usage.Inherited);
        Assert.IsTrue(typeof(RequirementAttribute).IsSealed);
    }

    [TestMethod]
    [DataRow("req~order-total~1")]
    [DataRow("req~주문-총액~12")]
    [DataRow("")]
    [DataRow("  not an ID  ")]
    public void Requirement_is_the_string_given_verbatim(string requirement)
    {
        Assert.AreEqual(requirement, new RequirementAttribute(requirement).Requirement);
    }

    const string Covered = """
        namespace Shop.Tests;

        public class OrderProperties
        {
            [Proposition]
            [Requirement("req~order-total~1")]
            [Requirement("req~order-total~1")]
            [Requirement("")]
            public void P() => Prop.Check(d => throw new InvalidOperationException("always"));
        }
        """;

    /// <summary>[Requirement]을 더해도 property ID는 그대로다. ID가 바뀌면 red 기록과 회귀 기억이 그 property를 잃는다. 겹친 표시와 빈 문자열도 진단이 없다(검사는 0.4.0).</summary>
    [TestMethod]
    public void Requirement_does_not_change_the_property_ID_or_add_diagnostics()
    {
        var build = Sample.Compile(Covered);

        Assert.IsEmpty(build.ProofmarkDiagnostics, string.Join("\n", build.ProofmarkDiagnostics));
        using var sample = build.Load();
        CollectionAssert.AreEqual((string[])["Shop.Tests.OrderProperties.P"], build.AssertIntercepted());
        Assert.AreEqual("Shop.Tests.OrderProperties.P", sample.FailingId());
    }

    const string PropsWithPartial = """
        namespace Shop.Tests;

        public partial class OrderProperties
        {
            [Proposition]
            [Requirement(Requirements.Total)]
            public void P() => Prop.Check(d => throw new InvalidOperationException("always"));

            [Proposition]
            public partial void Q();
        }
        """;

    static string RequirementsFile(string total) => $$"""
        namespace Shop.Tests;

        public static class Requirements
        {
            public const string Total = "{{total}}";
        }
        """;

    static string PartialImplementation(string covers) => $$"""
        namespace Shop.Tests;

        public partial class OrderProperties
        {
            {{covers}}
            public partial void Q() => Prop.Check(d => throw new InvalidOperationException("always"));
        }
        """;

    /// <summary>
    /// 같은 드라이버로 다시 돌리는 IDE와 증분 빌드에서, [Proposition] 메서드가 있는 파일은 그대로이고 다른 파일만 바뀌어도 covers가 따라온다:
    /// 상수를 둔 파일의 리비전을 올리거나, 부분 메서드의 다른 쪽 파일에 [Requirement]을 더하면 생성된 코드가 새 값을 싣는다. 낡은 출력을 다시 쓰면
    /// 리포트가 이미 바뀐 연결을 보인다(#89 구현의 확인하지 않은 가정).
    /// </summary>
    [TestMethod]
    public void Driver_run_again_after_edits_in_other_files_keeps_covers_current()
    {
        const string PropsPath = "/repo/tests/OrderProperties.cs";
        const string RequirementsPath = "/repo/tests/Requirements.cs";
        const string ImplementationPath = "/repo/tests/OrderProperties.Q.cs";
        var compilation = Sample.Compilation(
            [(PropsPath, PropsWithPartial), (RequirementsPath, RequirementsFile("req~order-total~1")), (ImplementationPath, PartialImplementation(""))]);
        var (driver, build) = Sample.Run(Sample.Driver(), compilation);
        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        StringAssert.Contains(build.GeneratedText, "\"req~order-total~1\"", "Precondition: the first run carries the constant.");

        var raised = compilation.ReplaceSyntaxTree(compilation.SyntaxTrees.Single(t => t.FilePath == RequirementsPath),
            Sample.Parse(RequirementsFile("req~order-total~2"), RequirementsPath));
        (driver, build) = Sample.Run(driver, raised);

        StringAssert.Contains(build.GeneratedText, "\"req~order-total~2\"", "The constant's revision was raised in another file.\n" + build.GeneratedText);
        Assert.DoesNotContain("\"req~order-total~1\"", build.GeneratedText, build.GeneratedText);

        var covered = raised.ReplaceSyntaxTree(raised.SyntaxTrees.Single(t => t.FilePath == ImplementationPath),
            Sample.Parse(PartialImplementation("[Requirement(\"req~partial~1\")]"), ImplementationPath));
        (_, build) = Sample.Run(driver, covered);

        StringAssert.Contains(build.GeneratedText, "\"req~partial~1\"", "[Requirement] was added to the implementation part in another file.\n" + build.GeneratedText);
    }

    /// <summary>
    /// [Proposition] 없는 메서드의 [Requirement]은 증명할 property가 없으므로 아무것도 싣지 않고, 빌드를 막지도 않는다. 요구사항 없는 property나
    /// property 없는 요구사항의 진단은 0.4.0의 analyzer가 한다.
    /// </summary>
    [TestMethod]
    public void Requirement_without_a_proposition_compiles_without_errors()
    {
        var build = Sample.Compile("""
            namespace Shop.Tests;

            public class OrderTests
            {
                [Requirement("req~order-total~1")]
                public void Example() { }

                [Requirement("req~order-total~1")]
                public static void Helper(int x) { }
            }
            """);

        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        Assert.IsEmpty(build.ProofmarkDiagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error), string.Join("\n", build.ProofmarkDiagnostics));
    }
}
