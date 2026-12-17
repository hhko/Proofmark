using Proofmark;

namespace OrderService.Tests;

[TestClass]
public sealed class OrderTotalProperties
{
    #region non-negative-property
    [TestMethod, Proposition]
    public void Total_is_never_negative() =>
        Prop.Check(d =>
        {
            var count = d.Draw(Gen.Int(0, 20));
            List<OrderLine> lines = [];
            for (var i = 0; i < count; i++)
            {
                lines.Add(new OrderLine(d.Draw(Gen.Int(0, 1_000_000)) / 100m, d.Draw(Gen.Int(1, 100))));
            }

            Assert.IsGreaterThanOrEqualTo(0m, new Order(lines).Total);
        });
    #endregion
}
