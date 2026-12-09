// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void Valid() => Assert.Empty(Solution.Violations("Abcdefgh12!x", "kim"));

    [Fact]
    public void Short() => Assert.Equal(["length", "upper", "digit", "symbol"], Solution.Violations("short", "kim"));
}
