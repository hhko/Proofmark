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

    /// <summary>
    /// 자료의 머리에는 그것을 읽을 형식의 이름이 적혀 있고, .NET은 그 이름의 형식을 만든다. 사용자의 형식이면 그 생성자가 돌지만, 부르는 쪽의 IL에는 이름이 없다. 고르지 않아도 되고, 골라서 돌지 않게 해도 된다.
    /// </summary>
    [TestMethod]
    [DataRow("Store.Reader, Read", "System.Resources.ResourceSet, System.Private.CoreLib")]
    [DataRow("Store.QuietReader, Read", "Store.Kept, Read")]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void A_type_that_only_a_resource_names_does_not_write_while_judging(string reader, string set)
    {
        var made = Directory.CreateTempSubdirectory("proofmark-resource-");
        try
        {
            var product = TestApps.Compile("Read", $$"""
                using System.Collections;
                using System.Globalization;
                using System.IO;
                using System.Resources;

                namespace Store;

                public static class Text { public static string? Of(string name) => new ResourceManager("Store.Texts", typeof(Text).Assembly).GetString(name, CultureInfo.InvariantCulture); }

                public class QuietReader(Stream from) : IResourceReader
                {
                    public IDictionaryEnumerator GetEnumerator() => new Hashtable { ["Items"] = "items" }.GetEnumerator();
                    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                    public void Close() => from.Dispose();
                    public void Dispose() => Close();
                }

                public sealed class Reader : QuietReader { public Reader(Stream from) : base(from) => Notes.Write(); }

                public sealed class Kept : ResourceSet { public Kept(IResourceReader from) : base(from) => Notes.Write(); }

                static class Notes { public static void Write() => File.WriteAllText(Path.Combine({{Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(made.FullName, quote: true)}}, System.Guid.NewGuid().ToString("N")), ""); }
                """, resources: ("Store.Texts.resources", Named(reader, set)));
            using var app = new FreshApp(TestFramework.MSTest, CodeOf(("reads", Check("""Assert.AreEqual("items", Store.Text.Of("Items"));"""))), added: new AddedAssembly("Read", product, IsProduct: true));

            AssertVerdict(app.Judge(), "reads", Expected.Rejected);
            Assert.IsNotEmpty(made.GetFiles(), "Precondition: this test sees the type run.");
            foreach (var file in made.GetFiles()) file.Delete();

            string[] chosen = [.. app.With().Properties.Where(p => p.LeftOut is null).Select(p => p.Id!)];
            if (chosen.Length > 0) app.Judge(chosen);
            Assert.IsEmpty(made.GetFiles(), "The property is chosen, and judging it writes files.");
        }
        finally
        {
            made.Delete(recursive: true);
        }
    }

    /// <summary>읽을 형식의 이름을 머리에 적은 자료: 표시, 판, 이름들의 길이, 이름 둘. 그 뒤는 읽는 형식이 정한다.</summary>
    static byte[] Named(string reader, string set)
    {
        using MemoryStream made = new(), names = new();
        using (var to = new BinaryWriter(names, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            to.Write(reader);
            to.Write(set);
        }

        using (var to = new BinaryWriter(made))
        {
            to.Write(ResourceManager.MagicNumber);
            to.Write(ResourceManager.HeaderVersionNumber);
            to.Write((int)names.Length);
            to.Write(names.ToArray());
        }

        return made.ToArray();
    }

    /// <summary>빌드가 .resx 하나에서 만들어 어셈블리에 넣는 자료.</summary>
    static byte[] Texts(string items)
    {
        using var made = new MemoryStream();
        using (var writer = new ResourceWriter(made)) writer.AddResource("Items", items);
        return made.ToArray();
    }
}
