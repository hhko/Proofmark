namespace OrderService;

public sealed record OrderLine(decimal UnitPrice, int Quantity);

public sealed class Order(IReadOnlyList<OrderLine> lines)
{
    public IReadOnlyList<OrderLine> Lines { get; } = lines;

#if RED_STUB_ZERO
    #region total-stub
    // 구현 전의 stub: 기본값을 돌려준다.
    // NotImplementedException을 던지면 단언이 돌지 않아 property가 무엇을 잡는지 볼 수 없다.
    public decimal Total => 0m;
    #endregion
#else
    #region total
    public decimal Total => Lines.Sum(line => line.UnitPrice * line.Quantity);
    #endregion
#endif
}
