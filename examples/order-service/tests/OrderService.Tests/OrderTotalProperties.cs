using Proofmark;

namespace OrderService.Tests;

[TestClass]
public sealed class OrderTotalProperties
{
    [TestMethod, Proposition]
    [Requirement("req~order-total~1")]
    public void Total_is_the_sum_of_price_times_quantity() =>
        Prop.Check(d =>
        {
            var lines = DrawLines(d);
            Assert.AreEqual(lines.Sum(line => line.UnitPrice * line.Quantity), new Order(lines).Total);
        });

    [TestMethod, Proposition]
    [Requirement("req~order-total~1")]
    public void Total_is_never_negative() =>
        Prop.Check(d => Assert.IsGreaterThanOrEqualTo(0m, new Order(DrawLines(d)).Total));

    // 요구사항의 Domain: 줄 0~20개, 단가 0.00~10,000.00(0.01 단위), 수량 1~100.
    static List<OrderLine> DrawLines(Drawer d)
    {
        var count = d.Draw(Gen.Int(0, 20));
        List<OrderLine> lines = [];
        for (var i = 0; i < count; i++)
        {
            lines.Add(new OrderLine(d.Draw(Gen.Int(0, 1_000_000)) / 100m, d.Draw(Gen.Int(1, 100))));
        }

        return lines;
    }
}
