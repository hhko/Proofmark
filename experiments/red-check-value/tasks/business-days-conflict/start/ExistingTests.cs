// proofmark-canary-7f3c9e21-red-check-value
// 기존 테스트(과제가 주는 것).
namespace Kata.Tests;

public sealed class ExistingTests
{
    [Fact]
    public void Week() => Assert.Equal(5, Solution.Count(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 11), []));

    [Fact]
    public void Empty() => Assert.Equal(0, Solution.Count(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 7), []));
}
