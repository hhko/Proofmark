using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Proofmark;

/// <summary>
/// 엔진 stub 위에서 도는 실행(#226)에서 엔진이 다르게 하는 일. 변수의 뜻은 <see cref="ResultFormat"/>에 있다. <see cref="ResultFormat.StubVariable"/>이 없는
/// 실행에는 아무 일도 하지 않는다.
/// </summary>
internal static class StubRun
{
    /// <summary>엔진이 리플렉션을 쓰는 까닭의 설명. stub 실행에서만 도는 코드에 단다.</summary>
    internal const string NotTrimmed = "A stub run is never trimmed: the CLI starts it from a copy of the build output.";

    static readonly ConcurrentDictionary<string, PropertySight> Sights = [with(StringComparer.Ordinal)];
    static readonly AsyncLocal<PropertySight?> Current = new();

    /// <summary>던져진 예외마다, 그때의 property. 처리하지 않은 예외가 어느 것의 스레드에서 났는지 안다.</summary>
    static readonly ConditionalWeakTable<Exception, PropertySight> Thrown = [];

    static volatile PropertySight[] running = [];
    static int listens;

    /// <summary>
    /// 계획(<see cref="StubPlan"/>) 없이 stub의 이름만 받은 실행의 실패도 견준 것으로 적는가. CLI의 테스트만 켠다: 손으로 쓴 틀린 제품을 제 프로세스에서 돌리므로 되돌릴 원래 코드가 없다. CLI가 띄운
    /// 호스트에는 늘 계획이 있다.
    /// </summary>
    internal static bool IsTrusted { get; set; }

    /// <summary>
    /// 이 property를 이 호스트에서 돌릴 필요가 없는가. 그러면 본문을 부르지 않고 결과도 적지 않는다. 결과가 없는 stub은 거부한 것으로 세지 않으므로, 잘못 건너뛰어도 증명됨이 늘지 않는다.
    /// </summary>
    public static bool Skips(string propertyId)
    {
        if (ResultFiles.Stub() is null) return false;
        if (IsLeftOut(propertyId)) return true;
        HostNotice.ReachedProperty();
        if (Judge.On) Statics.Reach();
        return false;
    }

    /// <summary>계획(<see cref="StubPlan"/>)이 이 property를 뺐는가. 구현에서 통과하지 못했거나, 앞의 호스트를 죽인 것이다.</summary>
    public static bool IsLeftOut(string propertyId) => StubPlan.Current is { } plan && (plan.Only?.Contains(propertyId) == false || plan.Without.Contains(propertyId));

    /// <summary>
    /// AppContext.BaseDirectory를 CLI가 정한 폴더로 두고, 앞 실행이 디스크에 남긴 것을 지켜보기 시작한다. 생성된 모듈 초기화가 부른다.
    /// </summary>
    public static void Prepare()
    {
        if (ResultFiles.Session() is not null) Refutations.Watch();
        if (ResultFiles.Stub() is null) return;
        DiskTrace.Watch();
        OutsideGuard.WatchConnections();
        ForgetUnowned();
        Judge.Start();
        if (RunVariables.Get(ResultFormat.StubBaseVariable) is { Length: > 0 } folder) AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", folder);
    }

    /// <summary>이 실행 문맥에서 일어나는 일을 그 property의 것으로 적기 시작한다. 돌려준 것을 <see cref="Leave"/>에 넘긴다.</summary>
    public static PropertySight? Enter(string propertyId)
    {
        var before = Current.Value;
        var sight = Sights.GetOrAdd(propertyId, static id => new(id));
        Current.Value = sight;
        if (!Judge.On) return before;
        lock (Sights) running = [.. running, sight];
        sight.Marks.Push(Alive.Begin(propertyId));
        if (Interlocked.Exchange(ref listens, 1) == 0) Listen();
        return before;
    }

    public static void Leave(PropertySight? before)
    {
        Ended(Current.Value);
        Current.Value = before;
    }

    /// <summary>비동기 property가 끝났다. 거기서 바꾼 문맥은 부른 쪽으로 나가지 않는다.</summary>
    public static void Ended(PropertySight? sight)
    {
        if (!Judge.On || sight is null) return;
        lock (Sights)
            if (Array.IndexOf(running, sight) is >= 0 and var at) running = [.. running[..at], .. running[(at + 1)..]];
        if (sight.Marks.TryPop(out var slot)) Alive.End(slot);
    }

    /// <summary>
    /// 틀린 코드의 답을 받은 백그라운드 스레드가 예외로 끝나면 .NET은 프로세스를 끝낸다. 그러면 이웃까지 결과를 잃으므로, 그 property의 사례만 그 예외로 끝낸다. 어느 것의 스레드인지 모르면 지금 도는 것
    /// 모두의 것으로 본다: 증명을 잃을 뿐이다.
    /// </summary>
    static void Listen()
    {
        try
        {
            ExceptionHandling.SetUnhandledExceptionHandler(static error =>
            {
                if (error is StillJudgingException) return true;
                foreach (var sight in Thrown.TryGetValue(error, out var owner) ? [owner] : Running) sight.Fail(error);
                return true;
            });
        }
        catch (InvalidOperationException)
        {
            // 앱이 먼저 정했다.
        }
    }

    /// <summary>지금 도는 property들.</summary>
    public static PropertySight[] Running => running;

    static volatile Strays? strays;

    /// <summary>어느 property의 것도 아닌 예외를 모을 곳. null이면 모으지 않는다.</summary>
    public static Strays? Strays
    {
        set => strays = value;
    }

    /// <summary>지금 문맥의 property가 본 것을 담는 곳. 어느 property의 것도 아니면(픽스처, 정적 초기화) null이다.</summary>
    public static PropertySight? Sight => Current.Value;

    /// <summary>지금 문맥의 property.</summary>
    public static string? CurrentId => Current.Value is { Id.Length: > 0 } sight ? sight.Id : null;

    /// <summary>
    /// 앱의 준비를 엔진이 스스로 한 번 더 시킨다. 거기서 본 것은 아무 데도 적지 않는다: 앱이 처음 시작할 때 이미 본 것이고, 마침 차례였던 property의 탓이 아니다.
    /// </summary>
    public static void Aside(Action work)
    {
        var before = Current.Value;
        Current.Value = new("");
        try
        {
            work();
        }
        finally
        {
            Current.Value = before;
        }
    }

    public static PropertySight? SightOf(string propertyId) => Sights.GetValueOrDefault(propertyId);

    /// <summary>어느 property의 것도 아닌 때(픽스처, 정적 초기화) 본 것.</summary>
    public static PropertySight Unowned { get; } = new("");

    /// <summary>다른 틀린 코드에서 처음부터 돈다. 엔진이 지켜보기 전에 막힌 일은 남긴다: 앱이 그것 없이 시작했다.</summary>
    public static void ForgetUnowned()
    {
        Unowned.Forget();
        if (AppContext.GetData(ResultFormat.MissedKey) is string missed) Unowned.Traces.Block(missed, null);
    }

    /// <summary>지금 문맥의 것을 적을 곳.</summary>
    static PropertySight Owner => Current.Value ?? Unowned;

    /// <summary>앞 실행이 디스크에 남긴 것을 보았다.</summary>
    public static void Left(string path) => Owner.Traces.Left(path);

    /// <summary>
    /// 바깥 상태에 닿으려다 막혔다. 정적 생성자는 준비다. 처음 닿은 property가 어느 것이냐에 따라 판정이 달라지지 않게, 그 property의 것으로 적지 않는다.
    /// </summary>
    public static void Blocked(string what, string? place) => Doer.Traces.Block(what, place);

    /// <summary>지금 문맥에서 일을 하는 것. 정적 생성자는 준비다.</summary>
    static PropertySight Doer => Statics.IsRunning ? Current.Value is { Id.Length: 0 } aside ? aside : Unowned : Owner;

    /// <summary>
    /// 원본에는 있지만 이 실행에는 없는 것을 읽으려 했다. 준비가 그랬으면 CLI에도 알린다: 준비가 실패해 property가 시작하지 못하면 여기서는 적을 데가 없다.
    /// </summary>
    public static void Withhold(string path)
    {
        var doer = Doer;
        if (doer.Traces.Withheld is not null) return;
        doer.Traces.Withhold(path);
        if (doer != Unowned) return;
        var (what, place) = OutsideGuard.Withheld(path);
        OutsideGuard.Record(new(null, what, place, IsStopped: false));
    }

    /// <summary>
    /// 런타임이 코드를 불러오거나 컴파일하지 못해 던진 예외면 적는다. stub의 IL이 잘못됐으면 이것이 나오고, 테스트가 잡으면 단언의 실패로만 보인다.
    /// <para>
    /// 예외를 던진 스레드에서, 아직 아무것도 풀리지 않았을 때 돈다. 깨운 스레드가 던진 것(<see cref="ThreadInterruptedException"/>)에서는 잠금을 포함해 아무것도 기다리면 안 된다: Windows 밖의 .NET은 그 스레드의 기다림을 맡는
    /// 잠금을 쥔 채 이것만은 던진다(WaitSubsystem.ThreadWaitInfo.Unix.cs의 _waitMonitor). 여기서 기다리면 그 잠금을 다시 잡으려다 멈추고, 그때 모든 기다림이 함께 쓰는 잠금도 쥐고 있어 프로세스 전체가 멈춘다. 그래서 누구의
    /// 것인지 적지 않는다.
    /// </para>
    /// </summary>
    public static void Observe(Exception exception)
    {
        if (exception is StillJudgingException) return;
        if (Current.Value is null) strays?.See(exception);
        if (exception is ThreadInterruptedException) return;
        if (listens != 0 && Current.Value is { } thrower) Thrown.AddOrUpdate(exception, thrower);
        // 스택 추적의 줄 번호를 읽는 .NET의 코드가 던진 것은 PDB에 없는 감싼 메서드 때문이고 stub과 상관없다.
        if (exception is BadImageFormatException && exception.StackTrace?.Contains("System.Reflection.", StringComparison.Ordinal) == true) return;
        if (exception is InvalidProgramException or TypeLoadException or BadImageFormatException or MissingMemberException or System.Security.VerificationException)
            Owner.Traces.Faults[exception.GetType().FullName!] = 0;
    }

    /// <summary>그 property가 본 것과 어느 property의 것도 아닌 때 본 것.</summary>
    public static Traces SeenBy(string propertyId) => (SightOf(propertyId)?.Traces ?? new()).With(blocks: true, Unowned.Traces);

    /// <summary>테스트 프로젝트가 허락한 곳(#236, "속성=값")에 닿았다. 어느 property의 것도 아니면 모든 property에 적는다.</summary>
    public static void Reached(string place) => Owner.Places[place] = 0;

    /// <summary>그 property가 닿은, 허락한 곳. 서수 순.</summary>
    public static IReadOnlyList<string> PlacesOf(string propertyId) =>
        [.. Unowned.Places.Keys.Concat(SightOf(propertyId)?.Places.Keys ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>지금 문맥의 property가 문(<see cref="Turn"/>)에서 기다린 시간을 더한다. 사례에 걸린 시간에서 뺀다.</summary>
    public static void Waited(long ticks) => Owner.Wait(ticks);

    public static long WaitedBy(string propertyId) => SightOf(propertyId)?.WaitedTicks ?? 0;
}

/// <summary>property 하나가 이 프로세스에서 도는 동안 본 것과 한 것.</summary>
internal sealed class PropertySight(string id)
{
    /// <summary>한 사례에서 이만큼 부르고도 <see cref="Long"/> 넘게 돌면 끝나지 않는 반복이다. 둘 다 가설이다. 원래 코드에서도 그렇게 오래 걸리는 것이면 그만큼 더 기다린다(<see cref="Pace"/>).</summary>
    const long Many = 1 << 22;

    /// <inheritdoc cref="Many"/>
    static readonly TimeSpan Long = TimeSpan.FromMilliseconds(200);

    volatile Traces traces = new();
    volatile byte[][]? ways;
    volatile bool isCut;
    byte[]?[] covers = [];
    long calls, began, waited;
    TimeSpan spent;

    public string Id => id;

    /// <summary>지금 도는 코드에서 본 것. 틀린 코드를 바꿀 때 새것으로 바꾼다(<see cref="Forget"/>).</summary>
    public Traces Traces
    {
        get => traces;
        set => traces = value;
    }

    /// <summary>지금 도는 틀린 코드에서 바뀐 메서드를 지나갔는가. 그러고도 통과하면 약한 것이다.</summary>
    public bool IsBlanked { get; set; }

    /// <summary>견주는 때에 이 property의 사례가 만나는 코드(<see cref="BodySwitch.Wear"/>). 원래 코드면 null이다.</summary>
    public byte[][]? Ways
    {
        get => ways;
        set => ways = value;
    }

    /// <summary>견주는 때에 이번 사례가 틀린 답을 받았는가. 답이 없는 메서드가 아무 일도 하지 않은 것은 들지 않는다.</summary>
    public bool IsAnswered { get; set; }

    /// <summary>지금 도는 코드에서, 사례가 깨운 정적 생성자를 끝낸 예외. 진짜 프로그램이면 사례도 거기서 끝난다.</summary>
    public Exception? Fault { get; set; }

    /// <summary>이 property의 테스트가 시간을 알 수 있는가.</summary>
    public bool IsTimed { get; } = StubPlan.Current?.ReachOf(id).HasFlag(PropertyReach.Timed) == true;

    /// <summary>이 property의 테스트가 제 한도를 두고 기다리는 것일 수 있는가.</summary>
    public bool HasLimit { get; } = StubPlan.Current?.ReachOf(id).HasFlag(PropertyReach.Limits) == true;

    /// <summary>끊었던 사례가 원래 코드에서 걸린 시간. 잰 적이 없으면 null이다.</summary>
    public TimeSpan? Pace { get; set; }

    /// <summary>제품을 끝없이 부르는 것으로 보여 일찍 끊었지만, 제 한도까지 도는 것일 수 있어 한 번 더 오래 기다려 주는가.</summary>
    public bool IsPatient { get; set; }

    /// <summary>제품을 끝없이 부르는 반복을 끊은 적이 있고, 원래 코드에서는 그만큼 오래 걸리지 않고, 제 한도도 없는가. 그러면 그 틀린 코드에서는 다시 해도 끝나지 않는다.</summary>
    public bool IsSurelyEndless => Hot.Count > 0 && !IsTimed && !HasLimit && Pace is { } pace && Endless.Scaled(pace) <= Long;

    /// <summary>원래 코드에서도 사례마다 그만큼 걸리는가. 그러면 통과한 사례에 쓰는 시간에 한도를 두지 않는다(<see cref="Endless.Enough"/>).</summary>
    public bool IsSlow { get; set; }

    /// <summary>틀린 코드에서 사례 하나가 통과했다. 이 property에 쓸 시간을 다 썼으면 거짓이다.</summary>
    public bool Passes(TimeSpan took) => (spent += took) <= Endless.Enough || IsSlow;

    /// <summary>다른 틀린 코드에서 처음부터 돈다. 앞의 코드에서 본 것은 앞의 결과가 가지고 있다.</summary>
    public void Forget() => (Traces, IsBlanked, Fault) = (new(), false, null);

    /// <summary>닿은, 허락한 곳.</summary>
    public ConcurrentDictionary<string, byte> Places { get; } = [with(StringComparer.Ordinal)];

    /// <summary><see cref="Alive"/>의 자리들.</summary>
    public ConcurrentStack<int> Marks { get; } = [];

    /// <summary>끝나지 않는 반복이 부르던 메서드들. 틀린 코드가 바뀌어도 남는다.</summary>
    public HashSet<(string Assembly, int Row)> Hot { get; } = [];

    /// <summary>이번 사례가 띄운 스레드에서 처리하지 않은 예외.</summary>
    public Exception? Background { get; private set; }

    /// <summary>이번 사례를 끊었는가. 본문이 예외를 잡고 이어 가도 그 뒤의 호출은 모두 던지고, 끝난 모습은 세지 않는다.</summary>
    public bool IsCut => isCut;

    /// <summary>사례 하나를 시작한다.</summary>
    public void Begin()
    {
        if (isCut) Mark(ResultFormat.RunningNow);
        (calls, began, isCut, Background, IsAnswered) = (0, Stopwatch.GetTimestamp(), false, null, false);
    }

    /// <summary>제품의 메서드 하나를 불렀다. 여러 스레드가 부르면 덜 셀 수 있다: 늦게 알아챌 뿐이다.</summary>
    public void Call(string assembly, int row)
    {
        if (isCut) throw new EndlessCaseException(full: false);
        if (++calls < Many) return;
        // 이 뒤로는 반복의 몸통만 돈다. 거기서 불리는 것을 모은다.
        lock (Hot) Hot.Add((assembly, row));
        if ((calls & 0xFFF) != 0 || Stopwatch.GetElapsedTime(began) is var took && (took < Long || (Pace is { } pace && took < (IsPatient ? Endless.Own : Endless.Scaled(pace))))) return;
        Stop();
        throw new EndlessCaseException(full: false);
    }

    /// <summary>이번 사례를 끊는다. 다음에 제품을 부르는 자리가 던진다.</summary>
    public void Stop()
    {
        isCut = true;
        Mark(ResultFormat.RunningCut);
    }

    void Mark(byte state)
    {
        if (Marks.TryPeek(out var slot)) Alive.Mark(slot, state);
    }

    /// <summary>도는 사례를 이 예외로 끝낸다.</summary>
    public void Fail(Exception error)
    {
        Background ??= error;
        Endless.Cut(id);
    }

    /// <summary>이 property의 사례가 지나간 제품 메서드. 1은 온전할 때, 2는 비어 있을 때다.</summary>
    public byte[] CoverOf(int assembly, int rows)
    {
        var all = covers;
        if (assembly < all.Length && all[assembly] is { } known) return known;
        lock (this)
        {
            if (assembly >= covers.Length) Array.Resize(ref covers, assembly + 1);
            return covers[assembly] ??= new byte[rows];
        }
    }

    public long WaitedTicks => Interlocked.Read(ref waited);

    public void Wait(long ticks) => Interlocked.Add(ref waited, ticks);
}
