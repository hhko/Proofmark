namespace Proofmark.Tests;

/// <summary>
/// 틀린 코드와 견주는 일은 proofmark test가 띄운 테스트 호스트에서만 한다. 사용자가 스스로 돌리는 <c>dotnet test</c>에는 엔진의 환경 변수가 없고, 거기서는 아무것도 달라지지 않는다. 엔진이 변수를 읽지 않은 것이 아니라
/// 프로세스가 그대로인지를 본다: 사용자의 테스트 어셈블리(생성기가 붙은 것)를 처음 불러오기 전과 property를 돌린 뒤의 환경 변수, 현재 폴더, 종료 처리, 파일, 스레드를 견준다. 변수를 빈 값으로 정한 프로세스도 같다: CI의 설정은 없는
/// 값을 빈 글자로 넘긴다.
/// 초안 밖 가정(테스트 에이전트): 결과 폴더(테스트 어셈블리 옆의 proofmark)에 쓰는 것과, 단언이 반증한 것인지 보려고 던져지는 예외를 듣는 것(<see cref="Refutations"/>)은 전부터 하던 일이라 달라진 것이 아니다.
/// </summary>
[TestClass]
public sealed class PlainRunTests
{
    /// <summary>사용자의 테스트. 본문이 몇 번 돌았는지 센다.</summary>
    const string Properties = """
        namespace Shop.Tests;

        using System.Diagnostics;
        using System.Linq;
        using System.Threading;

        public sealed class OrderProperties
        {
            public static int Checked, Awaited, Refuted;
            public static bool IsCuttable;
            public static int Thread;

            [Proposition]
            public void Total_is_kept() => Prop.Check(d =>
            {
                var prices = d.Draw(Gen.List(Gen.Int(0, 100)));
                if (Checked++ == 0) (IsCuttable, Thread) = (new StackTrace().GetFrames().Any(frame => frame.GetMethod()?.DeclaringType?.Name == "ControlledExecution"), Environment.CurrentManagedThreadId);
                if (prices.Sum() < 0) throw new InvalidOperationException("negative");
            });

            [Proposition]
            public Task Total_is_kept_later() => Prop.CheckAsync((d, _) =>
            {
                Awaited++;
                return d.Draw(Gen.Int(0, 100)) < 0 ? throw new InvalidOperationException("negative") : Task.CompletedTask;
            });

            [Proposition]
            public Task Total_is_kept_after_a_wait() => Prop.CheckAsync(async (d, _) =>
            {
                var price = d.Draw(Gen.Int(0, 100));
                await Task.Yield();
                if (price < 0) throw new InvalidOperationException("negative");
            });

            [Proposition]
            public void Total_is_small() => Prop.Check(d =>
            {
                Refuted++;
                if (d.Draw(Gen.Int(0, 1000)) is >= 10 and var total) throw new InvalidOperationException("total " + total);
            });

            [Proposition]
            public void Nothing_is_checked() => Prop.Check(d => d.Draw(Gen.Int(0, 9).Where(static _ => false)));
        }
        """;

    /// <summary>테스트 도구가 하는 일: 어셈블리를 불러와 테스트를 부른다. 그 앞과 뒤에 프로세스를 본다.</summary>
    const string Runner = """
        namespace Launch;

        using System.Collections;
        using System.Collections.Generic;
        using System.IO;
        using System.Linq;
        using System.Reflection;
        using System.Runtime.CompilerServices;
        using System.Runtime.ExceptionServices;
        using System.Runtime.Loader;
        using System.Threading;
        using Shop.Tests;

        static class Program
        {
            const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            static int left;

            static int Main()
            {
                AppDomain.CurrentDomain.ProcessExit += static (_, _) => left++;
                Look("before");
                var thread = NextThread();
                Told.Try("passes", static () => Checks());
                Told.Try("passes later", static () => ChecksLater());
                Told.Say("new threads", NextThread() - thread - 1);
                Look("after");

                Told.Try("passes after a wait", static () => ChecksAfterAWait());
                Told.Try("fails", static () => Fails());
                Told.Try("checks nothing", static () => ChecksNothing());
                Told.Say("counts", Counts());
                Look("at last");
                Told.Try("exception handler", static () =>
                {
                    ExceptionHandling.SetUnhandledExceptionHandler(static _ => false);
                    return "free";
                });
                Told.Say("left early", left);
                // 가장 나중에 맡기므로 가장 나중에 돈다. 그 사이에 엔진이 property를 다시 돌렸으면 센 것이 늘었다.
                AppDomain.CurrentDomain.ProcessExit += static (_, _) => Told.Say("at exit", $"{left} | {Counts()}");
                return 7;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            static object Checks()
            {
                new OrderProperties().Total_is_kept();
                return $"{(OrderProperties.Thread == Environment.CurrentManagedThreadId ? "here" : "elsewhere")}{(OrderProperties.IsCuttable ? ", under ControlledExecution" : "")}";
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            static object ChecksLater()
            {
                var later = new OrderProperties().Total_is_kept_later();
                later.GetAwaiter().GetResult();
                return "went on";
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            static object ChecksAfterAWait()
            {
                new OrderProperties().Total_is_kept_after_a_wait().GetAwaiter().GetResult();
                return "went on";
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            static object Fails()
            {
                new OrderProperties().Total_is_small();
                return "went on";
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            static object ChecksNothing()
            {
                new OrderProperties().Nothing_is_checked();
                return "went on";
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            static string Counts() => $"{OrderProperties.Checked} {OrderProperties.Awaited} {OrderProperties.Refuted}";

            /// <summary>관리되는 스레드는 만들 때마다 번호가 하나씩 는다. 두 번 부른 사이에 아무도 만들지 않았으면 번호가 이어진다.</summary>
            static int NextThread() => new Thread(static () => { }).ManagedThreadId;

            static void Look(string when)
            {
                Told.Say(when + " variables", string.Join('\n', Environment.GetEnvironmentVariables().Cast<DictionaryEntry>().Select(static one => $"{one.Key}={one.Value}").Order(StringComparer.Ordinal)));
                Told.Say(when + " directory", Environment.CurrentDirectory);
                Told.Say(when + " handlers", string.Join('\n', ((Type[])[typeof(AppDomain), typeof(AppContext), typeof(AssemblyLoadContext)]).SelectMany(static type => type.GetFields(Any).Where(static field => typeof(Delegate).IsAssignableFrom(field.FieldType)))
                    .SelectMany(static field => (field.GetValue(field.IsStatic ? null : field.DeclaringType == typeof(AppDomain) ? AppDomain.CurrentDomain : AssemblyLoadContext.Default) as Delegate)?.GetInvocationList().Select(one => $"{field.Name} of {one.Method.Module.Assembly.GetName().Name}") ?? [])));
                Told.Say(when + " data", string.Join('\n', ((Dictionary<string, object?>)typeof(AppContext).GetField("s_dataStore", Any)!.GetValue(null)!).Keys.Order(StringComparer.Ordinal)));
                Told.Say(when + " context", SynchronizationContext.Current);
                Told.Say(when + " files", string.Join('\n', Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(Environment.CurrentDirectory)!, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
                    .Select(static path => $"{path} {(File.Exists(path) ? new FileInfo(path).Length : -1)}")));
            }
        }
        """;

    /// <summary>proofmark test가 테스트 호스트에 거는 변수들.</summary>
    static readonly string[] Variables =
    [
        ResultFormat.Variable, ResultFormat.SessionVariable, ResultFormat.StubVariable, ResultFormat.HostVariable, ResultFormat.StubPlanVariable, ResultFormat.StubBaseVariable, ResultFormat.StubDiskVariable, ResultFormat.StubLoadsVariable,
        ResultFormat.StubPathsVariable, ResultFormat.StubAllowVariable, ResultFormat.StubShadowVariable, ResultFormat.StubTemporaryVariable,
    ];

    static readonly Lazy<(string, byte[])[]> Images = new(static () =>
    {
        var tests = ChildProgram.Tests("Shop.Tests", Properties);
        return [("Shop.Tests", tests), ("Launch", ChildProgram.Compile("Launch", Runner, tests))];
    });

    static readonly Dictionary<string, Lazy<ChildProgram>> Runs = new()
    {
        ["no variables"] = new(static () => new ChildProgram("Launch", Images.Value).Run()),
        ["empty variables"] = new(static () => new ChildProgram("Launch", Images.Value).Run(Variables.ToDictionary(static name => name, static _ => ""))),
    };

    static IEnumerable<string> Kinds => Runs.Keys;

    [ClassInitialize]
    public static void Start(TestContext context) => ChildProgram.StartAll(Runs.Values);

    [ClassCleanup]
    public static void Delete() => ChildProgram.DeleteAll(Runs.Values);

    /// <summary>property를 돌린 뒤의 프로세스가 테스트 어셈블리를 불러오기 전과 같은가.</summary>
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Process_stays_as_it_was(string kind)
    {
        var run = Runs[kind].Value;
        foreach (var when in (string[])["after", "at last"])
            foreach (var what in (string[])["variables", "directory", "data", "context"]) Assert.AreEqual(run["before " + what], run[$"{when} {what}"], $"{what}, {when}");
        Assert.AreEqual(run.At("work"), run["after directory"]);
    }

    /// <summary>프로세스의 끝이나 예외에 맡긴 일은 사용자의 것뿐이다. 던져지는 예외를 듣는 것은 전부터 있던 하나다.</summary>
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Nothing_waits_for_the_end_of_the_process(string kind)
    {
        var run = Runs[kind].Value;
        StringAssert.Contains(run["before handlers"], "ProcessExit of Launch", StringComparison.Ordinal);
        foreach (var when in (string[])["after", "at last"])
            Assert.AreEqual("FirstChanceException of Proofmark", string.Join('\n', run[when + " handlers"].Split('\n').Except(run["before handlers"].Split('\n'))), when);
        Assert.AreEqual("free", run["exception handler"]);
    }

    /// <summary>새 파일은 결과 폴더에만 생긴다.</summary>
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Only_the_results_are_written(string kind)
    {
        var run = Runs[kind].Value;
        var results = run.At("app/proofmark");
        Assert.Contains(results, run["at last files"]);
        Assert.AreEqual(run["before files"], string.Join('\n', run["at last files"].Split('\n').Where(file => !file.StartsWith(results, StringComparison.Ordinal))));
    }

    /// <summary>동기 property와, 기다리지 않는 비동기 property는 부른 스레드에서 돈다. 엔진은 스레드를 하나도 만들지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void No_thread_is_made(string kind)
    {
        var run = Runs[kind].Value;
        Assert.AreEqual("0", run["new threads"]);
        Assert.AreEqual("here", run["passes"], "The body runs on the thread of the test, and nothing stands ready to cut it.");
    }

    /// <summary>통과하는 property는 정한 만큼만 돌고, 실패는 그 자리에서 던져진다. 프로세스가 끝날 때 아무것도 다시 돌지 않고, 종료 코드는 앱이 정한 것이다.</summary>
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Property_runs_once_and_its_failure_is_thrown(string kind)
    {
        var run = Runs[kind].Value;
        Assert.AreEqual("went on", run["passes later"]);
        Assert.AreEqual("went on", run["passes after a wait"]);
        StringAssert.StartsWith(run["fails"], nameof(PropertyFailedException), StringComparison.Ordinal);
        StringAssert.Contains(run["fails"], "total 10", StringComparison.Ordinal, "The counterexample is shrunk.");
        StringAssert.StartsWith(run["checks nothing"], nameof(PropertyFailedException), StringComparison.Ordinal);
        StringAssert.StartsWith(run["counts"], $"{PropertyOptions.DefaultExamples} {PropertyOptions.DefaultExamples} ", StringComparison.Ordinal);
        Assert.AreEqual("0", run["left early"]);
        Assert.AreEqual("1 | " + run["counts"], run["at exit"]);
        Assert.AreEqual(7, run.ExitCode, run.Said);
        Assert.AreEqual("", run.Errors);
    }
}
