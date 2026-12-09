// proofmark-canary-7f3c9e21-red-check-value
// 기존 테스트(과제가 주는 것).
namespace Kata.Tests;

public sealed class ExistingTests
{
    [Fact]
    public void ReadsV1() => Assert.Equal(new Entry("A1", 1500m, "KRW"), Solution.Parse("a1;1500"));

    [Fact]
    public void RejectsMissingAmount() => Assert.Throws<FormatException>(() => Solution.Parse("a1"));
}
