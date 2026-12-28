using System.Reflection;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 고친 제품에는 원래 본문도 남아 있고, 메서드가 시작할 때마다 스위치가 할 일을 고른다(<see cref="ResultFormat.SwitchType"/>). 같은 DLL을 원래, 대조, 답 바꾸기, 비우기로 돌려 고치지 않은 DLL과 견준다.
/// 엔진은 작은 것을 쓴다(<see cref="StubbedProduct"/>).
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>답은 반환값과 ref, out 인자와 예외다. 필드에 남은 것, 인자로 받은 객체에 한 일, 구조체가 제 필드(this)를 고친 것은 답이 아니라 한 일이므로 답 바꾸기에서도 남는다.</item>
/// <item>고치지 않은 DLL과 같다는 것은 반환값, 인자, 상태, 예외의 형식과 말이 같다는 뜻이다. 걸린 시간과 스택 추적의 줄은 견주지 않는다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubSwitchTests
{
    static readonly ProductBuild[] AllBuilds = [ProductBuild.Debug, ProductBuild.Release, ProductBuild.RuntimeAsync];

    /// <summary>컴파일한 제품과 그 stub들. 시험들이 나눠 쓴다.</summary>
    sealed record Built(byte[] Product, IReadOnlyDictionary<string, byte[]> Stubs)
    {
        public static Lazy<Built> Of(string assembly, string source, ProductBuild build) => new(() =>
        {
            var product = StubbedProduct.Compile(assembly, source, build);
            return new(product, StubbedProduct.StubsOf(product));
        });
    }

    // ---- 온갖 모양 ----

    /// <summary>큰 제품은 빌드 두 가지로만 본다. 런타임이 async를 맡는 빌드는 최적화한 빌드이기도 하다.</summary>
    static readonly Dictionary<ProductBuild, Lazy<Built>> Shapes = new[] { ProductBuild.Debug, ProductBuild.RuntimeAsync }.ToDictionary(b => b, b => Built.Of("Shapes", StubbedShapes.Product, b));

    static readonly Lazy<byte[]> ShapesDriver = new(() => StubbedProduct.Compile("Driving", StubbedShapes.Driver, references: Shapes[ProductBuild.Debug].Value.Product));

    /// <summary>고치지 않은 DLL의 걸음들. 시험들의 기준이다.</summary>
    static readonly Dictionary<ProductBuild, Lazy<string[]>> Unchanged = Shapes.ToDictionary(s => s.Key, s => new Lazy<string[]>(() => Steps(new(s.Value.Value.Product, ShapesDriver.Value))));

    static string[] Steps(StubbedProduct product)
    {
        using (product) return (string[])product.Call("Driving.Drive", "Run")!;
    }

    /// <summary>원래 본문을 고르면(묻지 않고 정하든, 메서드마다 묻든) 고치지 않은 DLL과 같고, 모든 부름을 대조로 돌려도 같다.</summary>
    [TestMethod]
    [DataRow(ProductBuild.Debug, EngineStubs.Default)]
    [DataRow(ProductBuild.Debug, EngineStubs.Negative)]
    [DataRow(ProductBuild.RuntimeAsync, EngineStubs.Default)]
    public void Every_shape_runs_as_before_when_original_or_kept(ProductBuild build, string stub)
    {
        var image = Shapes[build].Value.Stubs[stub];
        var expected = Unchanged[build].Value;
        Assert.IsGreaterThan(90, expected.Length);
        Same("original, not asked", new(image, ShapesDriver.Value) { Mode = ResultFormat.ModeOriginal });
        Same("original, asked", new(image, ShapesDriver.Value));
        Same("kept", new(image, ShapesDriver.Value) { KeepsEveryCall = true });

        void Same(string way, StubbedProduct product)
        {
            var actual = Steps(product);
            CollectionAssert.AreEqual(expected, actual, way + ":\n" + string.Join("\n", expected.Zip(actual).Where(l => l.First != l.Second).Select(l => $"  expected {l.First}\n  actual   {l.Second}")));
        }
    }

    /// <summary>어떤 모양이든 붙인 본문은 런타임이 받아들이는 IL이다. 틀린 답 때문에 부르는 쪽이 실패할 수는 있지만, 프로그램이 깨졌다는 예외는 없다.</summary>
    [TestMethod]
    [DataRow(ProductBuild.Debug, EngineStubs.Default)]
    [DataRow(ProductBuild.Debug, EngineStubs.Negative)]
    [DataRow(ProductBuild.RuntimeAsync, EngineStubs.Default)]
    public void No_shape_breaks_when_blank_or_swapped(ProductBuild build, string stub)
    {
        string[] broken =
        [
            nameof(InvalidProgramException), nameof(BadImageFormatException), nameof(TypeLoadException), nameof(TypeInitializationException), nameof(MissingMethodException), nameof(MissingFieldException),
            nameof(MethodAccessException), nameof(FieldAccessException), nameof(EntryPointNotFoundException), nameof(FileNotFoundException), nameof(FileLoadException), nameof(InvalidCastException),
            nameof(ArrayTypeMismatchException), nameof(AccessViolationException), nameof(NotSupportedException),
        ];
        foreach (var way in (int[])[ResultFormat.WayBlank, ResultFormat.WaySwapped])
        {
            var lines = Steps(new(Shapes[build].Value.Stubs[stub], ShapesDriver.Value) { Way = _ => way });
            Assert.IsEmpty(lines.Where(line => broken.Any(b => line.Contains($" ! {b}:", StringComparison.Ordinal))), $"way {way}");
            Assert.AreNotEqual(string.Join("\n", Unchanged[build].Value), string.Join("\n", lines), $"way {way} changes the answers.");
        }
    }

    // ---- 답과 한 일 ----

    /// <summary>본문이 하는 일을 볼 수 있는 제품. 상태는 모두 필드다: 속성으로 읽으면 그 속성의 본문도 함께 바뀐다. <c>outside</c>는 제품 밖(서버, 파일)이 받은 것이다.</summary>
    const string Till = """
        namespace Shop;

        using System.Collections.Generic;

        public sealed class Till
        {
            readonly List<string> outside;
            public int Count;
            public readonly List<string> Lines = [];

            public Till(List<string> outside) => this.outside = outside;

            public int Next { get { outside.Add("next"); return ++Count; } }

            public static int operator +(Till till, int price) { till.outside.Add("plus " + price); return till.Count += price; }

            public int Add(int price, ref int tries, out string receipt)
            {
                Count += price;
                Lines.Add("added " + price);
                outside.Add("sent " + price);
                tries++;
                receipt = "r" + price;
                return Count;
            }

            public int Refuse(int price, ref int tries)
            {
                Count += price;
                outside.Add("asked " + price);
                tries++;
                throw new InvalidOperationException("no " + price);
            }

            public T Pass<T>(T item, ref T last)
            {
                Count++;
                outside.Add("passed " + item);
                last = item;
                return item;
            }

            public async Task<int> AddLater(int price)
            {
                Count += price;
                await Task.Yield();
                Lines.Add("added " + price);
                outside.Add("sent " + price);
                return Count;
            }

            public async Task<int> RefuseLater(int price)
            {
                Count += price;
                await Task.Yield();
                outside.Add("asked " + price);
                throw new InvalidOperationException("no " + price);
            }

            public async ValueTask<int> AddSoon(int price)
            {
                await Task.Yield();
                outside.Add("sent " + price);
                return Count += price;
            }
        }

        public interface ICounter
        {
            int Step();
            int Twice() { Step(); return Step() * 10; }
        }

        public sealed class Counter : ICounter
        {
            public int Steps;
            public int Step() => ++Steps;
        }

        public struct Meter
        {
            public int Reads;
            public int Read() => ++Reads * 10;
        }

        public sealed class Shelf<T>
        {
            public readonly List<T> Items = [];
            public int Put(T item) { Items.Add(item); return Items.Count; }
        }
        """;

    /// <summary>제품을 부르고, 부름마다 이름, 답(반환값, ref와 out 인자, 예외), 한 일(제품의 상태와 바깥이 받은 것)을 적는 쪽.</summary>
    const string TillDriver = """
        namespace Driving;

        using System.Collections.Generic;
        using Shop;

        public static class Visits
        {
            public static string[][] Run()
            {
                List<string[]> seen = [];
                See("ref and out", (till, outside) => { var tries = 7; var answer = till.Add(5, ref tries, out var receipt); return $"{answer} {tries} '{receipt}'"; });
                See("two calls", (till, outside) => { var tries = 7; return $"{till.Add(5, ref tries, out _)} {till.Add(6, ref tries, out _)} {tries}"; });
                See("exception", (till, outside) => { var tries = 7; return $"{till.Refuse(5, ref tries)} {tries}"; });
                See("after an exception", (till, outside) => { var tries = 7; try { till.Refuse(5, ref tries); } catch (InvalidOperationException) { } return $"{till.Next} {tries}"; });
                See("generic of a class", (till, outside) => { var last = "old"; return $"'{till.Pass("new", ref last)}' {last}"; });
                See("generic of a struct", (till, outside) => { var last = 1; return $"{till.Pass(3, ref last)} {last}"; });
                See("generic type", (till, outside) => { Shelf<string> shelf = new(); var answer = shelf.Put("a"); outside.Add("items " + shelf.Items.Count); return $"{answer}"; });
                See("default interface body", (till, outside) => { Counter counter = new(); var answer = ((ICounter)counter).Twice(); outside.Add("steps " + counter.Steps); return $"{answer}"; });
                See("struct", (till, outside) => { Meter meter = new(); var answer = $"{meter.Read()} {meter.Read()}"; outside.Add("reads " + meter.Reads); return answer; });
                See("property", (till, outside) => $"{till.Next}");
                See("operator", (till, outside) => $"{till + 5}");
                See("async", (till, outside) => $"{Wait(till.AddLater(5))}");
                See("async exception", (till, outside) => $"{Wait(till.RefuseLater(5))}");
                See("value task", (till, outside) => $"{Wait(till.AddSoon(5).AsTask())}");
                return [.. seen];

                void See(string name, Func<Till, List<string>, string> visit)
                {
                    List<string> outside = [];
                    Till till = new(outside);
                    string answer;
                    try { answer = visit(till, outside); }
                    catch (Exception e) { answer = e.GetType().Name + ": " + e.Message; }
                    seen.Add([name, answer, $"{till.Count} [{string.Join(", ", till.Lines)}] [{string.Join(", ", outside)}]"]);
                }

                static int Wait(Task<int> task) => task.WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            }
        }
        """;

    /// <summary>부름마다 원래의 답과 한 일, 두 stub의 답, 본문이 돌지 않았을 때의 상태.</summary>
    static readonly (string Visit, string Answer, string Effects, string Zero, string Minus, string Untouched)[] Visits =
    [
        ("ref and out", "5 8 'r5'", "5 [added 5] [sent 5]", "0 7 ''", "-1 7 ''", "0 [] []"),
        ("two calls", "5 11 9", "11 [added 5, added 6] [sent 5, sent 6]", "0 0 7", "-1 -1 7", "0 [] []"),
        ("exception", "InvalidOperationException: no 5", "5 [] [asked 5]", "0 7", "-1 7", "0 [] []"),
        ("after an exception", "6 8", "6 [] [asked 5, next]", "0 7", "-1 7", "0 [] []"),
        ("generic of a class", "'new' new", "1 [] [passed new]", "'' old", "'' old", "0 [] []"),
        ("generic of a struct", "3 3", "1 [] [passed 3]", "0 1", "0 1", "0 [] []"),
        ("generic type", "1", "0 [] [items 1]", "0", "-1", "0 [] [items 0]"),
        ("default interface body", "20", "0 [] [steps 2]", "0", "-1", "0 [] [steps 0]"),
        ("struct", "10 20", "0 [] [reads 2]", "0 0", "-1 -1", "0 [] [reads 0]"),
        ("property", "1", "1 [] [next]", "0", "-1", "0 [] []"),
        ("operator", "5", "5 [] [plus 5]", "0", "-1", "0 [] []"),
        ("async", "5", "5 [added 5] [sent 5]", "0", "-1", "0 [] []"),
        ("async exception", "InvalidOperationException: no 5", "5 [] [asked 5]", "0", "-1", "0 [] []"),
        ("value task", "5", "5 [] [sent 5]", "0", "-1", "0 [] []"),
    ];

    static readonly Dictionary<ProductBuild, Lazy<Built>> Tills = AllBuilds.ToDictionary(b => b, b => Built.Of("Till", Till, b));
    static readonly Lazy<byte[]> Visitor = new(() => StubbedProduct.Compile("Driving", TillDriver, references: Tills[ProductBuild.Debug].Value.Product));

    /// <summary>모든 부름의 답과 한 일이 <paramref name="expected"/>인가. 빌드와 stub마다 본다.</summary>
    static void AssertVisits(int way, Func<(string Visit, string Answer, string Effects, string Zero, string Minus, string Untouched), string, (string Answer, string Effects)> expected)
    {
        List<string> wrong = [];
        foreach (var build in AllBuilds)
        {
            foreach (var (stub, image) in Tills[build].Value.Stubs)
            {
                using StubbedProduct product = new(image, Visitor.Value) { Way = _ => way };
                var seen = ((string[][])product.Call("Driving.Visits", "Run")!).ToDictionary(v => v[0], v => (Answer: v[1], Effects: v[2]));
                foreach (var row in Visits)
                    if (seen[row.Visit] != expected(row, stub)) wrong.Add($"{build}, {stub}, {row.Visit}: expected {expected(row, stub)}, got {seen[row.Visit]}");
            }
        }

        Assert.IsEmpty(wrong, string.Join("\n", wrong));
    }

    /// <summary>표의 원래 답과 한 일은 고치지 않은 DLL의 것이다. 아래 시험들의 기준이다.</summary>
    [TestMethod]
    public void The_unchanged_product_gives_the_answers_of_the_table()
    {
        foreach (var build in AllBuilds)
        {
            using StubbedProduct product = new(Tills[build].Value.Product, Visitor.Value);
            CollectionAssert.AreEqual(Visits.Select(v => $"{v.Visit}: {v.Answer} | {v.Effects}").ToArray(), ((string[][])product.Call("Driving.Visits", "Run")!).Select(v => $"{v[0]}: {v[1]} | {v[2]}").ToArray(), $"{build}");
        }
    }

    [TestMethod]
    public void Original_calls_answer_and_act_as_written() => AssertVisits(ResultFormat.WayOriginal, static (row, _) => (row.Answer, row.Effects));

    /// <summary>대조는 답을 바꾸는 데 드는 일을 모두 하고 원래 답을 준다. 예외도 그대로 나온다.</summary>
    [TestMethod]
    public void Kept_calls_answer_and_act_as_written() => AssertVisits(ResultFormat.WayKept, static (row, _) => (row.Answer, row.Effects));

    /// <summary>답 바꾸기는 원래 본문의 일이 모두 일어난 뒤(await 뒤의 것과 예외 앞의 것까지) 답만 바꾼다. ref 인자는 부르기 전의 값으로 돌아오고 예외는 사라진다. 두 번째 부름도 그렇다.</summary>
    [TestMethod]
    public void Swapped_calls_act_as_written_and_change_only_the_answer() =>
        AssertVisits(ResultFormat.WaySwapped, static (row, stub) => (stub == EngineStubs.Default ? row.Zero : row.Minus, row.Effects));

    /// <summary>비우기는 본문을 돌리지 않는다. 답은 답 바꾸기와 같다.</summary>
    [TestMethod]
    public void Blank_calls_do_nothing() => AssertVisits(ResultFormat.WayBlank, static (row, stub) => (stub == EngineStubs.Default ? row.Zero : row.Minus, row.Untouched));

    /// <summary>런타임이 async를 맡는 빌드를 정말로 보았는지. 컴파일러가 그 설정을 모르면 앞의 시험들은 상태 기계만 본다.</summary>
    [TestMethod]
    public void The_runtime_async_build_has_no_state_machines()
    {
        Assert.IsEmpty(StubbedProduct.Bodies(Tills[ProductBuild.RuntimeAsync].Value.Product).Where(b => b.Name.EndsWith(".MoveNext", StringComparison.Ordinal)).Select(b => b.Name));
        Assert.IsNotEmpty(StubbedProduct.Bodies(Tills[ProductBuild.Release].Value.Product).Where(b => b.Name.EndsWith(".MoveNext", StringComparison.Ordinal)).Select(b => b.Name));
    }

    // ---- 스위치가 정해지는 때 ----

    /// <summary>제품에서 가장 먼저 도는 코드(모듈 초기화 메서드)도 스위치가 정해진 뒤에 돈다. 늦으면 그 코드가 부르는 것은 늘 틀린 답이다.</summary>
    [TestMethod]
    public void Module_initializer_already_meets_the_switch()
    {
        var product = StubbedProduct.Compile("Booted", """
            namespace Shop;

            public static class Boot
            {
                public static int Seen = -5;

                [System.Runtime.CompilerServices.ModuleInitializer]
                public static void Start() => Seen = Rules.Answer();
            }

            public static class Rules
            {
                public static int Answer() => 42;
            }
            """);

        Assert.AreEqual(42, Seen(static _ => ResultFormat.WayOriginal), "Everything is original.");
        Assert.AreEqual(0, Seen(static m => m.Name == "Answer" ? ResultFormat.WayBlank : ResultFormat.WayOriginal), "Only the called method is wrong.");
        Assert.AreEqual(-5, Seen(static _ => ResultFormat.WayBlank), "The initializer itself is wrong.");

        object? Seen(Func<MethodBase, int> way)
        {
            using StubbedProduct loaded = new(StubbedProduct.StubsOf(product)[EngineStubs.Default]) { Way = way };
            return loaded.Type("Shop.Boot").GetField("Seen")!.GetValue(null);
        }
    }

    /// <summary>제품 어셈블리마다 제 스위치가 있고, 제 메서드를 제품에서 그 메서드가 갖던 번호로 묻는다. 하나만 틀리게 할 수 있다.</summary>
    [TestMethod]
    public void Each_assembly_asks_about_its_own_methods()
    {
        var pricing = StubbedProduct.Compile("Shop.Pricing", """
            namespace Shop;

            public static class Pricing
            {
                public static int Add(int a, int b) => a + b;
            }
            """);
        var domain = StubbedProduct.Compile("Shop.Domain", """
            namespace Shop;

            public static class Basket
            {
                public static int Twice(int a) => Pricing.Add(a, a) + 1;
            }
            """, references: pricing);
        var stub = EngineStubs.Of([pricing, domain]).Single(s => s.Name == EngineStubs.Negative);

        Assert.AreEqual((7, "Add, Twice"), Twice(static _ => ResultFormat.WayOriginal));
        Assert.AreEqual((0, "Add, Twice"), Twice(static m => m.Module.Assembly.GetName().Name == "Shop.Pricing" ? ResultFormat.WayBlank : ResultFormat.WayOriginal), "-1 + 1");
        Assert.AreEqual((-1, "Twice"), Twice(static m => m.Module.Assembly.GetName().Name == "Shop.Domain" ? ResultFormat.WayBlank : ResultFormat.WayOriginal));

        (int, string) Twice(Func<MethodBase, int> way)
        {
            using StubbedProduct loaded = new(stub.Assemblies.Select(a => a.Image)) { Way = way };
            return ((int)loaded.Call("Shop.Basket", "Twice", 3)!, string.Join(", ", loaded.Asked.Select(m => m.Name).Order(StringComparer.Ordinal)));
        }
    }

    /// <summary>한 프로세스에서 틀린 코드와 원래 코드를 바꾸어 가며 돌린다. 이미 돈 메서드도 다음 부름부터 바뀐다.</summary>
    [TestMethod]
    public void The_way_can_change_between_two_calls()
    {
        using StubbedProduct product = new(Tills[ProductBuild.Release].Value.Stubs[EngineStubs.Negative]);
        var shelf = Activator.CreateInstance(product.Type("Shop.Shelf`1").MakeGenericType(typeof(int)))!;
        List<object?> answers = [];
        foreach (var way in (int[])[ResultFormat.WayOriginal, ResultFormat.WayBlank, ResultFormat.WaySwapped, ResultFormat.WayKept, ResultFormat.WayBlank, ResultFormat.WayOriginal])
        {
            product.Way = _ => way;
            answers.Add(StubbedProduct.Call(shelf.GetType().GetMethod("Put")!, shelf, 1));
        }

        // 나머지 두 상태는 엔진에 묻지 않는다. 물었다면 반대의 답이 나온다.
        foreach (var (mode, way) in ((int, int)[])[(ResultFormat.ModeStub, ResultFormat.WayOriginal), (ResultFormat.ModeOriginal, ResultFormat.WayBlank)])
        {
            product.Way = _ => way;
            product.Mode = mode;
            answers.Add(StubbedProduct.Call(shelf.GetType().GetMethod("Put")!, shelf, 1));
        }

        CollectionAssert.AreEqual((object[])[1, -1, -1, 3, -1, 4, -1, 5], answers, string.Join(", ", answers));
    }
}
