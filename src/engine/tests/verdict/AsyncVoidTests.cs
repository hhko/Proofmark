using System.Text.Json;
using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// 정적 검사가 보지 못한 async void(Q428)를 사용자가 보는 길 그대로 잰다. 제품 코드의 async void를 property 본문이 부르면, 엔진은 그
/// property를 단언이 아닌 실패로 끝낸다. 같은 사례에서 단언이 실패해도 red가 아니므로 report --record는 red 기록을 쓰지 않고, 구현한 뒤의
/// 통과는 증명 아님이다. 결과 파일의 outcome은 failed, assertion은 false다.
/// 제품의 async void는 던지지 않는다. 엔진이 잡기 전에는 던지는 async void가 테스트 호스트를 죽이기 때문이다(엔진 테스트 AsyncVoidBodyTests).
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class AsyncVoidTests
{
    /// <summary>stub과, 알림을 async void로 보내는 제품 코드. 알림은 property가 보지 못하는 곳에서 끝난다.</summary>
    const string StubWithAsyncVoid = "public static async void Notify(int total) => await Task.Yield();\n    " + Stub;

    /// <summary>구현과, 알림을 동기로 보내는 제품 코드. property 본문은 그대로다.</summary>
    const string ImplWithoutAsyncVoid = "public static void Notify(int total) { }\n    " + Impl;

    const string NotifyingBody = """
        d =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                var total = Product.Add(a, b);
                Product.Notify(total);
                Assert.AreEqual(a + b, total);
            }
        """;

    [TestMethod]
    public void Async_void_in_the_red_run_gives_no_red_so_green_is_not_proven() => WithRepository((results, project) =>
    {
        using (var red = Of(StubWithAsyncVoid, (SumId, NotifyingBody)))
        {
            var failure = red.RunInto(results.FullName)[SumId] as PropertyFailedException;
            Assert.IsNotNull(failure, "Precondition: the red run fails.");
            Assert.Contains("async void", failure.Message, failure.Message);

            var result = ResultOf(results, SumId);
            Assert.AreEqual("failed", result.GetProperty("outcome").GetString(), result.ToString());
            Assert.IsFalse(result.TryGetProperty("assertion", out var assertion) && assertion.GetBoolean(), $"An async void failure is not an assertion: {result}");

            var run = Report(results.FullName, project.FullName, Record);
            Assert.AreEqual(1, run.ExitCode, $"{run.Stdout}\n{run.Stderr}");
        }

        Assert.IsEmpty(RecordFiles(project), "A failure from a run that started async void was recorded as red.");
        using var green = Of(ImplWithoutAsyncVoid, (SumId, NotifyingBody));
        var greenRun = Green(green, results, project);

        Assert.AreEqual(NotProven, greenRun.Verdict(SumId), greenRun.Stdout);
        Assert.AreEqual(2, greenRun.ExitCode);
    });

    /// <summary>같은 빌드의 property 가운데 async void를 시작한 것만 실패한다. 다른 property의 단언 실패는 그대로 red다.</summary>
    [TestMethod]
    public void Only_the_property_that_starts_async_void_loses_its_red() => WithRepository((results, project) =>
    {
        using (var red = Of(StubWithAsyncVoid, (SumId, NotifyingBody), (OtherId, SumBody)))
        {
            var outcomes = red.RunInto(results.FullName, parallelism: 2);
            Assert.IsInstanceOfType<PropertyFailedException>(outcomes[SumId], "Precondition: the notifying property fails.");
            Assert.IsInstanceOfType<PropertyFailedException>(outcomes[OtherId], "Precondition: the plain property fails on the stub.");
            Assert.AreEqual(1, Report(results.FullName, project.FullName, Record).ExitCode);
        }

        CollectionAssert.AreEquivalent(new[] { OtherId }, Records(project).Keys.ToList());
    });

    /// <summary>결과 폴더에서 property 하나의 결과 파일(*.result.json, 안의 id로 찾는다)을 읽는다.</summary>
    static JsonElement ResultOf(DirectoryInfo results, string id)
    {
        List<JsonElement> found = [];
        foreach (var file in results.GetFiles("*.result.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
            if (document.RootElement.GetProperty("id").GetString() == id) found.Add(document.RootElement.Clone());
        }

        Assert.HasCount(1, found, $"Result files for {id} in [{string.Join(", ", results.GetFiles().Select(f => f.Name))}]");
        return found[0];
    }
}
