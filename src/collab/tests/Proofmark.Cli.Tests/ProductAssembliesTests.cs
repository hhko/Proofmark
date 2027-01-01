namespace Proofmark.Cli.Tests;

/// <summary>
/// 틀리게 할 제품의 파일을 고르는 일(<see cref="ProductAssemblies"/>) 가운데 명령 시험에서 만들기 어려운 것 하나.
/// 초안 밖 가정(테스트 에이전트): 읽지 못한 것은 <see cref="IOException"/>으로 알린다. 부르는 쪽(<see cref="JudgedBuilds"/>)이 이미 그것을 그 앱의 no-result로 바꾼다.
/// </summary>
[TestClass]
public sealed class ProductAssembliesTests
{
    /// <summary>다른 프로그램(백신, 빌드)이 제품 하나를 잠깐 잡고 있다. 나머지 제품만으로 판정하면, 틀리게 하지 않은 제품이 있는데도 모두 거부했다고 할 수 있다.</summary>
    [TestMethod]
    public void A_product_that_cannot_be_read_now_is_not_left_aside()
    {
        var folder = Directory.CreateTempSubdirectory("proofmark-products-");
        try
        {
            var held = Path.Combine(folder.FullName, "Store.dll");
            File.WriteAllBytes(Path.Combine(folder.FullName, "Shop.dll"), TestApps.ShopImage);
            File.WriteAllBytes(held, TestApps.Compile("Store", "namespace Store;\npublic static class Shelf { public static int Count(int x) => x; }"));
            HashSet<string> tools = [];
            TestApp app = new(folder.FullName, "App.Tests", ["App.Tests.dll", "Shop.dll", "Store.dll"]);
            CollectionAssert.AreEqual(new[] { "Shop.dll", "Store.dll" }, ProductAssemblies.Of(app, tools).Files.ToArray(), "Precondition: both are products.");

            using var holding = new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.Throws<IOException>(() => ProductAssemblies.Of(app, tools));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
