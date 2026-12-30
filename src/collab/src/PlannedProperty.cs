namespace Proofmark.Cli;

/// <summary>property의 코드가 닿을 수 있는 것. CLI가 IL에서 가리고, 가리지 못한 것은 닿는다고 본다.</summary>
[Flags]
internal enum PropertyReach
{
    None = 0,

    /// <summary>값과 제품과 제 어셈블리만 쓴다. 앱의 어셈블리를 새로 불러온 곳에서 돌려도 같다.</summary>
    Closed = 1,

    /// <summary>테스트 프레임워크 없이, 새 인스턴스로 그 메서드만 불러도 된다.</summary>
    Direct = 2,

    /// <summary>테스트 코드가 시간을 볼 수 있다. 틀린 답이 아니라 늦어진 것 때문에 실패할 수 있다.</summary>
    Timed = 4,

    /// <summary>돌 때마다 다른 값(난수, 시각, 해시, 주소)을 볼 수 있다. 제품과 상관없이 가끔 실패할 수 있다.</summary>
    Varies = 8,

    /// <summary>바뀔 수 있는 정적 상태에 닿는다. 다른 property와 나란히 돌면 서로를 볼 수 있다.</summary>
    Shares = 16,

    /// <summary>테스트 코드가 기다리는 시간의 한도를 스스로 둘 수 있다: 시계를 읽거나 시간의 길이를 넘긴다. 틀린 코드에서는 그 한도까지 기다린 뒤에야 단언에 닿는다.</summary>
    Limits = 32,
}

/// <summary>제품 어셈블리 하나의 메서드 수와, 값이 아니라 물건(서비스 모음, DB 문맥, 호스트)을 돌려주는 메서드들, 가진 것을 놓는 메서드들(파일을 닫기, 서버를 멈추기). 메서드는 MethodDef의 행 번호다.</summary>
internal sealed record PlannedProduct(int Methods, IReadOnlyList<int> Objects, IReadOnlyList<int> Ends);

/// <summary>
/// property 하나: 있는 어셈블리, 메서드의 토큰, 닿을 수 있는 것, 본문이 곧장 부르는 제품 메서드(어셈블리마다 행 번호). ID가 없으면 하나로 정할 수 없는 메서드(인자를 받거나 제네릭)이고,
/// 부르는 것만 첫 틀린 코드에 든다.
/// </summary>
/// <param name="Tests">프레임워크가 이 메서드를 부르는 이름들. 물려준 메서드는 물려받은 클래스마다 하나다.</param>
internal sealed record PlannedProperty(string? Id, string Assembly, int Token, PropertyReach Reach, IReadOnlyDictionary<string, IReadOnlyList<int>> Calls, IReadOnlyList<TestName> Tests);

/// <summary>테스트 하나의 이름. <paramref name="Class"/>는 네임스페이스를 뺀 것이고, 안쪽 클래스는 <c>Outer+Inner</c>, 제네릭 클래스는 <c>Name`1</c>이다.</summary>
internal readonly record struct TestName(string Namespace, string Class, string Method);
