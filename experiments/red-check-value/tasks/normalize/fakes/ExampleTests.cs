// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void CollapsesAndLowers() => Assert.Equal("hello world", Solution.Normalize("  Hello   World "));

    [Fact]
    public void TabsAndNewlines() => Assert.Equal("a b c", Solution.Normalize("A\tB\nC"));
}
