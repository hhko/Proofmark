// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void ReserveReducesAvailable()
    {
        var inv = new Inventory();
        inv.AddStock("A", 5);
        Assert.True(inv.Reserve("o1", "A", 3));
        Assert.Equal(2, inv.Available("A"));
        Assert.Equal(5, inv.OnHand("A"));
    }

    [Fact]
    public void NotEnough()
    {
        var inv = new Inventory();
        inv.AddStock("A", 2);
        Assert.False(inv.Reserve("o1", "A", 3));
    }
}
