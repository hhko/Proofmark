using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Proofmark.Tests;

/// <summary>
/// property를 다시 돌릴 때, 그래도 되는 것은 테스트 프레임워크를 거치지 않고 메서드를 바로 부른다. 새 인스턴스로 부르고, 끝날 때까지 기다리고, 던져도 부른 쪽은 이어 간다. 앱을 새로 불러온 곳에서 부르면 정적 상태가 모두 새것이다.
/// 계획(<see cref="StubPlan"/>)은 테스트 어셈블리의 메서드를 토큰으로 가리킨다. 다른 빌드에서 그 토큰은 다른 메서드이므로, 아이디까지 맞을 때만 부른다. 사용자의 테스트 어셈블리는 생성기까지 붙여 컴파일하고, 테스트는 엔진과 함께
/// 쓰는 자리(AppContext의 자료)에 한 일을 적는다. 새로 불러온 앱의 정적 필드는 밖에서 보이지 않는다.
/// </summary>
[TestClass]
public sealed class DirectCallsTests
{
    const string Shop = """
        namespace Shop;

        public static class Cart
        {
            static int numbers;

            public static int Next() => ++numbers;
        }
        """;

    const string Tests = """
        namespace Shop.Tests;

        using System.Threading;

        static class Log
        {
            public static void Write(string line) => AppContext.SetData("Shop.Log", $"{AppContext.GetData("Shop.Log")}{line};");
        }

        public sealed class CartTests
        {
            static int calls;
            readonly int number = ++calls;
            int used;

            [Proposition]
            public void Instance()
            {
                Prop.Check(static d => d.Draw(Gen.Int(0, 9)));
                Log.Write($"instance {number} {++used} cart {Cart.Next()}");
            }

            [Proposition]
            public static void Static()
            {
                Prop.Check(static d => d.Draw(Gen.Int(0, 9)));
                Log.Write($"static {++calls} cart {Cart.Next()}");
            }

            [Proposition]
            public async Task Later()
            {
                await Prop.CheckAsync(static async (d, _) =>
                {
                    d.Draw(Gen.Int(0, 9));
                    await Task.Yield();
                });
                await Task.Delay(50);
                Log.Write("later");
            }

            [Proposition]
            public async ValueTask LaterStill()
            {
                await Prop.CheckAsync(static (d, _) =>
                {
                    d.Draw(Gen.Int(0, 9));
                    return Task.CompletedTask;
                });
                await Task.Delay(50);
                Log.Write("later still");
            }

            [Proposition]
            public void Fails()
            {
                Log.Write("fails");
                Prop.Check(static d => throw new InvalidOperationException($"wrong {d.Draw(Gen.Int(0, 9))}"));
            }

            [Proposition]
            public async Task FailsLater()
            {
                await Task.Yield();
                Log.Write("fails later");
                await Prop.CheckAsync(static (d, _) => throw new InvalidOperationException($"wrong {d.Draw(Gen.Int(0, 9))}"));
            }

            [Proposition(Id = "the cart has a name")]
            public void Named()
            {
                Prop.Check(static d => d.Draw(Gen.Int(0, 9)));
                Log.Write("named");
            }

            [Proposition]
            public void Needs_the_framework()
            {
                Prop.Check(static d => d.Draw(Gen.Int(0, 9)));
                Log.Write("needs the framework");
            }

            [Proposition]
            public void Left_out()
            {
                Prop.Check(static d => d.Draw(Gen.Int(0, 9)));
                Log.Write("left out");
            }

            [Proposition]
            public void Moved()
            {
                Prop.Check(static d => d.Draw(Gen.Int(0, 9)));
                Log.Write("moved");
            }

            public void Not_a_property() => Log.Write("not a property");
        }

        public sealed class BrokenTests
        {
            public BrokenTests() => throw new InvalidOperationException("no cart");

            [Proposition]
            public void Never() => Prop.Check(static d => d.Draw(Gen.Int(0, 9)));
        }
        """;

    const string Program = """
        namespace Proofmark.Tests;

        using System.Collections.Generic;
        using System.Linq;
        using System.Reflection;

        static class Program
        {
            const string Cart = "Shop.Tests.CartTests.";

            static readonly Assembly App = Assembly.Load("Shop.Tests");

            static void Main()
            {
                var calls = DirectCalls.In(App).ToDictionary(static one => one.Id, static one => one.Call);
                Told.Say("ids", string.Join(' ', calls.Keys.Order(StringComparer.Ordinal)));
                Told.Say("called by looking", Log());
                foreach (var name in (string[])["Instance", "Static", "Later", "Fails", "FailsLater"])
                    Told.Try(name, () =>
                    {
                        calls[Cart + name]();
                        return Log();
                    });
                Told.Try("Instance again", () =>
                {
                    calls[Cart + "Instance"]();
                    return Log();
                });
                Told.Try("Named", () =>
                {
                    calls["the cart has a name"]();
                    return Log();
                });
                Told.Try("Never", () =>
                {
                    calls["Shop.Tests.BrokenTests.Never"]();
                    return Log() + "went on";
                });

                foreach (var name in (string[])["Instance", "Static", "Later"])
                    Told.Try(name + " in new worlds", () => World(Cart + name) + World(Cart + name));
                Told.Try("Instance after the worlds", () =>
                {
                    calls[Cart + "Instance"]();
                    return Log();
                });
                Told.Try("one that needs the framework, in a new world", static () => World(Cart + "Needs_the_framework"));
                Told.Try("an unknown one, in a new world", static () => World(Cart + "Unknown"));

                var here = App.ManifestModule;
                int Token(string method) => here.GetType(Cart[..^1])!.GetMethod(method)!.MetadataToken;
                foreach (var (name, id, token) in ((string, string?, int)[])[
                    ("as planned", Cart + "Instance", Token("Instance")), ("as planned, by its own ID", "the cart has a name", Token("Named")), ("another property", Cart + "Instance", Token("Static")), ("not a property", Cart + "Not_a_property", Token("Not_a_property")),
                    ("a named one by its method", Cart + "Named", Token("Named")), ("no ID", null, Token("Instance")), ("a row that is not there", Cart + "Instance", 0x0600FFFF), ("no row", Cart + "Instance", 0x06000000), ("a type", Cart + "Instance", 0x02000002),
                    ("nothing", Cart + "Instance", 0), ("a method of another assembly", Cart + "Instance", 0x0A000001)])
                    Told.Try("method: " + name, () => DirectCalls.MethodOf(here, new(id, "Shop.Tests", token, PropertyReach.Direct, new Dictionary<string, IReadOnlyList<int>>(), []))?.Name);

                // 기다리지 않으면 뒤의 것에 섞이므로 맨 끝에 부른다.
                Told.Try("LaterStill", () =>
                {
                    calls[Cart + "LaterStill"]();
                    return Log();
                });
            }

            static string World(string id)
            {
                using (DirectCalls.InWorld(App, id, out var call))
                {
                    if (call is null) return "no call";
                    call();
                    return Log();
                }
            }

            static string Log()
            {
                var all = (string?)AppContext.GetData("Shop.Log") ?? "";
                AppContext.SetData("Shop.Log", null);
                return all;
            }
        }
        """;

    static readonly Dictionary<string, IReadOnlyList<int>> NoCalls = [];

    static readonly Lazy<ChildProgram> Run = new(static () =>
    {
        var shop = ChildProgram.Library("Shop", Shop);
        var tests = ChildProgram.Tests("Shop.Tests", Tests, shop);
        var tokens = TokensOf(tests);
        const string cart = "Shop.Tests.CartTests.";
        const PropertyReach direct = PropertyReach.Closed | PropertyReach.Direct;
        List<PlannedProperty> planned =
        [
            .. ((string[])["Instance", "Static", "Later", "LaterStill", "Fails", "FailsLater", "Left_out"]).Select(name => Property(cart + name, tokens["CartTests." + name], direct)),
            Property("the cart has a name", tokens["CartTests.Named"], direct), Property("Shop.Tests.BrokenTests.Never", tokens["BrokenTests.Never"], direct),
            Property(cart + "Needs_the_framework", tokens["CartTests.Needs_the_framework"], PropertyReach.Varies), Property(null, tokens["CartTests.Instance"], direct),
            // 다른 빌드의 계획이다: 여기서 그 토큰은 다른 property다.
            Property(cart + "Moved", tokens["CartTests.Instance"], direct), new(cart + "Elsewhere", "Other.Tests", tokens["CartTests.Instance"], direct, NoCalls, []),
        ];
        ChildProgram child = new("Proofmark.Tests", ("Shop", shop), ("Shop.Tests", tests), ("Proofmark.Tests", ChildProgram.Compile("Proofmark.Tests", Program)));
        var variables = child.Planned(new StubPlan(false, null, [cart + "Left_out"], new Dictionary<string, PlannedProduct> { ["Shop"] = new(3, [], []) }, planned));
        // 이 이름이 있으면 생성된 모듈 초기화가 이 프로세스 전체를 틀린 코드에서 돌릴 준비를 한다. 여기서는 부르는 것만 본다.
        variables.Remove(ResultFormat.StubVariable);
        return child.Run(variables);
    });

    static PlannedProperty Property(string? id, int token, PropertyReach reach) => new(id, "Shop.Tests", token, reach, NoCalls, []);

    /// <summary>메서드마다의 토큰. 계획을 만드는 CLI처럼 메타데이터에서 읽는다.</summary>
    static Dictionary<string, int> TokensOf(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image));
        var reader = pe.GetMetadataReader();
        return reader.TypeDefinitions.Select(reader.GetTypeDefinition).Where(type => reader.GetString(type.Name).EndsWith("Tests", StringComparison.Ordinal))
            .SelectMany(type => type.GetMethods().Select(one => (Name: $"{reader.GetString(type.Name)}.{reader.GetString(reader.GetMethodDefinition(one).Name)}", Token: MetadataTokens.GetToken(one)))).ToDictionary(static one => one.Name, static one => one.Token);
    }

    [ClassCleanup]
    public static void Delete() => ChildProgram.DeleteAll([Run]);

    /// <summary>바로 불러도 되고, 이 빌드에 있고, 돌리지 말라고 하지 않은 것만 부른다. 고르는 것만으로는 아무것도 부르지 않는다.</summary>
    [TestMethod]
    public void Only_properties_the_plan_can_find_are_called()
    {
        Assert.AreEqual("Shop.Tests.BrokenTests.Never Shop.Tests.CartTests.Fails Shop.Tests.CartTests.FailsLater Shop.Tests.CartTests.Instance Shop.Tests.CartTests.Later Shop.Tests.CartTests.LaterStill Shop.Tests.CartTests.Static the cart has a name", Run.Value["ids"]);
        Assert.AreEqual("", Run.Value["called by looking"]);
    }

    /// <summary>인스턴스 메서드는 부를 때마다 새 인스턴스로 부른다. 정적 상태는 앱의 것 그대로다.</summary>
    [TestMethod]
    [DataRow("Instance", "instance 1 1 cart 1;")]
    [DataRow("Static", "static 2 cart 2;")]
    [DataRow("Later", "later;", DisplayName = "A method that returns a Task is waited for")]
    [DataRow("Fails", "fails;", DisplayName = "A failure stays inside")]
    [DataRow("FailsLater", "fails later;", DisplayName = "A failure of a Task stays inside")]
    [DataRow("Named", "named;")]
    [DataRow("Never", "went on", DisplayName = "A class that cannot be made stays inside")]
    public void Method_is_called_to_its_end(string name, string log) => Assert.AreEqual(log, Run.Value[name]);

    /// <summary>MSTest, NUnit, xUnit v3, TUnit은 ValueTask를 돌려주는 테스트도 끝까지 기다린다.</summary>
    [TestMethod]
    public void Method_that_returns_a_value_task_is_waited_for() => Assert.AreEqual("later still;", Run.Value["LaterStill"]);

    [TestMethod]
    public void Each_call_makes_a_new_instance() => StringAssert.EndsWith(Run.Value["Instance again"], " 1 cart 3;", StringComparison.Ordinal);

    /// <summary>새로 불러온 앱마다 제품과 테스트의 정적 필드가 처음부터다. 앱이 있던 곳의 것은 그대로다.</summary>
    [TestMethod]
    [DataRow("Instance in new worlds", "instance 1 1 cart 1;instance 1 1 cart 1;")]
    [DataRow("Static in new worlds", "static 1 cart 1;static 1 cart 1;")]
    [DataRow("Later in new worlds", "later;later;")]
    [DataRow("one that needs the framework, in a new world", "no call")]
    [DataRow("an unknown one, in a new world", "no call")]
    public void New_world_starts_afresh(string name, string log) => Assert.AreEqual(log, Run.Value[name]);

    [TestMethod]
    public void World_of_the_app_keeps_its_state() => StringAssert.EndsWith(Run.Value["Instance after the worlds"], " 1 cart 4;", StringComparison.Ordinal);

    /// <summary>토큰이 가리킨 것이 그 ID의 property가 아니면 부르지 않는다. 계획을 만든 빌드가 아니다.</summary>
    [TestMethod]
    [DataRow("as planned", "Instance")]
    [DataRow("as planned, by its own ID", "Named")]
    [DataRow("another property", "null")]
    [DataRow("not a property", "null")]
    [DataRow("a named one by its method", "null")]
    [DataRow("no ID", "null")]
    [DataRow("a row that is not there", "null")]
    [DataRow("no row", "null")]
    [DataRow("a type", "null")]
    [DataRow("nothing", "null")]
    [DataRow("a method of another assembly", "null")]
    public void Method_of_another_build_is_not_found(string name, string method) => Assert.AreEqual(method, Run.Value["method: " + name]);
}
