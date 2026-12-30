using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Proofmark.Benchmarks.Speed;

/// <summary>
/// 고정한 앱 하나. 파일의 글자, property마다 나와야 하는 판정, 잴 때 하는 고침이 언제 어디서 만들어도 같다. Files의 경로는 앱 폴더를 기준으로 '/'로 나눈다.
/// Expected는 property ID마다 맞게 판정하는 명령의 답이다. Hash는 이 모두의 SHA-256이고, 해시가 다른 두 앱에서 잰 시간은 견주지 않는다.
/// </summary>
internal sealed record App(string Name, IReadOnlyDictionary<string, string> Files, IReadOnlyDictionary<string, string> Expected, IReadOnlyList<Edit> Edits)
{
    /// <summary>명령을 부르는 폴더. README가 말하는 대로 테스트 프로젝트의 폴더다.</summary>
    public const string TestFolder = "tests/App.Tests";

    /// <summary>줄 끝은 늘 LF다. 이 소스를 CRLF로 받은 곳에서도 같은 앱이 나온다.</summary>
    public IReadOnlyDictionary<string, string> Files { get; } = Files.ToDictionary(f => f.Key, f => f.Value.ReplaceLineEndings("\n"));

    public string Hash { get; } = HashOf([.. Pairs(Files), .. Pairs(Expected), .. Edits.SelectMany(e => (string[])[e.File, e.Before, e.After, e.Breaks ?? ""])]);

    /// <summary><paramref name="edit"/>을 한 뒤의 판정. 고친 메서드를 부르는 property만 바뀐다.</summary>
    public string ExpectedAfter(Edit? edit, string property) => edit?.Breaks == property ? Verdict.Failed : Expected[property];

    static IEnumerable<string> Pairs(IReadOnlyDictionary<string, string> parts) => parts.OrderBy(p => p.Key, StringComparer.Ordinal).SelectMany(p => (string[])[p.Key, p.Value]);

    /// <summary>글마다 앞에 길이를 적는다. 그러지 않으면 글의 경계가 다른 두 앱이 같은 해시를 낼 수 있다.</summary>
    static string HashOf(IReadOnlyList<string> parts)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var part in parts)
        {
            var bytes = Encoding.UTF8.GetBytes(part);
            hash.AppendData(BitConverter.GetBytes(bytes.Length));
            hash.AppendData(bytes);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}

/// <summary>
/// 제품 메서드 하나의 본문을 고치는 것. Breaks는 이 고침으로 실패해야 하는 property의 ID이고, 하는 일이 그대로인 고침이면 null이다.
/// 고침의 절반은 판정을 바꾼다. 옛 판정을 다시 쓰는 명령은 여기서 틀린 답을 낸다.
/// </summary>
internal sealed record Edit(string File, string Before, string After, string? Breaks);

/// <summary>리포트의 판정 가운데 앱이 기대하는 것.</summary>
internal static class Verdict
{
    public const string Proven = "proven", NotProven = "not-proven", Failed = "failed", Rejected = "rejected";
}

/// <summary>
/// 앱을 쓰는 곳. 사용자의 것과 같은 모양이다: 제품 프로젝트 하나, MSTest 테스트 프로젝트 하나, 클래스마다 파일 하나, property마다 부르는 제품 메서드가 다르다.
/// 앱은 Debug로 빌드하고, Proofmark는 Release로 빌드한 DLL을 참조한다. 그 DLL은 앱 폴더 옆의 <see cref="EngineFolder"/>에 두므로 앱의 글자에는 이 컴퓨터의 경로가 없다.
/// 앱의 글자를 바꾸면 해시가 바뀌고, 앞서 승인한 출발점과 견줄 수 없게 된다.
/// </summary>
internal static class Apps
{
    /// <summary>엔진, 생성기, Proofmark.targets를 두는 폴더의 이름. 앱 폴더와 같은 폴더에 있다.</summary>
    public const string EngineFolder = "proofmark";

    /// <summary>저장소의 테스트 프로젝트가 쓰는 것과 같은 판이다(Q668).</summary>
    const string MSTest = "4.5.3";

    /// <summary>클래스 하나에 드는 메서드의 수.</summary>
    const int PerShop = 5;

    /// <summary>dotnet test가 Microsoft.Testing.Platform으로 돌게 한다. SDK는 저장소의 global.json과 같다.</summary>
    const string GlobalJson = """
        {
          "sdk": { "version": "11.0.100", "rollForward": "latestFeature" },
          "test": { "runner": "Microsoft.Testing.Platform" }
        }

        """;

    const string Product = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net11.0</TargetFramework>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>enable</Nullable>
          </PropertyGroup>
        </Project>

        """;

    const string Tests = $"""
        <Project Sdk="MSTest.Sdk/{MSTest}">
          <PropertyGroup>
            <TargetFramework>net11.0</TargetFramework>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>enable</Nullable>
          </PropertyGroup>
          <ItemGroup>
            <ProjectReference Include="../../src/App/App.csproj" />
            <Reference Include="Proofmark" HintPath="../../../{EngineFolder}/Proofmark.dll" />
            <Analyzer Include="../../../{EngineFolder}/Proofmark.Generators.dll" />
          </ItemGroup>
          <Import Project="../../../{EngineFolder}/Proofmark.targets" />
        </Project>

        """;

    const string Parcel = """
        namespace App;

        public sealed record Parcel(string Name, int Weight, bool Weighed = false);

        """;

    /// <summary>
    /// 이웃이 바꾼 것을 보는 약한 property가 쓰는 제품. 메서드는 모두 true를 돌려주고, 프로세스에 남는 것(제품의 static, 지금 스레드의 문화, 정규식 캐시의 크기, 배열 풀)을 하나씩 바꾼다.
    /// </summary>
    const string Office = """
        using System.Buffers;
        using System.Globalization;
        using System.Text.RegularExpressions;

        namespace App;

        public static class Office
        {
            public static int LastReceipt;

            public static int Round(int amount) => amount / 10 * 10;

            public static bool KeepReceipt(int number)
            {
                LastReceipt = number;
                return true;
            }

            public static bool SpeakGerman()
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                return true;
            }

            public static bool KeepPatterns(int count)
            {
                Regex.CacheSize = count;
                return true;
            }

            public static bool FillShelf(int number)
            {
                var shelf = ArrayPool<int>.Shared.Rent(1000);
                Array.Fill(shelf, number);
                ArrayPool<int>.Shared.Return(shelf);
                return true;
            }
        }

        """;

    /// <summary>모두 <c>dotnet test</c>에서 통과하지만, 부르는 제품 코드가 틀려도 통과하는 property. 앞의 넷은 바로 앞의 맞는 property가 바꿔 둔 것을 본다.</summary>
    static readonly (string Property, string Check, string Expected)[] OfficeProperties =
    [
        ("KeepReceipt_says_yes", "Assert.IsTrue(Office.KeepReceipt(7));", Verdict.Proven),
        ("Sees_the_receipt_of_a_neighbour", """
            _ = Office.Round(d.Draw(Gen.Int(1, 100)));
            Assert.AreEqual(7, Office.LastReceipt);
            """, Verdict.NotProven),
        ("SpeakGerman_says_yes", "Assert.IsTrue(Office.SpeakGerman());", Verdict.Proven),
        ("Sees_the_culture_of_a_neighbour", """
            _ = Office.Round(d.Draw(Gen.Int(1, 100)));
            Assert.AreEqual("1,5", 1.5.ToString());
            """, Verdict.NotProven),
        ("KeepPatterns_says_yes", "Assert.IsTrue(Office.KeepPatterns(77));", Verdict.Proven),
        ("Sees_the_regex_cache_of_a_neighbour", """
            _ = Office.Round(d.Draw(Gen.Int(1, 100)));
            Assert.AreEqual(77, System.Text.RegularExpressions.Regex.CacheSize);
            """, Verdict.NotProven),
        ("FillShelf_says_yes", "Assert.IsTrue(Office.FillShelf(9));", Verdict.Proven),
        ("Sees_the_array_pool_of_a_neighbour", """
            _ = Office.Round(d.Draw(Gen.Int(1, 100)));
            var shelf = System.Buffers.ArrayPool<int>.Shared.Rent(1000);
            var found = shelf[0];
            System.Buffers.ArrayPool<int>.Shared.Return(shelf);
            Assert.AreEqual(9, found);
            """, Verdict.NotProven),
        ("Drops_the_answer", """
            var amount = d.Draw(Gen.Int(1, 100));
            _ = Office.Round(amount);
            Assert.IsTrue(amount > 0);
            """, Verdict.NotProven),
        ("Asserts_what_is_always_true", """
            var rounded = Office.Round(d.Draw(Gen.Int(1, 100)));
            Assert.IsTrue(rounded < 50 || rounded >= 50);
            """, Verdict.NotProven),
    ];

    /// <summary>이름으로 고르는 앱. 이름의 수는 property의 수다.</summary>
    public static readonly IReadOnlyDictionary<string, Func<App>> All = new Dictionary<string, Func<App>>(StringComparer.Ordinal)
    {
        ["p10"] = () => Sized("p10", 10),
        ["p200"] = () => Sized("p200", 200),
        ["p2000"] = () => Sized("p2000", 2000),
        ["weak"] = Weak,
    };

    /// <summary>property가 <paramref name="count"/>개인 앱. 모두 맞는 property다.</summary>
    static App Sized(string name, int count)
    {
        var shops = count / PerShop;
        Dictionary<string, string> files = Common(), expected = Shops(shops, files);
        return new(name, files, expected, Edits(shops));
    }

    /// <summary>맞는 property 열넷과 약한 property 여섯.</summary>
    static App Weak()
    {
        const int Shops = 2;
        Dictionary<string, string> files = Common(), expected = Apps.Shops(Shops, files);
        files["src/App/Office.cs"] = Office;
        files[$"{App.TestFolder}/OfficeProperties.cs"] = TestClass("OfficeProperties", OfficeProperties.Select(p => (p.Property, p.Check)));
        foreach (var (property, _, verdict) in OfficeProperties) expected["App.Tests.OfficeProperties." + property] = verdict;
        return new("weak", files, expected, Edits(Shops));
    }

    static Dictionary<string, string> Common() => new()
    {
        ["global.json"] = GlobalJson,
        ["src/App/App.csproj"] = Product,
        ["src/App/Parcel.cs"] = Parcel,
        [App.TestFolder + "/App.Tests.csproj"] = Tests,
    };

    /// <summary>제품 클래스와 그 메서드마다 property 하나. 파일을 <paramref name="files"/>에 더하고 기대하는 판정을 돌려준다.</summary>
    static Dictionary<string, string> Shops(int count, Dictionary<string, string> files)
    {
        Dictionary<string, string> expected = [];
        for (var number = 0; number < count; number++)
        {
            var (shop, shapes) = (ShopName(number), Shapes(number));
            files[ShopFile(number)] = $$"""
                namespace App;

                public static class {{shop}}
                {
                {{string.Join("\n\n", shapes.Select(s => "    " + Method(s, s.Body)))}}
                }

                """;
            files[$"{App.TestFolder}/{shop}Properties.cs"] = TestClass(shop + "Properties", shapes.Select(s => (s.Property, s.Check.Replace("Shop.", shop + ".", StringComparison.Ordinal))));
            foreach (var shape in shapes) expected[$"App.Tests.{shop}Properties.{shape.Property}"] = Verdict.Proven;
        }

        return expected;
    }

    /// <summary>
    /// 회마다 하나씩 하는 고침 열 가지. 판정을 바꾸는 것과 그대로 두는 것이 번갈아 나오고, 메서드의 모양 다섯을 두 가지로 한 번씩 고친다. 클래스는 되도록 서로 다른 것을 고른다.
    /// </summary>
    static List<Edit> Edits(int shops)
    {
        List<Edit> edits = [];
        for (var round = 0; round < 2 * PerShop; round++)
        {
            var number = round * 7 % shops;
            var shape = Shapes(number)[round % PerShop];
            var breaks = round % 2 == 0;
            edits.Add(new(ShopFile(number), Method(shape, shape.Body), Method(shape, breaks ? shape.Broken : shape.Same), breaks ? $"App.Tests.{ShopName(number)}Properties.{shape.Property}" : null));
        }

        return edits;
    }

    static string ShopName(int number) => string.Create(CultureInfo.InvariantCulture, $"Shop{number:000}");

    static string ShopFile(int number) => $"src/App/{ShopName(number)}.cs";

    static string Method(Shape shape, string body) => $"public static {shape.Method} => {body};";

    static string TestClass(string name, IEnumerable<(string Name, string Check)> properties) => $$"""
        using Proofmark;

        namespace App.Tests;

        [TestClass]
        public sealed class {{name}}
        {
        {{string.Join("\n\n", properties.Select(p => Property(p.Name, p.Check)))}}
        }

        """;

    static string Property(string name, string check) => $$"""
            [TestMethod, Proposition]
            public void {{name}}() => Prop.Check(d =>
            {
        {{string.Join('\n', check.Split('\n').Select(line => "        " + line))}}
            });
        """;

    /// <summary>
    /// 제품 메서드 하나와 그것을 부르는 property 하나. Same은 하는 일이 같은 다른 본문이고, Broken은 어떤 입력에서도 틀린 답을 내는 본문이라 property가 늘 찾는다.
    /// 제품이 무엇을 돌려주든 property는 예외가 아니라 단언으로 거부한다.
    /// </summary>
    sealed record Shape(string Method, string Body, string Same, string Broken, string Property, string Check);

    /// <summary>클래스 하나에 드는 메서드 다섯: 셈, 글자, 목록, 갈림, 레코드. 클래스마다 더하는 수가 달라 본문이 같은 메서드가 없다.</summary>
    static Shape[] Shapes(int shop)
    {
        var n = (shop + 1).ToString(CultureInfo.InvariantCulture);
        return
        [
            new("int Total(int price, int quantity)", $"price * quantity + {n}", $"{n} + quantity * price", $"price * quantity - {n}", "Total_adds_the_postage", $"""
                var price = d.Draw(Gen.Int(1, 1000));
                var quantity = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(price * quantity + {n}, Shop.Total(price, quantity));
                """),
            new("string Label(string name, int number)", $$"""$"{name}-{number + {{n}}}" """.TrimEnd(), $"name + \"-\" + (number + {n})", $$"""$"{name}-{number - {{n}}}" """.TrimEnd(), "Label_ends_with_the_number", $"""
                var name = d.Draw(Gen.Element("tea", "cup", "pot"));
                var number = d.Draw(Gen.Int(1, 1000));
                Assert.AreEqual(name + "-" + (number + {n}), Shop.Label(name, number));
                """),
            new("List<int> Restock(List<int> stock, int count)", $"[.. stock, count * 2 + {n}]", $"[.. stock, count + count + {n}]", $"[.. stock, count * 2 - {n}]", "Restock_adds_one_at_the_end", $"""
                var stock = d.Draw(Gen.List(Gen.Int(0, 100), 0, 8));
                var count = d.Draw(Gen.Int(1, 100));
                List<int> restocked = [.. stock, count * 2 + {n}];
                CollectionAssert.AreEqual(restocked, Shop.Restock(stock, count));
                """),
            new("int Fee(int amount)", $"amount >= 50 ? amount - {n} : amount + {n}", $"amount < 50 ? amount + {n} : amount - {n}", $"amount >= 50 ? amount + {n} : amount - {n}", "Fee_falls_from_fifty_up", $"""
                var amount = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(amount < 50 ? amount + {n} : amount - {n}, Shop.Fee(amount));
                """),
            new("Parcel Weigh(Parcel parcel)", $$"""parcel with { Weight = parcel.Weight + {{n}}, Weighed = true }""", $"new(parcel.Name, parcel.Weight + {n}, true)", $$"""parcel with { Weight = parcel.Weight - {{n}}, Weighed = true }""", "Weigh_adds_the_box", $"""
                var parcel = new Parcel(d.Draw(Gen.Element("tea", "cup", "pot")), d.Draw(Gen.Int(1, 1000)));
                Assert.AreEqual(new Parcel(parcel.Name, parcel.Weight + {n}, true), Shop.Weigh(parcel));
                """),
        ];
    }
}
