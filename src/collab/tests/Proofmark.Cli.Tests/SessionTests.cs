using System.Text.Json;
using System.Text.RegularExpressions;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 깨끗한 실행의 증거(#80). Q439: 환경 변수 PROOFMARK_SESSION이 있으면 엔진은 그 값을 ID 목록과 결과 파일에 적고, report --session &lt;값&gt;은 그 값이
/// 적힌 파일만 증거로 센다. ID 목록이나 결과가 다른 세션의 것이거나 세션이 없으면 그 property는 not-run이다. 이번에 돌지 않은 어셈블리와, 쓸 수 없게
/// 된 폴더에 남은 지난 결과가 그렇다. Q444(Q440을 대체): --session 없는 report는 판정하지 않고 사용법 오류(64)로 proofmark test나 --session을 알린다.
/// Q441: report는 폴더 하나만 판정하고 다른 폴더의 조각을 합치지 않는다. 같은 세션으로 한 폴더에 쓴 두 프로세스의 통과는 모두 센다(Q504).
/// 초안 밖 가정(#80): 파일의 멤버 이름은 리포트와 같은 "session"이고, 값은 받은 글자 그대로이며 서수로 비교한다. 리포트 JSON의 "session"은 맨 앞
/// 멤버이고 "gates"보다 앞선다. 환경 변수가 없거나 비었거나 공백뿐이면 파일에 세션 멤버가 없고, 바이트는 이 기능 전과 같다(결정성 장비가 결과 파일을
/// "run"만 빼고 바이트로 비교한다).
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class SessionTests
{
    const string P = "Sample.Session.P";
    const string Q = "Sample.Session.Q";

    /// <summary>이번 CI 실행의 세션과, 그 앞 실행의 세션.</summary>
    const string This = "ci-1234-1";
    const string Other = "ci-1233-1";

    /// <summary>따옴표, 역슬래시, 공백, 슬래시, 한글, 라틴 확장 문자가 든 세션. 이스케이프나 정규화가 끼면 값이 바뀐다.</summary>
    const string Awkward = "run 42/attempt \"1\" \\ 주문 é";

    /// <summary>DataRow에서 "변수를 지운다"를 뜻하는 값.</summary>
    const string NoSession = "(none)";

    static readonly Spec PassingP = new(P, Passes);
    static readonly Spec FailingQ = new(Q, Throws);
    static readonly Spec PassingQ = new(Q, Passes);

    static readonly Regex RunField = new("\"run\":\"[0-9a-f-]{36}\"", RegexOptions.CultureInvariant);

    static CliRun ReportIn(string directory, string session, params string[] flags) => Judge(["--results", directory, "--session", session, .. flags]);

    /// <summary>세션을 정하고 고른 property들을 돌린다. null이면 환경 변수를 지운다.</summary>
    static void RunIn(string? session, Build build, string directory, IEnumerable<string>? which = null) =>
        WithVariable(SessionVariable, session, () => build.RunInto(directory, which));

    /// <summary>폴더의 엔진 파일(ID 목록과 결과 파일)을 파일 이름마다 읽는다.</summary>
    static SortedDictionary<string, JsonElement> EngineFiles(string directory)
    {
        SortedDictionary<string, JsonElement> files = [with(StringComparer.Ordinal)];
        foreach (var file in Directory.GetFiles(directory).Where(f => f.EndsWith(".ids.json", StringComparison.Ordinal) || f.EndsWith(".result.json", StringComparison.Ordinal)))
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file));
            files[Path.GetFileName(file)] = document.RootElement.Clone();
        }

        return files;
    }

    static string? SessionOf(JsonElement file) =>
        file.TryGetProperty("session", out var session) ? session.ValueKind == JsonValueKind.String ? session.GetString() : $"(not a string: {session})" : null;

    static string Show(SortedDictionary<string, JsonElement> files) => string.Join("\n", files.Select(f => $"{f.Key}: {f.Value}"));

    static void InFolder(Action<string> action)
    {
        var directory = NewDirectory();
        try
        {
            action(directory.FullName);
        }
        finally
        {
            Delete(directory);
        }
    }

    // ---- 엔진: 세션 적기 ----

    /// <summary>Q439: 세션이 있으면 ID 목록과 모든 결과 파일(통과, 실패)에 그 값을 받은 글자 그대로 적는다.</summary>
    [TestMethod]
    [DataRow(This)]
    [DataRow(Awkward)]
    public void Engine_stamps_the_session_into_the_ID_list_and_every_result_file(string session) => InFolder(directory =>
    {
        using var build = Build.Of([PassingP, FailingQ]);

        RunIn(session, build, directory);
        var files = EngineFiles(directory);

        Assert.HasCount(3, files, Show(files));
        foreach (var (name, file) in files) Assert.AreEqual(session, SessionOf(file), $"{name}: {file}");
    });

    /// <summary>
    /// 결정성: 세션이 없으면(변수가 없음, 빈 값, 공백뿐) 파일에 세션 멤버가 없고, 바이트는 변수가 없는 실행과 "run"만 다르다. 결정성 장비는 결과 폴더를
    /// "run"만 빼고 바이트로 비교하므로, 변수가 없는 실행에 다른 값이 끼면 그 측정이 깨진다.
    /// </summary>
    [TestMethod]
    [DataRow("", DisplayName = "empty")]
    [DataRow(" \t", DisplayName = "whitespace")]
    public void Without_a_session_the_files_carry_no_stamp_and_keep_their_bytes(string blank)
    {
        var unset = NewDirectory();
        var empty = NewDirectory();
        using var build = Build.Of([PassingP, FailingQ]);
        using var rerun = build.Rerun();
        try
        {
            RunIn(null, build, unset.FullName);
            RunIn(blank, rerun, empty.FullName);

            foreach (var (name, file) in EngineFiles(unset.FullName))
                Assert.IsFalse(file.TryGetProperty("session", out _), $"Unset variable: {name}: {file}");
            var expected = unset.GetFiles().Select(f => f.Name).Order(StringComparer.Ordinal).ToList();
            CollectionAssert.AreEqual(expected, empty.GetFiles().Select(f => f.Name).Order(StringComparer.Ordinal).ToList());
            foreach (var name in expected)
                Assert.AreEqual(WithoutRun(Path.Combine(unset.FullName, name)), WithoutRun(Path.Combine(empty.FullName, name)), $"PROOFMARK_SESSION=\"{blank}\" changed {name}.");
        }
        finally
        {
            Delete(unset);
            Delete(empty);
        }

        static string WithoutRun(string path) => RunField.Replace(File.ReadAllText(path), "\"run\":\"(excluded)\"");
    }

    /// <summary>세션은 멤버 하나만 더한다. 다른 멤버의 이름, 순서, 값은 세션이 없는 실행과 같다("run"만 실행마다 다르다). 파일은 이름이 아니라
    /// 안에 적은 어셈블리나 ID로 짝짓는다. 망가진 파일도 어느 세션의 것인지 알려면 이름에 세션이 드러날 수 있어야 하기 때문이다(#187).</summary>
    [TestMethod]
    public void Session_adds_one_member_and_changes_nothing_else()
    {
        var unset = NewDirectory();
        var stamped = NewDirectory();
        using var build = Build.Of([PassingP, FailingQ]);
        using var rerun = build.Rerun();
        try
        {
            RunIn(null, build, unset.FullName);
            RunIn(This, rerun, stamped.FullName);
            var before = EngineFiles(unset.FullName);
            var after = EngineFiles(stamped.FullName);

            var keys = after.Values.ToDictionary(Key, StringComparer.Ordinal);
            CollectionAssert.AreEquivalent(before.Values.Select(Key).ToList(), keys.Keys.ToList());
            foreach (var file in before.Values)
            {
                var same = keys[Key(file)];
                Assert.AreEqual(This, SessionOf(same), $"{same}");
                CollectionAssert.AreEqual(Members(file), Members(same).Where(m => !m.StartsWith("session=", StringComparison.Ordinal)).ToList(), $"{file}\n{same}");
            }
        }
        finally
        {
            Delete(unset);
            Delete(stamped);
        }

        static string Key(JsonElement file) => file.TryGetProperty("id", out var id) ? "result " + id.GetString() : "list " + file.GetProperty("assembly").GetString();

        static List<string> Members(JsonElement file) => [.. file.EnumerateObject().Where(m => m.Name != "run").Select(m => m.Name + "=" + m.Value.GetRawText())];
    }

    // ---- report --session ----

    /// <summary>
    /// Q439: report --session은 그 세션이 적힌 파일만 센다. 같은 폴더를 다른 세션으로 보면 모든 property가 not-run이고, 실패도 세지 않아 2다.
    /// 리포트는 맨 앞 멤버 "session"에 받은 값을 싣는다.
    /// </summary>
    [TestMethod]
    public void Session_report_counts_only_files_of_that_session() => InFolder(directory =>
    {
        using var build = Build.Of([PassingP, FailingQ]);
        RunIn(This, build, directory);

        var same = ReportIn(directory, This);
        var other = ReportIn(directory, Other);

        Assert.AreEqual(1, same.ExitCode, same.Stdout + same.Stderr);
        Assert.AreEqual(NotProven, same.Verdict(P));
        Assert.AreEqual("failed", same.Verdict(Q));
        Assert.AreEqual(This, same.Root.GetProperty("session").GetString());
        Assert.AreEqual(NotRun, other.Verdict(P), other.Stdout);
        Assert.AreEqual(NotRun, other.Verdict(Q), "A failure from another session is not evidence either.");
        Assert.AreEqual(2, other.ExitCode, other.Stderr);
        Assert.AreEqual(Other, other.Root.GetProperty("session").GetString());
    });

    /// <summary>세션은 서수로 비교한다. 대소문자, 유니코드 정규화, 앞뒤 공백이 다르면 다른 세션이다. 받은 글자 그대로면 같은 세션이다.</summary>
    [TestMethod]
    [DataRow("ci-1", "CI-1", DisplayName = "case")]
    [DataRow("주문-é", "주문-é", DisplayName = "normalization")]
    [DataRow("ci-1", "ci-1 ", DisplayName = "trailing space")]
    public void Session_is_compared_ordinally(string stamped, string asked) => InFolder(directory =>
    {
        using var build = Build.Of([PassingP]);
        RunIn(stamped, build, directory);

        var exact = ReportIn(directory, stamped);
        var near = ReportIn(directory, asked);

        Assert.AreEqual(NotProven, exact.Verdict(P), exact.Stdout + exact.Stderr);
        Assert.AreEqual(NotRun, near.Verdict(P), near.Stdout);
        Assert.AreEqual(2, near.ExitCode);
    });

    /// <summary>Q439: 세션 없이 쓴 파일(이 기능 전의 엔진, 변수를 잊은 실행)은 어느 세션의 증거도 아니다.</summary>
    [TestMethod]
    public void Files_without_a_session_are_not_evidence_for_a_session_report() => InFolder(directory =>
    {
        using var build = Build.Of([PassingP, FailingQ]);
        RunIn(null, build, directory);

        var run = ReportIn(directory, This);

        Assert.AreEqual(NotRun, run.Verdict(P), run.Stdout);
        Assert.AreEqual(NotRun, run.Verdict(Q), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// Q439: 이번 세션에 돌지 않은 어셈블리의 지난 결과는 증거가 아니다. 두 어셈블리가 한 폴더에 쓰고, 이번 세션에는 하나만 돌았다. 돌지 않은 어셈블리의
    /// property는 not-run이고 리포트는 2다.
    /// </summary>
    [TestMethod]
    public void Assembly_that_did_not_run_in_this_session_is_not_run() => InFolder(directory =>
    {
        using var first = Build.Of([PassingP], "FirstTests");
        using var second = Build.Of([PassingQ], "SecondTests");
        using var firstAgain = first.Rerun();
        RunIn(Other, first, directory);
        RunIn(Other, second, directory);
        RunIn(This, firstAgain, directory);

        var session = ReportIn(directory, This);

        Assert.AreEqual(NotProven, session.Verdict(P), session.Stdout + session.Stderr);
        Assert.AreEqual(NotRun, session.Verdict(Q), "SecondTests did not run in this session.\n" + session.Stdout);
        Assert.AreEqual(2, session.ExitCode);
    });

    /// <summary>
    /// 공격(#80): 다른 세션의 ID 목록은 증거가 아니므로 같은 ID를 쓴 이번 세션의 어셈블리를 막지 않는다. 테스트 어셈블리의 이름을 바꾸고 --results 폴더를
    /// 다시 쓰면 옛 이름의 목록이 남는다. 그 목록 때문에 판정하지 못하면(65) 이번 세션의 결과가 남의 파일에 묶인다. 리포트의 그 ID는 이번 세션 목록의
    /// 것이다(옛 목록이 파일 이름 순으로 앞서도). 같은 세션의 두 어셈블리가 같은 ID를 쓰면 여전히 오류다(EvidenceTests).
    /// </summary>
    [TestMethod]
    public void Stale_list_of_another_session_does_not_block_the_same_ID_in_this_session() => InFolder(directory =>
    {
        using var renamedAway = Build.Of([PassingP], "FirstTests");
        using var current = Build.Of([PassingP], "SecondTests");
        RunIn(Other, renamedAway, directory);
        RunIn(This, current, directory);

        var run = ReportIn(directory, This);

        Assert.AreEqual(2, run.ExitCode, run.Stderr);
        Assert.IsFalse(run.Stderr.Contains("more than one test assembly", StringComparison.Ordinal), run.Stderr);
        Assert.AreEqual(NotProven, run.Verdict(P), "P passed in this session; the stale list of FirstTests must not hide it.\n" + run.Stdout);
    });

    /// <summary>
    /// Q439: ID 목록이 이번 세션의 것이어도 결과가 다른 세션의 것이거나 세션이 없으면 not-run이다. 같은 실행(run) 안에서 세션이 바뀐 경우다.
    /// 목록이 다른 세션의 것이면 그 어셈블리의 property는 모두 not-run이다.
    /// </summary>
    [TestMethod]
    [DataRow(Other, DisplayName = "result of another session")]
    [DataRow(NoSession, DisplayName = "result without a session")]
    public void Result_of_another_session_is_not_run_even_within_one_run(string given) => InFolder(directory =>
    {
        var earlier = given == NoSession ? null : given;
        using var build = Build.Of([PassingP, PassingQ]);
        RunIn(earlier, build, directory, [P]);
        RunIn(This, build, directory, [Q]);

        var run = ReportIn(directory, This);

        Assert.AreEqual(NotRun, run.Verdict(P), run.Stdout);
        Assert.AreEqual(NotProven, run.Verdict(Q), run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode);
        if (earlier is not null)
        {
            var listOfAnother = ReportIn(directory, earlier);
            Assert.AreEqual(NotRun, listOfAnother.Verdict(P), "The ID list now belongs to another session.\n" + listOfAnother.Stdout);
            Assert.AreEqual(NotRun, listOfAnother.Verdict(Q), listOfAnother.Stdout);
        }
    });

    /// <summary>
    /// Q439: 결과 폴더가 쓸 수 없게 되면 엔진은 지난 실행의 파일을 바꾸지 못한다. 기본 폴더(PROOFMARK_RESULTS 없음)는 쓰지 못해도 property를 통과시키므로
    /// (Q390), 지난 세션의 결과가 그대로 남는다. 이번 세션의 리포트는 그것을 세지 않는다. Windows는 파일을 지우지 못하게 열어 두고 폴더에 파일을 만들지
    /// 못하게 하는 거부 항목을 더한다(엔진은 세션마다 새 이름의 파일을 만든다). 그 밖의 OS는 폴더의 쓰기 권한을 뺀다. 그래도 쓸 수 있으면(root) 이 조건을 만들 수 없으므로 판정을 보류한다.
    /// </summary>
    [TestMethod]
    public void Old_files_in_a_folder_that_became_unwritable_are_not_evidence()
    {
        var folder = new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "proofmark"));
        Delete(folder);
        using var build = Build.Of([PassingP, PassingQ]);
        using var rerun = build.Rerun();
        try
        {
            RunDefault(Other, build);
            var before = Snapshot(folder.FullName);
            Assert.AreEqual(NotProven, ReportIn(folder.FullName, Other).Verdict(P), "Precondition: the earlier session left its evidence.");

            Dictionary<string, Exception?> outcomes = [];
            using (Unwritable(folder.FullName))
            {
                outcomes = RunDefault(This, rerun);
                if (!Snapshot(folder.FullName).SequenceEqual(before))
                    Assert.Inconclusive("The engine could still replace the files, so the folder was not unwritable here (for example, running as root).");
            }

            var run = ReportIn(folder.FullName, This);

            Assert.IsNull(outcomes[P], $"A passing property still passes when the default folder cannot be written (Q390): {outcomes[P]}");
            Assert.AreEqual(NotRun, run.Verdict(P), run.Stdout);
            Assert.AreEqual(NotRun, run.Verdict(Q), run.Stdout);
            Assert.AreEqual(2, run.ExitCode, run.Stderr);
        }
        finally
        {
            Delete(folder);
        }

        // RunInto는 PROOFMARK_RESULTS를 정하므로(정한 폴더는 쓰지 못하면 실패한다), 기본 폴더에는 변수 없이 property를 하나씩 돌린다.
        static Dictionary<string, Exception?> RunDefault(string session, Build build)
        {
            Dictionary<string, Exception?> outcomes = [];
            WithVariable(ResultsVariable, null, () => WithVariable(SessionVariable, session, () =>
            {
                foreach (var id in build.Ids) outcomes[id] = build.Run(id);
            }));
            return outcomes;
        }

        static List<string> Snapshot(string directory) =>
            [.. Directory.GetFiles(directory).Order(StringComparer.Ordinal).Select(f => Path.GetFileName(f) + "\n" + File.ReadAllText(f))];
    }

    /// <summary>폴더를 쓸 수 없게 한다. 돌려준 값을 버리면 되돌린다.</summary>
    static IDisposable Unwritable(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            List<FileStream> held = [.. Directory.GetFiles(directory).Select(f => new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read))];
            var denied = DenyCreatingFiles(directory);
            return new Undo(() =>
            {
                denied.Dispose();
                held.ForEach(h => h.Dispose());
            });
        }

        return UnwritableOnUnix(directory);
    }

    /// <summary>이 사용자가 폴더에 파일을 만들거나 쓰지 못하게 하는 거부 항목을 더한다. 돌려준 값을 버리면 그 항목을 뺀다.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    static Undo DenyCreatingFiles(string directory)
    {
        var folder = new DirectoryInfo(directory);
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var rule = new System.Security.AccessControl.FileSystemAccessRule(user,
            System.Security.AccessControl.FileSystemRights.CreateFiles | System.Security.AccessControl.FileSystemRights.CreateDirectories
            | System.Security.AccessControl.FileSystemRights.WriteData | System.Security.AccessControl.FileSystemRights.AppendData
            | System.Security.AccessControl.FileSystemRights.DeleteSubdirectoriesAndFiles,
            System.Security.AccessControl.AccessControlType.Deny);
        var security = folder.GetAccessControl();
        security.AddAccessRule(rule);
        folder.SetAccessControl(security);
        return new Undo(() =>
        {
            var restored = folder.GetAccessControl();
            restored.RemoveAccessRule(rule);
            folder.SetAccessControl(restored);
        });
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    static Undo UnwritableOnUnix(string directory)
    {
        var mode = File.GetUnixFileMode(directory);
        File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return new Undo(() => File.SetUnixFileMode(directory, mode));
    }

    sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    // ---- 조각(Q441) ----

    /// <summary>
    /// Q504: 같은 어셈블리의 두 프로세스가 같은 세션으로 한 폴더에 쓰면 둘의 통과를 모두 센다. Q441은 앞 조각을 not-run으로 보았다. 그런데 실패한
    /// 테스트만 다시 돌리는 재시도가 남기는 파일은 두 조각이 남기는 파일과 같다. 앞의 통과를 버리면 모두 통과한 사용자가 0을 보지 못하고, 함께 도는 두
    /// 프로세스의 판정이 불러온 순서에 달린다. 같은 세션, 같은 빌드이므로 그 사이에 코드가 바뀌지 않았다. 폴더가 다르면 여전히 합치지 않는다(아래).
    /// </summary>
    [TestMethod]
    public void Shards_of_one_assembly_in_one_session_and_folder_both_count() => InFolder(directory =>
    {
        using var shard1 = Build.Of([PassingP, PassingQ]);
        using var shard2 = shard1.Rerun();
        RunIn(This, shard1, directory, [P]);
        RunIn(This, shard2, directory, [Q]);

        var run = ReportIn(directory, This);

        // #226: stub 실행이 없는 통과는 증명 아님이라 2다(예전에는 red 기록이 없어서였다, Q383).
        Assert.AreEqual(NotProven, run.Verdict(P), run.Stdout + run.Stderr);
        Assert.AreEqual(NotProven, run.Verdict(Q), run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode);
    });

    /// <summary>Q441: 조각마다 폴더를 따로 두면 리포트는 제 폴더만 판정한다. 다른 폴더의 조각이 돌린 property는 not-run이다.</summary>
    [TestMethod]
    public void Report_judges_one_folder_and_does_not_merge_shards()
    {
        var a = NewDirectory();
        var b = NewDirectory();
        using var shard1 = Build.Of([PassingP, PassingQ]);
        using var shard2 = shard1.Rerun();
        try
        {
            RunIn(This, shard1, a.FullName, [P]);
            RunIn(This, shard2, b.FullName, [Q]);

            var first = ReportIn(a.FullName, This);
            var second = ReportIn(b.FullName, This);

            Assert.AreEqual(NotProven, first.Verdict(P), first.Stdout + first.Stderr);
            Assert.AreEqual(NotRun, first.Verdict(Q), first.Stdout);
            Assert.AreEqual(NotRun, second.Verdict(P), second.Stdout);
            Assert.AreEqual(NotProven, second.Verdict(Q), second.Stdout);
            Assert.AreEqual(2, first.ExitCode);
            Assert.AreEqual(2, second.ExitCode);
        }
        finally
        {
            Delete(a);
            Delete(b);
        }
    }

    // ---- 리포트의 모양 ----

    /// <summary>
    /// Q444(Q440을 대체): 세션 없는 report는 판정하지 않는다. 결과 폴더에 지난 실행의 통과가 있어도 리포트를 쓰지 않고 사용법 오류(64)로 끝나며,
    /// 표준 오류는 테스트를 돌려 판정하는 proofmark test와 세션을 주는 --session을 알린다. 변수 PROOFMARK_SESSION이 있어도 report는 읽지 않는다.
    /// --record도 세션이 있어야 한다. #226으로 --record는 아무것도 쓰지 않지만 받기는 하므로, 세션 없이 주면 여전히 64다.
    /// </summary>
    [TestMethod]
    [DataRow("plain", DisplayName = "report --results")]
    [DataRow("--no-gates", DisplayName = "report --results --no-gates")]
    [DataRow("--record", DisplayName = "report --results --project --record")]
    public void Report_without_a_session_does_not_judge(string variant) => InFolder(directory =>
    {
        using var build = Build.Of([PassingP, FailingQ]);
        RunIn(This, build, directory);
        var project = NewDirectory();
        try
        {
            string[] args = variant switch
            {
                "plain" => ["report", "--results", directory],
                "--no-gates" => ["report", "--results", directory, "--no-gates"],
                _ => ["report", "--results", directory, "--project", project.FullName, "--record"],
            };
            CliRun run = null!;
            WithVariable(SessionVariable, This, () => run = RunCli(args));

            Assert.AreEqual(64, run.ExitCode, run.Stdout + run.Stderr);
            Assert.AreEqual(string.Empty, run.Stdout);
            StringAssert.Contains(run.Stderr, "proofmark test");
            StringAssert.Contains(run.Stderr, "--session");
            Assert.IsEmpty(project.GetFileSystemInfos(), "A report that does not judge writes nothing into the project.");
        }
        finally
        {
            Delete(project);
        }
    });

    /// <summary>리포트의 바이트: "session"은 맨 앞이고 "gates"보다 앞선다. 값은 다른 문자열처럼 따옴표, 역슬래시만 이스케이프하고 한글은 그대로 둔다.</summary>
    [TestMethod]
    public void Report_bytes_put_the_session_first() => InFolder(directory =>
    {
        using var build = Build.Of([PassingP]);
        RunIn(Awkward, build, directory);
        var entry = """
              "properties": [
                {
                  "id": "Sample.Session.P",
                  "verdict": "not-proven",
                  "stubs": {
                    "rejected": 0,
                    "total": 0
                  },
                  "inputs": {
                    "requested": $EXAMPLES$,
                    "checked": $EXAMPLES$,
                    "discarded": 0
                  },
                  "assertions": "none"
                }
              ]
            }

            """.ReplaceLineEndings("\n").Replace("$EXAMPLES$", $"{PropertyOptions.DefaultExamples}", StringComparison.Ordinal);
        var gatesOffEntry = """
              "properties": [
                {
                  "id": "Sample.Session.P",
                  "verdict": "not-proven",
                  "inputs": {
                    "requested": $EXAMPLES$,
                    "checked": $EXAMPLES$,
                    "discarded": 0
                  },
                  "assertions": "none"
                }
              ]
            }

            """.ReplaceLineEndings("\n").Replace("$EXAMPLES$", $"{PropertyOptions.DefaultExamples}", StringComparison.Ordinal);

        Assert.AreEqual("{\n  \"session\": \"run 42/attempt \\\"1\\\" \\\\ 주문 é\",\n" + entry, ReportIn(directory, Awkward).Stdout);
        Assert.AreEqual("{\n  \"session\": \"run 42/attempt \\\"1\\\" \\\\ 주문 é\",\n  \"gates\": \"off\",\n" + gatesOffEntry,
            ReportIn(directory, Awkward, "--no-gates").Stdout);
    });

    /// <summary>
    /// --session은 비지 않은 값 하나를 받는다. 값이 없거나 비었거나 두 번 주면 사용법 오류(64)다. --results를 두 번 주어 두 폴더를 합칠 수도 없다(Q441).
    /// </summary>
    [TestMethod]
    [DataRow("report", "--results", "folder", "--session")]
    [DataRow("report", "--results", "folder", "--session", "")]
    [DataRow("report", "--results", "folder", "--session", "a", "--session", "b")]
    [DataRow("report", "--results", "folder", "--session", "a", "--session", "a")]
    [DataRow("report", "--results", "a", "--results", "b", "--session", "s")]
    public void Session_usage_errors_exit_64(params string[] args)
    {
        var run = RunCli(args);

        Assert.AreEqual(64, run.ExitCode, run.Stderr);
        Assert.AreEqual(string.Empty, run.Stdout);
    }

    /// <summary>--session은 다른 인자와 어느 순서로 와도 된다.</summary>
    [TestMethod]
    public void Session_may_come_before_the_results_folder() => InFolder(directory =>
    {
        using var build = Build.Of([PassingP]);
        RunIn(This, build, directory);

        var run = Judge("--session", This, "--results", directory);

        Assert.AreEqual(NotProven, run.Verdict(P), run.Stdout + run.Stderr);
        Assert.AreEqual(This, run.Root.GetProperty("session").GetString());
    });
}
