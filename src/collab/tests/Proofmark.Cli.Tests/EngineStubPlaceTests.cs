using System.Text;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// stub이 도는 자리(#226): 빌드 출력의 사본, 그 실행의 환경 변수, 거기서 다시 부르는 플러그인과 시작 훅. 자리가 구현 실행과 다르다는 것만으로 실패하는 약한 property가
/// "stub을 거부했다"고 세어지면 틀린 증명이다. 여기의 사례는 그런 틀린 증명이 나왔거나 나올 수 있던 것이다. 같은 앱의 맞는 property는 증명됨이어야 한다: 모두 의심하는 도구는 쓸모없다.
/// <list type="bullet">
/// <item>앱 하나(Place.Tests)에 property를 모으고 클래스에서 한 번 빌드해 한 번 돌린다(<see cref="first"/>). 그때 사본이 새로 만들어진다. 테스트는 그 결과를 보거나, 무엇을
/// 바꾼 뒤 --no-build로 한 번 더 돌린다. 순서에 기대지 않는다.</item>
/// <item>src/Calc는 제품이다. lib/Helper는 테스트 도구를 참조하므로 제품이 아니라 테스트의 도우미이고 늘 참을 돌려준다. lib/Lying은 어셈블리 이름이 같고 거짓을 돌려준다.</item>
/// <item>plugin/Plug는 앱이 참조하지 않고 경로로 부르는 어셈블리이고, 그 옆에 제품의 사본이 있다. other/에는 같은 플러그인과, 이름은 같고 다른 빌드인 제품을 둔다.</item>
/// <item>hook/Outer는 출력 폴더 밖의 시작 훅이다. 사본에서 돌 때만 있던 파일에 쓴다.</item>
/// </list>
/// 이름의 끝이 Strong인 property는 맞고 강한 것이고, 나머지는 제품의 답이 맞는지 단언하지 않는 약한 것이다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubPlaceTests
{
    const string Strong = "Place.Strong";
    const string PlugStrong = "Place.PlugStrong";
    const string OtherStrong = "Place.OtherStrong";
    const string PlugAgrees = "Place.PlugAgrees";
    const string OtherAgrees = "Place.OtherAgrees";
    const string FolderName = "Place.FolderName";
    const string StubVariable = "Place.StubVariable";
    const string KeptVariables = "Place.KeptVariables";
    const string AsksHelper = "Place.AsksHelper";
    const string KeptFile = "Place.KeptFile";

    /// <summary>값은 폴더다. AsksHelper가 도우미를 부르기 전에 여기에 쪽지(내용은 제 출력 폴더)를 남기고 받아 갈 때까지 기다린다.</summary>
    const string MeetVariable = "PLACE_MEET";

    /// <summary>값은 명령 전부터 있던 파일이다. 시작 훅은 사본에서 돌 때 여기에 쓰고, KeptFile은 처음 내용 그대로인지만 단언한다.</summary>
    const string FileVariable = "PLACE_FILE";

    const string Before = "written before the command";
    const string HookWrote = "written by the hook";

    /// <summary>시작 훅이 빌드의 출력 폴더에서 불리면 <see cref="FileVariable"/>의 이름에 이것을 붙인 파일을 만든다.</summary>
    const string Called = ".called";

    static DirectoryInfo root = null!;
    static CliRun first = null!;

    static string Tests => Path.Combine(root.FullName, "tests", "Place.Tests");

    static string Output => Path.Combine(Tests, "bin", "Debug", "net11.0");

    /// <summary>빌드 출력의 사본. 명령이 끝나도 남는다.</summary>
    static string Image => Output + "-proofmark-stub-image";

    /// <summary>
    /// 빌드의 출력 폴더의 끝부분. 여기서 끝나지 않는 폴더에서 돌면 구현 실행이 아니다: 사본의 이름을 몰라도 가른다. 임시 폴더가 링크면 앱이 보는 앞부분이 다를 수 있어 저장소의
    /// 이름(무작위)부터 견준다.
    /// </summary>
    static string Built => Path.GetRelativePath(Path.GetDirectoryName(root.FullName)!, Output);

    /// <summary>KeptVariables가 처음 도는 프로세스에서 만드는 파일.</summary>
    static string Names => Path.Combine(root.FullName, "names.txt");

    static byte[] Lying => File.ReadAllBytes(Path.Combine(root.FullName, "lib", "Lying", "bin", "Debug", "net11.0", "Helper.dll"));

    /// <summary>한 번 빌드하고 처음 돌린다. 빌드와 실행을 나누어, 뒤의 명령과 구현 실행의 환경이 같다.</summary>
    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_app_and_run_it_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-engine-place-");
        Create(root.FullName);
        var (exitCode, stdout, stderr) = Process("dotnet", ["build", Path.Combine(root.FullName, "Place.slnx"), "-v", "q"],
            new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null }, root.FullName);
        Assert.AreEqual(0, exitCode, "Precondition: dotnet build\n" + Encoding.UTF8.GetString(stdout) + stderr);

        var plug = Path.Combine(root.FullName, "plugin", "Plug", "bin", "Debug", "net11.0");
        var other = Directory.CreateDirectory(Path.Combine(root.FullName, "other")).FullName;
        foreach (var file in Directory.GetFiles(plug)) File.Copy(file, Path.Combine(other, Path.GetFileName(file)));
        Assert.IsTrue(File.Exists(Path.Combine(plug, "Calc.dll")), "Precondition: a copy of the product lies beside the plugin.");
        File.Copy(Path.Combine(root.FullName, "lib", "OtherCalc", "bin", "Debug", "net11.0", "Calc.dll"), Path.Combine(other, "Calc.dll"), overwrite: true);

        first = Run();
    }

    [ClassCleanup]
    public static void Delete_the_app()
    {
        if (root is not null) Delete(root);
    }

    static CliRun Run() => TestBuilt(Directory.GetCurrentDirectory(), [], "--", "--project", Tests);

    /// <summary>
    /// 그 폴더의 앱을 도구 없이 바로 띄운다. stub 실행의 보호가 없으므로, 테스트가 꾸민 나쁜 일이 막히지 않으면 정말 일어나는지 먼저 본다. 일어나지 않으면 뒤의 "일어나지 않았다"는
    /// 아무것도 지키지 않는다.
    /// </summary>
    static (int ExitCode, string Output) Direct(string folder, Dictionary<string, string?> environment, params string[] args)
    {
        environment[SessionVariable] = null;
        environment[ResultsVariable] = Path.Combine(root.FullName, "direct", "results");
        var (exitCode, stdout, stderr) = Process("dotnet", ["exec", Path.Combine(folder, "Place.Tests.dll"), .. args, "--results-directory", Path.Combine(root.FullName, "direct", "tests")], environment, root.FullName);
        return (exitCode, Encoding.UTF8.GetString(stdout) + stderr);
    }

    /// <summary>거부하지 못한 stub마다 (까닭, 경로). 경로는 까닭이 changed나 leftover일 때만 있다.</summary>
    static List<(string Reason, string? Path)> Reasons(CliRun run, string id) => run.Entry(id).TryGetProperty("notRejected", out var stubs)
        ? [.. stubs.EnumerateArray().Select(s => (s.GetProperty("reason").GetString()!, s.TryGetProperty("path", out var path) ? path.GetString() : null))]
        : [];

    static void AssertProven(CliRun run, string id)
    {
        Assert.AreEqual(Proven, run.Verdict(id), $"{id} is right and strong.\n{run.Stdout}{run.Stderr}");
        Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), id);
    }

    /// <summary>약한 property가 증명되지 않았고, 두 stub 모두 까닭이 <paramref name="reason"/>이다.</summary>
    static void AssertWeak(CliRun run, string id, string reason)
    {
        AssertWeakNotProven(run, id, reason);
        CollectionAssert.AreEqual((string[])[reason, reason], Reasons(run, id).Select(r => r.Reason).ToArray(), $"{id}\n{run.Stdout}");
    }

    /// <summary>
    /// 사본에서 돈다는 것만으로 실패하는 property: 출력 폴더의 이름이 net11.0이라고 단언한다. 바꾸지 않은 제품도 사본에서는 통과하지 못하므로 그 실패는 stub을 거부한 것이
    /// 아니고, 까닭은 implementation-failed다. 같은 앱의 맞는 property는 증명됨이다.
    /// </summary>
    [TestMethod]
    public void Property_that_fails_only_because_of_the_folder_is_not_proven()
    {
        AssertProven(first, Strong);
        AssertWeak(first, FolderName, "implementation-failed");
    }

    /// <summary>
    /// 플러그인은 제 옆의 제품을 따로 부른다. 약한 property는 앱의 제품과 플러그인의 제품이 같은 답을 주는지만 본다: 둘이 함께 틀려도 통과한다. 플러그인 쪽만 바꾸지 않은 제품으로
    /// 돌면 답이 갈려 "거부"가 되고 틀린 증명이 나온다. 플러그인을 거쳐 맞는 답을 단언하는 property는 증명됨이다. 옆의 제품이 앱의 것과 같은 빌드든 다른 빌드든 같다.
    /// </summary>
    [TestMethod]
    [DataRow(PlugStrong, PlugAgrees, DisplayName = "the same build of the product")]
    [DataRow(OtherStrong, OtherAgrees, DisplayName = "another build of the product")]
    public void Product_beside_a_plugin_is_a_stub_too(string strong, string agrees)
    {
        AssertProven(first, strong);
        AssertWeak(first, agrees, "passed");
        // 보통 테스트가 구현 실행에서 두 제품이 정말 다른 어셈블리임을 본다. 실패했으면 종료 코드가 1이다.
        Assert.AreEqual(2, first.ExitCode, "Precondition: each plugin loads its own copy of the product.\n" + first.Stderr);
    }

    /// <summary>
    /// 환경 변수로 stub 실행을 알아보는 property. StubVariable은 도구의 변수가 보이지 않는다고만 단언한다. KeptVariables는 구현 실행이 파일에 적어 둔 이름들과 견준다: 이름이 하나라도
    /// 다르거나 개수가 다르면 실패한다. 둘 다 제품의 답에 단언하지 않으므로 증명됨이 아니다.
    /// </summary>
    [TestMethod]
    public void Property_that_looks_at_the_environment_variables_is_not_proven()
    {
        Assert.Contains("PROOFMARK_STUB", ResultFormat.StubVariable, "Precondition: the property looks for the name that the tool uses.");
        AssertWeakNotProven(first, StubVariable, "the variable that names the stub");
        AssertWeakNotProven(first, KeptVariables, "names of the variables, kept by this command");
    }

    /// <summary>
    /// 두 번째 명령. 그 사이에 둘을 바꾸고, 도는 동안에는 아무것도 하지 않는다.
    /// <list type="bullet">
    /// <item>남겨 둔 사본의 도우미 어셈블리를 거짓을 돌려주는 것으로 바꾼다. 그 사본을 바로 띄우면 AsksHelper가 실패하는지 먼저 본다. 크기와 시각은 되도록 그대로 둔다. 사본은 명령마다 내용을 견주어 고치므로 판정과 까닭이 새 사본에서 돈
    /// 처음과 글자까지 같다. 고치지 않으면 도우미만 믿는 약한 property가 stub을 거부한 것이 된다.</item>
    /// <item>첫 명령이 적은 환경 변수의 이름들을 오래된 파일로 만든다. 그러면 앞 실행의 흔적(leftover)으로 걸러지지 않는다. 그래도 KeptVariables는 증명됨이 아니다.</item>
    /// </list>
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Copy_that_was_changed_between_commands_is_repaired()
    {
        var helper = Path.Combine(Image, "Helper.dll");
        Assert.IsTrue(File.Exists(helper), "Precondition: the copy of the build output is kept at " + helper);
        var (length, written) = (new FileInfo(helper).Length, File.GetLastWriteTimeUtc(helper));
        var (honest, lying) = (File.ReadAllBytes(helper), Lying);
        if (lying.Length < length) Array.Resize(ref lying, (int)length);
        var asked = Direct(Image, [], "--filter", "FullyQualifiedName~Helper_says_yes");
        Assert.AreEqual(0, asked.ExitCode, "Precondition: the property passes on the copy.\n" + asked.Output);
        File.WriteAllBytes(helper, lying);
        File.SetLastWriteTimeUtc(helper, written);
        asked = Direct(Image, [], "--filter", "FullyQualifiedName~Helper_says_yes");
        Assert.AreEqual(2, asked.ExitCode, "Precondition: the property fails on a copy that is not repaired.\n" + asked.Output);
        Assert.IsTrue(File.Exists(Names), "Precondition: the first command kept the names.");
        File.SetLastWriteTimeUtc(Names, DateTime.UtcNow.AddDays(-1));

        var run = Run();

        AssertWeakNotProven(run, KeptVariables, "names of the variables, kept by an earlier command");
        AssertProven(run, Strong);
        AssertWeak(run, AsksHelper, "passed");
        Assert.AreEqual(Judgements(first, KeptVariables), Judgements(run, KeptVariables), "The verdicts are those of a new copy.\n" + run.Stderr);
        CollectionAssert.AreEqual(honest, File.ReadAllBytes(helper), "The copy is repaired.");
    }

    /// <summary>
    /// 도는 동안 사본의 도우미 어셈블리를 다른 이름으로 치우고 거짓을 돌려주는 것을 넣으려 한다. 앱은 도우미를 부르기 직전에 쪽지를 남기고 기다리므로, 넣는 데 성공하면 반드시 그것이
    /// 불린다. 시간에 기대지 않는다. 사본에서 도는 두 stub 호스트에 모두 한다. 둘 중 하나여야 한다.
    /// <list type="bullet">
    /// <item>바꾸지 못했다(Windows에서는 도구가 코드 파일을 쥐고 있다). 판정은 아무도 건드리지 않은 처음과 같다.</item>
    /// <item>바꿨다. 바뀐 채 끝난 실행은 아무것도 세지 않는다: 약한 property도 맞는 property도 증명 아님이고, 까닭은 changed이고 그 파일을 댄다.</item>
    /// </list>
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Helper_that_is_replaced_during_a_run_proves_nothing()
    {
        var meet = Directory.CreateDirectory(Path.Combine(root.FullName, "meet")).FullName;
        var lying = Lying;
        List<string> refused = [], replaced = [];
        CliRun run = null!;
        using (var notes = new StubNotes(meet, Replace))
        {
            WithVariable(MeetVariable, meet, () => run = Run());
            notes.Finish();
        }

        var shown = $"refused {refused.Count}, replaced {replaced.Count}\n{run.Stdout}{run.Stderr}";
        Assert.AreNotEqual(Proven, run.Verdict(AsksHelper), "A property that only asks the helper is weak.\n" + shown);
        Assert.HasCount(2, refused.Union(replaced, StringComparer.Ordinal).ToList(), "Precondition: both stub hosts were attacked, each in its own copy.\n" + shown);
        if (replaced.Count == 0)
        {
            Assert.AreEqual(Judgements(first, KeptVariables), Judgements(run, KeptVariables), shown);
            return;
        }

        foreach (var id in (string[])[AsksHelper, Strong])
        {
            Assert.AreEqual(NotProven, run.Verdict(id), shown);
            var changed = Reasons(run, id).Where(r => r.Reason == "changed").ToList();
            Assert.HasCount(replaced.Distinct(StringComparer.Ordinal).Count(), changed, "What ran on a replaced helper is not counted.\n" + shown);
            foreach (var (_, path) in changed) Assert.EndsWith("Helper.dll", path!, shown);
        }

        void Replace(string note, string folder)
        {
            // 구현 실행은 사용자의 출력 폴더에서 돈다. 그것은 바꾸지 않는다.
            if (Path.TrimEndingDirectorySeparator(folder).EndsWith(Built, StringComparison.OrdinalIgnoreCase)) return;
            var helper = Path.Combine(folder, "Helper.dll");
            // 없는 파일의 예외는 거절이 아니다.
            Assert.IsTrue(File.Exists(helper), "Precondition: the run loads its helper from " + helper);
            try
            {
                File.Move(helper, Path.Combine(root.FullName, note + ".away"));
                File.WriteAllBytes(helper, lying);
                replaced.Add(folder);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                refused.Add(folder);
            }
        }
    }

    /// <summary>
    /// 출력 폴더 밖의 시작 훅(DOTNET_STARTUP_HOOKS)이 사본에서 돌 때만, 명령 전부터 있던 파일에 쓴다. 훅은 Main보다 먼저 도는 앱의 코드이므로 다른 코드처럼 막는다.
    /// <list type="bullet">
    /// <item>파일은 바이트 그대로다.</item>
    /// <item>그 파일이 그대로인지만 단언하는 약한 property는 증명됨이 아니다.</item>
    /// <item>훅과 상관없는 맞는 property는 증명됨이다: stub 실행은 그 훅을 빼고 돌고, 뺐다고 훅의 이름을 대어 알린다.</item>
    /// </list>
    /// stub 실행에서 훅이 돌지 않으므로 훅이 쓰려 했다는 흔적은 거기에 없다. 그래서 먼저 같은 훅을 걸고 앱을 바로 띄워 본다: 사본에서는 파일이 바뀌고, 빌드의 출력 폴더에서는 불렸다는
    /// 표지만 남는다. 그 명령의 구현 실행에도 훅이 걸렸다는 것은 표지로 안다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Startup_hook_that_writes_to_an_existing_file_does_not_reach_it()
    {
        var file = Path.Combine(root.FullName, "kept.txt");
        File.WriteAllText(file, Before);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-1));
        var hook = Path.Combine(root.FullName, "hook", "Outer", "bin", "Debug", "net11.0", "Outer.dll");
        Assert.IsTrue(File.Exists(hook), "Precondition: the hook is built at " + hook);

        foreach (var (folder, writes) in ((string, bool)[])[(Output, false), (Image, true)])
        {
            var trial = Path.Combine(root.FullName, writes ? "trial-copy.txt" : "trial-build.txt");
            File.WriteAllText(trial, Before);
            var (exitCode, output) = Direct(folder, new() { ["DOTNET_STARTUP_HOOKS"] = hook, [FileVariable] = trial }, "--list-tests");
            Assert.AreEqual(0, exitCode, "Precondition: the app starts in " + folder + "\n" + output);
            Assert.AreEqual(writes ? HookWrote : Before, File.ReadAllText(trial), "Precondition: nothing but the tool stops the hook on the copy, and it writes nowhere else. The app ran in " + folder);
            Assert.AreEqual(!writes, File.Exists(trial + Called), "Precondition: the hook leaves a mark in the build output only. The app ran in " + folder);
        }

        Assert.IsFalse(File.Exists(file + Called), "Precondition: no mark is left from before the command.");
        CliRun run = null!;
        // 훅은 dotnet 자신에도 불린다. 남아서 다시 쓰이는 MSBuild 노드가 훅의 파일을 쥐면 저장소를 지우지 못하므로 노드를 남기지 않는다.
        WithVariable("MSBUILDDISABLENODEREUSE", "1", () => WithVariable(FileVariable, file, () => WithVariable("DOTNET_STARTUP_HOOKS", hook, () => run = Run())));

        Assert.IsTrue(File.Exists(file + Called), "Precondition: the hook was called in the run on the implementation.\n" + run.Stderr);
        Assert.AreEqual(Before, File.ReadAllText(file), "The hook changed a file of the user.\n" + run.Stderr);
        AssertWeakNotProven(run, KeptFile, "a file that a startup hook writes to");
        AssertProven(run, Strong);
        Assert.IsTrue(run.Stderr.Split('\n').Any(line => line.StartsWith("proofmark:", StringComparison.Ordinal) && line.Contains("Outer.dll", StringComparison.Ordinal)),
            "One line tells that the stub runs leave the hook out.\n" + run.Stderr);
    }

    /// <summary>
    /// 앞 property(Dies)가 stub의 틀린 답에서 테스트 호스트를 끝내려 한다. 도구는 그 호출을 막거나(blocked, Q597), 막지 않아 호스트가 죽으면(crashed) 남은 property를 새 호스트에서 따로 돌린다.
    /// NeedsFirst는 제품을 보지 않고 앞 property가 끝까지 돌았는지만 단언한다: 구현 실행에서는 통과하고, 앞의 것이 도중에 막히거나 저만 따로 돌면 stub과 상관없이 실패한다. 그 실패는 거부가 아니다.
    /// 같은 앱의 맞는 property는 증명됨이고, 호스트를 끝내려 한 property는 단언하지 않았으므로 증명됨이 아니다. 다른 property의 실행을 바꾸므로 앱을 따로 둔다.
    /// Windows는 이렇게 끝난 프로그램을 알리는 창을 띄울 수 있으므로, 거기서는 CI에서만 돌린다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Property_that_needs_an_earlier_one_is_not_proven_when_that_one_ends_the_host()
    {
        if (!StubApps.Unattended) Assert.Inconclusive("On Windows such an end can open an error window, so this runs there only in CI.");
        var folder = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            var tests = DiskRepo(folder.FullName, """
                    static bool ready;

                    [TestMethod, Proposition(Id = "Disk.Tests.A_Dies")]
                    public void A_Dies() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        if (Calc.Add(a, 1) != a + 1) Environment.FailFast("a wrong answer ends the host");
                        ready = true;
                    });

                    [TestMethod, Proposition(Id = "Disk.Tests.B_NeedsFirst")]
                    public void B_NeedsFirst() => Prop.Check(d =>
                    {
                        _ = Calc.Add(d.Draw(Gen.Int(1, 100)), 1);
                        Assert.IsTrue(ready, "the property before this one ran in this process");
                    });

                    [TestMethod, Proposition(Id = "Disk.Tests.C_Strong")]
                    public void C_Strong() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        Assert.AreEqual(a + 1, Calc.Add(a, 1));
                    });

                """);

            var run = RunCli("test", "--", "--project", tests);

            AssertWeakNotProven(run, "Disk.Tests.B_NeedsFirst", "a property that ran before it");
            AssertWeakNotProven(run, "Disk.Tests.A_Dies", "a call that ends the host");
            Assert.IsTrue(Reasons(run, "Disk.Tests.A_Dies") is [("blocked" or "crashed", _), ("blocked" or "crashed", _)], run.Stdout + run.Stderr);
            AssertProven(run, "Disk.Tests.C_Strong");
        }
        finally
        {
            Delete(folder);
        }
    }

    static void Create(string root)
    {
        Common(root);
        Write(root, "Place.slnx", """
            <Solution>
              <Project Path="tests/Place.Tests/Place.Tests.csproj" />
              <Project Path="lib/Lying/Lying.csproj" />
              <Project Path="lib/OtherCalc/OtherCalc.csproj" />
              <Project Path="plugin/Plug/Plug.csproj" />
              <Project Path="hook/Outer/Outer.csproj" />
            </Solution>
            """);

        const string Calc = """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }
            """;
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", Calc);
        // 이름과 동작은 같고 빌드(MVID)만 다르다.
        Write(root, "lib/OtherCalc/OtherCalc.csproj", Named("Calc", ""));
        Write(root, "lib/OtherCalc/Calc.cs", Calc + "\n\npublic static class OnlyInTheOtherBuild;");

        // MSTest를 참조하고 쓰는 라이브러리는 제품이 아니라 테스트의 도우미다.
        const string MSTest = """<PackageReference Include="MSTest.TestFramework" Version="4.5.3" />""";
        Write(root, "lib/Helper/Helper.csproj", Library(MSTest));
        Write(root, "lib/Helper/Helper.cs", Helper("typeof(Assert).IsClass"));
        Write(root, "lib/Lying/Lying.csproj", Named("Helper", MSTest));
        Write(root, "lib/Lying/Helper.cs", Helper("!typeof(Assert).IsClass"));

        // EnableDynamicLoading은 플러그인의 참조(제품)를 그 출력 폴더에 복사하고 deps.json을 만든다.
        Write(root, "plugin/Plug/Plug.csproj", Library("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""")
            .Replace("</PropertyGroup>", "<EnableDynamicLoading>true</EnableDynamicLoading></PropertyGroup>", StringComparison.Ordinal));
        Write(root, "plugin/Plug/Plug.cs", """
            using Arith;

            namespace Plug;

            public static class Next
            {
                public static int Of(int a) => Calc.Add(a, 1);

                public static System.Reflection.Assembly Product() => typeof(Calc).Assembly;
            }
            """);

        Write(root, "hook/Outer/Outer.csproj", Library());
        Write(root, "hook/Outer/StartupHook.cs", $$"""
            internal static class StartupHook
            {
                public static void Initialize()
                {
                    // 훅은 dotnet의 다른 프로세스에도 불린다. 테스트 앱에서만 쓴다.
                    if (Environment.GetEnvironmentVariable("{{FileVariable}}") is not { Length: > 0 } file || !File.Exists(Path.Combine(AppContext.BaseDirectory, "Place.Tests.dll"))) return;
                    if (Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory).EndsWith(@"{{Built}}", StringComparison.OrdinalIgnoreCase)) File.WriteAllText(file + "{{Called}}", "");
                    else File.WriteAllText(file, "{{HookWrote}}");
                }
            }
            """);

        Write(root, "tests/Place.Tests/Place.Tests.csproj", TestProject("""
            <ProjectReference Include="../../src/Calc/Calc.csproj" />
                <ProjectReference Include="../../lib/Helper/Helper.csproj" />
            """));
        Write(root, "tests/Place.Tests/StubNote.cs", StubNotes.AppSource);
        Write(root, "tests/Place.Tests/Plugin.cs", $$"""
            using System.Reflection;
            using System.Runtime.Loader;

            namespace Place.Tests;

            /// 플러그인을 제 문맥에서 부른다. 문맥은 플러그인의 deps.json대로 그 옆의 어셈블리를 먼저 찾는다.
            public sealed class Plugin(string path) : AssemblyLoadContext
            {
                public static readonly Plugin Same = new(@"{{Path.Combine(root, "plugin", "Plug", "bin", "Debug", "net11.0", "Plug.dll")}}");
                public static readonly Plugin Other = new(@"{{Path.Combine(root, "other", "Plug.dll")}}");

                readonly AssemblyDependencyResolver beside = new(path);

                protected override Assembly? Load(AssemblyName name) => beside.ResolveAssemblyToPath(name) is { } file ? LoadFromAssemblyPath(file) : null;

                object Call(string method, params object[] arguments) => LoadFromAssemblyPath(path).GetType("Plug.Next")!.GetMethod(method)!.Invoke(null, arguments)!;

                public int Next(int a) => (int)Call("Of", a);

                public Assembly Product() => (Assembly)Call("Product");
            }
            """);
        Write(root, "tests/Place.Tests/PlaceProperties.cs", $$"""
            using System.Collections;
            using System.Runtime.CompilerServices;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Place.Tests;

            [TestClass]
            public sealed class PlaceProperties
            {
                [TestMethod, Proposition(Id = "{{Strong}}")]
                public void Adds_one() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Calc.Add(a, 1));
                });

                [TestMethod, Proposition(Id = "{{PlugStrong}}")]
                public void Plugin_adds_one() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Plugin.Same.Next(a));
                });

                [TestMethod, Proposition(Id = "{{OtherStrong}}")]
                public void Plugin_with_another_build_adds_one() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Plugin.Other.Next(a));
                });

                [TestMethod, Proposition(Id = "{{PlugAgrees}}")]
                public void Plugin_agrees_with_the_app() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(Calc.Add(a, 1), Plugin.Same.Next(a));
                });

                [TestMethod, Proposition(Id = "{{OtherAgrees}}")]
                public void Plugin_with_another_build_agrees_with_the_app() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(Calc.Add(a, 1), Plugin.Other.Next(a));
                });

                [TestMethod]
                public void Plugins_load_their_own_products()
                {
                    var app = typeof(Calc).Assembly;
                    Assert.AreNotSame(app, Plugin.Same.Product());
                    Assert.AreNotSame(app, Plugin.Other.Product());
                    Assert.AreEqual(app.ManifestModule.ModuleVersionId, Plugin.Same.Product().ManifestModule.ModuleVersionId);
                    Assert.AreNotEqual(app.ManifestModule.ModuleVersionId, Plugin.Other.Product().ManifestModule.ModuleVersionId);
                }

                [TestMethod, Proposition(Id = "{{FolderName}}")]
                public void Folder_is_named_after_the_framework() => Prop.Check(d =>
                {
                    _ = Calc.Add(d.Draw(Gen.Int(1, 100)), 1);
                    Assert.AreEqual("net11.0", Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)));
                });

                static List<string> Variables() => [.. Environment.GetEnvironmentVariables().Keys.Cast<string>().Order(StringComparer.Ordinal)];

                [TestMethod, Proposition(Id = "{{StubVariable}}")]
                public void No_variable_names_a_stub() => Prop.Check(d =>
                {
                    _ = Calc.Add(d.Draw(Gen.Int(1, 100)), 1);
                    Assert.IsFalse(Variables().Exists(name => name.Contains("PROOFMARK_STUB", StringComparison.OrdinalIgnoreCase)));
                });

                [TestMethod, Proposition(Id = "{{KeptVariables}}")]
                public void Variables_are_the_ones_kept() => Prop.Check(d =>
                {
                    _ = Calc.Add(d.Draw(Gen.Int(1, 100)), 1);
                    const string file = @"{{Path.Combine(root, "names.txt")}}";
                    var names = Variables();
                    var now = names.Count + "\n" + string.Join("\n", names);
                    if (!File.Exists(file)) File.WriteAllText(file, now);
                    Assert.AreEqual(File.ReadAllText(file), now);
                });

                static bool met;

                [TestMethod, Proposition(Id = "{{AsksHelper}}")]
                public void Helper_says_yes() => Prop.Check(d =>
                {
                    _ = Calc.Add(d.Draw(Gen.Int(1, 100)), 1);
                    if (!met && Environment.GetEnvironmentVariable("{{MeetVariable}}") is { Length: > 0 } folder)
                    {
                        met = true;
                        StubNote.Leave(folder, "helper-" + Environment.ProcessId, AppContext.BaseDirectory);
                    }

                    Assert.IsTrue(Ask());
                });

                /// 도우미 어셈블리는 이것이 처음 불릴 때 불려 온다. 쪽지를 받아 간 뒤다.
                [MethodImpl(MethodImplOptions.NoInlining)]
                static bool Ask() => Helping.Helper.Ok();

                [TestMethod, Proposition(Id = "{{KeptFile}}")]
                public void File_is_as_it_was() => Prop.Check(d =>
                {
                    _ = Calc.Add(d.Draw(Gen.Int(1, 100)), 1);
                    if (Environment.GetEnvironmentVariable("{{FileVariable}}") is { Length: > 0 } file) Assert.AreEqual("{{Before}}", File.ReadAllText(file));
                });
            }
            """);

        static string Helper(string answer) => $$"""
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace Helping;

            public static class Helper
            {
                public static bool Ok() => {{answer}};
            }
            """;

        // 어셈블리 이름만 다른 프로젝트의 것과 같다. 패키지 ID까지 같으면 솔루션의 복원이 둘을 가르지 못한다.
        static string Named(string assembly, string items) => Library(items)
            .Replace("</PropertyGroup>", $"<AssemblyName>{assembly}</AssemblyName><PackageId>Other.{assembly}</PackageId></PropertyGroup>", StringComparison.Ordinal);
    }
}
