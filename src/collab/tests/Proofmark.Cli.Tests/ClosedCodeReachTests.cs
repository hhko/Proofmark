namespace Proofmark.Cli.Tests;

/// <summary>
/// property가 닿는 것의 나머지 표시(<see cref="PropertyReach"/>). 엔진은 이것으로 되풀이하는 횟수, 나란히 돌릴지, 얼마나 기다릴지를 정한다.
/// 초안 밖 가정(테스트 에이전트): 뜻은 PropertyReach의 설명과 지금의 코드에서 읽었다. 한 줄이 그 줄의 표시 전부를 본다.
/// </summary>
[TestClass]
public sealed class ClosedCodeReachTests
{
    const PropertyReach Plain = PropertyReach.Closed | PropertyReach.Direct;

    static readonly Dictionary<string, (string Body, string Members, PropertyReach More)> Rows = new(StringComparer.Ordinal)
    {
        ["computing"] = ("Assert.AreEqual(x + x, Numbers.Twice(x));", "", PropertyReach.None),
        // 시간: 틀린 답이 아니라 늦어진 것 때문에 실패할 수 있고, 그 시간을 스스로 정할 수 있다.
        ["reads the clock"] = ("_ = DateTime.UtcNow;", "", PropertyReach.Timed | PropertyReach.Varies | PropertyReach.Limits),
        ["measures time"] = ("_ = System.Diagnostics.Stopwatch.StartNew();", "", PropertyReach.Timed | PropertyReach.Varies | PropertyReach.Limits),
        ["runs a task elsewhere"] = ("Task.Run(() => Numbers.Twice(x)).Wait();", "", PropertyReach.Timed | PropertyReach.Varies),
        ["waits for a while"] = ("_ = Task.CompletedTask.Wait(TimeSpan.FromSeconds(1));", "", PropertyReach.Timed | PropertyReach.Varies | PropertyReach.Limits),
        ["sleeps"] = ("System.Threading.Thread.Sleep(1);", "", PropertyReach.Limits),
        ["computes with a date"] = ("_ = new DateTime(2024, 1, 1).AddDays(x);", "", PropertyReach.None),
        // 돌 때마다 다른 값
        ["random without a seed"] = ("_ = new Random().Next();", "", PropertyReach.Varies),
        ["random with a seed"] = ("_ = new Random(7).Next();", "", PropertyReach.None),
        ["new GUID"] = ("_ = Guid.NewGuid();", "", PropertyReach.Varies),
        ["hash of a string"] = ("""_ = "a".GetHashCode();""", "", PropertyReach.Varies),
        ["defines a hash"] = ("_ = new Key();", """sealed class Key { public override int GetHashCode() => HashCode.Combine(1, 2); }""", PropertyReach.None),
        // 다른 property와 함께 쓰는 것
        ["changeable static field"] = ("count++;", "static int count;", PropertyReach.Shares),
        ["static list"] = ("all.Add(x);", "static readonly List<int> all = [];", PropertyReach.Shares),
        ["static constant"] = ("_ = all.Length + limit;", """static readonly string all = "a"; const int limit = 3;""", PropertyReach.None),
        ["console"] = ("Console.WriteLine(x);", "", PropertyReach.Shares),
        // 끝났는지 묻는 것: 늦게 끝나는 것만 알아챈다. 기다려 답을 받는 것은 아니다.
        ["waits for the answer"] = ("_ = Numbers.PositiveAsync(1).GetAwaiter().GetResult() + Numbers.PositiveAsync(1).Result;", "", PropertyReach.None),
        ["asks IsCompleted"] = ("_ = Numbers.PositiveAsync(1).IsCompleted;", "", PropertyReach.Timed | PropertyReach.Varies),
        ["asks IsCompletedSuccessfully"] = ("_ = Numbers.PositiveAsync(1).IsCompletedSuccessfully;", "", PropertyReach.Timed | PropertyReach.Varies),
        ["asks IsFaulted"] = ("_ = Numbers.PositiveAsync(1).IsFaulted;", "", PropertyReach.Timed | PropertyReach.Varies),
        ["asks for the exception"] = ("_ = Numbers.PositiveAsync(1).Exception;", "", PropertyReach.Timed | PropertyReach.Varies),
        ["asks a value task"] = ("_ = new ValueTask<int>(1).IsCompleted;", "", PropertyReach.Timed | PropertyReach.Varies),
    };

    public static IEnumerable<string> Names => Rows.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void A_property_reaches_only_what_its_code_uses(string name)
    {
        var (body, members, more) = Rows[name];
        Assert.AreEqual(Plain | more, TestApps.Reach(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, body, members)));
    }

    /// <summary>기다렸다가 다시 보거나 오늘과 견주는 단언. IL에는 단언의 이름뿐이고 시계는 프레임워크 안에 있다. false인 줄은 그 옆의 보통 단언이다.</summary>
    static readonly Dictionary<string, (string Framework, string Body, bool IsTimed)> Clocks = new(StringComparer.Ordinal)
    {
        ["NUnit comparison"] = ("NUnit", "Assert.That(() => Numbers.Twice(x), Is.GreaterThanOrEqualTo(x));", false),
        ["NUnit After"] = ("NUnit", "Assert.That(() => Numbers.Twice(x), Is.GreaterThanOrEqualTo(x).After(20));", true),
        ["NUnit After with polling"] = ("NUnit", "Assert.That(() => Numbers.Twice(x), Is.GreaterThanOrEqualTo(x).After(20, 5));", true),
        ["TUnit comparison"] = ("TUnit", "await Assert.That(new DateTime(2024, 1, 1)).IsEqualTo(new DateTime(2024, 1, 1));", false),
        ["TUnit CompletesWithin"] = ("TUnit", "await Assert.That(() => Numbers.PositiveAsync(1)).CompletesWithin(TimeSpan.FromSeconds(1));", true),
        ["TUnit WaitsFor"] = ("TUnit", "await Assert.That(() => Numbers.Twice(x)).WaitsFor(one => one.IsEqualTo(x + x), TimeSpan.FromSeconds(1));", true),
        ["TUnit Eventually"] = ("TUnit", "await Assert.That(() => Numbers.Twice(x)).Eventually(one => one.IsEqualTo(x + x), TimeSpan.FromSeconds(1));", true),
        ["TUnit IsToday"] = ("TUnit", "await Assert.That(new DateTime(2024, 1, 1)).IsToday();", true),
        ["TUnit IsInPast"] = ("TUnit", "await Assert.That(new DateTime(2024, 1, 1)).IsInPast();", true),
    };

    public static IEnumerable<string> ClockNames => Clocks.Keys;

    [TestMethod]
    [DynamicData(nameof(ClockNames))]
    public void An_assertion_that_looks_at_the_clock_is_timed(string name)
    {
        var (tool, body, isTimed) = Clocks[name];
        var framework = TestFramework.Named(tool);
        var reach = TestApps.Reach(framework, body.StartsWith("await ", StringComparison.Ordinal) ? TestApps.AsyncBody(framework, body) : TestApps.Body(framework, body));
        Assert.AreEqual(isTimed, reach.HasFlag(PropertyReach.Timed), $"{reach}");
    }

    /// <summary>제품만 시계를 보면 테스트는 시간을 알지 못한다. 답이 돌 때마다 달라질 뿐이다.</summary>
    [TestMethod]
    [DataRow("_ = System.DateTime.UtcNow;", "Varies")]
    [DataRow("System.Threading.Thread.Sleep(1);", "None")]
    [DataRow("count++;", "Shares")]
    public void What_only_the_product_uses_is_not_the_test_s_time(string body, string more) => Assert.AreEqual(Plain | Enum.Parse<PropertyReach>(more), TestApps.Reach(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Store.Shelf.Do();"),
        product: $$"""namespace Store; public static class Shelf { static int count; public static int Count => count; public static void Do() { {{body}} } }"""));

    /// <summary>계산만 하는지 모르는 것은 어디에 닿는지도 모른다. 시간은 테스트 쪽의 코드에서 본다.</summary>
    [TestMethod]
    [DataRow("""File.Delete("made.txt");""", "None")]
    [DataRow("""File.Delete("made.txt"); _ = DateTime.UtcNow;""", "Timed, Limits")]
    public void What_is_not_known_may_vary_and_be_shared(string body, string more) =>
        Assert.AreEqual(PropertyReach.Direct | PropertyReach.Varies | PropertyReach.Shares | Enum.Parse<PropertyReach>(more), TestApps.Reach(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, body)));
}
