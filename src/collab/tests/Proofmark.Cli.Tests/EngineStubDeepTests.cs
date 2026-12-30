using System.Globalization;
using System.Text;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 깊은 재귀를 부르는 앱(#316). 원래 코드에서 끝나는 깊이의 재귀는 stub 실행에서 원래 본문을 돌릴 때도 끝나므로, 그것을 부르는 맞는 property는 증명된다.
/// 깊이는 숫자로 박지 않고 재어 정한다: 원래 코드가 한 단계에 쓰는 크기는 앱이 고치지 않은 쌍둥이(Twin)로 재고, 스레드의 스택은 크기를 정해 만들었으면 그 크기, 아니면 보통 프로그램(Meter)에서 잰 크기다.
/// stub 실행의 스택을 재지는 않는다: 도구가 그것을 키우거나 줄여도 약속은 원래 코드에서 끝나는 깊이다.
/// 끝나지 않는 재귀를 하는 property(Bottomless)는 까닭과 함께 증명되지 않고, 같은 앱의 다른 property는 판정을 잃지 않는다.
/// 스택이 모자란 코드를 다른 스레드로 옮겨 돌리면 스레드에 딸린 것이 달라진다. 그것을 보는 property(Same, Handed, Sta로 시작하는 앱, Deep의 바닥)도 그대로 증명되어야 한다.
/// 솔루션 하나(Deep.slnx)를 클래스에서 진짜 명령으로 한 번 빌드해 돌리고, 테스트마다 그 결과를 나눠 본다. 환경 변수를 바꾸는 명령을 부르므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubDeepTests
{
    /// <summary>재귀를 돌리는 스레드. OnMain이면 property가 통째로 메인 스레드에서 돈다. Size는 만든 스레드에 정해 준 스택의 크기(KB)이고, 0이면 정하지 않은 것이다. 그런 것의 크기는 Meter가 같은 자리(Metered)에서 잰다. Run의 자리에 할 일이 들어간다.</summary>
    sealed record Ground(string Name, int Size, string Metered, string Run, bool OnMain = false)
    {
        /// <summary>그 스레드를 보는 앱. glibc는 끝난 스레드의 스택을 네 배까지 작은 새 스레드에 다시 쓰므로, 작은 스레드는 큰 것을 만들지 않는 앱(Small)에서 본다.</summary>
        public string App => Size is > 0 and < 1024 ? "Small" : "Deep";

        public string On(string work) => string.Format(CultureInfo.InvariantCulture, Run, work);
    }

    static readonly Ground[] Grounds =
    [
        // property를 부른 스레드. MSTest는 테스트를 풀에서 돌린다.
        new("Own", 0, "Pool", "{0}"),
        new("Main", 0, "Main", "{0}", OnMain: true),
        new("Pool", 0, "Pool", "await Task.Run(() => {0})"),
        .. from size in (int[])[1024, 128, 256] select new Ground($"Made{size}", size, "", $"OnThread.Run({size} << 10, () => {{0}})"),
    ];

    /// <summary>남은 스택을 얼마나 쓰는가.</summary>
    static readonly (string Name, double Part)[] Shares = [("Half", 0.5), ("Nearly", 0.9)];

    /// <summary>재귀의 모양. Call은 n단계를 들어갔다 나와 그 수를 돌려준다. <c>@</c>의 자리에는 제품(Arith)이나 그 쌍둥이(Twin)가 들어간다.</summary>
    static readonly (string Name, string Share, string Call)[] Shapes =
    [
        ("Count", "Nearly", "n => @.Deep.Count(n)"),
        ("Even", "Nearly", "n => @.Deep.Even(n)"),
        ("Inside", "Nearly", "n => @.Deep.Inside(n)"),
        ("Through", "Nearly", "n => @.Deep.Through(n)"),
        ("Keep", "Nearly", "n => @.Deep.Keep(n, \"kept\").Levels"),
        ("Carry", "Nearly", "n => (int)@.Deep.Carry(n, default).A"),
        ("Nested", "Nearly", "n => { var at = 0; return @.Deep.Nested(new string('(', n) + new string(')', n), ref at); }"),
        ("Locked", "Nearly", "n => { lock (gate) return @.Deep.Locked(gate, n); }"),
        ("CountAsync", "Nearly", "n => @.Deep.CountAsync(n).GetAwaiter().GetResult()"),
        ("Walk", "Nearly", "n => { var walk = @.Deep.Walk(n).GetEnumerator(); return walk.MoveNext() ? walk.Current : 0; }"),
        ("Step", "Nearly", "n => { int Down(int m) => @.Deep.Step(m, Down); return Down(n); }"),
        ("Length", "Nearly", "n => { @.Node node = new(null); for (var i = 0; i < n; i++) node = new(node); return node.Length; }"),
        ("Equal", "Nearly", "n => { @.Cell? Chain() { @.Cell? cell = null; for (var i = 0; i < n; i++) cell = new(new(i), cell); return cell; } return Chain() == Chain() ? n : 0; }"),
        ("Nest", "Nearly", "n => new @.Nest(n).Count()"),
        // 예외를 던지는 데에도 스택이 든다.
        ("Fail", "Half", "n => { try { return @.Deep.Fail(n); } catch (FormatException) { return n; } }"),
    ];

    /// <summary>도는 스레드를 보는 property.</summary>
    static readonly (string Name, bool OnMain, string Body)[] Threads =
    [
        ("Number", false, "Assert.AreEqual(Environment.CurrentManagedThreadId, Where.Number());"),
        ("Name", false, """
            var (mine, told) = OnThread.Run(0, () =>
            {
                Thread.CurrentThread.Name = $"worker {a}";
                return (Thread.CurrentThread.Name, Where.Name());
            });
            Assert.AreEqual(mine, told);
            """),
        ("Main", true, "Assert.AreEqual(MainThread.Number, Where.Number());"),
        ("Apartment", true, """
            var mine = Thread.CurrentThread.GetApartmentState();
            if (OperatingSystem.IsWindows()) Assert.AreEqual(ApartmentState.STA, mine);
            Assert.AreEqual(mine.ToString(), Where.Apartment());
            """),
        ("Panel", true, "Assert.AreEqual(a, new Panel().Resize(a));"),
        ("Pool", false, "Assert.IsTrue(await Task.Run(() => Where.InPool()));"),
        ("Static", false, """
            mine = a;
            Assert.AreEqual(a, Where.Ask(() => mine));
            """),
        ("Lock", false, "lock (gate) Assert.AreEqual(1, Deep.Locked(gate, 1));"),
        ("Culture", false, """
            var told = OnThread.Run(0, () =>
            {
                var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                culture.NumberFormat.NumberDecimalSeparator = ",";
                Thread.CurrentThread.CurrentCulture = culture;
                return Where.Say(a + 0.5);
            });
            Assert.AreEqual($"{a},5", told);
            """),
    ];

    /// <summary>
    /// 풀에서 도는 property가 오래 사는 스레드에 맡기는 일: 메인 스레드(화면이 있는 앱)와, 테스트가 쥐고 쓰는 일꾼. 메인 스레드에서 property가 통째로 돈 앱에서는 보이지 않는 모양이 있으므로 저의 앱(Handed)에 둔다.
    /// </summary>
    static readonly (string Name, string Body)[] Handed =
    [
        ("Main", """
            var told = await MainThread.Run(() => Where.Number());
            Assert.AreEqual(MainThread.Number, told);
            """),
        ("Panel", """
            var width = await MainThread.Run(() => new Panel().Resize(a));
            Assert.AreEqual(a, width);
            """),
        ("Worker", """
            var (mine, told) = await Worker.Run(() => (Environment.CurrentManagedThreadId, Where.Number()));
            Assert.AreEqual(mine, told);
            """),
    ];

    /// <summary>재귀의 바닥에서 스레드를 보는 property. 앞의 값은 부른 자리에서, 뒤의 값은 바닥에서 본다.</summary>
    static readonly (string Name, string Ground, string Mine, string Call)[] Bottoms =
    [
        ("Number", "Made1024", "Environment.CurrentManagedThreadId", "n => @.Where.Number(n)"),
        ("Main", "Main", "MainThread.Number", "n => @.Where.Number(n)"),
        ("Static", "Made1024", "mine = a", "n => @.Where.Ask(n, () => mine)"),
        ("Name", "Made1024", "(Thread.CurrentThread.Name = $\"worker {a}\").Length", "n => @.Where.Name(n).Length"),
    ];

    /// <summary>틀린 답에서 끝나지 않는 재귀. 원래 코드에서는 세 단계에서 끝난다.</summary>
    static readonly (string Name, bool OnMain, string Body)[] Endless =
    [
        // 단계마다 제품을 부른다.
        .. from ground in Grounds select (ground.Name, ground.OnMain, $"var reached = {ground.On("Walk(0)")};\nAssert.AreEqual(3, reached);"),
        // 단계마다 예외를 다시 던지므로, 깊으면 그것만으로 오래 걸린다.
        ("Async", false, "var reached = OnThread.Run(256 << 10, () => WalkAsync(0).GetAwaiter().GetResult());\nAssert.AreEqual(3, reached);"),
        // 처음에 틀린 답을 받은 뒤로는 제품을 부르지 않는다.
        ("Alone", false, "Assert.AreEqual(3, Fall(Calc.Add(a, 3) - a));"),
        // 제품의 생성자가 저를 되부른다. 생성자는 stub 실행에서도 쓴 그대로 돈다.
        ("Shell", false, "Assert.AreEqual(3, new Shell(Calc.Add(a, 3) - a).Depth);"),
    ];

    static readonly string[] StaFrameworks = ["MSTest", "NUnit", "TUnit"];

    /// <summary>
    /// 스택이 정말 넘치면 앱이 죽고 Windows는 창을 띄울 수 있다. 깊은 재귀는 제품이 틀리면 그럴 수 있으므로 화면 앞에 사람이 없을 때만 돌린다. STA는 Windows에만 있다.
    /// </summary>
    static readonly string[] Apps = ["Same", "Handed", .. StubApps.Unattended ? (string[])["Deep", "Small", "Fast", "Bottomless"] : [], .. OperatingSystem.IsWindows() ? StaFrameworks.Select(f => "Sta" + f) : []];

    static DirectoryInfo root = null!;
    static AppsRun run = null!;

    /// <summary>원래 코드로 돈 앱이 정한 깊이. 이름은 앱과 property다.</summary>
    static readonly SortedDictionary<string, string> levels = [with(StringComparer.Ordinal)];

    /// <summary>크기를 정하지 않은 스레드(Main, Pool)가 시작할 때 남아 있는 스택(바이트).</summary>
    static readonly Dictionary<string, int> metered = [];

    [ClassInitialize]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("proofmark-deep-");
        StubApps.Solution(root.FullName, "Deep.slnx", Apps);
        Meter(root.FullName);
        CreateProduct(root.FullName, "Calc", "");
        CreateProduct(root.FullName, "Quick", "<Optimize>true</Optimize>");
        CreateSame(root.FullName);
        CreateHanded(root.FullName);
        if (Apps.Contains("Deep"))
        {
            CreateDeep(root.FullName, "Deep", "Calc", "");
            CreateSmall(root.FullName);
            // Release로 빌드한 것과 같은 코드. 단계마다 스택을 덜 쓴다. 도는 동안 다시 컴파일하면 크기가 달라지므로 처음부터 끝까지 최적화한다.
            CreateDeep(root.FullName, "Fast", "Quick", "<Optimize>true</Optimize><TieredCompilation>false</TieredCompilation>");
            CreateBottomless(root.FullName);
        }

        foreach (var framework in StaFrameworks.Where(f => Apps.Contains("Sta" + f))) CreateSta(root.FullName, "Sta" + framework, TestFramework.Of(framework));
        run = AppsRun.Of(root.FullName, "Deep.slnx", (name, content) =>
        {
            if (name.Split('_') is ["levels", var app, var id]) levels[$"{app}.{id}"] = content;
        });
        Console.WriteLine(string.Join(", ", metered.Select(m => $"{m.Key} has {m.Value} bytes of stack")));
        foreach (var (id, count) in levels) Console.WriteLine($"{id}: {count} levels");
        foreach (var id in run.Cli.Ids.Where(id => run.Reasons(id).Length > 0)) Console.WriteLine($"{id} was not rejected: {string.Join(", ", run.Reasons(id))}");
        foreach (var line in run.Cli.Stderr.Split('\n').Where(l => l.Contains("dotnet test took", StringComparison.Ordinal))) Console.WriteLine(line);
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        if (root is not null) Delete(root);
    }

    const string OnlyInCi = "On Windows a stack that overflows can open an error window, so this runs there only in CI.";

    /// <summary>그 앱을 여기서 돌리지 않으면 건너뛰고, 돌리려 했는데 돌지 않았으면 떨어진다.</summary>
    static void Needs(string app)
    {
        if (!Apps.Contains(app)) Assert.Inconclusive(app.StartsWith("Sta", StringComparison.Ordinal) ? "Only Windows has STA threads." : OnlyInCi);
        if (!run.Cli.Ids.Any(id => id.StartsWith(app + ".", StringComparison.Ordinal))) Assert.Fail($"Precondition: {app}.Tests is built and run.\n{run.Cli.WholeStderr()}");
    }

    /// <summary>깊이를 앱이 정했는가. 세 단계짜리 재귀로는 아무것도 보지 못한다.</summary>
    static void AssertDeep(string id)
    {
        Assert.IsTrue(levels.TryGetValue(id, out var count), $"Precondition: {id} told how deep it goes.\n{run.About(id)}");
        Assert.IsGreaterThan(100, int.Parse(count!, CultureInfo.InvariantCulture), $"Precondition: {id} goes deep.");
    }

    // ---- 깊은 재귀 ----

    static IEnumerable<object[]> GroundRows => from ground in Grounds from share in Shares select new object[] { ground.Name, share.Name };

    /// <summary>원래 코드에서 끝나는 깊이의 재귀를 부르는 맞는 property는 증명된다. 깊이는 그 스레드의 스택을 절반(Half)이나 거의 다(Nearly) 쓰는 것이다.</summary>
    [TestMethod]
    [DynamicData(nameof(GroundRows))]
    public void Recursion_that_ends_on_your_own_code_ends_in_a_stub_run(string ground, string share)
    {
        var app = GroundOf(ground).App;
        Needs(app);
        AssertDeep($"{app}.{ground}.{share}");
        run.AssertProven($"{app}.{ground}.{share}");
    }

    static IEnumerable<object[]> ShapeRows => from app in (string[])["Deep", "Fast"] from shape in Shapes select new object[] { app, shape.Name };

    /// <summary>재귀가 어떤 모양이어도, 최적화한 코드(Fast)에서도 그렇다.</summary>
    [TestMethod]
    [DynamicData(nameof(ShapeRows))]
    public void Every_shape_of_recursion_ends_in_a_stub_run(string app, string shape)
    {
        Needs(app);
        AssertDeep($"{app}.Shape.{shape}");
        run.AssertProven($"{app}.Shape.{shape}");
    }

    /// <summary>깊이 들어가는 약한 property도 저에게 맞는 까닭을 듣는다: 틀린 답에서도 통과했다(passed).</summary>
    [TestMethod]
    [DataRow("Deep")]
    [DataRow("Fast")]
    public void Weak_property_that_goes_deep_is_told_that_it_passed(string app)
    {
        Needs(app);
        AssertDeep($"{app}.Weak");
        run.AssertNoneProven(app, $"{app}.Right", $"{app}.Weak");
        CollectionAssert.AreEqual((string[])["passed", "passed"], run.Reasons($"{app}.Weak"), run.About($"{app}.Weak"));
    }

    // ---- 끝나지 않는 재귀 ----

    static IEnumerable<object[]> EndlessRows => Endless.Select(e => new object[] { e.Name });

    /// <summary>틀린 답에서 끝나지 않는 재귀는 단언으로 답을 물리친 것이 아니므로 증명되지 않고, stub마다 까닭을 듣는다. 도구가 넘치기 전에 멈추면 threw, 앱이 죽으면 crashed, 시간이 다 되면 endless다.</summary>
    [TestMethod]
    [DynamicData(nameof(EndlessRows))]
    public void Property_whose_recursion_never_ends_is_not_proven_and_is_told_why(string name)
    {
        Needs("Bottomless");
        run.AssertNoneProven("Bottomless", "Bottomless.Right.0", $"Bottomless.{name}");
        var told = run.Reasons($"Bottomless.{name}");
        Assert.HasCount(2, told, run.About($"Bottomless.{name}"));
        Assert.IsTrue(told.All(reason => reason is "threw" or "crashed" or "endless"), run.About($"Bottomless.{name}"));
    }

    /// <summary>같은 앱의 다른 property는 판정을 잃지 않는다. 맞는 것은 증명되고 약한 것은 저의 까닭(passed)을 듣는다.</summary>
    [TestMethod]
    public void Neighbour_of_an_endless_recursion_keeps_its_verdict()
    {
        Needs("Bottomless");
        string[] lost =
        [
            .. from n in Enumerable.Range(0, Endless.Length + 1) let id = $"Bottomless.Right.{n}" where run.Cli.Verdict(id) != Proven select run.About(id),
            .. from n in Enumerable.Range(0, Endless.Length + 1) let id = $"Bottomless.Weak.{n}" where run.Cli.Verdict(id) != NotProven || !run.Reasons(id).SequenceEqual(["passed", "passed"]) select run.About(id),
        ];
        Assert.IsEmpty(lost, string.Join("\n", lost));
    }

    /// <summary>끝나지 않는 재귀가 스택을 다 쓴 뒤에 도는 깊은 재귀도 끝난다.</summary>
    [TestMethod]
    public void Deep_recursion_after_an_endless_one_still_ends()
    {
        Needs("Bottomless");
        AssertDeep("Bottomless.Deep");
        run.AssertProven("Bottomless.Deep");
    }

    // ---- 스레드에 딸린 것 ----

    static IEnumerable<object[]> ThreadRows => Threads.Select(t => new object[] { t.Name });

    /// <summary>제품이 도는 스레드는 부른 스레드다. 스레드의 번호, 이름, 문화권과 [ThreadStatic], 메인 스레드인지, STA인지, 만든 스레드에서만 쓰는 것(Panel), 부른 쪽이 쥔 잠금을 보는 맞는 property는 증명된다.</summary>
    [TestMethod]
    [DynamicData(nameof(ThreadRows))]
    public void Property_that_looks_at_its_thread_is_proven(string name)
    {
        Needs("Same");
        run.AssertProven($"Same.{name}");
    }

    static IEnumerable<object[]> HandedRows => Handed.Select(h => new object[] { h.Name });

    /// <summary>오래 사는 스레드에 맡긴 일의 답도 본 것이다. 그 답이 틀리면 알아채는 property는 증명된다.</summary>
    [TestMethod]
    [DynamicData(nameof(HandedRows))]
    public void Property_that_hands_its_work_to_a_lasting_thread_is_proven(string name)
    {
        Needs("Handed");
        run.AssertProven($"Handed.{name}");
    }

    static IEnumerable<object[]> BottomRows => Bottoms.Select(b => new object[] { b.Name });

    /// <summary>깊은 재귀의 바닥도 부른 스레드에서 돈다.</summary>
    [TestMethod]
    [DynamicData(nameof(BottomRows))]
    public void Bottom_of_a_deep_recursion_is_on_the_same_thread(string name)
    {
        Needs("Deep");
        AssertDeep($"Deep.Bottom.{name}");
        run.AssertProven($"Deep.Bottom.{name}");
    }

    static IEnumerable<object[]> StaRows => from framework in StaFrameworks from name in (string[])["Shallow", "Half", "Nearly"] select new object[] { framework, name };

    /// <summary>STA 스레드에서 도는 테스트의 property는 stub 실행에서도 그 스레드에서 돈다.</summary>
    [TestMethod]
    [DynamicData(nameof(StaRows))]
    public void Property_on_an_STA_thread_is_proven(string framework, string name)
    {
        Needs("Sta" + framework);
        if (name != "Shallow" && !StubApps.Unattended) Assert.Inconclusive(OnlyInCi);
        if (name != "Shallow") AssertDeep($"Sta{framework}.{name}");
        run.AssertProven($"Sta{framework}.{name}");
    }

    // ---- 앱 ----

    static void CreateProduct(string root, string name, string properties)
    {
        Write(root, $"src/{name}/{name}.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                {properties}
              </PropertyGroup>
            </Project>
            """);
        Write(root, $"src/{name}/Deep.cs", Recursion("Arith", """
                [MethodImpl(MethodImplOptions.NoInlining)]
                public static int Zero() => 0;
            """));
        Write(root, $"src/{name}/Calc.cs", """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;

                public static bool Enough(int n) => n >= 3;
            }

            /// 0이 될 때까지 안쪽을 하나씩 더 만든다. 답은 필드에 있어 틀리게 바꿀 메서드가 없다.
            public sealed class Shell
            {
                public readonly int Depth;

                public Shell(int n)
                {
                    if (n != 0) Depth = 1 + new Shell(n - 1).Depth;
                }
            }

            /// 만든 스레드에서만 쓸 수 있는 것. 화면의 부품이 이렇다.
            public sealed class Panel
            {
                readonly Thread owner = Thread.CurrentThread;
                int width;

                public int Resize(int to)
                {
                    if (Thread.CurrentThread != owner) throw new InvalidOperationException("This panel belongs to another thread.");
                    width = to;
                    return width;
                }
            }
            """);
    }

    /// <summary>
    /// 제품의 재귀. 같은 글이 테스트 앱에도 다른 이름 공간(Twin)으로 들어간다: 제품은 stub 실행에서 고쳐지므로, 원래 코드가 한 단계에 쓰는 크기는 고치지 않는 쌍둥이로 잰다. 다른 것은 바닥에서 부르는 Zero뿐이고, 쌍둥이의 것은 저의 자리를 적는다.
    /// 재귀 뒤에 늘 할 일이 남아 있어 컴파일러가 반복으로 바꾸지 못한다.
    /// </summary>
    static string Recursion(string space, string zero) => $$"""
        using System.Runtime.CompilerServices;

        namespace {{space}};

        public static class Bottom
        {
        {{zero}}
        }

        public static class Deep
        {
            public static int Count(int n) => n == 0 ? Bottom.Zero() : 1 + Count(n - 1);

            /// 둘이 서로를 부른다.
            public static int Even(int n) => n == 0 ? Bottom.Zero() : 1 + Odd(n - 1);

            public static int Odd(int n) => n == 0 ? Bottom.Zero() : 1 + Even(n - 1);

            /// 안에 둔 함수.
            public static int Inside(int n)
            {
                return Down(n);

                static int Down(int m) => m == 0 ? Bottom.Zero() : 1 + Down(m - 1);
            }

            /// 변수를 잡은 람다.
            public static int Through(int n)
            {
                Func<int, int> down = null!;
                down = m => m == 0 ? Bottom.Zero() : 1 + down(m - 1);
                return down(n);
            }

            /// 제네릭.
            public static (T Value, int Levels) Keep<T>(int n, T value)
            {
                if (n == 0) return (value, Bottom.Zero());
                var (kept, levels) = Keep(n - 1, value);
                return (kept, levels + 1);
            }

            /// 큰 값을 넘기고 돌려받는다.
            public static Wide Carry(int n, Wide wide)
            {
                if (n == 0) return wide with { F = Bottom.Zero() };
                var carried = Carry(n - 1, wide with { B = wide.B + 1 });
                return carried with { A = carried.A + 1 };
            }

            /// 괄호를 겹친 글을 읽고 몇 겹인지 답한다.
            public static int Nested(ReadOnlySpan<char> text, ref int at)
            {
                if (at == text.Length || text[at] != '(') return Bottom.Zero();
                at++;
                var inside = Nested(text, ref at);
                if (text[at++] != ')') throw new FormatException("A parenthesis is left open.");
                return inside + 1;
            }

            /// 들어갈 때마다 같은 것을 다시 잠근다.
            public static int Locked(object gate, int n)
            {
                lock (gate) return n == 0 ? Bottom.Zero() : 1 + Locked(gate, n - 1);
            }

            /// 기다릴 것이 없으므로 부른 자리에서 끝까지 돈다.
            public static async Task<int> CountAsync(int n) => n == 0 ? Bottom.Zero() : 1 + await CountAsync(n - 1);

            /// 첫 값을 얻으려면 바닥까지 들어가야 한다.
            public static IEnumerable<int> Walk(int n)
            {
                if (n == 0)
                {
                    yield return Bottom.Zero();
                    yield break;
                }

                foreach (var deeper in Walk(n - 1)) yield return deeper + 1;
            }

            /// 부른 쪽의 코드가 다음 단계를 부른다.
            public static int Step(int n, Func<int, int> next) => n == 0 ? Bottom.Zero() : 1 + next(n - 1);

            /// 바닥에서 던진 예외가 밖까지 나간다.
            public static int Fail(int n) => n == 0 ? throw new FormatException($"the bottom is {Bottom.Zero()}") : 1 + Fail(n - 1);
        }

        public readonly record struct Wide(long A, long B, long C, long D, long E, long F);

        public class Node(Node? next)
        {
            public virtual int Length => next is null ? Bottom.Zero() : 1 + next.Length;
        }

        public readonly record struct Leaf(int Number)
        {
            public bool Equals(Leaf other) => Number == other.Number && (Number > 0 || Bottom.Zero() == 0);

            public override int GetHashCode() => Number;
        }

        /// 견주는 재귀는 컴파일러가 만든다.
        public sealed record Cell(Leaf Value, Cell? Next);

        /// 생성자가 저를 되부른다.
        public sealed class Nest
        {
            readonly int levels;

            public Nest(int n) => levels = n == 0 ? Bottom.Zero() : 1 + new Nest(n - 1).levels;

            public int Count() => levels;
        }

        /// 도는 스레드가 어떤 것인지 답한다. n이 있는 것은 그만큼 들어간 바닥에서 본다.
        public static class Where
        {
            public static int Number() => Environment.CurrentManagedThreadId;

            public static int Number(int n)
            {
                if (n == 0) return Bottom.Zero() + Environment.CurrentManagedThreadId;
                return Number(n - 1) + 0;
            }

            public static string? Name() => Thread.CurrentThread.Name;

            public static string Name(int n)
            {
                if (n == 0) return Bottom.Zero() == 0 ? Thread.CurrentThread.Name ?? "" : "";
                return Name(n - 1) + "";
            }

            public static int Ask(Func<int> asked) => asked();

            public static int Ask(int n, Func<int> asked)
            {
                if (n == 0) return Bottom.Zero() + asked();
                return Ask(n - 1, asked) + 0;
            }

            public static string Apartment() => Thread.CurrentThread.GetApartmentState().ToString();

            public static bool InPool() => Thread.CurrentThread.IsThreadPoolThread;

            public static string Say(double value) => value.ToString();
        }
        """;

    /// <summary>property 하나. a는 뽑은 수다. <paramref name="onMain"/>이면 처음부터 끝까지 메인 스레드에서 돈다.</summary>
    static string Property(string id, string body, bool onMain = false) => $$"""
            [{{(onMain ? "MainTestMethod" : "TestMethod")}}, Proposition(Id = "{{id}}")]
            public {{(onMain ? "void" : "async Task")}} {{id.Replace('.', '_')}}() => {{(onMain ? "Prop.Check(d =>" : "await Prop.CheckAsync(async (d, token) =>")}}
            {
                var a = d.Draw(Gen.Int(1, 100));
                {{body.ReplaceLineEndings("\n        ")}}{{(onMain ? "" : "\n        await Task.CompletedTask;")}}
            }, new PropertyOptions { Examples = 10 });


        """;

    static string Right(string id) => Property(id, "Assert.AreEqual(a + 1, Calc.Add(a, 1));");

    static string Weak(string id) => Property(id, "_ = Calc.Add(a, 1);\nAssert.IsGreaterThan(0, a);");

    static Ground GroundOf(string name) => Grounds.Single(g => g.Name == name);

    static string CallOf(string shape) => Shapes.Single(s => s.Name == shape).Call;

    /// <summary>정한 깊이만큼 들어갔다 나오는 식. 값은 그 깊이(Levels)와 제품이 답한 것(Told)이다. <paramref name="less"/>만큼 덜 들어간다.</summary>
    static string Dive(string app, string row, Ground ground, string share, string call, string less = "a")
    {
        var part = Shares.Single(s => s.Name == share).Part.ToString(CultureInfo.InvariantCulture);
        var size = ground.Size > 0 ? ground.Size << 10 : metered[ground.Metered];
        return $"Dive.Into(\"{app}\", \"{row}\", {size}, {part}, {call.Replace("@", "Twin", StringComparison.Ordinal)}, {call.Replace("@", "Arith", StringComparison.Ordinal)}, {less})";
    }

    static string DeepProperty(string app, string row, Ground ground, string share, string call) =>
        Property($"{app}.{row}", $"var (levels, told) = {ground.On(Dive(app, row, ground, share, call))};\nAssert.AreEqual(levels, told);", ground.OnMain);

    static void CreateDeep(string root, string app, string product, string properties)
    {
        var made = GroundOf("Made1024");
        CreateApp(root, app, product, properties, string.Concat(
            string.Concat(from shape in Shapes select DeepProperty(app, $"Shape.{shape.Name}", made, shape.Share, shape.Call)),
            Right($"{app}.Right"),
            Property($"{app}.Weak", $"_ = {made.On(Dive(app, "Weak", made, "Nearly", CallOf("Count")))};\nAssert.IsGreaterThan(0, a);"),
            GroundProperties(app),
            app != "Deep" ? "" : string.Concat(from bottom in Bottoms
                                               let ground = GroundOf(bottom.Ground)
                                               let dive = Dive(app, $"Bottom.{bottom.Name}", ground, "Nearly", bottom.Call)
                                               select Property($"{app}.Bottom.{bottom.Name}", $"var (here, below) = {ground.On($"({bottom.Mine}, {dive}.Told)")};\nAssert.AreEqual(here, below);", ground.OnMain))));
        CreateDive(root, app);
    }

    static void CreateSmall(string root)
    {
        CreateApp(root, "Small", "Calc", "", GroundProperties("Small"));
        CreateDive(root, "Small");
    }

    static string GroundProperties(string app) =>
        string.Concat(from ground in Grounds where ground.App == app from share in Shares select DeepProperty(app, $"{ground.Name}.{share.Name}", ground, share.Name, CallOf("Count")));

    static void CreateBottomless(string root)
    {
        CreateApp(root, "Bottomless", "Calc", "", string.Concat(
            string.Concat(Endless.Select((e, i) => Right($"Bottomless.Right.{i}") + Weak($"Bottomless.Weak.{i}") + Property($"Bottomless.{e.Name}", e.Body, e.OnMain))),
            Right($"Bottomless.Right.{Endless.Length}"),
            Weak($"Bottomless.Weak.{Endless.Length}"),
            DeepProperty("Bottomless", "Deep", GroundOf("Made1024"), "Nearly", CallOf("Count"))));
        CreateDive(root, "Bottomless");
    }

    static void CreateSame(string root) => CreateApp(root, "Same", "Calc", "", string.Concat(Threads.Select(t => Property($"Same.{t.Name}", t.Body, t.OnMain))));

    static void CreateHanded(string root) => CreateApp(root, "Handed", "Calc", "", string.Concat(Handed.Select(h => Property($"Handed.{h.Name}", h.Body))));

    /// <summary>메인 스레드가 저의 일을 따로 하는 앱. 창을 가진 앱의 테스트가 이렇다: 테스트는 다른 스레드에서 돌고, 메인 스레드는 STA이며 맡은 일을 차례로 한다.</summary>
    static void CreateApp(string root, string app, string product, string properties, string source)
    {
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", TestProject($"""<ProjectReference Include="../../src/{product}/{product}.csproj" />""",
            properties: StubApps.NoExtensions + $"<AllowUnsafeBlocks>true</AllowUnsafeBlocks><GenerateTestingPlatformEntryPoint>false</GenerateTestingPlatformEntryPoint><RootNamespace>{app}Tests</RootNamespace>{properties}"));
        Write(root, $"tests/{app}.Tests/Program.cs", $$"""
            using System.Collections.Concurrent;
            using Microsoft.Testing.Platform.Builder;
            using Microsoft.VisualStudio.TestTools.UnitTesting;

            namespace {{app}}Tests;

            internal static class MainThread
            {
                /// 앱의 클래스는 stub마다 새로 읽힐 수 있지만 메인 스레드는 프로세스에 하나다. 창을 가진 앱에서는 프레임워크가 그것을 쥐고 있고, 여기서는 프로세스에 맡긴다.
                static BlockingCollection<Action> Work => (BlockingCollection<Action>)AppDomain.CurrentDomain.GetData("work")!;

                public static int Number => (int)AppDomain.CurrentDomain.GetData("main")!;

                [STAThread]
                static int Main(string[] args)
                {
                    BlockingCollection<Action> work = [];
                    AppDomain.CurrentDomain.SetData("work", work);
                    AppDomain.CurrentDomain.SetData("main", Environment.CurrentManagedThreadId);
                    var tests = Task.Run(async () =>
                    {
                        try
                        {
                            var builder = await TestApplication.CreateBuilderAsync(args);
                            SelfRegisteredExtensions.AddSelfRegisteredExtensions(builder, args);
                            using var app = await builder.BuildAsync();
                            return await app.RunAsync();
                        }
                        finally
                        {
                            work.CompleteAdding();
                        }
                    });
                    foreach (var next in work.GetConsumingEnumerable()) next();
                    return tests.GetAwaiter().GetResult();
                }

                public static Task<T> Run<T>(Func<T> body) => Worker.Hand(Work, body);
            }

            /// 테스트를 메인 스레드에서 돌린다. 화면이 있는 앱의 테스트([UITestMethod])가 이렇다.
            [AttributeUsage(AttributeTargets.Method)]
            public sealed class MainTestMethodAttribute : TestMethodAttribute
            {
                public override Task<TestResult[]> ExecuteAsync(ITestMethod testMethod) => MainThread.Run(() => base.ExecuteAsync(testMethod).GetAwaiter().GetResult());
            }

            /// 테스트가 쥐고 쓰는 스레드. 맡은 일을 차례로 한다.
            internal static class Worker
            {
                static readonly BlockingCollection<Action> work = Start();

                static BlockingCollection<Action> Start()
                {
                    BlockingCollection<Action> work = [];
                    var thread = new Thread(() =>
                    {
                        foreach (var next in work.GetConsumingEnumerable()) next();
                    });
                    thread.IsBackground = true;
                    thread.Start();
                    return work;
                }

                public static Task<T> Run<T>(Func<T> body) => Hand(work, body);

                /// WPF와 Windows Forms처럼 부른 쪽의 실행 문맥에서 한다.
                public static Task<T> Hand<T>(BlockingCollection<Action> work, Func<T> body)
                {
                    var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
                    var context = ExecutionContext.Capture()!;
                    work.Add(() => ExecutionContext.Run(context, _ => OnThread.Finish(done, body), null));
                    return done.Task;
                }
            }
            """);
        Write(root, $"tests/{app}.Tests/OnThread.cs", OnThread($"{app}Tests"));
        Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
            using System.Globalization;
            using Arith;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace {{app}}Tests;

            [TestClass]
            public sealed class {{app}}Properties
            {
                static readonly object gate = new();

                [ThreadStatic]
                internal static int mine;

                /// 단계마다 제품을 부른다.
                static int Walk(int n) => Calc.Enough(n) ? n : Math.Max(n, Walk(n + 1));

                static async Task<int> WalkAsync(int n) => Calc.Enough(n) ? n : Math.Max(n, await WalkAsync(n + 1));

                /// 0에서 끝나므로 0이나 그보다 작은 수에서 시작하면 끝나지 않는다.
                static int Fall(int n) => n == 0 ? 0 : 1 + Fall(n - 1);

            {{source}}
            }
            """);
    }

    static string OnThread(string space) => $$"""
        namespace {{space}};

        internal static class OnThread
        {
            /// 새 스레드에서 한다. 크기가 0이면 정하지 않은 것이다.
            public static T Run<T>(int size, Func<T> body)
            {
                var done = new TaskCompletionSource<T>();
                var thread = new Thread(() => Finish(done, body), size);
                thread.Start();
                thread.Join();
                return done.Task.GetAwaiter().GetResult();
            }

            public static void Finish<T>(TaskCompletionSource<T> done, Func<T> body)
            {
                try
                {
                    done.SetResult(body());
                }
                catch (Exception error)
                {
                    done.SetException(error);
                }
            }
        }
        """;

    /// <summary>스택의 자리를 말하는 코드. 스택은 낮은 주소 쪽으로 자란다.</summary>
    static string Place(string space) => $$"""
        using System.Runtime.CompilerServices;

        namespace {{space}};

        internal static unsafe class Place
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static nint Here()
            {
                byte at;
                return (nint)(&at);
            }

            /// .NET이 더 들어가지 말라고 하는 첫 자리.
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static nint Last()
            {
                var page = stackalloc byte[4096];
                page[0] = 1;
                var last = RuntimeHelpers.TryEnsureSufficientExecutionStack() ? Last() : Here();
                page[1] = 1;
                return last;
            }
        }
        """;

    /// <summary>
    /// 앱과 같은 .NET으로 도는 보통 프로그램에서 메인 스레드와 풀 스레드의 스택을 잰다. 그 끝이 어디인지는 모르므로 .NET이 더 들어가지 말라고 하는 자리까지 재고, 그 아래에 남겨 두는 몫을 더한다. 그 몫은 크기를 아는 스레드에서 잰다.
    /// </summary>
    static void Meter(string root)
    {
        Write(root, "meter/Meter.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net11.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
              </PropertyGroup>
            </Project>
            """);
        Write(root, "meter/OnThread.cs", OnThread("Meter"));
        Write(root, "meter/Place.cs", Place("Meter"));
        Write(root, "meter/Program.cs", """
            using Meter;

            const int Known = 1 << 20;
            var kept = OnThread.Run(Known, () => Place.Last() - (Place.Here() - Known));
            var main = Left();
            Console.WriteLine($"{main} {Task.Run(Left).Result}");

            nint Left() => Place.Here() - Place.Last() + kept;
            """);
        var (exit, stdout, stderr) = Process("dotnet", ["run", "--project", Path.Combine(root, "meter", "Meter.csproj")]);
        var told = Encoding.UTF8.GetString(stdout);
        Assert.AreEqual(0, exit, $"Precondition: the stack of a thread is measured.\n{told}\n{stderr}");
        int[] left = [.. told.Split(' ', StringSplitOptions.TrimEntries).Select(n => int.Parse(n, CultureInfo.InvariantCulture))];
        (metered["Main"], metered["Pool"]) = (left[0], left[1]);
    }

    /// <summary>깊이를 정하고 그만큼 들어가는 코드. 정한 깊이는 원래 코드로 도는 앱이 쪽지로 알린다.</summary>
    static void CreateDive(string root, string app)
    {
        Write(root, $"tests/{app}.Tests/Place.cs", Place($"{app}Tests"));
        Write(root, $"tests/{app}.Tests/Twin.cs", Recursion("Twin", $$"""
                [ThreadStatic]
                static nint at;

                /// 마지막으로 닿은 바닥의 자리.
                public static nint At => at;

                [MethodImpl(MethodImplOptions.NoInlining)]
                public static int Zero()
                {
                    at = {{app}}Tests.Place.Here();
                    return 0;
                }
            """));
        Write(root, $"tests/{app}.Tests/Dive.cs", $$"""
            using System.Collections.Concurrent;
            using System.Globalization;

            namespace {{app}}Tests;

            internal static class Dive
            {
                /// 스레드의 끝에는 넘침을 알아채는 쪽이 있고, 런타임이 멈춰 세울 때 잠깐 쓰는 몫도 있다. 거기까지는 들어가지 않는다.
                const int Spare = 24 << 10;

                /// 한 단계는 아무리 작아도 돌아갈 자리를 적는 만큼은 쓴다. 최적화하면 그것도 쓰지 않는 재귀가 있다.
                const double Least = 8;

                static readonly ConcurrentDictionary<string, int> known = new();

                /// 스택이 size바이트인 스레드에서 그 share만큼을 쓰는 깊이에서 less를 뺀 만큼 들어간다.
                public static (int Levels, int Told) Into(string app, string row, int size, double share, Func<int, int> twin, Func<int, int> product, int less)
                {
                    var levels = known.GetOrAdd(row, _ => Measure(app, row, size, share, twin)) - less;
                    // 처음 부르는 코드는 부른 자리에서 컴파일된다. 바닥에서 그러지 않게 얕게 먼저 부른다.
                    _ = product(1);
                    return (levels, product(levels));
                }

                static int Measure(string app, string row, int size, double share, Func<int, int> twin)
                {
                    _ = twin(50);
                    var above = Twin.Bottom.At;
                    _ = twin(150);
                    var level = Math.Max(Least, (above - Twin.Bottom.At) / 100.0);
                    var levels = (int)(Math.Min(size * share, size - Spare) / level);
                    if (!Here.Copy) StubNote.Leave(@"{{StubApps.Telling(root)}}", $"levels_{app}_{row}", levels.ToString(CultureInfo.InvariantCulture));
                    return levels;
                }
            }
            """);
    }

    /// <summary>테스트를 STA 스레드에서 돌리는 앱. 제품도 그 스레드에서 돌았는지 본다.</summary>
    static void CreateSta(string root, string app, TestFramework framework)
    {
        var test = framework.Name switch
        {
            "NUnit" => "Test, Apartment(ApartmentState.STA)",
            "TUnit" => "Test, STAThreadExecutor",
            _ => "STATestMethod",
        };
        var usings = framework.Name == "TUnit" ? "using TUnit.Core.Executors;" : framework.Usings;
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", framework.Project("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""", "<AllowUnsafeBlocks>true</AllowUnsafeBlocks>"));
        // TUnit의 단언은 기다려야 한다. 나머지는 테스트의 스레드에서 끝까지 도는 모양(Prop.Check)이다.
        var waits = framework.Name == "TUnit";
        string Sta(string name, string before, string expected, string actual) => $$"""
                [{{test}}, Proposition(Id = "{{app}}.{{name}}")]
                public {{(waits ? "async Task" : "void")}} {{name}}() => {{(waits ? "await Prop.CheckAsync(async (d, token) =>" : "Prop.Check(d =>")}}
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    {{before}}
                    {{framework.AreEqual(expected, actual)}}
                }, new PropertyOptions { Examples = 10 });


            """;
        Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
            using Arith;
            {{usings}}
            using Proofmark;

            namespace {{app}}Tests;

            {{framework.Class}}
            public sealed class {{app}}Properties
            {
            {{Sta("Shallow", "if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA) throw new InvalidOperationException(\"This test does not run on an STA thread.\");", "$\"STA {Environment.CurrentManagedThreadId + a}\"", "$\"{Where.Apartment()} {Where.Number() + a}\"")}}
            {{string.Concat(from share in Shares where StubApps.Unattended select Sta(share.Name, $"var (levels, told) = {Dive(app, share.Name, GroundOf("Own"), share.Name, CallOf("Count"))};", "levels", "told"))}}
            }
            """);
        Write(root, $"tests/{app}.Tests/OnThread.cs", OnThread($"{app}Tests"));
        CreateDive(root, app);
    }
}
