using System.Globalization;
using System.Text;

namespace Proofmark;

/// <summary>
/// 참조한, property가 있는 라이브러리의 빌드 하나: 이름, 빌드 표지, property ID(서수 순), [Requirement]가 있는 property마다 요구사항 ID.
/// 컴파일할 때 생성기가 라이브러리의 메타데이터에서 옮긴 것이라, 라이브러리를 불러오지 않아도 안다(Q505). 표지는 이름이 같은 두 빌드를 가른다.
/// </summary>
internal sealed record ReferencedLibrary(string Assembly, string Variant, IReadOnlyList<string> Ids, IReadOnlyList<(string Id, IReadOnlyList<string> Covers)> Covers)
{
    /// <summary>생성기의 LibraryBlocks가 쓴 블록을 읽는다. 형식은 그쪽에 적는다. 테스트 어셈블리를 불러오는 중이므로 모양이 달라도 던지지 않고 읽히는 만큼 읽는다.</summary>
    public static ReferencedLibrary Parse(string block)
    {
        var lines = block.Split('\n');
        List<string> ids = [];
        List<(string Id, IReadOnlyList<string> Covers)> covers = [];
        List<string>? last = null;
        foreach (var line in lines.Skip(2))
        {
            if (!line.StartsWith('\t'))
            {
                ids.Add(Unescape(line));
                last = null;
            }
            else if (ids.Count > 0)
            {
                if (last is null) covers.Add((ids[^1], last = []));
                last.Add(Unescape(line[1..]));
            }
        }

        return new(Unescape(lines[0]), lines.Length > 1 ? Unescape(lines[1]) : string.Empty, ids, covers);
    }

    static string Unescape(string value)
    {
        if (!value.Contains('\\')) return value;
        var text = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 1 < value.Length && value[i + 1] == '\\')
            {
                text.Append('\\');
                i++;
            }
            else if (value[i] == '\\' && i + 5 < value.Length && value[i + 1] == 'u'
                && ushort.TryParse(value.AsSpan(i + 2, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
            {
                text.Append((char)code);
                i += 5;
            }
            else
            {
                text.Append(value[i]);
            }
        }

        return text.ToString();
    }
}
