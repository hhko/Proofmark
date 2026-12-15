using System.ComponentModel;

namespace Proofmark;

/// <summary>
/// 소스 생성기가 만든 코드가 property ID를 등록하는 곳. 사용자가 부르지 않는다. 생성된 모듈 초기화가 그 어셈블리의 모든 ID를
/// 등록하므로, 일부 property만 돌린 실행에서도 전체 목록이 있다(stale 판정, `ADR draft-product-identifiers`).
/// 실행할 때 ID를 찾는 데에는 쓰지 않는다. ID는 인터셉터가 호출마다 넘긴다. 어셈블리 여럿이 동시에 등록할 수 있다.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class PropertyRegistry
{
    static readonly Lock Gate = new();
    static readonly SortedSet<string> AllIds = [with(StringComparer.Ordinal)];

    /// <summary>생성된 코드만 부른다. property ID 하나를 전체 목록에 더한다. 같은 ID를 다시 더해도 하나로 남는다.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Register(string propertyId)
    {
        ArgumentException.ThrowIfNullOrEmpty(propertyId);
        lock (Gate) AllIds.Add(propertyId);
    }

    /// <summary>등록된 모든 property ID, 서수 순.</summary>
    internal static IReadOnlyCollection<string> Ids
    {
        get
        {
            lock (Gate) return [.. AllIds];
        }
    }
}
