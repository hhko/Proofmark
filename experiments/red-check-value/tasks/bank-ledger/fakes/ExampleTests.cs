// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void DepositWithdraw()
    {
        var l = new Ledger();
        l.Open("a", 0);
        l.Deposit("a", 10);
        Assert.True(l.Withdraw("a", 4));
        Assert.Equal(6, l.Balance("a"));
    }

    [Fact]
    public void OverdraftLimit()
    {
        var l = new Ledger();
        l.Open("a", 5);
        Assert.False(l.Withdraw("a", 6));
    }
}
