using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 빈 결과 파일(PR #216). 엔진은 새 목록이나 결과 파일의 이름을 먼저 빈 파일로 잡고 그 위에 내용을 바꿔 넣는다. 그 사이에 프로세스가 죽으면 빈 파일이 남는다.
/// <list type="bullet">
/// <item>앞서 죽은 세션이 남긴 빈 파일은 뒤 세션의 판정을 막지 않고 증거도 아니다. proofmark test는 호출마다 새 세션을 열고, 다른 세션의 파일은 그 세션의 증거가
/// 아니다. 리포트(표준 출력)와 종료 코드는 그 빈 파일이 없을 때와 같다.</item>
/// <item>이번 세션의 빈 파일은 무엇이 사라졌는지 모르는 것이므로 리포트는 판정하지 않는다(65). 표준 오류가 그 파일을 이른다.</item>
/// </list>
/// 작업대는 세션을 손으로 정하고 proofmark test의 판정(<see cref="Harness.Judge"/>)을 받는다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EmptyResultFileTests
{
    const string Id = "Sample.Empty.Holds";
    const string Assembly = "Empty.Tests";
    const string Crashed = "crashed earlier";
    const string Current = "judged now";

    const string OldResult = "a result of the property";
    const string OldList = "the list of the same assembly";
    const string OldListElsewhere = "the list of an assembly that did not run";

    /// <summary>앞서 죽은 세션이 남긴 빈 파일. 이번 세션의 판정은 그 파일이 없을 때와 같다.</summary>
    [TestMethod]
    [DataRow(OldResult)]
    [DataRow(OldList)]
    [DataRow(OldListElsewhere)]
    public void Empty_file_of_an_earlier_session_changes_nothing(string left)
    {
        var results = NewDirectory();
        try
        {
            var empty = Path.Combine(results.FullName, left switch
            {
                OldResult => ResultFormat.FileName(Id, Crashed, 1, ResultFormat.ResultSuffix),
                OldList => ResultFormat.FileName(Assembly, Crashed, 1, ResultFormat.ListSuffix),
                _ => ResultFormat.FileName("Gone.Tests", Crashed, 1, ResultFormat.ListSuffix),
            });
            File.WriteAllBytes(empty, []);
            using (var build = Build.Of([new(Id, Passes)], Assembly))
                WithVariable(SessionVariable, Current, () => Assert.IsNull(build.RunInto(results.FullName)[Id], "Precondition: the property passes."));

            var with = Judge("--results", results.FullName, "--session", Current);
            File.Delete(empty);
            var without = Judge("--results", results.FullName, "--session", Current);

            Assert.AreNotEqual(ExitCodes.BadResults, with.ExitCode, "An empty file of another session does not stop this session's judgement.\n" + with.Stderr);
            Assert.AreEqual(without.ExitCode, with.ExitCode, with.Stderr);
            Assert.AreEqual(without.Stdout, with.Stdout, "An empty file of another session is not evidence and changes no verdict.");
            Assert.AreEqual(NotProven, with.Verdict(Id), with.Stdout);
        }
        finally
        {
            Delete(results);
        }
    }

    /// <summary>이번 세션의 빈 파일(이름만 잡고 죽은 쓰기). 리포트는 판정하지 않고 65로 끝나며, 표준 오류가 그 파일을 이른다.</summary>
    [TestMethod]
    [DataRow(ResultFormat.ResultSuffix, DisplayName = "an empty result file")]
    [DataRow(ResultFormat.ListSuffix, DisplayName = "an empty list file")]
    public void Empty_file_of_this_session_stops_the_judgement(string suffix)
    {
        var results = NewDirectory();
        try
        {
            using (var build = Build.Of([new(Id, Passes)], Assembly))
                WithVariable(SessionVariable, Current, () => Assert.IsNull(build.RunInto(results.FullName)[Id], "Precondition: the property passes."));
            var empty = ResultFormat.FileName(suffix == ResultFormat.ListSuffix ? Assembly : Id, Current, 2, suffix);
            Assert.IsFalse(File.Exists(Path.Combine(results.FullName, empty)), "Precondition: the empty file takes the next number.");
            File.WriteAllBytes(Path.Combine(results.FullName, empty), []);

            var run = Judge("--results", results.FullName, "--session", Current);

            Assert.AreEqual(ExitCodes.BadResults, run.ExitCode, run.Stdout + run.Stderr);
            Assert.AreEqual(string.Empty, run.Stdout, "No report when a file of this session cannot be read.");
            StringAssert.Contains(run.Stderr, empty, "The error names the empty file.");
        }
        finally
        {
            Delete(results);
        }
    }
}
