using System.Diagnostics;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 도는 테스트 앱이 바깥의 테스트에 말하는 길(#226). CLI는 stub 실행이 만든 파일을 그 실행이 끝나면 지우므로, 명령이 끝난 뒤에 세면 아무것도 없다. 그래서 도는 동안 받는다.
/// 앱은 폴더에 쪽지(<c>이름.note</c>)를 만들고 그것이 사라질 때까지 기다린다(<see cref="AppSource"/>). 이쪽은 짧은 주기로 폴더를 읽어, 이름과 내용을 적은 뒤에만 지운다.
/// 받지 못한 쪽지는 조용히 지나가지 않는다: 앱이 한도까지 기다리다 던져 테스트가 실패한다. 파일 시스템의 사건(FileSystemWatcher)은 넘치면 잃으므로 쓰지 않는다.
/// </summary>
internal sealed class StubNotes : IDisposable
{
    const string Suffix = ".note";

    /// <summary>쪽지의 끝. 이것으로 끝나지 않은 쪽지는 앱이 아직 쓰는 중이다.</summary>
    public const char End = '\u0004';

    /// <summary>폴더를 읽는 간격(밀리초). 앱이 기다리므로 길면 느려질 뿐 놓치지 않는다.</summary>
    const int Interval = 10;

    readonly string folder;
    readonly Action<string, string>? taking;
    readonly List<string> taken = [];
    readonly CancellationTokenSource stop = new();
    readonly Task watching;

    /// <summary><paramref name="taking"/>은 쪽지(이름, 내용)를 지우기 전에 불린다. 그것이 끝날 때까지 앱은 기다린다.</summary>
    public StubNotes(string folder, Action<string, string>? taking = null)
    {
        this.folder = Directory.CreateDirectory(folder).FullName;
        this.taking = taking;
        // 다른 테스트가 스레드 풀을 다 써도 쪽지를 받는다.
        watching = Task.Factory.StartNew(Watch, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>
    /// 앱에 넣을 소스: <c>StubNote.Leave(폴더, 이름, 내용)</c>. 쪽지는 제가 만든 새 파일이라 stub 실행에서도 막히지 않고, 있는지 보아도 앞 실행의 흔적이 아니다. 내용 뒤에 끝(<see cref="End"/>)을 적는다.
    /// 1분은 가설이다. 받는 쪽이 살아 있으면 수십 밀리초에 끝난다.
    /// </summary>
    public const string AppSource = """
        /// 바깥의 테스트에 쪽지를 남기고, 받아 갈 때까지 기다린다.
        internal static class StubNote
        {
            public static void Leave(string folder, string name, string content = "")
            {
                var note = System.IO.Path.Combine(folder, name + ".note");
                System.IO.File.WriteAllText(note, content + "\u0004");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (System.IO.File.Exists(note))
                {
                    if (clock.Elapsed > System.TimeSpan.FromMinutes(1)) throw new System.TimeoutException("Nobody took the note " + name);
                    System.Threading.Thread.Sleep(5);
                }
            }
        }
        """;

    /// <summary>그만 받고, 받은 쪽지의 이름을 받은 순서로 돌려준다. 받다가 난 오류는 여기서 던진다.</summary>
    public IReadOnlyList<string> Finish()
    {
        stop.Cancel();
        watching.GetAwaiter().GetResult();
        return taken;
    }

    void Watch()
    {
        while (true)
        {
            // 멈추라는 말을 읽기 전에 본다. 그래야 그 전에 남은 쪽지를 모두 받는다.
            var last = stop.IsCancellationRequested;
            foreach (var file in Directory.GetFiles(folder, "*" + Suffix).Order(StringComparer.Ordinal)) Take(file, last);
            if (last) return;
            stop.Token.WaitHandle.WaitOne(Interval);
        }
    }

    void Take(string file, bool last)
    {
        string content;
        try
        {
            // 앱이 여는 것을 막지 않게 모두와 나눠 연다. Unix에서는 파일이 생긴 다음에 앱이 그것을 잠그므로, 그 사이에 혼자 쥐면 앱이 쪽지를 쓰지 못하고 떨어진다.
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            content = reader.ReadToEnd();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return;
        }

        // 끝이 없으면 앱이 아직 쓰는 중이다. 다음에 받는다. 마지막에는 쓰다가 죽은 앱의 것과 셸이 남긴 빈 것도 받는다.
        if (content.EndsWith(End)) content = content[..^1];
        else if (!last) return;

        var name = Path.GetFileNameWithoutExtension(file);
        taking?.Invoke(name, content);
        taken.Add(name);
        // 다른 프로그램(백신)이 잠깐 열어 두었으면 다시 지운다. 끝내 못 지우면 던져 Finish가 알린다.
        for (var clock = Stopwatch.StartNew(); ; Thread.Sleep(Interval))
        {
            try
            {
                File.Delete(file);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException && clock.Elapsed < TimeSpan.FromSeconds(30))
            {
            }
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        Task.WhenAny(watching).GetAwaiter().GetResult();
        stop.Dispose();
    }

    /// <summary>
    /// 쪽지의 이름으로 본 stub 실행의 프로세스에서 어긋난 점. 비어 있으면 맞다. 이름은 셋이다.
    /// <list type="bullet">
    /// <item><c>alone_프로세스</c>: 사용자 코드가 시작할 때 앞의 프로세스가 모두 끝나 있었다(<see cref="ProcessOrder"/>). <c>overlap_프로세스</c>: 끝나지 않은 것이 있었다.</item>
    /// <item><c>자리_답_프로세스_property</c>: 그 property가 돌았다. 자리는 build(빌드의 출력 폴더, 구현 실행)나 copy(stub을 돌리는 사본)이고, 답은 제품이 돌려준 1 + 1이다:
    /// 사본에서 2는 바꾸지 않은 제품, 0은 default, -1은 negative다. 다른 답은 틀린 코드의 다른 모양이므로 가르지 않는다.</item>
    /// </list>
    /// 구현 실행과 stub마다 프로세스가 다르고(Q536), stub의 프로세스는 바꾸지 않은 제품도 돌려 견주고(Q577), 사본에서 돈 프로세스는 <paramref name="stubs"/>를 넘지 않고, 사용자 코드가 겹치지 않는다.
    /// 쪽지가 모자라 이것을 말할 수 없는 것도 어긋난 점이다.
    /// </summary>
    public static IReadOnlyList<string> Problems(IEnumerable<string> notes, int stubs)
    {
        List<string[]> parts = [.. notes.Select(n => n.Split('_'))];
        HashSet<string> alone = [with(StringComparer.Ordinal), .. parts.Where(p => p[0] == "alone").Select(p => p[1])];
        List<(string Place, string Answer, string Process, string Property)> ran = [.. parts.Where(p => p.Length == 4).Select(p => (p[0], p[1], p[2], p[3]))];
        var copies = ran.Where(r => r.Place == "copy").ToList();
        var kinds = copies.GroupBy(r => r.Answer).ToDictionary(g => g.Key, g => g.Select(r => r.Process).ToHashSet(), StringComparer.Ordinal);

        List<string> problems = [.. parts.Where(p => p[0] == "overlap").Select(p => $"user code of process {p[1]} overlapped with another process")];
        if (!ran.Exists(r => r is { Place: "build", Answer: "2" })) problems.Add("no note of the run on the implementation");
        problems.AddRange(((string[])["2", "0", "-1"]).Where(answer => !kinds.ContainsKey(answer)).Select(answer => $"no note of the run that answers {answer}"));
        if (copies.Select(r => r.Property).Distinct().Count() <= stubs) problems.Add("too few properties left notes to tell a process for each property from a process for each stub");
        problems.AddRange(ran.Select(r => r.Process).Distinct().Where(process => !alone.Contains(process)).Select(process => $"process {process} did not say whether it ran alone"));
        problems.AddRange(ran.GroupBy(r => r.Process).Where(g => g.Select(r => r.Place).Distinct().Count() > 1).Select(g => $"process {g.Key} ran the implementation and a stub"));
        var answers = copies.GroupBy(r => r.Process).ToDictionary(g => g.Key, g => g.Select(r => r.Answer).ToHashSet(), StringComparer.Ordinal);
        problems.AddRange(answers.Where(a => a.Value.Contains("0") && a.Value.Contains("-1")).Select(a => $"process {a.Key} ran two stubs"));
        problems.AddRange(answers.Where(a => !a.Value.Contains("2")).Select(a => $"process {a.Key} ran a stub without the original"));
        if (answers.Count > stubs) problems.Add($"{answers.Count} processes for {stubs} stubs");
        return problems;
    }
}

/// <summary>
/// 프로세스들의 사용자 코드가 시간이 겹쳤는지 본다. 앱은 사용자 코드보다 먼저 쪽지를 남기고 받아 갈 때까지 기다리므로, 그 프로세스를 처음 볼 때 앞서 본 것이 모두 끝나 있었으면 겹칠 수 없다.
/// 시각을 견주지 않는다. 앱 안의 Mutex로는 볼 수 없다: stub 호스트는 상태를 다시 만들 때마다 사용자 코드를 처음부터 다시 불러, 앞의 상태가 쥔 것이 남의 것으로 보인다.
/// </summary>
internal sealed class ProcessOrder : IDisposable
{
    readonly Dictionary<int, Process> seen = [];

    /// <summary>처음 보는 프로세스면 앞서 본 것이 모두 끝나 있었는가. 이미 본 것이면 null이다. 그 프로세스는 살아 있어야 한다.</summary>
    public bool? StartsAlone(int id)
    {
        if (seen.ContainsKey(id)) return null;
        var alone = seen.Values.All(process => process.HasExited);
        var started = Process.GetProcessById(id);
        // 쥐고 있는 동안 Windows는 그 번호를 다시 쓰지 않는다.
        _ = started.SafeHandle;
        seen.Add(id, started);
        return alone;
    }

    public void Dispose()
    {
        foreach (var process in seen.Values) process.Dispose();
    }
}

/// <summary><see cref="StubNotes"/> 자신을 본다: 쪽지를 놓치지 않고, 어긋난 실행을 어긋났다고 말한다. dotnet을 띄우지 않는다.</summary>
[TestClass]
public sealed class StubNotesTests
{
    const string Alone = "alone_1 alone_2 alone_3 ";
    const string Build = "build_2_1_A build_2_1_B build_2_1_C ";
    const string Default = "copy_0_2_A copy_2_2_A copy_0_2_B copy_0_2_C ";
    const string Negative = "copy_-1_3_A copy_2_3_A copy_-1_3_B copy_-1_3_C";

    /// <summary>다른 답(4)은 stub의 프로세스에 섞여도 된다: 통과한 property에는 틀린 코드의 다른 모양도 돌려 본다.</summary>
    [TestMethod]
    [DataRow(Alone + Build + Default + Negative, DisplayName = "two stubs")]
    [DataRow(Alone + Build + Default + "copy_4_2_C " + Negative, DisplayName = "another wrong answer")]
    public void Run_with_a_process_for_each_stub_has_no_problem(string notes) =>
        Assert.IsEmpty(StubNotes.Problems(notes.Split(' '), stubs: 2));

    /// <summary>어긋난 실행마다 그것을 말하는 문장이 하나 있다. 프로세스는 구현 1, default 2, negative 3이다.</summary>
    [TestMethod]
    [DataRow("process 2 ran two stubs", Alone + Build + Default + "copy_-1_2_A " + Negative, DisplayName = "two stubs in one process")]
    [DataRow("process 1 ran the implementation and a stub", Alone + Build + "copy_0_1_A " + Default + Negative, DisplayName = "a stub in the process of the implementation")]
    [DataRow("process 2 ran a stub without the original", Alone + Build + "copy_0_2_A copy_0_2_B copy_0_2_C " + Negative, DisplayName = "a stub that is compared with nothing")]
    [DataRow("3 processes for 2 stubs", Alone + "alone_4 " + Build + Default + Negative + " copy_2_4_A", DisplayName = "a process for the original")]
    [DataRow("user code of process 3 overlapped with another process", "alone_1 alone_2 overlap_3 " + Build + Default + Negative, DisplayName = "overlap")]
    [DataRow("process 3 did not say whether it ran alone", "alone_1 alone_2 " + Build + Default + Negative, DisplayName = "a process that said nothing")]
    [DataRow("no note of the run that answers -1", Alone + Build + Default, DisplayName = "a stub without notes")]
    [DataRow("no note of the run that answers 2", Alone + Build + "copy_0_2_A copy_0_2_B copy_-1_3_C", DisplayName = "no original")]
    [DataRow("no note of the run on the implementation", Alone + Default + Negative, DisplayName = "no implementation")]
    [DataRow("no note of the run on the implementation", "", DisplayName = "no notes at all")]
    [DataRow("too few properties left notes to tell a process for each property from a process for each stub", Alone + "build_2_1_A copy_0_2_A copy_2_2_A copy_-1_3_A copy_2_3_A", DisplayName = "one property")]
    public void Run_that_breaks_a_rule_is_told(string problem, string notes) =>
        CollectionAssert.Contains(StubNotes.Problems(notes.Split(' ', StringSplitOptions.RemoveEmptyEntries), stubs: 2).ToArray(), problem);

    /// <summary>앞서 본 프로세스가 살아 있을 때 시작한 것은 겹쳤고, 모두 끝난 뒤에 시작한 것은 겹치지 않았다. 같은 프로세스는 처음 볼 때만 답한다.</summary>
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Process_is_alone_only_when_every_earlier_one_has_ended()
    {
        using var first = Waiting();
        using var second = Waiting();
        using var order = new ProcessOrder();

        Assert.AreEqual(true, order.StartsAlone(first.Id));
        Assert.IsNull(order.StartsAlone(first.Id), "It was seen before.");
        Assert.AreEqual(false, order.StartsAlone(second.Id), "The first one is still running.");
        foreach (var process in (Process[])[first, second])
        {
            process.StandardInput.Close();
            process.WaitForExit();
        }

        Assert.AreEqual(true, order.StartsAlone(Environment.ProcessId));

        // 입력이 닫힐 때까지 끝나지 않는 프로그램.
        static Process Waiting() => Process.Start(new ProcessStartInfo(OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "sort.exe") : "cat")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        })!;
    }

    /// <summary>앱이 아직 쓰는 중인 쪽지는 받지 않고, 앱이 그것을 여는 것도 막지 않는다. 앱은 0.3초 동안 되풀이해 열고 끝을 맨 나중에 적는다.</summary>
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Note_is_left_alone_until_the_app_ended_it()
    {
        var folder = Directory.CreateTempSubdirectory("proofmark-notes-");
        try
        {
            List<string> contents = [];
            using var notes = new StubNotes(folder.FullName, (_, content) => contents.Add(content));
            var file = Path.Combine(folder.FullName, "slow.note");

            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 300;) File.WriteAllText(file, "half");
            Assert.IsTrue(File.Exists(file), "The note was taken before its end.");
            File.WriteAllText(file, $"whole{StubNotes.End}");

            Assert.IsTrue(SpinWait.SpinUntil(() => !File.Exists(file), TimeSpan.FromSeconds(30)), "The note was not taken.");
            notes.Finish();
            CollectionAssert.AreEqual((string[])["whole"], contents);
        }
        finally
        {
            Harness.Delete(folder);
        }
    }

    /// <summary>두 스레드가 앱처럼 쪽지를 쓰고 사라질 때까지 기다린다. 모두 한 번씩, 다 쓴 내용으로 받는다.</summary>
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public async Task Every_note_is_taken_once_with_its_content()
    {
        var folder = Directory.CreateTempSubdirectory("proofmark-notes-");
        try
        {
            List<string> contents = [];
            using var notes = new StubNotes(folder.FullName, (name, content) => contents.Add(name + "=" + content));

            await Task.WhenAll(Enumerable.Range(0, 2).Select(writer => Task.Run(() =>
            {
                for (var i = 0; i < 20; i++)
                {
                    var file = Path.Combine(folder.FullName, $"{writer}-{i}.note");
                    File.WriteAllText(file, $"content {i}{StubNotes.End}");
                    Assert.IsTrue(SpinWait.SpinUntil(() => !File.Exists(file), TimeSpan.FromSeconds(30)), file + " was not taken.");
                }
            })));

            List<string> expected = [.. Enumerable.Range(0, 2).SelectMany(writer => Enumerable.Range(0, 20).Select(i => $"{writer}-{i}"))];
            CollectionAssert.AreEquivalent(expected, notes.Finish().ToList());
            CollectionAssert.AreEquivalent(expected.Select(name => $"{name}=content {name[2..]}").ToList(), contents);
        }
        finally
        {
            Harness.Delete(folder);
        }
    }
}
