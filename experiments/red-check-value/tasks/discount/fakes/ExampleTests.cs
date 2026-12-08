// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void TenPercentFromHundred() => Assert.Equal(90.00m, Solution.Price(100m, 1, false));

    [Fact]
    public void MemberGetsMore() => Assert.Equal(85.50m, Solution.Price(100m, 1, true));
}
