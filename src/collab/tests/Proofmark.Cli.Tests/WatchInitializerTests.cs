using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 정적 생성자가 시작과 끝을 엔진에 알리게 고친다(<see cref="StubImage.WatchInitializer"/>). 알리는 것 말고는 고치지 않은 DLL과 같아야 한다: 한 번만 돌고, 서로 부를 때의 차례가 같고, 예외가 같다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>엔진의 약속은 <see cref="ResultFormat.StaticKey"/>에 담긴 함수 하나다. 시작에는 (형식, null)을 받고, null이 아닌 것을 돌려주면 그 생성자는 제 본문을 스스로 부른 뒤 (형식, 예외나 빈 문자열)로 끝을 알린다. 끝에
/// 돌려준 예외는 런타임에 던진다. 엔진이 없으면 아무것도 알리지 않고 그대로 돈다.</item>
/// <item>엔진이 돌려준 예외를 던질 때, 처음 던진 자리의 스택 추적이 남는다. 사용자가 보는 예외(TypeInitializationException의 안쪽)에서 어디서 실패했는지 찾는 길이 그것뿐이다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class WatchInitializerTests
{
    static readonly Lazy<byte[]> Product = new(() => StubbedProduct.Compile("Statics", """
        namespace Shop;

        public static class Rates
        {
            public static int Read;
            static Rates() { Read = 1; Load("rates.json"); }
            static void Load(string file) => throw new InvalidOperationException("cannot read " + file);
        }

        public static class Careful
        {
            public static string Log = "";
            static Careful()
            {
                try { Log += "try "; throw new InvalidOperationException("first"); }
                catch (InvalidOperationException e) when (e.Message == "first") { Log += "caught "; }
                finally { Log += "finally"; }
            }
        }

        public class Cache<T>
        {
            public static readonly string Name;
            public static int Runs;
            static Cache() { Runs++; Name = "of " + typeof(T).Name; }

            public class Inner<U>
            {
                public static readonly string Name;
                static Inner() => Name = typeof(T).Name + " " + typeof(U).Name;
            }
        }

        public struct Slot<T>
        {
            public static readonly string Name;
            static Slot() { var size = new T[3].Length; Name = typeof(T).Name + " " + size; }
        }

        public static class First
        {
            public static readonly int Value;
            static First() => Value = Second.Value + 1;
        }

        public static class Second
        {
            public static readonly int Value;
            static Second() => Value = First.Value + 10;
        }
        """));

    static readonly Lazy<byte[]> Watched = new(() => Watch(Product.Value));

    /// <summary>제품이 쓴 정적 생성자를 모두 고친다. 컴파일러의 형식과 스위치의 형식은 뺀다. 제네릭 형식은 자신을 형식 인자로 채운 토큰으로 가리킨다.</summary>
    static byte[] Watch(byte[] image)
    {
        using PEReader pe = new(new MemoryStream(image, writable: false));
        var reader = pe.GetMetadataReader();
        StubImage watched = new(image, pe);
        foreach (var handle in reader.TypeDefinitions.Where(t => !EngineStubs.IsGenerated(reader, t)))
        {
            var type = reader.GetTypeDefinition(handle);
            foreach (var method in type.GetMethods().Where(m => reader.StringComparer.Equals(reader.GetMethodDefinition(m).Name, ".cctor")))
            {
                var body = pe.GetMethodBody(reader.GetMethodDefinition(method).RelativeVirtualAddress);
                var (locals, count) = StubBody.LocalsOf(reader, body);
                var (own, self) = (MetadataTokens.GetToken(handle), MetadataTokens.GetToken(method));
                if (type.GetGenericParameters().Count is > 0 and var arguments)
                {
                    own = watched.TypeSpec(StubBody.Itself(reader, handle, arguments));
                    self = watched.MemberRef(own, ".cctor", [0x00, 0x00, 0x01]);
                }

                watched.WatchInitializer(method, body, locals, count, own, self);
            }
        }

        return watched.Build();
    }

    /// <summary>엔진의 자리. 시작과 끝을 적는다.</summary>
    sealed class Watcher : IDisposable
    {
        readonly object? before = AppContext.GetData(ResultFormat.StaticKey);

        [ThreadStatic]
        static Type? inner;

        public Watcher() => AppContext.SetData(ResultFormat.StaticKey, (Func<object, object?, object?>)Told);

        public List<string> Log { get; } = [];

        public List<Exception> Errors { get; } = [];

        /// <summary>정적 생성자의 예외를 런타임에 돌려주는가. 아니면 엔진이 갖고, 그 형식은 쓸 수 있다.</summary>
        public bool GivesBack { get; init; }

        public void Dispose() => AppContext.SetData(ResultFormat.StaticKey, before);

        object? Told(object type, object? ended)
        {
            var which = (Type)type;
            if (ended is null)
            {
                // 바깥 부름이면 본문을 스스로 부르라고 하고, 그 안쪽 부름은 본문을 돌게 둔다.
                if (inner == which) return inner = null;
                Log.Add("start " + Named(which));
                return inner = which;
            }

            Log.Add("end " + Named(which));
            if (ended is not Exception error) return null;
            Errors.Add(error);
            return GivesBack ? error : null;
        }

        static string Named(Type type) => type.Name + string.Concat(type.GenericTypeArguments.Select(a => " " + a.Name));
    }

    static object? Field(StubbedProduct product, string type, string field, params Type[] arguments) => Closed(product, type, arguments).GetField(field)!.GetValue(null);

    static Type Closed(StubbedProduct product, string type, params Type[] arguments) => product.Type(type) is var open && arguments.Length == 0 ? open : open.MakeGenericType(arguments);

    static Exception FailureOf(StubbedProduct product, string type) => Assert.ThrowsExactly<TypeInitializationException>(() => RuntimeHelpers.RunClassConstructor(product.Type(type).TypeHandle)).InnerException!;

    /// <summary>엔진이 예외를 돌려주면 진짜 프로그램처럼 그 형식을 쓰는 것이 예외를 받는다. 어디서 났는지도 그대로 보인다.</summary>
    [TestMethod]
    public void Failure_given_back_keeps_its_stack_trace()
    {
        using StubbedProduct plain = new(Product.Value), watched = new(Watched.Value);
        var expected = FailureOf(plain, "Shop.Rates");
        StringAssert.Contains(expected.StackTrace, "Shop.Rates.Load", "The unchanged product shows where it failed.");
        using Watcher watcher = new() { GivesBack = true };

        var actual = FailureOf(watched, "Shop.Rates");

        Assert.AreEqual(expected.Message, actual.Message);
        Assert.AreSame(watcher.Errors.Single(), actual);
        StringAssert.Contains(actual.StackTrace, "Shop.Rates.Load");
    }

    /// <summary>엔진이 예외를 갖고 있으면 그 형식은 계속 쓸 수 있다. 예외 앞에서 정한 필드가 보인다.</summary>
    [TestMethod]
    public void Failure_kept_by_the_engine_leaves_the_type_usable()
    {
        using StubbedProduct watched = new(Watched.Value);
        using Watcher watcher = new();

        Assert.AreEqual(1, Field(watched, "Shop.Rates", "Read"));
        Assert.AreEqual("cannot read rates.json", watcher.Errors.Single().Message);
        CollectionAssert.AreEqual((string[])["start Rates", "end Rates"], watcher.Log);
    }

    /// <summary>본문에 있던 예외 처리는 자리가 밀려도 그대로다.</summary>
    [TestMethod]
    public void Handlers_in_the_body_still_work()
    {
        using StubbedProduct watched = new(Watched.Value);
        using Watcher watcher = new();

        Assert.AreEqual("try caught finally", Field(watched, "Shop.Careful", "Log"));
        Assert.IsEmpty(watcher.Errors);
    }

    /// <summary>제네릭 형식은 형식 인자마다 정적 생성자가 따로 돈다. 저마다 제 이름으로 한 번씩 알린다.</summary>
    [TestMethod]
    public void Generic_types_tell_each_of_their_types()
    {
        using StubbedProduct watched = new(Watched.Value);
        using Watcher watcher = new();

        Assert.AreEqual("of Int32", Field(watched, "Shop.Cache`1", "Name", typeof(int)));
        Assert.AreEqual("of String", Field(watched, "Shop.Cache`1", "Name", typeof(string)));
        Assert.AreEqual("of Object", Field(watched, "Shop.Cache`1", "Name", typeof(object)));
        Assert.AreEqual(1, Field(watched, "Shop.Cache`1", "Runs", typeof(string)));
        Assert.AreEqual("String Int32", Field(watched, "Shop.Cache`1+Inner`1", "Name", typeof(string), typeof(int)));
        Assert.AreEqual("Byte 3", Field(watched, "Shop.Slot`1", "Name", typeof(byte)));
        CollectionAssert.AreEqual((string[])
        [
            "start Cache`1 Int32", "end Cache`1 Int32", "start Cache`1 String", "end Cache`1 String", "start Cache`1 Object", "end Cache`1 Object", "start Inner`1 String Int32", "end Inner`1 String Int32",
            "start Slot`1 Byte", "end Slot`1 Byte",
        ], watcher.Log, string.Join(", ", watcher.Log));
    }

    /// <summary>두 정적 생성자가 서로의 값을 읽으면, 나중에 시작한 것이 먼저 것의 아직 정하지 않은 값을 본다. 고친 DLL도 같은 값을 내고, 끝난 차례대로 알린다.</summary>
    [TestMethod]
    [DataRow("Shop.First", "Shop.Second", DisplayName = "First, then Second")]
    [DataRow("Shop.Second", "Shop.First", DisplayName = "Second, then First")]
    public void Initializers_that_read_each_other_give_the_same_values(string one, string other)
    {
        using StubbedProduct plain = new(Product.Value), watched = new(Watched.Value);
        using Watcher watcher = new();

        Assert.AreEqual((Field(plain, one, "Value"), Field(plain, other, "Value")), (Field(watched, one, "Value"), Field(watched, other, "Value")));
        CollectionAssert.AreEqual((string[])["start " + one[5..], "start " + other[5..], "end " + other[5..], "end " + one[5..]], watcher.Log);
    }

    /// <summary>엔진이 없으면(고친 DLL이 다른 프로세스에서 돌면) 그대로 돈다.</summary>
    [TestMethod]
    public void Without_an_engine_the_initializers_run_as_written()
    {
        using StubbedProduct watched = new(Watched.Value);

        Assert.AreEqual("of Int32", Field(watched, "Shop.Cache`1", "Name", typeof(int)));
        Assert.AreEqual((11, 10), (Field(watched, "Shop.First", "Value"), Field(watched, "Shop.Second", "Value")));
        var failure = FailureOf(watched, "Shop.Rates");
        Assert.AreEqual("cannot read rates.json", failure.Message);
        StringAssert.Contains(failure.StackTrace, "Shop.Rates.Load");
    }

    /// <summary>틀린 코드를 만든 DLL도 알리게 할 수 있다. 엔진은 두 고침을 겹쳐 쓴다: 정적 생성자는 원래 본문이고, 그것이 부르는 메서드는 틀릴 수 있다.</summary>
    [TestMethod]
    public void Stubbed_product_can_be_watched()
    {
        using StubbedProduct watched = new(Watch(StubbedProduct.StubsOf(Product.Value)[EngineStubs.Default])) { Way = static _ => ResultFormat.WayBlank };
        using Watcher watcher = new() { GivesBack = true };

        Assert.AreEqual(1, Field(watched, "Shop.Rates", "Read"), "The method that fails is blank.");
        Assert.AreEqual("of String", Field(watched, "Shop.Cache`1", "Name", typeof(string)));
        CollectionAssert.AreEqual((string[])["start Rates", "end Rates", "start Cache`1 String", "end Cache`1 String"], watcher.Log);
        CollectionAssert.AreEqual((string[])["Load"], watched.Asked.Select(m => m.Name).ToArray());
    }
}
