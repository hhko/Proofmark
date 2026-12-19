namespace Proofmark;

/// <summary>Marks a method as a property; its body must call <c>Prop.Check</c> or <c>Prop.CheckAsync</c> exactly once.</summary>
/// <remarks>
/// 이 메서드가 property임을 표시한다. 안에서 <see cref="Prop.Check"/>를 한 번 부른다.
/// 소스 생성기가 이 표시에서 property ID를 만든다(`ADR draft-engine-entry`, `ADR 0022`).
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class PropositionAttribute : Attribute
{
    /// <summary>An explicit property ID to use instead of the generated one, which is built from the namespace, type and method names and so changes when they do.</summary>
    /// <remarks>
    /// 생성기가 만드는 ID(네임스페이스를 포함한 형식 이름과 메서드 이름) 대신 쓸 ID. 이름을 바꿔도 회귀 기억과 red 기록이
    /// 이 property를 계속 가리키게 할 때 쓴다.
    /// </remarks>
    public string? Id { get; init; }
}
