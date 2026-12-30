namespace Proofmark.Cli.Tests;

/// <summary>
/// 준비 코드는 그것이 있는 클래스의 property만 뺀다(Q670). 틀린 코드의 프로세스에서는 프레임워크를 시작하지 않으므로, 어셈블리의 준비와 다른 클래스의 것은 돌지 않는다.
/// 준비 코드는 모두 파일을 쓴다. 골라진 property 옆에 그런 코드가 있어도 되는 것이 약속이다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>"모르는 특성"은 프레임워크의 특성을 물려받거나 그 인터페이스를 구현한 사용자의 특성이다. 메서드에 있으면 그 메서드만, 클래스에 있으면 그 클래스를 뺀다.</item>
/// <item>System.Attribute만 물려받은 것은 메서드를 곧장 부를 때 아무도 만들지 않으므로 막지 않는다. 돌 코드가 스스로 특성을 읽으면 막는다(<see cref="ClosedCodeDangerTests"/>).</item>
/// <item>Dispose와 DisposeAsync는 계산만 해도 제 클래스의 뒷정리 코드다.</item>
/// <item>제 클래스에 [AssemblyInitialize]가 있으면 제 클래스의 준비 코드다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class ClosedCodeScopeTests
{
    const string Write = """File.WriteAllText("made.txt", "");""";

    static string Plain(TestFramework framework, string members = "", string head = "") => TestApps.Body(framework, "if (Numbers.Twice(x) != x + x) throw new InvalidOperationException();", members).Replace("class Props", "class Props" + head, StringComparison.Ordinal);

    /// <summary>property의 클래스 밖에 있는 것: 어셈블리의 특성, 다른 클래스.</summary>
    static readonly Dictionary<string, (string Assembly, string Beside)> Elsewhere = new(StringComparer.Ordinal)
    {
        ["MSTest nothing"] = ("", ""),
        ["MSTest assembly initialize"] = ("", $$"""[TestClass] public static class Setup { [AssemblyInitialize] public static void Start(TestContext context) { {{Write}} } [AssemblyCleanup] public static void Stop() { {{Write}} } }"""),
        ["MSTest global test initialize"] = ("", $$"""[TestClass] public static class Setup { [GlobalTestInitialize] public static void Start(TestContext context) { {{Write}} } }"""),
        ["MSTest setup of another class"] = ("", $$"""[TestClass] public sealed class Other { [TestInitialize] public void Start() { {{Write}} } [TestMethod] public void Test() { {{Write}} } }"""),
        ["MSTest own attribute on another class"] = ("", $$"""public sealed class LoggedAttribute : TestMethodAttribute { public override Task<TestResult[]> ExecuteAsync(ITestMethod test) { {{Write}} return base.ExecuteAsync(test); } } [TestClass] public sealed class Other { [Logged] public void Test() { } }"""),
        ["MSTest parallel tests"] = ("[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]", ""),
        ["MSTest data rows on another class"] = ("", "[TestClass] public sealed class Other { [TestMethod, DataRow(1)] public void Test(int one) { } }"),
        ["xUnit nothing"] = ("", ""),
        ["xUnit assembly fixture"] = ("[assembly: AssemblyFixture(typeof(App.Tests.Fixture))]", $$"""public sealed class Fixture { public Fixture() { {{Write}} } }"""),
        ["xUnit own attribute on the assembly"] = ("[assembly: App.Tests.Logged]", $$"""[AttributeUsage(AttributeTargets.Assembly)] public sealed class LoggedAttribute : Xunit.v3.BeforeAfterTestAttribute { public override void Before(System.Reflection.MethodInfo method, Xunit.v3.IXunitTest test) { {{Write}} } }"""),
        ["xUnit fixture of another class"] = ("", $$"""public sealed class Fixture { public Fixture() { {{Write}} } } public sealed class Other(Fixture fixture) : IClassFixture<Fixture> { [Fact] public void Test() => Assert.NotNull(fixture); }"""),
        ["xUnit tests in turn"] = ("[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]", ""),
        ["NUnit nothing"] = ("", ""),
        ["NUnit setup of the namespace"] = ("", $$"""[SetUpFixture] public sealed class Setup { [OneTimeSetUp] public void Start() { {{Write}} } [OneTimeTearDown] public void Stop() { {{Write}} } }"""),
        ["NUnit own attribute on the assembly"] = ("[assembly: App.Tests.Logged]", $$"""[AttributeUsage(AttributeTargets.Assembly)] public sealed class LoggedAttribute : TestActionAttribute { public override void BeforeTest(NUnit.Framework.Interfaces.ITest test) { {{Write}} } }"""),
        ["NUnit setup of another class"] = ("", $$"""public sealed class Other { [SetUp] public void Start() { {{Write}} } [Test] public void Test() { {{Write}} } }"""),
        ["NUnit parallel tests"] = ("[assembly: Parallelizable(ParallelScope.All)]", ""),
        ["TUnit nothing"] = ("", ""),
        ["TUnit setup of the assembly"] = ("", $$"""public static class Setup { [Before(Assembly)] public static void Start() { {{Write}} } [After(TestSession)] public static void Stop() { {{Write}} } }"""),
        ["TUnit setup of every test"] = ("", $$"""public static class Setup { [BeforeEvery(Test)] public static void Start(TestContext context) { {{Write}} } }"""),
        ["TUnit setup of another class"] = ("", $$"""public sealed class Other { [Before(Test)] public void Start() { {{Write}} } [Test] public void Run() { {{Write}} } }"""),
        ["TUnit own attribute on another class"] = ("", $$"""public sealed class LoggedAttribute : Attribute, TUnit.Core.Interfaces.ITestStartEventReceiver { public ValueTask OnTestStart(TestContext context) { {{Write}} return default; } } public sealed class Other { [Test, Logged] public void Run() { } }"""),
        ["TUnit tests in turn"] = ("[assembly: NotInParallel]", ""),
        // 생성기가 그 속성의 자료를 알리는 형식을 만들어 앱이 뜰 때 등록한다.
        ["TUnit data in a property of another class"] = ("", $$"""public sealed class Fixture { public Fixture() { {{Write}} } } public sealed class Other { [ClassDataSource<Fixture>] public required Fixture One { get; init; } [Test] public void Run() => _ = One; }"""),
    };

    public static IEnumerable<string> ElsewhereNames => Elsewhere.Keys;

    [TestMethod]
    [DynamicData(nameof(ElsewhereNames))]
    public void Setup_outside_the_class_does_not_leave_its_property_out(string name)
    {
        var framework = TestFramework.Named(name.Split(' ')[0]);
        var (assembly, beside) = Elsewhere[name];
        AssertChosen(TestApps.Reach(framework, Plain(framework) + "\n" + beside, assembly));
    }

    /// <summary>프레임워크의 특성을 물려받아 테스트 앞에서 파일을 쓰는 사용자의 특성과, 그것을 붙인 property의 특성들.</summary>
    static readonly Dictionary<string, (string Marks, string Attribute)> Unknown = new(StringComparer.Ordinal)
    {
        ["MSTest"] = ("[Logged, Proposition]", $$"""public sealed class LoggedAttribute : TestMethodAttribute { public override Task<TestResult[]> ExecuteAsync(ITestMethod test) { {{Write}} return base.ExecuteAsync(test); } }"""),
        ["xUnit"] = ("[Fact, Logged, Proposition]", $$"""public sealed class LoggedAttribute : Xunit.v3.BeforeAfterTestAttribute { public override void Before(System.Reflection.MethodInfo method, Xunit.v3.IXunitTest test) { {{Write}} } }"""),
        ["NUnit"] = ("[Test, Logged, Proposition]", $$"""public sealed class LoggedAttribute : TestActionAttribute { public override void BeforeTest(NUnit.Framework.Interfaces.ITest test) { {{Write}} } }"""),
        ["TUnit"] = ("[Test, Logged, Proposition]", $$"""public sealed class LoggedAttribute : Attribute, TUnit.Core.Interfaces.ITestStartEventReceiver { public ValueTask OnTestStart(TestContext context) { {{Write}} return default; } }"""),
    };

    /// <summary>property가 있는 클래스의 것. 머리(기반 형식), 멤버, 옆의 코드.</summary>
    static readonly Dictionary<string, (string Head, string Members, string Beside)> OnTheClass = new(StringComparer.Ordinal)
    {
        ["MSTest test initialize"] = ("", $$"""[TestInitialize] public void Start() { {{Write}} }""", ""),
        ["MSTest test cleanup"] = ("", $$"""[TestCleanup] public void Stop() { {{Write}} }""", ""),
        ["MSTest class initialize"] = ("", $$"""[ClassInitialize] public static void Start(TestContext context) { {{Write}} }""", ""),
        ["MSTest class cleanup"] = ("", $$"""[ClassCleanup] public static void Stop() { {{Write}} }""", ""),
        ["MSTest assembly initialize on the class itself"] = ("", $$"""[AssemblyInitialize] public static void Start(TestContext context) { {{Write}} }""", ""),
        ["MSTest setup of the base class"] = (" : Common", "", $$"""public abstract class Common { [TestInitialize] public void Start() { {{Write}} } }"""),
        ["MSTest setup of the base class above"] = (" : Middle", "", $$"""public abstract class Middle : Common; public abstract class Common { [TestCleanup] public void Stop() { {{Write}} } }"""),
        ["MSTest constructor with an argument"] = ("", """public Props(TestContext context) => _ = context;""", ""),
        ["MSTest own attribute on the class"] = ("", "", $$"""public sealed class LoggedAttribute : TestClassAttribute { public override TestMethodAttribute? GetTestMethodAttribute(TestMethodAttribute test) { {{Write}} return base.GetTestMethodAttribute(test); } }"""),
        ["MSTest computing Dispose"] = (" : IDisposable", "int left = 1; public void Dispose() => left--;", ""),
        ["MSTest computing DisposeAsync"] = (" : IAsyncDisposable", "int left = 1; public ValueTask DisposeAsync() { left--; return default; }", ""),
        ["MSTest computing Dispose of the base class"] = (" : Common", "", "public abstract class Common : IDisposable { int left = 1; public void Dispose() => left--; }"),
        ["xUnit own attribute on the class"] = ("", "", Unknown["xUnit"].Attribute),
        ["xUnit computing Dispose"] = (" : IDisposable", "int left = 1; public void Dispose() => left--;", ""),
        ["xUnit computing async lifetime"] = (" : IAsyncLifetime", "int left; public ValueTask InitializeAsync() { left++; return default; } public ValueTask DisposeAsync() { left--; return default; }", ""),
        ["xUnit async lifetime"] = (" : IAsyncLifetime", $$"""public ValueTask InitializeAsync() { {{Write}} return default; } public ValueTask DisposeAsync() => default;""", ""),
        ["xUnit class fixture"] = (" : IClassFixture<Fixture>", "", $$"""public sealed class Fixture { public Fixture() { {{Write}} } }"""),
        ["xUnit class fixture in the constructor"] = ("(Fixture fixture) : IClassFixture<Fixture>", "public Fixture One => fixture;", $$"""public sealed class Fixture { public Fixture() { {{Write}} } }"""),
        ["xUnit output in the constructor"] = ("(ITestOutputHelper output)", """public void Say() => output.WriteLine("a");""", ""),
        ["xUnit fixture of the base class"] = (" : Common", "", $$"""public abstract class Common : IClassFixture<Fixture>; public sealed class Fixture { public Fixture() { {{Write}} } }"""),
        ["NUnit own attribute on the class"] = ("", "", Unknown["NUnit"].Attribute),
        ["NUnit computing Dispose"] = (" : IDisposable", "int left = 1; public void Dispose() => left--;", ""),
        ["NUnit setup"] = ("", $$"""[SetUp] public void Start() { {{Write}} }""", ""),
        ["NUnit teardown"] = ("", $$"""[TearDown] public void Stop() { {{Write}} }""", ""),
        ["NUnit one time setup"] = ("", $$"""[OneTimeSetUp] public void Start() { {{Write}} }""", ""),
        ["NUnit one time teardown"] = ("", $$"""[OneTimeTearDown] public void Stop() { {{Write}} }""", ""),
        ["NUnit setup of the base class"] = (" : Common", "", $$"""public abstract class Common { [SetUp] public void Start() { {{Write}} } }"""),
        ["TUnit own attribute on the class"] = ("", "", Unknown["TUnit"].Attribute),
        ["TUnit computing DisposeAsync"] = (" : IAsyncDisposable", "int left = 1; public ValueTask DisposeAsync() { left--; return default; }", ""),
        ["TUnit before a test"] = ("", $$"""[Before(Test)] public void Start() { {{Write}} }""", ""),
        ["TUnit after a test"] = ("", $$"""[After(Test)] public void Stop() { {{Write}} }""", ""),
        ["TUnit before the class"] = ("", $$"""[Before(Class)] public static void Start() { {{Write}} }""", ""),
        ["TUnit setup of the base class"] = (" : Common", "", $$"""public abstract class Common { [Before(Test)] public void Start() { {{Write}} } }"""),
        ["TUnit data in a property"] = ("", "[ClassDataSource<Fixture>] public required Fixture One { get; init; }", $$"""public sealed class Fixture { public Fixture() { {{Write}} } }"""),
    };

    public static IEnumerable<string> OnTheClassNames => OnTheClass.Keys;

    [TestMethod]
    [DynamicData(nameof(OnTheClassNames))]
    public void Setup_of_the_class_or_its_base_leaves_its_property_out(string name)
    {
        var framework = TestFramework.Named(name.Split(' ')[0]);
        var (head, members, beside) = OnTheClass[name];
        var code = Plain(framework, members, head) + "\n" + beside;
        if (name.EndsWith("own attribute on the class", StringComparison.Ordinal)) code = "[Logged]\n" + code.Replace("[TestClass]", "", StringComparison.Ordinal);
        AssertLeftOut(TestApps.Reach(framework, code));
    }

    /// <summary>준비 코드가 있는 클래스를 가려내느라 그 옆의 클래스까지 빼지 않는다: 한 앱에 둘이 함께 있다.</summary>
    [TestMethod]
    [DataRow("MSTest", "[TestInitialize]", "[TestClass]")]
    [DataRow("NUnit", "[SetUp]", "")]
    [DataRow("TUnit", "[Before(Test)]", "")]
    public void Only_the_class_with_the_setup_is_left_out(string name, string setup, string mark)
    {
        var framework = TestFramework.Named(name);
        var other = $$"""
            {{mark}}
            public sealed class Other
            {
                {{setup}} public void Start() { {{Write}} }
                {{framework.Test}} public void P() => Prop.Check(d => _ = d.Draw(Gen.Bool()));
            }
            """;
        var plan = TestApps.Plan(framework, [TestApps.Source(framework, Plain(framework) + "\n" + other)]).ToDictionary(p => p.Id!, p => p.Reach);
        AssertChosen(plan["App.Tests.Props.P"]);
        AssertLeftOut(plan["App.Tests.Other.P"]);
    }

    /// <summary>모르는 특성은 그것이 붙은 메서드에만 걸린다. 같은 클래스의 다른 property는 골라진다.</summary>
    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("xUnit")]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    public void An_unknown_attribute_leaves_out_only_its_own_method(string name)
    {
        var framework = TestFramework.Named(name);
        var (marks, attribute) = Unknown[name];
        var code = Plain(framework, marks + " public void Q() => Prop.Check(d => _ = d.Draw(Gen.Bool()));") + "\n" + attribute;
        var plan = TestApps.Plan(framework, [TestApps.Source(framework, code)]).ToDictionary(p => p.Id!, p => p.Reach);
        AssertLeftOut(plan["App.Tests.Props.Q"]);
        AssertChosen(plan["App.Tests.Props.P"]);
    }

    /// <summary>System.Attribute만 물려받은 특성은 아무도 만들지 않는다. 만들면 파일을 쓰는 것이어도 그렇다.</summary>
    [TestMethod]
    [DataRow("MSTest", true)]
    [DataRow("MSTest", false)]
    [DataRow("xUnit", true)]
    [DataRow("xUnit", false)]
    [DataRow("NUnit", true)]
    [DataRow("NUnit", false)]
    [DataRow("TUnit", true)]
    [DataRow("TUnit", false)]
    public void An_attribute_nobody_reads_does_not_leave_a_property_out(string name, bool onClass)
    {
        var framework = TestFramework.Named(name);
        var code = onClass ? "[Note]\n" + Plain(framework) : Plain(framework).Replace("Proposition]", "Proposition, Note]", StringComparison.Ordinal);
        AssertChosen(TestApps.Reach(framework, code + "\n" + $$"""public sealed class NoteAttribute : Attribute { public NoteAttribute() { {{Write}} } }"""));
    }

    /// <summary>재정의한 메서드에는 기반 메서드의 특성도 걸리므로 곧장 부르지 않는다. 처음 정의한 가상 메서드는 그렇지 않다.</summary>
    [TestMethod]
    [DataRow("MSTest", "override", false)]
    [DataRow("xUnit", "override", false)]
    [DataRow("NUnit", "override", false)]
    [DataRow("TUnit", "override", false)]
    [DataRow("MSTest", "new virtual", true)]
    public void An_overriding_property_is_not_called_directly(string name, string how, bool isDirect)
    {
        var framework = TestFramework.Named(name);
        var code = Plain(framework, head: " : Common").Replace("sealed class Props", "class Props", StringComparison.Ordinal).Replace("public void P()", $"public {how} void P()", StringComparison.Ordinal);
        var reach = TestApps.Reach(framework, code + "\npublic abstract class Common { public virtual void P() { } }");
        Assert.AreEqual(isDirect, reach.HasFlag(PropertyReach.Direct), $"{reach}");
    }

    /// <summary>보통 테스트는 돌지 않는다. 같은 클래스에 있어도 그렇다.</summary>
    [TestMethod]
    [DataRow("MSTest", "[TestMethod]")]
    [DataRow("xUnit", "[Fact]")]
    [DataRow("NUnit", "[Test]")]
    [DataRow("TUnit", "[Test]")]
    public void An_ordinary_test_beside_it_does_not_leave_a_property_out(string name, string mark)
    {
        var framework = TestFramework.Named(name);
        AssertChosen(TestApps.Reach(framework, Plain(framework, $$"""{{mark}} public void Test() { {{Write}} }""")));
    }

    /// <summary>이름과 묶음을 정할 뿐인 특성.</summary>
    [TestMethod]
    [DataRow("MSTest", """TestCategory("fast"), Description("a")""")]
    [DataRow("xUnit", """Trait("kind", "fast")""")]
    [DataRow("NUnit", """Category("fast"), Description("a")""")]
    [DataRow("TUnit", """Category("fast")""")]
    public void A_label_does_not_leave_a_property_out(string name, string label)
    {
        var framework = TestFramework.Named(name);
        AssertChosen(TestApps.Reach(framework, Plain(framework).Replace("Proposition]", $"""Proposition, {label}, Proofmark.Requirement("req~order-total~1")]""", StringComparison.Ordinal)));
    }

    const PropertyReach Both = PropertyReach.Closed | PropertyReach.Direct;

    static void AssertChosen(PropertyReach reach) => Assert.AreEqual(Both, reach & Both, $"Nothing of its own class stops it, but it is left out: {reach}.");

    static void AssertLeftOut(PropertyReach reach) => Assert.AreNotEqual(Both, reach & Both, $"Its class has setup of its own, but it is chosen: {reach}.");
}
