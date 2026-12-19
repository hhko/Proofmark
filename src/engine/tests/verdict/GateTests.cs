using Proofmark.Cli.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// 관문 끄기(`ADR draft-evidence-record`): 사용자에게 열린 스위치이고, 사례 연구 하니스가 2층(`ADR 0018`)을 잴 때 쓴다. 관문을 끈 실행은
/// 리포트에 '관문 꺼짐'을 남기고, 어떤 property도 증명됨으로 판정하지 않으며, 종료 코드 2로 끝난다.
/// 초안 밖 가정(#52): 스위치는 report의 --no-gates이고, 리포트의 맨 위 필드 "gates": "off"로 남는다.
/// Q403: 관문을 끈 실행에 실패(거부 포함)가 있으면 1, 없으면 2다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class GateTests
{
    /// <summary>유효한 red 기록과 green이 있어 관문을 켜면 증명됨(0)인 같은 결과도, 관문을 끄면 증명됨이 아니고 2다.</summary>
    [TestMethod]
    public void Gates_off_proves_nothing_and_exits_2() => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            Red(red, results, project);
        using var green = Of(Impl, (SumId, SumBody));
        var gated = Green(green, results, project);
        Assert.AreEqual(Proven, gated.Verdict(SumId), "Precondition: with the gates on, the same results are proven.\n" + gated.Stdout);

        var off = Report(results.FullName, project.FullName, "--no-gates");

        Assert.AreEqual("off", off.Root.TryGetProperty("gates", out var gates) ? gates.GetString() : null, off.Stdout);
        Assert.IsFalse(off.Properties.Any(p => p.GetProperty("verdict").GetString() == Proven), off.Stdout);
        Assert.AreEqual(2, off.ExitCode, off.Stderr);
    });

    /// <summary>
    /// 관문을 꺼도 실패는 실패이고, 검사 0회는 거부다. 관문 끄기가 실패를 숨기면 2층 측정이 다른 PBT 패키지보다 너그러워진다.
    /// Q403: 실패가 있으면 관문을 꺼도 1이다.
    /// </summary>
    [TestMethod]
    public void Gates_off_keeps_failures_and_rejections() => WithRepository((results, project) =>
    {
        const string Empty = "Sample.Verdict.Empty";
        using var build = Of(Stub, (SumId, SumBody), (Empty, "d => d.Draw(Gen.Int(0, 9).Where(_ => false))"));
        build.RunInto(results.FullName);

        var off = Report(results.FullName, project.FullName, "--no-gates");

        Assert.AreEqual("failed", off.Verdict(SumId), off.Stdout);
        Assert.AreEqual(Rejected, off.Verdict(Empty), off.Stdout);
        Assert.AreEqual(1, off.ExitCode, off.Stderr);
    });

    /// <summary>Q403: 거부만 있어도 실패이므로 1이다.</summary>
    [TestMethod]
    public void Gates_off_with_only_a_rejection_exits_1() => WithRepository((results, project) =>
    {
        const string Empty = "Sample.Verdict.Empty";
        using var build = Of(Impl, (SumId, SumBody), (Empty, "d => d.Draw(Gen.Int(0, 9).Where(_ => false))"));
        build.RunInto(results.FullName);

        var off = Report(results.FullName, project.FullName, "--no-gates");

        Assert.AreEqual(Rejected, off.Verdict(Empty), off.Stdout);
        Assert.AreEqual(1, off.ExitCode, off.Stderr);
    });

    /// <summary>테스트 프로젝트 없이 관문을 끈 report도 2다. 하니스가 기록 없이 돌려도 0이 나오지 않는다.</summary>
    [TestMethod]
    public void Gates_off_without_a_project_exits_2() => WithRepository((results, _) =>
    {
        using var green = Of(Impl, (SumId, SumBody));
        green.RunInto(results.FullName);

        var off = RunCli("report", "--results", results.FullName, "--no-gates", "--session", Session);

        Assert.AreEqual("off", off.Root.TryGetProperty("gates", out var gates) ? gates.GetString() : null, off.Stdout);
        Assert.AreNotEqual(Proven, off.Verdict(SumId));
        Assert.AreEqual(2, off.ExitCode, off.Stderr);
    });
}
