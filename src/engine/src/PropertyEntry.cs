using System.ComponentModel;

namespace Proofmark;

/// <summary>
/// 생성된 인터셉터가 부르는 진입점. 생성된 코드만 부른다. 사용자는 [Proposition] 메서드 안에서 <see cref="Prop"/>를 부르고,
/// 소스 생성기가 그 호출을 가로채 컴파일할 때 정한 property ID와 함께 이 메서드로 보낸다.
/// 생성된 코드는 사용자 어셈블리에 있으므로 엔진의 internal 멤버를 부를 수 없어 공개하되 숨긴다.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class PropertyEntry
{
    /// <summary>생성된 코드만 부른다. 주어진 property ID로 동기 본문을 검사한다.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Check(string propertyId, Action<Drawer> body, PropertyOptions? options) =>
        Prop.Check(propertyId, body, options);

    /// <summary>생성된 코드만 부른다. 주어진 property ID로 async 본문을 검사한다.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Task CheckAsync(string propertyId, Func<Drawer, CancellationToken, Task> body, PropertyOptions? options, CancellationToken cancellationToken) =>
        Prop.CheckAsync(propertyId, body, options, cancellationToken);
}
