using System.Reflection;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 고친 제품이 원래 본문을 돌릴 때도 재귀가 원래의 절반은 들어가는가. 스택의 크기는 그대로이므로, 고친 메서드가 한 층에 스택을 더 쓰면 원래 끝나던 재귀가 stub 실행에서만 스택을 넘긴다.
/// 넘칠 때까지 들어가 보지 않고 한 층이 쓰는 스택을 잰다: 층마다 부르는 메서드(<c>Step.Down</c>)가 제 지역 변수의 주소를 적고, 두 층의 차이를 사이의 층 수로 나눈다. 같은 스택에서 갈 수 있는 깊이는 이것에 반비례한다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>묻지 않고 정한 원래 본문과 물어서 도는 원래 본문을 모두 본다. 대조와 답 바꾸기도 가장 바깥 부름을 빼면 물어서 원래 본문을 돈다.</item>
/// <item>최적화한 빌드는 두 번 본다: 런타임이 처음에 쓰는 덜 최적화한 코드(tier 0)와 모두 최적화한 코드. 보통의 실행에서 재귀는 앞의 것으로 돌기 시작한다.</item>
/// <item>JIT이 반복문으로 바꾸어 스택을 쓰지 않던 재귀(꼬리 부름)는 고친 뒤에도 스택을 쓰지 않는다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubDepthTests
{
    /// <summary>층을 세고 멈추게 하는 어셈블리. 고치지 않는다.</summary>
    const string Stairs = """
        namespace Stairs;

        using System.Runtime.CompilerServices;

        public static class Step
        {
            const int First = 20, Last = 100;
            static readonly nint[] places = new nint[Last + 1];
            public static int Count;

            /// <summary>한 층 더 들어가도 되는가. 부른 층의 자리를 적는다. 도중에 다시 컴파일되면 제 지역 변수의 자리가 달라지므로 처음부터 최적화한다.</summary>
            [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
            public static unsafe bool Down()
            {
                int here;
                places[Count] = (nint)(&here);
                return ++Count <= Last;
            }

            /// <summary>한 층이 쓴 바이트. 끝까지 들어가지 않았으면 -1이다.</summary>
            public static double Bytes => Count == Last + 1 ? (places[First] - places[Last]) / (double)(Last - First) : -1;
        }
        """;

    /// <summary>제품의 재귀들: 이름, 메서드, 부르는 식. 모두 <c>Step.Down()</c>이 멈추라고 할 때까지 들어간다. ref와 out 인자는 답에 함께 적는다.</summary>
    static readonly (string Shape, string Code, string Call)[] Shapes =
    [
        ("no arguments", "public static int Plain() { if (!Step.Down()) return 0; return Plain() + 1; }", "Plain()"),
        ("no answer", "public static int Made; public static void Nothing() { if (!Step.Down()) return; Nothing(); Made++; }", "Do(() => Nothing())"),
        ("one number", "public static int Number(int n) { if (!Step.Down()) return n; return Number(n + 1) + 1; }", "Number(1)"),
        ("six numbers", "public static int Six(int a, int b, int c, int d, int e, int f) { if (!Step.Down()) return a; return Six(b, c, d, e, f, a) + 1; }", "Six(1, 2, 3, 4, 5, 6)"),
        ("ref number", "public static int RefNumber(ref int n) { if (!Step.Down()) return n; n++; return RefNumber(ref n) + 1; }", "With(1, (ref int n) => RefNumber(ref n))"),
        ("nullable", "public static int? Maybe(int? n) { if (!Step.Down()) return n; return Maybe(n) + 1; }", "Maybe(1)"),
        ("span", "public static int Spanned(ReadOnlySpan<int> s) { if (!Step.Down()) return s.Length; return Spanned(s) + 1; }", "Spanned([1, 2])"),
        ("ref answer", "public static ref int RefAnswer(ref int n) { if (!Step.Down()) return ref n; ref var got = ref RefAnswer(ref n); got++; return ref got; }", "With(1, (ref int n) => RefAnswer(ref n))"),

        ("big struct by value", "public static long ByValue(Big big) { if (!Step.Down()) return big.Sum; return ByValue(big) + 1; }", "ByValue(Big.Of(1))"),
        ("big struct by ref", "public static long ByRef(ref Big big) { if (!Step.Down()) return big.Sum; big[0]++; return ByRef(ref big) + 1; }", "With(Big.Of(1), (ref Big big) => ByRef(ref big))"),
        ("big struct by in", "public static long ByIn(in Big big) { if (!Step.Down()) return big.Sum; return ByIn(in big) + 1; }", "ByIn(Big.Of(1))"),
        ("big struct by out", "public static int ByOut(out Big big) { if (!Step.Down()) { big = default; return 0; } var n = ByOut(out big) + 1; big[n % 32] = n; return n; }", "With(Big.Of(1), (ref Big big) => ByOut(out big))"),
        ("big struct as the answer", "public static Big Answer() { if (!Step.Down()) return default; var big = Answer(); big[0]++; big[31] += big[0]; return big; }", "Answer()"),

        ("generic method of int", "public static T Same<T>(T item) { if (!Step.Down()) return item; var got = Same(item); Made++; return got; }", "Same(3)"),
        ("generic method of string", "", "Same(\"a\")"),
        ("generic method of a big struct", "", "Same(Big.Of(1))"),
        ("generic ref of string", "public static T Keep<T>(T item, ref T last) { if (!Step.Down()) return item; last = item; var got = Keep(item, ref last); Made++; return got; }", "With(\"b\", (ref string last) => Keep(\"a\", ref last))"),
        ("generic ref of a big struct", "", "With(Big.Of(1), (ref Big last) => Keep(Big.Of(2), ref last))"),
        ("generic type of int", "", "new Shelf<int>().Count(1)"),
        ("generic type of string", "", "new Shelf<string>().Count(\"a\")"),
        ("generic type of a big struct", "", "new Shelf<Big>().Count(default)"),
        ("generic type, static", "", "Shelf<string>.Total(\"a\")"),
        ("generic type, static, of a big struct", "", "Shelf<Big>.Total(default)"),
        ("generic type, item back", "", "new Shelf<Big>().Pass(Big.Of(1))"),

        ("instance", "", "new Node().Count(1)"),
        ("property", "", "new Node().Depth"),
        ("indexer", "", "new Node()[1]"),
        ("operator", "", "(new Node() + 1).Value"),
        ("default interface body", "", "((IWalk)new Node()).Fall(1)"),
        ("struct", "", "new Meter().Read()"),
        ("big struct", "", "new Sheet().Read()"),
        ("readonly big struct", "", "new Sheet().Look()"),

        ("two calling each other", "public static int Even(int n) { if (!Step.Down()) return n; return Odd(n + 1) + 1; } public static int Odd(int n) { if (!Step.Down()) return n; return Even(n + 1) + 1; }", "Even(1)"),
        ("inside try and finally", "public static int InTry(int n) { if (!Step.Down()) return n; try { return InTry(n + 1) + 1; } finally { Made++; } }", "InTry(1)"),
        ("inside try and catch", "public static int InCatch(int n) { if (!Step.Down()) return n; try { return InCatch(n + 1) + 1; } catch (InvalidOperationException) { return -1; } }", "InCatch(1)"),
        ("lambda", "public static int ByLambda() { Func<int> down = null!; down = () => !Step.Down() ? 0 : down() + 1; return down(); }", "ByLambda()"),
        ("lambda in a field", "static readonly Func<int> kept = () => !Step.Down() ? 0 : kept!() + 1; public static int ByField() => kept();", "ByField()"),
        ("local function", "public static int ByLocal() { return Down(1); static int Down(int n) => !Step.Down() ? n : Down(n + 1) + 1; }", "ByLocal()"),
        ("local function that captures", "public static int ByCapture() { var made = 0; return Down(); int Down() { if (!Step.Down()) return made; made++; return Down() + 1; } }", "ByCapture()"),
        ("iterator", "public static IEnumerable<int> Walk() { if (!Step.Down()) { yield return 0; yield break; } foreach (var n in Walk()) yield return n + 1; }", "string.Join(',', Walk())"),
        ("async iterator", "public static async IAsyncEnumerable<int> Stream() { if (!Step.Down()) { yield return 0; yield break; } await foreach (var n in Stream()) yield return n + 1; }", "Wait(Read(Stream()))"),
        ("async", "public static async Task<int> Later(int n) { if (!Step.Down()) return n; return await Later(n + 1) + 1; }", "Wait(Later(1))"),
        ("async without an answer", "public static async Task LaterNothing() { if (!Step.Down()) return; await LaterNothing(); Made++; }", "Do(() => LaterNothing().GetAwaiter().GetResult())"),
        ("async of a big struct", "public static async Task<Big> LaterBig(Big big) { if (!Step.Down()) return big; big[0]++; return await LaterBig(big); }", "Wait(LaterBig(Big.Of(1)))"),
        ("async value task", "public static async ValueTask<int> Soon(int n) { if (!Step.Down()) return n; return await Soon(n + 1) + 1; }", "Wait(Soon(1).AsTask())"),

        ("tail call", "public static int Tail(int n) { if (!Step.Down()) return n; return Tail(n + 1); }", "Tail(1)"),
        ("tail call of a big struct", "public static Big TailBig(Big big) { if (!Step.Down()) return big; big[0]++; return TailBig(big); }", "TailBig(Big.Of(1))"),
        ("tail call that hands a task on", "public static Task<int> Hand(int n) { if (!Step.Down()) return Task.FromResult(n); return Hand(n + 1); }", "Wait(Hand(1))"),
    ];

    static readonly string Product = $$"""
        namespace Shop;

        using System.Collections.Generic;
        using System.Runtime.CompilerServices;
        using Stairs;

        /// <summary>256바이트.</summary>
        [InlineArray(32)]
        public struct Big
        {
            long first;
            public long Sum { get { long sum = 0; foreach (var one in this) sum = sum * 31 + one; return sum; } }
            public static Big Of(int seed) { Big big = default; for (var at = 0; at < 32; at++) big[at] = seed + at; return big; }
            public override string ToString() => $"big {Sum}";
        }

        public interface IWalk
        {
            int Fall(int n) => !Step.Down() ? n : Fall(n + 1) + 1;
        }

        public sealed class Node : IWalk
        {
            public int Value;
            public int Depth => !Step.Down() ? 0 : Depth + 1;
            public int this[int at] => !Step.Down() ? at : this[at + 1] + 1;
            public int Count(int n) { if (!Step.Down()) return n; return Count(n + 1) + 1; }
            public static Node operator +(Node a, int n) { if (!Step.Down()) return a; var got = a + (n + 1); got.Value++; return got; }
        }

        public struct Meter
        {
            int reads;
            public int Read() { if (!Step.Down()) return reads; reads++; return Read() + 1; }
        }

        public struct Sheet
        {
            Big big;
            public long Read() { if (!Step.Down()) return big.Sum; big[0]++; return Read() + 1; }
            public readonly long Look() { if (!Step.Down()) return big.Sum; return Look() + 1; }
        }

        public sealed class Shelf<T>
        {
            int made;
            public int Count(T item) { if (!Step.Down()) return 0; return Count(item) + 1; }
            public static int Total(T item) { if (!Step.Down()) return 0; return Total(item) + 1; }
            public T Pass(T item) { if (!Step.Down()) return item; var got = Pass(item); made++; return got; }
        }

        public static class Recursions
        {
            {{string.Join("\n    ", Shapes.Select(static shape => shape.Code).Where(static code => code != ""))}}
        }
        """;

    static readonly string Driver = $$"""
        namespace Driving;

        using System.Collections.Generic;
        using Shop;
        using Stairs;
        using static Shop.Recursions;

        public delegate object? Changing<T>(ref T value);

        public static class Drive
        {
            static readonly (string Shape, Func<object?> Run)[] all = [{{string.Join(", ", Shapes.Select(static shape => $"(\"{shape.Shape}\", () => {shape.Call})"))}}];

            /// <summary>재귀마다 이름, 한 층이 쓴 바이트, 답.</summary>
            public static (string Shape, double Bytes, string Answer)[] Run()
            {
                List<(string, double, string)> seen = [];
                foreach (var (shape, run) in all)
                {
                    Step.Count = 0;
                    var answer = $"{run()}";
                    seen.Add((shape, Step.Bytes, answer));
                }

                return [.. seen];
            }

            /// <summary>답과, ref로 넘긴 값이 부르기 전과 달라졌으면 그 값.</summary>
            static string With<T>(T value, Changing<T> run)
            {
                var before = $"{value}";
                var answer = run(ref value);
                return $"{answer}, {(before == $"{value}" ? "unchanged" : value)}";
            }

            static string Do(Action run) { Made = 0; run(); return $"made {Made}"; }
            static T Wait<T>(Task<T> task) => task.GetAwaiter().GetResult();
            static async Task<string> Read(IAsyncEnumerable<int> all) { List<int> read = []; await foreach (var one in all) read.Add(one); return string.Join(',', read); }
        }
        """;

    /// <summary>재귀 하나를 돌린 것: 한 층이 쓴 바이트와 답.</summary>
    readonly record struct Run(double Bytes, string Answer);

    /// <summary>한 빌드의 재귀를 모두 돌린 것: 원래 어셈블리로, 그리고 원래 본문을 도는 고친 어셈블리들로.</summary>
    sealed class Runs
    {
        readonly byte[] stairs, driver;
        readonly IReadOnlyDictionary<string, byte[]> stubs;
        readonly bool isTiered;

        public Runs(ProductBuild build, bool isTiered)
        {
            this.isTiered = isTiered;
            stairs = StubbedProduct.Compile("Stairs", Stairs, ProductBuild.Release);
            var product = StubbedProduct.Compile("Shop", Product, build, references: stairs);
            driver = StubbedProduct.Compile("Driving", Driver, ProductBuild.Release, references: [stairs, product]);
            stubs = StubbedProduct.StubsOf(product);
            Before = RunAll(product);
            After =
            [
                .. from stub in stubs
                   from mode in (int[])[ResultFormat.ModeOriginal, ResultFormat.ModeAsk]
                   select ($"{stub.Key}, {(mode == ResultFormat.ModeAsk ? "asked" : "not asked")}", RunAll(stub.Value, mode)),
            ];
        }

        public Dictionary<string, Run> Before { get; }

        public (string Way, Dictionary<string, Run> Runs)[] After { get; }

        /// <summary>재귀들의 가장 바깥 부름만 답을 바꾼다. 재귀가 쓰는 형식의 메서드(Big.Sum 등)는 원래대로다.</summary>
        public Dictionary<string, Run> SwappedBy(string stub) => RunAll(stubs[stub], way: static method => method.DeclaringType!.Name == "Recursions" ? ResultFormat.WaySwapped : ResultFormat.WayOriginal);

        Dictionary<string, Run> RunAll(byte[] product, int mode = ResultFormat.ModeAsk, Func<MethodBase, int>? way = null)
        {
            using StubbedProduct loaded = new(isTiered, stairs, product, driver) { Mode = mode, Way = way ?? (static _ => ResultFormat.WayOriginal) };
            return (((string Shape, double Bytes, string Answer)[])loaded.Call("Driving.Drive", "Run")!).ToDictionary(static run => run.Shape, static run => new Run(run.Bytes, run.Answer), StringComparer.Ordinal);
        }
    }

    static readonly Dictionary<string, Lazy<Runs>> Codes = new(StringComparer.Ordinal)
    {
        ["debug"] = new(static () => new(ProductBuild.Debug, isTiered: false)),
        ["release, tier 0"] = new(static () => new(ProductBuild.Release, isTiered: true)),
        ["release, optimized"] = new(static () => new(ProductBuild.Release, isTiered: false)),
        ["runtime async, optimized"] = new(static () => new(ProductBuild.RuntimeAsync, isTiered: false)), // glossary-ignore: .NET의 기능 이름
    };

    /// <summary>런타임이 async를 맡는 빌드는 async의 모양만 최적화한 빌드와 다르다.</summary>
    static IEnumerable<(string Code, string Shape)> Rows =>
        from code in Codes.Keys
        from shape in Shapes
        where code != "runtime async, optimized" || shape.Shape.StartsWith("async", StringComparison.Ordinal) // glossary-ignore: .NET의 기능 이름
        select (code, shape.Shape);

    static IEnumerable<string> EveryCode => Codes.Keys;

    /// <summary>같은 스택에서 원래의 절반은 들어간다: 원래 본문을 돌 때 한 층이 쓰는 스택이 원래 어셈블리의 두 배를 넘지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void Original_body_goes_at_least_half_as_deep(string code, string shape)
    {
        var runs = Codes[code].Value;
        var before = runs.Before[shape].Bytes;
        (string Way, double Bytes)[] after = [.. runs.After.Select(way => (way.Way, way.Runs[shape].Bytes))];
        // 스택을 쓰지 않는 재귀는 꼬리 부름뿐이다. 다른 것이 0이면 재는 쪽이 틀린 것이다.
        Assert.IsTrue(before > 0 || (before == 0 && shape.StartsWith("tail call", StringComparison.Ordinal)), $"{before} bytes per level before");
        Assert.IsTrue(after.All(way => way.Bytes >= 0 && way.Bytes <= 2 * before), $"bytes per level: {before} before, {string.Join(", ", after.Select(static way => $"{way.Bytes} ({way.Way})"))}");
    }

    /// <summary>백 층을 들어갔다 나온 답과 ref, out 인자는 고치기 전과 같다.</summary>
    [TestMethod]
    [DynamicData(nameof(EveryCode))]
    public void Original_body_answers_as_before(string code)
    {
        var runs = Codes[code].Value;
        foreach (var (way, after) in runs.After)
            CollectionAssert.AreEqual(Shapes.Select(shape => $"{shape.Shape}: {runs.Before[shape.Shape].Answer}").ToArray(), Shapes.Select(shape => $"{shape.Shape}: {after[shape.Shape].Answer}").ToArray(), way);
    }

    /// <summary>답만 바꾸는 부름도 본문은 끝까지 들어간다. ref 인자는 큰 구조체라도 부르기 전의 값으로 돌아오고, out 인자와 답은 빈 값이다.</summary>
    [TestMethod]
    [DataRow("debug", EngineStubs.Default, "0")]
    [DataRow("debug", EngineStubs.Negative, "-1")]
    [DataRow("release, optimized", EngineStubs.Default, "0")]
    [DataRow("release, optimized", EngineStubs.Negative, "-1")]
    public void Swapped_call_puts_back_what_it_was_handed(string code, string stub, string number)
    {
        var runs = Codes[code].Value.SwappedBy(stub);
        (string Shape, string Answer)[] rows =
        [
            ("ref number", $"{number}, unchanged"), ("big struct by ref", $"{number}, unchanged"), ("big struct by out", $"{number}, big 0"), ("big struct as the answer", "big 0"),
            ("generic ref of string", ", unchanged"), ("generic ref of a big struct", "big 0, unchanged"),
        ];
        Assert.AreEqual(string.Join("\n", rows), string.Join("\n", rows.Select(row => (row.Shape, runs[row.Shape].Answer))));
        Assert.IsTrue(rows.All(row => runs[row.Shape].Bytes > 0), "Every body goes all the way down.");
    }
}
