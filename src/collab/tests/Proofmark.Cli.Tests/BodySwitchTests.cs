using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 진짜 엔진(BodySwitch)이 한 프로세스에서 제품 메서드를 원래 코드와 틀린 코드 사이로 바꾼다. CLI가 고친 제품과 엔진을 작은 콘솔 프로그램에 함께 두고 본다. 고친 본문만의 시험은 <see cref="EngineStubSwitchTests"/>에 있다.
/// property 하나가 틀린 답을 받는 동안 다른 property와 property가 아닌 코드는 원래 답을 본다. 틀린 답이 새면 맞는 property가 까닭 없이 실패하고, 틀린 답이 닿지 않으면 약한 property와 가릴 수 없다.
/// 제품의 메서드는 저마다 한 일을 제품이 아닌 어셈블리(Paper)에 적는다. 줄의 답은 "돌려준 것 | 한 일"이다.
/// 초안 밖 가정(테스트 에이전트): 틀린 답은 기본값 stub(<see cref="EngineStubs.Default"/>)의 것이다. 답이 없는 메서드의 틀린 코드는 아무 일도 하지 않는 것이다. 문맥이 끊긴 흐름(웹 서버가 처리하는 요청)은 차례인 property의 것이다.
/// </summary>
[TestClass]
public sealed class BodySwitchTests
{
    const string Paper = """
        namespace Paper;

        using System.Collections.Generic;

        public static class Note
        {
            static readonly List<string> Lines = [];

            public static void Write(string line)
            {
                lock (Lines) Lines.Add(line);
            }

            public static string Read()
            {
                lock (Lines)
                {
                    var all = string.Join(", ", Lines);
                    Lines.Clear();
                    return all;
                }
            }
        }
        """;

    const string Shop = """
        namespace Shop;

        using System.Threading;
        using Paper;

        public static class Cart
        {
            public static int Rate
            {
                get
                {
                    Note.Write("rate");
                    return 7;
                }
            }

            public static int Price(int number)
            {
                Note.Write($"price {number}");
                return number * 10;
            }

            public static string Name(int number)
            {
                Note.Write($"name {number}");
                return "item " + number;
            }

            public static T Echo<T>(T value)
            {
                Note.Write($"echo {value}");
                return value;
            }

            /// <summary>제품의 다른 메서드를 부른다.</summary>
            public static int Total(int count)
            {
                var sum = 0;
                for (var number = 1; number <= count; number++) sum += Price(number);
                Note.Write($"total {sum}");
                return sum;
            }

            /// <summary>제품의 다른 메서드를 여러 스레드에서 부른다.</summary>
            public static int Spread(int count)
            {
                var sum = 0;
                System.Threading.Tasks.Parallel.For(0, count, _ => Interlocked.Add(ref sum, Rate));
                Note.Read();
                Note.Write($"spread {sum}");
                return sum;
            }

            public static async Task<int> Later(int number)
            {
                await Task.Yield();
                var price = Price(number);
                Note.Write($"later {price}");
                return price + 1;
            }

            public static async ValueTask<string> LaterStill(int number)
            {
                await Task.Delay(1).ConfigureAwait(false);
                Note.Write($"later still {number}");
                return "item " + number;
            }

            public static bool Find(int number, out string? name, ref int asked, ref string label)
            {
                Note.Write($"find {number}");
                (name, label) = ("item " + number, label + "!");
                asked++;
                return true;
            }

            public static int Refuse(int number)
            {
                Note.Write($"refuse {number}");
                throw new System.InvalidOperationException("no " + number);
            }

            public static void Save(int number) => Note.Write($"save {number}");

            public static void Close(int number) => Note.Write($"close {number}");
        }

        public readonly struct Point(int x)
        {
            readonly int x = x;

            public int Twice()
            {
                Note.Write("twice");
                return x * 2;
            }

            public int X
            {
                get
                {
                    Note.Write("x");
                    return x;
                }
            }
        }

        public sealed class Box<T>(T value)
        {
            readonly T value = value;

            public T Value
            {
                get
                {
                    Note.Write("value");
                    return value;
                }
            }

            public string this[int at]
            {
                get
                {
                    Note.Write($"at {at}");
                    return $"{value} {at}";
                }
            }
        }
        """;

    const string Program = """
        namespace Proofmark.Cli.Tests;

        using System.Collections.Concurrent;
        using System.Collections.Generic;
        using System.IO;
        using System.Linq;
        using System.Text.Json;
        using System.Threading;
        using Paper;
        using Shop;

        static class Program
        {
            static readonly TextWriter Out = TextWriter.Synchronized(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });

            static readonly (string, int) Price = At("Price"), Name = At("Name"), Close = At("Close");

            static readonly WrongCode? Original = null;

            /// <summary>앱의 준비(픽스처)가 띄운 스레드에 시키는 일.</summary>
            static readonly BlockingCollection<TaskCompletionSource<int>> Orders = [];

            static readonly (string Name, Func<object?> Call)[] Shapes =
            [
                ("a method", static () => Cart.Price(5)), ("a method that returns text", static () => Cart.Name(5)), ("a generic method", static () => Cart.Echo(5)), ("a generic method of text", static () => Cart.Echo("a")),
                ("a static property", static () => Cart.Rate), ("a method of a struct", static () => new Point(5).Twice()), ("a property of a struct", static () => new Point(5).X), ("a property of a generic class", static () => new Box<int>(5).Value),
                ("a property of a generic class of text", static () => new Box<string>("a").Value), ("an indexer", static () => new Box<int>(5)[1]), ("a method that calls others", static () => Cart.Total(3)),
                ("a method that calls others on threads", static () => Cart.Spread(50)), ("an async method", static () => Cart.Later(5).GetAwaiter().GetResult()), ("an async method with a ValueTask", static () => Cart.LaterStill(5).AsTask().GetAwaiter().GetResult()),
                ("ref and out", static () =>
                {
                    var (asked, label) = (7, "mine");
                    var isFound = Cart.Find(5, out var name, ref asked, ref label);
                    return $"{isFound} {name ?? "null"} {asked} {label}";
                }),
                ("a method after one that throws", static () =>
                {
                    var first = "";
                    try
                    {
                        first = $"{Cart.Refuse(5)}";
                    }
                    catch (InvalidOperationException error)
                    {
                        first = error.Message;
                    }

                    return $"{first}, {Cart.Price(5)}";
                }),
                ("a method without an answer", static () =>
                {
                    Cart.Save(5);
                    return "done";
                }),
                ("a method that lets go", static () =>
                {
                    Cart.Close(5);
                    return "done";
                }),
            ];

            /// <summary>제품을 부르는 흐름들. 부른 값을 모두 돌려준다.</summary>
            static readonly (string Name, Func<IEnumerable<int>> Call)[] Flows =
            [
                ("the same thread", static () => [Cart.Price(5)]),
                ("a new thread", static () => OnThread(static thread => thread.Start())),
                ("Task.Run", static () => [Task.Run(static () => Cart.Price(5)).Result]),
                ("a long-running task", static () => [Task.Factory.StartNew(static () => Cart.Price(5), default, TaskCreationOptions.LongRunning, TaskScheduler.Default).Result]),
                ("the thread pool", static () =>
                {
                    TaskCompletionSource<int> done = new();
                    ThreadPool.QueueUserWorkItem(_ => done.SetResult(Cart.Price(5)));
                    return [done.Task.Result];
                }),
                ("a timer", static () =>
                {
                    TaskCompletionSource<int> done = new();
                    using Timer timer = new(_ => done.TrySetResult(Cart.Price(5)), null, 1, Timeout.Infinite);
                    return [done.Task.Result];
                }),
                ("Parallel.For", static () =>
                {
                    var all = new int[64];
                    Parallel.For(0, all.Length, at => all[at] = Cart.Price(5));
                    return all;
                }),
                ("a parallel query", static () => Enumerable.Range(0, 64).AsParallel().Select(static _ => Cart.Price(5)).ToArray()),
                ("after awaits", static () => AfterAwaits().GetAwaiter().GetResult()),
                ("tasks inside tasks", static () => Task.WhenAll(Enumerable.Range(0, 8).Select(static _ => Task.Run(static async () =>
                {
                    await Task.Yield();
                    return await Task.Run(static () => Cart.Price(5)).ConfigureAwait(false);
                }))).Result),
            ];

            static void Main()
            {
                BodySwitch.Watch();
                new Thread(static () =>
                {
                    foreach (var order in Orders.GetConsumingEnumerable()) order.SetResult(Cart.Price(5));
                }) { IsBackground = true }.Start();
                foreach (var (name, code, way) in ((string, WrongCode?, int)[])[
                    ("original", null, ResultFormat.WayOriginal), ("blank", WrongCode.Only(Price), ResultFormat.WayBlank), ("wrong answer", WrongCode.Only(Price), ResultFormat.WaySwapped), ("kept", WrongCode.Only(Price), ResultFormat.WayKept),
                    ("original again", null, ResultFormat.WayOriginal)])
                {
                    BodySwitch.Use(code, way);
                    Try($"program, {name}", static () => Did(static () => Cart.Price(5)));
                    Try($"program, {name}: another method", static () => Did(static () => Cart.Name(5)));
                }

                BodySwitch.Pair();
                foreach (var (name, call) in Shapes) Try("outside before: " + name, () => Did(call));
                using (BodySwitch.Share())
                {
                    foreach (var (name, call) in Shapes)
                    {
                        In("all", WrongCode.All, () => Try("wrong: " + name, () => Did(call)));
                        In("none", Original, () => Try("original: " + name, () => Did(call)));
                        In("kept", WrongCode.All, () => Try("kept: " + name, () => Did(call)), ResultFormat.WayKept);
                        Try("outside: " + name, () => Did(call));
                    }

                    In("only", WrongCode.Only(Price), static () =>
                    {
                        Try("only the inner one is wrong", static () => Did(static () => Cart.Total(3)));
                        Try("another method", static () => Did(static () => Cart.Name(5)));
                    });
                    In("whole", WrongCode.All.With([Close]), static () => Try("one that lets go, added", static () => Did(static () =>
                    {
                        Cart.Close(5);
                        return "done";
                    })));

                    foreach (var (name, flow) in Flows)
                    {
                        In("all", WrongCode.All, () => Try("wrong in: " + name, () => Distinct(flow)));
                        In("none", Original, () => Try("original in: " + name, () => Distinct(flow)));
                        Try("outside in: " + name, () => Distinct(flow));
                    }

                    Try("mistakes of properties at the same time", static () => Together());
                    Try("mistakes of properties that change in turn", static () => InTurn());
                }

                // 한 번에 하나만 도는 때: 문맥이 끊긴 흐름은 차례인 것의 것이고, 앱의 준비에서 이어진 흐름은 아니다.
                foreach (var code in (WrongCode?[])[WrongCode.All, null, WrongCode.All])
                {
                    var before = StubRun.Enter("held");
                    BodySwitch.Holder = StubRun.Sight;
                    BodySwitch.Wear(StubRun.Sight!, code, ResultFormat.WaySwapped, staged: true);
                    var kind = code is null ? "original" : "wrong";
                    Try("on stage, " + kind, static () => Did(static () => Cart.Price(5)));
                    Try("a detached flow, " + kind, static () => Distinct(static () => OnThread(static thread => thread.UnsafeStart())));
                    Try("a thread of the setup, " + kind, static () => Distinct(static () =>
                    {
                        TaskCompletionSource<int> order = new();
                        Orders.Add(order);
                        return [order.Task.Result];
                    }));
                    BodySwitch.Holder = null;
                    StubRun.Leave(before);
                }

                Try("outside at last", static () => Did(static () => Cart.Price(5)));
            }

            static (string, int) At(string method) => ("Shop", typeof(Cart).GetMethod(method)!.MetadataToken & 0xFFFFFF);

            /// <summary>엔진이 property 하나를 돌리듯: 제 자리에 들어가 제 코드를 입고, 나온다.</summary>
            static void In(string id, WrongCode? code, Action body, int way = ResultFormat.WaySwapped)
            {
                var before = StubRun.Enter(id);
                try
                {
                    BodySwitch.Wear(StubRun.Sight!, code, way, staged: false);
                    body();
                }
                finally
                {
                    StubRun.Leave(before);
                }
            }

            static List<int> OnThread(Action<Thread> start)
            {
                List<int> all = [];
                Thread thread = new(() => all.Add(Cart.Price(5)));
                start(thread);
                thread.Join();
                return all;
            }

            static async Task<IEnumerable<int>> AfterAwaits()
            {
                List<int> all = [Cart.Price(5)];
                await Task.Yield();
                all.Add(Cart.Price(5));
                await Task.Delay(1).ConfigureAwait(false);
                all.Add(Cart.Price(5));
                await foreach (var one in Each()) all.Add(one);
                return all;

                static async IAsyncEnumerable<int> Each()
                {
                    await Task.Yield();
                    yield return Cart.Price(5);
                }
            }

            /// <summary>property 여덟이 저마다 제 코드를 입고 함께 돈다. 그동안 property가 아닌 코드도 돈다.</summary>
            static object Together()
            {
                var mistakes = 0;
                using Barrier meet = new(9);
                List<Thread> threads = [.. Enumerable.Range(0, 8).Select(at => new Thread(() => In($"together {at}", (at % 4) switch { 0 => WrongCode.Only(Price), 1 => null, 2 => WrongCode.Only(Name), _ => WrongCode.All }, () =>
                {
                    meet.SignalAndWait();
                    for (var round = 0; round < 300; round++)
                    {
                        if (Cart.Price(5) != (at % 4 is 0 or 3 ? 0 : 50)) Interlocked.Increment(ref mistakes);
                        if (Cart.Name(5) == "item 5" != at % 4 is 0 or 1) Interlocked.Increment(ref mistakes);
                    }
                })))];
                foreach (var thread in threads) thread.Start();
                meet.SignalAndWait();
                for (var round = 0; round < 300; round++)
                    if (Cart.Price(5) != 50 || Cart.Name(5) != "item 5") Interlocked.Increment(ref mistakes);
                foreach (var thread in threads) thread.Join();
                Note.Read();
                return mistakes;
            }

            /// <summary>property 넷이 함께 돌면서, 사례마다 원래 코드와 틀린 코드를 번갈아 입는다.</summary>
            static object InTurn()
            {
                var mistakes = 0;
                using Barrier meet = new(4);
                List<Thread> threads = [.. Enumerable.Range(0, 4).Select(at => new Thread(() =>
                {
                    meet.SignalAndWait();
                    for (var round = at; round < 300 + at; round++)
                        In($"in turn {at}", round % 2 == 0 ? null : WrongCode.Only(Price), () =>
                        {
                            if (Cart.Price(5) != (round % 2 == 0 ? 50 : 0)) Interlocked.Increment(ref mistakes);
                        });
                }))];
                foreach (var thread in threads) thread.Start();
                foreach (var thread in threads) thread.Join();
                Note.Read();
                return mistakes;
            }

            static object Distinct(Func<IEnumerable<int>> flow)
            {
                var all = string.Join(' ', flow().Distinct().Order());
                Note.Read();
                return all;
            }

            static object Did(Func<object?> call)
            {
                Note.Read();
                var answer = call();
                return $"{answer ?? "null"} | {Note.Read()}";
            }

            static void Try(string name, Func<object?> work)
            {
                object? answer;
                try
                {
                    answer = work();
                }
                catch (Exception error)
                {
                    answer = $"{error.GetType().Name}: {error.Message}";
                }

                Out.WriteLine($"{name}\t{JsonEncodedText.Encode($"{answer}")}");
            }
        }
        """;

    /// <summary>프로그램이 말한 것. 같은 이름을 두 번 말하면 이어 붙인다.</summary>
    static readonly Lazy<(Dictionary<string, string> Answers, string Said)> Run = new(static () =>
    {
        var paper = StubbedProduct.Compile("Paper", Paper);
        var shop = StubbedProduct.Compile("Shop", Shop, references: paper);
        var root = Directory.CreateTempSubdirectory("proofmark-switch-").FullName;
        try
        {
            string At(string name) => Path.Combine(root, name);
            File.WriteAllBytes(At("Paper.dll"), paper);
            File.WriteAllBytes(At("Shop.dll"), StubbedProduct.StubsOf(shop)[EngineStubs.Default]);
            File.WriteAllBytes(At("Proofmark.Cli.Tests.dll"), Compile(paper, shop));
            File.Copy(typeof(Prop).Assembly.Location, At("Proofmark.dll"));
            File.WriteAllText(At("Proofmark.Cli.Tests.runtimeconfig.json"), $$"""
                {
                  "runtimeOptions": { "framework": { "name": "Microsoft.NETCore.App", "version": "{{Environment.Version.ToString(3)}}" } }
                }
                """);
            File.WriteAllText(At("plan.json"), PlanOf(shop));
            var (exitCode, stdout, errors) = Harness.Process("dotnet", ["exec", At("Proofmark.Cli.Tests.dll")], new Dictionary<string, string?> { [ResultFormat.StubVariable] = "0", [ResultFormat.StubPlanVariable] = At("plan.json") }, root);
            var text = Encoding.UTF8.GetString(stdout);
            var answers = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimEnd('\r').Split('\t')).Where(static line => line.Length == 2)
                .GroupBy(static line => line[0], static line => JsonDocument.Parse($"\"{line[1]}\"").RootElement.GetString()!, StringComparer.Ordinal).ToDictionary(static group => group.Key, static group => string.Join(" / ", group), StringComparer.Ordinal);
            return (answers, $"The program ended with {exitCode}.\n{text}\n{errors}");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    });

    static string Of(string name) => Run.Value.Answers.TryGetValue(name, out var answer) ? answer : throw new AssertFailedException($"The program did not tell '{name}'.\n{Run.Value.Said}");

    static byte[] Compile(params byte[][] references)
    {
        var compiled = Sample.Compilation([("/repo/Program.cs", Program)], "Proofmark.Cli.Tests", references.Select(static one => MetadataReference.CreateFromImage(one)));
        // 이 시험의 어셈블리는 이름이 같아 참조할 수 없다.
        compiled = compiled.WithReferences(compiled.References.Where(static one => Path.GetFileNameWithoutExtension(one.Display) != "Proofmark.Cli.Tests")).WithOptions(compiled.Options.WithOutputKind(OutputKind.ConsoleApplication));
        using var image = new MemoryStream();
        var emitted = compiled.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    }

    /// <summary>제품 하나의 메서드 수와, 놓는 메서드(Close)를 적은 계획.</summary>
    static string PlanOf(byte[] product)
    {
        using var pe = new PEReader(new MemoryStream(product));
        var reader = pe.GetMetadataReader();
        var close = MetadataTokens.GetRowNumber(reader.MethodDefinitions.Single(one => reader.StringComparer.Equals(reader.GetMethodDefinition(one).Name, "Close")));
        return $$"""{ "single": false, "without": [], "products": { "Shop": { "methods": {{reader.MethodDefinitions.Count}}, "objects": [], "ends": [{{close}}] } }, "properties": [] }""";
    }

    /// <summary>프로그램 전체를 틀린 코드로 두었다가 되돌린다. 비운 메서드는 아무 일도 하지 않고, 답만 틀린 메서드는 원래 일을 하고, 대조는 원래 답까지 준다. 바꾸지 않은 메서드는 늘 그대로다.</summary>
    [TestMethod]
    [DataRow("original", "50 | price 5")]
    [DataRow("blank", "0 | ")]
    [DataRow("wrong answer", "0 | price 5")]
    [DataRow("kept", "50 | price 5")]
    [DataRow("original again", "50 | price 5")]
    public void Whole_program_changes_its_code(string name, string answer)
    {
        Assert.AreEqual(answer, Of("program, " + name));
        Assert.AreEqual("item 5 | name 5", Of($"program, {name}: another method"));
    }

    /// <summary>
    /// 틀린 코드를 입은 property만 틀린 답을 받는다. 원래 코드를 입은 property, 대조를 입은 property, property가 아닌 코드는 같은 때에 원래 답을 본다. 틀린 답을 주는 메서드도 원래 일을 하고, 그 안에서 부른 다른 제품 메서드는 원래
    /// 답을 준다. ref와 out 인자는 부르기 전의 값과 빈 값이다.
    /// </summary>
    [TestMethod]
    [DataRow("a method", "50 | price 5", "0 | price 5")]
    [DataRow("a method that returns text", "item 5 | name 5", " | name 5")]
    [DataRow("a generic method", "5 | echo 5", "0 | echo 5")]
    [DataRow("a generic method of text", "a | echo a", "null | echo a")]
    [DataRow("a static property", "7 | rate", "0 | rate")]
    [DataRow("a method of a struct", "10 | twice", "0 | twice")]
    [DataRow("a property of a struct", "5 | x", "0 | x")]
    [DataRow("a property of a generic class", "5 | value", "0 | value")]
    [DataRow("a property of a generic class of text", "a | value", "null | value")]
    [DataRow("an indexer", "5 1 | at 1", " | at 1")]
    [DataRow("a method that calls others", "60 | price 1, price 2, price 3, total 60", "0 | price 1, price 2, price 3, total 60")]
    [DataRow("a method that calls others on threads", "350 | spread 350", "0 | spread 350")]
    [DataRow("an async method", "51 | price 5, later 50", "0 | price 5, later 50")]
    [DataRow("an async method with a ValueTask", "item 5 | later still 5", " | later still 5")]
    [DataRow("ref and out", "True item 5 8 mine! | find 5", "False null 7 mine | find 5")]
    [DataRow("a method after one that throws", "no 5, 50 | refuse 5, price 5", "0, 0 | refuse 5, price 5")]
    [DataRow("a method without an answer", "done | save 5", "done | ")]
    [DataRow("a method that lets go", "done | close 5", "done | close 5")]
    public void Only_the_property_that_wears_the_wrong_code_gets_its_answer(string name, string original, string wrong)
    {
        foreach (var who in (string[])["outside before", "original", "kept", "outside"]) Assert.AreEqual(original, Of($"{who}: {name}"), who);
        Assert.AreEqual(wrong, Of("wrong: " + name));
    }

    /// <summary>메서드 하나만 틀리면, 제품 안에서 그것을 부르는 온전한 메서드도 틀린 답을 받는다.</summary>
    [TestMethod]
    public void Method_that_is_wrong_is_wrong_for_every_caller()
    {
        Assert.AreEqual("0 | price 1, price 2, price 3, total 0", Of("only the inner one is wrong"));
        Assert.AreEqual("item 5 | name 5", Of("another method"));
        Assert.AreEqual("done | ", Of("one that lets go, added"));
    }

    /// <summary>property에서 갈라진 흐름도 그 property의 것이다.</summary>
    [TestMethod]
    [DataRow("the same thread")]
    [DataRow("a new thread")]
    [DataRow("Task.Run")]
    [DataRow("a long-running task")]
    [DataRow("the thread pool")]
    [DataRow("a timer")]
    [DataRow("Parallel.For")]
    [DataRow("a parallel query")]
    [DataRow("after awaits")]
    [DataRow("tasks inside tasks")]
    public void Flow_that_leaves_a_property_keeps_its_code(string name)
    {
        Assert.AreEqual("0", Of("wrong in: " + name));
        Assert.AreEqual("50", Of("original in: " + name));
        Assert.AreEqual("50", Of("outside in: " + name));
    }

    [TestMethod]
    public void Properties_that_run_at_the_same_time_see_their_own_code()
    {
        Assert.AreEqual("0", Of("mistakes of properties at the same time"));
        Assert.AreEqual("0", Of("mistakes of properties that change in turn"));
    }

    /// <summary>한 번에 하나만 도는 때에, 실행 문맥을 끊은 흐름은 차례인 property의 것이다. 앱의 준비가 띄운 스레드는 그때도 원래 답을 본다. 차례가 끝나면 모두 원래 코드다.</summary>
    [TestMethod]
    public void Flow_without_a_context_belongs_to_the_one_on_stage()
    {
        Assert.AreEqual("0 | price 5 / 0 | price 5", Of("on stage, wrong"));
        Assert.AreEqual("50 | price 5", Of("on stage, original"));
        Assert.AreEqual("0 / 0", Of("a detached flow, wrong"));
        Assert.AreEqual("50", Of("a detached flow, original"));
        Assert.AreEqual("50 / 50", Of("a thread of the setup, wrong"));
        Assert.AreEqual("50", Of("a thread of the setup, original"));
        Assert.AreEqual("50 | price 5", Of("outside at last"));
    }
}
