// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public sealed class LruCache
{
    readonly int capacity;
    readonly long ttl;
    readonly LinkedList<(string Key, int Value, long Expires)> order = new();
    readonly Dictionary<string, LinkedListNode<(string Key, int Value, long Expires)>> map = [];

    public LruCache(int capacity, long ttlMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ttlMs);
        this.capacity = capacity;
        ttl = ttlMs;
    }

    void Purge(long now)
    {
        var node = order.First;
        while (node is not null)
        {
            var next = node.Next;
            if (node.Value.Expires <= now)
            {
                map.Remove(node.Value.Key);
                order.Remove(node);
            }
            node = next;
        }
    }

    public int? Get(string key, long nowMs)
    {
        Purge(nowMs);
        if (!map.TryGetValue(key, out var node)) return null;
        order.Remove(node);
        order.AddFirst(node);
        return node.Value.Value;
    }

    public void Put(string key, int value, long nowMs)
    {
        Purge(nowMs);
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
        map[key] = order.AddFirst((key, value, nowMs + ttl));
    }

    public int Count(long nowMs)
    {
        Purge(nowMs);
        return map.Count;
    }
}
