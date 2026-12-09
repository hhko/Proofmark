// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void Example()
    {
        var c = new LruCache(2, 10);
        c.Put("a", 1, 0);
        c.Put("b", 2, 5);
        Assert.Null(c.Get("a", 10));
        Assert.Equal(1, c.Count(10));
    }
}
