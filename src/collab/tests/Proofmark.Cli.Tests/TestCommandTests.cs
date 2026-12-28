using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// Q444: 이번 실행은 proofmark test가 연다. <c>proofmark test [--record [--retrofit]] [--results &lt;폴더&gt;] [-- &lt;dotnet test 인자&gt;]</c>는 새 세션 값을 만들어
/// PROOFMARK_SESSION으로 정한 채 <c>dotnet test</c>를 돌리고, <c>report --session &lt;그 값&gt;</c>과 똑같이 판정한다. 같은 JSON(맨 앞 "session"이 그 값)을
/// 표준 출력에 쓰고 같은 종료 코드(0, 1, 2)를 낸다. 세션 없는 report는 판정하지 않는다(SessionTests). 에이전트가 로컬에서 돌리는 고리가 지난 실행의
/// 통과를 보지 않게 하려는 것이다.
/// 초안 밖 가정(#80, Q444):
/// <list type="bullet">
/// <item>red 기록의 테스트 프로젝트는 <c>--</c> 뒤 dotnet test 인자의 <c>--project &lt;폴더&gt;</c>다(없으면 현재 폴더). --record는 그 폴더의 .proofmark/red/에 쓴다.</item>
/// <item>--results가 있으면 PROOFMARK_RESULTS로 그 폴더를 정하고 그 폴더를 판정한다. 없을 때의 폴더는 구현이 정한다.</item>
/// <item>세션 값은 호출마다 새것이고 비지 않는다. 환경에 PROOFMARK_SESSION이 이미 있어도 쓰지 않는다.</item>
/// <item>dotnet test의 출력은 표준 오류로 보낸다. 표준 출력은 리포트 JSON 하나뿐이다. 실패의 재현 명령 줄도 표준 오류에 보인다.</item>
/// <item>test가 받는 인자는 --record, --retrofit(--record와 함께만, Q475), --results뿐이다. 그 밖의 인자(--session, --project 포함)를 <c>--</c> 앞에 주거나, 값 없는 --results, 두 번 준
/// 인자는 dotnet test를 돌리지 않고 64다.</item>
/// </list>
/// 실제 작은 저장소(제품 프로젝트와 MSTest 테스트 프로젝트)를 임시 폴더에 만들어 진짜 dotnet test로 돌린다. 저장소의 엔진과 생성기를 프로젝트로 참조하고,
/// 저장소의 global.json(테스트 러너 Microsoft.Testing.Platform)을 옮겨 둔다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class TestCommandTests
{
    const string Sum = "Shop.Tests.Sum";
    const string Zero = "Shop.Tests.Zero";

    /// <summary>
    /// red, green, 필터한 실행, --results 없는 실행을 한 저장소에서 차례로 돈다. 단계마다 dotnet test가 한 번 돈다.
    /// 1) stub으로 <c>test --record</c>: 둘 다 단언으로 실패해 1이고, red 기록 둘을 쓴다. 재현 명령은 표준 오류에 있다.
    /// 2) 구현으로 <c>test</c>: 둘 다 증명됨이고 0이다. 세션은 1)과 다르고, 작업대가 환경에 둔 세션과도 다르다.
    /// 3) Zero를 거르는 <c>test</c>: 결과 폴더에 2)의 Zero 통과가 남아 있고 환경의 PROOFMARK_SESSION이 2)의 세션이어도, 이번 호출에서 돌지 않은 Zero는
    ///    not-run이고 2다.
    /// 4) 따로 띄운 CLI로 --results 없이 <c>test</c>: 0이고, 표준 출력의 바이트가 JSON 리포트 하나뿐이다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Test_opens_a_session_runs_the_tests_and_judges_only_that_session()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-test-command-");
        var results = Path.Combine(root.FullName, "results");
        try
        {
            var tests = Repository.Create(root.FullName);

            var red = RunCli("test", "--record", "--results", results, "--", "--project", tests, "-p:Stub=true");

            Assert.AreEqual(1, red.ExitCode, red.Stderr);
            Assert.AreEqual("failed", red.Verdict(Sum), red.Stdout);
            Assert.AreEqual("failed", red.Verdict(Zero), red.Stdout);
            var redSession = SessionOf(red);
            StringAssert.Contains(red.Stderr, "Replay: dotnet test -e PROOFMARK_REPLAY=", "The output of dotnet test goes to the standard error.");
            Assert.HasCount(2, Directory.GetFiles(Path.Combine(tests, ".proofmark", "red")), "test --record writes a red record per refuted property into the --project folder.");

            var green = RunCli("test", "--results", results, "--", "--project", tests);

            Assert.AreEqual(Proven, green.Verdict(Sum), green.Stdout + green.Stderr);
            Assert.AreEqual(Proven, green.Verdict(Zero), green.Stdout);
            Assert.AreEqual(0, green.ExitCode, green.Stderr);
            var greenSession = SessionOf(green);
            Assert.AreNotEqual(redSession, greenSession, "Every invocation opens a new session.");
            Assert.AreNotEqual(Harness.Session, greenSession, "proofmark test makes its own session instead of the one in the environment.");
            Assert.IsTrue(Directory.Exists(results) && Directory.GetFiles(results).Length > 0, "proofmark test keeps the folder given with --results.");

            CliRun filtered = null!;
            WithVariable(SessionVariable, greenSession, () =>
                filtered = RunCli("test", "--results", results, "--", "--project", tests, "--filter", "FullyQualifiedName~Sum_adds_both"));

            Assert.AreEqual(Proven, filtered.Verdict(Sum), filtered.Stdout + filtered.Stderr);
            Assert.AreEqual(NotRun, filtered.Verdict(Zero), "Zero did not run in this invocation; its pass from the last one is not evidence.\n" + filtered.Stdout);
            Assert.AreEqual(2, filtered.ExitCode, filtered.Stderr);
            Assert.AreNotEqual(greenSession, SessionOf(filtered));

            var process = Alone(["test", "--", "--project", Path.Combine(tests, "Shop.Tests.csproj")], new() { ["DOTNET_HOST_PATH"] = Path.Combine(root.FullName, "no-dotnet", "dotnet") });

            Assert.AreEqual(0, process.ExitCode, process.Stdout + process.Stderr);
            Assert.AreEqual(Proven, process.Verdict(Sum), "--project may name the project file; the red records live in its folder.\n" + process.Stdout);
            Assert.AreEqual(Proven, process.Verdict(Zero), process.Stdout);
            AssertNoFolderLeft(process);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 공격(#80, Q444): 이번 실행이 증거를 내지 못하는 끝. 단계마다 dotnet test가 한 번 돈다(4는 두 번 함께).
    /// 1) 필터가 아무 테스트도 고르지 않은 <c>test</c>: 0이 아니고(돌지 않은 property는 증거가 아니다) 2다. 결과 폴더를 남기지 않는다.
    /// 2) 같은 프로젝트에서 두 <c>test</c>를 다시 빌드하지 않고 함께 돌린다(빌드는 1에서 끝났다): 세션과 결과 폴더가 서로 달라 각자 제 결과만 판정한다. 둘 다 돌린 property가
    ///    not-run이 아니고(red 기록이 없어 증명 아님) 2다.
    /// 3) 테스트 프로젝트가 빌드되지 않는 <c>test --results</c>: 1이다. 주어진 폴더와 그 안의 파일은 그대로 둔다.
    /// 4) 같은 빌드 실패에서 --results 없는 <c>test</c>: 1이고, 결과 폴더를 남기지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Test_without_evidence_does_not_pass_and_leaves_no_temporary_folder()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-test-command-");
        try
        {
            var tests = Repository.Create(root.FullName);

            var nothing = Alone(["test", "--", "--project", tests, "--filter", "FullyQualifiedName~No_such_test"]);

            Assert.AreEqual(2, nothing.ExitCode, nothing.Stdout + nothing.Stderr);
            Assert.IsFalse(nothing.Stdout.Contains("\"" + Proven + "\"", StringComparison.Ordinal), nothing.Stdout);
            AssertNoFolderLeft(nothing);

            var together = Task.WhenAll(
                Task.Run(() => Concurrent(tests)),
                Task.Run(() => Concurrent(tests))).GetAwaiter().GetResult();

            foreach (var run in together)
            {
                Assert.AreEqual(NotProven, run.Verdict(Sum), "Each concurrent run judges its own results.\n" + run.Stdout + run.Stderr);
                Assert.AreEqual(NotProven, run.Verdict(Zero), run.Stdout);
                Assert.AreEqual(2, run.ExitCode, run.Stderr);
                AssertNoFolderLeft(run);
            }

            Assert.AreNotEqual(SessionOf(together[0]), SessionOf(together[1]));

            File.WriteAllText(Path.Combine(tests, "Broken.cs"), "namespace Shop.Tests; this does not compile\n");
            var kept = Path.Combine(root.FullName, "kept");
            Directory.CreateDirectory(kept);
            var sentinel = Path.Combine(kept, "mine.txt");
            File.WriteAllText(sentinel, "not Proofmark's");

            var given = Alone(["test", "--results", kept, "--", "--project", tests]);

            Assert.AreEqual(1, given.ExitCode, "A test project that does not build fails the run.\n" + given.Stdout + given.Stderr);
            Assert.IsTrue(File.Exists(sentinel), "proofmark test leaves the folder given with --results and its files alone.");

            var unbuilt = Alone(["test", "--", "--project", tests]);

            Assert.AreEqual(1, unbuilt.ExitCode, unbuilt.Stdout + unbuilt.Stderr);
            AssertNoFolderLeft(unbuilt);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// #143: 구현을 테스트 프로젝트 안에 둔 사용자. 빈 프로젝트에 설치해 처음 써 보는 구성이다. stub으로 <c>test --record</c>한 뒤 구현하면 기록이 무효가
    /// 되고, <c>test</c>도 report와 같은 안내를 한다. dotnet test의 출력이 섞여도 안내는 한 번이고, 표준 출력은 JSON 하나 그대로다. dotnet test가 두 번 돈다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Test_explains_an_outdated_red_when_the_implementation_is_in_the_test_project()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-test-command-");
        try
        {
            var tests = Repository.Create(root.FullName, implementationInTests: true);
            var red = RunCli("test", "--record", "--", "--project", tests, "-p:Stub=true");
            Assert.AreEqual(1, red.ExitCode, red.Stderr);
            Assert.HasCount(2, Directory.GetFiles(Path.Combine(tests, ".proofmark", "red")), red.Stderr);

            var run = RunCli("test", "--", "--project", tests);

            foreach (var id in (string[])[Sum, Zero])
            {
                Assert.AreEqual(NotProven, run.Verdict(id), run.Stdout + run.Stderr);
                Assert.AreEqual("outdated", run.Entry(id).GetProperty("red").GetString(), run.Stdout);
            }

            RedAdvice.AssertOutdated(run);
            Assert.IsEmpty(RedAdvice.Missing(run), run.Stderr);
            Assert.AreEqual(2, run.ExitCode, run.Stderr);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 따로 띄운 CLI. 작업대가 환경에 둔 세션과 결과 폴더를 지운다. <paramref name="environment"/>의 값을 더 정한다. 표준 출력은 바이트 그대로 UTF-8로 읽는다.
    /// </summary>
    static CliRun Alone(string[] args, Dictionary<string, string?>? environment = null)
    {
        Dictionary<string, string?> variables = new(environment ?? []) { [SessionVariable] = null, [ResultsVariable] = null };
        var (exitCode, stdout, stderr) = CliProcess(args, variables);
        return new CliRun(exitCode, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(stdout), stderr);
    }

    /// <summary>
    /// 이미 빌드한 프로젝트를 다시 빌드하지 않고 돌린다(<see cref="HarnessEntry.TestBuilt"/>, #188). 둘을 함께 돌리므로 환경 변수를 바꾸지 않는다. 작업대가
    /// 환경에 둔 세션은 test가 제 것으로 바꾼다.
    /// </summary>
    static CliRun Concurrent(string tests)
    {
        using var stdout = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        using var stderr = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        var exitCode = HarnessEntry.TestBuilt(["--", "--project", tests], stdout, stderr);
        return new(exitCode, stdout.ToString(), stderr.ToString());
    }

    /// <summary>--results 없이 돈 test는 제 세션의 결과 폴더를 남기지 않는다(임시 폴더에 그 세션 값이 든 폴더가 없다).</summary>
    static void AssertNoFolderLeft(CliRun run)
    {
        var session = SessionOf(run);
        var left = Directory.GetDirectories(Path.GetTempPath(), "*" + session + "*");
        Assert.IsEmpty(left, "proofmark test without --results leaves no results folder behind: " + string.Join(", ", left));
    }

    static string SessionOf(CliRun run)
    {
        var session = run.Root.GetProperty("session");
        Assert.AreEqual(System.Text.Json.JsonValueKind.String, session.ValueKind, run.Stdout);
        Assert.IsFalse(string.IsNullOrWhiteSpace(session.GetString()), run.Stdout);
        return session.GetString()!;
    }

    /// <summary>
    /// Q475: 이미 구현한 뒤 stub으로 되돌려 얻은 red를 test도 retrofit으로 기록한다. report와 같이 스위치의 순서는 상관없다. 기록에는 "retrofit": true가,
    /// 구현한 뒤의 리포트에는 "red": "retrofit"이 나온다. dotnet test가 두 번 돈다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Test_records_a_retrofit_red()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-test-command-");
        try
        {
            var tests = Repository.Create(root.FullName);

            var red = RunCli("test", "--retrofit", "--record", "--", "--project", tests, "-p:Stub=true");

            Assert.AreEqual(1, red.ExitCode, red.Stderr);
            var records = Directory.GetFiles(Path.Combine(tests, ".proofmark", "red"));
            Assert.HasCount(2, records, red.Stderr);
            foreach (var file in records)
            {
                using var record = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(file));
                Assert.IsTrue(record.RootElement.TryGetProperty("retrofit", out var mark) && mark.ValueKind == System.Text.Json.JsonValueKind.True, File.ReadAllText(file));
            }

            var green = RunCli("test", "--", "--project", tests);

            foreach (var id in (string[])[Sum, Zero])
            {
                Assert.AreEqual(Proven, green.Verdict(id), green.Stdout + green.Stderr);
                Assert.AreEqual("retrofit", green.Entry(id).GetProperty("red").GetString(), green.Stdout);
            }

            Assert.AreEqual(0, green.ExitCode, green.Stderr);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// test의 사용법 오류. dotnet test를 돌리기 전에 64로 끝나고 리포트를 쓰지 않는다. --retrofit은 report처럼 --record와 함께만, 한 번만 쓴다(Q475).
    /// <c>--</c> 뒤의 --record는 dotnet test의 것이므로 세지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("test", "--results")]
    [DataRow("test", "--results", "")]
    [DataRow("test", "--results", "a", "--results", "b")]
    [DataRow("test", "--record", "--record")]
    [DataRow("test", "--frobnicate")]
    [DataRow("test", "--session", "s")]
    [DataRow("test", "--project", "tests/Shop.Tests")]
    [DataRow("test", "--results", "--", "--project", "p")]
    [DataRow("test", "--retrofit")]
    [DataRow("test", "--retrofit", "--results", "a")]
    [DataRow("test", "--record", "--retrofit", "--retrofit")]
    [DataRow("test", "--retrofit", "--", "--record")]
    public void Test_usage_errors_exit_64(params string[] args)
    {
        var run = RunCli(args);

        Assert.AreEqual(64, run.ExitCode, run.Stderr);
        Assert.AreEqual(string.Empty, run.Stdout);
        Assert.IsFalse(string.IsNullOrWhiteSpace(run.Stderr));
        Assert.DoesNotContain("proofmark: session", run.Stderr, "A usage error ends before a session opens and dotnet test runs.");
    }

    /// <summary>사용법 줄은 두 명령을 모두 보인다. test의 줄도 --retrofit을 보인다(Q475).</summary>
    [TestMethod]
    public void Usage_shows_the_test_command()
    {
        var run = RunCli("frobnicate");

        Assert.AreEqual(64, run.ExitCode);
        var usage = run.Stderr.Split('\n').Where(line => line.Contains("proofmark test", StringComparison.Ordinal)).ToList();
        Assert.HasCount(1, usage, run.Stderr);
        StringAssert.Contains(usage[0], "--record");
        StringAssert.Contains(usage[0], "--retrofit", "proofmark test takes --retrofit with --record.\n" + run.Stderr);
    }

    /// <summary>
    /// 임시 폴더의 작은 사용자 저장소: src/Shop(제품, -p:Stub=true면 stub)과 tests/Shop.Tests(MSTest, property 둘). 제품을 따로 두어야 stub에서 구현으로
    /// 바꿔도 property의 코드 해시가 그대로라 red 기록이 이어진다.
    /// </summary>
    internal static class Repository
    {
        /// <summary>
        /// 저장소를 만들고 테스트 프로젝트 폴더를 돌려준다. <paramref name="implementationInTests"/>면 제품 프로젝트 없이 Order.cs를 테스트 프로젝트에 둔다(#143).
        /// </summary>
        public static string Create(string root, bool implementationInTests = false)
        {
            var repo = RepositoryRoot();
            File.Copy(Path.Combine(repo, "global.json"), Path.Combine(root, "global.json"));
            if (!implementationInTests) Write(root, "src/Shop/Shop.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                    <Nullable>enable</Nullable>
                  </PropertyGroup>
                  <PropertyGroup Condition="'$(Stub)' == 'true'">
                    <DefineConstants>$(DefineConstants);STUB</DefineConstants>
                  </PropertyGroup>
                </Project>
                """);
            Write(root, implementationInTests ? "tests/Shop.Tests/Order.cs" : "src/Shop/Order.cs", """
                namespace Shop;

                public static class Order
                {
                #if STUB
                    public static int Add(int a, int b) => 0;
                #else
                    public static int Add(int a, int b) => a + b;
                #endif
                }
                """);
            Write(root, "tests/Shop.Tests/Shop.Tests.csproj", $$"""
                <Project Sdk="MSTest.Sdk/4.5.3">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                    <Nullable>enable</Nullable>
                    <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
                  </PropertyGroup>
                  <PropertyGroup Condition="'$(Stub)' == 'true'">
                    <DefineConstants>$(DefineConstants);STUB</DefineConstants>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="../../src/Shop/Shop.csproj" Condition="Exists('../../src/Shop/Shop.csproj')" />
                    <ProjectReference Include="{{Path.Combine(repo, "src", "engine", "src", "Proofmark.csproj")}}" />
                    <ProjectReference Include="{{Path.Combine(repo, "src", "engine", "gen", "Proofmark.Generators.csproj")}}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
                  </ItemGroup>
                </Project>
                """);
            Write(root, "tests/Shop.Tests/OrderProperties.cs", """
                using Microsoft.VisualStudio.TestTools.UnitTesting;
                using Proofmark;
                using Shop;

                namespace Shop.Tests;

                [TestClass]
                public sealed class OrderProperties
                {
                    [TestMethod, Proposition(Id = "Shop.Tests.Sum")]
                    public void Sum_adds_both() =>
                        Prop.Check(d =>
                        {
                            var a = d.Draw(Gen.Int(1, 100));
                            var b = d.Draw(Gen.Int(1, 100));
                            Assert.AreEqual(a + b, Order.Add(a, b));
                        });

                    [TestMethod, Proposition(Id = "Shop.Tests.Zero")]
                    public void Adding_zero_keeps_the_value() =>
                        Prop.Check(d =>
                        {
                            var a = d.Draw(Gen.Int(1, 100));
                            Assert.AreEqual(a, Order.Add(a, 0));
                        });
                }
                """);
            return Path.Combine(root, "tests", "Shop.Tests");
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
}
