namespace Proofmark;

/// <summary>Names a requirement that a <c>[Proposition]</c> method proves, by its requirement ID in the form <c>req~name~revision</c>.</summary>
/// <remarks>
/// 이 property가 증명하는 요구사항의 ID(`ADR 0004`의 <c>req~이름~리비전</c>). [Proposition] 메서드에 붙이고, 요구사항마다 하나씩 여러 번 붙일 수 있다.
/// 소스 생성기가 이 표시를 읽어 결과 파일과 리포트의 covers에 싣는다. 0.1.0은 ID를 검사하지 않는다. 없는 ID와 리비전 불일치는
/// 추적 마일스톤의 analyzer가 진단한다(`ADR 0022`).
/// </remarks>
/// <param name="requirement">요구사항 ID 하나. 받은 글자 그대로 싣는다.</param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class RequirementAttribute(string requirement) : Attribute
{
    /// <summary>The requirement ID, exactly as written in the attribute.</summary>
    /// <remarks>표시한 요구사항 ID. 받은 글자 그대로다.</remarks>
    public string Requirement { get; } = requirement;
}
