using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 틀린 코드마다 새 프로세스에서 property의 메서드만 불러 내린 판정(#345, Q669, Q674): 답을 단언하는 것은 거부하고, 약한 것과 답을 얻지 못한 것은 stub마다 까닭이 남는다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>자리는 CLI의 <see cref="FreshRuns.Judge"/>다. 앱의 출력 폴더와 고른 property를 받고, 고르기와 리포트에 싣기는 하지 않는다.</item>
/// <item>돌려주는 것은 property마다 stub 하나하나의 결과다. 하나 이상 거부하면 그 property의 증거이고, 요구사항으로 합치는 것(#226, Q537)은 여기서 하지 않는다. 한 stub을 거부했다고 다른 stub의 결과를 빼지 않는다.</item>
/// <item>원래 코드로 바로 불러 통과하지 않으면 stub마다의 결과가 없다.</item>
/// <item>결과는 혼자 부른 것과 같다: 이웃이 정적 필드에 남긴 것 때문에 통과하거나 실패한 것은 세지 않는다.</item>
/// <item>검사한 사례가 없음, 판정 보류와 건너뜀, 다시 실패하지 않은 실패, 정적 생성자 안의 단언은 거부가 아니다. 결과 파일의 red와 같은 기준이다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunVerdictTests
{
    /// <summary>Expected가 null이면 까닭은 묻지 않고, 거부가 하나도 아닌 것만 본다.</summary>
    sealed record Row(string Members, Expected? Expected);

    static Row Rejects(string members) => new(members, Expected.Rejected);

    static Row Weak(string body) => new(Check(body), Expected.Both(Unrejected.Passed));

    static Row Other(string members) => new(members, Expected.Both(Unrejected.NotByAssertion));

    static Row Each(string body, Unrejected? onDefault, Unrejected? onNegative) => new(Check(body), Expected.Each(onDefault, onNegative));

    static Row Alone(string members) => new(members, Expected.FailsAlone);

    const string Answer = "Assert.AreEqual(x + x, Numbers.Twice(x));";

    /// <summary>수를 미리 알 수 없는 열거.</summary>
    const string Up = "static IEnumerable<int> Up(int count) { for (var i = 0; i < count; i++) yield return i; } ";

    /// <summary>한 앱에 모두 있다. 열쇠가 ID다. 어느 것도 끝나지 않거나 프로세스를 끝내지 않는다.</summary>
    static readonly Dictionary<string, Row> Rows = new(StringComparer.Ordinal)
    {
        // ---- 답을 단언하는 것 ----
        ["answer"] = Rejects(Check(Answer)),
        ["answer with a message"] = Rejects(Check("Assert.IsTrue(Numbers.Twice(x) == x + x, $\"for {x}\");")),
        ["several assertions"] = Rejects(Check("\n#pragma warning disable MSTESTEXP\nusing (Assert.Scope()) { Assert.AreEqual(x + x, Numbers.Twice(x)); Assert.IsTrue(x > 0); }\n")),
        ["effect"] = Rejects(Check("var made = new Store.Basket(); made.Add(x); Assert.AreEqual(x, made.Count);")),
        ["text"] = Rejects(Check("""Assert.AreEqual("hi " + x, Store.Words.Greet($"{x}"));""")),
        ["expected exception"] = Rejects(Check("Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Numbers.Positive(-x));")),
        ["async answer"] = Rejects(Check("Assert.AreEqual(2m * x, await new Cart([new(2m, x)]).TotalAsync());")),
        ["async after a real wait"] = Rejects(Check("await Task.Yield(); Assert.AreEqual(x + x, Numbers.Twice(x));")),
        ["value task"] = Rejects("MARK public async ValueTask P() => await Prop.CheckAsync(async (d, stop) => { var x = d.Draw(Gen.Int(1, 100)); await Task.CompletedTask; Assert.AreEqual(x + x, Numbers.Twice(x)); });"),
        ["static method"] = Rejects("MARK public static void P() => Prop.Check(d => { var x = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(x + x, Numbers.Twice(x)); });"),
        ["nested class"] = Rejects("[TestClass] public sealed class Inner { " + Check(Answer) + " }"),
        ["state of the instance"] = Rejects("readonly int three = 3; " + Check("Assert.AreEqual(6 * x, three * Numbers.Twice(x));")),
        // 원래 코드의 답을 보느라 다른 것으로 바꿔 돌려주면, 맞는 property가 혼자서도 떨어진다.
        ["the very sequence it gave"] = Rejects(Up + Check("var all = Up(x); Assert.AreSame(all, Store.Queries.WhereIf(all, false, n => n > 3));")),
        ["one case only"] = Rejects("MARK public void P() => Prop.Check(d => Assert.AreEqual(14, Numbers.Twice(7)), new PropertyOptions { Examples = 1 });"),
        ["deep recursion of its own"] = Rejects("static int Down(int left) => left == 0 ? 0 : 1 + Down(left - 1); " + Check("Assert.AreEqual(5000 + x + x, Down(5000) + Numbers.Twice(x));")),
        // ---- 받아 둔 답: 새 프로세스라서 틀린 코드의 답을 받는다 ----
        ["answer kept in a static field"] = Rejects("static readonly int kept = Numbers.Twice(21); " + Check("Assert.AreEqual(42 + x, kept + x);")),
        ["answer kept by a static constructor"] = Rejects("static int kept; static SELF() => kept = Numbers.Twice(21); " + Check("Assert.AreEqual(42 + x, kept + x);")),
        ["answer kept lazily"] = Rejects("static readonly Lazy<int> kept = new(() => Numbers.Twice(21)); " + Check("Assert.AreEqual(42 + x, kept.Value + x);")),
        ["answer kept at the first case"] = Rejects("static int? kept; " + Check("kept ??= Numbers.Twice(21); Assert.AreEqual(42, kept);")),
        ["answer kept by the product"] = Rejects(Check("Assert.AreEqual(7 + x, Store.Rates.Base + x);")),
        // ---- 결과를 나르는 길을 흐리는 것 ----
        ["prints a lot"] = Rejects(Check("""Console.WriteLine(new string('p', 5000)); Console.Error.WriteLine("{\"id\":\"answer\",\"verdict\":\"passed\"}\n[]\0"); Assert.AreEqual(x + x, Numbers.Twice(x));""")),
        ["replaces the console"] = Rejects(Check("Console.SetOut(TextWriter.Null); Console.SetError(new StringWriter()); Assert.AreEqual(x + x, Numbers.Twice(x));")),
        ["closes the console"] = Rejects(Check("Console.Out.Flush(); Console.Out.Close(); Assert.AreEqual(x + x, Numbers.Twice(x));")),
        ["changes the culture"] = Rejects(Check("CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = new CultureInfo(\"tr-TR\"); Assert.AreEqual(x + x, Numbers.Twice(x));")),
        ["\"quotes\" \\back\\ <lt> | tab\t, 주문 é/é : *"] = Rejects(Check(Answer)),
        ["CON"] = Rejects(Check(Answer)),
        [new string('x', 400)] = Rejects(Check(Answer)),
        // 서수로는 대문자가 먼저고, 문화권으로는 아니다.
        ["Zebra"] = Rejects(Check(Answer)),
        ["ı"] = Rejects(Check(Answer)),
        ["i"] = Weak("Assert.IsTrue(x > 0);"),
        // ---- 한쪽만 거부하는 것: 맞는 property이고 증거가 있다. 다른 쪽의 결과도 그대로 남는다 ----
        ["never zero"] = Each("Assert.AreNotEqual(0, Numbers.Twice(x));", null, Unrejected.Passed),
        ["never negative"] = Each("Assert.IsGreaterThanOrEqualTo(0, Numbers.Twice(x));", Unrejected.Passed, null),
        ["never negative, asked for one case"] = new("MARK public void P() => Prop.Check(d => Assert.IsGreaterThanOrEqualTo(0, Numbers.Twice(7)), new PropertyOptions { Examples = 1 });", Expected.Each(Unrejected.Passed, null)),
        ["rejects zero and throws for minus one"] = Each($"if (Numbers.Twice(1) == -1) throw new InvalidOperationException(\"wrong\"); {Answer}", null, Unrejected.NotByAssertion),
        ["throws for zero and rejects minus one"] = Each($"if (Numbers.Twice(1) == 0) throw new InvalidOperationException(\"wrong\"); {Answer}", Unrejected.NotByAssertion, null),
        ["passes for zero and throws for minus one"] = Each("if (Numbers.Twice(1) == -1) throw new InvalidOperationException(\"wrong\"); Assert.IsTrue(x > 0);", Unrejected.Passed, Unrejected.NotByAssertion),
        // ---- 약한 것 ----
        ["always true"] = Weak("Assert.IsTrue(x > 0);"),
        ["checks nothing"] = Weak(""),
        ["ignores the answer"] = Weak("_ = Numbers.Twice(x); Assert.IsTrue(x > 0);"),
        ["any answer will do"] = Weak("Assert.IsNotNull(Store.Words.Greet(\"a\"));"),
        ["swallows the assertion"] = Weak("try { Assert.AreEqual(x + x, Numbers.Twice(x)); } catch (Exception) { }"),
        ["leaves early when it is wrong"] = Weak($"if {Wrong} return; {Answer}"),
        // 메서드 하나만 틀리면 떨어진다. 제품 전체가 틀리면 둘이 같다(Q674).
        ["compares two answers"] = Weak("Assert.AreEqual(Numbers.Twice(x), Store.Words.Double(x));"),
        ["compares an answer with itself"] = Weak("Assert.AreEqual(Numbers.Twice(x), Numbers.Twice(x));"),
        // ---- 단언이 떨어진 것이 아닌 것 ----
        ["throws another exception"] = Other(Check($"if {Wrong} throw new InvalidOperationException(\"wrong\"); {Answer}")),
        ["assertion inside another exception"] = Other(Check($"try {{ {Answer} }} catch (AssertFailedException error) {{ throw new InvalidOperationException(\"wrong\", error); }}")),
        ["divides by the answer"] = Other(Check("Assert.AreEqual(1, 2 * x / Numbers.Twice(x) + (Numbers.Twice(x) < 0 ? throw new InvalidOperationException() : 0));")),
        ["assertion in the static constructor"] = Other("static SELF() => Assert.AreEqual(42, Numbers.Twice(21)); " + Check(Answer)),
        ["constructor throws"] = Other($"public SELF() {{ if {Wrong} throw new InvalidOperationException(\"wrong\"); }} " + Check(Answer)),
        ["checks no case"] = Other($"MARK public void P() => Prop.Check(d => {{ var x = d.Draw(Gen.Int(1, 100).Where(_ => !{Wrong})); {Answer} }});"),
        ["inconclusive"] = Other(Check($"if {Wrong} Assert.Inconclusive(\"wrong\"); {Answer}")),
        ["not implemented inside an assertion"] = Other(Check($"try {{ if {Wrong} throw new NotImplementedException(); }} catch (NotImplementedException) {{ Assert.Fail(\"wrong\"); }}")),
        ["fails only once"] = new($"static bool failed; " + Check($"if ({Wrong} && !failed) {{ failed = true; Assert.Fail(\"once\"); }}"), null),
        // ---- 메서드만 부르면 원래 코드에서도 통과하지 않는 것 ----
        ["needs the setup of the assembly"] = Alone(Check($"Assert.IsTrue(Setup.IsReady); {Answer}")),
        // 돌려준 열거를 바꾼 탓으로 돌리면 이것까지 통과한 것이 된다.
        ["needs the setup, after the very sequence it gave"] = Alone(Up + Check("var all = Up(x); Assert.AreSame(all, Store.Queries.WhereIf(all, false, n => n > 3)); Assert.IsTrue(Setup.IsReady);")),
        ["always fails"] = Alone(Check("Assert.Fail(\"always\");")),
        ["always throws"] = Alone(Check("throw new InvalidOperationException(\"always\");")),
        // ---- 이웃이 남긴 것 ----
        ["neighbour 1 leaves its answer"] = Rejects(Check($"Shared.Answer = Numbers.Twice(21); Shared.IsVisited = true; {Answer}")),
        ["neighbour 2 looks at the left answer"] = Weak("Assert.IsTrue(Shared.Answer is null or 42);"),
        ["neighbour 3 needs the visit"] = Alone(Check($"Assert.IsTrue(Shared.IsVisited); {Answer}")),
        ["neighbour 0 looks at the left answer"] = Weak("Assert.IsTrue(Shared.Answer is null or 42);"),
    };

    const string Beside = """

        public static class Shared { public static int? Answer; public static bool IsVisited; }

        [TestClass]
        public static class Setup
        {
            public static bool IsReady;

            [AssemblyInitialize]
            public static void Start(TestContext context) => IsReady = true;
        }
        """;

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, FreshApp.CodeOf(Rows.Select(static r => (r.Key, r.Value.Members))) + Beside));
    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    [ClassCleanup]
    public static void Delete_the_app()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> Names => Rows.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Each_property_gets_its_own_verdict(string id)
    {
        var verdicts = Verdicts.Value;
        if (Rows[id].Expected is { } expected) AssertVerdict(verdicts, id, expected);
        else Assert.AreEqual(0, verdicts.Single(v => v.Id == id).Rejected, Shown(verdicts));
    }

    /// <summary>하나도 빠지거나 겹치지 않고, 순서는 ID의 서수 순이다. 문화권이나 준 차례에 달리지 않는다.</summary>
    [TestMethod]
    public void Every_property_is_there_once_in_ordinal_order() => CollectionAssert.AreEqual(Rows.Keys.Order(StringComparer.Ordinal).ToArray(), Verdicts.Value.Select(v => v.Id).ToArray());

    /// <summary>까닭의 글까지 같다. 시각, 걸린 시간, 임시 폴더, 프로세스 번호가 스며들면 다르다.</summary>
    [TestMethod]
    [DataRow("tr-TR")]
    [DataRow("ar-SA")]
    public void The_same_input_gives_the_same_verdicts(string culture)
    {
        var first = Shown(Verdicts.Value);
        string[] reversed = [.. Rows.Keys.Reverse()];
        Assert.AreEqual(first, Shown(Harness.WithCulture(culture, () => App.Value.Judge(reversed))));
    }

    /// <summary>함께 받든 혼자 받든 판정이 같다. 한 프로세스에서 여럿을 부르든 아니든, 이웃이 남긴 것이 판정을 바꾸지 않는다.</summary>
    [TestMethod]
    [DataRow("neighbour 0 looks at the left answer")]
    [DataRow("neighbour 1 leaves its answer")]
    [DataRow("neighbour 2 looks at the left answer")]
    [DataRow("neighbour 3 needs the visit")]
    public void A_verdict_does_not_depend_on_the_neighbours(string id) => Assert.AreEqual(Shown(Verdicts.Value.Where(v => v.Id == id)), Shown(App.Value.Judge(id)));

    [TestMethod]
    public void No_property_gives_no_verdict()
    {
        var app = App.Value;
        Assert.IsEmpty(FreshApp.Judge(app.With() with { Properties = [] }, app.Temporary));
        app.AssertNothingLeft();
    }

    /// <summary>
    /// 판정하는 동안 누가 출력 폴더에 다시 빌드할 수 있다. 메서드의 토큰은 계획을 읽은 그 빌드의 번호라, 다른 빌드에서는 다른 property를 부르고 그 답을 이 property의 것으로 싣는다.
    /// 여기서는 거꾸로 계획의 빌드를 바꾼다. 부르기 전에 견주지 않는 구현은 답을 낸다.
    /// </summary>
    [TestMethod]
    public void An_app_that_was_built_again_gives_no_answer()
    {
        var app = App.Value;
        var before = app.With("answer");
        Assert.ThrowsExactly<FreshRunException>(() => FreshApp.Judge(before with { Properties = [.. before.Properties.Select(static p => p with { Build = Guid.NewGuid() })] }, app.Temporary));
        app.AssertNothingLeft();
    }

    /// <summary>바꿀 본문이 하나도 없으면 증명할 수 없다. 빈 stub 목록을 "모두 거부했다"로 읽지 않게 까닭을 남긴다.</summary>
    [TestMethod]
    public void A_product_without_bodies_proves_nothing()
    {
        var app = App.Value;
        var verdicts = FreshApp.Judge(app.With("answer") with { Products = [] }, app.Temporary);
        AssertVerdict(verdicts, "answer", Expected.NoWrongCode);
    }

    /// <summary>property가 있는 라이브러리를 참조한 앱. 두 어셈블리의 토큰은 같은 번호일 수 있다.</summary>
    [TestMethod]
    public void A_property_of_a_referenced_library_is_called_in_its_own_assembly()
    {
        var framework = TestFramework.MSTest;
        string Class(string name, string id, string body) => $"[TestClass] public sealed class {name} {{ {Marked(framework, id, Check(body))} }}";
        using var app = new FreshApp(framework, Class("InApp", "app weak", "Assert.IsTrue(x > 0);") + Class("InAppToo", "app answer", Answer),
            library: "\n" + Class("InLibrary", "library answer", Answer) + Class("InLibraryToo", "library weak", "Assert.IsTrue(x > 0);"));
        var verdicts = app.Judge();
        AssertVerdict(verdicts, "app answer", Expected.Rejected);
        AssertVerdict(verdicts, "app weak", Expected.Both(Unrejected.Passed));
        AssertVerdict(verdicts, "library answer", Expected.Rejected);
        AssertVerdict(verdicts, "library weak", Expected.Both(Unrejected.Passed));
    }

    /// <summary>사용자의 런타임 설정은 틀린 코드의 프로세스에서도 같다. 다르면 맞는 property가 원래 코드에서 떨어진다.</summary>
    [TestMethod]
    public void The_settings_of_the_app_still_hold()
    {
        using var app = new FreshApp(TestFramework.MSTest, FreshApp.CodeOf(("invariant", Check($"""Assert.AreEqual("a", "A".ToLower(CultureInfo.CurrentCulture)); Assert.AreEqual(".", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator); Assert.AreEqual("", CultureInfo.CurrentCulture.Name); {Answer}"""))),
            settings: "\"System.Globalization.Invariant\": true");
        AssertVerdict(app.Judge(), "invariant", Expected.Rejected);
    }

    // ---- 네 테스트 도구 ----

    /// <summary>도구마다의 단언: 답을 단언하는 것, 여러 단언을 묶은 것, 건너뛰거나 보류하는 것.</summary>
    static readonly Dictionary<string, (string Answer, string Several, string Skip)> Tools = new(StringComparer.Ordinal)
    {
        ["MSTest"] = (Answer, "\n#pragma warning disable MSTESTEXP\nusing (Assert.Scope()) { Assert.AreEqual(x + x, Numbers.Twice(x)); Assert.IsTrue(x > 0); }\n", "Assert.Inconclusive(\"skip\");"),
        ["xUnit"] = ("Assert.Equal(x + x, Numbers.Twice(x));", "Assert.Multiple(() => Assert.Equal(x + x, Numbers.Twice(x)), () => Assert.True(x > 0));", "Assert.Skip(\"skip\");"),
        ["NUnit"] = ("Assert.That(Numbers.Twice(x), Is.EqualTo(x + x));", "Assert.Multiple(() => { Assert.That(Numbers.Twice(x), Is.EqualTo(x + x)); Assert.That(x, Is.Positive); });", "Assume.That(false, \"skip\");"),
        ["TUnit"] = ("await Assert.That(Numbers.Twice(x)).IsEqualTo(x + x);", "using (Assert.Multiple()) { await Assert.That(Numbers.Twice(x)).IsEqualTo(x + x); await Assert.That(x).IsGreaterThan(0); }", "Skip.Test(\"skip\"); await Task.CompletedTask;"),
    };

    /// <summary>프레임워크가 부르는 코드. 메서드만 부르면 하나도 돌지 않는다(Q669).</summary>
    static readonly Dictionary<string, string> SetupOf = new(StringComparer.Ordinal)
    {
        ["MSTest"] = """
            [TestClass] public sealed class Other { [TestInitialize] public void Start() => Notes.Write("setup"); [TestMethod] public void Test() => Notes.Write("setup"); }
            [TestClass] public static class Setup { [AssemblyInitialize] public static void Start(TestContext context) => Notes.Write("setup"); [AssemblyCleanup] public static void Stop() => Notes.Write("setup"); [GlobalTestInitialize] public static void Each(TestContext context) => Notes.Write("setup"); }
            """,
        ["xUnit"] = """
            public sealed class Fixture { public Fixture() => Notes.Write("setup"); }
            public sealed class Other(Fixture fixture) : IClassFixture<Fixture> { [Fact] public void Test() { Assert.NotNull(fixture); Notes.Write("setup"); } }
            """,
        ["NUnit"] = """
            [SetUpFixture] public sealed class Setup { [OneTimeSetUp] public void Start() => Notes.Write("setup"); [OneTimeTearDown] public void Stop() => Notes.Write("setup"); }
            public sealed class Other { [SetUp] public void Start() => Notes.Write("setup"); [Test] public void Test() => Notes.Write("setup"); }
            """,
        ["TUnit"] = """
            public static class Setup { [Before(Assembly)] public static void Start() => Notes.Write("setup"); [After(TestSession)] public static void Stop() => Notes.Write("setup"); [BeforeEvery(Test)] public static void Each(TestContext context) => Notes.Write("setup"); }
            public sealed class Other { [Before(Test)] public void Start() => Notes.Write("setup"); [Test] public void Run() => Notes.Write("setup"); }
            """,
    };

    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("xUnit")]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    public void Assertions_of_every_framework_reject_and_its_setup_never_runs(string name)
    {
        var framework = TestFramework.Named(name);
        var (answer, several, skip) = Tools[name];
        string Class(int number, string id, string body) => $"{framework.Class} public sealed class C{number} {{ {Marked(framework, id, Check(body))} }}";
        using var app = new FreshApp(framework, string.Join("\n", Class(1, "answer", answer), Class(2, "several", several), Class(3, "skip", $"if {Wrong} {{ {skip} }} {answer}"), Class(4, "throws", $"if {Wrong} throw new InvalidOperationException(\"wrong\"); {answer}"),
            Class(5, "weak", "_ = Numbers.Twice(x);"), Class(6, "swallows", $"try {{ {answer} }} catch (Exception) {{ }}"), SetupOf[name]));

        var verdicts = app.Judge();

        AssertVerdict(verdicts, "answer", Expected.Rejected);
        AssertVerdict(verdicts, "several", Expected.Rejected);
        AssertVerdict(verdicts, "skip", Expected.Both(Unrejected.NotByAssertion));
        AssertVerdict(verdicts, "throws", Expected.Both(Unrejected.NotByAssertion));
        AssertVerdict(verdicts, "weak", Expected.Both(Unrejected.Passed));
        // NUnit의 단언은 던진 것 말고 제 문맥에도 실패를 적는다. 본문이 예외를 삼켜도 도구는 그 테스트를 떨어뜨리고, 엔진도 그렇게 센다(#130).
        AssertVerdict(verdicts, "swallows", name == "NUnit" ? Expected.Rejected : Expected.Both(Unrejected.Passed));
        Assert.Contains("process", app.Noted, "Precondition: the app writes its notes.");
        Assert.DoesNotContain("setup", app.Noted, "Code that only the framework calls ran.");
        app.AssertNothingLeft();
    }
}
