using System.Text;
using System.Text.Json;
using Proofmark.Cli.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// red 기록을 쓰는 일(`ADR 0023`). 개발자나 에이전트의 report --record(Q401)가 이번 실행에서 단언으로 반증된 실패를 테스트 프로젝트의
/// .proofmark/red/에 property마다 하나씩 쓰고, 그 기록은 커밋된다. 그래서 기록의 바이트는 머신, 문화권, 시각, 폴더에 관계없이 같아야 하고,
/// 같은 본문을 다시 red로 돌려도 바뀌지 않아야 한다(커밋에 잡음이 생기지 않는다). 운영 규칙은 회귀 기억과 같다(`ADR 0022`).
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RedRecordTests
{
    /// <summary>
    /// 단언으로 반증된 property마다 기록 하나가 생기고, 통과한 property에는 생기지 않는다. 기록은 형식 버전, property ID, 코드 해시(codeHash),
    /// 반증한 재현 토큰을 담는다. 토큰은 테스트 프레임워크가 받은 실패의 토큰과 같다.
    /// </summary>
    [TestMethod]
    public void Red_run_writes_one_record_per_property_refuted_by_an_assertion() => WithRepository((results, project) =>
    {
        using var red = Of(Stub, (SumId, SumBody), (OtherId, PassingBody));
        var outcomes = red.RunInto(results.FullName);
        var failure = outcomes[SumId] as PropertyFailedException;
        Assert.IsNotNull(failure, "Precondition: the stub fails the sum property.");
        Assert.IsNull(outcomes[OtherId], "Precondition: the other property passes.");

        var run = Report(results.FullName, project.FullName, Record);

        Assert.AreEqual(1, run.ExitCode, run.Stderr);
        var records = Records(project);
        CollectionAssert.AreEqual((string[])[SumId], records.Keys.ToList(), string.Join(", ", RecordFiles(project).Select(f => f.Name)));
        var (file, record) = records[SumId];
        Assert.AreEqual(1, record.GetProperty("format").GetInt32());
        Assert.AreEqual(failure.ReplayToken, record.GetProperty("replay").GetString());
        Assert.IsTrue(record.TryGetProperty("codeHash", out var codeHash) && !string.IsNullOrWhiteSpace(codeHash.GetString()), "The record holds no code hash: " + record);
        Assert.IsFalse(record.TryGetProperty("body", out _), "The hash is named codeHash (Q411): " + record);
        Assert.IsFalse(record.TryGetProperty("retrofit", out _), "Only a retrofit red is marked.");
        Assert.IsFalse(record.TryGetProperty("stub", out _), "The mark is named retrofit (Q411): " + record);
        Assert.AreEqual(new DirectoryInfo(RedFolder(project)).FullName, file.Directory!.FullName, "Records live directly in .proofmark/red/.");
        Assert.IsTrue(IsPortableName(file.Name) && file.Name.EndsWith(".json", StringComparison.Ordinal), file.Name);
    });

    /// <summary>커밋되는 파일이므로 LF만 쓰고 줄바꿈 하나로 끝난다. 쓰다 남은 임시 파일도, 머신의 경로나 이름도 없다.</summary>
    [TestMethod]
    public void Record_is_LF_only_ends_with_one_newline_and_holds_nothing_of_the_machine() => WithRepository((results, project) =>
    {
        using var red = Of(Stub, (SumId, SumBody));
        Red(red, results, project);

        var files = Directory.GetFiles(project.FullName, "*", SearchOption.AllDirectories);
        Assert.HasCount(1, files, "The report left other files in the test project: " + string.Join(", ", files));
        var bytes = File.ReadAllBytes(files[0]);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.IsFalse(text.Contains('\r'), "CR in a committed record.");
        Assert.IsTrue(text.EndsWith('\n') && !text.EndsWith("\n\n", StringComparison.Ordinal), "The record must end with exactly one newline.");
        Assert.IsFalse(bytes.AsSpan().StartsWith((byte[])[0xEF, 0xBB, 0xBF]), "No byte order mark.");
        // 짧은 이름은 토큰이나 해시에 우연히 들어 있을 수 있으므로 여섯 글자 이상만 본다.
        foreach (var machine in ((string[])[results.FullName, project.FullName, Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar), Environment.MachineName, Environment.UserName]).Where(m => m.Length >= 6))
            Assert.IsFalse(text.Contains(machine, StringComparison.OrdinalIgnoreCase), $"The record holds '{machine}':\n{text}");
    });

    /// <summary>
    /// 두 머신이 같은 코드로 red를 얻으면 같은 기록 파일(이름과 바이트)을 쓴다. 문화권, 병렬 정도, 결과 폴더와 테스트 프로젝트의 경로,
    /// 시각이 달라도 같다. 다르면 같은 red를 두 사람이 커밋할 때마다 충돌한다.
    /// </summary>
    [TestMethod]
    public void Record_files_are_the_same_on_any_machine()
    {
        string[] ids = [SumId, "Sample.Verdict.Sum2", "Sample.Verdict.주문+총액"];

        Dictionary<string, byte[]> RedIn(string culture, int parallelism)
        {
            Dictionary<string, byte[]> files = [with(StringComparer.Ordinal)];
            WithRepository((results, project) => WithCulture(culture, () =>
            {
                using var red = Of(Stub, [.. ids.Select(id => (id, SumBody))]);
                red.RunInto(results.FullName, parallelism: parallelism);
                Assert.AreEqual(1, Report(results.FullName, project.FullName, Record).ExitCode);
                foreach (var file in RecordFiles(project)) files[Path.GetRelativePath(project.FullName, file.FullName)] = File.ReadAllBytes(file.FullName);
                return 0;
            }));
            return files;
        }

        var first = RedIn("tr-TR", 1);
        Thread.Sleep(1100);
        var second = RedIn("", 8);

        Assert.HasCount(ids.Length, first, string.Join(", ", first.Keys));
        CollectionAssert.AreEqual(first.Keys.Order(StringComparer.Ordinal).ToList(), second.Keys.Order(StringComparer.Ordinal).ToList());
        foreach (var (name, bytes) in first) CollectionAssert.AreEqual(bytes, second[name], name);
    }

    /// <summary>
    /// 이미 유효한 기록이 있는 property를 같은 본문으로 다시 red로 돌리면 기록을 고치지 않는다. 무작위 탐색(Explore)이 다른 seed로 다른
    /// 토큰을 찾아도 그렇다. 있는 기록을 고치지 않는 것은 회귀 기억의 규칙과 같다.
    /// </summary>
    [TestMethod]
    public void Red_again_with_the_same_body_keeps_the_record() => WithRepository((results, project) =>
    {
        using var red = Of(Stub, [(SumId, SumBody, "new PropertyOptions { Explore = true }")]);
        var firstToken = Red(red, results, project)[SumId].ReplayToken;
        var before = File.ReadAllBytes(RecordOf(project, SumId).File.FullName);

        using var again = red.Rerun();
        var secondToken = Red(again, results, project)[SumId].ReplayToken;

        Assert.AreNotEqual(firstToken, secondToken, "Precondition: exploration found the failure with another seed.");
        var records = Records(project);
        Assert.HasCount(1, records);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(records[SumId].File.FullName), "Recording the same body again changed the committed record.");
    });

    /// <summary>
    /// 본문을 고치면 기록은 무효다. 고친 본문으로 다시 red를 얻으면 기록을 그 본문의 것으로 바꾸고(파일은 여전히 하나), 그 뒤 green은
    /// 증명됨이다.
    /// </summary>
    [TestMethod]
    public void Red_after_a_body_change_replaces_the_record_and_proves_the_new_body() => WithRepository((results, project) =>
    {
        var changed = SumBody.Replace("Gen.Int(1, 100)", "Gen.Int(1, 50)", StringComparison.Ordinal);
        using (var red = Of(Stub, (SumId, SumBody)))
            Red(red, results, project);
        var oldBody = RecordOf(project, SumId).Record.GetProperty("codeHash").GetString();

        using (var green = Of(Impl, (SumId, changed)))
        {
            var outdated = Green(green, results, project);
            Assert.AreEqual(NotProven, outdated.Verdict(SumId), outdated.Stdout);
            Assert.AreEqual("outdated", outdated.RedOf(SumId), outdated.Stdout);
        }

        using (var red = Of(Stub, (SumId, changed)))
            Red(red, results, project);
        Assert.HasCount(1, RecordFiles(project), string.Join(", ", RecordFiles(project).Select(f => f.Name)));
        Assert.AreNotEqual(oldBody, RecordOf(project, SumId).Record.GetProperty("codeHash").GetString(), "The record still holds the old code hash.");

        using var final = Of(Impl, (SumId, changed));
        var run = Green(final, results, project);

        Assert.AreEqual(Proven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual(0, run.ExitCode);
    });

    /// <summary>
    /// 여러 report가 한 테스트 프로젝트에 동시에 기록을 써도(에이전트 여럿, IDE와 터미널) 예외 없이 읽을 수 있는 기록 하나가 남고,
    /// 쓰다 만 임시 파일이 남지 않는다.
    /// </summary>
    [TestMethod]
    public void Concurrent_reports_leave_one_readable_record_per_property() => WithRepository((results, project) =>
    {
        using var red = Of(Stub, (SumId, SumBody), (OtherId, SumBody));
        red.RunInto(results.FullName);

        var exitCodes = new int[16];
        Parallel.For(0, exitCodes.Length, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i => exitCodes[i] = Report(results.FullName, project.FullName, Record).ExitCode);

        CollectionAssert.AreEqual(Enumerable.Repeat(1, exitCodes.Length).ToList(), exitCodes.ToList());
        var files = RecordFiles(project);
        Assert.HasCount(2, files, string.Join(", ", files.Select(f => f.Name)));
        CollectionAssert.AreEquivalent((string[])[SumId, OtherId], Records(project).Keys.ToList());
    });

    /// <summary>
    /// 파일 이름으로 겹칠 수 있는 ID(유니코드 정규화만 다름, Windows 예약 이름, 점으로 끝남, 아주 긺)도 제 기록을 따로 갖는다. 한 ID의
    /// 기록이 다른 ID를 증명하지 않는다.
    /// </summary>
    [TestMethod]
    public void IDs_that_collide_as_file_names_keep_their_own_records() => WithRepository((results, project) =>
    {
        const string Composed = "Sample.Verdict.é";
        const string Decomposed = "Sample.Verdict.é";
        string[] reds = [Composed, "CON", "Sample.Verdict.ends with a dot.", "Sample.Verdict." + new string('x', 400)];

        using (var red = Of(Stub, [.. reds.Select(id => (id, SumBody)), (Decomposed, PassingBody)]))
        {
            red.RunInto(results.FullName);
            Assert.AreEqual(1, Report(results.FullName, project.FullName, Record).ExitCode);
        }

        CollectionAssert.AreEquivalent(reds, Records(project).Keys.ToList());
        Assert.IsTrue(RecordFiles(project).All(f => IsPortableName(f.Name)), string.Join(", ", RecordFiles(project).Select(f => f.Name)));

        using var green = Of(Impl, [.. reds.Select(id => (id, SumBody)), (Decomposed, PassingBody)]);
        var run = Green(green, results, project);

        foreach (var id in reds) Assert.AreEqual(Proven, run.Verdict(id), id);
        Assert.AreEqual(NotProven, run.Verdict(Decomposed), "The record of the composed form proved the decomposed form.\n" + run.Stdout);
        Assert.AreEqual(2, run.ExitCode);
    });

    /// <summary>
    /// 이미 있는 코드의 red(`ADR 0023`): 구현이 이미 있던 코드에 stub을 바꿔 넣은 실행을 --retrofit으로 알리면(Q411), 그때 쓴
    /// 기록에 "retrofit": true를 표시한다. 그 red 다음의 green도 증명됨이고, 리포트의 red 값은 retrofit이다.
    /// </summary>
    [TestMethod]
    public void Retrofit_switch_marks_the_records_it_writes_and_the_proof_shows_it() => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            Red(red, results, project, "--retrofit");

        var record = RecordOf(project, SumId).Record;
        Assert.IsTrue(record.TryGetProperty("retrofit", out var retrofit) && retrofit.ValueKind == JsonValueKind.True, record.ToString());
        Assert.IsFalse(record.TryGetProperty("stub", out _), record.ToString());

        using var green = Of(Impl, (SumId, SumBody));
        var run = Green(green, results, project);

        Assert.AreEqual(Proven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual("retrofit", run.RedOf(SumId), run.Stdout);
        Assert.AreEqual(0, run.ExitCode);
    });

    /// <summary>--record --retrofit은 기록을 지어내지 않는다. 반증이 없는 실행에서는 아무것도 쓰지 않고, 통과는 그대로 증명 아님이다.</summary>
    [TestMethod]
    public void Retrofit_switch_without_a_refutation_writes_nothing() => WithRepository((results, project) =>
    {
        using var green = Of(Impl, (SumId, SumBody));

        var run = Green(green, results, project, Record, "--retrofit");

        Assert.IsEmpty(RecordFiles(project));
        Assert.AreEqual(NotProven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual(2, run.ExitCode);
    });

    /// <summary>
    /// 증거는 이번 세션의 결과뿐이다(Q439). 앞 세션의 실행이나 옛 빌드에서 실패한 결과가 폴더에 남아 있어도, 이번 세션에서 돌지 않은 property의
    /// red 기록은 쓰지 않는다. 옛 빌드의 실패를 지금 본문의 해시로 기록하면, 그 사이에 약하게 고친 본문이 red를 얻는다.
    /// </summary>
    [TestMethod]
    [DataRow(true, DisplayName = "earlier session of the same build")]
    [DataRow(false, DisplayName = "earlier session of an older build")]
    public void Failure_outside_this_run_is_not_recorded(bool sameBuild) => WithRepository((results, project) =>
    {
        using var red = Of(Stub, (SumId, SumBody), (OtherId, PassingBody));
        WithVariable(SessionVariable, "earlier-session", () =>
            Assert.IsInstanceOfType<PropertyFailedException>(red.RunInto(results.FullName)[SumId], "Precondition: the stub fails."));

        using var later = sameBuild ? red.Rerun() : Of(Impl, (SumId, SumBody.Replace("Gen.Int(1, 100)", "Gen.Int(1, 1)", StringComparison.Ordinal)), (OtherId, PassingBody));
        later.RunInto(results.FullName, [OtherId]);
        var run = Report(results.FullName, project.FullName, Record);

        Assert.AreEqual(NotRun, run.Verdict(SumId), run.Stdout);
        Assert.IsEmpty(RecordFiles(project), string.Join(", ", RecordFiles(project).Select(f => f.Name)));
    });

    /// <summary>
    /// Q401: --record 없는 report는 .proofmark/를 읽기만 한다. CI가 이렇게 부른다. 실패가 있어도, 본문이 바뀌어 기록이 낡았어도, 기록이
    /// 없는 property가 실패해도 아무 파일도 만들거나 고치지 않는다(바이트와 수정 시각이 그대로).
    /// </summary>
    [TestMethod]
    public void Report_without_record_flag_never_touches_the_proofmark_folder() => WithRepository((results, project) =>
    {
        using (var red = Of(Stub, (SumId, SumBody)))
            Red(red, results, project);
        var folder = Path.Combine(project.FullName, ".proofmark");
        var past = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (var file in RecordFiles(project)) File.SetLastWriteTimeUtc(file.FullName, past);
        var before = Snapshot(folder);

        var changed = SumBody.Replace("Gen.Int(1, 100)", "Gen.Int(1, 50)", StringComparison.Ordinal);
        using var failing = Of(Stub, (SumId, changed), (OtherId, SumBody));
        Assert.IsTrue(failing.RunInto(results.FullName).Values.All(o => o is PropertyFailedException), "Precondition: both properties fail.");
        var run = Report(results.FullName, project.FullName);

        Assert.AreEqual(1, run.ExitCode, run.Stderr);
        CollectionAssert.AreEqual(before, Snapshot(folder), "A report without --record changed .proofmark/.");

        var fresh = NewProject();
        try
        {
            Assert.AreEqual(1, Report(results.FullName, fresh.FullName).ExitCode);
            Assert.IsEmpty(fresh.GetFileSystemInfos(), "A report without --record created files in a project that had none.");
        }
        finally
        {
            Delete(fresh);
        }
    });

    /// <summary>.proofmark/ 아래 모든 항목의 상대 경로, 수정 시각, 바이트.</summary>
    static List<string> Snapshot(string folder) =>
    [
        .. new DirectoryInfo(folder).GetFileSystemInfos("*", SearchOption.AllDirectories)
            .OrderBy(f => f.FullName, StringComparer.Ordinal)
            .Select(f => $"{Path.GetRelativePath(folder, f.FullName)}|{f.LastWriteTimeUtc.Ticks}|{(f is FileInfo file ? Convert.ToHexString(File.ReadAllBytes(file.FullName)) : "dir")}"),
    ];

    /// <summary>
    /// Q401: 쓰는지는 --record만 정한다. 환경 변수 CI가 참이어도 --record 없는 report는 쓰지 않고, --record가 있으면 쓴다. 리포트와 종료
    /// 코드, 쓴 기록의 바이트도 CI가 없을 때와 같다.
    /// </summary>
    [TestMethod]
    [DataRow("true")]
    [DataRow("1")]
    public void CI_variable_changes_nothing(string ci) => WithRepository((results, project) =>
    {
        using var red = Of(Stub, (SumId, SumBody));
        red.RunInto(results.FullName);
        var other = NewProject();
        try
        {
            CliRun readOnly = null!, recording = null!;
            WithVariable("CI", ci, () =>
            {
                readOnly = Report(results.FullName, project.FullName);
                Assert.IsEmpty(RecordFiles(project), "With CI set, a report without --record wrote a red record.");
                recording = Report(results.FullName, project.FullName, Record);
            });
            CliRun plainReadOnly = null!, plainRecording = null!;
            WithVariable("CI", null, () =>
            {
                plainReadOnly = Report(results.FullName, other.FullName);
                plainRecording = Report(results.FullName, other.FullName, Record);
            });

            Assert.AreEqual((plainReadOnly.ExitCode, plainReadOnly.Stdout), (readOnly.ExitCode, readOnly.Stdout));
            Assert.AreEqual((plainRecording.ExitCode, plainRecording.Stdout), (recording.ExitCode, recording.Stdout));
            var written = RecordOf(project, SumId).File;
            CollectionAssert.AreEqual(File.ReadAllBytes(RecordOf(other, SumId).File.FullName), File.ReadAllBytes(written.FullName), "With CI set, --record wrote another record.");
        }
        finally
        {
            Delete(other);
        }
    });

    /// <summary>테스트 프로젝트를 주지 않은 report는 red 기록을 읽지도 쓰지도 않는다. 통과는 증명 아님이다.</summary>
    [TestMethod]
    public void Report_without_a_project_reads_and_writes_no_record() => WithRepository((results, project) =>
    {
        var here = Path.Combine(Directory.GetCurrentDirectory(), ".proofmark");
        var existedHere = Directory.Exists(here);
        using (var red = Of(Stub, (SumId, SumBody)))
        {
            red.RunInto(results.FullName);
            Assert.AreEqual(1, Report(results.FullName).ExitCode);
        }

        Assert.AreEqual(existedHere, Directory.Exists(here), "report without --project wrote into the working directory.");
        Assert.IsEmpty(RecordFiles(project));

        using (var red = Of(Stub, (SumId, SumBody)))
            Red(red, results, project);
        using var green = Of(Impl, (SumId, SumBody));
        green.RunInto(results.FullName);
        var run = Report(results.FullName);

        Assert.AreEqual(NotProven, run.Verdict(SumId), "A report without the project read a red record from somewhere.\n" + run.Stdout);
        Assert.AreEqual(2, run.ExitCode);
    });

    /// <summary>
    /// 없는 테스트 프로젝트 폴더(오타)는 오류다. 그 자리에 폴더와 기록을 만들지 않고, 0으로 끝나지 않으며, 그 경로를 알린다.
    /// 오타 자리에 쓴 기록은 커밋되지 않고, 다음 report는 기록이 없어 거짓으로 남은 작업을 낸다.
    /// </summary>
    [TestMethod]
    public void Missing_project_folder_is_an_error_that_creates_nothing() => WithRepository((results, project) =>
    {
        var typo = Path.Combine(project.FullName, "Shop.Tsets");
        using var red = Of(Stub, (SumId, SumBody));
        red.RunInto(results.FullName);

        var run = Report(results.FullName, typo, Record);

        Assert.IsFalse(run.ExitCode is 0 or 1 or 2, $"exit code {run.ExitCode}: a missing project folder is no verdict.\n{run.Stderr}");
        Assert.IsFalse(Directory.Exists(typo), "The report created the mistyped project folder.");
        StringAssert.Contains(run.Stderr, "Shop.Tsets");
    });
}
