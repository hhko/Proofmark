namespace Proofmark.Cli.Tests;

/// <summary>
/// 답이 아니라 차례만 보는 property는 고르지 않는다(Q674). 틀린 코드는 곧바로 끝나므로, 아직 끝나지 않은 일과 섞이는 차례만 단언해도 단언으로 떨어지고 거부로 세어진다.
/// 테스트 코드가 작업을 얻는 부름은 그 자리에서 곧장 기다리거나 그대로 돌려줘야 한다.
/// 제품의 생성자가 띄운 일은 그 본문도 틀려지므로(Q613) 그것만으로는 빼지 않는다. 본문 없이 제때 취소되는 .NET의 토큰만 원래대로 남아 시간을 드러낸다.
/// 시계와 스레드를 쓰는 것은 <see cref="ClosedCodeReachTests"/>가 본다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>까닭은 시간의 것과 같이 <c>can see time or order</c>로 시작하고, 사용자가 쓴 자리의 이름이 있다. 제품의 생성자면 그 형식의 이름이다.</item>
/// <item>맞는데 빠지는 모양(받아 두었다가 답만 보는 것, <c>Task.WhenAll</c>의 답만 보는 것)은 여기 적지 않는다. 안전하게 고를 방법이 생기면 골라도 된다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class ClosedCodeOrderTests
{
    const string Store = """
        using System.Collections.Generic;
        using System.Threading;

        namespace Store;

        public static class Later
        {
            public static async Task<int> Twice(int x) { await Task.Delay(x); return 2 * x; }
            public static async ValueTask<int> Thrice(int x) { await Task.Delay(x); return 3 * x; }
            public static async IAsyncEnumerable<int> Upto(int x) { for (var i = 0; i < x; i++) { await Task.Yield(); yield return i; } }
        }

        public interface IRates { Task<int> Of(int x); Task Keep(int x); }

        /// <summary>잠금과 취소를 만들어 둔다. 띄워 둔 일은 없다.</summary>
        public sealed class Till(IRates rates) : IAsyncDisposable
        {
            readonly SemaphoreSlim gate = new(1, 1);
            readonly CancellationTokenSource closing = new();

            public async Task<int> Sell(int x)
            {
                await gate.WaitAsync(closing.Token);
                try { await rates.Keep(x); return x * await rates.Of(x); }
                finally { gate.Release(); }
            }

            public ValueTask DisposeAsync() { closing.Cancel(); return default; }
        }

        /// <summary>생성자가 제 일을 띄우고 시각을 적어 둔다.</summary>
        public sealed class Cache
        {
            readonly Dictionary<int, int> kept = [];
            readonly Timer cleaning;

            public Cache()
            {
                cleaning = new(_ => Clean(), null, 1000, 1000);
                _ = Task.Run(() => Clean());
            }

            public DateTime Made { get; } = DateTime.UtcNow;

            public int Twice(int x) { lock (kept) return kept[x] = 2 * x; }

            void Clean() { lock (kept) kept.Clear(); }
        }

        public sealed class Session
        {
            public CancellationToken Closing { get; } = new CancellationTokenSource(40).Token;
            public void Work() => Thread.Sleep(150);
        }

        public static class Shift
        {
            public static readonly CancellationToken Closing;
            static Shift() { var source = new CancellationTokenSource(); source.CancelAfter(40); Closing = source.Token; }
            public static void Work() => Thread.Sleep(150);
        }
        """;

    /// <summary>property 하나와 클래스의 다른 멤버. Place는 까닭에 나와야 하는 자리다. {{class}}는 그 줄의 클래스다.</summary>
    sealed record Row(string Body, string Members = "", string Place = "App.Tests.{{class}}.P");

    /// <summary>제품의 답을 받은 뒤에 적는다. 적힌 차례에 제품이 얼마나 늦었는지가 드러난다.</summary>
    const string Note = "static async Task Note(List<int> log, int n) { await Later.Twice(n); log.Add(n); }";

    const string NoteThenZero = "CollectionAssert.AreEqual(new[] { 0, x }, log);";

    /// <summary>저마다 규칙을 다르게 잘못 옮긴 구현을 막는다. 까닭은 줄마다 있다. 앞의 셋과 토큰의 둘을 틀린 코드로 불러 보니 단언으로 떨어져 거부로 세어졌다: 고르면 거짓 증명이다.</summary>
    static readonly Dictionary<string, Row> OnlyOrder = new(StringComparer.Ordinal)
    {
        ["not finished yet"] = new("var done = false; async Task Watch() { await Later.Twice(x); done = true; } var later = Watch(); Assert.IsFalse(done); await later;"),
        ["kept in a variable"] = new("var later = Note(log, x); log.Add(0); await later; " + NoteThenZero, Note),
        // 변수에 두지 않고 제 메서드에 넘긴다. 넘겨받은 쪽은 저마다 곧장 기다린다.
        ["given to a helper of its own"] = new("await Both(Note(log, 20), Note(log, 1)); CollectionAssert.AreEqual(new[] { 1, 20 }, log);", Note + " static async Task Both(Task first, Task second) { await first; await second; }"),
        // 기다리는 것은 WhenAll의 작업이고, 얻은 둘은 함께 돈다.
        ["two that run together"] = new("await Task.WhenAll(Note(log, 20), Note(log, 1)); CollectionAssert.AreEqual(new[] { 1, 20 }, log);", Note),
        // 부르는 것이 사용자의 메서드가 아니라 .NET의 Func.Invoke다.
        ["given by a delegate"] = new("Func<Task> note = () => Note(log, x); var later = note(); log.Add(0); await later; " + NoteThenZero, Note),
        // 작업을 돌려주는 부름은 모두 곧장 기다린다. 작업은 목록 안에 있었다.
        ["made by a query"] = new("foreach (var one in new[] { 20, 1 }.Select(n => Note(log, n)).ToList()) await one; CollectionAssert.AreEqual(new[] { 1, 20 }, log);", Note),
        ["thrown away"] = new("_ = Note(log, x); Assert.IsEmpty(log);", Note),
        // ValueTask는 곧장 기다려도 지역 변수를 거친다.
        ["a value task in a variable"] = new("var later = Soon(log, x); log.Add(0); await later; " + NoteThenZero, "static async ValueTask Soon(List<int> log, int n) { await Later.Twice(n); log.Add(n); }"),
        ["kept after ConfigureAwait"] = new("var later = Note(log, x).ConfigureAwait(false); log.Add(0); await later; " + NoteThenZero, Note),
        ["kept as an awaiter"] = new("var later = Note(log, x).GetAwaiter(); log.Add(0); later.GetResult(); " + NoteThenZero, Note),
        // 그대로 돌려주지만 그 사이에 다른 일을 한다. Debug에서는 곧장 돌려줘도 지역 변수를 거친다.
        ["returned after something else"] = new("await Start(log, x); " + NoteThenZero, Note + " static Task Start(List<int> log, int n) { var later = Note(log, n); log.Add(0); return later; }", "App.Tests.{{class}}.Start"),
        ["returned through a finally"] = new("await Start(log, x); " + NoteThenZero, Note + " static Task Start(List<int> log, int n) { try { return Note(log, n); } finally { log.Add(0); } }", "App.Tests.{{class}}.Start"),
        ["started by the constructor of the test class"] = new("Assert.IsEmpty(early); await noted;", Note + " readonly List<int> early = []; readonly Task noted; public {{class}}() => noted = Note(early, 1);", "App.Tests.{{class}}"),
        // 생성자는 틀리게 하지 않고 .NET의 타이머에는 틀리게 할 본문이 없다. 곧바로 끝나는 틀린 Work 뒤에는 아직 취소되지 않았다.
        ["a token that a constructor of the product cancels later"] = new("var session = new Session(); session.Work(); Assert.IsTrue(session.Closing.IsCancellationRequested);", Place: "Store.Session"),
        ["a token that the static initialization of the product cancels later"] = new("var closing = Shift.Closing; Shift.Work(); Assert.IsTrue(closing.IsCancellationRequested);", Place: "Store.Shift"),
    };

    /// <summary>차례를 볼 수 없는 흔한 모양. 빠지면 맞게 쓴 property가 증명되지 않는다.</summary>
    static readonly Dictionary<string, Row> Ordinary = new(StringComparer.Ordinal)
    {
        ["awaited at once"] = new("Assert.AreEqual(5 * x, await Later.Twice(x) + await Later.Thrice(x));"),
        ["awaited without the context"] = new("Assert.AreEqual(5 * x, await Later.Twice(x).ConfigureAwait(false) + await Later.Thrice(x).ConfigureAwait(false));"),
        ["blocks for the answer"] = new("Assert.AreEqual(7 * x, Later.Twice(x).GetAwaiter().GetResult() + Later.Twice(x).Result + Later.Thrice(x).AsTask().Result);"),
        ["one after another"] = new("await Note(log, 2); await Note(log, 1); CollectionAssert.AreEqual(new[] { 2, 1 }, log);", Note),
        // 부름과 기다림 사이에 갈림이 있다.
        ["one of two"] = new("Assert.AreEqual(2 * x, await (x > 50 ? Later.Twice(x) : Later.Twice(x)));"),
        ["handed on by a helper"] = new("Assert.AreEqual(2 * x, await Ask(x));", "static Task<int> Ask(int y) { if (y > 50) { return Later.Twice(y); } return y switch { > 25 => Later.Twice(y), _ => Later.Twice(y) }; }"),
        ["a stream and an async resource"] = new("await using var till = new Till(new Rates()); var sum = 0; await foreach (var one in Later.Upto(3)) sum += one; Assert.AreEqual(3, sum);", Rates),
        // 메모리에 둔 가짜. 끝난 작업을 돌려준다.
        ["a fake that answers with a task"] = new("Assert.AreEqual(2 * x, await new Till(new Rates()).Sell(x));", Rates),
        // 띄운 일의 본문도 틀려지므로 제때 도는 원래 일이 없다.
        ["a product that starts work of its own"] = new("Assert.AreEqual(2 * x, new Cache().Twice(x));"),
        ["a source that is already set"] = new("var gate = new TaskCompletionSource<int>(); gate.SetResult(x); Assert.AreEqual(2 * x, await Later.Twice(await gate.Task));"),
    };

    const string Rates = "sealed class Rates : IRates { readonly List<int> kept = []; public Task<int> Of(int x) => Task.FromResult(2); public Task Keep(int x) { kept.Add(x); return Task.CompletedTask; } }";

    static readonly IReadOnlyDictionary<string, Row> Rows = OnlyOrder.Concat(Ordinary).ToDictionary(StringComparer.Ordinal);

    static string ClassOf(string name) => "Row" + Rows.Keys.ToList().IndexOf(name);

    static string InClass(string name, string text) => text.Replace("{{class}}", ClassOf(name), StringComparison.Ordinal);

    /// <summary>줄마다 클래스 하나. 앱은 구성마다 하나다: Debug는 답을 지역 변수에 두었다가 돌려주고, Release는 비동기 메서드의 상태를 구조체로 만든다.</summary>
    static readonly Lazy<IReadOnlyDictionary<string, PlannedProperty>[]> Plans = new(() =>
    [
        .. new[] { false, true }.Select(static optimized => TestApps.Plan(TestFramework.MSTest, [TestApps.Source(TestFramework.MSTest, "using Store;\n" + string.Join('\n', Rows.Select(static r => $$"""
            {{TestFramework.MSTest.Class}}
            public sealed class {{ClassOf(r.Key)}}
            {
                {{TestFramework.MSTest.Test}}
                public Task P() => Prop.CheckAsync(async (d, stop) =>
                {
                    var x = d.Draw(Gen.Int(1, 100));
                    List<int> log = [];
                    {{r.Value.Body}}
                });
                {{InClass(r.Key, r.Value.Members)}}
            }
            """)))], product: Store, optimized: optimized).ToDictionary(static p => p.Id!, StringComparer.Ordinal)),
    ]);

    static IEnumerable<PlannedProperty> Planned(string name) => Plans.Value.Select(plan => plan[$"App.Tests.{ClassOf(name)}.P"]);

    public static IEnumerable<string> OnlyOrderNames => OnlyOrder.Keys;

    public static IEnumerable<string> OrdinaryNames => Ordinary.Keys;

    [TestMethod]
    [DynamicData(nameof(OnlyOrderNames))]
    public void A_property_that_can_see_only_order_is_left_out(string name)
    {
        foreach (var property in Planned(name))
        {
            Assert.IsNotNull(property.LeftOut, $"It sees only when things end, but it is chosen: {property.Reach}.");
            Assert.StartsWith("can see time or order", property.LeftOut);
            Assert.Contains(InClass(name, Rows[name].Place), property.LeftOut);
            Assert.DoesNotContain("<", property.LeftOut, "The name is one that the compiler made.");
        }
    }

    [TestMethod]
    [DynamicData(nameof(OrdinaryNames))]
    public void A_property_that_waits_at_once_is_chosen(string name)
    {
        foreach (var property in Planned(name)) Assert.IsNull(property.LeftOut);
    }
}
