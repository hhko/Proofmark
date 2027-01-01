using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226: 판정마다 엔진이 제품 IL에서 메서드 본문을 기본값과 음수 반환으로 바꾼 stub 묶음을 만든다(<see cref="EngineStubs"/>). 같은 바이트에서는 늘 같은 묶음이다.
/// 제품을 실제로 컴파일해 stub을 만들고, stub을 새 문맥에 불러 메서드를 불러 본다. 사람이 쓴 stub과 같은 모양(본문만 틀리고 상태와 서명은 그대로)인지 본다.
/// 초안 밖 가정은 <see cref="EngineStubs"/>의 요약에 있다(방식마다 stub 하나, 순서, 빈 묶음, 바꾸는 멤버와 바꾸지 않는 멤버).
/// </summary>
[TestClass]
public sealed class EngineStubsTests
{
    /// <summary>
    /// 메서드의 여러 모양: 정적, 인스턴스, 부호 있는 수와 없는 수, Nullable, 참조 형식, 구조체, 제네릭, async, Task와 ValueTask, out과 ref, void, 사용자가 쓴
    /// 속성 접근자와 자동 속성, 생성자와 정적 생성자, 인터페이스의 기본 구현, record, struct와 연산자, 오버로드, 명시적 인터페이스 구현.
    /// </summary>
    const string Shapes = """
        namespace Shop;

        using System.Collections.Generic;

        public static class Calc
        {
            public static int Add(int a, int b) => a + b;
            public static int Add(int a, int b, int c) => a + b + c;
            public static long Wide(long a) => a * 2;
            public static short Small(short a) => (short)(a + 1);
            public static sbyte Tiny(sbyte a) => (sbyte)(a + 1);
            public static double Half(double a) => a / 2;
            public static float Third(float a) => a / 3;
            public static decimal Price(decimal a) => a * 1.1m;
            public static nint Native(nint a) => a + 1;
            public static int? Maybe(int a) => a;
            public static uint Unsigned(uint a) => a + 1;
            public static ulong UnsignedWide(ulong a) => a + 1;
            public static byte Byte(byte a) => (byte)(a + 1);
            public static bool IsEven(int a) => a % 2 == 0;
            public static string Name(int a) => "n" + a;
            public static char Letter() => 'x';
            public static int[] Pair(int a) => [a, a];
            public static System.DateTime Epoch() => System.DateTime.UnixEpoch;
            public static T First<T>(T a, T b) => a;
            public static bool TryHalf(int a, out int half) { half = a / 2; return a % 2 == 0; }
            public static void Bump(ref int a) => a++;
            public static async Task<int> AddAsync(int a, int b) { await Task.Yield(); return a + b; }
            public static Task<int> AddTask(int a, int b) => Task.FromResult(a + b);
            public static async Task Touch(List<int> list) { await Task.Yield(); list.Add(1); }
            public static ValueTask<int> AddValue(int a, int b) => new(a + b);
            public static async ValueTask<long> WideValue(long a) { await Task.Yield(); return a; }
            public static IEnumerable<int> Count(int n) { for (var i = 0; i < n; i++) yield return i; }
            public static List<int> Items(int n) => [n];
            public static IReadOnlyList<int> ReadOnlyItems(int n) => [n];
            public static IList<int> ListItems(int n) => [n];
            public static ICollection<int> CollectionItems(int n) => [n];
            public static IReadOnlyCollection<int> ReadOnlyCollectionItems(int n) => [n];
            public static IEnumerable<int> Sequence(int n) => [n];
            public static Dictionary<string, int> Table(int n) => new() { ["a"] = n };
            public static IDictionary<string, int> TableView(int n) => new Dictionary<string, int> { ["a"] = n };
            public static IReadOnlyDictionary<string, int> ReadOnlyTable(int n) => new Dictionary<string, int> { ["a"] = n };
            public static HashSet<int> Set(int n) => [n];
            public static string? MaybeName(int a) => a > 0 ? "n" + a : null;
            public static Line MakeLine(int price) => new(price, 1);
            public static Line? MaybeLine(int price) => price > 0 ? new(price, 1) : null;
            public static Receipt MakeReceipt(int total) => new(total);
            public static IRate Rate() => new FlatRate();
            public static Shape MakeShape() => new Square();
            public static Task<string> NameAsync(int a) => Task.FromResult("n" + a);
            public static Task<List<int>> ItemsAsync(int n) => Task.FromResult<List<int>>([n]);
            public static ValueTask<Line> LineValue(int price) => new(new Line(price, 1));
        }

        public sealed class Receipt(int total)
        {
            public int Total { get; } = total;
            public string Note { get; } = "paid";
        }

        public abstract class Shape
        {
            public abstract int Sides();
        }

        public sealed class Square : Shape
        {
            public override int Sides() => 4;
        }

        public sealed class Account : System.IComparable<Account>
        {
            public static int Created;
            int balance;
            int rate;

            static Account() => Created = 7;

            public Account(int balance) => this.balance = balance;

            public int Balance => balance;

            public int Limit { get; set; } = 100;

            public int Rate { get => rate; set => rate = value * 2; }

            public void Deposit(int amount) => balance += amount;

            public static int Fee(int amount) => amount / 10;

            int System.IComparable<Account>.CompareTo(Account? other) => balance - (other?.balance ?? 0);
        }

        public interface IRate
        {
            int Percent(int amount) => amount / 100;
        }

        public sealed class FlatRate : IRate;

        public sealed record Line(int Price, int Quantity)
        {
            public int Total() => Price * Quantity;
        }

        public readonly struct Money(int cents)
        {
            public int Cents { get; } = cents;

            public int Dollars() => Cents / 100;

            public static Money operator +(Money a, Money b) => new(a.Cents + b.Cents);
        }

        public sealed class Box<T>(T value)
        {
            public T Get() => value;
        }
        """;

    static readonly Lazy<byte[]> ShapesImage = new(() => Compile("Shop", Shapes));

    static byte[] Compile(string assembly, string source, params byte[][] references)
    {
        var compiled = Sample.Compile([($"/repo/src/{assembly}.cs", source)], assembly, [.. references.Select(r => MetadataReference.CreateFromImage(r))]);
        Assert.IsEmpty(compiled.Errors, string.Join("\n", compiled.Errors));
        using var image = new MemoryStream();
        var emitted = compiled.Output.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    }

    /// <summary>stub 하나를 새 문맥에 불러 다룬다. 묶음 안의 어셈블리를 모두 같은 문맥에 불러, 서로 참조할 수 있다.</summary>
    sealed class Loaded : IDisposable
    {
        readonly AssemblyLoadContext context = new("proofmark-engine-stub", isCollectible: true);
        readonly Dictionary<string, Assembly> assemblies = [with(StringComparer.Ordinal)];

        public Loaded(IEnumerable<(string Name, byte[] Image)> images)
        {
            foreach (var (name, image) in images) assemblies[name] = context.LoadFromStream(new MemoryStream(image));
            context.Resolving += (_, wanted) => assemblies.GetValueOrDefault(wanted.Name ?? "");
        }

        public Loaded(EngineStub stub) : this(stub.Assemblies.Select(a => (a.Name, a.Image)))
        {
        }

        public Type Type(string name, string assembly = "Shop") => assemblies[assembly].GetType(name, throwOnError: true)!;

        public object? Call(string type, string method, params object?[] args) => Call(Type(type), method, null, args);

        public object? Call(Type type, string method, object? target, params object?[] args)
        {
            var found = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance)
                .Single(m => m.Name == method && m.GetParameters().Length == args.Length && !m.IsGenericMethodDefinition);
            return Unwrap(() => found.Invoke(target, args));
        }

        public object New(string type, params object?[] args) => Unwrap(() => Activator.CreateInstance(Type(type), args))!;

        public void Dispose() => context.Unload();

        static object? Unwrap(Func<object?> call)
        {
            try
            {
                return call();
            }
            catch (TargetInvocationException wrapped) when (wrapped.InnerException is not null)
            {
                throw new AssertFailedException("The stubbed member threw " + wrapped.InnerException, wrapped.InnerException);
            }
        }
    }

    static IReadOnlyList<EngineStub> StubsOf(params byte[][] product) => EngineStubs.Of(product);

    static EngineStub Stub(string name) => StubsOf(ShapesImage.Value).Single(s => s.Name == name);

    // ---- 묶음 ----

    /// <summary>묶음은 default와 negative 두 stub이고 그 순서다. stub마다 받은 제품 어셈블리를 같은 이름으로 하나씩 담는다.</summary>
    [TestMethod]
    public void Set_is_default_then_negative_and_keeps_the_product_assemblies()
    {
        var stubs = StubsOf(ShapesImage.Value);

        CollectionAssert.AreEqual((string[])[EngineStubs.Default, EngineStubs.Negative], stubs.Select(s => s.Name).ToArray());
        foreach (var stub in stubs)
        {
            Assert.HasCount(1, stub.Assemblies, stub.Name);
            Assert.AreEqual("Shop", stub.Assemblies[0].Name, stub.Name);
            CollectionAssert.AreNotEqual(ShapesImage.Value, stub.Assemblies[0].Image, $"{stub.Name} must change the bodies.");
        }
    }

    /// <summary>
    /// 같은 바이트에서는 늘 같은 묶음, 같은 바이트다: 다시 만들어도, 문화권(tr-TR의 I/ı, 숫자 형식)을 바꿔도, 여러 스레드가 함께 만들어도. 받은 바이트는 바꾸지 않는다.
    /// </summary>
    [TestMethod]
    public void Same_bytes_give_the_same_stubs_in_any_culture_and_at_once()
    {
        var product = ShapesImage.Value;
        var copy = (byte[])product.Clone();
        var first = Shown(StubsOf(product));

        Assert.AreEqual(first, Shown(StubsOf(product)), "Making the stubs again changed them.");
        foreach (var culture in (string[])["tr-TR", "ko-KR", "ar-SA", ""])
            Assert.AreEqual(first, Harness.WithCulture(culture, () => Shown(StubsOf(product))), culture);
        var together = new string[16];
        Parallel.For(0, together.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => together[i] = Shown(StubsOf(product)));
        foreach (var shown in together) Assert.AreEqual(first, shown, "Stubs made at once differ.");
        CollectionAssert.AreEqual(copy, product, "Making stubs changed the product bytes it was given.");
    }

    static string Shown(IReadOnlyList<EngineStub> stubs) =>
        string.Join("\n", stubs.Select(s => s.Name + ": " + string.Join(", ", s.Assemblies.Select(a => a.Name + "=" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(a.Image))))));

    /// <summary>
    /// stub은 이름, 버전, 형식, 메서드 서명이 제품과 같다. 테스트 어셈블리를 다시 빌드하지 않고 바꿔 넣을 수 있어야, 판정하는 빌드가 구현을 돌린 그 빌드다.
    /// 더한 것은 한 프로세스에서 원래 코드와 틀린 코드를 오가는 데 쓰는 형식 하나(<see cref="ResultFormat.SwitchType"/>)뿐이다.
    /// </summary>
    [TestMethod]
    public void Stubs_keep_the_identity_and_every_signature()
    {
        using var original = new Loaded([("Shop", ShapesImage.Value)]);
        var before = Signatures(original);
        foreach (var stub in StubsOf(ShapesImage.Value))
        {
            using var loaded = new Loaded(stub);
            var assembly = loaded.Type("Shop.Calc").Assembly;

            Assert.AreEqual(original.Type("Shop.Calc").Assembly.GetName().FullName, assembly.GetName().FullName, stub.Name);
            CollectionAssert.AreEquivalent((string[])[.. Types(original), ResultFormat.SwitchType], Types(loaded), $"{stub.Name} added or removed another type.");
            CollectionAssert.AreEqual(before, Signatures(loaded).Where(s => !s.StartsWith(ResultFormat.SwitchType + "::", StringComparison.Ordinal)).ToArray(), $"{stub.Name} changed a type or a signature.");
        }
    }

    static string[] Types(Loaded loaded) => [.. loaded.Type("Shop.Calc").Assembly.GetTypes().Select(t => t.FullName!)];

    static List<string> Signatures(Loaded loaded) =>
    [
        .. loaded.Type("Shop.Calc").Assembly.GetTypes()
            .SelectMany(t => t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(m => t.FullName + "::" + m))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// stub은 모두 올바른 IL이다. 형식마다 메서드를 기본값 인자로 불러 InvalidProgramException, BadImageFormatException, TypeLoadException,
    /// MissingMethodException이 나지 않는다. 그런 예외는 단언이 아니라서, 나면 모든 property가 거부하지 못해 아무것도 증명되지 않는다.
    /// </summary>
    [TestMethod]
    public void Every_stubbed_method_runs()
    {
        foreach (var stub in StubsOf(ShapesImage.Value))
        {
            using var loaded = new Loaded(stub);
            foreach (var type in loaded.Type("Shop.Calc").Assembly.GetTypes().Where(t => !t.ContainsGenericParameters && !t.IsInterface))
            {
                // 정적 클래스는 abstract이므로 정적 메서드만 부른다.
                var target = type.IsAbstract ? null : type.IsValueType ? Activator.CreateInstance(type) : type.GetConstructors().FirstOrDefault() is { } ctor
                    ? ctor.Invoke([.. ctor.GetParameters().Select(p => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null)])
                    : null;
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.ContainsGenericParameters))
                {
                    if (!method.IsStatic && target is null) continue;
                    object?[] args = [.. method.GetParameters().Select(p => p.ParameterType.IsByRef
                        ? (p.ParameterType.GetElementType()!.IsValueType ? Activator.CreateInstance(p.ParameterType.GetElementType()!) : null)
                        : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null)];
                    try
                    {
                        var result = method.Invoke(method.IsStatic ? null : target, args);
                        if (result is Task task) task.GetAwaiter().GetResult();
                    }
                    catch (TargetInvocationException thrown) when (thrown.InnerException is InvalidProgramException or BadImageFormatException or TypeLoadException or MissingMethodException)
                    {
                        Assert.Fail($"{stub.Name}: {type.FullName}.{method.Name} is not valid IL: {thrown.InnerException}");
                    }
                    catch (TargetInvocationException)
                    {
                        // 바꾸지 않은 멤버(record의 Equals 등)가 기본값 인자로 던지는 것은 이 검사의 대상이 아니다.
                    }
                }
            }
        }
    }

    // ---- 바꾼 본문 ----

    /// <summary>default stub: 모든 반환 형식의 기본값. 부호 없는 수, bool, 참조 형식(문자열과 배열 포함), 구조체도 기본값이다.</summary>
    [TestMethod]
    [DataRow("Add", new object[] { 3, 4 }, 0)]
    [DataRow("Wide", new object[] { 3L }, 0L)]
    [DataRow("Small", new object[] { (short)3 }, (short)0)]
    [DataRow("Tiny", new object[] { (sbyte)3 }, (sbyte)0)]
    [DataRow("Half", new object[] { 3.0 }, 0.0)]
    [DataRow("Third", new object[] { 3f }, 0f)]
    [DataRow("Unsigned", new object[] { 3u }, 0u)]
    [DataRow("UnsignedWide", new object[] { 3ul }, 0ul)]
    [DataRow("Byte", new object[] { (byte)3 }, (byte)0)]
    [DataRow("IsEven", new object[] { 4 }, false)]
    [DataRow("Letter", new object[0], '\0')]
    public void Default_stub_returns_the_default_value(string method, object[] args, object expected)
    {
        using var loaded = new Loaded(Stub(EngineStubs.Default));

        Assert.AreEqual(expected, loaded.Call("Shop.Calc", method, args), method);
    }

    /// <summary>default stub의 나머지 모양: decimal, nint, Nullable, 참조 형식, 구조체, 3인자 오버로드, 제네릭 메서드.</summary>
    [TestMethod]
    public void Default_stub_returns_defaults_for_every_other_shape()
    {
        using var loaded = new Loaded(Stub(EngineStubs.Default));

        Assert.AreEqual(0m, loaded.Call("Shop.Calc", "Price", 3m));
        Assert.AreEqual((nint)0, loaded.Call("Shop.Calc", "Native", (nint)3));
        Assert.AreEqual(0, loaded.Call("Shop.Calc", "Maybe", 3), "Nullable<int> has the value 0 in the default stub, so .Value does not throw before an assertion.");
        Assert.AreEqual("", loaded.Call("Shop.Calc", "Name", 3), "A string is empty in the default stub.");
        Assert.AreEqual(0, ((int[])loaded.Call("Shop.Calc", "Pair", 3)!).Length, "An array is empty in the default stub.");
        Assert.AreEqual(default(DateTime), loaded.Call("Shop.Calc", "Epoch"));
        Assert.AreEqual(0, loaded.Call("Shop.Calc", "Add", 1, 2, 3), "Every overload is stubbed.");
        var first = loaded.Type("Shop.Calc").GetMethod("First")!;
        Assert.AreEqual(0, first.MakeGenericMethod(typeof(int)).Invoke(null, [5, 6]), "A generic method returns default(T) for a value type.");
        Assert.AreEqual("", first.MakeGenericMethod(typeof(string)).Invoke(null, ["a", "b"]), "A generic T is the same as its type written out: the stub asks for it when it runs.");
    }

    /// <summary>
    /// stub은 형식에 맞는 틀린 값을 돌려준다. null을 돌려주면 맞는 property도 단언 전에 NullReferenceException으로 끝나고, 그 예외는 거부가 아니라서 증명되지 않는다.
    /// string은 "", 배열과 흔한 컬렉션 형식과 인터페이스는 빈 것, 만들 수 있는 클래스와 record는 필드가 모두 기본값인 객체(생성자와 필드 초기화는 돌지 않는다),
    /// Task와 ValueTask는 그런 값으로 끝난 작업이다. 다른 인터페이스와 추상 클래스는 멤버가 모두 그 stub의 답을 내는 물건이다. 그것도 null이면 답이 있는지만 묻는 약한 property가 두 stub을 모두 거부한다. nullable로 표시한 반환(string?, Line?)도 같은
    /// 값이다(초안 밖 가정: null을 돌려주면 null을 다루지 않는 맞는 property가 막히고, null이 아닌 값은 "없으면 null" property를 단언으로 거부한다). 두 stub이 같다.
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Stubs_return_a_wrong_value_of_the_right_shape(string name)
    {
        using var loaded = new Loaded(Stub(name));

        foreach (var method in (string[])["Items", "ReadOnlyItems", "ListItems", "CollectionItems", "ReadOnlyCollectionItems", "Sequence", "Count", "Table", "TableView", "ReadOnlyTable", "Set"])
        {
            var value = loaded.Call("Shop.Calc", method, 3);
            Assert.IsNotNull(value, $"{name}: {method} returns an empty collection, not null.");
            Assert.IsFalse(((System.Collections.IEnumerable)value).GetEnumerator().MoveNext(), $"{name}: {method} returns an empty collection.");
        }

        Assert.AreEqual("", loaded.Call("Shop.Calc", "Name", 3), name);
        Assert.AreEqual("", loaded.Call("Shop.Calc", "MaybeName", 3), $"{name}: a nullable string is empty too.");
        foreach (var method in (string[])["MakeLine", "MaybeLine"])
        {
            var line = loaded.Call("Shop.Calc", method, 3);
            Assert.IsNotNull(line, $"{name}: {method} returns a record whose fields are default values.");
            Assert.AreEqual(0, line.GetType().GetProperty("Price")!.GetValue(line), $"{name}: {method}");
            Assert.AreEqual(0, line.GetType().GetProperty("Quantity")!.GetValue(line), $"{name}: {method}");
        }

        var receipt = loaded.Call("Shop.Calc", "MakeReceipt", 3);
        Assert.IsNotNull(receipt, $"{name}: a class with a constructor is made too.");
        Assert.AreEqual(0, receipt.GetType().GetProperty("Total")!.GetValue(receipt), name);
        Assert.AreEqual("", receipt.GetType().GetProperty("Note")!.GetValue(receipt), $"{name}: every field holds the blank value of its type; no constructor or field initializer runs.");
        var number = name == EngineStubs.Negative ? -1 : 0;
        var rate = loaded.Call("Shop.Calc", "Rate");
        Assert.IsNotNull(rate, $"{name}: an interface is an object whose members are wrong.");
        Assert.AreEqual(number, loaded.Type("Shop.IRate").GetMethod("Percent")!.Invoke(rate, [300]), $"{name}: a body in the interface is wrong too.");
        var shape = loaded.Call("Shop.Calc", "MakeShape");
        Assert.IsNotNull(shape, $"{name}: an abstract class is an object whose members are wrong.");
        Assert.AreEqual(number, loaded.Type("Shop.Shape").GetMethod("Sides")!.Invoke(shape, null), $"{name}: an abstract member gives the answer of the stub.");

        Assert.AreEqual("", ((Task<string>)loaded.Call("Shop.Calc", "NameAsync", 3)!).Result, $"{name}: a task holds the same value.");
        var items = (System.Collections.IEnumerable)loaded.Type("Shop.Calc").GetMethod("ItemsAsync")!.ReturnType.GetProperty("Result")!.GetValue(loaded.Call("Shop.Calc", "ItemsAsync", 3))!;
        Assert.IsFalse(items.GetEnumerator().MoveNext(), $"{name}: a task of a list holds an empty list.");
        var task = loaded.Call("Shop.Calc", "LineValue", 3)!;
        var held = task.GetType().GetProperty("Result")!.GetValue(task);
        Assert.IsNotNull(held, $"{name}: a value task of a record holds a record.");
        Assert.AreEqual(0, held.GetType().GetProperty("Price")!.GetValue(held), name);
    }

    /// <summary>
    /// negative stub: 부호 있는 수(sbyte, short, int, long, nint, float, double, decimal, 그 Nullable)는 -1이다. 부호 없는 수, bool, 참조 형식, 구조체,
    /// 제네릭 T는 기본값이다(초안 밖 가정).
    /// </summary>
    [TestMethod]
    public void Negative_stub_returns_minus_one_for_signed_numbers_and_the_default_otherwise()
    {
        using var loaded = new Loaded(Stub(EngineStubs.Negative));

        Assert.AreEqual(-1, loaded.Call("Shop.Calc", "Add", 3, 4));
        Assert.AreEqual(-1, loaded.Call("Shop.Calc", "Add", 1, 2, 3));
        Assert.AreEqual(-1L, loaded.Call("Shop.Calc", "Wide", 3L));
        Assert.AreEqual((short)-1, loaded.Call("Shop.Calc", "Small", (short)3));
        Assert.AreEqual((sbyte)-1, loaded.Call("Shop.Calc", "Tiny", (sbyte)3));
        Assert.AreEqual(-1.0, loaded.Call("Shop.Calc", "Half", 3.0));
        Assert.AreEqual(-1f, loaded.Call("Shop.Calc", "Third", 3f));
        Assert.AreEqual(-1m, loaded.Call("Shop.Calc", "Price", 3m));
        Assert.AreEqual((nint)(-1), loaded.Call("Shop.Calc", "Native", (nint)3));
        Assert.AreEqual(-1, loaded.Call("Shop.Calc", "Maybe", 3), "Nullable<int> is -1 in the negative stub.");
        Assert.AreEqual(0u, loaded.Call("Shop.Calc", "Unsigned", 3u), "An unsigned number cannot be negative, so it is the default.");
        Assert.AreEqual(0ul, loaded.Call("Shop.Calc", "UnsignedWide", 3ul));
        Assert.AreEqual((byte)0, loaded.Call("Shop.Calc", "Byte", (byte)3));
        Assert.IsFalse((bool)loaded.Call("Shop.Calc", "IsEven", 4)!);
        Assert.AreEqual("", loaded.Call("Shop.Calc", "Name", 3));
        Assert.AreEqual(0, loaded.Type("Shop.Calc").GetMethod("First")!.MakeGenericMethod(typeof(int)).Invoke(null, [5, 6]), "A generic T has no known sign, so it is the default.");
    }

    /// <summary>
    /// Task와 ValueTask는 이미 끝난 작업이고 그 값은 기본값이나 -1이다. null을 돌려주면 await가 NullReferenceException을 던져(단언이 아니다) 어떤 async property도
    /// 거부하지 못한다. async 메서드도, async가 아닌 Task 메서드도 같다. 본문이 하던 일(목록에 더하기)은 하지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default, 0)]
    [DataRow(EngineStubs.Negative, -1)]
    public void Tasks_are_completed_with_the_stub_value(string name, int expected)
    {
        using var loaded = new Loaded(Stub(name));

        var async = (Task<int>)loaded.Call("Shop.Calc", "AddAsync", 3, 4)!;
        Assert.IsTrue(async.IsCompletedSuccessfully, $"{name}: an async Task<int> is completed.");
        Assert.AreEqual(expected, async.Result);
        Assert.AreEqual(expected, ((Task<int>)loaded.Call("Shop.Calc", "AddTask", 3, 4)!).Result);
        var value = (ValueTask<int>)loaded.Call("Shop.Calc", "AddValue", 3, 4)!;
        Assert.IsTrue(value.IsCompletedSuccessfully);
        Assert.AreEqual(expected, value.Result);
        var wide = (ValueTask<long>)loaded.Call("Shop.Calc", "WideValue", 3L)!;
        Assert.AreEqual((long)expected, wide.GetAwaiter().GetResult());
        List<int> list = [];
        var touch = (Task)loaded.Call("Shop.Calc", "Touch", list)!;
        Assert.IsTrue(touch.IsCompletedSuccessfully, $"{name}: an async Task is completed.");
        Assert.IsEmpty(list, "The stubbed body does not do what the implementation did.");
    }

    /// <summary>out 인자는 기본값이고, ref 인자는 그대로다. void는 아무것도 하지 않는다.</summary>
    [TestMethod]
    [DataRow(EngineStubs.Default)]
    [DataRow(EngineStubs.Negative)]
    public void Out_is_the_default_ref_is_untouched_and_void_does_nothing(string name)
    {
        using var loaded = new Loaded(Stub(name));

        object?[] tryHalf = [8, 99];
        Assert.IsFalse((bool)loaded.Call(loaded.Type("Shop.Calc"), "TryHalf", null, tryHalf)!);
        Assert.AreEqual(0, tryHalf[1], $"{name}: an out argument is the default.");
        object?[] bump = [5];
        loaded.Call(loaded.Type("Shop.Calc"), "Bump", null, bump);
        Assert.AreEqual(5, bump[0], $"{name}: a stubbed void body changes nothing.");
        var account = loaded.New("Shop.Account", 10);
        loaded.Call(account.GetType(), "Deposit", account, 5);
        Assert.AreEqual(10, Field(account, "balance"), $"{name}: Deposit does nothing.");
    }

    /// <summary>
    /// 생성자와 정적 생성자는 그대로다: 테스트가 만든 상태(필드, 자동 속성의 초기값)가 남는다. 사용자가 쓴 속성 접근자는 바뀌고, 컴파일러가 만든 자동 속성은
    /// 그대로다. setter도 바뀐다(아무것도 하지 않는다).
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default, 0)]
    [DataRow(EngineStubs.Negative, -1)]
    public void Constructors_and_auto_properties_stay_and_written_accessors_are_stubbed(string name, int expected)
    {
        using var loaded = new Loaded(Stub(name));

        var account = loaded.New("Shop.Account", 10);
        Assert.AreEqual(10, Field(account, "balance"), $"{name}: the constructor keeps its body.");
        Assert.AreEqual(7, loaded.Type("Shop.Account").GetField("Created")!.GetValue(null), $"{name}: the static constructor keeps its body.");
        Assert.AreEqual(100, account.GetType().GetProperty("Limit")!.GetValue(account), $"{name}: an auto-property and its initializer stay.");
        Assert.AreEqual(expected, account.GetType().GetProperty("Balance")!.GetValue(account), $"{name}: a written getter is stubbed.");
        account.GetType().GetProperty("Rate")!.SetValue(account, 5);
        Assert.AreEqual(0, Field(account, "rate"), $"{name}: a written setter is stubbed.");
        Assert.AreEqual(expected, loaded.Call("Shop.Account", "Fee", 100));
        var compare = account.GetType().GetInterfaceMap(account.GetType().GetInterfaces().Single(i => i.Name.StartsWith("IComparable", StringComparison.Ordinal))).TargetMethods.Single();
        Assert.AreEqual(expected, compare.Invoke(account, [loaded.New("Shop.Account", 3)]), $"{name}: an explicit interface implementation is stubbed.");
    }

    /// <summary>인터페이스의 기본 구현도 사용자가 쓴 본문이라 바뀐다. 구현하는 형식이 그 메서드를 쓰지 않아도 인터페이스로 부르면 stub의 값이다.</summary>
    [TestMethod]
    [DataRow(EngineStubs.Default, 0)]
    [DataRow(EngineStubs.Negative, -1)]
    public void Default_interface_implementation_is_stubbed(string name, int expected)
    {
        using var loaded = new Loaded(Stub(name));

        var rate = loaded.New("Shop.FlatRate");
        var percent = loaded.Type("Shop.IRate").GetMethod("Percent")!;
        Assert.AreEqual(expected, percent.Invoke(rate, [1000]));
    }

    /// <summary>
    /// record: 사용자가 쓴 메서드(Total)는 바뀌고, 컴파일러가 만든 멤버(속성, Equals, ==, ToString, Deconstruct)는 그대로다. 같은 값의 두 record는 stub에서도 같다.
    /// struct: 사용자가 쓴 메서드와 연산자는 바뀌고 생성자와 자동 속성은 그대로다. 제네릭 형식의 메서드는 default(T)다.
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default, 0)]
    [DataRow(EngineStubs.Negative, -1)]
    public void Records_structs_and_generic_types_keep_what_the_compiler_wrote(string name, int expected)
    {
        using var loaded = new Loaded(Stub(name));

        var line = loaded.New("Shop.Line", 3, 2);
        Assert.AreEqual(expected, loaded.Call(line.GetType(), "Total", line), $"{name}: a written record method is stubbed.");
        Assert.AreEqual(3, line.GetType().GetProperty("Price")!.GetValue(line), $"{name}: a positional property stays.");
        Assert.IsTrue(line.Equals(loaded.New("Shop.Line", 3, 2)), $"{name}: record equality stays.");
        Assert.IsFalse(line.Equals(loaded.New("Shop.Line", 3, 1)), $"{name}: record equality still tells values apart.");
        StringAssert.Contains(line.ToString(), "Price = 3", $"{name}: record ToString stays.");

        var money = loaded.New("Shop.Money", 250);
        Assert.AreEqual(250, money.GetType().GetProperty("Cents")!.GetValue(money), $"{name}: the struct constructor and auto-property stay.");
        Assert.AreEqual(expected, loaded.Call(money.GetType(), "Dollars", money));
        var sum = loaded.Call(money.GetType(), "op_Addition", null, money, money)!;
        Assert.AreEqual(0, sum.GetType().GetProperty("Cents")!.GetValue(sum), $"{name}: a written operator returns the default struct.");

        var box = Activator.CreateInstance(loaded.Type("Shop.Box`1").MakeGenericType(typeof(int)), 9)!;
        Assert.AreEqual(0, box.GetType().GetMethod("Get")!.Invoke(box, null), $"{name}: a method of a generic type returns default(T).");
    }

    static object? Field(object target, string name) => target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target);

    // ---- 경계 ----

    /// <summary>부호 있는 수를 돌려주는 메서드가 없으면 negative는 default와 같은 코드라 묶음에 넣지 않는다. 묶음은 default 하나다.</summary>
    [TestMethod]
    public void Without_signed_numbers_the_set_is_default_alone()
    {
        var product = Compile("Flags", """
            namespace Flags;

            public static class Rules
            {
                public static bool Allowed(int age) => age >= 18;
                public static string Label(int age) => age.ToString(System.Globalization.CultureInfo.InvariantCulture);
                public static uint Count(uint a) => a + 1;
            }
            """);

        CollectionAssert.AreEqual((string[])[EngineStubs.Default], StubsOf(product).Select(s => s.Name).ToArray());
    }

    /// <summary>
    /// 사용자가 쓴 본문이 하나도 없으면(자동 속성, 위치 record, 생성자뿐) 바꿀 것이 없어 묶음이 빈다. 빈 묶음을 "모두 거부했다"로 세면 아무것도 확인하지 않은
    /// property가 증명되므로, 판정은 빈 묶음으로 증명하지 않는다(RejectionTests).
    /// </summary>
    [TestMethod]
    public void Product_without_written_bodies_has_no_stub()
    {
        var product = Compile("Data", """
            namespace Data;

            public sealed record Point(int X, int Y);

            public sealed class Holder
            {
                public Holder(int value) => Value = value;

                public int Value { get; }
            }

            public interface IShape
            {
                int Area();
            }
            """);

        Assert.IsEmpty(StubsOf(product));
    }

    /// <summary>
    /// 제품이 여러 어셈블리면 stub 하나가 모두를 함께 바꾼다. 받은 순서와 이름을 지키고, 다른 어셈블리를 부르는 메서드와 불리는 메서드가 모두 바뀐다.
    /// 생성자는 그대로라, 생성자 안에서 다른 어셈블리를 부르는 코드는 그 어셈블리가 바뀌어야 틀린 값을 낸다.
    /// </summary>
    [TestMethod]
    public void Several_product_assemblies_are_stubbed_together()
    {
        var pricing = Compile("Shop.Pricing", """
            namespace Shop;

            public static class Pricing
            {
                public static int Add(int a, int b) => a + b;
            }
            """);
        var domain = Compile("Shop.Domain", """
            namespace Shop;

            public sealed class Basket
            {
                public Basket(int a, int b) => Sum = Pricing.Add(a, b);

                public int Sum { get; }

                public int Twice() => Pricing.Add(Sum, Sum);
            }
            """, pricing);

        var stubs = StubsOf(domain, pricing);

        CollectionAssert.AreEqual((string[])[EngineStubs.Default, EngineStubs.Negative], stubs.Select(s => s.Name).ToArray());
        foreach (var stub in stubs)
        {
            CollectionAssert.AreEqual((string[])["Shop.Domain", "Shop.Pricing"], stub.Assemblies.Select(a => a.Name).ToArray(), stub.Name);
            using var loaded = new Loaded(stub);
            var basket = Activator.CreateInstance(loaded.Type("Shop.Basket", "Shop.Domain"), 3, 4)!;
            var expected = stub.Name == EngineStubs.Default ? 0 : -1;
            Assert.AreEqual(expected, basket.GetType().GetProperty("Sum")!.GetValue(basket), $"{stub.Name}: the constructor calls the stubbed assembly.");
            Assert.AreEqual(expected, basket.GetType().GetMethod("Twice")!.Invoke(basket, null), stub.Name);
        }
    }

    /// <summary>빈 목록에서는 빈 묶음이다. 제품을 찾지 못한 테스트 프로젝트가 그렇다.</summary>
    [TestMethod]
    public void No_product_has_no_stub() => Assert.IsEmpty(StubsOf());

    /// <summary>Debug와 Release처럼 최적화만 다른 두 빌드도 각자의 바이트에서 같은 묶음 이름을 낸다. 판정은 그 빌드의 본문으로 한다.</summary>
    [TestMethod]
    public void Optimized_and_debug_builds_give_the_same_stub_names()
    {
        var debug = ShapesImage.Value;
        var compiled = Sample.CompileWith([("/repo/src/Shop.cs", Shapes)], options => options.WithOptimizationLevel(OptimizationLevel.Release));
        var release = compiled.Output.WithAssemblyName("Shop");
        using var image = new MemoryStream();
        Assert.IsTrue(release.Emit(image).Success);

        CollectionAssert.AreEqual(StubsOf(debug).Select(s => s.Name).ToArray(), StubsOf(image.ToArray()).Select(s => s.Name).ToArray());
        using var loaded = new Loaded(StubsOf(image.ToArray()).Single(s => s.Name == EngineStubs.Negative));
        Assert.AreEqual(-1, loaded.Call("Shop.Calc", "Add", 3, 4), "The optimized build is stubbed too.");
    }

    /// <summary>문화권에 따라 이름이 바뀌면 같은 빌드가 다른 리포트를 낸다. 이름은 고정 문자열이다.</summary>
    [TestMethod]
    public void Stub_names_are_fixed_words() =>
        Harness.WithCulture("tr-TR", () =>
        {
            CollectionAssert.AreEqual((string[])["default", "negative"], StubsOf(ShapesImage.Value).Select(s => s.Name).ToArray());
            return 0;
        });
}
