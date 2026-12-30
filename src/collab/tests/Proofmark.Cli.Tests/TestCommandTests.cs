using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// Q444: 이번 실행은 proofmark test가 연다. <c>proofmark test [--results &lt;폴더&gt;] [-- &lt;dotnet test 인자&gt;]</c>는 새 세션 값을 만들어
/// PROOFMARK_SESSION으로 정한 채 <c>dotnet test</c>를 돌리고, <c>report --session &lt;그 값&gt;</c>과 똑같이 판정한다. 같은 JSON(맨 앞 "session"이 그 값)을
/// 표준 출력에 쓰고 같은 종료 코드(0, 1, 2)를 낸다. 세션 없는 report는 판정하지 않는다(SessionTests). 에이전트가 로컬에서 돌리는 고리가 지난 실행의
/// 통과를 보지 않게 하려는 것이다.
/// 초안 밖 가정(#80, Q444):
/// <list type="bullet">
/// <item>한 번의 test가 구현을 돌리고 엔진이 제품 IL로 만든 stub으로 다시 돌린다. red 기록 단계는 없고, 사용자의 테스트 프로젝트 폴더에 아무것도 쓰지 않는다.</item>
/// <item>--results가 있으면 PROOFMARK_RESULTS로 그 폴더를 정하고 그 폴더를 판정한다. 없을 때의 폴더는 구현이 정한다.</item>
/// <item>세션 값은 호출마다 새것이고 비지 않는다. 환경에 PROOFMARK_SESSION이 이미 있어도 쓰지 않는다.</item>
/// <item>dotnet test의 출력은 표준 오류로 보낸다. 표준 출력은 리포트 JSON 하나뿐이다. 실패의 재현 명령 줄도 표준 오류에 보인다.</item>
/// <item>test가 받는 인자는 --results와, 받기만 하고 아무것도 쓰지 않는 --record, --retrofit(--record와 함께만, Q475)뿐이다. 그 밖의 인자(--session, --project 포함)를 <c>--</c> 앞에 주거나, 값 없는 --results, 두 번 준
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
    /// 구현으로 한 번, 다시 한 번, 필터한 실행, --results 없는 실행을 한 저장소에서 차례로 돈다. 단계마다 dotnet test가 한 번 돈다(엔진 stub 실행은 그 안에서 돈다).
    /// 1) 구현으로 <c>test</c>: 두 property가 엔진 stub 둘(default, negative)을 모두 단언으로 거부해 증명됨이고 0이다. red 기록 단계는 없다.
    ///    세션은 작업대가 환경에 둔 세션과 다르다. 사용자의 테스트 프로젝트 폴더에 .proofmark를 만들지 않는다.
    /// 2) 다시 <c>test</c>: 판정은 같고 세션은 1)과 다르다.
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

            var first = RunCli("test", "--results", results, "--", "--project", tests);

            foreach (var id in (string[])[Sum, Zero])
            {
                Assert.AreEqual(Proven, first.Verdict(id), "One run of the implementation proves a property that rejects every engine stub.\n" + first.Stdout + first.Stderr);
                Assert.AreEqual((2, 2), RejectionTests.Counts(first, id), first.Stdout);
                Assert.IsFalse(first.Entry(id).TryGetProperty("red", out _), first.Stdout);
            }

            Assert.AreEqual(0, first.ExitCode, first.Stderr);
            var firstSession = SessionOf(first);
            Assert.AreNotEqual(Harness.Session, firstSession, "proofmark test makes its own session instead of the one in the environment.");
            Assert.IsTrue(Directory.Exists(results) && Directory.GetFiles(results).Length > 0, "proofmark test keeps the folder given with --results.");
            Assert.IsFalse(Directory.Exists(Path.Combine(tests, ".proofmark")), "proofmark test writes nothing into the test project.");

            var again = RunCli("test", "--results", results, "--", "--project", tests);

            Assert.AreEqual(Proven, again.Verdict(Sum), again.Stdout + again.Stderr);
            Assert.AreEqual(Proven, again.Verdict(Zero), again.Stdout);
            Assert.AreEqual(0, again.ExitCode, again.Stderr);
            var againSession = SessionOf(again);
            Assert.AreNotEqual(firstSession, againSession, "Every invocation opens a new session.");

            CliRun filtered = null!;
            WithVariable(SessionVariable, againSession, () =>
                filtered = RunCli("test", "--results", results, "--", "--project", tests, "--filter", "FullyQualifiedName~Sum_adds_both"));

            Assert.AreEqual(Proven, filtered.Verdict(Sum), filtered.Stdout + filtered.Stderr);
            Assert.AreEqual(NotRun, filtered.Verdict(Zero), "Zero did not run in this invocation; its pass from the last one is not evidence.\n" + filtered.Stdout);
            Assert.AreEqual(2, filtered.ExitCode, filtered.Stderr);
            Assert.AreNotEqual(againSession, SessionOf(filtered));

            var process = Alone(["test", "--", "--project", Path.Combine(tests, "Shop.Tests.csproj")], new() { ["DOTNET_HOST_PATH"] = Path.Combine(root.FullName, "no-dotnet", "dotnet") });

            Assert.AreEqual(0, process.ExitCode, process.Stdout + process.Stderr);
            Assert.AreEqual(Proven, process.Verdict(Sum), "--project may name the project file.\n" + process.Stdout);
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
    /// 2) 같은 프로젝트에서 두 <c>test</c>를 다시 빌드하지 않고 함께 돌린다(빌드는 1에서 끝났다): 세션과 결과 폴더가 서로 달라 각자 제 결과와 제 stub 실행만 판정한다.
    ///    둘 다 두 property가 stub 둘을 모두 거부해 증명됨이고 0이다. 한쪽의 stub 실행이 다른 쪽의 구현 실행으로 섞이지 않는다.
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
                foreach (var id in (string[])[Sum, Zero])
                {
                    Assert.AreEqual(Proven, run.Verdict(id), "Each concurrent run judges its own results and its own stub runs.\n" + run.Stdout + run.Stderr);
                    Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), run.Stdout);
                }

                Assert.AreEqual(0, run.ExitCode, run.Stderr);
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
    /// #143: 구현을 테스트 프로젝트 안에 둔 사용자. 빈 프로젝트에 설치해 처음 써 보는 구성이다. 엔진은 property가 든 어셈블리를 제품으로 보지 않으므로
    /// stub이 하나도 없다. 구현에서 통과해도 증명 아님이고(stub 0개 가운데 0개 거부) 2다. 표준 출력은 JSON 하나 그대로다. dotnet test가 한 번 돈다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Test_does_not_prove_an_implementation_in_the_test_project()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-test-command-");
        try
        {
            var tests = Repository.Create(root.FullName, implementationInTests: true);

            var run = RunCli("test", "--", "--project", tests);

            foreach (var id in (string[])[Sum, Zero])
            {
                Assert.AreEqual(NotProven, run.Verdict(id), "Code compiled into the test project gets no engine stub, so nothing rejects one.\n" + run.Stdout + run.Stderr);
                Assert.AreEqual((0, 0), RejectionTests.Counts(run, id), run.Stdout);
                Assert.IsEmpty(RejectionTests.NotRejected(run, id), run.Stdout);
                Assert.IsFalse(run.Entry(id).TryGetProperty("red", out _), run.Stdout);
            }

            Assert.IsFalse(run.Stdout.Contains("\"failed\"", StringComparison.Ordinal), run.Stdout);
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
    /// Q475의 스위치는 옛 명령 줄과 도구가 깨지지 않게 받기만 한다. <c>test --retrofit --record</c>는 아무것도 쓰지 않고(테스트 프로젝트에 .proofmark가 생기지
    /// 않고 리포트에 "red"가 없다) 표준 오류에 --record를 대는 "proofmark:" 줄 하나를 쓴다. 판정은 스위치 없는 실행과 같다: 둘 다 증명됨이고 0이다.
    /// dotnet test가 두 번 돈다(두 번째는 다시 빌드하지 않는다).
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Test_takes_record_and_retrofit_but_writes_nothing()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-test-command-");
        try
        {
            var tests = Repository.Create(root.FullName);

            var switched = RunCli("test", "--retrofit", "--record", "--", "--project", tests);
            var plain = TestBuilt(Directory.GetCurrentDirectory(), [], "--", "--project", tests);

            foreach (var run in (CliRun[])[switched, plain])
            {
                foreach (var id in (string[])[Sum, Zero])
                {
                    Assert.AreEqual(Proven, run.Verdict(id), run.Stdout + run.Stderr);
                    Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), run.Stdout);
                    Assert.IsFalse(run.Entry(id).TryGetProperty("red", out _), run.Stdout);
                }

                Assert.AreEqual(0, run.ExitCode, run.Stderr);
            }

            Assert.IsFalse(Directory.Exists(Path.Combine(tests, ".proofmark")), "test --record --retrofit writes no red record.");
            Assert.HasCount(1, switched.Stderr.Split('\n').Where(line => line.StartsWith("proofmark:", StringComparison.Ordinal) && line.Contains("--record", StringComparison.Ordinal)),
                "One line tells that --record writes nothing.\n" + switched.Stderr);
            Assert.IsFalse(plain.Stderr.Split('\n').Any(line => line.StartsWith("proofmark:", StringComparison.Ordinal) && line.Contains("--record", StringComparison.Ordinal)), plain.Stderr);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// test의 사용법 오류. dotnet test를 돌리기 전에 64로 끝나고 리포트를 쓰지 않는다. --record와 --retrofit은 아무것도 쓰지 않게 됐어도 옛 사용법 규칙은
    /// 그대로다: --retrofit은 report처럼 --record와 함께만, 한 번만 쓴다(Q475). <c>--</c> 뒤의 --record는 dotnet test의 것이므로 세지 않는다.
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

    /// <summary>사용법 줄은 두 명령을 모두 보인다. 아무것도 쓰지 않는 --record와 --retrofit은 사용법 줄에 보이지 않는다(초안 밖 가정).</summary>
    [TestMethod]
    public void Usage_shows_the_test_command()
    {
        var run = RunCli("frobnicate");

        Assert.AreEqual(64, run.ExitCode);
        var usage = run.Stderr.Split('\n').Where(line => line.Contains("proofmark test", StringComparison.Ordinal)).ToList();
        Assert.HasCount(1, usage, run.Stderr);
        Assert.DoesNotContain("--record", usage[0], "--record writes nothing, so the usage line does not offer it.\n" + run.Stderr);
        Assert.DoesNotContain("--retrofit", usage[0], run.Stderr);
        StringAssert.Contains(usage[0], "--results", run.Stderr);
    }

    /// <summary>
    /// 임시 폴더의 작은 사용자 저장소: src/Shop(제품)과 tests/Shop.Tests(MSTest, property 둘). 제품을 따로 두어야 엔진이 그 IL로 stub을 만든다.
    /// 두 property는 default stub(Add가 0)과 negative stub(Add가 -1)을 모두 단언으로 거부한다.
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
                </Project>
                """);
            Write(root, implementationInTests ? "tests/Shop.Tests/Order.cs" : "src/Shop/Order.cs", """
                namespace Shop;

                public static class Order
                {
                    public static int Add(int a, int b) => a + b;
                }
                """);
            Write(root, "tests/Shop.Tests/Shop.Tests.csproj", $$"""
                <Project Sdk="{{AppPackages.MSTestSdk}}">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                    <Nullable>enable</Nullable>
                    <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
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
