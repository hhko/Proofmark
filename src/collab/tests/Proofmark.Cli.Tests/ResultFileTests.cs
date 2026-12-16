using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 결과 파일: 엔진이 property마다 하나를 결과 폴더에 남기고, CLI가 모은다(`ADR draft-engine-entry`의 판정 전달).
/// 파일 이름은 ID에서 오지만 ID를 그대로 쓰지 않는다. 대소문자를 무시하는 파일 시스템(Windows, macOS), 유니코드 정규화를 무시하는
/// 파일 시스템(macOS), 파일 이름에 쓸 수 없는 문자, Windows 예약 이름, 255바이트 이름 한도에서도 property마다 따로 남아야 한다
/// (판정이 섞이지 않는지는 ReportTests가 본다).
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ResultFileTests
{
    [TestMethod]
    public void Engine_files_have_portable_names_in_a_folder_it_creates()
    {
        var parent = NewDirectory();
        try
        {
            var directory = Path.Combine(parent.FullName, "not yet created");
            RunMixed(directory, parallelism: 8);

            var files = new DirectoryInfo(directory).GetFiles("*", SearchOption.AllDirectories);

            Assert.IsGreaterThanOrEqualTo(MixedVerdicts.Count, files.Length, string.Join("\n", files.Select(f => f.FullName)));
            foreach (var file in files)
            {
                Assert.AreEqual(directory, file.DirectoryName, file.FullName);
                Assert.IsLessThanOrEqualTo(255, Encoding.UTF8.GetByteCount(file.Name), file.Name);
            }
        }
        finally
        {
            Delete(parent);
        }
    }

    /// <summary>
    /// 같은 property가 동시에 여러 번 돌아도(병렬 호스트의 재시도) 파일을 쓰다 충돌해 예외를 던지지 않고, 읽을 수 있는 결과 하나가 남는다.
    /// ID 목록도 동시에 쓰인다.
    /// </summary>
    [TestMethod]
    public void Same_property_run_concurrently_leaves_one_readable_result()
    {
        var directory = NewDirectory();
        using var build = Build.Of([new("Sample.Files.Concurrent", "d => d.Draw(Gen.List(Gen.Int(0, 1000), 0, 32))")]);
        try
        {
            var outcomes = new Exception?[64];
            WithVariable(ResultsVariable, directory.FullName, () =>
                Parallel.For(0, outcomes.Length, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i => outcomes[i] = build.Run("Sample.Files.Concurrent")));

            Assert.IsTrue(outcomes.All(o => o is null), string.Join("\n", outcomes.OfType<Exception>().Select(e => e.ToString()).Distinct()));
            var run = Report(directory.FullName);
            Assert.AreEqual(0, run.ExitCode, run.Stderr);
            CollectionAssert.AreEqual((string[])["Sample.Files.Concurrent"], run.Ids);
            Assert.AreEqual("passed", run.Verdict("Sample.Files.Concurrent"));
        }
        finally
        {
            Delete(directory);
        }
    }
}
