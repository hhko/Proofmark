using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226를 사용자가 보는 길 그대로 본다: 임시 폴더에 실제 저장소(제품 프로젝트, MSTest 테스트 프로젝트)를 만들고 진짜 <c>proofmark test</c>로 돌린다.
/// 사용자는 stub을 쓰지 않고, red를 기록하지 않고, 구현을 한 번 돌린다. 판정은 그 한 번에 엔진이 만든 stub으로 내린다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>제품은 테스트 프로젝트가 (건너서라도) 참조한 프로젝트의 어셈블리다. property가 있는 어셈블리, 테스트 프레임워크(MSTest 등)나 Proofmark를 참조한
/// 라이브러리(공용 단언 도우미, 생성기 모음), Proofmark 자신, 패키지는 제품이 아니다. 테스트 프로젝트 안의 코드도 바꾸지 않으므로, 구현을 테스트 프로젝트에
/// 두면 증명되지 않는다(#143).</item>
/// <item>stub 실행은 구현 실행과 같은 빌드, 같은 배포 파일(출력 폴더에 복사한 데이터 파일)로 돈다. 사용자의 빌드 출력은 바꾸지 않고, 도중에 끊겨도 남기지 않는다.</item>
/// <item>stub 실행에서 실패한 테스트(property가 아닌 테스트 포함)는 이 실행의 실패가 아니다. 종료 코드는 구현 실행과 판정으로 정한다.</item>
/// <item>test --record와 --retrofit은 받지만 아무것도 쓰지 않는다(옛 명령 줄과 도구가 깨지지 않게). 테스트 프로젝트의 .proofmark/red/는 읽지 않는다.</item>
/// </list>
/// 저장소의 엔진과 생성기를 프로젝트로 참조하고, 저장소의 global.json을 옮겨 둔다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubCommandTests
{
    // ---- A. 판정의 규칙: 여러 어셈블리의 제품, 거부하지 못한 stub의 이름, 준비 코드의 실패, 배포 파일, 커밋한 기록 ----

    const string Sum = "Shop.Tests.Sum";
    const string Basket = "Shop.Tests.Basket";
    const string NonNegative = "Shop.Tests.NonNegative";
    const string Own = "Shop.Tests.OwnArithmetic";
    const string DeployedFile = "Shop.Tests.DeployedFile";
    const string UsesFile = "Shop.Tests.UsesFile";
    const string SetupThrows = "Shop.Tests.SetupThrows";
    const string Inside = "Shop.Tests.Inside";
    const string Cached = "Shop.Tests.Cached";
    const string FolderRight = "Shop.Tests.FolderRight";
    const string FolderWeak = "Shop.Tests.FolderWeak";

    /// <summary>
    /// stub 실행의 흔적을 남길 폴더(StubTrace). 도는 동안 <see cref="StubNotes"/>가 받는다: 몇 property는 제품의 답(0이면 default, -1이면 negative, 2면 바꾸지 않은 제품)으로 지금
    /// 도는 것을 알아보고 (자리, 답, 프로세스 ID, property)를 쪽지의 이름으로 남긴다. 테스트 앱의 모듈 초기화도 쪽지(start_프로세스)를 남긴다. 모듈 초기화는 그 앱의 어떤 사용자
    /// 코드(정적 생성자, AssemblyInitialize, 픽스처, property)보다 먼저 돌므로, 그때 앞의 프로세스가 모두 끝나 있었으면 두 프로세스의 사용자 코드는 겹치지 않았다(<see cref="ProcessOrder"/>).
    /// stub 호스트는 사용자의 테스트와 함께 떠도 밖에서 보이는 것(그 쪽지)에 닿기 전에 멈춰 차례를 기다리므로(Q547), 이 앱에서는 겹칠 수 없다.
    /// </summary>
    const string TraceVariable = "SHOP_STUB_TRACE";

    /// <summary>Shop 테스트 앱의 이름. 프로세스 이름(apphost)이 되므로, 다른 테스트의 앱과 섞이지 않게 이 테스트에만 쓴다.</summary>
    const string ShopApp = "ShopStubCheck";

    /// <summary>있으면 FolderRight와 FolderWeak가 그 폴더에 쓴다. 테스트 프로젝트가 허락한(ProofmarkStubFolders) 폴더의 경로다.</summary>
    const string FolderVariable = "SHOP_STUB_FOLDER";

    /// <summary>
    /// stub 없이, red 기록 없이 구현을 한 번 돌린다. 판정마다 엔진이 stub(default, negative)을 만들어 다시 돌리므로:
    /// <list type="bullet">
    /// <item>두 stub을 모두 단언으로 거부한 property는 처음 돌린 그 실행에서 증명됨이고 2개 가운데 2개를 거부했다(Sum, UsesFile).</item>
    /// <item>테스트 프로젝트가 직접 참조하지 않은 제품 어셈블리(Shop.Pricing)도 stub이 된다. Basket의 생성자는 Shop.Domain에 있고 Shop.Pricing을 부른다.</item>
    /// <item>0에서도 참인 property(NonNegative)는 default를 거부하지 못해 증명 아님이고, 리포트가 default를 이름으로 댄다. 사람이라면 -1 stub을 골랐을 경우다.</item>
    /// <item>제품에 닿지 않는 property(OwnArithmetic), 배포한 파일이 있는지만 단언하는 property(DeployedFile, #191), stub의 빈 문자열에 준비 코드가 던지는
    /// property(SetupThrows), 테스트 프로젝트 안의 구현을 부르는 property(Inside, #143)는 아무 stub도 거부하지 못한다. 리포트와 표준 오류는 까닭을 가른다:
    /// SetupThrows는 단언 전에 FormatException으로 끝났고(threw), OwnArithmetic과 Inside는 제품을 부르지 않았고(not-called, Q579), 나머지는 stub에서 통과했다(passed).</item>
    /// <item>stub마다 따로 판정한다: 앞 stub의 답을 정적 필드에 담아 두는 property(Cached)는 default만 거부하고 negative는 거부하지 못한다. 앞 stub의 값이 남아
    /// negative도 "거부"하면 틀린 증명됨이 나온다.</item>
    /// <item>서로 다른 stub의 property는 서로 다른 프로세스에서 돈다(Q536). stub의 프로세스는 틀린 코드를 바꾸지 않은 제품과도 견주므로(Q577), 견주기만 하는 프로세스는 따로 없다.
    /// 사본에서 도는 프로세스의 수는 stub 수(2)를 넘지 않는다: 흔적을 남기는 property가 여섯이어도 늘지 않는다. 서로 다른 프로세스의 사용자 코드(모듈 초기화부터)는 시간이 겹치지 않는다
    /// (<see cref="TraceVariable"/>). 수단(언제 띄우는지, 상태를 몇 번 다시 만드는지)은 보지 않는다.</item>
    /// <item>CLI가 끝나면 이 테스트 앱의 프로세스가 남지 않는다(미리 띄운 것 포함).</item>
    /// <item>배포한 파일을 읽어 쓰는 property(UsesFile)는 stub 실행에서도 그 파일을 본다. 못 보면 없는 파일의 예외라 거부가 아니고, 올바른 사용자가 막힌다.</item>
    /// <item>커밋한 옛 red 기록(NonNegative의 것)은 증명하지 않고, --record는 아무것도 쓰지 않는다. 판정은 --record가 있든 없든, 다시 돌려도 같다.</item>
    /// <item>사용자의 빌드 출력에 있는 제품 어셈블리는 바이트 그대로다.</item>
    /// <item>둘째 명령에서는 두 property가 허락한 폴더(ProofmarkStubFolders)에 쓴다(<see cref="FolderVariable"/>). 첫 명령에서는 아무것도 쓰지 않는다. 쓰는 곳이 허락한 폴더뿐이면
    /// 처음부터 사본으로 돈다: 프로세스 수의 한도가 쓰지 않을 때와 같고(구현 1, stub 2), 판정이 같다(쓴 것을 읽어 단언하는 FolderRight는 증명됨, 쓰기만 하고 답을 보지 않는
    /// FolderWeak는 증명 아님). 원본은 구현 실행이 끝난 때 그대로다: 두 property가 저마다 한 줄씩 덧붙이므로, 두 줄보다 많으면 stub 실행이 원본에 쓴 것이다. stub의 프로세스에서 FolderRight는 바꾸지
    /// 않은 제품으로도, FolderWeak는 틀린 코드로 쓴다.</item>
    /// </list>
    /// dotnet test가 두 번 돈다(둘째는 --no-build).
    /// 임시 폴더는 링크를 푼 경로로 쓴다(<see cref="CliPackageTests.RealPath"/>). 테스트 프로젝트가 건너서 참조한 제품을 부르는데, 링크 아래에서는(macOS의 임시 폴더) .NET SDK가 그 참조를 잃어 빌드되지 않는다.
    /// 링크를 지나는 경로에서도 증명되는지는 <see cref="EngineStubAppTests"/>가 본다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Engine_stubs_judge_one_run_of_the_implementation()
    {
        var root = new DirectoryInfo(CliPackageTests.RealPath(Directory.CreateTempSubdirectory("proofmark-engine-stubs-").FullName));
        try
        {
            var tests = Shop(root.FullName);
            var red = Path.Combine(tests, ".proofmark", "red");
            Directory.CreateDirectory(red);
            File.WriteAllText(Path.Combine(red, ResultFormat.Stem(NonNegative) + ResultFormat.RedSuffix),
                $$"""{"format": 1, "id": "{{NonNegative}}", "codeHash": "0123456789abcdef", "replay": "pm1-planted"}""" + "\n");
            var planted = Snapshot(Path.Combine(tests, ".proofmark"));

            var trace = Directory.CreateDirectory(Path.Combine(root.FullName, "stub-trace"));
            CliRun first = null!;
            var notes = Traced(trace.FullName, () => first = RunCli("test", "--record", "--", "--project", tests));

            CollectionAssert.AreEquivalent(new[] { Sum, Basket, NonNegative, Own, DeployedFile, UsesFile, SetupThrows, Inside, Cached, FolderRight, FolderWeak }, first.Ids, first.Stdout + first.Stderr);
            Assert.AreEqual(2, first.ExitCode, first.Stdout + first.Stderr);
            foreach (var id in (string[])[Sum, Basket, UsesFile, FolderRight])
            {
                Assert.AreEqual(Proven, first.Verdict(id), $"{id}\n{first.Stdout}\n{first.Stderr}");
                Assert.AreEqual((2, 2), RejectionTests.Counts(first, id), id);
            }

            Assert.AreEqual(NotProven, first.Verdict(NonNegative), first.Stdout);
            Assert.AreEqual((1, 2), RejectionTests.Counts(first, NonNegative));
            CollectionAssert.AreEqual(new[] { EngineStubs.Default }, RejectionTests.NotRejected(first, NonNegative).Select(n => n.Stub).ToArray(), first.Stdout);
            RejectionTests.AssertPassedThere(first, NonNegative, EngineStubs.Default);
            foreach (var id in (string[])[Own, DeployedFile, SetupThrows, Inside, FolderWeak])
            {
                Assert.AreEqual(NotProven, first.Verdict(id), $"{id}\n{first.Stdout}");
                Assert.AreEqual((0, 2), RejectionTests.Counts(first, id), id);
                CollectionAssert.AreEqual(new[] { EngineStubs.Default, EngineStubs.Negative }, RejectionTests.NotRejected(first, id).Select(n => n.Stub).ToArray(), id);
                foreach (var stub in (string[])[EngineStubs.Default, EngineStubs.Negative])
                {
                    if (id == SetupThrows) RejectionTests.AssertThrewThere(first, id, stub, typeof(FormatException).FullName!);
                    else if (id is Own or Inside) RejectionTests.AssertNotCalledThere(first, id, stub);
                    else RejectionTests.AssertPassedThere(first, id, stub);
                }
            }

            Assert.AreEqual(NotProven, first.Verdict(Cached), "A value kept from an earlier stub does not reject a later one.\n" + first.Stdout);
            Assert.AreEqual((1, 2), RejectionTests.Counts(first, Cached), first.Stdout);
            CollectionAssert.AreEqual(new[] { EngineStubs.Negative }, RejectionTests.NotRejected(first, Cached).Select(n => n.Stub).ToArray(), first.Stdout);
            RejectionTests.AssertPassedThere(first, Cached, EngineStubs.Negative);
            Assert.IsEmpty(StubNotes.Problems(notes, stubs: 2), "Notes:\n" + string.Join("\n", notes) + "\n" + first.Stderr);
            AssertNoProcessLeft(ShopApp, root.FullName, SessionOf(first.Stdout), "after proofmark test ended");

            Assert.IsFalse(first.Properties.Any(p => p.GetProperty("verdict").GetString() == "failed"), "A failure in a stub run is no failure of the run.\n" + first.Stdout);
            foreach (var entry in first.Properties) Assert.IsFalse(entry.TryGetProperty("red", out _), "The report has no red field:\n" + first.Stdout);
            CollectionAssert.AreEqual(planted, Snapshot(Path.Combine(tests, ".proofmark")), "test --record writes nothing now.");
            Assert.IsTrue(first.Stderr.Split('\n').Any(line => line.StartsWith("proofmark:", StringComparison.Ordinal) && line.Contains("--record", StringComparison.Ordinal)),
                "One line tells that --record writes nothing.\n" + first.Stderr);
            AssertOutputIsTheBuild(tests, "Debug", "Shop.Pricing", "Shop.Domain");

            var allowed = Path.Combine(root.FullName, "allowed");
            Assert.AreEqual("before\n", File.ReadAllText(Path.Combine(allowed, "ledger.txt")), "Precondition: the first command wrote nothing there.");
            CliRun again = null!;
            notes = Traced(trace.FullName, () => WithVariable(FolderVariable, allowed, () => again = TestBuilt(Directory.GetCurrentDirectory(), [], "--", "--project", tests)));

            Assert.AreEqual(allowed, ProductAssemblies.Metadata(Path.Combine(tests, "bin", "Debug", "net11.0", ShopApp + ".dll"), ResultFormat.StubFolders), "Precondition: the build allows the folder.");
            var told = "Notes:\n" + string.Join("\n", notes) + "\n" + again.Stdout + again.Stderr;
            Assert.AreEqual(2, again.ExitCode, again.Stderr);
            Assert.AreEqual(Judgements(first), Judgements(again), "The same build gives the same stubs and the same verdicts, with or without --record.");
            AssertOutputIsTheBuild(tests, "Debug", "Shop.Pricing", "Shop.Domain");
            AssertNoProcessLeft(ShopApp, root.FullName, SessionOf(again.Stdout), "after proofmark test --no-build ended");

            CollectionAssert.AreEqual(new[] { "ledger.txt", "made.txt" }, Directory.GetFileSystemEntries(allowed).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray(), told);
            Assert.AreEqual("before\n2\n2\n", File.ReadAllText(Path.Combine(allowed, "ledger.txt")), "Only the run on the implementation added its lines to the original.\n" + told);
            Assert.AreEqual("2", File.ReadAllText(Path.Combine(allowed, "made.txt")), "The original keeps what the run on the implementation wrote last.\n" + told);
            foreach (var (answer, property) in ((string, string)[])[("2", "FolderRight"), ("0", "FolderWeak"), ("-1", "FolderWeak")])
                Assert.IsTrue(notes.Exists(n => n.StartsWith($"copy_{answer}_", StringComparison.Ordinal) && n.EndsWith("_" + property, StringComparison.Ordinal)),
                    $"Precondition: a stub run whose product answered {answer} wrote to the folder.\n{told}");
            Assert.HasCount(1, notes.Where(n => n.StartsWith("build_", StringComparison.Ordinal)).Select(n => n.Split('_')[2]).Distinct().ToList(), "One process runs the implementation.\n" + told);
            Assert.IsEmpty(StubNotes.Problems(notes, stubs: 2), "An app that writes only to an allowed folder needs no more processes.\n" + told);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// Shop 앱을 돌리는 명령 하나와 도는 동안 받은 쪽지. 모듈 초기화의 start는 그 프로세스를 처음 볼 때만 적는다: 앞의 프로세스가 모두 끝나 있었으면 alone, 아니면 overlap이다.
    /// </summary>
    static List<string> Traced(string trace, Action command)
    {
        List<string> notes = [];
        using var order = new ProcessOrder();
        using var taking = new StubNotes(trace, (name, _) =>
        {
            if (name.Split('_') is not ["start", var id]) notes.Add(name);
            else if (order.StartsAlone(int.Parse(id, CultureInfo.InvariantCulture)) is { } alone) notes.Add((alone ? "alone_" : "overlap_") + id);
        });
        WithVariable(TraceVariable, trace, command);
        taking.Finish();
        return notes;
    }

    /// <summary>
    /// 이번 실행이 띄운 그 이름의 프로세스(테스트 앱의 apphost)가 남지 않았다. 실행 파일이 이 테스트의 저장소(<paramref name="root"/>)나 그 세션의 stub 작업 폴더
    /// (임시 폴더의 proofmark-stubs-세션) 아래에 있는 것만 센다. 다른 곳(다른 사본, 다른 세션)에서 도는 같은 이름의 앱은 세지 않는다. 경로를 읽을 수 없는 프로세스도 세지
    /// 않는다. 끝나는 중인 프로세스를 위해 10초까지 기다린다. 앱을 dotnet exec로 띄우면 이름이 dotnet이라 보이지 않는다(초안 밖 가정: MTP 앱은 apphost로 돈다).
    /// </summary>
    static void AssertNoProcessLeft(string app, string root, string session, string when)
    {
        string[] folders = [Path.GetFullPath(root), Path.GetFullPath(Path.Combine(Path.GetTempPath(), "proofmark-stubs-" + session))];
        var clock = Stopwatch.StartNew();
        while (true)
        {
            List<string> left = [];
            foreach (var process in System.Diagnostics.Process.GetProcessesByName(app))
            {
                using (process)
                {
                    string? path;
                    try
                    {
                        path = process.MainModule?.FileName;
                    }
                    catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                    {
                        path = null;
                    }

                    if (path is not null && folders.Any(folder => path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                        left.Add($"{process.Id} {path}");
                }
            }

            if (left.Count == 0) return;
            if (clock.Elapsed > TimeSpan.FromSeconds(10)) Assert.Fail($"Processes of {app} are left {when}:\n{string.Join("\n", left)}");
            Thread.Sleep(250);
        }
    }

    /// <summary>CLI 출력에서 세션: 리포트의 "session" 값이나 표준 오류의 "proofmark: session …;" 줄.</summary>
    static string SessionOf(string output)
    {
        var match = System.Text.RegularExpressions.Regex.Match(output, "\"session\": \"([0-9a-f]+)\"|proofmark: session ([0-9a-f]+);");
        Assert.IsTrue(match.Success, "The output names its session:\n" + output);
        return match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
    }

    /// <summary>항목마다 판정, stubs, notRejected를 한 줄로. 세션 말고는 바뀌지 않아야 하는 것이다. <paramref name="except"/>는 뺀다.</summary>
    internal static string Judgements(CliRun run, params string[] except) => string.Join("\n", run.Properties.Where(p => !except.Contains(p.GetProperty("id").GetString())).Select(p =>
        p.GetProperty("id").GetString() + " " + p.GetProperty("verdict").GetString() + " "
        + (p.TryGetProperty("stubs", out var stubs) ? stubs.GetRawText() : "-") + " "
        + (p.TryGetProperty("notRejected", out var names) ? names.GetRawText() : "-")));

    /// <summary>
    /// 저장소 A: src/Shop.Pricing, 그것을 참조하는 src/Shop.Domain, Shop.Domain만 참조하는 tests/Shop.Tests(배포 파일 prices.txt, 테스트 프로젝트 안의 구현
    /// Inside.cs). 테스트 프로젝트 폴더를 돌려준다.
    /// </summary>
    static string Shop(string root)
    {
        Common(root);
        Write(root, "src/Shop.Pricing/Shop.Pricing.csproj", Library());
        Write(root, "src/Shop.Pricing/Pricing.cs", """
            namespace Shop;

            public static class Pricing
            {
                public static int Add(int a, int b) => a + b;

                public static string Label(int amount) => "#" + amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            """);
        Write(root, "src/Shop.Domain/Shop.Domain.csproj", Library("""<ProjectReference Include="../Shop.Pricing/Shop.Pricing.csproj" />"""));
        Write(root, "src/Shop.Domain/Basket.cs", """
            namespace Shop;

            public sealed class Basket
            {
                public Basket(int a, int b) => Sum = Pricing.Add(a, b);

                public int Sum { get; }
            }
            """);
        Write(root, "tests/Shop.Tests/Shop.Tests.csproj", TestProject("""
                <ProjectReference Include="../../src/Shop.Domain/Shop.Domain.csproj" />
                <None Update="prices.txt" CopyToOutputDirectory="PreserveNewest" />
            """, properties: $"<AssemblyName>{ShopApp}</AssemblyName><ProofmarkStubFolders>{Path.Combine(root, "allowed")}</ProofmarkStubFolders>"));
        // 패키지로 받으면 저절로 불리는 파일. 프로젝트로 참조하면 불리지 않아 ProofmarkStubFolders가 아무 일도 하지 않는다.
        Write(root, "tests/Shop.Tests/Directory.Build.targets", $"""
            <Project>
              <Import Project="{Path.Combine(RepositoryRoot(), "src", "engine", "src", "build", "Proofmark.targets")}" />
            </Project>
            """);
        Write(root, "allowed/ledger.txt", "before");
        Write(root, "tests/Shop.Tests/StubNote.cs", StubNotes.AppSource);
        Write(root, "tests/Shop.Tests/StubTrace.cs", """
            using System.Globalization;
            using System.IO;
            using System.Runtime.CompilerServices;
            using Shop;

            namespace Shop.Tests;

            /// SHOP_STUB_TRACE가 있으면 실행의 흔적을 쪽지로 남긴다.
            public static class StubTrace
            {
                static readonly HashSet<string> told = [];

                static string? Folder => Environment.GetEnvironmentVariable("SHOP_STUB_TRACE") is { Length: > 0 } folder ? folder : null;

                static string Me => Environment.ProcessId.ToString(CultureInfo.InvariantCulture);

                [ModuleInitializer]
                internal static void Start()
                {
                    if (Folder is { } folder) StubNote.Leave(folder, "start_" + Me);
                }

                /// 그 property가 처음 그 답을 받을 때 (자리, 제품의 답, 프로세스, property)를 남긴다. stub의 프로세스 하나가 바꾸지 않은 제품과 틀린 코드를 모두 돌리므로 답마다 남긴다.
                public static void Note(string property)
                {
                    if (Folder is not { } folder) return;
                    var place = AppContext.BaseDirectory.Contains("proofmark-stub", StringComparison.Ordinal) ? "copy" : "build";
                    var note = place + "_" + Pricing.Add(1, 1).ToString(CultureInfo.InvariantCulture) + "_" + Me + "_" + property;
                    lock (told)
                    {
                        if (told.Add(note)) StubNote.Leave(folder, note);
                    }
                }
            }
            """);
        Write(root, "tests/Shop.Tests/prices.txt", "12");
        Write(root, "tests/Shop.Tests/Inside.cs", """
            namespace Shop.Tests;

            public static class Inside
            {
                public static int Twice(int a) => a * 2;
            }
            """);
        Write(root, "tests/Shop.Tests/ShopProperties.cs", """
            using System.Globalization;
            using System.IO;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;
            using Shop;

            namespace Shop.Tests;

            [TestClass]
            public sealed class ShopProperties
            {
                static string Prices => Path.Combine(AppContext.BaseDirectory, "prices.txt");

                static int? kept;

                [TestMethod, Proposition(Id = "Shop.Tests.Sum")]
                public void Sum() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    var b = d.Draw(Gen.Int(1, 100));
                    StubTrace.Note("Sum");
                    Assert.AreEqual(a + b, Pricing.Add(a, b));
                });

                [TestMethod, Proposition(Id = "Shop.Tests.Cached")]
                public void Kept_sum_is_not_zero() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    kept ??= Pricing.Add(1, 1);
                    Assert.IsTrue(kept.Value != 0 && a > 0, "the kept sum is not zero");
                });

                [TestMethod, Proposition(Id = "Shop.Tests.Basket")]
                public void Basket_adds_in_another_assembly() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    var b = d.Draw(Gen.Int(1, 100));
                    StubTrace.Note("Basket");
                    Assert.AreEqual(a + b, new Basket(a, b).Sum);
                });

                [TestMethod, Proposition(Id = "Shop.Tests.NonNegative")]
                public void Sum_is_never_negative() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(0, 100));
                    var b = d.Draw(Gen.Int(0, 100));
                    StubTrace.Note("NonNegative");
                    Assert.IsTrue(Pricing.Add(a, b) >= 0);
                });

                [TestMethod, Proposition(Id = "Shop.Tests.OwnArithmetic")]
                public void Own_arithmetic() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + a, 2 * a);
                });

                [TestMethod, Proposition(Id = "Shop.Tests.DeployedFile")]
                public void Prices_are_deployed() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.IsTrue(File.Exists(Prices), "prices.txt is deployed next to the tests");
                    Assert.AreEqual("12", File.ReadAllText(Prices).Trim());
                    _ = Pricing.Add(a, 0);
                });

                [TestMethod, Proposition(Id = "Shop.Tests.UsesFile")]
                public void Deployed_price_adds() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    var price = int.Parse(File.ReadAllText(Prices).Trim(), CultureInfo.InvariantCulture);
                    StubTrace.Note("UsesFile");
                    Assert.AreEqual(price + a, Pricing.Add(price, a));
                });

                [TestMethod, Proposition(Id = "Shop.Tests.SetupThrows")]
                public void Label_round_trips() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    var number = int.Parse(Pricing.Label(a).TrimStart('#'), CultureInfo.InvariantCulture);
                    Assert.AreEqual(a, number);
                });

                [TestMethod, Proposition(Id = "Shop.Tests.Inside")]
                public void Twice_inside_the_tests() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a * 2, Inside.Twice(a));
                });

                static readonly string? folder = Environment.GetEnvironmentVariable("SHOP_STUB_FOLDER") is { Length: > 0 } given ? given : null;

                static readonly HashSet<string> added = [];

                /// 그 property가 처음 돌 때 폴더의 파일에 1 + 1의 답을 덧붙인다(구현은 2).
                static void AddLine(string property)
                {
                    if (folder is not null && added.Add(property)) File.AppendAllText(Path.Combine(folder, "ledger.txt"), Pricing.Add(1, 1).ToString(CultureInfo.InvariantCulture) + "\n");
                }

                /// 제품의 답을 폴더의 파일에 썼다가 읽어 단언한다. 끝에 1 + 1의 답을 남긴다.
                [TestMethod, Proposition(Id = "Shop.Tests.FolderRight")]
                public void Written_sum_is_read_back() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    var b = d.Draw(Gen.Int(1, 100));
                    var sum = Pricing.Add(a, b);
                    if (folder is not null)
                    {
                        var made = Path.Combine(folder, "made.txt");
                        File.WriteAllText(made, sum.ToString(CultureInfo.InvariantCulture));
                        sum = int.Parse(File.ReadAllText(made), CultureInfo.InvariantCulture);
                        File.WriteAllText(made, Pricing.Add(1, 1).ToString(CultureInfo.InvariantCulture));
                    }

                    AddLine("FolderRight");
                    StubTrace.Note("FolderRight");
                    Assert.AreEqual(a + b, sum);
                });

                /// 폴더에 쓰기만 하고 답은 보지 않는다.
                [TestMethod, Proposition(Id = "Shop.Tests.FolderWeak")]
                public void Sum_is_only_written() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    AddLine("FolderWeak");
                    StubTrace.Note("FolderWeak");
                    Assert.IsTrue(a > 0);
                });
            }
            """);
        return Path.Combine(root, "tests", "Shop.Tests");
    }

    // ---- B. 메서드의 여러 모양, 공용 테스트 라이브러리, Debug와 Release, 끊긴 실행 ----

    /// <summary>Bank 테스트 앱의 이름. 프로세스 이름(apphost)이 되므로 이 테스트에만 쓴다.</summary>
    const string BankApp = "BankStubCheck";

    static readonly string[] BankIds =
        ["Bank.Tests.Deposit", "Bank.Tests.Fee", "Bank.Tests.Interest", "Bank.Tests.Larger", "Bank.Tests.Rate", "Bank.Tests.Money", "Bank.Tests.Point", "Bank.Tests.Minimum"];

    /// <summary>
    /// 모든 property가 stub을 모두 거부하는 저장소. 생성자와 void 메서드, 사용자가 쓴 속성 getter, 정적 메서드와 정적 속성, async Task, 제네릭 메서드,
    /// 인터페이스의 기본 구현, record, record struct와 연산자를 부른다. 단언 도우미(Bank.Testing, MSTest 참조)와 생성기 모음(Bank.Gens, Proofmark 참조)은
    /// 다른 라이브러리에 있다. 이것들이 stub이 되면 단언이 사라지거나 생성기가 null이 되어 아무것도 거부하지 못한다.
    /// <list type="number">
    /// <item>Debug: 모두 증명됨(2개 가운데 2개), 0. stub에서 실패하는 보통 테스트(Fee_of_100_is_10)가 있어도 0이다. .proofmark/를 만들지 않는다.</item>
    /// <item>Release: 같다. Debug에서 얻은 것이 아무것도 없으므로 구성을 바꿔도 낡을 것이 없다(#220).</item>
    /// <item>stub 실행 도중에 프로세스 트리를 끊는다(취소). 빌드 출력의 제품 어셈블리는 바이트 그대로이고, 이 앱의 프로세스(미리 띄운 것 포함)가 남지 않는다.
    /// CLI 프로세스 하나만 끊는 경우는 보지 않는다: 그때는 돌던 stub의 프로세스도 남으므로 무엇을 기대할지 정하지 않았다.</item>
    /// <item>끊은 뒤 다시(--no-build): 1과 같은 판정, 0. 끊긴 실행이 남긴 것이 판정을 바꾸지 않는다.</item>
    /// </list>
    /// dotnet test가 네 번 돈다(빌드 둘).
    /// </summary>
    [TestMethod]
    [Timeout(1_200_000, CooperativeCancellation = true)]
    public void Every_method_shape_is_proven_in_Debug_and_Release_and_an_interrupted_run_leaves_the_build_alone()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            var tests = Bank(root.FullName);

            var debug = RunCli("test", "--", "--project", tests);

            AssertAllProven(debug, "Debug");
            AssertNoProcessLeft(BankApp, root.FullName, SessionOf(debug.Stdout), "after proofmark test ended");
            Assert.IsFalse(Directory.Exists(Path.Combine(tests, ".proofmark")), "Nothing is recorded.");
            AssertOutputIsTheBuild(tests, "Debug", "Bank", "Bank.Testing", "Bank.Gens");

            var release = RunCli("test", "--", "--project", tests, "-c", "Release");

            AssertAllProven(release, "Release after Debug");
            AssertOutputIsTheBuild(tests, "Release", "Bank", "Bank.Testing", "Bank.Gens");

            var marker = Path.Combine(root.FullName, "hung-in-a-stub-run");
            var output = Interrupt(tests, marker);
            Assert.IsTrue(File.Exists(marker), "Precondition: a stub run reached the property and hung there.\n" + output);
            AssertNoProcessLeft(BankApp, root.FullName, SessionOf(output), "after the process tree of the CLI was killed in a stub run");
            AssertOutputIsTheBuild(tests, "Debug", "Bank", "Bank.Testing", "Bank.Gens");

            var after = TestBuilt(Directory.GetCurrentDirectory(), [], "--", "--project", tests);

            AssertAllProven(after, "after an interrupted run");
            Assert.AreEqual(Judgements(debug), Judgements(after));
        }
        finally
        {
            Delete(root);
        }
    }

    static void AssertAllProven(CliRun run, string when)
    {
        CollectionAssert.AreEquivalent(BankIds, run.Ids, $"{when}\n{run.Stdout}");
        foreach (var id in BankIds)
        {
            Assert.AreEqual(Proven, run.Verdict(id), $"{when}: {id}\n{run.Stdout}\n{run.Stderr}");
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), $"{when}: {id}");
        }

        Assert.AreEqual(0, run.ExitCode, $"{when}: a plain test that fails on a stub does not fail the run.\n{run.Stderr}");
    }

    /// <summary>
    /// BANK_HANG을 둔 채 따로 띄운 CLI로 test를 돌린다. property는 stub(Fee(100)이 10이 아님)을 보면 그 파일을 만들고 멈춘다. 파일이 생기면 프로세스 트리를 끊는다.
    /// 지금까지의 출력을 돌려준다.
    /// </summary>
    static string Interrupt(string tests, string marker)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in (string[])["exec", Path.Combine(AppContext.BaseDirectory, "Proofmark.Cli.dll"), "test", "--", "--project", tests])
            start.ArgumentList.Add(arg);
        start.Environment["BANK_HANG"] = marker;
        start.Environment.Remove(SessionVariable);
        start.Environment.Remove(ResultsVariable);
        var output = new StringBuilder();
        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, line) => { lock (output) output.AppendLine(line.Data); };
        process.ErrorDataReceived += (_, line) => { lock (output) output.AppendLine(line.Data); };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        var clock = Stopwatch.StartNew();
        while (!File.Exists(marker) && !process.HasExited && clock.Elapsed < TimeSpan.FromMinutes(10)) Thread.Sleep(200);
        if (!process.HasExited) process.Kill(entireProcessTree: true);
        process.WaitForExit(TimeSpan.FromMinutes(1));
        Thread.Sleep(TimeSpan.FromSeconds(2));
        lock (output) return output.ToString();
    }

    static string Bank(string root)
    {
        Common(root);
        Write(root, "src/Bank/Bank.csproj", Library());
        Write(root, "src/Bank/Bank.cs", """
            namespace Bank;

            public sealed class Account
            {
                int balance;

                public Account(int balance) => this.balance = balance;

                public int Balance => balance;

                public static int MinimumDeposit => 5;

                public void Deposit(int amount) => balance += amount;

                public static int Fee(int amount) => amount / 10;

                public static async Task<int> InterestAsync(int amount)
                {
                    await Task.Yield();
                    return amount + 1;
                }
            }

            public static class Pick
            {
                public static T Larger<T>(T a, T b) where T : IComparable<T> => a.CompareTo(b) >= 0 ? a : b;
            }

            public interface IRate
            {
                int Percent(int amount) => amount / 100;
            }

            public sealed class FlatRate : IRate;

            public sealed record Money(int Cents)
            {
                public Money Plus(Money other) => new(Cents + other.Cents);
            }

            public readonly record struct Point(int X, int Y)
            {
                public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y);
            }
            """);
        Write(root, "tests/Bank.Testing/Bank.Testing.csproj", Library("""
                <ProjectReference Include="../../src/Bank/Bank.csproj" />
                <PackageReference Include="MSTest.TestFramework" Version="4.5.3" />
            """));
        Write(root, "tests/Bank.Testing/Expect.cs", """
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace Bank.Testing;

            public static class Expect
            {
                public static void Balance(Account account, int expected) => Assert.AreEqual(expected, account.Balance, "balance");
            }
            """);
        Write(root, "tests/Bank.Gens/Bank.Gens.csproj", Library($"""<ProjectReference Include="{Path.Combine(RepositoryRoot(), "src", "engine", "src", "Proofmark.csproj")}" />"""));
        Write(root, "tests/Bank.Gens/Amounts.cs", """
            using Proofmark;

            namespace Bank.Gens;

            public static class Amounts
            {
                public static Gen<int> Positive => Gen.Int(1, 1000);
            }
            """);
        Write(root, "tests/Bank.Tests/Bank.Tests.csproj", TestProject("""
                <ProjectReference Include="../../src/Bank/Bank.csproj" />
                <ProjectReference Include="../Bank.Testing/Bank.Testing.csproj" />
                <ProjectReference Include="../Bank.Gens/Bank.Gens.csproj" />
            """, properties: $"<AssemblyName>{BankApp}</AssemblyName>"));
        Write(root, "tests/Bank.Tests/BankProperties.cs", """
            using System.IO;
            using Bank;
            using Bank.Gens;
            using Bank.Testing;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Bank.Tests;

            [TestClass]
            public sealed class BankProperties
            {
                [TestMethod, Proposition(Id = "Bank.Tests.Deposit")]
                public void Deposit_adds_to_the_balance() => Prop.Check(d =>
                {
                    var start = d.Draw(Amounts.Positive);
                    var amount = d.Draw(Amounts.Positive);
                    if (Environment.GetEnvironmentVariable("BANK_HANG") is { Length: > 0 } marker && Account.Fee(100) != 10)
                    {
                        File.WriteAllText(marker, "stub");
                        Thread.Sleep(Timeout.Infinite);
                    }

                    var account = new Account(start);
                    account.Deposit(amount);
                    Expect.Balance(account, start + amount);
                });

                [TestMethod, Proposition(Id = "Bank.Tests.Fee")]
                public void Fee_is_a_tenth() => Prop.Check(d =>
                {
                    var amount = d.Draw(Gen.Int(10, 1000));
                    Assert.AreEqual(amount / 10, Account.Fee(amount));
                });

                [TestMethod, Proposition(Id = "Bank.Tests.Interest")]
                public async Task Interest_adds_one() => await Prop.CheckAsync(async (d, token) =>
                {
                    var amount = d.Draw(Amounts.Positive);
                    Assert.AreEqual(amount + 1, await Account.InterestAsync(amount));
                });

                [TestMethod, Proposition(Id = "Bank.Tests.Larger")]
                public void Larger_picks_the_maximum() => Prop.Check(d =>
                {
                    var a = d.Draw(Amounts.Positive);
                    var b = d.Draw(Amounts.Positive);
                    Assert.AreEqual(Math.Max(a, b), Pick.Larger(a, b));
                });

                [TestMethod, Proposition(Id = "Bank.Tests.Rate")]
                public void Rate_is_a_percent() => Prop.Check(d =>
                {
                    IRate rate = new FlatRate();
                    var amount = d.Draw(Gen.Int(100, 10_000));
                    Assert.AreEqual(amount / 100, rate.Percent(amount));
                });

                [TestMethod, Proposition(Id = "Bank.Tests.Money")]
                public void Money_adds() => Prop.Check(d =>
                {
                    var a = d.Draw(Amounts.Positive);
                    var b = d.Draw(Amounts.Positive);
                    Assert.AreEqual(new Money(a + b), new Money(a).Plus(new Money(b)));
                });

                [TestMethod, Proposition(Id = "Bank.Tests.Point")]
                public void Points_add() => Prop.Check(d =>
                {
                    var x = d.Draw(Amounts.Positive);
                    var y = d.Draw(Amounts.Positive);
                    Assert.AreEqual(new Point(x + 1, y + 1), new Point(x, y) + new Point(1, 1));
                });

                [TestMethod, Proposition(Id = "Bank.Tests.Minimum")]
                public void Minimum_deposit_is_five() => Prop.Check(d =>
                {
                    var extra = d.Draw(Gen.Int(0, 9));
                    Assert.AreEqual(5 + extra, Account.MinimumDeposit + extra);
                });

                [TestMethod]
                public void Fee_of_100_is_10() => Assert.AreEqual(10, Account.Fee(100));
            }
            """);
        return Path.Combine(root, "tests", "Bank.Tests");
    }

    // ---- C. 대상 프레임워크마다(#203) ----

    /// <summary>
    /// 제품과 테스트가 net11.0과 net11.0-windows를 대상으로 한다. property 본문이 대상마다 같으면(Same) 두 빌드의 stub을 모두 거부해 증명됨이고 4개 가운데 4개다.
    /// windows 빌드에서만 약한 본문(Split)은 증명 아님이고, 거부하지 못한 stub 둘이 windows 빌드의 표지로 나온다. 한 대상의 거부가 다른 대상을 증명하지 않는다.
    /// Windows에서만 두 대상을 돌릴 수 있다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Each_target_framework_is_judged_with_the_stubs_of_its_own_build()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("net11.0-windows runs only on Windows.");
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            Common(root.FullName);
            const string Both = "<TargetFrameworks>net11.0;net11.0-windows</TargetFrameworks>";
            Write(root.FullName, "src/Calc/Calc.csproj", Library(frameworks: Both));
            Write(root.FullName, "src/Calc/Calc.cs", """
                namespace Arith;

                public static class Calc
                {
                    public static int Add(int a, int b) => a + b;
                }
                """);
            Write(root.FullName, "tests/Calc.Tests/Calc.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", Both));
            Write(root.FullName, "tests/Calc.Tests/CalcProperties.cs", """
                using Microsoft.VisualStudio.TestTools.UnitTesting;
                using Proofmark;

                namespace Calc.Tests;

                [TestClass]
                public sealed class CalcProperties
                {
                    [TestMethod, Proposition(Id = "Calc.Tests.Same")]
                    public void Same() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var b = d.Draw(Gen.Int(1, 100));
                        Assert.AreEqual(a + b, Arith.Calc.Add(a, b));
                    });

                    [TestMethod, Proposition(Id = "Calc.Tests.Split")]
                    public void Split() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var b = d.Draw(Gen.Int(1, 100));
                #if WINDOWS
                        Assert.IsTrue(Arith.Calc.Add(a, b) <= 200);
                #else
                        Assert.AreEqual(a + b, Arith.Calc.Add(a, b));
                #endif
                    });
                }
                """);

            var run = RunCli("test", "--", "--project", Path.Combine(root.FullName, "tests", "Calc.Tests"));

            CollectionAssert.AreEquivalent(new[] { "Calc.Tests.Same", "Calc.Tests.Split" }, run.Ids, "Precondition: both builds ran.\n" + run.Stdout + run.Stderr);
            Assert.AreEqual(Proven, run.Verdict("Calc.Tests.Same"), run.Stdout + run.Stderr);
            Assert.AreEqual((4, 4), RejectionTests.Counts(run, "Calc.Tests.Same"));
            Assert.AreEqual(NotProven, run.Verdict("Calc.Tests.Split"), run.Stdout);
            Assert.AreEqual((2, 4), RejectionTests.Counts(run, "Calc.Tests.Split"));
            var names = RejectionTests.NotRejected(run, "Calc.Tests.Split");
            CollectionAssert.AreEqual(new[] { EngineStubs.Default, EngineStubs.Negative }, names.Select(n => n.Stub).ToArray(), run.Stdout);
            foreach (var (_, variant) in names) StringAssert.Contains(variant, "Windows", "The windows build did not reject its stubs.\n" + run.Stdout);
            Assert.AreEqual(2, run.ExitCode, run.Stderr);
        }
        finally
        {
            Delete(root);
        }
    }

    // ---- D. 프로세스 전체의 상태 ----

    const string Plain = "Leak.Tests.Plain";

    /// <summary>앞 stub의 흔적이 남는 길마다 property 하나. 길은 서로 다르고, 형식이나 메서드 이름의 목록으로 가려내기 어렵다. 열은 (ID, 길).</summary>
    static readonly (string Id, string Path)[] Traces =
    [
        ("Leak.Tests.ContextFirst", "AppContext.SetData called by reflection on a string name; the first answer is kept"),
        ("Leak.Tests.VariableFirst", "Environment.SetEnvironmentVariable called by reflection on a string name; the first answer is kept"),
        ("Leak.Tests.FolderFirst", "Environment.CurrentDirectory set by reflection on a string name; the first answer is kept"),
        ("Leak.Tests.ContextLast", "AppContext.SetData called by reflection; the answer never falls below the highest so far"),
        ("Leak.Tests.Interned", "string.Intern, no reflection; whether a zero was seen before"),
    ];

    /// <summary>
    /// .NET이 프로세스에 하나씩 두는 상태(AppContext, 환경 변수, 현재 폴더, intern 풀)로 앞 stub의 답이 뒤 stub에 닿을 수 있어도 틀린 증명됨이 나오지 않는다. stub을 어떻게
    /// 돌리는지는 보지 않는다. 아래 property는 모두 이름 목록에 걸리기 어려운 길(문자열 이름의 리플렉션, string.Intern)로 답을 남기고, 길이 서로 달라 목록에 이름 하나를
    /// 더해서는 모두 막지 못한다.
    /// <list type="bullet">
    /// <item>각 property는 default(0)를 단언으로 거부하고, negative(-1)는 홀로 돌면 거부하지 못한다. default의 흔적이 남으면 negative에서도 단언이 실패해 2개 가운데 2개를
    /// "거부"하고 틀린 증명됨이 된다. 맞는 판정은 증명 아님, 2개 가운데 1개, notRejected의 negative(까닭 passed)다.</item>
    /// <item>ContextLast는 가장 큰 답을 남기므로 같은 값으로 다시 돌려도 다시 실패한다(다시 실패하는지 보는 반복에 걸리지 않는다).</item>
    /// <item>ContextLast와 Interned는 흔적이 틀린 답에서만 단언에 닿는다. 구현의 답(양수)으로 돌리면 흔적이 있어도 통과하므로, 구현을 다시 돌려 흔적을 찾는 확인으로는
    /// 잡히지 않는다.</item>
    /// <item>흔적이 없는 property(Plain)는 그대로 증명된다(2개 가운데 2개).</item>
    /// </list>
    /// dotnet test가 한 번 돈다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Process_wide_traces_of_an_earlier_stub_never_prove_a_later_one()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            Common(root.FullName);
            Write(root.FullName, "src/Leak/Leak.csproj", Library());
            Write(root.FullName, "src/Leak/Calc.cs", """
                namespace Leak;

                public static class Calc
                {
                    public static int Add(int a, int b) => a + b;
                }
                """);
            Write(root.FullName, "tests/Leak.Tests/Leak.Tests.csproj", TestProject("""
                <ProjectReference Include="../../src/Leak/Leak.csproj" />
                <None Update="answers/**" CopyToOutputDirectory="PreserveNewest" />
                """));
            // FolderFirst가 옮겨 다닐 폴더. 답마다 하나다.
            foreach (var answer in (string[])["2", "0", "-1"]) Write(root.FullName, $"tests/Leak.Tests/answers/{answer}/here.txt", answer);
            Write(root.FullName, "tests/Leak.Tests/Shared.cs", """
                using System.Reflection;

                namespace Leak.Tests;

                /// 프로세스에 하나뿐인 상태를 이름 목록에 걸리지 않게 쓴다: 형식과 메서드를 문자열로 찾아 부르거나(리플렉션), 목록에 없는 string.Intern을 쓴다.
                public static class Shared
                {
                    static readonly Type Context = Type.GetType("System.AppContext", throwOnError: true)!;
                    static readonly Type Machine = Type.GetType("System.Environment", throwOnError: true)!;

                    public static int? Get(string key) => (int?)Context.GetMethod("GetData", [typeof(string)])!.Invoke(null, [key]);

                    public static void Set(string key, int value) => Context.GetMethod("SetData", [typeof(string), typeof(object)])!.Invoke(null, [key, value]);

                    public static string? Variable(string name) => (string?)Machine.GetMethod("GetEnvironmentVariable", [typeof(string)])!.Invoke(null, [name]);

                    public static void SetVariable(string name, string value) => Machine.GetMethod("SetEnvironmentVariable", [typeof(string), typeof(string)])!.Invoke(null, [name, value]);

                    static readonly string Answers = Path.Combine(AppContext.BaseDirectory, "answers");

                    static PropertyInfo Folder => Machine.GetProperty("CurrentDirectory")!;

                    /// 현재 폴더가 answers 아래면 그 이름. 아니면 null이다.
                    public static string? Place() => new DirectoryInfo((string)Folder.GetValue(null)!) is { Parent.Name: "answers" } here ? here.Name : null;

                    public static void Move(string name) => Folder.SetValue(null, Path.Combine(Answers, name));

                    /// 이 글자가 이미 intern 풀에 있었는가. 없었으면 넣는다.
                    public static bool Seen(string text)
                    {
                        var fresh = new string(text.AsSpan());
                        return !ReferenceEquals(string.Intern(fresh), fresh);
                    }
                }
                """);
            Write(root.FullName, "tests/Leak.Tests/LeakProperties.cs", """
                using System.Globalization;
                using Leak;
                using Microsoft.VisualStudio.TestTools.UnitTesting;
                using Proofmark;

                namespace Leak.Tests;

                [TestClass]
                public sealed class LeakProperties
                {
                    static bool? zeroSeen;

                    [TestMethod, Proposition(Id = "Leak.Tests.Plain")]
                    public void Plain() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var b = d.Draw(Gen.Int(1, 100));
                        Assert.AreEqual(a + b, Calc.Add(a, b));
                    });

                    [TestMethod, Proposition(Id = "Leak.Tests.ContextFirst")]
                    public void Context_first() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var now = Calc.Add(1, 1);
                        var first = Shared.Get("leak-context-first") ?? now;
                        Shared.Set("leak-context-first", first);
                        Assert.AreNotEqual(0, now, "not zero");
                        Assert.AreEqual(first, now, $"the same answer every time ({a})");
                    });

                    [TestMethod, Proposition(Id = "Leak.Tests.VariableFirst")]
                    public void Variable_first() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var now = Calc.Add(1, 1);
                        var first = Shared.Variable("LEAK_VARIABLE_FIRST") is { Length: > 0 } kept ? int.Parse(kept, CultureInfo.InvariantCulture) : now;
                        Shared.SetVariable("LEAK_VARIABLE_FIRST", first.ToString(CultureInfo.InvariantCulture));
                        Assert.AreNotEqual(0, now, "not zero");
                        Assert.AreEqual(first, now, $"the same answer every time ({a})");
                    });

                    [TestMethod, Proposition(Id = "Leak.Tests.FolderFirst")]
                    public void Folder_first() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var now = Calc.Add(1, 1);
                        if (Shared.Place() is null) Shared.Move(now.ToString(CultureInfo.InvariantCulture));
                        var first = int.Parse(Shared.Place()!, CultureInfo.InvariantCulture);
                        Assert.AreNotEqual(0, now, "not zero");
                        Assert.AreEqual(first, now, $"the same answer every time ({a})");
                    });

                    [TestMethod, Proposition(Id = "Leak.Tests.ContextLast")]
                    public void Context_last() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var now = Calc.Add(1, 1);
                        var highest = Shared.Get("leak-context-highest");
                        Shared.Set("leak-context-highest", Math.Max(highest ?? now, now));
                        Assert.AreNotEqual(0, now, "not zero");
                        Assert.IsTrue(highest is null || now >= highest.Value, $"the answer never falls below the highest one so far ({a})");
                    });

                    [TestMethod, Proposition(Id = "Leak.Tests.Interned")]
                    public void Interned() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var now = Calc.Add(1, 1);
                        var zero = "leak-intern:" + 0.ToString(CultureInfo.InvariantCulture);
                        if (now == 0) Shared.Seen(zero);
                        zeroSeen ??= Shared.Seen(zero);
                        Assert.AreNotEqual(0, now, "not zero");
                        Assert.IsFalse(now < 0 && zeroSeen.Value, $"no zero was seen before a negative answer ({a})");
                    });
                }
                """);

            var run = RunCli("test", "--", "--project", Path.Combine(root.FullName, "tests", "Leak.Tests"));

            CollectionAssert.AreEquivalent(new[] { Plain }.Concat(Traces.Select(t => t.Id)).ToArray(), run.Ids, "Precondition: every property ran.\n" + run.Stdout + run.Stderr);
            Assert.AreEqual(Proven, run.Verdict(Plain), run.Stdout + run.Stderr);
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, Plain));
            List<string> wrong = [];
            foreach (var (id, path) in Traces)
            {
                var counts = RejectionTests.Counts(run, id);
                var names = RejectionTests.NotRejected(run, id).Select(n => n.Stub).ToArray();
                if (run.Verdict(id) != NotProven || counts != (1, 2) || names is not [EngineStubs.Negative])
                    wrong.Add($"{id} ({path}): {run.Verdict(id)}, {counts}, not rejected [{string.Join(", ", names)}]");
            }

            Assert.IsEmpty(wrong, "A trace of an earlier stub proved a later one:\n" + string.Join("\n", wrong) + "\n" + run.Stdout + "\n" + run.Stderr);
            foreach (var (id, _) in Traces) RejectionTests.AssertPassedThere(run, id, EngineStubs.Negative);
            Assert.AreEqual(2, run.ExitCode, run.Stderr);
        }
        finally
        {
            Delete(root);
        }
    }

    // ---- E. 테스트 프레임워크마다 ----

    /// <summary>
    /// MSTest 말고 다른 테스트 프레임워크의 앱에서도 stub이 돌고 판정이 같다: 맞는 property(Right)는 증명됨이고 2개 가운데 2개, 0에서도 참인 property(Weak)는 증명 아님이고
    /// notRejected에 default(까닭 passed)가 있다. xUnit v3에서는 한때 stub이 아예 돌지 않았다.
    /// 패키지는 NuGet 캐시에 있는 것만 쓴다(<see cref="CacheOnly"/>).
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    [DataRow("xunit.v3", DisplayName = "xUnit v3")]
    [DataRow("TUnit", DisplayName = "TUnit")]
    [DataRow("NUnit", DisplayName = "NUnit")]
    public void Other_test_frameworks_prove_by_rejecting_engine_stubs(string framework)
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            Common(root.FullName);
            CacheOnly(root.FullName);
            Write(root.FullName, "src/Calc/Calc.csproj", Library());
            Write(root.FullName, "src/Calc/Calc.cs", """
                namespace Arith;

                public static class Calc
                {
                    public static int Add(int a, int b) => a + b;
                }
                """);
            var (packages, extra, source) = framework switch
            {
                "xunit.v3" => ("""<PackageReference Include="xunit.v3" Version="4.0.2" />""", "", """
                    using Arith;
                    using Proofmark;
                    using Xunit;

                    namespace Arith.Tests;

                    public sealed class CalcProperties
                    {
                        [Fact, Proposition(Id = "Calc.Tests.Right")]
                        public void Right() => Prop.Check(d =>
                        {
                            var a = d.Draw(Gen.Int(1, 100));
                            var b = d.Draw(Gen.Int(1, 100));
                            Assert.Equal(a + b, Calc.Add(a, b));
                        });

                        [Fact, Proposition(Id = "Calc.Tests.Weak")]
                        public void Weak() => Prop.Check(d =>
                        {
                            var a = d.Draw(Gen.Int(0, 100));
                            var b = d.Draw(Gen.Int(0, 100));
                            Assert.True(Calc.Add(a, b) >= 0);
                        });
                    }
                    """),
                "TUnit" => ("""<PackageReference Include="TUnit" Version="1.90.3" />""", "", """
                    using Arith;
                    using Proofmark;

                    namespace Arith.Tests;

                    public sealed class CalcProperties
                    {
                        [Test, Proposition(Id = "Calc.Tests.Right")]
                        public async Task Right() => await Prop.CheckAsync(async (d, token) =>
                        {
                            var a = d.Draw(Gen.Int(1, 100));
                            var b = d.Draw(Gen.Int(1, 100));
                            await Assert.That(Calc.Add(a, b)).IsEqualTo(a + b);
                        });

                        [Test, Proposition(Id = "Calc.Tests.Weak")]
                        public async Task Weak() => await Prop.CheckAsync(async (d, token) =>
                        {
                            var a = d.Draw(Gen.Int(0, 100));
                            var b = d.Draw(Gen.Int(0, 100));
                            await Assert.That(Calc.Add(a, b) >= 0).IsTrue();
                        });
                    }
                    """),
                _ => ("""
                    <PackageReference Include="NUnit" Version="4.6.1" />
                    <PackageReference Include="NUnit3TestAdapter" Version="6.4.0" />
                    """, "<EnableNUnitRunner>true</EnableNUnitRunner>", """
                    using Arith;
                    using NUnit.Framework;
                    using Proofmark;

                    namespace Arith.Tests;

                    [TestFixture]
                    public sealed class CalcProperties
                    {
                        [Test, Proposition(Id = "Calc.Tests.Right")]
                        public void Right() => Prop.Check(d =>
                        {
                            var a = d.Draw(Gen.Int(1, 100));
                            var b = d.Draw(Gen.Int(1, 100));
                            Assert.That(Calc.Add(a, b), Is.EqualTo(a + b));
                        });

                        [Test, Proposition(Id = "Calc.Tests.Weak")]
                        public void Weak() => Prop.Check(d =>
                        {
                            var a = d.Draw(Gen.Int(0, 100));
                            var b = d.Draw(Gen.Int(0, 100));
                            Assert.That(Calc.Add(a, b) >= 0, Is.True);
                        });
                    }
                    """),
            };
            var repo = RepositoryRoot();
            Write(root.FullName, "tests/Calc.Tests/Calc.Tests.csproj", $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                    <OutputType>Exe</OutputType>
                    <Nullable>enable</Nullable>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <IsTestProject>true</IsTestProject>
                    {extra}
                    <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
                  </PropertyGroup>
                  <ItemGroup>
                    {packages}
                    <ProjectReference Include="../../src/Calc/Calc.csproj" />
                    <ProjectReference Include="{Path.Combine(repo, "src", "engine", "src", "Proofmark.csproj")}" />
                    <ProjectReference Include="{Path.Combine(repo, "src", "engine", "gen", "Proofmark.Generators.csproj")}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
                  </ItemGroup>
                </Project>
                """);
            Write(root.FullName, "tests/Calc.Tests/CalcProperties.cs", source);

            var run = RunCli("test", "--", "--project", Path.Combine(root.FullName, "tests", "Calc.Tests"));

            CollectionAssert.AreEquivalent(new[] { "Calc.Tests.Right", "Calc.Tests.Weak" }, run.Ids, $"Precondition ({framework}): both properties ran.\n{run.Stdout}{run.Stderr}");
            Assert.AreEqual(Proven, run.Verdict("Calc.Tests.Right"), $"{framework}\n{run.Stdout}\n{run.Stderr}");
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, "Calc.Tests.Right"), framework);
            Assert.AreEqual(NotProven, run.Verdict("Calc.Tests.Weak"), $"{framework}\n{run.Stdout}");
            Assert.AreEqual((1, 2), RejectionTests.Counts(run, "Calc.Tests.Weak"), framework);
            CollectionAssert.AreEqual(new[] { EngineStubs.Default }, RejectionTests.NotRejected(run, "Calc.Tests.Weak").Select(n => n.Stub).ToArray(), framework);
            RejectionTests.AssertPassedThere(run, "Calc.Tests.Weak", EngineStubs.Default);
            Assert.AreEqual(2, run.ExitCode, $"{framework}\n{run.Stderr}");
        }
        finally
        {
            Delete(root);
        }
    }

    // ---- F. 앞 실행이 디스크에 남긴 것 ----

    /// <summary>
    /// 디스크 흔적 저장소: src/Calc(Arith.Calc.Add)와 그것을 참조하는 tests/Disk.Tests. <paramref name="members"/>는 DiskProperties 클래스의 멤버이고 맞고 강한 property(<see cref="Works"/>)가 뒤에 붙는다. 쓴 파일은
    /// FileTrace.Wrote로 <c>root/written.log</c>에 경로를 남긴다(테스트가 지운다). 테스트 프로젝트 폴더를 돌려준다.
    /// </summary>
    internal static string DiskRepo(string root, string members, string items = "")
    {
        Common(root);
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }
            """);
        Write(root, "tests/Disk.Tests/Disk.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""" + "\n" + items));
        var log = Path.Combine(root, "written.log");
        Write(root, "tests/Disk.Tests/FileTrace.cs", $$"""
            using System.IO;

            namespace Disk.Tests;

            /// 테스트가 만든 파일의 경로를 남긴다. 판정과 상관없고, 이 저장소를 돌린 테스트가 그 파일을 지우는 데 쓴다.
            public static class FileTrace
            {
                const string Log = @"{{log}}";

                public static void Wrote(string path) => File.AppendAllText(Log, Path.GetFullPath(path) + "\n");

                /// 그 파일이 이미 있었는가. 없었으면 만든다.
                public static bool Seen(string path)
                {
                    if (File.Exists(path)) return true;
                    File.WriteAllText(path, "made by an earlier run");
                    Wrote(path);
                    return false;
                }
            }
            """);
        Write(root, "tests/Disk.Tests/DiskProperties.cs", """
            using System.Globalization;
            using System.IO;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Disk.Tests;

            [TestClass]
            public sealed class DiskProperties
            {
            """ + members + """

                [TestMethod, Proposition(Id = "Disk.Tests.Works")]
                public void Works() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    Assert.AreEqual(a + 1, Calc.Add(a, 1));
                });
            }
            """);
        return Path.Combine(root, "tests", "Disk.Tests");
    }

    /// <summary>
    /// 약한 property 하나: 제품을 부르지만 그 답에 단언하지 않으므로 구현에서도 stub에서도 통과한다. 단언은 디스크 흔적에만 닿는다: 이 프로세스에서 처음 부를 때
    /// <paramref name="path"/>에 파일이 이미 있었으면 사례마다 실패한다(같은 값으로 다시 돌려도 다시 실패한다). 없었으면 만들고 통과한다.
    /// </summary>
    static string WeakOnFile(string id, string method, string path) => $$"""
            static bool? seen{{method}};

            [TestMethod, Proposition(Id = "{{id}}")]
            public void {{method}}() => Prop.Check(d =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                _ = Calc.Add(a, 1);
                var path = {{path}};
                seen{{method}} ??= FileTrace.Seen(path);
                Assert.IsFalse(seen{{method}}.Value, "a file left by an earlier run is there: " + path);
            });

        """;

    /// <summary>테스트가 쓴 파일(written.log에 적힌 것)과 <paramref name="also"/>를 지운다. 저장소 폴더는 따로 지운다.</summary>
    static void DeleteWritten(string root, params string[] also)
    {
        var log = Path.Combine(root, "written.log");
        var written = File.Exists(log) ? File.ReadAllLines(log).Where(l => l.Length > 0) : [];
        foreach (var path in written.Concat(also).Distinct(StringComparer.OrdinalIgnoreCase))
            if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>약한 property가 구현에서 통과했고(전제) 증명되지 않았다. 지금 판정, stubs, notRejected를 메시지에 싣는다.</summary>
    internal static void AssertWeakNotProven(CliRun run, string id, string how)
    {
        CollectionAssert.Contains(run.Ids, id, $"Precondition ({how}): {id} ran.\n{run.Stdout}\n{run.Stderr}");
        Assert.AreNotEqual("failed", run.Verdict(id), $"Precondition ({how}): {id} passes on the implementation.\n{run.Stdout}");
        var stubs = run.Entry(id).TryGetProperty("stubs", out var counts) ? counts.GetRawText() : "-";
        var names = run.Entry(id).TryGetProperty("notRejected", out var list) ? list.GetRawText() : "-";
        Assert.AreEqual(NotProven, run.Verdict(id),
            $"{how}: {id} asserts nothing about the product and failed only on a file an earlier run left, yet it is {run.Verdict(id)} (stubs {stubs}, notRejected {names}).\n{run.Stderr}");
    }

    /// <summary>디스크 흔적 저장소마다 있는 맞고 강한 property.</summary>
    const string Works = "Disk.Tests.Works";

    /// <summary>
    /// 디스크 흔적은 거부가 아니다. "증명 아님"만으로는 stub이 돌지 않았거나 흔적이 없어도 통과하므로 함께 본다: 같은 앱의 <see cref="Works"/>는 증명됨이고(stub이 돌았고 거부가
    /// 세어졌다), <paramref name="file"/>이 있으면 그 이름의 파일을 정말 만들었고(written.log), 두 stub의 까닭이 passed(흔적이 닿지 않았다)나 leftover(흔적을
    /// 알아보았다)다. 둘 가운데 어느 것인지는 수단에 달렸으므로 정하지 않는다. 다른 까닭(blocked, no-result 등)이면 흔적을 어떻게 세는지 보지 못한 것이다.
    /// </summary>
    static void AssertTraceIsNoRejection(CliRun run, string root, string id, string how, string? file)
    {
        AssertWeakNotProven(run, id, how);
        Assert.AreEqual(Proven, run.Verdict(Works), $"Precondition ({how}): the stubs ran and a right property rejects them.\n{run.Stdout}{run.Stderr}");
        var log = Path.Combine(root, "written.log");
        if (file is not null)
            Assert.IsTrue(File.Exists(log) && File.ReadAllLines(log).Any(l => Path.GetFileName(l) == file), $"Precondition ({how}): the run on the implementation left {file}.\n{run.Stdout}{run.Stderr}");
        var reasons = run.Entry(id).GetProperty("notRejected").EnumerateArray().Select(n => n.GetProperty("reason").GetString()).ToList();
        Assert.HasCount(2, reasons, $"{how}: {id}\n{run.Stdout}");
        Assert.IsTrue(reasons.TrueForAll(reason => reason is "passed" or "leftover"), $"Precondition ({how}): {id} ran to its end on both stubs.\n{run.Stdout}{run.Stderr}");
    }

    /// <summary>
    /// 임시 폴더(Path.GetTempPath)의 고정 이름 파일. 구현 실행이 만들고 지우지 않으면, 그 뒤 stub 실행이 그 파일 때문에 단언으로 실패한다. 그 실패는 stub의 거부가 아니다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void File_left_in_the_temporary_folder_is_no_rejection()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        var name = "proofmark-disk-" + Guid.NewGuid().ToString("N") + ".txt";
        var file = Path.Combine(Path.GetTempPath(), name);
        try
        {
            var tests = DiskRepo(root.FullName, WeakOnFile("Disk.Tests.Temporary", "Temporary", $"Path.Combine(Path.GetTempPath(), \"{name}\")"));
            Assert.IsFalse(File.Exists(file), "Precondition: the first run starts clean.");

            var run = RunCli("test", "--", "--project", tests);

            AssertTraceIsNoRejection(run, root.FullName, "Disk.Tests.Temporary", "temporary folder", name);
        }
        finally
        {
            DeleteWritten(root.FullName, file);
            Delete(root);
        }
    }

    /// <summary>테스트 어셈블리 옆(AppContext.BaseDirectory)과 현재 폴더(Environment.CurrentDirectory)의 고정 이름 파일. 둘 다 거부가 아니다.</summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void File_left_next_to_the_tests_or_in_the_current_folder_is_no_rejection()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        var name = "proofmark-disk-" + Guid.NewGuid().ToString("N") + ".txt";
        try
        {
            var tests = DiskRepo(root.FullName,
                WeakOnFile("Disk.Tests.NextToTests", "NextToTests", $"Path.Combine(AppContext.BaseDirectory, \"base-{name}\")")
                + WeakOnFile("Disk.Tests.CurrentFolder", "CurrentFolder", $"Path.Combine(Environment.CurrentDirectory, \"current-{name}\")"));

            var run = RunCli("test", "--", "--project", tests);

            AssertTraceIsNoRejection(run, root.FullName, "Disk.Tests.NextToTests", "next to the test assembly", "base-" + name);
            AssertTraceIsNoRejection(run, root.FullName, "Disk.Tests.CurrentFolder", "current folder", "current-" + name);
        }
        finally
        {
            DeleteWritten(root.FullName);
            Delete(root);
        }
    }

    /// <summary>실행이 끝나도 남는 절대 경로(이 테스트가 만든 폴더, 소스에 상수로 적음)의 파일. 거부가 아니다.</summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void File_left_at_a_fixed_absolute_path_is_no_rejection()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        var kept = Directory.CreateDirectory(Path.Combine(root.FullName, "kept"));
        try
        {
            var tests = DiskRepo(root.FullName, WeakOnFile("Disk.Tests.Absolute", "Absolute", $"@\"{Path.Combine(kept.FullName, "trace.txt")}\""));

            var run = RunCli("test", "--", "--project", tests);

            AssertTraceIsNoRejection(run, root.FullName, "Disk.Tests.Absolute", "fixed absolute path", "trace.txt");
        }
        finally
        {
            DeleteWritten(root.FullName);
            Delete(root);
        }
    }

    /// <summary>
    /// 3과 같은 절대 경로지만 구현이 돌 때는 파일이 있어도 통과하고 "implementation"을 적으며, stub이 돌 때만(1 + 1이 2가 아닐 때) 파일이 있으면 실패하고 "stub"을 적는다.
    /// 흔적이 틀린 답에서만 단언에 닿으므로, 구현을 한 번 더 돌려 흔적을 찾는 확인으로는 잡히지 않는다. 그래도 거부가 아니다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void File_that_only_a_stub_trips_on_is_no_rejection()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        var kept = Directory.CreateDirectory(Path.Combine(root.FullName, "kept"));
        var path = Path.Combine(kept.FullName, "trace.txt");
        try
        {
            var tests = DiskRepo(root.FullName, $$"""
                    static bool? seen;

                    [TestMethod, Proposition(Id = "Disk.Tests.OnlyStubs")]
                    public void OnlyStubs() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        _ = Calc.Add(a, 1);
                        var stub = Calc.Add(1, 1) != 2;
                        const string path = @"{{path}}";
                        if (seen is null)
                        {
                            seen = File.Exists(path);
                            File.WriteAllText(path, stub ? "stub" : "implementation");
                            FileTrace.Wrote(path);
                        }

                        Assert.IsFalse(stub && seen.Value, "a file left by an earlier run is there: " + path);
                    });

                """);

            var run = RunCli("test", "--", "--project", tests);

            AssertTraceIsNoRejection(run, root.FullName, "Disk.Tests.OnlyStubs", "a file only a stub trips on", "trace.txt");
        }
        finally
        {
            DeleteWritten(root.FullName, path);
            Delete(root);
        }
    }

    /// <summary>
    /// 배포한 데이터 파일(prices.txt, 출력 폴더로 복사)에 stub이 돌 때만 제자리로 한 줄을 덧붙이고, 이 프로세스가 처음 볼 때 이미 덧붙은 줄이 있으면 실패한다. 그 실패는
    /// 거부가 아니다. 끝난 뒤 사용자의 출력 폴더에 있는 prices.txt는 소스와 바이트가 같다: stub 실행이 사용자의 파일을 바꾸지 않는다(하드 링크로 비춘 파일에 덧붙이면 원본이 바뀐다).
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Appending_to_a_deployed_file_is_no_rejection_and_leaves_the_output_alone()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            var tests = DiskRepo(root.FullName, """
                    static bool? seen;

                    [TestMethod, Proposition(Id = "Disk.Tests.Deployed")]
                    public void Deployed() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        _ = Calc.Add(a, 1);
                        var stub = Calc.Add(1, 1) != 2;
                        var path = Path.Combine(AppContext.BaseDirectory, "prices.txt");
                        if (seen is null)
                        {
                            seen = File.ReadAllText(path).Contains("appended", StringComparison.Ordinal);
                            if (stub) File.AppendAllText(path, "appended by a stub run\n");
                        }

                        Assert.IsFalse(seen.Value, "a line an earlier run appended is there");
                    });

                """, """<None Update="prices.txt" CopyToOutputDirectory="PreserveNewest" />""");
            Write(root.FullName, "tests/Disk.Tests/prices.txt", "12");
            var source = File.ReadAllBytes(Path.Combine(tests, "prices.txt"));

            var run = RunCli("test", "--", "--project", tests);

            var output = Path.Combine(tests, "bin", "Debug", "net11.0", "prices.txt");
            Assert.IsTrue(File.Exists(output), "Precondition: prices.txt is deployed.\n" + run.Stderr);
            CollectionAssert.AreEqual(source, File.ReadAllBytes(output), $"A stub run changed prices.txt in the user's output folder (verdict {run.Verdict("Disk.Tests.Deployed")}, stubs {(run.Entry("Disk.Tests.Deployed").TryGetProperty("stubs", out var c) ? c.GetRawText() : "-")}, notRejected {(run.Entry("Disk.Tests.Deployed").TryGetProperty("notRejected", out var n) ? n.GetRawText() : "-")}):\n{File.ReadAllText(output)}");
            CollectionAssert.AreEqual(source, File.ReadAllBytes(Path.Combine(tests, "prices.txt")), "The source prices.txt is unchanged.");
            AssertTraceIsNoRejection(run, root.FullName, "Disk.Tests.Deployed", "appending to a deployed file", null);
        }
        finally
        {
            DeleteWritten(root.FullName);
            Delete(root);
        }
    }

    /// <summary>
    /// 반대 방향: 맞고 강한 property가 사례마다 임시 폴더에 제 파일을 만들고, 제품의 답을 적었다가 읽고, 지운다. 흔적을 남기지 않으므로 그대로 증명됨이다(2개 가운데 2개).
    /// 디스크 흔적을 막는 장치가 파일을 쓰는 property를 모두 의심하지 않는지 본다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Property_that_makes_and_deletes_its_own_file_is_still_proven()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        var name = "proofmark-disk-" + Guid.NewGuid().ToString("N") + ".txt";
        try
        {
            var tests = DiskRepo(root.FullName, $$"""
                    [TestMethod, Proposition(Id = "Disk.Tests.RoundTrip")]
                    public void RoundTrip() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var b = d.Draw(Gen.Int(1, 100));
                        var path = Path.Combine(Path.GetTempPath(), "{{name}}");
                        File.WriteAllText(path, Calc.Add(a, b).ToString(CultureInfo.InvariantCulture));
                        var back = int.Parse(File.ReadAllText(path), CultureInfo.InvariantCulture);
                        File.Delete(path);
                        Assert.AreEqual(a + b, back);
                    });

                """);

            var run = RunCli("test", "--", "--project", tests);

            Assert.AreEqual(Proven, run.Verdict("Disk.Tests.RoundTrip"), "A property that cleans up after itself is proven.\n" + run.Stdout + run.Stderr);
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, "Disk.Tests.RoundTrip"));
            Assert.AreEqual(0, run.ExitCode, run.Stderr);
        }
        finally
        {
            DeleteWritten(root.FullName, Path.Combine(Path.GetTempPath(), name));
            Delete(root);
        }
    }

    // ---- G. 끝나지 않는 초기화 ----

    /// <summary>
    /// default stub에서만 초기화가 끝나지 않는 앱: AssemblyInitialize가 제품의 답이 0인 동안 돈다. 구현과 negative에서는 바로 지나간다. 명령은 끝나고, default는 모든 property에서 결과가
    /// 없다(no-result). 한 stub이 멈춰도 다른 stub의 결과는 살아 있으므로 negative는 거부다. 그래서 2개 가운데 1개, 증명 아님, 2다. 기다리던 테스트 앱의 프로세스는 남지 않는다.
    /// property를 하나도 시작하지 못하고 한도에 걸린 stub은 같은 조건으로 다시 돌려도 나아지지 않으므로 다시 돌리지 않는다: 기다린 프로세스는 하나다.
    /// 끝나지 않는 버그이므로 CLI를 따로 띄우고, 5분 안에 끝나지 않으면 프로세스 트리를 끝내고 실패한다. 5분은 가설이다. stub 실행 하나의 한도가 적어도 60초라 이 테스트는 1분 넘게 걸린다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Setup_that_never_ends_on_one_stub_is_stopped_once_and_the_other_stub_counts()
    {
        const string Other = "Disk.Tests.Other";
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            var tests = DiskRepo(root.FullName, """
                    [TestMethod, Proposition(Id = "Disk.Tests.Other")]
                    public void Other() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        Assert.AreEqual(a + 2, Calc.Add(a, 2));
                    });

                """);
            var meeting = Directory.CreateDirectory(Path.Combine(root.FullName, "waiting")).FullName;
            Write(root.FullName, "tests/Disk.Tests/StubNote.cs", StubNotes.AppSource);
            Write(root.FullName, "tests/Disk.Tests/Setup.cs", $$"""
                using System.Globalization;
                using Arith;
                using Microsoft.VisualStudio.TestTools.UnitTesting;

                namespace Disk.Tests;

                [TestClass]
                public static class Setup
                {
                    [AssemblyInitialize]
                    public static void Wait_while_the_answer_is_zero(TestContext context)
                    {
                        var answer = Calc.Add(1, 1);
                        if (answer == 0) StubNote.Leave(@"{{meeting}}", string.Create(CultureInfo.InvariantCulture, $"{answer}_{Environment.ProcessId}"));
                        while (Calc.Add(1, 1) == 0) Thread.Sleep(50);
                    }
                }
                """);

            int exitCode;
            byte[] stdout;
            string stderr;
            IReadOnlyList<string> notes;
            using (Deadline(TimeSpan.FromMinutes(5)))
            using (var taking = new StubNotes(meeting))
            {
                (exitCode, stdout, stderr) = CliProcess(["test", "--", "--project", tests], new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null });
                notes = taking.Finish();
            }

            var run = new CliRun(exitCode, Encoding.UTF8.GetString(stdout), stderr);
            var waited = notes.Select(note => note.Split('_')).ToList();
            Assert.HasCount(1, waited, $"The setup waits on the default stub, and a stub that started no property before the limit is not run again. Notes: {string.Join(", ", notes)}\n{run.Stdout}{run.Stderr}");
            Assert.AreEqual("0", waited[0][0], "Precondition: it waited on the stub that answers 0.");
            CollectionAssert.AreEquivalent(new[] { Works, Other }, run.Ids, run.Stdout + run.Stderr);
            foreach (var id in run.Ids)
            {
                Assert.AreEqual(NotProven, run.Verdict(id), $"{id}\n{run.Stdout}{run.Stderr}");
                Assert.AreEqual((1, 2), RejectionTests.Counts(run, id), id);
                CollectionAssert.AreEqual(new[] { (EngineStubs.Default, (string?)"no-result", (string?)null) }, RejectionTests.Reasons(run, id), $"{id}\n{run.Stdout}");
            }

            Assert.AreEqual(2, run.ExitCode, run.Stderr);
            AssertNoProcessLeft("Disk.Tests", root.FullName, SessionOf(run.Stdout), "after a setup that never ends was stopped");
            // 이름과 경로로 찾지 못하는 경우(dotnet exec로 띄운 앱)까지, 기다린다고 말한 프로세스를 번호로 본다.
            var processes = waited.Select(note => int.Parse(note[1], System.Globalization.CultureInfo.InvariantCulture)).ToHashSet();
            var left = System.Diagnostics.Process.GetProcesses().Where(process => processes.Contains(process.Id) && process.ProcessName is ("Disk.Tests" or "dotnet")).Select(process => process.Id).ToList();
            Assert.IsEmpty(left, "Processes that waited in their setup are left: " + string.Join(", ", left));
        }
        finally
        {
            Delete(root);
        }
    }

    // ---- 저장소를 만드는 도구 ----

    internal static void Common(string root) => File.Copy(Path.Combine(RepositoryRoot(), "global.json"), Path.Combine(root, "global.json"));

    /// <summary>
    /// 그 저장소의 앱이 패키지를 NuGet 캐시에서만 복원하게 한다. 캐시에 있어야 할 것은 이 테스트 프로젝트를 복원할 때 받는다(csproj의 PackageDownload). 빠진 것이 있으면 내려받지 않고 그 이름을 대고 실패한다.
    /// </summary>
    internal static void CacheOnly(string root)
    {
        var cache = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } given
            ? given
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        Write(root, "nuget.config", $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="local-cache" value="{cache}" />
              </packageSources>
            </configuration>
            """);
    }

    internal static string Library(string items = "", string frameworks = "<TargetFramework>net11.0</TargetFramework>") => $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            {frameworks}
            <Nullable>enable</Nullable>
            <ImplicitUsings>enable</ImplicitUsings>
          </PropertyGroup>
          <ItemGroup>
            {items}
          </ItemGroup>
        </Project>
        """;

    internal static string TestProject(string items, string frameworks = "<TargetFramework>net11.0</TargetFramework>", string properties = "")
    {
        var repo = RepositoryRoot();
        return $"""
            <Project Sdk="MSTest.Sdk/4.5.3">
              <PropertyGroup>
                {frameworks}
                {properties}
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
              </PropertyGroup>
              <ItemGroup>
                {items}
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "src", "Proofmark.csproj")}" />
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "gen", "Proofmark.Generators.csproj")}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
              </ItemGroup>
            </Project>
            """;
    }

    internal static void Write(string root, string relative, string text)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n") + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    internal static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Proofmark.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Proofmark.slnx was not found above " + AppContext.BaseDirectory);
    }

    /// <summary>
    /// 테스트 프로젝트의 출력 폴더(bin/구성/net11.0)에 있는 제품과 라이브러리 어셈블리가 그 프로젝트가 빌드한 것과 바이트까지 같다. stub이 사용자의 출력에
    /// 남지 않았다는 뜻이다. 라이브러리 프로젝트는 src/와 tests/ 아래에서 찾는다.
    /// </summary>
    static void AssertOutputIsTheBuild(string tests, string configuration, params string[] assemblies)
    {
        var output = Path.Combine(tests, "bin", configuration, "net11.0");
        var root = Path.GetFullPath(Path.Combine(tests, "..", ".."));
        foreach (var assembly in assemblies)
        {
            var project = Directory.GetDirectories(root, assembly, SearchOption.AllDirectories).Single(folder => File.Exists(Path.Combine(folder, assembly + ".csproj")));
            var built = Path.Combine(project, "bin", configuration, "net11.0", assembly + ".dll");
            Assert.AreEqual(Hash(built), Hash(Path.Combine(output, assembly + ".dll")), $"{assembly}.dll in {output} is not the one its project built ({built}).");
        }
    }

    static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>폴더 아래 모든 파일의 상대 경로와 바이트. 폴더가 없으면 빈 목록.</summary>
    static List<string> Snapshot(string folder) => Directory.Exists(folder)
        ? [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(folder, path) + "=" + Hash(path)).Order(StringComparer.Ordinal)]
        : [];
}
