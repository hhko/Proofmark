// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void Even() => Assert.Equal([34L, 33L, 33L], Solution.Split(100, [1, 1, 1]));

    [Fact]
    public void Weighted() => Assert.Equal([250L, 750L], Solution.Split(1000, [1, 3]));
}
