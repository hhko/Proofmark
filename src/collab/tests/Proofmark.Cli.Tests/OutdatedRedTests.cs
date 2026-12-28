using System.Text.RegularExpressions;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #143: red 기록이 무효(outdated)인 property를 본 사용자가 다음에 할 일을 안다. 구현을 테스트 프로젝트 안에 두면, 구현을 고칠 때마다 property가
/// 닿는 코드가 바뀌어 기록이 무효가 된다(Q406). 이미 red를 기록한 사용자에게 "먼저 red를 기록하라"만 알리면 같은 일을 되풀이해도 증명됨에 닿지 못한다.
/// 무효로 보는 범위, 리포트의 JSON, 판정, 종료 코드는 그대로이고 표준 오류의 안내만 바뀐다(Q472).
/// 안내의 문구는 고정하지 않고, 할 일을 아는 데 필요한 것만 본다(<see cref="RedAdvice"/>). 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class OutdatedRedTests
{
    /// <summary>구현(Order.Add)에 닿는 property 둘과 닿지 않는 property 하나. ID는 망가진 기록의 알림에도 나오므로 안내를 찾는 낱말 outdated를 넣지 않는다.</summary>
    const string Sum = "Sample.Advice.Sum";
    const string Zero = "Sample.Advice.Zero";
    const string Steady = "Sample.Advice.Steady";

    const string Stub = "0";
    const string Impl = "a + b";

    const string SumBody = "d => { var a = d.Draw(Gen.Int(1, 100)); var b = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(a + b, Order.Add(a, b)); }";
    const string ZeroBody = "d => { var a = d.Draw(Gen.Int(1, 100)); Assert.AreEqual(a, Order.Add(a, 0)); }";

    /// <summary>
    /// 이슈의 사례. 구현이 테스트 프로젝트 안에 있어, stub에서 red를 기록하고 구현하면 기록이 무효가 된다. 안내는 왜 무효인지와 할 일을 알리고,
    /// 이미 한 일(구현 전에 red를 기록하라)은 알리지 않는다. 통과한 실행에 --record를 주어도 쓸 red가 없으므로 같은 안내가 나온다.
    /// 안내대로 구현을 다른 프로젝트로 옮겨 stub에서 다시 red를 기록하면(<see cref="RedAdvice.Command"/>), 구현한 뒤 증명됨(0)이고 안내가 사라진다.
    /// </summary>
    [TestMethod]
    [DataRow(false, DisplayName = "report")]
    [DataRow(true, DisplayName = "report --record")]
    public void Outdated_red_says_what_changed_and_what_to_do(bool record) => InRepository((results, project) =>
    {
        string[] flags = record ? ["--record"] : [];
        RecordRed(InTestProject(Stub, (Sum, SumBody)), results, project);

        var run = Judge(InTestProject(Impl, (Sum, SumBody)), results, project, flags);

        RedAdvice.AssertOutdated(run);
        Assert.IsEmpty(RedAdvice.Missing(run), "The red is recorded already, so asking for a first red sends the user around the same loop.\n" + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
        Assert.AreEqual($$"""
            {
              "session": "{{SessionOf(results)}}",
              "properties": [
                {
                  "id": "{{Sum}}",
                  "verdict": "not-proven",
                  "red": "outdated"
                }
              ]
            }

            """.ReplaceLineEndings("\n"), run.Stdout, "Only the advice on the standard error changes.");

        RecordRed(OutsideTestProject(Stub, (Sum, SumBody)), results, project, "--retrofit");
        var proven = Judge(OutsideTestProject(Impl, (Sum, SumBody)), results, project, flags);

        Assert.AreEqual(Proven, proven.Verdict(Sum), "Following the advice must lead to proven.\n" + proven.Stdout);
        Assert.AreEqual(0, proven.ExitCode, proven.Stderr);
        RedAdvice.AssertNone(proven);
    });

    /// <summary>무효인 property가 여럿이어도 안내는 한 번이다(Q410의 안내와 같다). 어느 property인지는 리포트의 red가 알린다.</summary>
    [TestMethod]
    public void Several_outdated_reds_give_one_piece_of_advice() => InRepository((results, project) =>
    {
        RecordRed(InTestProject(Stub, (Sum, SumBody), (Zero, ZeroBody)), results, project);

        var run = Judge(InTestProject(Impl, (Sum, SumBody), (Zero, ZeroBody)), results, project);

        Assert.AreEqual("outdated", RedOf(run, Sum), run.Stdout);
        Assert.AreEqual("outdated", RedOf(run, Zero), run.Stdout);
        RedAdvice.AssertOutdated(run);
        Assert.IsEmpty(RedAdvice.Missing(run), run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 무효와 기록 없음이 섞이면 둘 다 알린다. 하나만 알리면 나머지 property는 안내를 따라 해도 증명됨이 되지 않는다. 리포트의 순서(ID의 서수 순)에서
    /// 어느 쪽이 먼저 와도 같다.
    /// </summary>
    [TestMethod]
    [DataRow("Sample.Advice.A", DisplayName = "the missing one is first in the report")]
    [DataRow("Sample.Advice.Z", DisplayName = "the missing one is last in the report")]
    public void Outdated_and_missing_reds_together_give_both(string unrecorded) => InRepository((results, project) =>
    {
        RecordRed(InTestProject(Stub, (Sum, SumBody)), results, project);

        var run = Judge(InTestProject(Impl, (Sum, SumBody), (unrecorded, Passes)), results, project);

        Assert.AreEqual("outdated", RedOf(run, Sum), run.Stdout);
        Assert.AreEqual("missing", RedOf(run, unrecorded), run.Stdout);
        RedAdvice.AssertOutdated(run);
        RedAdvice.AssertMissing(run);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 구현이 이미 다른 프로젝트에 있어도 property를 고치면 기록은 무효가 된다. 그때도 안내가 맞아야 한다: 바뀐 것은 구현이 아니라 property의 코드이고,
    /// 할 일은 다시 red를 기록하는 것이다. 안내가 구현이 바뀌었다고만 하면 이 사용자는 원인을 찾지 못한다.
    /// </summary>
    [TestMethod]
    public void Changed_property_with_the_implementation_outside_gets_advice_that_fits() => InRepository((results, project) =>
    {
        RecordRed(OutsideTestProject(Stub, (Sum, SumBody)), results, project);

        var run = Judge(OutsideTestProject(Impl, (Sum, SumBody.Replace("Gen.Int(1, 100)", "Gen.Int(1, 50)", StringComparison.Ordinal))), results, project);

        Assert.AreEqual("outdated", RedOf(run, Sum), run.Stdout);
        RedAdvice.AssertOutdated(run);
        Assert.IsEmpty(RedAdvice.Missing(run), run.Stderr);
    });

    /// <summary>다른 property가 실패한 실행(1)에서도 무효인 기록을 알린다. 실패만 고치고 다시 돌리는 헛걸음을 줄인다.</summary>
    [TestMethod]
    public void Outdated_red_next_to_a_failure_is_still_explained() => InRepository((results, project) =>
    {
        RecordRed(InTestProject(Stub, (Sum, SumBody)), results, project);

        var run = Judge(InTestProject(Impl, (Sum, SumBody), (Steady, Throws)), results, project);

        Assert.AreEqual("outdated", RedOf(run, Sum), run.Stdout);
        Assert.AreEqual("failed", run.Verdict(Steady), run.Stdout);
        RedAdvice.AssertOutdated(run);
        Assert.IsEmpty(RedAdvice.Missing(run), run.Stderr);
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
    });

    /// <summary>기록이 한 번도 없었으면 무효가 아니다. 지금의 안내(구현 전에 red를 기록하라, 어기는 stub을 써라)가 나오고, 구현을 옮기라고 하지 않는다.</summary>
    [TestMethod]
    public void Missing_red_alone_is_not_called_outdated() => InRepository((results, project) =>
    {
        var run = Judge(InTestProject(Impl, (Sum, SumBody)), results, project);

        Assert.AreEqual("missing", RedOf(run, Sum), run.Stdout);
        RedAdvice.AssertMissing(run);
        Assert.IsEmpty(RedAdvice.Outdated(run), run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>망가진 기록은 코드가 바뀐 것이 아니므로 무효라고 알리지 않는다. 리포트에서도 missing이다.</summary>
    [TestMethod]
    public void Damaged_record_is_not_called_outdated() => InRepository((results, project) =>
    {
        RecordRed(InTestProject(Stub, (Sum, SumBody)), results, project);
        var file = Directory.GetFiles(Path.Combine(project, ".proofmark", "red")).Single();
        File.WriteAllText(file, File.ReadAllText(file)[..20]);

        var run = Judge(InTestProject(Impl, (Sum, SumBody)), results, project);

        Assert.AreEqual("missing", RedOf(run, Sum), run.Stdout);
        Assert.IsEmpty(RedAdvice.Outdated(run), run.Stderr);
        StringAssert.Contains(run.Stderr, Path.GetFileName(file));
    });

    /// <summary>
    /// 실패한 property는 낡은 기록이 있어도 안내하지 않는다. 지금 할 일은 실패를 고치거나, 그 실패를 red로 기록하는 것이다. 리포트에도 red 필드가 없다.
    /// </summary>
    [TestMethod]
    public void Failing_property_with_an_old_record_gets_no_advice() => InRepository((results, project) =>
    {
        RecordRed(InTestProject(Stub, (Sum, SumBody)), results, project);

        var run = Judge(InTestProject("a - b", (Sum, SumBody)), results, project);

        Assert.AreEqual("failed", run.Verdict(Sum), run.Stdout);
        Assert.IsNull(RedOf(run, Sum), run.Stdout);
        RedAdvice.AssertNone(run);
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
    });

    /// <summary>관문을 끈 실행은 red 기록을 보지 않으므로 무효도 기록 없음도 알리지 않는다. 관문이 꺼졌다는 줄만 남는다.</summary>
    [TestMethod]
    public void Gates_off_gives_no_red_advice() => InRepository((results, project) =>
    {
        RecordRed(InTestProject(Stub, (Sum, SumBody)), results, project);

        var run = Judge(InTestProject(Impl, (Sum, SumBody), (Steady, Passes)), results, project, "--no-gates");

        Assert.IsNull(RedOf(run, Sum), run.Stdout);
        RedAdvice.AssertNone(run);
        StringAssert.Contains(run.Stderr, "gates are off");
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 공격(#143, 안내를 그대로 따라 하기): stub을 실패하게 하라고만 하면 흔히 쓰는 NotImplementedException stub도 맞는 답으로 보인다. 그 실패는 단언이
    /// 반증한 것이 아니라 기록되지 않으므로(`ADR 0023`), 다시 구현하면 같은 무효 안내로 돌아온다. 기록 없음의 안내처럼 단언이 반증해야 한다고 알려야 한다.
    /// </summary>
    [TestMethod]
    public void Outdated_advice_says_that_an_assertion_must_refute_the_stub() => InRepository((results, project) =>
    {
        RecordRed(InTestProject(Stub, (Sum, SumBody)), results, project);
        var first = Judge(InTestProject(Impl, (Sum, SumBody)), results, project);

        var throwing = Judge(OutsideTestProject("throw new NotImplementedException()", (Sum, SumBody)), results, project, "--record", "--retrofit");
        var again = Judge(OutsideTestProject(Impl, (Sum, SumBody)), results, project);

        Assert.AreEqual("failed", throwing.Verdict(Sum), "Precondition: the property fails on the stub, as the advice asks.\n" + throwing.Stdout);
        Assert.AreEqual("outdated", RedOf(again, Sum), "Precondition: a thrown NotImplementedException is no red, so the old record stays.\n" + again.Stdout);
        RedAdvice.AssertOutdated(first);
    });

    /// <summary>
    /// Q475: 무효 안내는 property가 통과할 때만 나오므로 구현이 이미 있다. 그 뒤 stub으로 되돌려 얻은 red는 retrofit이다(`ADR 0023`). 앞의 기록이 구현 전의
    /// red였든 retrofit이었든 안내는 같고, 따라 하면 리포트에 retrofit으로 남는다. 표시가 없으면 리뷰어는 구현 전에 얻은 red로 읽는다.
    /// </summary>
    [TestMethod]
    [DataRow(false, DisplayName = "the old record came before the implementation")]
    [DataRow(true, DisplayName = "the old record was a retrofit")]
    public void Following_the_advice_marks_the_new_red_as_a_retrofit(bool wasRetrofit) => InRepository((results, project) =>
    {
        RecordRed(InTestProject(Stub, (Sum, SumBody)), results, project, wasRetrofit ? ["--retrofit"] : []);
        var run = Judge(InTestProject(Impl, (Sum, SumBody)), results, project);
        Assert.AreEqual("outdated", RedOf(run, Sum), run.Stdout);

        RecordRed(OutsideTestProject(Stub, (Sum, SumBody)), results, project, "--retrofit");
        var proven = Judge(OutsideTestProject(Impl, (Sum, SumBody)), results, project);

        Assert.AreEqual(0, proven.ExitCode, proven.Stderr);
        Assert.AreEqual("retrofit", RedOf(proven, Sum), proven.Stdout);
        RedAdvice.AssertOutdated(run);
    });

    /// <summary>
    /// 통과하지 않은 결과(거부, 취소, 실행 안 됨)는 무효인 기록이 있어도 red를 판정하지 않으므로 안내하지 않는다. 실패는
    /// <see cref="Failing_property_with_an_old_record_gets_no_advice"/>가 본다. 세 property 모두 stub에서 red를 기록했고, 구현이 바뀌어 기록의 해시와 다르다.
    /// </summary>
    [TestMethod]
    public void Properties_that_did_not_pass_get_no_advice() => InRepository((results, project) =>
    {
        const string Rejection = "Sample.Advice.Rejection";
        const string Cancellation = "Sample.Advice.Cancellation";
        const string Source = $$"""
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace Built;

            public static class Props
            {
                [Proposition(Id = "{{Rejection}}")]
                public static void P0() => Prop.Check(d => { d.Draw(Gen.Int(1, 9).Where(_ => Order.Add(1, 1) == 0)); Assert.AreEqual(2, Order.Add(1, 1)); });

                [Proposition(Id = "{{Cancellation}}")]
                public static Task P1() => Prop.CheckAsync((d, t) => { d.Draw(Gen.Int(1, 9)); Assert.AreEqual(2, Order.Add(1, 1)); return Task.CompletedTask; },
                    null, new System.Threading.CancellationToken(Order.Add(1, 1) == 2));

                [Proposition(Id = "{{Sum}}")]
                public static void P2() => Prop.Check({{SumBody}});
            }
            """;
        static Build Of(string add) => Build.FromSource([("/repo/tests/Props.cs", Source), ("/repo/tests/Order.cs", Order(add))], [Rejection, Cancellation, Sum]);
        RecordRed(Of(Stub), results, project);
        Assert.HasCount(3, Directory.GetFiles(Path.Combine(project, ".proofmark", "red")), "Precondition: every property has a red record.");

        using var build = Of(Impl);
        build.RunInto(results, [Rejection, Cancellation]);
        var run = Report(results, project);

        foreach (var (id, verdict) in ((string, string)[])[(Rejection, Rejected), (Cancellation, "cancelled"), (Sum, NotRun)])
        {
            Assert.AreEqual(verdict, run.Verdict(id), run.Stdout);
            Assert.IsNull(RedOf(run, id), run.Stdout);
        }

        RedAdvice.AssertNone(run);
    });

    static string? RedOf(CliRun run, string id) => run.Entry(id).TryGetProperty("red", out var red) ? red.GetString() : null;

    /// <summary>stub 빌드를 돌려 모두 실패하는지 확인하고 red를 기록한다.</summary>
    static void RecordRed(Build stub, string results, string project, params string[] flags)
    {
        using (stub)
        {
            foreach (var (id, outcome) in stub.RunInto(results))
                Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"Precondition: the stub fails {id}.");
            var run = Report(results, project, ["--record", .. flags]);
            Assert.AreEqual(1, run.ExitCode, run.Stderr);
            StringAssert.Contains(run.Stderr, "wrote ", "Precondition: the red is recorded.");
        }
    }

    /// <summary>빌드를 돌리고 판정한다.</summary>
    static CliRun Judge(Build build, string results, string project, params string[] flags)
    {
        using (build)
        {
            build.RunInto(results);
            return Report(results, project, flags);
        }
    }

    static Build InTestProject(string add, params (string Id, string Body)[] properties) =>
        Build.FromSource([Tests(properties), ("/repo/tests/Order.cs", Order(add))], [.. properties.Select(p => p.Id)]);

    static Build OutsideTestProject(string add, params (string Id, string Body)[] properties) =>
        Build.FromSource([Tests(properties)], [.. properties.Select(p => p.Id)], product: [("/repo/src/Order.cs", Order(add))]);

    static string Order(string add) => $"namespace Built;\n\npublic static class Order\n{{\n    public static int Add(int a, int b) => {add};\n}}\n";

    static (string Path, string Source) Tests((string Id, string Body)[] properties) =>
        ("/repo/tests/Props.cs", "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Built;\n\npublic static class Props\n{\n"
            + string.Concat(properties.Select((p, i) => $"    [Proposition(Id = \"{p.Id}\")]\n    public static void P{i}() => Prop.Check({p.Body});\n\n")) + "}\n");

    static void InRepository(Action<string, string> action)
    {
        var results = NewDirectory();
        var project = Directory.CreateTempSubdirectory("proofmark-project-");
        try
        {
            action(results.FullName, project.FullName);
        }
        finally
        {
            Delete(results);
            Delete(project);
        }
    }
}

/// <summary>
/// 표준 오류에서 red 기록의 안내를 찾는다. 안내 하나는 proofmark:로 시작하는 머리 줄과, 바로 이어지는 두 칸 들여 쓴 줄들이다. <c>proofmark test</c>에서는
/// dotnet test의 출력이 섞이지만 안내보다 먼저 끝난다.
/// 무효의 안내는 머리 줄에 리포트의 값과 같은 낱말 outdated가 있고, 할 일 네 단계가 그 아래에 한 줄씩 있다(Q475, #143). 기록 없음의 안내는 머리 줄에서
/// --record를 말하고 outdated를 말하지 않는다. 들여 쓴 줄이 없다.
/// </summary>
internal static class RedAdvice
{
    /// <summary>무효인 기록을 다시 얻는 명령(Q475). 두 스위치의 순서는 안내가 정한다.</summary>
    public const string Command = "proofmark test --record --retrofit";

    /// <summary>무효의 안내. 안내마다 줄의 목록이고 첫 줄이 머리 줄이다.</summary>
    public static List<List<string>> Outdated(CliRun run) => [.. Blocks(run).Where(b => IsOutdated(b[0]))];

    public static List<List<string>> Missing(CliRun run) => [.. Blocks(run).Where(b => !IsOutdated(b[0]) && b[0].Contains("--record", StringComparison.Ordinal))];

    /// <summary>
    /// 무효의 안내(Q475). 머리 줄은 왜 무효인지(테스트 프로젝트 안의 property 코드가 red를 기록한 코드와 다르다)와 어느 property인지, 그 아래 네 단계는 할 일을
    /// 따라 할 순서대로 한 줄에 하나씩 말한다: 구현을 옮긴다, 단언이 반증할 stub을 둔다, <see cref="Command"/>로 기록한다(이유와 함께), 구현하고 다시 판정한다.
    /// 빌드 설정만 다른 경우는 단계가 아닌 줄(머리 줄이나 단계의 앞뒤)에 있다. 문구는 고정하지 않고 뜻을 그 자리에서 본다. 다른 줄의 같은 낱말로 통과하지
    /// 않게 하려는 것이다. 줄의 길이는 재지 않는다.
    /// </summary>
    public static void AssertOutdated(CliRun run)
    {
        var blocks = Outdated(run);
        Assert.HasCount(1, blocks, "One piece of advice should say that a red record is outdated, however many properties are.\n" + run.Stderr);
        var lines = blocks[0];
        var text = string.Join("\n", lines);
        var head = lines[0];

        // 사실: 같은 소스를 다른 빌드 설정으로 빌드해도 해시가 다르므로, 코드를 고쳤다고 단정하면 틀린 말이 된다.
        HasSentence(head, "that the code is not the code the red was recorded on", @"differs? from|different from|not the same|no longer match|does(n't| not) match", @"\bcode\b", @"\brecord");
        Has(head, @"\bproperty\b", "that the property is part of that code");
        Has(head, "test project", "that only the code inside the test project counts");
        foreach (var sentence in Sentences(text).Where(x => Matches(x, @"\bchanged\b")))
            Assert.IsTrue(Matches(sentence, @"\b(if|may|might|could|can|whether|either|or)\b"), $"The same sources in another build configuration also outdate a record, so the advice must not state that something changed:\n{sentence}");
        Assert.Contains("\"red\": \"outdated\"", head, "The advice should say how to find the properties in the report.");

        var numbers = lines.Select(line => Regex.Match(line, @"^  (\d)\. \S") is { Success: true } step ? step.Groups[1].Value : "").ToList();
        var first = numbers.IndexOf("1");
        Assert.AreEqual("1234", string.Concat(numbers), "The advice should have four numbered steps in order, one line each, indented by two spaces.\n" + run.Stderr);
        CollectionAssert.AreEqual((string[])["1", "2", "3", "4"], numbers.GetRange(first, 4), "Nothing comes between the steps.\n" + run.Stderr);
        var (move, stub, record, implement) = (lines[first], lines[first + 1], lines[first + 2], lines[first + 3]);

        HasSentence(move, "to move the implementation out of the test project if it is there", @"\bif\b", @"implementation|product code|code under test", "test project",
            @"(another|separate|different|own|other) (\w+ )?project|outside (of )?(the|your) test project|out of (the|your) test project");

        Has(stub, @"\bstub", "to put a stub in place of the implementation");
        HasSentence(stub, "that an assertion must refute the property; a stub that throws gives no red", @"\bassertion", "refut|fail");

        Has(record, "proofmark test (--record --retrofit|--retrofit --record)", "to record the red again with " + Command);
        HasSentence(record, "why the red is a retrofit: the implementation exists already",
            @"implementation\b.*\b(already|exists|existed|came (first|before|earlier))\b|\balready\b.*\bimplement");

        HasSentence(implement, "to implement again and run the tests", "implement", "proofmark test");

        Assert.HasCount(1, lines.Where(line => line.Contains("--record", StringComparison.Ordinal)), "Only the third step records.\n" + text);
        HasSentence(string.Join("\n", lines.Where((_, i) => numbers[i].Length == 0)), "outside the steps, what to do when only the build configuration differs",
            "build (configuration|setting|option)", @"\brun\b|\bbuild\b.*\bin\b", @"\brecorded\b");
        Assert.DoesNotContain("--retrofit", run.Stdout, "The advice belongs on the standard error.");
    }

    /// <summary>
    /// 기록 없음의 안내: 구현 전에 red를 얻으라는 말과, 어기는 stub을 쓰라는 말(Q410). 아직 구현 전일 수 있으므로 retrofit으로 기록하라고 하지 않는다(Q475).
    /// </summary>
    public static void AssertMissing(CliRun run)
    {
        var blocks = Missing(run);
        foreach (var block in blocks) Assert.HasCount(1, block, "The steps belong to the outdated advice, not to this one.\n" + run.Stderr);
        var lines = string.Join("\n", blocks.Select(block => block[0]));
        Has(lines, "before the implementation", "to get the red before the implementation");
        Has(lines, "violat|break", "to write a stub that violates the property (Q410)");
        Assert.DoesNotContain("--retrofit", lines, "The implementation may not exist yet, so a first red is no retrofit.");
    }

    public static void AssertNone(CliRun run)
    {
        Assert.IsEmpty(Outdated(run), run.Stderr);
        Assert.IsEmpty(Missing(run), run.Stderr);
    }

    static bool IsOutdated(string line) => line.Contains("outdated", StringComparison.OrdinalIgnoreCase);

    static List<List<string>> Blocks(CliRun run)
    {
        List<List<string>> blocks = [];
        var open = false;
        foreach (var line in run.Stderr.Split('\n').Select(line => line.TrimEnd('\r')))
        {
            if (line.StartsWith("proofmark:", StringComparison.Ordinal)) blocks.Add([line]);
            else if (open && line.StartsWith("  ", StringComparison.Ordinal)) blocks[^1].Add(line);
            else
            {
                open = false;
                continue;
            }

            open = true;
        }

        return blocks;
    }

    static string[] Sentences(string text) => Regex.Split(text, @"(?<=[.;])\s+");

    static bool Matches(string text, string pattern) => Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    static void Has(string text, string pattern, string what) =>
        Assert.IsTrue(Matches(text, pattern), $"The advice should say {what} (/{pattern}/), but it is:\n{text}");

    /// <summary>모든 모양이 한 문장(마침표나 쌍반점까지) 안에 있다.</summary>
    static void HasSentence(string text, string what, params string[] patterns) =>
        Assert.IsTrue(Sentences(text).Any(sentence => patterns.All(p => Matches(sentence, p))), $"The advice should say {what} (one sentence with /{string.Join("/ and /", patterns)}/), but it is:\n{text}");
}
