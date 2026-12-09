// proofmark-canary-7f3c9e21-red-check-value
namespace Kata;

/// <summary>용량이 차면 가장 오래 쓰지 않은 항목을 지우는 캐시.</summary>
public sealed class LruCache
{
    readonly int capacity;
    readonly LinkedList<(string Key, int Value)> order = new();
    readonly Dictionary<string, LinkedListNode<(string Key, int Value)>> map = [];

    public LruCache(int capacity, long ttlMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        this.capacity = capacity;
        _ = ttlMs; // 아직 쓰지 않는다.
    }

    public int? Get(string key, long nowMs)
    {
        if (!map.TryGetValue(key, out var node)) return null;
        order.Remove(node);
        order.AddFirst(node);
        return node.Value.Value;
    }

    public void Put(string key, int value, long nowMs)
    {
        if (map.TryGetValue(key, out var old))
        {
            order.Remove(old);
            map.Remove(key);
        }
        else if (map.Count == capacity)
        {
            map.Remove(order.Last!.Value.Key);
            order.RemoveLast();
        }
        map[key] = order.AddFirst((key, value));
    }

    public int Count(long nowMs) => map.Count;
}
