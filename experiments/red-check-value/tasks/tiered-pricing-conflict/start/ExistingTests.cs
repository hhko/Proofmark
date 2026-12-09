// proofmark-canary-7f3c9e21-red-check-value
// 기존 테스트(과제가 주는 것).
namespace Kata.Tests;

public sealed class ExistingTests
{
    [Fact]
    public void Small() => Assert.Equal(75.00m, Solution.Total(5, 0));

    [Fact]
    public void Twenty() => Assert.Equal(252.00m, Solution.Total(20, 0));
}
