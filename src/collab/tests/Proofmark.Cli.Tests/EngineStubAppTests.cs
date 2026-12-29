using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 맞는 property가 제 잘못 없이 증명을 잃지 않고, 증명할 수 없는 앱은 까닭을 말한다(#226). 제품을 찾는 법, 앱이 자신을 알리는 법, 함께 도는 다른 명령, 앞 실행의 흔적을 본다.
/// 솔루션 하나(Apps.slnx)를 클래스에서 진짜 명령으로 한 번 빌드해 돌리고(<see cref="first"/>), 테스트마다 그 결과를 나눠 보거나 다시 빌드하지 않고 한 번 더 돌린다. 순서에 기대지 않는다.
/// <list type="bullet">
/// <item>src/Calc는 제품이다. lib/Helper는 테스트 도구(MSTest)를 참조하므로 제품이 아니라 테스트의 도우미이고, 제품을 PrivateAssets="all"로 숨긴다.</item>
/// <item>lib/Foreign.dll은 남이 만든 DLL이다. 프로젝트가 없고 파일로만 참조한다.</item>
/// <item>tests/Hidden.Tests: 도우미와 남의 DLL을 참조한다. 제품은 도우미를 거쳐서만 부른다.</item>
/// <item>tests/Alone.Tests: 프로젝트도 DLL도 참조하지 않는다. tests/FileOnly.Tests: 남의 DLL만 참조한다. 둘 다 제품이 없다.</item>
/// <item>tests/Folder.Tests: 제 출력 폴더에 파일을 만들었다 지우는 property와, 그 폴더를 보는 property들이 있다.</item>
/// <item>tests/Meet.Tests: 제품이 틀린 답을 주는 실행(stub)에서만 쪽지를 남기고, 사라지기를 기다린다(<see cref="MeetVariable"/>). tests/Other.Tests: 맞는 property 하나뿐이다.</item>
/// </list>
/// 앱의 이름(Alone.Tests 등)은 property의 ID에 넣지 않는다. 그래야 앱을 이르는 줄과 property를 이르는 줄이 갈린다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubAppTests
{
    const string HiddenProduct = "App.HiddenProduct";
    const string ForeignOnly = "App.ForeignOnly";
    const string NoProduct = "App.NoProduct";
    const string ForeignApp = "App.ForeignApp";
    const string MakesAndDeletes = "App.MakesAndDeletes";
    const string SeesFolder = "App.SeesFolder";
    const string ListsFolder = "App.ListsFolder";
    const string NoFile = "App.NoFile";
    const string Meets = "App.Meets";
    const string Other = "App.Other";

    /// <summary>값은 폴더다. Meets가 stub 실행에서 여기에 쪽지를 남기고, 그것이 사라지기를 기다린다.</summary>
    const string MeetVariable = "APP_MEET";

    /// <summary>
    /// Meets가 stub 실행 하나에서 기다리는 가장 긴 시간(초). 지나면 실패하지 않고 그냥 간다. 한도를 두지 않을 수는 없다: CLI가 stub 실행을 적어도 1분, 많으면 dotnet test 시간의 3배에서 끊고, 끊긴 property는 증명을
    /// 잃는다. 그 1분의 절반이다. 가설이다.
    /// </summary>
    const int LongestMeeting = 30;

    /// <summary>
    /// Meets의 사례 하나가 기다리는 가장 긴 시간(밀리초). 한 사례가 3초를 넘으면 엔진이 그 사례를 끊고, 끊긴 실행은 거부로 세지 않는다(Q548). 그래서 쪽지가 남아 있는 동안의 사례는 이만큼만 기다리고 단언 없이 돌아가며,
    /// 쪽지가 사라진 뒤의 사례가 단언한다. 사례 100개로 <see cref="LongestMeeting"/>을 넉넉히 채운다.
    /// </summary>
    const int LongestCase = 500;

    static DirectoryInfo root = null!;
    static CliRun first = null!;

    static string Project(string app) => Path.Combine(root.FullName, "tests", app);

    /// <summary>폴더의 이름이 짧은 까닭: macOS의 임시 폴더는 길고, 거기에 두는 소켓의 경로는 104바이트를 넘지 못한다.</summary>
    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("pm-app-");
        Create(root.FullName);
        first = RunCli("test", "--", "--solution", Path.Combine(root.FullName, "Apps.slnx"));
        CollectionAssert.AreEquivalent((string[])[HiddenProduct, ForeignOnly, NoProduct, ForeignApp, MakesAndDeletes, SeesFolder, ListsFolder, NoFile, Meets, Other], first.Ids,
            "Precondition: every app is built and run.\n" + first.Stdout + first.Stderr);
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        if (root is not null) Delete(root);
    }

    static CliRun Run(Dictionary<string, string?> environment, string app, params string[] args) => TestBuilt(root.FullName, environment, ["--", "--project", Project(app), .. args]);

    /// <summary>도구가 그 앱을 이르는 줄.</summary>
    static List<string> LinesNaming(CliRun run, string app) =>
        [.. run.Stderr.ReplaceLineEndings("\n").Split('\n').Where(l => l.StartsWith("proofmark: ", StringComparison.Ordinal) && l.Contains(app, StringComparison.Ordinal))];

    static string[] Reasons(CliRun run, string id) =>
        run.Entry(id).TryGetProperty("notRejected", out var stubs) ? [.. stubs.EnumerateArray().Select(s => s.GetProperty("reason").GetString()!)] : [];

    static void AssertProven(CliRun run, params string[] ids)
    {
        var wrong = ids.Where(id => run.Verdict(id) != Proven || RejectionTests.Counts(run, id) != (2, 2)).ToList();
        Assert.IsEmpty(wrong, "Right properties lost their proof: " + string.Join(", ", wrong) + "\n" + run.Stdout + run.Stderr);
    }

    // ---- 제품을 찾는다 ----

    /// <summary>
    /// 중간 프로젝트가 제품을 PrivateAssets="all"로 숨겨도 그 제품의 stub이 돌고, 제품의 답을 단언하는 property는 증명된다. 그 앱의 남의 DLL은 제품이 아니다: 그 답만 단언하는 property는
    /// 제품을 부르지 않은 것이라(not-called) 증명되지 않는다. 숨긴 제품은 빌드 출력에서 남의 DLL과 비슷하게 보이므로 함께 본다.
    /// </summary>
    [TestMethod]
    public void Product_that_a_library_keeps_private_is_a_product_and_a_foreign_file_is_not()
    {
        AssertProven(first, HiddenProduct);
        AssertWeakNotProven(first, ForeignOnly, "an answer of a DLL that is no project");
        CollectionAssert.AreEqual((string[])["not-called", "not-called"], Reasons(first, ForeignOnly), "A foreign DLL is no product, so that property calls none.\n" + first.Stdout + first.Stderr);
    }

    /// <summary>심볼릭 링크를 지나는 경로로 연 프로젝트와 솔루션에서도 제품을 찾는다. macOS의 임시 폴더는 늘 링크(/var) 아래다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    [Timeout(900_000, CooperativeCancellation = true)]
    [DataRow("--project", "tests/Disk.Tests", DisplayName = "a project")]
    [DataRow("--solution", "Disk.slnx", DisplayName = "a solution")]
    public void Product_is_found_through_a_symbolic_link(string option, string target) =>
        AssertFoundThrough(static (link, real) => Directory.CreateSymbolicLink(link, real), link => RunCli("test", "--", option, Path.Combine(link, target)));

    /// <summary>
    /// 링크 폴더 안에서 프로젝트를 상대 경로로 부른다. 셸이 하듯 PWD에 링크를 지나는 경로를 둔다. 운영체제가 말하는 현재 폴더는 링크를 푼 것이라, 한 명령이 경로 둘을 함께 본다. PWD가 없으면 링크를 지나는
    /// 경로가 나오지 않아 볼 것이 없다.
    /// </summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Product_is_found_from_inside_a_linked_folder() =>
        AssertFoundThrough(static (link, real) => Directory.CreateSymbolicLink(link, real), static link =>
        {
            var (exitCode, stdout, stderr) = CliProcess(["test", "--", "--project", "tests/Disk.Tests"], new Dictionary<string, string?> { ["PWD"] = link, [SessionVariable] = null, [ResultsVariable] = null }, link);
            return new(exitCode, Encoding.UTF8.GetString(stdout), stderr);
        });

    /// <summary>Windows의 junction 아래에 둔 제품도 찾는다. junction은 관리자가 아니어도 만들 수 있는 폴더 링크다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Product_is_found_through_a_junction() =>
        AssertFoundThrough(static (link, real) =>
        {
            var (exitCode, stdout, stderr) = Process("cmd", ["/c", "mklink", "/J", link, real]);
            Assert.AreEqual(0, exitCode, "Precondition: the junction is made.\n" + Encoding.UTF8.GetString(stdout) + stderr);
        }, static link => RunCli("test", "--", "--project", Path.Combine(link, "tests", "Disk.Tests")));

    /// <summary>
    /// 진짜 폴더에 둔 작은 저장소를 링크 너머로 돌린다. 그 property는 증명되고 명령은 0이다. 빌드가 남기는 것이 경로에 따라 달라지므로 사용자가 쓰는 진짜 명령으로 빌드부터 한다.
    /// </summary>
    static void AssertFoundThrough(Action<string, string> makeLink, Func<string, CliRun> test)
    {
        const string works = "Disk.Tests.Works";
        var folder = Directory.CreateTempSubdirectory("pm-link-");
        var link = Path.Combine(folder.FullName, "link");
        try
        {
            var real = Directory.CreateDirectory(Path.Combine(folder.FullName, "real")).FullName;
            DiskRepo(real, "");
            Write(real, "Disk.slnx", """
                <Solution>
                  <Project Path="tests/Disk.Tests/Disk.Tests.csproj" />
                </Solution>
                """);
            makeLink(link, real);
            Assert.IsNotNull(Directory.ResolveLinkTarget(link, returnFinalTarget: false), "Precondition: the folder is a link.");

            var run = test(link);

            CollectionAssert.AreEqual((string[])[works], run.Ids, "Precondition: the property ran.\n" + run.Stdout + run.Stderr);
            AssertProven(run, works);
            Assert.AreEqual(0, run.ExitCode, run.Stderr);
        }
        finally
        {
            // 링크만 먼저 지운다. 폴더째 지우다 링크를 따라가면 진짜 폴더를 두 번 지운다.
            if (Directory.Exists(link)) Directory.Delete(link);
            Delete(folder);
        }
    }

    // ---- 앱이 자신을 알린다 ----

    /// <summary>
    /// 제품이 하나도 없는 앱은 증명되지 않고, 표준 오류의 한 줄이 그 앱의 이름과 까닭(참조한 프로젝트에 제품이 없다)을 말한다. 말하지 않으면 사용자는 왜 증명되지 않는지 알 수 없다. 제품이 있는
    /// 앱에는 그런 줄이 없다.
    /// </summary>
    [TestMethod]
    [DataRow("Alone.Tests", NoProduct, DisplayName = "an app that references nothing")]
    [DataRow("FileOnly.Tests", ForeignApp, DisplayName = "an app that references only a DLL file")]
    public void App_without_a_product_says_why_it_is_not_proven(string app, string id)
    {
        AssertWeakNotProven(first, id, "an app without a product");
        var lines = LinesNaming(first, app);
        Assert.HasCount(1, lines, $"One line names {app}.\n{first.Stderr}");
        Assert.Contains("project", lines[0], StringComparison.OrdinalIgnoreCase, "The line tells the reason.");
        Assert.IsEmpty(LinesNaming(first, "Other.Tests"), "An app with a product needs no such line.\n" + first.Stderr);
    }

    /// <summary>자신을 알리지 못한 앱은 stub에서 돌 수 없으므로 증명되지 않는다. 그때도 조용히 넘어가지 않고 앱의 이름을 댄다. 알릴 곳을 적은 환경 변수를 비워 흉내 낸다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void App_that_could_not_tell_about_itself_is_named()
    {
        var run = Run([], "Other.Tests", "-e", ResultFormat.HostVariable + "=");

        AssertWeakNotProven(run, Other, "an app that did not tell about itself");
        Assert.IsNotEmpty(LinesNaming(run, "Other.Tests"), "A line names the app.\n" + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    }

    /// <summary>앱의 임시 폴더가 명령의 것과 달라도 앱은 자신을 알리고 증명된다. Unix에서 이름 있는 파이프는 임시 폴더에 있는 소켓이라, 저마다 제 임시 폴더에서 찾으면 만나지 못한다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void App_with_another_temporary_folder_is_proven()
    {
        var other = Directory.CreateDirectory(Path.Combine(root.FullName, "o")).FullName;

        var run = Run([], "Other.Tests", "-e", "TMPDIR=" + other);

        AssertProven(run, Other);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    }

    // ---- 다른 명령, 앞 실행 ----

    /// <summary>겹쳐 돈 두 명령. <paramref name="Held"/>는 둘째를 시작할 때, 도는 첫째가 제 stub 폴더의 owner 파일을 읽을 수도 없게 쥐고 있었는가다.</summary>
    sealed record Overlap(CliRun First, CliRun Second, bool Held);

    /// <summary>
    /// 첫째는 따로 띄운 프로세스다. stub 실행에서 쪽지를 남기고, 그것이 사라질 때까지 사례를 이어 가며 기다린다. 쪽지를 받으면 첫째의 stub 폴더가 있는 것을 보고 둘째(다른 앱)를 처음부터 끝까지 돌리고, 끝난 뒤에 쪽지를 지운다.
    /// 차례는 쪽지가 정하고 시간은 정하지 않는다: 남의 폴더를 치우는 것은 둘째가 맨 먼저 하는 일이라 늘 겹치고, 둘째가 느려 첫째가 먼저 지나가도(<see cref="LongestMeeting"/>) 실패하지 않는다.
    /// 이 컴퓨터에서 도는 다른 명령과 얽히지 않게 둘이 함께 쓰는 임시 폴더를 따로 준다. 두 테스트가 나눠 보며, 먼저 쓰는 쪽이 한 번 돌린다.
    /// </summary>
    static readonly Lazy<Overlap> overlap = new(static () =>
    {
        var temporary = Directory.CreateDirectory(Path.Combine(root.FullName, "t")).FullName;
        var meet = Directory.CreateDirectory(Path.Combine(root.FullName, "meet")).FullName;
        Dictionary<string, string?> environment = new() { ["TMPDIR"] = temporary, ["TMP"] = temporary, ["TEMP"] = temporary };
        string[] owners = [];
        var held = false;
        CliRun? second = null;
        using var notes = new StubNotes(meet, (_, _) =>
        {
            if (second is not null) return;
            owners = [.. Directory.GetDirectories(temporary, "proofmark-stubs-*").Select(folder => Path.Combine(folder, "owner")).Where(File.Exists)];
            held = owners.Length > 0 && owners.All(IsHeld);
            second = Run(environment, "Other.Tests");
        });
        var (exitCode, stdout, stderr) = CliProcess(["test", "--", "--project", Project("Meet.Tests")],
            new Dictionary<string, string?>(environment) { [MeetVariable] = meet, [SessionVariable] = null, [ResultsVariable] = null }, root.FullName);
        notes.Finish();
        CliRun outer = new(exitCode, Encoding.UTF8.GetString(stdout), stderr);
        Assert.HasCount(1, owners, "Precondition: the first command had its stub folder when the second one started.\n" + outer.Stdout + outer.Stderr);
        Assert.IsNotNull(second);
        return new(outer, second, held);
    });

    /// <summary>
    /// 다른 프로세스가 쥐고 있어, 읽기만 하고 모두와 나눠 쓰겠다고 해도 열리지 않는 파일인가. 이렇게 쥔 것만 어떻게 열어 보는 쪽에도 드러난다. 덜 막는 방식(<see cref="FileShare.Read"/>)은 Unix에서 읽는 쪽을 막지 않는다.
    /// </summary>
    static bool IsHeld(string file)
    {
        try
        {
            using var reading = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (IOException error) when (error is not (FileNotFoundException or DirectoryNotFoundException))
        {
            return true;
        }
    }

    /// <summary>같은 컴퓨터에서 proofmark test 둘이 겹쳐 돌아도 서로의 임시 폴더와 결과를 지우지 않는다. 둘 다 0이고 증명됨이다.</summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Commands_that_overlap_keep_the_folders_of_each_other()
    {
        var (outer, second, _) = overlap.Value;

        AssertProven(outer, Meets);
        Assert.AreEqual(0, outer.ExitCode, outer.Stderr);
        AssertProven(second, Other);
        Assert.AreEqual(0, second.ExitCode, second.Stderr);
    }

    /// <summary>
    /// 도는 명령은 제 stub 폴더의 owner 파일을 다른 프로그램이 읽지도 못하게 쥐고 있다. 다른 컨테이너의 명령은 프로세스 번호로 임자를 찾지 못하므로 이것으로만 임자가 살아 있는 줄 안다. 쥔 폴더를 지우지 않는 것은
    /// <see cref="AbandonedStubFolderTests"/>가 본다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Running_command_holds_its_owner_file() =>
        Assert.IsTrue(overlap.Value.Held, "Another program could open the owner file of a running command and read it.");

    /// <summary>
    /// 한 property가 출력 폴더에 파일을 만들었다 지우면 폴더의 고친 시각이 바뀐다. 그래도 그 폴더가 있는지 보거나 안의 파일을 나열하는 이웃은 앞 실행의 흔적을 본 것이 아니므로 증명을 잃지 않는다.
    /// </summary>
    [TestMethod]
    public void Property_that_makes_and_deletes_a_file_in_the_output_folder_takes_no_proof_of_the_others() =>
        AssertProven(first, MakesAndDeletes, SeesFolder, ListsFolder, NoFile);

    static void Create(string root)
    {
        Common(root);
        Write(root, "Apps.slnx", """
            <Solution>
              <Project Path="tests/Hidden.Tests/Hidden.Tests.csproj" />
              <Project Path="tests/Alone.Tests/Alone.Tests.csproj" />
              <Project Path="tests/FileOnly.Tests/FileOnly.Tests.csproj" />
              <Project Path="tests/Folder.Tests/Folder.Tests.csproj" />
              <Project Path="tests/Meet.Tests/Meet.Tests.csproj" />
              <Project Path="tests/Other.Tests/Other.Tests.csproj" />
            </Solution>
            """);
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }
            """);
        Write(root, "lib/Helper/Helper.csproj", Library("""
            <PackageReference Include="MSTest.TestFramework" Version="4.5.3" />
                <ProjectReference Include="../../src/Calc/Calc.csproj" PrivateAssets="all" />
            """));
        Write(root, "lib/Helper/Till.cs", """
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace Helping;

            public static class Till
            {
                public static int Next(int a)
                {
                    Assert.IsGreaterThan(0, a);
                    return Arith.Calc.Add(a, 1);
                }
            }
            """);
        File.WriteAllBytes(Path.Combine(root, "lib", "Foreign.dll"), ForeignDll());
        const string foreign = """<Reference Include="Foreign" HintPath="../../lib/Foreign.dll" />""";
        const string calc = """<ProjectReference Include="../../src/Calc/Calc.csproj" />""";

        App("Hidden.Tests", """<ProjectReference Include="../../lib/Helper/Helper.csproj" />""" + foreign,
            Property(HiddenProduct, "Helper_adds_one", "Assert.AreEqual(a + 1, Helping.Till.Next(a));")
            + Property(ForeignOnly, "Foreign_adds_one", "Assert.AreEqual(a + 1, Foreign.Adder.Next(a));"));
        App("Alone.Tests", "", Property(NoProduct, "Own_code_adds_one", "Assert.AreEqual(a + 1, int.Parse($\"{a + 1}\"));"));
        App("FileOnly.Tests", foreign, Property(ForeignApp, "Foreign_adds_one", "Assert.AreEqual(a + 1, Foreign.Adder.Next(a));"));
        App("Folder.Tests", calc,
            Property(MakesAndDeletes, "Makes_and_deletes_a_file", """
                var file = Path.Combine(AppContext.BaseDirectory, "cache-" + Guid.NewGuid().ToString("N"));
                        File.WriteAllText(file, "cached");
                        Assert.AreEqual("cached", File.ReadAllText(file));
                        File.Delete(file);
                        Assert.AreEqual(a + 1, Arith.Calc.Add(a, 1));
                """)
            + Property(SeesFolder, "Sees_the_folder", "Assert.IsTrue(Directory.Exists(AppContext.BaseDirectory));\n        Assert.AreEqual(a + 1, Arith.Calc.Add(a, 1));")
            + Property(ListsFolder, "Lists_the_folder", "Assert.IsNotEmpty(Directory.GetFiles(AppContext.BaseDirectory, \"*.json\"));\n        Assert.AreEqual(a + 1, Arith.Calc.Add(a, 1));")
            + Property(NoFile, "Adds_one", "Assert.AreEqual(a + 1, Arith.Calc.Add(a, 1));"));
        App("Meet.Tests", calc, "    static string? note;\n    static System.Diagnostics.Stopwatch? meeting;\n\n" + Property(Meets, "Adds_one", $$"""
            if (Arith.Calc.Add(1, 1) != 2 && Environment.GetEnvironmentVariable("{{MeetVariable}}") is { Length: > 0 } folder)
                    {
                        if (note is null) File.WriteAllText(note = Path.Combine(folder, $"stub-{Environment.ProcessId}.note"), "\u0004");
                        meeting ??= System.Diagnostics.Stopwatch.StartNew();
                        for (var clock = System.Diagnostics.Stopwatch.StartNew(); File.Exists(note) && clock.ElapsedMilliseconds < {{LongestCase}};) Thread.Sleep(20);
                        if (File.Exists(note) && meeting.Elapsed < TimeSpan.FromSeconds({{LongestMeeting}})) return;
                    }

                    Assert.AreEqual(a + 1, Arith.Calc.Add(a, 1));
            """));
        App("Other.Tests", calc, Property(Other, "Adds_one", "Assert.AreEqual(a + 1, Arith.Calc.Add(a, 1));"));

        void App(string name, string items, string members)
        {
            Write(root, $"tests/{name}/{name}.csproj", TestProject(items));
            Write(root, $"tests/{name}/Properties.cs", $$"""
                using Microsoft.VisualStudio.TestTools.UnitTesting;
                using Proofmark;

                namespace {{name}};

                [TestClass]
                public sealed class AppProperties
                {
                {{members}}
                }
                """);
        }

        static string Property(string id, string method, string body) => $$"""
                [TestMethod, Proposition(Id = "{{id}}")]
                public void {{method}}() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    {{body}}
                });


            """;
    }

    /// <summary>남이 만든 DLL 하나. 앱이 컴파일할 때 참조할 수 있게, 도는 런타임의 어셈블리가 아니라 SDK에 있는 참조 어셈블리로 컴파일한다.</summary>
    static byte[] ForeignDll()
    {
        var dotnet = new FileInfo(typeof(object).Assembly.Location).Directory!.Parent!.Parent!.Parent!;
        var reference = Directory.GetFiles(Path.Combine(dotnet.FullName, "packs", "Microsoft.NETCore.App.Ref"), "System.Runtime.dll", SearchOption.AllDirectories)[0];
        using var image = new MemoryStream();
        var made = CSharpCompilation.Create("Foreign", [CSharpSyntaxTree.ParseText("""
            namespace Foreign;

            public static class Adder
            {
                public static int Next(int a) => a + 1;
            }
            """)], [MetadataReference.CreateFromFile(reference)], new(OutputKind.DynamicallyLinkedLibrary)).Emit(image);
        Assert.IsTrue(made.Success, "Precondition: the foreign DLL compiles.\n" + string.Join("\n", made.Diagnostics));
        return image.ToArray();
    }
}
