using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// 축소(#54)와 red 기록. 엔진은 처음 실패한 사례가 아니라 줄인 사례를 보이므로, 그 실패가 단언으로 반증된 것인가(red)도 줄인 사례의 것이어야
/// 한다. 처음 사례에서 본 것(그 사례에서 던져진 NotImplementedException)을 줄인 사례의 예외와 섞으면, 기록의 토큰을 다시 돌린 결과와 red 판정이
/// 어긋난다. 여기서는 금액이 50을 넘으면 NotImplementedException을 던지는 stub을 Assert.ThrowsExactly로 검사한다. 50 이하는 아무것도 던지지
/// 않아 단언으로 반증되고(red), 50을 넘으면 단언이 NotImplementedException을 잡아 실패한다(red 아님). 두 실패의 예외 형식은 같다.
/// 초안 밖 가정(테스트 에이전트, #54): 축소가 red인 실패와 red가 아닌 실패를 같은 실패로 보는지는 정하지 않는다. 어느 쪽이든 red 기록은 보인
/// 사례를 재현 토큰으로 혼자 다시 돌렸을 때의 판정과 같다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ShrinkRedTests
{
    const int Count = 8;

    const string Product = "public static void Validate(int amount) { if (amount > 50) throw new NotImplementedException(); }";

    /// <summary>property마다 사례에서 뽑은 금액을 순서대로 남긴다.</summary>
    const string HooksSource = """

        public static class Hooks
        {
            public static readonly System.Collections.Generic.List<int>[] Seen = Make();

            static System.Collections.Generic.List<int>[] Make()
            {
                var lists = new System.Collections.Generic.List<int>[8];
                for (var i = 0; i < lists.Length; i++) lists[i] = new System.Collections.Generic.List<int>();
                return lists;
            }
        }
        """;

    static string IdOf(int index) => $"Sample.Verdict.ShrinkRed.S{index}";

    [TestMethod]
    public void Red_record_agrees_with_a_replay_of_the_shown_case() => WithRepository((results, project) =>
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

        var failures = Red(build, results, project);
        var seen = build.Hook<List<int>[]>("Seen");
        Assert.IsTrue(seen.Any(amounts => amounts[0] > 50),
            "Precondition: some property first fails where the stub throws NotImplementedException, so shrinking can cross into the red cases.");
        var recorded = Records(project).Keys.ToHashSet(StringComparer.Ordinal);

        List<string> wrong = [];
        for (var i = 0; i < Count; i++)
        {
            var id = IdOf(i);
            var replayRed = false;
            WithRepository((replayResults, replayProject) =>
            {
                using var replay = build.Rerun();
                Exception? outcome = null;
                WithVariable("PROOFMARK_REPLAY", failures[id].ReplayToken, () => outcome = replay.RunInto(replayResults.FullName, [id])[id]);
                Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"Precondition: replaying the token of {id} fails.");
                Report(replayResults.FullName, replayProject.FullName, Record);
                replayRed = Records(replayProject).ContainsKey(id);
            });

            if (replayRed != recorded.Contains(id))
                wrong.Add($"{id}: the run recorded red={recorded.Contains(id)}, the replay of its token gives red={replayRed} (first amount {seen[i][0]}).\n{failures[id].Message}");
        }

        Assert.IsEmpty(wrong, string.Join("\n", wrong));
    });
}
