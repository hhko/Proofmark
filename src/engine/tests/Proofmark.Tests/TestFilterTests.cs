using System.Reflection;

namespace Proofmark.Tests;

/// <summary>
/// 앱을 다시 돌 때 필요한 테스트만 부르는 명령줄 인자. 인자의 글자가 아니라, 그 인자를 받은 프레임워크가 어느 테스트를 부르는지를 본다. MSTest와 NUnit의 식은 이 시험을 돌리는 MSTest의 해석기로, TUnit의 경로는
/// Microsoft.Testing.Platform의 해석기로 읽는다. 하나라도 빠지면 그 property는 결과가 없어 증명을 잃는다. 더 불리는 것은 느릴 뿐이고, 어떤 모양인지 표에 적는다.
/// 초안 밖 가정(테스트 에이전트): xUnit v3의 <c>-method</c>와 <c>--filter-method</c>는 네임스페이스와 클래스가 붙은 메서드 이름 전체이고 앞이나 뒤에 별표를 둘 수 있다. NUnit은 제네릭 클래스의 이름에 형식 인자를 붙인다(<c>Box&lt;Int32&gt;</c>).
/// TUnit의 경로는 <c>/어셈블리/네임스페이스/클래스/메서드</c>이고 안쪽 클래스는 <c>Outer+Inner</c>다. TUnit이 제네릭 클래스를 어떻게 적는지는 확인하지 못해 두 가지를 모두 본다.
/// </summary>
[TestClass]
public sealed class TestFilterTests
{
    /// <summary>앱에 있는 테스트들: 이름이 다른 것의 앞부분인 메서드와 클래스, 여러 클래스와 네임스페이스에 있는 같은 이름, 안쪽 클래스, 제네릭 클래스, 네임스페이스가 없는 클래스, 한글 이름.</summary>
    static readonly string[] World =
    [
        "Shop.Cart.Total", "Shop.Cart.Total_is_kept", "Shop.Cart.Price", "Shop.Cart.합계는_그대로다", "Shop.CartExtra.Total", "Shop.Order.Total", "Shop.Order.Price", "Shop.Outer.Total", "Shop.Outer+Cart.Total",
        "Shop.Box`1.Total", "Shop.Box`1.Price", "Mail.Cart.Total", "Mail.Cart.Price", "Cart.Total", "Cart.Price",
    ];

    /// <summary>사용자가 fast라는 범주를 붙인 테스트들.</summary>
    static readonly string[] Fast = ["Shop.Cart.Price", "Shop.Order.Total"];

    /// <summary>앱을 다시 돌 때 늘 붙는 인자.</summary>
    static readonly string[] Rest = ["--results-directory", "C:/a b"];

    static TestName Name(string test) => test.Split('.') is [var space, var type, var method] ? new(space, type, method) : new("", test.Split('.')[0], test.Split('.')[1]);

    static TestFilter Filter(FilterStyle style, params string[] given) => new(style, Rest, given);

    /// <summary>프레임워크가 이 인자로 부르는 테스트들.</summary>
    static List<string> Called(FilterStyle style, string[]? arguments)
    {
        Assert.IsNotNull(arguments);
        CollectionAssert.AreEqual(Rest, arguments[..Rest.Length]);
        var own = arguments[Rest.Length..];
        switch (style)
        {
            case FilterStyle.Expression:
                Assert.HasCount(2, own);
                Assert.AreEqual("--filter", own[0]);
                var expression = Activator.CreateInstance(Type.GetType("Microsoft.VisualStudio.TestPlatform.Common.Filtering.FilterExpressionWrapper, MSTest.TestAdapter", throwOnError: true)!, own[1])!;
                Assert.IsNull(expression.GetType().GetProperty("ParseError")!.GetValue(expression), own[1]);
                var evaluate = expression.GetType().GetMethod("Evaluate")!;
                return [.. World.Where(test => (bool)evaluate.Invoke(expression, [(Func<string, object?>)(property => property == "TestCategory" ? Fast.Contains(test) ? (string[])["fast"] : null : test.Replace("`1", "<Int32>", StringComparison.Ordinal))])!)];
            case FilterStyle.Path:
                Assert.HasCount(2, own);
                Assert.AreEqual("--treenode-filter", own[0]);
                var platform = Type.GetType("Microsoft.Testing.Platform.Requests.TreeNodeFilter, Microsoft.Testing.Platform", throwOnError: true)!;
                var path = Activator.CreateInstance(platform, BindingFlags.Instance | BindingFlags.NonPublic, null, [own[1]], null);
                var bag = Activator.CreateInstance(Type.GetType("Microsoft.Testing.Platform.Extensions.Messages.PropertyBag, Microsoft.Testing.Platform", throwOnError: true)!);
                return [.. World.Where(test => ((string[])["`1", "<Int32>"]).All(kind => (bool)platform.GetMethod("MatchesFilter")!.Invoke(path, [$"/Shop.Tests/{Name(test).Namespace}/{Name(test).Class.Replace("`1", kind, StringComparison.Ordinal)}/{Name(test).Method}", bag])!))];
            default:
                var option = style == FilterStyle.Method ? "-method" : "--filter-method";
                Assert.IsTrue(own.Chunk(2).All(pair => pair is [var name, _] && name == option), string.Join(' ', own));
                return [.. World.Where(test => own.Chunk(2).Any(pair => pair[1].StartsWith('*') ? test.EndsWith(pair[1][1..], StringComparison.OrdinalIgnoreCase) : test.Equals(pair[1], StringComparison.OrdinalIgnoreCase)))];
        }
    }

    /// <summary>필요한 것은 모두 불린다. 함께 불리는 것은 여기 적은 것뿐이다.</summary>
    [TestMethod]
    [DataRow("Shop.Cart.Total", FilterStyle.Expression, "Shop.Cart.Total_is_kept Shop.CartExtra.Total", DisplayName = "One test, by an expression: names that begin the same come along")]
    [DataRow("Shop.Cart.Total", FilterStyle.Method, "", DisplayName = "One test, by xUnit")]
    [DataRow("Shop.Cart.Total", FilterStyle.PlatformMethod, "", DisplayName = "One test, by xUnit on the platform")]
    [DataRow("Shop.Cart.Total", FilterStyle.Path, "", DisplayName = "One test, by a path")]
    [DataRow("Shop.Cart.Price Shop.Order.Total", FilterStyle.Expression, "", DisplayName = "Two classes, by an expression")]
    [DataRow("Shop.Cart.Price Shop.Order.Total", FilterStyle.Method, "", DisplayName = "Two classes, by xUnit")]
    [DataRow("Shop.Cart.Price Shop.Order.Total", FilterStyle.PlatformMethod, "", DisplayName = "Two classes, by xUnit on the platform")]
    [DataRow("Shop.Cart.Price Shop.Order.Total", FilterStyle.Path, "Shop.Cart.Total Shop.Order.Price", DisplayName = "Two classes, by a path: each method of each class comes along")]
    [DataRow("Shop.Cart.Price Shop.Cart.Total", FilterStyle.Expression, "Shop.Cart.Total_is_kept Shop.CartExtra.Total", DisplayName = "Two methods, by an expression")]
    [DataRow("Shop.Cart.Price Shop.Cart.Total", FilterStyle.Path, "", DisplayName = "Two methods, by a path")]
    [DataRow("Mail.Cart.Price Shop.Cart.Total", FilterStyle.Expression, "Shop.Cart.Total_is_kept Shop.CartExtra.Total", DisplayName = "Two namespaces, by an expression")]
    [DataRow("Mail.Cart.Price Shop.Cart.Total", FilterStyle.Method, "", DisplayName = "Two namespaces, by xUnit")]
    [DataRow("Mail.Cart.Price Shop.Cart.Total", FilterStyle.Path, "Mail.Cart.Total Shop.Cart.Price", DisplayName = "Two namespaces, by a path")]
    [DataRow("Shop.Outer+Cart.Total", FilterStyle.Expression, "", DisplayName = "A class inside another, by an expression")]
    [DataRow("Shop.Outer+Cart.Total", FilterStyle.Method, "", DisplayName = "A class inside another, by xUnit")]
    [DataRow("Shop.Outer+Cart.Total", FilterStyle.Path, "", DisplayName = "A class inside another, by a path")]
    [DataRow("Shop.Outer.Total", FilterStyle.Expression, "Shop.Outer+Cart.Total", DisplayName = "A class with another inside, by an expression")]
    [DataRow("Shop.Outer.Total", FilterStyle.Method, "", DisplayName = "A class with another inside, by xUnit")]
    [DataRow("Shop.Outer.Total", FilterStyle.Path, "", DisplayName = "A class with another inside, by a path")]
    [DataRow("Shop.Box`1.Total", FilterStyle.Expression, "", DisplayName = "A generic class, by an expression")]
    [DataRow("Shop.Box`1.Total", FilterStyle.Method, "Shop.Cart.Total Shop.CartExtra.Total Shop.Order.Total Shop.Outer.Total Shop.Outer+Cart.Total Mail.Cart.Total Cart.Total", DisplayName = "A generic class, by xUnit: the method of every class comes along")]
    [DataRow("Shop.Box`1.Total", FilterStyle.PlatformMethod, "Shop.Cart.Total Shop.CartExtra.Total Shop.Order.Total Shop.Outer.Total Shop.Outer+Cart.Total Mail.Cart.Total Cart.Total", DisplayName = "A generic class, by xUnit on the platform")]
    [DataRow("Shop.Box`1.Total", FilterStyle.Path, "", DisplayName = "A generic class, by a path")]
    [DataRow("Cart.Total", FilterStyle.Expression, "Shop.Cart.Total Shop.Cart.Total_is_kept Shop.CartExtra.Total Shop.Outer+Cart.Total Mail.Cart.Total", DisplayName = "No namespace, by an expression: the class of every namespace comes along")]
    [DataRow("Cart.Total", FilterStyle.Method, "", DisplayName = "No namespace, by xUnit")]
    [DataRow("Cart.Total", FilterStyle.Path, "Shop.Cart.Total Mail.Cart.Total", DisplayName = "No namespace, by a path: the class of every namespace comes along")]
    [DataRow("Shop.Cart.합계는_그대로다", FilterStyle.Expression, "", DisplayName = "A name in Korean, by an expression")]
    [DataRow("Shop.Cart.합계는_그대로다", FilterStyle.Method, "", DisplayName = "A name in Korean, by xUnit")]
    [DataRow("Shop.Cart.합계는_그대로다", FilterStyle.Path, "", DisplayName = "A name in Korean, by a path")]
    public void Needed_tests_are_called(string needed, object style, string alongside)
    {
        var tests = needed.Split(' ');
        // 같은 테스트를 두 번 말해도 같다.
        var called = Called((FilterStyle)style, Filter((FilterStyle)style).Of([.. tests.Select(Name), Name(tests[0])]));
        Assert.IsEmpty(tests.Except(called), "Not called.");
        Assert.IsEmpty(called.Except(tests).Except(alongside.Split(' ')), "Called alongside, but not known to.");
    }

    [TestMethod]
    [DataRow(FilterStyle.Expression)]
    [DataRow(FilterStyle.Method)]
    [DataRow(FilterStyle.PlatformMethod)]
    [DataRow(FilterStyle.Path)]
    public void Every_test_can_be_needed(object style) => CollectionAssert.AreEquivalent(World, Called((FilterStyle)style, Filter((FilterStyle)style).Of([.. World.Select(Name)])));

    /// <summary>사용자가 고른 것과 필요한 것에 모두 드는 테스트만 불린다. 사용자의 식에 "또는"이 있어도 같다.</summary>
    [TestMethod]
    [DataRow("TestCategory=fast", "Shop.Cart.Price")]
    [DataRow("TestCategory=fast|TestCategory=slow", "Shop.Cart.Price")]
    [DataRow("TestCategory=slow|TestCategory=fast", "Shop.Cart.Price")]
    [DataRow("(TestCategory=fast)", "Shop.Cart.Price")]
    [DataRow("TestCategory!=fast", "Shop.Cart.Total")]
    public void Condition_of_the_user_holds_too(string theirs, string called) =>
        CollectionAssert.AreEquivalent(new[] { called }, Called(FilterStyle.Expression, Filter(FilterStyle.Expression, "--filter", theirs).Of([Name("Shop.Cart.Price"), Name("Shop.Cart.Total")])).Except(["Shop.Cart.Total_is_kept", "Shop.CartExtra.Total"]).ToList());

    /// <summary>프레임워크가 함께 받지 못하는 조건이면, 필요한 테스트만 부른다. 사용자가 고르지 않은 property는 엔진이 계획으로 가린다.</summary>
    [TestMethod]
    [DataRow(FilterStyle.Expression, "--filter", "")]
    [DataRow(FilterStyle.Expression, "--filter", "  ")]
    [DataRow(FilterStyle.Expression, "--filter", "Name=a", "--filter", "Name=b")]
    [DataRow(FilterStyle.Expression, "--filter")]
    [DataRow(FilterStyle.Method, "-class", "Shop.Order")]
    [DataRow(FilterStyle.PlatformMethod, "--filter-class", "Shop.Order")]
    [DataRow(FilterStyle.PlatformMethod, "--filter-query", "/*/*/Order/*")]
    [DataRow(FilterStyle.Path, "--treenode-filter", "/*/*/Order/*")]
    public void Condition_that_cannot_hold_too_is_left_out(object style, params string[] given) =>
        CollectionAssert.AreEqual(new[] { "Shop.Cart.Price" }, Called((FilterStyle)style, Filter((FilterStyle)style, given).Of([Name("Shop.Cart.Price")])));

    /// <summary>식에서 뜻이 있거나 명령줄에서 깨질 수 있는 글자. F#의 이름에는 아무 글자나 올 수 있다. 하나를 빠뜨리고 부르면 그 property는 까닭 없이 증명을 잃으므로, 고를 수 없다고 답한다.</summary>
    [TestMethod]
    [DataRow("Total(5)")]
    [DataRow("Total<Int32>")]
    [DataRow("a|b")]
    [DataRow("a&b")]
    [DataRow("a=b")]
    [DataRow("a!b")]
    [DataRow("a~b")]
    [DataRow("a,b")]
    [DataRow("a*")]
    [DataRow("a/b")]
    [DataRow("a%20b")]
    [DataRow("a[b]")]
    [DataRow("a b")]
    [DataRow("a\\b")]
    [DataRow("a\"b")]
    [DataRow("a'b")]
    [DataRow("a\nb", DisplayName = "A line break")]
    [DataRow("a-b")]
    [DataRow("a@b")]
    public void Name_that_a_filter_cannot_say_leaves_no_choice(string odd)
    {
        foreach (var style in Enum.GetValues<FilterStyle>())
            foreach (var name in (TestName[])[new("Shop", "Cart", odd), new("Shop", odd, "Total"), new(odd, "Cart", "Total")])
            {
                Assert.IsNull(Filter(style).Of([name]), $"{style} {name}");
                Assert.IsNull(Filter(style).Of([Name("Shop.Cart.Total"), name, Name("Shop.Cart.Price")]), $"{style} {name} among others");
            }
    }

    /// <summary>필요한 테스트가 없으면 고를 것이 없다. 빈 조건은 모두 부르라는 뜻이 된다.</summary>
    [TestMethod]
    public void No_test_leaves_no_choice()
    {
        foreach (var style in Enum.GetValues<FilterStyle>()) Assert.IsNull(Filter(style).Of([]), style.ToString());
    }

    [TestMethod]
    public void Whole_calls_what_the_user_chose() =>
        CollectionAssert.AreEqual((string[])[.. Rest, "--filter", "Name=a", "--filter", "Name=b"], Filter(FilterStyle.Expression, "--filter", "Name=a", "--filter", "Name=b").Whole);
}
