using System.Collections.Concurrent;
using System.Text.Json;

namespace Proofmark;

/// <summary>
/// 엔진 stub 위에서 도는 실행(#226)에서 엔진이 다르게 하는 일. 변수의 뜻은 <see cref="ResultFormat"/>에 있다. <see cref="ResultFormat.StubVariable"/>이 없는
/// 실행에는 아무 일도 하지 않는다. 첫 반례에서 멈추는 것은 <see cref="PropertyRun"/>이 한다.
/// </summary>
internal static class StubRun
{
    static readonly ConcurrentDictionary<string, IReadOnlySet<string>> Lists = [with(StringComparer.Ordinal)];
    static readonly ConcurrentDictionary<string, PropertySight> Sights = [with(StringComparer.Ordinal)];
    static readonly AsyncLocal<PropertySight?> Current = new();
    static readonly PropertySight Outside = new("");

    /// <summary>다시 돌리는 실행의 번호. 처음 실행이면 0이다.</summary>
    public static int Round => int.TryParse(Environment.GetEnvironmentVariable(ResultFormat.StubRoundVariable), out var round) ? round : 0;

    /// <summary>이 실행 문맥에서 일어나는 일을 그 property의 것으로 적기 시작한다. 돌려준 것을 <see cref="Leave"/>에 넘긴다.</summary>
    public static PropertySight? Enter(string propertyId)
    {
        var before = Current.Value;
        Current.Value = Sights.GetOrAdd(propertyId, static id => new(id));
        return before;
    }

    public static void Leave(PropertySight? before) => Current.Value = before;

    /// <summary>지금 문맥의 property가 앞 실행의 흔적을 보았다. 어느 property의 것도 아니면 적지 않는다. 그 프로세스의 실패에는 그래도 모두 적힌다(<see cref="DiskTrace.Leftover"/>).</summary>
    public static void Looked(string? leftover = null, string? blocked = null, string? place = null)
    {
        if (Current.Value is not { } sight) return;
        sight.Leftover ??= leftover;
        if (sight.Blocked is null) (sight.Blocked, sight.Place) = (blocked, place);
        sight.Looked = true;
    }

    /// <summary>테스트 프로젝트가 허락한 곳(#236, "속성=값")에 닿았다. 어느 property의 것도 아니면(픽스처, 정적 초기화) 모든 property에 적는다.</summary>
    public static void Reached(string place) => (Current.Value ?? Outside).Places[place] = 0;

    /// <summary>그 property가 닿은, 허락한 곳. 서수 순.</summary>
    public static IReadOnlyList<string> PlacesOf(string propertyId) =>
        [.. Outside.Places.Keys.Concat(Sights.TryGetValue(propertyId, out var sight) ? sight.Places.Keys : []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>지금 문맥의 property. 어느 property의 것도 아니면(픽스처, 정적 초기화) null이다.</summary>
    public static string? CurrentId => Current.Value?.Id;

    public static PropertySight? SightOf(string propertyId) => Sights.GetValueOrDefault(propertyId);

    /// <summary>
    /// 런타임이 코드를 불러오거나 컴파일하지 못해 던진 예외다. stub의 IL이 잘못됐으면 이것이 나오고, 테스트가 잡으면 단언의 실패로만 보인다. 어느 property의 것도
    /// 아니면(픽스처, 정적 초기화) 모든 property에 적는다.
    /// </summary>
    public static void Observe(Exception exception)
    {
        // 스택 추적의 줄 번호를 읽는 .NET의 코드가 던진 것은 PDB에 없는 감싼 메서드 때문이고 stub과 상관없다.
        if (exception is BadImageFormatException && exception.StackTrace?.Contains("System.Reflection.", StringComparison.Ordinal) == true) return;
        if (exception is InvalidProgramException or TypeLoadException or BadImageFormatException or MissingMemberException or System.Security.VerificationException)
            (Current.Value ?? Outside).Faults[exception.GetType().FullName!] = 0;
    }

    /// <summary>그 property가 도는 동안과 어느 property에도 속하지 않는 곳에서 본 그런 예외의 형식 이름, 서수 순.</summary>
    public static IReadOnlyList<string> FaultsOf(string propertyId) =>
        [.. Outside.Faults.Keys.Concat(Sights.TryGetValue(propertyId, out var sight) ? sight.Faults.Keys : []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>
    /// 이 property를 stub에 돌릴 필요가 없는가. 그러면 본문을 부르지 않고 결과도 적지 않는다. 결과가 없는 stub은 거부한 것으로 세지 않으므로, 잘못 건너뛰어도
    /// 증명됨이 늘지 않는다. 목록을 읽지 못하면 던진다.
    /// </summary>
    public static bool Skips(string propertyId)
    {
        if (ResultFiles.Stub() is null) return false;
        if (Environment.GetEnvironmentVariable(ResultFormat.StubOnlyVariable) is { Length: > 0 } file && !Lists.GetOrAdd(file, Read).Contains(propertyId)) return true;
        HostNotice.ReachedProperty();
        return false;
    }

    static HashSet<string> Read(string file)
    {
        HashSet<string> ids = [with(StringComparer.Ordinal)];
        foreach (var line in File.ReadLines(file))
        {
            using var id = JsonDocument.Parse(line);
            ids.Add(id.RootElement.GetString()!);
        }

        return ids;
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
        if (Environment.GetEnvironmentVariable(ResultFormat.StubBaseVariable) is not { Length: > 0 } folder) return;
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", folder);
    }
}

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
