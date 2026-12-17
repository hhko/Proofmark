namespace Proofmark;

/// <summary>
/// 이 property가 증명하는 요구사항의 ID(`ADR 0004`의 <c>req~이름~리비전</c>). [Proposition] 메서드에 붙이고, 요구사항마다 하나씩 여러 번 붙일 수 있다.
/// 소스 생성기가 이 표시를 읽어 결과 파일과 리포트의 covers에 싣는다. 0.1.0은 ID를 검사하지 않는다. 없는 ID와 리비전 불일치는
/// 추적 마일스톤의 analyzer가 진단한다(`ADR draft-product-identifiers`).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class CoversAttribute : Attribute
{
    /// <summary>요구사항 ID 하나를 표시한다.</summary>
    public CoversAttribute(string requirement) => throw new NotImplementedException();

    /// <summary>표시한 요구사항 ID. 받은 글자 그대로다.</summary>
    public string Requirement => throw new NotImplementedException();
}
