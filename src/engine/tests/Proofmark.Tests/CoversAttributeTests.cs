using System.Reflection;

namespace Proofmark.Tests;

/// <summary>
/// [Covers("req~이름~N")]은 property가 증명하는 요구사항을 표시한다(#89, `ADR 0004`, `ADR draft-product-identifiers`). 결과 파일과 리포트의
/// covers는 CLI 테스트(CoversTests)가 본다. 여기서는 특성 자체와, 특성이 property ID와 진단을 바꾸지 않는 것을 본다.
/// 초안 밖 가정: 생성자 인자 이름은 requirement, 속성은 Requirement다. 메서드에만, 여러 번 붙이고, 상속하지 않는다([Proposition]과 같다).
/// 0.1.0은 ID를 검사하지 않으므로 빈 문자열이나 형식이 틀린 문자열도 받은 그대로다.
/// </summary>
[TestClass]
public sealed class CoversAttributeTests
{
    [TestMethod]
    public void Covers_goes_on_methods_any_number_of_times_and_is_not_inherited()
    {
        var usage = typeof(CoversAttribute).GetCustomAttribute<AttributeUsageAttribute>()!;

        Assert.AreEqual(AttributeTargets.Method, usage.ValidOn);
        Assert.IsTrue(usage.AllowMultiple, "A property may prove several requirements.");
        Assert.IsFalse(usage.Inherited);
        Assert.IsTrue(typeof(CoversAttribute).IsSealed);
    }

    [TestMethod]
    [DataRow("req~order-total~1")]
    [DataRow("req~주문-총액~12")]
    [DataRow("")]
    [DataRow("  not an ID  ")]
    public void Requirement_is_the_string_given_verbatim(string requirement)
    {
        Assert.AreEqual(requirement, new CoversAttribute(requirement).Requirement);
    }

    const string Covered = """
        namespace Shop.Tests;

        public class OrderProperties
        {
            [Proposition]
            [Covers("req~order-total~1")]
            [Covers("req~order-total~1")]
            [Covers("")]
            public void P() => Prop.Check(d => throw new InvalidOperationException("always"));
        }
        """;

    /// <summary>[Covers]를 더해도 property ID는 그대로다. ID가 바뀌면 red 기록과 회귀 기억이 그 property를 잃는다. 겹친 표시와 빈 문자열도 진단이 없다(검사는 0.4.0).</summary>
    [TestMethod]
    public void Covers_does_not_change_the_property_ID_or_add_diagnostics()
    {
        var build = Sample.Compile(Covered);

        Assert.IsEmpty(build.ProofmarkDiagnostics, string.Join("\n", build.ProofmarkDiagnostics));
        using var sample = build.Load();
        CollectionAssert.AreEqual((string[])["Shop.Tests.OrderProperties.P"], build.AssertIntercepted());
        Assert.AreEqual("Shop.Tests.OrderProperties.P", sample.FailingId());
    }

    /// <summary>
    /// [Proposition] 없는 메서드의 [Covers]는 증명할 property가 없으므로 아무것도 싣지 않고, 빌드를 막지도 않는다. 요구사항 없는 property나
    /// property 없는 요구사항의 진단은 0.4.0의 analyzer가 한다.
    /// </summary>
    [TestMethod]
    public void Covers_without_a_proposition_compiles_without_errors()
    {
        var build = Sample.Compile("""
            namespace Shop.Tests;

            public class OrderTests
            {
                [Covers("req~order-total~1")]
                public void Example() { }

                [Covers("req~order-total~1")]
                public static void Helper(int x) { }
            }
            """);

        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        Assert.IsEmpty(build.ProofmarkDiagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error), string.Join("\n", build.ProofmarkDiagnostics));
    }
}
