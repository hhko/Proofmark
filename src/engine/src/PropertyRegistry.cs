using System.ComponentModel;
using System.Globalization;

namespace Proofmark;

/// <summary>
/// 소스 생성기가 만든 코드가 property ID를 등록하는 곳. 사용자가 부르지 않는다.
/// 생성된 코드는 모듈 초기화 때 부르므로, 어셈블리 여럿이 동시에 등록할 수 있다.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class PropertyRegistry
{
    static readonly Lock Gate = new();
    static readonly Dictionary<(string FileName, string Member), List<(int FirstLine, int LastLine, string Id)>> ByCaller = [];
    static readonly SortedSet<string> AllIds = [with(StringComparer.Ordinal)];

    /// <summary>파일 이름과 메서드 이름, 메서드가 차지하는 줄의 범위에 있는 property의 ID를 등록한다.</summary>
    public static void Register(string fileName, string member, int firstLine, int lastLine, string propertyId)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentException.ThrowIfNullOrEmpty(member);
        ArgumentException.ThrowIfNullOrEmpty(propertyId);
        lock (Gate)
        {
            if (!ByCaller.TryGetValue((fileName, member), out var ranges)) ByCaller[(fileName, member)] = ranges = [];
            ranges.Add((firstLine, lastLine, propertyId));
            AllIds.Add(propertyId);
        }
    }

    /// <summary>등록된 모든 property ID, 서수 순.</summary>
    internal static IReadOnlyCollection<string> Ids
    {
        get
        {
            lock (Gate) return [.. AllIds];
        }
    }

    /// <summary>
    /// 호출 정보(파일 이름, 메서드 이름, 줄)에 맞는 property ID. 없으면 null.
    /// 후보가 둘 이상이면 고르지 않고 멈춘다. 생성기는 한 컴파일 안의 겹침만 빌드 오류(PMG001)로 막으므로,
    /// 테스트 어셈블리 둘이 폴더만 다르고 이름이 같은 파일에서 겹치게 등록할 수 있다. 다른 property의 seed로 돌고
    /// 그 이름으로 증거를 남기는 것보다 멈추는 편이 낫다.
    /// </summary>
    internal static string? Find(string fileName, string member, int line)
    {
        List<string> candidates;
        lock (Gate)
        {
            if (!ByCaller.TryGetValue((fileName, member), out var ranges)) return null;
            candidates = [.. ranges.Where(r => r.FirstLine <= line && line <= r.LastLine).Select(r => r.Id).Distinct().Order(StringComparer.Ordinal)];
        }

        return candidates.Count switch
        {
            0 => null,
            1 => candidates[0],
            _ => throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"Prop.Check was called from {member} ({fileName}, line {line}), which matches {candidates.Count} properties: {string.Join(", ", candidates)}. They are in files with the same name in different test projects. Rename one file or method, or move it to other lines."))
        };
    }
}
