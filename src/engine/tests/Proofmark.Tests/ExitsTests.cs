namespace Proofmark.Tests;

/// <summary>
/// 앱이 "프로세스가 끝날 때" 하라고 맡긴 일(<see cref="AppDomain.ProcessExit"/>)을, 앱의 상태를 버릴 때 한다. 맡긴 차례대로 한 번만 하고, 프로세스가 정말 끝날 때 다시 하지 않는다.
/// </summary>
[TestClass]
public sealed class ExitsTests
{
    const string Outside = """
        namespace Outside;

        using System.Collections.Generic;

        public static class Diary
        {
            public static readonly List<string> Lines = [];

            public static void LeaveIt() => AppDomain.CurrentDomain.ProcessExit += static (_, _) => Lines.Add("outside");

            public static string Read()
            {
                var all = string.Join(' ', Lines);
                Lines.Clear();
                return all;
            }
        }
        """;

    const string Shop = """
        namespace Shop;

        using Outside;

        public sealed class Server(string name)
        {
            public static void LeaveIt(string name) => AppDomain.CurrentDomain.ProcessExit += (sender, e) => Diary.Lines.Add(name + (sender == AppDomain.CurrentDomain && e == EventArgs.Empty ? "" : "?"));

            public static void LeaveWhatThrows() => AppDomain.CurrentDomain.ProcessExit += static (_, _) =>
            {
                Diary.Lines.Add("throws");
                throw new InvalidOperationException("already closed");
            };

            /// <summary>끝나면서 또 맡긴다.</summary>
            public static void LeaveMore() => AppDomain.CurrentDomain.ProcessExit += static (_, _) => LeaveIt("more");

            public void Start() => AppDomain.CurrentDomain.ProcessExit += Stop;

            public void Cancel() => AppDomain.CurrentDomain.ProcessExit -= Stop;

            void Stop(object? sender, EventArgs e) => Diary.Lines.Add(name);
        }
        """;

    const string Program = """
        namespace Proofmark.Tests;

        using System.Collections.Generic;
        using System.Reflection;
        using Outside;
        using Shop;

        static class Program
        {
            static readonly HashSet<Assembly> Own = [typeof(Server).Assembly];

            static void Main()
            {
                Told.Try("nothing left", static () => Run());

                Server.LeaveIt("first");
                Diary.LeaveIt();
                Server.LeaveWhatThrows();
                Server cart = new("cart"), cancelled = new("cancelled");
                cart.Start();
                cart.Start();
                cancelled.Start();
                cancelled.Cancel();
                Server.LeaveIt("last");
                Told.Try("in order", static () => Run());
                Told.Try("again", static () => Run());

                Server.LeaveMore();
                Told.Try("left while leaving", static () => Run());
                Told.Try("and then", static () => Run());

                Server.LeaveIt("at the very end");
                AppDomain.CurrentDomain.ProcessExit += static (_, _) => Told.Say("at exit", Diary.Read());
            }

            static string Run()
            {
                Exits.Run(Own);
                return Diary.Read();
            }
        }
        """;

    static readonly Lazy<ChildProgram> Child = new(static () =>
    {
        var outside = ChildProgram.Library("Outside", Outside);
        var shop = ChildProgram.Library("Shop", Shop, outside);
        return new ChildProgram("Proofmark.Tests", ("Outside", outside), ("Shop", shop), ("Proofmark.Tests", ChildProgram.Compile("Proofmark.Tests", Program, outside, shop))).Run();
    });

    [ClassCleanup]
    public static void Delete() => ChildProgram.DeleteAll([Child]);

    /// <summary>하나가 던져도 나머지를 하고, 앱이 거둔 것은 하지 않는다. 두 번 맡긴 것은 두 번 한다.</summary>
    [TestMethod]
    public void Work_left_by_the_app_is_done_in_order() => Assert.AreEqual("first throws cart cart last", Child.Value["in order"]);

    [TestMethod]
    public void Work_is_done_once() => Assert.AreEqual("", Child.Value["again"]);

    /// <summary>끝나면서 또 맡긴 것도 잃지 않는다.</summary>
    [TestMethod]
    public void Work_left_while_leaving_is_done_the_next_time() => Assert.AreEqual("more", Child.Value["left while leaving"] + Child.Value["and then"]);

    [TestMethod]
    public void Nothing_left_is_nothing_done() => Assert.AreEqual("", Child.Value["nothing left"]);

    /// <summary>프로세스가 정말 끝날 때는 다른 어셈블리가 맡긴 것과, 앱이 그 뒤에 맡긴 것만 한다.</summary>
    [TestMethod]
    public void Work_of_others_waits_for_the_end_of_the_process()
    {
        Assert.AreEqual("outside at the very end", Child.Value["at exit"]);
        Assert.AreEqual(0, Child.Value.ExitCode, Child.Value.Said);
    }
}
