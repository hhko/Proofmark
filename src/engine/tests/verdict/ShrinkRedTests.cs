using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// 축소(#54)와 stub의 거부(#226). 엔진은 처음 실패한 사례가 아니라 줄인 사례를 보이므로, 그 실패가 단언으로 반증된 것인가(거부)도 줄인 사례의
/// 것이어야 한다. 처음 사례에서 본 것(그 사례에서 던져진 NotImplementedException)을 줄인 사례의 예외와 섞으면, 보인 사례의 토큰을 다시 돌린 결과와
/// 거부 판정이 어긋난다. 구현의 Validate는 늘 ArgumentException을 던져 통과하고, stub은 금액이 50을 넘으면 NotImplementedException을 던진다. 50
/// 이하는 아무것도 던지지 않아 단언이 거부하고, 50을 넘으면 단언이 NotImplementedException을 잡아 실패한다(거부 아님). 두 실패의 예외 형식은 같다.
/// 초안 밖 가정(테스트 에이전트, #54): 축소가 거부인 실패와 거부가 아닌 실패를 같은 실패로 보는지는 정하지 않는다. 어느 쪽이든 거부 판정은 보인
/// 사례를 재현 토큰으로 혼자 다시 돌렸을 때의 판정과 같다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ShrinkRedTests
{
    const int Count = 8;

    const string Product = "public static void Validate(int amount) => throw new ArgumentException(nameof(amount));";

    const string StubProduct = "public static void Validate(int amount) { if (amount > 50) throw new NotImplementedException(); }";

    /// <summary>property마다 사례에서 뽑은 금액을 순서대로 남긴다. stub 실행은 테스트 어셈블리를 새 문맥에 불러오므로 AppContext에 둔다.</summary>
    const string HooksSource = """

        public static class Hooks
        {
            public static System.Collections.Generic.List<int>[] Seen => (System.Collections.Generic.List<int>[])AppContext.GetData("proofmark-test-seen")!;
        }
        """;

    static List<int>[] ResetSeen()
    {
        var seen = Enumerable.Range(0, Count).Select(_ => (List<int>)[]).ToArray();
        AppContext.SetData("proofmark-test-seen", seen);
        return seen;
    }

    static string IdOf(int index) => $"Sample.Verdict.ShrinkRed.S{index}";

    [TestMethod]
    public void Stub_rejection_agrees_with_a_replay_of_the_shown_case() => WithRepository((results, project) =>
    {
        var members = string.Concat(Enumerable.Range(0, Count).Select(i => Member(i, IdOf(i), $$"""
            d =>
                {
                    var amount = d.Draw(Gen.Int(0, 1000));
                    Hooks.Seen[{{i}}].Add(amount);
                    Assert.ThrowsExactly<ArgumentException>(() => Product.Validate(amount));
                }
            """, $"new PropertyOptions {{ Seed = {i} }}")));
        using var build = Compile(Product, [(Sample.DefaultPath, Props(members, HooksSource))], [.. Enumerable.Range(0, Count).Select(IdOf)]);
        ResetSeen();
        Pass(build, results);

        var seen = ResetSeen();
        var failures = RunStubs(build, results, [("default", StubProduct)])["default"]
            .ToDictionary(p => p.Key, p => p.Value as PropertyFailedException ?? throw new AssertFailedException($"Precondition: {p.Key} fails on the stub, but it gave {p.Value?.ToString() ?? "a pass"}."));
        var run = Report(results.FullName, project.FullName);
        Assert.IsTrue(seen.Any(amounts => amounts[0] > 50),
            "Precondition: some property first fails where the stub throws NotImplementedException, so shrinking can cross into the rejecting cases.");

        List<string> wrong = [];
        for (var i = 0; i < Count; i++)
        {
            var id = IdOf(i);
            var rejected = run.StubsOf(id).Rejected == 1;
            var replayRejected = false;
            WithRepository((replayResults, replayProject) =>
            {
                ResetSeen();
                Pass(build, replayResults, [id]);
                DeclareStubs(replayResults.FullName, build, "default");
                Exception? outcome = null;
                WithVariable(ReplayVariable, failures[id].ReplayToken, () => outcome = build.RunStubInto(replayResults.FullName, "default", StubImage(StubProduct), [id])[id]);
                Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"Precondition: replaying the token of {id} on the stub fails.");
                replayRejected = Report(replayResults.FullName, replayProject.FullName).StubsOf(id).Rejected == 1;
            });

            if (replayRejected != rejected)
                wrong.Add($"{id}: the run rejected the stub={rejected}, the replay of its token gives {replayRejected} (first amount {seen[i][0]}).\n{failures[id].Message}");
        }

        Assert.IsEmpty(wrong, string.Join("\n", wrong));
    });
}
