using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 한 세션의 결과를 잃지 않는다(#187)를 실제 솔루션과 실제 <c>dotnet test</c>로 본다. 판정의 세부는 <see cref="KeptResultsTests"/>가 본다.
/// 임시 폴더의 솔루션 하나를 한 번 빌드하고, 테스트마다 환경 변수로 테스트 코드의 행동만 바꿔 다시 빌드하지 않고 돌린다(<see cref="Built"/>).
/// <list type="bullet">
/// <item>tests/Api와 tests/Web: 어셈블리 이름이 같은(Shop.Tests) 두 MSTest 프로젝트.</item>
/// <item>tests/Contract: 계약 테스트의 기반 클래스를 둔 라이브러리. Web의 두 픽스처가 이어받으므로 한 프로세스에서 같은 property가 두 번 돈다.</item>
/// <item>tests/Multi: 대상 프레임워크가 net11.0과 net11.0-windows인 프로젝트. net11.0-windows는 Windows에서만 돌므로 다른 OS에서는 하나다.</item>
/// <item>tests/Plain: 엔진을 쓰지만 property가 없는 라이브러리. tests/Lone이 참조한다.</item>
/// <item>tests/Far: property가 없는 tests/Middle을 거쳐 Contract를 참조한다. tests/Bare는 Contract를 프로젝트 참조로만 두고 그 타입을 하나도 쓰지 않는다.</item>
/// <item>tests/Retry: 두 클래스에 property가 하나씩 있다. 하나(Shaky)는 준비나 단언이 한 번 실패하게 할 수 있다. 솔루션에는 넣지 않는다.</item>
/// <item>tests/Desk: 대상이 net11.0-windows 하나이고 Contract를 참조만 한다. Windows에서만 Contract도 두 프레임워크로 빌드한다(Web은 net11.0의 것을 쓴다).</item>
/// <item>tests/Shop: 제품(Shop.Orders). 테스트 프로젝트와 계약·플러그인 라이브러리가 모두 참조하고, property마다 그 메서드를 불러 엔진 stub 둘(default,
/// negative)을 모두 거부한다. 그래서 red 기록 단계 없이 proofmark test 한 번으로 증명된다. 한 번만 실패하게 하는 표지는 stub 실행(Order.Add(1, 1)이 2가
/// 아님)에서 쓰지 않는다. 그래야 stub 실행이 구현 실행보다 먼저 돌아도 그 표지가 구현 실행에 남는다.</item>
/// <item>shared/Shared.slnx는 Web과 Far, pair/Pair.slnx는 Web과 Lone, desk/Desk.slnx는 Web과 Desk다. Shop.slnx는 Api, Web, Multi다.</item>
/// </list>
/// 참조한 라이브러리(직접이든 건너서든)의 property도 리포트에 있다. 그 안의 코드가 하나도 돌지 않으면 그 라이브러리의 모듈 초기화는 돌지 않으므로(실측)
/// 라이브러리 자신은 알릴 수 없다.
/// 재시도는 MSTest SDK의 확장(EnableMicrosoftTestingExtensionsRetry)이다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class KeptResultsCommandTests
{
    const string Api = "Shop.Api.Total";
    const string Web = "Shop.Web.Total";
    const string Contract = "Shop.Contract.Total";
    const string Lone = "Shop.Lone.Total";
    const string Far = "Shop.Far.Total";
    const string Bare = "Shop.Bare.Total";
    const string Desk = "Shop.Desk.Total";
    const string FarNoTransitive = "Shop.FarNoTransitive.Total";
    const string FarPrivate = "Shop.FarPrivate.Total";
    const string FarRuntime = "Shop.FarRuntime.Total";
    const string Loader = "Shop.Loader.Total";
    const string PluginFirst = "Shop.Plugin.First";
    const string PluginSecond = "Shop.Plugin.Second";
    const string Packed = "Shop.Packed.Total";
    const string Tax = "Shop.Rates.Tax";
    const string Steady = "Shop.Retry.Steady";
    const string Shaky = "Shop.Retry.Shaky";
    const string Both = "Shop.Multi.Both";
    const string OnlyNet = "Shop.Multi.OnlyNet";
    const string OnlyWindows = "Shop.Multi.OnlyWindows";

    /// <summary>값은 파일 경로다. 그 파일이 없으면 만들고, 그 프로세스에서는 Web의 property가 실패한다.</summary>
    const string FailOnceVariable = "SHOP_FAIL_ONCE";

    /// <summary>값은 파일 경로다. 그 파일이 없으면 만들고, 그 프로세스에서는 Web의 보통 테스트가 실패한다.</summary>
    const string PlainFailsOnceVariable = "SHOP_PLAIN_FAILS_ONCE";

    /// <summary>값은 파일 경로다. 그 파일이 없으면 만들고, 그 프로세스에서는 Shaky가 든 클래스의 준비([ClassInitialize])가 실패한다. stub 실행에서는 실패하지 않는다.</summary>
    const string SetupFailsOnceVariable = "SHOP_SETUP_FAILS_ONCE";

    /// <summary>값이 있으면 계약 테스트를 두 번째로 도는 픽스처가 사례를 도는 중에 프로세스를 끝낸다.</summary>
    const string CrashVariable = "SHOP_CRASH";

    static DirectoryInfo root = null!;

    static string Project(string name) => Path.Combine(root.FullName, "tests", name);

    /// <summary>솔루션을 빌드한다. red 기록 단계는 없다: 테스트마다 proofmark test 한 번이 구현과 엔진 stub을 함께 돌린다.</summary>
    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_solution(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-kept-");
        Create(root.FullName);

        // 테스트마다 --no-build로 돌리므로, 다른 솔루션에 없는 프로젝트까지 여기서 한 번에 빌드한다. Loader는 참조하지 않은 Plugin을 빌드 출력의 경로로 불러온다.
        // 이 솔루션은 제 폴더에 둔다: 인수 없는 dotnet test는 솔루션이 둘인 폴더에서 고르지 못한다.
        string[] projects = ["Plugin", "Api", "Web", "Multi", "Lone", "Far", "Bare", "Retry", "FarNoTransitive", "FarPrivate", "FarRuntime", "Loader", "Packed", .. OperatingSystem.IsWindows() ? (string[])["Desk"] : []];
        Write(root.FullName, "every/Every.slnx", $"""
            <Solution>
              {string.Join("\n  ", projects.Select(project => $"<Project Path=\"../tests/{project}/{project}.csproj\" />"))}
            </Solution>
            """);
        Build(root.FullName, Path.Combine(root.FullName, "every", "Every.slnx"));
    }

    static void Build(string directory, string project)
    {
        var built = Process("dotnet", ["build", project, "-nologo"], new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null }, directory);
        Assert.AreEqual(0, built.ExitCode, $"Precondition: {project} builds.\n" + Encoding.UTF8.GetString(built.Stdout) + built.Stderr);
    }

    [ClassCleanup]
    public static void Delete_the_solution()
    {
        if (root is not null) Delete(root);
    }

    /// <summary>솔루션 폴더에서 proofmark test를 따로 띄운다. 작업대가 환경에 둔 세션과 결과 폴더는 지운다.</summary>
    static CliRun Test(Dictionary<string, string?> environment, params string[] args)
    {
        Dictionary<string, string?> variables = new(environment) { [SessionVariable] = null, [ResultsVariable] = null };
        var (exitCode, stdout, stderr) = CliProcess(["test", .. args], variables, root.FullName);
        return new(exitCode, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(stdout), stderr);
    }

    /// <summary>솔루션 폴더에서 이미 빌드한 출력을 다시 빌드하지 않고 돌려 판정한다(<see cref="TestBuilt"/>).</summary>
    static CliRun Built(Dictionary<string, string?> environment, params string[] args) => TestBuilt(root.FullName, environment, args);

    static string[] MultiIds => OperatingSystem.IsWindows() ? [Both, OnlyNet, OnlyWindows] : [Both, OnlyNet];

    /// <summary>
    /// 이름이 같은 두 어셈블리와 대상 프레임워크 둘이 한 솔루션에서 함께 돈다(dotnet test는 동시에 돌린다). 모두 통과하면 모두 증명됨이고 0이다.
    /// 지금은 나중에 쓴 목록만 남아 property가 리포트에서 빠진다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Solution_with_two_assemblies_of_one_name_is_proven_as_a_whole()
    {
        var run = Built([], "--");

        CollectionAssert.AreEqual(((string[])[Api, Web, Contract, .. MultiIds]).Order(StringComparer.Ordinal).ToList(), run.Ids, run.Stdout + run.Stderr);
        foreach (var id in run.Ids) Assert.AreEqual(Proven, run.Verdict(id), run.Stdout + run.Stderr);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 필터가 Web과 Multi의 테스트를 모두 거른다. 불러온 어셈블리이므로 그 property는 not-run이고 2다. Web이 참조하는 계약 라이브러리의
    /// property도 그렇다. Api는 증명됨이다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Assembly_left_empty_by_a_filter_is_not_run()
    {
        var run = Built([], "--", "--filter", "FullyQualifiedName~ApiProperties");

        CollectionAssert.AreEqual(((string[])[Api, Web, Contract, .. MultiIds]).Order(StringComparer.Ordinal).ToList(), run.Ids, run.Stdout + run.Stderr);
        foreach (var id in run.Ids) Assert.AreEqual(id == Api ? Proven : NotRun, run.Verdict(id), run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    }

    /// <summary>Web의 property는 돌았지만 Web이 참조하는 계약 라이브러리의 property는 아무도 돌리지 않았다(두 픽스처를 필터가 거름). not-run이고 2다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Library_nobody_executes_is_not_run() =>
        AssertLibraryIsNotRun(Web, Built([], "--", "--project", Project("Web"), "--filter", "FullyQualifiedName~WebProperties"));

    /// <summary>
    /// 건너서 참조한 라이브러리(Far), 참조만 두고 타입을 하나도 쓰지 않는 라이브러리(Bare)도 같다. 뒤의 것은 파생 픽스처를 지운 프로젝트다. 컴파일러는 쓰지
    /// 않는 참조를 어셈블리에 적지 않으므로, 어셈블리의 참조 목록만 보면 놓친다.
    /// 컴파일이 Contract를 받지 않아도 빌드가 Contract.dll을 출력 폴더와 deps.json에 싣는 경우도 같다. 테스트 실행이 불러올 수 있는 라이브러리는 컴파일
    /// 참조가 아니라 빌드가 배포하는 집합이다. 건너는 프로젝트 참조를 끈 Far(DisableTransitiveProjectReferences), Contract를 PrivateAssets="all"로 숨긴
    /// 중간 라이브러리, PrivateAssets="compile"로 실행 자산만 넘기는 중간 라이브러리다. 셋 다 지금은 Contract가 리포트에 없고 0이다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow("Far", Far, DisplayName = "referenced through a library without properties")]
    [DataRow("Bare", Bare, DisplayName = "referenced but no type of it is used")]
    [DataRow("FarNoTransitive", FarNoTransitive, DisplayName = "deployed although transitive project references are off")]
    [DataRow("FarPrivate", FarPrivate, DisplayName = "deployed although the middle library keeps it private")]
    [DataRow("FarRuntime", FarRuntime, DisplayName = "deployed although the middle library flows no compile asset")]
    public void Library_referenced_out_of_sight_is_not_run(string project, string own)
    {
        var run = Built([], "--", "--project", Project(project));
        try
        {
            AssertLibraryIsNotRun(own, run);
        }
        catch (AssertFailedException failure)
        {
            // 진단만 한다(macOS에서만 실패한 Far 행). 단언은 그대로이고, 통과하면 아무것도 더 하지 않는다.
            throw new AssertFailedException(failure.Message + "\n\n" + Explain(project), failure);
        }
    }

    /// <summary>
    /// 같은 Far를 심볼릭 링크로 들어간 폴더에서 빌드하고 돌린다(macOS의 임시 폴더 /var → /private/var와 같은 모양). 작업 폴더는 링크를 지나 들어가므로
    /// 프로세스가 보는 현재 폴더는 실제 경로이고, 프로젝트 경로는 링크 경로다. 지금은 restore가 Far의 assets에서 Middle을 떨어뜨려 Contract가 리포트에 없고
    /// 0이다(macOS CI에서 Far 행이 실패한 원인). Unix 전용: Windows에서 심볼릭 링크를 만들려면 관리자 권한이나 개발자 모드가 필요하다. CI의 Linux와
    /// macOS가 확인한다.
    /// </summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Library_referenced_out_of_sight_through_a_symbolic_link_is_not_run()
    {
        var folder = Directory.CreateTempSubdirectory("proofmark-link-");
        try
        {
            var real = Directory.CreateDirectory(Path.Combine(folder.FullName, "real"));
            Create(real.FullName);
            var link = Directory.CreateSymbolicLink(Path.Combine(folder.FullName, "link"), real.FullName).FullName;
            var far = Path.Combine(link, "tests", "Far");

            Build(link, Path.Combine(far, "Far.csproj"));

            AssertLibraryIsNotRun(Far, TestBuilt(link, [], "--", "--project", far));
        }
        finally
        {
            Delete(folder);
        }
    }

    /// <summary>
    /// 플러그인 방식: Loader는 Plugin을 참조하지 않고, 빌드 출력의 경로로 불러와(Assembly.LoadFrom) 그 property 둘 가운데 First만 부른다. 불러와서 돌린
    /// 어셈블리는 그 실행의 범위에 든다. First는 돌아 통과했으므로 증명됨이고, 아무도 돌리지 않은 Second는 not-run이며 2다. Second를 빼고 0이라 하면
    /// 같은 어셈블리의 돌지 않은 property를 아무도 모른다.
    /// 초안 밖 가정: Plugin이 부르는 제품(Shop.Orders)은 Loader도 참조하므로 stub 실행에서는 그 stub이 불린다. 그래서 First는 stub을 모두 거부한다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Property_of_an_assembly_loaded_by_path_that_did_not_run_is_not_run()
    {
        var run = Built([], "--", "--project", Project("Loader"));

        CollectionAssert.AreEqual((string[])[Loader, PluginFirst, PluginSecond], run.Ids, run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(Loader), run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(PluginFirst), run.Stdout + run.Stderr);
        Assert.AreEqual(NotRun, run.Verdict(PluginSecond), run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 배포 집합을 모르는 실행: 테스트 앱의 deps.json이 없다. 그러면 빌드가 무엇을 배포했는지 알 수 없어, 돌지 않은 라이브러리의 property가 리포트에서 빠질 수
    /// 있다. 그래서 0이 아니라 2이고, 그 앱을 한 줄로 알린다. 무엇이 테스트 도구인지도 알 수 없어 감쌀 것을 정하지 못하므로 stub을 돌리지 않는다: 제 property는 통과했어도
    /// 증명 아님이고, 까닭이 없는 deps.json을 댄다. 같은 앱을 deps.json과 함께 돌리면 증명됨이고 0이며 그 줄들이 없다.
    /// deps.json은 테스트가 끝나면 되돌린다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void App_without_its_deps_json_does_not_end_with_0()
    {
        var deps = Path.Combine(Project("Api"), "bin", "Debug", "net11.0", "Shop.Tests.deps.json");
        var control = Built([], "--", "--project", Project("Api"));
        Assert.AreEqual(0, control.ExitCode, "Precondition: with its deps.json the app ends with 0.\n" + control.Stdout + control.Stderr);
        Assert.IsEmpty(Unprepared(control), control.Stderr);
        Assert.IsEmpty(NoticesNaming("Shop.Tests", control), control.Stderr);
        Assert.IsTrue(File.Exists(deps), "Precondition: the build wrote " + deps);

        File.Move(deps, deps + ".away");
        try
        {
            var run = Built([], "--", "--project", Project("Api"));

            // 까닭 줄은 파일의 종류를 대고, 앱의 이름은 배포 집합을 모른다는 다른 줄이 댄다.
            AssertUnknownDeployment("Shop.Tests", Api, run, unwatched: "has no .deps.json file next to it");
        }
        finally
        {
            File.Move(deps + ".away", deps);
        }
    }

    /// <summary>
    /// 배포된 파일 하나를 열 수 없는 실행. Lone의 출력 폴더에는 Plain.dll이 배포되어 있고, 테스트는 그 코드를 부르지 않으므로 불러오지 않는다. 그 파일을
    /// 아무도 열 수 없게 하면(Windows는 공유 없이 열어 두고, Unix는 권한을 모두 뺀다) 그 파일에 property가 있는지 알 수 없다. 그래서 0이 아니라 2이고,
    /// 그 앱을 한 줄로 알린다. 그 코드를 감쌀 수도 없으므로 stub과 함께 돌리지 않는다: 제 property는 증명 아님이고, 까닭이 그 파일을 댄다. 평소 Lone은 증명됨이고 0이다.
    /// Unix에서 root는 권한과 무관하게 열 수 있으므로 그때는 결론을 내지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void App_whose_deployed_file_cannot_be_opened_does_not_end_with_0()
    {
        var plain = Path.Combine(Project("Lone"), "bin", "Debug", "net11.0", "Shop.Plain.dll");
        Assert.IsTrue(File.Exists(plain), "Precondition: the build deployed " + plain);
        var control = Built([], "--", "--project", Project("Lone"));
        Assert.AreEqual(0, control.ExitCode, "Precondition: with every file readable the app ends with 0.\n" + control.Stdout + control.Stderr);
        Assert.IsEmpty(Unprepared(control), control.Stderr);
        Assert.IsEmpty(NoticesNaming("Shop.Lone.Tests", control), control.Stderr);

        FileStream? held = null;
        var mode = OperatingSystem.IsWindows() ? default : File.GetUnixFileMode(plain);
        try
        {
            if (OperatingSystem.IsWindows()) held = new FileStream(plain, FileMode.Open, FileAccess.Read, FileShare.None);
            else File.SetUnixFileMode(plain, UnixFileMode.None);
            if (!OperatingSystem.IsWindows() && CanOpen(plain)) Assert.Inconclusive("This user opens files whatever their permissions (root), so the file cannot be made unreadable.");

            var run = Built([], "--", "--project", Project("Lone"));

            AssertUnknownDeployment("Shop.Lone.Tests", Lone, run, unwatched: Path.GetFileName(plain));
        }
        finally
        {
            held?.Dispose();
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(plain, mode);
        }

        static bool CanOpen(string path)
        {
            try
            {
                using var _ = File.OpenRead(path);
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// 단일 파일로 게시한 테스트 앱(PublishSingleFile, 프레임워크 의존). deps.json이 실행 파일 안에 묶여 디스크에 없다. dotnet test의 --test-modules로 그 앱을
    /// 두 번 돌린다.
    /// <list type="bullet">
    /// <item>지금의 소스에서 나왔는지 보지 않는 길(<see cref="TestBuilt"/>): 제 property가 증명됐어도 배포 집합을 모르므로 2이고, 그 앱을 한 줄로 알린다. 여기서 0을
    /// 막는 것은 배포 집합뿐이다.</item>
    /// <item>실제 proofmark test: 이번에 빌드하지 않은 앱이라 지금의 소스에서 나왔는지 알 수 없으므로 증명되지 않고 2다(#188). 그래도 배포 집합을 모른다는 것을
    /// 따로 한 줄로 알린다.</item>
    /// </list>
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Single_file_app_does_not_end_with_0()
    {
        var published = NewDirectory();
        try
        {
            var environment = new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null };
            var publish = Process("dotnet",
            [
                "publish", Path.Combine(Project("Packed"), "Packed.csproj"), "-nologo", "-c", "Debug", "-r", System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier,
                "--self-contained", "false", "-p:PublishSingleFile=true", "-o", published.FullName,
            ], environment, root.FullName);
            Assert.AreEqual(0, publish.ExitCode, "Precondition: the app publishes as one file.\n" + Encoding.UTF8.GetString(publish.Stdout) + publish.Stderr);
            var app = Path.Combine(published.FullName, OperatingSystem.IsWindows() ? "Shop.Packed.Tests.exe" : "Shop.Packed.Tests");
            Assert.IsTrue(File.Exists(app), "Precondition: the single file is " + app);
            Assert.IsFalse(File.Exists(Path.Combine(published.FullName, "Shop.Packed.Tests.deps.json")), "Precondition: no deps.json is on disk.");

            // 게시한 앱을 dotnet test의 --test-modules로 돌린다. 현재 폴더는 Packed 프로젝트다.
            var name = Path.GetFileName(app);
            string[] args = ["--", "--test-modules", name, "--root-directory", published.FullName];

            // 묶인 제품의 IL로 stub을 만들 수 있는지는 초안이 정하지 않았다. 증명됨이든 아니든 그 앱을 한 줄로 알리고 2다.
            AssertUnknownDeployment("Shop.Packed.Tests", Packed, TestBuilt(Project("Packed"), [], args), unwatched: null);

            var (exitCode, stdout, stderr) = CliProcess(["test", .. args], environment, Project("Packed"));
            var run = new CliRun(exitCode, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(stdout), stderr);

            CollectionAssert.AreEqual((string[])[Packed], run.Ids, run.Stdout + run.Stderr);
            Assert.AreEqual(NotProven, run.Verdict(Packed), "Nothing shows which source this app was built from.\n" + run.Stdout + run.Stderr);
            var notices = NoticesNaming("Shop.Packed.Tests", run);
            Assert.HasCount(1, notices.Where(l => l.Contains("libraries the build deployed", StringComparison.Ordinal)).ToList(), "One line of its own says that the deployment is unknown.\n" + run.Stderr);
            Assert.HasCount(1, notices.Where(l => l.Contains("current source", StringComparison.Ordinal)).ToList(), "One line of its own says that the source is unknown.\n" + run.Stderr);
            Assert.HasCount(2, notices, run.Stderr);
            Assert.AreEqual(2, run.ExitCode, run.Stdout + run.Stderr);
        }
        finally
        {
            Delete(published);
        }
    }

    static IEnumerable<string> Notices(CliRun run) => run.Stderr.ReplaceLineEndings("\n").Split('\n').Where(l => l.StartsWith("proofmark: ", StringComparison.Ordinal));

    /// <summary>stub 실행을 준비하지 못한 까닭의 줄. 파일의 경로를 대므로 어셈블리 이름이 우연히 들 수 있어 <see cref="NoticesNaming"/>에서 뺀다.</summary>
    static List<string> Unprepared(CliRun run) => [.. Notices(run).Where(l => l.Contains("could not be prepared, so its properties are not proven", StringComparison.Ordinal))];

    /// <summary>"proofmark:"로 시작하는 stderr 줄 가운데 그 어셈블리 이름을 담은 줄. <see cref="Unprepared"/>는 따로 본다.</summary>
    static List<string> NoticesNaming(string assembly, CliRun run) =>
        [.. Notices(run).Where(l => l.Contains(assembly, StringComparison.Ordinal) && !Unprepared(run).Contains(l))];

    /// <summary>
    /// 배포 집합을 모르는 앱: 제 property만 리포트에 있고, 그 앱을 한 줄로 알리며 2다. <paramref name="unwatched"/>는 읽지 못해 stub 실행을 감쌀 수 없게 한 파일을 대는 말이다:
    /// 그 property는 증명 아님이고, 까닭 한 줄이 그 파일을 댄다. null이면(그런 파일이 무엇인지 정해지지 않은 앱) 증명됨이거나 증명 아님이고, 실패는 아니다.
    /// </summary>
    static void AssertUnknownDeployment(string assembly, string own, CliRun run, string? unwatched)
    {
        CollectionAssert.AreEqual((string[])[own], run.Ids, run.Stdout + run.Stderr);
        if (unwatched is null) CollectionAssert.Contains((string[])[Proven, NotProven], run.Verdict(own), run.Stdout + run.Stderr);
        else
        {
            Assert.AreEqual(NotProven, run.Verdict(own), "Code that cannot be watched does not run on stubs.\n" + run.Stdout + run.Stderr);
            var reasons = Unprepared(run);
            Assert.HasCount(1, reasons, "One line says why no stub ran.\n" + run.Stderr);
            Assert.Contains(unwatched, reasons[0], "The reason names what could not be read.");
        }

        Assert.HasCount(1, NoticesNaming(assembly, run), "One line names the app whose deployment is unknown.\n" + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stdout + run.Stderr);
    }

    /// <summary>
    /// 실패한 행을 설명한다. 테스트 어셈블리가 참조한 라이브러리 목록을 싣지 않은 까닭을 CI 로그에서 찾으려는 진단이다. 임시 폴더의 실제 경로, 그 프로젝트의
    /// 컴파일이 받는 참조(MSBuild가 계산한 것), 출력 폴더와 Contract의 참조 어셈블리에 실린 Proofmark 메타데이터, 같은 호출을 결과 폴더를 남겨 다시 돌린 목록을
    /// 보인다. 부분마다 실패해도 다음 부분으로 간다.
    /// </summary>
    static string Explain(string project)
    {
        var text = new StringBuilder("---- diagnostics for ").Append(project).Append(" ----\n");
        void Part(string title, Action<StringBuilder> body)
        {
            text.Append("== ").Append(title).Append('\n');
            try
            {
                body(text);
            }
            catch (Exception error)
            {
                text.Append("(failed: ").Append(error.GetType().Name).Append(": ").Append(error.Message).Append(")\n");
            }
        }

        Part("temporary root", t =>
        {
            t.Append("root: ").Append(root.FullName).Append('\n');
            t.Append("Path.GetTempPath(): ").Append(Path.GetTempPath()).Append('\n');
            t.Append("TMPDIR: ").Append(Environment.GetEnvironmentVariable("TMPDIR")).Append('\n');
            if (!OperatingSystem.IsWindows())
            {
                var (_, stdout, stderr) = Process("sh", ["-c", "cd \"$1\" && pwd -P", "sh", root.FullName]);
                t.Append("pwd -P: ").Append(Encoding.UTF8.GetString(stdout).Trim()).Append(stderr.Trim()).Append('\n');
            }
        });

        Part("references MSBuild gives the compilation", t =>
        {
            var (exitCode, stdout, stderr) = Process("dotnet",
            [
                "msbuild", Path.Combine(Project(project), project + ".csproj"), "-nologo", "-t:FindReferenceAssembliesForReferences", "-p:BuildProjectReferences=false",
                "-getItem:ReferencePathWithRefAssemblies", "-getItem:ProjectReference", "-getProperty:MSBuildProjectDirectory",
                "-getProperty:DisableTransitiveProjectReferences", "-getProperty:ProjectAssetsFile",
            ], new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null }, root.FullName);
            t.Append("exit code ").Append(exitCode).Append('\n');
            var json = Encoding.UTF8.GetString(stdout);
            try
            {
                using var document = System.Text.Json.JsonDocument.Parse(json);
                foreach (var property in document.RootElement.GetProperty("Properties").EnumerateObject())
                    t.Append(property.Name).Append(" = ").Append(property.Value.GetString()).Append('\n');
                foreach (var kind in (string[])["ProjectReference", "ReferencePathWithRefAssemblies"])
                {
                    var items = document.RootElement.GetProperty("Items").GetProperty(kind).EnumerateArray().Select(i => i.GetProperty("Identity").GetString() ?? "").ToList();
                    t.Append(kind).Append(": ").Append(items.Count).Append(" items; outside the SDK and NuGet:\n");
                    foreach (var item in items.Where(i => Path.GetFileName(i).StartsWith("Shop.", StringComparison.Ordinal) || i.EndsWith(".csproj", StringComparison.Ordinal)
                                 || Path.GetFileName(i).StartsWith("Proofmark", StringComparison.Ordinal)))
                        t.Append("  ").Append(item).Append('\n');
                }
            }
            catch (System.Text.Json.JsonException)
            {
                t.Append(json).Append('\n');
            }

            t.Append(stderr);
        });

        Part("Proofmark metadata in the built assemblies", t =>
        {
            var output = Path.Combine(Project(project), "bin", "Debug", "net11.0");
            var contract = Path.Combine(Project("Contract"), "obj");
            List<string> files =
            [
                .. Directory.Exists(output) ? Directory.GetFiles(output, "Shop.*.dll") : [],
                .. Directory.Exists(contract) ? Directory.GetFiles(contract, "Shop.Contract.dll", SearchOption.AllDirectories) : [],
            ];
            foreach (var file in files.Order(StringComparer.Ordinal)) Describe(t, file);
        });

        Part("results of the same call, kept", t =>
        {
            var results = NewDirectory();
            try
            {
                var again = Built([], "--results", results.FullName, "--", "--project", Project(project));
                t.Append("exit code ").Append(again.ExitCode).Append('\n');
                foreach (var file in results.GetFiles().OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    t.Append(file.Name).Append(" (").Append(file.Length).Append(" bytes)\n");
                    if (file.Name.EndsWith(".ids.json", StringComparison.Ordinal)) t.Append("  ").Append(File.ReadAllText(file.FullName).Trim()).Append('\n');
                }
            }
            finally
            {
                Delete(results);
            }
        });

        return text.ToString();
    }

    /// <summary>어셈블리 하나의 Proofmark AssemblyMetadata(키와 값)와, "Shop."을 담은 사용자 문자열(생성된 코드가 엔진에 넘기는 라이브러리 목록 등).</summary>
    static void Describe(StringBuilder text, string file)
    {
        text.Append(file).Append('\n');
        using var stream = File.OpenRead(file);
        using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
        var reader = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
        foreach (var handle in reader.GetAssemblyDefinition().GetCustomAttributes())
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != System.Reflection.Metadata.HandleKind.MemberReference) continue;
            var parent = reader.GetMemberReference((System.Reflection.Metadata.MemberReferenceHandle)attribute.Constructor).Parent;
            if (parent.Kind != System.Reflection.Metadata.HandleKind.TypeReference
                || reader.GetString(reader.GetTypeReference((System.Reflection.Metadata.TypeReferenceHandle)parent).Name) != "AssemblyMetadataAttribute") continue;
            var blob = reader.GetBlobReader(attribute.Value);
            if (blob.ReadUInt16() != 1) continue;
            var key = blob.ReadSerializedString();
            var value = blob.ReadSerializedString();
            if (key?.StartsWith("Proofmark", StringComparison.Ordinal) != true) continue;
            text.Append("  metadata ").Append(Shown(key)).Append(" = ").Append(Shown(value)).Append('\n');
        }

        var strings = System.Reflection.Metadata.Ecma335.MetadataTokens.UserStringHandle(1);
        while (System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetHeapSize(reader, System.Reflection.Metadata.Ecma335.HeapIndex.UserString) > 1 && !strings.IsNil)
        {
            var value = reader.GetUserString(strings);
            if (value.Contains("Shop.", StringComparison.Ordinal)) text.Append("  string ").Append(Shown(value)).Append('\n');
            strings = System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetNextHandle(reader, strings);
        }

        static string Shown(string? value) => value is null ? "(null)" : value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal).Replace("\0", "\\0", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal);
    }

    static void AssertLibraryIsNotRun(string own, CliRun run)
    {
        CollectionAssert.AreEqual(((string[])[own, Contract]).Order(StringComparer.Ordinal).ToList(), run.Ids, run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(own), run.Stdout + run.Stderr);
        Assert.AreEqual(NotRun, run.Verdict(Contract), run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    }

    /// <summary>막지 말아야 할 이웃: 한 테스트 프로젝트(Web)가 돌려 통과한 라이브러리를, 참조만 하는 다른 테스트 프로젝트(Far)가 붙잡지 않는다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Library_that_passed_in_one_test_project_is_proven_although_another_only_references_it()
    {
        var run = Built([], "--", "--solution", Path.Combine(root.FullName, "shared", "Shared.slnx"));

        CollectionAssert.AreEqual((string[])[Contract, Far, Web], run.Ids, run.Stdout + run.Stderr);
        foreach (var id in run.Ids) Assert.AreEqual(Proven, run.Verdict(id), run.Stdout + run.Stderr);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// CI를 테스트 프로젝트마다 나눠 돌린다(머신마다 <c>proofmark test -- --project &lt;그 프로젝트&gt;</c>, 결과 폴더도 따로). Shop.slnx의 세 프로젝트는 저마다
    /// 제 property를 모두 돌리고, Web은 참조한 계약 라이브러리의 property도 제 픽스처로 돌리므로 셋 다 0이다. 한계(Q490): 참조한 라이브러리의 property를
    /// 그 호출에서 아무도 돌리지 않으면 not-run이고 2다. 다른 머신이 그 라이브러리를 돌렸어도 그렇다(Bare). 같은 호출에 그것을 돌리는 프로젝트를 함께 두면
    /// 0이다(<see cref="Library_that_passed_in_one_test_project_is_proven_although_another_only_references_it"/>). 출시 노트의 "프로젝트 단위로만 나눌 수
    /// 있다"가 참인 범위다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Shards_split_by_project_end_with_0_unless_a_referenced_property_library_runs_elsewhere()
    {
        foreach (var (project, ids) in ((string, string[])[])[("Api", [Api]), ("Web", [Contract, Web]), ("Multi", MultiIds)])
        {
            var shard = Built([], "--", "--project", Project(project));

            var shown = $"{project}: {shard.Stdout}{shard.Stderr}";
            CollectionAssert.AreEqual(ids.Order(StringComparer.Ordinal).ToList(), shard.Ids, shown);
            foreach (var id in shard.Ids) Assert.AreEqual(Proven, shard.Verdict(id), shown);
            Assert.AreEqual(0, shard.ExitCode, shown);
        }

        var bare = Built([], "--", "--project", Project("Bare"));

        Assert.AreEqual(Proven, bare.Verdict(Bare), bare.Stdout + bare.Stderr);
        Assert.AreEqual(NotRun, bare.Verdict(Contract), "The Web shard ran the contract library, but not in this call.\n" + bare.Stdout + bare.Stderr);
        Assert.AreEqual(2, bare.ExitCode, bare.Stderr);
    }

    /// <summary>
    /// 한 프로젝트를 필터로 나눠 돌린다(머신마다 다른 클래스). 어느 조각도 0이 아니다. 그 호출이 불러온 어셈블리의 property 가운데 돌지 않은 것은 not-run이고,
    /// 조각을 합치지 않는다(Q441).
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    [DataRow("SteadyProperties", Steady, Shaky)]
    [DataRow("ShakyProperties", Shaky, Steady)]
    public void Shard_of_one_project_split_by_filter_ends_with_2(string type, string ran, string skipped)
    {
        var shard = Built([], "--", "--project", Project("Retry"), "--filter", "FullyQualifiedName~" + type);

        var shown = shard.Stdout + shard.Stderr;
        Assert.AreEqual(Proven, shard.Verdict(ran), shown);
        Assert.AreEqual(NotRun, shard.Verdict(skipped), shown);
        Assert.AreEqual(2, shard.ExitCode, shown);
    }

    /// <summary>
    /// 두 프레임워크로 빌드한 라이브러리. Web이 net11.0 빌드를 돌려 통과했고, Desk는 net11.0-windows 빌드를 참조만 한다. 그 빌드의 property는 아무도 돌리지
    /// 않았으므로 not-run이고 2다. 프레임워크가 다르면 그 안의 코드(#if)도, 부르는 API의 동작도 다를 수 있다. 테스트 프로젝트의 두 빌드 가운데 하나만 돈 것도
    /// not-run이다(Q491). 여기서만 증명됨이라 하면 돌지 않은 빌드를 아무도 모른다. Library_that_passed_in_one_test_project는 같은 빌드를 함께 쓰는 경우다.
    /// </summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Library_build_that_nobody_ran_is_not_run_although_its_other_framework_passed()
    {
        var run = Built([], "--", "--solution", Path.Combine(root.FullName, "desk", "Desk.slnx"));

        CollectionAssert.AreEqual((string[])[Contract, Desk, Web], run.Ids, run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(Web), run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(Desk), run.Stdout + run.Stderr);
        Assert.AreEqual(NotRun, run.Verdict(Contract), run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 이름과 소스가 같은 두 계약 라이브러리가 서로 다른 제품을 참조한다(v1과 v2가 나란히 있고, 계약 테스트의 소스를 링크로 함께 쓴다). v1의 테스트가 제
    /// 라이브러리를 돌려 통과했고, v2의 테스트는 참조만 한다. v2의 세금은 틀렸다. 아무도 v2의 빌드를 돌리지 않았으므로 not-run이고 2다.
    /// 두 빌드는 property가 닿는 테스트 코드가 같으므로, 그것만으로는 가를 수 없다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Library_of_the_same_name_and_source_for_another_product_is_not_run()
    {
        CreateRates();

        var run = Test([], "--", "--solution", Path.Combine(root.FullName, "rates", "Rates.slnx"));

        CollectionAssert.AreEqual((string[])[Tax, "Shop.v1.Total", "Shop.v2.Total"], run.Ids, run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict("Shop.v1.Total"), run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict("Shop.v2.Total"), run.Stdout + run.Stderr);
        Assert.AreEqual(NotRun, run.Verdict(Tax), "Nobody ran the contract against v2.\n" + run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// rates/v1과 rates/v2: 저마다 제품(Pricing), 그것을 참조하는 계약 라이브러리(Contract, 소스는 rates/Shared), 테스트(Tests)가 있다. 테스트의 property는
    /// 제 판의 세율을 단언하므로 그 판의 제품 stub을 거부한다. 테스트는 부르는 제품을 바로 참조한다: 건너서 참조하면 링크 아래에서는(macOS의 임시 폴더) .NET SDK가 그 참조를 잃어 빌드되지 않는다.
    /// </summary>
    static void CreateRates()
    {
        var repo = RepositoryRoot();
        var engine = $"""
            <ProjectReference Include="{Path.Combine(repo, "src", "engine", "src", "Proofmark.csproj")}" />
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "gen", "Proofmark.Generators.csproj")}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
            """;
        Write(root.FullName, "rates/Rates.slnx", """
            <Solution>
              <Project Path="v1/Tests/Rates.v1.Tests.csproj" />
              <Project Path="v2/Tests/Rates.v2.Tests.csproj" />
            </Solution>
            """);
        Write(root.FullName, "rates/Shared/TaxContract.cs", $$"""
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Shop.Rates;

            [TestClass]
            public class TaxContract
            {
                [TestMethod, Proposition(Id = "{{Tax}}")]
                public void Adds_ten_percent() => Prop.Check(d =>
                {
                    var net = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(net * 1.1m, Price.WithTax(net));
                });
            }
            """);
        foreach (var (version, rate) in ((string, string)[])[("v1", "1.1m"), ("v2", "1.2m")])
        {
            Write(root.FullName, $"rates/{version}/Pricing/Shop.Pricing.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                  </PropertyGroup>
                </Project>
                """);
            Write(root.FullName, $"rates/{version}/Pricing/Price.cs", $$"""
                namespace Shop;

                public static class Price
                {
                    public static decimal WithTax(decimal net) => net * {{rate}};
                }
                """);
            Write(root.FullName, $"rates/{version}/Contract/Shop.Rates.csproj", $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                  </PropertyGroup>
                  <ItemGroup>
                    {engine}
                    {AppPackages.Reference("MSTest.TestFramework")}
                    <ProjectReference Include="../Pricing/Shop.Pricing.csproj" />
                    <Compile Include="../../Shared/TaxContract.cs" />
                  </ItemGroup>
                </Project>
                """);
            Write(root.FullName, $"rates/{version}/Tests/Rates.{version}.Tests.csproj", $"""
                <Project Sdk="{AppPackages.MSTestSdk}">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                  </PropertyGroup>
                  <ItemGroup>
                    {engine}
                    <ProjectReference Include="../Contract/Shop.Rates.csproj" />
                    <ProjectReference Include="../Pricing/Shop.Pricing.csproj" />
                  </ItemGroup>
                </Project>
                """);
            Write(root.FullName, $"rates/{version}/Tests/Properties.cs", $$"""
                using Proofmark;

                namespace Shop.{{version}};

                [TestClass]
                public sealed class TotalTests
                {
                    [TestMethod, Proposition(Id = "Shop.{{version}}.Total")]
                    public void Total() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        Assert.AreEqual(a * {{rate}}, Price.WithTax(a));
                    });
                }
                {{(version == "v1" ? "\n[TestClass]\npublic sealed class TaxTests : Shop.Rates.TaxContract;" : "")}}
                """);
        }
    }

    /// <summary>
    /// Q508: 빌드한 어셈블리마다 property 목록을 담은 AssemblyMetadata의 키가 겹치지 않는다. 제 목록은 키 "Proofmark.Propositions"이고 첫 줄이 제
    /// 어셈블리 이름이다. 옮겨 실은 라이브러리의 목록은 저마다 다른 키다(예: "Proofmark.Propositions/&lt;어셈블리 이름&gt;"). 키를 하나씩만 읽는 도구
    /// (키로 사전을 만드는 코드 등)가 깨지지 않게 하려는 것이고, 출시한 뒤에는 바꾸기 어렵다.
    /// 초안 밖 가정: 옮겨 실은 목록의 키도 "Proofmark.Propositions"로 시작한다. 정확한 글자는 구현이 정한다.
    /// </summary>
    [TestMethod]
    public void Keys_of_the_property_lists_in_an_assembly_do_not_repeat()
    {
        const string Key = "Proofmark.Propositions";
        var checkedAssemblies = 0;
        var copies = 0;
        foreach (var path in Directory.GetFiles(Path.Combine(root.FullName, "tests"), "*.dll", SearchOption.AllDirectories)
                     .Where(p => p.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            var (assembly, lists) = PropertyLists(path, Key);
            if (lists.Count == 0) continue;
            checkedAssemblies++;
            var shown = $"{path}\n" + string.Join("\n", lists.Select(l => $"{l.Key}: {l.Value.Split('\n')[0]}"));
            var repeated = lists.GroupBy(l => l.Key, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.IsEmpty(repeated, "A metadata key repeats.\n" + shown);
            foreach (var (key, block) in lists.Where(l => l.Key == Key))
                Assert.AreEqual(assembly, block.Split('\n')[0], "The list under the plain key is the assembly's own.\n" + shown);
            copies += lists.Count(l => l.Key != Key);
        }

        Assert.IsGreaterThan(0, checkedAssemblies, "Precondition: the solution has assemblies with property lists.");
        Assert.IsGreaterThan(0, copies, "Precondition: some assembly carries the list of a library it references (tests/Web carries tests/Contract's).");
    }

    /// <summary>어셈블리를 불러오지 않고 메타데이터만 읽어, 키가 <paramref name="prefix"/>로 시작하는 AssemblyMetadata(키, 값)를 차례대로 돌려준다.</summary>
    static (string Assembly, List<(string Key, string Value)> Lists) PropertyLists(string path, string prefix)
    {
        using var stream = File.OpenRead(path);
        using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
        if (!pe.HasMetadata) return ("", []);
        var reader = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
        if (!reader.IsAssembly) return ("", []);
        List<(string, string)> lists = [];
        foreach (var handle in reader.GetAssemblyDefinition().GetCustomAttributes())
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != System.Reflection.Metadata.HandleKind.MemberReference) continue;
            var constructor = reader.GetMemberReference((System.Reflection.Metadata.MemberReferenceHandle)attribute.Constructor);
            if (constructor.Parent.Kind != System.Reflection.Metadata.HandleKind.TypeReference) continue;
            var type = reader.GetTypeReference((System.Reflection.Metadata.TypeReferenceHandle)constructor.Parent);
            if (reader.GetString(type.Name) != "AssemblyMetadataAttribute") continue;
            var value = reader.GetBlobReader(attribute.Value);
            if (value.ReadUInt16() != 1) continue;
            var key = value.ReadSerializedString();
            var text = value.ReadSerializedString();
            if (key is not null && text is not null && key.StartsWith(prefix, StringComparison.Ordinal)) lists.Add((key, text));
        }

        return (reader.GetString(reader.GetAssemblyDefinition().Name), lists);
    }

    /// <summary>막지 말아야 할 이웃: property가 없는 라이브러리(엔진을 쓰고 생성기도 돈다)를 참조해도 리포트는 그대로다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Referenced_library_without_properties_changes_nothing()
    {
        var run = Built([], "--", "--project", Project("Lone"));

        CollectionAssert.AreEqual((string[])[Lone], run.Ids, run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(Lone), run.Stdout + run.Stderr);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 결과 폴더를 만들 수 없다(그 자리에 파일이 있다). property가 돌든 보통 테스트만 돌든 0으로 끝나지 않고, 처음에 세션을 알리는 줄 말고도 그 폴더를
    /// 이르는 줄이 있다. 어떻게 알리는지는 정하지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow("WebProperties", DisplayName = "a property runs")]
    [DataRow("WebProperties.Plain", DisplayName = "only a plain test runs")]
    public void Results_folder_that_cannot_be_written_never_ends_with_0(string filter)
    {
        var folder = Path.Combine(root.FullName, "results-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(folder, "not a folder");

        var run = Built([], "--results", folder, "--", "--project", Project("Web"), "--filter", "FullyQualifiedName~" + filter);

        Assert.AreNotEqual(0, run.ExitCode, run.Stdout + run.Stderr);
        Assert.IsTrue(run.Stderr.Split('\n').Any(line => line.Contains(folder, StringComparison.Ordinal) && !line.StartsWith("proofmark: session ", StringComparison.Ordinal)), run.Stderr);
        Assert.AreEqual("not a folder", File.ReadAllText(folder));
    }

    /// <summary>
    /// 두고 쓰는 결과 폴더에서 Web(과 Web이 참조하는 라이브러리)의 파일만 쓸 수 없다(그 이름의 폴더가 있다). Lone은 통과한다. Web의 테스트는 필터가 모두
    /// 걸러 property가 시작하지 않으므로, 어셈블리를 불러올 때 목록을 쓰지 못한 것을 삼키면 Web이 리포트에서 조용히 빠져 0이 된다. 파일 이름이 달라
    /// 부딪히지 않으면 Web은 not-run이다. 어느 쪽이든 0이 아니다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Assembly_that_cannot_write_its_list_when_loaded_never_ends_with_0()
    {
        var results = Directory.CreateDirectory(Path.Combine(root.FullName, "kept-" + Guid.NewGuid().ToString("N")));
        string[] pair = ["--results", results.FullName, "--", "--solution", Path.Combine(root.FullName, "pair", "Pair.slnx")];
        var whole = Built([], pair);
        Assert.AreEqual(0, whole.ExitCode, "Precondition: both projects are proven.\n" + whole.Stdout + whole.Stderr);
        var blocked = results.GetFiles("*", SearchOption.AllDirectories).Where(f => File.ReadAllText(f.FullName) is var text
            && (text.Contains("\"Shop.Tests\"", StringComparison.Ordinal) || text.Contains("\"Shop.Contract\"", StringComparison.Ordinal))).ToList();
        Assert.IsNotEmpty(blocked, "Precondition: the lists of Web and its library are in the folder.");
        foreach (var file in blocked)
        {
            file.Delete();
            Directory.CreateDirectory(file.FullName);
        }

        var run = Built([], [.. pair, "--filter", "FullyQualifiedName~LoneProperties"]);

        Assert.AreNotEqual(0, run.ExitCode, run.Stdout + run.Stderr);
        Assert.Contains(results.FullName, run.Stderr);
    }

    /// <summary>대상 프레임워크 둘을 함께 돌린다. 공용 property와 한쪽에만 있는 property가 모두 리포트에 있고 증명됨이다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Project_with_two_target_frameworks_is_proven()
    {
        var run = Built([], "--", "--project", Project("Multi"));

        CollectionAssert.AreEqual(MultiIds, run.Ids, run.Stdout + run.Stderr);
        foreach (var id in run.Ids) Assert.AreEqual(Proven, run.Verdict(id), run.Stdout + run.Stderr);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// --retry-failed-tests는 새 프로세스를 띄운다. 첫 프로세스에서 실패하고 둘째에서 통과한 property는 실패다. dotnet test 자신은 0으로 끝난다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Property_that_passes_on_a_retry_is_failed()
    {
        var marker = Path.Combine(root.FullName, "property-failed-once");
        var run = Built(new() { [FailOnceVariable] = marker }, "--", "--project", Project("Web"), "--retry-failed-tests", "2");

        Assert.IsTrue(File.Exists(marker), "Precondition: the property failed in the first process.\n" + run.Stderr);
        Assert.DoesNotContain("dotnet test exited with", run.Stderr, "Precondition: the retry passed.");
        Assert.AreEqual("failed", run.Verdict(Web), run.Stdout + run.Stderr);
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 재시도는 실패한 테스트만 다시 돌린다. 첫 프로세스에서 통과한 Steady는 다시 돌지 않지만, 돌았고 통과했으므로 증명됨이다. "돌지 않음"은 사실이
    /// 아니다. 클래스의 준비(데이터베이스 연결 등)만 한 번 실패했으면 property는 하나도 실패하지 않았고 재시도도 통과했으므로 0이다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(SetupFailsOnceVariable, Proven, 0, DisplayName = "the setup of another class fails once")]
    [DataRow(FailOnceVariable, "failed", 1, DisplayName = "another property fails once")]
    public void Property_that_passed_stays_proven_when_a_retry_runs_only_the_others(string variable, string shaky, int exitCode)
    {
        var marker = Path.Combine(root.FullName, "once-" + variable);
        var run = Built(new() { [variable] = marker }, "--", "--project", Project("Retry"), "--retry-failed-tests", "2");

        Assert.IsTrue(File.Exists(marker), "Precondition: something failed in the first process.\n" + run.Stderr);
        Assert.DoesNotContain("dotnet test exited with", run.Stderr, "Precondition: the retry passed.");
        Assert.AreEqual(shaky, run.Verdict(Shaky), run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(Steady), run.Stdout + run.Stderr);
        Assert.AreEqual(exitCode, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 막지 말아야 할 이웃: property가 아닌 테스트가 한 번 실패해 다시 돌았다. 다시 도는 프로세스는 어셈블리를 불러오지만 property를 돌지 않는다. 첫
    /// 프로세스에서 통과한 property는 증명됨이고 0이다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Retry_of_a_plain_test_keeps_the_properties_proven()
    {
        var marker = Path.Combine(root.FullName, "plain-failed-once");
        var run = Built(new() { [PlainFailsOnceVariable] = marker }, "--", "--project", Project("Web"), "--retry-failed-tests", "2");

        Assert.IsTrue(File.Exists(marker), "Precondition: the plain test failed in the first process.\n" + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(Web), run.Stdout + run.Stderr);
        Assert.AreEqual(Proven, run.Verdict(Contract), run.Stdout + run.Stderr);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 계약 테스트를 두 픽스처가 이어받아 같은 property가 두 번 돈다. 첫 픽스처는 통과하고, 둘째가 도는 중에 프로세스가 끝난다(Environment.Exit(0)).
    /// 첫 통과가 그 property를 증명하지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Process_that_exits_during_the_second_fixture_does_not_prove_the_property()
    {
        var run = Built(new() { [CrashVariable] = "1" }, "--", "--project", Project("Web"));

        Assert.AreEqual(NotRun, run.Verdict(Contract), run.Stdout + run.Stderr);
        Assert.AreNotEqual(0, run.ExitCode, run.Stderr);
    }

    static void Create(string root)
    {
        var repo = RepositoryRoot();
        File.Copy(Path.Combine(repo, "global.json"), Path.Combine(root, "global.json"));
        Write(root, "Shop.slnx", """
            <Solution>
              <Project Path="tests/Api/Api.csproj" />
              <Project Path="tests/Web/Web.csproj" />
              <Project Path="tests/Multi/Multi.csproj" />
              <Project Path="tests/Contract/Contract.csproj" />
            </Solution>
            """);
        foreach (var (solution, other) in ((string, string)[])[("shared/Shared.slnx", "Far"), ("pair/Pair.slnx", "Lone"), ("desk/Desk.slnx", "Desk")])
        {
            Write(root, solution, $"""
                <Solution>
                  <Project Path="../tests/Web/Web.csproj" />
                  <Project Path="../tests/{other}/{other}.csproj" />
                </Solution>
                """);
        }

        Write(root, "Directory.Build.props", """
            <Project>
              <PropertyGroup>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
                <EnableMicrosoftTestingExtensionsRetry>true</EnableMicrosoftTestingExtensionsRetry>
                <EnableMicrosoftTestingExtensionsCodeCoverage>false</EnableMicrosoftTestingExtensionsCodeCoverage>
              </PropertyGroup>
            </Project>
            """);

        var engine = $"""
            <ProjectReference Include="{Path.Combine(repo, "src", "engine", "src", "Proofmark.csproj")}" />
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "gen", "Proofmark.Generators.csproj")}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
            """;
        string TestProject(string frameworks, string assemblyName, string reference = "") => $"""
            <Project Sdk="{AppPackages.MSTestSdk}">
              <PropertyGroup>
                {frameworks}
                <AssemblyName>{assemblyName}</AssemblyName>
              </PropertyGroup>
              <ItemGroup>
                {engine}
                {reference}
                <ProjectReference Include="../Shop/Shop.csproj" />
              </ItemGroup>
            </Project>
            """;

        // 제품. 엔진이 이 IL로 stub을 만든다. 테스트 프로젝트 안에 컴파일하면 stub이 없어 증명되지 않는다(#143).
        Write(root, "tests/Shop/Shop.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <AssemblyName>Shop.Orders</AssemblyName>
              </PropertyGroup>
            </Project>
            """);
        Write(root, "tests/Shop/Order.cs", """
            namespace Shop;

            public static class Order
            {
                public static int Add(int a, int b) => a + b;

                public static int Keep(int a) => a;
            }
            """);
        Write(root, "tests/Api/Api.csproj", TestProject("<TargetFramework>net11.0</TargetFramework>", "Shop.Tests"));
        Write(root, "tests/Api/ApiProperties.cs", $$"""
            using Proofmark;

            namespace Shop.Api;

            [TestClass]
            public sealed class ApiProperties
            {
                [TestMethod, Proposition(Id = "{{Api}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Order.Add(a, 1));
                });
            }
            """);
        var both = OperatingSystem.IsWindows() ? "<TargetFrameworks>net11.0;net11.0-windows</TargetFrameworks>" : "<TargetFrameworks>net11.0</TargetFrameworks>";
        Write(root, "tests/Contract/Contract.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                {both}
                <AssemblyName>Shop.Contract</AssemblyName>
              </PropertyGroup>
              <ItemGroup>
                {engine}
                {AppPackages.Reference("MSTest.TestFramework")}
                <ProjectReference Include="../Shop/Shop.csproj" />
              </ItemGroup>
            </Project>
            """);
        Write(root, "tests/Contract/OrderContract.cs", $$"""
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Shop.Contract;

            [TestClass]
            public class OrderContract
            {
                static OrderContract? first;

                [TestMethod, Proposition(Id = "{{Contract}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    first ??= this;
                    if (first != this && Environment.GetEnvironmentVariable("{{CrashVariable}}") is not null) Environment.Exit(0);
                    Assert.AreEqual(a, Shop.Order.Keep(a));
                });
            }
            """);
        Write(root, "tests/Web/Web.csproj", TestProject("<TargetFramework>net11.0</TargetFramework>", "Shop.Tests",
            """<ProjectReference Include="../Contract/Contract.csproj" />"""));
        Write(root, "tests/Web/WebProperties.cs", $$"""
            using Proofmark;

            namespace Shop.Web;

            [TestClass]
            public sealed class WebProperties
            {
                static readonly bool Fails = FirstTime("{{FailOnceVariable}}");

                static bool FirstTime(string variable)
                {
                    if (Order.Add(1, 1) != 2) return false;
                    if (Environment.GetEnvironmentVariable(variable) is not { } marker || File.Exists(marker)) return false;
                    File.WriteAllText(marker, "");
                    return true;
                }

                [TestMethod, Proposition(Id = "{{Web}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Fails ? -1 : Order.Add(a, 1));
                });

                [TestMethod]
                public void Plain() => Assert.IsFalse(FirstTime("{{PlainFailsOnceVariable}}"));
            }

            [TestClass]
            public sealed class RetailOrders : Shop.Contract.OrderContract;

            [TestClass]
            public sealed class WholesaleOrders : Shop.Contract.OrderContract;
            """);
        Write(root, "tests/Plain/Plain.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <AssemblyName>Shop.Plain</AssemblyName>
              </PropertyGroup>
              <ItemGroup>
                {engine}
              </ItemGroup>
            </Project>
            """);
        Write(root, "tests/Plain/Amounts.cs", """
            using Proofmark;

            namespace Shop.Plain;

            public static class Amounts
            {
                public static Gen<int> Small => Gen.Int(1, 100);
            }
            """);
        // property가 없는 중간 라이브러리. Contract를 참조하고, 그 자산을 소비자에게 넘기는 방식만 다르다.
        Middle("Middle");
        Middle("MiddlePrivate", " PrivateAssets=\"all\"");
        Middle("MiddleRuntime", " PrivateAssets=\"compile\"");
        void Middle(string name, string assets = "")
        {
            Write(root, $"tests/{name}/{name}.csproj", $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                    <AssemblyName>Shop.{name}</AssemblyName>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="../Contract/Contract.csproj"{assets} />
                  </ItemGroup>
                </Project>
                """);
            Write(root, $"tests/{name}/Contracts.cs", $$"""
                namespace Shop.{{name}};

                public static class Contracts
                {
                    public static Type Order => typeof(Shop.Contract.OrderContract);
                }
                """);
        }

        // 플러그인: 테스트 프로젝트가 참조하지 않는 property 라이브러리. Loader가 빌드 출력의 경로로 불러와 First만 부른다.
        Write(root, "tests/Plugin/Plugin.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <AssemblyName>Shop.Plugin</AssemblyName>
              </PropertyGroup>
              <ItemGroup>
                {engine}
                {AppPackages.Reference("MSTest.TestFramework")}
                <ProjectReference Include="../Shop/Shop.csproj" />
              </ItemGroup>
            </Project>
            """);
        Write(root, "tests/Plugin/Rules.cs", $$"""
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Shop.Plugin;

            [TestClass]
            public class Rules
            {
                [TestMethod, Proposition(Id = "{{PluginFirst}}")]
                public void First() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a, Shop.Order.Keep(a));
                });

                [TestMethod, Proposition(Id = "{{PluginSecond}}")]
                public void Second() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a, Shop.Order.Keep(a));
                });
            }
            """);
        Write(root, "tests/Packed/Packed.csproj", TestProject("<TargetFramework>net11.0</TargetFramework>", "Shop.Packed.Tests"));
        Write(root, "tests/Packed/PackedProperties.cs", $$"""
            using Proofmark;

            namespace Shop.Packed;

            [TestClass]
            public sealed class PackedProperties
            {
                [TestMethod, Proposition(Id = "{{Packed}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Order.Add(a, 1));
                });
            }
            """);
        Write(root, "tests/Loader/Loader.csproj", TestProject("<TargetFramework>net11.0</TargetFramework>", "Shop.Loader.Tests"));
        Write(root, "tests/Loader/LoaderProperties.cs", $$"""
            using System.Reflection;
            using System.Runtime.ExceptionServices;
            using Proofmark;

            namespace Shop.Loader;

            [TestClass]
            public sealed class LoaderProperties
            {
                [TestMethod, Proposition(Id = "{{Loader}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Order.Add(a, 1));
                });

                [TestMethod]
                public void FirstRuleOfThePlugin()
                {
                    var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Plugin", "bin", "Debug", "net11.0", "Shop.Plugin.dll"));
                    var rules = Assembly.LoadFrom(path).GetType("Shop.Plugin.Rules", throwOnError: true)!;
                    try
                    {
                        rules.GetMethod("First")!.Invoke(Activator.CreateInstance(rules), null);
                    }
                    catch (TargetInvocationException error) when (error.InnerException is not null)
                    {
                        ExceptionDispatchInfo.Throw(error.InnerException);
                    }
                }
            }
            """);
        Write(root, "tests/Retry/Retry.csproj", TestProject("<TargetFramework>net11.0</TargetFramework>", "Shop.Retry.Tests"));
        Write(root, "tests/Retry/RetryProperties.cs", $$"""
            using Proofmark;

            namespace Shop.Retry;

            [TestClass]
            public sealed class SteadyProperties
            {
                [TestMethod, Proposition(Id = "{{Steady}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Order.Add(a, 1));
                });
            }

            [TestClass]
            public sealed class ShakyProperties
            {
                static readonly bool Fails = FirstTime("{{FailOnceVariable}}");

                /// 사용자의 테스트에서만 실패한다. stub 실행에는 이 명령이 만든 표시 파일이 없어 다시 처음으로 보인다.
                static bool FirstTime(string variable)
                {
                    if (AppContext.BaseDirectory.Contains("proofmark-stub", StringComparison.Ordinal)) return false;
                    if (Environment.GetEnvironmentVariable(variable) is not { } marker || File.Exists(marker)) return false;
                    File.WriteAllText(marker, "");
                    return true;
                }

                [ClassInitialize]
                public static void Open(TestContext context)
                {
                    if (FirstTime("{{SetupFailsOnceVariable}}")) throw new InvalidOperationException("The database is not ready.");
                }

                [TestMethod, Proposition(Id = "{{Shaky}}")]
                public void Total() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 2, Fails ? -1 : Order.Add(a, 2));
                });
            }
            """);
        OneProperty("Lone", Lone, "../Plain/Plain.csproj", "Shop.Plain.Amounts.Small");
        OneProperty("Far", Far, "../Middle/Middle.csproj", "Shop.Middle.Contracts.Order");
        OneProperty("Bare", Bare, "../Contract/Contract.csproj", "null");
        OneProperty("Desk", Desk, "../Contract/Contract.csproj", "null", "net11.0-windows");
        OneProperty("FarNoTransitive", FarNoTransitive, "../Middle/Middle.csproj", "Shop.Middle.Contracts.Order",
            settings: "<DisableTransitiveProjectReferences>true</DisableTransitiveProjectReferences>");
        OneProperty("FarPrivate", FarPrivate, "../MiddlePrivate/MiddlePrivate.csproj", "Shop.MiddlePrivate.Contracts.Order");
        OneProperty("FarRuntime", FarRuntime, "../MiddleRuntime/MiddleRuntime.csproj", "Shop.MiddleRuntime.Contracts.Order");

        // 참조한 라이브러리의 것은 아무도 부르지 않는 멤버에서만 쓴다. 그래서 그 라이브러리의 코드는 돌지 않는다.
        void OneProperty(string project, string id, string reference, string used, string framework = "net11.0", string settings = "")
        {
            Write(root, $"tests/{project}/{project}.csproj", TestProject($"<TargetFramework>{framework}</TargetFramework>{settings}", $"Shop.{project}.Tests", $"""<ProjectReference Include="{reference}" />"""));
            Write(root, $"tests/{project}/{project}Properties.cs", $$"""
                using Proofmark;

                namespace Shop.{{project}};

                [TestClass]
                public sealed class {{project}}Properties
                {
                    public static object? NeverCalled => {{used}};

                    [TestMethod, Proposition(Id = "{{id}}")]
                    public void Total() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        Assert.AreEqual(a + 1, Order.Add(a, 1));
                    });
                }
                """);
        }

        Write(root, "tests/Multi/Multi.csproj", TestProject(both, "Shop.Multi.Tests"));
        Write(root, "tests/Multi/MultiProperties.cs", $$"""
            using Proofmark;

            namespace Shop.Multi;

            [TestClass]
            public sealed class MultiProperties
            {
                [TestMethod, Proposition(Id = "{{Both}}")]
                public void Shared() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Order.Add(a, 1));
                });

            #if WINDOWS
                [TestMethod, Proposition(Id = "{{OnlyWindows}}")]
            #else
                [TestMethod, Proposition(Id = "{{OnlyNet}}")]
            #endif
                public void Alone() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 2, Order.Add(a, 2));
                });
            }
            """);
    }

    static void Write(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n") + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Proofmark.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Proofmark.slnx was not found above " + AppContext.BaseDirectory);
    }
}
