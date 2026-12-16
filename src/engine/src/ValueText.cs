using System.Collections;
using System.Globalization;
using System.Text;

namespace Proofmark;

/// <summary>
/// 반례의 값을 글자로 쓴다. 문화권과 관계없이 같은 글자가 나오도록 고정 문화권으로 쓴다. 사용자 형식의 ToString(레코드가 decimal을
/// 쓰는 경우 등)도 현재 문화권을 읽으므로, 쓰는 동안 이 스레드의 문화권을 고정 문화권으로 바꿨다가 되돌린다.
/// 리스트 같은 열거형은 형식 이름이 아니라 원소로 쓴다. 짝이 없는 서로게이트는 U+FFFD로 바꿔 어느 UTF-8 파일에도 쓸 수 있게 한다.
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
        IEnumerable items => "[" + string.Join(", ", items.Cast<object?>().Select(Show)) + "]",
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
