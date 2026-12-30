namespace Proofmark.Cli.Tests;

/// <summary>
/// 이름이 특별한 property와, 이름이나 클래스가 그것과 닮은 보통 테스트(Q590). <see cref="EngineStubPreparedTests"/>의 프레임워크 앱마다 이름 공간 <c>앱Names</c>로 든다.
/// 도구는 stub 실행에서 되풀이할 property만 이름으로 고른다. 이름을 잘못 견주면 property가 빠지거나 보통 테스트까지 돈다.
/// </summary>
internal static class StubNames
{
    /// <summary>
    /// 보통 이름(Plain)과 이름이 특별한 모양: 중첩 클래스, 보통 테스트를 물려받는 클래스, 닫은 제네릭 클래스를 물려받는 클래스, 메서드 이름이 같은 보통 테스트가 곁에 있는 것(xUnit은 같은 이름을 받지 않으므로 이름이 이어지는 것),
    /// 영어가 아닌 이름, 다른 이름을 보이는 것. 물려주거나 제네릭인 클래스의 property와 인수가 있는 property는 생성기가 받지 않는다(PMG005, PMG012).
    /// </summary>
    public static readonly string[] Shapes = ["Plain", "Nested", "Heir", "Closed", "Overloaded", "Korean", "Titled"];

    /// <summary>보통 테스트. 이름은 쪽지(ordinary_자리_앱_프로세스_이름_GUID)에 적는 것이다.</summary>
    public static readonly string[] Ordinary = ["RightAgain", "NestedRight", "LongerRight", "Inherited", "Generic", "Argument"];

    /// <summary>모양마다 맞는 것과 답을 버리는 약한 것 하나씩.</summary>
    public static string Right(string framework, string shape) => $"Names.{framework}.{shape}.Right";

    public static string Weak(string framework, string shape) => $"Names.{framework}.{shape}.Weak";

    /// <summary>이 이름 공간에서 이름에 Right가 든 것만 고르는, 그 프레임워크의 인수.</summary>
    public static string[] Filter(string framework) => framework switch
    {
        "TUnit" => ["--treenode-filter", "/*/TUnitNames/*/*Right*"],
        "XUnit" => ["--filter-namespace", "XUnitNames", "--filter-method", "*Right*"],
        _ => ["--filter", $"FullyQualifiedName~{framework}Names.&FullyQualifiedName~Right"],
    };

    /// <summary>
    /// 앱에 든 소스 하나. <paramref name="product"/>는 Calc가 든 이름 공간이고, 보통 테스트는 <paramref name="telling"/>에 쪽지를 남긴다. 이름이 같은 OverloadedRight는 이름으로 가를 수 없으므로 쪽지를 남기지 않는다.
    /// </summary>
    public static string Source(string name, string product, string telling)
    {
        var framework = TestFramework.Of(name);
        var test = framework.Test;
        // 물려받은 테스트까지 돌리는 클래스의 특성.
        var heir = name == "TUnit" ? "[InheritsTests]" : framework.Class;
        return $$"""
            {{framework.Usings}}
            using {{product}};
            using Proofmark;

            namespace {{name}}Names;

            /// 보통 테스트가 돌았다고 알린다. 제품을 부르지 않는다.
            internal static class Ordinary
            {
                public static void Ran(string what) => StubNote.Leave(@"{{telling}}", $"ordinary_{(Here.Copy ? "copy" : "build")}_{{name}}_{Environment.ProcessId}_{what}_{Guid.NewGuid():N}");
            }

            {{framework.Class}}
            public sealed class Adding
            {
            {{Pair("Plain", "")}}
                [{{test}}]
                public void RightAgain() => Ordinary.Ran("RightAgain");

                {{framework.Class}}
                public sealed class Inner
                {
                    [{{test}}]
                    public void Right() => Ordinary.Ran("NestedRight");
                }
            }

            {{framework.Class}}
            public sealed class AddingMore
            {
                [{{test}}]
                public void Right() => Ordinary.Ran("LongerRight");

                [{{Cases(1, 2)}}]
                public void Argument(int n) => Ordinary.Ran(n > 0 ? "Argument" : "");
            }

            {{framework.Class}}
            public sealed class Outer
            {
                {{framework.Class}}
                public sealed class Inner
                {
                {{Pair("Nested", "Nested")}}
                }
            }

            public abstract class Common
            {
                [{{test}}]
                public void Inherited() => Ordinary.Ran("Inherited");
            }

            {{heir}}
            public sealed class Heir : Common
            {
            {{Pair("Heir", "Heir")}}
            }

            public abstract class CommonOf<T>
            {
                [{{test}}]
                public void Generic() => Ordinary.Ran("Generic");
            }

            {{heir}}
            public sealed class Closed : CommonOf<int>
            {
            {{Pair("Closed", "Closed")}}
            }

            {{framework.Class}}
            public sealed class Overloaded
            {
            {{Pair("Overloaded", "Overloaded")}}
                [{{Cases(1, 2)}}]
                public void {{(name == "XUnit" ? "OverloadedRightToo" : "OverloadedRight")}}(int n) => _ = n;
            }

            {{framework.Class}}
            public sealed class 더하기
            {
            {{Pair("Korean", "하나_더하기_")}}
            }

            {{framework.Class}}
            public sealed class Titles
            {
            {{Pair("Titled", "Titled", Titled)}}
            }
            """;

        string Pair(string shape, string member, Func<string, string>? attribute = null) =>
            Property(Right(name, shape), member + "Right", attribute?.Invoke("Right") ?? test, framework.AreEqual("a + 1", "Calc.Add(a, 1)"))
            + Property(Weak(name, shape), member + "Weak", attribute?.Invoke("Weak") ?? test, "_ = Calc.Add(a, 1);\n        " + framework.IsTrue("a > 0"));

        // 인수가 있는 테스트의 특성.
        string Cases(params int[] values) => name switch
        {
            "MSTest" => string.Join(", ", values.Select(v => $"DataRow({v})").Prepend("TestMethod")),
            "NUnit" => string.Join(", ", values.Select(v => $"TestCase({v})")),
            "TUnit" => string.Join(", ", values.Select(v => $"Arguments({v})").Prepend("Test")),
            _ => string.Join(", ", values.Select(v => $"InlineData({v})").Prepend("Theory")),
        };

        // 보이는 이름에는 거르는 말에서 뜻이 있는 글자를 넣는다.
        string Titled(string kind)
        {
            var title = $"{kind}: adds 1 (to a & b), \\\"always\\\" | a.b=c";
            return name switch
            {
                "MSTest" => $"TestMethod(DisplayName = \"{title}\")",
                "NUnit" => $"TestCase(TestName = \"{title}\")",
                "TUnit" => $"Test, DisplayName(\"{title}\")",
                _ => $"Fact(DisplayName = \"{title}\")",
            };
        }
    }

    static string Property(string id, string member, string test, string body) => $$"""
            [{{test}}, Proposition(Id = "{{id}}")]
            public async Task {{member}}() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                {{body}}
                await Task.CompletedTask;
            }, new PropertyOptions { Examples = 5 });


        """;
}
