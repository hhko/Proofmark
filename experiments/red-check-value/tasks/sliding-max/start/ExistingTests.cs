// proofmark-canary-7f3c9e21-red-check-value
// 기존 테스트(과제가 주는 것).
namespace Kata.Tests;

public sealed class ExistingTests
{
    [Fact]
    public void Basic() => Assert.Equal([3, 3, 5, 5, 6, 7], Solution.WindowMax([1, 3, -1, -3, 5, 3, 6, 7], 3));

    [Fact]
    public void WindowOfOne() => Assert.Equal([4, 2], Solution.WindowMax([4, 2], 1));
}
