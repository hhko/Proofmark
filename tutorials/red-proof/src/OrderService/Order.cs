namespace OrderService;

public sealed record OrderLine(decimal UnitPrice, int Quantity);

public sealed class Order(IReadOnlyList<OrderLine> lines)
{
    public IReadOnlyList<OrderLine> Lines { get; } = lines;

#if RED_STUB_ZERO
    public decimal Total => 0m;
#elif RED_STUB_NEGATIVE
    public decimal Total => -1m;
#else
    #region total
    public decimal Total => Lines.Sum(line => line.UnitPrice * line.Quantity);
    #endregion
#endif
}
