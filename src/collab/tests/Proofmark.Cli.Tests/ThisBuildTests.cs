using System.Reflection.Metadata;
using System.Text;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #188: proofmark test는 이번 실행이 지금의 소스로 만든 빌드만 판정하고, 실패한 테스트를 숨기지 않는다. 앞의 <c>dotnet test</c>에 넘기는 인자, 환경 변수,
/// 저장소의 설정 파일로 옛 어셈블리를 돌리거나 실패를 0으로 바꿀 수 있었다. 여기의 사례는 모두 고치기 전에 실제로 0("증명됨")이 나온 것이다.
/// 초안 밖 가정(#188):
/// <list type="bullet">
/// <item>거부는 사용법 오류(64)다. 세션을 열거나 dotnet test를 돌리기 전에 끝나고 표준 출력은 비어 있다. 같은 뜻의 다른 표기도 같이 거부한다.</item>
/// <item>표준 오류의 한 줄은 거부한 인자의 이름과 까닭을, 한 줄은 그 인자를 뺀 <c>proofmark test -- ...</c> 명령을 알린다. 응답 파일 안의 인자는 그 파일의
/// 이름으로 알려도 된다.</item>
/// <item>그 밖의 길(MSBuild 속성, 어셈블리 경로, 설정 파일)은 거부하든 제대로 빌드해 판정하든 상관없다. 0과 증명됨이 아니면 된다.</item>
/// </list>
/// 판정한 어셈블리가 지금의 소스에서 나왔는지도 본다. 증분 빌드는 수정 시각만 견주므로, 고친 소스의 시각이 산출물보다 오래되면(백업에서 되돌림, 시각을 지키는
/// 복사) 빌드가 성공해도 옛 어셈블리가 남는다. 확인할 수 없는 빌드(PDB 없음)도 증명하지 않는다. 어떻게 확인하는지는 정하지 않는다. 스스로 다시 빌드해 지금의
/// 소스를 판정해도 된다.
/// 실제 작은 저장소(<see cref="TestCommandTests.Repository"/>)를 한 번 빌드하고 red를 기록해 모든 테스트가 함께 쓴다. 테스트마다 처음의 파일과 수정 시각으로
/// 되돌리므로(<see cref="Restored"/>) 다시 빌드하지 않아도 저장소는 늘 옳은 소스의 빌드에서 시작한다. 여러 폴더의 dotnet이 함께 돌지 않도록 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ThisBuildTests
{
    const string Sum = "Shop.Tests.Sum";
    const string Zero = "Shop.Tests.Zero";
    const string IgnoreVariable = "TESTINGPLATFORM_EXITCODE_IGNORE";

    /// <summary>값이 있으면 property가 아닌 보통 테스트가 실패한다. 리포트는 그 실패를 보지 못하고 dotnet test의 종료 코드만 알린다.</summary>
    const string PlainFailsVariable = "SHOP_PLAIN_FAILS";

    const string Assembly = "bin/Debug/net11.0/Shop.Tests.dll";

    static DirectoryInfo root = null!;
    static string tests = null!;
    static Restored first = null!;

    static string Order => Path.Combine(root.FullName, "src", "Shop", "Order.cs");

    static string Properties => Path.Combine(tests, "OrderProperties.cs");

    static string Props => Path.Combine(root.FullName, "Directory.Build.props");

    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_repository_and_record_the_reds(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-this-build-");
        tests = CreateWithPlainTest(root.FullName);
        var red = Test(tests, [], "--record", "--", "--project", tests, "-p:Stub=true");
        Assert.AreEqual(1, red.ExitCode, red.Stdout + red.Stderr);
        Assert.HasCount(2, Directory.GetFiles(Path.Combine(tests, ".proofmark", "red")), "Precondition: the reds are recorded.\n" + red.Stderr);
        var (exitCode, stdout, stderr) = Process("dotnet", ["build", Path.Combine(tests, "Shop.Tests.csproj"), "-nologo", "-v", "q"],
            new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null }, tests);
        Assert.AreEqual(0, exitCode, "Precondition: the repository builds.\n" + Encoding.UTF8.GetString(stdout) + stderr);
        first = Restored.Take(root.FullName);
    }

    [TestInitialize]
    public void Start_from_the_first_build() => first.Restore();

    [ClassCleanup]
    public static void Delete_the_repository()
    {
        if (root is not null) Delete(root);
        first?.Dispose();
    }

    /// <summary>폴더의 모든 파일(빌드 산출물 포함)과 수정 시각. 되돌리면 다시 빌드하지 않아도 증분 빌드가 그때의 산출물을 최신으로 본다.</summary>
    sealed class Restored(string folder, DirectoryInfo copy) : IDisposable
    {
        public static Restored Take(string folder)
        {
            var copy = Directory.CreateTempSubdirectory("proofmark-this-build-first-");
            Mirror(folder, copy.FullName);
            return new(folder, copy);
        }

        public void Restore() => Mirror(copy.FullName, folder);

        public void Dispose() => Delete(copy);

        static void Mirror(string from, string to)
        {
            var wanted = Directory.GetFiles(from, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(from, file)).ToHashSet(StringComparer.Ordinal);
            foreach (var file in Directory.GetFiles(to, "*", SearchOption.AllDirectories))
                if (!wanted.Contains(Path.GetRelativePath(to, file))) File.Delete(file);
            foreach (var file in wanted)
            {
                var source = new FileInfo(Path.Combine(from, file));
                var target = new FileInfo(Path.Combine(to, file));
                if (target.Exists && target.Length == source.Length && target.LastWriteTimeUtc == source.LastWriteTimeUtc) continue;
                Directory.CreateDirectory(target.DirectoryName!);
                source.CopyTo(target.FullName, overwrite: true);
                File.SetLastWriteTimeUtc(target.FullName, source.LastWriteTimeUtc);
            }
        }
    }

    /// <summary>
    /// 보통 테스트 하나를 더한 저장소. 엔진과 생성기는 프로젝트가 아니라 이 테스트가 쓰는 어셈블리로 참조한다. 패키지로 받는 사용자와 같고, 실행마다 엔진의
    /// 프로젝트들을 다시 살피지 않아 빠르다.
    /// </summary>
    static string CreateWithPlainTest(string folder)
    {
        var project = TestCommandTests.Repository.Create(folder);
        Write(Path.Combine(project, "PlainTests.cs"), $$"""
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace Shop.Tests;

            [TestClass]
            public sealed class PlainTests
            {
                [TestMethod]
                public void Fails_when_asked() => Assert.IsNull(System.Environment.GetEnvironmentVariable("{{PlainFailsVariable}}"));
            }
            """);
        var file = Path.Combine(project, "Shop.Tests.csproj");
        List<string> lines = [.. File.ReadAllLines(file).Where(line => !line.Contains("Proofmark.csproj", StringComparison.Ordinal) && !line.Contains("Proofmark.Generators.csproj", StringComparison.Ordinal))];
        lines.Insert(lines.FindIndex(line => line.Contains("<ItemGroup>", StringComparison.Ordinal)) + 1,
            $"""<Reference Include="{Path.Combine(AppContext.BaseDirectory, "Proofmark.dll")}" /><Analyzer Include="{Path.Combine(AppContext.BaseDirectory, "Proofmark.Generators.dll")}" />""");
        Write(file, string.Join("\n", lines));
        return project;
    }

    /// <summary>프로젝트 파일의 첫 속성 앞에 속성을 더한다.</summary>
    static void AddProperty(string project, string property) =>
        Write(project, File.ReadAllText(project).Replace("<Nullable>", property + "<Nullable>", StringComparison.Ordinal));

    /// <summary>테스트 프로젝트 폴더에서 proofmark test를 따로 띄운다. 작업대가 환경에 둔 세션과 결과 폴더는 지운다.</summary>
    static CliRun Test(string directory, Dictionary<string, string?> environment, params string[] args)
    {
        Dictionary<string, string?> variables = new(environment) { [SessionVariable] = null, [ResultsVariable] = null };
        var (exitCode, stdout, stderr) = CliProcess(["test", .. args], variables, directory);
        return new(exitCode, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(stdout), stderr);
    }

    static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n") + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>
    /// 옛 빌드를 돌리는 <c>--no-build</c>와 실패를 숨기는 <c>--ignore-exit-code</c>는 어떤 표기로 주어도 거부한다. 마지막 인자들은 dotnet과
    /// Microsoft.Testing.Platform이 실제로 같은 뜻으로 받는 표기다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow("--no-build", "--no-build")]
    [DataRow("--no-build", "--no-build", "true")]
    [DataRow("--no-build", "--no-build=true")]
    [DataRow("--no-build", "--no-build:true")]
    [DataRow("--no-build", "--filter", "FullyQualifiedName~OrderProperties", "--no-build")]
    [DataRow("--ignore-exit-code", "--ignore-exit-code", "2")]
    [DataRow("--ignore-exit-code", "--ignore-exit-code=2")]
    [DataRow("--ignore-exit-code", "--ignore-exit-code:2")]
    [DataRow("--ignore-exit-code", "-ignore-exit-code", "2")]
    [DataRow("--ignore-exit-code", "--Ignore-Exit-Code", "2")]
    [DataRow("--ignore-exit-code", "--", "--ignore-exit-code", "2")]
    public void Argument_that_skips_the_build_or_hides_a_failure_is_refused(string option, params string[] given) =>
        AssertRefused(Test(tests, [], ["--", "--project", tests, .. given]), option, option);

    /// <summary>응답 파일(<c>@파일</c>)에 적은 같은 인자도 거부한다. dotnet이 그 파일을 펼쳐 읽는다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow("--no-build", "--no-build")]
    [DataRow("--ignore-exit-code", "--ignore-exit-code\n2")]
    public void Refused_argument_in_a_response_file_is_refused(string option, string content)
    {
        var file = Path.Combine(root.FullName, option.TrimStart('-') + ".rsp");
        Write(file, content);

        AssertRefused(Test(tests, [], "--", "--project", tests, "@" + file), option, Path.GetFileName(file));
    }

    static void AssertRefused(CliRun run, string option, string orNamed)
    {
        var shown = $"exit {run.ExitCode}\n{run.Stdout}{run.Stderr}";
        Assert.AreEqual(64, run.ExitCode, $"{option} is refused.\n{shown}");
        Assert.AreEqual(string.Empty, run.Stdout, shown);
        Assert.DoesNotContain("proofmark: session", run.Stderr, "A refusal ends before a session opens and dotnet test runs.");

        // 사용법 줄은 모든 명령을 보일 뿐이라 까닭도 대신할 명령도 아니다. 자리 표시([...])가 있는 줄로 알아본다.
        var lines = run.Stderr.Split('\n').Where(line => !line.Contains("[--", StringComparison.Ordinal)).ToList();
        var reason = option == "--no-build" ? "build" : "fail";
        Assert.IsTrue(lines.Any(line => (line.Contains(option, StringComparison.OrdinalIgnoreCase) || line.Contains(orNamed, StringComparison.OrdinalIgnoreCase))
            && line.Replace(option, "", StringComparison.OrdinalIgnoreCase).Replace(orNamed, "", StringComparison.OrdinalIgnoreCase).Contains(reason, StringComparison.OrdinalIgnoreCase)),
            $"One line names the argument and says why it is refused.\n{shown}");
        Assert.IsTrue(lines.Any(line => line.IndexOf("proofmark test -- ", StringComparison.Ordinal) is >= 0 and var at
            && !line[at..].Contains(option, StringComparison.OrdinalIgnoreCase) && !line[at..].Contains(orNamed, StringComparison.OrdinalIgnoreCase)),
            $"One line shows the command to use instead.\n{shown}");
    }

    /// <summary>
    /// 이름이 다른 길로 옛 어셈블리를 돌린다. 이름(보이는 이름), 인자, 환경 변수, 저장소의 Directory.Build.props에 적는 속성의 순서다.
    /// 테스트 어셈블리는 지금의 소스로 만들어도 제품 프로젝트를 빌드하지 않으면(BuildProjectReferences) 옛 제품을 판정한다.
    /// </summary>
    public static IEnumerable<object[]> OldBuilds() =>
    [
        ["--no-dependencies", (string[])["--no-dependencies"], "", ""],
        ["-p:BuildProjectReferences=false", (string[])["-p:BuildProjectReferences=false"], "", ""],
        ["-p:SkipCompilerExecution=true", (string[])["-p:SkipCompilerExecution=true"], "", ""],
        ["--test-modules", (string[])["--test-modules", Assembly], "", ""],
        ["path of the assembly", (string[])[Assembly], "", ""],
        ["BuildProjectReferences in the environment", (string[])[], "BuildProjectReferences=false", ""],
        ["BuildProjectReferences in Directory.Build.props", (string[])[], "", "<BuildProjectReferences>false</BuildProjectReferences>"],
        ["SkipCompilerExecution in Directory.Build.props", (string[])[], "", "<SkipCompilerExecution>true</SkipCompilerExecution>"],
    ];

    /// <summary>제품을 두 property가 모두 반증되게 고친 뒤 옛 빌드를 돌리게 하면, 고치기 전의 통과가 증명됨이나 0이 되지 않는다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(OldBuilds))]
    public void Build_from_before_an_edit_is_never_proven(string way, string[] given, string variable, string property)
    {
        if (property.Length > 0) Write(Props, $"<Project><PropertyGroup>{property}</PropertyGroup></Project>");
        AssertOldBuildIsNotProven(tests, Order, way, given, variable);
    }

    /// <summary>
    /// VSTest로 도는 프로젝트(global.json이 러너를 정하지 않음)에서는 VSTestNoBuild 속성이 <c>--no-build</c>와 같다. 인자로 주든 환경 변수로 주든 옛 빌드의 통과는
    /// 증명됨이 아니다. 저장소를 따로 만든다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Build_from_before_an_edit_is_never_proven_under_vstest()
    {
        var other = Directory.CreateTempSubdirectory("proofmark-this-build-vs-");
        try
        {
            var project = CreateWithPlainTest(other.FullName);
            var globalJson = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(other.FullName, "global.json")))!.AsObject();
            globalJson.Remove("test");
            Write(Path.Combine(other.FullName, "global.json"), globalJson.ToJsonString());
            var file = Path.Combine(project, "Shop.Tests.csproj");
            AddProperty(file, "<UseVSTest>true</UseVSTest>");
            // 같은 소스라 red 기록도 같다. 아래의 green이 그것을 확인한다.
            Directory.CreateDirectory(Path.Combine(project, ".proofmark", "red"));
            foreach (var record in Directory.GetFiles(Path.Combine(tests, ".proofmark", "red"))) File.Copy(record, Path.Combine(project, ".proofmark", "red", Path.GetFileName(record)));
            var green = Test(project, []);
            Assert.AreEqual(0, green.ExitCode, "Precondition: the implementation is proven under VSTest.\n" + green.Stdout + green.Stderr);

            using var built = Restored.Take(other.FullName);
            var order = Path.Combine(other.FullName, "src", "Shop", "Order.cs");
            AssertOldBuildIsNotProven(project, order, "-p:VSTestNoBuild=true", ["-p:VSTestNoBuild=true"], "");
            built.Restore();
            AssertOldBuildIsNotProven(project, order, "VSTestNoBuild in the environment", [], "VSTestNoBuild=true");
        }
        finally
        {
            Delete(other);
        }
    }

    static void AssertOldBuildIsNotProven(string project, string order, string way, string[] given, string variable)
    {
        var source = File.ReadAllText(order);
        Assert.Contains("=> a + b;", source, "Precondition: the implementation is right before the edit.");
        File.WriteAllText(order, source.Replace("=> a + b;", "=> -1;", StringComparison.Ordinal));

        var run = Test(project, Variable(variable), ["--", .. given]);

        AssertNothingProven(run, $"{way} judged the build from before the edit.");
    }

    static Dictionary<string, string?> Variable(string assignment) =>
        assignment.Length == 0 ? [] : new() { [assignment[..assignment.IndexOf('=')]] = assignment[(assignment.IndexOf('=') + 1)..] };

    static void AssertNothingProven(CliRun run, string why)
    {
        Assert.AreNotEqual(0, run.ExitCode, $"{why}\n{run.Stdout}{run.Stderr}");
        Assert.DoesNotContain("\"" + Proven + "\"", run.Stdout, $"{why}\n{run.Stderr}");
    }

    /// <summary>
    /// CI가 환경 변수로 종료 코드를 무시하게 해 두어도 실패한 보통 테스트는 1이다. property의 판정은 그대로다. 같은 환경에서 모두 통과하면 전과 같이 0이다.
    /// 환경은 사용자가 이 호출에 준 인자가 아니므로 거부하지 않는다(초안 밖 가정).
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Environment_that_ignores_exit_codes_does_not_hide_a_failed_test()
    {
        var failed = Test(tests, new() { [IgnoreVariable] = "2", [PlainFailsVariable] = "1" }, "--", "--project", tests);

        Assert.AreEqual(1, failed.ExitCode, "A failed test fails the run whatever the environment ignores.\n" + failed.Stdout + failed.Stderr);
        Assert.AreEqual(Proven, failed.Verdict(Sum), failed.Stdout);

        var passed = Test(tests, new() { [IgnoreVariable] = "2" }, "--", "--project", tests);

        Assert.AreEqual(0, passed.ExitCode, "The variable alone changes nothing.\n" + passed.Stdout + passed.Stderr);
    }

    /// <summary>종료 코드를 무시하게 하는 다른 길: 이름, 인자, 환경 변수, 저장소에 두는 파일(저장소 폴더 기준)과 그 내용.</summary>
    public static IEnumerable<object[]> HiddenFailures() =>
    [
        ["-e", (string[])["-e", IgnoreVariable + "=2"], "", "", ""],
        ["--environment=", (string[])["--environment=" + IgnoreVariable + "=2"], "", "", ""],
        ["-p:TestingPlatformCommandLineArguments", (string[])["-p:TestingPlatformCommandLineArguments=--ignore-exit-code 2"], "", "", ""],
        ["TestingPlatformCommandLineArguments in the environment", (string[])[], "TestingPlatformCommandLineArguments=--ignore-exit-code 2", "", ""],
        ["Directory.Build.props", (string[])[], "", "Directory.Build.props",
            "<Project><PropertyGroup><TestingPlatformCommandLineArguments>--ignore-exit-code 2</TestingPlatformCommandLineArguments></PropertyGroup></Project>"],
        ["variable in launchSettings.json", (string[])[], "", "tests/Shop.Tests/Properties/launchSettings.json",
            """{ "profiles": { "Shop.Tests": { "commandName": "Project", "environmentVariables": { "TESTINGPLATFORM_EXITCODE_IGNORE": "2" } } } }"""],
        ["arguments in launchSettings.json", (string[])[], "", "tests/Shop.Tests/Properties/launchSettings.json",
            """{ "profiles": { "Shop.Tests": { "commandName": "Project", "commandLineArgs": "--ignore-exit-code 2" } } }"""],
        ["testconfig.json", (string[])[], "", "tests/Shop.Tests/testconfig.json", """{ "commandLineOptions": { "ignore-exit-code": "2" } }"""],
        ["--config-file", (string[])["--config-file", "ignoring.json"], "", "tests/Shop.Tests/ignoring.json", """{ "commandLineOptions": { "ignore-exit-code": "2" } }"""],
    ];

    /// <summary>인자나 저장소의 설정으로 종료 코드를 무시하게 해도 실패한 보통 테스트는 0이 되지 않는다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(HiddenFailures))]
    public void Setting_that_ignores_exit_codes_does_not_hide_a_failed_test(string way, string[] given, string variable, string file, string content)
    {
        if (file.Length > 0) Write(Path.Combine(root.FullName, file), content);

        var run = Test(tests, new(Variable(variable)) { [PlainFailsVariable] = "1" }, ["--", .. given]);

        Assert.AreNotEqual(0, run.ExitCode, $"{way} hid a failed test.\n{run.Stdout}{run.Stderr}");
    }

    /// <summary>
    /// 어긴 규칙을 어셈블리 단위로 숨긴 파일을 더한 뒤의 실제 <c>proofmark test</c>. 컴파일러가 오류를 지우고 어셈블리를 내지 않아 옛 테스트가 돌고 0이었다.
    /// 빌드가 실패하므로 1이고, 출력이 어긴 규칙을 알린다. 규칙마다의 사례는 GeneratorDiagnosticTests가 본다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow("PMG003", "[Proofmark.Proposition] public void Empty() { }")]
    [DataRow("PMG011", "public void Forge() => Proofmark.PropertyEntry.Check(\"Shop.Tests.Sum\", d => { }, null);")]
    public void Rule_suppressed_for_the_whole_assembly_fails_the_run(string rule, string member)
    {
        Write(Path.Combine(tests, "Suppressed.cs"), $$"""
            [assembly: System.Diagnostics.CodeAnalysis.SuppressMessage("Proofmark", "{{rule}}")]

            namespace Shop.Tests;

            public class Suppressed
            {
                {{member}}
            }
            """);

        var run = Test(tests, [], "--", "--project", tests);

        AssertNothingProven(run, $"{rule} was suppressed and the old tests ran.");
        Assert.AreEqual(1, run.ExitCode, run.Stdout + run.Stderr);
        Assert.Contains(rule, run.Stderr, "The build says which rule is broken.");
    }

    /// <summary>
    /// 허용하는 인자를 쓰는 정상 실행은 전과 같다. 구성, 필터, 환경 변수, 속성을 함께 준다. 값에 거부하는 인자의 이름이 들어 있어도 그 인자가 아니므로
    /// 거부하지 않는다. 필터가 거른 property는 전과 같이 not-run이고 2다.
    /// </summary>
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Allowed_arguments_run_as_before()
    {
        string[] allowed = ["--", "--project", tests, "--configuration", "Release", "-e", "NOTE=--ignore-exit-code=2", "-p:Note=--no-build"];

        var whole = Test(tests, [], [.. allowed, "--filter", "FullyQualifiedName~OrderProperties"]);

        Assert.AreEqual(Proven, whole.Verdict(Sum), whole.Stdout + whole.Stderr);
        Assert.AreEqual(Proven, whole.Verdict(Zero), whole.Stdout + whole.Stderr);
        Assert.AreEqual(0, whole.ExitCode, whole.Stderr);
        Assert.IsTrue(File.Exists(Path.Combine(tests, "bin", "Release", "net11.0", "Shop.Tests.dll")), "--configuration reaches the build.");

        var part = Test(tests, [], [.. allowed, "--no-restore", "--filter", "FullyQualifiedName~Sum_adds_both"]);

        Assert.AreEqual(Proven, part.Verdict(Sum), part.Stdout + part.Stderr);
        Assert.AreEqual(NotRun, part.Verdict(Zero), part.Stdout + part.Stderr);
        Assert.AreEqual(2, part.ExitCode, part.Stderr);
    }

    /// <summary>고친 소스의 수정 시각을 산출물보다 오래된 때로 둔다. 시각만 견주는 증분 빌드는 그 파일을 다시 컴파일하지 않는다.</summary>
    static void EditWithOldTime(string path, string from, string to)
    {
        var source = File.ReadAllText(path);
        Assert.Contains(from, source, "Precondition: the text to edit is there.");
        File.WriteAllText(path, source.Replace(from, to, StringComparison.Ordinal));
        File.SetLastWriteTimeUtc(path, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    static void EditOrderWithOldTime() => EditWithOldTime(Order, "=> a + b;", "=> -1;");

    /// <summary>
    /// 인자 없이 돌려도 옛 어셈블리는 증명되지 않는다. 지금의 소스를 스스로 다시 빌드해 판정했으면 틀린 구현이 반증된다. 아니면 다른 파일의 이름과 다시 빌드하는
    /// 명령을 알린다. 그 명령은 증분 빌드를 끈 것이어야 한다. 그냥 <c>dotnet build</c>는 이 파일을 또 건너뛴다(실측).
    /// </summary>
    static void AssertCurrentSourceIsJudged(CliRun run, string edited)
    {
        var shown = $"exit {run.ExitCode}\n{run.Stdout}{run.Stderr}";
        Assert.AreNotEqual(0, run.ExitCode, $"The assembly from before the edit of {edited} was judged.\n{shown}");
        if (run.Stdout.Length > 0)
        {
            Assert.AreNotEqual(Proven, run.Verdict(Sum), $"The current source refutes {Sum}.\n{shown}");
            if (run.Verdict(Sum) == "failed") return;
        }

        AssertNothingProven(run, $"The assembly from before the edit of {edited} was judged.");
        Assert.Contains(edited, run.Stderr, "The message names the file that differs.");
        Assert.IsTrue(((string[])["--no-incremental", "-t:Rebuild", "--target:Rebuild", "dotnet clean"]).Any(command => run.Stderr.Contains(command, StringComparison.Ordinal)),
            $"The message shows a command that really rebuilds.\n{shown}");
    }

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(true, DisplayName = "product source")]
    [DataRow(false, DisplayName = "test source")]
    public void Source_edited_with_an_old_time_is_never_proven_by_the_old_build(bool product)
    {
        if (product) EditOrderWithOldTime();
        else EditWithOldTime(Properties, "Assert.AreEqual(a + b,", "Assert.AreEqual(a + b + 1,");

        AssertCurrentSourceIsJudged(Test(tests, []), Path.GetFileName(product ? Order : Properties));
    }

    /// <summary>
    /// 더하거나 지운 소스. 인자 없이 돌리면 컴파일할 파일의 목록이 달라져 다시 빌드하므로 뚫리지 않는다(실측). 컴파일을 건너뛰는 속성과 함께면 옛 어셈블리가
    /// 돈다. 더한 파일은 옛 어셈블리의 어디에도 없으므로 어셈블리만 보아서는 알 수 없다. 세 사례 모두 지금의 소스로는 0이 될 수 없다: 더한 property는
    /// 실패하고, 같은 형식을 또 정의하거나 형식을 지운 제품은 컴파일되지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow("test source added", "-p:SkipCompilerExecution=true")]
    [DataRow("product source added", "-p:BuildProjectReferences=false")]
    [DataRow("product source deleted", "-p:BuildProjectReferences=false")]
    public void Source_added_or_deleted_after_the_build_is_never_proven_by_the_old_build(string change, string property)
    {
        const string added = "Shop.Tests.Added";
        if (change == "product source deleted") File.Delete(Order);
        else if (change == "product source added") File.Copy(Order, Path.Combine(root.FullName, "src", "Shop", "OrderAgain.cs"));
        else Write(Path.Combine(tests, "Added.cs"), $$"""
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace Shop.Tests;

            [TestClass]
            public sealed class Added
            {
                [TestMethod, Proposition(Id = "{{added}}")]
                public void Never_holds() => Prop.Check(d => Assert.AreEqual(0, d.Draw(Gen.Int(1, 100))));
            }
            """);

        var run = Test(tests, [], "--", property);

        Assert.AreNotEqual(0, run.ExitCode, $"{change}: the old build was judged.\n{run.Stdout}{run.Stderr}");
        // 스스로 다시 빌드했으면 더한 property가 리포트에 있고, 나머지는 증명됨일 수 있다.
        if (!run.Stdout.Contains(added, StringComparison.Ordinal)) AssertNothingProven(run, $"{change}: the old build was judged.");
    }

    static void AssertProven(CliRun run, string what)
    {
        Assert.AreEqual(0, run.ExitCode, $"{what} is a normal build and stays proven.\n{run.Stdout}{run.Stderr}");
        Assert.AreEqual(Proven, run.Verdict(Sum), run.Stdout);
        Assert.AreEqual(Proven, run.Verdict(Zero), run.Stdout);
    }

    /// <summary>
    /// 디스크의 사용자 파일과 하나씩 맞지 않는 소스가 있는 정상 빌드는 전과 같이 증명된다. 다른 생성기의 출력(정규식), SDK가 만든 전역 using과 AssemblyInfo,
    /// BOM과 CRLF가 있는 파일, 프로젝트 폴더 밖에서 링크한 파일, 디스크에 없는 이름을 대는 #line, 소스 없이 PDB만 함께 받은 어셈블리다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Normal_build_with_unusual_sources_stays_proven()
    {
        File.WriteAllText(Path.Combine(tests, "Windows.cs"), "namespace Shop.Tests;\r\n\r\n// 줄바꿈이 CRLF인 파일\r\npublic static class Windows\r\n{\r\n    public static int One() => 1;\r\n}\r\n",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Write(Path.Combine(root.FullName, "shared", "Linked.cs"), "namespace Shop.Tests;\n\npublic static class Linked\n{\n    public static int One() => 1;\n}");
        Write(Path.Combine(tests, "Generated.cs"), """
            namespace Shop.Tests;

            public static partial class Generated
            {
                [System.Text.RegularExpressions.GeneratedRegex("a+b")]
                public static partial System.Text.RegularExpressions.Regex Pattern();

                public static int Vendor() => global::Vendor.Library.One();

            #line 1 "template.txt"
                public static int FromTemplate() => 1;
            #line default
            }
            """);
        BuildVendor(Path.Combine(root.FullName, "lib"));
        var project = Path.Combine(tests, "Shop.Tests.csproj");
        AddProperty(project, "<ImplicitUsings>enable</ImplicitUsings>");
        Write(project, File.ReadAllText(project).Replace("<ItemGroup>",
            """<ItemGroup><Compile Include="../../shared/Linked.cs" Link="Links/Linked.cs" /><Reference Include="../../lib/Vendor.dll" />""", StringComparison.Ordinal));

        var run = Test(tests, []);

        var documents = Documents(Path.Combine(tests, "bin", "Debug", "net11.0", "Shop.Tests.pdb"));
        foreach (var name in (string[])["Windows.cs", "Linked.cs", "RegexGenerator.g.cs", "template.txt"])
            Assert.IsTrue(documents.Any(d => d.EndsWith(name, StringComparison.Ordinal)), $"Precondition: {name} is a source of the build.\n{string.Join("\n", documents)}\n{run.Stderr}");
        Assert.IsTrue(File.Exists(Path.Combine(tests, "bin", "Debug", "net11.0", "Vendor.pdb")), "Precondition: the library comes with its PDB.");
        AssertProven(run, "A build with generated, linked, CRLF and line-mapped sources");
    }

    /// <summary>소스가 이 컴퓨터에 없는 남의 어셈블리와 그 PDB. 빌드한 뒤 소스를 지운다.</summary>
    static void BuildVendor(string folder)
    {
        var source = Path.Combine(root.FullName, "vendor");
        Write(Path.Combine(source, "Vendor.csproj"), """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>""");
        Write(Path.Combine(source, "Library.cs"), "namespace Vendor;\n\npublic static class Library\n{\n    public static int One() => 1;\n}");
        var (exitCode, stdout, stderr) = Process("dotnet", ["build", Path.Combine(source, "Vendor.csproj"), "-nologo", "-v", "q", "-o", folder],
            new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null }, source);
        Assert.AreEqual(0, exitCode, "Precondition: the library builds.\n" + Encoding.UTF8.GetString(stdout) + stderr);
        Directory.Delete(source, recursive: true);
    }

    static List<string> Documents(string pdb)
    {
        if (!File.Exists(pdb)) return [];
        using var provider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(pdb));
        var reader = provider.GetMetadataReader();
        return [.. reader.Documents.Select(handle => reader.GetString(reader.GetDocument(handle).Name))];
    }

    /// <summary>
    /// PDB의 모양이나 그 안의 경로를 바꾸는 설정의 정상 빌드는 전과 같이 증명된다. 그 설정에서도 시각이 오래된 고침은 증명되지 않는다. 경로를 찾지 못한다고
    /// 확인을 건너뛰면 CI 설정 하나로 이 규칙이 꺼진다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow("<DebugType>embedded</DebugType>", DisplayName = "embedded PDB")]
    [DataRow("<PathMap>$(MSBuildThisFileDirectory)=/_/</PathMap><Deterministic>true</Deterministic><ContinuousIntegrationBuild>true</ContinuousIntegrationBuild>", DisplayName = "mapped paths")]
    [DataRow("<Deterministic>false</Deterministic>", DisplayName = "not deterministic")]
    public void Build_with_another_pdb_is_proven_until_a_source_changes(string properties)
    {
        Write(Props, $"<Project><PropertyGroup>{properties}</PropertyGroup></Project>");

        AssertProven(Test(tests, []), properties);

        EditOrderWithOldTime();
        AssertCurrentSourceIsJudged(Test(tests, []), Path.GetFileName(Order));
    }

    /// <summary>
    /// 대상 프레임워크가 둘이고 한쪽에만 있는 소스가 있는 프로젝트도 전과 같이 증명된다. net11.0-windows는 Windows에서만 돌므로 다른 OS에서는 대상이 하나다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Normal_build_for_several_frameworks_stays_proven()
    {
        var project = Path.Combine(tests, "Shop.Tests.csproj");
        var frameworks = OperatingSystem.IsWindows() ? "net11.0;net11.0-windows" : "net11.0";
        Write(project, File.ReadAllText(project)
            .Replace("<TargetFramework>net11.0</TargetFramework>", $"<TargetFrameworks>{frameworks}</TargetFrameworks>", StringComparison.Ordinal)
            .Replace("<ItemGroup>", """<ItemGroup><Compile Remove="OnlyNet.cs" Condition="'$(TargetFramework)' != 'net11.0'" />""", StringComparison.Ordinal));
        Write(Path.Combine(tests, "OnlyNet.cs"), "namespace Shop.Tests;\n\npublic static class OnlyNet\n{\n    public static int One() => 1;\n}");

        var run = Test(tests, []);

        foreach (var framework in frameworks.Split(';'))
            Assert.IsTrue(File.Exists(Path.Combine(tests, "bin", "Debug", framework, "Shop.Tests.dll")), $"Precondition: {framework} is built.\n{run.Stderr}");
        AssertProven(run, frameworks);
    }

    /// <summary>
    /// PDB가 없으면 무엇으로 만든 어셈블리인지 확인할 수 없다. 증명하지 않고 0으로 끝나지 않으며, 어느 어셈블리의 무엇이 없는지 알린다. 테스트 프로젝트까지
    /// 모두인 경우와 제품만인 경우. 산출물 폴더에는 앞선 빌드의 PDB가 남아 있을 수 있다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(true, "Shop.Tests", DisplayName = "every project")]
    [DataRow(false, "Shop", DisplayName = "only the product")]
    public void Build_without_a_pdb_is_never_proven(bool everywhere, string assembly)
    {
        const string none = "<DebugType>none</DebugType>";
        if (everywhere) Write(Props, $"<Project><PropertyGroup>{none}</PropertyGroup></Project>");
        else AddProperty(Path.Combine(root.FullName, "src", "Shop", "Shop.csproj"), none);

        var run = Test(tests, []);

        AssertNothingProven(run, "Nothing shows which source this build came from.");
        Assert.IsTrue(run.Stderr.Split('\n').Any(line => line.StartsWith("proofmark:", StringComparison.Ordinal) && line.Contains(assembly, StringComparison.Ordinal)
            && ((string[])["pdb", "DebugType", "symbols"]).Any(word => line.Contains(word, StringComparison.OrdinalIgnoreCase))),
            $"One line says which assembly has no PDB.\n{run.Stderr}");
    }
}
