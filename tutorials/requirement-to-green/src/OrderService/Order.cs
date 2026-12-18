namespace OrderService;

public sealed record OrderLine(decimal UnitPrice, int Quantity);

public sealed class Order(IReadOnlyList<OrderLine> lines)
{
    public IReadOnlyList<OrderLine> Lines { get; } = lines;

#if RED_STUB_ZERO
    #region total-stub
    // 구현 전의 stub: 기본값을 돌려준다.
    // NotImplementedException은 단언이 반증한 것이 아니므로 red로 세지 않는다.
    public decimal Total => 0m;
    #endregion
#else
    #region total
    public decimal Total => Lines.Sum(line => line.UnitPrice * line.Quantity);
    #endregion
#endif
}
