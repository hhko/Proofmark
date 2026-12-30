using System.Globalization;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #268: stub에서 난 단언 실패는 제품의 본문 때문일 때만 거부로 센다. 다른 것은 그대로 두고 본문만 되돌리면 통과하고, 다시 stub 본문으로 바꾸면 또 실패해야 한다.
/// 본문 때문이어도, 무엇을 보고 실패했는지에 따라 가른다.
/// <list type="bullet">
/// <item>답이 있는 메서드를 부른 property는 답이 틀렸거나 일을 하지 않은 것을 보고 실패해야 거부다. 걸린 시간만 보고 답을 버리면 증명되지 않고, 까닭은 다른 까닭과 구별된다.</item>
/// <item>답이 없는 메서드(void, Task)는 일을 하지 않은 것을 보고 실패하면 거부다. 상태를 보든 시간을 보든 같다.</item>
/// <item>먼저 온 몇 개가 실패하는 것은 답이 있든 없든 거부가 아니다. 본문이 아니라 온 순서 때문이다.</item>
/// </list>
/// 되풀이하는 횟수와 우연의 확률은 여기서 정하지 않고 보이는 동작만 본다. 다시 돌린 수에는 위쪽 한계가 있다: property마다 stub 하나에 구현에서 돈 사례 수만큼이다.
/// 앱은 둘이고 각각 <c>proofmark test</c>를 한 번만 돌린 결과를 나눠 본다. 증명되면 안 되는 것(<see cref="Weak"/>)과 증명을 잃으면 안 되는 것(<see cref="Right"/>)이다.
/// 까닭의 정확한 문장이나 이름은 고정하지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubCauseTests
{
    /// <summary>정적 필드가 처음 쓰일 때 정해지는 값의 종류마다 두는 property의 수. 우연을 명령 하나로 많이 잰다.</summary>
    const int Copies = 40;

    /// <summary>드물게 실패하는 property의 수. 하나가 증명될 확률이 작아 더 많이 둔다.</summary>
    const int RareCopies = 120;

    /// <summary>property 하나가 구현에서 도는 사례의 수(기본값).</summary>
    const int Examples = 100;

    /// <summary>처음부터 절반이 실패하는 보통의 property의 수. 구현의 사례 100개를 모두 통과할 확률은 2^-100이라 많이 둘 까닭이 없다.</summary>
    const int OrdinaryHalves = 3;

    /// <summary>먼저 온 몇 개까지 실패하는가의 가장 큰 값. 1부터 이것까지 하나씩 둔다. stub에서 다시 돌리는 수를 모르므로 넓게 둔다.</summary>
    const int MostFirst = 16;

    /// <summary>
    /// 시간을 보는 property에서 구현이 쉬는 시간과, 그보다 짧으면 실패하는 기준(밀리초). stub은 바로 돌아온다. 구현은 기준의 두 배를 쉬므로 늘 통과한다. stub은 기계가 바빠 한 번의 호출이
    /// 기준보다 오래 멈추면 통과할 수 있다. 값은 가설이다.
    /// </summary>
    const int WorkTime = 300;
    const int TooFast = 150;

    const string StartClock = "var clock = System.Diagnostics.Stopwatch.StartNew(); ";

    static readonly string LooksAtClock = $"""Assert.IsGreaterThan({TooFast}L, clock.ElapsedMilliseconds, "too fast");""";

    /// <summary>답이 있는 메서드를 부르고 시간만 보는 약한 property.</summary>
    static readonly (string Name, string Body)[] TimedBodies =
    [
        ("TimedAnswer", $"{StartClock}_ = Calc.Work(1, {WorkTime}); {LooksAtClock}"),
        ("TimedRetry", $"{StartClock}_ = Calc.Retry(d.Draw(Gen.Int(1, 100)), {WorkTime}); {LooksAtClock}"),
        // 목록에 넣기도 하는 메서드. 목록은 보지 않는다.
        ("TimedAdd", $"{StartClock}_ = new Shelf([]).TryAddLate(1, {WorkTime}); {LooksAtClock}"),
        ("TimedAddAsync", $"{StartClock}_ = await new Shelf([]).TryAddLateAsync(1, {WorkTime}); {LooksAtClock}"),
        // 오래 걸리지 않았는지만 본다. 틀린 코드는 더 빠르다.
        ("TimedMost", $"{StartClock}_ = new Shelf([]).TryAddLate(1, {WorkTime}); Assert.IsLessThan(60_000L, clock.ElapsedMilliseconds, \"too slow\");"),
    ];

    /// <summary>제품을 부르는 모양: 답이 있는 메서드(답은 버린다)와 답이 없는 메서드.</summary>
    static readonly (string Name, Func<int, string> Call)[] Slow = [("Answer", static ms => $"_ = Calc.Work(1, {ms});"), ("Void", static ms => $"Calc.Rest({ms});")];

    /// <summary>
    /// 제품 메서드 둘을 부르는 약한 property. 하나의 틀린 답에는 단언에 닿기 전에 예외로 끝나고(Finds), 다른 하나의 답은 제 파일에 적기만 한다(Notes). 어느 것을 먼저 부르는지만 다르다.
    /// </summary>
    static readonly (string Name, string Body)[] ThrowingBodies =
    [
        ("FindsThenNotes", InFolderOfItsOwn(Finds, Notes, "Assert.IsGreaterThan(0, found);")),
        ("NotesThenFinds", InFolderOfItsOwn(Notes, Finds, "Assert.IsGreaterThan(0, found);")),
    ];

    const string Finds = "var sum = Calc.Add(a, 1); var found = Enumerable.Range(2, 100).Single(n => n == sum);";
    const string Notes = """File.WriteAllText(Path.Combine(folder.FullName, "note.txt"), $"{Calc.Work(a, 0)}");""";

    /// <summary>둘을 다 부르고 아무 답도 보지 않는 이웃.</summary>
    static readonly string NotesBoth = InFolderOfItsOwn("_ = Calc.Add(a, 1);", Notes);

    static string InFolderOfItsOwn(params string[] lines) => $$"""
        var a = d.Draw(Gen.Int(1, 100));
        var folder = Directory.CreateTempSubdirectory("proofmark-cause-");
        try
        {
            {{string.Join("\n    ", lines)}}
        }
        finally
        {
            folder.Delete(true);
        }
        """;

    static readonly string[] Kinds = ["Random", "Clock", "Guid"];

    /// <summary>
    /// 번갈아 실패하는 모양: 주기(같은 결과가 잇따르는 횟수)와 시작하는 자리. 되풀이의 순서를 고정하면(stub, 본문, stub, 본문이나 stub, 본문, 본문, stub) 이 가운데 하나가 늘 그 순서와 맞는다.
    /// </summary>
    static readonly (int Period, int Phase)[] Turns = [.. from period in (int[])[1, 2, 3] from phase in Enumerable.Range(0, 2 * period) select (period, phase)];

    const string WeakPlain = "Cause.Tests.Plain";

    /// <summary>
    /// 구현 실행이 끝난 뒤 언제부터 실패하는가. stub 호스트는 정적 상태를 여러 번 새로 만들고(Q546), 앱은 그때마다 새로 시작한 것으로 안다(<see cref="MakeWeak"/>). After는 구현 실행 뒤의 모든 상태이고,
    /// Late는 그 가운데 처음 것을 뺀 나머지다. 같은 상태에서는 틀린 코드든 원래 코드든 결과가 같다. 앞 상태의 원래 코드(통과)와 뒤 상태의 틀린 코드(실패)를 견주면 Late에 속는다.
    /// </summary>
    static readonly string[] Gates = ["After", "Late"];

    /// <summary>States는 앱이 정적 상태를 새로 만든 횟수다. 구현 실행의 것이 처음이다.</summary>
    sealed record WeakRun(CliRun Run, int States);

    static readonly Lazy<WeakRun> Weak = new(MakeWeak, LazyThreadSafetyMode.ExecutionAndPublication);
    /// <summary>
    /// Calls는 (자리, property, 본문을 부른 횟수)다. 앱은 정적 상태마다 따로 세어 끝날 때 알리므로, 한 호스트가 상태를 다시 만들면 같은 property가 여러 번 나온다. Started와 Ended는 세기 시작했다고,
    /// 다 세었다고 알린 수다.
    /// </summary>
    sealed record RightRun(CliRun Run, List<(string Place, string Property, int Count)> Calls, int Started, int Ended);

    static readonly Lazy<RightRun> Right = new(MakeRight, LazyThreadSafetyMode.ExecutionAndPublication);

    static CliRun RunApp(string root, string source, string items = "")
    {
        Common(root);
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;

                /// 시간이 드는 일. 답이 있는 것과 없는 것.
                public static int Work(int a, int milliseconds)
                {
                    Thread.Sleep(milliseconds);
                    return a;
                }

                public static void Rest(int milliseconds) => Thread.Sleep(milliseconds);

                public static async Task Pause(int milliseconds) => await Task.Delay(milliseconds);

                /// 쉬어 가며 세 번 해 보고 답을 준다. 답과 쉬는 시간이 모두 약속이다.
                public static int Retry(int a, int milliseconds)
                {
                    for (var i = 0; i < 3; i++) Thread.Sleep(milliseconds / 3);
                    return a;
                }

                public static int Last;

                public static void Keep(int a) => Last = a;

                public static void Empty(List<int> list) => list.Clear();

                public static void Sort(int[] items) => Array.Sort(items);
            }

            /// 답도 주고 일도 한다. 목록에 넣고, 넣었다는 답이나 저를 돌려준다.
            public sealed class Shelf(List<int> items)
            {
                public bool TryAdd(int a)
                {
                    items.Add(a);
                    return true;
                }

                public Shelf Add(int a)
                {
                    items.Add(a);
                    return this;
                }

                public bool TryAddLate(int a, int milliseconds)
                {
                    Thread.Sleep(milliseconds);
                    return TryAdd(a);
                }

                public async Task AddAsync(int a)
                {
                    await Task.Yield();
                    items.Add(a);
                }

                public async Task<bool> TryAddAsync(int a)
                {
                    await Task.Yield();
                    items.Add(a);
                    return true;
                }

                public async ValueTask<int> CountAsync(int a)
                {
                    await Task.Yield();
                    items.Add(a);
                    return items.Count;
                }

                public async Task<bool> TryAddLateAsync(int a, int milliseconds)
                {
                    await Task.Delay(milliseconds);
                    items.Add(a);
                    return true;
                }

                /// 파일에 적고, 적은 글자의 수를 돌려준다.
                public static int Save(string path, int a)
                {
                    var text = $"{a}";
                    File.WriteAllText(path, text);
                    return text.Length;
                }

                /// 받은 배열을 채우고, 채운 수를 돌려준다.
                public static int Fill(int[] cells, int a)
                {
                    Array.Fill(cells, a);
                    return cells.Length;
                }

                public static bool TryRead(string text, out int value) => int.TryParse(text, out value);
            }

            public sealed class Door(Action closed) : IDisposable
            {
                public void Dispose() => closed();
            }

            /// 여는 것까지 틀리면 쓸 수 없다.
            public sealed class Till
            {
                int held;

                public static Till Open() => new();

                public int Put(int a) => held += a;
            }

            public sealed class Bell
            {
                public event Action<int>? Rang;

                public void Ring(int times) => Rang?.Invoke(times);
            }
            """);
        Write(root, "tests/Cause.Tests/Cause.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""" + items));
        Write(root, "tests/Cause.Tests/CauseProperties.cs", source);
        return RunCli("test", "--", "--project", Path.Combine(root, "tests", "Cause.Tests"));
    }

    /// <summary>property 하나. 본문이 await로 기다리면 비동기 property다.</summary>
    static string Property(string name, string body, int examples = Examples)
    {
        var (method, check) = body.Contains("await ", StringComparison.Ordinal) ? ("async Task", "await Prop.CheckAsync(async (d, token)") : ("void", "Prop.Check(d");
        return $$"""
            [TestMethod, Proposition(Id = "Cause.Tests.{{name}}")]
            public {{method}} {{name}}() => {{check}} =>
            {
                {{body}}
            }, new PropertyOptions { Examples = {{examples}} });

        """;
    }

    /// <summary>
    /// 약한 property만 있는 앱. 제품을 부르더라도 답을 보지 않으므로, 어떤 실패도 제품의 본문 때문이 아니다.
    /// AtStart.After와 AtStart.Late(<see cref="Gates"/>)는 바깥이 정한다. 마감이 지난 시계처럼, 구현에서는 늘 통과하고 stub 호스트에서는 틀린 코드와 상관없이 실패하게 한다.
    /// 정적 상태마다 제가 새로 만든 파일을 바깥이 지웠는지로 안다. 앞 실행이 끝난 뒤에 생긴 파일을 보게 하면 명령이 그 파일을 감추고 다시 돌려 늘 false가 된다.
    /// </summary>
    static WeakRun MakeWeak()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            var trace = Directory.CreateDirectory(Path.Combine(root.FullName, "trace")).FullName;
            var states = 0;
            using var notes = new StubNotes(trace, (name, _) =>
            {
                states++;
                // 처음 알린 것이 구현 실행이다.
                if (states > 1) File.Delete(Path.Combine(trace, name + ".After"));
                if (states > 2) File.Delete(Path.Combine(trace, name + ".Late"));
            });

            var fixedAtStart = string.Concat(Kinds.SelectMany(kind => Enumerable.Range(0, Copies).Select(i =>
                Property($"{kind}{i}", $"""_ = Calc.Add(d.Draw(Gen.Int(1, 100)), 1); Assert.IsTrue(AtStart.{kind}[{i}], "a value fixed when the process starts");"""))));
            var half = string.Concat(Gates.SelectMany(gate => Enumerable.Range(0, Copies).Select(i =>
                Property($"{gate}Half{i}", $"""_ = Calc.Add(1, 1); Assert.IsFalse(AtStart.{gate} && Random.Shared.Next(2) == 0, "half of the calls");"""))))
                + string.Concat(Enumerable.Range(0, OrdinaryHalves).Select(i =>
                    Property($"Half{i}", """_ = Calc.Add(1, 1); Assert.AreEqual(0, Random.Shared.Next(2), "half of the calls");""")));
            var rare = string.Concat(Enumerable.Range(0, RareCopies).Select(i =>
                Property($"RareValue{i}", $"""_ = Calc.Add(1, 1); var a = d.Draw(Gen.Int(0, 1_000_000_000)); Assert.AreNotEqual(0, ("{i} " + a).GetHashCode() % 100, "a hash that differs in each process");""")))
                + string.Concat(Enumerable.Range(0, Copies).Select(i =>
                    Property($"RareCall{i}", """_ = Calc.Add(1, 1); Assert.AreNotEqual(0, Random.Shared.Next(100), "one call in a hundred");""")));
            var turns = string.Concat(Gates.SelectMany((gate, g) => Turns.Select((t, i) =>
                Property(gate + TurnName(t), $"""_ = Calc.Add(1, 1); Assert.IsFalse(AtStart.{gate} && (AtStart.Calls[{g * Turns.Length + i}]++ + {t.Phase}) / {t.Period} % 2 == 0, "in turns");"""))));
            var timed = string.Concat(TimedBodies.Select(t => Property(t.Name, t.Body, examples: 5)));
            var throwing = string.Concat(ThrowingBodies.Select(t => Property(t.Name, t.Body, examples: 5))) + Property("NotesBoth", NotesBoth, examples: 5);
            var firstComers = string.Concat(FirstComers().Select((f, i) =>
                Property(f.Name, $$"""
                    if (AtStart.{{f.Gate}}) Thread.Sleep(20);
                    {{f.Slow.Call(5)}}
                    Assert.IsFalse(AtStart.{{f.Gate}} && Interlocked.Increment(ref AtStart.Arrived[{{i}}]) <= {{f.Most}}, "too early");
                    """, examples: 5)));
            var constant = string.Concat(Gates.SelectMany(gate => (string[])
            [
                Property(gate + "Failure", $"""_ = Calc.Add(d.Draw(Gen.Int(1, 100)), 1); Assert.IsFalse(AtStart.{gate}, "too late");"""),
                Property(gate + "WithoutProduct", $"""_ = d.Draw(Gen.Int(1, 100)); Assert.IsFalse(AtStart.{gate}, "too late");"""),
            ]));

            var run = RunApp(root.FullName, $$"""
                using System.Security.Cryptography;
                using Arith;
                using Microsoft.VisualStudio.TestTools.UnitTesting;
                using Proofmark;

                namespace Cause.Tests;

                {{StubNotes.AppSource}}

                internal static class AtStart
                {
                    static readonly long started = DateTime.UtcNow.Ticks;

                    public static readonly bool[] Random = [.. Enumerable.Range(0, {{Copies}}).Select(_ => System.Random.Shared.Next(2) == 0)];

                    /// 한 시각에서 property마다 관계없는 값 하나를 만든다.
                    public static readonly bool[] Clock = [.. Enumerable.Range(0, {{Copies}}).Select(i => SHA256.HashData(BitConverter.GetBytes(started * 1000 + i))[0] % 2 == 0)];

                    public static readonly bool[] Guid = [.. Enumerable.Range(0, {{Copies}}).Select(_ => System.Guid.NewGuid().ToByteArray()[0] % 2 == 0)];

                    public static readonly int[] Arrived = new int[{{FirstComers().Count()}}];

                    public static readonly int[] Calls = new int[{{Gates.Length * Turns.Length}}];

                    /// 이 정적 상태가 사는 동안 바뀌지 않는다.
                    static readonly string name = Announce();

                    public static readonly bool After = Gone("After");

                    public static readonly bool Late = Gone("Late");

                    static string PathOf(string name, string gate) => System.IO.Path.Combine(@"{{trace}}", name + "." + gate);

                    static bool Gone(string gate) => !System.IO.File.Exists(PathOf(name, gate));

                    static string Announce()
                    {
                        var name = System.Guid.NewGuid().ToString("N");
                        foreach (var gate in (string[])["After", "Late"]) System.IO.File.WriteAllText(PathOf(name, gate), "");
                        StubNote.Leave(@"{{trace}}", name);
                        return name;
                    }
                }

                [TestClass]
                public sealed class CauseProperties
                {
                {{Property("Plain", """var a = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(a + 1, Calc.Add(a, 1));""")}}
                {{Property("Ignores", "_ = Calc.Add(d.Draw(Gen.Int(1, 100)), 1);")}}
                {{Property("WithoutProduct", "Assert.IsGreaterThan(0, d.Draw(Gen.Int(1, 100)));")}}
                {{constant}}
                {{fixedAtStart}}
                {{half}}
                {{rare}}
                {{turns}}
                {{timed}}
                {{throwing}}
                {{firstComers}}
                }
                """);
            notes.Finish();
            return new(run, states);
        }
        finally
        {
            Delete(root);
        }
    }

    static IEnumerable<(string Name, string Gate, int Most, (string Name, Func<int, string> Call) Slow)> FirstComers() =>
        from gate in Gates from slow in Slow from most in Enumerable.Range(1, MostFirst) select ($"{gate}First{most}{slow.Name}", gate, most, slow);

    static string TurnName((int Period, int Phase) turn) => $"Turn{turn.Period}From{turn.Phase}";

    /// <summary>앱이 정말 재려는 것을 쟀는가: stub이 돌았고, 맞는 property는 증명됐고, 늦게 만든 상태가 있었다.</summary>
    static CliRun WeakResult()
    {
        var (run, states) = Weak.Value;
        var output = run.Stdout + run.Stderr;
        Assert.AreEqual(3 + Kinds.Length * Copies + Gates.Length * (Copies + Turns.Length + 2) + OrdinaryHalves + RareCopies + Copies + TimedBodies.Length + ThrowingBodies.Length + 1 + FirstComers().Count(), run.Ids.Count(), "Precondition: every property ran.\n" + output);
        Assert.AreEqual(Proven, run.Verdict(WeakPlain), "Precondition: the stubs ran.\n" + output);
        Assert.IsGreaterThan(2, states, "Precondition: the app started more than once after the run on your own code.\n" + output);
        return run;
    }

    static void AssertNoneProven(CliRun run, IEnumerable<string> names)
    {
        string[] proven = [.. names.Select(name => "Cause.Tests." + name).Where(id => run.Verdict(id) == Proven)];
        Assert.IsEmpty(proven, "Proven, but none of these looks at an answer of the product: " + string.Join(", ", proven) + "\n" + run.Stderr);
    }

    /// <summary>
    /// 정적 필드가 처음 쓰일 때 정해지는 난수, 시계, GUID에 기대어 절반의 확률로 실패하는 property. 구현 실행에서도 절반은 실패한다(그것은 증명 아님이 아니라 실패다).
    /// 다른 상태의 결과와 한 번씩만 견주면 하나가 증명될 확률은 구현 1/2, 견주는 실행 1/2, stub 둘에서 실패 1/4로 1/16이다. 120개 가운데 하나라도 증명될 확률은 1 - (15/16)^120, 약 99.96%다.
    /// 같은 상태에서는 값이 같으므로 본문을 되돌려도 실패한다. 같은 상태의 것끼리만 견주면 우연히 증명될 확률은 0이다.
    /// </summary>
    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_depends_on_a_value_fixed_at_start_is_never_proven()
    {
        var run = WeakResult();
        string[] names = [.. Kinds.SelectMany(kind => Enumerable.Range(0, Copies).Select(i => kind + i))];

        // 120개가 모두 구현에서 실패하거나 모두 통과할 확률은 2^-119다. 값이 정말 갈렸는지 본다.
        var judged = names.Count(name => run.Verdict("Cause.Tests." + name) is Proven or NotProven);
        Assert.IsTrue(judged > 0 && judged < names.Length, $"Precondition: the values differ ({judged} passed on the implementation).\n{run.Stdout}");
        AssertNoneProven(run, names);
    }

    /// <summary>
    /// 구현에서는 통과하고, stub 호스트에서는 부를 때마다 절반이 실패하는 property. 구현에서 100번 통과한 것이 증거가 되지 않게 일부러 만든, 가장 나쁜 모양이다.
    /// 첫 실패는 거의 반드시 나오고, 한 번 더 해 보는 것만으로는 절반이 다시 실패한다.
    /// #268 전의 코드: Late 모양 하나가 증명될 확률은 1/4이고, 40개 가운데 하나라도 증명될 확률은 1 - (3/4)^40, 약 99.999%다.
    /// 고친 뒤: stub 하나를 거부로 세려면 다시 돌린 n번의 결과가 모두 맞아야 하고 stub마다 사례 하나만 확인한다면, 40개 가운데 하나라도 우연히 증명될 확률은 약 40 × 2^-2n이다.
    /// n이 4면 약 15%, 5면 약 4%, 6이면 약 1%, 8이면 약 1,600분의 1, 10이면 약 2만 6천분의 1, 12면 약 42만분의 1, 20이면 약 275억분의 1이다. 사례를 여럿 확인하면 더 크다.
    /// After 40개는 두 stub 호스트에서 모두 그렇고, Late 40개는 처음 만든 상태에서만 늘 통과한다.
    /// 횟수가 정해질 때까지 떼어 둔다. 정해지면 위의 확률을 보고 개수를 고르고 켠다.
    /// </summary>
    [TestMethod]
    [Ignore("The number of repeated runs is not decided yet (#268). With few of them this test can fail by chance.")]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_fails_half_of_its_calls_only_after_your_own_code_ran_is_never_proven() =>
        AssertNoneProven(WeakResult(), Gates.SelectMany(gate => Enumerable.Range(0, Copies).Select(i => gate + "Half" + i)));

    /// <summary>처음부터 부를 때마다 절반이 실패하는 보통의 property는 구현 실행에서 떨어진다. 증명됨도 증명 아님도 아니고, 명령은 1로 끝난다.</summary>
    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_fails_half_of_its_calls_from_the_start_fails_on_your_own_code()
    {
        var run = WeakResult();

        foreach (var id in Enumerable.Range(0, OrdinaryHalves).Select(i => "Cause.Tests.Half" + i))
            CollectionAssert.DoesNotContain((string[])[Proven, NotProven, NotRun], run.Verdict(id), id + "\n" + run.Stdout);
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 구현에서는 통과하고, stub 호스트에서는 부른 횟수에 따라 번갈아 실패하고 통과하는 property. 되풀이의 순서가 고정되어 있으면 어느 모양은 그 순서와 늘 맞아 증명된다.
    /// #268 전의 코드: 첫 실패 바로 뒤에 또 실패하는 모양이 반드시 증명된다(우연이 아니다).
    /// 고친 뒤: 고를 수 있는 순서가 m가지면, 12개 가운데 하나라도 우연히 증명될 확률은 12 / m^2 이하다. 틀린 코드와 본문을
    /// 같은 수로 섞으면 m은 3번씩에 20(약 3%), 4번씩에 70(약 0.2%), 5번씩에 252(약 5천분의 1), 6번씩에 924(약 7만분의 1)다.
    /// </summary>
    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_fails_and_passes_in_turns_is_never_proven() => 
        AssertNoneProven(WeakResult(), Gates.SelectMany(gate => Turns.Select(t => gate + TurnName(t))));

    /// <summary>
    /// 드물게 실패하여 구현에서 사례 100개를 통과하기도 하는 약한 property. 구현에서 많이 통과했다는 것만으로 stub의 실패를 본문 탓으로 돌리지 않는다. After와 Late를 쓰지 않는다.
    /// RareValue는 뽑은 값과 프로세스마다 다른 문자열 해시로 100번에 한 번꼴로 실패하고, 같은 값으로는 다시 실패한다. RareCall은 부를 때마다 1/100로 실패한다.
    /// #268 전의 코드: RareValue 하나가 증명될 확률은 통과 0.366(구현), 0.366(견주는 실행), 실패 0.634(stub마다)를 곱한 약 5.4%이고, 120개 가운데 하나라도 증명될 확률은 약 99.9%다.
    /// RareCall은 지금도 거의 증명되지 않는다(하나에 약 20만분의 1, 40개에 약 5천분의 1).
    /// 고친 뒤: RareValue는 본문을 되돌려도 같은 값으로 실패하므로 0이다. RareCall은 stub에서 두 번 이상 더 실패해야 거부로 센다면 40개를 합쳐 천만분의 1보다 작다.
    /// </summary>
    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_rarely_fails_is_never_proven()
    {
        var run = WeakResult();
        string[] names = [.. Enumerable.Range(0, RareCopies).Select(i => "RareValue" + i), .. Enumerable.Range(0, Copies).Select(i => "RareCall" + i)];

        Assert.IsTrue(names.Any(name => run.Verdict("Cause.Tests." + name) is Proven or NotProven), "Precondition: some passed every case on the implementation.\n" + run.Stdout);
        AssertNoneProven(run, names);
    }

    /// <summary>구현에서 통과한 약한 property이고 증명되지 않는다.</summary>
    static void AssertWeak(IEnumerable<string> names)
    {
        var run = WeakResult();
        string[] all = [.. names];
        foreach (var name in all) CollectionAssert.Contains((string[])[Proven, NotProven], run.Verdict("Cause.Tests." + name), $"Precondition: {name} passes on the implementation.\n{run.Stdout}{run.Stderr}");
        AssertNoneProven(run, all);
    }

    /// <summary>
    /// 답이 있는 메서드를 부르고 답을 버린 채 걸린 시간만 보는 property. stub은 일을 하지 않아 빠르므로, 본문을 되돌리면 통과하고 stub 본문이면 또 실패한다. 그래도 답이 틀린 것을 알아보지
    /// 못한다. TimedRetry는 시간도 약속인 메서드지만 답이 있으므로 같다.
    /// #268 전의 코드: 늘 증명된다. 고친 뒤: 시간이나 바쁜 정도에 기대지 않는다. stub이 늦어 통과해도 증명 아님이다.
    /// </summary>
    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_drops_the_answer_and_looks_at_the_time_is_never_proven() => AssertWeak(TimedBodies.Select(t => t.Name));

    /// <summary>
    /// 그 까닭은 stub에서 통과했다는 말(Ignores)이나 네 코드로도 실패했다는 말(LateFailure)과 다르다. 이름과 문장은 고정하지 않는다.
    /// 기대는 가정: stub에서 한 번의 호출이 <see cref="TooFast"/>밀리초보다 오래 멈추지 않는다. 멈추면 까닭이 "다시 실패하지 않았다"가 되어 이 테스트가 틀리게 실패할 수 있다.
    /// </summary>
    [TestMethod]
    [DataRow("TimedAnswer")]
    [DataRow("TimedRetry")]
    [DataRow("TimedAdd")]
    [DataRow("TimedAddAsync")]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_drops_the_answer_is_told_a_reason_of_its_own(string name)
    {
        var run = WeakResult();
        var id = "Cause.Tests." + name;

        Assert.AreEqual(NotProven, run.Verdict(id), run.Stdout + run.Stderr);
        Assert.AreEqual((0, 2), RejectionTests.Counts(run, id), run.Stdout);
        foreach (var (stub, reason, _) in RejectionTests.Reasons(run, id))
        {
            Assert.IsFalse(string.IsNullOrEmpty(reason), run.Stdout);
            CollectionAssert.DoesNotContain((string[])["passed", "threw", "not-repeated", "implementation-failed", "no-case", "cancelled", "broken-stub", "leftover", "changed", "blocked", "no-result"], reason, $"{id} on {stub}");
        }

        var told = Told(run, id);
        Assert.IsNotEmpty(told, $"Nothing on standard error tells why {id} is not proven.\n{run.Stderr}");
        foreach (var other in (string[])["Ignores", "LateFailure"])
            Assert.IsEmpty(told.Intersect(Told(run, "Cause.Tests." + other), StringComparer.Ordinal), $"{name} is told the same as {other}.");
    }

    /// <summary>
    /// 답도 주고 일도 하는 메서드를 부르고 걸린 시간만 보는 것은, 한 일을 보는 이웃(<see cref="RightBodies"/>의 Added)과 달리 증명되지 않는다. 짧았다고 실패하면 시간 때문이라는 까닭을 듣고(기계가 바빠 stub이 늦으면
    /// 통과했다고 듣는다), 오래 걸리지 않았는지만 보면 더 빠른 틀린 코드에서 통과했다고 듣는다.
    /// </summary>
    [TestMethod]
    [DataRow("TimedAdd", "only-time")]
    [DataRow("TimedAddAsync", "only-time")]
    [DataRow("TimedMost", "passed")]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_sees_only_the_time_of_a_method_that_also_acts_is_told_so(string name, string expected)
    {
        var run = WeakResult();

        AssertWeak([name]);
        string[] reasons = [.. RejectionTests.Reasons(run, "Cause.Tests." + name).Select(r => r.Reason ?? "none")];
        Assert.HasCount(2, reasons, run.Stdout);
        Assert.IsEmpty(reasons.Except([expected, "passed"]).ToArray(), run.Stdout);
    }

    /// <summary>
    /// 본문이 곧장 부르는 제품 메서드가 모두 틀리면 단언에 닿기 전에 예외로 끝나는 property는, 그 가운데 답을 보지 않는 하나만 틀린 데서 통과하더라도 그 예외를 까닭으로 듣는다. 통과했다고 하면 사용자는 답을
    /// 보는 자리를 두고 엉뚱한 곳을 고친다. 둘의 답을 모두 보지 않는 이웃(NotesBoth)은 통과했다는 말을 듣는다.
    /// </summary>
    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_throws_when_every_method_is_wrong_is_told_the_exception()
    {
        var run = WeakResult();

        AssertWeak([.. ThrowingBodies.Select(t => t.Name), "NotesBoth"]);
        foreach (var stub in (string[])[EngineStubs.Default, EngineStubs.Negative])
        {
            foreach (var (name, _) in ThrowingBodies) RejectionTests.AssertThrewThere(run, "Cause.Tests." + name, stub, typeof(InvalidOperationException).FullName!);
            RejectionTests.AssertPassedThere(run, "Cause.Tests.NotesBoth", stub);
        }
    }

    /// <summary>
    /// stub 호스트에서, 제품을 부르고 온 순서가 K번째까지면 실패하는 property(K는 1부터 <see cref="MostFirst"/>까지). 답은 보지 않는다. 부르기 전에 잠깐 기다리므로, 여럿을 함께
    /// 돌리면 모두 시작한 뒤에 부른다. stub의 본문이 더 빨라 먼저 오므로, 다시 돌린 것을 함께 돌리면 stub만 실패하고 되돌린 본문은 통과한 것처럼 보인다. stub을 먼저, 되돌린 본문을 나중에
    /// 차례로 돌려도 그렇다.
    /// #268 전의 코드: 사례를 다시 한 번만 돌리므로, 두 번 이상 실패하는 K의 Late 모양은 늘 증명된다(우연이 아니다).
    /// 고친 뒤: 차례로 돌리고 순서를 m가지에서 무작위로 고르면, stub 하나에 맞는 순서는 하나이고 그에 맞는 K도 하나다. 두 stub이 모두 맞을 확률은 모양마다 1 / m^2 이하이고, 답이 있는 것과
    /// 없는 것을 합쳐 약 2 / m^2 이하다. 함께 돌리면 속도 때문에 우연이 아니라 늘 맞을 수 있으므로, 그때의 실패는 정말 틀린 것이다. 기계가 바쁘면 온 순서가 섞여 덜 속을 뿐 테스트가 틀리게 실패하지는 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_fails_for_the_first_comers_is_never_proven() => AssertWeak(FirstComers().Select(f => f.Name));

    /// <summary>
    /// 본문을 되돌려도 늘 실패하는 property는 stub을 하나도 거부하지 않은 것이고, 까닭을 알린다. 단언 전에 던졌다거나 다시 실패하지 않았다고 하지 않는다. 우연에 기대지 않는다.
    /// WithoutProduct는 제품을 한 번도 부르지 않는다(#245). Late는 처음 만든 상태에서 정말 통과하므로, 그 상태가 든 stub의 까닭은 "passed"여도 된다.
    /// 초안 밖 가정(테스트 에이전트): 까닭의 이름과 문장은 고정하지 않고, 이미 다른 뜻으로 쓰는 이름이 아닌지만 본다.
    /// </summary>
    [TestMethod]
    [DataRow("After", "Failure")]
    [DataRow("After", "WithoutProduct")]
    [DataRow("Late", "Failure")]
    [DataRow("Late", "WithoutProduct")]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Failure_that_stays_with_your_own_code_is_not_a_rejection_and_says_why(string gate, string shape)
    {
        var run = WeakResult();
        var id = "Cause.Tests." + gate + shape;

        Assert.AreEqual(NotProven, run.Verdict(id), run.Stdout + run.Stderr);
        Assert.AreEqual((0, 2), RejectionTests.Counts(run, id), run.Stdout);
        var reasons = RejectionTests.Reasons(run, id);
        CollectionAssert.AreEquivalent(new[] { EngineStubs.Default, EngineStubs.Negative }, reasons.Select(r => r.Stub).ToArray(), run.Stdout);
        var failed = reasons.Where(r => r.Reason != "passed").ToList();
        Assert.IsGreaterThanOrEqualTo(gate == "After" ? 2 : 1, failed.Count, $"{id} failed there, but the report says that it passed.\n{run.Stdout}");
        foreach (var (stub, reason, _) in failed)
        {
            Assert.IsFalse(string.IsNullOrEmpty(reason), run.Stdout);
            CollectionAssert.DoesNotContain((string[])["threw", "not-repeated", "no-case", "cancelled", "broken-stub", "leftover", "changed", "blocked", "no-result"], reason, $"{id} on {stub}");
        }

        Assert.IsNotEmpty(Told(run, id), $"Nothing on standard error tells why {id} is not proven.\n{run.Stderr}");
    }

    /// <summary>
    /// 제품을 부르지 않은 property는 부른 property와 다른 말을 듣는다(#245): 단언이 약하다거나 네 코드로도 실패했다는 말이 아니라, 제품을 부르지 않았다는 말이다. 까닭의 이름이나 문장
    /// 가운데 하나가 다르면 된다. 짝의 둘은 제품을 부르는가만 다르다. 첫 짝은 stub에서 통과하고, 둘째 짝은 stub에서 실패한다. After 짝은 보지 않는다: 원래 코드에서도 늘 실패하므로
    /// 도구가 틀린 코드까지 가지 않을 수 있다.
    /// </summary>
    [TestMethod]
    [DataRow("Ignores", "WithoutProduct", DisplayName = "passes on the stubs")]
    [DataRow("LateFailure", "LateWithoutProduct", DisplayName = "fails on the stubs")]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_never_calls_the_product_is_told_so(string calling, string notCalling)
    {
        var run = WeakResult();
        string[][] told = [.. ((string[])[calling, notCalling]).Select(name =>
        {
            var id = "Cause.Tests." + name;
            Assert.AreEqual(NotProven, run.Verdict(id), id + "\n" + run.Stdout + run.Stderr);
            string[] all = [.. RejectionTests.Reasons(run, id).Select(r => r.ToString()), .. Told(run, id)];
            Assert.IsNotEmpty(all, $"Nothing tells why {id} is not proven.\n{run.Stdout}{run.Stderr}");
            return all;
        })];

        Assert.IsFalse(told[0].SequenceEqual(told[1]), $"{notCalling} never calls the product, but it is told the same as {calling}:\n{string.Join("\n", told[1])}");
    }

    /// <summary>표준 오류에서 그 property를 말하는 줄. 두 property의 말을 견줄 수 있게 ID를 지운다.</summary>
    static string[] Told(CliRun run, string id) =>
        [.. run.Stderr.Split('\n').Where(l => l.Contains(id + " ", StringComparison.Ordinal)).Select(l => l.Replace(id, "", StringComparison.Ordinal).Trim())];

    // ---- 증명을 잃으면 안 되는 것 ----

    /// <summary>
    /// 맞는 property만 있는 앱. 메서드를 4개까지 함께 돌린다. Held, Later, Prepared, Cached는 stub의 답을 property보다 먼저, 또는 첫 사례에서 받아 두므로 한 프로세스에서 본문만
    /// 되돌리면 여전히 실패한다. 그래도 그 값은 제품의 본문이 정한 것이다.
    /// Waits와 Waited는 첫 사례에서 서로가 시작할 때까지 기다린다. 하나씩 따로 돌리면 단언이 아닌 예외로 끝나 증명을 잃는다. 같은 앱에 첫 틀린 코드로는 단언에 닿지 못하는 이웃(Opened, Disposed)이 있어, 도구가
    /// 다른 틀린 코드를 더 만들어 돌려도 같다.
    /// </summary>
    static RightRun MakeRight()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            var trace = Directory.CreateDirectory(Path.Combine(root.FullName, "trace")).FullName;
            List<(string Name, string Content)> told = [];
            using var notes = new StubNotes(trace, (name, content) => told.Add((name, content)));
            var run = RunApp(root.FullName, $$"""
                using System.Collections.Concurrent;
                using Arith;
                using Microsoft.VisualStudio.TestTools.UnitTesting;
                using Proofmark;

                [assembly: Parallelize(Workers = 4, Scope = ExecutionScope.MethodLevel)]

                namespace Cause.Tests;

                {{StubNotes.AppSource}}

                /// 본문을 부른 횟수를 세어 프로세스가 끝날 때 쪽지 하나로 알린다. 제품을 부르지 않는다: 부르고 답을 버리면, 그것을 쓰는 property가 답을 보지 않는 것이 된다.
                internal static class Calls
                {
                    static readonly ConcurrentDictionary<string, int> counts = Start();

                    static ConcurrentDictionary<string, int> Start()
                    {
                        ConcurrentDictionary<string, int> mine = new();
                        var name = (AppContext.BaseDirectory.Contains("-proofmark-stub-", StringComparison.Ordinal) ? "copy_" : "build_") + Guid.NewGuid().ToString("N");
                        StubNote.Leave(@"{{trace}}", "start_" + name);
                        AppDomain.CurrentDomain.ProcessExit += (_, _) => StubNote.Leave(@"{{trace}}", "end_" + name, string.Join(' ', mine.Select(c => c.Key + "=" + c.Value)));
                        return mine;
                    }

                    public static void Count(string property) => counts.AddOrUpdate(property, 1, static (_, n) => n + 1);
                }

                internal static class Kept
                {
                    public static readonly int Two = Calc.Add(1, 1);
                    public static readonly Lazy<int> Later = new(() => Calc.Add(1, 1));
                    public static readonly ConcurrentDictionary<int, int> Cache = new();
                }

                /// 먼저 시작해 둔 스레드 하나가 제품을 대신 부른다. 부른 쪽의 ExecutionContext를 받지 않는다.
                internal static class Worker
                {
                    static readonly BlockingCollection<(int A, TaskCompletionSource<int> Answer)> asked = Start();

                    static BlockingCollection<(int A, TaskCompletionSource<int> Answer)> Start()
                    {
                        BlockingCollection<(int A, TaskCompletionSource<int> Answer)> queue = [];
                        new Thread(() =>
                        {
                            foreach (var (a, answer) in queue.GetConsumingEnumerable()) answer.SetResult(Calc.Add(a, 1));
                        }) { IsBackground = true }.UnsafeStart();
                        return queue;
                    }

                    public static int Ask(int a)
                    {
                        TaskCompletionSource<int> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
                        asked.Add((a, answer));
                        return answer.Task.GetAwaiter().GetResult();
                    }
                }

                [TestClass]
                public sealed class CauseProperties
                {
                    static readonly ManualResetEventSlim first = new();
                    static readonly ManualResetEventSlim second = new();
                    static int prepared;

                    [ClassInitialize]
                    public static void Prepare(TestContext context) => prepared = Calc.Add(1, 1);

                    static void Meet(ManualResetEventSlim mine, ManualResetEventSlim other)
                    {
                        mine.Set();
                        if (!other.Wait(TimeSpan.FromSeconds(60))) throw new TimeoutException("The other property did not start.");
                    }

                {{string.Concat(RightBodies.Select(p => Property(p.Name, p.Body, p.Body.Contains($"{WorkTime}", StringComparison.Ordinal) ? 5 : Examples)))}}
                }
                """);
            notes.Finish();
            var calls = told.Where(n => n.Name.StartsWith("end_", StringComparison.Ordinal))
                .SelectMany(n => n.Content.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => (Place: n.Name.Split('_')[1], Count: c.Split('='))))
                .Select(c => (c.Place, c.Count[0], int.Parse(c.Count[1], CultureInfo.InvariantCulture))).ToList();
            return new(run, calls, told.Count(n => n.Name.StartsWith("start_", StringComparison.Ordinal)), told.Count(n => n.Name.StartsWith("end_", StringComparison.Ordinal)));
        }
        finally
        {
            Delete(root);
        }
    }

    const string SumBody = "var a = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(a + 1, Calc.Add(a, 1));";
    const string ListOfItsOwn = "var a = d.Draw(Gen.Int(1, 100)); List<int> list = []; ";
    const string LooksAtList = "CollectionAssert.AreEqual(new[] { a }, list);";

    static readonly (string Name, string Body)[] RightBodies =
    [
        ("Plain", SumBody),
        ("Held", "var a = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(a + 2, a + Kept.Two);"),
        ("Later", "var a = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(a + 2, a + Kept.Later.Value);"),
        ("Prepared", "var a = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(a + 2, a + prepared);"),
        ("Cached", "var a = d.Draw(Gen.Int(1, 5)); Assert.AreEqual(a + 1, Kept.Cache.GetOrAdd(a, static key => Calc.Add(key, 1)));"),
        // 사례마다 잠깐 쉬어 여럿이 정말 겹친다.
        .. Enumerable.Range(0, 4).Select(i => ("Together" + i, "Thread.Sleep(1); " + SumBody)),
        ("Waits", "Meet(first, second); " + SumBody),
        ("Waited", "Meet(second, first); " + SumBody),
        ("Neighbour", SumBody),
        ("OwnThread", "var a = d.Draw(Gen.Int(1, 100)); var sum = 0; var thread = new Thread(() => sum = Calc.Add(a, 1)); thread.UnsafeStart(); thread.Join(); Assert.AreEqual(a + 1, sum);"),
        ("OldThread", "var a = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(a + 1, Worker.Ask(a));"),
        // 답이 없는 메서드가 바꾼 상태를 본다. stub은 아무것도 바꾸지 않는다.
        ("Emptied", "List<int> list = [d.Draw(Gen.Int(1, 100))]; Calc.Empty(list); Assert.IsEmpty(list);"),
        ("Sorted", "var a = d.Draw(Gen.Int(1, 100)); int[] items = [a + 1, a]; Calc.Sort(items); CollectionAssert.AreEqual(new[] { a, a + 1 }, items);"),
        ("Disposed", "var closed = d.Draw(Gen.Int(1, 100)); var before = closed; new Door(() => closed++).Dispose(); Assert.AreEqual(before + 1, closed);"),
        // 부르는 것을 모두 틀리게 하면 단언에 닿기 전에 예외로 끝난다. 여는 것은 두고 넣는 것만 틀린 코드를 거부한다.
        ("Opened", "var a = d.Draw(Gen.Int(1, 100)); var till = Till.Open(); Assert.AreEqual(a, till.Put(a));"),
        ("Rung", "var a = d.Draw(Gen.Int(1, 100)); var heard = 0; var bell = new Bell(); bell.Rang += times => heard = times; bell.Ring(a); Assert.AreEqual(a, heard);"),
        ("Remembered", "var a = d.Draw(Gen.Int(1, 100)); Calc.Last = 0; Calc.Keep(a); Assert.AreEqual(a, Calc.Last);"),
        // 답도 주고 일도 하는 메서드의 답을 버리고, 한 일을 본다: 목록에 넣은 것, 파일에 적은 것, 채운 배열, out으로 받은 값. 느린 것도 같다.
        ("Added", $"{ListOfItsOwn}_ = new Shelf(list).TryAdd(a); {LooksAtList}"),
        ("AddedFluently", $"{ListOfItsOwn}_ = new Shelf(list).Add(a); {LooksAtList}"),
        ("AddedLate", $"{ListOfItsOwn}_ = new Shelf(list).TryAddLate(a, {WorkTime}); {LooksAtList}"),
        ("AddedTask", $"{ListOfItsOwn}await new Shelf(list).AddAsync(a); {LooksAtList}"),
        ("AddedTaskOfAnswer", $"{ListOfItsOwn}_ = await new Shelf(list).TryAddAsync(a); {LooksAtList}"),
        ("AddedValueTask", $"{ListOfItsOwn}_ = await new Shelf(list).CountAsync(a); {LooksAtList}"),
        ("AddedLateTask", $"{ListOfItsOwn}_ = await new Shelf(list).TryAddLateAsync(a, {WorkTime}); {LooksAtList}"),
        ("Saved", InFolderOfItsOwn("""var path = Path.Combine(folder.FullName, "kept.txt");""", """File.WriteAllText(path, "before");""", "_ = Shelf.Save(path, a);", """Assert.AreEqual($"{a}", File.ReadAllText(path));""")),
        ("Filled", "var a = d.Draw(Gen.Int(1, 100)); var cells = new int[2]; _ = Shelf.Fill(cells, a); Assert.AreEqual(a, cells[1]);"),
        ("ReadOut", """var a = d.Draw(Gen.Int(1, 100)); _ = Shelf.TryRead($"{a}", out var read); Assert.AreEqual(a, read);"""),
        // 답이 없는 메서드의 약속이 시간이다. stub은 쉬지 않는다.
        ("TimedVoid", $"{StartClock}Calc.Rest({WorkTime}); {LooksAtClock}"),
        ("TimedTask", $"{StartClock}await Calc.Pause({WorkTime}); {LooksAtClock}"),
        // 답과 시간이 모두 약속인 메서드. 답도 단언하면, 어느 것을 먼저 보든 증명된다.
        ("RetryAnswerFirst", $"var a = d.Draw(Gen.Int(1, 100)); {StartClock}var answer = Calc.Retry(a, {WorkTime}); Assert.AreEqual(a, answer); {LooksAtClock}"),
        ("RetryTimeFirst", $"var a = d.Draw(Gen.Int(1, 100)); {StartClock}var answer = Calc.Retry(a, {WorkTime}); {LooksAtClock} Assert.AreEqual(a, answer);"),
        ("Counted", """Calls.Count("Counted"); """ + SumBody),
        ("CountedHeld", """Calls.Count("CountedHeld"); var a = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(a + 2, a + Kept.Two);"""),
    ];

    static IEnumerable<object[]> RightNames => RightBodies.Select(p => new object[] { p.Name });

    /// <summary>
    /// 맞는 property는 본문 때문인지 확인해도 stub 둘을 모두 거부해 증명된다. TimedVoid와 TimedTask는 stub에서 다시 돌린 호출이 모두 <see cref="TooFast"/>밀리초 안에 돌아온다는
    /// 가정에 기댄다. 기계가 그보다 오래 멈추면 증명을 잃어 이 테스트가 틀리게 실패할 수 있다. 확률은 기계에 달려 셈하지 않는다. 나머지는 시간에 기대지 않는다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(RightNames))]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Property_that_rejects_because_of_the_body_stays_proven(string name)
    {
        var run = Right.Value.Run;
        var id = "Cause.Tests." + name;
        var output = $"{name}: {string.Join(", ", RejectionTests.Reasons(run, id))}\n{run.Stdout}{run.Stderr}";

        Assert.AreEqual(Proven, run.Verdict(id), output);
        Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), output);
    }

    /// <summary>모두 증명됐으면 명령도 0으로 끝난다.</summary>
    [TestMethod]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Run_with_only_right_properties_ends_with_0() => Assert.AreEqual(0, Right.Value.Run.ExitCode, Right.Value.Run.Stdout + Right.Value.Run.Stderr);

    /// <summary>
    /// 되풀이의 비용: 사례가 100개인 property에서, stub마다 처음 실패한 사례를 뺀 나머지 호출이 구현에서 돈 사례 수를 넘지 않는다. 시간이 아니라 본문을 부른 횟수로 본다.
    /// 한 호스트가 원래 코드와 틀린 코드를 번갈아 돌리므로(Q577) 둘을 가르지 않고, stub 호스트에서 돈 것을 모두 더해 두 stub의 몫과 견준다.
    /// 두 property는 stub에서 늘 첫 사례가 실패한다. CountedHeld는 정적 필드가 stub의 답을 미리 받아 두어, 본문만 되돌려서는 확인되지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("Counted")]
    [DataRow("CountedHeld")]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void Repeated_cases_of_both_stubs_never_outnumber_twice_the_cases_on_your_own_code(string name)
    {
        var (run, all, started, ended) = Right.Value;
        var calls = all.Where(c => c.Property == name).ToList();
        var output = string.Join("\n", calls) + "\n" + run.Stdout + run.Stderr;
        Assert.AreEqual(started, ended, "Precondition: every process told its calls.\n" + output);
        Assert.AreEqual(Examples, calls.Where(c => c.Place == "build").Sum(c => c.Count), "Precondition: the cases on the implementation.\n" + output);

        var onStubs = calls.Where(c => c.Place == "copy").Sum(c => c.Count);
        Assert.IsGreaterThanOrEqualTo(2, onStubs, "Precondition: each stub ran a case.\n" + output);
        Assert.IsLessThanOrEqualTo(2 * Examples, onStubs - 2, "Cases repeated for both stubs, on your own code and on wrong code.\n" + output);
    }
}
