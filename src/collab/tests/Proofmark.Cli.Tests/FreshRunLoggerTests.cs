using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 로거가 있는 제품을 틀리게 해도 판정은 같다: 답을 단언하는 것과 적은 줄을 단언하는 것은 거부하고, 부르기만 하는 것은 통과한다. <c>[LoggerMessage]</c>의 생성기가 쓴 메서드는 틀리게 하지 않으므로, 그것이 돈다고 결과가 달라지면 안 된다.
/// 어떤 로거가 골라지는지는 <see cref="ClosedCodeLoggerTests"/>가 본다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunLoggerTests
{
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Wrong_code_is_rejected_through_a_logger()
    {
        using var app = new FreshApp(TestFramework.MSTest, ClosedCodeLoggerTests.Usings + CodeOf(
            ("a answer", Check("Assert.AreEqual(x + 1, new Store.Meter(NullLogger.Instance).Add(x));")),
            ("b lines", Check(ClosedCodeLoggerTests.KeepsLines) + ClosedCodeLoggerTests.Lines),
            ("c weak", Check("_ = new Store.Ledger(NullLoggerFactory.Instance).Add(x);"))),
            added: new AddedAssembly("Counter", TestApps.Compile("Counter", ClosedCodeLoggerTests.Services, generators: TestApps.LoggingGenerators()), IsProduct: true));
        var verdicts = app.Judge();
        AssertVerdict(verdicts, "a answer", Expected.Rejected);
        AssertVerdict(verdicts, "b lines", Expected.Rejected);
        AssertVerdict(verdicts, "c weak", Expected.Both(Unrejected.Passed));
    }
}
