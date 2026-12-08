// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void MergesOverlappingAndTouching() =>
        Assert.Equal([(1, 6), (8, 10)], Solution.Merge([(1, 3), (2, 6), (8, 10)]));

    [Fact]
    public void MergesAdjacent() => Assert.Equal([(1, 4)], Solution.Merge([(1, 2), (3, 4)]));
}
