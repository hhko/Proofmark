namespace Proofmark.Tests;

/// <summary>
/// 이름이 같은 두 라이브러리를 참조하는 쪽이 어떻게 가르는지. 참조하는 프로젝트에는 라이브러리를 불러오지 않아도 알 수 있게 그 property의 목록이 실린다. 그 라이브러리를 불러오지 않은 프로세스가 있으면,
/// CLI는 이름과 빌드 표지가 같은 목록을 이번 세션의 누군가 돌렸는지로 그 라이브러리가 돌았는지 정한다. 그러니 다른 빌드의 목록은 달라야 한다.
/// </summary>
[TestClass]
public sealed class LibraryVariantTests
{
    /// <summary>
    /// 폴더째 복사한 두 라이브러리는 이름, property ID, 참조가 모두 같고 본문만 다를 수 있다. 한쪽만 돌았는데 목록까지 같으면, 돌지 않은 쪽의 property도 증명되었다고 말하게 된다. 무엇으로 가를지(본문,
    /// 폴더)는 여기서 정하지 않는다.
    /// </summary>
    [TestMethod]
    public void Two_libraries_that_differ_only_in_a_body_carry_different_lists()
    {
        var (one, other) = (List("v1", "< 0"), List("v2", "< 1"));

        CollectionAssert.AreEqual(WithoutVariant(one), WithoutVariant(other), "Precondition: the two libraries have the same name and the same IDs.");
        Assert.AreNotEqual(one, other);
    }

    /// <summary><c>/repo/&lt;folder&gt;</c>에 둔 라이브러리의 어셈블리에 실린 제 목록. 첫 줄은 이름, 둘째 줄은 빌드 표지, 나머지는 ID다.</summary>
    static string List(string folder, string wrong)
    {
        var build = Sample.Compile(
        [
            ($"/repo/{folder}/Contract.cs", $$"""
                namespace Shop.Rates;

                public class TaxContract
                {
                    [Proposition]
                    public void Adds_tax() => Prop.Check(d => { if (d.Draw(Gen.Int(0, 9)) {{wrong}}) throw new InvalidOperationException("wrong"); });
                }
                """),
        ], "Shop.Rates");
        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        return build.Output.Assembly.GetAttributes()
            .Where(a => a.AttributeClass?.Name == "AssemblyMetadataAttribute" && a.ConstructorArguments[0].Value is "Proofmark.Propositions")
            .Select(a => (string)a.ConstructorArguments[1].Value!)
            .Single();
    }

    static List<string> WithoutVariant(string list) => [.. list.Split('\n').Where((_, line) => line != 1)];
}
