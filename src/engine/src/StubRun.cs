using System.Collections.Concurrent;
using System.Text.Json;

namespace Proofmark;

/// <summary>
/// 엔진 stub 위에서 도는 실행(#226)에서 엔진이 다르게 하는 일. 변수의 뜻은 <see cref="ResultFormat"/>에 있다. <see cref="ResultFormat.StubVariable"/>이 없는
/// 실행에는 아무 일도 하지 않는다. 첫 반례에서 멈추는 것은 <see cref="PropertyRun"/>이 한다.
/// </summary>
internal static class StubRun
{
    static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, SeedsInOrder>> Lists = [with(StringComparer.Ordinal)];
    static readonly ConcurrentDictionary<string, PropertySight> Sights = [with(StringComparer.Ordinal)];
    static readonly AsyncLocal<PropertySight?> Current = new();

    /// <summary>다시 돌리는 실행의 번호. 처음 실행이면 0이다.</summary>
    public static int Round => int.TryParse(RunVariables.Get(ResultFormat.StubRoundVariable), out var round) ? round : 0;

    /// <summary>이 실행 문맥에서 일어나는 일을 그 property의 것으로 적기 시작한다. 돌려준 것을 <see cref="Leave"/>에 넘긴다.</summary>
    public static PropertySight? Enter(string propertyId)
    {
        Later.Say("enter " + propertyId);
        var before = Current.Value;
        var sight = Sights.GetOrAdd(propertyId, static id => new(id));
        Current.Value = sight;
        lock (Sights) running = [.. running, sight];
        sight.Marks.Push(Alive.Begin(propertyId));
        if (Turn.Exists && Interlocked.Exchange(ref listens, 1) == 0) Listen();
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
        lock (Sights)
            if (Array.IndexOf(running, sight) is >= 0 and var at) running = [.. running[..at], .. running[(at + 1)..]];
        if (sight?.Marks.TryPop(out var slot) == true) Alive.End(slot);
    }

    static int listens;

    /// <summary>던져진 예외마다, 그때의 property. 처리하지 않은 예외가 어느 것의 스레드에서 났는지 안다.</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Exception, PropertySight> Thrown = [];

    /// <summary>
    /// 틀린 코드의 답을 받은 백그라운드 스레드가 예외로 끝나면 .NET은 프로세스를 끝낸다. 그러면 이웃까지 결과를 잃으므로, 그 property의 사례만 그 예외로 끝낸다. 어느 것의 스레드인지 모르면 지금 도는 것
    /// 모두의 것으로 본다: 증명을 잃을 뿐이다.
    /// </summary>
    static void Listen()
    {
        try
        {
            System.Runtime.ExceptionServices.ExceptionHandling.SetUnhandledExceptionHandler(static error =>
            {
                Later.Say($"background {error.GetType().Name}");
                foreach (var sight in Thrown.TryGetValue(error, out var owner) ? [owner] : Running) sight.Fail(error);
                return true;
            });
        }
        catch (InvalidOperationException)
        {
            // 앱이 먼저 정했다.
        }
    }

    static volatile PropertySight?[] running = [];

    /// <summary>지금 도는 property들.</summary>
    public static PropertySight[] Running => running!;

    /// <summary>지금 문맥의 property가 본 것을 담는 곳.</summary>
    public static PropertySight? Sight => Current.Value;

    /// <summary>지금 문맥의 property가 앞 실행의 흔적을 보았다. 어느 property의 것도 아니면 적지 않는다. 그 프로세스의 실패에는 그래도 모두 적힌다(<see cref="DiskTrace.Leftover"/>).</summary>
    public static void Looked(string? leftover = null, string? blocked = null, string? place = null)
    {
        var sight = Current.Value ?? Unowned;
        sight.Leftover ??= leftover;
        if (sight.Blocked is null) (sight.Blocked, sight.Place) = (blocked, place);
        sight.Looked = true;
    }

    /// <summary>테스트 프로젝트가 허락한 곳(#236, "속성=값")에 닿았다. 어느 property의 것도 아니면(픽스처, 정적 초기화) 모든 property에 적는다.</summary>
    public static void Reached(string place) => (Current.Value ?? Unowned).Places[place] = 0;

    /// <summary>그 property가 닿은, 허락한 곳. 서수 순.</summary>
    public static IReadOnlyList<string> PlacesOf(string propertyId) =>
        [.. Unowned.Places.Keys.Concat(Sights.TryGetValue(propertyId, out var sight) ? sight.Places.Keys : []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>지금 문맥의 property가 문(<see cref="Turn"/>)에서 기다린 시간을 더한다. 사례에 걸린 시간에서 뺀다.</summary>
    public static void Waited(long ticks) => (Current.Value ?? Unowned).Wait(ticks);

    public static long WaitedBy(string propertyId) => Sights.TryGetValue(propertyId, out var sight) ? sight.WaitedTicks : 0;

    /// <summary>지금 문맥의 property. 어느 property의 것도 아니면(픽스처, 정적 초기화) null이다.</summary>
    public static string? CurrentId => Current.Value?.Id;

    public static PropertySight? SightOf(string propertyId) => Sights.GetValueOrDefault(propertyId);

    /// <summary>어느 property의 것도 아닌 때(픽스처, 정적 초기화) 본 것.</summary>
    public static PropertySight Unowned { get; } = new("");

    /// <summary>
    /// 런타임이 코드를 불러오거나 컴파일하지 못해 던진 예외다. stub의 IL이 잘못됐으면 이것이 나오고, 테스트가 잡으면 단언의 실패로만 보인다. 어느 property의 것도
    /// 아니면(픽스처, 정적 초기화) 모든 property에 적는다.
    /// </summary>
    public static void Observe(Exception exception)
    {
        if (listens != 0 && Current.Value is { } thrower) Thrown.AddOrUpdate(exception, thrower);
        // 스택 추적의 줄 번호를 읽는 .NET의 코드가 던진 것은 PDB에 없는 감싼 메서드 때문이고 stub과 상관없다.
        if (exception is BadImageFormatException && exception.StackTrace?.Contains("System.Reflection.", StringComparison.Ordinal) == true) return;
        if (exception is InvalidProgramException or TypeLoadException or BadImageFormatException or MissingMemberException or System.Security.VerificationException)
            (Current.Value ?? Unowned).Faults[exception.GetType().FullName!] = 0;
    }

    /// <summary>그 property가 도는 동안과 어느 property에도 속하지 않는 곳에서 본 그런 예외의 형식 이름, 서수 순.</summary>
    public static IReadOnlyList<string> FaultsOf(string propertyId) =>
        [.. Unowned.Faults.Keys.Concat(Sights.TryGetValue(propertyId, out var sight) ? sight.Faults.Keys : []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>시제품: 이 호스트가 돌릴 목록에 있는가.</summary>
    public static bool IsListed(string propertyId) => RunVariables.Get(ResultFormat.StubOnlyVariable) is { Length: > 0 } file && Lists.GetOrAdd(file, Read) is var only && (only.ContainsKey(propertyId) || only.ContainsKey("*")) && !Without.Value.Contains(propertyId);

    /// <summary>
    /// 이 property를 stub에 돌릴 필요가 없는가. 그러면 본문을 부르지 않고 결과도 적지 않는다. 결과가 없는 stub은 거부한 것으로 세지 않으므로, 잘못 건너뛰어도
    /// 증명됨이 늘지 않는다. 목록을 읽지 못하면 던진다.
    /// </summary>
    public static bool Skips(string propertyId)
    {
        if (ResultFiles.Stub() is null) return false;
        if (RunVariables.Get(ResultFormat.StubOnlyVariable) is { Length: > 0 } file && Lists.GetOrAdd(file, Read) is var only && !only.ContainsKey(propertyId) && !only.ContainsKey("*")) return true;
        if (Without.Value.Contains(propertyId)) return true;
        HostNotice.ReachedProperty();
        return false;
    }

    /// <summary>
    /// 탐색 모드의 실행이 쓸 시드. 온전한 호스트는 같은 사례를 원래 코드로 다시 돌려 견주므로 스스로 고른다(null). 아니면 구현 실행이 고른 것을 그대로 쓴다: 사례가 다르면 stub에서의 실패가 본문 때문인지 알 수 없다. CLI가 돌리는 stub 실행이 아니면 null이다.
    /// 구현이 그 property를 탐색 모드로 돌지 않았으면 던진다. 거부가 아니라 예외로 끝난 실행이 된다.
    /// </summary>
    public static ulong? SeedOf(string propertyId)
    {
        if (Later.IsWhole || ResultFiles.Stub() is null || RunVariables.Get(ResultFormat.StubOnlyVariable) is not { Length: > 0 } file) return null;
        return Lists.GetOrAdd(file, Read).GetValueOrDefault(propertyId)?.Next()
            ?? throw new ExploredOnlyOnStubException($"{propertyId} picks a new seed here but did not on the implementation, so the two runs cannot be compared. Set Explore to the same value in both.");
    }

    /// <summary>앞서 이것이 도는 동안 호스트가 죽었다. 돌리지 않는다.</summary>
    static readonly Lazy<HashSet<string>> Without = new(static () => RunVariables.Get(ResultFormat.StubOnlyVariable) is { Length: > 0 } list && Path.ChangeExtension(list, ".without") is var file && File.Exists(file)
        ? [with(StringComparer.Ordinal), .. File.ReadLines(file)] : []);

    static Dictionary<string, SeedsInOrder> Read(string file)
    {
        Dictionary<string, SeedsInOrder> ids = [with(StringComparer.Ordinal)];
        foreach (var line in File.ReadLines(file))
        {
            using var row = JsonDocument.Parse(line);
            var items = row.RootElement.EnumerateArray().Select(static item => item.GetString()!).ToList();
            ids.Add(items[0], new([.. items.Skip(1).Select(static seed => ulong.Parse(seed, System.Globalization.CultureInfo.InvariantCulture))]));
        }

        return ids;
    }

    /// <summary>한 property의 실행들이 차례로 쓰는 시드. 구현보다 많이 돌면 처음부터 다시 쓴다.</summary>
    sealed class SeedsInOrder(IReadOnlyList<ulong> seeds)
    {
        int next = -1;

        public ulong? Next() => seeds.Count == 0 ? null : seeds[(int)((uint)Interlocked.Increment(ref next) % (uint)seeds.Count)];
    }

    /// <summary>
    /// AppContext.BaseDirectory를 CLI가 정한 폴더로 두고, 앞 실행이 디스크에 남긴 것을 지켜보기 시작한다. 생성된 모듈 초기화가 부른다.
    /// </summary>
    public static void Prepare()
    {
        if (ResultFiles.Session() is not null) Refutations.Watch();
        if (ResultFiles.Stub() is null) return;
        DiskTrace.Watch();
        OutsideGuard.WatchConnections();
        if (RunVariables.Get(ResultFormat.StubBaseVariable) is not { Length: > 0 } folder) return;
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", folder);
    }
}

/// <summary>stub에서만 탐색 모드인 property. 이름은 <see cref="ResultFormat.ExploredOnlyThere"/>와 같다.</summary>
internal sealed class ExploredOnlyOnStubException(string message) : InvalidOperationException(message);

/// <summary>property 하나가 이 프로세스에서 도는 동안(여러 번이면 모두) 본 것.</summary>
internal sealed class PropertySight(string id)
{
    volatile bool looked;

    /// <summary>처음 본 흔적의 경로와, 처음 막힌 일.</summary>
    public string? Leftover { get; set; }

    /// <inheritdoc cref="Leftover"/>
    public string? Blocked { get; set; }

    /// <summary><see cref="Blocked"/>을 허락하려면 테스트 프로젝트에 적을 속성("이름=값"). 허락할 수 없는 일이면 null.</summary>
    public string? Place { get; set; }

    public string Id => id;

    /// <summary><see cref="Alive"/>의 자리들.</summary>
    public ConcurrentStack<int> Marks { get; } = [];

    /// <summary>이번 사례가 띄운 스레드에서 처리하지 않은 예외.</summary>
    public Exception? Background { get; private set; }

    /// <summary>도는 사례를 이 예외로 끝낸다.</summary>
    public void Fail(Exception error)
    {
        Background ??= error;
        Endless.Cut(id);
    }

    byte[]?[] covers = [];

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

    /// <summary>한 사례에서 이만큼 부르고도 <see cref="Long"/> 넘게 돌면 끝나지 않는 반복이다. 둘 다 가설이다. 틀려도 증명을 잃을 뿐이다.</summary>
    const long Many = 1 << 22;

    /// <inheritdoc cref="Many"/>
    static readonly TimeSpan Long = TimeSpan.FromMilliseconds(200);

    long calls, began;

    /// <summary>끝나지 않는 반복이 부르던 메서드들. 틀린 코드가 바뀌어도 남는다.</summary>
    public HashSet<(string Assembly, int Row)> Hot { get; } = [];

    /// <summary>이번 사례를 끊었는가. 본문이 예외를 잡고 이어 가도 그 뒤의 호출은 모두 던지고, 끝난 모습은 세지 않는다.</summary>
    public bool IsCut { get; private set; }

    /// <summary>사례 하나를 시작한다.</summary>
    public void Begin() => (calls, began, IsCut, Background) = (0, System.Diagnostics.Stopwatch.GetTimestamp(), false, null);

    /// <summary>제품의 메서드 하나를 불렀다. 여러 스레드가 부르면 덜 셀 수 있다: 늦게 알아챌 뿐이다.</summary>
    public void Call(string assembly, int row)
    {
        if (IsCut) throw new EndlessCaseException(full: false);
        if (++calls < Many) return;
        // 이 뒤로는 반복의 몸통만 돈다. 거기서 불리는 것을 모은다.
        lock (Hot) Hot.Add((assembly, row));
        if ((calls & 0xFFF) != 0 || System.Diagnostics.Stopwatch.GetElapsedTime(began) < Long) return;
        IsCut = true;
        throw new EndlessCaseException(full: false);
    }

    /// <summary>이번 틀린 코드에서 빈 메서드를 지나갔는가. 그러고도 통과하면 약한 것이다.</summary>
    public bool Blanked { get; set; }

    long waited;

    public long WaitedTicks => Interlocked.Read(ref waited);

    public void Wait(long ticks) => Interlocked.Add(ref waited, ticks);

    /// <summary>앞 실행이 디스크에 남긴 것을 보았거나 바깥 상태에 닿으려다 막혔다. 그 프로세스의 다른 property도 가리지 못하게 한 쪽이다.</summary>
    public bool Looked
    {
        get => looked;
        set => looked = value;
    }

    /// <summary>닿은, 허락한 곳.</summary>
    public ConcurrentDictionary<string, byte> Places { get; } = [with(StringComparer.Ordinal)];

    /// <summary>코드를 불러오거나 컴파일하지 못한 예외의 형식 이름.</summary>
    public ConcurrentDictionary<string, byte> Faults { get; } = [with(StringComparer.Ordinal)];
}
