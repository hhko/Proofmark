// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void FirstTier() => Assert.Equal(3.00m, Solution.Rate(500));

    [Fact]
    public void StartedThousand() => Assert.Equal(7.50m, Solution.Rate(2001));
}
