using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;

namespace Proofmark;

/// <summary>
/// 제품 메서드마다 원래 본문과 stub 가운데 무엇을 돌릴지 정한다(#268, #275). CLI가 stub을 넣은 제품 어셈블리에는 원래 본문도 남아 있고, 메서드가 시작할 때마다 여기에 묻는다. 그래서 한 프로세스에서
/// 틀린 코드(<see cref="WrongCode"/>)를 바꾸어 가며 돌리고, 원래 코드와 견줄 수 있다. 상태는 프로세스에 하나이고, 차례는 <see cref="Judge"/>가 정한다. 답하는 법은 둘이다.
/// <list type="bullet">
/// <item>온 프로그램이 틀렸다(<see cref="Use"/>): 누가 부르든 그 메서드는 틀리다.</item>
/// <item>견주는 때(<see cref="Pair"/>): 준비, 보통의 테스트, 정적 생성자는 늘 원래 코드이고, 틀린 토막을 도는 property의 사례가 부르는 것만 틀리다. 사례에서 떨어져 나간 흐름(웹 서버가 처리하는 요청)은
/// 지금 차례인 property의 것으로 본다.</item>
/// </list>
/// 가진 것을 놓는 메서드(<see cref="WrongCode.IsEnd"/>)는 어느 때든 사례 밖에서는 온전하고, 그 안에서 부르는 것도 그렇다. 틀린 코드를 바꿀 때마다 같은 프로세스에서 앱을 다시 돌므로, 앱이 닫지 않은
/// 파일과 포트는 다음 것이 열지 못한다. 답이 없는 메서드라, 여기서 온전해도 약한 property가 견줄 답은 생기지 않는다.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = StubRun.NotTrimmed)]
internal static class BodySwitch
{
    /// <summary>제품 어셈블리 하나의 메서드마다 할 일(<see cref="ResultFormat.WayOriginal"/> 등)과, 누가 지나갔는지 본 것. 열쇠는 MethodDef의 행이다.</summary>
    sealed class Table(string name, int index, int count, IReadOnlyList<int> ends)
    {
        public string Name => name;

        public int Index => index;

        public volatile byte[] Ways = new byte[count + 1];

        /// <summary>불린 횟수. <see cref="MostLooks"/>까지만 센다.</summary>
        public readonly int[] Looks = new int[count + 1];

        /// <summary>준비(픽스처, 정적 생성자)가 지나갔는가, 사례가 지나갔는가. <see cref="Whole"/>과 <see cref="Blanked"/>의 비트다.</summary>
        public readonly byte[] Setup = new byte[count + 1], Inside = new byte[count + 1];

        /// <summary>패키지가 부른 것. <see cref="Straight"/>와 <see cref="Through"/>의 비트다.</summary>
        public readonly byte[] Packages = new byte[count + 1];

        /// <summary>가진 것을 놓는 메서드인가. 메서드가 불릴 때마다 묻는다.</summary>
        public readonly bool[] Ends = [.. Enumerable.Range(0, count + 1).Select(ends.Contains)];
    }

    /// <summary>메서드가 온전할 때 지나갔다, 비어 있을 때 지나갔다.</summary>
    const byte Whole = 1, Blanked = 2;

    /// <summary>패키지가 곧장 불렀다, 스택에 패키지가 있었다.</summary>
    const byte Straight = 1, Through = 2;

    const int MostLooks = 256;

    static readonly Lock Gate = new();
    static readonly List<FieldInfo> Modes = [];
    static readonly Dictionary<string, Table> Tables = [with(StringComparer.Ordinal)];
    static readonly string Shared = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
    static readonly AsyncLocal<bool> Rooted = new(), Answering = new(), Cleaning = new();
    static readonly Dictionary<(WrongCode Code, int Way), byte[][]> Made = [];
    static int mode = ResultFormat.ModeOriginal;
    static volatile bool looks = true, paired;
    static volatile PropertySight? holder;
    static List<(string Assembly, int Row)>? throughs;
    static WrongCode? worn;

    /// <summary>
    /// 견주는 때의 차례. 정적 상태나 바깥을 함께 쓰는 property는 한 번에 하나만 돈다: 이웃이 하던 일의 도중을 보지 않고, 떨어져 나간 흐름의 주인을 안다.
    /// </summary>
    public static SemaphoreSlim Stage { get; } = new(1);

    /// <summary>지금 차례인 property.</summary>
    public static PropertySight? Holder
    {
        get => holder;
        set => holder = value;
    }

    /// <summary>견주는 때인가.</summary>
    public static bool IsPaired => paired;

    /// <summary>답만 바꾸는 메서드나, 온전히 도는 메서드의 원래 본문이 끝났다.</summary>
    static readonly Action<int> Leave = static way =>
    {
        if (way == ResultFormat.WayWhole) Cleaning.Value = false;
        else Answering.Value = false;
    };

    /// <summary>답만 바꾸는 메서드가 원래 답과 stub의 답과 원래 본문의 예외를 넘기고, 돌려줄 것을 받는다. 작업이면 끝난 뒤에 바꾼다.</summary>
    static readonly Func<object?, object?, int, object?, object?> After = static (own, stub, way, error) =>
    {
        if (error is Exception thrown && way == ResultFormat.WayKept) ExceptionDispatchInfo.Throw(thrown);
        return own is null ? stub : AnswerLater.Of(own, stub, way == ResultFormat.WaySwapped);
    };

    /// <summary>
    /// 앱의 코드가 돌기 전에 부른다. 제품 어셈블리마다 그 코드가 처음 도는 순간에 스위치를 넘겨 오고, 그 뒤로는 메서드마다 여기에 묻는다. 픽스처는 첫 검사보다 먼저 돌므로 늦게 부르면 준비 코드까지
    /// stub이 된다.
    /// </summary>
    public static void Watch()
    {
        Statics.Watch();
        AppContext.SetData(ResultFormat.SwitchKey, (Action<object>)(static type => Add((Type)type)));
        Use(WrongCode.First, ResultFormat.WayBlank);
    }

    /// <summary>스위치를 넘겨 온 제품 어셈블리.</summary>
    public static List<Assembly> Products
    {
        get
        {
            lock (Gate) return [.. Modes.Select(static f => f.Module.Assembly)];
        }
    }

    static void Add(Type type)
    {
        var table = TableOf(type.Assembly.GetName().Name!);
        lock (Gate)
        {
            Set(ResultFormat.SwitchEnter, (Func<int, int>)(row => Enter(table, row)));
            Set(ResultFormat.SwitchEnterSilent, (Func<int, int>)(row => EnterSilent(table, row)));
            Set(ResultFormat.SwitchLeave, Leave);
            Set(ResultFormat.SwitchAfter, After);
            Set(ResultFormat.SwitchMode, mode);
            Modes.Add(type.GetField(ResultFormat.SwitchMode)!);
        }

        void Set(string name, object value) => type.GetField(name)!.SetValue(null, value);
    }

    /// <summary>
    /// 이 틀린 코드로 둔다. 없으면 모두 원래 본문이다. <paramref name="way"/>는 틀린 메서드가 할 일이다: 통째로 비우기, 답만 바꾸기, 답을 바꾸는 데 드는 일을 똑같이 하고 원래 답을 주기(틀린
    /// 코드에서 답이 아니라 늦어서 실패한 것이면 여기서도 실패한다).
    /// </summary>
    public static void Use(WrongCode? code, int way)
    {
        // 앱의 시작점에서 이어진 흐름의 표시다. 웹 서버는 요청을 이 흐름에서 떼어 돌린다. 앱이 스스로 프로세스를 끝내면 그 뒤로는 다른 흐름에서 앱을 다시 돌리므로, 부를 때마다 새로 표시한다.
        Rooted.Value = true;
        paired = false;
        if (code is not null)
        {
            var ways = WaysOf(code, way);
            foreach (var name in StubPlan.Current!.Products.Keys)
            {
                var table = TableOf(name);
                table.Ways = ways[table.Index];
            }
        }

        SetMode(code is null ? ResultFormat.ModeOriginal : ResultFormat.ModeAsk);
        Renew(way == ResultFormat.WayKept ? null : code);
    }

    /// <summary>이제부터 견준다. 틀린 토막을 도는 property가 없는 동안은 모두 원래 코드다.</summary>
    public static void Pair()
    {
        Use(null, ResultFormat.WayOriginal);
        paired = true;
    }

    /// <summary>
    /// 견주는 때에 그 property의 다음 사례가 만날 코드. <paramref name="code"/>가 없으면 원래 코드다. <paramref name="staged"/>면 그 property의 차례이므로 떨어져 나간 흐름과 패키지가 담아 둔 답도
    /// 함께 바꾼다.
    /// </summary>
    public static void Wear(PropertySight sight, WrongCode? code, int way, bool staged)
    {
        sight.Ways = code is null ? null : WaysOf(code, way);
        if (!staged) return;
        SetMode(code is null ? ResultFormat.ModeOriginal : ResultFormat.ModeAsk);
        Renew(way == ResultFormat.WayKept ? null : code);
    }

    /// <summary>견주는 때에, 나란히 도는 property들이 저마다 제 코드를 만나게 한다. 돌려준 것을 버리면 모두 원래 코드로 돌아간다.</summary>
    public static IDisposable? Share()
    {
        if (!paired) return null;
        SetMode(ResultFormat.ModeAsk);
        return new Sharing();
    }

    /// <summary>제품 어셈블리마다 그 메서드들이 할 일. 차례는 <see cref="Table.Index"/>다.</summary>
    static byte[][] WaysOf(WrongCode code, int way)
    {
        lock (Made)
        {
            if (Made.TryGetValue((code, way), out var known)) return known;
            List<Table> tables = [.. StubPlan.Current!.Products.Keys.Select(TableOf)];
            var ways = new byte[tables.Max(static t => (int?)t.Index) + 1 ?? 0][];
            foreach (var table in tables)
            {
                var own = new byte[table.Ways.Length];
                for (var row = 1; row < own.Length; row++) own[row] = code.Has(table.Name, row) ? (byte)way : (byte)ResultFormat.WayOriginal;
                ways[table.Index] = own;
            }

            return Made[(code, way)] = ways;
        }
    }

    static void SetMode(int value)
    {
        lock (Gate)
        {
            if (mode == value) return;
            mode = value;
            foreach (var field in Modes) field.SetValue(null, mode);
        }
    }

    /// <summary>패키지를 거쳐 불리는 메서드의 본문이 달라졌으면, 패키지가 담아 둔 답은 앞 프로그램의 것이다.</summary>
    static void Renew(WrongCode? code)
    {
        var before = worn;
        worn = code;
        if (before == code || !PackageCaches.Any || !(throughs ?? Throughs).Exists(at => (before?.Has(at.Assembly, at.Row) == true) != (code?.Has(at.Assembly, at.Row) == true))) return;
        PackageCaches.Clear();
        StubRun.Aside(static () => Statics.Initialize(Products.Append(Assembly.GetEntryAssembly()).OfType<Assembly>().Distinct()));
    }

    /// <summary>답이 있는 메서드가 시작한다.</summary>
    static int Enter(Table table, int row)
    {
        var way = WayOf(table, row);
        if (way is ResultFormat.WayKept or ResultFormat.WaySwapped)
        {
            // 답만 바꾸는 메서드의 본문이 다시 부르는 것은 원래대로다. 바깥의 답이 어차피 바뀐다.
            if (Answering.Value) return ResultFormat.WayOriginal;
            Answering.Value = true;
        }

        if (way is ResultFormat.WaySwapped or ResultFormat.WayBlank) Answered();
        return way;
    }

    /// <summary>틀린 답을 준다. 그러고도 통과하면 그 property는 답을 보지 않는다(<see cref="PropertySight.IsAnswered"/>).</summary>
    static void Answered()
    {
        if (paired && Asking is { } sight) sight.IsAnswered = true;
    }

    /// <summary>답이 없는 메서드가 시작한다. 답만 바꾸는 것은 아무 일도 하지 않는 것이고, 그 대조군은 원래 본문이다.</summary>
    static int EnterSilent(Table table, int row)
    {
        if (table.Ends[row] && StubRun.Sight is null)
        {
            if (Cleaning.Value) return ResultFormat.WayOriginal;
            Cleaning.Value = true;
            return ResultFormat.WayWhole;
        }

        return WayOf(table, row) switch
        {
            ResultFormat.WayBlank => ResultFormat.WayBlank,
            ResultFormat.WaySwapped when !Answering.Value => ResultFormat.WayBlank,
            _ => ResultFormat.WayOriginal,
        };
    }

    /// <summary>버리는 상태를 치운다. 여기서 부르는 제품 메서드는 모두 원래 본문이 돈다.</summary>
    public static void Clean(Action work)
    {
        var before = Cleaning.Value;
        Cleaning.Value = true;
        try
        {
            work();
        }
        finally
        {
            Cleaning.Value = before;
        }
    }

    /// <summary>
    /// 견주는 때에 이 호출이 딸린 property. 앱의 시작점에서 이어진 흐름(픽스처, 보통의 테스트)과 정적 생성자는 어느 것의 것도 아니다. 거기서 떨어져 나간 흐름은 지금 차례인 것의 것이다.
    /// </summary>
    static PropertySight? Asking => Statics.IsRunning ? null : StubRun.Sight ?? (Rooted.Value ? null : holder);

    static int WayOf(Table table, int row)
    {
        if (Statics.IsCut) throw new EndlessCaseException(full: false);
        if (paired)
        {
            if (Asking is not { } sight || Cleaning.Value) return ResultFormat.WayOriginal;
            int given = sight.Ways is { } own && table.Index < own.Length ? own[table.Index][row] : ResultFormat.WayOriginal;
            if (given == ResultFormat.WayOriginal)
            {
                // 끊은 사례가 두고 간 반복은 온전한 메서드만 부를 수도 있다.
                if (sight.IsCut) throw new EndlessCaseException(full: false);
                return ResultFormat.WayOriginal;
            }

            // 준비가 온전하면 처음에는 끝나던 반복도 끝나지 않을 수 있다.
            sight.Call(table.Name, row);
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return given;
        }

        int way = table.Ways[row];
        if (Cleaning.Value) return ResultFormat.WayOriginal;
        // 다 정한 뒤에는 보지 않지만, 제품을 부르는 반복은 그때도 여기서만 끊을 수 있다.
        if (looks) Look(table, row, way is ResultFormat.WaySwapped or ResultFormat.WayBlank);
        else if (!Statics.IsRunning) StubRun.Sight?.Call(table.Name, row);
        // 틀린 답 때문에 끝나지 않는 재귀는 프로세스를 죽인다. 그 전에 예외로 끊는다.
        if (way != ResultFormat.WayOriginal) RuntimeHelpers.EnsureSufficientExecutionStack();
        return way;
    }

    /// <summary>
    /// 누가 지나가는지 본다. 어떤 틀린 코드를 더 시험할지와 어느 패키지의 캐시를 비울지(<see cref="PackageCaches"/>)가 여기서 정해진다. 못 본 패키지의 캐시에 원래 답이 남으면 틀린 증명이 될 수 있다. 판정하는 쪽이 막아야 한다.
    /// 주인을 모르는 흐름의 것은 지금 도는 property 모두의 것으로 본다.
    /// </summary>
    static void Look(Table table, int row, bool blank)
    {
        var bit = blank ? Blanked : Whole;
        // 사례가 처음 닿아 돈 정적 생성자는 준비다.
        var sight = Statics.IsRunning ? null : StubRun.Sight;
        if (sight is not null)
        {
            Note(sight);
            sight.Call(table.Name, row);
        }
        else if (Statics.IsRunning || Rooted.Value || StubRun.Running is not { Length: > 0 } running)
        {
            table.Setup[row] |= bit;
        }
        else
        {
            foreach (var one in running) Note(one);
        }

        // 스택은 비싸므로 처음 몇 번과 띄엄띄엄만 본다.
        if (table.Looks[row] >= MostLooks || Interlocked.Increment(ref table.Looks[row]) is not (1 or 2 or 16 or MostLooks)) return;
        var trace = new StackTrace(false);
        // 모듈 초기화도 준비다.
        if (trace.GetFrames().Any(static f => f.GetMethod() is { IsStatic: true, Name: ".cctor" })) table.Setup[row] |= bit;
        var (straight, packages) = PackagesOf(trace);
        if (packages.Count == 0) return;
        table.Packages[row] |= straight ? (byte)(Straight | Through) : Through;
        foreach (var package in packages) PackageCaches.Add(package);

        void Note(PropertySight sight)
        {
            if (blank && !sight.IsBlanked) sight.IsBlanked = true;
            var cover = sight.CoverOf(table.Index, table.Ways.Length);
            if ((cover[row] & bit) != 0) return;
            cover[row] |= bit;
            table.Inside[row] |= bit;
        }
    }

    /// <summary>제품 메서드가 불렸을 때 스택에 있던 패키지들과, 그 가운데 하나가 곧장 불렀는가. 사이에 낀 .NET의 프레임은 건너뛴다.</summary>
    static (bool Straight, HashSet<Assembly> Packages) PackagesOf(StackTrace trace)
    {
        var products = Products;
        var (inside, straight, nearest) = (false, false, true);
        HashSet<Assembly> packages = [];
        foreach (var frame in trace.GetFrames())
        {
            if (frame.GetMethod()?.DeclaringType?.Assembly is not { } assembly || assembly == typeof(BodySwitch).Assembly) continue;
            // 첫 제품 프레임은 불린 메서드다.
            if (!inside)
            {
                inside = products.Contains(assembly);
                continue;
            }

            if (assembly.IsDynamic || assembly.Location.StartsWith(Shared, StringComparison.OrdinalIgnoreCase)) continue;
            if (!products.Contains(assembly) && assembly != Assembly.GetEntryAssembly() && !DirectCalls.IsFramework(assembly.GetName().Name!))
            {
                straight |= nearest;
                packages.Add(assembly);
            }

            nearest = false;
        }

        return (straight, packages);
    }

    static Table TableOf(string assembly)
    {
        lock (Tables)
        {
            if (Tables.TryGetValue(assembly, out var table)) return table;
            var product = StubPlan.Current!.Products.GetValueOrDefault(assembly);
            return Tables[assembly] = new(assembly, Tables.Count, product?.Methods ?? 0, product?.Ends ?? []);
        }
    }

    static List<(string Assembly, int Row)> Where(Func<Table, int, bool> how)
    {
        lock (Tables) return [.. Tables.Values.SelectMany(t => Enumerable.Range(1, t.Ways.Length - 1).Where(row => how(t, row)).Select(row => (t.Name, row)))];
    }

    /// <summary>사례 안에서만 돈 메서드: 웹 프레임워크가 부르는 엔드포인트가 쓰는 서비스, 패키지가 부르는 처리기.</summary>
    public static List<(string Assembly, int Row)> InCases => Where(static (t, row) => (t.Inside[row] & Whole) != 0 && t.Setup[row] == 0 && WrongCode.All.Has(t.Name, row));

    /// <summary>패키지가 곧장 불렀고 아직 비워 보지 않은 메서드: 모델 설정, 마이그레이션, 처리기.</summary>
    public static List<(string Assembly, int Row)> ByPackages => Where(static (t, row) => (t.Packages[row] & Straight) != 0 && ((t.Inside[row] | t.Setup[row]) & Blanked) == 0 && WrongCode.All.Has(t.Name, row));

    /// <summary>첫 틀린 코드가 바꾸지 않은 제품 메서드가 돈 적이 있는가. 없으면 모든 메서드를 바꾼 것과 같은 프로그램이다.</summary>
    public static bool OthersEntered => Where(static (t, row) => (t.Inside[row] | t.Setup[row]) != 0 && !WrongCode.First.Has(t.Name, row) && WrongCode.All.Has(t.Name, row)).Count > 0;

    /// <summary>이 property의 사례가 지나간 메서드.</summary>
    public static List<(string Assembly, int Row)> CoveredBy(string id) => StubRun.SightOf(id) is { } sight ? Where((t, row) => sight.CoverOf(t.Index, t.Ways.Length)[row] != 0) : [];

    /// <summary>준비(픽스처, 정적 초기화)가 비어 있는 메서드를 부른 적이 있는가. 없으면 property가 돌지 않은 것은 틀린 코드 때문이 아니다.</summary>
    public static bool IsSetupBlanked => Where(static (t, row) => (t.Setup[row] & Blanked) != 0).Count > 0;

    /// <summary>준비(픽스처, 정적 초기화)가 부른 메서드인가.</summary>
    public static bool InSetup((string Assembly, int Row) method) => TableOf(method.Assembly).Setup[method.Row] != 0;

    /// <summary>지금까지 불린 횟수(<see cref="MostLooks"/>까지). 끝나지 않는 반복을 도는 메서드는 많이 불린다.</summary>
    public static int CallsOf((string Assembly, int Row) method) => TableOf(method.Assembly).Looks[method.Row];

    /// <summary>패키지를 거쳐 불리는 메서드.</summary>
    static List<(string Assembly, int Row)> Throughs => Where(static (t, row) => (t.Packages[row] & Through) != 0);

    /// <summary>시험할 틀린 코드를 다 정했다. 더 보지 않는다.</summary>
    public static void Settle()
    {
        looks = false;
        throughs = Throughs;
    }

    /// <summary>새 문맥에 불러왔던 앱의 어셈블리를 더 돌리지 않는다.</summary>
    public static void Drop(AssemblyLoadContext world)
    {
        lock (Gate) Modes.RemoveAll(field => AssemblyLoadContext.GetLoadContext(field.Module.Assembly) == world);
    }

    sealed class Sharing : IDisposable
    {
        public void Dispose() => SetMode(ResultFormat.ModeOriginal);
    }
}
