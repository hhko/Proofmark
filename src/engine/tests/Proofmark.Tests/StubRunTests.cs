namespace Proofmark.Tests;

/// <summary>
/// 틀린 코드에서 도는 동안 누가 무엇에 닿았는지를 적는다(<see cref="StubRun"/>). 막힌 일이나 남은 파일 때문에 실패한 것은 틀린 답을 본 것이 아니다. 남의 것을 제 것으로 적으면 맞는 property가 증명을 잃고, 제 것을 놓치면 약한 property가 증명된다.
/// 어느 property의 것도 아닌 코드(픽스처, 정리 코드)의 것은 따로 적는다. 틀린 답을 받은 배경 스레드가 예외로 끝나면 보통은 프로세스가 죽는다. 그러면 이웃까지 결과를 잃으므로, 그것을 시작한 property만 실패한다.
/// 작은 콘솔 프로그램 하나가 모두 해 보고 말한다. 견주는 엔진(<see cref="ChildProgram.JudgingEngine"/>)을 쓴다.
/// 초안 밖 가정(테스트 에이전트): 어느 property가 시작했는지 알 수 없는 스레드의 예외는 그때 도는 property의 실패가 된다. 놓치는 것보다 낫다.
/// </summary>
[TestClass]
public sealed class StubRunTests
{
    const string Program = """
        namespace Proofmark.Tests;

        using System.Collections.Concurrent;
        using System.Collections.Generic;
        using System.Linq;
        using System.Reflection;
        using System.Threading;

        static class Program
        {
            /// <summary>처음 도는 케이스의 한도.</summary>
            static readonly TimeSpan Most = (TimeSpan)typeof(Endless).GetField("First", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(null)!;

            /// <summary>픽스처가 띄운 스레드에 시키는 일.</summary>
            static readonly BlockingCollection<(Action Work, TaskCompletionSource Done)> Orders = [];

            static readonly (string Name, Action<Action> Do)[] Flows =
            [
                ("the same thread", static work => work()),
                ("a new thread", static work =>
                {
                    Thread thread = new(() => work());
                    thread.Start();
                    thread.Join();
                }),
                ("Task.Run", static work => Task.Run(work).Wait()),
                ("Parallel.For", static work => Parallel.For(0, 32, _ => work())),
                ("the thread pool", static work => After(done => ThreadPool.QueueUserWorkItem(_ => done(work)))),
                ("a timer", static work =>
                {
                    Timer? timer = null;
                    After(done => timer = new(_ => done(work), null, 1, Timeout.Infinite));
                    timer!.Dispose();
                }),
                ("after awaits", static work => AfterAwaits(work).GetAwaiter().GetResult()),
            ];

            /// <summary>처리하지 않은 예외를 내는 배경 코드들. 시작한 케이스는 끝나지 않는다.</summary>
            static readonly (string Name, Action Start)[] Backgrounds =
            [
                ("a thread", static () => new Thread(static () => throw new InvalidOperationException("from a thread")).Start()),
                ("a background thread", static () => new Thread(static () => throw new InvalidOperationException("from a background thread")) { IsBackground = true }.Start()),
                ("a thread of a thread", static () => new Thread(static () => new Thread(static () => throw new InvalidOperationException("from a thread of a thread")).Start()).Start()),
                ("a thread that logs in a filter", static () => new Thread(static () =>
                {
                    try
                    {
                        throw new InvalidOperationException("from a thread that logs in a filter");
                    }
                    catch (InvalidOperationException) when (Log())
                    {
                    }
                }).Start()),
                ("the thread pool", static () => ThreadPool.QueueUserWorkItem(static _ => throw new InvalidOperationException("from the thread pool"))),
                ("a timer", static () => timer = new(static _ => throw new InvalidOperationException("from a timer"), null, 1, Timeout.Infinite)),
                ("an async void method", static () => AsyncVoid()),
            ];

            static Timer? timer;
            static bool isOver;

            static void Main()
            {
                // 엔진은 던져지는 예외를 이렇게 듣는다(Refutations). 그 줄이 아직 없는 나무에서도 같은 것을 본다.
                AppDomain.CurrentDomain.FirstChanceException += static (_, e) => StubRun.Observe(e.Exception);
                new Thread(static () =>
                {
                    foreach (var (work, done) in Orders.GetConsumingEnumerable())
                    {
                        work();
                        done.SetResult();
                    }
                }) { IsBackground = true }.Start();

                Owners();
                Failures();
                Told.Say("the end", "reached");
            }

            static void Owners()
            {
                foreach (var (name, flow) in Flows)
                {
                    As(name, () => flow(() => StubRun.Blocked("send from " + name, "Place=" + name)));
                    var traces = StubRun.SightOf(name)!.Traces;
                    Told.Say(name, $"{traces.Blocked}, {traces.Place}, {traces.IsClean}; others: {StubRun.Unowned.Traces.Blocked ?? "nothing"}");
                }

                As("all kinds", static () =>
                {
                    StubRun.Left("left.txt");
                    StubRun.Withhold("missing.txt");
                    StubRun.Reached("Hosts=localhost");
                });
                var all = StubRun.SightOf("all kinds")!;
                Told.Say("all kinds", $"{all.Traces.Leftover}, {all.Traces.Withheld}, {string.Join(' ', all.Places.Keys)}; others: {StubRun.Unowned.Traces.Leftover ?? "nothing"} {StubRun.Unowned.Traces.Withheld ?? "nothing"} {StubRun.Unowned.Places.Count}");

                As("outer", static () =>
                {
                    StubRun.Left("before");
                    As("inner", static () => StubRun.Left("inside"));
                    StubRun.Reached("after");
                });
                Told.Say("outer", $"{StubRun.SightOf("outer")!.Traces.Leftover} {string.Join(' ', StubRun.SightOf("outer")!.Places.Keys)}");
                Told.Say("inner", $"{StubRun.SightOf("inner")!.Traces.Leftover} {StubRun.SightOf("inner")!.Places.Count}");

                // property가 도는 동안 픽스처의 스레드가, 그 뒤에 정리 코드가 닿는다.
                As("beside the fixture", static () => Order(static () => StubRun.Left("fixture.txt")));
                Told.Say("a fixture while a property runs", $"{StubRun.SightOf("beside the fixture")!.Traces.IsClean} {StubRun.Unowned.Traces.Leftover}");
                StubRun.Blocked("clean up", null);
                Told.Say("code after the property", $"{StubRun.SightOf("beside the fixture")!.Traces.IsClean} {StubRun.Unowned.Traces.Blocked}");
                StubRun.ForgetUnowned();
                Told.Say("the next wrong code", StubRun.Unowned.Traces.IsClean);

                List<Thread> threads = [.. Enumerable.Range(0, 8).Select(static at => new Thread(() => As($"together {at}", () =>
                {
                    for (var round = 0; round < 200; round++) Parallel.For(0, 4, _ => StubRun.Reached($"place {at}"));
                })))];
                foreach (var thread in threads) thread.Start();
                foreach (var thread in threads) thread.Join();
                Told.Say("together", string.Join("; ", Enumerable.Range(0, 8).Select(static at => string.Join(' ', StubRun.PlacesOf($"together {at}")))));

                As("one", static () => As("two", static () => Told.Say("running", string.Join(", ", StubRun.Running.Select(static one => one.Id).Order(StringComparer.Ordinal)))));
                Told.Say("running after", StubRun.Running.Length);
            }

            static void Failures()
            {
                var others = 0;
                var neighbor = Start("neighbor", () =>
                {
                    while (!Volatile.Read(ref isOver))
                        if (Case(static () => Thread.Sleep(1)) is not "ended") others++;
                });
                List<Thread> threads = [.. Backgrounds.Select(static one => Start(one.Name, () =>
                {
                    Told.Say("background: " + one.Name, Case(() =>
                    {
                        one.Start();
                        Thread.Sleep(Timeout.Infinite);
                    }));
                    Told.Say("next: " + one.Name, Case(static () => Thread.Sleep(1)));
                }))];
                foreach (var thread in threads) thread.Join();

                As("ends", static () => Told.Say("background: a case that ends by itself", Case(static () =>
                {
                    Thread thread = new(static () => throw new InvalidOperationException("from a joined thread"));
                    thread.Start();
                    thread.Join();
                })));
                As("caught", static () => Told.Say("background: an exception that is caught", Case(static () =>
                {
                    Thread thread = new(static () =>
                    {
                        try
                        {
                            throw new InvalidOperationException("caught");
                        }
                        catch (InvalidOperationException)
                        {
                        }
                    });
                    thread.Start();
                    thread.Join();
                })));
                Later().GetAwaiter().GetResult();
                Volatile.Write(ref isOver, true);
                neighbor.Join();
                Told.Say("cases of the neighbor that failed", others);

                // 실행 문맥을 끊고 띄운 스레드는 누구의 것인지 모른다.
                As("detached", static () => Told.Say("background: a thread without a context", Case(static () =>
                {
                    new Thread(static () => throw new InvalidOperationException("from nowhere")).UnsafeStart();
                    Thread.Sleep(Timeout.Infinite);
                })));

                // 아무 property도 돌지 않을 때 픽스처의 스레드가 끝난다.
                Thread fixture = new(static () => throw new InvalidOperationException("from the fixture"));
                fixture.Start();
                fixture.Join();
                As("later", static () => Told.Say("a case after a fixture failed", Case(static () => { })));
            }

            /// <summary>비동기 케이스가 기다리는 동안 배경 스레드가 끝난다.</summary>
            static async Task Later()
            {
                StubRun.Enter("awaiting");
                var sight = StubRun.Sight;
                var pending = Endless.Start(static () =>
                {
                    new Thread(static () => throw new InvalidOperationException("while awaiting")).Start();
                    return new TaskCompletionSource().Task;
                }, Most);
                Told.Say("background: while a case awaits", Kind(await Endless.Within(pending, Most).ConfigureAwait(false)));
                StubRun.Ended(sight);
            }

            /// <summary>예외를 적기만 하고 받지 않는다. 적다가 다른 예외 하나를 안에서 잡는다.</summary>
            static bool Log()
            {
                try
                {
                    throw new FormatException("from the log");
                }
                catch (FormatException)
                {
                    return false;
                }
            }

            static async void AsyncVoid()
            {
                await Task.Yield();
                throw new InvalidOperationException("from an async void method");
            }

            static async Task AfterAwaits(Action work)
            {
                await Task.Yield();
                await Task.Delay(1).ConfigureAwait(false);
                work();
            }

            /// <summary>다른 흐름에 일을 맡기고 끝나기를 기다린다.</summary>
            static void After(Action<Action<Action>> start)
            {
                TaskCompletionSource done = new();
                start(work =>
                {
                    work();
                    done.SetResult();
                });
                done.Task.Wait();
            }

            static void Order(Action work)
            {
                TaskCompletionSource done = new();
                Orders.Add((work, done));
                done.Task.Wait();
            }

            static void As(string id, Action work)
            {
                var before = StubRun.Enter(id);
                try
                {
                    work();
                }
                finally
                {
                    StubRun.Leave(before);
                }
            }

            static Thread Start(string id, Action work)
            {
                Thread thread = new(() =>
                {
                    try
                    {
                        As(id, work);
                    }
                    catch (Exception error)
                    {
                        // 말하지 않으면 엔진이 이 예외를 받아 이 스레드만 조용히 끝난다.
                        Told.Say("leaked from " + id, error);
                    }
                });
                thread.Start();
                return thread;
            }

            static string Case(Action body) => Kind(Endless.Run(() =>
            {
                try
                {
                    body();
                    return null;
                }
                catch (Exception error)
                {
                    return error;
                }
            }, Most));

            static string Kind(Exception? error) => error is null ? "ended" : $"{error.GetType().Name}: {error.Message}";
        }
        """;

    static readonly Lazy<ChildProgram> Child = new(static () =>
    {
        ChildProgram child = new("Proofmark.Tests", ("Proofmark.Tests", ChildProgram.Compile("Proofmark.Tests", Program)), ("Proofmark", ChildProgram.JudgingEngine()));
        return child.Run(child.Planned("Shop"));
    });

    [ClassCleanup]
    public static void Clean() => ChildProgram.DeleteAll([Child]);

    /// <summary>property에서 갈라진 흐름이 닿은 것도 그 property의 것이다.</summary>
    [TestMethod]
    [DataRow("the same thread")]
    [DataRow("a new thread")]
    [DataRow("Task.Run")]
    [DataRow("Parallel.For")]
    [DataRow("the thread pool")]
    [DataRow("a timer")]
    [DataRow("after awaits")]
    public void What_a_property_reaches_is_its_own(string flow) => Assert.AreEqual($"send from {flow}, Place={flow}, False; others: nothing", Child.Value[flow]);

    [TestMethod]
    [DataRow("all kinds", "left.txt, missing.txt, Hosts=localhost; others: nothing nothing 0")]
    [DataRow("outer", "before after")]
    [DataRow("inner", "inside 0")]
    [DataRow("together", "place 0; place 1; place 2; place 3; place 4; place 5; place 6; place 7")]
    [DataRow("running", "one, two")]
    [DataRow("running after", "0")]
    public void Every_kind_of_touch_has_its_owner(string name, string answer) => Assert.AreEqual(answer, Child.Value[name]);

    /// <summary>픽스처와 정리 코드의 것은 마침 돌던 property의 것이 아니다. 앞의 값은 property의 것이 비었는지이고, 뒤는 따로 적힌 것이다.</summary>
    [TestMethod]
    [DataRow("a fixture while a property runs", "True fixture.txt")]
    [DataRow("code after the property", "True clean up")]
    [DataRow("the next wrong code", "True")]
    public void Code_of_no_property_is_kept_apart(string name, string answer) => Assert.AreEqual(answer, Child.Value[name]);

    /// <summary>배경 스레드의 잡히지 않은 예외는 그것을 시작한 property의 케이스를 그 예외로 끝낸다. 다음 케이스는 멀쩡하다.</summary>
    [TestMethod]
    [DataRow("a thread", "from a thread")]
    [DataRow("a background thread", "from a background thread")]
    [DataRow("a thread of a thread", "from a thread of a thread")]
    [DataRow("a thread that logs in a filter", "from a thread that logs in a filter")]
    [DataRow("the thread pool", "from the thread pool")]
    [DataRow("a timer", "from a timer")]
    [DataRow("an async void method", "from an async void method")]
    public void Exception_in_the_background_fails_the_property_that_started_it(string name, string message)
    {
        Assert.AreEqual("InvalidOperationException: " + message, Child.Value["background: " + name]);
        Assert.AreEqual("ended", Child.Value["next: " + name]);
    }

    /// <summary>케이스가 스스로 끝났어도 그 예외는 남는다. 잡힌 예외는 실패가 아니다.</summary>
    [TestMethod]
    [DataRow("a case that ends by itself", "InvalidOperationException: from a joined thread")]
    [DataRow("while a case awaits", "InvalidOperationException: while awaiting")]
    [DataRow("a thread without a context", "InvalidOperationException: from nowhere")]
    [DataRow("an exception that is caught", "ended")]
    public void Exception_in_the_background_is_not_lost(string name, string end) => Assert.AreEqual(end, Child.Value["background: " + name]);

    /// <summary>프로세스는 죽지 않고, 이웃의 케이스는 하나도 실패하지 않는다. 아무것도 돌지 않을 때 난 예외는 나중에 시작한 케이스의 것이 아니다.</summary>
    [TestMethod]
    public void Process_and_its_neighbors_survive()
    {
        Assert.AreEqual("0", Child.Value["cases of the neighbor that failed"]);
        Assert.AreEqual("ended", Child.Value["a case after a fixture failed"]);
        Assert.AreEqual("reached", Child.Value["the end"]);
        Assert.AreEqual(0, Child.Value.ExitCode, Child.Value.Said);
    }
}
