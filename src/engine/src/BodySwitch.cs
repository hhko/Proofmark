#pragma warning disable IL3000, IL2026
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Proofmark;

/// <summary>시제품(#268): 제품 어셈블리의 본문 스위치와, 되돌리는 동안 다른 property의 사례를 멈추는 문.</summary>
internal static class BodySwitch
{
    static readonly Lock Gate = new();
    static readonly List<FieldInfo> Fields = [];
    static int original;
    static readonly AsyncLocal<int> Flow = new();
    /// <summary>스위치가 2일 때 원래 본문인가. 흐름이 끊긴 곳(먼저 시작한 스레드, 정적 타이머)은 원래 본문이다: 증명을 잃을 뿐이다.</summary>
    static readonly Func<bool> Ask = static () => Flow.Value != 2;
    static TimeSpan? cpuBefore;

    public static bool Answers { get; } = Environment.GetEnvironmentVariable("PM_ANSWER") == "1";
    /// <summary>답만 바꾸는 켬을 차례로 돌릴 때, 정하지 않은 흐름이 따르는 것. 한꺼번에 돌릴 때는 0이고 그런 흐름은 원래 본문이다.</summary>
    static volatile int otherwise;

    /// <summary>제품 밖에서 부른 것이면 1(끔)이나 2(켬), 제품 안에서 다시 부른 것이면 0. 본문이 뒤에 이어 가는 비동기 흐름도 안쪽으로 남는다.</summary>
    static Func<int, int> EnterOf(Assembly assembly, bool silent)
    {
        if (!Faces) return silent ? static _ => Enters(true) : static _ => Enters(false);
        var table = TableOf(assembly.GetName().Name!);
        return row => Enters(table, row, silent);
    }

    /// <summary>시제품: 틀린 코드를 제품에서 몇 메서드만 바꾼 것으로 한다(<see cref="Mutant"/>). 그래서 DB 설정과 DI 등록 같은 제품의 준비 코드는 온전하다.</summary>
    public static bool Faces { get; } = Environment.GetEnvironmentVariable("PM_FACE") == "1";

    /// <summary>제품 어셈블리 하나의 메서드마다 할 일(0 원래 본문, 1 답을 바꾸는 일을 다 하고 원래 답을 주기, 2 답만 바꾸기, 3 통째로 바꾸기)과, 누가 지나갔는지 본 것.</summary>
    sealed class Table(string name, int index, int count)
    {
        public string Name => name;

        public int Index => index;

        public volatile byte[] Ways = new byte[count + 1];

        /// <summary>스택을 볼 차례를 정하는 횟수.</summary>
        public readonly int[] Looks = new int[count + 1];

        /// <summary>준비(픽스처, 정적 생성자)가 지나갔는가, 사례가 지나갔는가. 1은 온전할 때, 2는 비어 있을 때다.</summary>
        public readonly byte[] Setup = new byte[count + 1], Inside = new byte[count + 1];

        /// <summary>1은 패키지가 곧장 부른 것, 2는 스택에 패키지가 있던 것이다.</summary>
        public readonly byte[] Packages = new byte[count + 1];
    }

    static volatile bool looks = true;

    /// <summary>앱의 시작점에서 이어진 흐름인가. 웹 서버는 요청을 이 흐름에서 떼어 돌린다.</summary>
    static readonly AsyncLocal<bool> Rooted = new();

    /// <summary>
    /// 누가 지나가는지 본다. 어떤 틀린 코드를 더 시험할지만 정하므로, 못 본 것이 있어도 틀리게 증명하지 않는다. 주인을 모르는 흐름의 것은 지금 도는 property 모두의 것으로 본다.
    /// </summary>
    static void Look(Table table, int row, bool blank)
    {
        var bit = blank ? (byte)2 : (byte)1;
        // 사례가 처음 닿아 돈 정적 생성자는 준비다.
        var sight = Statics.IsRunning ? null : StubRun.Sight;
        if (sight is not null)
        {
            Note(sight);
            sight.Call(table.Name, row);
        }
        else if (Statics.IsRunning || Rooted.Value || StubRun.Running is not { Length: > 0 } running) table.Setup[row] |= bit;
        else foreach (var one in running) Note(one);

        if (table.Looks[row] < 256 && Interlocked.Increment(ref table.Looks[row]) is 1 or 2 or 16 or 256)
        {
            var trace = new System.Diagnostics.StackTrace(false);
            // 모듈 초기화도 준비다.
            if (trace.GetFrames().Any(static f => f.GetMethod() is { IsStatic: true, Name: ".cctor" })) table.Setup[row] |= bit;
            var (direct, packages) = PackagesOf(trace);
            if (packages.Count == 0) return;
            table.Packages[row] |= direct ? (byte)3 : (byte)2;
            foreach (var package in packages) PackageCaches.Add(package);
        }

        void Note(PropertySight sight)
        {
            var cover = sight.CoverOf(table.Index, table.Ways.Length);
            if (blank && !sight.Blanked) sight.Blanked = true;
            if ((cover[row] & bit) != 0) return;
            cover[row] |= bit;
            table.Inside[row] |= bit;
        }
    }

    static readonly string Shared = Path.GetDirectoryName(typeof(object).Assembly.Location)!;

    /// <summary>제품 메서드가 불렸을 때 스택에 있던 패키지들과, 그 가운데 하나가 곧장 불렀는가. 사이에 낀 .NET의 프레임은 건너뛴다.</summary>
    static (bool Direct, HashSet<Assembly> Packages) PackagesOf(System.Diagnostics.StackTrace trace)
    {
        var (inside, direct, nearest) = (false, false, true);
        HashSet<Assembly> packages = [];
        foreach (var frame in trace.GetFrames())
        {
            if (frame.GetMethod()?.DeclaringType?.Assembly is not { } assembly || assembly == typeof(BodySwitch).Assembly) continue;
            // 첫 제품 프레임은 불린 메서드다.
            if (!inside)
            {
                inside = Products.Contains(assembly);
                continue;
            }

            if (assembly.IsDynamic || assembly.Location.StartsWith(Shared, StringComparison.OrdinalIgnoreCase)) continue;
            if (!Products.Contains(assembly) && assembly != Assembly.GetEntryAssembly() && !Direct.IsFramework(assembly.GetName().Name!))
            {
                direct |= nearest;
                packages.Add(assembly);
            }

            nearest = false;
        }

        return (direct, packages);
    }

    static List<(string Assembly, int Row)> Where(Func<string, Table, int, bool> how)
    {
        lock (Tables) return [.. Tables.SelectMany(t => Enumerable.Range(1, t.Value.Ways.Length - 1).Where(row => how(t.Key, t.Value, row)).Select(row => (t.Key, row)))];
    }

    /// <summary>사례 안에서만 돈 메서드: 웹 프레임워크가 부르는 엔드포인트가 쓰는 서비스, 패키지가 부르는 처리기.</summary>
    public static List<(string Assembly, int Row)> InCases => Where(static (_, t, row) => (t.Inside[row] & 1) != 0 && t.Setup[row] == 0);

    /// <summary>준비(픽스처, 정적 초기화)가 부른 메서드인가.</summary>
    public static bool InSetup(string assembly, int row) => TableOf(assembly).Setup[row] != 0;

    /// <summary>패키지가 곧장 부른 메서드: 모델 설정, 마이그레이션, 처리기.</summary>
    public static List<(string Assembly, int Row)> ByPackages => Where(static (_, t, row) => (t.Packages[row] & 1) != 0 && ((t.Inside[row] | t.Setup[row]) & 2) == 0);

    /// <summary>이 property의 사례가 지나간 메서드.</summary>
    public static IEnumerable<(string Assembly, int Row)> CoveredBy(string id) =>
        StubRun.SightOf(id) is { } sight ? Where((_, t, row) => sight.CoverOf(t.Index, t.Ways.Length)[row] != 0) : [];

    /// <summary>지금까지 불린 횟수(256까지). 끝나지 않는 반복을 도는 메서드는 많이 불린다.</summary>
    public static int CallsOf(string assembly, int row) => TableOf(assembly).Looks[row];

    /// <summary>더 보지 않는다.</summary>
    public static void Settle() => looks = false;

    static readonly Dictionary<string, Table> Tables = [with(StringComparer.Ordinal)];

    static Table TableOf(string assembly)
    {
        lock (Tables) return Tables.TryGetValue(assembly, out var table) ? table : Tables[assembly] = new(assembly, Tables.Count, Mutant.Counts.GetValueOrDefault(assembly));
    }

    /// <summary>첫 틀린 코드가 바꾸지 않은 제품 메서드가 돈 적이 있는가. 없으면 모든 메서드를 바꾼 것과 같은 프로그램이다.</summary>
    public static bool OthersEntered => Where(static (name, t, row) => (t.Inside[row] | t.Setup[row]) != 0 && !Mutant.First.Has(name, row)).Count > 0;

    static Mutant? worn;

    /// <summary>패키지를 거쳐 불리는 메서드의 본문이 달라졌으면, 패키지가 담아 둔 답은 앞 프로그램의 것이다.</summary>
    static void Renew(Mutant? mutant)
    {
        var before = worn;
        worn = mutant;
        if (!PackageCaches.Any || Where((name, t, row) => (t.Packages[row] & 2) != 0 && (before?.Has(name, row) == true) != (mutant?.Has(name, row) == true)).Count == 0) return;
        PackageCaches.Clear();
        Reruns.Initialize();
    }

    /// <summary>
    /// 이 틀린 코드로 둔다. 없으면 모두 원래대로다. <paramref name="answers"/>면 원래 본문을 끝까지 돌리고 답만 바꾼다. <paramref name="kept"/>이면 바꾸는 데 드는 일을 똑같이 하고
    /// 원래 답을 준다: 켬에서 늦어서 떨어진 것이면 여기서도 떨어진다.
    /// </summary>
    public static void Use(Mutant? mutant, bool answers, bool kept = false)
    {
        if (mutant is null)
        {
            Set(true);
            Renew(null);
            return;
        }

        foreach (var name in Mutant.Counts.Keys)
        {
            var table = TableOf(name);
            var ways = new byte[table.Ways.Length];
            for (var row = 1; row < ways.Length; row++) ways[row] = mutant.Has(name, row) ? kept ? (byte)1 : answers ? (byte)2 : (byte)3 : (byte)0;
            table.Ways = ways;
        }

        Mode(3);
        Renew(kept ? null : mutant);
    }

    static int Enters(Table table, int row, bool silent)
    {
        var way = table.Ways[row];
        if (way == 0)
        {
            if (looks) Look(table, row, blank: false);
            return 0;
        }

        if (looks) Look(table, row, blank: way != 1);
        // 틀린 답 때문에 끝나지 않는 재귀는 프로세스를 죽인다. 그 전에 예외로 끊는다.
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (way == 3) return 3;
        // 답만 바꾸는 메서드의 본문이 다시 부르는 것은 원래대로다. 바깥의 답이 어차피 바뀐다.
        if (Flow.Value > 10) return 0;
        // 답이 없는 메서드의 켬은 아무 일도 하지 않는다. 그 대조군은 원래 본문이다.
        if (silent) return way == 1 ? 0 : 3;
        Flow.Value = 20 + way;
        return way;
    }

    /// <summary>답이 없는 메서드를 부른 사례들. 사례의 흐름이 아닌 곳(픽스처, 먼저 시작한 스레드)의 호출은 누구의 것인지 모르므로 모두의 것으로 본다.</summary>
    static readonly AsyncLocal<StrongBox<bool>?> Case = new();
    static readonly StrongBox<bool> Stray = new();
    static volatile bool second;

    public static void Begin(StrongBox<bool> called) => Case.Value = called;

    /// <summary>둘째 단계로 갈 까닭이 있는가. 주인을 모르는 호출은 이 property의 것일 수 있다고 본다.</summary>
    public static bool Silent(StrongBox<bool> called) => called.Value || Stray.Value;

    static int Enters(bool silent)
    {
        var way = Flow.Value;
        if (way > 10) return 0;
        if (silent && second && (way == 0 ? otherwise : way) == 2) return 3;
        var by = way == 0 ? 20 : 10;
        if (way == 0) way = otherwise;
        if (way == 0) return 0;
        Flow.Value = by + way;
        if (silent) (Case.Value ?? Stray).Value = true;
        return way;
    }

    static readonly Action<int> Leave = static _ =>
    {
        var way = Flow.Value;
        Flow.Value = way > 20 ? 0 : way - 10;
    };

    static readonly Func<object?, object?, int, object?, object?> After = static (own, stub, way, error) =>
    {
        if (error is Exception thrown && way == 1) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(thrown);
        return own is null ? stub : AnswerLater.Of(own, stub, way);
    };

    /// <summary>이 흐름만 정한다.</summary>
    public static void FlowTo(bool toOriginal) => Flow.Value = toOriginal ? 1 : 2;

    static readonly Lock Logging = new();

    public static void Log(string text)
    {
        if (Environment.GetEnvironmentVariable("PM_LOG") is not { } file) return;
        lock (Logging) File.AppendAllText(file, $"{Environment.ProcessId} {Environment.TickCount64} {text}");
    }

    public static bool Fans { get; } = Environment.GetEnvironmentVariable("PM_FAN") == "1";
    public static bool Pairs { get; } = Environment.GetEnvironmentVariable("PM_PAIR") == "1";
    static int running;

    static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    static BodySwitch()
    {
        Reruns.Remember();
        Statics.Listen();
        Rooted.Value = true;
        AppContext.SetData("Proofmark.Switch", (Action<object>)(static type => Add(((Type)type).Assembly)));
        if (Faces)
        {
            // 어셈블리마다 제품의 코드가 처음 도는 순간에 스스로 알려 온다.
            Use(Mutant.First, answers: false);
            return;
        }

        AppDomain.CurrentDomain.AssemblyLoad += static (_, e) => Add(e.LoadedAssembly);
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies()) Add(assembly);
    }

    public static bool Has { get { lock (Gate) return (Faces || Fields.Count > 0) && Environment.GetEnvironmentVariable("PM_PLAIN") != "1"; } }

    public static int K { get; } = int.TryParse(Environment.GetEnvironmentVariable("PM_K"), out var k) ? k : 10;

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("Trimming", "IL2075")]
    static void Add(Assembly assembly)
    {
        if (assembly.IsDynamic || assembly.GetType("<ProofmarkSwitch>")?.GetField("Original") is not { } field) return;
        lock (Gate)
        {
            if (!Fields.Contains(field)) Fields.Add(field);
            field.DeclaringType!.GetField("Ask")!.SetValue(null, Ask);
            field.DeclaringType.GetField("Enter")!.SetValue(null, EnterOf(assembly, silent: false));
            field.DeclaringType.GetField("EnterSilent")!.SetValue(null, EnterOf(assembly, silent: true));
            field.DeclaringType.GetField("Leave")!.SetValue(null, Leave);
            field.DeclaringType.GetField("After")!.SetValue(null, After);
            field.SetValue(null, original);
        }
    }

    public static List<Assembly> Products { get { lock (Gate) return [.. Fields.Select(static f => f.Module.Assembly)]; } }

    public static void Set(bool toOriginal) => Mode(toOriginal ? 1 : 0);

    public static void Answer(bool toOriginal, int stage)
    {
        if (stage == 0)
        {
            Set(toOriginal);
            return;
        }

        second = stage == 2;
        otherwise = toOriginal ? 1 : 2;
        Mode(3);
    }

    static void Mode(int mode)
    {
        lock (Gate)
        {
            original = mode;
            foreach (var field in Fields) field.SetValue(null, original);
        }
    }

    /// <summary>사례 하나를 시작한다. 다른 property들이 되돌리는 중이면 끝날 때까지 기다린다. 되돌리기에는 한도가 있다.
    /// 첫 사례는 모이는 동안에도 들어온다: 곧 함께 실패할 것이고, 다른 property가 이것을 기다릴 수 있다.</summary>
    public static void EnterCase(bool first)
    {
        lock (Door)
        {
            while ((Gathering.Count > 0 && !first) || replaying is not null) Monitor.Wait(Door);
            running++;
            cpuBefore ??= Environment.CpuUsage.TotalTime;
            if (first) Log($"enter {running}\n");
        }
    }

    /// <summary>다시 모이는 곳에 들어가려 한다.</summary>
    public static void Reenter()
    {
        lock (Door) running++;
    }

    public static void LeaveCase()
    {
        lock (Door)
        {
            running--;
            Monitor.PulseAll(Door);
        }
    }

    static readonly object Door = new();
    static readonly Dictionary<(int, bool, int), Group> Gathering = [];
    static Group? replaying;

    /// <summary>
    /// 처음 실패를 찾은 property들이 함께 되돌린다. 스위치는 프로세스에 하나이므로 차례로 하면 느린 property의 시간이 더해진다. 순서는 모두 모인 뒤, 돌리기 전에 한 번 뽑는다.
    /// </summary>
    internal sealed class Group
    {
        public bool[] Order = [];
        public int Members;
        int done;
        int trial;
        TimeSpan slowest;
        TimeSpan sum;
        int stage;
        Timer? guard;

        /// <summary>도는 사례가 없을 때까지 기다린다. 한도 안에 끝나지 않으면 null이다.</summary>
        /// <summary>
        /// 되풀이하는 수. 견주는 호스트가 돌리던 사례 수(구현이 통과한 수)를 stub 둘이 나눠 쓰므로, 그 호스트를 뺀 만큼을 넘지 않는다. PM_ON과 PM_OFF로 고정할 수 있다.
        /// 빠른 사례는 구현의 사례 수가 적어도 끝까지(2K번) 돌린다. 순서를 뽑기 전에, 처음 실패한 사례가 걸린 시간만 보고 정한다. 결과를 보고 정하지 않는다.
        /// </summary>
        public static int Count(int passed, TimeSpan took) =>
            int.TryParse(Environment.GetEnvironmentVariable("PM_T"), out var given) ? given : took * 2 * K <= Free ? 2 * K : Math.Clamp(passed / 2, 3, 2 * K);

        public static bool IsFree(TimeSpan took) => took * 2 * K <= Free;

        static readonly TimeSpan Free = TimeSpan.FromMilliseconds(200);

        /// <summary>
        /// 순서를 뽑는다. 켬이 셋 이상이고 끔이 하나 이상인 줄 가운데 어느 것이나 같은 확률이다. 켬과 끔의 수를 정해 두면 남은 수로 다음 차례를 맞힐 수 있어서, 같은 횟수에서 한계가 더 크다.
        /// </summary>
        internal static bool[] Draw(int count)
        {
            var bits = new bool[count];
            do
            {
                for (var i = 0; i < count; i++) bits[i] = System.Security.Cryptography.RandomNumberGenerator.GetInt32(2) == 0;
            }
            while (bits.Count(off => !off) < Math.Min(3, count - 1) || !bits.Contains(true));
            return bits;
        }

        public static Group? Join(TimeSpan took, int count, bool fans, int stage)
        {
            var key = (count, fans, stage);
            lock (Door)
            {
                if (!Gathering.TryGetValue(key, out var group)) Gathering[key] = group = new() { stage = stage };
                running--;
                group.Members++;
                group.sum += took;
                if (took > group.slowest) group.slowest = took;
                Monitor.PulseAll(Door);
                var since = Environment.TickCount64;
                while (replaying != group)
                {
                    if (replaying is null && running == 0)
                    {
                        Gathering.Remove(key);
                        replaying = group;
                        group.Size = group.Members;
                        if (fans)
                        {
                            // 기다리기만 하는 사례면 한꺼번에 돌려도 서로 늦추지 않는다. CPU를 쓰면 코어가 나눠 쓰는 만큼만 돌린다. 결과를 보기 전에 정한다.
                            var busy = (Environment.CpuUsage.TotalTime - cpuBefore!.Value) / group.sum;
                            var some = count;
                            group.Each = int.TryParse(Environment.GetEnvironmentVariable("PM_T"), out var given) ? given : busy < 0.5 ? 2 * K : Math.Clamp(some * Environment.ProcessorCount / group.Members, 3, 2 * K);
                            BodySwitch.Log($"fan {group.Members} x {group.Each} busy {busy:F2}\n");
                            otherwise = 0;
                            second = false;
                            Mode(stage != 0 ? 3 : 2);
                            group.Guard(TimeSpan.FromTicks(5 * group.slowest.Ticks * (1 + group.Members * group.Each / Environment.ProcessorCount)));
                            Monitor.PulseAll(Door);
                            break;
                        }

                        group.Order = Draw(count);
                        BodySwitch.Log($"group {group.Members}\n");
                        group.Turn();
                        Monitor.PulseAll(Door);
                        break;
                    }

                    if (replaying is not null) since = Environment.TickCount64;
                    if (Environment.TickCount64 - since > Math.Max(Limit.TotalMilliseconds, 5 * group.slowest.TotalMilliseconds))
                    {
                        if (--group.Members == 0) Gathering.Remove(key);
                        Monitor.PulseAll(Door);
                        return null;
                    }

                    Monitor.Wait(Door, 50);
                }

                return group;
            }
        }

        void Turn()
        {
            Answer(Order[trial], stage);
            Guard(5 * slowest);
        }

        /// <summary>한꺼번에 돌린 것 하나가 끝났다. 모두 끝날 때까지 기다린다.</summary>
        public void Landed(bool goesOn)
        {
            lock (Door)
            {
                // 차례로 돌리는 묶음에 들어갈 때 다시 뺀다.
                if (goesOn) running++;
                if (--Members == 0)
                {
                    guard?.Dispose();
                    Set(false);
                    replaying = null;
                    Monitor.PulseAll(Door);
                }

                while (Members > 0) Monitor.Wait(Door);
            }
        }

        public int Size, Each;

        void Guard(TimeSpan slow)
        {
            guard?.Dispose();
            var limit = slow > Limit ? slow : Limit;
            guard = new(static _ =>
            {
                Console.Error.WriteLine("proofmark: PMSTOP a replayed case did not end");
                System.Diagnostics.Process.GetCurrentProcess().Kill();
            }, null, limit, Timeout.InfiniteTimeSpan);
        }

        /// <summary>내 사례가 이번 차례를 끝냈다. 모두 끝날 때까지 기다린다. 더 돌지 않으면 <paramref name="leave"/>다.</summary>
        public void Next(bool leave)
        {
            lock (Door)
            {
                var mine = trial;
                if (leave) Members--;
                else done++;
                if (done == Members)
                {
                    done = 0;
                    trial++;
                    if (Members == 0 || trial == Order.Length)
                    {
                        guard?.Dispose();
                        Set(false);
                        replaying = null;
                    }
                    else
                    {
                        Turn();
                    }

                    Monitor.PulseAll(Door);
                }

                while (!leave && trial == mine) Monitor.Wait(Door);
            }
        }
    }
}
