namespace Proofmark.Cli.Tests;

/// <summary>
/// 스위치 시험(<see cref="EngineStubSwitchTests"/>)이 쓰는 제품과, 그것을 부르는 코드. 제품에는 C#이 내는 메서드의 모양을 되도록 모두 담는다: 제네릭 형식과 메서드, ref struct, 포인터, 예외 처리, 인터페이스의 기본
/// 구현과 정적 추상 멤버, 연산자, 확장 멤버, 이터레이터와 async, 흔한 컬렉션. 부르는 코드는 한 걸음마다 답과 상태를 글로 적으므로, 두 실행의 글이 같으면 하는 일이 같은 것이다.
/// </summary>
internal static class StubbedShapes
{
    /// <summary>제품 "Shapes". 본문을 고치는 어셈블리다.</summary>
    public static string Product { get; } = Shapes + Many();

    /// <summary>부르는 쪽 "Driving". 고치지 않는다. <c>Drive.Run()</c>이 걸음마다 한 줄을 준다: "이름 = 값"이거나, 예외로 끝났으면 "이름 ! 예외의 형식: 말"이다.</summary>
    public const string Driver = """
        namespace Driving;

        using System.Collections.Generic;
        using System.Linq;
        using System.Runtime.CompilerServices;
        using System.Runtime.InteropServices;
        using System.Threading;
        using System.Collections;
        using Shop;

        public static class Drive
        {
            static string S(object? x) => x switch
            {
                null => "null",
                string s => "'" + s + "'",
                IDictionary d => "{" + string.Join(",", d.Keys.Cast<object>().Select(k => S(k) + "=" + S(d[k]))) + "}",
                Array { Rank: > 1 } a => "array" + a.Rank + ":" + a.Length,
                IEnumerable e => "[" + string.Join(",", e.Cast<object?>().Select(S)) + "]",
                Delegate => "delegate",
                Exception e => e.GetType().Name + ":" + e.Message,
                IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
                _ => x.ToString()!,
            };

            static T Wait<T>(Task<T> t) => t.WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
            static string Done(Task t) { t.WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult(); return "done"; }

            static async Task<string> Read<T>(IAsyncEnumerable<T> all) { List<object?> r = []; await foreach (var x in all) r.Add(x); return S(r); }

            public static List<(string Name, Func<string> Run)> Steps() =>
            [
                ("pair.first", () => S(new Pair<int, string>(3, "x").First())),
                ("pair.second", () => { var p = new Pair<int, string>(3, "x"); p.Second = "y"; return S(p.Second); }),
                ("pair.init", () => S(new Pair<int, string>(3, "x") { InitOnly = "z" }.Second)),
                ("pair.swap", () => S(new Pair<int, string>(3, "x").Swap().First())),
                ("pair.with", () => S(new Pair<int, string>(3, "x").With(2.5))),
                ("pair.with.ref", () => S(new Pair<string, string>("q", "x").With("c"))),
                ("pair.slot", () => { var p = new Pair<int, string>(3, "x"); p.Slot() = "w"; return S(p.Second); }),
                ("pair.out", () => { new Pair<int, string>(3, "x").Out(out var a, out var b); return S(a) + S(b); }),
                ("pair.trade", () => { var p = new Pair<int, string>(3, "x"); var (a, b) = (9, "n"); p.Trade(ref a, ref b); return S(a) + S(b) + S(p.First()) + S(p.Second); }),
                ("pair.of", () => { var before = Pair<long, int>.Made; var p = Pair<long, int>.Of(1, 2); return S(p.First()) + S(Pair<long, int>.Made - before); }),
                ("pair.inner", () => S(new Pair<int, string>.Inner<double> { c = 1.5 }.Get(1, "a"))),
                ("pair.deep", () => S(new Pair<int, string>.Inner<double>().Deep(3))),
                ("pair.pick", () => S(Pair<int, string>.Inner<double>.Pick(true, "l", "r"))),
                ("pair.cell", () => { var c = new Pair<int, string>.Cell { a = 4 }; c.Write(8); return S(c.Read()); }),
                ("pair.many", () => S(new Pair<int, string>(3, "x").Many(2))),
                ("pair.grid", () => S(new Pair<int, string>(3, "x").Grid(2))),
                ("pair.ordefault", () => S(new Pair<int, string>(3, "x").OrDefault(false)) + S(new Pair<int, int>(3, 4).OrDefault(true))),
                ("pair.walk", () => S(new Pair<int, string>(3, "x").Walk(2))),
                ("pair.later", () => S(Wait(new Pair<int, string>(3, "x").Later()))),
                ("pair.latervalue", () => S(Wait(new Pair<int, string>(3, "x").LaterValue().AsTask()))),
                ("generic.same", () => S(Generic.Same(5)) + S(Generic.Same("s")) + S(Generic.Same<object?>(null))),
                ("generic.nothing", () => S(Generic.Nothing<int>()) + S(Generic.Nothing<string>())),
                ("generic.new", () => S(Generic.New<List<int>>()) + S(Generic.New<int>())),
                ("generic.sizeof", () => S(Generic.SizeOf<long>())),
                ("generic.sum", () => S(Generic.Sum(1, 2, 3)) + S(Generic.Sum(1.5, 2.5))),
                ("generic.same2", () => S(Generic.Same2("a", "a"))),
                ("generic.map", () => S(Generic.Map(3, x => "m" + x))),
                ("generic.count", () => S(Generic.Count<Span<int>>(new int[3]))),
                ("generic.through", () => { Span<int> s = [1, 2, 3]; return S(Generic.Through(s).Length); }),
                ("generic.at", () => { int[] a = [1, 2, 3]; Generic.At(a, 1) = 9; return S(a); }),
                ("generic.at.ref", () => { string[] a = ["1", "2"]; Generic.At(a, 1) = "9"; return S(a); }),
                ("generic.max", () => S(Generic.Max<int>(3, 5)) + S(Generic.Max<int>(null, null))),
                ("generic.overload", () => Generic.Overload("a") + Generic.Overload("a", 1) + Generic.Overload(3)),
                ("window", () => { var seen = 0; var w = new Window(new int[] { 1, 2, 3, 4 }, ref seen); var log = ""; while (w.Next(out var v)) log += v; return log + ":" + seen + ":" + w.Seen; }),
                ("window.skip", () => { var seen = 0; var w = new Window(new int[] { 1, 2, 3, 4 }, ref seen).Skip(2); w.Next(out var v); return S(v) + S(w.Rest().Length) + S(w.RestReadOnly.Length) + S(w.Sum()); }),
                ("window.seen", () => { var seen = 0; var w = new Window(new int[] { 1 }, ref seen); w.Seen = 12; return S(seen); }),
                ("refs.at", () => { ref var x = ref Refs.At(1); var was = x; x = 50; var now = Refs.At(1); x = was; return S(was) + S(now); }),
                ("refs.readat", () => S(Refs.ReadAt(2))),
                ("refs.wider", () => { long[] a = [1, 2]; Refs.Wider(a, 1) = 7; return S(a); }),
                ("refs.text", () => { string[] a = ["p"]; Refs.Text(a) += "q"; return S(a); }),
                ("refs.spot", () => { Point[] a = [new(1, 2)]; Refs.Spot(a).X = 7; return S(a); }),
                ("refs.spanref", () => { Span<int> s = [1, 2, 3]; Refs.SpanRef(ref s) = s[1..]; return S(s.Length); }),
                ("refs.twice", () => { var a = 1; var b = 2L; var c = "c"; Point p = new(1, 2); Span<int> s = [1, 2, 3]; Refs.Twice(ref a, ref b, ref c, ref p, ref s); return S(a) + S(b) + S(c) + S(p) + S(s.Length); }),
                ("refs.inonly", () => S(Refs.InOnly(3, new(4, 5)))),
                ("refs.refreadonly", () => { var x = 4; return S(Refs.RefReadonly(ref x)); }),
                ("refs.trymany", () => { var r = Refs.TryMany(2, out var x, out var y, out var p, out var s, out var z, out var d); return S(r) + S(x) + S(y) + S(p) + S(s.Length) + S(z) + S(d); }),
                ("refs.slice", () => S(Refs.Slice([1, 2, 3], 1).Length) + new string(Refs.Chars("abc")) + S(Refs.Mem([1, 2, 3]).Length)),
                ("refs.sum", () => S(Refs.Sum([1, 2, 3])) + S(Refs.Params(1, 2))),
                ("refs.scoped", () => { var a = 1; Refs.Scoped(ref a, new int[5]); return S(a); }),
                ("refs.inout", () => { var a = 1; Refs.InOut(ref a); return S(a); }),
                ("point", () => { Point p = new(2, 3); p.Grow(); return S(p.Area()) + S(p.Move(5)) + S(Math.Round(p.Length(), 3)); }),
                ("pointers", PointerSteps),
                ("pointers.function", FunctionSteps),
                ("pointers.array", ArraySteps),
                ("pointers.pin", () => S(Pointers.Pin([1, 2, 3])) + S(Pointers.Pin([])) + S(Pointers.Stack(5)) + S(Pointers.StackSpan(5)) + S(Pointers.Skip(5))),
                ("pointers.nint", () => S(Pointers.Address(4)) + S(Pointers.UAddress(4))),
                ("flow.catch", () => S(Flow.Catch(5)) + S(Flow.Catch(0))),
                ("flow.nested", () => Flow.Nested(0) + Flow.Nested(1) + Flow.Nested(2)),
                ("flow.locked", () => S(Flow.Locked(new(), 1)) + S(Flow.Using(3))),
                ("flow.throws", () => S(Flow.Throws(0)) + S(Flow.Throws(1))),
                ("flow.throwsvoid", () => { Flow.ThrowsVoid(0); Flow.ThrowsVoid(1); return "no"; }),
                ("flow.switch", () => string.Concat("abcdefghz".Select(c => Flow.Switch("" + c))) + S(Enumerable.Range(0, 9).Select(Flow.BigSwitch))),
                ("flow.loop", () => S(Flow.Loop(100)) + S(Flow.Recursive(6)) + S(Flow.Mutual(9)) + S(Flow.Goto(3))),
                ("flow.rethrow", () => S(Flow.Rethrow(0)) + S(Flow.Rethrow(4))),
                ("flow.impl", () => S(Flow.Sync(1)) + S(Flow.Inline(1)) + S(Flow.NoInline(1)) + S(Flow.Hot(1)) + S(Flow.Local(3)) + S(Flow.Closure(3)(4)) + S(Flow.Checked(4))),
                ("flow.overflow", () => S(Flow.Checked(int.MaxValue))),
                ("shape", () => { IShape c = new Circle(2), b = new Bell(); return S(c.Area()) + c.Name + b.Name + S(c.Twice()) + S(IShape.Known()); }),
                ("box", () => { IBox<string> s = new StringBox(null); IBox<int> i = new IntBox(4); return S(s.GetOr("o")) + S(i.GetOr(5)) + S(i.Get()); }),
                ("mint", () => S(Mint.Make<Coin>(3).Value()) + S(Mint.Make<Note>(3).Value()) + Mint.Title<Coin>() + Mint.Title<Note>() + S(Mint.Score(new Coin(3), 4)) + S(Mint.Score(new Note(3), 4)) + S(Mint.Add(new Coin(3), new Coin(4)).Value()) + S(Mint.Add(new Note(3), new Note(4)).Value())),
                ("animal", () => { Animal d = new Dog(), p = new Puppy(); return d.Say() + "|" + p.Say() + "|" + d + "|" + S(d.Child()) + S(d.Equals(p)) + S(d.GetHashCode()); }),
                ("props", () => { Props p = new() { Must = 4, Written = 3 }; p.Name = " n "; p[1] = 5; p["ab"] = 6; return S(p.Must) + S(p.Name) + S(p.Written) + S(p[1]) + S(p[2]); }),
                ("props.events", () => { Props p = new() { Must = 4 }; var n = 0; Action f = () => n++; p.Auto += f; p.Hand += f; p.Hand += f; p.Hand -= f; p.Raise(); return S(n); }),
                ("props.operators", () => { Props p = new() { Must = 4 }; int x = p; var q = (Props)9; q++; q += 5; var (a, b) = q; return S(x) + S(q.Must) + S(a) + S(b) + (q ? "t" : "f"); }),
                ("extensions", () => S("education".Vowels) + "a".Shout(2) + string.Join2("a", "b") + S(new List<int> { 1, 5 }.Last2()) + "o".Old()),
                ("later.plain", () => { List<int> log = []; Done(Later.Plain(log)); return S(log); }),
                ("later.number", () => S(Wait(Later.Number(3))) + S(Wait(Later.Fast(3)))),
                ("later.internal", () => S(Wait(Later.Internal(3)))),
                ("later.fails", () => S(Wait(Later.Fails(3)))),
                ("later.failsnow", () => S(Wait(Later.FailsNow(3)))),
                ("later.value", () => { List<int> log = []; Done(Later.Value(log).AsTask()); return S(log) + S(Wait(Later.ValueText(4).AsTask())); }),
                ("later.generic", () => S(Wait(Later.Generic("g"))) + S(Wait(Later.Generic(5)))),
                ("later.stream", () => Wait(Read(Later.Stream(3))) + Wait(Read(Later.StreamPlain(2)))),
                ("later.both", () => S(Wait(Later.Both(3))) + S(Wait(Later.Collect(4)))),
                ("later.fire", () => { List<int> log = []; Later.Fire(log); return S(log); }),
                ("later.ref", () => { var x = 1; var t = Later.WithRef(ref x); var u = Later.WithOut(6, out var y); return S(Wait(t)) + S(x) + S(Wait(u)) + S(y); }),
                ("later.tuple", () => S(Wait(Later.Tuple(3))) + S(Wait(Later.Maybe(3))) + S(Wait(Later.Maybe(0)))),
                ("values", () => S(Values.Day(3)) + S(Values.Id()) + S(Values.Span(3)) + S(Values.Tuple(3)) + S(Values.LongTuple(3)) + S(Values.Entry(3)) + S(Values.Maybe(3)) + S(Values.Maybe(0)) + S(Values.MaybePoint(3)) + S(Values.MaybePoint(0)) + S(Values.MaybeDecimal(3))),
                ("values.object", () => S(Values.Thing(3)) + S(Values.NoThing()) + S((object)Values.Dyn(3)) + S(Values.Jagged(3)) + S(Values.Cube(2)) + S(Values.Huge(3)) + S(Values.Tiny(3)) + S(Values.Big(3)) + S(Values.Letter(3)) + S(Values.B(3)) + S(Values.US(3)) + S(Values.UI(3)) + S(Values.UL(3))),
                ("values.more", () => S(Values.Error("m")) + S(Values.Kind(3)) + S(Values.Act([])) + S(Values.Lazy(3)?.Value) + S(Values.I(3)) + S(Values.R(3)) + S(Values.Token().CanBeCanceled) + S(Values.Segment([1, 2, 3]).Count)),
                ("collected.immutable", () => S(Collected.IA(3)) + S(Collected.IL(3)) + S(Collected.IH(3)) + S(Collected.ID(3)) + S(Collected.ISS(3)) + S(Collected.ISD(3))),
                ("collected.immutable2", () => S(Collected.IS(3)) + S(Collected.IQ(3))),
                ("collected.readonly", () => S(Collected.ROC(3)) + S(Collected.ROD(3)) + S(Collected.FS(3)) + S(Collected.FD(3))),
                ("collected.query", () => S(Collected.Look(["a", "b"])[1]) + S(Collected.Ordered([3, 1])) + S(Collected.Query([3, 1])) + S(Collected.Group(3).Key)),
                ("collected.enumerator", () => { var e = Collected.Enumerator(2); var log = ""; while (e.MoveNext()) log += e.Current; return log; }),
                ("collected.old", () => S(Collected.Old(2)) + S(Collected.AL(2)) + S(Collected.HT(2)) + S(Collected.S(2)) + S(Collected.Q(2)) + S(Collected.LL(2)) + S(Collected.SD(2)) + S(Collected.SL(2)) + S(Collected.SS(2)) + S(Collected.PQ(2).Count) + S(Collected.OC(2)) + S(Collected.C(2)) + S(Collected.ROS(2)) + S(Collected.SET(2))),
                ("bag", () => { Bag b = [1, 2, 3]; return S(b.Count) + S(b); }),
                ("four", () => { Four f = new(); f[1] = 5; f[2] = 6; return S(f.Total()); }),
                ("ticks", () => S(Ticks.Start()) + S(Ticks.Runs) + S(Lazily.Get()) + S(GenericStatic<int>.Get()) + S(GenericStatic<string>.Get()) + S(GenericStatic<object>.Get())),
                ("ticks.bump", () => { Ticks.Shared = 0; Ticks.Bump(); return S(Ticks.Bump()); }),
                ("many.big", () => S(Many.Big(3)) + S(Many.CallWide())),
                ("many.wideref", () => { var a = 1; int b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0, b7 = 0, b8 = 0, b9 = 0, c0 = 0, c1 = 0, c2 = 0, c3 = 0, c4 = 0, c5 = 0, c6 = 0, c7 = 0, c8 = 0, c9 = 0;
                    Many.WideRef(ref a, ref b0, ref b1, ref b2, ref b3, ref b4, ref b5, ref b6, ref b7, ref b8, ref b9, ref c0, ref c1, ref c2, ref c3, ref c4, ref c5, ref c6, ref c7, ref c8, ref c9); return S(a) + S(b0) + S(c9); }),
            ];

            static unsafe string PointerSteps()
            {
                var a = stackalloc int[] { 1, 2, 3 };
                var n = Pointers.Next(a);
                Pointers.OutPointer(a, out var q, out var v);
                var r = a;
                Pointers.RefPointer(ref r);
                var pp = &r;
                return S(n == a + 1) + S(Pointers.Any(a) == a) + S(Pointers.Read(a, 3)) + S(q == a + 1) + S(v == a) + S(r == a + 1) + S(Pointers.Deep(pp) == pp) + S(n == null) + S(q == null);
            }

            static unsafe string FunctionSteps()
            {
                var f = Pointers.Function();
                Pointers.OutFunction(out var g);
                return S(f == null) + S(g == null) + S(Pointers.Double(4)) + (f == null ? "" : S(Pointers.Call(f, 5))) + (g == null ? "" : S(g(6)));
            }

            static unsafe string ArraySteps()
            {
                var x = 5;
                return S(Pointers.PointerArray(&x).Length) + S(Pointers.FunctionArray().Length);
            }

            public static string[] Run() => [.. Steps().Select(s =>
            {
                try { return s.Name + " = " + s.Run(); }
                catch (Exception e) { var inner = e is AggregateException { InnerException: { } i } ? i : e; return s.Name + " ! " + inner.GetType().Name + ": " + inner.Message; }
            })];
        }
        """;

    const string Shapes = """
        namespace Shop;

        using System.Collections.Generic;
        using System.Linq;
        using System.Runtime.CompilerServices;
        using System.Runtime.InteropServices;
        using System.Threading;
        using System.Collections;
        using System.Collections.Immutable;
        using System.Collections.ObjectModel;
        using System.Collections.Frozen;
        using System.Diagnostics.CodeAnalysis;
        using System.Numerics;

        public class Pair<A, B>
        {
            A a; B b;
            public static int Made;
            public Pair(A a, B b) { this.a = a; this.b = b; }
            public A First() => a;
            public B Second { get => b; set => b = value; }
            public B InitOnly { init => b = value; }
            public Pair<B, A> Swap() => new(b, a);
            public (A, B, C) With<C>(C c) => (a, b, c);
            public ref B Slot() => ref b;
            public void Out(out A x, out B y) { x = a; y = b; }
            public void Trade(ref A x, ref B y) { (x, a) = (a, x); (y, b) = (b, y); }
            public static Pair<A, B> Of(A a, B b) { Made++; return new(a, b); }
            public class Inner<C>
            {
                public C c;
                public C Get(A a, B b) => c;
                public Dictionary<A, List<C>> Deep<D>(D d) where D : notnull => new() { };
                public static T Pick<T>(bool x, T l, T r) => x ? l : r;
            }
            public struct Cell { public A a; public A Read() => a; public void Write(A x) => a = x; }
            public B[] Many(int n) { var r = new B[n]; for (var i = 0; i < n; i++) r[i] = b; return r; }
            public B[,] Grid(int n) { var r = new B[n, n]; if (n > 0) r[0, 0] = b; return r; }
            public B? OrDefault(bool x) => x ? b : default;
            public IEnumerable<B> Walk(int n) { for (var i = 0; i < n; i++) yield return b; }
            public async Task<B> Later() { await Task.Yield(); return b; }
            public async ValueTask<B> LaterValue() { await Task.Yield(); return b; }
        }

        public static class Generic
        {
            public static T Same<T>(T x) => x;
            public static T? Nothing<T>() => default;
            public static T New<T>() where T : new() => new T();
            public static int SizeOf<T>() where T : unmanaged => Unsafe.SizeOf<T>();
            public static T Sum<T>(params T[] all) where T : INumber<T> { var s = T.Zero; foreach (var x in all) s += x; return s; }
            public static bool Same2<T>(T a, T b) where T : IEquatable<T> => a.Equals(b);
            public static R Map<T, R>(T x, Func<T, R> f) => f(x);
            public static int Count<T>(T x) where T : allows ref struct => 1;
            public static T Through<T>(T x) where T : allows ref struct => x;
            public static ref T At<T>(T[] a, int i) => ref a[i];
            public static T? Max<T>(T? a, T? b) where T : struct, IComparable<T> => a is null ? b : b is null ? a : a.Value.CompareTo(b.Value) > 0 ? a : b;
            public static string Overload<T>(T x) => "one:" + x;
            public static string Overload<T, U>(T x, U y) => "two:" + x + y;
            public static string Overload(int x) => "int:" + x;
        }

        public ref struct Window
        {
            Span<int> data; int at; ref int seen;
            public Window(Span<int> data, ref int seen) { this.data = data; this.seen = ref seen; }
            public bool Next(out int value) { seen++; if (at < data.Length) { value = data[at++]; return true; } value = -7; return false; }
            public Window Skip(int n) { var r = this; r.at += n; return r; }
            public Span<int> Rest() => data[at..];
            public readonly ReadOnlySpan<int> RestReadOnly => data[at..];
            public ref int Seen => ref seen;
            public int Sum() { var s = 0; foreach (var x in data) s += x; return s; }
        }

        public static class Refs
        {
            static int[] store = [1, 2, 3, 4, 5];
            public static ref int At(int i) => ref store[i];
            public static ref readonly int ReadAt(int i) => ref store[i];
            public static ref long Wider(long[] a, int i) => ref a[i];
            public static ref string Text(string[] a) => ref a[0];
            public static ref Point Spot(Point[] a) => ref a[0];
            public static ref Span<int> SpanRef(ref Span<int> s) => ref s;
            public static void Twice(ref int a, ref long b, ref string c, ref Point p, ref Span<int> s) { a *= 2; b *= 2; c += c; p = new(p.X * 2, p.Y * 2); s = s[1..]; }
            public static int InOnly(in int a, in Point p) => a + p.X;
            public static int RefReadonly(ref readonly int a) => a + 1;
            public static bool TryMany(int a, out int x, out string y, out Point p, out Span<int> s, out int[] z, out decimal d) { x = a; y = "" + a; p = new(a, a); s = new int[a]; z = [a]; d = a; return true; }
            public static Span<int> Slice(int[] a, int n) => a.AsSpan(n);
            public static ReadOnlySpan<char> Chars(string s) => s.AsSpan(1);
            public static Memory<int> Mem(int[] a) => a.AsMemory(1);
            public static int Sum(ReadOnlySpan<int> s) { var t = 0; foreach (var x in s) t += x; return t; }
            public static int Params(params ReadOnlySpan<int> s) => s.Length;
            public static void Scoped(scoped ref int a, scoped Span<int> s) { a = s.Length; }
            public static void InOut([In, Out] ref int a) { a++; }
        }

        public record struct Point(int X, int Y)
        {
            public int Area() => X * Y;
            public Point Move(int d) => this with { X = X + d };
            public void Grow() { X++; Y++; }
            public readonly double Length() => Math.Sqrt(X * X + Y * Y);
        }

        public static unsafe class Pointers
        {
            public static int* Next(int* p) => p + 1;
            public static void* Any(int* p) => p;
            public static int** Deep(int** p) => p;
            public static int Read(int* p, int n) { var s = 0; for (var i = 0; i < n; i++) s += p[i]; return s; }
            public static void OutPointer(int* p, out int* q, out void* v) { q = p + 1; v = p; }
            public static void RefPointer(ref int* p) { p++; }
            public static delegate*<int, int> Function() => &Double;
            public static int Double(int x) => x * 2;
            public static int Call(delegate*<int, int> f, int x) => f(x);
            public static void OutFunction(out delegate*<int, int> f) { f = &Double; }
            public static int*[] PointerArray(int* p) => [p, p];
            public static delegate*<int, int>[] FunctionArray() => [&Double];
            public static int Pin(int[] a) { fixed (int* p = a) { var s = 0; for (var i = 0; i < a.Length; i++) s += p[i]; return s; } }
            public static int Stack(int n) { var p = stackalloc int[n]; for (var i = 0; i < n; i++) p[i] = i; var s = 0; for (var i = 0; i < n; i++) s += p[i]; return s; }
            public static int StackSpan(int n) { Span<int> p = stackalloc int[n]; for (var i = 0; i < n; i++) p[i] = i; return p[^1]; }
            [SkipLocalsInit] public static int Skip(int n) { int* p = stackalloc int[4]; p[0] = n; return p[0]; }
            public static nint Address(nint a) => a + 1;
            public static nuint UAddress(nuint a) => a + 1;
        }

        public static class Flow
        {
            public static int Catch(int x) { try { return 10 / x; } catch (DivideByZeroException) { return -1; } finally { x++; } }
            public static string Nested(int x)
            {
                var log = "";
                try
                {
                    try { if (x == 1) throw new InvalidOperationException("one"); if (x == 2) throw new ArgumentException("two"); log += "ok;"; }
                    catch (InvalidOperationException e) when (e.Message == "one") { log += "filter;"; }
                    finally { log += "finally;"; }
                }
                catch (Exception e) { log += e.GetType().Name + ";"; }
                return log;
            }
            public static int Locked(object gate, int x) { lock (gate) { return x + 1; } }
            public static int Using(int x) { using var s = new System.IO.MemoryStream(new byte[x]); return (int)s.Length; }
            public static int Throws(int x) => x > 0 ? throw new InvalidOperationException("no " + x) : 5;
            public static void ThrowsVoid(int x) { if (x > 0) throw new InvalidOperationException("void " + x); }
            public static string Switch(string s) => s switch { "a" => "1", "b" => "2", "c" => "3", "d" => "4", "e" => "5", "f" => "6", "g" => "7", "h" => "8", _ => "?" };
            public static int BigSwitch(int x) { switch (x) { case 0: return 5; case 1: return 6; case 2: return 7; case 3: return 8; case 4: return 9; case 5: return 10; case 6: return 11; default: return 0; } }
            public static int Loop(int n) { var s = 0; for (var i = 0; i < n; i++) { if (i % 3 == 0) continue; if (i > 50) break; s += i; } return s; }
            public static int Recursive(int n) => n <= 1 ? 1 : n * Recursive(n - 1);
            public static int Mutual(int n) => n <= 0 ? 0 : Other(n - 1) + 1;
            static int Other(int n) => n <= 0 ? 0 : Mutual(n - 1) + 1;
            public static object Rethrow(int x) { try { return Throws(x); } catch { throw; } }
            public static int Goto(int n) { again: if (n > 10) return n; n++; goto again; }
            [MethodImpl(MethodImplOptions.Synchronized)] public static int Sync(int x) => x + 1;
            [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Inline(int x) => x + 1;
            [MethodImpl(MethodImplOptions.NoInlining)] public static int NoInline(int x) => x + 1;
            [MethodImpl(MethodImplOptions.AggressiveOptimization)] public static int Hot(int x) => x + 1;
            public static int Local(int x) { int Twice(int y) => y * 2 + x; return Twice(x); }
            public static Func<int, int> Closure(int x) => y => x + y;
            public static int Checked(int x) => checked(x * 2);
        }

        public interface IShape { double Area(); string Name => "shape"; double Twice() => Area() * 2; static int Known() => 3; }
        public interface ILoud : IShape { string IShape.Name => "LOUD"; }
        public class Circle(double r) : IShape { public double Area() => r * r * 3; }
        public class Bell : ILoud { public double Area() => 1; }
        public interface IBox<T> { T Get(); T GetOr(T other) => Get() ?? other; }
        public class StringBox(string? s) : IBox<string> { public string Get() => s!; string IBox<string>.GetOr(string other) => "own:" + (s ?? other); }
        public class IntBox(int s) : IBox<int> { public int Get() => s; }

        public interface IMaker<TSelf> where TSelf : IMaker<TSelf>
        {
            static abstract TSelf Make(int x);
            static virtual string Title() => "maker";
            static virtual int Score(TSelf me, int bonus) => me.Value() + bonus;
            static abstract TSelf operator +(TSelf a, TSelf b);
            int Value();
        }
        public readonly struct Coin(int cents) : IMaker<Coin>
        {
            public static Coin Make(int x) => new(x);
            public static Coin operator +(Coin a, Coin b) => new(a.Value() + b.Value());
            public int Value() => cents;
        }
        public class Note(int cents) : IMaker<Note>
        {
            public static Note Make(int x) => new(x);
            static string IMaker<Note>.Title() => "note";
            public static Note operator +(Note a, Note b) => new(a.Value() + b.Value());
            public int Value() => cents;
        }
        public static class Mint
        {
            public static T Make<T>(int x) where T : IMaker<T> => T.Make(x);
            public static string Title<T>() where T : IMaker<T> => T.Title();
            public static int Score<T>(T x, int b) where T : IMaker<T> => T.Score(x, b);
            public static T Add<T>(T a, T b) where T : IMaker<T> => a + b;
        }

        public class Animal { public virtual Animal Child() => new(); public virtual string Say() => "..."; public override string ToString() => "animal:" + Say(); }
        public class Dog : Animal { public override Dog Child() => new(); public override string Say() => "woof " + base.Say(); public override bool Equals(object? o) => o is Dog; public override int GetHashCode() => 7; }
        public sealed class Puppy : Dog { public sealed override string Say() => "yip " + base.Say(); }

        public class Props
        {
            public required int Must { get; set; }
            public string Name { get => field ?? "none"; set => field = value.Trim(); }
            public int Written { get => written; init => written = value * 2; }
            int written;
            int[] cells = new int[4];
            public int this[int i] { get => cells[i]; set => cells[i] = value; }
            public ref int this[string s] => ref cells[s.Length];
            public event Action? Auto;
            Action? hand;
            public event Action Hand { add => hand += value; remove => hand -= value; }
            public void Raise() { Auto?.Invoke(); hand?.Invoke(); }
            public static implicit operator int(Props p) => p.Must;
            public static explicit operator Props(int x) => new() { Must = x };
            public static Props operator ++(Props p) => new() { Must = p.Must + 1 };
            public void operator +=(int x) { Must += x; }
            public static bool operator true(Props p) => p.Must > 0;
            public static bool operator false(Props p) => p.Must <= 0;
            public void Deconstruct(out int a, out string b) { a = Must; b = Name; }
            ~Props() { cells = null!; }
        }

        public static class Extensions
        {
            extension(string s)
            {
                public int Vowels => s.Count(c => "aeiou".Contains(c));
                public string Shout(int n) => s + new string('!', n);
                public static string Join2(string a, string b) => a + "/" + b;
            }
            extension<T>(List<T> list) { public T Last2() => list[^1]; }
            public static string Old(this string s) => s + "~";
        }

        public static class Later
        {
            public static async Task Plain(List<int> log) { await Task.Yield(); log.Add(1); }
            public static async Task<int> Number(int x) { await Task.Yield(); return x + 1; }
            public static async Task<int> Fast(int x) => x + 1;
            public static async Task<Hidden2> Internal(int x) { await Task.Yield(); return new(x); }
            public static async Task<int> Fails(int x) { await Task.Yield(); throw new InvalidOperationException("later " + x); }
            public static Task<int> FailsNow(int x) => throw new InvalidOperationException("now " + x);
            public static async ValueTask Value(List<int> log) { await Task.Yield(); log.Add(2); }
            public static async ValueTask<string> ValueText(int x) { await Task.Delay(1); return "v" + x; }
            public static async Task<T> Generic<T>(T x) { await Task.Yield(); return x; }
            public static async IAsyncEnumerable<int> Stream(int n) { for (var i = 0; i < n; i++) { await Task.Yield(); yield return i; } }
            public static IAsyncEnumerable<string> StreamPlain(int n) => Names(n);
            static async IAsyncEnumerable<string> Names(int n) { for (var i = 0; i < n; i++) { await Task.Yield(); yield return "n" + i; } }
            public static async Task<int> Both(int x) { var a = await Number(x); var b = await Number(a); try { await Fails(b); } catch (InvalidOperationException e) { return e.Message.Length + a + b; } return -100; }
            public static async Task<List<int>> Collect(int n) { List<int> r = []; await foreach (var x in Stream(n)) r.Add(x); return r; }
            public static async void Fire(List<int> log) { log.Add(3); await Task.CompletedTask; }
            public static Task<int> WithRef(ref int x) { x++; return Task.FromResult(x); }
            public static Task<int> WithOut(int a, out int x) { x = a; return Task.FromResult(x); }
            public static async Task<(int, string)> Tuple(int x) { await Task.Yield(); return (x, "t"); }
            public static async Task<int?> Maybe(int x) { await Task.Yield(); return x > 0 ? x : null; }
        }
        public sealed record Hidden2(int X);

        public static class Values
        {
            public static DayOfWeek Day(int x) => (DayOfWeek)x;
            public static Guid Id() => new("11111111-1111-1111-1111-111111111111");
            public static TimeSpan Span(int x) => TimeSpan.FromSeconds(x);
            public static (int A, string B) Tuple(int x) => (x, "b");
            public static (int, int, int, int, int, int, int, int, int) LongTuple(int x) => (x, x, x, x, x, x, x, x, x);
            public static KeyValuePair<string, int> Entry(int x) => new("k", x);
            public static int? Maybe(int x) => x > 0 ? x : null;
            public static Point? MaybePoint(int x) => x > 0 ? new(x, x) : null;
            public static Nullable<decimal> MaybeDecimal(int x) => x;
            public static object Thing(int x) => x;
            public static object? NoThing() => null;
            public static dynamic Dyn(int x) => x + 1;
            public static int[][] Jagged(int x) => [[x], [x, x]];
            public static int[,,] Cube(int x) => new int[x, x, x];
            public static Int128 Huge(int x) => x;
            public static Half Tiny(int x) => (Half)x;
            public static BigInteger Big(int x) => x;
            public static char Letter(int x) => (char)('a' + x);
            public static byte B(int x) => (byte)x; public static ushort US(int x) => (ushort)x; public static uint UI(int x) => (uint)x; public static ulong UL(int x) => (ulong)x;
            public static Exception Error(string m) => new InvalidOperationException(m);
            public static Type Kind(object o) => o.GetType();
            public static Action Act(List<int> log) => () => log.Add(9);
            public static Lazy<int> Lazy(int x) => new(() => x);
            public static Index I(int x) => ^x; public static Range R(int x) => x..;
            public static CancellationToken Token() => default;
            public static ArraySegment<int> Segment(int[] a) => new(a, 1, 1);
        }

        public static class Collected
        {
            public static ImmutableArray<int> IA(int x) => [x, x];
            public static ImmutableList<int> IL(int x) => [x, x];
            public static ImmutableHashSet<int> IH(int x) => [x];
            public static ImmutableDictionary<string, int> ID(int x) => ImmutableDictionary<string, int>.Empty.Add("a", x);
            public static ImmutableSortedSet<int> ISS(int x) => [x];
            public static ImmutableSortedDictionary<string, int> ISD(int x) => ImmutableSortedDictionary<string, int>.Empty.Add("a", x);
            public static ImmutableStack<int> IS(int x) => [x];
            public static ImmutableQueue<int> IQ(int x) => [x];
            public static ReadOnlyCollection<int> ROC(int x) => new([x]);
            public static ReadOnlyDictionary<string, int> ROD(int x) => new(new Dictionary<string, int> { ["a"] = x });
            public static FrozenSet<int> FS(int x) => new[] { x }.ToFrozenSet();
            public static FrozenDictionary<string, int> FD(int x) => new Dictionary<string, int> { ["a"] = x }.ToFrozenDictionary();
            public static ILookup<int, string> Look(string[] s) => s.ToLookup(x => x.Length);
            public static IOrderedEnumerable<int> Ordered(int[] s) => s.Order();
            public static IQueryable<int> Query(int[] s) => s.AsQueryable();
            public static IEnumerator<int> Enumerator(int n) { for (var i = 0; i < n; i++) yield return i; }
            public static IEnumerable Old(int n) { for (var i = 0; i < n; i++) yield return i; }
            public static ArrayList AL(int x) => [x];
            public static Hashtable HT(int x) => new() { ["a"] = x };
            public static Stack<int> S(int x) => new([x]); public static Queue<int> Q(int x) => new([x]); public static LinkedList<int> LL(int x) => new([x]);
            public static SortedDictionary<string, int> SD(int x) => new() { ["a"] = x }; public static SortedList<string, int> SL(int x) => new() { ["a"] = x }; public static SortedSet<int> SS(int x) => [x];
            public static PriorityQueue<string, int> PQ(int x) { var q = new PriorityQueue<string, int>(); q.Enqueue("a", x); return q; }
            public static ObservableCollection<int> OC(int x) => [x]; public static Collection<int> C(int x) => [x];
            public static IReadOnlySet<int> ROS(int x) => new HashSet<int> { x }; public static ISet<int> SET(int x) => new HashSet<int> { x };
            public static IGrouping<int, int> Group(int x) => new[] { x }.GroupBy(y => y).First();
        }

        public sealed class Bag : IEnumerable<int>
        {
            readonly List<int> items = [];
            public void Add(int x) => items.Add(x);
            public IEnumerator<int> GetEnumerator() => items.GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            public int Count => items.Count;
        }

        [InlineArray(4)] public struct Four { int first; public int Total() { var s = 0; foreach (var x in this) s += x; return s; } }

        public static class Ticks
        {
            static readonly int start;
            static int runs;
            static Ticks() { start = 40; runs++; try { if (runs > 100) throw new Exception(); } finally { start++; } }
            public static int Start() => start;
            public static int Runs => runs;
            public static volatile int Shared;
            public static int Bump() => Interlocked.Increment(ref Shared);
        }
        public static class Lazily { public static readonly int Value = 11; public static int Get() => Value; }
        public class GenericStatic<T> { public static readonly string Name; static GenericStatic() { Name = typeof(T).Name; } public static string Get() => Name; }


        """;

    /// <summary>지역 변수가 300개, 인자가 260개인 메서드와 ref 인자가 21개인 메서드. 번호가 한 바이트를 넘으면 IL의 명령이 다르다.</summary>
    static string Many()
    {
        string[] locals = [.. Enumerable.Range(0, 300).Select(i => $"v{i}")], parameters = [.. Enumerable.Range(0, 260).Select(i => $"a{i}")], places = [.. Enumerable.Range(0, 20).Select(i => $"b{i}")];
        return $$"""
            public static class Many
            {
                public static int Big(int x)
                {
                    int {{string.Join(", ", locals.Index().Select(v => $"{v.Item} = x + {v.Index}"))}};
                    var sum = 0;
                    for (var i = 1; i < 3; i++) sum = sum * i + {{string.Join(" + ", locals)}};
                    return sum;
                }

                public static int Wide({{string.Join(", ", parameters.Select(p => "int " + p))}}) => {{string.Join(" + ", parameters.Index().Select(p => $"{p.Item} * {p.Index + 1}"))}};
                public static int CallWide() => Wide({{string.Join(", ", parameters.Index().Select(p => p.Index))}});
                public static void WideRef(ref int a, {{string.Join(", ", places.Select(p => "ref int " + p))}}) { a++; {{string.Join(' ', places.Select(p => $"{p} += a;"))}} }
            }
            """;
    }
}
