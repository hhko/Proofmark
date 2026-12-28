using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// 보인 사례와 stub의 거부(#226). stub 실행이 보인 사례를 재현 토큰으로 혼자 다시 돌려도 거부 판정이 같다. 구현의 Validate는 늘 ArgumentException을
/// 던져 통과하고, stub은 금액이 500을 넘으면 NotImplementedException을 던진다. 500 이하는 아무것도 던지지 않아 단언이 거부하고, 500을 넘으면 단언이
/// NotImplementedException을 잡아 실패한다(거부 아님). 두 실패의 예외 형식은 같다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ShrinkRedTests
{
    const int Count = 8;

    const string Product = "public static void Validate(int amount) => throw new ArgumentException(nameof(amount));";

    const string StubProduct = "public static void Validate(int amount) { if (amount > 500) throw new NotImplementedException(); }";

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
        var rejections = Enumerable.Range(0, Count).Select(i => run.StubsOf(IdOf(i)).Rejected).ToArray();
        Assert.Contains(1, rejections, "Precondition: some property rejects the stub.\n" + run.Stdout);
        Assert.Contains(0, rejections, "Precondition: some property does not reject the stub.\n" + run.Stdout);

        List<string> wrong = [];
        for (var i = 0; i < Count; i++)
        {
            var id = IdOf(i);
            var rejected = rejections[i] == 1;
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
