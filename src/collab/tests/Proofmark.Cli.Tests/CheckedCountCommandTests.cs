using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #157: 네 프레임워크와 AwesomeAssertions의 실제 프로젝트를 임시 폴더에 만들어 진짜 <c>proofmark test</c>로 한 번씩 돌린다. 프로젝트마다 여러 모양의 단언(제네릭, 보간 문자열,
/// Span, 비공개 형식, 익명 형식, 식 트리, 메서드 그룹, 제네릭 형식 안)을 쓰고 경고를 오류로 본다. 엔진이 단언을 세려고 사용자 컴파일에 코드를 더한다면 여기서 깨진다.
/// AwesomeAssertions는 NUnit 위에서 돈다. NUnit이 스스로 세는 단언 수(TestContext.AssertCount)는 그 단언을 세지 않으므로, 그 수만 믿으면 단언한 property를 "닿지 않음"으로 본다.
/// 까닭을 가르려고 나눴다: <see cref="Real_project_builds_without_warnings_and_passes"/>는 처음부터 통과하고 구현 뒤에도 통과해야 한다(회귀를 지킨다).
/// 나머지는 #157 때문에 실패한다. 판정(증명됨)은 #226이 있어야 하므로 <see cref="CheckedCountTests"/>가 따로 본다.
/// 초안 밖 가정은 <see cref="CheckedCountTests"/>에 적었다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class CheckedCountCommandTests
{
    const string MSTest = "MSTest";
    const string NUnit = "NUnit";
    const string XUnit = "xUnit v3";
    const string TUnit = "TUnit";
    const string Awesome = "AwesomeAssertions";

    const string Direct = "Shop.Tests.Direct";
    const string Empty = "Shop.Tests.Empty";
    const string Shapes = "Shop.Tests.Shapes";
    const string Thrown = "Shop.Tests.Thrown";
    const string Thin = "Shop.Tests.Thin";

    static readonly string[] All = [Direct, Empty, Shapes, Thin, Thrown];

    /// <summary>완료 조건 7: 경고를 오류로 보는 프로젝트가 빌드되고, 모든 property가 돌아 통과한다.</summary>
    [TestMethod]
    [DataRow(MSTest)]
    [DataRow(NUnit)]
    [DataRow(XUnit)]
    [DataRow(TUnit)]
    [DataRow(Awesome)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Real_project_builds_without_warnings_and_passes(string framework)
    {
        var run = Runs[framework].Value;

        CollectionAssert.AreEqual(All, run.Ids, $"{framework}\n{run.Stdout}\n{run.Stderr}");
        foreach (var id in All) Assert.IsTrue(run.Verdict(id) is Proven or NotProven, $"{framework}: {id} passes.\n{run.Stdout}\n{run.Stderr}");
        Assert.DoesNotContain(": warning ", run.Stderr, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>완료 조건 1과 2: 리포트에 수가 있고, 적게 검사한 property의 까닭이 표준 오류에 있다.</summary>
    [TestMethod]
    [DataRow(MSTest)]
    [DataRow(NUnit)]
    [DataRow(XUnit)]
    [DataRow(TUnit)]
    [DataRow(Awesome)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Real_project_reports_how_many_inputs_were_checked(string framework)
    {
        var run = Runs[framework].Value;

        Assert.AreEqual((20L, 20L, 0L), CheckedCountTests.Inputs(run, Direct), run.Stdout);
        var (requested, kept, discarded) = CheckedCountTests.Inputs(run, Thin);
        Assert.AreEqual((20L, 3L), (requested, kept), run.Stdout);
        Assert.IsGreaterThan(0L, discarded);
        StringAssert.Contains(Assert.ContainsSingle(CheckedCountTests.Lines(run, Thin, "generator"), run.Stderr), "3 of 20");
        Assert.AreEqual(NotProven, run.Verdict(Thin), run.Stdout);
    }

    /// <summary>
    /// 완료 조건 3과 4: 단언한 property를 닿지 않았다고 하지 않고, 닿지 않은 것과 throw만 쓴 것을 가른다. 모양이 섞인 property는 셀 수 없는 것이 있을 수 있으므로 "none"만 아니면 된다.
    /// </summary>
    [TestMethod]
    [DataRow(MSTest)]
    [DataRow(NUnit)]
    [DataRow(XUnit)]
    [DataRow(TUnit)]
    [DataRow(Awesome)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Real_project_reports_whether_an_assertion_was_reached(string framework)
    {
        var run = Runs[framework].Value;

        List<string> wrong = [];
        foreach (var (id, allowed) in ((string, string[])[])[(Direct, ["reached"]), (Empty, ["none"]), (Thrown, ["not-counted"]), (Shapes, ["reached", "not-counted"])])
            if (!allowed.Contains(CheckedCountTests.Assertions(run, id))) wrong.Add($"{id}: expected {string.Join(" or ", allowed)}, got {CheckedCountTests.Assertions(run, id)}");

        Assert.IsEmpty(wrong, $"{framework}\n{string.Join("\n", wrong)}\n{run.Stdout}\n{run.Stderr}");
        Assert.AreEqual(NotProven, run.Verdict(Empty), run.Stdout);
    }

    // ---- 프레임워크마다 한 번만 돌린 결과 ----

    static readonly Dictionary<string, Lazy<CliRun>> Runs = Frameworks().ToDictionary(f => f.Name, f => new Lazy<CliRun>(() => Execute(f)), StringComparer.Ordinal);

    static CliRun Execute(Framework framework)
    {
        var root = Directory.CreateTempSubdirectory("proofmark-checked-count-");
        try
        {
            return RunCli("test", "--", "--project", Repository(root.FullName, framework));
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 프레임워크마다 다른 곳. <paramref name="Equal"/>은 EXPECTED와 ACTUAL이 같다는 단언 문장, <paramref name="Shapes"/>는 여러 모양의 단언(변수 a는 1 이상의 int다),
    /// <paramref name="Generic"/>은 제네릭 형식 안의 단언(T item은 null이 아니다)이다.
    /// <paramref name="Token"/>은 CheckAsync에 넘기는 취소 토큰이다. xUnit의 분석기(xUnit1051)는 토큰을 넘기지 않은 CheckAsync 호출에 경고한다.
    /// </summary>
    sealed record Framework(string Name, string Sdk, string Properties, string Packages, string Usings, string Suite, string Test, string Equal, string Shapes, string Generic, string Token = "");

    static Framework[] Frameworks() =>
    [
        new(MSTest, "MSTest.Sdk/4.5.3", "", "", "using Microsoft.VisualStudio.TestTools.UnitTesting;", "[TestClass]", "[TestMethod]",
            "Assert.AreEqual(EXPECTED, ACTUAL);",
            """
            Assert.AreEqual(new Pair(a, "x"), new Pair(a, "x"));
                    Assert.AreEqual(new { Value = a }, new { Value = a });
                    Assert.AreEqual<object>(a, a, $"value {a}");
                    Assert.IsTrue(a > 0, $"value {a}");
                    Assert.HasCount(1, new List<Pair> { new(a, "x") });
                    CollectionAssert.AreEqual(new[] { a }, new[] { a });
                    StringAssert.Contains($"value {a}", "value");
                    var caught = Assert.ThrowsExactly<FormatException>(() => int.Parse("x"));
                    Assert.IsNotNull(caught);
                    new List<object?> { a }.ForEach(item => Assert.IsNotNull(item));
                    await Assert.ThrowsExactlyAsync<FormatException>(async () => { await Task.Yield(); throw new FormatException(); });
            """,
            "Assert.IsNotNull(item);"),
        new(NUnit, "Microsoft.NET.Sdk", "<OutputType>Exe</OutputType><EnableNUnitRunner>true</EnableNUnitRunner>", NUnitPackages,
            "using NUnit.Framework;", "[TestFixture]", "[Test]",
            "Assert.That(ACTUAL, Is.EqualTo(EXPECTED));",
            """
            Assert.That(new Pair(a, "x"), Is.EqualTo(new Pair(a, "x")));
                    Assert.That(new { Value = a }, Is.EqualTo(new { Value = a }));
                    Assert.That(a > 0, $"value {a}");
                    Assert.That(() => a, Is.GreaterThan(0));
                    Assert.That(new[] { a }, Has.Length.EqualTo(1).And.Contains(a));
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(a, Is.Positive);
                        Assert.That(a, Is.Not.Zero);
                    }

                    Assert.Throws<FormatException>(() => int.Parse("x"));
                    new List<object?> { a }.ForEach(item => Assert.That(item, Is.Not.Null));
                    await Assert.ThatAsync(async () => { await Task.Yield(); return a; }, Is.EqualTo(a));
            """,
            "Assert.That(item, Is.Not.Null);"),
        new(XUnit, "Microsoft.NET.Sdk", "<OutputType>Exe</OutputType>", """<PackageReference Include="xunit.v3" Version="4.0.2" />""",
            "using Xunit;", "", "[Fact]",
            "Assert.Equal(EXPECTED, ACTUAL);",
            """
            Assert.Equal(new Pair(a, "x"), new Pair(a, "x"));
                    Assert.Equal(new { Value = a }, new { Value = a });
                    Assert.True(a > 0, $"value {a}");
                    Assert.Equal(new[] { a }.AsSpan(), new[] { a }.AsSpan());
                    var one = Assert.Single(new List<Pair> { new(a, "x") });
                    Assert.Collection(new[] { one }, pair => Assert.Equal(a, pair.Left));
                    Assert.All(new[] { a }, item => Assert.InRange(item, 1, 100));
                    Assert.IsType<int>((object)a);
                    Assert.Throws<FormatException>(() => { int.Parse("x"); });
                    new List<object?> { a }.ForEach(Assert.NotNull);
                    await Assert.ThrowsAsync<FormatException>(async () => { await Task.Yield(); throw new FormatException(); });
            """,
            "Assert.NotNull(item);", ", TestContext.Current.CancellationToken"),
        new(TUnit, "Microsoft.NET.Sdk", "<OutputType>Exe</OutputType>", """<PackageReference Include="TUnit" Version="1.90.3" />""",
            "using TUnit.Core;", "", "[Test]",
            "await Assert.That(ACTUAL).IsEqualTo(EXPECTED);",
            """
            await Assert.That(new Pair(a, "x")).IsEqualTo(new Pair(a, "x"));
                    await Assert.That(new { Value = a }).IsEqualTo(new { Value = a });
                    await Assert.That(a > 0).IsTrue();
                    await Assert.That(a).IsGreaterThan(0).And.IsLessThan(1_000);
                    await Assert.That(new[] { a }).Contains(a);
                    await Assert.That(() => { int.Parse("x"); }).Throws<FormatException>();
                    using (Assert.Multiple())
                    {
                        await Assert.That(a).IsNotEqualTo(0);
                        await Assert.That($"value {a}").StartsWith("value");
                    }
            """,
            "await Assert.That((object?)item).IsNotNull();"),
        new(Awesome, "Microsoft.NET.Sdk", "<OutputType>Exe</OutputType><EnableNUnitRunner>true</EnableNUnitRunner>",
            NUnitPackages + """<PackageReference Include="AwesomeAssertions" Version="9.3.0" />""",
            "using AwesomeAssertions;\nusing AwesomeAssertions.Execution;\nusing NUnit.Framework;", "[TestFixture]", "[Test]",
            "ACTUAL.Should().Be(EXPECTED);",
            """
            new Pair(a, "x").Should().Be(new Pair(a, "x"));
                    new { Value = a }.Should().BeEquivalentTo(new { Value = a });
                    (a > 0).Should().BeTrue($"value {a} is positive");
                    a.Should().BePositive().And.BeLessThan(1_000);
                    new[] { a }.Should().ContainSingle().Which.Should().Be(a);
                    new List<Pair> { new(a, "x") }.Should().OnlyContain(pair => pair.Left == a);
                    using (new AssertionScope())
                    {
                        a.Should().NotBe(0);
                    }

                    Action parse = () => int.Parse("x");
                    parse.Should().Throw<FormatException>();
                    Func<Task> fail = async () => { await Task.Yield(); throw new FormatException(); };
                    await fail.Should().ThrowAsync<FormatException>();
            """,
            "item.Should().NotBeNull();"),
    ];

    const string NUnitPackages = """<PackageReference Include="NUnit" Version="4.6.1" /><PackageReference Include="NUnit3TestAdapter" Version="6.4.0" />""";

    /// <summary>src/Shop(제품)과 tests/Shop.Tests를 만들고 테스트 프로젝트 폴더를 돌려준다.</summary>
    static string Repository(string root, Framework framework)
    {
        var repo = RepositoryRoot();
        File.Copy(Path.Combine(repo, "global.json"), Path.Combine(root, "global.json"));
        Write(root, "src/Shop/Shop.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
            </Project>
            """);
        Write(root, "src/Shop/Order.cs", """
            namespace Shop;

            public static class Order
            {
                public static int Add(int a, int b) => a + b;

                // 늘 빈 목록만 돌려주는 틀린 구현.
                public static IReadOnlyList<int> Items(int count) => [];
            }
            """);
        Write(root, "tests/Shop.Tests/Shop.Tests.csproj", $"""
            <Project Sdk="{framework.Sdk}">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                <NuGetAudit>false</NuGetAudit>
                <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
                {framework.Properties}
              </PropertyGroup>
              <ItemGroup>
                {framework.Packages}
                <ProjectReference Include="../../src/Shop/Shop.csproj" />
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "src", "Proofmark.csproj")}" />
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "gen", "Proofmark.Generators.csproj")}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
              </ItemGroup>
            </Project>
            """);
        Write(root, "tests/Shop.Tests/OrderProperties.cs", Tests
            .Replace("$USINGS$", framework.Usings, StringComparison.Ordinal)
            .Replace("$SUITE$", framework.Suite, StringComparison.Ordinal)
            .Replace("$TEST$", framework.Test, StringComparison.Ordinal)
            .Replace("$DIRECT$", Equal("a + 1", "sum"), StringComparison.Ordinal)
            .Replace("$ITEM$", Equal("a", "item"), StringComparison.Ordinal)
            .Replace("$SHAPES$", framework.Shapes, StringComparison.Ordinal)
            .Replace("$GENERIC$", framework.Generic, StringComparison.Ordinal)
            .Replace("$TOKEN$", framework.Token, StringComparison.Ordinal));
        return Path.Combine(root, "tests", "Shop.Tests");

        string Equal(string expected, string actual) => framework.Equal.Replace("EXPECTED", expected, StringComparison.Ordinal).Replace("ACTUAL", actual, StringComparison.Ordinal);
    }

    const string Tests = """
        $USINGS$
        using Proofmark;
        using Shop;

        namespace Shop.Tests;

        $SUITE$
        public sealed class OrderProperties
        {
            static readonly PropertyOptions Twenty = new() { Examples = 20 };

            static int kept;

            sealed record Pair(int Left, string Right);

            static class Generic<T> where T : class
            {
                public static async Task Holds(T item)
                {
                    await Task.Yield();
                    $GENERIC$
                }
            }

            $TEST$
            [Proposition(Id = "Shop.Tests.Direct")]
            public async Task Adds() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                await Task.Yield();
                var sum = Order.Add(a, 1);
                $DIRECT$
            }, Twenty$TOKEN$);

            $TEST$
            [Proposition(Id = "Shop.Tests.Empty")]
            public async Task Items_are_right() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 9));
                await Task.Yield();
                foreach (var item in Order.Items(a))
                {
                    $ITEM$
                }
            }, Twenty$TOKEN$);

            $TEST$
            [Proposition(Id = "Shop.Tests.Shapes")]
            public async Task Every_shape_of_assertion_compiles() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                $SHAPES$
                await Generic<Pair>.Holds(new Pair(a, "x"));
            }, Twenty$TOKEN$);

            $TEST$
            [Proposition(Id = "Shop.Tests.Thrown")]
            public async Task Throws_by_hand() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                await Task.Yield();
                if (Order.Add(a, 1) <= a) throw new InvalidOperationException("not greater");
            }, Twenty$TOKEN$);

            $TEST$
            [Proposition(Id = "Shop.Tests.Thin")]
            public async Task Discards_nearly_everything() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100).Where(_ => kept < 3));
                await Task.Yield();
                var sum = Order.Add(a, 1);
                $DIRECT$
                kept++;
            }, Twenty$TOKEN$);
        }
        """;

    static void Write(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n") + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Proofmark.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Proofmark.slnx was not found above " + AppContext.BaseDirectory);
    }
}
