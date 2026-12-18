namespace OrderService;

public sealed record OrderLine(decimal UnitPrice, int Quantity);

public sealed class Order(IReadOnlyList<OrderLine> lines)
{
    public IReadOnlyList<OrderLine> Lines { get; } = lines;

#if RED_STUB_ZERO
    #region zero-stub
    // 기본값 stub. 금액이 음수가 아니라는 property는 0에서도 참이라 이 stub으로는 실패하지 않는다.
    public decimal Total => 0m;
    #endregion
#elif RED_STUB_NEGATIVE
    #region negative-stub
    // property를 어기는 stub. 그럴듯하게 틀린 구현으로 property가 반증되는지 본다.
    public decimal Total => -1m;
    #endregion
#else
    #region total
    public decimal Total => Lines.Sum(line => line.UnitPrice * line.Quantity);
    #endregion
#endif
}
