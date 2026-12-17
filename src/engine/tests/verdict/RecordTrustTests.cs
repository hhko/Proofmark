using System.Text;
using System.Text.Json.Nodes;
using Proofmark.Cli.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// 어떤 red 기록을 믿는가. 커밋된 기록은 병합 충돌, 잘린 파일, 다른 버전의 형식, 손으로 옮긴 파일로 망가질 수 있다. 망가진 기록은
/// 증명하지 않고, 조용히 건너뛰지도 않고 그 파일을 알린다(회귀 기억과 같은 형식 검사, `ADR draft-evidence-record`의 결과).
/// 유효한 기록이 있어도 이번 실행의 통과가 없으면(돌지 않음, 취소) 증명됨이 아니다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RecordTrustTests
{
    /// <summary>
    /// 유효한 red를 얻은 뒤 기록 파일을 망가뜨리고 green을 돌린다. 증명됨이 되면 안 되고, 0으로 끝나지 않으며, 그 파일 이름을 알린다.
    /// </summary>
    [TestMethod]
    [DataRow("truncated")]
    [DataRow("empty")]
    [DataRow("merge conflict")]
    [DataRow("unknown format version")]
    [DataRow("no code hash")]
    [DataRow("no replay token")]
    [DataRow("ID of another property")]
    public void Damaged_record_proves_nothing_and_is_named(string damage) => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            Red(red, results, project);
        var file = RecordOf(project, SumId).File;
        var text = File.ReadAllText(file.FullName);
        File.WriteAllText(file.FullName, damage switch
        {
            "truncated" => text[..(text.Length / 2)],
            "empty" => "",
            "merge conflict" => $"<<<<<<< HEAD\n{text}=======\n{text.Replace("\"format\"", "\"format\" ", StringComparison.Ordinal)}>>>>>>> other\n",
            "unknown format version" => Edit(text, json => json["format"] = 999),
            "no code hash" => Edit(text, json => json.Remove("codeHash")),
            "no replay token" => Edit(text, json => json.Remove("replay")),
            "ID of another property" => Edit(text, json => json["id"] = OtherId),
            _ => throw new ArgumentOutOfRangeException(nameof(damage)),
        }, new UTF8Encoding(false));

        using var green = Of(Impl, (SumId, SumBody));
        var run = Green(green, results, project);

        Assert.AreNotEqual(0, run.ExitCode, $"{damage}:\n{run.Stdout}\n{run.Stderr}");
        if (run.Stdout.Length > 0) Assert.AreNotEqual(Proven, run.Verdict(SumId), $"{damage}:\n{run.Stdout}");
        StringAssert.Contains(run.Stderr, file.Name, damage);
    });

    static string Edit(string text, Action<JsonObject> change)
    {
        var json = JsonNode.Parse(text)!.AsObject();
        change(json);
        return json.ToJsonString() + "\n";
    }

    /// <summary>
    /// 유효한 기록이 있어도 증거는 이번 실행의 통과뿐이다(Q387). 이번에 돌지 않았거나 취소된 property는 증명됨이 아니고 남은 작업(2)이다.
    /// red와 그 뒤의 실행은 같은 빌드라서 본문 해시가 같다.
    /// </summary>
    [TestMethod]
    public void Valid_record_does_not_prove_a_property_that_did_not_finish_in_this_run() => WithRepository((results, project) =>
    {
        const string Id = "Sample.Verdict.Async";
        using var build = Build.Of(
        [
            new(Id, """
                (d, _) =>
                {
                    d.Draw(Gen.Int(0, 10));
                    if (Hooks.Seed is null) Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail("refuted before the implementation");
                    if (++Hooks.Cases == 3) Hooks.Cancel.Cancel();
                    return Task.CompletedTask;
                }
                """, Async: true),
            new(OtherId, PassingBody),
        ]);
        Assert.IsInstanceOfType<PropertyFailedException>(build.RunInto(results.FullName, [Id])[Id], "Precondition: the red run fails.");
        Report(results.FullName, project.FullName, Record);
        Assert.IsTrue(Records(project).ContainsKey(Id), "Precondition: the red run wrote a record.");

        using var cancelled = build.Rerun();
        cancelled.SetHook("Seed", (ulong?)1);
        Assert.IsInstanceOfType<OperationCanceledException>(cancelled.RunInto(results.FullName)[Id], "Precondition: the run is cancelled.");
        var afterCancel = Report(results.FullName, project.FullName);

        using var filtered = build.Rerun();
        filtered.RunInto(results.FullName, [OtherId]);
        var afterFilter = Report(results.FullName, project.FullName);

        Assert.AreEqual("cancelled", afterCancel.Verdict(Id), afterCancel.Stdout);
        Assert.AreEqual(2, afterCancel.ExitCode);
        Assert.AreEqual(NotRun, afterFilter.Verdict(Id), afterFilter.Stdout);
        Assert.AreEqual(2, afterFilter.ExitCode);
    });

    /// <summary>유효한 기록이 있는 property가 이번 실행에서 실패하면 실패(1)이고, 기록은 그대로다.</summary>
    [TestMethod]
    public void Failure_after_a_valid_record_is_a_failure_and_keeps_the_record() => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            Red(red, results, project);
        var before = File.ReadAllBytes(RecordOf(project, SumId).File.FullName);

        using var broken = Of("public static int Add(int a, int b) => a - b;", (SumId, SumBody));
        broken.RunInto(results.FullName);
        var run = Report(results.FullName, project.FullName, Record);

        Assert.AreEqual("failed", run.Verdict(SumId), run.Stdout);
        Assert.AreEqual(1, run.ExitCode);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(RecordOf(project, SumId).File.FullName));
    });
}
