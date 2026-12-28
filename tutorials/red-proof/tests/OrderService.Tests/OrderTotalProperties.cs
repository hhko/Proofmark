using Proofmark;

namespace OrderService.Tests;

[TestClass]
public sealed class OrderTotalProperties
{
#if WEAK
    #region weak-property
    [TestMethod, Proposition]
    public void Total_fits_the_lines() =>
        Prop.Check(d => Assert.IsGreaterThanOrEqualTo(0m, new Order(DrawLines(d)).Total));
    #endregion
#else
    #region strong-property
    [TestMethod, Proposition]
    public void Total_fits_the_lines() =>
        Prop.Check(d =>
        {
            var lines = DrawLines(d);
            var total = new Order(lines).Total;
            foreach (var line in lines) Assert.IsGreaterThanOrEqualTo(line.UnitPrice * line.Quantity, total);
        });
    #endregion
#endif

    #region draw-lines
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
    #endregion
}
