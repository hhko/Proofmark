using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 어느 본문이 틀린 코드가 되고 어느 것이 그대로인가(<see cref="EngineStubs"/>). 사용자가 쓴 코드는 모두 틀리게 할 수 있어야 한다: 빠진 것이 있으면 아무 테스트도 그 답을 보지 않는다는 사실을 알릴 수 없다.
/// 거꾸로 컴파일러와 생성기가 쓴 본문을 바꾸면, 사용자가 쓰지 않은 답 때문에 맞는 테스트가 막힌다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>생성자, 정적 생성자, 초기화 식, 최상위 문은 그대로 돈다. 거기에 든 람다와 로컬 함수는 저마다 메서드 하나로 보고, 답이 있으면 그 답을 바꾼다. 그 안에 든 람다도 같다.</item>
/// <item>최상위 문의 형식(Program)에는 컴파일러가 [CompilerGenerated]를 붙이지만, 거기에 든 로컬 함수는 사용자가 쓴 것이다. 진입점은 그대로다.</item>
/// <item>로컬 함수가 바깥의 변수를 고치는 것은 답이 아니라 한 일이다. 컴파일러가 그 변수들을 ref 인자로 넘기더라도 답 바꾸기에서 되돌리지 않는다.</item>
/// <item>COM 생성기가 쓴 file 형식에는 [GeneratedCode]가 없다. 런타임이 COM 객체를 만들 때 묻는 인터페이스를 구현하거나 [DynamicInterfaceCastableImplementation]이 달린 file 형식은 생성기의 것으로 본다.</item>
/// <item>[UnmanagedCallersOnly]와 __arglist 메서드는 네이티브 코드나 가변 인자로만 불리므로 틀린 코드에서 뺀다. 자신을 다시 부르는 것이 불가능하다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubMembersTests
{
    /// <summary>제품을 <paramref name="way"/>대로 불러와 "Driving.Drive"의 Run이 적은 줄들을 준다.</summary>
    static string[] Run(byte[] driver, Func<MethodBase, int> way, params IEnumerable<byte[]> product)
    {
        using StubbedProduct loaded = new([driver, .. product]) { Way = way };
        return (string[])loaded.Call("Driving.Drive", "Run")!;
    }

    /// <summary>원래와 대조는 고치지 않은 제품과 같고, 비우기와 답 바꾸기는 stub마다 <paramref name="wrong"/>이다.</summary>
    static void AssertRuns(byte[] product, string driver, string[] right, params IEnumerable<(string Stub, string[] Lines)> wrong)
    {
        var compiled = StubbedProduct.Compile("Driving", driver, references: product);
        CollectionAssert.AreEqual(right, Run(compiled, static _ => ResultFormat.WayOriginal, product), "The unchanged product.");
        var stubs = StubbedProduct.StubsOf(product);
        foreach (var (stub, lines) in wrong)
        {
            Assert.IsTrue(stubs.ContainsKey(stub), $"There is no {stub} stub: the product has no method that counts as written.");
            foreach (var way in (int[])[ResultFormat.WayBlank, ResultFormat.WaySwapped])
            {
                var actual = Run(compiled, _ => way, stubs[stub]);
                CollectionAssert.AreEqual(lines, actual, $"{stub}, way {way}: {string.Join(" | ", actual)}");
            }

            foreach (var way in (int[])[ResultFormat.WayOriginal, ResultFormat.WayKept])
            {
                var actual = Run(compiled, _ => way, stubs[stub]);
                CollectionAssert.AreEqual(right, actual, $"{stub}, way {way}: {string.Join(" | ", actual)}");
            }
        }
    }

    // ---- 문자열 상수가 없는 DLL ----

    /// <summary>문자열 상수를 하나도 쓰지 않은 어셈블리에는 그것을 담는 힙(#US)이 아예 없을 수 있다. 붙이는 본문은 문자열 상수를 쓴다.</summary>
    [TestMethod]
    public void Assembly_without_a_string_heap_is_stubbed()
    {
        var product = WithoutStringHeap(StubbedProduct.Compile("Plain", """
            namespace Shop;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }
            """));
        using (PEReader pe = new(new MemoryStream(product))) Assert.AreEqual(0, pe.GetMetadataReader().GetHeapSize(HeapIndex.UserString));

        AssertRuns(product, """
            namespace Driving;

            public static class Drive
            {
                public static string[] Run() => [$"add {Shop.Calc.Add(3, 4)}"];
            }
            """, ["add 7"], (EngineStubs.Default, ["add 0"]), (EngineStubs.Negative, ["add -1"]));
    }

    /// <summary>메타데이터의 머리에서 #US 스트림을 지운다. 컴파일러는 비어 있어도 쓰지만, 어셈블리를 다시 쓰는 도구(Mono.Cecil 등)는 쓰지 않는다.</summary>
    static byte[] WithoutStringHeap(byte[] image)
    {
        using PEReader pe = new(new MemoryStream(image));
        var start = pe.PEHeaders.MetadataStartOffset;
        // 머리(II.24.2.1): 서명과 판 12바이트, 판의 이름, 플래그 2바이트, 스트림의 수 2바이트, 스트림마다 오프셋, 크기, 4바이트로 맞춘 이름.
        var first = start + 16 + BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(start + 12)) + 4;
        List<byte[]> streams = [];
        var at = first;
        for (var left = BinaryPrimitives.ReadInt16LittleEndian(image.AsSpan(first - 2)); left > 0; left--)
        {
            var name = image.AsSpan(at + 8);
            name = name[..name.IndexOf((byte)0)];
            var size = 8 + (name.Length + 4) / 4 * 4;
            if (Encoding.ASCII.GetString(name) != "#US") streams.Add([.. image.AsSpan(at, size)]);
            at += size;
        }

        byte[] made = [.. image];
        made.AsSpan(first, at - first).Clear();
        streams.SelectMany(s => s).ToArray().CopyTo(made, first);
        BinaryPrimitives.WriteInt16LittleEndian(made.AsSpan(first - 2), (short)streams.Count);
        return made;
    }

    // ---- file 형식 ----

    /// <summary>
    /// 파일 안에서만 보이는 형식(<c>file class</c>)은 메타데이터의 이름이 '&lt;'로 시작하지만 사용자가 쓴 것이다. 그 안에 든 형식도 그렇다. 생성기가 쓴 file 형식([GeneratedCode])과 컴파일러가 쓴 멤버(record의
    /// ToString)는 그대로다.
    /// </summary>
    [TestMethod]
    public void File_local_types_are_wrong_code() =>
        AssertRuns(StubbedProduct.Compile("Files", """
            namespace Shop;

            file sealed class Discount
            {
                public int Apply(int price) => price - 1;

                public sealed class Rounding
                {
                    public int Up(int price) => price + 9;
                }
            }

            file static class Prices
            {
                public static int Twice(this int price) => price * 2;
            }

            file readonly record struct Rate(int Percent)
            {
                public int Of(int price) => price * Percent;
            }

            file interface ITax
            {
                int Of(int price) => price + 5;
            }

            file sealed class NoTax : ITax;

            [System.CodeDom.Compiler.GeneratedCode("Generator", "1.0")]
            file static class Generated
            {
                public static int Keep(int price) => price + 100;
            }

            public sealed class Order
            {
                public readonly string Text;

                public Order(int price) =>
                    Text = $"{new Discount().Apply(price)} {new Discount.Rounding().Up(price)} {price.Twice()} {new Rate(3).Of(price)} {((ITax)new NoTax()).Of(price)}, {Generated.Keep(price)} {new Rate(3)}";
            }
            """), """
            namespace Driving;

            public static class Drive
            {
                public static string[] Run() => [new Shop.Order(10).Text];
            }
            """, ["9 19 20 30 15, 110 Rate { Percent = 3 }"],
            (EngineStubs.Default, ["0 0 0 0 0, 110 Rate { Percent = 3 }"]), (EngineStubs.Negative, ["-1 -1 -1 -1 -1, 110 Rate { Percent = 3 }"]));

    /// <summary>
    /// COM 생성기([GeneratedComInterface], [GeneratedComClass])가 쓴 file 형식에는 표시가 없는 멤버가 있다. 런타임이 객체를 COM으로 내보내거나 받을 때 부르는 것이라, 바꾸면 그 일이 InvalidCastException이나
    /// NullReferenceException으로 끝나 맞는 테스트가 단언까지 가지 못한다. 생성기가 쓴 쪽은 .NET 11 SDK가 낸 글에서 그런 멤버만 남긴 것이다. 사용자가 쓴 file 형식은 .NET의 다른 인터페이스를 구현해도 틀린
    /// 코드가 된다.
    /// </summary>
    [TestMethod]
    public void File_local_types_of_the_com_generator_stay()
    {
        var product = StubbedProduct.Compile("Com", """
            namespace Shop;

            using System.CodeDom.Compiler;
            using System.Collections.Generic;
            using System.Diagnostics;
            using System.Runtime.InteropServices;
            using System.Runtime.InteropServices.Marshalling;

            [GeneratedComInterface, Guid("5ab7b8a1-2f7d-4a39-9f0e-2c0f3a8f1f10")]
            public partial interface ICalc { int Add(int a, int b); }

            [GeneratedComInterface, Guid("5ab7b8a1-2f7d-4a39-9f0e-2c0f3a8f1f11")]
            public partial interface IMore : ICalc { int Twice(int a); }

            [GeneratedComClass]
            public partial class Calc : IMore
            {
                public int Add(int a, int b) => a + b;
                public int Twice(int a) => a * 2;
            }

            file sealed class ByPrice : IComparer<int>
            {
                public int Compare(int x, int y) => x - y;
            }

            // 여기부터 생성기가 쓴 쪽이다.
            [ComExposedClass<ComClassInformation>]
            partial class Calc { }

            [IUnknownDerived<InterfaceInformation, InterfaceImplementation>]
            partial interface IMore { }

            file sealed unsafe class ComClassInformation : IComExposedClass
            {
                public static ComWrappers.ComInterfaceEntry* GetComInterfaceEntries(out int count) { count = 0; return null; }
            }

            file sealed unsafe class InterfaceInformation : IIUnknownInterfaceType
            {
                public static Guid Iid { get; } = new("5ab7b8a1-2f7d-4a39-9f0e-2c0f3a8f1f11");
                public static void** ManagedVirtualMethodTable => null;
            }

            [DynamicInterfaceCastableImplementation]
            file interface InterfaceImplementation : IMore
            {
                [GeneratedCode("Microsoft.Interop.ComInterfaceGenerator", "11.0.15.3018")]
                int IMore.Twice(int a) => throw new UnreachableException();

                int ICalc.Add(int a, int b) => throw new UnreachableException();
            }
            """);
        var byPrice = StubbedProduct.Bodies(product).Select(b => b.Name).Single(n => n.EndsWith("__ByPrice.Compare", StringComparison.Ordinal));

        foreach (var (name, stub) in StubbedProduct.StubsOf(product)) StubbedProduct.AssertChanged(product, stub, name, "Calc.Add", "Calc.Twice", byPrice);
    }

    // ---- 그대로인 코드에 든 람다와 로컬 함수 ----

    /// <summary>초기화 식, 생성자, 정적 생성자에 든 람다와 로컬 함수. 바깥의 코드는 바꾸지 않으므로, 이것들을 빼면 어떤 틀린 코드도 이 규칙들을 시험하지 않는다.</summary>
    [TestMethod]
    [DataRow(ProductBuild.Debug)]
    [DataRow(ProductBuild.RuntimeAsync)]
    public void Lambdas_and_local_functions_in_initializers_and_constructors_are_wrong_code(ProductBuild build) =>
        AssertRuns(StubbedProduct.Compile("Rules", """
            namespace Shop;

            using System.Collections.Generic;

            public static class Rules
            {
                public static readonly Func<decimal, decimal> Vat = price => price * 0.1m;
                public static readonly Dictionary<string, Func<int, int>> Table = new() { ["twice"] = x => x * 2 };
                public static readonly Func<int, Task<int>> Later = async x => { await Task.Yield(); return x + 1; };
                public static readonly Func<int, Func<int, int>> Nested = x => y => x + y;
                public static readonly Func<int, int> Assigned, Local;
                public static readonly int Computed;

                static Rules()
                {
                    Assigned = x => x + 3;
                    Local = Next;
                    Computed = Next(41);

                    static int Next(int x) => x + 1;
                }

                public static Func<int, int> Property { get; } = x => x + 4;
            }

            public interface IRule
            {
                static readonly Func<int, int> Shared = x => x + 5;
            }

            public class Machine(int rate)
            {
                public readonly Func<int, int> Priced = x => x * rate;
                public readonly Func<int, int> Plain = x => x + 6;
            }

            public sealed class Turbo(int boost) : Named(() => boost + 7);

            public class Named(Func<int> number)
            {
                public readonly Func<int> Number = number;
            }

            public sealed class Box<T>
            {
                public readonly Func<T, int> Size = item => item!.ToString()!.Length;
                public readonly Func<int, T> Pick;

                public Box(T first)
                {
                    Pick = Choose;

                    T Choose(int index) => first;
                }
            }

            public struct Spot
            {
                public readonly Func<int> Where;

                public Spot(int at) => Where = () => at;
            }
            """, build), """
            namespace Driving;

            using Shop;

            public static class Drive
            {
                public static string[] Run() =>
                [
                    $"static field {(int)Rules.Vat(100)}", $"in a collection {Rules.Table["twice"](4)}", $"async {Rules.Later(4).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult()}",
                    $"static constructor {Rules.Assigned(4)}", $"local function {Rules.Local(4)}", $"called there {Rules.Computed}", $"property {Rules.Property(4)}", $"interface {IRule.Shared(4)}",
                    $"primary constructor {new Machine(5).Priced(4)}", $"field {new Machine(5).Plain(4)}", $"base call {new Turbo(5).Number()}",
                    $"generic type {new Box<string>("abc").Size("ab")}", $"generic local function '{new Box<string>("abc").Pick(0)}'", $"struct {new Spot(5).Where()}",
                    $"nested {(Rules.Nested(4) is { } inner ? inner(4).ToString() : "none")}",
                ];
            }
            """,
            [
                "static field 10", "in a collection 8", "async 5", "static constructor 7", "local function 5", "called there 42", "property 8", "interface 9", "primary constructor 20", "field 10", "base call 12",
                "generic type 2", "generic local function 'abc'", "struct 5", "nested 8",
            ],
            (EngineStubs.Default,
            [
                "static field 0", "in a collection 0", "async 0", "static constructor 0", "local function 0", "called there 0", "property 0", "interface 0", "primary constructor 0", "field 0", "base call 0",
                "generic type 0", "generic local function ''", "struct 0", "nested none",
            ]),
            (EngineStubs.Negative,
            [
                "static field -1", "in a collection -1", "async -1", "static constructor -1", "local function -1", "called there -1", "property -1", "interface -1", "primary constructor -1", "field -1",
                "base call -1", "generic type -1", "generic local function ''", "struct -1", "nested none",
            ]));

    /// <summary>
    /// 최상위 문은 앱의 준비라 그대로 돌고, 거기에 쓴 처리기와 로컬 함수는 틀린 코드가 된다. 작은 웹 앱은 규칙을 모두 여기에 쓴다. <c>Web.App</c>은 제품이 아닌 프레임워크의 자리다.
    /// </summary>
    [TestMethod]
    [DataRow("", "", DisplayName = "plain")]
    [DataRow("await Task.Yield();", "", DisplayName = "with await")]
    [DataRow("", "public partial class Program;", DisplayName = "with a written part of Program")]
    public void Lambdas_and_local_functions_in_top_level_statements_are_wrong_code(string wait, string part)
    {
        var web = StubbedProduct.Compile("Web", """
            namespace Web;

            using System.Collections.Generic;

            public static class App
            {
                public static readonly Dictionary<string, Delegate> Routes = [];

                public static void MapGet(string path, Delegate handler) => Routes[path] = handler;
            }
            """);
        var app = StubbedProduct.Compile("Site", $$"""
            using Web;

            var rate = 3;
            App.MapGet("/sum", (int a, int b) => a + b);
            App.MapGet("/rate", () => rate);
            App.MapGet("/priced", Priced);
            App.MapGet("/twice", Twice);
            {{wait}}
            return Twice(4);

            int Priced(int price) => price * rate;
            static int Twice(int x) => x * 2;

            {{part}}
            """, kind: OutputKind.ConsoleApplication, references: web);
        var stubs = StubbedProduct.StubsOf(app);

        Assert.AreEqual("exit 8, sum 7, rate 3, priced 12, twice 8", Visit(app, ResultFormat.WayOriginal), "The unchanged app.");
        foreach (var (name, answer) in ((string, int)[])[(EngineStubs.Default, 0), (EngineStubs.Negative, -1)])
        {
            var stub = stubs.GetValueOrDefault(name) ?? app;
            foreach (var way in (int[])[ResultFormat.WayBlank, ResultFormat.WaySwapped])
                Assert.AreEqual($"exit {answer}, sum {answer}, rate {answer}, priced {answer}, twice {answer}", Visit(stub, way), $"{name}, way {way}");
            foreach (var way in (int[])[ResultFormat.WayOriginal, ResultFormat.WayKept])
                Assert.AreEqual("exit 8, sum 7, rate 3, priced 12, twice 8", Visit(stub, way), $"{name}, way {way}");
        }

        string Visit(byte[] image, int way)
        {
            using StubbedProduct loaded = new(web, image) { Way = _ => way };
            // 진입점은 앱이 끝날 때까지 돌아오지 않는다. 틀린 코드가 앱을 멈추게 해도 시험은 끝난다.
            var run = Task.Run(() => StubbedProduct.Call(loaded.Assembly("Site").EntryPoint!, null, (object)Array.Empty<string>()));
            Assert.IsTrue(run.Wait(TimeSpan.FromSeconds(30)), $"way {way}: the app did not end.");
            var routes = (Dictionary<string, Delegate>)loaded.Type("Web.App").GetField("Routes")!.GetValue(null)!;
            return $"exit {run.Result}, sum {routes["/sum"].DynamicInvoke(3, 4)}, rate {routes["/rate"].DynamicInvoke()}, priced {routes["/priced"].DynamicInvoke(4)}, twice {routes["/twice"].DynamicInvoke(4)}";
        }
    }

    /// <summary>로컬 함수가 바깥의 변수를 고치면 컴파일러는 그 변수들을 구조체에 담아 ref로 넘긴다. 사용자가 쓴 ref 인자가 아니라 한 일이므로, 답을 바꿔도 남는다.</summary>
    [TestMethod]
    [DataRow(ProductBuild.Debug)]
    [DataRow(ProductBuild.Release)]
    public void Swapped_local_function_keeps_what_it_did_to_outer_variables(ProductBuild build)
    {
        var product = StubbedProduct.Compile("Tally", """
            namespace Shop;

            public sealed class Tally
            {
                public readonly string Text;

                public Tally(int start)
                {
                    var total = start;
                    var first = Add(1);
                    var second = Add(2);
                    Text = $"{first} {second}, total {total}";

                    int Add(int x)
                    {
                        total += x;
                        return total;
                    }
                }
            }
            """, build);
        var driver = StubbedProduct.Compile("Driving", """
            namespace Driving;

            public static class Drive
            {
                public static string[] Run() => [new Shop.Tally(10).Text];
            }
            """, references: product);
        var stub = StubbedProduct.StubsOf(product).GetValueOrDefault(EngineStubs.Default) ?? product;

        Assert.AreEqual("11 13, total 13", Run(driver, static _ => ResultFormat.WayOriginal, stub).Single());
        Assert.AreEqual("11 13, total 13", Run(driver, static _ => ResultFormat.WayKept, stub).Single());
        Assert.AreEqual("0 0, total 13", Run(driver, static _ => ResultFormat.WaySwapped, stub).Single());
        Assert.AreEqual("0 0, total 10", Run(driver, static _ => ResultFormat.WayBlank, stub).Single());
    }

    /// <summary>보통 메서드 안의 람다와 로컬 함수는 그 메서드의 일부다. 따로 묻지 않고, 바깥 메서드가 원래 본문을 돌면 함께 원래대로 돈다.</summary>
    [TestMethod]
    [DataRow(ProductBuild.Debug)]
    [DataRow(ProductBuild.RuntimeAsync)]
    public void Lambdas_and_local_functions_in_methods_belong_to_the_method(ProductBuild build)
    {
        var product = StubbedProduct.Compile("Ordinary", """
            namespace Shop;

            using System.Collections.Generic;
            using System.Linq;

            public sealed class Ordinary
            {
                public static Func<int, int> Adder(int by) => x => x + by;

                public static int Sum(int[] all)
                {
                    var sum = 0;
                    Array.ForEach(all, x => sum += x);
                    return sum;
                }

                public static int Twice(int x)
                {
                    return Double(x);

                    static int Double(int y) => y * 2;
                }

                public static IEnumerable<int> Up(int count)
                {
                    for (var i = 0; i < count; i++) yield return Next(i);

                    static int Next(int i) => i + 1;
                }

                public static async Task<int> Later(int x)
                {
                    await Task.Yield();
                    return await Next(x);

                    static async Task<int> Next(int i) { await Task.Yield(); return i + 1; }
                }

                public static int Size { get { return ((int[])[1, 2, 3]).Count(x => x > 1); } }

                public static T First<T>(T[] all) { return Pick(0); T Pick(int at) => all[at]; }
            }
            """, build);
        var driver = StubbedProduct.Compile("Driving", """
            namespace Driving;

            using Shop;

            public static class Drive
            {
                public static string[] Run() =>
                    [$"{Ordinary.Adder(1)(2)} {Ordinary.Sum([1, 2, 3])} {Ordinary.Twice(4)} {string.Join('+', Ordinary.Up(2))} {Ordinary.Later(4).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult()} {Ordinary.Size} {Ordinary.First([8, 9])}"];
            }
            """, references: product);
        foreach (var (name, stub) in StubbedProduct.StubsOf(product))
        {
            StubbedProduct.AssertChanged(product, stub, name, ((string[])["Adder", "Sum", "Twice", "Up", "Later", "get_Size", "First"]).Select(m => "Ordinary." + m));
            Assert.AreEqual("3 6 8 1+2 5 2 8", Run(driver, static m => m.Name.StartsWith('<') ? ResultFormat.WayBlank : ResultFormat.WayOriginal, stub).Single(), name);
        }
    }

    /// <summary>
    /// 생성자처럼 그대로인 코드를 위해 컴파일러가 만든 메서드는 바꾸지 않는다: 긴 switch의 해시, 익명 형식의 속성, 컬렉션 식의 목록, 클로저의 생성자, 상태 기계. 바꾸면 사용자가 쓴 대로 도는 생성자가 다른 값을 낸다.
    /// </summary>
    [TestMethod]
    [DataRow(ProductBuild.Debug)]
    [DataRow(ProductBuild.Release)]
    public void What_the_compiler_made_for_a_constructor_stays(ProductBuild build)
    {
        var product = StubbedProduct.Compile("Made", """
            namespace Shop;

            using System.Collections.Generic;
            using System.Linq;

            public sealed record Made
            {
                public string Text { get; }

                public Made(string word, params int[] numbers)
                {
                    var hashed = word switch { "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10, _ => 0 };
                    var pair = new { Word = word, Count = numbers.Length };
                    IReadOnlyList<int> list = [.. numbers, 5];
                    IEnumerable<int> single = [7];
                    Span<int> span = [1, hashed, 3];
                    Text = $"{hashed} {pair.Word} {pair} {list[0]} {list.Count} {single.First()} {span[1]} {new Size(3, 4)} {new Size(3, 4) == new Size(3, 4)}";
                }
            }

            public readonly record struct Size(int Width, int Height);
            """, build);

        Assert.IsEmpty(StubbedProduct.StubsOf(product), "Nothing here has a written body.");
    }

    // ---- 생성기와 컴파일러가 쓴 속성과 이벤트 ----

    /// <summary>
    /// [GeneratedCode]와 [CompilerGenerated]는 접근자가 아니라 속성이나 이벤트에 붙는다. [GeneratedRegex]를 붙인 부분 속성이 그렇다: 생성기가 쓴 쪽에만 [GeneratedCode]가 있다. 그 접근자를 바꾸면 사용자가 쓰지 않은
    /// 정규식이 null이 된다.
    /// </summary>
    [TestMethod]
    public void Accessors_of_generated_properties_and_events_stay()
    {
        var product = StubbedProduct.Compile("Generated", """
            namespace Shop;

            using System.CodeDom.Compiler;
            using System.Runtime.CompilerServices;
            using System.Text.RegularExpressions;

            public sealed partial class Reader
            {
                public string Seen = "";

                public Reader(string text)
                {
                    Name = " a ";
                    this[3] = 4;
                    Changed += Console.WriteLine;
                    Seen += $"{Digits.Count(text)} '{Name}' {this[3]} {Made}";
                }

                [GeneratedRegex("[0-9]+")]
                private static partial Regex Digits { get; }

                public int Written { get { return 6; } }

                public event Action Heard { add => Seen += "heard "; remove => Seen += "lost "; }
            }

            // 여기부터 생성기가 쓴 쪽이다.
            partial class Reader
            {
                string name = "";

                [GeneratedCode("System.Text.RegularExpressions.Generator", "11.0")]
                private static partial Regex Digits { get { return new("[0-9]+"); } }

                [GeneratedCode("Toolkit", "1.0")]
                public string Name { get => name; set => name = value.Trim(); }

                [GeneratedCode("Toolkit", "1.0")]
                public int this[int index] { get => name.Length + index; set => name += value; }

                [GeneratedCode("Toolkit", "1.0")]
                public event Action Changed { add => Seen += "joined "; remove => Seen += "left "; }

                [CompilerGenerated]
                public int Made { get { return 5; } }
            }
            """);

        foreach (var (name, stub) in StubbedProduct.StubsOf(product))
        {
            StubbedProduct.AssertChanged(product, stub, name, "Reader.get_Written", "Reader.add_Heard", "Reader.remove_Heard");
            using StubbedProduct loaded = new(stub) { Way = static _ => ResultFormat.WayBlank };
            var reader = Activator.CreateInstance(loaded.Type("Shop.Reader"), "a1b22")!;
            Assert.AreEqual("joined 2 'a4' 5 5", reader.GetType().GetField("Seen")!.GetValue(reader), name);
        }
    }

    // ---- await가 쓰는 멤버 ----

    /// <summary>
    /// 틀리게 한 메서드의 이름이 <paramref name="wrong"/>이다. <paramref name="free"/>는 await가 스스로 부르는 멤버라, 그대로 두든 고치든 기다림이 끝나기만 하면 된다. 끝나는지는 돌려서 본다(<see cref="EngineStubValuesTests"/>의 await하는 답).
    /// </summary>
    static void AssertWrong(byte[] product, byte[] stub, string label, string[] wrong, string[] free)
    {
        var changed = StubbedProduct.Bodies(product).Zip(StubbedProduct.Bodies(stub)).Where(pair => !pair.First.Code.AsSpan().SequenceEqual(pair.Second.Code)).Select(pair => pair.First.Name).Except(free);
        Assert.AreEqual(string.Join('\n', wrong.Order(StringComparer.Ordinal)), string.Join('\n', changed.Order(StringComparer.Ordinal)), $"{label}: the changed methods.");
    }

    /// <summary>
    /// await와 foreach가 쓰는 도구를 돌려주는 메서드도 여느 메서드처럼 틀린다. 그대로 두면 아무 테스트도 그 답을 보지 않는다는 사실을 알릴 수 없다.
    /// <list type="bullet">
    /// <item>.NET의 await 도구(<c>TaskAwaiter</c>, <c>ConfigureAwait</c>의 답과 그 안쪽 도구 등)와 <c>Regex.ValueMatchEnumerator</c>, <c>Regex.ValueSplitEnumerator</c>. .NET 11의 공개 형식을 훑어 모두 넣었다. WPF의 것(<c>DispatcherPriorityAwaitable</c>)은 이 시험이 참조할 수 없어 없다.</item>
    /// <item><c>INotifyCompletion</c>을 구현하는 제품의 형식에서 값을 주는 <c>GetResult</c>. 물려받은 것과 명시적으로 구현한 것도 같다.</item>
    /// <item>이름만 같은 것(<c>IObserver&lt;T&gt;.OnCompleted</c>, 주문의 <c>IsCompleted</c>).</item>
    /// </list>
    /// </summary>
    [TestMethod]
    public void Await_tools_and_shared_names_are_wrong()
    {
        var product = StubbedProduct.Compile("Awaited", """
            namespace Shop;

            using System.Collections.Generic;
            using System.Runtime.CompilerServices;
            using System.Text.RegularExpressions;

            public static class Tools
            {
                public static TaskAwaiter Wait(Task work) => work.GetAwaiter();
                public static TaskAwaiter<int> Answer(Task<int> work) => work.GetAwaiter();
                public static ValueTaskAwaiter WaitQuickly(ValueTask work) => work.GetAwaiter();
                public static ValueTaskAwaiter<T> AnswerQuickly<T>(ValueTask<T> work) => work.GetAwaiter();
                public static ConfiguredTaskAwaitable Rest(Task work) => work.ConfigureAwait(false);
                public static ConfiguredTaskAwaitable<int> Later(Task<int> work) => work.ConfigureAwait(false);
                public static ConfiguredValueTaskAwaitable RestQuickly(ValueTask work) => work.ConfigureAwait(false);
                public static ConfiguredValueTaskAwaitable<int> LaterQuickly(ValueTask<int> work) => work.ConfigureAwait(false);
                public static ConfiguredCancelableAsyncEnumerable<int> Each(IAsyncEnumerable<int> items) => items.ConfigureAwait(false);
                public static ConfiguredAsyncDisposable Close(IAsyncDisposable door) => door.ConfigureAwait(false);
                public static YieldAwaitable Turn => Task.Yield();
                public static ConfiguredTaskAwaitable.ConfiguredTaskAwaiter InsideRest(Task work) => work.ConfigureAwait(false).GetAwaiter();
                public static ConfiguredTaskAwaitable<int>.ConfiguredTaskAwaiter InsideLater(Task<int> work) => work.ConfigureAwait(false).GetAwaiter();
                public static ConfiguredValueTaskAwaitable.ConfiguredValueTaskAwaiter InsideRestQuickly(ValueTask work) => work.ConfigureAwait(false).GetAwaiter();
                public static ConfiguredValueTaskAwaitable<int>.ConfiguredValueTaskAwaiter InsideLaterQuickly(ValueTask<int> work) => work.ConfigureAwait(false).GetAwaiter();
                public static ConfiguredCancelableAsyncEnumerable<int>.Enumerator InsideEach(IAsyncEnumerable<int> items) => items.ConfigureAwait(false).GetAsyncEnumerator();
                public static YieldAwaitable.YieldAwaiter InsideTurn() => Task.Yield().GetAwaiter();
                public static Regex.ValueMatchEnumerator Words(string text) => Regex.EnumerateMatches(text, "[a-z]");
                public static Regex.ValueSplitEnumerator Parts(string text) => Regex.EnumerateSplits(text, ",");
            }

            public readonly struct Ticket<T>(Task<T> work) : ICriticalNotifyCompletion
            {
                readonly Task<T> work = work;
                public Ticket<T> GetAwaiter() => this;
                public bool IsCompleted => work.IsCompleted;
                public T GetResult() => work.GetAwaiter().GetResult();
                public void OnCompleted(Action next) => work.GetAwaiter().OnCompleted(next);
                public void UnsafeOnCompleted(Action next) => work.GetAwaiter().UnsafeOnCompleted(next);
            }

            public interface IWaiter : INotifyCompletion
            {
                bool IsCompleted { get; }
                int GetResult();
            }

            public sealed class Explicit(Task<int> work) : IWaiter
            {
                bool IWaiter.IsCompleted => work.IsCompleted;
                int IWaiter.GetResult() => work.GetAwaiter().GetResult();
                void INotifyCompletion.OnCompleted(Action next) => work.GetAwaiter().OnCompleted(next);
            }

            public abstract class Waiting : INotifyCompletion
            {
                public abstract bool IsCompleted { get; }
                public abstract void OnCompleted(Action next);
            }

            public sealed class Inheriting(Task<int> work) : Waiting
            {
                public override bool IsCompleted => work.IsCompleted;
                public int GetResult() => work.GetAwaiter().GetResult();
                public override void OnCompleted(Action next) => work.GetAwaiter().OnCompleted(next);
            }

            public sealed class Order(int paid, int price)
            {
                public bool IsCompleted => paid >= price;
                public bool GetResult() => IsCompleted;
            }

            public static class Orders
            {
                public static IWaiter GetAwaiter(this Order order) => new Explicit(Task.FromResult(order.IsCompleted ? 1 : 0));
            }

            public sealed class Watcher : IObserver<int>
            {
                public bool Closed;
                public void OnCompleted() => Closed = true;
                public void OnError(Exception error) => Closed = true;
                public void OnNext(int value) => Closed = false;
            }
            """);

        var stubs = StubbedProduct.StubsOf(product);

        CollectionAssert.AreEquivalent((string[])[EngineStubs.Default, EngineStubs.Negative], stubs.Keys.ToArray());
        foreach (var (name, stub) in stubs)
            AssertWrong(product, stub, name,
                wrong:
                [
                    .. ((string[])["Wait", "Answer", "WaitQuickly", "AnswerQuickly", "Rest", "Later", "RestQuickly", "LaterQuickly", "Each", "Close", "get_Turn", "InsideRest", "InsideLater", "InsideRestQuickly", "InsideLaterQuickly", "InsideEach", "InsideTurn", "Words", "Parts"]).Select(tool => "Tools." + tool),
                    "Ticket`1.GetResult", "Explicit.Shop.IWaiter.GetResult", "Inheriting.GetResult", "Order.get_IsCompleted", "Order.GetResult", "Watcher.OnCompleted", "Watcher.OnError", "Watcher.OnNext",
                ],
                free:
                [
                    "Ticket`1.GetAwaiter", "Ticket`1.get_IsCompleted", "Ticket`1.OnCompleted", "Ticket`1.UnsafeOnCompleted", "Explicit.Shop.IWaiter.get_IsCompleted", "Explicit.System.Runtime.CompilerServices.INotifyCompletion.OnCompleted",
                    "Inheriting.get_IsCompleted", "Inheriting.OnCompleted", "Orders.GetAwaiter",
                ]);
    }

    /// <summary>ValueTask의 뒤에 서는 제품의 형식(<c>IValueTaskSource</c>, <c>IValueTaskSource&lt;T&gt;</c>)에서도 답을 주는 <c>GetResult</c>는 틀린다. 값이 없어도 그렇다: 기다린 일이 실패했는지가 답이다.</summary>
    [TestMethod]
    public void Answers_of_a_value_task_source_are_wrong()
    {
        var product = StubbedProduct.Compile("Seats", """
            namespace Shop;

            using System.Threading.Tasks.Sources;

            public sealed class Seat : IValueTaskSource<int>
            {
                ManualResetValueTaskSourceCore<int> source = new();
                public int GetResult(short token) => source.GetResult(token);
                public ValueTaskSourceStatus GetStatus(short token) => source.GetStatus(token);
                public void OnCompleted(Action<object?> next, object? state, short token, ValueTaskSourceOnCompletedFlags flags) => source.OnCompleted(next, state, token, flags);
            }

            public sealed class Bell : IValueTaskSource<string>, IValueTaskSource
            {
                ManualResetValueTaskSourceCore<string> source = new();
                string IValueTaskSource<string>.GetResult(short token) => source.GetResult(token);
                void IValueTaskSource.GetResult(short token) => source.GetResult(token);
                ValueTaskSourceStatus IValueTaskSource<string>.GetStatus(short token) => source.GetStatus(token);
                ValueTaskSourceStatus IValueTaskSource.GetStatus(short token) => source.GetStatus(token);
                void IValueTaskSource<string>.OnCompleted(Action<object?> next, object? state, short token, ValueTaskSourceOnCompletedFlags flags) => source.OnCompleted(next, state, token, flags);
                void IValueTaskSource.OnCompleted(Action<object?> next, object? state, short token, ValueTaskSourceOnCompletedFlags flags) => source.OnCompleted(next, state, token, flags);
            }
            """);
        const string Sources = "System.Threading.Tasks.Sources.IValueTaskSource";

        var stubs = StubbedProduct.StubsOf(product);

        CollectionAssert.AreEquivalent((string[])[EngineStubs.Default, EngineStubs.Negative], stubs.Keys.ToArray());
        foreach (var (name, stub) in stubs)
            AssertWrong(product, stub, name,
                wrong: ["Seat.GetResult", $"Bell.{Sources}<System.String>.GetResult", $"Bell.{Sources}.GetResult"],
                free:
                [
                    "Seat.GetStatus", "Seat.OnCompleted", $"Bell.{Sources}<System.String>.GetStatus", $"Bell.{Sources}.GetStatus", $"Bell.{Sources}<System.String>.OnCompleted", $"Bell.{Sources}.OnCompleted",
                ]);
    }

    // ---- 자신을 다시 부를 수 없는 메서드 ----

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int Native(int x);

    /// <summary>
    /// 네이티브 코드만 부를 수 있는 메서드([UnmanagedCallersOnly])는 그대로다. 관리 코드가 부르면 런타임이 프로세스를 끝내므로, 자신을 다시 부르는 갈림을 붙일 수 없다. 여기서는 본문이 그대로인 것을 먼저 본다: 그렇지 않은데
    /// 부르면 이 테스트 호스트가 죽는다.
    /// </summary>
    [TestMethod]
    public void Methods_only_native_code_calls_stay()
    {
        var product = StubbedProduct.Compile("Natives", """
            namespace Shop;

            using System.Runtime.CompilerServices;
            using System.Runtime.InteropServices;

            public static unsafe class Natives
            {
                [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
                public static int Triple(int x) => x * 3;

                [UnmanagedCallersOnly]
                public static void Note(int* seen) => *seen = 7;

                public static delegate* unmanaged[Cdecl]<int, int> Pointer() => &Triple;
            }
            """);

        foreach (var (name, stub) in StubbedProduct.StubsOf(product))
        {
            StubbedProduct.AssertChanged(product, stub, name, "Natives.Pointer");
            foreach (var way in (int[])[ResultFormat.WayBlank, ResultFormat.WaySwapped, ResultFormat.WayKept])
            {
                using StubbedProduct loaded = new(stub) { Way = _ => way };
                var triple = Marshal.GetDelegateForFunctionPointer<Native>(loaded.Type("Shop.Natives").GetMethod("Triple")!.MethodHandle.GetFunctionPointer());
                Assert.AreEqual(12, triple(4), $"{name}, way {way}");
                GC.KeepAlive(loaded);
            }
        }
    }

    /// <summary>가변 인자(__arglist)를 받는 메서드는 그대로다. 자신을 다시 부를 때 받은 인자를 넘길 방법이 없다. 부르는 것은 Windows에서만 된다.</summary>
    [TestMethod]
    public void Methods_with_a_variable_argument_list_stay()
    {
        var product = StubbedProduct.Compile("Varied", """
            namespace Shop;

            public static class Varied
            {
                public static int Sum(int first, __arglist)
                {
                    var rest = new ArgIterator(__arglist);
                    var sum = first;
                    while (rest.GetRemainingCount() > 0) sum += __refvalue(rest.GetNextArg(), int);
                    return sum;
                }

                public static int Ordinary(int x) => x + 1;
            }

            public sealed class Caller
            {
                public readonly int Sum = Varied.Sum(1, __arglist(2, 3));
            }
            """);

        foreach (var (name, stub) in StubbedProduct.StubsOf(product))
        {
            StubbedProduct.AssertChanged(product, stub, name, "Varied.Ordinary");
            if (!OperatingSystem.IsWindows()) continue;
            using StubbedProduct loaded = new(stub) { Way = static _ => ResultFormat.WaySwapped };
            var caller = Activator.CreateInstance(loaded.Type("Shop.Caller"))!;
            Assert.AreEqual(6, caller.GetType().GetField("Sum")!.GetValue(caller), name);
        }
    }
}
