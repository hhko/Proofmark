using System.Collections.ObjectModel;

namespace Proofmark.Tests;

/// <summary>
/// 끝나지 않는 케이스 하나를 그 자리에서 끊는다(<see cref="Endless"/>). 틀린 코드는 테스트의 반복이나 기다림을 끝나지 않게 할 수 있다. 끊으면 그 property만 그 케이스를 잃고, 같은 프로세스의 다른 property는 계속 돈다. 끊을 수
/// 없으면 누구 때문인지 적어 두고 프로세스를 끝낸다: CLI가 그것만 빼고 다시 띄운다. 끝나는 케이스를 끊으면 맞는 property가 증명을 잃는다.
/// 프로세스를 죽일 수 있는 모양은 저마다 자식 하나에서 본다. 한도는 시험에 적지 않고 형식의 것(First)을 쓴다.
/// 초안 밖 가정(테스트 에이전트): 끊긴 케이스는 <see cref="EndlessCaseException"/>으로 끝나고, 그 property의 다음 케이스와 그 스레드는 멀쩡하다. 끊은 케이스가 쥐었던 잠금은 풀린다. 본문이 끊는 예외를 잡고 스스로 끝나도 끊은 것이다.
/// </summary>
[TestClass]
public sealed class EndlessTests
{
    const string Program = """
        namespace Proofmark.Tests;

        using System.Collections.Concurrent;
        using System.Collections.Generic;
        using System.Diagnostics;
        using System.IO;
        using System.Linq;
        using System.Reflection;
        using System.Runtime.InteropServices;
        using System.Text;
        using System.Threading;

        static class Program
        {
            /// <summary>처음 도는 케이스의 한도.</summary>
            static readonly TimeSpan Most = (TimeSpan)typeof(Endless).GetField("First", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(null)!;

            /// <summary>틀린 코드에서 처음 도는 케이스의 한도를 property마다 정하는 것. 아직 없는 나무도 있다.</summary>
            static readonly MethodInfo? LimitOf = typeof(Endless).GetMethod("LimitOf");

            static readonly object Held = new(), Taken = new(), Free = new();
            static readonly Lock HeldLock = new();
            static readonly CountdownEvent Inside = new(2);

            static bool isOver;
            static int cases;
            static string neighbor = "ended";

            /// <summary>끝나지 않는 케이스들. 기다리는 것은 깨우면, 제품을 부르는 것은 다음 부름이 던지면 끝난다.</summary>
            static readonly (string Name, Action Body)[] Waits =
            [
                ("sleeping", static () => Thread.Sleep(Timeout.Infinite)),
                ("waiting for a lock", static () =>
                {
                    lock (Held) return;
                }),
                ("waiting for a Lock object", static () =>
                {
                    lock (HeldLock) return;
                }),
                ("waiting for a semaphore", static () => new SemaphoreSlim(0).Wait()),
                ("waiting for an event", static () => new ManualResetEvent(false).WaitOne()),
                ("waiting for a light event", static () => new ManualResetEventSlim(false).Wait()),
                ("waiting for a task", static () => new TaskCompletionSource().Task.Wait()),
                ("waiting for the result of an async method", static () => Never().GetAwaiter().GetResult()),
                ("waiting for an item", static () => new BlockingCollection<int>().Take()),
                ("polling", static () =>
                {
                    while (true) Thread.Sleep(1);
                }),
                ("spinning until something happens", static () => SpinWait.SpinUntil(static () => false)),
                ("sleeping in a catch", static () =>
                {
                    try
                    {
                        throw new InvalidOperationException("first");
                    }
                    catch (InvalidOperationException)
                    {
                        Thread.Sleep(Timeout.Infinite);
                    }
                }),
                ("sleeping in a finally", static () =>
                {
                    try
                    {
                    }
                    finally
                    {
                        Thread.Sleep(Timeout.Infinite);
                    }
                }),
                ("catching the interruption", static () =>
                {
                    try
                    {
                        Thread.Sleep(Timeout.Infinite);
                    }
                    catch (ThreadInterruptedException)
                    {
                    }
                }),
                ("failing after the interruption", static () =>
                {
                    try
                    {
                        Thread.Sleep(Timeout.Infinite);
                    }
                    catch (ThreadInterruptedException)
                    {
                        throw new InvalidOperationException("the assertion of the test");
                    }
                }),
                ("sleeping with a lock", static () =>
                {
                    lock (Taken) Thread.Sleep(Timeout.Infinite);
                }),
                ("calling the product", static () =>
                {
                    while (true) StubRun.Sight!.Call("Shop", 1);
                }),
                ("failing after its own call was cut", static () => FailWhenCut()),
            ];

            static readonly (string Name, Func<Task> Body)[] Asyncs =
            [
                ("awaiting what never comes", static () => new TaskCompletionSource().Task),
                ("an async loop", static async () =>
                {
                    while (true) await Task.Delay(1);
                }),
                ("sleeping before the first await", static () =>
                {
                    Thread.Sleep(Timeout.Infinite);
                    return Task.CompletedTask;
                }),
                ("an async case that ends", static async () => await Task.Delay(1)),
                ("an async case that ends at once", static () => Task.CompletedTask),
                ("an async case that fails", static async () =>
                {
                    await Task.Yield();
                    throw new InvalidOperationException("broken");
                }),
                ("an async case that fails at once", static () => throw new InvalidOperationException("broken")),
                ("failing after the cut, after an await", static async () =>
                {
                    await Task.Yield();
                    FailWhenCut();
                }),
                ("swallowing the cut after an await", static async () =>
                {
                    await Task.Yield();
                    try
                    {
                        while (true) StubRun.Sight!.Call("Shop", 1);
                    }
                    catch (Exception)
                    {
                    }
                }),
                ("failing after the cut of an async poll", static async () =>
                {
                    try
                    {
                        while (true)
                        {
                            StubRun.Sight!.Call("Shop", 1);
                            await Task.Yield();
                        }
                    }
                    catch (Exception)
                    {
                        throw new InvalidOperationException("the assertion of the test");
                    }
                }),
                ("an async case that asks the product and fails", static async () =>
                {
                    await Task.Yield();
                    for (var left = 1000; left > 0; left--) StubRun.Sight!.Call("Shop", 1);
                    throw new InvalidOperationException("broken");
                }),
                ("an async case that asks the product and ends", static async () =>
                {
                    await Task.Yield();
                    for (var left = 1000; left > 0; left--) StubRun.Sight!.Call("Shop", 1);
                }),
                ("an async case whose thread fails", static async () =>
                {
                    await Task.Yield();
                    StubRun.Sight!.Fail(new InvalidOperationException("from a thread"));
                    FailWhenCut();
                }),
            ];

            /// <summary>제품을 끝없이 부르다가, 끊는 예외를 잡아 단언의 실패로 바꾼다.</summary>
            static void FailWhenCut()
            {
                try
                {
                    while (true) StubRun.Sight!.Call("Shop", 1);
                }
                catch (Exception)
                {
                    throw new InvalidOperationException("the assertion of the test");
                }
            }

            static int Main(string[] arguments)
            {
                switch (arguments[0])
                {
                    case "waits": AllWaits(); break;
                    case "ends": Ends(); break;
                    case "paused": Paused(); break;
                    case "woken": Woken(); break;
                    case "full": Full(); break;
                    case "pause": Pause(int.Parse(arguments[1])); break;
                    default: Alone(arguments[0]); break;
                }

                return 0;
            }

            static void AllWaits()
            {
                using (ManualResetEventSlim ready = new())
                {
                    new Thread(() =>
                    {
                        lock (Held)
                            lock (HeldLock)
                            {
                                ready.Set();
                                Thread.Sleep(Timeout.Infinite);
                            }
                    }) { IsBackground = true }.Start();
                    ready.Wait();
                }

                foreach (var id in (string[])["sees the time", "sets a limit", "unknown"]) As(id, () => Told.Say("limit: " + id, LimitOf is null ? "none" : NameOf((TimeSpan)LimitOf.Invoke(null, [StubRun.Sight])!)));

                var slot = Alive.Begin("built");
                using (Endless.Kill(Most, slot)) Thread.Sleep(1);
                Alive.End(slot);

                var next = Neighbor();
                List<Thread> all = [.. Waits.Select(static one => Start(one.Name, () =>
                {
                    Told.Say(one.Name, Case(one.Body));
                    Told.Say(one.Name + ": next", Case(static () =>
                    {
                        Thread.Sleep(1);
                        lock (Free) return;
                    }));
                    Told.Try(one.Name + ": after", static () =>
                    {
                        Thread.Sleep(1);
                        return "awake";
                    });
                }))];
                // 어느 property의 것도 아닌 흐름에서 돈다.
                all.Add(new(static () => Told.Say("failing after the interruption, without a property", Case(static () =>
                {
                    try
                    {
                        Thread.Sleep(Timeout.Infinite);
                    }
                    catch (ThreadInterruptedException)
                    {
                        throw new InvalidOperationException("the assertion of the test");
                    }
                }))));
                all[^1].Start();
                all.Add(Start("a case whose thread fails", static () => Told.Say("a case whose thread fails", Case(static () =>
                {
                    StubRun.Sight!.Fail(new InvalidOperationException("from a thread"));
                    FailWhenCut();
                }))));
                List<Task> later = [.. Asyncs.Select(static one => Task.Run(() => Later(one.Name, one.Body)))];

                var one = Start("one", static () => Told.Say("cut by its ID", Case(Wait, Most * 100)));
                var other = Start("other", static () => Told.Say("cut by its ID later", Case(Wait, Most * 100)));
                Inside.Wait();
                Endless.Cut("nobody");
                Endless.Cut("one");
                one.Join();
                Thread.Sleep(Most / 6);
                Told.Say("the other one is running", other.IsAlive);
                Endless.Cut("other");
                other.Join();

                foreach (var thread in all) thread.Join();
                Task.WaitAll(later);
                Told.Say("the lock of the one that was cut", Monitor.TryEnter(Taken, Most) ? "free" : "taken");
                Volatile.Write(ref isOver, true);
                next.Join();
                Told.Say("neighbor", $"{neighbor} {cases > 20}");

                static void Wait()
                {
                    Inside.Signal();
                    Thread.Sleep(Timeout.Infinite);
                }
            }

            /// <summary>메모리를 다 쓴 케이스가 그것을 예외에 담아 끝난다. 그 다음 케이스는 몇 박동을 돈다: 메모리가 그대로면 한 박동 뒤에 끊긴다.</summary>
            static void Full() => As("full", static () =>
            {
                Told.Say("full", FullKind(Endless.Run(Fill, Most)));
                Told.Say("full: next", Case(static () => Thread.Sleep(Most / 6)));

                static Exception? Fill()
                {
                    List<byte[]> all = [];
                    try
                    {
                        while (true)
                        {
                            all.Add(new byte[1 << 16]);
                            Thread.SpinWait(10_000);
                            StubRun.Sight!.Call("Shop", 1);
                        }
                    }
                    catch (Exception)
                    {
                        return new InvalidOperationException("the assertion of the test") { Data = { ["all"] = all } };
                    }
                }

                static string FullKind(Exception? error) => error is EndlessCaseException { IsFull: true } ? "cut, full" : Kind(error);
            });

            /// <summary>프로세스를 죽일 수 있는 모양 하나. 앞에서 끝난 것 하나와, 함께 도는 이웃 하나가 있다.</summary>
            static void Alone(string shape)
            {
                As("done before", static () => Case(static () => { }));
                var next = Neighbor();
                while (Volatile.Read(ref cases) < 2) Thread.Yield();
                if (shape == "a constructor that does not end")
                    using (Endless.Kill(Most, Alive.Begin(shape))) Thread.Sleep(Timeout.Infinite);

                As(shape, () =>
                {
                    Told.Say("case", Case(BodyOf(shape)));
                    Told.Say("next", Case(static () => Thread.Sleep(1)));
                });
                Volatile.Write(ref isOver, true);
                next.Join();
                Told.Say("neighbor", neighbor);
            }

            static Action BodyOf(string shape) => shape switch
            {
                "waiting for a thread" => static () =>
                {
                    Thread idle = new(static () => Thread.Sleep(Timeout.Infinite)) { IsBackground = true };
                    idle.Start();
                    idle.Join();
                },
                "a loop that calls nothing" => static () =>
                {
                    while (true) { }
                },
                "a loop in a catch" => static () =>
                {
                    try
                    {
                        throw new InvalidOperationException("first");
                    }
                    catch (InvalidOperationException)
                    {
                        while (true) { }
                    }
                },
                "a loop in a finally" => static () =>
                {
                    try
                    {
                    }
                    finally
                    {
                        while (true) { }
                    }
                },
                "a loop that swallows everything" => static () =>
                {
                    while (true)
                        try
                        {
                            while (true) { }
                        }
                        catch
                        {
                        }
                },
                "a wait that swallows everything" => static () =>
                {
                    while (true)
                        try
                        {
                            Thread.Sleep(Timeout.Infinite);
                        }
                        catch
                        {
                        }
                },
                "a retry that swallows everything" => static () =>
                {
                    while (true)
                        try
                        {
                            StubRun.Sight!.Call("Shop", 1);
                        }
                        catch
                        {
                        }
                },
                "a loop that fills a list" => static () =>
                {
                    List<byte[]> all = [];
                    while (true)
                    {
                        all.Add(new byte[1 << 16]);
                        Thread.SpinWait(10_000);
                    }
                },
                _ => throw new ArgumentException(shape),
            };

            /// <summary>끝나는 케이스들. 처음에는 한가할 때, 다음에는 이 프로세스의 다른 스레드들이 모든 코어를 쓸 때 돌린다.</summary>
            static void Ends()
            {
                var count = 1L << 16;
                while (Time(count) < Most / 10) count *= 2;
                (string Name, Action Body)[] all =
                [
                    ("working", () => Work(count)),
                    ("sleeping for a while", static () => Thread.Sleep(Most / 4)),
                    ("waiting for a task that ends", static () => Task.Delay(Most / 4).Wait()),
                    ("allocating", static () =>
                    {
                        for (var left = 2000; left > 0; left--) GC.KeepAlive(new byte[1 << 16]);
                    }),
                    ("calling the product a million times", static () =>
                    {
                        for (var left = 1_000_000; left > 0; left--) StubRun.Sight!.Call("Shop", 1);
                    }),
                ];
                RunAll("quiet: ");
                for (var left = 2 * Environment.ProcessorCount; left > 0; left--)
                    new Thread(static () =>
                    {
                        while (!Volatile.Read(ref isOver)) { }
                    }) { IsBackground = true }.Start();
                RunAll("busy: ");
                Volatile.Write(ref isOver, true);

                // 알려 준 시간은 이 프로세스의 다른 케이스의 한도도 늘리므로 맨 뒤에 본다.
                As("many calls", static () =>
                {
                    Told.Say("ten million calls: unknown", $"{Case(Calls)}, marked as {MarkOf("many calls")}");
                    if (LimitOf is not null)
                    {
                        // 원래 코드에서 이만큼 걸렸다고 알려 준다.
                        typeof(PropertySight).GetProperty("Pace")!.SetValue(StubRun.Sight, Most);
                        typeof(Endless).GetMethod("Learn")!.Invoke(null, [Most]);
                    }

                    Told.Say("ten million calls: known", LimitOf is null ? "none" : $"{Case(Calls, (TimeSpan)LimitOf.Invoke(null, [StubRun.Sight])!)}, marked as {MarkOf("many calls")}");
                });

                static void Calls()
                {
                    for (var left = 10_000_000; left > 0; left--)
                    {
                        StubRun.Sight!.Call("Shop", 1);
                        Thread.SpinWait(1);
                    }
                }

                void RunAll(string prefix)
                {
                    List<Thread> threads = [.. all.Select(one => Start(one.Name, () => Told.Say(prefix + one.Name, Case(one.Body))))];
                    foreach (var thread in threads) thread.Join();
                }

                static TimeSpan Time(long count)
                {
                    var watch = Stopwatch.StartNew();
                    Work(count);
                    return watch.Elapsed;
                }

                static double Work(long count)
                {
                    var sum = 0.0;
                    for (var at = 0L; at < count; at++) sum += Math.Sqrt(at);
                    return sum;
                }
            }

            /// <summary>도는 property의 자리에 적힌 상태. 이 프로세스가 죽으면 CLI가 읽는 것이다.</summary>
            static string MarkOf(string id)
            {
                using FileStream file = new(RunVariables.Get(ResultFormat.StubPlanVariable) + ResultFormat.RunningSuffix, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var place = new byte[ResultFormat.RunningSize];
                while (file.ReadAtLeast(place, place.Length, throwOnEndOfStream: false) == place.Length)
                    if (Encoding.UTF8.GetString(place, 1, place.Length - 1).TrimEnd('\0') == id) return place[0] switch { ResultFormat.RunningNow => "running", ResultFormat.RunningCut => "cut", var state => $"{state}" };
                return "nothing";
            }

            /// <summary>
            /// 케이스 여럿이 함께 끊기는 동안 다른 스레드가 엔진의 표를 쥐고 있다. 엔진은 던져진 예외의 주인을 거기 적으므로 여럿이 예외를 내면 있는 일이다. 그때는 아주 잠깐이라, 끊기는 때와 겹치도록 여기서는 하나가 끝날 때까지 쥔다.
            /// </summary>
            static void Woken()
            {
                if (TableLock() is not { } held)
                {
                    Told.Say("the first one ended", "no table");
                    return;
                }

                // 엔진은 던져지는 예외를 이렇게 듣는다(Refutations). 그 줄이 아직 없는 나무에서도 같은 것을 본다.
                AppDomain.CurrentDomain.FirstChanceException += static (_, e) => StubRun.Observe(e.Exception);
                using CountdownEvent inside = new(8);
                using ManualResetEventSlim ended = new();
                List<Thread> threads = [.. Enumerable.Range(0, inside.InitialCount).Select(at => Start($"woken {at}", () =>
                {
                    var how = Case(() =>
                    {
                        inside.Signal();
                        Thread.Sleep(Timeout.Infinite);
                    });
                    ended.Set();
                    Told.Say("woken", how);
                }))];
                inside.Wait();
                lock (held) ended.Wait();
                Told.Say("the first one ended", "while the table was held");
                foreach (var thread in threads) thread.Join();
            }

            /// <summary>던져진 예외의 주인을 적는 표(StubRun.Thrown)가 안에서 쓰는 잠금. 그런 것이 없으면 null이다.</summary>
            static object? TableLock()
            {
                var table = typeof(StubRun).GetField("Thrown", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
                return table?.GetType().GetField("_lock", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(table) is { } held and not Lock ? held : null;
            }

            /// <summary>케이스가 도는 동안 다른 프로세스가 이 프로세스를 한도보다 오래 멈춰 둔다. 이 프로세스가 CPU를 전혀 얻지 못하는 때다.</summary>
            static void Paused()
            {
                ProcessStartInfo start = new(Environment.ProcessPath!, ["exec", typeof(Program).Assembly.Location, "pause", $"{Environment.ProcessId}"]) { RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true, UseShellExecute = false };
                start.Environment.Remove(ResultFormat.StubPlanVariable);
                using var pauser = Process.Start(start)!;
                pauser.StandardOutput.ReadLine();
                // 박동을 세는 스레드를 먼저 깨워 둔다.
                As("before", static () => Case(static () => Thread.Sleep(Most / 10)));
                var watch = Stopwatch.StartNew();
                As("paused", () => Told.Say("paused", Case(() =>
                {
                    pauser.StandardInput.WriteLine("now");
                    pauser.StandardInput.Flush();
                    pauser.WaitForExit();
                    // 풀려난 뒤에도 몇 박동 더 돈다. 멈춰 있던 동안을 세었으면 여기서 끊긴다.
                    Thread.Sleep(Most / 6);
                })));
                Told.Say("paused for longer than the limit", watch.Elapsed > Most);
            }

            static void Pause(int process)
            {
                using var other = Process.GetProcessById(process);
                var handle = OperatingSystem.IsWindows() ? other.Handle : 0;
                Console.WriteLine("ready");
                Console.ReadLine();
                if (OperatingSystem.IsWindows()) NtSuspendProcess(handle);
                else Signal(process, OperatingSystem.IsMacOS() ? 17 : 19);
                Thread.Sleep(Most * 1.5);
                if (OperatingSystem.IsWindows()) NtResumeProcess(handle);
                else Signal(process, OperatingSystem.IsMacOS() ? 19 : 18);
            }

            [DllImport("ntdll")]
            static extern int NtSuspendProcess(nint process);

            [DllImport("ntdll")]
            static extern int NtResumeProcess(nint process);

            [DllImport("libc", EntryPoint = "kill")]
            static extern int Signal(int process, int signal);

            static string NameOf(TimeSpan limit) => typeof(Endless).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Where(static one => one.IsInitOnly && one.FieldType == typeof(TimeSpan)).FirstOrDefault(one => (TimeSpan)one.GetValue(null)! == limit)?.Name ?? $"{limit}";

            /// <summary>짧은 케이스를 끝까지 이어 돌리는 다른 property.</summary>
            static Thread Neighbor() => Start("neighbor", static () =>
            {
                while (!Volatile.Read(ref isOver))
                {
                    if (Case(static () => Thread.Sleep(1)) is not "ended" and var how) neighbor = how;
                    Interlocked.Increment(ref cases);
                }
            });

            static async Task Never() => await new TaskCompletionSource().Task;

            static async Task Later(string name, Func<Task> body)
            {
                StubRun.Enter(name);
                var sight = StubRun.Sight;
                Told.Say(name, await Once(body));
                Told.Say(name + ": next", await Once(static () => Task.Delay(1)));
                StubRun.Ended(sight);
            }

            /// <summary>비동기 케이스 하나를 엔진이 돌리듯 돌린다(Prop.CheckAsync).</summary>
            static async Task<string> Once(Func<Task> body)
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
                }) { IsBackground = true };
                thread.Start();
                return thread;
            }

            /// <summary>케이스 하나를 엔진이 돌리듯 돌린다. 본문의 예외는 본문이 끝난 모습이다.</summary>
            static string Case(Action body, TimeSpan? most = null) => Kind(Endless.Run(() =>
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
            }, most ?? Most));

            static string Kind(Exception? error) => error switch
            {
                null => "ended",
                EndlessCaseException => "cut",
                _ => $"{error.GetType().Name}: {error.Message}",
            };
        }
        """;

    /// <summary>시계를 읽기만 하는 property와, 제 한도까지 기다릴 수 있는 property(PropertyReach.Limits)를 안다. 그 이름이 아직 없는 나무도 있어 값으로 적는다.</summary>
    static readonly StubPlan Plan = new(false, null, [], new Dictionary<string, PlannedProduct> { ["Shop"] = new(1, [], []) }, [Property("sees the time", PropertyReach.Timed), Property("sets a limit", (PropertyReach)32)]);

    static readonly Lazy<byte[]> Image = new(static () => ChildProgram.Compile("Proofmark.Tests", Program));

    static readonly Lazy<ChildProgram> Waits = Of("waits"), Ends = Of("ends"), Paused = Of("paused"), Woken = Of("woken"), Full = Of("full");

    static readonly Dictionary<string, Lazy<ChildProgram>> Alone = ((string[])[
        "waiting for a thread", "a loop that calls nothing", "a loop in a catch", "a loop in a finally", "a loop that swallows everything", "a wait that swallows everything", "a retry that swallows everything", "a loop that fills a list", "a constructor that does not end",
    ]).ToDictionary(static shape => shape, Of);

    static Lazy<ChildProgram> Of(string argument) => new(() =>
    {
        ChildProgram child = new("Proofmark.Tests", ("Proofmark.Tests", Image.Value), ("Proofmark", ChildProgram.JudgingEngine()));
        var variables = child.Planned(Plan);
        // 목록을 끝없이 늘리는 것을 보느라 이 컴퓨터의 메모리를 다 쓰지 않는다.
        if (argument is "a loop that fills a list" or "full") variables["DOTNET_GCHeapHardLimit"] = "10000000";
        return child.Run(variables, argument);
    });

    static PlannedProperty Property(string id, PropertyReach reach) => new(id, "Shop.Tests", 0x06000001, reach, ReadOnlyDictionary<string, IReadOnlyList<int>>.Empty, []);

    /// <summary>끝나는 케이스는 다른 자식들이 코어를 다 쓰지 않을 때 본다. 바쁘게 하는 일은 그 프로그램이 스스로 한다.</summary>
    [ClassInitialize]
    public static void Start(TestContext context)
    {
        ChildProgram.StartAll([Waits, Woken, Full, .. Alone.Values]);
        ChildProgram.StartAll([Ends, Paused]);
    }

    [ClassCleanup]
    public static void Clean() => ChildProgram.DeleteAll([Waits, Ends, Paused, Woken, Full, .. Alone.Values]);

    /// <summary>
    /// 깨울 수 있는 케이스는 어디서 기다리든 그 자리에서 끊긴다. 그 property의 다음 케이스는 끝까지 돌고, 그 스레드에는 깨운 흔적이 남지 않는다. 깨워도 끝나지 않는 것은 <see cref="Case_that_waking_does_not_end_is_cut_on_Windows_and_ends_the_process_elsewhere"/>가 본다.
    /// </summary>
    [TestMethod]
    [DataRow("sleeping")]
    [DataRow("waiting for a lock")]
    [DataRow("waiting for a Lock object")]
    [DataRow("waiting for a semaphore")]
    [DataRow("waiting for an event")]
    [DataRow("waiting for a light event")]
    [DataRow("waiting for a task")]
    [DataRow("waiting for the result of an async method")]
    [DataRow("waiting for an item")]
    [DataRow("polling")]
    [DataRow("spinning until something happens")]
    [DataRow("sleeping in a catch")]
    [DataRow("sleeping in a finally")]
    [DataRow("catching the interruption")]
    [DataRow("failing after the interruption")]
    [DataRow("sleeping with a lock")]
    [DataRow("calling the product")]
    [DataRow("failing after its own call was cut")]
    public void Case_that_waits_forever_is_cut(string shape)
    {
        Assert.AreEqual("cut", Waits.Value[shape]);
        Assert.AreEqual("ended", Waits.Value[shape + ": next"]);
        Assert.AreEqual("awake", Waits.Value[shape + ": after"]);
    }

    /// <summary>비동기 케이스는 첫 await 앞에서든 뒤에서든 끊긴다. 스스로 끝난 것은 제 모습대로 끝난다.</summary>
    [TestMethod]
    [DataRow("awaiting what never comes", "cut")]
    [DataRow("an async loop", "cut")]
    [DataRow("sleeping before the first await", "cut")]
    [DataRow("an async case that ends", "ended")]
    [DataRow("an async case that ends at once", "ended")]
    [DataRow("an async case that fails", "InvalidOperationException: broken")]
    [DataRow("an async case that fails at once", "InvalidOperationException: broken")]
    public void Async_case_is_cut_only_when_it_does_not_end(string shape, string end) => Assert.AreEqual(end, Waits.Value[shape]);

    /// <summary>
    /// 끊는 예외를 본문이 잡아 단언의 실패로 바꾸거나 삼켜도 끊은 것이다. 첫 await 뒤에서도 그렇다: 실패로 세면, 끝나지 않는 반복 말고는 틀린 답을 알아채지 못하는 약한 property가 증명된다. 그 property의 다음 케이스는 끝까지 돈다.
    /// </summary>
    [TestMethod]
    [DataRow("failing after the cut, after an await")]
    [DataRow("swallowing the cut after an await")]
    [DataRow("failing after the cut of an async poll")]
    public void Async_case_that_hides_its_cut_is_cut(string shape)
    {
        Assert.AreEqual("cut", Waits.Value[shape]);
        Assert.AreEqual("ended", Waits.Value[shape + ": next"]);
    }

    /// <summary>끝나는 비동기 케이스는 제품을 부르고도 제 모습대로 끝난다. 케이스가 띄운 스레드의 예외 때문에 끊은 것은, 첫 await 앞에서든 뒤에서든 그 예외로 끝난다.</summary>
    [TestMethod]
    [DataRow("an async case that asks the product and fails", "InvalidOperationException: broken")]
    [DataRow("an async case that asks the product and ends", "ended")]
    [DataRow("an async case whose thread fails", "InvalidOperationException: from a thread")]
    [DataRow("a case whose thread fails", "InvalidOperationException: from a thread")]
    public void Case_that_was_not_endless_keeps_its_end(string shape, string end) => Assert.AreEqual(end, Waits.Value[shape]);

    /// <summary>어느 property의 것도 아닌 흐름에서 끊은 것도 끊은 것이다.</summary>
    [TestMethod]
    public void Case_without_a_property_is_cut_too() => Assert.AreEqual("cut", Waits.Value["failing after the interruption, without a property"]);

    /// <summary>메모리를 다 써서 끊은 것은 그렇다고 말하고, 끊긴 케이스가 예외에 담아 둔 것까지 놓는다. 놓지 않으면 다음 케이스도 같은 까닭으로 끊긴다.</summary>
    [TestMethod]
    public void Case_that_used_too_much_memory_lets_it_go()
    {
        Assert.AreEqual("cut, full", Full.Value["full"], Full.Value.Said);
        Assert.AreEqual("ended", Full.Value["full: next"], Full.Value.Said);
    }

    /// <summary>끊는 동안에도 다른 property는 돌고, 프로그램은 끝까지 돈다. 도는 것도, 끊은 까닭도 남지 않는다. 그 자리에서 끊을 수 있는 케이스만 함께 돌린다: 끊을 수 없는 것 뒤에 다른 property를 다시 돌리는 일은 CLI가 한다.</summary>
    [TestMethod]
    public void Other_properties_keep_running()
    {
        Assert.AreEqual("ended True", Waits.Value["neighbor"]);
        Assert.AreEqual("free", Waits.Value["the lock of the one that was cut"]);
        Assert.AreEqual(0, Waits.Value.ExitCode, Waits.Value.Said);
        Assert.IsEmpty(Waits.Value.Marks().Running);
    }

    /// <summary>
    /// 끊긴 케이스는, 엔진이 다른 스레드의 예외를 적는 중이어도 기다리지 않고 끝난다. Windows 밖의 .NET은 깨운 스레드의 예외를 기다림의 안쪽 잠금을 쥔 채 던지므로, 엔진이 거기서 기다리면 프로그램 전체가 멈춘다.
    /// Windows에서도 아무도 끝나지 못해, 끊을 수 없는 것으로 보고 프로세스를 끝낸다.
    /// </summary>
    [TestMethod]
    public void Case_is_cut_while_the_engine_notes_the_exception_of_another_thread()
    {
        var child = Woken.Value;
        Assert.AreEqual(0, child.ExitCode, child.Said);
        Assert.AreEqual("while the table was held", child["the first one ended"], "Precondition: the engine notes who threw an exception in a table (StubRun.Thrown).");
        Assert.AreEqual(string.Join(' ', Enumerable.Repeat("cut", 8)), string.Join(' ', child.All.Where(static one => one.Name == "woken").Select(static one => one.Answer)));
        Assert.IsEmpty(child.Marks().Running);
    }

    [TestMethod]
    public void Property_is_cut_by_its_ID()
    {
        Assert.AreEqual("cut", Waits.Value["cut by its ID"]);
        Assert.AreEqual("True", Waits.Value["the other one is running"]);
        Assert.AreEqual("cut", Waits.Value["cut by its ID later"]);
    }

    /// <summary>
    /// 깨워도 끝나지 않는 케이스는 Windows에서만 그 자리에서 끊는다. 다른 운영체제에서는 누구 때문인지 적고 프로세스를 끝낸다. 거기서는 .NET이 다른 스레드가 끝나기를 기다리는 것(Thread.Join)을 깨우지 못하고, 스레드를 억지로 끊다가 프로그램 전체가 멈추기도 한다.
    /// </summary>
    [TestMethod]
    [DataRow("waiting for a thread")]
    [DataRow("a loop that calls nothing")]
    public void Case_that_waking_does_not_end_is_cut_on_Windows_and_ends_the_process_elsewhere(string shape)
    {
        if (OperatingSystem.IsWindows())
        {
            AssertCut(shape);
            return;
        }

        AssertEnded(shape);
        Assert.AreEqual(137, Alone[shape].Value.ExitCode, Alone[shape].Value.Said);
    }

    /// <summary>
    /// 끊거나, 끊을 수 없으면 까닭을 적고 프로세스를 끝낸다. 어느 쪽이든 멈춘 채 남지 않고, 이웃을 탓하지 않는다. Windows에서는 catch와 finally 밖에서 도는 것을 모두 그 자리에서 끊는다.
    /// </summary>
    [TestMethod]
    [DataRow("a loop in a catch", false)]
    [DataRow("a loop in a finally", false)]
    [DataRow("a loop that swallows everything", true)]
    [DataRow("a wait that swallows everything", true)]
    [DataRow("a retry that swallows everything", true)]
    [DataRow("a loop that fills a list", true)]
    [DataRow("a constructor that does not end", false)]
    public void Case_that_cannot_be_cut_ends_the_process_and_leaves_its_ID(string shape, bool isCutOnWindows)
    {
        if ((isCutOnWindows && OperatingSystem.IsWindows()) || Alone[shape].Value.Has("neighbor")) AssertCut(shape);
        else AssertEnded(shape);
    }

    /// <summary>그 케이스만 끊겼다. 같은 property의 다음 케이스도, 이웃도 끝까지 돌았다.</summary>
    static void AssertCut(string shape)
    {
        var child = Alone[shape].Value;
        Assert.AreEqual("cut", child["case"]);
        Assert.AreEqual("ended", child["next"]);
        // 메모리가 넘치면 누가 썼는지 알 수 없어, 그때 느리게 돌던 이웃의 케이스도 함께 끊는다.
        if (shape != "a loop that fills a list" || child["neighbor"] != "cut") Assert.AreEqual("ended", child["neighbor"]);
        Assert.AreEqual(0, child.ExitCode, child.Said);
        var (isDone, running, _) = child.Marks();
        Assert.IsFalse(isDone);
        Assert.IsEmpty(running);
    }

    /// <summary>프로세스가 끝났고, 끊으려던 property의 이름이 남았다. 이웃은 돌고 있었다고만 적혀 있다.</summary>
    static void AssertEnded(string shape)
    {
        var child = Alone[shape].Value;
        Assert.AreNotEqual(0, child.ExitCode, child.Said);
        Assert.IsFalse(child.Has("case"), child.Said);
        var (isDone, running, cut) = child.Marks();
        Assert.IsFalse(isDone);
        Assert.AreEqual(shape, string.Join(", ", cut));
        CollectionAssert.AreEquivalent((string[])[shape, "neighbor"], running, child.Said);
    }

    /// <summary>끝나는 케이스는 끊지 않는다. 이 프로세스의 다른 스레드들이 모든 코어를 쓸 때도 그렇다.</summary>
    [TestMethod]
    [DataRow("quiet: working")]
    [DataRow("quiet: sleeping for a while")]
    [DataRow("quiet: waiting for a task that ends")]
    [DataRow("quiet: allocating")]
    [DataRow("quiet: calling the product a million times")]
    [DataRow("busy: working")]
    [DataRow("busy: sleeping for a while")]
    [DataRow("busy: waiting for a task that ends")]
    [DataRow("busy: allocating")]
    [DataRow("busy: calling the product a million times")]
    public void Case_that_ends_is_not_cut(string shape) => Assert.AreEqual("ended", Ends.Value[shape]);

    /// <summary>
    /// 한 케이스가 제품을 천만 번 부르면 끝나지 않는 반복과 가릴 수 없다. 원래 코드에서 얼마나 걸리는지 모르는 동안은 끊고, 끊었다고 남긴다: 그것은 거부로도 통과로도 세지 않는다. 원래 코드에서도 오래 걸린다고 알려 주면 끝까지 돌게 둔다.
    /// 백만 번 부르는 것은 모를 때도 끊지 않는다(<see cref="Case_that_ends_is_not_cut"/>).
    /// </summary>
    [TestMethod]
    [DataRow("unknown", "cut, marked as cut")]
    [DataRow("known", "ended, marked as running")]
    public void Case_with_very_many_calls_is_cut_until_its_time_on_the_original_code_is_known(string time, string end)
    {
        var said = Ends.Value["ten million calls: " + time];
        if (said is "none") Assert.Inconclusive("This tree cannot be told how long the original code takes.");
        Assert.AreEqual(end, said);
    }

    /// <summary>
    /// 제 한도를 두고 기다릴 수 있는 테스트는 처음에 오래 기다려 준다: 그 한도까지 가야 단언에 닿는다. 시계를 읽기만 하는 테스트는 짧게 기다린다. 어느 쪽인지 모르면 오래 기다린다.
    /// </summary>
    [TestMethod]
    [DataRow("sees the time", "First")]
    [DataRow("sets a limit", "Own")]
    [DataRow("unknown", "Own")]
    public void Test_that_can_set_its_own_limit_is_given_longer(string id, string limit)
    {
        if (Waits.Value["limit: " + id] is "none") Assert.Inconclusive("This tree gives every case the same time.");
        Assert.AreEqual(limit, Waits.Value["limit: " + id]);
    }

    /// <summary>한도는 시계로 세지 않는다. 프로세스가 한도보다 오래 CPU를 얻지 못해도 케이스는 끝까지 돈다.</summary>
    [TestMethod]
    public void Time_without_the_processor_is_not_counted()
    {
        Assert.AreEqual("True", Paused.Value["paused for longer than the limit"]);
        Assert.AreEqual("ended", Paused.Value["paused"]);
    }
}
