namespace Proofmark.Cli.Tests;

/// <summary>
/// 계산만 하는 흔한 property는 골라진다: <see cref="PropertyReach.Closed"/>와 <see cref="PropertyReach.Direct"/>가 함께 있고, 까닭(<see cref="PlannedProperty.LeftOut"/>)이 없다. 골라지지 않으면 틀린 코드로 돌리지 않고, 맞게 쓴 property도 증명되지 않는다.
/// 테스트 도구의 진짜 어셈블리와 생성기를 쓴다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>여러 단언 묶기는 MSTest의 Assert.Scope, xUnit의 Assert.Multiple, NUnit의 Assert.Multiple과 EnterMultipleScope, TUnit의 Assert.Multiple이다.</item>
/// <item>사용자의 형식을 리플렉션으로 읽는 단언(Equivalent 등)이 계산만 하는 형식에서 골라져야 하는지는 정하지 않았다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class ClosedCodeChosenTests
{
    /// <summary>도구마다 흔한 단언. await가 든 것은 비동기 property에 넣는다.</summary>
    static readonly Dictionary<string, string> Assertions = new(StringComparer.Ordinal)
    {
        ["MSTest equality"] = "Assert.AreEqual(x + x, Numbers.Twice(x));",
        ["MSTest equality with a message"] = """Assert.AreEqual(x + x, Numbers.Twice(x), $"for {x}");""",
        ["MSTest truth"] = "Assert.IsTrue(Numbers.Twice(x) >= x); Assert.IsFalse(Numbers.Twice(x) < x);",
        ["MSTest comparison"] = "Assert.IsGreaterThanOrEqualTo(x, Numbers.Twice(x)); Assert.IsInRange(0, 200, Numbers.Twice(x));",
        ["MSTest collection"] = "Assert.HasCount(2, new[] { x, x }); Assert.Contains(x, new[] { x }); CollectionAssert.AreEqual(new[] { x }, new[] { x });",
        ["MSTest string"] = """Assert.StartsWith("a", "a" + x); StringAssert.Contains("a" + x, "a");""",
        ["MSTest null and type"] = "Assert.IsNotNull(new Line(1m, x)); Assert.IsInstanceOfType<Line>(new Line(1m, x));",
        ["MSTest exception"] = "Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Numbers.Positive(-x));",
        ["MSTest async exception"] = "await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => Numbers.PositiveAsync(-x));",
        ["MSTest several assertions"] = "\n#pragma warning disable MSTESTEXP\nusing (Assert.Scope()) { Assert.AreEqual(x + x, Numbers.Twice(x)); Assert.IsTrue(x >= 0); }\n",
        ["MSTest failure"] = """if (Numbers.Twice(x) < 0) Assert.Fail("negative");""",
        ["xUnit equality"] = "Assert.Equal(x + x, Numbers.Twice(x));",
        ["xUnit truth"] = """Assert.True(Numbers.Twice(x) >= x, "smaller"); Assert.False(Numbers.Twice(x) < x);""",
        ["xUnit comparison"] = "Assert.InRange(Numbers.Twice(x), 0, 200);",
        ["xUnit collection"] = "Assert.Equal(new[] { x }, new List<int> { x }); Assert.Contains(x, new[] { x }); Assert.Single(new[] { x }); Assert.All(new[] { x }, one => Assert.Equal(x, one));",
        ["xUnit string"] = """Assert.StartsWith("a", "a" + x); Assert.Contains("a", "a" + x);""",
        ["xUnit null and type"] = "Assert.NotNull(new Line(1m, x)); Assert.IsType<Line>(new Line(1m, x));",
        ["xUnit exception"] = "Assert.Throws<ArgumentOutOfRangeException>(() => Numbers.Positive(-x));",
        ["xUnit async exception"] = "await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Numbers.PositiveAsync(-x));",
        ["xUnit recorded exception"] = "Assert.IsType<ArgumentOutOfRangeException>(Record.Exception(() => Numbers.Positive(-x))); Assert.IsType<ArgumentOutOfRangeException>(await Record.ExceptionAsync(() => Numbers.PositiveAsync(-x)));",
        // xUnit의 분석기(xUnit1051)가 이 토큰을 넘기라고 권한다. 프레임워크가 돌지 않는 새 프로세스에서는 취소되지 않는 토큰이다.
        ["xUnit token of the test"] = "TestContext.Current.CancellationToken.ThrowIfCancellationRequested(); Assert.Equal(x + x, Numbers.Twice(x));",
        ["xUnit several assertions"] = "Assert.Multiple(() => Assert.Equal(x + x, Numbers.Twice(x)), () => Assert.True(x >= 0));",
        ["NUnit equality"] = "Assert.That(Numbers.Twice(x), Is.EqualTo(x + x));",
        ["NUnit classic equality"] = "NUnit.Framework.Legacy.ClassicAssert.AreEqual(x + x, Numbers.Twice(x));",
        ["NUnit truth"] = "Assert.That(Numbers.Twice(x) >= x); Assert.That(Numbers.Twice(x) < x, Is.False);",
        ["NUnit comparison"] = "Assert.That(Numbers.Twice(x), Is.GreaterThanOrEqualTo(x).And.LessThan(201)); Assert.That(x, Is.InRange(0, 100));",
        ["NUnit tolerance"] = "Assert.That(x / 3.0, Is.EqualTo(x / 3.0).Within(0.001));",
        ["NUnit collection"] = "Assert.That(new[] { x, 1 }, Is.EquivalentTo(new[] { 1, x })); Assert.That(new[] { x }, Has.Member(x)); Assert.That(new[] { x }, Is.Ordered); Assert.That(new[] { x }, Is.Not.Empty);",
        ["NUnit collection size"] = "Assert.That(new List<int> { x }, Has.Count.EqualTo(1));",
        ["NUnit string"] = """Assert.That("a" + x, Does.StartWith("a")); Assert.That("a" + x, Does.Contain("a"));""",
        ["NUnit null and type"] = "Assert.That(new Line(1m, x), Is.Not.Null); Assert.That(new Line(1m, x), Is.TypeOf<Line>());",
        ["NUnit exception"] = "Assert.Throws<ArgumentOutOfRangeException>(() => Numbers.Positive(-x));",
        ["NUnit exception constraint"] = "Assert.That(() => Numbers.Positive(-x), Throws.TypeOf<ArgumentOutOfRangeException>());",
        ["NUnit async exception"] = "await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Numbers.PositiveAsync(-x));",
        ["NUnit several assertions"] = "Assert.Multiple(() => { Assert.That(Numbers.Twice(x), Is.EqualTo(x + x)); Assert.That(x, Is.Not.Negative); });",
        ["NUnit scope of assertions"] = "using (Assert.EnterMultipleScope()) { Assert.That(Numbers.Twice(x), Is.EqualTo(x + x)); Assert.That(x, Is.Not.Negative); }",
        ["TUnit equality"] = "await Assert.That(Numbers.Twice(x)).IsEqualTo(x + x);",
        ["TUnit truth"] = "await Assert.That(Numbers.Twice(x) >= x).IsTrue(); await Assert.That(Numbers.Twice(x) < x).IsFalse();",
        ["TUnit comparison"] = "await Assert.That(Numbers.Twice(x)).IsGreaterThanOrEqualTo(x).And.IsLessThan(201);",
        ["TUnit collection"] = "await Assert.That(new[] { x, 1 }).IsEquivalentTo(new[] { x, 1 }); await Assert.That(new[] { x }).Contains(x); await Assert.That(new List<int> { x }).IsNotEmpty();",
        ["TUnit string"] = """await Assert.That("a" + x).StartsWith("a"); await Assert.That("a" + x).Contains("a");""",
        ["TUnit null and type"] = "await Assert.That(new Line(1m, x)).IsNotNull(); await Assert.That((object)new Line(1m, x)).IsTypeOf<Line>();",
        ["TUnit exception"] = "await Assert.That(() => Numbers.Positive(-x)).Throws<ArgumentOutOfRangeException>();",
        ["TUnit async exception"] = "await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Numbers.PositiveAsync(-x));",
        ["TUnit several assertions"] = "using (Assert.Multiple()) { await Assert.That(Numbers.Twice(x)).IsEqualTo(x + x); await Assert.That(x).IsGreaterThanOrEqualTo(0); }",
    };

    public static IEnumerable<string> AssertionNames => Assertions.Keys;

    [TestMethod]
    [DynamicData(nameof(AssertionNames))]
    public void A_common_assertion_is_only_computing(string name)
    {
        var framework = TestFramework.Named(name.Split(' ')[0]);
        AssertChosen(TestApps.Property(framework, CodeOf(framework, Assertions[name])));
    }

    /// <summary>사용자는 Release로도 돌린다. 컴파일러가 비동기 메서드의 상태를 구조체로 만들고 지역 변수를 줄인다.</summary>
    [TestMethod]
    [DataRow("MSTest exception")]
    [DataRow("MSTest async exception")]
    [DataRow("xUnit async exception")]
    [DataRow("NUnit exception constraint")]
    [DataRow("TUnit equality")]
    public void A_release_build_is_chosen_too(string name)
    {
        var framework = TestFramework.Named(name.Split(' ')[0]);
        AssertChosen(TestApps.Property(framework, CodeOf(framework, Assertions[name]), optimized: true));
    }

    static string CodeOf(TestFramework framework, string body) => body.Contains("await ", StringComparison.Ordinal) ? TestApps.AsyncBody(framework, body) : TestApps.Body(framework, body);

    /// <summary>계산에 흔히 쓰는 .NET. 단언은 저마다 도구의 것이 아니라 예외로 한다: 떨어지면 까닭은 그 .NET이다.</summary>
    static readonly Dictionary<string, string> Computing = new(StringComparer.Ordinal)
    {
        ["LINQ"] = "Check(Enumerable.Range(0, x).Where(i => i % 2 == 0).Select(i => i * 2).OrderByDescending(i => i).GroupBy(i => i % 3).ToDictionary(g => g.Key, g => g.Sum()).Count <= 3);",
        ["string.Format"] = """Check(string.Format(CultureInfo.InvariantCulture, "{0:N2} {1,5}", x, "a").Length > 5);""",
        ["interpolated string"] = """Check($"{x:D3}-{new Line(1.5m, x)}".Length > 3);""",
        ["string methods"] = """Check(string.Join(',', "b,a".Split(',').Order()).Trim().ToUpperInvariant().Replace("A", "C").IndexOf('C') == 0);""",
        ["StringBuilder"] = """Check(new StringBuilder().Append(x).AppendLine("a").ToString().Length > 1);""",
        ["regular expression"] = """Check(System.Text.RegularExpressions.Regex.IsMatch("a" + x, "^a[0-9]+$")); Check(new System.Text.RegularExpressions.Regex("[0-9]").Replace("a1", "b") == "ab");""",
        ["decimal"] = """Check(Math.Round(x * 1.005m, 2, MidpointRounding.AwayFromZero) >= x); Check(decimal.Parse("1.5", CultureInfo.InvariantCulture) == 1.5m);""",
        ["dates"] = "var day = new DateOnly(2024, 1, 31).AddMonths(x); Check(new DateTime(2024, 1, 1).AddDays(x) - new DateTime(2024, 1, 1) == TimeSpan.FromDays(x)); Check(day.DayOfWeek <= DayOfWeek.Saturday);",
        ["parsing"] = "Check(int.TryParse(x.ToString(CultureInfo.InvariantCulture), out var read) && read == x);",
        ["collections"] = "Dictionary<string, int> all = new() { [\"a\"] = x }; HashSet<int> some = [x, 1]; Queue<int> line = new(some); Check(all[\"a\"] == x && line.Dequeue() == x);",
        ["span and array"] = "var all = new[] { x, 3, 1 }; Array.Sort(all); Check(all.AsSpan()[1..].Length == 2 && all[^1] >= 3);",
        ["records and patterns"] = "var line = new Line(2m, x) with { Count = 3 }; Check(line is { Count: 3, Price: > 1m } && line == new Line(2m, 3));",
        ["big numbers"] = "Check(System.Numerics.BigInteger.Pow(2, x) >= 1);",
        ["product"] = "Check(new Cart([new(1.25m, x)]).Total == 1.25m * x);",
        ["waiting for an async method"] = "Check(new Cart([new(2m, x)]).TotalAsync().GetAwaiter().GetResult() == 2m * x);",
        ["generated values"] = "var all = d.Draw(Gen.List(Gen.Compose(one => new Line(one.Draw(Gen.Int(0, 100)) / 100m, one.Draw(Gen.Element(1, 2, 3)))))); Check(new Cart(all).Total >= 0);",
        ["exception"] = "try { Numbers.Positive(-1); Check(false); } catch (ArgumentOutOfRangeException error) when (error.ParamName == \"x\") { }",
    };

    public static IEnumerable<string> ComputingNames => Computing.Keys;

    [TestMethod]
    [DynamicData(nameof(ComputingNames))]
    public void Common_computing_is_chosen(string name) => AssertChosen(TestApps.Property(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, Computing[name],
        """static void Check(bool holds) { if (!holds) throw new InvalidOperationException("It does not hold."); }""")));

    [TestMethod]
    public void An_async_body_is_chosen() =>
        AssertChosen(TestApps.Property(TestFramework.MSTest, TestApps.AsyncBody(TestFramework.MSTest, "Assert.AreEqual(2m * x, await new Cart([new(2m, x)]).TotalAsync().ConfigureAwait(false));")));

    /// <summary>시간을 다루는 제품에는 가짜 시계를 넘긴다. 그 기반 클래스의 생성자를 부르는 것은 시계를 보는 것이 아니다.</summary>
    [TestMethod]
    public void A_property_that_hands_in_its_own_clock_is_chosen() =>
        AssertChosen(TestApps.Property(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Assert.AreEqual(x > 9, Store.Coupon.IsExpired(new Fixed(x)));",
            "sealed class Fixed(int days) : TimeProvider { public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddDays(days); }"),
            product: "namespace Store; public static class Coupon { public static bool IsExpired(TimeProvider time) => time.GetUtcNow() >= new DateTimeOffset(2026, 1, 11, 0, 0, 0, TimeSpan.Zero); }"));

    /// <summary>xUnit은 정적 클래스의 테스트도 돌린다. 컴파일러는 정적 클래스에도 abstract를 붙이지만, 만들 인스턴스가 없을 뿐이다.</summary>
    [TestMethod]
    public void A_static_class_is_chosen() =>
        AssertChosen(TestApps.Property(TestFramework.XUnit, "public static class Props { [Fact, Proposition] public static void P() => Prop.Check(d => { var x = d.Draw(Gen.Int(0, 100)); Assert.Equal(x + x, Numbers.Twice(x)); }); }"));

    /// <summary>
    /// 생성된 코드가 앱에 정말 들어 있는가. 없으면 위의 줄들은 생성기의 모듈 초기화와 xUnit이 붙이는 특성을 시험하지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("xUnit")]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    public void The_apps_have_the_code_the_tools_add(string name)
    {
        var framework = TestFramework.Named(name);
        var (starts, attributes) = TestApps.Added(framework, TestApps.Source(framework, TestApps.Body(framework, "_ = Numbers.Twice(x);")));
        Assert.IsTrue(starts.Any(static s => s.StartsWith("Proofmark.Generated.", StringComparison.Ordinal)), string.Join(", ", starts));
        Assert.AreEqual(name == "TUnit", starts.Any(static s => s.StartsWith("TUnit", StringComparison.Ordinal)), string.Join(", ", starts));
        Assert.AreEqual(name == "xUnit", attributes.Any(static a => a.StartsWith("Xunit.", StringComparison.Ordinal)), string.Join(", ", attributes));
    }

    /// <summary>예제 저장소의 property 둘. 이슈 #345의 완료 조건이다.</summary>
    [TestMethod]
    public void The_example_of_the_order_service_is_chosen()
    {
        var example = Path.Combine(TestApps.RepositoryRoot(), "examples", "order-service");
        string[] files = [.. Directory.EnumerateFiles(example, "*.cs", SearchOption.AllDirectories).Where(f => !f.Split(Path.DirectorySeparatorChar).Any(static p => p is "bin" or "obj"))];
        const string Usings = "using System.Collections.Generic;\nusing System.Linq;\nusing Microsoft.VisualStudio.TestTools.UnitTesting;\n";
        var product = File.ReadAllText(files.Single(f => Path.GetFileName(f) == "Order.cs"));
        var tests = File.ReadAllText(files.Single(f => Path.GetFileName(f) == "OrderTotalProperties.cs"));
        // 앱에는 using Proofmark이 이미 있다.
        var plan = TestApps.Plan(TestFramework.MSTest, [Usings + tests.Replace("using Proofmark;", "", StringComparison.Ordinal)], product: "using System.Collections.Generic;\nusing System.Linq;\n" + product);
        Assert.HasCount(2, plan);
        foreach (var property in plan) AssertChosen(property);
    }

    // ---- 아직 고르지 않는 것 ----

    /// <summary>안에서 리플렉션과 동적 코드를 쓴다. 고르게 되면 이 줄을 위로 옮긴다.</summary>
    [TestMethod]
    [DataRow("""_ = System.Text.Json.JsonSerializer.Serialize(new Line(1m, x));""")]
    [DataRow("""_ = System.Xml.Linq.XElement.Parse("<a/>").Name;""")]
    public void JSON_and_XML_are_left_out_for_now(string body) => Assert.IsFalse(TestApps.Reach(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, body)).HasFlag(PropertyReach.Closed));

    /// <summary>제품에 둔다. property가 제 프로젝트의 [GeneratedRegex]를 부르면 앱이 PMG011로 빌드되지 않는다.</summary>
    [TestMethod]
    public void A_generated_regular_expression_is_left_out_for_now() => Assert.IsFalse(TestApps.Reach(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, """Assert.IsTrue(Store.Codes.Code().IsMatch("a" + x));"""),
        product: """namespace Store; public static partial class Codes { [System.Text.RegularExpressions.GeneratedRegex("^a[0-9]+$")] public static partial System.Text.RegularExpressions.Regex Code(); }""", generators: TestApps.RegexGenerators()).HasFlag(PropertyReach.Closed));

    static void AssertChosen(PlannedProperty property)
    {
        Assert.AreEqual(PropertyReach.Closed | PropertyReach.Direct, property.Reach & (PropertyReach.Closed | PropertyReach.Direct), $"This only computes, but it is left out: {property.Reach}.");
        Assert.IsNull(property.LeftOut);
    }
}
