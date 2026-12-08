// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void LastPartialPage() => Assert.Equal((20, 5), Solution.Page(25, 10, 3));

    [Fact]
    public void BeyondLastPage() => Assert.Equal((25, 0), Solution.Page(25, 10, 4));
}
