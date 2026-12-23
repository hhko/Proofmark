using Proofmark.Cli.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// [Covers]와 증명(#89, #226). [Covers]는 본문의 뜻을 바꾸지 않으므로 stub의 거부와 증명에 닿지 않는다. 리포트는 그 빌드의 [Covers]를 싣는다.
/// 요구사항 리비전이 오른 연결을 다시 검토하게 하는 일은 0.4.0의 analyzer(outdated)와 추적 리포트가 맡는다(`ADR 0022`).
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class CoversTests
{
    static string Covered(params string[] covers) =>
        string.Concat(covers.Select(c => $"    [Covers(\"{c}\")]\n")) + Member(0, SumId, SumBody);

    static string[]? CoversOf(CliRun run, string id) =>
        run.Entry(id).TryGetProperty("covers", out var covers) ? [.. covers.EnumerateArray().Select(c => c.GetString()!)] : null;

    /// <summary>[Covers]가 있든 없든, 몇 개든 통과하고 stub을 모두 거부하면 증명됨이고, 리포트는 그 빌드의 [Covers]를 서수 순으로 싣는다.</summary>
    [TestMethod]
    [DataRow("none", "")]
    [DataRow("one", "req~sum~1")]
    [DataRow("two", "req~total~1 req~sum~1")]
    public void Covers_do_not_change_the_proof_and_the_report_shows_them(string name, string covers) => WithRepository((results, project) =>
    {
        var linked = covers.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        using var built = Compile(Impl, Covered(linked), SumId);

        var run = Proved(built, results, project);

        Assert.AreEqual(Proven, run.Verdict(SumId), $"{name}: [Covers] changed the proof.\n{run.Stdout}");
        Assert.AreEqual((2, 2), run.StubsOf(SumId), name);
        Assert.AreEqual(0, run.ExitCode, name);
        var expected = linked.Length == 0 ? null : linked.Order(StringComparer.Ordinal).ToArray();
        CollectionAssert.AreEqual(expected, CoversOf(run, SumId), $"{name}: the report shows the covers of the build.\n{run.Stdout}");
    });

    /// <summary>[Covers]가 없으면 증명된 항목의 필드는 id, verdict, stubs, 검사한 수(inputs), 단언에 닿았는지(assertions)뿐이다(#157).</summary>
    [TestMethod]
    public void Without_covers_the_entry_holds_only_the_verdict_and_what_backs_it() => WithRepository((results, project) =>
    {
        using var built = Compile(Impl, Covered(), SumId);

        var run = Proved(built, results, project);

        Assert.AreEqual(Proven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual(0, run.ExitCode);
        CollectionAssert.AreEqual((string[])["id", "verdict", "stubs", "inputs", "assertions"], run.FieldsOf(SumId), run.Stdout);
    });
}
