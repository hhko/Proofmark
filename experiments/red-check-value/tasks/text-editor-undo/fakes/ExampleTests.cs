// proofmark-canary-7f3c9e21-red-check-value
// LLM 없는 시험 실행용: 요구사항 예시만 확인하는 약한 테스트(stub에서는 실패한다).
namespace Kata.Tests;

public sealed class ExampleTests
{
    [Fact]
    public void UndoInsert()
    {
        var e = new Editor();
        e.Insert(0, "abc");
        e.Insert(3, "d");
        Assert.Equal("abcd", e.Text);
        Assert.True(e.Undo());
        Assert.Equal("abc", e.Text);
    }

    [Fact]
    public void RedoDelete()
    {
        var e = new Editor();
        e.Insert(0, "ab");
        e.Delete(0, 1);
        e.Undo();
        Assert.True(e.Redo());
        Assert.Equal("b", e.Text);
    }
}
