// proofmark-canary-7f3c9e21-red-check-value
// 기존 테스트(과제가 주는 것).
namespace Kata.Tests;

public sealed class ExistingTests
{
    [Fact]
    public void EvictsLeastRecentlyUsed()
    {
        var c = new LruCache(2, 1_000_000);
        c.Put("a", 1, 0);
        c.Put("b", 2, 0);
        Assert.Equal(1, c.Get("a", 0));
        c.Put("c", 3, 0);
        Assert.Null(c.Get("b", 0));
        Assert.Equal(2, c.Count(0));
    }

    [Fact]
    public void RejectsZeroCapacity() => Assert.Throws<ArgumentOutOfRangeException>(() => new LruCache(0, 10));
}
