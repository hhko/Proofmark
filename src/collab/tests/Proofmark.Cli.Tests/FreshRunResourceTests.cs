using System.Resources;
using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// .resx의 글을 쓰는 제품은 새 프로세스에서도 제 글을 찾는다. 판정은 고친 제품을 다른 폴더에서 불러온다. 고치면서 어셈블리에 든 자료를 잃거나 번역(위성 어셈블리)을 고친 제품의 옆에서만 찾으면, 맞는 property가 혼자서는 떨어지거나 다른 말로 답한다.
/// 어느 멤버까지 고르는지는 <see cref="ClosedCodeLibraryTests"/>가 본다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunResourceTests
{
    const string Bills = ClosedCodeLibraryTests.Strings + """
        namespace Store
        {
            public static class Bill
            {
                public static string Items(int count) => string.Format(System.Globalization.CultureInfo.InvariantCulture, Strings.Items, count);
            }
        }
        """;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void A_text_from_resources_is_found_in_every_language()
    {
        // 화면의 문화권은 이 컴퓨터의 것이다. 어디서 돌려도 같게 property가 정한다. ko-KR의 글은 없으므로 ko의 것을 쓴다.
        static string Says(string culture, string text) => Check($"CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(\"{culture}\"); Assert.AreEqual(x + \"{text}\", Store.Bill.Items(x));");
        (string Id, string Members)[] properties = [("its own", Says("", " items")), ("translated", Says("ko-KR", "개"))];
        using var app = new FreshApp(TestFramework.MSTest, CodeOf(properties), added:
        [
            new("Bills", TestApps.Compile("Bills", Bills, resources: ("Store.Strings.resources", Texts("{0} items"))), IsProduct: true),
            new("Bills.resources", TestApps.Compile("Bills.resources", "[assembly: System.Reflection.AssemblyCulture(\"ko\")]", resources: ("Store.Strings.ko.resources", Texts("{0}개"))), IsProduct: false, IsPackage: true, Culture: "ko"),
        ]);

        var verdicts = app.Judge();
        foreach (var (id, _) in properties) AssertVerdict(verdicts, id, Expected.Rejected);
        foreach (var property in app.With().Properties) Assert.IsNull(property.LeftOut, property.Id);
    }

    /// <summary>빌드가 .resx 하나에서 만들어 어셈블리에 넣는 자료.</summary>
    static byte[] Texts(string items)
    {
        using var made = new MemoryStream();
        using (var writer = new ResourceWriter(made)) writer.AddResource("Items", items);
        return made.ToArray();
    }
}
