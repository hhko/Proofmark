using System.Reflection;

namespace Proofmark.Tests;

/// <summary>
/// 소스 생성기가 [Proposition] 메서드마다 property ID를 만들고(`ADR draft-product-identifiers`), 그 안의 Prop.Check 호출을
/// 인터셉터로 가로채 컴파일할 때 정한 ID를 엔진에 넘긴다(Q351). ID는 네임스페이스를 포함한 형식 이름과 메서드 이름이고,
/// 매개변수가 있으면 리플렉션 표기의 형식 이름을 더한다(Q354). 이름이 바뀌면 바뀌고, 본문, 위치, 파일 경로가 바뀌어도 그대로다.
/// 테스트는 샘플을 실제로 컴파일하고 불러와 property를 돌린 뒤, 실패 예외의 PropertyId로 ID를 읽는다.
/// </summary>
[TestClass]
public sealed class GeneratorTests
{
    const string Always = """d => throw new InvalidOperationException("always")""";

    const string Basic = $$"""
        namespace Shop.Tests;

        public class OrderProperties
        {
            [Proposition]
            public void P() => Prop.Check({{Always}});
        }
        """;

    const string BasicId = "Shop.Tests.OrderProperties.P";

    /// <summary>샘플을 컴파일해 돌리고, 공개 진입점 호출이 모두 가로채졌는지 확인한 뒤 ID를 돌려준다.</summary>
    static string IdOf(string source, string member = "P", string path = Sample.DefaultPath) => IdOf(Sample.Compile(source, path), member);

    static string IdOf(SampleBuild build, string member = "P")
    {
        using var sample = build.Load();
        var passed = build.AssertIntercepted();
        var id = sample.FailingId(member);
        Assert.Contains(id, passed, "The run-time ID is not one the interceptors pass.");
        return id;
    }

    static string WithParameters(string parameters, string init = "") => $$"""
        namespace Shop.Tests;

        public class Outer
        {
            public class Inner { }

            public class Box<T> { }
        }

        public class OrderProperties
        {
            [Proposition]
            public void P({{parameters}}) { {{init}} Prop.Check({{Always}}); }
        }
        """;

    static string GenericWith(string typeParameters, string parameters) => $$"""
        namespace Shop.Tests;

        public class Outer
        {
            public class Box<T> { }
        }

        public class OrderProperties
        {
            [Proposition]
            public void P{{typeParameters}}({{parameters}}) => Prop.Check({{Always}});
        }
        """;

    static string PropertiesIn(string ns, string blankLines = "") => $$"""
        namespace {{ns}};
        {{blankLines}}
        public class Properties
        {
            [Proposition]
            public void Total() => Prop.Check({{Always}});
        }
        """;

    // ---- ID 문법 ----

    [TestMethod]
    public void ID_is_the_full_type_name_and_the_method_name()
    {
        Assert.AreEqual(BasicId, IdOf(Basic));
    }

    [TestMethod]
    public void Nested_types_are_joined_with_a_plus()
    {
        const string source = $$"""
            namespace Shop.Tests;

            public class Outer
            {
                public class Inner
                {
                    [Proposition]
                    public void P() => Prop.Check({{Always}});
                }
            }
            """;

        Assert.AreEqual("Shop.Tests.Outer+Inner.P", IdOf(source));
    }

    [TestMethod]
    public void Global_namespace_adds_no_prefix()
    {
        Assert.AreEqual("OrderProperties.P", IdOf(Basic.Replace("namespace Shop.Tests;\n", "")));
    }

    public static IEnumerable<object[]> GenericMethodParameters() =>
    [
        ["<T>", "", "P`1"],
        ["<T>", "T x", "P`1(!!0)"],
        ["<T>", "T x, System.Collections.Generic.List<T> y", "P`1(!!0,System.Collections.Generic.List`1[!!0])"],
        ["<T, U>", "U x, T y", "P`2(!!1,!!0)"],
        ["<T>", "ref T x", "P`1(!!0&)"],
        ["<T>", "T[] xs", "P`1(!!0[])"],
        ["<T>", "T? x", "P`1(!!0)"],
        ["<T>", "Outer.Box<T> x", "P`1(Shop.Tests.Outer+Box`1[!!0])"],
        ["<T>", "System.Collections.Generic.Dictionary<string, T[]> map", "P`1(System.Collections.Generic.Dictionary`2[System.String,!!0[]])"],
    ];

    /// <summary>
    /// 제네릭 메서드는 형식과 같은 표기로 인자 수를 붙이고(백틱 하나), 매개변수 안의 메서드 형식 매개변수는 이름이 아니라
    /// IL처럼 위치로 쓴다(Q362). 형식 매개변수의 이름을 바꿔도 ID는 그대로다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(GenericMethodParameters))]
    public void Generic_methods_use_arity_and_positional_type_parameters(string typeParameters, string parameters, string expected)
    {
        Assert.AreEqual($"Shop.Tests.OrderProperties.{expected}", IdOf(GenericWith(typeParameters, parameters)));
    }

    [TestMethod]
    public void Parameters_join_the_ID_only_when_there_are_any()
    {
        Assert.AreEqual("Shop.Tests.OrderProperties.P(System.Int32,System.String)", IdOf(WithParameters("int count, string name")));
        Assert.AreEqual(BasicId, IdOf(WithParameters("")));
    }

    public static IEnumerable<object[]> ParameterTypes() =>
    [
        ["int count, string name", "", "System.Int32,System.String"],
        ["ref int x", "", "System.Int32&"],
        ["out int x", "x = 0;", "System.Int32&"],
        ["in int x", "", "System.Int32&"],
        ["ref readonly int x", "", "System.Int32&"],
        ["int[] xs", "", "System.Int32[]"],
        ["params int[] xs", "", "System.Int32[]"],
        ["int[,] grid", "", "System.Int32[,]"],
        ["int[][] jagged", "", "System.Int32[][]"],
        ["System.Collections.Generic.List<int> xs", "", "System.Collections.Generic.List`1[System.Int32]"],
        ["ref System.Collections.Generic.List<int> xs", "", "System.Collections.Generic.List`1[System.Int32]&"],
        ["System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<int>> map", "", "System.Collections.Generic.Dictionary`2[System.String,System.Collections.Generic.List`1[System.Int32]]"],
        ["int? x", "", "System.Nullable`1[System.Int32]"],
        ["Outer.Inner x", "", "Shop.Tests.Outer+Inner"],
        ["Outer.Box<Outer.Inner> x", "", "Shop.Tests.Outer+Box`1[Shop.Tests.Outer+Inner]"],
        ["(int Count, string Name) pair", "", "System.ValueTuple`2[System.Int32,System.String]"],
        ["(int, int, int, int, int, int, int, int) wide", "", "System.ValueTuple`8[System.Int32,System.Int32,System.Int32,System.Int32,System.Int32,System.Int32,System.Int32,System.ValueTuple`1[System.Int32]]"],
        ["string? name", "", "System.String"],
        ["dynamic x", "", "System.Object"],
        ["nint x", "", "System.IntPtr"],
        ["int x, int y = 3", "", "System.Int32,System.Int32"],
    ];

    /// <summary>
    /// 매개변수 형식은 리플렉션의 Type.ToString 표기를 쓴다(Q354). 표가 틀리지 않도록, 불러온 메서드의 리플렉션 표기와도 대조한다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ParameterTypes))]
    public void Parameter_types_use_reflection_names(string parameters, string init, string expected)
    {
        var build = Sample.Compile(WithParameters(parameters, init));
        using var sample = build.Load();
        var reflected = string.Join(",", sample.Proposition().GetParameters().Select(p => p.ParameterType.ToString()));
        Assert.AreEqual(expected, reflected, "The table disagrees with reflection.");

        var passed = build.AssertIntercepted();
        Assert.AreEqual($"{BasicId}({expected})", sample.FailingId());
        Assert.Contains($"{BasicId}({expected})", passed);
    }

    public static IEnumerable<object[]> Containers() =>
    [
        ["struct", $$"""namespace Shop.Tests;{{"\n"}}public struct OrderProperties { [Proposition] public void P() => Prop.Check({{Always}}); }""", BasicId],
        ["record", $$"""namespace Shop.Tests;{{"\n"}}public sealed record OrderProperties { [Proposition] public void P() => Prop.Check({{Always}}); }""", BasicId],
        ["record struct", $$"""namespace Shop.Tests;{{"\n"}}public record struct OrderProperties { [Proposition] public void P() => Prop.Check({{Always}}); }""", BasicId],
        ["static class", $$"""namespace Shop.Tests;{{"\n"}}public static class OrderProperties { [Proposition] public static void P() => Prop.Check({{Always}}); }""", BasicId],
        ["internal class", $$"""namespace Shop.Tests;{{"\n"}}internal sealed class OrderProperties { [Proposition] internal void P() => Prop.Check({{Always}}); }""", BasicId],
        ["private nested class", $$"""namespace Shop.Tests;{{"\n"}}public class Outer { private sealed class OrderProperties { [Proposition] private void P() => Prop.Check({{Always}}); } }""", "Shop.Tests.Outer+OrderProperties.P"],
        ["class derived from a class without properties", $$"""namespace Shop.Tests;{{"\n"}}public class Base { }{{"\n"}}public sealed class OrderProperties : Base { [Proposition] public void P() => Prop.Check({{Always}}); }""", BasicId],
        ["class derived from a generic library class", $$"""namespace Shop.Tests;{{"\n"}}public sealed class OrderProperties : System.Collections.Generic.List<int> { [Proposition] public void P() => Prop.Check({{Always}}); }""", BasicId],
        ["implicit interface implementation", $$"""namespace Shop.Tests;{{"\n"}}public interface IProperties { void P(); }{{"\n"}}public sealed class OrderProperties : IProperties { [Proposition] public void P() => Prop.Check({{Always}}); }""", BasicId],
        // 파일 전용 형식의 메타데이터 이름에는 파일 정보가 섞인다. ID는 소스의 이름을 써서 파일 이름에 기대지 않는다(초안 밖 가정).
        ["file-local class", $$"""namespace Shop.Tests;{{"\n"}}file sealed class OrderProperties { [Proposition] public void P() => Prop.Check({{Always}}); }""", BasicId],
    ];

    [TestMethod]
    [DynamicData(nameof(Containers))]
    public void Properties_in_any_concrete_type_get_an_ID(string container, string source, string expected)
    {
        Assert.AreEqual(expected, IdOf(source), container);
    }

    // ---- 명시적 ID ----

    [TestMethod]
    public void Explicit_ID_replaces_the_generated_one()
    {
        Assert.AreEqual("orders.total", IdOf(Basic.Replace("[Proposition]", """[Proposition(Id = "orders.total")]""")));
    }

    public static IEnumerable<object[]> ConstantIds() =>
    [
        ["""Prefix + "total" """, "orders.total"],
        ["Names.Total", "orders.total"],
        ["""$"{Prefix}total" """, "orders.total"],
        ["""Prefix + nameof(OrderProperties)""", "orders.OrderProperties"],
    ];

    [TestMethod]
    [DynamicData(nameof(ConstantIds))]
    public void Explicit_ID_may_be_a_constant_expression(string expression, string expected)
    {
        var source = $$"""
            namespace Shop.Tests;

            public static class Names
            {
                public const string Total = "orders.total";
            }

            public class OrderProperties
            {
                const string Prefix = "orders.";

                [Proposition(Id = {{expression}})]
                public void P() => Prop.Check({{Always}});
            }
            """;

        Assert.AreEqual(expected, IdOf(source));
    }

    /// <summary>Id를 null로 쓰면 쓰지 않은 것과 같다(초안 밖 가정).</summary>
    [TestMethod]
    public void Explicit_null_ID_keeps_the_generated_one()
    {
        Assert.AreEqual(BasicId, IdOf(Basic.Replace("[Proposition]", "[Proposition(Id = null)]")));
    }

    [TestMethod]
    public void Explicit_ID_survives_a_rename()
    {
        var fixedId = Basic.Replace("[Proposition]", """[Proposition(Id = "orders.total")]""");

        Assert.AreEqual(IdOf(fixedId), IdOf(fixedId.Replace("void P()", "void Q()").Replace("class OrderProperties", "class CartProperties"), "Q"));
    }

    // ---- ID가 그대로인 변경, 바뀌는 변경 ----

    const string LineDirective = $$"""
        namespace Shop.Tests;

        public class OrderProperties
        {
        #line 500 "Elsewhere.cs"
            [Proposition]
            public void P() => Prop.Check({{Always}});
        #line default
        }
        """;

    public static IEnumerable<object[]> ChangesThatKeepTheId() =>
    [
        ["body edited", Basic, Basic.Replace(Always, """d => { d.Draw(Gen.Int(0, 9)); throw new InvalidOperationException("always"); }"""), Sample.DefaultPath],
        ["lines added above", Basic, "\n\n// moved down\n\n" + Basic, Sample.DefaultPath],
        ["file renamed and moved", Basic, Basic, "/elsewhere/Renamed.cs"],
        ["built from a Windows path", Basic, Basic, @"C:\repo\tests\Props.cs"],
        ["another method placed before it", Basic, Basic.Replace("    [Proposition]", "    public void Before() { }\n\n    [Proposition]"), Sample.DefaultPath],
        ["overload added", Basic, Basic.Replace("public void P() =>", $"public void P(int x) => Prop.Check({Always});\n\n    [Proposition]\n    public void P() =>"), Sample.DefaultPath],
        ["another attribute added", Basic, Basic.Replace("[Proposition]", "[System.ComponentModel.Description(\"total\")]\n    [Proposition]"), Sample.DefaultPath],
        ["attribute target written out", Basic, Basic.Replace("[Proposition]", "[method: Proposition()]"), Sample.DefaultPath],
        ["made async", Basic, Basic.Replace($"public void P() => Prop.Check({Always});", """public async Task P() => await Prop.CheckAsync((d, _) => throw new InvalidOperationException("always"));"""), Sample.DefaultPath],
        ["made static", Basic, Basic.Replace("public void P()", "public static void P()"), Sample.DefaultPath],
        ["block-scoped namespace", Basic, Basic.Replace("namespace Shop.Tests;\n", "namespace Shop.Tests\n{\n") + "\n}", Sample.DefaultPath],
        ["nested namespace blocks", Basic, Basic.Replace("namespace Shop.Tests;\n", "namespace Shop\n{\nnamespace Tests\n{\n") + "\n}\n}", Sample.DefaultPath],
        ["#line directive maps the lines elsewhere", Basic, LineDirective, Sample.DefaultPath],
        ["nullable annotation added", WithParameters("string name"), WithParameters("string? name"), Sample.DefaultPath],
        ["tuple element names changed", WithParameters("(int Count, string Name) pair"), WithParameters("(int, string) pair"), Sample.DefaultPath],
        ["dynamic instead of object", WithParameters("object x"), WithParameters("dynamic x"), Sample.DefaultPath],
        ["parameter renamed", WithParameters("int count"), WithParameters("int total"), Sample.DefaultPath],
        ["default value added", WithParameters("int count"), WithParameters("int count = 3"), Sample.DefaultPath],
        ["params added", WithParameters("int[] xs"), WithParameters("params int[] xs"), Sample.DefaultPath],
        ["type parameter renamed", GenericWith("<T>", "T x, System.Collections.Generic.List<T> y"), GenericWith("<TItem>", "TItem x, System.Collections.Generic.List<TItem> y"), Sample.DefaultPath],
    ];

    [TestMethod]
    [DynamicData(nameof(ChangesThatKeepTheId))]
    public void ID_stays_when(string change, string before, string after, string path)
    {
        Assert.AreEqual(IdOf(before), IdOf(after, path: path), change);
    }

    public static IEnumerable<object[]> ChangesThatChangeTheId() =>
    [
        ["method renamed", Basic, Basic.Replace("void P()", "void Q()"), "Q"],
        ["class renamed", Basic, Basic.Replace("class OrderProperties", "class CartProperties"), "P"],
        ["namespace changed", Basic, Basic.Replace("namespace Shop.Tests;", "namespace Store.Tests;"), "P"],
        ["moved to the global namespace", Basic, Basic.Replace("namespace Shop.Tests;\n", ""), "P"],
        ["moved into a nested class", Basic, Basic.Replace($"    [Proposition]\n    public void P() => Prop.Check({Always});", $"    public class Inner\n    {{\n        [Proposition]\n        public void P() => Prop.Check({Always});\n    }}"), "P"],
        ["parameters added", Basic, Basic.Replace("void P()", "void P(int x)"), "P"],
        ["made generic", Basic, Basic.Replace("void P()", "void P<T>()"), "P"],
        ["parameter type changed", WithParameters("int x"), WithParameters("long x"), "P"],
        ["ref added", WithParameters("int x"), WithParameters("ref int x"), "P"],
        ["array rank changed", WithParameters("int[] xs"), WithParameters("int[,] xs"), "P"],
        ["type parameters swapped in the parameters", GenericWith("<T, U>", "T x, U y"), GenericWith("<T, U>", "U x, T y"), "P"],
        ["type parameter added", GenericWith("<T>", "T x"), GenericWith("<T, U>", "T x"), "P"],
        ["generic argument changed", WithParameters("System.Collections.Generic.List<int> xs"), WithParameters("System.Collections.Generic.List<long> xs"), "P"],
    ];

    [TestMethod]
    [DynamicData(nameof(ChangesThatChangeTheId))]
    public void ID_changes_when(string change, string before, string after, string member)
    {
        Assert.AreNotEqual(IdOf(before), IdOf(after, member), change);
    }

    // ---- 특성과 호출을 알아보는 방법 ----

    public static IEnumerable<object[]> AttributeForms() =>
    [
        ["namespace written out", "", "[Proofmark.Proposition]"],
        ["full attribute name", "", "[Proofmark.PropositionAttribute]"],
        ["global alias", "", "[global::Proofmark.Proposition]"],
        ["type alias", "using Pm = Proofmark.PropositionAttribute;", "[Pm]"],
        ["namespace alias", "using PM = Proofmark;", "[PM.Proposition]"],
        ["in a list with another attribute", "", "[System.ComponentModel.Description(\"total\"), Proposition]"],
    ];

    [TestMethod]
    [DynamicData(nameof(AttributeForms))]
    public void Attribute_is_recognized_in_any_spelling(string form, string usings, string attribute)
    {
        Assert.AreEqual(BasicId, IdOf(usings + "\n" + Basic.Replace("[Proposition]", attribute)), form);
    }

    /// <summary>다른 네임스페이스의 같은 이름 특성은 Proofmark의 것이 아니다. ID도, 진단도 없다.</summary>
    [TestMethod]
    public void Attribute_of_the_same_name_in_another_namespace_is_ignored()
    {
        const string source = """
            namespace Shop.Testing
            {
                [AttributeUsage(AttributeTargets.Method)]
                public sealed class PropositionAttribute : Attribute { }
            }

            namespace Shop.Ignored
            {
                using Shop.Testing;

                public class Properties
                {
                    [Proposition]
                    public void NotAProperty() { }
                }
            }
            """;

        var build = Sample.Compile(source);
        Assert.IsEmpty(build.ProofmarkDiagnostics, string.Join("\n", build.ProofmarkDiagnostics));
        using var sample = build.Load();
        sample.Initialize();

        Assert.DoesNotContain("Shop.Ignored.Properties.NotAProperty", PropertyRegistry.Ids);
    }

    static string Calling(string method, string usings = "") => $$"""
        {{usings}}
        namespace Shop.Tests;

        public class OrderProperties
        {
            [Proposition]
            {{method}}
        }
        """;

    public static IEnumerable<object[]> CallForms() =>
    [
        ["using static", Calling($"public void P() => Check({Always});", "using static Proofmark.Prop;")],
        ["fully qualified", Calling($"public void P() => global::Proofmark.Prop.Check({Always});")],
        ["type alias", Calling($"public void P() => Checks.Check({Always});", "using Checks = Proofmark.Prop;")],
        ["named arguments in another order", Calling($"public void P() => Prop.Check(options: new PropertyOptions {{ Examples = 5 }}, body: {Always});")],
        ["explicit seed", Calling($"public void P() => Prop.Check({Always}, new PropertyOptions {{ Seed = 7 }});")],
        ["method group as the body", Calling("public void P() => Prop.Check(Body);\n\n    static void Body(Drawer d) => throw new InvalidOperationException(\"always\");")],
        ["setup statements before the call", Calling($"public void P() {{ var options = new PropertyOptions {{ Examples = 5 }}; var label = nameof(P); Prop.Check({Always}, options); }}")],
        ["using declaration before the call", Calling($"public void P() {{ using var stream = new System.IO.MemoryStream(); Prop.Check({Always}); }}")],
        ["task returned from the expression body", Calling("""public Task P() => Prop.CheckAsync((d, _) => throw new InvalidOperationException("always"));""")],
        ["task returned from a block", Calling("""public Task P() { var options = new PropertyOptions(); return Prop.CheckAsync((d, _) => throw new InvalidOperationException("always"), options); }""")],
        ["awaited with a cancellation token", Calling("""public async Task P() { using var cancel = new System.Threading.CancellationTokenSource(); await Prop.CheckAsync((d, _) => throw new InvalidOperationException("always"), cancellationToken: cancel.Token); }""")],
        ["statements after the call", Calling($"public void P() {{ Prop.Check({Always}); var checkedOnce = true; _ = checkedOnce; }}")],
        ["inside try/finally", Calling($"public void P() {{ try {{ Prop.Check({Always}); }} finally {{ _ = new object(); }} }}")],
        ["inside a using block", Calling($"public void P() {{ using (var stream = new System.IO.MemoryStream()) {{ Prop.Check({Always}); }} }}")],
        ["inside a plain block", Calling($"public void P() {{ {{ Prop.Check({Always}); }} }}")],
        ["CheckAsync waited synchronously", Calling("""public void P() => Prop.CheckAsync((d, _) => throw new InvalidOperationException("always")).GetAwaiter().GetResult();""")],
        ["awaited with ConfigureAwait", Calling("""public async Task P() => await Prop.CheckAsync((d, _) => throw new InvalidOperationException("always")).ConfigureAwait(false);""")],
    ];

    /// <summary>
    /// 호출이 한 번 돌고 실패가 그대로 전해지는 자리에 있으면(Q365, Q366), 어떻게 쓰든 가로채져 그 메서드의 ID를 받는다.
    /// 앞뒤의 문장, catch 없는 try/finally, using·lock·맨 블록은 괜찮다. 반복, 조건, 람다, 로컬 함수, catch가 있는 try 안의 호출은
    /// 빌드 오류다(GeneratorDiagnosticTests).
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(CallForms))]
    public void Call_in_any_form_gets_the_ID(string form, string source)
    {
        Assert.AreEqual(BasicId, IdOf(source), form);
    }

    public static IEnumerable<object[]> PartialMethods() =>
    [
        ["attribute on the declaration", "[Proposition]\n    public partial void P();", $"public partial void P() => Prop.Check({Always});"],
        ["attribute on the implementation", "public partial void P();", $"[Proposition]\n    public partial void P() => Prop.Check({Always});"],
    ];

    /// <summary>부분 메서드는 선언과 구현이 한 메서드다. 특성이 어느 쪽에 있든 ID는 하나이고, 구현의 호출이 그 ID를 받는다.</summary>
    [TestMethod]
    [DynamicData(nameof(PartialMethods))]
    public void Partial_method_is_one_property(string form, string declaration, string implementation)
    {
        var build = Sample.Compile(
        [
            ("/repo/tests/Props.cs", $"namespace Shop.Tests;\n\npublic partial class OrderProperties\n{{\n    {declaration}\n}}\n"),
            ("/repo/tests/Props.Impl.cs", $"namespace Shop.Tests;\n\npublic partial class OrderProperties\n{{\n    {implementation}\n}}\n"),
        ]);

        Assert.IsEmpty(build.ProofmarkDiagnostics, string.Join("\n", build.ProofmarkDiagnostics));
        Assert.AreEqual(BasicId, IdOf(build), form);
    }

    // ---- 실행할 때 파일과 줄로 찾지 않는다 ----

    /// <summary>
    /// 폴더만 다르고 이름이 같은 파일의 같은 줄에 같은 이름의 메서드가 있어도 빌드되고, 각자 자기 ID를 받는다.
    /// ID는 컴파일할 때 호출 위치에 묶이므로 파일 이름과 줄로 가를 필요가 없다(옛 PMG001은 사라진다).
    /// </summary>
    [TestMethod]
    public void Same_file_name_member_and_lines_in_two_folders_build_and_keep_their_IDs()
    {
        var build = Sample.Compile([("/repo/tests/Orders/Properties.cs", PropertiesIn("Shop.Orders")), ("/repo/tests/Carts/Properties.cs", PropertiesIn("Shop.Carts"))]);

        Assert.IsEmpty(build.ProofmarkDiagnostics, string.Join("\n", build.ProofmarkDiagnostics));
        using var sample = build.Load();
        build.AssertIntercepted();
        Assert.AreEqual("Shop.Orders.Properties.Total", sample.FailingId("Total", "Shop.Orders.Properties"));
        Assert.AreEqual("Shop.Carts.Properties.Total", sample.FailingId("Total", "Shop.Carts.Properties"));
    }

    /// <summary>생성기가 보지 못하는 겹침: 테스트 어셈블리 둘이 같은 파일 이름, 메서드 이름, 줄을 쓴다. 실행에서도 서로를 고르지 않는다.</summary>
    [TestMethod]
    public void Two_assemblies_with_the_same_file_member_and_lines_each_keep_their_ID()
    {
        using var orders = Sample.Compile(PropertiesIn("Shop.Orders"), "/repo/orders/Properties.cs", "SampleOrders").Load();
        using var carts = Sample.Compile(PropertiesIn("Shop.Carts"), "/repo/carts/Properties.cs", "SampleCarts").Load();
        orders.Initialize();
        carts.Initialize();

        Assert.AreEqual("Shop.Orders.Properties.Total", orders.FailingId("Total"));
        Assert.AreEqual("Shop.Carts.Properties.Total", carts.FailingId("Total"));
    }

    [TestMethod]
    public void Same_assembly_loaded_twice_keeps_its_ID()
    {
        var build = Sample.Compile(Basic, assemblyName: "SampleTwice");
        using var first = build.Load();
        using var second = build.Load();
        first.Initialize();
        second.Initialize();

        Assert.AreEqual(BasicId, first.FailingId());
        Assert.AreEqual(BasicId, second.FailingId());
    }

    /// <summary>
    /// 가로채지 않은 공개 호출은 호출 정보가 [Proposition] 메서드의 파일, 이름, 줄과 맞아도 그 ID를 빌리지 않고 멈춘다.
    /// 리플렉션 호출은 가로챌 수 없는 호출의 예다. 호출 정보 매개변수가 남아 있으면 등록된 property의 값을 넣어 본다.
    /// </summary>
    [TestMethod]
    public void Public_entry_does_not_find_the_ID_by_file_member_and_line()
    {
        using var sample = Sample.Compile(Basic).Load();
        sample.Initialize();
        var line = Array.FindIndex((Sample.Usings + Basic).Split('\n'), l => l.Contains("Prop.Check", StringComparison.Ordinal)) + 1;
        var check = typeof(Prop).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == nameof(Prop.Check) && m.GetParameters()[0].ParameterType == typeof(Action<Drawer>));
        Action<Drawer> body = _ => throw new InvalidOperationException("ran");
        object?[] arguments =
        [
            .. check.GetParameters().Select(p =>
                p.ParameterType == typeof(Action<Drawer>) ? body
                : p.IsDefined(typeof(System.Runtime.CompilerServices.CallerFilePathAttribute)) ? Sample.DefaultPath
                : p.IsDefined(typeof(System.Runtime.CompilerServices.CallerMemberNameAttribute)) ? "P"
                : p.IsDefined(typeof(System.Runtime.CompilerServices.CallerLineNumberAttribute)) ? line
                : p.DefaultValue),
        ];

        var thrown = Assert.ThrowsExactly<TargetInvocationException>(() => check.Invoke(null, arguments)).InnerException
            ?? throw new AssertFailedException("The call threw no inner exception.");

        Assert.IsInstanceOfType<InvalidOperationException>(thrown, $"The call borrowed a registered ID: {thrown}");
        StringAssert.Contains(thrown.Message, "[Proposition]");
    }

    // ---- 전체 ID 목록 ----

    /// <summary>모듈이 불릴 때 모든 ID가 등록된다. property를 하나도 돌리지 않아도 stale 판정에 쓸 목록이 있다.</summary>
    [TestMethod]
    public void Every_ID_is_registered_when_the_module_loads()
    {
        const string source = $$"""
            namespace Registry.Sample;

            public class Properties
            {
                [Proposition]
                public void First() => Prop.Check({{Always}});

                [Proposition(Id = "registry.sample.second")]
                public static void Second() => Prop.Check({{Always}});

                [Proposition]
                public void Third(int count) => Prop.Check({{Always}});

                public void Helper() { }
            }
            """;

        using var sample = Sample.Compile(source, assemblyName: "SampleRegistry").Load();
        sample.Initialize();
        var ids = PropertyRegistry.Ids;

        Assert.Contains("Registry.Sample.Properties.First", ids);
        Assert.Contains("registry.sample.second", ids);
        Assert.Contains("Registry.Sample.Properties.Third(System.Int32)", ids);
        Assert.DoesNotContain("Registry.Sample.Properties.Second", ids);
        Assert.DoesNotContain("Registry.Sample.Properties.Helper", ids);
    }

    // ---- 생성된 코드의 이름 충돌 ----

    public static IEnumerable<object[]> NameCollisions() =>
    [
        ["a namespace ending in Proofmark", "namespace Shop.Proofmark\n{\n    public class Marker { }\n}\n"],
        ["a type named Proofmark", "namespace Shop\n{\n    public class Proofmark { }\n}\n"],
        ["a type named System next to the property", "namespace Shop.Tests\n{\n    public class System { }\n}\n"],
        ["a type named PropertyRegistry next to the property", "namespace Shop.Tests\n{\n    public class PropertyRegistry { }\n}\n"],
        ["a global type named PropertyRegistry", "public class PropertyRegistry { }\n"],
        ["a namespace named Generated", "namespace Shop.Tests.Generated\n{\n    public class Marker { }\n}\n"],
        ["its own InterceptsLocationAttribute", "namespace System.Runtime.CompilerServices\n{\n    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]\n    internal sealed class InterceptsLocationAttribute : Attribute\n    {\n        public InterceptsLocationAttribute(int version, string data) { }\n    }\n}\n"],
    ];

    /// <summary>생성된 코드는 사용자 코드의 이름에 가려지지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(NameCollisions))]
    public void Generated_code_is_not_shadowed_by_user_names(string collision, string userCode)
    {
        var build = Sample.Compile([(Sample.DefaultPath, Basic), ("/repo/tests/User.cs", userCode)]);

        Assert.AreEqual(BasicId, IdOf(build), collision);
    }

    // ---- 결정성과 증분 ----

    /// <summary>
    /// 생성된 코드는 소스의 폴더에 기대지 않는다. 같은 파일 이름을 다른 폴더에서 빌드해도 같은 코드가 나온다.
    /// 경로는 빌드하는 OS의 형식으로 만든다. InterceptsLocation 데이터의 파일 이름은 Roslyn이 그 OS의 구분자로
    /// 자르므로(GetInterceptableLocation), 다른 OS 형식의 경로는 실제 빌드에 나오지 않는 입력이다.
    /// 그런 경로에서도 속성 ID는 같아야 한다. Windows에서 빌드한 어셈블리가 Linux에서도 같은 ID를 낸다.
    /// </summary>
    [TestMethod]
    public void Generated_code_does_not_depend_on_the_source_folder()
    {
        var root = OperatingSystem.IsWindows() ? @"C:\" : "/";
        var alice = Sample.Compile(Basic, Path.Combine(root, "home", "alice", "repo", "tests", "Props.cs"));
        var bob = Sample.Compile(Basic, Path.Combine(root, "Users", "bob", "work", "Props.cs"));

        Assert.IsNotEmpty(alice.Generated);
        CollectionAssert.AreEqual(alice.Generated.ToList(), bob.Generated.ToList());
        Assert.IsFalse(alice.GeneratedText.Contains("alice", StringComparison.Ordinal), alice.GeneratedText);

        var unix = Sample.Compile(Basic, "/home/alice/repo/tests/Props.cs");
        var windows = Sample.Compile(Basic, @"C:\Users\bob\repo\tests\Props.cs");
        CollectionAssert.AreEqual(unix.AssertIntercepted(), windows.AssertIntercepted());
    }

    /// <summary>같은 소스는 파일을 넘기는 순서와 관계없이 같은 코드를 만든다(초안 밖 가정: 생성된 코드는 정렬한다).</summary>
    [TestMethod]
    public void Generated_code_does_not_depend_on_the_file_order()
    {
        (string, string) a = ("/repo/tests/A.cs", PropertiesIn("Shop.A"));
        (string, string) b = ("/repo/tests/B.cs", PropertiesIn("Shop.B"));

        CollectionAssert.AreEqual(Sample.Compile([a, b]).Generated.ToList(), Sample.Compile([b, a]).Generated.ToList());
    }

    /// <summary>
    /// 같은 드라이버로 편집한 컴파일을 다시 돌려도(IDE의 증분 실행) 인터셉터가 새 위치를 가리킨다.
    /// 위치는 파일 내용의 체크섬에 묶이므로, 줄이 밀리거나 본문만 바뀌어도 낡은 출력을 재사용하면 안 된다.
    /// </summary>
    [TestMethod]
    public void Driver_run_again_after_edits_keeps_the_interceptors_current()
    {
        var compilation = Sample.Compilation([(Sample.DefaultPath, Basic)]);
        var (driver, build) = Sample.Run(Sample.Driver(), compilation);
        Assert.AreEqual(BasicId, IdOf(build));

        string[] edits =
        [
            "\n\n// lines added above\n\n" + Basic,
            "\n\n// lines added above\n\n" + Basic.Replace(Always, """d => { d.Draw(Gen.Int(0, 9)); throw new InvalidOperationException("always"); }"""),
            Basic,
        ];
        foreach (var edit in edits)
        {
            var next = compilation.ReplaceSyntaxTree(compilation.SyntaxTrees.Single(t => t.FilePath == Sample.DefaultPath), Sample.Parse(edit));
            (driver, build) = Sample.Run(driver, next);
            Assert.AreEqual(BasicId, IdOf(build), edit);
            compilation = next;
        }

        var withAnother = compilation.AddSyntaxTrees(Sample.Parse(PropertiesIn("Shop.Carts"), "/repo/tests/Carts.cs"));
        (_, build) = Sample.Run(driver, withAnother);
        Assert.AreEqual(BasicId, IdOf(build));
    }

    [TestMethod]
    public void Extension_block_member_gets_no_empty_name_segment()
    {
        const string source = """
            namespace Shop.Tests;

            public static class OrderProperties
            {
                extension(int count)
                {
                    [Proposition]
                    public void P() => Prop.Check(d => throw new InvalidOperationException("always"));
                }
            }
            """;
        var build = Sample.Compile(source);
        if (build.ProofmarkDiagnostics.Any(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error))
            return;
        foreach (var id in build.AssertIntercepted())
            Assert.DoesNotContain("+.", id, $"Property ID \"{id}\" names the extension block with an empty segment.");
    }
}
