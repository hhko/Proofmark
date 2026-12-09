// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void FormatsThousands() => Assert.Equal("1,234.56", Solution.Format(123456));

    [Fact]
    public void ParsesThousands() => Assert.Equal(100000, Solution.Parse("1,000.00"));
}
