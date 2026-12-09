// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void HoldBlocksOthers()
    {
        var m = new SeatMap(2);
        Assert.True(m.Hold(1, "u", 0));
        Assert.False(m.Hold(1, "v", 10));
        Assert.Equal(1, m.FreeCount(10));
    }

    [Fact]
    public void ConfirmedCannotBeReleased()
    {
        var m = new SeatMap(1);
        Assert.True(m.Hold(1, "u", 0));
        Assert.True(m.Confirm(1, "u", 100));
        Assert.False(m.Release(1, "u", 200));
    }
}
