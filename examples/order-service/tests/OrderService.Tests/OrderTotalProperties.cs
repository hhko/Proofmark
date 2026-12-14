using Proofmark;

namespace OrderService.Tests;

[TestClass]
public sealed class OrderTotalProperties
{
    #region total-property
    [TestMethod, Proposition]
    [Covers("req~order-total~1")]
    public void Total_is_the_sum_of_price_times_quantity() =>
        Prop.Check(d =>
        {
            var count = d.Draw(Gen.Int(0, 20));
            var lines = new List<OrderLine>();
            for (var i = 0; i < count; i++)
            {
                var unitPrice = d.Draw(Gen.Int(0, 1_000_000)) / 100m;
                var quantity = d.Draw(Gen.Int(1, 100));
                lines.Add(new OrderLine(unitPrice, quantity));
            }

            var order = new Order(lines);

            Assert.AreEqual(lines.Sum(line => line.UnitPrice * line.Quantity), order.Total);
        });
    #endregion
}
