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

    /// <summary>
    /// #113: 관문을 끈 실행은 증거를 만들지 않으므로 red 기록도 쓰지 않는다. --no-gates와 --record를 함께 주면(순서, --retrofit과 관계없이)
    /// 판정하지 않고 사용법 오류(64)로 끝나며, .proofmark/는 바이트와 수정 시각까지 그대로다. 낡은 기록을 바꿀 실패도, 기록이 없는 실패도 있다.
    /// 표준 오류의 첫 줄(문제를 적는 줄, 사용법 줄 앞)이 두 스위치를 함께 적는다.
    /// 초안 밖 가정(#113): 코드는 다른 사용법 오류와 같은 64이고, 리포트를 쓰지 않으며, --project가 있을 때의 거부만 본다.
    /// </summary>
    [TestMethod]
    [DataRow("--no-gates", "--record", DisplayName = "--no-gates --record")]
    [DataRow("--record", "--no-gates", DisplayName = "--record --no-gates")]
    [DataRow("--no-gates", "--record", "--retrofit", DisplayName = "--no-gates --record --retrofit")]
    [DataRow("--record", "--retrofit", "--no-gates", DisplayName = "--record --retrofit --no-gates")]
    public void Gates_off_with_record_is_a_usage_error_that_writes_no_record(params string[] flags) => WithRepository((results, project) =>
    {
        var changed = SumBody.Replace("Gen.Int(1, 100)", "Gen.Int(1, 50)", StringComparison.Ordinal);
        using (var red = Of(Stub, (SumId, SumBody)))
            Red(red, results, project);
        var folder = Path.Combine(project.FullName, ".proofmark");
        foreach (var file in RecordFiles(project)) File.SetLastWriteTimeUtc(file.FullName, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var before = Snapshot(folder);
        Assert.HasCount(1, RecordFiles(project), "Precondition: the gated red wrote the record.");
        using var failing = Of(Stub, (SumId, changed), (OtherId, SumBody));
        Assert.IsTrue(failing.RunInto(results.FullName).Values.All(o => o is PropertyFailedException), "Precondition: both properties fail.");
        var fresh = NewProject();
        var control = NewProject();
        try
        {
            var run = Report(results.FullName, project.FullName, flags);
            var onFresh = Report(results.FullName, fresh.FullName, flags);

            Assert.AreEqual(64, run.ExitCode, run.Stdout + run.Stderr);
            Assert.AreEqual(string.Empty, run.Stdout, "A refused run writes no report.");
            var problem = run.Stderr.Split('\n')[0];
            StringAssert.Contains(problem, "--no-gates", "The first stderr line names the problem: " + run.Stderr);
            StringAssert.Contains(problem, "--record", "The first stderr line names the problem: " + run.Stderr);
            CollectionAssert.AreEqual(before, Snapshot(folder), "--no-gates --record changed .proofmark/.");
            Assert.AreEqual(64, onFresh.ExitCode, onFresh.Stdout + onFresh.Stderr);
            Assert.IsEmpty(fresh.GetFileSystemInfos(), "--no-gates --record created files in a project that had none.");

            var gated = Report(results.FullName, control.FullName, Record);
            Assert.AreEqual(1, gated.ExitCode, gated.Stderr);
            Assert.HasCount(2, RecordFiles(control), "Control: with the gates on, --record writes both records from the same results.");
        }
        finally
        {
            Delete(fresh);
            Delete(control);
        }
    });

    /// <summary>
    /// #113의 회귀: --record 없이 관문만 끈 report는 그대로다. 테스트 프로젝트를 주고 실패가 있어도 판정하고(관문 꺼짐, 1) 기록을 쓰지 않는다.
    /// --record만 준 실행은 RedRecordTests가 고정한다.
    /// </summary>
    [TestMethod]
    public void Gates_off_alone_still_judges_and_writes_no_record() => WithRepository((results, project) =>
    {
        using var red = Of(Stub, (SumId, SumBody));
        red.RunInto(results.FullName);

        var off = Report(results.FullName, project.FullName, "--no-gates");

        Assert.AreEqual(1, off.ExitCode, off.Stdout + off.Stderr);
        Assert.AreEqual("off", off.Root.TryGetProperty("gates", out var gates) ? gates.GetString() : null, off.Stdout);
        Assert.AreEqual("failed", off.Verdict(SumId), off.Stdout);
        Assert.IsEmpty(project.GetFileSystemInfos(), "A gates-off report without --record wrote into the project.");
    });

    /// <summary>폴더 아래 모든 항목의 상대 경로, 수정 시각, 바이트. 폴더가 없으면 빈 목록이다.</summary>
    static List<string> Snapshot(string folder) =>
        !Directory.Exists(folder)
            ? []
            :
            [
                .. new DirectoryInfo(folder).GetFileSystemInfos("*", SearchOption.AllDirectories)
                    .OrderBy(f => f.FullName, StringComparer.Ordinal)
                    .Select(f => $"{Path.GetRelativePath(folder, f.FullName)}|{f.LastWriteTimeUtc.Ticks}|{(f is FileInfo file ? Convert.ToHexString(File.ReadAllBytes(file.FullName)) : "dir")}"),
            ];
}
