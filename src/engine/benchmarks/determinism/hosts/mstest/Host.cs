global using HostTestAttribute = Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute;

namespace Proofmark.Benchmarks.Determinism.Hosts;

[TestClass]
public sealed partial class Arithmetic;

[TestClass]
public sealed partial class Collections;

[TestClass]
public sealed partial class Composition;

/// <summary>모음의 단언과 취소 토큰. MSTest의 단언 예외로 반증한다. 취소는 테스트 시간 제한이 없으므로 없다.</summary>
static class Claim
{
    public static CancellationToken Cancellation => CancellationToken.None;

    public static void That(bool condition, string claim) => Assert.IsTrue(condition, claim);
}
