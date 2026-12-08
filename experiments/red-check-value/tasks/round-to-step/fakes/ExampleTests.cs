// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void RoundsDown() => Assert.Equal(5, Solution.RoundToStep(7, 5));

    [Fact]
    public void RoundsUp() => Assert.Equal(10, Solution.RoundToStep(8, 5));
}
