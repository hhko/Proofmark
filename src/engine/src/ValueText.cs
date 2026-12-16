using System.Collections;
using System.Globalization;
using System.Text;

namespace Proofmark;

/// <summary>
/// 반례의 값을 글자로 쓴다. 문화권과 관계없이 같은 글자가 나오도록 고정 문화권으로 쓴다. 사용자 형식의 ToString(레코드가 decimal을
/// 쓰는 경우 등)도 현재 문화권을 읽으므로, 쓰는 동안 이 스레드의 문화권을 고정 문화권으로 바꿨다가 되돌린다.
/// 리스트 같은 컬렉션은 형식 이름이 아니라 원소로 쓴다. 짝이 없는 서로게이트는 U+FFFD로 바꿔 어느 UTF-8 파일에도 쓸 수 있게 한다.
/// 엔진은 값을 뽑는 순간 글자로 만들므로, 그 값을 소비하거나 끝나지 않을 수 있는 일은 하지 않는다. 그래서 원소를 쓰는 것은 개수가 정해진
/// 컬렉션(<see cref="ICollection"/>, 참조 형식 원소의 <see cref="IReadOnlyCollection{T}"/>)뿐이다. 그 밖의 열거형(지연 시퀀스, 한 번만
/// 열거할 수 있는 시퀀스, 무한 시퀀스)은 열거하지 않고 "&lt;sequence, not enumerated&gt;"로 쓴다. 형식 이름은 쓰지 않는다(Q393). 지연 시퀀스의
/// 형식은 런타임 내부의 반복기라 그 이름이 런타임 버전마다 달라질 수 있다.
/// </summary>
internal static class ValueText
{
    public static string Of(object? value)
    {
        var (culture, uiCulture) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        try
        {
            return Clean(Show(value));
        }
        catch (Exception error)
        {
            return string.Create(CultureInfo.InvariantCulture, $"<{value?.GetType().FullName}.ToString() threw {error.GetType().FullName}>");
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, uiCulture);
        }
    }

    static string Show(object? value) => value switch
    {
        null => "null",
        string text => text,
        bool flag => flag ? "true" : "false",
        char c => c.ToString(),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        ICollection or IReadOnlyCollection<object?> => "[" + string.Join(", ", ((IEnumerable)value).Cast<object?>().Select(Show)) + "]",
        IEnumerable => "<sequence, not enumerated>",
        _ => value.ToString() ?? "null",
    };

    static string Clean(string text)
    {
        StringBuilder? cleaned = null;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var paired = char.IsHighSurrogate(c) ? i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])
                : !char.IsLowSurrogate(c) || (i > 0 && char.IsHighSurrogate(text[i - 1]));
            if (paired && cleaned is null) continue;
            cleaned ??= new StringBuilder(text, 0, i, text.Length);
            cleaned.Append(paired ? c : '�');
        }

        return cleaned?.ToString() ?? text;
    }
}
