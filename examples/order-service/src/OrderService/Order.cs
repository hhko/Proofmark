namespace OrderService;

public sealed record OrderLine(decimal UnitPrice, int Quantity);

public sealed class Order(IReadOnlyList<OrderLine> lines)
{
    public IReadOnlyList<OrderLine> Lines { get; } = lines;

#if TUTORIAL_RED
    #region total-stub
    // Stub before the implementation: return a default value.
    // A NotImplementedException would not count as red, because no assertion refuted anything.
    public decimal Total => 0m;
    #endregion
#else
    #region total
    public decimal Total => Lines.Sum(line => line.UnitPrice * line.Quantity);
    #endregion
#endif
}
