namespace Proofmark.Tests;

/// <summary>
/// 틀린 코드를 바꿀 때마다 제품과 테스트의 정적 상태를 처음으로 되돌린다. 남은 것이 있으면 앞의 틀린 코드에서 받아 둔 답이 뒤의 결과를 정한다. 앱을 처음 본 모습, 더럽힌 모습, 되돌린 모습을 견준다.
/// 돈 정적 생성자는 CLI가 앱에 넣은 알림으로 안다. 이 시험의 앱은 그 알림을 약속(<see cref="ResultFormat.StaticKey"/>)대로 손으로 적었다. CLI가 정말 그렇게 넣는지는 여기서 보지 않는다. 앱의 것이 아닌 어셈블리(Outside)에는 정적
/// 생성자와 모듈 초기화 메서드가 무엇을 했는지 적어 둔다.
/// 초안 밖 가정(테스트 에이전트): 되돌리는 환경 변수와 현재 폴더는 첫 property가 시작할 때(<see cref="Statics.Reach"/>)의 것이다. 스레드마다 따로인 정적 필드는 스레드 풀의 스레드에서만 본다. 앱에 불러올 수 없는 형식(쓰지 않는
/// 기능이라 어셈블리를 두지 않은 것)이 있어도, 앱이 돌듯 나머지는 되돌아온다.
/// </summary>
[TestClass]
public sealed class StaticsTests
{
    const string Outside = """
        namespace Outside;

        using System.Collections.Generic;

        public static class Diary
        {
            public static readonly List<string> Lines = [];
            public static int Count;
            public static bool Breaks;

            public static int Write(string line)
            {
                Lines.Add(line);
                return ++Count;
            }

            public static string Read()
            {
                var all = string.Join(' ', Lines);
                Lines.Clear();
                return all;
            }
        }
        """;

    const string Shop = $$"""
        namespace Shop;

        using System.CodeDom.Compiler;
        using System.Collections.Generic;
        using System.Diagnostics.CodeAnalysis;
        using System.Runtime.CompilerServices;
        using Outside;

        /// <summary>CLI가 정적 생성자에 넣는 알림. 시작에 null이 아닌 것을 받으면 제 본문을 스스로 한 번 부르고, 그 안쪽 시작에는 null을 받는다.</summary>
        static class Notice
        {
            public static void Run(Type type, Action body)
            {
                if (AppContext.GetData("{{ResultFormat.StaticKey}}") is not Func<object, object?, object?> told || told(type, null) is null)
                {
                    body();
                    return;
                }

                object end = "";
                try
                {
                    told(type, null);
                    body();
                }
                catch (Exception error)
                {
                    end = error;
                }

                if (told(type, end) is Exception thrown) throw thrown;
            }
        }

        public static class Plain
        {
            [ThreadStatic]
            public static int PerThread;

            public static int Count;
            public static string? Name;
            public static List<int>? Items;
            public static (int, string?) Pair;
            public static Tag Tag;
            static int hidden;

            public static int Property { get; set; }

            public static int Hidden { get => hidden; set => hidden = value; }

            public static class Inner
            {
                public static int Count;
            }
        }

        public struct Point
        {
            public static int Made;
        }

        /// <summary>매개변수 없는 생성자가 있는 struct. 정적 필드가 태어날 때 .NET은 이 생성자를 부르지 않는다.</summary>
        public struct Tag()
        {
            public int Number = 9;
        }

        public interface ICounted
        {
            public static int Count;
        }

        public static class Memo<T>
        {
            public static int Count;
        }

        public static class Memory
        {
            public static int Count { get => Memo<int>.Count; set => Memo<int>.Count = value; }
        }

        [ExcludeFromCodeCoverage]
        public static class Uncovered
        {
            public static int Count;
        }

        public static class Initial
        {
            public static int Rate;
            public static List<string>? Names;

            static Initial() => Notice.Run(typeof(Initial), static () => (Rate, Names) = (7, ["a"]));
        }

        public static class Source
        {
            public static int Stamp;

            static Source() => Notice.Run(typeof(Source), static () => Stamp = Diary.Write("Source"));
        }

        /// <summary>다른 형식의 정적 필드를 받아 둔다.</summary>
        public static class Copy
        {
            public static int Stamp;

            static Copy() => Notice.Run(typeof(Copy), static () =>
            {
                Stamp = Source.Stamp;
                Diary.Write("Copy");
            });
        }

        public static class Broken
        {
            public static int Value;

            static Broken() => Notice.Run(typeof(Broken), static () =>
            {
                Diary.Write("Broken");
                Value = Diary.Breaks ? throw new InvalidOperationException("broken") : 1;
            });
        }

        public static class Later
        {
            public static int Value;

            static Later() => Notice.Run(typeof(Later), static () =>
            {
                Diary.Write("Later");
                Value = 3;
            });
        }

        /// <summary>앱이 한 번도 쓰지 않는 형식.</summary>
        public static class Idle
        {
            public static int Value;

            static Idle() => Notice.Run(typeof(Idle), static () => Value = Diary.Write("Idle"));
        }

        /// <summary>환경 변수를 정하고 받아 두는 형식.</summary>
        public static class Settings
        {
            public static string? Mode;

            static Settings() => Notice.Run(typeof(Settings), static () =>
            {
                Environment.SetEnvironmentVariable("SHOP_MODE", "test");
                Mode = Environment.GetEnvironmentVariable("SHOP_CHANGED");
            });
        }

        static class Setup
        {
            [ModuleInitializer]
            internal static void Register() => Diary.Write("Setup");

            [ModuleInitializer]
            [GeneratedCode("tool", "1.0")]
            internal static void Generated() => Diary.Write("Generated");

            [ModuleInitializer]
            [CompilerGenerated]
            internal static void Compiled() => Diary.Write("Compiled");
        }

        [GeneratedCode("tool", "1.0")]
        static class Registrations
        {
            [ModuleInitializer]
            internal static void Register() => Diary.Write("Registrations");
        }

        static class Unlucky
        {
            [ModuleInitializer]
            internal static void Register()
            {
                Diary.Write("Unlucky");
                if (Diary.Breaks) throw new InvalidOperationException("twice");
            }
        }

        static class Last
        {
            [ModuleInitializer]
            internal static void Register() => Diary.Write("Last");
        }
        """;

    /// <summary>쓰지 않는 기능의 형식 하나가, 두지 않은 어셈블리의 것을 물려받는 앱.</summary>
    const string Partial = """
        namespace Partial;

        using System.Runtime.CompilerServices;

        public static class Plain
        {
            public static int Count;
            public static int Starts;

            [ModuleInitializer]
            internal static void Start() => Starts++;
        }

        public sealed class Integration : Absent.Plugin;
        """;

    const string Program = """
        namespace Proofmark.Tests;

        using System.Collections.Generic;
        using System.IO;
        using System.Linq;
        using System.Reflection;
        using System.Threading;
        using Outside;
        using Shop;

        static class Program
        {
            static readonly Assembly[] Own = [typeof(Plain).Assembly];

            static void Main(string[] args)
            {
                if (args is [])
                {
                    Told.Try("renewed", static () =>
                    {
                        Partial.Plain.Count = 5;
                        Statics.Renew([typeof(Partial.Plain).Assembly]);
                        return Partial.Plain.Count;
                    });
                    Told.Try("initialized", static () =>
                    {
                        Partial.Plain.Starts = 0;
                        Statics.Initialize([typeof(Partial.Plain).Assembly]);
                        return Partial.Plain.Starts;
                    });
                    return;
                }

                AppContext.SetData("Shop.Given", "given");
                Statics.Watch();
                _ = (Copy.Stamp, Initial.Rate, Broken.Value, Later.Value, Settings.Mode);
                Told.Say("at first", Diary.Read());
                Statics.Reach();
                Look("fresh");

                Soil(args[0]);
                Look("dirty");
                var stamp = Source.Stamp;
                Statics.Renew(Own);
                Told.Say("order", Diary.Read());
                Told.Say("new stamps", Source.Stamp > stamp && Copy.Stamp == Source.Stamp);
                Told.Say("broken", Statics.IsBroken);
                Look("renewed");

                Soil(args[0]);
                Diary.Breaks = true;
                Statics.Renew(Own);
                Told.Say("broken when one throws", Statics.IsBroken);
                Told.Say("order when one throws", Diary.Read());
                Look("renewed when one throws");

                Soil(args[0]);
                Diary.Breaks = false;
                Statics.Renew(Own);
                Told.Say("broken again", Statics.IsBroken);
                Told.Say("order again", Diary.Read());
                Told.Say("value again", Broken.Value);
                Look("renewed again");

                Diary.Breaks = true;
                Told.Try("initialized", static () =>
                {
                    Statics.Initialize(Own);
                    return Diary.Read();
                });

                var isClean = false;
                for (var round = 0; round < 5 && !isClean; round++)
                {
                    Together(static () => Plain.PerThread = 5);
                    Statics.Renew(Own);
                    isClean = Together(static () => Plain.PerThread).All(static left => left == 0);
                }

                Told.Say("threads of the pool", isClean);

                // 처음의 현재 폴더가 없어졌다.
                Environment.CurrentDirectory = args[0];
                Directory.Delete(Path.Combine(Path.GetDirectoryName(args[0])!, "work"));
                Told.Try("without its folder", static () =>
                {
                    Plain.Count = 5;
                    Statics.Renew(Own);
                    return Plain.Count;
                });
            }

            /// <summary>앱이 도는 동안 바꾸는 것들.</summary>
            static void Soil(string folder)
            {
                (Plain.Count, Plain.Name, Plain.Items, Plain.Pair, Plain.Property, Plain.Hidden, Plain.Inner.Count) = (1, "b", [1, 2], (1, "b"), 1, 1, 1);
                (Point.Made, ICounted.Count, Memory.Count, Uncovered.Count, Plain.Tag.Number) = (1, 1, 1, 1, 1);
                (Initial.Rate, Later.Value, Settings.Mode) = (8, 4, "other");
                Initial.Names!.Add("b");
                foreach (var (name, value) in ((string, string?)[])[("SHOP_NEW", "new"), ("SHOP_CHANGED", "other"), ("SHOP_REMOVED", null), ("SHOP_EMPTY", "full"), ("SHOP_MODE", "other")]) Environment.SetEnvironmentVariable(name, value);
                Environment.CurrentDirectory = folder;
                AppContext.SetData("Shop.Rate", 5);
                AppDomain.CurrentDomain.SetData("Shop.Name", "b");
                Diary.Count += 100;
            }

            static void Look(string when)
            {
                foreach (var (name, value) in ((string, object?)[])[
                    ("count", Plain.Count), ("name", Plain.Name), ("items", Plain.Items?.Count), ("pair", Plain.Pair), ("property", Plain.Property), ("private field", Plain.Hidden), ("inner class", Plain.Inner.Count), ("struct", Point.Made),
                    ("struct that has a constructor", Plain.Tag.Number), ("interface", ICounted.Count), ("generic class", Memory.Count), ("uncovered class", Uncovered.Count), ("initial value", Initial.Rate), ("initial list", string.Join(',', Initial.Names!)), ("another initial value", Later.Value),
                    ("value taken from a variable", Settings.Mode), ("new variable", Variable("SHOP_NEW")), ("changed variable", Variable("SHOP_CHANGED")), ("removed variable", Variable("SHOP_REMOVED")), ("empty variable", Variable("SHOP_EMPTY")),
                    ("variable set by an initializer", Variable("SHOP_MODE")), ("directory", Path.GetFileName(Environment.CurrentDirectory)), ("context data", AppContext.GetData("Shop.Rate")), ("domain data", AppDomain.CurrentDomain.GetData("Shop.Name")),
                    ("given data", AppContext.GetData("Shop.Given"))])
                    Told.Say($"{when}: {name}", value);
                Told.Say($"{when}: count outside", Diary.Count);
            }

            static string Variable(string name) => Environment.GetEnvironmentVariable(name) is { } value ? $"'{value}'" : "none";

            /// <summary>스레드 풀의 서로 다른 스레드 넷에서 한 번씩 한다.</summary>
            static List<int> Together(Func<int> work)
            {
                ThreadPool.SetMinThreads(8, 8);
                List<int> all = [];
                using Barrier meet = new(5);
                for (var at = 0; at < 4; at++)
                    ThreadPool.UnsafeQueueUserWorkItem(_ =>
                    {
                        var one = work();
                        lock (all) all.Add(one);
                        meet.SignalAndWait();
                        meet.SignalAndWait();
                    }, null);
                meet.SignalAndWait();
                meet.SignalAndWait();
                return all;
            }
        }
        """;

    static readonly Lazy<(string, byte[])[]> Images = new(static () =>
    {
        var outside = ChildProgram.Library("Outside", Outside);
        var shop = ChildProgram.Library("Shop", Shop, outside);
        var partial = ChildProgram.Library("Partial", Partial, ChildProgram.Library("Absent", "namespace Absent; public abstract class Plugin;"));
        return [("Outside", outside), ("Shop", shop), ("Partial", partial), ("Proofmark.Tests", ChildProgram.Compile("Proofmark.Tests", Program, outside, shop, partial))];
    });

    static readonly Lazy<ChildProgram> Run = new(static () =>
    {
        ChildProgram child = new("Proofmark.Tests", Images.Value);
        return child.Run(new Dictionary<string, string>(child.Planned("Shop")) { ["SHOP_CHANGED"] = "first", ["SHOP_REMOVED"] = "first", ["SHOP_EMPTY"] = "" }, child.At("temporary"));
    });

    static readonly Lazy<ChildProgram> RunOfPart = new(static () =>
    {
        ChildProgram child = new("Proofmark.Tests", Images.Value);
        return child.Run(child.Planned("Partial"));
    });

    [ClassInitialize]
    public static void Start(TestContext context) => ChildProgram.StartAll([Run, RunOfPart]);

    [ClassCleanup]
    public static void Delete() => ChildProgram.DeleteAll([Run, RunOfPart]);

    /// <summary>되돌린 모습은 처음과 같다. 두 번째에도, 정적 생성자 하나가 던져도 같다.</summary>
    [TestMethod]
    [DataRow("count", "0")]
    [DataRow("name", "null")]
    [DataRow("items", "null")]
    [DataRow("pair", "(0, )")]
    [DataRow("property", "0")]
    [DataRow("private field", "0")]
    [DataRow("inner class", "0")]
    [DataRow("struct", "0")]
    [DataRow("struct that has a constructor", "0")]
    [DataRow("interface", "0")]
    [DataRow("generic class", "0")]
    [DataRow("initial value", "7")]
    [DataRow("initial list", "a")]
    [DataRow("another initial value", "3")]
    [DataRow("value taken from a variable", "first")]
    [DataRow("new variable", "none")]
    [DataRow("changed variable", "'first'")]
    [DataRow("removed variable", "'first'")]
    [DataRow("empty variable", "''")]
    [DataRow("variable set by an initializer", "'test'")]
    [DataRow("directory", "work")]
    [DataRow("context data", "null")]
    [DataRow("domain data", "null")]
    public void State_is_as_at_first(string name, string first)
    {
        Assert.AreEqual(first, Run.Value["fresh: " + name]);
        Assert.AreNotEqual(first, Run.Value["dirty: " + name], "The state did change.");
        foreach (var when in (string[])["renewed", "renewed when one throws", "renewed again"]) Assert.AreEqual(first, Run.Value[$"{when}: {name}"], when);
    }

    /// <summary>사용자는 테스트를 돕는 클래스에도 [ExcludeFromCodeCoverage]를 붙인다. 도구가 만든 것이 아니다.</summary>
    [TestMethod]
    public void State_of_a_class_left_out_of_coverage_is_as_at_first()
    {
        Assert.AreEqual("1", Run.Value["dirty: uncovered class"]);
        Assert.AreEqual("0", Run.Value["renewed: uncovered class"]);
    }

    /// <summary>돈 정적 생성자만, 끝난 차례대로 다시 돈다. 그래서 다른 형식에서 받아 둔 값도 새것이다.</summary>
    [TestMethod]
    public void Initializers_that_ran_run_again_in_order()
    {
        StringAssert.EndsWith(Run.Value["at first"], "Source Copy Broken Later", StringComparison.Ordinal);
        foreach (var when in (string[])["order", "order when one throws", "order again"]) Assert.AreEqual("Source Copy Broken Later", Run.Value[when], when);
        Assert.AreEqual("True", Run.Value["new stamps"]);
    }

    /// <summary>던진 정적 생성자가 있는 동안의 결과는 쓰지 않아야 하므로, 있었는지 안다. 다음에 던지지 않으면 잊는다.</summary>
    [TestMethod]
    public void Initializer_that_throws_is_known_until_the_next_time()
    {
        Assert.AreEqual("False", Run.Value["broken"]);
        Assert.AreEqual("True", Run.Value["broken when one throws"]);
        Assert.AreEqual("False", Run.Value["broken again"]);
        Assert.AreEqual("1", Run.Value["value again"]);
    }

    /// <summary>앱의 것이 아닌 어셈블리의 상태와, 앱의 코드가 돌기 전에 있던 자료는 그대로다.</summary>
    [TestMethod]
    public void Other_state_stays()
    {
        Assert.AreEqual("given", Run.Value["renewed: given data"]);
        Assert.IsGreaterThan(100, int.Parse(Run.Value["renewed: count outside"], System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>모듈 초기화 메서드도 다시 돈다. 컴파일러나 도구가 만든 것은 다시 돌지 않는다. 하나가 던져도 나머지는 돈다.</summary>
    [TestMethod]
    public void Module_initializers_of_the_app_run_again()
    {
        StringAssert.StartsWith(Run.Value["at first"], "Setup Generated Compiled Registrations Unlucky Last ", StringComparison.Ordinal);
        Assert.AreEqual("Setup Unlucky Last", Run.Value["initialized"]);
    }

    [TestMethod]
    public void State_of_each_pool_thread_is_as_at_first() => Assert.AreEqual("True", Run.Value["threads of the pool"]);

    [TestMethod]
    [DataRow("renewed", "0")]
    [DataRow("initialized", "1")]
    public void Type_that_cannot_be_loaded_does_not_stop_the_rest(string name, string left) => Assert.AreEqual(left, RunOfPart.Value[name]);

    [TestMethod]
    public void Folder_that_is_gone_does_not_stop_the_rest() => Assert.AreEqual("0", Run.Value["without its folder"]);
}
