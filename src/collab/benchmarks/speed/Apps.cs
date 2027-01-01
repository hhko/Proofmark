using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Proofmark.Benchmarks.Speed;

/// <summary>
/// 고정한 앱 하나. 파일의 글자, 테스트마다 나와야 하는 답, 잴 때 하는 고침이 언제 어디서 만들어도 같다. Files의 경로는 앱 폴더를 기준으로 '/'로 나눈다.
/// Expected는 property ID마다 맞게 판정하는 명령의 답이다. Hash는 이 모두의 SHA-256이고, 해시가 다른 두 앱에서 잰 시간은 견주지 않는다.
/// </summary>
/// <param name="Edits">제품 메서드 하나의 본문을 고치는 것.</param>
/// <param name="TestEdits">테스트 프로젝트의 메서드 하나의 본문을 고치는 것. 시간을 재는 앱에서는 property의 본문이다.</param>
/// <param name="PlainEdits">보통 테스트 하나의 본문을 고치는 것. 보통 테스트의 시간까지 재는 앱에만 있다.</param>
/// <param name="Plain">property가 아닌 보통 테스트의 ID마다 passed 또는 failed. 리포트에는 나오지 않고 종료 코드로만 안다.</param>
/// <param name="Timed">시간을 재는 앱인가. 아니면 답이 맞는지만 본다.</param>
/// <param name="Stub">모든 제품 메서드가 기본값만 돌려주는 제품의 파일. 이것으로 바꾸면 모든 property가 단언으로 떨어져 red 기록을 만들 수 있다. 약한 property나 보통 테스트가 있는 앱에는 없다. 재는 앱이 아니므로 해시에 들지 않는다.</param>
internal sealed record App(string Name, IReadOnlyDictionary<string, string> Files, IReadOnlyDictionary<string, string> Expected, IReadOnlyList<Edit> Edits, IReadOnlyList<Edit> TestEdits, IReadOnlyList<Edit> PlainEdits,
    IReadOnlyDictionary<string, string> Plain, bool Timed = true, IReadOnlyDictionary<string, string>? Stub = null)
{
    /// <summary>명령을 부르는 폴더. README가 말하는 대로 테스트 프로젝트의 폴더다.</summary>
    public const string TestFolder = "tests/App.Tests";

    /// <summary>줄 끝은 늘 LF다. 이 소스를 CRLF로 받은 곳에서도 같은 앱이 나온다.</summary>
    public IReadOnlyDictionary<string, string> Files { get; } = Files.ToDictionary(f => f.Key, f => f.Value.ReplaceLineEndings("\n"));

    public string Hash { get; } =
        HashOf([.. Pairs(Files), .. Pairs(Expected), .. Pairs(Plain), .. Edits.Concat(TestEdits).Concat(PlainEdits).SelectMany(e => (string[])[e.File, e.Before, e.After, string.Join('\n', Pairs(e.Changes))])]);

    /// <summary><paramref name="edit"/>을 한 뒤의 답. 고친 메서드에 닿는 테스트만 바뀐다.</summary>
    public string ExpectedAfter(Edit? edit, string test) => edit?.Changes.GetValueOrDefault(test) ?? Expected.GetValueOrDefault(test) ?? Plain[test];

    /// <summary><paramref name="edit"/>을 한 뒤에 떨어지는 보통 테스트가 있는가. 그러면 어떤 명령이든 실패(1)로 끝나야 한다.</summary>
    public bool FailsPlainTest(Edit? edit) => Plain.Keys.Any(test => ExpectedAfter(edit, test) == Verdict.Failed);

    /// <summary>명령 없이 dotnet test만 돌렸을 때의 종료 코드. 2는 떨어진 테스트가 있다는 뜻이다. 빌드가 깨지면 1이다.</summary>
    public int DotnetExit(Edit? edit) => Expected.Keys.Concat(Plain.Keys).Any(test => ExpectedAfter(edit, test) == Verdict.Failed) ? 2 : 0;

    /// <summary>고른 앱으로는 보지 못하는 것. 기록에 적지 않으면, 재지 않은 것이 문제없는 것으로 읽힌다.</summary>
    public static IEnumerable<string> NotSeen(IReadOnlyList<App> apps)
    {
        if (!apps.Any(app => app.Expected.Values.Contains(Verdict.NotProven))) yield return "the app with weak properties was not measured, so a command that proves without trying wrong code would not be noticed";
        if (apps.All(app => app.Plain.Count == 0)) yield return "no app with plain tests was measured, so a command that leaves out tests that are not properties would not be noticed";
        if (!apps.Any(app => app.Timed && app.Plain.Count > 0)) yield return "no app with plain tests was timed, so nothing here says when a command ends in a project that also has tests that are not properties (measure mixed)";
    }

    static IEnumerable<string> Pairs(IReadOnlyDictionary<string, string> parts) => parts.OrderBy(p => p.Key, StringComparer.Ordinal).SelectMany(p => (string[])[p.Key, p.Value]);

    /// <summary>글마다 앞에 길이를 적는다. 그러지 않으면 글의 경계가 다른 두 앱이 같은 해시를 낼 수 있다. 줄 끝은 앱을 쓸 때처럼 LF로 본다.</summary>
    static string HashOf(IReadOnlyList<string> parts)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var part in parts)
        {
            var bytes = Encoding.UTF8.GetBytes(part.ReplaceLineEndings("\n"));
            hash.AppendData(BitConverter.GetBytes(bytes.Length));
            hash.AppendData(bytes);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}

/// <summary>
/// 메서드 하나의 본문을 고치는 것. Changes는 이 고침으로 답이 바뀌는 테스트의 ID마다 새 답이고, 하는 일이 그대로인 고침이면 비어 있다.
/// 고침의 절반은 답을 바꾼다. 옛 판정을 다시 쓰는 명령은 여기서 틀린 답을 낸다.
/// </summary>
/// <param name="Property">이 고침이 본문을 고치는 property의 ID. 뜻이 그대로여도 본문이 달라지므로 그 property의 red 기록은 낡는다. 제품이나 보통 테스트를 고치는 것이면 null이다.</param>
internal sealed record Edit(string File, string Before, string After, IReadOnlyDictionary<string, string> Changes, string? Property = null);

/// <summary>리포트의 판정 가운데 앱이 기대하는 것. Passed는 리포트에 나오지 않는, 보통 테스트의 답이다.</summary>
internal static class Verdict
{
    public const string Proven = "proven", NotProven = "not-proven", Failed = "failed", Rejected = "rejected", Passed = "passed";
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
    /// 이웃이 바꾼 것을 보는 약한 property가 쓰는 제품. 메서드는 모두 true를 돌려주고, 프로세스에 남는 것(제품의 static, 스레드의 기본 문화, 정규식 캐시의 크기, 배열 풀)을 하나씩 바꾼다.
    /// CultureInfo.CurrentCulture에 바로 적은 값은 그 시험 메서드 안에서만 보인다. 이웃의 CurrentCulture까지 바꾸는 것은 DefaultThreadCurrentCulture다.
    /// 배열 풀은 스레드마다 하나, 코어마다 여럿을 간직한다. 넷을 돌려주므로 이웃이 어느 스레드에서 돌아도 하나를 받는다.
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
                CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                return true;
            }

            public static bool KeepPatterns(int count)
            {
                Regex.CacheSize = count;
                return true;
            }

            public static bool FillShelf(int number)
            {
                int[][] shelves = [ArrayPool<int>.Shared.Rent(1000), ArrayPool<int>.Shared.Rent(1000), ArrayPool<int>.Shared.Rent(1000), ArrayPool<int>.Shared.Rent(1000)];
                foreach (var shelf in shelves)
                {
                    Array.Fill(shelf, number);
                    ArrayPool<int>.Shared.Return(shelf);
                }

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

    /// <summary>보통 테스트가 부르는 제품. Change는 일부러 틀렸다. 낸 돈과 값이 같을 때만 맞는다.</summary>
    const string Till = """
        namespace App;

        public static class Till
        {
            public static int Sum(int[] prices) => prices.Sum();

            public static string Receipt(string name, int price) => $"{name}: {price}";

            public static bool IsEnough(int paid, int price) => paid >= price;

            public static int Change(int paid, int price) => price - paid;
        }

        """;

    const string TillTests = """
        namespace App.Tests;

        [TestClass]
        public sealed class TillTests
        {
            [TestMethod]
            public void Sum_adds_every_price() => Assert.AreEqual(6, Till.Sum([1, 2, 3]));

            [TestMethod]
            public void Receipt_shows_the_price() => Assert.AreEqual("tea: 3", Till.Receipt("tea", 3));

            [TestMethod]
            public void The_exact_price_is_enough() => Assert.IsTrue(Till.IsEnough(5, 5));

            [TestMethod]
            public void Change_is_what_is_left() => Assert.AreEqual(3, Left(10, 7));

            [TestMethod]
            public void The_exact_price_leaves_nothing() => Assert.AreEqual(0, Left(5, 5));

            static int Left(int paid, int price) => Till.Change(paid, price);
        }

        """;

    /// <summary>맞는 답을 테스트 프로젝트의 다른 메서드가 셈하는 property.</summary>
    const string TillProperties = """
        using Proofmark;

        namespace App.Tests;

        [TestClass]
        public sealed class TillProperties
        {
            [TestMethod, Proposition]
            public void IsEnough_covers_the_price() => Prop.Check(d =>
            {
                var paid = d.Draw(Gen.Int(1, 100));
                var price = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(Covers(paid, price), Till.IsEnough(paid, price));
            });

            static bool Covers(int paid, int price) => price <= paid;
        }

        """;

    /// <summary>이름으로 고르는 앱. 이름의 수는 property의 수다. mixed와 plain에는 보통 테스트도 있다.</summary>
    public static readonly IReadOnlyDictionary<string, Func<App>> All = new Dictionary<string, Func<App>>(StringComparer.Ordinal)
    {
        ["p100"] = () => Sized("p100", 100),
        ["p500"] = () => Sized("p500", 500),
        ["p1000"] = () => Sized("p1000", 1000),
        ["p2000"] = () => Sized("p2000", 2000),
        ["weak"] = Weak,
        ["mixed"] = Mixed,
        ["plain"] = WithPlainTests,
        ["p100-shared"] = () => Sized("p100-shared", 100, Statics.Own),
        ["p500-shared"] = () => Sized("p500-shared", 500, Statics.Own),
        ["p100-groups"] = () => Sized("p100-groups", 100, new([23, 3, 2, 1, 1, 1])),
        ["p500-groups"] = () => Sized("p500-groups", 500, new([117, 14, 7, 5, 4, 2, 1, 1, 1, 1, 1, 1])),
        ["p100-one"] = () => Sized("p100-one", 100, new([31])),
        ["p500-one"] = () => Sized("p500-one", 500, new([155])),
    };

    /// <summary>
    /// property가 <paramref name="count"/>개인 앱. 모두 맞는 property다. <paramref name="statics"/>가 있으면 백 개마다 서른한 개의 제품 메서드가 제품의 정적 상태에 닿는다. 나머지와 고치는 자리, 테스트의 글은 같다.
    /// 31%는 12-31에 라이브러리 29개의 공개 메서드 17,989개를 IL로 세어 5,655개(31.4%)가 바뀔 수 있는 정적 상태 같은 것에 닿은 데서 왔다. 그 셈에는 상태의 모양마다의 수가 없어 모양은 고르게 섞었다.
    /// </summary>
    static App Sized(string name, int count, Statics? statics = null)
    {
        var shops = count / PerShop;
        Dictionary<string, string> files = Common(), expected = Shops(shops, files, statics);
        if (statics is { Groups.Count: > 0 }) files["src/App/Common.cs"] = Common(statics);
        return new(name, files, expected, Edits(shops, statics), TestEdits(shops), [], ReadOnlyDictionary<string, string>.Empty,
            Stub: Enumerable.Range(0, shops).ToDictionary(ShopFile, number => ShopClass(number, _ => "default!", statics)));
    }

    /// <summary>
    /// 정적 상태를 메서드들이 어떻게 나눠 쓰는가. <paramref name="Groups"/>는 상태 하나를 함께 쓰는 메서드의 수이고, 비었으면 메서드마다 제 상태가 있다(<see cref="State"/>).
    /// p500-groups의 크기는 센 값이다(2027-01-01). 31%를 얻은 라이브러리에서 메서드마다 닿는 정적 필드를 모두 읽고, 뒤에 바뀌지 않는 것으로 드러난 필드를 뺀 뒤, 가장 많은 메서드가 닿는 필드와 그 메서드를 덜어 내기를 되풀이했다.
    /// 남은 메서드가 20개 이상인 라이브러리 15개에서 순위마다의 평균 몫(첫째 75%, 둘째 9%, 셋째 4%)을 155개와 31개에 나눴다. 첫째의 몫은 라이브러리마다 22%에서 100%까지 다르다.
    /// 필드에 닿는 것만 셌고 쓰는지 읽기만 하는지는 세지 않았다. p500-one은 센 것이 아니라 가장 나쁜 경우다: 모두가 하나를 쓴다.
    /// </summary>
    sealed record Statics(IReadOnlyList<int> Groups)
    {
        public static readonly Statics Own = new([]);
    }

    /// <summary>맞는 property 열넷과 약한 property 여섯.</summary>
    static App Weak()
    {
        const int Shops = 2;
        Dictionary<string, string> files = Common(), expected = Apps.Shops(Shops, files);
        files["src/App/Office.cs"] = Office;
        files[$"{App.TestFolder}/OfficeProperties.cs"] = TestClass("OfficeProperties", OfficeProperties.Select(p => (p.Property, p.Check)));
        foreach (var (property, _, verdict) in OfficeProperties) expected["App.Tests.OfficeProperties." + property] = verdict;
        return new("weak", files, expected, Edits(Shops), TestEdits(Shops), [], ReadOnlyDictionary<string, string>.Empty);
    }

    /// <summary>
    /// property 10개인 앱에 셈만 하는 보통 테스트 200개를 더한 것. 모두 통과한다. property와 보통 테스트가 섞인 프로젝트에서 답이 나온 때와 명령이 끝난 때가 얼마나 다른지 여기서 본다.
    /// 제품의 고침은 property가 부르는 메서드와 보통 테스트가 부르는 메서드에 번갈아 한다. 보통 테스트를 깨는 고침 뒤에는 리포트가 그대로이고 종료 코드만 1이 된다. 보통 테스트를 빠뜨리거나 옛 결과를 다시 쓰는
    /// 명령은 거기서 틀린 답을 낸다.
    /// </summary>
    static App Mixed()
    {
        const int Shops = 2;
        Dictionary<string, string> files = Common(), expected = Apps.Shops(Shops, files), plain = [];
        for (var number = 0; number < StallCount; number++)
        {
            var (stall, kinds) = (StallName(number), Kinds(number));
            files[$"src/App/{stall}.cs"] = $$"""
                namespace App;

                public static class {{stall}}
                {
                {{string.Join("\n\n", kinds.Select(k => k.Method.Replace(Body, k.Right, StringComparison.Ordinal)))}}
                }

                """;
            files[$"{App.TestFolder}/{stall}Tests.cs"] = $$"""
                namespace App.Tests;

                [TestClass]
                public sealed class {{stall}}Tests
                {
                {{string.Join("\n\n", kinds.Select(k => k.Test.Replace(Body, k.Check, StringComparison.Ordinal)))}}
                }

                """;
            foreach (var kind in kinds) plain[PlainId(number, kind)] = Verdict.Passed;
        }

        var edits = Edits(Shops).Select((edit, round) => round % 4 is 0 or 3 ? edit : PlainEdit(round, "src/App/{0}.cs", k => k.Right, k => k.Broken, k => k.Same));
        return new("mixed", files, expected, [.. edits], TestEdits(Shops), [.. Enumerable.Range(0, KindsByRound.Length).Select(round => PlainEdit(round, App.TestFolder + "/{0}Tests.cs", k => k.Check, k => k.BrokenCheck, k => k.SameCheck))], plain);
    }

    /// <summary>보통 테스트가 부르는 제품 클래스의 수. 클래스마다 메서드 넷과 테스트 넷이다.</summary>
    const int StallCount = 50;

    /// <summary>회마다 고칠 보통 테스트의 모양. 다섯 회만 재도(고침 0~4와, 재지 않는 회의 8과 9) 네 모양이 모두 한 번씩 틀리게 고쳐진다.</summary>
    static readonly int[] KindsByRound = [0, 3, 1, 0, 2, 1, 0, 2, 3, 1];

    /// <summary>보통 테스트 하나 또는 그것이 부르는 제품 메서드 하나를 고치는 것. 짝수 회는 그 테스트가 떨어지게, 홀수 회는 하는 일이 그대로이게 고친다.</summary>
    static Edit PlainEdit(int round, string file, Func<Kind, string> original, Func<Kind, string> broken, Func<Kind, string> same)
    {
        var number = round * 7 % StallCount;
        var kind = Kinds(number)[KindsByRound[round]];
        return new(string.Format(CultureInfo.InvariantCulture, file, StallName(number)), original(kind), round % 2 == 0 ? broken(kind) : same(kind),
            round % 2 == 0 ? new Dictionary<string, string> { [PlainId(number, kind)] = Verdict.Failed } : ReadOnlyDictionary<string, string>.Empty);
    }

    static string StallName(int number) => string.Create(CultureInfo.InvariantCulture, $"Stall{number:000}");

    static string PlainId(int number, Kind kind) => $"App.Tests.{StallName(number)}Tests.{kind.Name}";

    /// <summary>제품 메서드와 보통 테스트의 글에서 고치는 자리.</summary>
    const string Body = "BODY";

    /// <summary>
    /// 제품 메서드 하나와 그것을 부르는 보통 테스트 하나. Right는 제품의 맞는 식, Same은 하는 일이 같은 식, Broken은 테스트가 떨어지는 식이다. Check, SameCheck, BrokenCheck는 테스트의 본문에서 같은 셋이다.
    /// </summary>
    sealed record Kind(string Name, string Method, string Right, string Same, string Broken, string Test, string Check, string SameCheck, string BrokenCheck);

    /// <summary>
    /// 보통 테스트의 네 모양: 인자가 없는 것, 상수 줄마다 도는 것, 기다리는 것(async Task), 예외를 보는 것. 준비 코드도 정적 필드도 없다. 클래스마다 더하는 수가 달라 본문이 같은 메서드가 없다.
    /// 기다리는 것은 정말로 한 번 쉬었다가 이어진다. 돌려받은 Task를 기다리지 않는 명령은 그 뒤의 실패를 놓친다.
    /// </summary>
    static Kind[] Kinds(int stall)
    {
        var (name, n) = (StallName(stall), stall + 1);
        return
        [
            new("Price_adds_the_bag", "    public static int Price(int weight) => BODY;", $"weight * 3 + {n}", $"{n} + 3 * weight", $"weight * 3 - {n}", """
                    [TestMethod]
                    public void Price_adds_the_bag()
                    {
                        BODY
                    }
                """, $"Assert.AreEqual({30 + n}, {name}.Price(10));", $"var price = {name}.Price(10); Assert.AreEqual({30 + n}, price);", $"Assert.AreEqual({31 + n}, {name}.Price(10));"),
            new("Discount_starts_at_fifty", "    public static int Discount(int amount) => BODY;", $"amount >= 50 ? amount - {n} : amount", $"amount < 50 ? amount : amount - {n}", $"amount >= 50 ? amount + {n} : amount", $$"""
                    [TestMethod]
                    [DataRow(10, 10)]
                    [DataRow(50, {{50 - n}})]
                    [DataRow(100, {{100 - n}})]
                    public void Discount_starts_at_fifty(int amount, int expected)
                    {
                        BODY
                    }
                """, $"Assert.AreEqual(expected, {name}.Discount(amount));", $"var rest = {name}.Discount(amount); Assert.AreEqual(expected, rest);", $"Assert.AreEqual(expected + 1, {name}.Discount(amount));"),
            new("CountAsync_counts_every_piece", """
                    public static async Task<int> CountAsync(int boxes)
                    {
                        await Task.Yield();
                        return BODY;
                    }
                """, $"boxes * 12 + {n}", $"{n} + 12 * boxes", $"boxes * 12 - {n}", """
                    [TestMethod]
                    public async Task CountAsync_counts_every_piece()
                    {
                        BODY
                    }
                """, $"Assert.AreEqual({24 + n}, await {name}.CountAsync(2));", $"var pieces = await {name}.CountAsync(2); Assert.AreEqual({24 + n}, pieces);", $"Assert.AreEqual({25 + n}, await {name}.CountAsync(2));"),
            new("Shelf_starts_at_one", "    public static int Shelf(int number) => BODY;", $"number > 0 ? number + {n} : throw new ArgumentOutOfRangeException(nameof(number))",
                $"number < 1 ? throw new ArgumentOutOfRangeException(nameof(number)) : number + {n}", $"number >= 0 ? number + {n} : throw new ArgumentOutOfRangeException(nameof(number))", """
                    [TestMethod]
                    public void Shelf_starts_at_one()
                    {
                        BODY
                    }
                """, $"Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => {name}.Shelf(0));", $"Func<object?> find = () => {name}.Shelf(0); Assert.ThrowsExactly<ArgumentOutOfRangeException>(find);",
                $"Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => {name}.Shelf(1));"),
        ];
    }

    /// <summary>
    /// property 10개인 앱에 보통 테스트 다섯을 더한 것. 넷은 통과하고 하나는 떨어진다. 보통 테스트를 빠뜨리는 명령은 빠르게만 보이므로 여기서 종료 코드로 알아챈다. 제품에도 테스트 프로젝트에도, 떨어지는 테스트를
    /// 바로잡는 고침과, 그러면서 통과하던 테스트를 깨는 고침이 있다. 보통 테스트의 옛 실패나 옛 통과를 다시 쓰는 명령은 거기서 틀린 답을 낸다.
    /// 테스트 프로젝트의 고침은 모두 테스트가 부르는 다른 메서드(Left, Covers)를 고친다. 테스트 메서드의 본문만 보고 그대로라고 여기는 명령도 틀린 답을 낸다.
    /// </summary>
    static App WithPlainTests()
    {
        const int Shops = 2;
        const string Fails = "App.Tests.TillTests.Change_is_what_is_left", Passes = "App.Tests.TillTests.The_exact_price_leaves_nothing", Property = "App.Tests.TillProperties.IsEnough_covers_the_price";
        const string Product = "src/App/Till.cs", Tests = App.TestFolder + "/TillTests.cs", Properties = App.TestFolder + "/TillProperties.cs";
        Dictionary<string, string> files = Common(), expected = Apps.Shops(Shops, files);
        (files[Product], files[Tests], files[Properties], expected[Property]) = (Till, TillTests, TillProperties, Verdict.Proven);
        Dictionary<string, string> mended = new() { [Fails] = Verdict.Passed }, swapped = new() { [Fails] = Verdict.Passed, [Passes] = Verdict.Failed };
        return new("plain", files, expected,
        [
            new(Product, "price - paid", "paid - price", mended),
            new(Product, "price - paid", "paid == price ? 1 : paid - price", swapped),
            .. Edits(Shops).Take(2),
        ],
        [
            new(Tests, "=> Till.Change(paid, price)", "=> -Till.Change(paid, price)", mended),
            new(Tests, "=> Till.Change(paid, price)", "=> paid == price ? 1 : -Till.Change(paid, price)", swapped),
            new(Properties, "=> price <= paid", "=> price > paid", Changed(Property, Verdict.Failed)),
            new(Properties, "=> price <= paid", "=> Till.IsEnough(paid, price)", Changed(Property, Verdict.NotProven)),
        ], [], new Dictionary<string, string>
        {
            ["App.Tests.TillTests.Sum_adds_every_price"] = Verdict.Passed,
            ["App.Tests.TillTests.Receipt_shows_the_price"] = Verdict.Passed,
            ["App.Tests.TillTests.The_exact_price_is_enough"] = Verdict.Passed,
            [Passes] = Verdict.Passed,
            [Fails] = Verdict.Failed,
        }, Timed: false);
    }

    /// <summary>고친 뒤의 답. 고치는 property는 원본에서 모두 proven이므로, 고친 뒤에도 proven이면 바뀐 것이 없다.</summary>
    static IReadOnlyDictionary<string, string> Changed(string property, string verdict) =>
        verdict == Verdict.Proven ? ReadOnlyDictionary<string, string>.Empty : new Dictionary<string, string> { [property] = verdict };

    static Dictionary<string, string> Common() => new()
    {
        ["global.json"] = GlobalJson,
        ["src/App/App.csproj"] = Product,
        ["src/App/Parcel.cs"] = Parcel,
        [App.TestFolder + "/App.Tests.csproj"] = Tests,
    };

    /// <summary>제품 클래스와 그 메서드마다 property 하나. 파일을 <paramref name="files"/>에 더하고 기대하는 판정을 돌려준다.</summary>
    static Dictionary<string, string> Shops(int count, Dictionary<string, string> files, Statics? statics = null)
    {
        Dictionary<string, string> expected = [];
        for (var number = 0; number < count; number++)
        {
            var (shop, shapes) = (ShopName(number), Shapes(number));
            files[ShopFile(number)] = ShopClass(number, shape => shape.Body, statics);
            files[TestFile(number)] = TestClass(shop + "Properties", shapes.Select(s => (s.Property, Filled(number, s, s.Check, s.Same))));
            foreach (var shape in shapes) expected[TestId(number, shape)] = Verdict.Proven;
        }

        return expected;
    }

    /// <summary>제품 클래스 하나의 글. 메서드마다의 본문은 <paramref name="body"/>가 정한다.</summary>
    static string ShopClass(int number, Func<Shape, string> body, Statics? statics) => $$"""
        namespace App;

        public static class {{ShopName(number)}}
        {
        {{string.Join("\n\n", Products(number, statics).Select(s => "    " + Method(s, body(s))))}}
        }

        """ + string.Concat(Enumerable.Range(0, PerShop).Where(at => statics is { Groups.Count: 0 } && IsShared(number, at)).Select(at => "\n" + State(number, at)));

    /// <summary>제품 메서드의 글. 정적 상태에 닿는 메서드는 더하는 수를 상수로 적지 않고 정적 상태에서 얻는다. 얻는 값은 같으므로 property가 맞다고 적는 식은 <see cref="Shapes(int)"/>의 것 그대로다.</summary>
    static Shape[] Products(int shop, Statics? statics) =>
        statics is null ? Shapes(shop) : [.. Shapes(shop).Select((shape, at) => IsShared(shop, at) ? Shapes(shop, Extra(shop, at, statics))[at] : shape)];

    /// <summary>더하는 수를 정적 상태에서 얻는 식. 함께 쓰는 상태에는 저마다의 수를 넘긴다.</summary>
    static string Extra(int shop, int at, Statics statics)
    {
        if (statics.Groups.Count == 0) return $"{StateName(shop, at)}.Extra({Inputs[at]})";
        // 한 무리의 메서드가 이웃한 클래스에 몰리지 않게 12씩 건너뛴다. 12는 31과도 155와도 공약수가 없어 모두 한 번씩 나온다.
        var (place, group) = (Turn(shop, at) * 12 % statics.Groups.Sum(), 0);
        while (place >= statics.Groups[group]) place -= statics.Groups[group++];
        return $"{CommonName(group)}.Extra({Inputs[at]}, {shop + 1})";
    }

    static string CommonName(int group) => $"Common{group:00}";

    /// <summary>
    /// 여러 메서드가 함께 쓰는 정적 상태들. 모양 셋을 차례로 쓴다: 캐시, 계수기, 설정 물건. 무리가 하나뿐이면 그 하나가 셋을 모두 가진다. 어느 것이든 Extra는 넘긴 수를 그대로 돌려주므로 먼저 돈 property가 답을 바꾸지 않는다.
    /// </summary>
    static string Common(Statics statics)
    {
        const string Cache = "    static readonly System.Collections.Concurrent.ConcurrentDictionary<(int Input, int Extra), int> known = new();\n\n";
        const string Counter = "    static long calls;\n\n";
        const string Settings = "    public static CommonSettings Settings { get; } = new();\n\n";
        return "namespace App;\n\npublic sealed class CommonSettings\n{\n    public int Scale { get; set; } = 1;\n}\n" + string.Concat(statics.Groups.Select((_, group) => (statics.Groups.Count == 1 ? 3 : group % 3) switch
        {
            0 => Class(group, Cache + "    public static int Extra(int input, int extra) => known.GetOrAdd((input, extra), key => key.Extra);"),
            1 => Class(group, Counter + "    public static int Extra(int input, int extra)\n    {\n        calls += input;\n        return extra;\n    }"),
            2 => Class(group, Settings + "    public static int Extra(int input, int extra) => input < 0 ? 0 : extra * Settings.Scale;"),
            _ => Class(group, Cache + Counter + Settings + "    public static int Extra(int input, int extra)\n    {\n        calls += input;\n        return known.GetOrAdd((input, extra), key => key.Extra) * Settings.Scale;\n    }"),
        }));

        static string Class(int group, string body) => $"\ninternal static class {CommonName(group)}\n{{\n{body}\n}}\n";
    }

    /// <summary>메서드마다 정적 상태에 넘기는 입력.</summary>
    static readonly string[] Inputs = ["quantity", "number", "count", "amount", "parcel.Weight"];

    /// <summary>메서드마다의 정적 상태를 가진 클래스의 이름에서 상점 뒤에 오는 글자.</summary>
    static readonly string[] StateNames = ["Postage", "Numbers", "Shelf", "Rates", "Boxes"];

    static string StateName(int shop, int at) => ShopName(shop) + StateNames[at];

    /// <summary>이어지는 백 개의 메서드마다 서른한 개이고, 클래스와 메서드의 모양에 고루 퍼진다.</summary>
    static bool IsShared(int shop, int at) => (shop * PerShop + at) * SharedOfHundred % 100 < SharedOfHundred;

    const int SharedOfHundred = 31;

    /// <summary>정적 상태에 닿는 메서드 가운데 몇째인가.</summary>
    static int Turn(int shop, int at) => Enumerable.Range(0, shop * PerShop + at).Count(before => IsShared(before / PerShop, before % PerShop));

    /// <summary>
    /// 정적 상태 하나를 가진 클래스. 메서드마다 따로라 이웃 메서드까지 정적 상태에 닿게 하지 않는다. 모양 여섯을 차례로 쓴다: 입력마다 답을 담는 캐시, 부를 때마다 느는 계수기, 처음 쓸 때 만드는 값(??=와 Lazy를 번갈아),
    /// 바뀔 수 있는 목록, 바뀌지 않는 조회표, 다른 형식의 바뀔 수 있는 값을 읽는 정적 생성자. 어느 것이든 Extra는 언제나 같은 수를 돌려준다.
    /// </summary>
    static string State(int shop, int at)
    {
        var (name, n) = (StateName(shop, at), shop + 1);
        var turn = Turn(shop, at);
        return (turn % 6) switch
        {
            0 => $$"""
                internal static class {{name}}
                {
                    static readonly System.Collections.Concurrent.ConcurrentDictionary<int, int> known = new();

                    public static int Extra(int input) => known.GetOrAdd(input, _ => {{n}});
                }

                """,
            1 => $$"""
                internal static class {{name}}
                {
                    static long calls;

                    public static int Extra(int input)
                    {
                        calls += input;
                        return {{n}};
                    }
                }

                """,
            2 when turn / 6 % 2 == 0 => $$"""
                internal static class {{name}}
                {
                    static string? text;

                    public static int Extra(int input) => input < 0 ? 0 : (text ??= new string('x', {{n}})).Length;
                }

                """,
            2 => $$"""
                internal static class {{name}}
                {
                    static readonly Lazy<string> text = new(() => new string('x', {{n}}));

                    public static int Extra(int input) => input < 0 ? 0 : text.Value.Length;
                }

                """,
            3 => $$"""
                internal static class {{name}}
                {
                    public static List<int> Numbers { get; } = [{{n}}, {{n}}];

                    public static int Extra(int input) => Numbers[input & 1];
                }

                """,
            4 => $$"""
                internal static class {{name}}
                {
                    static readonly int[] numbers = [{{n}}, {{n}}, {{n}}, {{n}}];

                    public static int Extra(int input) => numbers[input & 3];
                }

                """,
            _ => $$"""
                internal static class {{name}}Settings
                {
                    public static int Start { get; set; } = {{n}};
                }

                internal static class {{name}}
                {
                    static readonly int extra;

                    static {{name}}() => extra = {{name}}Settings.Start;

                    public static int Extra(int input) => input < 0 ? 0 : extra;
                }

                """,
        };
    }

    /// <summary>회마다 하나씩, 제품 메서드 하나를 고치는 것. 틀리게 고친 것과 하는 일이 그대로인 것이 번갈아 나온다.</summary>
    static List<Edit> Edits(int shops, Statics? statics = null)
    {
        List<Edit> edits = [];
        foreach (var (round, number, shape) in Picked(shops))
        {
            var product = Products(number, statics)[round % PerShop];
            var (body, verdict) = round % 2 == 0 ? (product.Broken, Verdict.Failed) : (product.Same, Verdict.Proven);
            edits.Add(new(ShopFile(number), Method(product, product.Body), Method(product, body), Changed(TestId(number, shape), verdict)));
        }

        return edits;
    }

    /// <summary>
    /// 회마다 하나씩, property 하나가 맞다고 적은 식을 고치는 것. 틀리게 고친 것(실패), 뜻이 그대로인 것, 제품에게 물은 답으로 고친 것(증명 아님), 뜻이 그대로인 것이 차례로 나온다.
    /// 제품에게 물은 답은 제품이 틀려도 맞다. 틀린 코드로 다시 돌리지 않고 옛 증명을 다시 쓰는 명령은 여기서 틀린 답을 낸다.
    /// </summary>
    static List<Edit> TestEdits(int shops)
    {
        List<Edit> edits = [];
        foreach (var (round, number, shape) in Picked(shops))
        {
            var (right, verdict) = (round % 4) switch { 0 => (shape.Broken, Verdict.Failed), 2 => (shape.Call, Verdict.NotProven), _ => (shape.Body, Verdict.Proven) };
            var line = shape.Check.Split('\n').Single(l => l.Contains(Right, StringComparison.Ordinal)).Trim();
            edits.Add(new(TestFile(number), Filled(number, shape, line, shape.Same), Filled(number, shape, line, right), Changed(TestId(number, shape), verdict), TestId(number, shape)));
        }

        return edits;
    }

    /// <summary>회마다 고칠 메서드 열 가지. 모양 다섯이 두 번씩 나오고, 클래스는 되도록 서로 다른 것이다.</summary>
    static IEnumerable<(int Round, int Shop, Shape Shape)> Picked(int shops) => Enumerable.Range(0, 2 * PerShop).Select(round => (round, round * 7 % shops, Shapes(round * 7 % shops)[round % PerShop]));

    static string ShopName(int number) => string.Create(CultureInfo.InvariantCulture, $"Shop{number:000}");

    static string ShopFile(int number) => $"src/App/{ShopName(number)}.cs";

    static string TestFile(int number) => $"{App.TestFolder}/{ShopName(number)}Properties.cs";

    static string TestId(int number, Shape shape) => $"App.Tests.{ShopName(number)}Properties.{shape.Property}";

    /// <summary>property의 글에서 맞다고 적는 식의 자리와, 제품을 부르는 식의 자리.</summary>
    const string Right = "RIGHT", Call = "CALL";

    /// <summary><paramref name="text"/>의 빈 자리를 채운 글. <paramref name="right"/>가 맞다고 적는 식이다.</summary>
    static string Filled(int number, Shape shape, string text, string right) =>
        text.Replace(Right, right, StringComparison.Ordinal).Replace(Call, shape.Call, StringComparison.Ordinal).Replace("Shop.", ShopName(number) + ".", StringComparison.Ordinal);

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
    /// 제품 메서드 하나와 그것을 부르는 property 하나. Same은 하는 일이 같은 다른 식이고, Broken은 어떤 입력에서도 틀린 답을 내는 식이라 property가 늘 찾는다. property는 Same이 맞다고 적는다.
    /// 제품이 무엇을 돌려주든 property는 예외가 아니라 단언으로 거부한다.
    /// </summary>
    sealed record Shape(string Method, string Body, string Same, string Broken, string Property, string Call, string Check);

    /// <summary>클래스 하나에 드는 메서드 다섯: 셈, 글자, 목록, 갈림, 레코드. 클래스마다 더하는 수가 달라 본문이 같은 메서드가 없다.</summary>
    static Shape[] Shapes(int shop) => Shapes(shop, (shop + 1).ToString(CultureInfo.InvariantCulture));

    /// <param name="n">더하는 수를 얻는 식.</param>
    static Shape[] Shapes(int shop, string n)
    {
        return
        [
            new("int Total(int price, int quantity)", $"price * quantity + {n}", $"{n} + quantity * price", $"price * quantity - {n}", "Total_adds_the_postage", "Shop.Total(price, quantity)", """
                var price = d.Draw(Gen.Int(1, 1000));
                var quantity = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(RIGHT, CALL);
                """),
            new("string Label(string name, int number)", $$"""$"{name}-{number + {{n}}}" """.TrimEnd(), $"name + \"-\" + (number + {n})", $$"""$"{name}-{number - {{n}}}" """.TrimEnd(), "Label_ends_with_the_number", "Shop.Label(name, number)", """
                var name = d.Draw(Gen.Element("tea", "cup", "pot"));
                var number = d.Draw(Gen.Int(1, 1000));
                Assert.AreEqual(RIGHT, CALL);
                """),
            new("List<int> Restock(List<int> stock, int count)", $"[.. stock, count * 2 + {n}]", $"[.. stock, count + count + {n}]", $"[.. stock, count * 2 - {n}]", "Restock_adds_one_at_the_end", "Shop.Restock(stock, count)", """
                var stock = d.Draw(Gen.List(Gen.Int(0, 100), 0, 8));
                var count = d.Draw(Gen.Int(1, 100));
                List<int> restocked = RIGHT;
                CollectionAssert.AreEqual(restocked, CALL);
                """),
            new("int Fee(int amount)", $"amount >= 50 ? amount - {n} : amount + {n}", $"amount < 50 ? amount + {n} : amount - {n}", $"amount >= 50 ? amount + {n} : amount - {n}", "Fee_falls_from_fifty_up", "Shop.Fee(amount)", """
                var amount = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(RIGHT, CALL);
                """),
            new("Parcel Weigh(Parcel parcel)", $$"""parcel with { Weight = parcel.Weight + {{n}}, Weighed = true }""", $"new Parcel(parcel.Name, parcel.Weight + {n}, true)", $$"""parcel with { Weight = parcel.Weight - {{n}}, Weighed = true }""", "Weigh_adds_the_box", "Shop.Weigh(parcel)", """
                var parcel = new Parcel(d.Draw(Gen.Element("tea", "cup", "pot")), d.Draw(Gen.Int(1, 1000)));
                Assert.AreEqual(RIGHT, CALL);
                """),
        ];
    }
}
