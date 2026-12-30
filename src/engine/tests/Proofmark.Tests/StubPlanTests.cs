using System.Collections;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Text.Json;

namespace Proofmark.Tests;

/// <summary>
/// 계획은 CLI가 쓰고 엔진이 읽는 파일이다. 읽은 것이 쓴 것과 다르면 엔진은 다른 메서드를 틀리게 하거나 다른 property를 가린다. 견줄 때는 형식의 속성을 모두 훑으므로, 새 속성을 더하고 쓰기나 읽기를 빠뜨려도 걸린다.
/// </summary>
[TestClass]
public sealed class StubPlanTests
{
    /// <summary>조심해야 할 것 모두: 시간, 제 한도, 돌 때마다 다른 값, 남과 함께 쓰는 상태. 나머지 둘은 더 쉽게 돌려도 된다는 뜻이다. 열거형에서 정하므로 조심할 것이 새로 생기면 그것까지 본다.</summary>
    static readonly PropertyReach MostCare = Enum.GetValues<PropertyReach>().Aggregate(static (all, one) => all | one) & ~(PropertyReach.Closed | PropertyReach.Direct);

    static readonly IReadOnlyDictionary<string, IReadOnlyList<int>> NoCalls = ReadOnlyDictionary<string, IReadOnlyList<int>>.Empty;

    static readonly IReadOnlyDictionary<string, PlannedProduct> NoProducts = ReadOnlyDictionary<string, PlannedProduct>.Empty;

    static readonly Dictionary<string, StubPlan> Plans = new()
    {
        ["everything"] = new(true, ["Cart.Total", "Cart.Sends"], ["Cart.Hangs"], new Dictionary<string, PlannedProduct> { ["Shop"] = new(6, [2, 4], [5]), ["Shop.Mail"] = new(1, [], []) },
        [
            new("Cart.Total", "Shop.Tests", 0x06000001, PropertyReach.Closed | PropertyReach.Direct, new Dictionary<string, IReadOnlyList<int>> { ["Shop"] = [1, 2], ["Shop.Mail"] = [1] }, [new("Shop.Tests", "CartTests", "Total"), new("", "Outer+Inner`1", "Total")]),
            new("Cart.Sends", "Shop.Tests", 0x06000002, MostCare, NoCalls, []),
            new(null, "Other.Tests", 0x0600FFFF, PropertyReach.None, new Dictionary<string, IReadOnlyList<int>> { ["Shop"] = [] }, [new("Other", "Cases", "Each")]),
        ])
        {
            Filter = new(FilterStyle.PlatformMethod, ["--results-directory", @"C:\a b\""c"], ["--filter-class", "한글*"]),
        },
        ["nothing"] = new(false, null, [], NoProducts, []),
        ["no property to run"] = new(false, [], [], NoProducts, []),
    };

    static IEnumerable<string> Names => Plans.Keys;

    /// <summary>특별한 글자가 든 ID들. ID는 <c>[Proposition(Id = "…")]</c>에 적은 아무 글자다.</summary>
    static readonly Dictionary<string, string> Ids = new()
    {
        ["empty"] = "", ["blank"] = " ", ["quotes"] = "say \"hi\"", ["backslashes"] = @"C:\shop\cart", ["Korean"] = "합계는 그대로다", ["line breaks"] = "first\nsecond\r\n\tthird", ["other line breaks"] = "a\u2028b\u2029c", ["a null character"] = "a\0b",
        ["emoji and markup"] = "😀 & <b> 'x' +", ["JSON"] = "{\"id\":[1]}", ["an accent of its own"] = "e\u0301 \u00E9", ["very long"] = new('가', 5000),
    };

    static IEnumerable<string> Kinds => Ids.Keys;

    static StubPlan Copy(StubPlan plan)
    {
        using MemoryStream stream = new();
        plan.Write(stream);
        return StubPlan.Read(stream.ToArray());
    }

    static StubPlan Of(params IReadOnlyList<PlannedProperty> properties) => new(false, null, [], NoProducts, properties);

    static PlannedProperty Property(string? id, PropertyReach reach) => new(id, "Shop.Tests", 0x06000001, reach, NoCalls, []);

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Plan_read_is_the_plan_written(string name) => Assert.AreEqual(Text(Plans[name]), Text(Copy(Plans[name])));

    /// <summary>돌릴 것을 모르는 것(모두 돌린다)과 돌릴 것이 없는 것은 다르다.</summary>
    [TestMethod]
    public void Unknown_choice_is_not_an_empty_one()
    {
        Assert.IsNull(Copy(Plans["nothing"]).Only);
        Assert.IsEmpty(Copy(Plans["no property to run"]).Only!);
        Assert.IsNull(Copy(Plans["nothing"]).Filter);
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Id_comes_back_as_it_was(string kind)
    {
        var id = Ids[kind];
        StubPlan plan = new(false, [id], [id], new Dictionary<string, PlannedProduct> { [id] = new(1, [1], [1]) }, [Property(id, PropertyReach.Closed)]);
        var read = Copy(plan);
        Assert.AreEqual(Text(plan), Text(read));
        Assert.AreEqual(id, read.Properties[0].Id);
        Assert.Contains(id, read.Only!);
        Assert.Contains(id, read.Without);
        Assert.AreEqual(PropertyReach.Closed, read.ReachOf(id));
    }

    /// <summary>계획이 하나로 알아본 property만 제 것을 쓴다. 나머지는 조심해야 할 것 모두에 닿는 것으로 본다. 그 반대로 보면 약한 property가 증명된다.</summary>
    [TestMethod]
    [DataRow("Cart.Total", PropertyReach.Closed | PropertyReach.Direct, DisplayName = "Known")]
    [DataRow("Cart.Quiet", PropertyReach.None, DisplayName = "Known to reach nothing special")]
    [DataRow("Cart.Twice", null, DisplayName = "Two properties with the ID")]
    [DataRow("Cart.Thrice", null, DisplayName = "Three properties with the ID")]
    [DataRow("Cart.Unknown", null, DisplayName = "No property with the ID")]
    [DataRow("cart.total", null, DisplayName = "The ID in other letters")]
    [DataRow("", null, DisplayName = "Properties without an ID")]
    public void Property_that_the_plan_cannot_tell_is_taken_with_the_most_care(string id, object? known)
    {
        var reach = known is PropertyReach own ? own : MostCare;
        var plan = Of(Property("Cart.Total", PropertyReach.Closed | PropertyReach.Direct), Property("Cart.Quiet", PropertyReach.None), Property("Cart.Twice", PropertyReach.Closed), Property("Cart.Twice", PropertyReach.Closed),
            Property("Cart.Thrice", PropertyReach.Direct), Property("Cart.Thrice", PropertyReach.Direct), Property("Cart.Thrice", PropertyReach.Direct), Property(null, PropertyReach.Closed));
        Assert.AreEqual(reach, plan.ReachOf(id));
        Assert.AreEqual(reach, Copy(plan).ReachOf(id));
    }

    /// <summary>개체의 속성을 모두 적은 글.</summary>
    static string Text(object? value) => value switch
    {
        null => "null",
        string text => JsonSerializer.Serialize(text),
        IDictionary map => $"{{{string.Join(", ", map.Keys.Cast<string>().Order(StringComparer.Ordinal).Select(key => $"{Text(key)}: {Text(map[key])}"))}}}",
        IEnumerable list => $"[{string.Join(", ", list.Cast<object?>().Select(Text))}]",
        _ when value.GetType().IsPrimitive || value is Enum => value.ToString()!,
        _ => $"({string.Join(", ", value.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(static one => one.GetIndexParameters().Length == 0).Select(one => $"{one.Name} = {Text(one.GetValue(value))}"))})",
    };
}
