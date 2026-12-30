using System.Text;
using System.Text.RegularExpressions;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 준비를 제품이 맡는 앱에서도 맞는 property는 증명되고 약한 property는 증명되지 않는다(#277). 준비는 DI 등록, DB 설정과 마이그레이션, 제품의 형식을 스스로 찾아 등록하는 라이브러리, 제품의 정적 생성자, 클래스와 어셈블리의 준비 단계다.
/// 제품을 모두 stub으로 바꾸면 이 준비가 무너져 맞는 property도 단언에 닿기 전에 예외로 끝난다. 준비만 원래대로 두면 반대가 위험하다: 준비에서 받아 둔 제품의 답과 견주는 약한 property가 stub을 거부한 것처럼 보인다. 그래서 앱마다 둘을 함께 둔다.
/// 제품의 코드가 어떤 모양이든(정적 인터페이스 메서드, 제네릭, async, iterator, 확장, 연산자, 속성, 이벤트) 같은지와, 프레임워크의 기능(무시, 매개변수, DependsOn)을 쓰는 property도 여기서 본다.
/// 도구가 되풀이할 테스트와 그 준비만 골라 부르는지(<see cref="StubNames"/>), 사본에는 준비와 테스트가 바꾸기 전의 파일이 드는지(Changing)도 본다.
/// 명령 전부터 있던 글자 파일과 SQLite 파일을 읽고 고치는 앱(Stored, Unlisted)도 함께 돌린다.
/// 솔루션 하나(Prepared.slnx)를 클래스에서 진짜 명령으로 한 번 빌드해 돌리고, 테스트마다 그 결과를 나눠 본다. 환경 변수를 바꾸는 명령을 부르므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubPreparedTests
{
    static DirectoryInfo root = null!;
    static AppsRun run = null!;

    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        // 링크를 푼 경로에 둔다. 링크 아래에서는(macOS의 임시 폴더) .NET SDK가 제품을 거쳐 온 패키지(Microsoft.Data.Sqlite)를 잃어 앱이 빌드되지 않는다.
        root = new(CliPackageTests.RealPath(Directory.CreateTempSubdirectory("proofmark-prepared-").FullName));
        StubApps.Solution(root.FullName, "Prepared.slnx", ["Shop", "Shapes", "Changing", "Halted", .. Stores, .. TestFramework.Names]);
        CreateShop(root.FullName);
        CreateShapes(root.FullName);
        CreateDepot(root.FullName);
        CreateChanging(root.FullName);
        CreateHalted(root.FullName);
        CreateStores(root.FullName);
        foreach (var name in TestFramework.Names)
        {
            CreateReady(root.FullName, name);
            Write(root.FullName, $"tests/{name}.Tests/Names.cs", StubNames.Source(name, "Depot", StubApps.Telling(root.FullName)));
        }

        run = AppsRun.Of(root.FullName, "Prepared.slnx");
        Assert.IsGreaterThan(80, run.Cli.Ids.Count, $"Precondition: every app is built and run.\n{run.Cli.Stdout}\n{run.Cli.Stderr}");
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        if (root is not null) Delete(root);
    }

    // ---- 준비를 제품이 맡는 앱 하나(Shop.Tests) ----

    /// <summary>property 하나. Class는 그것이 든 클래스이고 클래스마다 준비가 다르다. Right는 틀린 제품을 알아챈다는 뜻이다.</summary>
    sealed record Check(string Class, string Id, bool Right, string Body);

    static readonly Check[] Checks =
    [
        new("Plain", "Shop.Plain", true, "Assert.AreEqual(a + 1, Calc.Add(a, 1));"),

        // DI 등록을 property 안에서 한다.
        new("Services", "Shop.Services.InProperty", true, """
            using var provider = new ServiceCollection().AddShop().BuildServiceProvider();
            using var scope = provider.CreateScope();
            Assert.AreEqual(a * 22, scope.ServiceProvider.GetRequiredService<ICheckout>().Total(a * 10, 2));
            """),
        new("Services", "Shop.Services.Factory", true, """
            using var provider = new ServiceCollection().AddShop().BuildServiceProvider();
            Assert.AreEqual(a * 8, provider.GetRequiredService<IDiscount>().Of(a * 10));
            """),
        new("Services", "Shop.Services.Dropped", false, """
            using var provider = new ServiceCollection().AddShop().BuildServiceProvider();
            _ = provider.GetRequiredService<IDiscount>().Of(a * 10);
            Assert.IsGreaterThan(0, a);
            """),

        // DI 등록을 클래스의 준비에서 한다.
        new("Provided", "Shop.Services.InClass", true, "Assert.AreEqual(a * 22, Checkout().Total(a * 10, 2));"),
        new("Provided", "Shop.Services.Kept", false, "Assert.AreEqual(kept, Checkout().Total(100, 3));"),
        new("Provided", "Shop.Services.There", false, "Assert.IsNotNull(Checkout());"),
        new("Provided", "Shop.Services.Twice", false, "Assert.AreEqual(Checkout().Total(a, 3), Checkout().Total(a, 3));"),

        // 서버를 클래스의 준비에서 세운다. 컨트롤러는 MVC가 제품의 어셈블리에서 스스로 찾고, 경로 하나는 제품이 등록한다.
        new("Web", "Shop.Web.Controller", true, """Assert.AreEqual(a * 22, await Ask($"totals/{a * 10}/2", token));"""),
        new("Web", "Shop.Web.Endpoint", true, """Assert.AreEqual(a * 22, await Ask($"sum/{a * 10}/2", token));"""),
        new("Web", "Shop.Web.Status", false, """
            using var response = await client.GetAsync($"totals/{a * 10}/2", token);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            """),
        new("Web", "Shop.Web.Kept", false, """Assert.AreEqual(kept, await Ask("totals/100/3", token));"""),

        // 제품이 DB를 설정하고 마이그레이션한다. 표의 이름과 열은 EF Core가 제품의 어셈블리에서 스스로 찾은 설정에 있다.
        new("Data", "Shop.Data.InProperty", true, """
            using var connection = Open();
            var sales = Sales.Open(connection);
            sales.Add(a, 3);
            sales.Add(a, 4);
            Assert.AreEqual(a * 7, sales.Revenue());
            """),
        new("Data", "Shop.Data.Read", true, """
            using var connection = Open();
            Sales.Open(connection).Add(a, 3);
            Assert.AreEqual(a * 3L, Read(connection));
            """),
        new("Data", "Shop.Data.Own", false, """
            using var connection = Open();
            _ = Sales.Open(connection);
            Write(connection, a, 3);
            Assert.AreEqual(a * 3L, Read(connection));
            """),
        new("Seeded", "Shop.Data.InClass", true, """
            var before = sales.Revenue();
            sales.Add(a, 3);
            Assert.AreEqual(before + a * 3, sales.Revenue());
            """),
        new("Asked", "Shop.Data.Kept", false, "Assert.AreEqual(kept, sales.Revenue());"),

        // 테스트가 함께 쓰는 DB의 표. 이웃(Leaves)은 틀린 답을 받으면 제가 넣은 행을 지우지 못하고, 다음 것(Sees)은 답을 버리고 표가 비었는지만 본다.
        new("Rows", "Shop.Rows.Leaves", true, """
            Execute(notes, "insert into notes values (1)");
            Assert.AreEqual(a + 1, Calc.Add(a, 1));
            Execute(notes, "delete from notes");
            """),
        new("Rows", "Shop.Rows.Sees", false, """
            _ = Calc.Add(a, 1);
            Assert.AreEqual(0L, Execute(notes, "select count(*) from notes"));
            """),
        // 난수로 뽑은 키로 행을 넣기만 하고 지우지 않는다. 답은 제 키로 읽는다.
        new("Rows", "Shop.Rows.Keyed", true, """
            var key = Guid.NewGuid();
            Execute(notes, $"insert into answers values ('{key}', {Calc.Add(a, 1)})");
            Assert.AreEqual(a + 1L, Execute(notes, $"select answer from answers where key = '{key}'"));
            """),

        // 제품의 정적 생성자가 제품의 메서드로 표를 채우거나 값을 정한다.
        new("Static", "Shop.Static.Table", true, """Assert.AreEqual(a * 9, a * Zones.Offset("KR"));"""),
        new("Static", "Shop.Static.Field", true, "Assert.AreEqual(a * 12, a * Limits.Dozen);"),
        new("Static", "Shop.Static.Kept", false, "Assert.AreEqual(Packs.Six, Packs.Of(2));"),
    ];

    static IEnumerable<object[]> RightInShop => Checks.Where(c => c.Right).Select(c => new object[] { c.Id });

    static IEnumerable<object[]> WeakInShop => Checks.Where(c => !c.Right).Select(c => new object[] { c.Id });

    /// <summary>준비를 제품이 맡아도, 틀린 답을 알아채는 property는 증명된다. 준비를 property 안에서 하든 클래스의 준비에서 하든 같다.</summary>
    [TestMethod]
    [DynamicData(nameof(RightInShop))]
    public void Property_of_an_app_that_the_product_prepares_is_proven(string id) => run.AssertProven(id);

    /// <summary>
    /// 같은 앱에서 틀린 답을 알아채지 못하는 property는 증명되지 않는다: 답을 버리는 것(Dropped), 준비에서 받아 둔 제품의 답과 견주는 것(Kept), 두 번 물어 견주는 것(Twice), 서버가 답했는지만 보는 것(Status), 제품이 준비한 표에 스스로 쓰고 읽는 것(Own), 등록됐는지만 보는 것(There), 이웃이 표를 비웠는지만 보는 것(Sees).
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(WeakInShop))]
    public void Weak_property_of_an_app_that_the_product_prepares_is_not_proven(string id) => run.AssertNoneProven("Shop", "Shop.Plain", id);

    // ---- 프레임워크의 준비 단계 ----

    /// <summary>
    /// 클래스나 어셈블리의 준비 단계가 제품을 열고, 채우고, 채워졌는지 본다. 제품이 모두 stub이면 준비가 예외로 끝나고, 프레임워크는 그 아래의 테스트를 하나도 돌리지 않는다. 맞는 property는 그래도 증명된다. 준비를 쓰지 않는 이웃(Plain)도 같다.
    /// </summary>
    [TestMethod]
    [DataRow("MSTest", "Class")]
    [DataRow("MSTest", "Assembly")]
    [DataRow("MSTest", "Plain")]
    [DataRow("NUnit", "Class")]
    [DataRow("NUnit", "Assembly")]
    [DataRow("NUnit", "Plain")]
    [DataRow("TUnit", "Class")]
    [DataRow("TUnit", "Assembly")]
    [DataRow("TUnit", "Plain")]
    [DataRow("XUnit", "Class")]
    [DataRow("XUnit", "Assembly")]
    [DataRow("XUnit", "Plain")]
    public void Property_that_uses_a_prepared_class_or_assembly_is_proven(string framework, string prepared) => run.AssertProven($"Ready.{framework}.{prepared}.Right");

    /// <summary>
    /// 준비 단계에서 받아 둔 제품의 답과 견주는 property는, 준비를 원래 코드로 하고 견줄 때만 stub으로 바꾸어도 증명되지 않는다. Checked는 준비가 그 답이 맞는지까지 보므로, 그 메서드를 바꾸면 준비가 무너진다.
    /// </summary>
    [TestMethod]
    [DataRow("MSTest", "Class")]
    [DataRow("MSTest", "Assembly")]
    [DataRow("MSTest", "Checked")]
    [DataRow("NUnit", "Class")]
    [DataRow("NUnit", "Assembly")]
    [DataRow("NUnit", "Checked")]
    [DataRow("TUnit", "Class")]
    [DataRow("TUnit", "Assembly")]
    [DataRow("TUnit", "Checked")]
    [DataRow("XUnit", "Class")]
    [DataRow("XUnit", "Assembly")]
    [DataRow("XUnit", "Checked")]
    public void Property_that_compares_with_an_answer_of_the_preparation_is_not_proven(string framework, string prepared) =>
        run.AssertNoneProven(framework, $"Ready.{framework}.Class.Right", $"Ready.{framework}.{prepared}.Kept");

    /// <summary>
    /// 제품을 부르고 그 답을 버리는 property는 준비가 받아 둔 제품의 답이 맞는지 보더라도 증명되지 않는다: 제가 부른 제품이 틀려도 통과한다. 제품을 부르지 않고 받아 둔 답만 보는 것(Value)과는 다르다.
    /// </summary>
    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    [DataRow("XUnit")]
    public void Property_that_drops_its_answer_and_sees_one_of_the_preparation_is_not_proven(string framework) =>
        run.AssertNoneProven(framework, $"Ready.{framework}.Class.Right", $"Ready.{framework}.Class.Unused");

    /// <summary>
    /// 준비 단계나 테스트의 정적 초기화가 제품에서 받아 둔 것만 보는 property. 값을 보는 것(Value)은 제품이 틀리면 실패하므로 증명된다: 제 본문에서는 제품을 부르지 않고, 같은 클래스에 제품이 틀리면 실패하는
    /// 보통 테스트가 있어도 그렇다. 있는지만 보는 것(There)은 값이 틀린 제품에서도 통과하므로 증명되지 않는다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Received))]
    public void Property_that_sees_only_what_the_preparation_received_is_proven_by_its_value(string framework, string place)
    {
        run.AssertProven($"Ready.{framework}.{place}.Value");
        run.AssertNoneProven(framework, $"Ready.{framework}.Plain.Right", $"Ready.{framework}.{place}.There");
    }

    /// <summary>
    /// 준비 단계가 명령 전부터 있던 파일을 읽고 고친다. 이번 명령에 바뀐 파일은 stub 실행에 없으므로 준비가 예외로 끝나고 property는 시작하지 못한다. 그래도 까닭은 그 파일이다: 이름과 허락할 폴더를 말한다.
    /// 같은 앱의 다른 클래스는 그대로 증명된다(<see cref="Property_that_uses_a_prepared_class_or_assembly_is_proven"/>).
    /// </summary>
    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    [DataRow("XUnit")]
    public void Property_whose_preparation_reads_an_old_file_is_told_the_file(string framework)
    {
        var id = $"Ready.{framework}.Old.Right";

        Assert.AreEqual(NotProven, run.Cli.Verdict(id), run.About(id));
        Assert.AreEqual(0, RejectionTests.Counts(run.Cli, id).Rejected, run.About(id));
        foreach (var stub in (string[])["default", "negative"]) RejectionTests.AssertMissesFileThere(run.Cli, id, stub, framework + ".txt", Path.Combine(root.Name, "old"));
    }

    static IEnumerable<object[]> Received => from name in TestFramework.Names from place in (string[])["Class", "Assembly", "Static"] select new object[] { name, place };

    // ---- 프레임워크의 다른 기능 ----

    /// <summary>무시한 property는 stub에서도 돌지 않고(사본에서 돌면 쪽지를 남긴다) 돌지 않았다는 판정을 받는다.</summary>
    [TestMethod]
    [DataRow("MSTest")]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    [DataRow("XUnit")]
    public void Ignored_property_does_not_run_on_stubs(string framework)
    {
        Assert.AreEqual(NotRun, run.Cli.Verdict($"Ready.{framework}.Ignored"), run.About($"Ready.{framework}.Ignored"));
        Assert.DoesNotContain($"ran_{framework}_Ignored", run.Notes, "An ignored property ran on a stub.");
    }

    /// <summary>프레임워크가 취소 토큰을 넘겨주는 property. property에 둘 수 있는 매개변수는 이것뿐이고(PMG012), MSTest와 xUnit은 매개변수로 넘기지 않는다.</summary>
    [TestMethod]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    public void Property_with_a_parameter_is_proven(string framework) => run.AssertProven($"Ready.{framework}.Token.Right");

    /// <summary>
    /// 앞의 테스트를 기다리는 property(TUnit의 DependsOn, NUnit 5의 DependsOnTest와 DependsOnFixture). 앞의 것이 실패하면 뒤의 것은 돌지 않는다. 앞의 것은 stub에서 실패하지만 뒤의 맞는
    /// property는 제 판정을 받는다: 보통 테스트를 기다리는 것(AfterPlain.Right), 보통 테스트나 다른 클래스가 둔 물건을 쓰는 것(AfterPlain.Uses, AfterFixture.Uses), 다른 property를 기다리는 것.
    /// </summary>
    [TestMethod]
    [DataRow("NUnit", "AfterPlain.Right")]
    [DataRow("NUnit", "AfterPlain.Uses")]
    [DataRow("NUnit", "AfterFixture.Uses")]
    [DataRow("NUnit", "AfterProperty.Right")]
    [DataRow("TUnit", "AfterPlain.Right")]
    [DataRow("TUnit", "AfterPlain.Uses")]
    [DataRow("TUnit", "AfterFixture.Uses")]
    [DataRow("TUnit", "AfterProperty.Right")]
    public void Property_that_waits_for_another_test_is_proven(string framework, string shape) => run.AssertProven($"Ready.{framework}.{shape}");

    /// <summary>
    /// 앞의 테스트를 기다리는 약한 property는 증명되지 않는다. Kept는 답을 버리고, 두 stub에서 모두 통과한다고 듣는다. Trace도 답을 버리고, 앞의 보통 테스트가 제 단언 뒤에 남긴 흔적만 본다.
    /// 앞의 것이 실패해도 돌게 했으므로(ProceedOnFailure, AllowFailure) 제품이 틀릴 때마다 실패하지만, 제품의 답을 보지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("NUnit")]
    [DataRow("TUnit")]
    public void Property_that_only_sees_what_the_test_before_it_left_is_not_proven(string framework)
    {
        run.AssertNoneProven(framework, $"Ready.{framework}.Plain.Right", $"Ready.{framework}.AfterProperty.Kept", $"Ready.{framework}.AfterPlain.Trace");
        CollectionAssert.AreEqual((string[])["passed", "passed"], run.Reasons($"Ready.{framework}.AfterProperty.Kept"), run.About($"Ready.{framework}.AfterProperty.Kept"));
    }

    // ---- 프레임워크마다 같은 판정 ----

    /// <summary>
    /// 테스트 프레임워크가 무엇이든 판정과 까닭이 같다: 답을 견주는 property(Plain.Right)는 증명됨이고 2개 가운데 2개, 0에서도 참인 property(NonNegative)는 증명 아님이고 2개 가운데 1개이며
    /// notRejected에 default(까닭 passed)가 있다. xUnit v3에서는 한때 stub이 아예 돌지 않았다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Frameworks))]
    public void Every_test_framework_proves_by_rejecting_engine_stubs(string framework)
    {
        var (right, weak) = ($"Ready.{framework}.Plain.Right", $"Ready.{framework}.NonNegative");
        run.AssertProven(right);
        Assert.AreEqual((2, 2), RejectionTests.Counts(run.Cli, right), run.About(right));

        Assert.AreEqual(NotProven, run.Cli.Verdict(weak), run.About(weak));
        Assert.AreEqual((1, 2), RejectionTests.Counts(run.Cli, weak), run.About(weak));
        CollectionAssert.AreEqual(new[] { EngineStubs.Default }, RejectionTests.NotRejected(run.Cli, weak).Select(n => n.Stub).ToArray(), run.About(weak));
        RejectionTests.AssertPassedThere(run.Cli, weak, EngineStubs.Default);
    }

    // ---- 되풀이할 때 부를 테스트 ----

    static IEnumerable<object[]> Frameworks => TestFramework.Names.Select(name => new object[] { name });

    /// <summary>
    /// 보통 테스트는 stub 실행에서 돌지 않는다(Q590). property와 이름이 이어지는 것(RightAgain), 메서드 이름이 같은 것(중첩 클래스, 이름이 이어지는 클래스), 물려받은 것, 닫은 제네릭 클래스의 것, 인수가 있는 것도 같다.
    /// 구현 실행에서는 모두 돈다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Frameworks))]
    public void Ordinary_test_does_not_run_on_stubs(string framework) => AssertOrdinary(run, framework, StubNames.Ordinary);

    /// <summary>보통 테스트 가운데 <paramref name="expected"/>는 구현 실행에서 돌았고, stub 실행에서는 아무것도 돌지 않았다.</summary>
    static void AssertOrdinary(AppsRun ran, string framework, string[] expected)
    {
        ran.AssertProven(StubNames.Right(framework, "Plain"));
        var places = ran.Notes.Select(n => n.Split('_')).Where(n => n[0] == "ordinary" && n[2] == framework).ToLookup(n => n[1], n => n[4]);
        CollectionAssert.AreEquivalent(expected, places["build"].Distinct().ToArray(), "Precondition: the run on the implementation ran these ordinary tests.");
        Assert.IsEmpty(places["copy"], $"Ordinary tests ran on a stub: {string.Join(" ", places["copy"].Distinct())}");
    }

    /// <summary>
    /// 준비가 stub에서 막혀 시작하지 못하는 property는 이름을 고르지 못한 것이 아니다. 그런 것이 있는 앱에서도 보통 테스트는 stub에서 돌지 않고, 테스트 호스트는 stub마다 한 번만 뜬다. 그 property는 막혔다는 까닭과 파일을
    /// 듣고, 이웃은 제 판정을 받는다. 프레임워크의 앱마다도 그런 property가 있다(<see cref="Property_whose_preparation_reads_an_old_file_is_told_the_file"/>).
    /// </summary>
    [TestMethod]
    public void Blocked_preparation_brings_no_ordinary_test_and_no_more_hosts()
    {
        run.AssertProven("Halted.Right");
        run.AssertNoneProven("Halted", "Halted.Right", "Halted.Old");
        foreach (var stub in (string[])["default", "negative"]) RejectionTests.AssertMissesFileThere(run.Cli, "Halted.Old", stub, "Halted.txt", Path.Combine(root.Name, "old"));

        Assert.HasCount(1, Left("ordinary_build_Halted_"), "Precondition: the run on the implementation ran the ordinary test.");
        // 호스트 하나가 정적 상태를 여러 번 새로 만들고, 그때마다 같은 쪽지를 남긴다.
        Assert.IsEmpty(Left("ordinary_copy_Halted_"), "An ordinary test ran on a stub.");
        Assert.HasCount(2, Left("copy_Halted_"), "One test host for each stub.");

        static string[] Left(string start) => [.. run.Notes.Where(n => n.StartsWith(start, StringComparison.Ordinal)).Distinct()];
    }

    static IEnumerable<object[]> Named => from framework in TestFramework.Names from shape in StubNames.Shapes select new object[] { framework, shape };

    /// <summary>이름이 특별해도 property는 하나도 빠지지 않는다: 맞는 것은 증명되고 약한 것은 저의 까닭을 듣는다.</summary>
    [TestMethod]
    [DynamicData(nameof(Named))]
    public void Property_with_a_special_name_is_judged(string framework, string shape)
    {
        var weak = StubNames.Weak(framework, shape);
        run.AssertProven(StubNames.Right(framework, shape));
        run.AssertNoneProven(framework, StubNames.Right(framework, "Plain"), weak);
        CollectionAssert.AreEqual((string[])["passed", "passed"], run.Reasons(weak), run.About(weak));
    }

    /// <summary>
    /// 이미 빌드한 앱을 하나씩 다시 부른 명령들과, 그동안 빌드 서비스가 받은 글. 앱이 서로 달라 함께 돌린다. 프레임워크의 앱에서는 이름 공간 하나에서 이름에 Right가 든 것만 고르고(<see cref="StubNames.Filter"/>),
    /// Changing은 그대로 돌린다.
    /// </summary>
    static readonly Lazy<(Dictionary<string, AppsRun> Runs, string Reports)> again = new(() =>
    {
        string[] apps = [.. TestFramework.Names, "Changing"];
        using var service = new FakeBuildService();
        using var taken = new StubNotes(StubApps.Telling(root.FullName));
        var ran = TestBuiltTogether(root.FullName, service.Environment,
            [.. apps.Select(app => (string[])["--", "--project", Path.Combine(root.FullName, "tests", app + ".Tests"), .. app == "Changing" ? [] : StubNames.Filter(app)])]);
        var notes = taken.Finish();
        return (apps.Zip(ran, (app, cli) => KeyValuePair.Create(app, new AppsRun(cli, notes))).ToDictionary(), service.Reports);
    });

    /// <summary>사용자가 거른 것이 있어도 같다. 고른 property는 이름이 특별해도 모두 증명되고, 고르지 않은 것은 돌지 않는다. 함께 고른 보통 테스트는 구현 실행에서만 돈다.</summary>
    [TestMethod]
    [DynamicData(nameof(Frameworks))]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Filter_of_the_user_loses_no_property_and_brings_no_ordinary_test(string framework)
    {
        var chosen = again.Value.Runs[framework];

        foreach (var shape in StubNames.Shapes)
        {
            chosen.AssertProven(StubNames.Right(framework, shape));
            Assert.AreEqual(NotRun, chosen.Cli.Verdict(StubNames.Weak(framework, shape)), chosen.About(StubNames.Weak(framework, shape)));
        }

        AssertOrdinary(chosen, framework, [.. StubNames.Ordinary.Where(name => name.Contains("Right", StringComparison.Ordinal))]);
    }

    /// <summary>
    /// xUnit은 환경 변수를 보고 빌드 서비스에 테스트 결과를 보낸다. 구현 실행의 결과는 dotnet test에서처럼 보낸다. stub 실행의 것은 보내지 않는다: 거기서 실패한 것은 사용자의 테스트가 아니다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Stub_run_of_xUnit_reports_to_no_build_service()
    {
        var (runs, reports) = again.Value;

        runs["XUnit"].AssertProven(StubNames.Right("XUnit", "Plain"));
        Assert.AreEqual(1, Regex.Count(reports, "\"testName\":\"XUnitNames.Adding.Right\"[^}]*\"outcome\":\"Passed\""), $"The run on the implementation, and only that, sends its result once.\n{reports}");
        Assert.DoesNotContain("\"Failed\"", reports, "A stub run sent a failed test to the build service.");
    }

    // ---- 테스트가 바꾸는 파일 ----

    /// <summary>
    /// 출력 폴더와 허락한 폴더의 파일을 보통 테스트가 바로 바꿨다가 얼마 뒤에 되돌린다. stub이 보는 것은 언제나 테스트가 돌기 전의 파일이므로(Q589), 그 내용이 있어야 통과하는 맞는 property는 증명되고 약한 것은
    /// 틀린 답에서도 통과했다는 말을 듣는다. 앞 명령이 남긴 파일을 새로 쓰고 읽는 것(Written)도 증명된다. 명령을 다시 불러도 같다.
    /// </summary>
    [TestMethod]
    [DataRow(false, DisplayName = "the first command")]
    [DataRow(true, DisplayName = "the same command again")]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Files_that_the_tests_change_do_not_change_the_verdicts(bool second)
    {
        var ran = second ? again.Value.Runs["Changing"] : run;
        foreach (var id in (string[])["Changing.Beside.Right", "Changing.Allowed.Right", "Changing.Written.Right"]) ran.AssertProven(id);

        string[] weak = ["Changing.Beside.Weak", "Changing.Allowed.Weak"];
        ran.AssertNoneProven("Changing", "Changing.Beside.Right", weak);
        foreach (var id in weak) CollectionAssert.AreEqual((string[])["passed", "passed"], ran.Reasons(id), ran.About(id));
    }

    // ---- 명령 전부터 있던 파일과 DB ----

    /// <summary>
    /// 명령 전부터 있던 글자 파일과 SQLite 파일의 수를 읽고, 같은 파일에 한 줄을 더하는 앱. 다른 것은 그 폴더를 허락했는지뿐이다: Stored는 허락했고 Unlisted는 허락하지 않았다.
    /// </summary>
    static readonly string[] Stores = ["Stored", "Unlisted"];

    /// <summary>
    /// property가 스스로 읽고 고치는 것과, 클래스의 준비가 하고 property는 받아 둔 수만 쓰는 것(Fixture). Text는 글자 파일이고 Data와 Wal은 SQLite 파일이다. Wal은 EF Core가 만든 DB처럼 미리 쓰기 로그를 쓴다: 여는 동안 곁에
    /// 파일이 둘 더 있다.
    /// </summary>
    static IEnumerable<object[]> Ways => ((string[])["Text", "Data", "Wal", "TextFixture", "DataFixture"]).Select(way => new object[] { way });

    static readonly Dictionary<string, string> OldFiles = new() { ["Text"] = "lines.txt", ["Data"] = "shop.db", ["Wal"] = "wal.db" };

    /// <summary>허락한 폴더의 파일에서 읽은 수로 제품의 답을 보는 property는, 그 파일을 고치더라도 증명된다.</summary>
    [TestMethod]
    [DynamicData(nameof(Ways))]
    public void Property_that_reads_and_changes_an_old_file_is_proven(string way) => run.AssertProven($"Stored.{way}.Right");

    /// <summary>같은 일을 하고 제품의 답을 버리는 property는 증명되지 않고, 틀린 답에서도 통과했다는 말을 듣는다.</summary>
    [TestMethod]
    [DynamicData(nameof(Ways))]
    public void Property_that_reads_and_changes_an_old_file_but_drops_its_answer_is_not_proven(string way)
    {
        var id = $"Stored.{way}.Weak";
        run.AssertNoneProven("Stored", "Stored.Plain", id);
        CollectionAssert.AreEqual((string[])["passed", "passed"], run.Reasons(id), run.About(id));
    }

    /// <summary>폴더를 허락하지 않으면 막혔다는 까닭과 함께 그 파일과, 폴더를 허락하는 설정을 듣는다.</summary>
    [TestMethod]
    [DynamicData(nameof(Ways))]
    public void Property_that_reads_an_old_file_is_told_the_file_and_how_to_allow_it(string way)
    {
        foreach (var stub in (string[])["default", "negative"])
            RejectionTests.AssertMissesFileThere(run.Cli, $"Unlisted.{way}.Right", stub, OldFiles[way.Replace("Fixture", "", StringComparison.Ordinal)], Path.Combine(root.Name, "stores", "Unlisted"));
    }

    /// <summary>명령이 끝난 뒤 원래 파일과 DB에는 전부터 있던 것과, 사용자의 테스트가 한 번 돌며 더한 것만 있다. stub 실행이 더한 줄은 없고, 곁에 다른 파일도 없다.</summary>
    [TestMethod]
    [DataRow("Stored")]
    [DataRow("Unlisted")]
    public void Old_file_has_only_what_the_tests_of_the_user_added_once(string app)
    {
        var folder = Path.Combine(root.FullName, "stores", app);
        CollectionAssert.AreEquivalent(OldFiles.Values, Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).ToArray());

        foreach (var (way, file) in OldFiles)
        {
            // 전부터 있던 수, property마다 사례 다섯이 더한 한 줄씩, 준비가 더한 한 줄이다.
            string[] expected = ["7", .. from what in (string[])["Right", "Weak"] from example in Enumerable.Range(0, 5) select $"{app}.{way}.{what} in build", .. way == "Wal" ? (string[])[] : [$"{app}.{way}Fixture in build"]];
            var path = Path.Combine(folder, file);
            var lines = way == "Text" ? File.ReadAllLines(path) : Sql(path, "select price from prices union all select line from notes");
            CollectionAssert.AreEquivalent(expected, lines, $"{file}\n{string.Join("\n", lines.CountBy(line => line))}");
        }
    }

    // ---- 제품 코드의 모양 ----

    /// <summary>제품의 코드 한 모양: 부르는 식과 맞는 답. a는 뽑은 수(1~100)다.</summary>
    static readonly (string Id, string Call, string Expected)[] Shapes =
    [
        ("Interface.Static", "Calls.Read<Meter>(Calls.Text(a)).Value", "a"),
        ("Interface.StaticDefault", "a * Calls.Scale<Meter>()", "a * 10"),
        ("Interface.Operator", "Calls.Sum(new Money(a), new Money(1)).Cents()", "a + 1"),
        ("Interface.Explicit", "((ICounted)new Bag(a)).Count()", "a + 2"),
        ("Interface.Default", "((ICounted)new Bag(a)).Twice(a)", "a * 2"),
        ("Generic.Value", "Pick.Second(0, a)", "a"),
        ("Generic.Reference", "Pick.Second(\"\", new string('x', a))", "new string('x', a)"),
        ("Generic.Class", "new Pair<int>(0, a).Second()", "a"),
        ("Generic.ClassOfReference", "new Pair<string>(\"\", new string('x', a)).Second()", "new string('x', a)"),
        ("Async.Task", "await Later.AddAsync(a, 1)", "a + 1"),
        ("Async.ValueTask", "await Later.AddValueAsync(a, 1)", "a + 1"),
        ("Async.Completed", "await Later.AddTask(a, 1)", "a + 1"),
        ("Async.NoAnswer", "await Calls.Filled(a)", "a"),
        ("Iterator.Yield", "Steps.Up(a).Sum()", "a * (a + 1) / 2"),
        ("Iterator.Async", "await Calls.Total(Steps.UpAsync(a))", "a * (a + 1) / 2"),
        ("Extension.Method", "Calls.Text(a).Digits()", "Calls.Text(a).Length"),
        ("Extension.Property", "new string('x', a).Letters", "a"),
        ("Extension.Static", "string.Line(a).Length", "a"),
        ("Operator.Add", "(new Money(a) + new Money(1)).Cents()", "a + 1"),
        ("Operator.Convert", "((Money)a).Cents()", "a"),
        ("Operator.Less", "new Money(a) < new Money(a + 1) ? a : 0", "a"),
        ("Operator.Assign", "Calls.Assigned(a)", "a + 1"),
        ("Property.Get", "new Oven { Degrees = a }.Double", "a * 2"),
        ("Property.Set", "new Oven { Warmer = a }.Degrees", "a + 1"),
        ("Property.Indexer", "new Oven { Degrees = a }[1]", "a + 1"),
        ("Property.Static", "a * Oven.Boiling", "a * 100"),
        ("Event.Raised", "Calls.Heard(a)", "a"),
        ("Event.Accessors", "Calls.Kept(a)", "a"),
        ("Parameter.Out", "Slices.TryDouble(a, out var twice) ? twice : 0", "a * 2"),
        ("Parameter.Span", "Calls.Spread(a)", "a * 3"),
        ("Return.Ref", "Slices.Larger([1, a + 1])", "a + 1"),
        ("Virtual.Override", "((Figure)new Square()).Area(a)", "a * a"),
        ("Virtual.FromBase", "new Square().Twice(a)", "a * a * 2"),
        // 이 컴퓨터 안의 자리: 임시 폴더와 이름 있는 파이프(Linux와 macOS에서는 임시 폴더의 소켓 파일이고, 경로의 길이에 한도가 있다).
        ("Local.Temporary", "Calls.Stored(a)", "a"),
        ("Local.Pipe", "await Calls.Piped(a)", "a"),
    ];

    static IEnumerable<object[]> ShapeIds => Shapes.Select(s => new object[] { s.Id });

    /// <summary>제품의 코드가 어떤 모양이든, 답을 보는 property는 증명된다.</summary>
    [TestMethod]
    [DynamicData(nameof(ShapeIds))]
    public void Product_code_of_every_shape_is_proven(string shape) => run.AssertProven("Shape." + shape);

    /// <summary>같은 코드를 부르고 답을 버리는 property는 하나도 증명되지 않는다.</summary>
    [TestMethod]
    public void Answer_that_is_dropped_is_not_proven_for_any_shape() =>
        run.AssertNoneProven("Shapes", "Shape.Property.Get", [.. Shapes.Select(s => $"Shape.{s.Id}.Dropped")]);

    // ---- 앱 ----

    /// <summary>MSTest의 property 하나. a는 뽑은 수다.</summary>
    static string Property(string id, string body) => $$"""
            [TestMethod, Proposition(Id = "{{id}}")]
            public async Task {{id.Replace('.', '_')}}() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                {{body.ReplaceLineEndings("\n        ")}}
                await Task.CompletedTask;
            }, new PropertyOptions { Examples = 5 });


        """;

    static void CreateShop(string root)
    {
        // ASP.NET Core와 EF Core를 쓰는 제품. 네이티브 파일은 이 컴퓨터의 것만 옮긴다.
        Write(root, "src/Shop/Shop.csproj", Library($"""
            <FrameworkReference Include="Microsoft.AspNetCore.App" />
            {AppPackages.Reference("Microsoft.EntityFrameworkCore.Sqlite")}
            """));
        Write(root, "src/Shop/Services.cs", """
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.Mvc;
            using Microsoft.AspNetCore.Routing;
            using Microsoft.Extensions.DependencyInjection;
            using Microsoft.Extensions.Options;

            namespace Shop;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }

            public sealed class TaxOptions
            {
                public int Percent { get; set; }
            }

            public interface ITax
            {
                int Of(int amount);
            }

            public sealed class Tax(IOptions<TaxOptions> options) : ITax
            {
                public int Of(int amount) => amount * options.Value.Percent / 100;
            }

            public interface ICheckout
            {
                int Total(int price, int quantity);
            }

            public sealed class Checkout(ITax tax) : ICheckout
            {
                public int Total(int price, int quantity)
                {
                    var sum = price * quantity;
                    return sum + tax.Of(sum);
                }
            }

            public interface IDiscount
            {
                int Of(int amount);
            }

            public sealed class Discount(int percent) : IDiscount
            {
                public int Of(int amount) => amount - amount * percent / 100;
            }

            public static class ShopServices
            {
                public static IServiceCollection AddShop(this IServiceCollection services)
                {
                    services.Configure<TaxOptions>(options => options.Percent = 10);
                    services.AddSingleton<ITax, Tax>();
                    services.AddSingleton<IDiscount>(_ => new Discount(20));
                    return services.AddScoped<ICheckout, Checkout>();
                }

                public static void MapShop(this IEndpointRouteBuilder routes) =>
                    routes.MapGet("/sum/{price:int}/{quantity:int}", (int price, int quantity, ICheckout checkout) => checkout.Total(price, quantity));
            }

            [ApiController]
            [Route("totals")]
            public sealed class TotalsController(ICheckout checkout) : ControllerBase
            {
                [HttpGet("{price:int}/{quantity:int}")]
                public int Get(int price, int quantity) => checkout.Total(price, quantity);
            }

            /// 정적 생성자가 표를 채운다.
            public static class Zones
            {
                static readonly Dictionary<string, int> table = [];

                static Zones()
                {
                    Register("KR", 9);
                    Register("JP", 9);
                    Register("CN", 8);
                }

                static void Register(string name, int offset) => table.Add(name, offset);

                public static int Offset(string name) => table[name];
            }

            /// 정적 필드의 값을 제품의 메서드가 정한다.
            public static class Limits
            {
                public static readonly int Dozen = Count(3, 4);

                static int Count(int rows, int columns) => rows * columns;
            }

            public static class Packs
            {
                public static readonly int Six = Of(2);

                public static int Of(int rows) => rows * 3;
            }
            """);
        Write(root, "src/Shop/Data.cs", """
            using Microsoft.Data.Sqlite;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Diagnostics;
            using Microsoft.EntityFrameworkCore.Infrastructure;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace Shop;

            public sealed class Sale
            {
                public int Id { get; set; }

                public int Price { get; set; }

                public int Quantity { get; set; }
            }

            public sealed class ShopDb(SqliteConnection connection) : DbContext
            {
                public DbSet<Sale> Sales => Set<Sale>();

                // 이 앱에는 모델의 스냅숏 파일이 없다.
                protected override void OnConfiguring(DbContextOptionsBuilder options) =>
                    options.UseSqlite(connection).ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));

                protected override void OnModelCreating(ModelBuilder model) => model.ApplyConfigurationsFromAssembly(typeof(ShopDb).Assembly);
            }

            public sealed class SaleMap : IEntityTypeConfiguration<Sale>
            {
                public void Configure(EntityTypeBuilder<Sale> builder)
                {
                    builder.ToTable("sales");
                    builder.Property(s => s.Quantity).HasColumnName("pieces");
                }
            }

            [DbContext(typeof(ShopDb))]
            [Migration("20260101000000_Sales")]
            public sealed class CreateSales : Migration
            {
                protected override void Up(MigrationBuilder migration) => migration.CreateTable("sales", table => new
                {
                    Id = table.Column<int>(nullable: false).Annotation("Sqlite:Autoincrement", true),
                    Price = table.Column<int>(nullable: false),
                    pieces = table.Column<int>(nullable: false),
                }, constraints: table => table.PrimaryKey("PK_sales", row => row.Id));
            }

            public sealed class Sales(ShopDb db)
            {
                public static Sales Open(SqliteConnection connection)
                {
                    var db = new ShopDb(connection);
                    db.Database.Migrate();
                    return new(db);
                }

                public void Add(int price, int quantity)
                {
                    db.Sales.Add(new Sale { Price = price, Quantity = quantity });
                    db.SaveChanges();
                }

                public int Revenue() => db.Sales.Sum(s => s.Price * s.Quantity);
            }
            """);
        Write(root, "tests/Shop.Tests/Shop.Tests.csproj", TestProject($"""
            <ProjectReference Include="../../src/Shop/Shop.csproj" />
            <FrameworkReference Include="Microsoft.AspNetCore.App" />
            {AppPackages.Reference("Microsoft.AspNetCore.TestHost")}
            """, properties: StubApps.NoExtensions + "<RuntimeIdentifier>$(NETCoreSdkRuntimeIdentifier)</RuntimeIdentifier><SelfContained>false</SelfContained><AppendRuntimeIdentifierToOutputPath>false</AppendRuntimeIdentifierToOutputPath>"));
        Write(root, "tests/Shop.Tests/Properties.cs", $$"""
            using System.Globalization;
            using System.Net;
            using Microsoft.AspNetCore.Builder;
            using Microsoft.AspNetCore.TestHost;
            using Microsoft.Data.Sqlite;
            using Microsoft.Extensions.DependencyInjection;
            using Microsoft.Extensions.Logging;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;
            using Shop;
            using static ShopTests.Db;

            namespace ShopTests;

            {{Class("Plain", "")}}
            {{Class("Services", "")}}
            {{Class("Provided", """
                static ServiceProvider provider = null!;
                static int kept;

                [ClassInitialize]
                public static void Start(TestContext context)
                {
                    provider = new ServiceCollection().AddShop().BuildServiceProvider();
                    kept = Checkout().Total(100, 3);
                }

                [ClassCleanup]
                public static void Stop() => provider.Dispose();

                static ICheckout Checkout() => provider.CreateScope().ServiceProvider.GetRequiredService<ICheckout>();
                """)}}
            {{Class("Web", """
                static WebApplication app = null!;
                static HttpClient client = null!;
                static int kept;

                [ClassInitialize]
                public static async Task Start(TestContext context)
                {
                    var builder = WebApplication.CreateBuilder();
                    builder.Logging.ClearProviders();
                    builder.WebHost.UseTestServer();
                    builder.Services.AddShop().AddControllers().AddApplicationPart(typeof(TotalsController).Assembly);
                    app = builder.Build();
                    app.MapControllers();
                    app.MapShop();
                    await app.StartAsync();
                    client = app.GetTestClient();
                    kept = await Ask("totals/100/3", CancellationToken.None);
                }

                [ClassCleanup]
                public static async Task Stop()
                {
                    client.Dispose();
                    await app.DisposeAsync();
                }

                static async Task<int> Ask(string path, CancellationToken token) => int.Parse(await client.GetStringAsync(path, token), CultureInfo.InvariantCulture);
                """)}}
            {{Class("Data", "")}}
            {{Class("Seeded", """
                static SqliteConnection connection = null!;
                static Sales sales = null!;

                [ClassInitialize]
                public static void Start(TestContext context) => sales = Sales.Open(connection = Db.Open());

                [ClassCleanup]
                public static void Stop() => connection.Dispose();
                """)}}
            {{Class("Asked", """
                static SqliteConnection connection = null!;
                static Sales sales = null!;
                static int kept;

                [ClassInitialize]
                public static void Start(TestContext context)
                {
                    sales = Sales.Open(connection = Db.Open());
                    sales.Add(20, 3);
                    kept = sales.Revenue();
                }

                [ClassCleanup]
                public static void Stop() => connection.Dispose();
                """)}}
            {{Class("Rows", """
                static readonly SqliteConnection notes = Notes();

                static SqliteConnection Notes()
                {
                    var made = Open();
                    Execute(made, "create table notes (id integer)");
                    Execute(made, "create table answers (key text, answer integer)");
                    return made;
                }
                """)}}
            {{Class("Static", "")}}

            /// 메모리에 있는 SQLite. 표는 제품이 만든다.
            internal static class Db
            {
                public static SqliteConnection Open()
                {
                    var connection = new SqliteConnection("Data Source=:memory:");
                    connection.Open();
                    return connection;
                }

                public static object? Execute(SqliteConnection connection, string sql)
                {
                    using var command = connection.CreateCommand();
                    command.CommandText = sql;
                    return command.ExecuteScalar();
                }

                public static void Write(SqliteConnection connection, int price, int pieces)
                {
                    using var command = connection.CreateCommand();
                    command.CommandText = "insert into sales (Price, pieces) values ($price, $pieces)";
                    command.Parameters.AddWithValue("$price", price);
                    command.Parameters.AddWithValue("$pieces", pieces);
                    command.ExecuteNonQuery();
                }

                public static long Read(SqliteConnection connection)
                {
                    using var command = connection.CreateCommand();
                    command.CommandText = "select coalesce(sum(Price * pieces), 0) from sales";
                    return (long)command.ExecuteScalar()!;
                }
            }
            """);

        static string Class(string name, string members) => $$"""
            [TestClass]
            public sealed class {{name}}Properties
            {
                {{members.ReplaceLineEndings("\n    ")}}

            {{string.Concat(Checks.Where(c => c.Class == name).Select(c => Property(c.Id, c.Body)))}}
            }

            """;
    }

    /// <summary>프레임워크의 준비 단계가 여는 제품.</summary>
    static void CreateDepot(string root)
    {
        Write(root, "src/Depot/Depot.csproj", Library());
        Write(root, "src/Depot/Warehouse.cs", """
            namespace Depot;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }

            /// 물건마다 크기가 있는 창고.
            public sealed class Warehouse
            {
                readonly Dictionary<string, int> sizes = [];

                public static Warehouse Open()
                {
                    var made = new Warehouse();
                    made.Stock("box", 3);
                    return made;
                }

                public void Stock(string item, int size) => sizes[item] = size;

                public bool Has(string item) => sizes.ContainsKey(item);

                public int Volume(string item, int count) => sizes[item] * count;
            }
            """);
    }

    /// <summary>보통 테스트 하나가 앱 옆의 파일과 허락한 폴더의 파일을 1초 동안 바꿔 둔다.</summary>
    static void CreateChanging(string root)
    {
        var allowed = Path.Combine(root, "changing");
        Write(root, "changing/setting.txt", "1");
        Write(root, "tests/Changing.Tests/setting.txt", "1");
        Write(root, "tests/Changing.Tests/Changing.Tests.csproj", TestFramework.Of("MSTest").Project("""
            <ProjectReference Include="../../src/Depot/Depot.csproj" />
            <None Update="setting.txt" CopyToOutputDirectory="PreserveNewest" />
            """, $"<ProofmarkStubFolders>{allowed}</ProofmarkStubFolders>"));
        Write(root, "tests/Changing.Tests/Properties.cs", $$"""
            using System.Globalization;
            using Depot;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace ChangingTests;

            [TestClass]
            public sealed class ChangingProperties
            {
                static readonly string Beside = Path.Combine(AppContext.BaseDirectory, "setting.txt");
                static readonly string Allowed = Path.Combine(@"{{allowed}}", "setting.txt");

                static string Text(string path) => File.ReadAllText(path).Trim();

            {{string.Concat(from place in (string[])["Beside", "Allowed"]
                            select Property($"Changing.{place}.Right", $"Assert.AreEqual(\"1\", Text({place}));\nAssert.AreEqual(a + 1, Calc.Add(a, 1));")
                                + Property($"Changing.{place}.Weak", $"_ = Calc.Add(a, 1);\nAssert.AreEqual(\"1\", Text({place}));"))}}
                /// 앞 명령이 남긴 것을 새로 쓰고 읽는다.
            {{Property("Changing.Written.Right", """
                var path = Path.Combine(AppContext.BaseDirectory, "written.txt");
                File.WriteAllText(path, Calc.Add(a, 1).ToString(CultureInfo.InvariantCulture));
                Assert.AreEqual((a + 1).ToString(CultureInfo.InvariantCulture), Text(path));
                """)}}
                [TestMethod]
                public void Changes_both_for_a_while()
                {
                    foreach (var path in (string[])[Beside, Allowed]) File.WriteAllText(path, "2");
                    try
                    {
                        Thread.Sleep(1000);
                        Assert.AreEqual("2", Text(Beside));
                    }
                    finally
                    {
                        foreach (var path in (string[])[Beside, Allowed]) File.WriteAllText(path, "1");
                    }
                }
            }
            """);
    }

    static void CreateStores(string root)
    {
        // 이 테스트 프로젝트는 SQLite를 참조하지 않는다. 그래서 DB는 작은 프로그램으로 만들고 읽는다.
        Write(root, "tools/Sql/Sql.csproj", Library(AppPackages.Reference("Microsoft.EntityFrameworkCore.Sqlite"), "<TargetFramework>net11.0</TargetFramework><OutputType>Exe</OutputType>"));
        Write(root, "tools/Sql/Program.cs", """
            using Microsoft.Data.Sqlite;

            using var connection = new SqliteConnection("Data Source=" + args[0]);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = args[1];
            using var rows = command.ExecuteReader();
            while (rows.Read()) Console.WriteLine(rows.GetValue(0));
            """);
        var (exit, stdout, stderr) = Harness.Process("dotnet", ["build", Path.Combine(root, "tools", "Sql")], workingDirectory: root);
        Assert.AreEqual(0, exit, Encoding.UTF8.GetString(stdout) + stderr);
        foreach (var app in Stores) CreateStore(root, app);
    }

    /// <summary>SQLite 파일에 SQL을 하고, 고른 행의 첫 열을 받는다.</summary>
    static string[] Sql(string file, string sql)
    {
        var (exit, stdout, stderr) = Harness.Process("dotnet", ["exec", Path.Combine(root.FullName, "tools", "Sql", "bin", "Debug", "net11.0", "Sql.dll"), file, sql]);
        Assert.AreEqual(0, exit, stderr);
        return Encoding.UTF8.GetString(stdout).Split((char[])['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    static void CreateStore(string root, string app)
    {
        var folder = Path.Combine(root, "stores", app);
        const string Tables = "create table prices (price integer); insert into prices values (7); create table notes (line text);";
        Write(root, $"stores/{app}/{OldFiles["Text"]}", "7");
        _ = Sql(Path.Combine(folder, OldFiles["Data"]), Tables);
        _ = Sql(Path.Combine(folder, OldFiles["Wal"]), Tables + "pragma journal_mode = wal;");
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", TestFramework.Of("MSTest").Project($"""
            <ProjectReference Include="../../src/Depot/Depot.csproj" />
            {AppPackages.Reference("Microsoft.EntityFrameworkCore.Sqlite")}
            """, app == "Stored" ? $"<ProofmarkStubFolders>{folder}</ProofmarkStubFolders>" : ""));
        Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
            using System.Globalization;
            using Depot;
            using Microsoft.Data.Sqlite;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace {{app}}Tests;

            internal static class Old
            {
                public static readonly Lines Text = new(@"{{Path.Combine(folder, OldFiles["Text"])}}");
                public static readonly Db Data = new(@"{{Path.Combine(folder, OldFiles["Data"])}}");
                public static readonly Db Wal = new(@"{{Path.Combine(folder, OldFiles["Wal"])}}");
            }

            /// 첫 줄이 수인 글자 파일.
            internal sealed class Lines(string file)
            {
                public int Read() => int.Parse(File.ReadLines(file).First(), CultureInfo.InvariantCulture);

                public void Add(string who) => File.AppendAllText(file, $"{who} in {(Here.Copy ? "copy" : "build")}\n");
            }

            internal sealed class Db(string file)
            {
                public int Read() => Convert.ToInt32(Execute("select price from prices"), CultureInfo.InvariantCulture);

                public void Add(string who) => Execute($"insert into notes values ('{who} in {(Here.Copy ? "copy" : "build")}')");

                object? Execute(string sql)
                {
                    using var connection = new SqliteConnection("Data Source=" + file);
                    connection.Open();
                    using var command = connection.CreateCommand();
                    command.CommandText = sql;
                    return command.ExecuteScalar();
                }
            }

            [TestClass]
            public sealed class PlainProperties
            {
            {{Property(app + ".Plain", "Assert.AreEqual(a + 1, Calc.Add(a, 1));")}}
            }
            {{string.Concat(from way in OldFiles.Keys select $$"""

                [TestClass]
                public sealed class {{way}}Properties
                {
                {{Property($"{app}.{way}.Right", $"var price = Old.{way}.Read();\nOld.{way}.Add(\"{app}.{way}.Right\");\nAssert.AreEqual(a + price, Calc.Add(a, price));")}}
                {{Property($"{app}.{way}.Weak", $"var price = Old.{way}.Read();\nOld.{way}.Add(\"{app}.{way}.Weak\");\n_ = Calc.Add(a, price);")}}
                }

                """)}}
            {{string.Concat(from way in (string[])["Text", "Data"] select $$"""

                [TestClass]
                public sealed class {{way}}FixtureProperties
                {
                    static int price;

                    [ClassInitialize]
                    public static void Start(TestContext context)
                    {
                        price = Old.{{way}}.Read();
                        Old.{{way}}.Add("{{app}}.{{way}}Fixture");
                    }

                {{Property($"{app}.{way}Fixture.Right", "Assert.AreEqual(a + price, Calc.Add(a, price));")}}
                {{Property($"{app}.{way}Fixture.Weak", "_ = Calc.Add(a, price);")}}
                }

                """)}}
            """);
    }

    static void CreateHalted(string root)
    {
        var old = Path.Combine(root, "old", "Halted.txt");
        Write(root, "old/Halted.txt", "5");
        Write(root, "tests/Halted.Tests/Halted.Tests.csproj", TestFramework.Of("MSTest").Project("""<ProjectReference Include="../../src/Depot/Depot.csproj" />"""));
        Write(root, "tests/Halted.Tests/Properties.cs", $$"""
            using Depot;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace HaltedTests;

            [TestClass]
            public sealed class OldProperties
            {
                static int size;

                /// 명령 전부터 있던 파일의 수를 읽고, 그 파일을 고친다.
                [ClassInitialize]
                public static void Start(TestContext context)
                {
                    size = int.Parse(File.ReadAllText(@"{{old}}"));
                    File.WriteAllText(@"{{old}}", size + " ");
                }

            {{Property("Halted.Old", "Assert.AreEqual(a + size, Calc.Add(a, size));")}}
            }

            [TestClass]
            public sealed class OtherProperties
            {
            {{Property("Halted.Right", "Assert.AreEqual(a + 1, Calc.Add(a, 1));")}}
                [TestMethod]
                public void Adds()
                {
                    StubNote.Leave(@"{{StubApps.Telling(root)}}", $"ordinary_{(Here.Copy ? "copy" : "build")}_Halted_{Environment.ProcessId}_Adds_{Guid.NewGuid():N}");
                    Assert.AreEqual(2, Calc.Add(1, 1));
                }
            }
            """);
    }

    static void CreateReady(string root, string name)
    {
        var framework = TestFramework.Of(name);
        // 패키지를 사용자가 적는 그대로 참조하는 앱. TUnit은 코드 커버리지의 확장을 데려온다.
        if (name == "TUnit") framework = framework with { Packages = AppPackages.Reference("TUnit") };
        // 준비 단계마다 다른 글: 클래스의 것은 그 클래스 안(또는 fixture)에, 어셈블리의 것은 따로 있다.
        var (inClass, inAssembly) = name switch
        {
            "NUnit" => ("[OneTimeSetUp]\n    public void Start() => Ready.Prepare();", "[SetUpFixture]\npublic sealed class Everything\n{\n    [OneTimeSetUp]\n    public void Start() => AssemblyReady.Prepare();\n}"),
            "TUnit" => ("[Before(Class)]\n    public static void Start() => Ready.Prepare();", "public sealed class Everything\n{\n    [Before(Assembly)]\n    public static void Start() => AssemblyReady.Prepare();\n}"),
            "XUnit" => ("", "public sealed class ClassFixture\n{\n    public ClassFixture() => ClassReady.Prepare();\n}\n\npublic sealed class CheckedFixture\n{\n    public CheckedFixture() => CheckedReady.Prepare();\n}\n\npublic sealed class OldFixture\n{\n    public OldFixture() => OldReady.Prepare();\n}\n\npublic sealed class Everything\n{\n    public Everything() => AssemblyReady.Prepare();\n}"),
            _ => ("[ClassInitialize]\n    public static void Start(TestContext context) => Ready.Prepare();", "[TestClass]\npublic static class Everything\n{\n    [AssemblyInitialize]\n    public static void Start(TestContext context) => AssemblyReady.Prepare();\n}"),
        };
        // 무시하는 속성과, 취소 토큰을 매개변수로 넘기는 속성(없으면 빈 글).
        var (ignored, token) = name switch
        {
            "NUnit" => ("""Test, Ignore("not now")""", "Test, CancelAfter(60_000)"),
            "TUnit" => ("""Test, Skip("not now")""", "Test, Timeout(60_000)"),
            "XUnit" => ("""Fact(Skip = "not now")""", ""),
            _ => ("""TestMethod, Ignore("not now")""", ""),
        };
        // 제품이 틀리면 실패하는 보통 테스트.
        var plain = $"    [{framework.Test}]\n    public {(name == "TUnit" ? "async Task" : "void")} Adds() => {framework.AreEqual("2", "Calc.Add(1, 1)")}\n";
        // 앞의 테스트를 기다리는 속성. 둘째는 앞의 것이 실패해도 돌게 하고, 셋째는 다른 클래스를 기다린다. 없는 프레임워크에서는 빈 글이다.
        // NUnit 5.0.0은 AllowFailure 없이 다른 클래스를 기다리는 클래스를 아예 돌리지 않는다(nunit/nunit#5479, 5.1에서 고친다).
        var (after, regardless, others) = name switch
        {
            "NUnit" => ("Test, DependsOnTest(nameof({0}))", "Test, DependsOnTest(nameof({0}), AllowFailure = true)", "[DependsOnFixture(typeof(StockingTests), AllowFailure = true)]"),
            "TUnit" => ("Test, DependsOn(nameof({0}))", "Test, DependsOn(nameof({0}), ProceedOnFailure = true)", "[DependsOn(typeof(StockingTests))]"),
            _ => ("", "", ""),
        };
        var asynchronous = name == "TUnit" ? "async Task" : "void";
        var waiting = after.Length == 0 ? "" : $$"""
            {{framework.Class}}
            public sealed class StockingTests
            {
                public static readonly Warehouse Yard = Warehouse.Open();

                [{{framework.Test}}]
                public {{asynchronous}} Stocks_the_table()
                {
                    Yard.Stock("table", 6);
                    {{framework.IsTrue("Yard.Has(\"table\")")}}
                }
            }

            {{framework.Class}}
            {{others}}
            public sealed class WaitingForOthersProperties
            {
            {{Test("AfterFixture.Uses", framework.AreEqual("a * 6", """StockingTests.Yard.Volume("table", a)"""))}}
            }

            {{framework.Class}}
            public sealed class WaitingProperties
            {
                static readonly Warehouse shed = Warehouse.Open();
                static string trace = "none";

            {{plain}}
                [{{framework.Test}}]
                public {{asynchronous}} Stocks_the_chair()
                {
                    shed.Stock("chair", 4);
                    {{framework.IsTrue("shed.Has(\"chair\")")}}
                }

                [{{framework.Test}}]
                public {{asynchronous}} Leaves_a_trace()
                {
                    {{framework.AreEqual("2", "Calc.Add(1, 1)")}}
                    trace = "left";
                }

            {{Test("First.Right", framework.AreEqual("a + 1", "Calc.Add(a, 1)"))}}
            {{Test("AfterPlain.Right", framework.AreEqual("a + 1", "Calc.Add(a, 1)"), After("Adds"))}}
            {{Test("AfterPlain.Uses", framework.AreEqual("a * 4", """shed.Volume("chair", a)"""), After("Stocks_the_chair"))}}
            {{Test("AfterPlain.Trace", "_ = Calc.Add(a, 1);\n        " + framework.AreEqual("\"left\"", "trace"), string.Format(System.Globalization.CultureInfo.InvariantCulture, regardless, "Leaves_a_trace"))}}
            {{Test("AfterProperty.Right", framework.AreEqual("a + 1", "Calc.Add(a, 1)"), After("First_Right"))}}
            {{Test("AfterProperty.Kept", "_ = Calc.Add(a, 1);\n        " + framework.IsTrue("a > 0"), After("First_Right"))}}
            }
            """;
        // 명령 전부터 있는 파일. 이 앱의 준비 단계 하나가 읽고 고친다.
        Write(root, $"old/{name}.txt", "5");
        Write(root, $"tests/{name}.Tests/{name}.Tests.csproj", framework.Project("""<ProjectReference Include="../../src/Depot/Depot.csproj" />"""));
        Write(root, $"tests/{name}.Tests/Properties.cs", $$"""
            {{framework.Usings}}
            using Depot;
            using Proofmark;

            {{(name == "XUnit" ? $"[assembly: AssemblyFixture(typeof({name}Tests.Everything))]" : "")}}

            namespace {{name}}Tests;

            {{inAssembly}}

            {{Ready("ClassReady", """Warehouse.Has("crate")""")}}

            {{Ready("CheckedReady", "Kept == 20")}}

            {{Ready("AssemblyReady", """Warehouse.Has("crate")""")}}

            {{framework.Class}}
            public sealed class ClassProperties{{(name == "XUnit" ? " : IClassFixture<ClassFixture>" : "")}}
            {
                {{inClass.Replace("Ready.Prepare", "ClassReady.Prepare", StringComparison.Ordinal)}}

            {{Test("Class.Right", framework.AreEqual("a * 5", """ClassReady.Warehouse.Volume("crate", a)"""))}}
            {{Test("Class.Kept", framework.AreEqual("ClassReady.Kept", """ClassReady.Warehouse.Volume("crate", 4)"""))}}
            {{Test("Class.Value", framework.AreEqual("20", "ClassReady.Kept"))}}
            {{Test("Class.There", framework.IsTrue("ClassReady.Warehouse is not null"))}}
            {{Test("Class.Unused", """_ = ClassReady.Warehouse.Volume("crate", a); """ + framework.AreEqual("20", "ClassReady.Kept"))}}
            {{plain}}
            }

            {{framework.Class}}
            public sealed class CheckedProperties{{(name == "XUnit" ? " : IClassFixture<CheckedFixture>" : "")}}
            {
                {{inClass.Replace("Ready.Prepare", "CheckedReady.Prepare", StringComparison.Ordinal)}}

            {{Test("Checked.Kept", framework.AreEqual("CheckedReady.Kept", """CheckedReady.Warehouse.Volume("crate", 4)"""))}}
            }

            /// 명령 전부터 있던 파일의 수를 읽고, 그 파일을 고친다.
            internal static class OldReady
            {
                public static int Size { get; private set; }

                public static void Prepare()
                {
                    Size = int.Parse(File.ReadAllText(@"{{Path.Combine(root, "old", name + ".txt")}}"));
                    File.WriteAllText(@"{{Path.Combine(root, "old", name + ".txt")}}", Size + " ");
                }
            }

            {{framework.Class}}
            public sealed class OldProperties{{(name == "XUnit" ? " : IClassFixture<OldFixture>" : "")}}
            {
                {{inClass.Replace("Ready.Prepare", "OldReady.Prepare", StringComparison.Ordinal)}}

            {{Test("Old.Right", framework.AreEqual("a + OldReady.Size", "Calc.Add(a, OldReady.Size)"))}}
            }

            {{framework.Class}}
            public sealed class StaticProperties
            {
                static readonly Warehouse opened = Warehouse.Open();
                static readonly int size = opened.Volume("box", 2);

            {{Test("Static.Value", framework.AreEqual("6", "size"))}}
            {{Test("Static.There", framework.IsTrue("opened is not null"))}}
            {{plain}}
            }

            {{framework.Class}}
            public sealed class OtherProperties
            {
            {{Test("Assembly.Right", framework.AreEqual("a * 5", """AssemblyReady.Warehouse.Volume("crate", a)"""))}}
            {{Test("Assembly.Kept", framework.AreEqual("AssemblyReady.Kept", """AssemblyReady.Warehouse.Volume("crate", 4)"""))}}
            {{Test("Assembly.Value", framework.AreEqual("20", "AssemblyReady.Kept"))}}
            {{Test("Assembly.There", framework.IsTrue("AssemblyReady.Warehouse is not null"))}}
            {{plain}}
            {{Test("Plain.Right", framework.AreEqual("a + 1", "Calc.Add(a, 1)"))}}
            {{Test("NonNegative", framework.IsTrue("Calc.Add(a, 1) >= 0"))}}
            {{Test("Ignored", $"if (Here.Copy) StubNote.Leave(@\"{StubApps.Telling(root)}\", \"ran_{name}_Ignored\");\n        " + framework.AreEqual("a + 1", "Calc.Add(a, 1)"), ignored)}}
            {{(token.Length > 0 ? Test("Token.Right", framework.AreEqual("a + 1", "Calc.Add(a, 1)"), token, "CancellationToken limit") : "")}}
            }

            {{waiting}}
            """);

        // 창고를 열고, 물건을 하나 더 두고, 답을 하나 받아 두고, 준비가 되었는지 본다.
        static string Ready(string type, string ready) => $$"""
            internal static class {{type}}
            {
                public static Warehouse Warehouse { get; private set; } = null!;

                public static int Kept { get; private set; }

                public static void Prepare()
                {
                    Warehouse = Warehouse.Open();
                    Warehouse.Stock("crate", 5);
                    Kept = Warehouse.Volume("crate", 4);
                    if (!({{ready}})) throw new InvalidOperationException("The warehouse is not ready.");
                }
            }
            """;

        string After(string test) => string.Format(System.Globalization.CultureInfo.InvariantCulture, after, test);

        string Test(string id, string body, string? attributes = null, string parameter = "") => $$"""
                [{{attributes ?? framework.Test}}, Proposition(Id = "Ready.{{name}}.{{id}}")]
                public async Task {{id.Replace('.', '_')}}({{parameter}}) => await Prop.CheckAsync(async (d, token) =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    {{body}}
                    await Task.CompletedTask;
                }, new PropertyOptions { Examples = 5 });

            """;
    }

    static void CreateShapes(string root)
    {
        Write(root, "src/Shapes/Shapes.csproj", Library());
        Write(root, "src/Shapes/Shapes.cs", """
            using System.Globalization;
            using System.Numerics;

            namespace Shapes;

            public interface IUnit<TSelf> where TSelf : IUnit<TSelf>
            {
                static abstract TSelf Read(string text);

                static virtual int Scale() => 10;
            }

            public readonly record struct Meter(int Value) : IUnit<Meter>
            {
                public static Meter Read(string text) => new(int.Parse(text, CultureInfo.InvariantCulture));
            }

            public sealed class Money(int cents) : IAdditionOperators<Money, Money, Money>
            {
                int held = cents;

                public int Cents() => held;

                public static Money operator +(Money left, Money right) => new(left.held + right.held);

                public static implicit operator Money(int cents) => new(cents);

                public static bool operator <(Money left, Money right) => left.held < right.held;

                public static bool operator >(Money left, Money right) => left.held > right.held;

                public void operator +=(int more) => held += more;
            }

            public interface ICounted
            {
                int Count();

                int Twice(int value) => value * 2;
            }

            public sealed class Bag(int items) : ICounted
            {
                int ICounted.Count() => items + 2;
            }

            public static class Pick
            {
                public static T Second<T>(T first, T second) => second;
            }

            public sealed class Pair<T>(T first, T second)
            {
                public T First() => first;

                public T Second() => second;
            }

            public static class Later
            {
                public static async Task<int> AddAsync(int a, int b)
                {
                    await Task.Delay(1);
                    return a + b;
                }

                public static async ValueTask<int> AddValueAsync(int a, int b)
                {
                    await Task.Yield();
                    return a + b;
                }

                public static Task<int> AddTask(int a, int b) => Task.FromResult(a + b);

                public static async Task FillAsync(List<int> into, int value)
                {
                    await Task.Yield();
                    into.Add(value);
                }
            }

            public static class Steps
            {
                public static IEnumerable<int> Up(int count)
                {
                    for (var i = 1; i <= count; i++) yield return i;
                }

                public static async IAsyncEnumerable<int> UpAsync(int count)
                {
                    for (var i = 1; i <= count; i++)
                    {
                        await Task.Yield();
                        yield return i;
                    }
                }
            }

            public static class Texts
            {
                public static int Digits(this string text) => text.Count(char.IsAsciiDigit);

                extension(string text)
                {
                    public int Letters => text.Count(char.IsAsciiLetter);

                    public static string Line(int length) => new('-', length);
                }
            }

            public sealed class Oven
            {
                readonly List<Action<int>> kept = [];

                public event Action<int>? Changed;

                public event Action<int> Kept
                {
                    add => kept.Add(value);
                    remove => kept.Remove(value);
                }

                public static int Boiling => Math.Abs(-100);

                public int Degrees { get; set; }

                public int Double => Degrees * 2;

                public int Warmer
                {
                    set => Degrees = value + 1;
                }

                public int this[int more] => Degrees + more;

                public void Tell(int value)
                {
                    Changed?.Invoke(value);
                    foreach (var handler in kept) handler(value);
                }
            }

            public static class Slices
            {
                public static bool TryDouble(int value, out int twice)
                {
                    twice = value * 2;
                    return true;
                }

                public static void Fill(Span<int> into, int value) => into.Fill(value);

                public static ref int Larger(int[] values) => ref values[values[0] > values[1] ? 0 : 1];
            }

            public abstract class Figure
            {
                public abstract int Area(int side);

                public int Twice(int side) => Area(side) * 2;
            }

            public sealed class Square : Figure
            {
                public override int Area(int side) => side * side;
            }

            /// 수를 네 바이트로 보내는 제품.
            public static class Wire
            {
                public static void Send(Stream stream, int value) => stream.Write(BitConverter.GetBytes(value));

                public static void Save(string path, int value) => File.WriteAllText(path, value.ToString(CultureInfo.InvariantCulture));
            }
            """);
        Write(root, "tests/Shapes.Tests/Shapes.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Shapes/Shapes.csproj" />""", properties: StubApps.NoExtensions));
        Write(root, "tests/Shapes.Tests/Calls.cs", """
            using System.Globalization;
            using System.IO.Pipes;
            using System.Numerics;
            using Shapes;

            namespace ShapesTests;

            /// 테스트가 제품을 부르는 길.
            internal static class Calls
            {
                public static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

                public static T Read<T>(string text) where T : IUnit<T> => T.Read(text);

                public static int Scale<T>() where T : IUnit<T> => T.Scale();

                public static T Sum<T>(T left, T right) where T : IAdditionOperators<T, T, T> => left + right;

                public static int Assigned(int a)
                {
                    var money = new Money(a);
                    money += 1;
                    return money.Cents();
                }

                public static async Task<int> Filled(int a)
                {
                    List<int> into = [];
                    await Later.FillAsync(into, a);
                    return into.Count == 1 ? into[0] : 0;
                }

                public static async Task<int> Total(IAsyncEnumerable<int> steps)
                {
                    var total = 0;
                    await foreach (var step in steps) total += step;
                    return total;
                }

                public static int Heard(int a)
                {
                    var (oven, heard) = (new Oven(), 0);
                    oven.Changed += value => heard = value;
                    oven.Tell(a);
                    return heard;
                }

                public static int Kept(int a)
                {
                    var (oven, heard) = (new Oven(), 0);
                    oven.Kept += value => heard = value;
                    oven.Tell(a);
                    return heard;
                }

                public static int Spread(int a)
                {
                    Span<int> into = [0, 0, 0];
                    Slices.Fill(into, a);
                    return into[0] + into[1] + into[2];
                }

                public static int Stored(int a)
                {
                    var folder = Directory.CreateTempSubdirectory();
                    try
                    {
                        var path = Path.Combine(folder.FullName, "value.txt");
                        File.WriteAllText(path, "0");
                        Wire.Save(path, a);
                        return int.Parse(File.ReadAllText(path), CultureInfo.InvariantCulture);
                    }
                    finally
                    {
                        folder.Delete(recursive: true);
                    }
                }

                public static async Task<int> Piped(int a)
                {
                    var name = "shapes-" + Guid.NewGuid().ToString("N");
                    await using var client = new NamedPipeClientStream(".", name, PipeDirection.In, PipeOptions.Asynchronous);
                    await using var server = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await Task.WhenAll(server.WaitForConnectionAsync(), client.ConnectAsync());
                    var bytes = new byte[4];
                    var reading = client.ReadAtLeastAsync(bytes, 4, throwOnEndOfStream: false);
                    Wire.Send(server, a);
                    await server.DisposeAsync();
                    return await reading == 4 ? BitConverter.ToInt32(bytes) : 0;
                }
            }
            """);
        Write(root, "tests/Shapes.Tests/ShapeProperties.cs", $$"""
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;
            using Shapes;

            namespace ShapesTests;

            [TestClass]
            public sealed class ShapeProperties
            {
            {{string.Concat(Shapes.Select(s => Property("Shape." + s.Id, $"var answer = {s.Call};\nAssert.AreEqual({s.Expected}, answer);")
                + Property($"Shape.{s.Id}.Dropped", $"_ = {s.Call};\nAssert.IsGreaterThan(0, a);")))}}
            }
            """);
    }
}
