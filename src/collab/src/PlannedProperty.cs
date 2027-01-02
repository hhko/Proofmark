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

    /// <summary>부를 때마다 새로 정해지는 값(난수, 새 GUID, 시각)을 볼 수 있다. 제품과 상관없이 가끔 실패할 수 있으므로, 원래 코드와 틀린 코드를 번갈아 거듭 불러 가린다(Q683).</summary>
    Varies = 8,

    /// <summary>바뀔 수 있는 정적 상태에 닿는다. 다른 property와 나란히 돌면 서로를 볼 수 있다.</summary>
    Shares = 16,

    /// <summary>테스트 코드가 기다리는 시간의 한도를 스스로 둘 수 있다: 시계를 읽거나 시간의 길이를 넘긴다. 틀린 코드에서는 그 한도까지 기다린 뒤에야 단언에 닿는다.</summary>
    Limits = 32,
}

/// <summary>앱 하나의 계획.</summary>
internal sealed record PlannedApp(IReadOnlyList<PlannedProperty> Properties);

/// <summary>
/// property 하나: 있는 어셈블리, 메서드의 토큰, 닿을 수 있는 것, 본문이 곧장 부르는 제품 메서드(어셈블리마다 MethodDef의 행 번호). ID가 없으면 하나로 정할 수 없는 메서드(인자를 받거나 제네릭)다.
/// </summary>
internal sealed record PlannedProperty(string? Id, string Assembly, int Token, PropertyReach Reach, IReadOnlyDictionary<string, IReadOnlyList<int>> Calls)
{
    /// <summary>있는 어셈블리의 빌드(MVID). 엔진이 결과와 목록에 적은 빌드와 잇는다.</summary>
    public Guid Build { get; init; }

    /// <summary>
    /// 틀린 코드로 돌리지 않는 까닭. null이면 고른 것이다: 계산만 하고(<see cref="PropertyReach.Closed"/>), 그 메서드만 불러도 되고(<see cref="PropertyReach.Direct"/>), 시간과 순서를 볼 수 없고(<see cref="PropertyReach.Timed"/>가 아님, Q674), 프로세스마다 하나로 정해지는 값을 볼 수 없다(Q683).
    /// 사용자에게 보이는 글이고 동사로 시작한다. 갈래(닿는 것, 메서드만 부를 수 없는 모양, 시간, 차례)마다 처음 찾은 것을 하나씩 준다.
    /// </summary>
    public string? LeftOut { get; init; }
}
