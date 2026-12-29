using System.Globalization;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// stub의 틀린 답을 받으면 앱을 끝내거나 끝나지 않는 property가 있어도, 그것만 증명되지 않고 같은 앱의 나머지는 제 판정과 제 까닭을 받는다(#273). 원래 코드에서는 모두 곧 끝나고 통과한다. 이웃은 그런 property의 앞과 뒤에 맞는 것(Right)과
/// 약한 것(Weak)을 하나씩 둔다: 앞의 것은 이미 돈 결과를 잃지 않아야 하고, 뒤의 것은 다시 돌아야 한다.
/// 비동기 property가 실패한 바로 뒤에 도는 끝나지 않는 property는 앱을 따로 둔다(After): 그 자리에서는 끊는 방법이 듣지 않을 수 있다.
/// 정리 단계에서 파일을 닫는 앱과 스스로 끝나는 앱도 여기서 본다: 앱이 언제 끝나는지에 기대는 도구는 이런 앱의 증명을 잃는다.
/// 솔루션 하나(Dying.slnx)를 클래스에서 진짜 명령으로 한 번 빌드해 돌리고, 테스트마다 그 결과를 나눠 본다. 환경 변수를 바꾸는 명령을 부르므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubDyingTests
{
    /// <summary>
    /// 앱을 끝내거나 끝나지 않는 property. Reasons는 맞는 까닭들이다: 끝내는 호출을 도구가 미리 막으면 blocked이고, 막지 않아 앱이 죽으면 crashed다. 앱을 죽이지 않은 예외는 threw이고, Exception이 그 이름이다.
    /// 메모리는 예외로 끝나기도 하고 앱을 죽이기도 하므로 판정만 본다.
    /// </summary>
    sealed record Death(string App, string Name, string[] Reasons, string Body, string? Exception = null)
    {
        public string Id => $"{App}.{Name}";
    }

    /// <summary>프레임워크마다 하나, 비동기 property가 예외로 실패한 바로 뒤에 끝나지 않는 property가 도는 앱. 프레임워크는 그 예외를 잡은 자리 안에서 다음 테스트를 부르기도 한다.</summary>
    static readonly string[] After = ["AfterMSTest", "AfterXUnit"];

    static TestFramework FrameworkOf(string app) => TestFramework.Of(After.Contains(app) ? app["After".Length..] : "MSTest");

    static readonly Death[] Deaths =
    [
        new("Dying", "Exit", ["blocked", "crashed"], "if (Calc.Add(a, 1) != a + 1) Environment.Exit(3);"),
        new("Dying", "Kill", ["blocked", "crashed"], "if (Calc.Add(a, 1) != a + 1) Process.GetCurrentProcess().Kill();"),
        // 앱의 힙은 640MB까지다. 맞는 답에서는 사례마다 48MB를 받으므로, 사례 다섯의 것이 하나도 치워지지 않아도 들어간다. 그 한도가 없는 곳에서 돌아도 1GB에서 멈춘다. 큰 덩어리로 받으면 실패한 뒤에도
        // 런타임이 쓸 만큼은 남는다.
        new("Dying", "Memory", [], """
            List<byte[]> held = [];
            while (!Calc.Enough(held.Count)) held.Add(held.Count < 64 ? new byte[16 << 20] : throw new InvalidOperationException("The heap has no limit."));
            Assert.HasCount(3, held);
            """),

        new("Endless", "Loop", ["endless"], """
            var n = 0;
            while (!Calc.Enough(n)) n++;
            Assert.AreEqual(3, n);
            """),
        new("Endless", "Recursion", ["endless"], "Assert.AreEqual(3, await Count(0));"),
        new("Endless", "Wait", ["endless"], """
            using var done = new ManualResetEventSlim();
            Calc.Tell(done.Set);
            done.Wait();
            Assert.IsTrue(done.IsSet);
            """),
        new("Endless", "WaitAsync", ["endless"], """
            var done = new TaskCompletionSource();
            Calc.Tell(done.SetResult);
            await done.Task;
            Assert.IsTrue(done.Task.IsCompleted);
            """),

        // 런타임을 거치지 않는 끝. 도구가 막지 않으면 앱은 아무 정리도 하지 못하고 죽는다.
        new("Native", "End", ["blocked", "crashed"], "if (Calc.Add(a, 1) != a + 1) Machine.End();"),

        // 도구가 없으면 앱이 죽고, Windows에서는 런타임이 이벤트 로그에 적고 알리는 창을 띄울 수 있는 끝. 스택은 넘치기 전에 멈추고 스레드의 예외는 그 사례의 것으로 받으므로, 앞의 것과 뒤의 것은 앱을 죽이지 않는다.
        new("Broken", "StackOverflow", ["threw"], "Assert.AreEqual(3, Walk(0));", "System.InsufficientExecutionStackException"),
        new("Broken", "FailFast", ["blocked", "crashed"], """if (Calc.Add(a, 1) != a + 1) Environment.FailFast("a wrong answer");"""),
        new("Broken", "Thread", ["threw"], """
            var thread = new Thread(() =>
            {
                if (Calc.Add(a, 1) != a + 1) throw new InvalidOperationException("a wrong answer");
            });
            thread.Start();
            thread.Join();
            """, "System.InvalidOperationException"),

        // 제품의 답을 기다리는 반복, 신호를 기다리는 막힘, 아무것도 부르지 않는 반복.
        .. After.SelectMany(app => (Death[])
        [
            new(app, "Answer", ["endless"], "var n = 0;\nwhile (!Calc.Enough(n)) n++;\n" + FrameworkOf(app).AreEqual("3", "n")),
            new(app, "Signal", ["endless"], "using var done = new ManualResetEventSlim();\nCalc.Tell(done.Set);\ndone.Wait();\n" + FrameworkOf(app).IsTrue("done.IsSet")),
            new(app, "Nothing", ["endless"], "var right = Calc.Add(a, 1) == a + 1;\nwhile (!right)\n{\n}\n\n" + FrameworkOf(app).IsTrue("right")),
        ]),
    ];

    /// <summary>
    /// Broken은 Windows에서 이벤트 로그에 적히고 알리는 창을 띄울 수 있다. Ending도 제품이 틀리면 그럴 수 있다(끝내는 호출을 제 Main에서 예외로 막으면 아무도 잡지 않는다). 둘은 화면 앞에 사람이 없을 때만 돌린다.
    /// </summary>
    static readonly string[] Apps = ["Dying", "Endless", "Native", .. After, "Closing", .. StubApps.Unattended ? (string[])["Broken", "Ending", "Leaving", "Starting"] : []];

    static DirectoryInfo root = null!;
    static AppsRun run = null!;

    [ClassInitialize]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-dying-");
        StubApps.Solution(root.FullName, "Dying.slnx", Apps);
        CreateProduct(root.FullName);
        foreach (var app in Apps.Intersect(Deaths.Select(d => d.App))) CreateDying(root.FullName, app);
        CreateClosing(root.FullName);
        if (Apps.Contains("Ending")) CreateEnding(root.FullName);
        if (Apps.Contains("Leaving")) CreateLeaving(root.FullName);
        if (Apps.Contains("Starting")) CreateStarting(root.FullName);
        run = AppsRun.Of(root.FullName, "Dying.slnx");
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        if (root is not null) Delete(root);
    }

    /// <summary>그 앱을 여기서 돌리지 않으면 건너뛰고, 돌리려 했는데 돌지 않았으면 떨어진다. 앱 하나가 잘못되어도 다른 앱의 테스트는 저의 것을 본다.</summary>
    static void Needs(string app)
    {
        if (!Apps.Contains(app)) Assert.Inconclusive("On Windows such an end can open an error window, so this runs there only in CI.");
        if (!run.Cli.Ids.Any(id => id.StartsWith(app + ".", StringComparison.Ordinal))) Assert.Fail($"Precondition: {app}.Tests is built and run.\n{run.Cli.WholeStderr()}");
    }

    // ---- 앱을 끝내거나 끝나지 않는 property ----

    static IEnumerable<object[]> DeathIds => Deaths.Select(d => new object[] { d.App, d.Id });

    static IEnumerable<object[]> Told => Deaths.Where(d => d.Reasons.Length > 0).Select(d => new object[] { d.App, d.Id });

    static IEnumerable<object[]> DeathApps => Deaths.Select(d => d.App).Distinct().Select(app => new object[] { app });

    /// <summary>틀린 답에서 앱을 끝내거나 끝나지 않는 property는 단언으로 답을 물리치지 않았으므로 증명되지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(DeathIds))]
    public void Property_that_ends_the_app_or_never_ends_is_not_proven(string app, string id)
    {
        Needs(app);
        run.AssertNoneProven(app, $"{app}.Right.1", id);
    }

    /// <summary>까닭은 그 property가 한 일이다: 앱을 끝내려 한 것은 blocked나 crashed, 끝나지 않은 것은 endless, 앱을 죽이지 않은 예외는 threw와 그 예외의 이름.</summary>
    [TestMethod]
    [DynamicData(nameof(Told))]
    public void Property_that_ends_the_app_or_never_ends_is_told_why(string app, string id)
    {
        Needs(app);
        var death = Deaths.Single(d => d.Id == id);
        var told = run.Reasons(id);
        Assert.HasCount(2, told, run.About(id));
        Assert.IsTrue(told.All(death.Reasons.Contains), run.About(id));
        if (death.Exception is null) return;
        string?[] thrown = [.. run.Cli.Entry(id).GetProperty("notRejected").EnumerateArray().Select(stub => stub.TryGetProperty("exception", out var name) ? name.GetString() : null)];
        CollectionAssert.AreEqual((string?[])[death.Exception, death.Exception], thrown, run.About(id));
    }

    /// <summary>같은 앱의 맞는 이웃은 앞에 있든 뒤에 있든 증명된다.</summary>
    [TestMethod]
    [DynamicData(nameof(DeathApps))]
    public void Neighbour_of_such_a_property_is_proven(string app)
    {
        Needs(app);
        string[] lost = [.. Neighbours(app, "Right").Where(id => run.Cli.Verdict(id) != Proven)];
        Assert.IsEmpty(lost, string.Join("\n", lost.Select(run.About)));
    }

    /// <summary>같은 앱의 약한 이웃은 저에게 맞는 까닭만 듣는다: 틀린 답에서도 통과했다(passed). 이웃이 앱을 끝낸 일이나 결과가 없다는 말을 듣지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(DeathApps))]
    public void Weak_neighbour_of_such_a_property_is_told_its_own_reason(string app)
    {
        Needs(app);
        string[] wrong = [.. Neighbours(app, "Weak").Where(id => run.Cli.Verdict(id) != NotProven || !run.Reasons(id).SequenceEqual(["passed", "passed"]))];
        Assert.IsEmpty(wrong, string.Join("\n", wrong.Select(run.About)));
    }

    static IEnumerable<string> Neighbours(string app, string kind) => Enumerable.Range(1, Deaths.Count(d => d.App == app) + 1).Select(n => $"{app}.{kind}.{n}");

    /// <summary>명령이 끝나면 앱의 프로세스는 하나도 남지 않는다. 끝나지 않는 property를 돌리던 것도 같다. 프로세스는 쪽지에 적힌 번호로 찾는다.</summary>
    [TestMethod]
    public void No_process_of_the_apps_is_left()
    {
        var ran = run.Notes.Select(n => int.Parse(n.Split('_')[2], CultureInfo.InvariantCulture)).ToHashSet();
        Assert.IsGreaterThan(Apps.Length, ran.Count, "Precondition: every process left a note.");
        List<string> left = [];
        foreach (var process in System.Diagnostics.Process.GetProcesses())
        {
            using (process)
            {
                if (ran.Contains(process.Id) && (process.ProcessName == "dotnet" || Apps.Any(a => process.ProcessName == a + ".Tests"))) left.Add($"{process.ProcessName} {process.Id}");
            }
        }

        Assert.IsEmpty(left, string.Join(", ", left));
    }

    // ---- 끝에서 정리하는 앱 ----

    /// <summary>
    /// 혼자 쓰는 파일을 준비 단계에서 열고 끝에서 제품이 닫는 앱. 닫는 때는 클래스의 정리(Class), 어셈블리의 정리(Assembly), 프로세스의 끝(Exit)이다. 제품이 stub이면 닫히지 않으므로, 다음 실행이 같은 파일을 열 수 있어야 한다.
    /// </summary>
    [TestMethod]
    [DataRow("Class")]
    [DataRow("Assembly")]
    [DataRow("Exit")]
    public void App_that_closes_its_file_at_the_end_is_proven(string end)
    {
        Needs("Closing");
        run.AssertProven($"Closing.{end}.Right");
        run.AssertNoneProven("Closing", $"Closing.{end}.Right", $"Closing.{end}.Weak");
    }

    /// <summary>제 Main이 있고 Environment.Exit로 끝나는 앱도 같은 판정을 받는다.</summary>
    [TestMethod]
    public void App_that_ends_itself_is_proven()
    {
        Needs("Ending");
        run.AssertProven("Ending.Right");
        run.AssertNoneProven("Ending", "Ending.Right", "Ending.Weak");
    }

    /// <summary>stub 실행에서만, 프로세스가 끝날 때의 정리가 예외를 던지는 앱. 그 전에 끝난 property의 판정은 남는다.</summary>
    [TestMethod]
    public void App_whose_cleanup_throws_in_a_stub_run_keeps_its_verdicts()
    {
        Needs("Leaving");
        run.AssertProven("Leaving.Right");
        run.AssertNoneProven("Leaving", "Leaving.Right", "Leaving.Weak");
    }

    /// <summary>stub 실행에서만 모듈 초기화가 예외를 던지는 앱. 테스트가 하나도 돌지 못하므로 증명되지 않고, 글에 그 예외의 말이 나온다.</summary>
    [TestMethod]
    public void App_that_cannot_start_in_a_stub_run_is_told_why()
    {
        Needs("Starting");
        Assert.AreEqual(NotProven, run.Cli.Verdict("Starting.Right"), run.About("Starting.Right"));
        Assert.Contains(StartsNowhereElse, run.Cli.Stderr, run.About("Starting.Right"));
    }

    // ---- 앱 ----

    static void CreateProduct(string root)
    {
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            using System.Text;

            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;

                public static bool Enough(int count) => count >= 3;

                public static void Tell(Action done) => done();
            }

            /// 파일 하나를 혼자 쓰는 제품.
            public sealed class Journal(string path) : IDisposable
            {
                readonly FileStream stream = new(path, FileMode.Create, FileAccess.Write, FileShare.None);
                int lines;

                public int Lines() => lines;

                public void Write(string line)
                {
                    stream.Write(Encoding.UTF8.GetBytes(line + "\n"));
                    lines++;
                }

                public void Dispose() => stream.Dispose();
            }
            """);
    }

    /// <summary>property 하나. a는 뽑은 수다.</summary>
    static string Property(string id, string body, string test = "TestMethod") => $$"""
            [{{test}}, Proposition(Id = "{{id}}")]
            public async Task {{id.Replace('.', '_')}}() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                {{body.ReplaceLineEndings("\n        ")}}
                await Task.CompletedTask;
            }, new PropertyOptions { Examples = 5 });


        """;

    static string Pair(string app, string name, string right, string weak) => Property($"{app}.{name.Replace("*", "Right", StringComparison.Ordinal)}", right) + Property($"{app}.{name.Replace("*", "Weak", StringComparison.Ordinal)}", weak + " Assert.IsGreaterThan(0, a);");

    /// <summary>앞뒤에 두는 맞는 것과 약한 것. After의 앱에서는 맞는 것이 나중이고, 정말 기다렸다가 실패한다: 바로 뒤의 것이 그 예외를 잡은 자리에서 돌 수 있다.</summary>
    static string Neighbour(string app, int number)
    {
        var framework = FrameworkOf(app);
        var right = Property($"{app}.Right.{number}", (After.Contains(app) ? "await Task.Yield();\n" : "") + framework.AreEqual("a + 1", "Calc.Add(a, 1)"), framework.Test);
        var weak = Property($"{app}.Weak.{number}", "_ = Calc.Add(a, 1);\n" + framework.IsTrue("a > 0"), framework.Test);
        return After.Contains(app) ? weak + right : right + weak;
    }

    static void CreateDying(string root, string app)
    {
        var framework = FrameworkOf(app);
        var project = framework.Project("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""");
        if (app == "Dying") project = project.Replace("<ItemGroup>", """<ItemGroup><RuntimeHostConfigurationOption Include="System.GC.HeapHardLimit" Value="671088640" />""", StringComparison.Ordinal);
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", project);
        if (app == "Native")
        {
            Write(root, "tests/Native.Tests/Machine.cs", """
                using System.Runtime.InteropServices;

                namespace NativeTests;

                internal static class Machine
                {
                    [DllImport("kernel32")]
                    static extern nint GetCurrentProcess();

                    [DllImport("kernel32")]
                    static extern int TerminateProcess(nint process, uint code);

                    [DllImport("libc", EntryPoint = "_exit")]
                    static extern void Exit(int code);

                    /// 창을 띄우거나 기록을 남기지 않고 바로 끝난다.
                    public static void End()
                    {
                        if (OperatingSystem.IsWindows()) _ = TerminateProcess(GetCurrentProcess(), 3);
                        else Exit(3);
                    }
                }
                """);
        }

        // xUnit은 순서를 정하지 않으면 섞는다.
        Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
            using System.Diagnostics;
            using Arith;
            {{framework.Usings}}
            using Proofmark;

            namespace {{app}}Tests;

            {{(framework.Name == "XUnit" ? "[TestMethodOrderer(typeof(Xunit.v3.UnorderedTestMethodOrderer))]" : framework.Class)}}
            public sealed class {{app}}Properties
            {
                /// 부를 때마다 쉬므로 끝나지 않아도 메모리를 다 쓰지 않는다.
                static async Task<int> Count(int n)
                {
                    await Task.Delay(1);
                    return Calc.Enough(n) ? n : await Count(n + 1);
                }

                static int Walk(int n) => Calc.Enough(n) ? n : Math.Max(n, Walk(n + 1));

            {{string.Concat(Deaths.Where(d => d.App == app).Select((d, i) => Neighbour(app, i + 1) + Property(d.Id, d.Body, framework.Test)))}}
            {{Neighbour(app, Deaths.Count(d => d.App == app) + 1)}}
            }
            """);
    }

    static void CreateClosing(string root)
    {
        Write(root, "tests/Closing.Tests/Closing.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions));
        Write(root, "tests/Closing.Tests/Properties.cs", $$"""
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace ClosingTests;

            [TestClass]
            public static class Everything
            {
                public static Journal Assembly { get; private set; } = null!;

                public static Journal Exit { get; private set; } = null!;

                [AssemblyInitialize]
                public static void Start(TestContext context)
                {
                    Assembly = new(@"{{Path.Combine(root, "assembly.log")}}");
                    Exit = new(Path.Combine(AppContext.BaseDirectory, "exit.log"));
                    AppDomain.CurrentDomain.ProcessExit += (_, _) =>
                    {
                        // 여기서 나간 예외는 프로그램을 죽이고, Windows는 그것을 알리는 창을 띄울 수 있다.
                        try
                        {
                            Exit.Dispose();
                        }
                        catch (Exception)
                        {
                        }
                    };
                }

                [AssemblyCleanup]
                public static void Stop() => Assembly.Dispose();
            }

            [TestClass]
            public sealed class ClosingProperties
            {
                static Journal journal = null!;

                [ClassInitialize]
                public static void Start(TestContext context) => journal = new(Path.Combine(AppContext.BaseDirectory, "class.log"));

                [ClassCleanup]
                public static void Stop() => journal.Dispose();

            {{string.Concat(from end in ((string Name, string Journal)[])[("Class", "journal"), ("Assembly", "Everything.Assembly"), ("Exit", "Everything.Exit")]
                            select Pair("Closing", end.Name + ".*", $"var before = {end.Journal}.Lines(); {end.Journal}.Write(\"x\"); Assert.AreEqual(before + 1, {end.Journal}.Lines());", $"{end.Journal}.Write(\"x\");"))}}
            }
            """);
    }

    static void CreateEnding(string root)
    {
        Write(root, "tests/Ending.Tests/Ending.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""",
            properties: StubApps.NoExtensions + "<GenerateTestingPlatformEntryPoint>false</GenerateTestingPlatformEntryPoint><RootNamespace>EndingTests</RootNamespace>"));
        Write(root, "tests/Ending.Tests/Program.cs", """
            using EndingTests;
            using Microsoft.Testing.Platform.Builder;

            var builder = await TestApplication.CreateBuilderAsync(args);
            SelfRegisteredExtensions.AddSelfRegisteredExtensions(builder, args);
            using var app = await builder.BuildAsync();
            // 남은 스레드를 기다리지 않는다.
            Environment.Exit(await app.RunAsync());
            """);
        Write(root, "tests/Ending.Tests/Properties.cs", $$"""
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace EndingTests;

            [TestClass]
            public sealed class EndingProperties
            {
            {{Pair("Ending", "*", "Assert.AreEqual(a + 1, Calc.Add(a, 1));", "_ = Calc.Add(a, 1);")}}
            }
            """);
    }

    /// <summary>모듈 초기화의 예외가 하는 말.</summary>
    const string StartsNowhereElse = "This app starts only where it was built.";

    static void CreateLeaving(string root) => CreatePlain(root, "Leaving", """
        [TestClass]
        public static class Everything
        {
            [AssemblyInitialize]
            public static void Start(TestContext context) => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                if (Here.Copy) throw new InvalidOperationException("This app is cleaned up only where it was built.");
            };
        }
        """);

    static void CreateStarting(string root) => CreatePlain(root, "Starting", $$"""
        internal static class Place
        {
            [System.Runtime.CompilerServices.ModuleInitializer]
            internal static void Check()
            {
                if (Here.Copy) throw new InvalidOperationException("{{StartsNowhereElse}}");
            }
        }
        """);

    /// <summary>맞는 property와 약한 property 하나씩, 그리고 <paramref name="more"/>가 든 앱.</summary>
    static void CreatePlain(string root, string app, string more)
    {
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", properties: StubApps.NoExtensions));
        Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace {{app}}Tests;

            {{more}}

            [TestClass]
            public sealed class {{app}}Properties
            {
            {{Pair(app, "*", "Assert.AreEqual(a + 1, Calc.Add(a, 1));", "_ = Calc.Add(a, 1);")}}
            }
            """);
    }
}
