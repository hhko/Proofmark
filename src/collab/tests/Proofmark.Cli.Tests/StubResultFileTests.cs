using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// stub 실행의 결과 파일(#226). 세션이 있는 stub 실행은 프로세스마다 파일 하나(<see cref="ResultFormat.StubResultsSuffix"/>)에 결과를 한 줄씩 덧붙인다. property가 시작할 때 started 한
/// 줄, 끝날 때 결과 한 줄이다. 구현 실행의 파일은 그대로다.
/// <list type="bullet">
/// <item>같은 빌드, 실행, property의 줄이 여럿이면 마지막 온전한 줄이 결과다. 앞에 거부가 있어도 뒤에 started가 있으면 끝나지 않은 것이다.</item>
/// <item>줄바꿈으로 끝나지 않은 파일의 결과는 하나도 세지 않는다. 잘린 줄이 어느 property의 것인지 모르므로 앞의 온전한 줄도 그렇다.</item>
/// <item>줄바꿈까지 있는데 읽지 못하는 줄이 있으면 무엇을 잃었는지 모르므로 판정하지 않는다(65).</item>
/// </list>
/// 읽는 쪽의 테스트는 엔진이 쓴 온전한 파일이 두 property를 증명하는 것을 전제로 확인한 뒤, 그 파일만 고쳐 다시 판정한다.
/// 초안 밖 가정(테스트 에이전트): 파일의 열쇠는 stub 이름이고 이름은 <see cref="ResultFormat.FileName"/>이 정한다. 한 프로세스가 같은 stub을 두 번 돌릴 때(작업대만 그런다) 파일이
/// 하나인지 둘인지는 정하지 않는다.
/// 환경 변수와 AppContext를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed partial class StubResultFileTests
{
    const string First = "Sample.StubFile.First";
    const string Second = "Sample.StubFile.Second";
    const string BodyKey = "proofmark-test-stub-file-body";
    const string ChildVariable = "PROOFMARK_TEST_STUB_FILE_CHILD";
    const int Rounds = 10;

    static readonly string[] Both = [First, Second];

    /// <summary>사례 하나를 돌며 <see cref="BodyKey"/>의 대리자를 부르는 property. 대리자가 없으면 통과한다.</summary>
    static Spec Controlled(string id) => new(id, $$"""
        d =>
            {
                d.Draw(Gen.Int(0, 9));
                (AppContext.GetData("{{BodyKey}}") as Action<string>)?.Invoke("{{id}}");
            }
        """, "new PropertyOptions { Examples = 1 }");

    static Build Properties() => Build.Of([Controlled(First), Controlled(Second)], "StubFile.Tests");

    static void Refuted(string id) => Assert.Fail("refuted by the stub");

    static void WithBody(Action<string> body, Action action)
    {
        var saved = AppContext.GetData(BodyKey);
        AppContext.SetData(BodyKey, body);
        try
        {
            action();
        }
        finally
        {
            AppContext.SetData(BodyKey, saved);
        }
    }

    static void InFolder(Action<string> action)
    {
        var results = NewDirectory();
        try
        {
            action(results.FullName);
        }
        finally
        {
            Delete(results);
        }
    }

    static string[] Names(string results, string suffix) =>
        [.. Directory.GetFiles(results, "*" + suffix).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    /// <summary>파일의 줄들. 줄바꿈까지 넣은 그대로다. 줄바꿈으로 끝나지 않은 나머지가 있으면 마지막 원소다.</summary>
    static List<string> Lines(string path) => [.. LineOf().Matches(ReadShared(path)).Select(m => m.Value)];

    [GeneratedRegex("[^\n]*\n|[^\n]+$", RegexOptions.CultureInvariant)]
    private static partial Regex LineOf();

    [GeneratedRegex("\"run\":\"[^\"]+\",", RegexOptions.CultureInvariant)]
    private static partial Regex RunMember();

    static string? Text(string line, string member)
    {
        using var document = JsonDocument.Parse(line);
        return document.RootElement.TryGetProperty(member, out var value) ? value.GetString() : null;
    }

    static List<string?> Outcomes(IEnumerable<string> lines, string id) => [.. lines.Where(line => Text(line, "id") == id).Select(line => Text(line, "outcome"))];

    static void Implement(Build build, string results)
    {
        foreach (var (id, outcome) in build.RunInto(results)) Assert.IsNull(outcome, $"Precondition: {id} passes on the implementation.");
        DeclareStubs(results, build, EngineStubs.Default);
    }

    /// <summary>구현에서 통과하고 stub "default"를 단언으로 거부한 두 property의 폴더. 엔진이 쓴 stub 결과 파일의 경로와 줄들을 넘긴다. 엔진이 원본을 열어 두었을 수 있으므로 폴더의 사본을 고친다. 판정은 세션을 닫지 않는 <see cref="Peek"/>으로 한다.</summary>
    static void WithRejected(Action<string, string, List<string>> test) => InFolder(results =>
    {
        using var build = Properties();
        Implement(build, results);
        WithBody(Refuted, () =>
        {
            foreach (var (id, outcome) in build.RunStubInto(results, EngineStubs.Default)) Assert.IsInstanceOfType<PropertyFailedException>(outcome, $"Precondition: {id} fails on the stub.");
        });
        InFolder(copy =>
        {
            foreach (var path in Directory.GetFiles(results)) File.WriteAllText(Path.Combine(copy, Path.GetFileName(path)), ReadShared(path));
            Assert.AreEqual(SessionOf(results), SessionOf(copy), "Precondition: the copy is judged for the same session.");
            var whole = Peek(copy);
            foreach (var id in Both) AssertRejected(whole, id, "Precondition: the whole file proves.");
            Assert.AreEqual(0, whole.ExitCode, whole.Stderr);
            var file = Path.Combine(copy, Assert.ContainsSingle(Names(copy, ResultFormat.StubResultsSuffix)));
            var lines = Lines(file);
            foreach (var id in Both) CollectionAssert.AreEqual(new[] { "started", "failed" }, Outcomes(lines, id), "Precondition: a started line and a result line.\n" + string.Concat(lines));

            test(copy, file, lines);
        });
    });

    static void AssertRejected(CliRun run, string id, string why)
    {
        Assert.AreEqual(Proven, run.Verdict(id), $"{why}\n{run.Stdout}{run.Stderr}");
        Assert.AreEqual((1, 1), RejectionTests.Counts(run, id), why);
    }

    static void AssertNoResult(CliRun run, string id, string why)
    {
        Assert.AreEqual(NotProven, run.Verdict(id), $"{why}\n{run.Stdout}{run.Stderr}");
        Assert.AreEqual((0, 1), RejectionTests.Counts(run, id), $"{why}\n{run.Stdout}");
        CollectionAssert.AreEqual(new[] { (EngineStubs.Default, (string?)"no-result", (string?)null) }, RejectionTests.Reasons(run, id), $"{why}\n{run.Stdout}");
    }

    static string Only(List<string> lines, string id, string outcome) => Assert.ContainsSingle(line => Text(line, "id") == id && Text(line, "outcome") == outcome, lines);

    // ---- 쓰는 쪽 ----

    /// <summary>
    /// stub 실행(견주는 original 포함)은 파일 하나에 property마다 started와 결과를 한 줄씩 적고 *.result.json을 더하지 않는다. 구현 실행의 결과 파일은 이름과 바이트가 그대로다.
    /// </summary>
    [TestMethod]
    [DataRow(EngineStubs.Default, 1)]
    [DataRow(EngineStubs.Default, 4)]
    [DataRow(ResultFormat.Original, 1)]
    public void Stub_run_adds_lines_to_one_file_and_leaves_the_results_of_the_implementation(string stub, int parallelism) => InFolder(results =>
    {
        using var build = Properties();
        Implement(build, results);
        var session = SessionOf(results);
        string[] own = [.. Both.Select(id => ResultFormat.FileName(id, session, 1, ResultFormat.ResultSuffix))];
        CollectionAssert.AreEqual(own, Names(results, ResultFormat.ResultSuffix), "The implementation run keeps one result file per property.");
        var before = own.Select(name => File.ReadAllText(Path.Combine(results, name))).ToArray();

        WithBody(Refuted, () => build.RunStubInto(results, stub, parallelism: parallelism));

        CollectionAssert.AreEqual(own, Names(results, ResultFormat.ResultSuffix), "The stub run adds no result file of its own.");
        CollectionAssert.AreEqual(before, own.Select(name => File.ReadAllText(Path.Combine(results, name))).ToArray());
        CollectionAssert.AreEqual(new[] { ResultFormat.FileName(stub, session, 1, ResultFormat.StubResultsSuffix) }, Names(results, ResultFormat.StubResultsSuffix));
        var lines = Lines(Path.Combine(results, ResultFormat.FileName(stub, session, 1, ResultFormat.StubResultsSuffix)));
        Assert.HasCount(4, lines, string.Concat(lines));
        foreach (var line in lines)
        {
            Assert.EndsWith("\n", line, "Every line is whole.");
            Assert.AreEqual((stub, session, build.Mvid.ToString("D")), (Text(line, "stub"), Text(line, "session"), Text(line, "build")), line);
        }

        foreach (var id in Both) CollectionAssert.AreEqual(new[] { "started", "failed" }, Outcomes(lines, id), string.Concat(lines));
    });

    /// <summary>
    /// 세션 없는 stub 실행은 지금처럼 *.result.json에 적는다. 세션이 있는 실행의 마지막 줄은 그 파일의 내용과 같은 JSON이다(세션과 실행마다 다른 run은 뺀다).
    /// </summary>
    [TestMethod]
    public void Run_without_a_session_keeps_the_result_file_and_a_line_holds_the_same_JSON() => InFolder(results =>
    {
        using var build = Properties();
        WithBody(Refuted, () => WithVariable(SessionVariable, null, () => build.RunStubInto(results, EngineStubs.Default, which: [First])));

        Assert.IsEmpty(Names(results, ResultFormat.StubResultsSuffix), "Without a session nothing goes to the shared file.");
        var single = File.ReadAllText(Path.Combine(results, Assert.ContainsSingle(Names(results, ResultFormat.ResultSuffix))));
        Assert.AreEqual((EngineStubs.Default, "failed"), (Text(single, "stub"), Text(single, "outcome")), single);

        WithBody(Refuted, () => build.RunStubInto(results, EngineStubs.Default, which: [First]));

        var line = Lines(Path.Combine(results, Assert.ContainsSingle(Names(results, ResultFormat.StubResultsSuffix))))[^1];
        Assert.AreEqual(SessionOf(results), Text(line, "session"), line);
        Assert.AreEqual(RunMember().Replace(single, ""), RunMember().Replace(line, "").Replace($"\"session\":\"{SessionOf(results)}\",", "", StringComparison.Ordinal));
    });

    /// <summary>그 이름의 파일이 이미 있으면(다른 프로세스의 것) 건드리지 않고 다음 번호로 새로 만든다.</summary>
    [TestMethod]
    public void Taken_name_is_left_alone_and_the_next_number_is_used() => InFolder(results =>
    {
        using var build = Properties();
        var session = SessionOf(results);
        var (taken, next) = (ResultFormat.FileName(EngineStubs.Default, session, 1, ResultFormat.StubResultsSuffix), ResultFormat.FileName(EngineStubs.Default, session, 2, ResultFormat.StubResultsSuffix));
        File.WriteAllText(Path.Combine(results, taken), "another process\n");

        WithBody(Refuted, () => build.RunStubInto(results, EngineStubs.Default));

        CollectionAssert.AreEquivalent(new[] { taken, next }, Names(results, ResultFormat.StubResultsSuffix));
        Assert.AreEqual("another process\n", File.ReadAllText(Path.Combine(results, taken)));
        Assert.HasCount(4, Lines(Path.Combine(results, next)));
    });

    /// <summary>같은 stub을 동시에 시작한 두 프로세스는 저마다 제 파일에 적는다. 파일마다 실행(run)이 하나이고 줄이 빠지지 않는다. 시작을 맞춰 <see cref="Rounds"/>번 한다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Two_processes_starting_at_once_write_to_two_files() => InFolder(results => InFolder(meeting =>
    {
        using (var build = Properties()) build.Save(Path.Combine(meeting, "StubFile.Tests.dll"));

        var children = Task.WhenAll(((string[])["0", "1"]).Select(me => Task.Run(() => Child(results, meeting, "race", me)))).GetAwaiter().GetResult();

        foreach (var (code, stdout, stderr) in children) Assert.AreEqual(0, code, Encoding.UTF8.GetString(stdout) + stderr);
        for (var round = 0; round < Rounds; round++)
        {
            var session = RaceSession(round);
            string[] expected = [ResultFormat.FileName(EngineStubs.Default, session, 1, ResultFormat.StubResultsSuffix), ResultFormat.FileName(EngineStubs.Default, session, 2, ResultFormat.StubResultsSuffix)];
            var files = Names(results, ResultFormat.StubResultsSuffix).Where(name => ResultFormat.PartsOf(name, ResultFormat.StubResultsSuffix).Session == ResultFormat.SessionTag(session)).ToArray();
            CollectionAssert.AreEquivalent(expected, files, session);
            List<string?> runs = [];
            foreach (var file in files)
            {
                var lines = Lines(Path.Combine(results, file));
                foreach (var id in Both) CollectionAssert.AreEqual(new[] { "started", "failed" }, Outcomes(lines, id), $"{file}\n{string.Concat(lines)}");
                runs.Add(Assert.ContainsSingle(lines.Select(line => Text(line, "run")).Distinct(), $"{file} holds the lines of one process."));
            }

            Assert.HasCount(2, runs.Distinct(), session);
        }
    }));

    /// <summary>
    /// 본문에서 바로 죽은 프로세스가 적은 줄은 남는다. 앞에서 단언으로 실패한 First는 거부로 세고, 죽을 때 돌던 Second는 started 줄만 있으므로 결과가 없다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Lines_written_before_the_process_dies_are_kept() => InFolder(results => InFolder(meeting =>
    {
        using var build = Properties();
        build.Save(Path.Combine(meeting, "StubFile.Tests.dll"));
        Implement(build, results);

        var (code, stdout, stderr) = Child(results, meeting, "die", "0");

        Assert.AreNotEqual(0, code, "Precondition: the process died.\n" + Encoding.UTF8.GetString(stdout) + stderr);
        Assert.IsTrue(File.Exists(Path.Combine(meeting, "dying")), "Precondition: it died in the body of the second property.\n" + Encoding.UTF8.GetString(stdout) + stderr);
        var lines = Lines(Path.Combine(results, Assert.ContainsSingle(Names(results, ResultFormat.StubResultsSuffix))));
        foreach (var line in lines) Assert.EndsWith("\n", line);
        CollectionAssert.AreEqual(new[] { "started", "failed" }, Outcomes(lines, First), string.Concat(lines));
        CollectionAssert.AreEqual(new[] { "started" }, Outcomes(lines, Second), string.Concat(lines));

        var run = Peek(results);

        AssertRejected(run, First, "The result written before the death counts.");
        AssertNoResult(run, Second, "A property that never ended rejects nothing.");
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    }));

    /// <summary>
    /// 적다가 실패한 파일에는 더 적지 않는다. 앞의 줄이 반만 적혔을 수 있어, 이어 적으면 두 줄이 붙는다. 그 뒤에 시작하는 property는 본문을 돌지 않고 예외로 멈춘다. First의 본문이
    /// 파일의 범위를 잠가 결과 줄의 쓰기를 실패시키고, 잠금을 푼 뒤에 Second를 시작한다.
    /// 결과를 적지 못한 First 자신도 예외로 끝난다. 범위 잠금이 쓰기를 막는 것은 Windows뿐이라 Windows에서만 본다.
    /// </summary>
    [TestMethod]
    public void Nothing_is_added_after_a_write_failed() => InFolder(results =>
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Only Windows locks a range of a file against writes.");
        using var build = Properties();
        Implement(build, results);
        List<string> ran = [];
        FileStream? locked = null;
        void Body(string id)
        {
            ran.Add(id);
            if (id != First || locked is not null) return;
            locked = new(Path.Combine(results, Assert.ContainsSingle(Names(results, ResultFormat.StubResultsSuffix))), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (OperatingSystem.IsWindows()) locked.Lock(0, long.MaxValue);
        }

        try
        {
            WithBody(Body, () => WithVariable(StubVariable, EngineStubs.Default, () =>
            {
                using var process = build.Rerun();
                var first = process.RunInto(results, [First])[First];
                Assert.IsNotNull(locked, "Precondition: the body of the first property locked the file.");
                locked.Dispose();
                Assert.IsNotNull(first, "A result that could not be written is not passed over in silence.");
                var before = Snapshot(results);

                var second = process.RunInto(results, [Second])[Second];

                Assert.IsNotNull(second, "A property that starts after the failure stops with an exception.");
                CollectionAssert.DoesNotContain(ran, Second, "Its body does not run.");
                CollectionAssert.AreEqual(before, Snapshot(results), "Nothing is added after the failure.");
            }));
        }
        finally
        {
            locked?.Dispose();
        }

        var run = Peek(results);
        AssertNoResult(run, First, "The result was not written.");
        AssertNoResult(run, Second, "It did not run.");
    });

    /// <summary>봉인한 세션에는 줄을 더하지 않는다. 파일을 이미 연 프로세스도 그렇다. property는 본문을 돌지 않고 멈춘다.</summary>
    [TestMethod]
    [DataRow(false, DisplayName = "sealed before the process wrote")]
    [DataRow(true, DisplayName = "sealed after the process wrote")]
    public void Sealed_session_gets_no_line(bool wrote) => InFolder(results =>
    {
        using var build = Properties();
        Implement(build, results);
        List<string> ran = [];
        WithBody(ran.Add, () => WithVariable(StubVariable, EngineStubs.Default, () =>
        {
            using var process = build.Rerun();
            if (wrote) Assert.IsNull(process.RunInto(results, [First])[First], "Precondition: a property that does nothing passes.");
            Assert.HasCount(wrote ? 1 : 0, Names(results, ResultFormat.StubResultsSuffix), "Precondition: the file is there only when the process wrote.");
            Seal(results, SessionOf(results));
            var before = Snapshot(results);

            var outcome = process.RunInto(results, [Second])[Second];

            Assert.IsNotNull(outcome, "A run with the value of a sealed session fails loudly.");
            CollectionAssert.DoesNotContain(ran, Second, "Its body does not run.");
            CollectionAssert.AreEqual(before, Snapshot(results), "The engine added to a sealed session.");
        }));
    });

    // ---- 읽는 쪽 ----

    /// <summary>
    /// 줄바꿈 없이 끝난 파일의 결과는 하나도 세지 않는다. 잘린 줄이 어느 property의 것인지 모르므로 앞의 온전한 거부도 no-result다. 잘린 줄이 거부여도, 줄바꿈 하나만 없어도, 앞에 온전한
    /// 거부가 있는 같은 property의 것이어도 그렇다. 읽지 못하는 파일(65)은 아니다.
    /// </summary>
    [TestMethod]
    [DataRow("a rejection without its newline")]
    [DataRow("half of a rejection")]
    [DataRow("one byte")]
    [DataRow("another start after whole rejections, without its newline")]
    [DataRow("half of another start after whole rejections")]
    public void File_with_a_torn_last_line_holds_no_result(string how) => WithRejected((results, file, lines) =>
    {
        var (started, failed) = (Only(lines, Second, "started"), Only(lines, Second, "failed"));
        var before = string.Concat(lines.Where(line => line != failed));
        var text = how switch
        {
            "a rejection without its newline" => before + failed[..^1],
            "half of a rejection" => before + failed[..(failed.Length / 2)],
            "one byte" => before + failed[..1],
            "another start after whole rejections, without its newline" => before + failed + started[..^1],
            _ => before + failed + started[..(started.Length / 2)],
        };
        Assert.IsFalse(text.EndsWith('\n'), "Precondition: the last line is torn.");
        File.WriteAllText(file, text);

        var run = Peek(results);

        AssertNoResult(run, Second, $"{how}: the property of the torn line.");
        AssertNoResult(run, First, $"{how}: another property, whose whole rejection comes before the torn line.");
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>잘린 줄이 없으면 파일은 온전하다. 결과 줄이 통째로 없는 property만 no-result이고 다른 property의 거부는 센다.</summary>
    [TestMethod]
    public void Missing_result_line_leaves_the_other_property() => WithRejected((results, file, lines) =>
    {
        File.WriteAllText(file, string.Concat(lines.Where(line => line != Only(lines, Second, "failed"))));

        var run = Peek(results);

        AssertNoResult(run, Second, "It started and never ended.");
        AssertRejected(run, First, "Its lines are whole.");
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 잘린 파일은 제 결과만 잃는다. 다른 프로세스가 남긴 온전한 파일의 거부는 그대로 센다. 도구가 남은 property를 새 호스트에서 다시 돌린 뒤의 모습이다.
    /// </summary>
    [TestMethod]
    public void Torn_file_does_not_take_the_results_of_another_file() => WithRejected((results, _, lines) =>
    {
        var other = $"\"run\":\"{Guid.NewGuid():D}\",";
        var torn = string.Concat(lines.Select(line => RunMember().Replace(line, other)))[..^1];
        File.WriteAllText(Path.Combine(results, ResultFormat.FileName(EngineStubs.Default, SessionOf(results), 2, ResultFormat.StubResultsSuffix)), torn);

        var run = Peek(results);

        foreach (var id in Both) AssertRejected(run, id, "The whole file still counts.");
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    });

    /// <summary>같은 빌드, 실행, property의 마지막 온전한 줄이 결과다. 앞의 거부 뒤에 started가 있으면 다시 시작해 끝나지 않은 것이므로 거부가 아니다.</summary>
    [TestMethod]
    [DataRow("started again", "no-result")]
    [DataRow("passed later", "passed")]
    [DataRow("passed before", null)]
    public void Last_whole_line_of_a_run_is_its_result(string how, string? reason) => WithRejected((results, file, lines) =>
    {
        var (started, failed) = (Only(lines, Second, "started"), Only(lines, Second, "failed"));
        var passed = started.Replace("\"outcome\":\"started\"", "\"outcome\":\"passed\"", StringComparison.Ordinal);
        Assert.AreEqual("passed", Text(passed, "outcome"), passed);
        string[] written = how switch
        {
            "started again" => [started, failed, started],
            "passed later" => [started, failed, started, passed],
            _ => [started, passed, started, failed],
        };
        File.WriteAllText(file, string.Concat(lines.Where(line => Text(line, "id") == First)) + string.Concat(written));

        var run = Peek(results);

        if (reason is null) AssertRejected(run, Second, how);
        else if (reason == "no-result") AssertNoResult(run, Second, how);
        else
        {
            Assert.AreEqual((0, 1), RejectionTests.Counts(run, Second), run.Stdout);
            RejectionTests.AssertPassedThere(run, Second, EngineStubs.Default);
        }

        AssertRejected(run, First, "The lines of another property do not change it.");
    });

    /// <summary>한 파일에 실행이 둘이면 마지막 줄은 실행마다 따로 정한다. 한 실행이 통과했으면 어느 쪽이 뒤에 있든 거부가 아니다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Last_line_is_found_for_each_run(bool passedFirst) => WithRejected((results, file, lines) =>
    {
        string[] refuted = [Only(lines, Second, "started"), Only(lines, Second, "failed")];
        var other = $"\"run\":\"{Guid.NewGuid():D}\",";
        string[] passed = [.. Enumerable.Range(0, 2).Select(i => RunMember().Replace(refuted[0], other).Replace("\"started\"", i == 0 ? "\"started\"" : "\"passed\"", StringComparison.Ordinal))];
        Assert.AreEqual(("passed", false), (Text(passed[1], "outcome"), Text(passed[1], "run") == Text(refuted[1], "run")), passed[1]);
        File.WriteAllText(file, string.Concat(lines.Where(line => Text(line, "id") == First)) + string.Concat(passedFirst ? [.. passed, .. refuted] : (string[])[.. refuted, .. passed]));

        var run = Peek(results);

        Assert.AreEqual((0, 1), RejectionTests.Counts(run, Second), run.Stdout);
        RejectionTests.AssertPassedThere(run, Second, EngineStubs.Default);
        AssertRejected(run, First, "The other property has one run.");
    });

    /// <summary>줄바꿈까지 있는데 읽지 못하는 줄이나 stub이 없는 줄이 있으면 판정하지 않는다. 파일 이름을 대고 65로 끝나며 리포트를 쓰지 않는다. 마지막 줄이 아니어도 그렇다.</summary>
    [TestMethod]
    [DataRow("half a line", true)]
    [DataRow("half a line", false)]
    [DataRow("not JSON", true)]
    [DataRow("an empty line", true)]
    [DataRow("no stub", true)]
    [DataRow("no stub", false)]
    public void Whole_line_that_cannot_be_read_stops_the_judgement(string how, bool last) => WithRejected((results, file, lines) =>
    {
        var failed = Only(lines, Second, "failed");
        var bad = how switch
        {
            "half a line" => failed[..(failed.Length / 2)] + "\n",
            "not JSON" => "<<<<<<< HEAD\n",
            "an empty line" => "\n",
            _ => failed.Replace($"\"stub\":\"{EngineStubs.Default}\",", "", StringComparison.Ordinal),
        };
        Assert.AreNotEqual(failed, bad, "Precondition: the line is damaged.");
        File.WriteAllText(file, last ? string.Concat(lines) + bad : bad + string.Concat(lines));

        var run = Peek(results);

        Assert.AreEqual(ExitCodes.BadResults, run.ExitCode, run.Stdout + run.Stderr);
        Assert.AreEqual(string.Empty, run.Stdout, "No report when a line of this session cannot be read.");
        Assert.Contains(Path.GetFileName(file), run.Stderr);
    });

    /// <summary>다른 세션의 파일은 열지 않는다. 망가졌고 아무도 열 수 없게 잠겨 있어도 이번 세션의 판정은 바이트까지 같다.</summary>
    [TestMethod]
    public void File_of_another_session_is_not_opened() => WithRejected((results, _, _) =>
    {
        var before = Peek(results);
        using var locked = new FileStream(Path.Combine(results, ResultFormat.FileName(EngineStubs.Default, "another-session", 1, ResultFormat.StubResultsSuffix)), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        locked.Write("<<<<<<< HEAD\n"u8);
        locked.Flush();

        var run = Peek(results);

        Assert.AreEqual((0, before.Stdout), (run.ExitCode, run.Stdout), run.Stderr);
    });

    /// <summary>빈 파일은 결과가 없는 것이다. 온전한 파일 옆에 있으면 아무것도 바꾸지 않고, 그것뿐이면 거부가 없다. 어느 쪽도 읽지 못하는 파일(65)이 아니다.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Empty_file_holds_no_result(bool besideTheWholeFile) => WithRejected((results, file, _) =>
    {
        var before = Peek(results);
        File.WriteAllBytes(besideTheWholeFile ? Path.Combine(results, ResultFormat.FileName(EngineStubs.Default, SessionOf(results), 2, ResultFormat.StubResultsSuffix)) : file, []);

        var run = Peek(results);

        if (besideTheWholeFile) Assert.AreEqual((0, before.Stdout), (run.ExitCode, run.Stdout), run.Stderr);
        else
        {
            foreach (var id in Both) AssertNoResult(run, id, "The only file is empty.");
            Assert.AreEqual(2, run.ExitCode, run.Stderr);
        }
    });

    /// <summary>
    /// 판정할 때마다 디스크에서 새로 읽는다. 크기와 수정 시각이 같아도 바뀐 내용을 본다. 여기서는 판정의 진입점(<see cref="HarnessEntry.Judge"/>)만 본다. proofmark test가 stub을 돌리는
    /// 동안 읽어 둔 것을 마지막 판정에 쓰는지는 보지 못한다.
    /// </summary>
    [TestMethod]
    public void Each_judgement_reads_the_disk_again() => WithRejected((results, file, lines) =>
    {
        var (written, length) = (File.GetLastWriteTimeUtc(file), new FileInfo(file).Length);
        var failed = Only(lines, Second, "failed");
        File.WriteAllText(file, string.Concat(lines).Replace(failed, failed.Replace("\"outcome\":\"failed\"", "\"outcome\":\"passed\"", StringComparison.Ordinal), StringComparison.Ordinal));
        File.SetLastWriteTimeUtc(file, written);
        Assert.AreEqual((written, length), (File.GetLastWriteTimeUtc(file), new FileInfo(file).Length), "Precondition: the size and the time are the same.");

        var run = Peek(results);

        Assert.AreEqual((0, 1), RejectionTests.Counts(run, Second), run.Stdout);
        AssertRejected(run, First, "Only one line changed.");
    });

    static List<string> Snapshot(string folder) =>
        [.. Directory.GetFiles(folder).Order(StringComparer.Ordinal).Select(path => Path.GetFileName(path) + "\n" + ReadShared(path))];

    // ---- 자식 프로세스 ----

    static string RaceSession(int round) => string.Create(CultureInfo.InvariantCulture, $"race-{round}");

    static (int ExitCode, byte[] Stdout, string Stderr) Child(string results, string meeting, string mode, string me) => Harness.Process("dotnet",
    [
        "exec", typeof(StubResultFileTests).Assembly.Location,
        "--filter", $"FullyQualifiedName={typeof(StubResultFileTests).FullName}.{nameof(Child_runs_on_the_stub)}",
        "--results-directory", Path.Combine(meeting, "test-results-" + me),
    ], new Dictionary<string, string?> { [ChildVariable] = $"{mode}|{me}|{meeting}", [ResultsVariable] = results, [ReplayVariable] = null });

    /// <summary>위의 테스트가 띄운 자식 프로세스에서만 일한다. race는 라운드마다 다른 자식과 시작을 맞춰 같은 stub을 돌리고, die는 Second의 본문에서 바로 죽는다.</summary>
    [TestMethod]
    public void Child_runs_on_the_stub()
    {
        if (Environment.GetEnvironmentVariable(ChildVariable) is not { } child) return;
        var parts = child.Split('|', 3);
        var (mode, me, meeting) = (parts[0], parts[1], parts[2]);
        var results = Environment.GetEnvironmentVariable(ResultsVariable)!;
        using var build = Build.Load(Path.Combine(meeting, "StubFile.Tests.dll"), Both, "StubFile.Tests");
        if (mode == "die")
        {
            WithBody(id =>
            {
                if (id == First) Assert.Fail("refuted by the stub");
                File.WriteAllText(Path.Combine(meeting, "dying"), "");
                System.Diagnostics.Process.GetCurrentProcess().Kill();
                Thread.Sleep(Timeout.Infinite);
            }, () => build.RunStubInto(results, EngineStubs.Default));
            return;
        }

        var other = me == "0" ? "1" : "0";
        for (var round = 0; round < Rounds; round++)
        {
            var session = RaceSession(round);
            WithBody(Refuted, () => WithVariable(SessionVariable, session, () => WithVariable(StubVariable, EngineStubs.Default, () =>
            {
                using var process = build.Rerun();
                File.WriteAllText(Path.Combine(meeting, $"{session}.{me}"), "");
                Assert.IsTrue(SpinWait.SpinUntil(() => File.Exists(Path.Combine(meeting, $"{session}.{other}")), TimeSpan.FromMinutes(1)), "The other process did not come.");
                foreach (var (id, outcome) in process.RunInto(results)) Assert.IsInstanceOfType<PropertyFailedException>(outcome, id);
            })));
        }
    }
}
