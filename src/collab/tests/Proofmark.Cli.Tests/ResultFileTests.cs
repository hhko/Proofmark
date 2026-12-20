using System.Text;
using System.Text.Json;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 결과 파일: 엔진이 property마다 하나를 결과 폴더에 남기고, CLI가 모은다(`ADR 0025`의 판정 전달).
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
            Assert.AreEqual(2, run.ExitCode, run.Stderr);
            CollectionAssert.AreEqual((string[])["Sample.Files.Concurrent"], run.Ids);
            Assert.AreEqual(NotProven, run.Verdict("Sample.Files.Concurrent"));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// 결과를 쓰지 못한 실패가 이전 통과를 증거로 남기지 않는다. 같은 세션, 같은 빌드의 앞 실행에서 통과한 뒤 새 실행에서 실패했는데, 실패를 쓰는 순간
    /// 결과 폴더를 쓸 수 없으면(다른 프로세스가 결과 파일을 읽는 중, 권한) 엔진은 실패를 조용히 넘긴다. 구현의 가정은 "리포트에는
    /// not-run으로 보인다"지만, 이전 통과 파일이 남아 리포트가 통과와 0을 낸다. 잠금은 본문 안에서, 곧 실행이 시작된 뒤에 건다.
    /// </summary>
    [TestMethod]
    public void Failure_that_cannot_be_recorded_does_not_leave_the_earlier_pass()
    {
        const string Id = "Sample.Files.Flips";
        const string LockKey = "proofmark-test-locks";
        if (!OperatingSystem.IsWindows() && Environment.UserName == "root") Assert.Inconclusive("root ignores folder permissions.");
        var directory = NewDirectory();
        using var build = Build.Of([new(Id, """
            d =>
            {
                d.Draw(Gen.Int(0, 10));
                if (Hooks.Cases == 0) return;
                var folder = Environment.GetEnvironmentVariable("PROOFMARK_RESULTS")!;
                // 축소(#54)가 실패한 본문을 다시 돌리므로 잠금은 한 번만 연다. 다시 열면 앞 잠금이 풀리지 않고 남는다.
                if (OperatingSystem.IsWindows())
                {
                    if (AppContext.GetData("proofmark-test-locks") is not null) throw new InvalidOperationException("MESSAGE-MARKER");
                    var locks = new System.Collections.Generic.List<IDisposable>();
                    foreach (var file in System.IO.Directory.GetFiles(folder, "*.result.json"))
                        locks.Add(new System.IO.FileStream(file, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read));
                    AppContext.SetData("proofmark-test-locks", locks);
                }
                else System.IO.File.SetUnixFileMode(folder, System.IO.UnixFileMode.UserRead | System.IO.UnixFileMode.UserExecute);
                throw new InvalidOperationException("MESSAGE-MARKER");
            }
            """)]);
        try
        {
            build.RunInto(directory.FullName);
            Assert.AreEqual(NotProven, Peek(directory.FullName).Verdict(Id), "Precondition: the first run passes.");
            using var rerun = build.Rerun();
            rerun.SetHook("Cases", 1);
            var outcome = rerun.RunInto(directory.FullName)[Id];
            Release();

            Assert.IsInstanceOfType<PropertyFailedException>(outcome, "Precondition: the second run fails.");
            var run = Report(directory.FullName);
            Assert.AreNotEqual(0, run.ExitCode, run.Stdout);
            if (run.Stdout.Length > 0) Assert.IsFalse(run.Verdict(Id) is NotProven or Proven, run.Stdout);
        }
        finally
        {
            Release();
            Delete(directory);
        }

        void Release()
        {
            if (AppContext.GetData(LockKey) is List<IDisposable> locks)
            {
                foreach (var held in locks) held.Dispose();
                AppContext.SetData(LockKey, null);
            }

            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(directory.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>
    /// 결과 파일은 이번 실행에서 property에 일어난 일을 outcome에 적는다(passed, failed, rejected, cancelled). verdict는 리포트가 증거를
    /// 판단한 말(proven, not-proven 등)에만 쓰므로(Q409) 결과 파일에는 verdict 멤버가 없다. 같은 낱말이 두 층에서 다른 값을 가지면 사람과
    /// 에이전트가 통과(passed)를 증명됨으로 읽는다.
    /// </summary>
    [TestMethod]
    public void Result_files_record_the_outcome_and_the_code_hash()
    {
        const string Passing = "Sample.Files.Passing";
        const string Failing = "Sample.Files.Failing";
        const string Empty = "Sample.Files.Empty";
        var directory = NewDirectory();
        try
        {
            using (var build = Build.Of([
                new(Passing, "d => d.Draw(Gen.Int(0, 9))"),
                new(Failing, "d => { d.Draw(Gen.Int(0, 9)); throw new InvalidOperationException(); }"),
                new(Empty, "d => d.Draw(Gen.Int(0, 9).Where(_ => false))"),
            ]))
                build.RunInto(directory.FullName);

            Dictionary<string, string?> outcomes = [with(StringComparer.Ordinal)];
            foreach (var file in directory.GetFiles("*.result.json"))
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
                var root = document.RootElement;
                Assert.IsFalse(root.TryGetProperty("verdict", out _), $"{file.Name} has a verdict member: {root}");
                Assert.IsFalse(root.TryGetProperty("body", out _), $"{file.Name} names its hash body, not codeHash (Q411): {root}");
                outcomes[root.GetProperty("id").GetString()!] = root.TryGetProperty("outcome", out var outcome) ? outcome.GetString() : null;
            }

            Assert.AreEqual("passed", outcomes.GetValueOrDefault(Passing), Passing);
            Assert.AreEqual("failed", outcomes.GetValueOrDefault(Failing), Failing);
            Assert.AreEqual("rejected", outcomes.GetValueOrDefault(Empty), Empty);
            using var passed = JsonDocument.Parse(File.ReadAllBytes(directory.GetFiles("*.result.json").Single(f => f.Name.StartsWith("Sample.Files.Passing.", StringComparison.Ordinal)).FullName));
            Assert.IsTrue(passed.RootElement.TryGetProperty("codeHash", out var codeHash) && !string.IsNullOrWhiteSpace(codeHash.GetString()),
                "A passed result carries the code hash of its property as codeHash (Q411): " + passed.RootElement);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// eCryptfs(파일 이름을 암호화하는 Ubuntu의 암호화된 홈 폴더)는 파일 이름을 143바이트까지만 받는다. 엔진이 만드는 이름은 결과 파일과 그 임시 파일
    /// 모두 이 한도 안이어야 한다. 넘는 이름은 만들지 못해 그 property의 결과가 남지 않는다. 가장 긴 이름은 읽을 부분이 다 찬 긴 ID, 세션, 번호(같은 폴더에
    /// 둘째, 셋째 프로세스가 쓸 때), 결과 파일의 꼬리, 그리고 임시 파일의 꼬리를 모두 단 것이다. 빌드를 다시 불러 프로세스 셋을 흉내 낸다.
    /// 초안 밖 가정: 143은 eCryptfs가 이름을 암호화할 때의 한도(ASCII 이름)이고, 번호는 한 자리까지 본다.
    /// </summary>
    [TestMethod]
    public void Names_the_engine_creates_fit_the_143_byte_limit_of_eCryptfs()
    {
        const int ECryptfsLimit = 143;
        const string Id = "Sample.Files." + "LongPropertyNameThatFillsTheReadablePartOfTheFileName_and_more_and_more";
        var directory = NewDirectory();
        using var build = Build.Of([new(Id, Passes)]);
        using var second = build.Rerun();
        using var third = build.Rerun();
        HashSet<string> seen = [with(StringComparer.Ordinal)];
        var gate = new Lock();
        try
        {
            using (var watcher = new FileSystemWatcher(directory.FullName) { IncludeSubdirectories = false, InternalBufferSize = 64 * 1024 })
            {
                void Add(string? name)
                {
                    if (name is not null) lock (gate) seen.Add(name);
                }

                watcher.Created += (_, e) => Add(e.Name);
                watcher.Renamed += (_, e) =>
                {
                    Add(e.OldName);
                    Add(e.Name);
                };
                watcher.EnableRaisingEvents = true;

                foreach (var run in (Build[])[build, second, third]) Assert.IsNull(run.RunInto(directory.FullName)[Id], "Precondition: the property passes.");

                var created = directory.GetFiles().Select(f => f.Name).ToList();
                var until = DateTime.UtcNow.AddSeconds(10);
                while (DateTime.UtcNow < until)
                {
                    lock (gate) if (created.All(seen.Contains) && seen.Any(n => n.EndsWith(".tmp", StringComparison.Ordinal))) break;
                    Thread.Sleep(50);
                }

                lock (gate) seen.UnionWith(created);
            }

            List<string> names;
            lock (gate) names = [.. seen.OrderByDescending(Encoding.UTF8.GetByteCount).ThenBy(n => n, StringComparer.Ordinal)];
            var listed = string.Join("\n", names.Select(n => $"{Encoding.UTF8.GetByteCount(n)} {n}"));
            Assert.IsTrue(names.Any(n => n.EndsWith(".tmp", StringComparison.Ordinal)), "Precondition: the watcher saw the temporary files.\n" + listed);
            Assert.IsTrue(names.Any(n => n.Contains(".3.", StringComparison.Ordinal)), "Precondition: three processes wrote numbered files.\n" + listed);
            foreach (var name in names)
                Assert.IsLessThanOrEqualTo(ECryptfsLimit, Encoding.UTF8.GetByteCount(name), $"eCryptfs refuses names over {ECryptfsLimit} bytes: {name}\n{listed}");
        }
        finally
        {
            Delete(directory);
        }
    }
}
