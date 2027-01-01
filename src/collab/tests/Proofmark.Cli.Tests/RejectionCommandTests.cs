using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using static Proofmark.Cli.Tests.HandMade;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 거부로 판정하는 proofmark test(#226)를 진짜 저장소와 진짜 <c>dotnet test</c>로 본다. 명령줄로는 켤 수 없고 <see cref="HarnessEntry.TestByRejection"/>만 켠다. 규칙은 <see cref="RejectionTests"/>가, 틀린 코드로 부르는 일은 FreshRun으로 시작하는 시험들이 본다.
/// 여기서는 그 둘을 잇는 것만 본다: 앱과 그 빌드를 찾는 것, 제품과 도구를 가리는 것, 고르기에서 빠진 까닭을 옮기는 것, 빌드마다 결과를 짝짓는 것, 종료 코드.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>인자, 표준 출력(리포트 JSON 하나), 표준 오류, 봉인, 소스를 확인하는 일은 proofmark test와 같다. --record를 주어도 되고, 아무것도 쓰지 않는다.</item>
/// <item>고르기에서 빠진 까닭의 글에는 닿은 .NET의 형식(File)이 있다.</item>
/// <item>보통 테스트가 실패한 실행에서도 통과한 property는 물어보고 판정을 싣는다.</item>
/// <item>다른 프로젝트의 클래스를 물려받아 돌린 property는 이 판이 다루지 않는 것(unsupported)이다. 결과를 잃은 것(no-result)이 아니다.</item>
/// <item>새로 띄우지 못한 앱의 까닭은 표준 오류에만 있다. 리포트의 글에는 이 컴퓨터의 경로가 없고 실행마다 같다.</item>
/// <item>틀린 코드로 하나라도 부른 앱마다 어느 프로젝트를 틀리게 했고 어느 것을 까닭이 있어 그대로 두었는지 표준 오류에 한 줄로 적는다. 증명됨은 틀리게 한 것에 대한 말이다. 이름은 서수 순이다.</item>
/// </list>
/// 엔진과 생성기는 패키지로 받는 사용자처럼 어셈블리로 참조한다. 환경 변수를 쓰므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RejectionCommandTests
{
    /// <summary>
    /// 출시 기준 <c>flow.thin-verdict</c>의 네 사례. 요구사항은 "목록을 오름차순으로 정렬한다" 하나다. 정렬은 부호 있는 수를 돌려주지 않으므로 stub은 default 하나다: 언제나 빈 목록이다.
    /// 차례와 개수를 보는 것은 빈 목록을 거부한다. 차례만 보는 것과 결과를 보지 않는 것은 빈 목록에서도 통과하므로 scrambled를 한 번 더 돌린다(#368). 차례만 보는 것은 그것을 거부하지만 요구사항이 없어 증명되지 않는다. 뒤의 것은 강한 이웃과 요구사항이 같아도 증명되지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void The_four_cases_come_out_of_one_app()
    {
        using var shop = new Repository();
        shop.Write("src/Shelf/Shelf.csproj", Product);
        shop.Write("src/Shelf/Shelf.cs", """
            namespace Shop;

            public static class Shelf
            {
                public static List<int> Sort(IReadOnlyList<int> items) => [.. items.Order()];
            }
            """);
        shop.Write("numbers.txt", "3\n1\n2");
        shop.Write("tests/Shelf.Tests/Shelf.Tests.csproj", Repository.MSTest("<TargetFramework>net11.0</TargetFramework>", """<ProjectReference Include="../../src/Shelf/Shelf.csproj" />"""));
        shop.Write("tests/Shelf.Tests/SortProperties.cs", """
            using Proofmark;

            namespace Shop.Tests;

            [TestClass]
            public sealed class SortProperties
            {
                static readonly Gen<List<int>> Items = Gen.List(Gen.Int(-1000, 1000), 0, 20);

                static void AssertAscending(List<int> sorted)
                {
                    for (var i = 1; i < sorted.Count; i++) Assert.IsTrue(sorted[i - 1] <= sorted[i]);
                }

                [TestMethod, Proposition(Id = "Sort.Matches"), Requirement("req~sort~1")]
                public void Matches_the_sort_of_dotnet() => Prop.Check(d =>
                {
                    var items = d.Draw(Items);
                    CollectionAssert.AreEqual(items.Order().ToList(), Shelf.Sort(items));
                });

                [TestMethod, Proposition(Id = "Sort.AscendingAndCount"), Requirement("req~sort~1")]
                public void Is_ascending_and_keeps_the_count() => Prop.Check(d =>
                {
                    var items = d.Draw(Items);
                    var sorted = Shelf.Sort(items);
                    AssertAscending(sorted);
                    Assert.HasCount(items.Count, sorted);
                });

                [TestMethod, Proposition(Id = "Sort.Ascending")]
                public void Is_ascending() => Prop.Check(d => AssertAscending(Shelf.Sort(d.Draw(Items))));

                [TestMethod, Proposition(Id = "Sort.Unseen"), Requirement("req~sort~1")]
                public void Does_not_throw() => Prop.Check(d => { Shelf.Sort(d.Draw(Items)); });

                [TestMethod, Proposition(Id = "Sort.NoCase"), Requirement("req~sort~1")]
                public void Checks_nothing() => Prop.Check(d =>
                {
                    var items = d.Draw(Items.Where(_ => false));
                    CollectionAssert.AreEqual(items.Order().ToList(), Shelf.Sort(items));
                });

                [TestMethod, Proposition(Id = "Sort.FromFile"), Requirement("req~sort~1")]
                public void Sorts_the_numbers_of_a_file() => Prop.Check(d =>
                {
                    List<int> items = [d.Draw(Gen.Int(-1000, 1000)), .. File.ReadAllLines("NUMBERS").Select(int.Parse)];
                    CollectionAssert.AreEqual(items.Order().ToList(), Shelf.Sort(items));
                });
            }
            """.Replace("\"NUMBERS\"", SymbolDisplay.FormatLiteral(shop.At("numbers.txt"), quote: true), StringComparison.Ordinal));

        var run = Repository.Test("--record", "--", "--project", shop.At("tests/Shelf.Tests"));

        AssertEntries(run,
            ("Sort.Ascending", NotProven, "1/2", "passed"),
            ("Sort.AscendingAndCount", Proven, "1/1", ""),
            ("Sort.FromFile", NotProven, "0/0", "unsupported"),
            ("Sort.Matches", Proven, "1/1", ""),
            ("Sort.NoCase", Rejected, "", ""),
            ("Sort.Unseen", NotProven, "0/2", "passed passed"));
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
        StringAssert.Contains(NotTriedOf(run.Entry("Sort.FromFile"))!.Value.Detail, "File", "The reason says what the property touches.");
        StringAssert.Contains(run.Stderr, "an empty list", "The standard error says what passed: an empty list is ascending too.");
        Assert.IsFalse(Directory.Exists(shop.At("tests/Shelf.Tests/.proofmark")), "No red record is written.");

        // 빌드가 실패하면 앱도 ID 목록도 없다. 물어볼 것이 없을 뿐이고, 지금처럼 1로 끝난다.
        shop.Write("tests/Shelf.Tests/Broken.cs", "class Broken {");
        var broken = Repository.Test("--", "--project", shop.At("tests/Shelf.Tests"));
        AssertEntries(broken);
        Assert.AreEqual(1, broken.ExitCode, broken.Stderr);
    }

    /// <summary>
    /// property가 있는 테스트 프로젝트 둘과 없는 하나, 대상 프레임워크 둘(Windows에서)인 솔루션을 Release로 돌린다. 하나라도 물어보지 않으면 0이 나오지 않는다. 제품이 쓰는 제품(Rules)도 틀리게 한다.
    /// 다시 빌드한 둘째 실행에서는 한 프레임워크의 property만 약해지고, 보통 테스트 하나가 실패하고, 라이브러리에서 물려받은 property와 아직 만들지 않은 메서드를 부르는 property가 생긴다. 나머지의 판정은 그대로이고 1로 끝난다(Q682).
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Every_build_of_a_solution_is_judged_and_an_ordinary_failure_still_fails()
    {
        using var shop = new Repository();
        var windows = OperatingSystem.IsWindows();
        shop.Write("src/Rules/Rules.csproj", Product);
        shop.Write("src/Rules/Tax.cs", "namespace Rules;\npublic static class Tax { public static int Of(int total) => total / 10; }");
        shop.Write("src/Shop/Shop.csproj", Product.Replace("</Project>", """<ItemGroup><ProjectReference Include="../Rules/Rules.csproj" /></ItemGroup></Project>""", StringComparison.Ordinal));
        shop.Write("src/Shop/Order.cs", "namespace Shop;\npublic static class Order { public static int Total(int count, int price) => count * price; public static int Paid(int total) => total + Rules.Tax.Of(total); public static int Shipping(int total) => 0; }");
        shop.Write("Shop.slnx", """
            <Solution>
              <Project Path="tests/Multi/Multi.csproj" />
              <Project Path="tests/Plain/Plain.csproj" />
              <Project Path="tests/Web/Web.csproj" />
            </Solution>
            """);
        const string Second = "'$(Second)' == 'true'";
        const string Shop = """<ProjectReference Include="../../src/Shop/Shop.csproj" />""";
        shop.Write("tests/Contract/Contract.csproj", Repository.Tests("Microsoft.NET.Sdk", "<TargetFramework>net11.0</TargetFramework>", Shop + """<PackageReference Include="MSTest.TestFramework" Version="4.5.3" />"""));
        shop.Write("tests/Contract/OrderContract.cs", $"using Microsoft.VisualStudio.TestTools.UnitTesting;\nusing Proofmark;\nnamespace Contract;\n[TestClass] public class OrderContract {{ {Total("Contract.Total")} }}");
        shop.Write("tests/Web/Web.csproj", Repository.MSTest("<TargetFramework>net11.0</TargetFramework>", $"""{Shop}<ProjectReference Include="../Contract/Contract.csproj" Condition="{Second}" />""", $"""<DefineConstants Condition="{Second}">$(DefineConstants);SECOND</DefineConstants>"""));
        shop.Write("tests/Web/WebProperties.cs", $$"""
            using Proofmark;
            namespace Web;
            [TestClass]
            public sealed class WebProperties
            {
                {{Total("Web.Total")}}

                [TestMethod, Proposition(Id = "Web.Tax")]
                public void Tax() => Prop.Check(d => { var tens = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(tens, Rules.Tax.Of(10 * tens)); });
            }
            #if SECOND
            [TestClass]
            public sealed class WebShipping
            {
                // Shipping은 아직 만들지 않은 메서드다. 다른 값으로 틀린 코드를 모두 거부해도 그것까지 확인한 것은 아니다.
                [TestMethod, Proposition(Id = "Web.Shipping")]
                public void Shipping() => Prop.Check(d => { var count = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(count, global::Shop.Order.Total(count, 1)); Assert.IsTrue(global::Shop.Order.Shipping(count) >= 0); });
            }
            [TestClass] public sealed class WebOrders : Contract.OrderContract;
            [TestClass] public sealed class Ordinary { [TestMethod] public void Fails() => Assert.Fail("an ordinary test"); }
            #endif
            """);
        // Proofmark를 쓰지 않는 테스트 프로젝트. 솔루션에는 흔히 섞여 있고, 여기서 던지면 나머지의 판정도 사라진다.
        shop.Write("tests/Plain/Plain.csproj", """<Project Sdk="MSTest.Sdk/4.5.3"><PropertyGroup><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>""");
        shop.Write("tests/Plain/PlainTests.cs", "namespace Plain;\n[TestClass] public sealed class PlainTests { [TestMethod] public void Passes() => Assert.AreEqual(2, 1 + 1); }");
        // 둘째 실행에서 약한 것은 마지막 프레임워크의 빌드뿐이다.
        var weak = Second + (windows ? " and '$(TargetFramework)' == 'net11.0-windows'" : "");
        shop.Write("tests/Multi/Multi.csproj", Repository.MSTest($"<TargetFrameworks>net11.0{(windows ? ";net11.0-windows" : "")}</TargetFrameworks>", Shop, $"""<DefineConstants Condition="{weak}">$(DefineConstants);WEAK</DefineConstants>"""));
        shop.Write("tests/Multi/MultiProperties.cs", $$"""
            using Proofmark;
            namespace Multi;
            [TestClass] public sealed class MultiProperties { {{Total("Multi.Total")}} }
            """);

        var first = Repository.Test("--", "--solution", shop.At("Shop.slnx"), "-c", "Release");
        var second = Repository.Test("--", "--solution", shop.At("Shop.slnx"), "-c", "Release", "-p:Second=true");

        AssertEntries(first, ("Multi.Total", Proven, "2/2", ""), ("Web.Tax", Proven, "2/2", ""), ("Web.Total", Proven, "2/2", ""));
        AssertWrongCode(first, "Multi ran on wrong code in Rules.dll, Shop.dll.", "Web ran on wrong code in Rules.dll, Shop.dll.");
        Assert.AreEqual(0, first.ExitCode, first.Stderr);
        AssertEntries(second, ("Contract.Total", NotProven, "0/0", "unsupported"), ("Multi.Total", NotProven, "0/3", "passed passed passed"), ("Web.Shipping", NotProven, "2/2", "Shop.Order.Shipping(int)"), ("Web.Tax", Proven, "2/2", ""), ("Web.Total", Proven, "2/2", ""));
        AssertWrongCode(second, "Multi ran on wrong code in Rules.dll, Shop.dll.", "Web ran on wrong code in Rules.dll, Shop.dll. Left as they are: Contract.dll uses a test framework or Proofmark.");
        Assert.AreEqual(1, second.ExitCode, second.Stderr);

        static string Total(string id) => $$"""
            [TestMethod, Proposition(Id = "{{id}}")]
                public void Total() => Prop.Check(d =>
                {
                    var count = d.Draw(Gen.Int(1, 100));
                    var total = global::Shop.Order.Total(count, 3);
            #if !WEAK
                    Assert.AreEqual(count + count + count, total);
            #endif
                });
            """;
    }

    /// <summary>MSTest가 아닌 도구의 앱. 도구의 어셈블리를 제품이나 사용자의 코드로 읽으면 모두 unsupported가 되거나 도구까지 비어 버린다.</summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void The_apps_of_the_other_frameworks_are_judged()
    {
        using var shop = new Repository();
        shop.Write("src/Shop/Shop.csproj", Product);
        shop.Write("src/Shop/Shop.cs", TestApps.Shop);
        Dictionary<string, (string Properties, string Packages, string Answer)> projects = new(StringComparer.Ordinal)
        {
            ["NUnit"] = ("<EnableNUnitRunner>true</EnableNUnitRunner>", Package("NUnit") + Package("NUnit3TestAdapter"), "Assert.That(Numbers.Twice(x), Is.EqualTo(x + x));"),
            ["TUnit"] = ("", Package("TUnit"), "await Assert.That(Numbers.Twice(x)).IsEqualTo(x + x);"),
            ["xUnit"] = ("", Package("xunit.v3.mtp-v2", "xunit.v3"), "Assert.Equal(x + x, Numbers.Twice(x));"),
        };
        shop.Write("Shop.slnx", "<Solution>" + string.Concat(projects.Keys.Select(name => $"""<Project Path="tests/{name}.App/{name}.App.csproj" />""")) + "</Solution>");
        foreach (var (name, (properties, packages, answer)) in projects)
        {
            var framework = TestFramework.Named(name);
            // 이름이 패키지와 같으면 NuGet이 스스로를 참조한다고 본다.
            shop.Write($"tests/{name}.App/{name}.App.csproj", Repository.Tests("Microsoft.NET.Sdk", $"<TargetFramework>net11.0</TargetFramework><OutputType>Exe</OutputType>{properties}", packages + """<ProjectReference Include="../../src/Shop/Shop.csproj" />"""));
            string Class(string id, string body) => $"{framework.Class} public sealed class {id} {{ {FreshApp.Marked(framework, $"{name}.{id}", FreshApp.Check(body))} }}\n";
            shop.Write($"tests/{name}.App/Properties.cs", "using Proofmark;\n" + TestApps.Source(framework, Class("Strong", answer) + Class("Weak", "_ = Numbers.Twice(x);")));
        }

        var run = Repository.Test("--", "--solution", shop.At("Shop.slnx"));

        AssertEntries(run, [.. projects.Keys.SelectMany(name => ((string, string, string, string)[])[($"{name}.Strong", Proven, "2/2", ""), ($"{name}.Weak", NotProven, "0/3", "passed passed passed")])]);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);

        static string Package(string id, string? versionOf = null) => $"""<PackageReference Include="{id}" Version="{TestFramework.Version(versionOf ?? id)}" />""";
    }

    /// <summary>
    /// 앱마다 제 첫 실행을 이어받는다. 실행마다 새 seed를 고르는 property는 리포트에 실린 seed의 사례로 판정한다(Q606). 한 세션에서 여러 번 돌았어도 그렇다.
    /// 새로 띄우지 못한 앱(설정 파일이 망가짐)과 제품을 가리지 못한 앱(deps.json이 망가짐)은 제 증명만 잃는다. 리포트와 다른 앱의 판정은 남고 종료 코드도 그대로다: 실패가 없으면 2, 있으면 1.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Each_app_goes_on_from_its_own_first_run()
    {
        using var shop = new Repository();
        shop.Write("src/Shop/Shop.csproj", Product);
        shop.Write("src/Shop/Shop.cs", TestApps.Shop);
        shop.Write("Shop.slnx", """<Solution><Project Path="tests/Fine/Fine.csproj" /><Project Path="tests/Lost/Lost.csproj" /><Project Path="tests/Torn/Torn.csproj" /></Solution>""");
        string[] explored = [.. Enumerable.Range(0, 8).Select(static i => $"Explored{i}")];
        // 뽑은 값의 끝 비트가 0이면 default에서, 그 앞의 비트가 0이면 negative에서도 통과한다. 사례가 하나뿐이라, 엉뚱한 답(#368)이 우연히 0이나 -1이어도 통과하지 않게 여덟 번 묻는다.
        App("Fine", string.Concat(explored.Select(static name => $$"""
            [TestMethod, Proposition(Id = "Fine.{{name}}")]
            public void {{name}}() => Prop.Check(d =>
            {
                var x = d.Draw(Gen.Int(1, 1_000_000));
                bool Always(int blank) => Enumerable.Range(x, 8).All(n => Numbers.Twice(n) == blank);
                Assert.IsTrue(Numbers.Twice(x) == x + x || ((x & 1) == 0 && Always(0)) || ((x & 2) == 0 && Always(-1)));
            }, new PropertyOptions { Explore = true, Examples = 1 });

            """)) + $"[TestMethod] public void Runs_them_again() {{ for (var i = 0; i < 9; i++) {{ {string.Concat(explored.Select(static name => name + "(); "))} }} }}");
        App("Lost", """[TestMethod] public void Tears_its_libraries() => File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "Lost.deps.json"), "{");""");
        App("Torn", """
            [TestMethod] public void Tears_its_settings() => File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "Torn.runtimeconfig.json"), "{");
            #if FAILING
            [TestMethod, Proposition(Id = "Torn.Fails")] public void Fails() => Prop.Check(d => Assert.AreEqual(0, Numbers.Twice(d.Draw(Gen.Int(1, 9)))));
            #endif
            """);

        var run = Repository.Test("--", "--solution", shop.At("Shop.slnx"));
        // 망가진 파일은 다시 빌드해도 그대로다. 다른 출력 폴더에서 돌린다.
        var failing = Repository.Test("--", "--project", shop.At("tests/Torn"), "-c", "Release", "-p:Failing=FAILING");

        AssertEntries(run, [.. explored.Select(name => JudgedAtItsSeed(run, $"Fine.{name}")), ("Fine.Total", Proven, "2/2", ""), ("Lost.Total", NotProven, "0/0", "unsupported"), ("Torn.Total", NotProven, "0/0", "no-result")]);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
        StringAssert.Contains(NotTriedOf(run.Entry("Lost.Total"))!.Value.Detail, "deps.json", "The reason says which file.");
        StringAssert.Contains(run.Stderr, "Torn.runtimeconfig.json", "The standard error says why the app cannot run.");
        // Lost와 Torn은 틀린 코드로 하나도 부르지 못했다.
        AssertWrongCode(run, "Fine ran on wrong code in Shop.dll.");
        AssertEntries(failing, ("Torn.Fails", "failed", "", ""), ("Torn.Total", NotProven, "0/0", "no-result"));
        Assert.AreEqual(1, failing.ExitCode, failing.Stderr);
        Assert.AreEqual(NotTriedOf(run.Entry("Torn.Total")), NotTriedOf(failing.Entry("Torn.Total")));

        void App(string name, string members)
        {
            shop.Write($"tests/{name}/{name}.csproj", Repository.MSTest("<TargetFramework>net11.0</TargetFramework>", """<ProjectReference Include="../../src/Shop/Shop.csproj" />""", "<DefineConstants>$(DefineConstants);$(Failing)</DefineConstants>"));
            var total = FreshApp.Marked(TestFramework.MSTest, $"{name}.Total", FreshApp.Check("Assert.AreEqual(x + x, Numbers.Twice(x));"));
            shop.Write($"tests/{name}/Properties.cs", $"using Proofmark;\nusing Shop;\n[TestClass]\npublic sealed class Properties\n{{\n{total}\n{members}\n}}");
        }

        static (string, string, string, string) JudgedAtItsSeed(CliRun run, string id)
        {
            var x = 0;
            Prop.Check("Sample.Seed", d => x = d.Draw(Gen.Int(1, 1_000_000)), new() { Seed = ulong.Parse(run.Entry(id).GetProperty("seed").GetString()!, CultureInfo.InvariantCulture), Examples = 1 });
            var rejected = (x & 1) + (x >> 1 & 1);
            return (id, rejected == 2 ? Proven : NotProven, rejected == 0 ? "1/3" : $"{rejected}/2", rejected switch { 0 => "passed passed", 1 => "passed", _ => "" });
        }
    }

    /// <summary>항목마다 ID, 판정, 거부한 수와 전체 수(필드가 없으면 빈 글), 까닭(거부하지 못한 stub마다 그 이름, 돌리지 않은 까닭, 빈 값만 돌려준 메서드). 리포트에 이 컴퓨터의 경로가 없는지와, 이 세션의 폴더가 임시 폴더에 남지 않았는지도 본다.</summary>
    static void AssertEntries(CliRun run, params (string Id, string Verdict, string Stubs, string Reasons)[] expected)
    {
        CollectionAssert.AreEqual(expected, run.Ids.Select(id => (id, run.Verdict(id), CountsOf(run.Entry(id)), ReasonsOf(run.Entry(id)))).ToArray(), run.Stdout + run.Stderr);
        Assert.DoesNotContain(Repository.Prefix, run.Stdout, "The report has a path of this computer.");
        Assert.IsEmpty(Directory.GetFileSystemEntries(Path.GetTempPath(), $"*{run.Root.GetProperty("session").GetString()}*"), "A temporary folder of this session is left.");
    }

    /// <summary>어느 앱을 무엇을 틀리게 해서 돌렸는지 알리는 줄. 앱의 차례는 빌드가 정하고, 대상 프레임워크가 여럿인 앱의 같은 줄은 되풀이돼도 된다.</summary>
    static void AssertWrongCode(CliRun run, params string[] expected) =>
        CollectionAssert.AreEqual(expected.Select(line => "proofmark: " + line).ToArray(), run.Stderr.Split('\n').Select(line => line.Trim()).Where(line => line.Contains(" on wrong code in ", StringComparison.Ordinal)).Distinct().Order(StringComparer.Ordinal).ToArray(), run.Stderr);

    static string CountsOf(JsonElement entry)
    {
        if (!entry.TryGetProperty("stubs", out _)) return "";
        var (rejected, total) = StubsOf(entry);
        return string.Create(CultureInfo.InvariantCulture, $"{rejected}/{total}");
    }

    static string ReasonsOf(JsonElement entry) => string.Join(' ', [.. NotTriedOf(entry) is { } why ? [why.Reason] : (string[])[], .. NotRejectedOf(entry).Select(n => n.Reason), .. AlwaysBlankOf(entry)]);

    const string Product = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>""";

    /// <summary>임시 폴더의 사용자 저장소.</summary>
    sealed class Repository : IDisposable
    {
        /// <summary>폴더의 이름이 이것으로 시작한다. 그 아래의 절대 경로에는 이것이 있다.</summary>
        public const string Prefix = "proofmark-rejection-";

        /// <summary>링크가 풀린 경로로 쓴다. macOS의 임시 폴더는 링크인 /var 아래라, 그대로 쓰면 같은 프로젝트가 두 경로로 보여 restore가 거쳐 온 참조(Web에서 Shop을 거친 Rules)를 잃는다.</summary>
        readonly DirectoryInfo root = new(FolderCopy.Real(Directory.CreateTempSubdirectory(Prefix).FullName));

        public Repository() => File.Copy(Path.Combine(TestApps.RepositoryRoot(), "global.json"), At("global.json"));

        public string At(string relative) => Path.Combine(root.FullName, relative);

        public void Write(string relative, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(At(relative))!);
            File.WriteAllText(At(relative), text.ReplaceLineEndings("\n") + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        static string Engine { get; } = $"""<Reference Include="{Path.Combine(AppContext.BaseDirectory, "Proofmark.dll")}" /><Analyzer Include="{Path.Combine(AppContext.BaseDirectory, "Proofmark.Generators.dll")}" />""";

        public static string MSTest(string frameworks, string items, string properties = "") => Tests("MSTest.Sdk/4.5.3", frameworks + "<EnableMicrosoftTestingExtensionsCodeCoverage>false</EnableMicrosoftTestingExtensionsCodeCoverage>" + properties, items);

        public static string Tests(string sdk, string properties, string items) => $"""
            <Project Sdk="{sdk}">
              <PropertyGroup>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
                {properties}
              </PropertyGroup>
              <ItemGroup>
                {Engine}{items}
              </ItemGroup>
            </Project>
            """;

        /// <summary>거부로 판정하는 proofmark test.</summary>
        public static CliRun Test(params string[] arguments)
        {
            using var stdout = new StringWriter(CultureInfo.InvariantCulture);
            using var stderr = new StringWriter(CultureInfo.InvariantCulture);
            var exitCode = HarnessEntry.TestByRejection(arguments, stdout, stderr);
            return new(exitCode, stdout.ToString(), stderr.ToString());
        }

        public void Dispose() => Delete(root);
    }
}
