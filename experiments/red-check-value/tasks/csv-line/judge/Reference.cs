// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    enum State { FieldStart, Plain, Quoted, QuoteSeen }

    public static IReadOnlyList<string> Parse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        List<string> fields = [];
        var current = new System.Text.StringBuilder();
        var state = State.FieldStart;
        foreach (var c in line)
        {
            switch (state)
            {
                case State.FieldStart when c == '"':
                    state = State.Quoted;
                    break;
                case State.FieldStart or State.Plain when c == ',':
                    fields.Add(current.ToString());
                    current.Clear();
                    state = State.FieldStart;
                    break;
                case State.FieldStart or State.Plain when c == '"':
                    throw new FormatException("quote inside an unquoted field");
                case State.FieldStart or State.Plain:
                    current.Append(c);
                    state = State.Plain;
                    break;
                case State.Quoted when c == '"':
                    state = State.QuoteSeen;
                    break;
                case State.Quoted:
                    current.Append(c);
                    break;
                case State.QuoteSeen when c == '"':
                    current.Append('"');
                    state = State.Quoted;
                    break;
                case State.QuoteSeen when c == ',':
                    fields.Add(current.ToString());
                    current.Clear();
                    state = State.FieldStart;
                    break;
                default:
                    throw new FormatException("text after a closing quote");
            }
        }
        if (state == State.Quoted) throw new FormatException("unterminated quote");
        fields.Add(current.ToString());
        return fields;
    }
}
