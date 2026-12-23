using System.Diagnostics;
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

    /// <summary>Sum이 stub 위에서 돌면 이 폴더에 제 프로세스 ID의 파일을 만든다. stub 실행에 쓴 테스트 호스트의 수를 센다.</summary>
    const string HostsVariable = "SHOP_STUB_HOSTS";

    /// <summary>
    /// stub 없이, red 기록 없이 구현을 한 번 돌린다. 판정마다 엔진이 stub(default, negative)을 만들어 다시 돌리므로:
    /// <list type="bullet">
    /// <item>두 stub을 모두 단언으로 거부한 property는 처음 돌린 그 실행에서 증명됨이고 2개 가운데 2개를 거부했다(Sum, UsesFile).</item>
    /// <item>테스트 프로젝트가 직접 참조하지 않은 제품 어셈블리(Shop.Pricing)도 stub이 된다. Basket의 생성자는 Shop.Domain에 있고 Shop.Pricing을 부른다.</item>
    /// <item>0에서도 참인 property(NonNegative)는 default를 거부하지 못해 증명 아님이고, 리포트가 default를 이름으로 댄다. 사람이라면 -1 stub을 골랐을 경우다.</item>
    /// <item>제품에 닿지 않는 property(OwnArithmetic), 배포한 파일이 있는지만 단언하는 property(DeployedFile, #191), stub의 빈 문자열에 준비 코드가 던지는
    /// property(SetupThrows), 테스트 프로젝트 안의 구현을 부르는 property(Inside, #143)는 아무 stub도 거부하지 못한다. 리포트와 표준 오류는 까닭을 가른다:
    /// SetupThrows는 단언 전에 FormatException으로 끝났고(threw), 나머지는 stub에서 통과했다(passed).</item>
    /// <item>stub이 둘이어도 이 테스트 앱에 더 띄운 테스트 호스트는 하나다(비용). 그래도 stub마다 따로 판정한다: 앞 stub의 답을 정적 필드에 담아 두는
    /// property(Cached)는 default만 거부하고 negative는 거부하지 못한다. 앞 stub의 값이 남아 negative도 "거부"하면 틀린 증명됨이 나온다.</item>
    /// <item>배포한 파일을 읽어 쓰는 property(UsesFile)는 stub 실행에서도 그 파일을 본다. 못 보면 없는 파일의 예외라 거부가 아니고, 올바른 사용자가 막힌다.</item>
    /// <item>커밋한 옛 red 기록(NonNegative의 것)은 증명하지 않고, --record는 아무것도 쓰지 않는다. 판정은 --record가 있든 없든, 다시 돌려도 같다.</item>
    /// <item>사용자의 빌드 출력에 있는 제품 어셈블리는 바이트 그대로다.</item>
    /// </list>
    /// dotnet test가 두 번 돈다(둘째는 --no-build).
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Engine_stubs_judge_one_run_of_the_implementation()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-engine-stubs-");
        try
        {
            var tests = Shop(root.FullName);
            var red = Path.Combine(tests, ".proofmark", "red");
            Directory.CreateDirectory(red);
            File.WriteAllText(Path.Combine(red, ResultFormat.Stem(NonNegative) + ResultFormat.RedSuffix),
                $$"""{"format": 1, "id": "{{NonNegative}}", "codeHash": "0123456789abcdef", "replay": "pm1-planted"}""" + "\n");
            var planted = Snapshot(Path.Combine(tests, ".proofmark"));

            var hosts = Directory.CreateDirectory(Path.Combine(root.FullName, "stub-hosts"));
            CliRun first = null!;
            WithVariable(HostsVariable, hosts.FullName, () => first = RunCli("test", "--record", "--", "--project", tests));

            CollectionAssert.AreEquivalent(new[] { Sum, Basket, NonNegative, Own, DeployedFile, UsesFile, SetupThrows, Inside, Cached }, first.Ids, first.Stdout + first.Stderr);
            Assert.AreEqual(2, first.ExitCode, first.Stdout + first.Stderr);
            foreach (var id in (string[])[Sum, Basket, UsesFile])
            {
                Assert.AreEqual(Proven, first.Verdict(id), $"{id}\n{first.Stdout}\n{first.Stderr}");
                Assert.AreEqual((2, 2), RejectionTests.Counts(first, id), id);
            }

            Assert.AreEqual(NotProven, first.Verdict(NonNegative), first.Stdout);
            Assert.AreEqual((1, 2), RejectionTests.Counts(first, NonNegative));
            CollectionAssert.AreEqual(new[] { EngineStubs.Default }, RejectionTests.NotRejected(first, NonNegative).Select(n => n.Stub).ToArray(), first.Stdout);
            RejectionTests.AssertPassedThere(first, NonNegative, EngineStubs.Default);
            foreach (var id in (string[])[Own, DeployedFile, SetupThrows, Inside])
            {
                Assert.AreEqual(NotProven, first.Verdict(id), $"{id}\n{first.Stdout}");
                Assert.AreEqual((0, 2), RejectionTests.Counts(first, id), id);
                CollectionAssert.AreEqual(new[] { EngineStubs.Default, EngineStubs.Negative }, RejectionTests.NotRejected(first, id).Select(n => n.Stub).ToArray(), id);
                foreach (var stub in (string[])[EngineStubs.Default, EngineStubs.Negative])
                {
                    if (id == SetupThrows) RejectionTests.AssertThrewThere(first, id, stub, typeof(FormatException).FullName!);
                    else RejectionTests.AssertPassedThere(first, id, stub);
                }
            }

            Assert.AreEqual(NotProven, first.Verdict(Cached), "A value kept from an earlier stub does not reject a later one.\n" + first.Stdout);
            Assert.AreEqual((1, 2), RejectionTests.Counts(first, Cached), first.Stdout);
            CollectionAssert.AreEqual(new[] { EngineStubs.Negative }, RejectionTests.NotRejected(first, Cached).Select(n => n.Stub).ToArray(), first.Stdout);
            RejectionTests.AssertPassedThere(first, Cached, EngineStubs.Negative);
            Assert.HasCount(1, Directory.GetFiles(hosts.FullName), "The two stubs ran in one more test host for this test app:\n" + string.Join("\n", Directory.GetFiles(hosts.FullName)));

            Assert.IsFalse(first.Properties.Any(p => p.GetProperty("verdict").GetString() == "failed"), "A failure in a stub run is no failure of the run.\n" + first.Stdout);
            foreach (var entry in first.Properties) Assert.IsFalse(entry.TryGetProperty("red", out _), "The report has no red field:\n" + first.Stdout);
            CollectionAssert.AreEqual(planted, Snapshot(Path.Combine(tests, ".proofmark")), "test --record writes nothing now.");
            Assert.IsTrue(first.Stderr.Split('\n').Any(line => line.StartsWith("proofmark:", StringComparison.Ordinal) && line.Contains("--record", StringComparison.Ordinal)),
                "One line tells that --record writes nothing.\n" + first.Stderr);
            AssertOutputIsTheBuild(tests, "Debug", "Shop.Pricing", "Shop.Domain");

            var again = RunCli("test", "--", "--project", tests, "--no-build");

            Assert.AreEqual(2, again.ExitCode, again.Stderr);
            Assert.AreEqual(Judgements(first), Judgements(again), "The same build gives the same stubs and the same verdicts, with or without --record.");
            AssertOutputIsTheBuild(tests, "Debug", "Shop.Pricing", "Shop.Domain");
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>항목마다 판정, stubs, notRejected를 한 줄로. 세션 말고는 바뀌지 않아야 하는 것이다.</summary>
    static string Judgements(CliRun run) => string.Join("\n", run.Properties.Select(p =>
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
            """));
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
                    if (Environment.GetEnvironmentVariable("SHOP_STUB_HOSTS") is { Length: > 0 } hosts && Pricing.Add(1, 1) != 2)
                        File.WriteAllText(Path.Combine(hosts, Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + ".pid"), "stub");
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
                    Assert.AreEqual(a + b, new Basket(a, b).Sum);
                });

                [TestMethod, Proposition(Id = "Shop.Tests.NonNegative")]
                public void Sum_is_never_negative() => Prop.Check(d =>
                {
                    var a = d.Draw(Gen.Int(0, 100));
                    var b = d.Draw(Gen.Int(0, 100));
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
            }
            """);
        return Path.Combine(root, "tests", "Shop.Tests");
    }

    // ---- B. 메서드의 여러 모양, 공용 테스트 라이브러리, Debug와 Release, 끊긴 실행 ----

    static readonly string[] BankIds =
        ["Bank.Tests.Deposit", "Bank.Tests.Fee", "Bank.Tests.Interest", "Bank.Tests.Larger", "Bank.Tests.Rate", "Bank.Tests.Money", "Bank.Tests.Point", "Bank.Tests.Minimum"];

    /// <summary>
    /// 모든 property가 stub을 모두 거부하는 저장소. 생성자와 void 메서드, 사용자가 쓴 속성 getter, 정적 메서드와 정적 속성, async Task, 제네릭 메서드,
    /// 인터페이스의 기본 구현, record, record struct와 연산자를 부른다. 단언 도우미(Bank.Testing, MSTest 참조)와 생성기 모음(Bank.Gens, Proofmark 참조)은
    /// 다른 라이브러리에 있다. 이것들이 stub이 되면 단언이 사라지거나 생성기가 null이 되어 아무것도 거부하지 못한다.
    /// <list type="number">
    /// <item>Debug: 모두 증명됨(2개 가운데 2개), 0. stub에서 실패하는 보통 테스트(Fee_of_100_is_10)가 있어도 0이다. .proofmark/를 만들지 않는다.</item>
    /// <item>Release: 같다. Debug에서 얻은 것이 아무것도 없으므로 구성을 바꿔도 낡을 것이 없다(#220).</item>
    /// <item>stub 실행 도중에 프로세스 트리를 끊는다(취소). 빌드 출력의 제품 어셈블리는 바이트 그대로다.</item>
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
            Assert.IsFalse(Directory.Exists(Path.Combine(tests, ".proofmark")), "Nothing is recorded.");
            AssertOutputIsTheBuild(tests, "Debug", "Bank", "Bank.Testing", "Bank.Gens");

            var release = RunCli("test", "--", "--project", tests, "-c", "Release");

            AssertAllProven(release, "Release after Debug");
            AssertOutputIsTheBuild(tests, "Release", "Bank", "Bank.Testing", "Bank.Gens");

            var marker = Path.Combine(root.FullName, "hung-in-a-stub-run");
            var output = Interrupt(tests, marker);
            Assert.IsTrue(File.Exists(marker), "Precondition: a stub run reached the property and hung there.\n" + output);
            AssertOutputIsTheBuild(tests, "Debug", "Bank", "Bank.Testing", "Bank.Gens");

            var after = RunCli("test", "--", "--project", tests, "--no-build");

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
        foreach (var arg in (string[])["exec", Path.Combine(AppContext.BaseDirectory, "Proofmark.Cli.dll"), "test", "--", "--project", tests, "--no-build"])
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
            """));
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

    // ---- 저장소를 만드는 도구 ----

    static void Common(string root) => File.Copy(Path.Combine(RepositoryRoot(), "global.json"), Path.Combine(root, "global.json"));

    static string Library(string items = "", string frameworks = "<TargetFramework>net11.0</TargetFramework>") => $"""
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

    static string TestProject(string items, string frameworks = "<TargetFramework>net11.0</TargetFramework>")
    {
        var repo = RepositoryRoot();
        return $"""
            <Project Sdk="MSTest.Sdk/4.5.3">
              <PropertyGroup>
                {frameworks}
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
