// proofmark-canary-7f3c9e21-red-check-value
namespace Kata;

public sealed class Editor
{
    public string Text => default!;

    public void Insert(int position, string text) { }

    public void Delete(int position, int length) { }

    public bool Undo() => default;

    public bool Redo() => default;
}
