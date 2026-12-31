using System.Globalization;
using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 틀린 코드에서 끝나지 않거나, 메모리를 다 쓰거나, 프로세스를 끝내는 property(#246): 그 property의 그 stub에만 까닭이 남고, 다른 stub의 결과와 이웃의 판정은 그대로다. 끊긴 것과 죽은 것은 거부가 아니다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>한도는 <see cref="FreshRuns.LimitFor"/>가 정한다. 테스트는 배수를 모르고 그 값을 읽어 앱의 잠드는 시간을 정한다.</item>
/// <item>원래 코드에서 쓴 시간에는 정적 생성자의 시간도 든다. 이웃이 먼저 치른 정적 생성자를 혼자서는 다시 치러야 한다.</item>
/// <item>메모리의 한도에 닿으면 본문이 그 예외를 잡아 단언으로 바꿔도 거부가 아니다(<see cref="Unrejected.OutOfMemory"/>).</item>
/// <item>원래 코드로 바로 불러도 끝나지 않거나 죽는 property는 <see cref="Unasked.FailsAlone"/>이다. 앱이 첫 <c>dotnet test</c>에서 쓴 전체 시간(<see cref="ClosedApp.Took"/>)의 한도에서 끊는다.</item>
/// <item>Environment.Exit를 부르는 property는 고르기가 빼므로(<see cref="ClosedCodeDangerTests"/>) 여기 올 일이 없지만, 부르는 쪽은 받은 것을 모두 견딘다. Debug.Assert(FailFast)와 끝나지 않는 재귀는 골라진다.</item>
/// </list>
/// 앱을 돌리면 정말 끝나지 않거나 메모리를 쓴다. 끊지 못하는 구현이면 작업대의 한도(<see cref="FreshApp.JudgeLimit"/>)에서 떨어진다.
/// </summary>
[TestClass]
[DoNotParallelize]
[CICondition(ConditionMode.Include, IgnoreMessage = OnlyInCiTests.Reason)]
public sealed class FreshRunDeadlyTests
{
    const string Answer = "Assert.AreEqual(x + x, Numbers.Twice(x));";

    /// <summary>끝없이 메모리를 붙잡는다. 쓰지 않은 쪽은 운영체제가 세지 않으므로 채운다.</summary>
    const string Eat = "List<byte[]> all = []; while (true) { var one = new byte[1 << 20]; Array.Fill(one, (byte)1); all.Add(one); }";

    static readonly Dictionary<string, (string Members, Expected Expected)> Rows = new(StringComparer.Ordinal)
    {
        // ---- 끝나지 않는다 ----
        ["endless loop"] = (Check($"while {Wrong} {{ }} {Answer}"), Expected.Both(Unrejected.Stopped)),
        ["endless loop that swallows everything"] = (Check($"while {Wrong} {{ try {{ System.Threading.Thread.Sleep(1); }} catch (Exception) {{ }} finally {{ GC.KeepAlive(d); }} }} {Answer}"), Expected.Both(Unrejected.Stopped)),
        ["endless loop in a finally block"] = (Check($"try {{ {Answer} }} finally {{ while {Wrong} {{ }} }}"), Expected.Both(Unrejected.Stopped)),
        ["await that never ends"] = (Check($"if {Wrong} await new TaskCompletionSource().Task; {Answer}"), Expected.Both(Unrejected.Stopped)),
        ["wait that never ends"] = (Check($"if {Wrong} new TaskCompletionSource().Task.Wait(); {Answer}"), Expected.Both(Unrejected.Stopped)),
        ["endless static constructor"] = ($"static SELF() {{ while {Wrong} {{ }} }} " + Check(Answer), Expected.Both(Unrejected.Stopped)),
        ["endless loop before the check"] = ($"MARK public void P() {{ while {Wrong} {{ }} Prop.Check(d => Assert.AreEqual(14, Numbers.Twice(7))); }}", Expected.Both(Unrejected.Stopped)),
        ["prints without an end"] = (Check($"while {Wrong} Console.WriteLine(new string('p', 1000)); {Answer}"), Expected.Both(Unrejected.Stopped)),
        // ---- 프로세스가 끝난다 ----
        ["endless recursion"] = ("static int Down(int from) => Numbers.Twice(1) == 2 ? 0 : 1 + Down(from + 1); " + Check($"Assert.AreEqual(0, Down(0)); {Answer}"), Expected.Both(Unrejected.Ended)),
        ["endless recursion under a catch"] = ("static int Down(int from) => Numbers.Twice(1) == 2 ? 0 : 1 + Down(from + 1); " + Check($"try {{ Down(0); }} catch (Exception) {{ Assert.Fail(\"too deep\"); }} {Answer}"), Expected.Both(Unrejected.Ended)),
        ["debug assertion"] = (Check($"System.Diagnostics.Debug.Assert(Numbers.Twice(x) == x + x); {Answer}"), Expected.Both(Unrejected.Ended)),
        ["fail fast"] = (Check($"if {Wrong} Environment.FailFast(\"wrong\"); {Answer}"), Expected.Both(Unrejected.Ended)),
        ["exit with success"] = (Check($"if {Wrong} Environment.Exit(0); {Answer}"), Expected.Both(Unrejected.Ended)),
        ["exit with a failure"] = (Check($"if {Wrong} Environment.Exit(1); {Answer}"), Expected.Both(Unrejected.Ended)),
        ["exit after the assertion"] = (Check($"try {{ {Answer} }} catch (AssertFailedException) {{ Environment.Exit(0); }}"), Expected.Both(Unrejected.Ended)),
        ["exit in the static constructor"] = ($"static SELF() {{ if {Wrong} Environment.Exit(0); }} " + Check(Answer), Expected.Both(Unrejected.Ended)),
        // ---- 메모리가 끝없이 는다 ----
        ["endless memory"] = (Check($"if {Wrong} {{ {Eat} }} {Answer}"), Expected.Both(Unrejected.OutOfMemory)),
        ["endless memory turned into an assertion"] = (Check($"if {Wrong} {{ try {{ {Eat} }} catch (OutOfMemoryException) {{ Assert.Fail(\"too much\"); }} }}"), Expected.Both(Unrejected.OutOfMemory)),
        ["endless memory swallowed"] = (Check($"if {Wrong} {{ try {{ {Eat} }} catch (Exception) {{ }} }} {Answer}"), Expected.Both(Unrejected.OutOfMemory)),
        ["endless small objects"] = (Check($"object? last = null; while {Wrong} last = new object?[] {{ last, x }}; GC.KeepAlive(last); {Answer}"), Expected.Both(Unrejected.OutOfMemory)),
        // ---- 한 stub에서만 그렇다: 다른 stub의 거부는 증거로 남는다 ----
        ["endless only for minus one"] = (Check($"while (Numbers.Twice(1) == -1) {{ }} {Answer}"), Expected.Each(null, Unrejected.Stopped)),
        ["endless only for zero"] = (Check($"while (Numbers.Twice(1) == 0) {{ }} {Answer}"), Expected.Each(Unrejected.Stopped, null)),
        ["exit only for minus one"] = (Check($"if (Numbers.Twice(1) == -1) Environment.Exit(0); {Answer}"), Expected.Each(null, Unrejected.Ended)),
        ["exit only for zero"] = (Check($"if (Numbers.Twice(1) == 0) Environment.Exit(0); {Answer}"), Expected.Each(Unrejected.Ended, null)),
        ["endless memory only for zero"] = (Check($"if (Numbers.Twice(1) == 0) {{ {Eat} }} {Answer}"), Expected.Each(Unrejected.OutOfMemory, null)),
        ["counts down to the answer"] = (Check("var left = x; while (left != Numbers.Twice(x) - x) left = left == 0 ? x : left - 1; Assert.AreEqual(x + x, Numbers.Twice(x));"), Expected.Both(Unrejected.Stopped)),
        ["endless for zero and exit for minus one"] = (Check($"while (Numbers.Twice(1) == 0) {{ }} if (Numbers.Twice(1) == -1) Environment.Exit(0); {Answer}"), Expected.Each(Unrejected.Stopped, Unrejected.Ended)),
        ["endless for zero and weak"] = (Check("while (Numbers.Twice(1) == 0) { } Assert.IsTrue(x > 0);"), Expected.Each(Unrejected.Stopped, Unrejected.Passed)),
        // ---- 원래 코드에서도 그렇다 ----
        ["waits for the setup of the assembly"] = (Check($"while (!Beside.IsReady) System.Threading.Thread.Sleep(1); {Answer}"), Expected.FailsAlone),
        ["exits in the original"] = (Check($"Environment.Exit(0); {Answer}"), Expected.FailsAlone),
        ["recurses in the original"] = ("static int Down(int from) => Beside.IsReady ? 0 : 1 + Down(from + 1); " + Check($"Assert.AreEqual(0, Down(0)); {Answer}"), Expected.FailsAlone),
    };

    const string BesideCode = "\npublic static class Beside { public static bool IsReady; }";

    public static IEnumerable<string> Names => Rows.Keys;

    /// <summary>이웃: 서수로 앞뒤에 선 맞는 것 둘과 약한 것 하나, 다른 예외를 던지는 것 하나.</summary>
    static readonly (string Id, string Members)[] Neighbours =
    [
        ("a answer", Check(Answer)), ("b weak", Check("_ = Numbers.Twice(x);")),
        ("y throws", Check($"if {Wrong} throw new InvalidOperationException(\"wrong\"); {Answer}")), ("z answer", Check(Answer)),
    ];

    static FreshApp Build(params IEnumerable<(string Id, string Members)> deadly) => new(TestFramework.MSTest, CodeOf([.. Neighbours, .. deadly]) + BesideCode);

    static void AssertNeighbours(IReadOnlyList<FreshVerdict> verdicts)
    {
        AssertVerdict(verdicts, "a answer", Expected.Rejected);
        AssertVerdict(verdicts, "b weak", Expected.Both(Unrejected.Passed));
        AssertVerdict(verdicts, "y throws", Expected.Both(Unrejected.NotByAssertion));
        AssertVerdict(verdicts, "z answer", Expected.Rejected);
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Only_the_deadly_property_loses_its_answer(string id)
    {
        var (members, expected) = Rows[id];
        using var app = Build((id, members));
        var output = app.Output();

        var verdicts = app.Judge();

        AssertVerdict(verdicts, id, expected);
        AssertNeighbours(verdicts);
        Assert.HasCount(Neighbours.Length + 1, verdicts, Shown(verdicts));
        app.AssertNothingLeft();
        Assert.AreEqual(output, app.Output(), "The build output changed.");
    }

    /// <summary>죽는 것이 여럿이어도 저마다의 까닭이 남는다. 앞의 것이 죽어 뒤의 것이 돌지 않았다고 뒤의 것까지 죽은 것으로 세지 않는다. 두 번 돌려도 같다.</summary>
    [TestMethod]
    public void Many_deadly_properties_keep_their_own_reasons()
    {
        string[] some = ["endless loop", "endless recursion under a catch", "exit with success", "exit only for minus one", "endless only for zero", "debug assertion", "endless memory turned into an assertion", "exits in the original"];
        using var app = Build(some.Select(id => (id, Rows[id].Members)));

        var verdicts = app.Judge();

        foreach (var id in some) AssertVerdict(verdicts, id, Rows[id].Expected);
        AssertNeighbours(verdicts);
        app.AssertNothingLeft();
        Assert.AreEqual(Shown(verdicts), Shown(app.Judge()), "The second judgment differs.");
    }

    /// <summary>
    /// property가 끝난 뒤에 그것이 남긴 스레드가 프로세스를 끝낸다. 여럿을 한 프로세스에서 부르면 그때 돌던 이웃이 죽는다. 남긴 property 자신은 결과가 먼저 나올 수도 있어 그 결과는 묻지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("throw new InvalidOperationException(\"late\");")]
    [DataRow("Environment.Exit(0);")]
    public void A_thread_left_behind_does_not_hurt_the_neighbours(string late)
    {
        using var app = Build(("c leaves a thread", Check($"if {Wrong} new System.Threading.Thread(() => {{ System.Threading.Thread.Sleep(20); {late} }}).Start(); {Answer}")));
        var verdicts = app.Judge();
        AssertNeighbours(verdicts);
        Assert.HasCount(Neighbours.Length + 1, verdicts, Shown(verdicts));
        app.AssertNothingLeft();
    }

    /// <summary>앱을 불러오는 것만으로 프로세스가 끝난다. 결과가 하나도 없지만 원래 코드에서는 돌았으므로, 읽지 못한 것이 아니라 거부하지 않은 것이다.</summary>
    [TestMethod]
    [DataRow("Environment.Exit(0);", "Ended")]
    [DataRow("while (true) { }", "Stopped")]
    public void Wrong_code_that_ends_the_module_initializer_proves_nothing(string deadly, string why)
    {
        using var app = new FreshApp(TestFramework.MSTest, CodeOf(Neighbours) + $"\nstatic class Begin {{ [ModuleInitializer] internal static void Run() {{ if {Wrong} {{ {deadly} }} }} }}");
        var verdicts = app.Judge();
        foreach (var (id, _) in Neighbours) AssertVerdict(verdicts, id, Expected.Both(Enum.Parse<Unrejected>(why)));
        app.AssertNothingLeft();
    }

    /// <summary>모듈 초기화가 던지면 런타임이 그 어셈블리의 모든 부름을 TypeInitializationException으로 끝낸다.</summary>
    [TestMethod]
    public void Wrong_code_that_breaks_the_module_initializer_is_not_a_rejection()
    {
        using var app = new FreshApp(TestFramework.MSTest, CodeOf(Neighbours) + $"\nstatic class Begin {{ [ModuleInitializer] internal static void Run() {{ if {Wrong} Assert.Fail(\"wrong\"); }} }}");
        var verdicts = app.Judge();
        foreach (var (id, _) in Neighbours) AssertVerdict(verdicts, id, Expected.Both(Unrejected.NotByAssertion));
    }

    // ---- 시간의 한도 ----

    /// <summary>한도는 쓴 시간에 대한 상대값이다: 늘 쓴 시간보다 길고, 오래 쓴 것끼리는 같은 배수다. 끝을 정한 상수가 아니다.</summary>
    [TestMethod]
    public void The_limit_grows_with_the_time_the_property_took()
    {
        TimeSpan[] took = [TimeSpan.Zero, TimeSpan.FromMilliseconds(1), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromHours(1)];
        foreach (var (shorter, longer) in took.Zip(took.Skip(1))) Assert.IsLessThanOrEqualTo(FreshRuns.LimitFor(longer), FreshRuns.LimitFor(shorter), $"{shorter} and {longer}");
        foreach (var one in took) Assert.IsGreaterThan(one, FreshRuns.LimitFor(one));
        Assert.AreEqual(FreshRuns.LimitFor(TimeSpan.FromHours(1)) / TimeSpan.FromHours(1), FreshRuns.LimitFor(TimeSpan.FromHours(10)) / TimeSpan.FromHours(10), 0.05);
    }

    /// <summary>
    /// 원래 코드에서 오래 걸린 것은 그만큼 더 기다린다. 틀린 코드에서 빠른 이웃의 한도보다 오래 걸려도 제 한도 안이면 거부다. 잠드는 시간은 구현이 정한 한도에서 셈한다. 정적 초기화에서 잠들므로 사례마다가 아니라 한 번이다.
    /// </summary>
    [TestMethod]
    public void A_slow_property_gets_more_time_than_a_quick_one()
    {
        var wrong = FreshRuns.LimitFor(TimeSpan.FromMilliseconds(200)) * 1.5;
        var original = TimeSpan.FromMilliseconds(200);
        while (FreshRuns.LimitFor(original) < wrong * 2) original *= 2;
        Assert.IsLessThan(FreshApp.JudgeLimit, original * 2 + wrong * 6, "Precondition: the limits are small enough to try.");
        var slow = string.Create(CultureInfo.InvariantCulture,
            $"static readonly int kept = Compute(); static int Compute() {{ var made = Numbers.Twice(21); System.Threading.Thread.Sleep(made == 42 ? {(int)original.TotalMilliseconds} : {(int)wrong.TotalMilliseconds}); return made; }} ") + Check("Assert.AreEqual(42 + x, kept + x);");
        using var app = new FreshApp(TestFramework.MSTest, CodeOf([.. Neighbours, ("c slow", slow), ("d endless", Rows["endless loop"].Members)])) { Took = original + TimeSpan.FromSeconds(5) };

        var verdicts = app.Judge();

        AssertVerdict(verdicts, "c slow", Expected.Rejected);
        AssertVerdict(verdicts, "d endless", Expected.Both(Unrejected.Stopped));
        AssertNeighbours(verdicts);
    }

    /// <summary>
    /// 둘이 느린 정적 생성자 하나를 함께 쓰고, 앞의 것은 틀린 코드에서 죽는다. 원래 코드에서는 앞의 것이 그 시간을 치렀어도, 뒤의 것은 새 프로세스에서 스스로 치러야 한다. 그것을 빼고 견주면 맞는 property가 끊긴다.
    /// </summary>
    [TestMethod]
    [DataRow("while (true) { }", "Stopped")]
    [DataRow("Environment.Exit(0);", "Ended")]
    public void A_slow_static_constructor_paid_by_a_neighbour_does_not_cut_a_property(string deadly, string why)
    {
        // 거의 시간을 쓰지 않은 property의 한도보다 길다.
        var takes = FreshRuns.LimitFor(TimeSpan.FromMilliseconds(200)) * 1.5;
        Assert.IsLessThan(FreshApp.JudgeLimit, takes * 10, "Precondition: the limit is small enough to try.");
        const string Uses = "Assert.AreEqual(42 + x, Slow.Kept + x);";
        using var app = new FreshApp(TestFramework.MSTest, CodeOf([.. Neighbours, ("c deadly", Check($"_ = Slow.Kept; if {Wrong} {{ {deadly} }} {Answer}")), ("d uses it", Check(Uses)), ("e uses it too", Check(Uses))])
            + string.Create(CultureInfo.InvariantCulture, $"\npublic static class Slow {{ public static readonly int Kept = Compute(); static int Compute() {{ System.Threading.Thread.Sleep({(int)takes.TotalMilliseconds}); return Numbers.Twice(21); }} }}")) { Took = takes + TimeSpan.FromSeconds(5) };

        var verdicts = app.Judge();

        AssertVerdict(verdicts, "c deadly", Expected.Both(Enum.Parse<Unrejected>(why)));
        AssertVerdict(verdicts, "d uses it", Expected.Rejected);
        AssertVerdict(verdicts, "e uses it too", Expected.Rejected);
        AssertNeighbours(verdicts);
    }

    // ---- 메모리의 한도 ----

    /// <summary>원래 코드에서도 300MB를 쓰는 맞는 property. 작은 상수를 한도로 두면 떨어진다.</summary>
    [TestMethod]
    public void A_property_that_needs_much_memory_still_rejects()
    {
        using var app = Build(("c large", "MARK public void P() => Prop.Check(d => { var all = Enumerable.Range(0, 300).Select(_ => { var one = new byte[1 << 20]; Array.Fill(one, (byte)1); return one; }).ToArray(); Assert.AreEqual(300 + 14, all.Count(one => one[7] == 1) + Numbers.Twice(7)); }, new PropertyOptions { Examples = 1 });"));
        var verdicts = app.Judge();
        AssertVerdict(verdicts, "c large", Expected.Rejected);
        AssertNeighbours(verdicts);
    }

    /// <summary>
    /// 사용자가 앱의 설정이나 환경 변수로 정한 한도(512MB)는 그대로다: 더 늘리지도 줄이지도 않는다. 그 한도에 닿아 난 예외도 거부가 아니다.
    /// 환경 변수가 설정 파일을 이기므로, 우리의 한도를 환경 변수로만 주면 사용자가 설정에 둔 것을 덮는다(.NET 11에서 확인).
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void The_memory_limit_of_the_user_stays(bool isInSettings)
    {
        const long Limit = 512L << 20;
        using var app = new FreshApp(TestFramework.MSTest, CodeOf([
            ("sees the limit", Check(string.Create(CultureInfo.InvariantCulture, $"Assert.AreEqual({Limit}L, Convert.ToInt64(GC.GetConfigurationVariables()[\"GCHeapHardLimit\"], CultureInfo.InvariantCulture)); {Answer}"))),
            ("turns the limit into an assertion", Rows["endless memory turned into an assertion"].Members), ("z answer", Check(Answer))]),
            settings: isInSettings ? string.Create(CultureInfo.InvariantCulture, $"\"System.GC.HeapHardLimit\": {Limit}") : "");
        IReadOnlyList<FreshVerdict> verdicts = [];
        Harness.WithVariable("DOTNET_GCHeapHardLimit", isInSettings ? null : Limit.ToString("X", CultureInfo.InvariantCulture), () => verdicts = app.Judge());

        AssertVerdict(verdicts, "sees the limit", Expected.Rejected);
        AssertVerdict(verdicts, "turns the limit into an assertion", Expected.Both(Unrejected.OutOfMemory));
        AssertVerdict(verdicts, "z answer", Expected.Rejected);
    }
}
