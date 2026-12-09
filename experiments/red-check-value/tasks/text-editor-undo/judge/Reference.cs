// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public sealed class Editor
{
    sealed record Edit(int Position, string Inserted, string Deleted);

    string _text = "";
    readonly List<Edit> _done = [];
    readonly Stack<Edit> _undone = [];

    public string Text => _text;

    public void Insert(int position, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (position < 0 || position > _text.Length) throw new ArgumentOutOfRangeException(nameof(position));
        if (text.Length == 0) return;
        Record(new Edit(position, text, ""));
    }

    public void Delete(int position, int length)
    {
        if (position < 0 || length < 0 || position + length > _text.Length) throw new ArgumentOutOfRangeException(nameof(position));
        if (length == 0) return;
        Record(new Edit(position, "", _text.Substring(position, length)));
    }

    public bool Undo()
    {
        if (_done.Count == 0) return false;
        var e = _done[^1];
        _done.RemoveAt(_done.Count - 1);
        _text = _text.Remove(e.Position, e.Inserted.Length).Insert(e.Position, e.Deleted);
        _undone.Push(e);
        return true;
    }

    public bool Redo()
    {
        if (!_undone.TryPop(out var e)) return false;
        Apply(e);
        _done.Add(e);
        return true;
    }

    void Record(Edit e)
    {
        Apply(e);
        _done.Add(e);
        if (_done.Count > 5) _done.RemoveAt(0);
        _undone.Clear();
    }

    void Apply(Edit e) => _text = _text.Remove(e.Position, e.Deleted.Length).Insert(e.Position, e.Inserted);
}
