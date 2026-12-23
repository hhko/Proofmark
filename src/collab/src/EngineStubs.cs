namespace Proofmark.Cli;

/// <summary>
/// 엔진 stub 하나(용어집 Engine stub, `ADR draft-evidence-by-rejection`). 제품 어셈블리 묶음 전체에서 사용자가 쓴 메서드 본문을 한 방식으로 바꾼 틀린 코드다.
/// <see cref="Name"/>은 묶음 안에서 유일한 이름(<see cref="EngineStubs.Default"/>, <see cref="EngineStubs.Negative"/>)이고 리포트에 그대로 나온다.
/// <see cref="Assemblies"/>는 본문을 바꾼 제품 어셈블리이고, 받은 제품과 같은 순서, 같은 어셈블리 이름이다.
/// </summary>
internal sealed record EngineStub(string Name, IReadOnlyList<StubbedAssembly> Assemblies);

/// <summary>본문을 바꾼 제품 어셈블리 하나. <see cref="Name"/>은 단순 이름(AssemblyName.Name)이고 <see cref="Image"/>는 PE 바이트다.</summary>
internal sealed record StubbedAssembly(string Name, byte[] Image);

/// <summary>
/// 판정마다 제품 IL에서 엔진 stub 묶음을 만든다(`ADR draft-evidence-by-rejection`의 "틀린 코드는 판정마다 만든다"). 같은 바이트에서는 늘 같은 묶음, 같은 바이트다.
/// stub은 CLI가 만들므로 런타임 엔진의 AOT 원칙(`ADR 0012`)에 닿지 않는다.
/// 초안 밖 가정(테스트 에이전트, #226):
/// <list type="bullet">
/// <item>묶음은 방식마다 stub 하나다: <see cref="Default"/>(모든 본문이 기본값을 돌려준다)와 <see cref="Negative"/>(부호 있는 수는 -1, 나머지는 기본값).
/// 한 stub이 제품 어셈블리 모두를 함께 바꾼다. 순서는 default, negative다.</item>
/// <item>negative가 default와 같은 코드면(부호 있는 수를 돌려주는 메서드가 없으면) 묶음에 넣지 않는다. 바꿀 본문이 하나도 없으면 묶음은 비고, 빈 묶음으로는 증명되지 않는다.</item>
/// <item>바꾸는 것: 사용자가 쓴 메서드, 연산자, 속성 접근자, 인터페이스의 기본 구현, 제네릭 메서드. Task와 ValueTask(제네릭 포함)는 기본값이나 -1로 이미 끝난 작업을,
/// void는 아무것도 하지 않고 끝나는 본문을 돌려준다. out 인자는 기본값이다.</item>
/// <item>바꾸지 않는 것: 생성자와 정적 생성자(테스트가 만든 상태를 지킨다), 컴파일러가 만든 멤버(자동 속성 접근자, record의 Equals, GetHashCode, ToString 등, 상태 기계),
/// 본문이 없는 메서드(abstract, extern).</item>
/// <item>어셈블리 이름, 버전, 형식과 메서드의 서명은 그대로라 테스트 어셈블리를 다시 빌드하지 않고 바꿔 넣을 수 있다.</item>
/// </list>
/// </summary>
internal static class EngineStubs
{
    /// <summary>모든 본문이 반환 형식의 기본값을 돌려주는 stub의 이름.</summary>
    public const string Default = "default";

    /// <summary>부호 있는 수(sbyte, short, int, long, nint, float, double, decimal과 그 Nullable, Task, ValueTask)는 -1을, 나머지는 기본값을 돌려주는 stub의 이름.</summary>
    public const string Negative = "negative";

    /// <summary>제품 어셈블리 <paramref name="product"/>(PE 바이트)에서 stub 묶음을 만든다. 같은 바이트면 늘 같은 이름, 같은 순서, 같은 바이트다.</summary>
    public static IReadOnlyList<EngineStub> Of(IReadOnlyList<byte[]> product) => throw new NotImplementedException();
}
