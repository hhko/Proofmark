// proofmark-canary-7f3c9e21-red-check-value
// 기존 테스트(과제가 주는 것).
namespace Kata.Tests;

public sealed class ExistingTests
{
    [Fact]
    public void Weighted() => Assert.Equal([250L, 750L], Solution.Split(1000, [1, 3]));

    [Fact]
    public void Even() => Assert.Equal([33L, 33L, 34L], Solution.Split(100, [1, 1, 1]));
}
