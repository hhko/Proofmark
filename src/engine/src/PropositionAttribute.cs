namespace Proofmark;

/// <summary>
/// 이 메서드가 property임을 표시한다. 안에서 <see cref="Prop.Check"/>를 한 번 부른다.
/// 소스 생성기가 이 표시에서 property ID를 만든다(`ADR draft-engine-entry`, `ADR draft-product-identifiers`).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class PropositionAttribute : Attribute
{
    /// <summary>
    /// 생성기가 만드는 ID(네임스페이스를 포함한 형식 이름과 메서드 이름) 대신 쓸 ID. 이름을 바꿔도 회귀 기억과 red 기록이
    /// 이 property를 계속 가리키게 할 때 쓴다.
    /// </summary>
    public string? Id { get; init; }
}
