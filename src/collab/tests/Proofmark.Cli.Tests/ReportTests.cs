using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// JSON 리포트: 실행 결과는 JSON 문서 하나이고, 결정적인 값(property ID, 판정, 최소 반례, 예외 형식 이름, 재현 토큰, 실패 서명)만 담는다.
/// 예외 메시지, 스택, 시각, 머신의 경로, 빌드의 MVID는 담지 않는다(`ADR draft-engine-entry`, `ADR draft-product-identifiers`).
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ReportTests
{
    [TestMethod]
    public void Report_is_one_JSON_document_with_one_entry_per_property_sorted_by_ID()
    {
        var run = MixedReport();

        var ids = run.Ids;
        CollectionAssert.AreEquivalent(MixedVerdicts.Keys.ToList(), ids, run.Stdout);
        CollectionAssert.AreEqual(ids.Order(StringComparer.Ordinal).ToList(), ids, "Entries are sorted by ordinal ID, so no culture changes the order.");
    }

    /// <summary>대소문자만 다르거나 유니코드 정규화만 다른 ID, 파일 이름에 쓸 수 없는 ID도 서로 섞이지 않고 제 판정을 받는다.</summary>
    [TestMethod]
    public void Every_property_keeps_its_own_verdict_even_when_IDs_collide_as_file_names()
    {
        var run = MixedReport();

        foreach (var (id, verdict) in MixedVerdicts) Assert.AreEqual(verdict, run.Verdict(id), id);
    }

    [TestMethod]
    public void Entries_hold_only_deterministic_fields()
    {
        var run = MixedReport();

        foreach (var entry in run.Properties)
        {
            var id = entry.GetProperty("id").GetString()!;
            List<string> fields = [.. entry.EnumerateObject().Select(p => p.Name)];
            CollectionAssert.IsSubsetOf(fields, AllowedFields.ToList(), $"{id}: {string.Join(", ", fields)}");
            if (MixedVerdicts[id] == NotProven) CollectionAssert.AreEquivalent((string[])["id", "verdict", "red"], fields, id);
        }
    }

    /// <summary>실패 항목은 최소 반례, 예외 형식 이름, 재현 토큰, 실패 서명을 담고, 그 값은 테스트 프레임워크가 받은 예외의 것과 같다.</summary>
    [TestMethod]
    public void Failure_entry_matches_the_exception_the_test_framework_saw()
    {
        var directory = NewDirectory();
        try
        {
            RunMixed(directory.FullName);
            var failure = Mixed.A.Fail("Sample.Report.Failing")!;
            var entry = Report(directory.FullName).Entry("Sample.Report.Failing");

            Assert.AreEqual("failed", entry.GetProperty("verdict").GetString());
            Assert.AreEqual(typeof(InvalidOperationException).FullName, entry.GetProperty("exception").GetString());
            Assert.AreEqual(failure.ReplayToken, entry.GetProperty("replay").GetString());
            Assert.AreEqual(failure.Signature, entry.GetProperty("signature").GetString());
            Assert.AreEqual(JsonValueKind.Array, entry.GetProperty("counterexample").ValueKind);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>검사한 사례가 없어 실패한 property에는 다시 만들 반례가 없다.</summary>
    [TestMethod]
    public void Failure_without_a_checked_case_has_no_counterexample_or_token()
    {
        var entry = MixedReport().Entry("Sample.Report.NothingChecked");

        Assert.AreEqual(Rejected, entry.GetProperty("verdict").GetString());
        Assert.IsFalse(entry.TryGetProperty("replay", out _));
        Assert.IsFalse(entry.TryGetProperty("counterexample", out _));
    }

    /// <summary>예외 메시지는 OS 언어로 번역되고 스택에는 머신의 경로가 들어가므로 리포트에 두지 않는다. MVID는 빌드마다 달라 두지 않는다.</summary>
    [TestMethod]
    public void Report_holds_no_message_stack_time_machine_path_or_build_ID()
    {
        var directory = NewDirectory();
        try
        {
            RunMixed(directory.FullName);
            var run = Report(directory.FullName);
            // 원문과, JSON 이스케이프(백슬래시, \u)를 푼 문자열 값 모두에서 찾는다.
            List<string> texts = [run.Stdout, .. Strings(run.Root)];

            List<string> forbidden =
            [
                "MESSAGE-MARKER", "   at ", ".cs:line", directory.FullName, Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar), Environment.CurrentDirectory,
                AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),
                RuntimeInformation.OSDescription, RuntimeInformation.FrameworkDescription, RuntimeInformation.RuntimeIdentifier,
                Mixed.A.Mvid.ToString("D"), Mixed.A.Mvid.ToString("N"), Mixed.B.Mvid.ToString("D"), Mixed.B.Mvid.ToString("N"), "MixedA", "MixedB",
            ];
            if (Environment.MachineName.Length >= 4) forbidden.Add(Environment.MachineName);
            foreach (var value in forbidden)
                Assert.IsFalse(texts.Any(t => t.Contains(value, StringComparison.OrdinalIgnoreCase)), $"The report contains [{value}]:\n{run.Stdout}");
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>JSON 값 안의 모든 문자열: 속성 이름과 문자열 값.</summary>
    static IEnumerable<string> Strings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(p => (IEnumerable<string>)[p.Name, .. Strings(p.Value)]),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Strings),
        JsonValueKind.String => [element.GetString()!],
        _ => [],
    };

    /// <summary>ID는 사람과 에이전트가 리포트에서 그대로 찾는다. '+'(중첩 형식)나 한글을 \u 이스케이프로 바꾸지 않는다.</summary>
    [TestMethod]
    public void IDs_appear_verbatim_and_round_trip()
    {
        var run = MixedReport();

        StringAssert.Contains(run.Stdout, "Sample.Report.주문+총액");
        StringAssert.Contains(run.Stdout, "Sample.Report.Outer+Inner.M`1(System.Int32,System.String[])");
        foreach (var id in MixedVerdicts.Keys) CollectionAssert.Contains(run.Ids, id);
    }

    /// <summary>
    /// 최소 반례는 property 본문이 바로 뽑은 값마다 하나씩, 뽑은 순서대로다. 값은 문화권과 관계없이 같은 글자로 쓰고,
    /// 리스트는 형식 이름이 아니라 원소로 보인다.
    /// </summary>
    [TestMethod]
    public void Counterexample_lists_each_top_level_draw_in_invariant_form()
    {
        var directory = NewDirectory();
        using var build = Build.Of([new("Sample.Report.Counterexample", """
            d =>
            {
                var big = d.Draw(Gen.Int(1_000_000, 1_999_999));
                var price = d.Draw(Gen.Int(1, 99).Select(c => c + 0.5m));
                Hooks.Drawn.Clear();
                Hooks.Drawn.Add(big.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Hooks.Drawn.Add(price.ToString(System.Globalization.CultureInfo.InvariantCulture));
                d.Draw(Gen.List(Gen.Int(0, 9), 3, 3));
                throw new InvalidOperationException("always");
            }
            """)]);
        try
        {
            var report = WithCulture("de-DE", () =>
            {
                build.RunInto(directory.FullName);
                return Report(directory.FullName);
            });

            List<string> counterexample = [.. report.Entry("Sample.Report.Counterexample").GetProperty("counterexample").EnumerateArray().Select(v => v.GetString()!)];
            var drawn = build.Hook<List<string>>("Drawn");

            Assert.HasCount(3, counterexample, report.Stdout);
            Assert.AreEqual(drawn[0], counterexample[0]);
            Assert.AreEqual(drawn[1], counterexample[1]);
            Assert.IsFalse(counterexample[2].Contains("System.Collections", StringComparison.Ordinal), counterexample[2]);
        }
        finally
        {
            Delete(directory);
        }
    }

    const string Explorable = """d => Hooks.Drawn.Add(d.Draw(Gen.Int(0, 1_000_000)).ToString(System.Globalization.CultureInfo.InvariantCulture))""";
    const string ExploreUnlessSeeded = "new PropertyOptions { Seed = Hooks.Seed, Explore = Hooks.Seed is null }";

    /// <summary>
    /// 무작위 탐색은 실행마다 seed가 다르므로, 통과해도 쓴 seed를 남긴다. 64비트 seed가 JSON 숫자로 정밀도를 잃지 않게 문자열로 쓴다.
    /// 같은 property를 다시 돌리면 마지막 실행의 seed가 남는다.
    /// </summary>
    [TestMethod]
    public void Explored_run_records_the_seed_of_its_last_run()
    {
        var directory = NewDirectory();
        var scratch = NewDirectory();
        using var build = Build.Of([new("Sample.Report.Explored", Explorable, ExploreUnlessSeeded)]);
        try
        {
            build.RunInto(directory.FullName);
            build.Hook<List<string>>("Drawn").Clear();
            build.RunInto(directory.FullName);
            List<string> last = [.. build.Hook<List<string>>("Drawn")];
            var seed = Report(directory.FullName).Entry("Sample.Report.Explored").GetProperty("seed");

            Assert.AreEqual(JsonValueKind.String, seed.ValueKind);
            build.Hook<List<string>>("Drawn").Clear();
            build.SetHook("Seed", ulong.Parse(seed.GetString()!, CultureInfo.InvariantCulture));
            build.RunInto(scratch.FullName);
            CollectionAssert.AreEqual(last, build.Hook<List<string>>("Drawn"));
        }
        finally
        {
            Delete(directory);
            Delete(scratch);
        }
    }

    // ---- 낡은 토큰 ----

    /// <summary>원래 빌드에서 property가 실패해 남긴 토큰.</summary>
    static string TokenOf(string id, string body)
    {
        var scratch = NewDirectory();
        using var build = Build.Of([new(id, body)], note: "before");
        try
        {
            var failure = build.RunInto(scratch.FullName)[id] as PropertyFailedException;
            Assert.IsNotNull(failure, $"{id} must fail to give a token.");
            return failure.ReplayToken!;
        }
        finally
        {
            Delete(scratch);
        }
    }

    /// <summary>바뀐 빌드에서 토큰을 환경 변수로 주고 돌린다.</summary>
    static (Exception? Outcome, CliRun Run) Replay(string id, string body, string token)
    {
        var directory = NewDirectory();
        using var build = Build.Of([new(id, body)], note: "after");
        try
        {
            Exception? outcome = null;
            WithVariable(ReplayVariable, token, () => outcome = build.RunInto(directory.FullName)[id]);
            return (outcome, Report(directory.FullName));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>생성기가 바뀌어 기록이 맞지 않는 세 경우: 기록이 모자람, 기록이 남음, 기록된 값이 지금의 범위를 넘음.</summary>
    [TestMethod]
    [DataRow("draws more than recorded",
        """d => { if (d.Draw(Gen.Int(0, 9)) >= 5) throw new InvalidOperationException("too big"); }""",
        "d => { d.Draw(Gen.Int(0, 9)); d.Draw(Gen.Int(0, 9)); }")]
    [DataRow("draws less than recorded",
        """d => { var x = d.Draw(Gen.Int(0, 9)); d.Draw(Gen.Int(0, 9)); if (x >= 5) throw new InvalidOperationException("too big"); }""",
        "d => d.Draw(Gen.Int(0, 9))")]
    [DataRow("recorded value is out of the new range",
        """d => { if (d.Draw(Gen.Int(0, 1000)) >= 900) throw new InvalidOperationException("too big"); }""",
        "d => d.Draw(Gen.Int(0, 100))")]
    public void Stale_token_is_reported_and_leaves_remaining_work(string change, string before, string after)
    {
        var token = TokenOf("Sample.Report.Stale", before);

        var (outcome, run) = Replay("Sample.Report.Stale", after, token);

        Assert.IsNull(outcome, $"{change}: a stale token must not fail the property by itself: {outcome}");
        var entry = run.Entry("Sample.Report.Stale");
        Assert.AreEqual(NotProven, entry.GetProperty("verdict").GetString(), change);
        Assert.IsTrue(entry.TryGetProperty("stale", out var stale) && stale.GetBoolean(), $"{change}:\n{run.Stdout}");
        Assert.AreEqual(2, run.ExitCode, change);
    }

    /// <summary>낡은 토큰 대신 seed로 다시 찾은 실패는 실패다. 새 토큰을 싣고, 낡았다는 표시도 남는다.</summary>
    [TestMethod]
    public void Stale_token_whose_seed_search_fails_reports_the_new_failure()
    {
        var token = TokenOf("Sample.Report.StaleFailing", """d => { if (d.Draw(Gen.Int(0, 9)) >= 5) throw new InvalidOperationException("too big"); }""");

        var (outcome, run) = Replay("Sample.Report.StaleFailing",
            """d => { var x = d.Draw(Gen.Int(0, 9)); d.Draw(Gen.Int(0, 9)); if (x >= 5) throw new InvalidOperationException("too big"); }""", token);

        var failure = outcome as PropertyFailedException;
        Assert.IsNotNull(failure, $"{outcome}");
        var entry = run.Entry("Sample.Report.StaleFailing");
        Assert.AreEqual("failed", entry.GetProperty("verdict").GetString());
        Assert.IsTrue(entry.TryGetProperty("stale", out var stale) && stale.GetBoolean(), run.Stdout);
        Assert.AreEqual(failure.ReplayToken, entry.GetProperty("replay").GetString());
        Assert.AreNotEqual(token, failure.ReplayToken);
        Assert.AreEqual(1, run.ExitCode);
    }

    /// <summary>
    /// Q391: Explore 실행이 찾은 토큰을 재생해 통과하면, 결과와 리포트는 그 seed를 싣는다. 재생은 토큰의 seed로 이어 돌므로, seed가
    /// 없으면 기본 seed로 통과한 것과 구별되지 않고 기본 seed의 실패를 가린다. 기본 seed로 찾은 토큰의 재생은 지금처럼 seed가 없다.
    /// </summary>
    [TestMethod]
    [DataRow(true, DisplayName = "token from an Explore run")]
    [DataRow(false, DisplayName = "token from the default seed")]
    public void Passing_replay_carries_the_token_seed_unless_it_is_the_default(bool explored)
    {
        const string Id = "Sample.Report.ReplayedSeed";
        var scratch = NewDirectory();
        PropertyFailedException? failure;
        try
        {
            using var broken = Build.Of([new(Id, """d => { if (d.Draw(Gen.Int(0, 9)) >= 5) throw new InvalidOperationException("too big"); }""",
                explored ? "new PropertyOptions { Explore = true }" : null)], note: "before");
            failure = broken.RunInto(scratch.FullName)[Id] as PropertyFailedException;
        }
        finally
        {
            Delete(scratch);
        }

        Assert.IsNotNull(failure, "Precondition: the broken property fails and gives a token.");
        var (outcome, run) = Replay(Id, "d => d.Draw(Gen.Int(0, 9))", failure.ReplayToken!);

        Assert.IsNull(outcome, $"{outcome}");
        var entry = run.Entry(Id);
        Assert.AreEqual(NotProven, entry.GetProperty("verdict").GetString(), run.Stdout);
        if (explored) Assert.AreEqual(failure.Seed.ToString(CultureInfo.InvariantCulture), entry.TryGetProperty("seed", out var seed) ? seed.GetString() : null, run.Stdout);
        else Assert.IsFalse(entry.TryGetProperty("seed", out _), run.Stdout);
    }

    /// <summary>기록이 그대로 맞고 버그를 고쳐 통과한 재생은 낡은 것이 아니다.</summary>
    [TestMethod]
    public void Replay_that_fits_and_passes_is_not_stale()
    {
        var token = TokenOf("Sample.Report.Fixed", """d => { if (d.Draw(Gen.Int(0, 9)) >= 5) throw new InvalidOperationException("too big"); }""");

        var (outcome, run) = Replay("Sample.Report.Fixed", "d => d.Draw(Gen.Int(0, 9))", token);

        Assert.IsNull(outcome);
        var entry = run.Entry("Sample.Report.Fixed");
        Assert.AreEqual(NotProven, entry.GetProperty("verdict").GetString());
        Assert.IsFalse(entry.TryGetProperty("stale", out var stale) && stale.GetBoolean());
    }

    /// <summary>취소된 property는 통과도 실패도 아니다. 끝내지 못한 일이므로 남은 작업이다.</summary>
    [TestMethod]
    public void Cancelled_property_is_reported_as_cancelled()
    {
        var directory = NewDirectory();
        using var build = Build.Of([new("Sample.Report.Cancelled",
            "(d, _) => { d.Draw(Gen.Int(0, 10)); if (++Hooks.Cases == 3) Hooks.Cancel.Cancel(); return Task.CompletedTask; }", Async: true)]);
        try
        {
            var outcome = build.RunInto(directory.FullName)["Sample.Report.Cancelled"];
            var run = Report(directory.FullName);

            Assert.IsInstanceOfType<OperationCanceledException>(outcome);
            Assert.AreEqual("cancelled", run.Verdict("Sample.Report.Cancelled"), run.Stdout);
            Assert.AreEqual(2, run.ExitCode);
        }
        finally
        {
            Delete(directory);
        }
    }
}
