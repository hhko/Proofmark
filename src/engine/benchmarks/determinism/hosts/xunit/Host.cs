global using HostTestAttribute = Xunit.FactAttribute;

namespace Proofmark.Benchmarks.Determinism.Hosts;

/// <summary>모음의 단언과 취소 토큰. xUnit의 단언 예외로 반증한다.</summary>
static class Claim
{
    public static CancellationToken Cancellation => Xunit.TestContext.Current.CancellationToken;

    public static void That(bool condition, string claim) => Xunit.Assert.True(condition, claim);
}
