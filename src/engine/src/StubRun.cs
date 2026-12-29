using System.Collections.Concurrent;

namespace Proofmark;

/// <summary>
/// 엔진 stub 위에서 도는 실행(#226)에서 엔진이 다르게 하는 일. 변수의 뜻은 <see cref="ResultFormat"/>에 있다. 아직 아무도 <see cref="Prepare"/>를 부르지 않으므로 어떤 실행에서도 켜지지 않는다.
/// </summary>
internal static class StubRun
{
    /// <summary>엔진이 리플렉션을 쓰는 까닭의 설명. stub 실행에서만 도는 코드에 단다.</summary>
    internal const string NotTrimmed = "A stub run is never trimmed: the CLI starts it from a copy of the build output.";

    static readonly ConcurrentDictionary<string, PropertySight> Sights = [with(StringComparer.Ordinal)];
    static readonly AsyncLocal<PropertySight?> Current = new();

    /// <summary>AppContext.BaseDirectory를 CLI가 정한 폴더로 두고, 앞 실행이 디스크에 남긴 것과 바깥에 닿는 일을 지켜보기 시작한다.</summary>
    public static void Prepare()
    {
        if (ResultFiles.Stub() is null) return;
        DiskTrace.Watch();
        OutsideGuard.WatchConnections();
        ForgetUnowned();
        if (RunVariables.Get(ResultFormat.StubBaseVariable) is { Length: > 0 } folder) AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", folder);
    }

    /// <summary>이 실행 문맥에서 일어나는 일을 그 property의 것으로 적기 시작한다. 돌려준 것을 <see cref="Leave"/>에 넘긴다.</summary>
    public static PropertySight? Enter(string propertyId)
    {
        var before = Current.Value;
        Current.Value = Sights.GetOrAdd(propertyId, static id => new(id));
        return before;
    }

    public static void Leave(PropertySight? before) => Current.Value = before;

    /// <summary>지금 판정하는 property들.</summary>
    public static PropertySight[] Running => [];

    /// <summary>지금 문맥의 property.</summary>
    public static string? CurrentId => Current.Value?.Id;

    /// <summary>어느 property의 것도 아닌 때(픽스처, 정적 초기화) 본 것.</summary>
    public static PropertySight Unowned { get; } = new("");

    public static void ForgetUnowned() => Unowned.Forget();

    /// <summary>지금 문맥의 것을 적을 곳.</summary>
    static PropertySight Owner => Current.Value ?? Unowned;

    /// <summary>앞 실행이 디스크에 남긴 것을 보았다.</summary>
    public static void Left(string path) => Owner.Traces.Left(path);

    /// <summary>바깥 상태에 닿으려다 막혔다.</summary>
    public static void Blocked(string what, string? place) => Owner.Traces.Block(what, place);

    /// <summary>
    /// 원본에는 있지만 이 실행에는 없는 것을 읽으려 했다. 준비가 그랬으면 CLI에도 알린다: 준비가 실패해 property가 시작하지 못하면 여기서는 적을 데가 없다.
    /// </summary>
    public static void Withhold(string path)
    {
        var owner = Owner;
        if (owner.Traces.Withheld is not null) return;
        owner.Traces.Withhold(path);
        if (owner != Unowned) return;
        var (what, place) = OutsideGuard.Withheld(path);
        OutsideGuard.Record(new(null, what, place, IsStopped: false));
    }

    /// <summary>테스트 프로젝트가 허락한 곳(#236, "속성=값")에 닿았다. 어느 property의 것도 아니면 모든 property에 적는다.</summary>
    public static void Reached(string place) => Owner.Places[place] = 0;

    /// <summary>지금 문맥의 property가 문(<see cref="Turn"/>)에서 기다린 시간을 더한다. 사례에 걸린 시간에서 뺀다.</summary>
    public static void Waited(long ticks) => Owner.Wait(ticks);
}

/// <summary>property 하나가 이 프로세스에서 도는 동안 본 것과 한 것.</summary>
internal sealed class PropertySight(string id)
{
    long waited;

    public string Id => id;

    /// <summary>지금 도는 코드에서 본 것.</summary>
    public Traces Traces { get; private set; } = new();

    /// <summary>닿은, 허락한 곳.</summary>
    public ConcurrentDictionary<string, byte> Places { get; } = [with(StringComparer.Ordinal)];

    public long WaitedTicks => Interlocked.Read(ref waited);

    public void Forget() => Traces = new();

    public void Wait(long ticks) => Interlocked.Add(ref waited, ticks);
}
