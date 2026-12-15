using System.ComponentModel;

namespace Proofmark;

/// <summary>소스 생성기가 만든 코드가 property ID를 등록하는 곳. 사용자가 부르지 않는다.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class PropertyRegistry
{
    /// <summary>파일 이름과 메서드 이름, 메서드가 차지하는 줄의 범위에 있는 property의 ID를 등록한다.</summary>
    public static void Register(string fileName, string member, int firstLine, int lastLine, string propertyId) => throw new NotImplementedException();

    /// <summary>등록된 모든 property ID.</summary>
    internal static IReadOnlyCollection<string> Ids => throw new NotImplementedException();

    /// <summary>호출 정보에 맞는 property ID. 없으면 null.</summary>
    internal static string? Find(string fileName, string member, int line) => throw new NotImplementedException();
}
