// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public sealed class Inventory
{
    readonly Dictionary<string, int> _stock = [];
    readonly Dictionary<string, (string Sku, int Quantity)> _reservations = [];

    public void AddStock(string sku, int quantity)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        _stock[sku] = OnHand(sku) + quantity;
    }

    public bool Reserve(string orderId, string sku, int quantity)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (_reservations.ContainsKey(orderId)) throw new InvalidOperationException("already reserved");
        if (Available(sku) < quantity) return false;
        _reservations[orderId] = (sku, quantity);
        return true;
    }

    public bool Release(string orderId) => _reservations.Remove(orderId);

    public void Commit(string orderId)
    {
        if (!_reservations.Remove(orderId, out var r)) throw new InvalidOperationException("no reservation");
        _stock[r.Sku] = OnHand(r.Sku) - r.Quantity;
    }

    public int Available(string sku) => OnHand(sku) - _reservations.Values.Where(r => r.Sku == sku).Sum(r => r.Quantity);

    public int OnHand(string sku) => _stock.GetValueOrDefault(sku);
}
