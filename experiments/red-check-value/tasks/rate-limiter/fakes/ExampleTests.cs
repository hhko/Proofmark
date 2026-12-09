// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void Limit()
    {
        var l = new RateLimiter(2, 10);
        Assert.True(l.Allow("a", 0));
        Assert.True(l.Allow("a", 1));
        Assert.False(l.Allow("a", 2));
    }

    [Fact]
    public void KeysAreSeparate()
    {
        var l = new RateLimiter(1, 10);
        Assert.True(l.Allow("a", 0));
        Assert.True(l.Allow("b", 0));
    }
}
