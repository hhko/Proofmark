using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #157(Q495): 리포트가 property마다 얼마나 검사했는지 싣고, 요청한 수보다 적게 검사했거나 단언에 한 번도 닿지 않은 통과는 증명됨이 되지 않는다. 셀 수 없는
/// 단언은 막지 않고 세지 못했다고 적는다. 생성기를 붙여 컴파일한 테스트 어셈블리를 엔진으로 돌리고 판정한다. 실제 프로젝트는 <see cref="CheckedCountCommandTests"/>가 본다.
/// 까닭을 가르려고 나눴다. 리포트 항목과 표준 오류를 보는 테스트는 #157 때문에 실패한다. 이름이 Verdict로 시작하는 테스트는 stub의 수부터 보므로 #226이 들어온 뒤에야 #157을 잰다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>항목의 "inputs"는 {"requested", "checked", "discarded"}이고 이 순서다. 끝난 실행(통과, 실패, 거부, 취소)의 항목에 있고 not-run에는 없다. 자리는 stubs와 notRejected
/// 뒤, reproduced와 counterexample 앞이다. checked는 버리지 않고 끝난 사례의 수로 실패한 사례를 세고, 축소 후보와 반복은 세지 않는다.</item>
/// <item>통과한 항목에만 "assertions"가 있고 "inputs" 바로 뒤다. "reached"는 검사한 사례에서 단언을 하나라도 불렀다, "none"은 셀 수 있는데 한 번도 부르지 않았다, "not-counted"는 부른 것을
/// 보지 못했지만 셀 수 없는 단언이 있을 수 있다는 뜻이다. 부른 횟수는 싣지 않는다. 동시에 도는 본문에서 횟수가 달라지면 리포트의 바이트가 달라진다.</item>
/// <item>늘 실패하는 호출(Assert.Fail)과 throw는 셀 수 없는 단언이다. 조건은 사용자의 if가 보고, 맞는 구현에서는 닿지 않는 것이 정상이다.</item>
/// <item>적게 검사했거나 닿지 않은 통과의 판정은 새 이름이 아니라 "not-proven"이고, 표준 오류에 "proofmark:"로 시작하고 ID와 까닭, 할 일이 든 한 줄이 있다.
/// 적게 검사했으면 "&lt;checked&gt; of &lt;requested&gt;"와 generator, 닿지 않았으면 assertion이라는 말이 있다. 테스트 자체는 통과한 그대로다.</item>
/// <item>한 세션에서 여러 번 돌았으면 가장 나쁜 것을 싣는다(Q489). 적게 검사한 통과가 다 검사한 통과보다 나쁘다.</item>
/// <item>관문을 꺼도 두 필드는 있다. 판정이 아니라 일어난 일이기 때문이다.</item>
/// </list>
/// 구현이 단언을 세는 방법은 정하지 않는다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class CheckedCountTests
{
    const string Id = "Sample.Checked.P";
    const string Other = "Sample.Checked.Q";

    const string Reached = "reached";
    const string None = "none";
    const string NotCounted = "not-counted";

    /// <summary>사례마다 Started를 세고, 버리지 않은 사례의 끝에서 Kept를 센다. 처음 LIMIT개만 받아들이고 나머지는 생성기가 버린다.</summary>
    static string FirstOnly(int limit) => $$"""
        d =>
            {
                Hooks.Started++;
                var a = d.Draw(Gen.Int(1, 100).Where(_ => Hooks.Kept < {{limit}}));
                Assert.AreEqual(a + 1, Product.Add(a, 1));
                Hooks.Kept++;
            }
        """;

    /// <summary>하나 걸러 하나를 버린다. 요청한 수는 다 검사한다.</summary>
    const string EveryOther = """
        d =>
            {
                Hooks.Started++;
                var a = d.Draw(Gen.Int(1, 100).Where(_ => Hooks.Started % 2 == 0));
                Assert.AreEqual(a + 1, Product.Add(a, 1));
                Hooks.Kept++;
            }
        """;

    /// <summary>구현에서는 합이 늘 0보다 커서 단언에 닿지 않고, 0이나 -1을 돌려주는 stub에서는 단언이 실패한다.</summary>
    const string ReachesOnlyOnStubs = """
        d =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                for (var sum = Product.Add(a, 1); sum <= 0; sum++) Assert.IsGreaterThan(0, sum);
            }
        """;

    const string Impl = """
        public static int Add(int a, int b) => a + b;
            public static System.Collections.Generic.List<int> Items(int n) => new();
        """;
    const string Zero = """
        public static int Add(int a, int b) => 0;
            public static System.Collections.Generic.List<int> Items(int n) => null!;
        """;
    const string Minus = """
        public static int Add(int a, int b) => -1;
            public static System.Collections.Generic.List<int> Items(int n) => null!;
        """;

    /// <summary>제품 어셈블리의 소스. 테스트 어셈블리 밖에서 단언하는 도우미도 함께 둔다. 사용자가 여러 테스트 프로젝트에서 나눠 쓰는 단언 라이브러리와 같다.</summary>
    static (string Path, string Source)[] ProductFiles(string members) =>
    [
        ("/repo/src/Product.cs", "namespace Built;\n\npublic static class Product\n{\n    " + members + "\n}\n"),
        ("/repo/src/Shared.cs", """
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace Built;

            public static class Shared
            {
                public static void Positive(int value) => Assert.IsTrue(value > 0);
            }
            """),
    ];

    static Build Compile(params (string Id, string Body, string Options)[] properties)
    {
        var source = new StringBuilder("""
            using System.Linq;
            using System.Threading;
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace Built;

            public static class Hooks
            {
                public static int Started;
                public static int Kept;
                public static int Limit = int.MaxValue;
                public static CancellationTokenSource Cancel = new();
                public static Barrier Meet = new(2);
            }

            public interface IChecker { void Check(int value); }

            public sealed class Throwing : IChecker
            {
                public void Check(int value) { if (value <= 0) throw new InvalidOperationException("not positive"); }
            }

            public static class Helper
            {
                public static readonly Action<int> Stored = value => { if (value <= 0) throw new InvalidOperationException("not positive"); };
                public static readonly IChecker Checker = new Throwing();
                public static void Asserts(int value) => Assert.IsGreaterThan(0, value);
                public static void Throws(int value) { if (value <= 0) throw new InvalidOperationException("not positive"); }
                public static int Checked(int value) => value > 0 ? value : throw new InvalidOperationException("not positive");
            }

            public static class Props
            {

            """);
        for (var i = 0; i < properties.Length; i++)
        {
            var (id, body, options) = properties[i];
            source.Append("    [Proposition(Id = ").Append(SymbolDisplay.FormatLiteral(id, quote: true)).AppendLine(")]");
            source.AppendLine(body.StartsWith("async", StringComparison.Ordinal)
                ? $"    public static async Task P{i}() => await Prop.CheckAsync({body}, {options}, Hooks.Cancel.Token);"
                : $"    public static void P{i}() => Prop.Check({body}, {options});");
        }

        source.AppendLine("}");
        return Build.FromSource([(Sample.DefaultPath, source.ToString())], [.. properties.Select(p => p.Id)], "Checked.Tests", product: ProductFiles(Impl));
    }

    const string Twenty = "new PropertyOptions { Examples = 20 }";

    static void InFolder(Action<string> action)
    {
        var results = NewDirectory();
        try
        {
            action(results.FullName);
        }
        finally
        {
            Delete(results);
        }
    }

    /// <summary>리포트 항목의 inputs. 없거나 모양이 다르면 실패한다.</summary>
    internal static (long Requested, long Checked, long Discarded) Inputs(CliRun run, string id)
    {
        Assert.IsTrue(run.Entry(id).TryGetProperty("inputs", out var inputs), $"{id} has no \"inputs\" in the report:\n{run.Stdout}\n{run.Stderr}");
        CollectionAssert.AreEqual((string[])["requested", "checked", "discarded"], inputs.EnumerateObject().Select(p => p.Name).ToArray(), run.Stdout);
        return (inputs.GetProperty("requested").GetInt64(), inputs.GetProperty("checked").GetInt64(), inputs.GetProperty("discarded").GetInt64());
    }

    /// <summary>리포트 항목의 assertions. 없으면 "(missing)"이다.</summary>
    internal static string? Assertions(CliRun run, string id) =>
        run.Entry(id).TryGetProperty("assertions", out var assertions) && assertions.ValueKind == JsonValueKind.String ? assertions.GetString() : "(missing)";

    /// <summary>표준 오류에서 이 ID에 대해 <paramref name="word"/>를 말하는 줄.</summary>
    internal static List<string> Lines(CliRun run, string id, string word) =>
        [.. run.Stderr.Split('\n').Where(l => l.StartsWith("proofmark:", StringComparison.Ordinal) && l.Contains(id, StringComparison.Ordinal) && l.Contains(word, StringComparison.OrdinalIgnoreCase))];

    static string Of(int checkedInputs, int requested) => string.Create(CultureInfo.InvariantCulture, $"{checkedInputs} of {requested}");

    /// <summary>구현과 stub 둘을 돌리고 판정한다. proofmark test 한 번과 같다.</summary>
    static CliRun Judged(Build impl, string results)
    {
        foreach (var (id, outcome) in impl.RunInto(results)) Assert.IsNull(outcome, $"Precondition: {id} passes on the implementation.");
        DeclareStubs(results, impl, EngineStubs.Default, EngineStubs.Negative);
        impl.RunStubInto(results, EngineStubs.Default, Build.Product(ProductFiles(Zero)));
        impl.RunStubInto(results, EngineStubs.Negative, Build.Product(ProductFiles(Minus)));
        return Report(results);
    }

    // ---- 1. 요청한 수, 검사한 수, 버린 수 ----

    /// <summary>수는 엔진이 실제로 한 일과 같다: 본문을 시작한 사례 가운데 끝난 것이 checked, 나머지가 discarded다. 사례 수를 주지 않으면 requested는 기본값이다.</summary>
    [TestMethod]
    [DataRow(false, DisplayName = "Examples = 20")]
    [DataRow(true, DisplayName = "default")]
    public void Report_counts_requested_checked_and_discarded_inputs(bool byDefault) => InFolder(results =>
    {
        using var build = Compile((Id, EveryOther, byDefault ? "null" : Twenty));
        var requested = byDefault ? PropertyOptions.DefaultExamples : 20;
        Assert.IsNull(build.RunInto(results)[Id]);
        Assert.AreEqual(requested, build.Hook<int>("Kept"), "Precondition: discarded inputs are replaced.");

        var run = Report(results);

        Assert.AreEqual((requested, requested, build.Hook<int>("Started") - requested), Inputs(run, Id), run.Stdout);
        Assert.IsEmpty(Lines(run, Id, "generator"), "Every requested input was checked, so there is nothing to warn about.\n" + run.Stderr);
    });

    /// <summary>실패한 property도 싣는다. 실패한 사례까지가 검사한 수이고, 축소 후보와 반복은 세지 않는다. 아주 큰 요청 수도 그대로 적는다.</summary>
    [TestMethod]
    [DataRow(20)]
    [DataRow(int.MaxValue)]
    public void Failed_property_counts_up_to_the_failing_input(int examples) => InFolder(results =>
    {
        using var build = Compile((Id, """
            d =>
                {
                    d.Draw(Gen.Int(0, 1_000_000));
                    Assert.IsLessThan(5, ++Hooks.Kept);
                }
            """, $"new PropertyOptions {{ Examples = {examples} }}"));
        Assert.IsInstanceOfType<PropertyFailedException>(build.RunInto(results)[Id]);

        var run = Report(results);

        Assert.AreEqual("failed", run.Verdict(Id));
        Assert.AreEqual((examples, 5L, 0L), Inputs(run, Id), run.Stdout);
        Assert.IsFalse(run.Entry(Id).TryGetProperty("assertions", out _), run.Stdout);
    });

    /// <summary>하나도 검사하지 못해 거부된 property는 0개를 검사했고, 시작한 사례를 모두 버렸다.</summary>
    [TestMethod]
    public void Rejected_property_checked_nothing() => InFolder(results =>
    {
        using var build = Compile((Id, FirstOnly(0), Twenty));
        build.RunInto(results);

        var run = Report(results);

        Assert.AreEqual(Rejected, run.Verdict(Id));
        Assert.AreEqual((20L, 0L, build.Hook<int>("Started")), Inputs(run, Id), run.Stdout);
    });

    /// <summary>취소된 property는 그때까지 검사한 수를 싣고, 돌지 않은 property에는 실을 수가 없다.</summary>
    [TestMethod]
    public void Cancelled_property_counts_so_far_and_a_property_not_run_has_no_count() => InFolder(results =>
    {
        using var build = Compile(
            (Id, """
                async (d, token) =>
                    {
                        d.Draw(Gen.Int(0, 100));
                        await Task.Yield();
                        if (++Hooks.Kept == 3) Hooks.Cancel.Cancel();
                    }
                """, Twenty),
            (Other, FirstOnly(20), Twenty));
        Assert.IsInstanceOfType<OperationCanceledException>(build.RunInto(results, [Id])[Id]);

        var run = Report(results);

        Assert.AreEqual("cancelled", run.Verdict(Id));
        Assert.AreEqual((20L, 3L, 0L), Inputs(run, Id), run.Stdout);
        Assert.AreEqual(NotRun, run.Verdict(Other));
        Assert.IsFalse(run.Entry(Other).TryGetProperty("inputs", out _), run.Stdout);
        Assert.IsFalse(run.Entry(Other).TryGetProperty("assertions", out _), run.Stdout);
    });

    // ---- 2. 적게 검사한 통과 ----

    /// <summary>
    /// 버리다가 예산이 다해 적게 검사하고 통과하면, 리포트가 몇 개를 검사했는지와 할 일(생성기를 고침)을 한 줄로 알린다. 하나만 모자라도 그렇다. 테스트 자체는 통과한다.
    /// </summary>
    [TestMethod]
    [DataRow(3)]
    [DataRow(19)]
    public void Pass_that_checked_too_few_inputs_says_why_and_what_to_do(int limit) => InFolder(results =>
    {
        using var build = Compile((Id, FirstOnly(limit), Twenty), (Other, "d => Assert.AreEqual(2, Product.Add(d.Draw(Gen.Const(1)), 1))", Twenty));
        Assert.IsNull(build.RunInto(results)[Id], "The test itself still passes.");

        var run = Report(results);

        Assert.AreEqual((20L, (long)limit, (long)(build.Hook<int>("Started") - limit)), Inputs(run, Id), run.Stdout);
        var line = Assert.ContainsSingle(Lines(run, Id, "generator"), run.Stderr);
        StringAssert.Contains(line, Of(limit, 20));
        Assert.IsEmpty(Lines(run, Other, "generator"), run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 한 세션에서 한 번은 적게, 한 번은 다 검사했으면 적게 검사한 쪽이 남는다. 순서와, 같은 프로세스인지 다른 프로세스인지에 달리지 않는다. 다 검사한 통과가 가리면
    /// 순서에 따라 판정이 달라진다.
    /// </summary>
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void Pass_that_checked_too_few_is_not_hidden_by_a_full_one(bool sameProcess, bool thinFirst) => InFolder(results =>
    {
        using var build = Compile((Id, FirstOnly(20).Replace("< 20", "< Hooks.Limit", StringComparison.Ordinal), Twenty));
        using var second = sameProcess ? null : build.Rerun();
        foreach (var (process, limit) in (thinFirst ? (int[])[3, int.MaxValue] : [int.MaxValue, 3]).Select((limit, i) => (i == 0 ? build : second ?? build, limit)))
        {
            process.SetHook("Kept", 0);
            process.SetHook("Limit", limit);
            Assert.IsNull(process.RunInto(results)[Id]);
        }

        var run = Report(results);

        var (requested, kept, _) = Inputs(run, Id);
        Assert.AreEqual((20L, 3L), (requested, kept), run.Stdout);
        Assert.HasCount(1, Lines(run, Id, "generator"), run.Stderr);
    });

    // ---- 3. 단언에 닿았는가 ----

    /// <summary>테스트 어셈블리의 코드가 직접 부르는 MSTest 단언은 셀 수 있다. 부른 자리가 도우미나 다른 작업이어도, await 뒤여도 닿은 것이다.</summary>
    [TestMethod]
    [DataRow("d => Assert.AreEqual(2, Product.Add(d.Draw(Gen.Const(1)), 1))", DisplayName = "direct")]
    [DataRow("d => { var a = d.Draw(Gen.Int(1, 9)); Assert.IsTrue(a > 0, $\"not positive: {a}\"); }", DisplayName = "interpolated message")]
    [DataRow("d => { d.Draw(Gen.Bool()); Assert.ThrowsExactly<FormatException>(() => int.Parse(\"x\")); }", DisplayName = "expected exception")]
    [DataRow("d => { var a = d.Draw(Gen.Int(1, 9)); CollectionAssert.AreEqual(new[] { a }, new[] { a }); }", DisplayName = "CollectionAssert")]
    [DataRow("d => { var a = d.Draw(Gen.Int(0, 9)); if (a == 0) Assert.AreEqual(1, Product.Add(a, 1)); }", DisplayName = "only for some inputs")]
    [DataRow("async (d, token) => { var a = d.Draw(Gen.Int(1, 9)); await Task.Yield(); Assert.AreEqual(a + 1, Product.Add(a, 1)); }", DisplayName = "after an await")]
    [DataRow("async (d, token) => { var a = d.Draw(Gen.Int(1, 9)); await Task.Run(() => Assert.AreEqual(a + 1, Product.Add(a, 1))); }", DisplayName = "in a task")]
    public void Assertion_that_ran_is_reached(string body) => AssertionsAre(body, Reached);

    /// <summary>
    /// 셀 수 있는 단언뿐인데 검사한 사례에서 한 번도 부르지 않았으면 "none"이고, 리포트가 한 줄로 알린다. 구현이 빈 목록만 돌려주거나, 단언한 사례를 모두 버린 경우다.
    /// 제품 코드를 부르는 것은 셀 수 없는 단언이 아니다. 그렇게 보면 거의 모든 property가 "not-counted"가 되어 이 검사가 사라진다.
    /// </summary>
    [TestMethod]
    [DataRow("d => { foreach (var item in Product.Items(d.Draw(Gen.Int(1, 9)))) Assert.IsGreaterThan(0, item); }", DisplayName = "empty list")]
    [DataRow("async (d, token) => { var items = Product.Items(d.Draw(Gen.Int(1, 9))); await Task.Yield(); foreach (var item in items) Assert.IsGreaterThan(0, item); }", DisplayName = "empty list, async")]
    [DataRow("d => { if (d.Draw(Gen.Int(0, 1)) == 0) { Assert.AreEqual(2, Product.Add(1, 1)); d.Draw(Gen.Bool().Where(_ => false)); } }", DisplayName = "only in discarded inputs")]
    public void Assertion_that_never_ran_is_none(string body) => InFolder(results =>
    {
        using var build = Compile((Id, body, Twenty));
        Assert.IsNull(build.RunInto(results)[Id]);

        var run = Report(results);

        Assert.AreEqual(None, Assertions(run, Id), run.Stdout);
        Assert.IsNotEmpty(Lines(run, Id, "assertion"), "The report says why.\n" + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 맞는 구현에서 닿지 않는 것이 정상인 확인은 셀 수 없다. 막지 않고 세지 못했다고 적는다. 셀 수 있는 단언이 함께 있고 그것에 닿지 않았어도, 셀 수 없는 확인이 무엇을
    /// 보았는지 모르므로 "none"이 아니다.
    /// </summary>
    [TestMethod]
    [DataRow("d => { if (Product.Add(d.Draw(Gen.Int(1, 9)), 1) <= 0) Assert.Fail(\"not positive\"); }", DisplayName = "Assert.Fail")]
    [DataRow("d => { if (Product.Add(d.Draw(Gen.Int(1, 9)), 1) <= 0) throw new InvalidOperationException(\"not positive\"); }", DisplayName = "throw")]
    [DataRow("d => { var a = d.Draw(Gen.Int(1, 9)); _ = Product.Add(a, 1) > 0 ? a : throw new InvalidOperationException(\"not positive\"); }", DisplayName = "throw expression")]
    [DataRow("d => { var a = d.Draw(Gen.Int(1, 9)); foreach (var item in Product.Items(a)) Assert.IsGreaterThan(0, item); if (Product.Add(a, 1) <= 0) throw new InvalidOperationException(\"not positive\"); }", DisplayName = "throw beside an assertion that never ran")]
    public void Check_that_cannot_be_counted_is_not_counted(string body) => AssertionsAre(body, NotCounted);

    /// <summary>
    /// 확인이 본문 밖이나 셀 수 없는 자리에 있어도 "none"이라고 하지 않는다. 여기서는 확인이 사례마다 돌았으므로 "none"이면 거짓이고, 맞는 property를 막는다.
    /// 구현에 따라 셀 수도 있으므로 "reached"와 "not-counted"를 모두 받는다.
    /// </summary>
    [TestMethod]
    [DataRow("Helper.Asserts(a);", DisplayName = "assertion in a helper")]
    [DataRow("Helper.Throws(a);", DisplayName = "throw in a helper")]
    [DataRow("Helper.Checked(a);", DisplayName = "throw expression in a helper")]
    [DataRow("Helper.Stored(a);", DisplayName = "stored delegate")]
    [DataRow("Helper.Checker.Check(a);", DisplayName = "interface")]
    [DataRow("Shared.Positive(a);", DisplayName = "assertion in another assembly")]
    [DataRow("Shared.Positive(a); foreach (var item in Product.Items(a)) Assert.IsGreaterThan(0, item);", DisplayName = "another assembly beside an assertion that never ran")]
    [DataRow("new System.Collections.Generic.List<int> { a }.ForEach(Shared.Positive);", DisplayName = "method group of another assembly")]
    [DataRow("new System.Collections.Generic.List<object?> { a }.ForEach(NotNull); static void NotNull(object? value) => Assert.IsNotNull(value);", DisplayName = "local function as a method group")]
    [DataRow("Action<bool?, string?, string> check = Assert.IsTrue; check(a > 0, null, \"\");", DisplayName = "assertion as a delegate")]
    [DataRow("dynamic value = a; Assert.AreEqual(a, value);", DisplayName = "dynamic")]
    [DataRow("typeof(Helper).GetMethod(\"Asserts\")!.Invoke(null, new object[] { a });", DisplayName = "reflection")]
    [DataRow("var thread = new Thread(() => Assert.IsGreaterThan(0, a)); thread.UnsafeStart(); thread.Join();", DisplayName = "thread without the execution context")]
    [DataRow("System.Threading.Tasks.Parallel.For(0, 4, i => Assert.IsGreaterThan(0, a + i));", DisplayName = "parallel loop")]
    public void Check_that_ran_somewhere_else_is_never_none(string statements) => InFolder(results =>
    {
        using var build = Compile((Id, "d => { var a = d.Draw(Gen.Int(1, 9)); " + statements + " }", Twenty));
        Assert.IsNull(build.RunInto(results)[Id]);

        var run = Report(results);

        Assert.IsTrue(Assertions(run, Id) is Reached or NotCounted, $"Expected {Reached} or {NotCounted}, got {Assertions(run, Id)}.\n{run.Stdout}");
    });

    /// <summary>동시에 도는 다른 property의 단언은 이 property의 것이 아니다. 두 본문은 서로를 기다려 사례가 겹친다.</summary>
    [TestMethod]
    public void Assertions_of_a_property_running_at_the_same_time_do_not_count() => InFolder(results =>
    {
        const string Meet = "Hooks.Meet.SignalAndWait(TimeSpan.FromSeconds(30)); ";
        using var build = Compile(
            (Id, "d => { var a = d.Draw(Gen.Int(1, 9)); " + Meet + "foreach (var item in Product.Items(a)) Assert.IsGreaterThan(0, item); " + Meet + "}", Twenty),
            (Other, "d => { var a = d.Draw(Gen.Int(1, 9)); " + Meet + "Assert.AreEqual(a + 1, Product.Add(a, 1)); " + Meet + "}", Twenty));
        var outcomes = RunTogether(build, results);
        Assert.IsTrue(outcomes.Values.All(o => o is null), string.Join("\n", outcomes.Values));

        var run = Report(results);

        Assert.AreEqual(None, Assertions(run, Id), run.Stdout);
        Assert.AreEqual(Reached, Assertions(run, Other), run.Stdout);
    });

    /// <summary>두 property를 스레드 둘에서 함께 돌린다. Parallel.ForEach는 스레드 둘을 보장하지 않으므로 쓰지 않는다.</summary>
    static Dictionary<string, Exception?> RunTogether(Build build, string results)
    {
        Dictionary<string, Exception?> outcomes = [with(StringComparer.Ordinal)];
        InSession(results, () => WithVariable(ResultsVariable, results, () =>
        {
            var running = build.Ids.Select(id => (Id: id, Task: Task.Factory.StartNew(() => build.Run(id), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))).ToList();
            foreach (var (id, task) in running) outcomes[id] = task.GetAwaiter().GetResult();
        }));
        return outcomes;
    }

    static void AssertionsAre(string body, string expected) => InFolder(results =>
    {
        using var build = Compile((Id, body, Twenty));
        Assert.IsNull(build.RunInto(results)[Id]);

        var run = Report(results);

        Assert.AreEqual(expected, Assertions(run, Id), run.Stdout);
    });

    // ---- 4. 판정(stub 실행이 필요하므로 #226 뒤에 잰다) ----

    /// <summary>stub을 모두 단언으로 거부했어도, 적게 검사했거나 단언에 닿지 않은 통과는 증명 아님(2)이다.</summary>
    [TestMethod]
    [DataRow("too few")]
    [DataRow("never reached")]
    public void Verdict_of_a_pass_that_checked_too_little_is_not_proven(string why) => InFolder(results =>
    {
        using var build = Compile((Id, why == "too few" ? FirstOnly(19) : ReachesOnlyOnStubs, Twenty));

        var run = Judged(build, results);

        Assert.AreEqual((2, 2), RejectionTests.Counts(run, Id), "Precondition (#226): the property rejects every stub, so only this run can keep it from being proven.");
        Assert.AreEqual(NotProven, run.Verdict(Id), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 맞는 property는 막지 않는다: 입력을 버렸어도 요청한 수를 다 검사했거나, 단언을 셀 수 없으면 그대로 증명됨(0)이다. 항목의 수는 구현의 실행 것이고, 첫 실패에서 멈춘
    /// stub 실행의 수가 섞이지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("some discarded", Reached)]
    [DataRow("Assert.Fail", NotCounted)]
    [DataRow("another assembly", null)]
    public void Verdict_of_a_sound_pass_stays_proven(string how, string? assertions) => InFolder(results =>
    {
        using var build = Compile((Id, how switch
        {
            "some discarded" => EveryOther,
            "Assert.Fail" => "d => { if (Product.Add(d.Draw(Gen.Int(1, 9)), 1) <= 0) Assert.Fail(\"not positive\"); }",
            _ => "d => Shared.Positive(Product.Add(d.Draw(Gen.Int(1, 9)), 1))",
        }, Twenty));

        var run = Judged(build, results);

        Assert.AreEqual((2, 2), RejectionTests.Counts(run, Id), "Precondition (#226).");
        Assert.AreEqual(Proven, run.Verdict(Id), run.Stdout + run.Stderr);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
        var (requested, kept, _) = Inputs(run, Id);
        Assert.AreEqual((20L, 20L), (requested, kept), run.Stdout);
        if (assertions is not null) Assert.AreEqual(assertions, Assertions(run, Id), run.Stdout);
    });

    // ---- 5. 같은 바이트 ----

    /// <summary>같은 seed면 수와 단언 상태가 실린 리포트도 바이트까지 같다. 문화권, 순서, 병렬 정도를 바꿔도 그렇다.</summary>
    [TestMethod]
    public void Report_with_the_counts_is_byte_for_byte_the_same()
    {
        using var build = Compile(
            ("Sample.Checked.Thin", "d => { var a = d.Draw(Gen.Int(0, 99)); d.Draw(Gen.Bool().Where(_ => a < 5)); Assert.IsLessThan(5, a); }", "new PropertyOptions { Examples = 1_500 }"),
            ("Sample.Checked.Some", "d => { var a = d.Draw(Gen.Int(0, 99)); d.Draw(Gen.Bool().Where(_ => a < 50)); Assert.IsLessThan(50, a); }", "new PropertyOptions { Examples = 1_500 }"),
            ("Sample.Checked.Empty", "d => { foreach (var item in Product.Items(d.Draw(Gen.Int(1, 9)))) Assert.IsGreaterThan(0, item); }", "null"),
            ("Sample.Checked.Uncounted", "d => { if (d.Draw(Gen.Int(1, 9)) <= 0) throw new InvalidOperationException(); }", "null"),
            ("Sample.Checked.Parallel", "d => { var a = d.Draw(Gen.Int(1, 9)); System.Threading.Tasks.Parallel.For(0, 8, i => Assert.IsGreaterThan(0, a + i)); }", "null"),
            ("Sample.Checked.Fails", "d => Assert.IsLessThan(900, d.Draw(Gen.Int(0, 1_000)))", "null"));

        var first = Bytes("en-US", 1, reverse: false);

        Assert.AreEqual(6, first.Split("\"inputs\"").Length - 1, first);
        Assert.AreEqual(5, first.Split("\"assertions\"").Length - 1, first);
        foreach (var (culture, parallelism, reverse) in ((string, int, bool)[])[("en-US", 1, false), ("ar-SA", 4, true), ("tr-TR", 16, false)])
            Assert.AreEqual(first, Bytes(culture, parallelism, reverse), $"{culture} x{parallelism} reverse={reverse}");

        string Bytes(string culture, int parallelism, bool reverse)
        {
            var stdout = "";
            InFolder(results => stdout = WithCulture(culture, () =>
            {
                using var run = build.Rerun();
                run.RunInto(results, parallelism: parallelism, reverse: reverse);
                return Report(results).Stdout;
            }));
            return stdout;
        }
    }
}
