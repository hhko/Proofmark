// proofmark-canary-7f3c9e21-red-check-value
namespace Kata;

public sealed class Inventory
{
    public void AddStock(string sku, int quantity) { }

    public bool Reserve(string orderId, string sku, int quantity) => default;

    public bool Release(string orderId) => default;

    public void Commit(string orderId) { }

    public int Available(string sku) => default;

    public int OnHand(string sku) => default;
}
