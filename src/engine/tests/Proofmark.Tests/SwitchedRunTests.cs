namespace Proofmark.Tests;

/// <summary>
/// 제품의 코드를 바꾸어 가며 도는 프로그램이 멈추지 않는다. 틀린 답을 기다리는 반복은 사례에만 있지 않다: 다시 부르는 정적 생성자에도 있고, 패키지가 제 잠금을 쥔 채 제품을 부르기도 한다. 하나가 멈추면 같은 앱의 property가 모두 결과를
/// 잃는다. 그리고 패키지가 담아 둔 답은 코드를 바꿀 때 잊는다.
/// 제품의 스위치와 정적 생성자의 알림은 CLI가 넣는 약속(<see cref="ResultFormat"/>)대로 손으로 적었다. 프로세스를 멈추게 할 수 있는 모양은 저마다 자식 하나에서 본다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>끊긴 정적 생성자는 예외로 끝난 것과 같다(<see cref="Statics.IsBroken"/>). 그 뒤의 정적 생성자는 돌고, 원래 코드에서 다시 되돌리면 모두 멀쩡하다. 기다려 주는 한도는 길어도 <see cref="Endless.Longest"/>다.</item>
/// <item>제품을 부르는 반복은 거기서 부르는 메서드가 틀리지 않았어도 다음 부름이 끊는다.</item>
/// <item>패키지의 모음을 비우지 못하고 넘어갔으면 <see cref="PackageCaches.AnyLeft"/>가 참이다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class SwitchedRunTests
{
    /// <summary>제품을 부르는 패키지. 앱이 담은 답을 제 잠금 안에서 만든다.</summary>
    const string Vendor = """
        namespace Vendor;

        using System.Collections;
        using System.Collections.Generic;
        using System.Threading;

        public sealed class Cache : IEnumerable
        {
            public static readonly Cache All = new();
            readonly Lock gate = new();
            readonly Dictionary<string, int> known = [];

            public int Count => known.Count;

            public int Get(string name, Func<int> make)
            {
                lock (gate) return known.TryGetValue(name, out var one) ? one : known[name] = make();
            }

            public void Clear()
            {
                lock (gate) known.Clear();
            }

            public IEnumerator GetEnumerator() => known.GetEnumerator();
        }

        /// <summary>앱이 시작할 때 등록하는 것.</summary>
        public static class Names
        {
            public static readonly List<string> All = [];
        }

        /// <summary>제품의 정적 생성자가 틀린 답을 받으면 할 일. 앱의 것이 아니므로 되돌릴 때 그대로다.</summary>
        public static class Chosen
        {
            public static string Shape = "";
        }
        """;

    const string Shop = $$"""
        namespace Shop;

        using System.Runtime.CompilerServices;
        using System.Threading;

        public static class Switch
        {
            public static int {{ResultFormat.SwitchMode}};
            public static Func<int, int> {{ResultFormat.SwitchEnter}} = null!, {{ResultFormat.SwitchEnterSilent}} = null!;
            public static Action<int> {{ResultFormat.SwitchLeave}} = null!;
            public static Func<object?, object?, int, object?, object?> {{ResultFormat.SwitchAfter}} = null!;

            static Switch() => (AppContext.GetData("{{ResultFormat.SwitchKey}}") as Action<object>)?.Invoke(typeof(Switch));

            /// <summary>이 메서드의 원래 본문이 돌 차례인가. 대조(Kept)도 원래 답을 준다.</summary>
            public static bool IsWhole(int row) => {{ResultFormat.SwitchMode}} == 1 || {{ResultFormat.SwitchEnter}}(row) is 0 or 1;
        }

        public static class Calc
        {
            /// <summary>1번 메서드.</summary>
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static int Price() => Switch.IsWhole(1) ? 50 : 0;

            /// <summary>2번 메서드.</summary>
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static int Stock() => Switch.IsWhole(2) ? 7 : 0;
        }

        static class Notice
        {
            public static void Run(Type type, Action body)
            {
                if (AppContext.GetData("{{ResultFormat.StaticKey}}") is not Func<object, object?, object?> told || told(type, null) is null)
                {
                    body();
                    return;
                }

                object end = "";
                try
                {
                    told(type, null);
                    body();
                }
                catch (Exception error)
                {
                    end = error;
                }

                if (told(type, end) is Exception thrown) throw thrown;
            }
        }

        /// <summary>원래 답을 받으면 바로 끝나는 정적 생성자.</summary>
        public static class Ready
        {
            public static int Value;

            static Ready() => Notice.Run(typeof(Ready), static () =>
            {
                if (Calc.Price() != 50) Wait(Vendor.Chosen.Shape);
                Value = 1;
            });

            static void Wait(string shape)
            {
                switch (shape)
                {
                    case "asks the product":
                        while (Calc.Price() != 50) { }
                        break;
                    case "waits":
                        Thread.Sleep(Timeout.Infinite);
                        break;
                    case "calls nothing":
                        while (true) { }
                    case "takes a while":
                        Thread.Sleep(1000);
                        break;
                    default:
                        throw new ArgumentException(shape);
                }
            }
        }

        /// <summary>그 다음에 도는 정적 생성자.</summary>
        public static class Then
        {
            public static int Value;

            static Then() => Notice.Run(typeof(Then), static () => Value = 3);
        }

        static class Setup
        {
            [ModuleInitializer]
            internal static void Register() => Vendor.Names.All.Add("shop");
        }
        """;

    const string Program = """
        namespace Proofmark.Tests;

        using System.Threading;
        using Shop;
        using Vendor;

        static class Program
        {
            static readonly WrongCode Price = WrongCode.Only(("Shop", 1)), Stock = WrongCode.Only(("Shop", 2));

            /// <summary>처음 도는 케이스의 한도(Endless.First)와 같다.</summary>
            static readonly TimeSpan Most = Endless.Own / 4;

            static readonly ManualResetEventSlim LoopEnded = new();

            static void Main(string[] args)
            {
                BodySwitch.Watch();
                switch (args)
                {
                    case ["renew", var shape]: Renew(shape); break;
                    case ["settled", var shape]: Settled(shape); break;
                    case ["stopped"]: Stopped(); break;
                    case ["locks"]: Locks(); break;
                    case ["changes"]: Changes(); break;
                }
            }

            /// <summary>원래 코드에서 돈 정적 생성자를 틀린 코드에서 다시 부른다.</summary>
            static void Renew(string shape)
            {
                Chosen.Shape = shape;
                BodySwitch.Use(null, ResultFormat.WayOriginal);
                Told.Say("at first", $"{Ready.Value} {Then.Value}");
                BodySwitch.Use(WrongCode.All, ResultFormat.WayBlank);
                Thread engine = new(Again) { IsBackground = true };
                engine.Start();
                var isOver = engine.Join(Endless.Longest * 1.5);
                Told.Say("ends", isOver);
                if (!isOver) return;
                Told.Say("broken", Statics.IsBroken);
                Told.Say("values", $"{Ready.Value} {Then.Value}");
                BodySwitch.Use(null, ResultFormat.WayOriginal);
                Again();
                Told.Say("broken on the original code", Statics.IsBroken);
                Told.Say("values on the original code", $"{Ready.Value} {Then.Value}");

                static void Again() => Statics.Renew([typeof(Ready).Assembly]);
            }

            /// <summary>시험할 틀린 코드를 다 정한 뒤의 케이스 하나. Price만 틀리다.</summary>
            static void Settled(string shape)
            {
                BodySwitch.Use(Price, ResultFormat.WayBlank);
                var before = StubRun.Enter("one");
                BodySwitch.Settle();
                if (shape == "an async loop")
                {
                    Told.Say("case", Later(Poll).GetAwaiter().GetResult());
                    Told.Say("the loop ended", LoopEnded.Wait(Most));
                    Told.Say("next", Later(static async () => await Task.Delay(1)).GetAwaiter().GetResult());
                }
                else
                {
                    Told.Say("case", Case(BodyOf(shape)));
                    Told.Say("next", Case(static () => Thread.Sleep(1)));
                }

                StubRun.Leave(before);
            }

            static Action BodyOf(string shape) => shape switch
            {
                "a loop that asks a wrong method" => static () =>
                {
                    while (Calc.Price() != 50) { }
                },
                "a loop that asks a whole method" => static () =>
                {
                    while (Calc.Stock() == 7) { }
                },
                "a loop in a catch" => static () =>
                {
                    try
                    {
                        throw new InvalidOperationException("first");
                    }
                    catch (InvalidOperationException)
                    {
                        while (Calc.Price() != 50) { }
                    }
                },
                "a case that ends" => static () =>
                {
                    for (var left = 1000; left > 0; left--)
                        if ((Calc.Price(), Calc.Stock()) != (0, 7)) throw new InvalidOperationException("other answers");
                },
                _ => throw new ArgumentException(shape),
            };

            static async Task Poll()
            {
                await Task.Yield();
                try
                {
                    while (Calc.Price() != 50) await Task.Yield();
                }
                finally
                {
                    LoopEnded.Set();
                }
            }

            /// <summary>이번 케이스를 끊은 뒤에 제품을 부른다.</summary>
            static void Stopped()
            {
                BodySwitch.Use(Price, ResultFormat.WayBlank);
                var before = StubRun.Enter("one");
                StubRun.Sight!.Stop();
                Look("before");
                BodySwitch.Settle();
                Look("after");
                StubRun.Leave(before);

                static void Look(string when)
                {
                    Told.Say(when + ": a wrong method", Kind(Try(static () => Calc.Price())));
                    Told.Say(when + ": a whole method", Kind(Try(static () => Calc.Stock())));
                }
            }

            /// <summary>한 스레드가 패키지의 잠금을 쥔 채 제품을 부르고, 그동안 엔진은 그 패키지의 모음을 비운다.</summary>
            static void Locks()
            {
                BodySwitch.Use(null, ResultFormat.WayOriginal);
                _ = Cache.All.Get("first", static () => 1);
                BodySwitch.Use(WrongCode.All, ResultFormat.WayBlank);
                PackageCaches.Add(typeof(Cache).Assembly);
                PackageCaches.Clear();
                Told.Say("cleared", Cache.All.Count);
                using ManualResetEventSlim inside = new();
                Thread user = new(() => Cache.All.Get("second", () =>
                {
                    inside.Set();
                    // 엔진이 비우기 시작할 때까지 잠금을 쥐고 있는다.
                    Thread.Sleep(1000);
                    return Calc.Price();
                })) { IsBackground = true }, engine = new(PackageCaches.Clear) { IsBackground = true };
                user.Start();
                inside.Wait();
                engine.Start();
                Told.Say("clear ends", engine.Join(20_000));
                Told.Say("user ends", user.Join(1000));
                Told.Say("forgotten or told", Cache.All.Count == 0 || PackageCaches.AnyLeft);
            }

            /// <summary>패키지는 Price의 답만 담는다.</summary>
            static void Changes()
            {
                Told.Say("any at first", PackageCaches.Any);
                BodySwitch.Use(Stock, ResultFormat.WayBlank);
                Look("another method is wrong");
                Told.Say("any", PackageCaches.Any);
                Change("the original code", null, ResultFormat.WayOriginal);
                Change("it is wrong", Price, ResultFormat.WayBlank);
                Change("it is wrong still", Price, ResultFormat.WayBlank);
                Change("the control", Price, ResultFormat.WayKept);
                Change("the original code again", null, ResultFormat.WayOriginal);
                BodySwitch.Settle();
                Change("it is wrong after settling", Price, ResultFormat.WayBlank);
                Change("everything is wrong", WrongCode.All, ResultFormat.WayBlank);
                Change("the original code after settling", null, ResultFormat.WayOriginal);

                static void Change(string name, WrongCode? code, int way)
                {
                    BodySwitch.Use(code, way);
                    Look(name);
                }

                // 담긴 수, 담긴 답이나 새로 받은 답, 앱이 시작할 때 등록한 것.
                static void Look(string name) => Told.Say(name, $"{Cache.All.Count} kept, {Cache.All.Get("price", Calc.Price)}, {string.Join(' ', Names.All)}");
            }

            static Exception? Try(Func<int> ask)
            {
                try
                {
                    ask();
                    return null;
                }
                catch (Exception error)
                {
                    return error;
                }
            }

            static string Case(Action body) => Kind(Endless.Run(() => Try(() =>
            {
                body();
                return 0;
            }), Most));

            static async Task<string> Later(Func<Task> body)
            {
                var pending = Endless.Start(body, Most);
                var ended = await Endless.Within(pending, Most).ConfigureAwait(false);
                try
                {
                    if (ended is null) await pending.ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    ended = error;
                }

                return Kind(ended);
            }

            static string Kind(Exception? error) => error switch
            {
                null => "ended",
                EndlessCaseException => "cut",
                _ => $"{error.GetType().Name}: {error.Message}",
            };
        }
        """;

    static readonly Lazy<(string, byte[])[]> Images = new(static () =>
    {
        var vendor = ChildProgram.Library("Vendor", Vendor);
        var shop = ChildProgram.Library("Shop", Shop, vendor);
        return [("Vendor", vendor), ("Shop", shop), ("Proofmark.Tests", ChildProgram.Compile("Proofmark.Tests", Program, vendor, shop)), ("Proofmark", ChildProgram.JudgingEngine())];
    });

    static readonly Dictionary<string, Lazy<ChildProgram>> Runs = ((string[])[
        "renew asks the product", "renew waits", "renew calls nothing", "renew takes a while", "settled a loop that asks a wrong method", "settled a loop that asks a whole method", "settled a loop in a catch", "settled an async loop", "settled a case that ends",
        "stopped", "locks", "changes",
    ]).ToDictionary(static name => name, static name => new Lazy<ChildProgram>(() =>
    {
        ChildProgram child = new("Proofmark.Tests", Images.Value);
        StubPlan plan = new(false, null, [], new Dictionary<string, PlannedProduct> { ["Shop"] = new(2, [], []) }, []);
        return child.Run(child.Planned(plan), name.Split(' ', 2));
    }));

    [ClassInitialize]
    public static void Start(TestContext context) => ChildProgram.StartAll(Runs.Values);

    [ClassCleanup]
    public static void Delete() => ChildProgram.DeleteAll(Runs.Values);

    /// <summary>
    /// 틀린 코드에서 다시 부른 정적 생성자가 끝나지 않으면 한도 안에 끊는다. 그 형식만 잃고, 다음 정적 생성자는 돈다. 원래 코드로 되돌리면 모두 멀쩡하다.
    /// </summary>
    [TestMethod]
    [DataRow("asks the product")]
    [DataRow("waits")]
    public void Initializer_that_does_not_end_is_cut(string shape)
    {
        var run = Runs["renew " + shape].Value;
        Assert.AreEqual("1 3", run["at first"], run.Said);
        Assert.AreEqual("True", run["ends"], run.Said);
        AssertRenewed(run, "True", "0 3");
    }

    /// <summary>아무것도 부르지 않는 반복은 Windows에서만 그 자리에서 끊을 수 있다. 다른 데서는 프로세스가 끝나도 되지만, 멈춘 채 남지는 않는다.</summary>
    [TestMethod]
    public void Initializer_that_calls_nothing_does_not_hang_the_program()
    {
        var run = Runs["renew calls nothing"].Value;
        if (!OperatingSystem.IsWindows() && run.ExitCode != 0 && !run.Has("ends")) return;
        Assert.AreEqual("True", run["ends"], run.Said);
        AssertRenewed(run, "True", "0 3");
    }

    /// <summary>느릴 뿐인 정적 생성자는 끊지 않는다.</summary>
    [TestMethod]
    public void Slow_initializer_runs_to_its_end() => AssertRenewed(Runs["renew takes a while"].Value, "False", "1 3");

    static void AssertRenewed(ChildProgram run, string isBroken, string values)
    {
        Assert.AreEqual(isBroken, run["broken"], run.Said);
        Assert.AreEqual(values, run["values"], run.Said);
        Assert.AreEqual("False", run["broken on the original code"], run.Said);
        Assert.AreEqual("1 3", run["values on the original code"], run.Said);
        Assert.AreEqual(0, run.ExitCode, run.Said);
    }

    /// <summary>시험할 틀린 코드를 다 정한 뒤에도, 제품을 부르는 반복은 다음 부름이 끊는다. 끝나는 케이스는 틀린 답과 원래 답을 그대로 받고 끝난다.</summary>
    [TestMethod]
    [DataRow("a loop that asks a wrong method", "cut")]
    [DataRow("a loop that asks a whole method", "cut")]
    [DataRow("a loop in a catch", "cut")]
    [DataRow("an async loop", "cut")]
    [DataRow("a case that ends", "ended")]
    public void Case_after_settling_is_cut_only_when_it_does_not_end(string shape, string end)
    {
        var run = Runs["settled " + shape].Value;
        Assert.AreEqual(0, run.ExitCode, run.Said);
        Assert.AreEqual(end, run["case"], run.Said);
        Assert.AreEqual("ended", run["next"], run.Said);
        // 끊고도 뒤에서 계속 도는 반복은 이웃의 시간을 쓴다.
        if (shape == "an async loop") Assert.AreEqual("True", run["the loop ended"], run.Said);
    }

    /// <summary>끊은 케이스가 그 뒤에 부르는 제품은 모두 던진다.</summary>
    [TestMethod]
    [DataRow("before: a wrong method")]
    [DataRow("before: a whole method")]
    [DataRow("after: a wrong method")]
    [DataRow("after: a whole method")]
    public void Call_of_a_case_that_was_cut_throws(string when) => Assert.AreEqual("cut", Runs["stopped"].Value[when], Runs["stopped"].Value.Said);

    /// <summary>패키지의 잠금을 쥔 스레드가 제품을 부르는 동안 비워도 서로 기다리지 않는다. 비우지 못하고 넘어갔으면 그렇다고 말한다.</summary>
    [TestMethod]
    public void Clearing_does_not_wait_for_a_thread_that_waits_for_it()
    {
        var run = Runs["locks"].Value;
        Assert.AreEqual("0", run["cleared"], run.Said);
        Assert.AreEqual("True", run["clear ends"], run.Said);
        Assert.AreEqual("True", run["user ends"], run.Said);
        Assert.AreEqual("True", run["forgotten or told"], run.Said);
    }

    /// <summary>
    /// 제품을 부른 패키지는 그때 알려지고, 그 패키지가 부르는 메서드의 답이 달라질 때마다 담아 둔 답을 잊는다. 달라지지 않으면 그대로 둔다. 앱이 시작할 때 패키지에 등록한 것은 비운 뒤에 다시 등록한다.
    /// </summary>
    [TestMethod]
    [DataRow("another method is wrong", "0 kept, 50, shop")]
    [DataRow("the original code", "1 kept, 50, shop")]
    [DataRow("it is wrong", "0 kept, 0, shop")]
    [DataRow("it is wrong still", "1 kept, 0, shop")]
    [DataRow("the control", "0 kept, 50, shop")]
    [DataRow("the original code again", "1 kept, 50, shop")]
    [DataRow("it is wrong after settling", "0 kept, 0, shop")]
    [DataRow("everything is wrong", "1 kept, 0, shop")]
    [DataRow("the original code after settling", "0 kept, 50, shop")]
    public void Package_forgets_an_answer_that_changes(string code, string seen) => Assert.AreEqual(seen, Runs["changes"].Value[code], Runs["changes"].Value.Said);

    [TestMethod]
    public void Package_that_called_the_product_becomes_known()
    {
        Assert.AreEqual("False", Runs["changes"].Value["any at first"]);
        Assert.AreEqual("True", Runs["changes"].Value["any"], Runs["changes"].Value.Said);
    }
}
