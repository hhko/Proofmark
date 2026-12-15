using System.ComponentModel;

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

    /// <summary>호출 정보(파일 이름, 메서드 이름, 줄)에 맞는 property ID. 없으면 null.</summary>
    internal static string? Find(string fileName, string member, int line)
    {
        lock (Gate)
        {
            return ByCaller.TryGetValue((fileName, member), out var ranges)
                ? ranges.Where(r => r.FirstLine <= line && line <= r.LastLine).Select(r => r.Id).FirstOrDefault()
                : null;
        }
    }
}
