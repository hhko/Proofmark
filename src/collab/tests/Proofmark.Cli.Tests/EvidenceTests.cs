using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 무엇을 증거로 세는가(Q384). 엔진은 결과 파일마다 빌드(테스트 어셈블리의 MVID)를 적고, 생성된 전체 ID 목록도 결과 폴더에 쓴다.
/// CLI는 ID 목록과 같은 빌드의 결과만 증거로 센다. 목록에 있는데 같은 빌드의 결과가 없으면 남은 작업(2)이다. 같은 빌드의 이전
/// 실행 결과는 센다(같은 코드와 seed는 같은 판정이므로 필터한 실행이 증거를 지우지 않는다). 다른 빌드의 결과는 세지 않는다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EvidenceTests
{
    const string P = "Sample.Evidence.P";
    const string Q = "Sample.Evidence.Q";

    static readonly Spec PassingP = new(P, Passes);
    static readonly Spec PassingQ = new(Q, Passes);

    /// <summary>(a) 목록에 있지만 이번에 돌지 않아 결과가 없는 property는 남은 작업이고, 리포트에 그렇게 보인다.</summary>
    [TestMethod]
    public void Listed_property_without_a_result_is_remaining_work()
    {
        var directory = NewDirectory();
        using var build = Build.Of([PassingP, PassingQ]);
        try
        {
            build.RunInto(directory.FullName, [P]);
            var run = Report(directory.FullName);

            Assert.AreEqual(2, run.ExitCode, run.Stdout);
            Assert.AreEqual("passed", run.Verdict(P));
            Assert.AreEqual(NotRun, run.Verdict(Q));
            CollectionAssert.AreEquivalent((string[])["id", "verdict"], run.Entry(Q).EnumerateObject().Select(p => p.Name).ToList());
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>(c) 같은 빌드의 이전 실행 결과는 센다. P와 Q를 따로 필터해 돌려도 둘 다 증거가 있다.</summary>
    [TestMethod]
    public void Same_build_result_from_an_earlier_filtered_run_counts()
    {
        var directory = NewDirectory();
        using var build = Build.Of([PassingP, PassingQ]);
        try
        {
            build.RunInto(directory.FullName, [P]);
            build.RunInto(directory.FullName, [Q]);
            var run = Report(directory.FullName);

            Assert.AreEqual(0, run.ExitCode, run.Stdout);
            Assert.AreEqual("passed", run.Verdict(P));
            Assert.AreEqual("passed", run.Verdict(Q));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// (b) 옛 빌드의 결과는 세지 않는다. 옛 빌드에서 실패했던 P를 새 빌드에서 돌리지 않으면, P는 실패(1)도 통과도 아닌 남은 작업이다.
    /// 옛 빌드에서 통과했던 P도 마찬가지다. 그렇지 않으면 지금 코드에서 실패하는 property가 지난 통과로 초록을 낸다.
    /// </summary>
    [TestMethod]
    [DataRow(Throws, DisplayName = "old build failed")]
    [DataRow(Passes, DisplayName = "old build passed")]
    public void Result_from_an_older_build_does_not_count(string oldBody)
    {
        var directory = NewDirectory();
        try
        {
            using (var old = Build.Of([new(P, oldBody), PassingQ], note: "old"))
                old.RunInto(directory.FullName);
            using var current = Build.Of([new(P, Throws), PassingQ], note: "current");
            current.RunInto(directory.FullName, [Q]);
            var run = Report(directory.FullName);

            Assert.AreEqual(NotRun, run.Verdict(P), run.Stdout);
            Assert.AreEqual("passed", run.Verdict(Q));
            Assert.AreEqual(2, run.ExitCode);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// (d) 목록에 없는 ID의 결과는 증거가 아니다. 리포트에 싣지 않고 판정을 바꾸지 않는다. 옛 빌드에만 있던 property(지운 property)와,
    /// 생성기를 거치지 않고 돈 property가 그렇다.
    /// </summary>
    [TestMethod]
    public void Result_for_an_ID_outside_the_list_is_ignored()
    {
        var directory = NewDirectory();
        try
        {
            using (var old = Build.Of([PassingP, new("Sample.Evidence.Removed", Throws)], note: "old"))
                old.RunInto(directory.FullName);
            using var current = Build.Of([PassingP], note: "current");
            current.RunInto(directory.FullName);
            WithVariable(ResultsVariable, directory.FullName, () =>
                Assert.ThrowsExactly<PropertyFailedException>(() => PropertyEntry.Check("Sample.Evidence.Unlisted", _ => throw new InvalidOperationException("unlisted"), null)));

            var run = Report(directory.FullName);

            CollectionAssert.AreEqual((string[])[P], run.Ids, run.Stdout);
            Assert.AreEqual(0, run.ExitCode);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// (e) 두 테스트 어셈블리가 한 폴더에 쓰면 목록은 어셈블리마다 따로이고, 리포트는 둘을 합친다. 한 어셈블리를 다시 빌드해도
    /// 다른 어셈블리의 증거는 그대로 센다.
    /// </summary>
    [TestMethod]
    public void Two_assemblies_in_one_folder_are_judged_each_by_its_own_build()
    {
        var directory = NewDirectory();
        using var second = Build.Of([PassingQ], "SecondTests");
        try
        {
            using (var first = Build.Of([PassingP], "FirstTests", note: "old"))
                first.RunInto(directory.FullName);
            second.RunInto(directory.FullName);
            var bothBuilt = Report(directory.FullName);

            using var rebuilt = Build.Of([PassingP, new("Sample.Evidence.New", Passes)], "FirstTests", note: "current");
            rebuilt.RunInto(directory.FullName, ["Sample.Evidence.New"]);
            var afterRebuild = Report(directory.FullName);

            Assert.AreEqual(0, bothBuilt.ExitCode, bothBuilt.Stdout);
            CollectionAssert.AreEqual((string[])[P, Q], bothBuilt.Ids);
            Assert.AreEqual(NotRun, afterRebuild.Verdict(P), afterRebuild.Stdout);
            Assert.AreEqual("passed", afterRebuild.Verdict(Q), "A rebuild of FirstTests must not void the evidence of SecondTests.");
            Assert.AreEqual("passed", afterRebuild.Verdict("Sample.Evidence.New"));
            Assert.AreEqual(2, afterRebuild.ExitCode);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// (e) 두 어셈블리가 같은 ID를 쓰면 리포트의 키가 겹쳐 어느 증거인지 알 수 없다. 판정 코드(0, 1, 2)가 아닌 오류로 멈추고 그 ID를 알린다.
    /// </summary>
    [TestMethod]
    public void Same_ID_in_two_assemblies_is_an_error_naming_the_ID()
    {
        var directory = NewDirectory();
        using var first = Build.Of([PassingP], "FirstTests");
        using var second = Build.Of([new(P, Throws)], "SecondTests");
        try
        {
            first.RunInto(directory.FullName);
            second.RunInto(directory.FullName);
            var run = Report(directory.FullName);

            Assert.IsFalse(run.ExitCode is 0 or 1 or 2, $"exit code {run.ExitCode}");
            StringAssert.Contains(run.Stderr, P);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>PROOFMARK_RESULTS가 없으면 테스트 어셈블리 옆(AppContext.BaseDirectory)의 proofmark/ 폴더에 결과와 ID 목록을 쓴다.</summary>
    [TestMethod]
    public void Without_the_variable_results_go_to_proofmark_next_to_the_test_assembly()
    {
        var folder = new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "proofmark"));
        Delete(folder);
        using var build = Build.Of([PassingP, PassingQ]);
        try
        {
            WithVariable(ResultsVariable, null, () => Assert.IsNull(build.Run(P)));
            folder.Refresh();
            Assert.IsTrue(folder.Exists, folder.FullName);
            var run = Report(folder.FullName);

            Assert.AreEqual("passed", run.Verdict(P), run.Stdout);
            Assert.AreEqual(NotRun, run.Verdict(Q), "The ID list must be written there too.");
        }
        finally
        {
            Delete(folder);
        }
    }
}
