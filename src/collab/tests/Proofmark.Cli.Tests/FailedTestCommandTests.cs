using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #182: property는 통과했는데 테스트 프레임워크가 그 property를 부른 테스트를 실패로 본 실행. 그 property는 증명됨이 되지 않고, 리포트가 그 까닭을 알린다.
/// 다른 테스트의 실패는 통과한 property의 판정을 바꾸지 않는다. MSTest, NUnit, xUnit v3, TUnit의 실제 저장소를 임시 폴더에 만들어 진짜
/// <c>proofmark test</c>로 한 번씩 돌리고, 아래 세 테스트가 그 한 번의 결과를 나눠 본다.
/// 까닭을 가르려고 나눴다. 엔진 stub의 판정(#226)이 아직 없으면 <see cref="Report_tells_that_the_test_failed"/>만 #182 때문에 실패한다. 나머지 둘은 stub의
/// 수부터 보므로 #226 때문에 실패하고, #226이 들어온 뒤에야 #182를 잰다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>통과했지만 테스트가 실패한 property의 판정은 새 이름이 아니라 "not-proven"이다. 항목에 "test": "failed"가 붙고, "stubs"는 통과한 다른 항목처럼 그대로 있다.
/// 구현 실행의 테스트가 실패하지 않은 항목에는 "test"가 없다.</item>
/// <item>표준 오류에 "proofmark:"로 시작하고 그 ID와 passed, failed가 든 줄이 property마다 있다.</item>
/// <item>[Proposition]이 테스트 메서드가 아니라 테스트가 부르는 메서드에 있어도 같다. 그런 property를 테스트 여럿(행이 있는 테스트의 행마다)이 부르면 그 가운데
/// 하나만 실패해도 증명됨이 아니다.</item>
/// <item>stub 실행에서만 실패한 테스트(정리 코드의 실패 포함)는 세지 않는다.</item>
/// </list>
/// 실패를 어떻게 알아내는지는 정하지 않는다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FailedTestCommandTests
{
    const string MSTest = "MSTest";
    const string NUnit = "NUnit";
    const string XUnit = "xUnit v3";
    const string TUnit = "TUnit";

    // property는 통과하고 테스트는 실패한다.
    const string After = "Shop.Tests.After";
    const string OtherThread = "Shop.Tests.OtherThread";
    const string Cleanup = "Shop.Tests.Cleanup";
    const string Rows = "Shop.Tests.Rows";
    const string Shared = "Shop.Tests.Shared";

    // 테스트도 통과한다.
    const string Sum = "Shop.Tests.Sum";
    const string StubCleanup = "Shop.Tests.StubCleanup";

    // property가 실패한다.
    const string Wrong = "Shop.Tests.Wrong";

    static readonly string[] InFailedTests = [After, OtherThread, Cleanup, Rows, Shared];
    static readonly string[] InPassedTests = [Sum, StubCleanup];

    /// <summary>실패해야 하는 테스트의 메서드 이름. dotnet test는 실패한 테스트만 이름을 댄다.</summary>
    static readonly string[] FailedMethods =
        ["Assertion_after_the_property", "Assertion_on_a_thread_started_before", "Cleanup_fails", "One_row_fails", "Calls_a_shared_property", "Property_is_wrong"];

    /// <summary>
    /// 완료 조건 2와 4: 리포트의 항목("test": "failed")과 표준 오류의 한 줄이, property는 통과했지만 테스트가 실패했다고 알린다. 테스트가 통과한 property에는
    /// 붙지 않는다: 같은 클래스의 다른 테스트가 실패했거나, 다른 클래스의 이름이 같은 테스트가 실패했거나, stub 실행에서만 실패했어도 그렇다.
    /// </summary>
    [TestMethod]
    [DataRow(MSTest)]
    [DataRow(NUnit)]
    [DataRow(XUnit)]
    [DataRow(TUnit)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Report_tells_that_the_test_failed(string framework)
    {
        var run = RunOf(framework);

        List<string> untold = [];
        foreach (var id in InFailedTests)
        {
            if (!(run.Entry(id).TryGetProperty("test", out var test) && test.ValueKind == System.Text.Json.JsonValueKind.String && test.GetString() == "failed")) untold.Add(id + ": no \"test\": \"failed\" in its entry");
            if (!Lines(run, id).Any()) untold.Add(id + ": no line on the standard error");
        }

        Assert.IsEmpty(untold, $"{framework}: the property passed but its test failed, and the report does not tell:\n{string.Join("\n", untold)}\n{run.Stdout}\n{run.Stderr}");
        foreach (var id in InPassedTests)
        {
            Assert.IsFalse(run.Entry(id).TryGetProperty("test", out _), $"{framework}: the test of {id} passed.\n{run.Stdout}");
            Assert.IsEmpty(Lines(run, id), $"{framework}: the test of {id} passed.\n{run.Stderr}");
        }

        static IEnumerable<string> Lines(CliRun run, string id) => run.Stderr.Split('\n').Where(line =>
            line.StartsWith("proofmark:", StringComparison.Ordinal) && line.Contains(id, StringComparison.Ordinal)
            && line.Contains("passed", StringComparison.Ordinal) && line.Contains("failed", StringComparison.Ordinal));
    }

    /// <summary>
    /// 완료 조건 1과 4: 테스트가 실패한 property는 stub을 모두 거부했어도 증명 아님이다. 거부한 수(2개 가운데 2개)를 먼저 보아, 증명되지 않은 까닭이 테스트의
    /// 실패뿐임을 확인한다. property 자신의 실패는 "failed" 그대로다.
    /// </summary>
    [TestMethod]
    [DataRow(MSTest)]
    [DataRow(NUnit)]
    [DataRow(XUnit)]
    [DataRow(TUnit)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Property_of_a_failed_test_is_not_proven(string framework)
    {
        var run = RunOf(framework);

        foreach (var id in InFailedTests)
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), $"Precondition (#226), {framework}: {id} rejects every engine stub, so only its failed test can keep it from being proven.");
        CollectionAssert.AreEqual(InFailedTests, InFailedTests.Where(id => run.Verdict(id) == NotProven).ToArray(), $"{framework}: a property whose test failed is not proven.\n{run.Stdout}");
        Assert.AreEqual("failed", run.Verdict(Wrong), run.Stdout);
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
    }

    /// <summary>
    /// 완료 조건 3과 4: 다른 테스트만 실패한 property의 판정은 그대로 증명됨이다. Sum은 실패한 테스트와 같은 클래스에 있고, 다른 클래스에 이름이 같은 실패한
    /// 테스트가 있다. StubCleanup의 정리 코드는 stub 실행에서만 실패한다. 종료 코드는 다른 테스트의 실패 때문에 1이다.
    /// </summary>
    [TestMethod]
    [DataRow(MSTest)]
    [DataRow(NUnit)]
    [DataRow(XUnit)]
    [DataRow(TUnit)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Other_failed_tests_leave_the_verdict(string framework)
    {
        var run = RunOf(framework);

        foreach (var id in InPassedTests)
        {
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), $"Precondition (#226), {framework}: {id} rejects every engine stub.");
            Assert.AreEqual(Proven, run.Verdict(id), $"{framework}: only other tests failed.\n{run.Stdout}\n{run.Stderr}");
        }

        Assert.AreEqual(1, run.ExitCode, run.Stderr);
    }

    // ---- 프레임워크마다 한 번만 돌린 결과 ----

    static readonly Dictionary<string, Lazy<CliRun>> Runs = Frameworks().ToDictionary(f => f.Name, f => new Lazy<CliRun>(() => Execute(f)), StringComparer.Ordinal);

    /// <summary>그 프레임워크의 저장소를 돌린 결과. 모든 property가 돌았고 실패해야 할 테스트가 실패했음을 먼저 확인한다.</summary>
    static CliRun RunOf(string framework)
    {
        var run = Runs[framework].Value;
        CollectionAssert.AreEquivalent((string[])[.. InFailedTests, .. InPassedTests, Wrong], run.Ids, $"Precondition: {framework} ran every property.\n{run.Stdout}\n{run.Stderr}");
        foreach (var id in (string[])[.. InFailedTests, .. InPassedTests])
            Assert.IsTrue(run.Verdict(id) is Proven or NotProven, $"Precondition: {id} itself passed on {framework}.\n{run.Stdout}\n{run.Stderr}");
        foreach (var method in FailedMethods)
            StringAssert.Contains(run.Stderr, method, $"Precondition: {framework} saw {method} fail.");
        return run;
    }

    static CliRun Execute(Framework framework)
    {
        var root = Directory.CreateTempSubdirectory("proofmark-failed-tests-");
        try
        {
            return RunCli("test", "--", "--project", Repository(root.FullName, framework));
        }
        finally
        {
            Delete(root);
        }
    }

    // ---- 저장소: 프레임워크마다 다른 곳만 바꾼 같은 테스트 ----

    /// <summary>
    /// 프레임워크마다 다른 곳. <paramref name="Rows"/>는 행 1과 2를 주는 특성, <paramref name="Clean"/>은 정리 메서드의 선언, <paramref name="CleanBase"/>는 그 메서드에 필요한
    /// 기반, <paramref name="Equal"/>은 단언하는 도우미의 본문이다. <paramref name="Swallow"/>가 있으면 다른 스레드의 단언 예외를 삼킨다: NUnit은 예외를 삼켜도
    /// 문맥에 적힌 실패로 테스트를 실패시킨다(Q462).
    /// </summary>
    sealed record Framework(string Name, string Sdk, string Properties, string Packages, string Using, string Suite, string Test, string Rows, string Clean, string CleanBase, string Equal, string Swallow = "");

    static Framework[] Frameworks() =>
    [
        new(MSTest, "MSTest.Sdk/4.5.3", "", "", "Microsoft.VisualStudio.TestTools.UnitTesting", "[TestClass]", "[TestMethod]", "[TestMethod, DataRow(1), DataRow(2)]",
            "[TestCleanup] public async Task Clean()", "", "{ Assert.AreEqual(expected, actual); return Task.CompletedTask; }"),
        new(NUnit, "Microsoft.NET.Sdk", "<OutputType>Exe</OutputType><EnableNUnitRunner>true</EnableNUnitRunner>",
            """<PackageReference Include="NUnit" Version="4.6.1" /><PackageReference Include="NUnit3TestAdapter" Version="6.4.0" />""",
            "NUnit.Framework", "[TestFixture]", "[Test]", "[TestCase(1), TestCase(2)]",
            "[TearDown] public async Task Clean()", "", "{ Assert.That(actual, Is.EqualTo(expected)); return Task.CompletedTask; }", "catch (AssertionException) { }"),
        new(XUnit, "Microsoft.NET.Sdk", "<OutputType>Exe</OutputType>", """<PackageReference Include="xunit.v3" Version="4.0.2" />""",
            "Xunit", "", "[Fact]", "[Theory, InlineData(1), InlineData(2)]",
            "public async ValueTask DisposeAsync()", " : IAsyncDisposable", "{ Assert.Equal(expected, actual); return Task.CompletedTask; }"),
        new(TUnit, "Microsoft.NET.Sdk", "<OutputType>Exe</OutputType>", """<PackageReference Include="TUnit" Version="1.90.3" />""",
            "TUnit.Core", "", "[Test]", "[Test, Arguments(1), Arguments(2)]",
            "[After(HookType.Test)] public async Task Clean()", "", "=> TUnitEqual(expected, actual);\n\n    static async Task TUnitEqual(int expected, int actual) => await Assert.That(actual).IsEqualTo(expected);"),
    ];

    /// <summary>src/Shop(제품)과 tests/Shop.Tests를 만들고 테스트 프로젝트 폴더를 돌려준다. 모든 property는 default와 negative stub을 단언으로 거부한다.</summary>
    static string Repository(string root, Framework framework)
    {
        var repo = RepositoryRoot();
        File.Copy(Path.Combine(repo, "global.json"), Path.Combine(root, "global.json"));
        Write(root, "src/Shop/Shop.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <Nullable>enable</Nullable>
              </PropertyGroup>
            </Project>
            """);
        Write(root, "src/Shop/Order.cs", """
            namespace Shop;

            public static class Order
            {
                public static int Add(int a, int b) => a + b;
            }
            """);
        Write(root, "tests/Shop.Tests/Shop.Tests.csproj", $"""
            <Project Sdk="{framework.Sdk}">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
                {framework.Properties}
              </PropertyGroup>
              <ItemGroup>
                {framework.Packages}
                <ProjectReference Include="../../src/Shop/Shop.csproj" />
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "src", "Proofmark.csproj")}" />
                <ProjectReference Include="{Path.Combine(repo, "src", "engine", "gen", "Proofmark.Generators.csproj")}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
              </ItemGroup>
            </Project>
            """);
        Write(root, "tests/Shop.Tests/OrderProperties.cs", Tests
            .Replace("$USING$", framework.Using, StringComparison.Ordinal)
            .Replace("$SUITE$", framework.Suite, StringComparison.Ordinal)
            .Replace("$TEST$", framework.Test, StringComparison.Ordinal)
            .Replace("$ROWS$", framework.Rows, StringComparison.Ordinal)
            .Replace("$CLEAN$", framework.Clean, StringComparison.Ordinal)
            .Replace("$CLEANBASE$", framework.CleanBase, StringComparison.Ordinal)
            .Replace("$EQUAL$", framework.Equal, StringComparison.Ordinal)
            .Replace("$SWALLOW$", framework.Swallow, StringComparison.Ordinal));
        return Path.Combine(root, "tests", "Shop.Tests");
    }

    const string Tests = """
        using $USING$;
        using Proofmark;
        using Shop;

        namespace Shop.Tests;

        public static class Expect
        {
            public static Task Equal(int expected, int actual) $EQUAL$
        }

        $SUITE$
        public sealed class OrderProperties
        {
            $TEST$
            [Proposition(Id = "Shop.Tests.Sum")]
            public async Task Sum_adds_both() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                await Expect.Equal(a + b, Order.Add(a, b));
            });

            $TEST$
            [Proposition(Id = "Shop.Tests.After")]
            public async Task Assertion_after_the_property()
            {
                await Prop.CheckAsync(async (d, token) =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    await Expect.Equal(a + 1, Order.Add(a, 1));
                });
                await Expect.Equal(5, Order.Add(2, 2));
            }

            // 단언하는 작업은 property보다 먼저 시작하고, 단언은 property가 도는 동안 실패한다.
            $TEST$
            [Proposition(Id = "Shop.Tests.OtherThread")]
            public async Task Assertion_on_a_thread_started_before()
            {
                var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var asserted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var other = Task.Run(async () =>
                {
                    await running.Task;
                    try { await Expect.Equal(5, 4); }
                    $SWALLOW$
                    finally { asserted.SetResult(); }
                });
                await Prop.CheckAsync(async (d, token) =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    running.TrySetResult();
                    await asserted.Task;
                    await Expect.Equal(a + 2, Order.Add(a, 2));
                });
                await other;
            }

            // 행 1의 테스트만 실패한다. 행 2의 통과가 그것을 가리지 않는다.
            $ROWS$
            public async Task One_row_fails(int row)
            {
                await SharedProperties.Rows();
                await Expect.Equal(2, row);
            }

            $TEST$
            public async Task Calls_a_shared_property()
            {
                await SharedProperties.Holds();
                await Expect.Equal(5, 4);
            }

            $TEST$
            [Proposition(Id = "Shop.Tests.Wrong")]
            public async Task Property_is_wrong() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                await Expect.Equal(a, Order.Add(a, 1));
            });
        }

        // 테스트 메서드가 아닌 메서드의 property. 실패한 테스트가 부른다.
        public static class SharedProperties
        {
            [Proposition(Id = "Shop.Tests.Rows")]
            public static async Task Rows() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                await Expect.Equal(a + 3, Order.Add(a, 3));
            });

            [Proposition(Id = "Shop.Tests.Shared")]
            public static async Task Holds() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                await Expect.Equal(a + 4, Order.Add(a, 4));
            });
        }

        $SUITE$
        public sealed class CleanupProperties$CLEANBASE$
        {
            $CLEAN$ => await Expect.Equal(5, 4);

            $TEST$
            [Proposition(Id = "Shop.Tests.Cleanup")]
            public async Task Cleanup_fails() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                await Expect.Equal(a + 5, Order.Add(a, 5));
            });
        }

        // 정리 코드는 stub에서만 실패한다.
        $SUITE$
        public sealed class StubCleanupProperties$CLEANBASE$
        {
            $CLEAN$ => await Expect.Equal(2, Order.Add(1, 1));

            $TEST$
            [Proposition(Id = "Shop.Tests.StubCleanup")]
            public async Task Cleanup_fails_only_on_a_stub() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                await Expect.Equal(a + 6, Order.Add(a, 6));
            });
        }

        // property가 없는 테스트. 메서드 이름이 Sum의 것과 같다.
        $SUITE$
        public sealed class PlainTests
        {
            $TEST$
            public async Task Sum_adds_both() => await Expect.Equal(5, 4);
        }
        """;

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
