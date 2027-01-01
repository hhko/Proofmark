using static Proofmark.Cli.Tests.FreshApp;
using static Proofmark.Cli.Tests.HandMade;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 틀린 코드가 답을 끝까지 만들지 못해 null을 낸 실행(#226). 뮤텍스처럼 만들기만 해도 운영체제의 것을 여는 형식이 그렇다. 그 실행은 떨어져도 거부로 세지 않는다: 답이 있는지만 묻는 약한 property도 떨어지기 때문이다.
/// 판정은 실제 앱에서 얻고, 리포트까지 이어 본다.
/// 초안 밖 가정(테스트 에이전트): 까닭의 이름은 <c>no-answer</c>이고 detail에는 만들지 못한 형식의 이름이 이름공간까지 나온다. 작업이나 튜플에 담겼으면 그 안의 만들지 못한 형식을 말한다. 통과한 실행은 null을 냈어도 <c>passed</c>다.
/// 엔진 stub을 하나도 거부하지 못한 property는 scrambled로 한 번 더 돈다(#368). 거기서도 만들지 못한 것은 null이라 까닭이 같다. 한 실행에서 여러 메서드를 불렀으면, 엉뚱한 답으로 바꾼 부름이 만들지 못한 것만 없던 일이 된다.
/// null을 낸 실행이 단언이 아닌 예외로 끝났을 때의 까닭은 정하지 않아 시험하지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunNoAnswerTests
{
    const string Mutex = "System.Threading.Mutex", Signal = "System.Threading.AutoResetEvent";

    const string Product = """
        using System;
        using System.Threading;
        using System.Threading.Tasks;

        namespace Doors;

        public interface IDoor { Mutex Lock { get; } }
        public sealed class Door : IDoor { public Mutex Lock => new(); }
        public sealed class Gate { internal readonly Mutex held = new(); }

        public static class Make
        {
            public static Mutex Lock(int x) => new();
            public static Mutex? NoLock(int x) => null;
            public static Uri? NoLink(int x) => null;
            public static Task<AutoResetEvent> Later(int x) => Task.FromResult(new AutoResetEvent(false));
            public static T Pick<T>(T one) => one;
            public static void Out(int x, out Mutex made) => made = new();
            public static Tuple<Mutex, int> Pair(int x) => Tuple.Create(new Mutex(), x);
            public static IDoor Door(int x) => new Door();
            public static int Next(int x) => x + 1;
            public static (Gate Gate, int Count) Count(Gate gate, int x) => (gate, x);
        }
        """;

    /// <summary>답이 있는지만 묻는 property와, 만들지 못한 형식. null을 내는 길마다 하나씩이다: 한 길에서만 적는 구현은 나머지에서 떨어진다.</summary>
    static readonly Dictionary<string, (string Body, string Type)> Weak = new(StringComparer.Ordinal)
    {
        ["an answer"] = ("Assert.IsNotNull(Make.Lock(x));", Mutex),
        ["an answer in a task"] = ("Assert.IsNotNull(await Make.Later(x));", Signal),
        ["an answer of a generic method"] = ("Assert.IsNotNull(Make.Pick(new System.Threading.AutoResetEvent(false)));", Signal),
        ["an answer through out"] = ("Make.Out(x, out var made); Assert.IsNotNull(made);", Mutex),
        ["an answer in a tuple"] = ("Assert.IsNotNull(Make.Pair(x).Item1);", Mutex),
        // 문은 만들 수 있다. 그 문의 멤버가 만들지 못한다.
        ["an answer of a made object"] = ("Assert.IsNotNull(Make.Door(x).Lock);", Mutex),
        // Count도 문 안의 것을 만들지 못하지만, scrambled는 그 답을 바꾸어 준다. 그때 Lock이 적은 것까지 지우는 구현은 아래 셋을 거부로 센다.
        ["an answer before one that is replaced"] = ("var made = Make.Lock(x); _ = Make.Count(new Gate(), x); Assert.IsNotNull(made);", Mutex),
        ["an answer after one that is replaced"] = ("_ = Make.Count(new Gate(), x); Assert.IsNotNull(Make.Lock(x));", Mutex),
        [Kept] = ("if (!isKept) { isKept = true; kept = Make.Lock(x); } else { _ = Make.Count(new Gate(), x); Assert.IsNotNull(kept); }", Mutex),
    };

    const string Kept = "an answer that an earlier case kept";

    /// <summary>첫 사례의 답을 담아 두는 테스트 쪽의 필드.</summary>
    const string KeptFields = "static bool isKept; static System.Threading.Mutex? kept; ";

    /// <summary>거부로 세는 것이 그대로인 property와 거부한 수. 거부하지 못한 것이 있으면 그 까닭도. 엔진 stub을 하나도 거부하지 못했으면 scrambled까지 셋이다.</summary>
    static readonly Dictionary<string, (string Body, int Rejected, int Total, string? Reason)> Others = new(StringComparer.Ordinal)
    {
        // 같은 앱의 다른 property, 앞에서 이미 떨어진 property: null을 낸 실행이 아니다. 부를 수 있는지만 보고 막으면 여기서 떨어진다.
        ["neighbor"] = ("Assert.AreEqual(x + 1, Make.Next(x));", 2, 2, null),
        ["fails before the answer"] = ("Assert.AreEqual(x + 1, Make.Next(x)); Assert.IsNotNull(Make.Lock(x));", 2, 2, null),
        // negative는 앞에서 떨어지고 default만 null까지 간다.
        ["one of the two"] = ("Assert.IsGreaterThanOrEqualTo(0, Make.Next(x)); Assert.IsNotNull(Make.Lock(x));", 1, 2, "no-answer"),
        // 원래 코드가 낸 null은 상관없다. 만들 수 있는 형식이면 틀린 코드가 물건을 내어 떨어지고, 아니면 통과한다.
        ["nothing, of a class that can be made"] = ("Assert.IsNull(Make.NoLink(x));", 2, 2, null),
        ["nothing, of a class that cannot be made"] = ("Assert.IsNull(Make.NoLock(x));", 0, 3, "passed"),
        // 문 안의 것을 만들지 못했지만 scrambled에서는 수가 엉뚱하게 바뀌었고, 떨어진 까닭은 그 수다. 첫 줄의 빈 답에서는 그것을 만들지 못했다는 표시가 남는다.
        ["the number beside a value that cannot be made"] = ("Assert.AreEqual(x, Make.Count(new Gate(), x).Count);", 1, 3, "no-answer"),
        ["a wrong number beside a value that cannot be made"] = ("Assert.IsLessThanOrEqualTo(x, Make.Count(new Gate(), x).Count);", 1, 3, "passed"),
    };

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, "using Doors;\n" + CodeOf([.. Weak.Select(static r => (r.Key, (r.Key == Kept ? KeptFields : "") + Check(r.Value.Body))), .. Others.Select(static r => (r.Key, Check(r.Value.Body)))]),
        added: new AddedAssembly("Doors", TestApps.Compile("Doors", Product), IsProduct: true)));

    static readonly Lazy<CliRun> Run = new(() =>
    {
        var verdicts = App.Value.Judge();
        using var build = Build.Of([.. verdicts.Select(static v => new Spec(v.Id, Passes))]);
        var results = NewDirectory();
        try
        {
            build.RunInto(results.FullName);
            return Decide(results.FullName, [new(build.Mvid, verdicts)]);
        }
        finally
        {
            Harness.Delete(results);
        }
    });

    [ClassCleanup]
    public static void Delete()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> WeakNames => Weak.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(WeakNames))]
    public void A_run_that_could_not_make_the_answer_rejects_nothing(string id)
    {
        var entry = Run.Value.Entry(id);
        Assert.AreEqual((0, 3), StubsOf(entry), $"{entry}");
        CollectionAssert.AreEqual((string[])[EngineStubs.Default, EngineStubs.Negative, Scrambled], NotRejectedOf(entry).Select(static one => one.Stub).ToArray(), $"{entry}");
        foreach (var (stub, reason, detail) in NotRejectedOf(entry))
        {
            Assert.AreEqual("no-answer", reason, $"{stub}: {entry}");
            StringAssert.Contains(detail, Weak[id].Type, $"{stub}: {entry}");
        }

        Assert.AreNotEqual(Proven, Run.Value.Verdict(id));
    }

    public static IEnumerable<string> OtherNames => Others.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(OtherNames))]
    public void Only_the_run_that_gave_no_answer_is_left_out(string id)
    {
        var (_, rejected, total, why) = Others[id];
        var entry = Run.Value.Entry(id);
        Assert.AreEqual((rejected, total), StubsOf(entry), $"{entry}");
        Assert.HasCount(total - rejected, NotRejectedOf(entry), $"{entry}");
        foreach (var (_, reason, _) in NotRejectedOf(entry)) Assert.AreEqual(why, reason, $"{entry}");
    }

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void The_reason_is_explained() => StringAssert.Contains(Run.Value.Stderr, "\"no-answer\" means");
}
