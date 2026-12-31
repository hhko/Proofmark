using System.Collections.Concurrent;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Proofmark;

/// <summary>
/// 소스 생성기가 만든 코드가 property ID를 등록하는 곳. 사용자가 부르지 않는다. 생성된 모듈 초기화가 그 어셈블리의 모든 ID를
/// 등록하므로, 일부 property만 돌린 실행에서도 전체 목록이 있다(stale 판정, `ADR 0022`).
/// 목록은 어셈블리마다 따로 두고, 엔진은 어셈블리를 불러올 때 결과 폴더에 그 ID 목록 파일을 쓴다(<see cref="Loaded"/>).
/// 실행할 때 ID를 찾는 데에는 쓰지 않는다. ID는 인터셉터가 호출마다 넘긴다. 어셈블리 여럿이 동시에 등록할 수 있다.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class PropertyRegistry
{
    internal static readonly Lock Gate = new();
    static readonly SortedSet<string> AllIds = [with(StringComparer.Ordinal)];

    /// <summary>어셈블리를 붙잡지 않는다. 수집 가능한 문맥에 불러온 테스트 어셈블리도 내릴 수 있다.</summary>
    static readonly ConditionalWeakTable<Assembly, PropertyOwner> Owners = [];

    /// <summary>문맥마다 등록한 어셈블리, 이름으로 찾는다. 같은 문맥의 테스트 어셈블리와 라이브러리를 잇는다. 문맥을 붙잡지 않는다.</summary>
    static readonly ConditionalWeakTable<AssemblyLoadContext, Dictionary<string, PropertyOwner>> Contexts = [];

    /// <summary>생성된 코드만 부른다. 어셈블리 하나의 property ID 하나를 목록에 더한다. 같은 ID를 다시 더해도 하나로 남는다.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Register(Assembly owner, string propertyId)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrEmpty(propertyId);
        lock (Gate)
        {
            AllIds.Add(propertyId);
            OwnerOf(owner).Add(propertyId);
        }
    }

    /// <summary>
    /// 생성된 코드만 부른다. property ID 하나와 그 코드 해시를 등록한다. 엔진은 그 property의 결과 파일에 코드 해시를 적고, CLI는 이것으로
    /// red 기록이 지금의 본문의 것인지 본다(`ADR 0023`). 해시는 생성기가 컴파일할 때 정한다.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Register(Assembly owner, string propertyId, string codeHash)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrEmpty(propertyId);
        ArgumentException.ThrowIfNullOrEmpty(codeHash);
        lock (Gate)
        {
            AllIds.Add(propertyId);
            OwnerOf(owner).Add(propertyId, codeHash);
        }
    }

    /// <summary>
    /// 생성된 코드만 부른다. property ID 하나와 그 코드 해시, [Requirement]가 표시한 요구사항 ID를 등록한다(#89). 엔진은 그 property의 결과 파일에
    /// covers로 적는다. 요구사항 ID는 생성기가 컴파일할 때 읽으므로 실행할 때 특성을 리플렉션으로 읽지 않는다. 코드 해시를 정하지 못했으면 null이다.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Register(Assembly owner, string propertyId, string? codeHash, string[] covers)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrEmpty(propertyId);
        ArgumentNullException.ThrowIfNull(covers);
        if (codeHash is not null) ArgumentException.ThrowIfNullOrEmpty(codeHash);
        lock (Gate)
        {
            AllIds.Add(propertyId);
            var registered = OwnerOf(owner);
            if (codeHash is null) registered.Add(propertyId);
            else registered.Add(propertyId, codeHash);
            registered.Cover(propertyId, covers);
        }
    }

    /// <summary>
    /// 생성된 코드만 부른다. property의 본문이 닿는, 다른 소스 생성기가 쓴 코드의 이름을 더한다(#205). 그 코드는 코드 해시에 들지 않으므로, 생성기를 올려 그것이 바뀌면 사용자
    /// 소스가 그대로여도 본문의 뜻이 달라질 수 있다. 엔진은 이름을 ID 목록에 적고 리포트가 보인다. 판정을 바꾸지 않으므로 생성된 코드 밖에서 불러도 위조가 되지 않는다.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void UsesGenerated(Assembly owner, string propertyId, params string[] members)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrEmpty(propertyId);
        ArgumentNullException.ThrowIfNull(members);
        lock (Gate) OwnerOf(owner).UseGenerated(propertyId, members);
    }

    /// <summary>
    /// 생성된 코드만 부른다. 이 어셈블리를 분석기를 끈 빌드(<paramref name="buildProperty"/>가 false)로 컴파일했다고 표시한다(Q442). 그 빌드에서는
    /// 분석기(PMG011)가 돌지 않아 숨긴 진입점을 직접 부른 코드를 막지 못하므로, 엔진은 ID 목록에 표시를 적고 세션 리포트는 그 결과를 증거로 세지 않는다.
    /// 표시는 증거를 줄이기만 하므로 생성된 코드 밖에서 불러도 위조가 되지 않는다.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void MarkAnalyzersOff(Assembly owner, string buildProperty)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrEmpty(buildProperty);
        lock (Gate) OwnerOf(owner).AnalyzersOff.Add(buildProperty);
    }

    /// <summary>
    /// 생성된 코드만 부른다. 단언이 예외 말고 다른 곳에도 실패를 적는 테스트 프레임워크(NUnit)를 쓰는 어셈블리가, 사례마다 그 기록을 떼어 놓는
    /// 대리자를 등록한다(#130). 엔진은 사례 앞에서 <paramref name="isolate"/>를 부르고, 돌려받은 대리자를 사례 뒤에 부른다. 뒤의 것은 적혔지만
    /// 던져지지 않은 실패를 돌려주고, 없으면 null이다. 프레임워크를 아는 코드는 사용자 어셈블리에만 있고 엔진은 대리자만 안다(Q456).
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void IsolateCases(Assembly owner, Func<Func<Exception?>> isolate)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(isolate);
        lock (Gate) OwnerOf(owner).Isolate = isolate;
    }

    /// <summary>
    /// 생성된 모듈 초기화의 마지막 호출이다. 어셈블리를 불러왔으므로 그 ID 목록을 결과 폴더에 쓴다. 그래서 property가 하나도 돌지 않아도 리포트에 있다(Q490).
    /// <paramref name="variant"/>는 이 빌드의 표지이고, <paramref name="libraries"/>는 컴파일할 때 참조한, property가 있는 라이브러리의 목록이다
    /// (<see cref="ReferencedLibrary"/>). 라이브러리는 불러오거나 돌리지 않는다(Q505). 사용자의 준비가 끝나기 전에 라이브러리의 초기화를 앞당기면 그 실패를
    /// 런타임이 기억해 테스트가 돌지 못한다. 라이브러리를 나중에 처음 쓰면 그때 이 메서드가 불리고, 참조한 쪽의 목록에 그 실행을 적는다.
    /// 컴파일러가 보지 못했지만 빌드가 배포한 라이브러리는 세션이 있는 목록을 처음 쓸 때 더한다(Q516, <see cref="DeployedLibraries"/>).
    /// PROOFMARK_RESULTS로 정한 폴더에 쓰지 못할 때만 던진다. 세션이 봉인됐으면(Q507) 아무것도 쓰지 않고 넘긴다. 불러오기만 한 프로세스는 증거를 더하지
    /// 않으므로 막을 까닭이 없고, 여기서 던지면 모듈 초기화가 실패해 그 어셈블리를 쓰는 모든 코드가 깨진다. 그 값으로 property를 돌리면 그때 실패한다.
    /// 여러 번 불러도 판정할 것을 더하기만 하므로 생성된 코드 밖에서 불러도 위조가 되지 않는다.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Loaded(Assembly owner, string variant, params string[] libraries)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(variant);
        ArgumentNullException.ThrowIfNull(libraries);
        PropertyOwner registered;
        List<PropertyOwner> users;
        lock (Gate)
        {
            registered = OwnerOf(owner);
            // 표지가 둘이면 어느 빌드인지 모르는 것이다. 빈 표지는 아무것과도 맞지 않는다.
            registered.Variant = registered.Variant is null || registered.Variant == variant ? variant : string.Empty;
            foreach (var library in libraries.Select(ReferencedLibrary.Parse)) registered.Libraries.TryAdd((library.Assembly, library.Variant), library);
            users = [.. registered.Neighbours.Values.Where(o => o != registered && o.Libraries.Keys.Any(l => l.Assembly == registered.Name))];
        }

        var (folder, configured) = ResultFiles.Folder();
        try
        {
            ResultFiles.WriteOrSkip(folder, configured, () =>
            {
                registered.WriteList(folder);
                foreach (var user in users) user.WriteOwnList(folder);
            });
        }
        catch (SealedSessionException)
        {
        }
    }

    /// <summary>어셈블리 하나가 참조하는, property가 있는 라이브러리, 이름과 표지의 서수 순. 같은 문맥에 이미 불러온 것이면 그 실행도 있다.</summary>
    internal static IReadOnlyList<(ReferencedLibrary Library, PropertyOwner? Loaded)> LibrariesOf(PropertyOwner owner)
    {
        lock (Gate)
            return [.. owner.Libraries.Values.OrderBy(l => l.Assembly, StringComparer.Ordinal).ThenBy(l => l.Variant, StringComparer.Ordinal)
                .Select(l => (l, owner.Neighbours.GetValueOrDefault(l.Assembly)))];
    }

    /// <summary>어셈블리를 등록한 것, 없으면 새로 등록한다. <see cref="Gate"/> 아래에서 부른다.</summary>
    static PropertyOwner OwnerOf(Assembly assembly) => Owners.GetValue(assembly, static created =>
    {
        var context = AssemblyLoadContext.GetLoadContext(created) ?? AssemblyLoadContext.Default;
        var owner = new PropertyOwner(created, Contexts.GetValue(context, static _ => [with(StringComparer.Ordinal)]));
        owner.Neighbours[owner.Name] = owner;
        return owner;
    });

    /// <summary>어셈블리 하나의 빌드 표지. 받지 않았거나 정할 수 없으면 null.</summary>
    internal static string? VariantOf(PropertyOwner owner)
    {
        lock (Gate) return string.IsNullOrEmpty(owner.Variant) ? null : owner.Variant;
    }

    /// <summary>어셈블리 하나의 배포 집합을 확인하지 못한 까닭(Q516, <see cref="DeployedLibraries"/>). 확인했거나 아직 보지 않았으면 null.</summary>
    internal static string? DeploymentUnknownOf(PropertyOwner owner)
    {
        lock (Gate) return owner.DeploymentUnknown;
    }

    /// <summary>어셈블리 하나를 분석기 없이 빌드하게 한 속성 이름, 서수 순. 표시가 없으면 빈 목록.</summary>
    internal static IReadOnlyList<string> AnalyzersOffOf(PropertyOwner owner)
    {
        lock (Gate) return [.. owner.AnalyzersOff];
    }

    /// <summary>등록된 모든 property ID, 서수 순.</summary>
    internal static IReadOnlyCollection<string> Ids
    {
        get
        {
            lock (Gate) return [.. AllIds];
        }
    }

    /// <summary>ID를 등록한 어셈블리. 등록한 적이 없으면 null.</summary>
    internal static PropertyOwner? Owner(Assembly assembly)
    {
        lock (Gate) return Owners.TryGetValue(assembly, out var owner) ? owner : null;
    }

    /// <summary>어셈블리 하나의 ID, 서수 순.</summary>
    internal static IReadOnlyList<string> IdsOf(PropertyOwner owner)
    {
        lock (Gate) return owner.Snapshot();
    }

    /// <summary>어셈블리 하나에서 [Requirement]가 있는 property의 요구사항 ID, property ID의 서수 순.</summary>
    internal static IReadOnlyList<(string Id, IReadOnlyList<string> Covers)> CoversOf(PropertyOwner owner)
    {
        lock (Gate) return owner.CoversSnapshot();
    }

    /// <summary>어셈블리 하나에서 본문이 생성된 코드에 닿는 property와 그 코드의 이름, property ID의 서수 순.</summary>
    internal static IReadOnlyList<(string Id, IReadOnlyList<string> Members)> GeneratedOf(PropertyOwner owner)
    {
        lock (Gate) return owner.GeneratedSnapshot();
    }
}

/// <summary>
/// property ID를 등록한 테스트 어셈블리나 라이브러리: 이름, 빌드(MVID), 실행, ID 목록. 목록은 <see cref="PropertyRegistry"/>의 잠금 아래에서만 바꾼다.
/// 불러온 어셈블리 하나에 하나씩 생긴다(등록이 어셈블리마다 처음 한 번 만든다).
/// </summary>
internal sealed class PropertyOwner(Assembly assembly, Dictionary<string, PropertyOwner> neighbours)
{
    readonly SortedSet<string> ids = [with(StringComparer.Ordinal)];

    public string Name { get; } = assembly.GetName().Name ?? string.Empty;

    /// <summary>이 어셈블리를 불러온 문맥. 테스트 장치가 알린 배포 집합을 찾는다(<see cref="DeployedLibraries.Declare"/>).</summary>
    readonly AssemblyLoadContext? context = AssemblyLoadContext.GetLoadContext(assembly);

    /// <summary>빌드마다 바뀌는 모듈 ID. 결과 파일이 어느 빌드의 것인지 이것으로 가른다.</summary>
    public Guid Build { get; } = assembly.ManifestModule.ModuleVersionId;

    /// <summary>
    /// 이 실행의 ID: 테스트 어셈블리를 한 번 불러온 것이 실행 하나다(Q387). 같은 바이트를 다른 프로세스나 다른 문맥에 다시 불러오면 새 실행이다.
    /// 같은 빌드의 두 실행을 가를 결정적인 값이 없으므로 무작위다. 결과 파일에만 쓰고 리포트에는 싣지 않는다.
    /// </summary>
    public Guid Run { get; } = Guid.NewGuid();

    /// <summary>생성기가 등록한 property 코드 해시, ID마다. <see cref="PropertyRegistry"/>의 잠금 아래에서만 바꾼다.</summary>
    readonly Dictionary<string, string> codeHashes = [with(StringComparer.Ordinal)];

    /// <summary>생성기가 표시한, 분석기를 끈 빌드 속성 이름(Q442). <see cref="PropertyRegistry"/>의 잠금 아래에서만 읽고 바꾼다.</summary>
    public SortedSet<string> AnalyzersOff { get; } = [with(StringComparer.Ordinal)];

    /// <summary>생성기가 등록한, 사례마다 테스트 프레임워크의 기록을 떼어 놓는 대리자(<see cref="PropertyRegistry.IsolateCases"/>). 등록하지 않았으면 null.</summary>
    public Func<Func<Exception?>>? Isolate { get; set; }

    public void Add(string propertyId) => ids.Add(propertyId);

    public void Add(string propertyId, string codeHash)
    {
        ids.Add(propertyId);
        codeHashes[propertyId] = codeHash;
    }

    /// <summary>생성기가 등록한 요구사항 ID, property ID마다 서수 순이고 겹치지 않는다. <see cref="PropertyRegistry"/>의 잠금 아래에서만 바꾼다.</summary>
    readonly Dictionary<string, SortedSet<string>> covers = [with(StringComparer.Ordinal)];

    /// <summary>property 하나의 요구사항 ID를 더한다. null은 실을 문자열이 없으므로 건너뛴다.</summary>
    public void Cover(string propertyId, IEnumerable<string?> requirements)
    {
        foreach (var requirement in requirements)
        {
            if (requirement is null) continue;
            if (!covers.TryGetValue(propertyId, out var set)) covers[propertyId] = set = [with(StringComparer.Ordinal)];
            set.Add(requirement);
        }
    }

    /// <summary>property 하나의 요구사항 ID, 서수 순. 표시가 없으면 null.</summary>
    public IReadOnlyList<string>? CoversOf(string propertyId)
    {
        lock (PropertyRegistry.Gate) return covers.TryGetValue(propertyId, out var set) && set.Count > 0 ? [.. set] : null;
    }

    /// <summary>[Requirement]가 있는 property마다 요구사항 ID, property ID의 서수 순. <see cref="PropertyRegistry"/>의 잠금 아래에서 부른다.</summary>
    public IReadOnlyList<(string Id, IReadOnlyList<string> Covers)> CoversSnapshot() =>
        [.. covers.Where(c => c.Value.Count > 0).OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => (c.Key, (IReadOnlyList<string>)[.. c.Value]))];

    /// <summary>생성기가 등록한, property마다 본문이 닿는 생성된 코드의 이름(<see cref="PropertyRegistry.UsesGenerated"/>). <see cref="PropertyRegistry"/>의 잠금 아래에서만 읽고 바꾼다.</summary>
    readonly SortedDictionary<string, SortedSet<string>> generated = [with(StringComparer.Ordinal)];

    public void UseGenerated(string propertyId, IEnumerable<string> members)
    {
        if (!generated.TryGetValue(propertyId, out var set)) generated[propertyId] = set = [with(StringComparer.Ordinal)];
        set.UnionWith(members);
    }

    /// <summary>본문이 생성된 코드에 닿는 property마다 그 이름, property ID의 서수 순. <see cref="PropertyRegistry"/>의 잠금 아래에서 부른다.</summary>
    public IReadOnlyList<(string Id, IReadOnlyList<string> Members)> GeneratedSnapshot() =>
        [.. generated.Where(g => g.Value.Count > 0 && ids.Contains(g.Key)).Select(g => (g.Key, (IReadOnlyList<string>)[.. g.Value]))];

    /// <summary>property 하나의 코드 해시. 등록되지 않았으면 null.</summary>
    public string? CodeHashOf(string propertyId)
    {
        lock (PropertyRegistry.Gate) return codeHashes.GetValueOrDefault(propertyId);
    }

    public IReadOnlyList<string> Snapshot() => [.. ids];

    /// <summary>생성기가 정한 이 빌드의 표지(<see cref="PropertyRegistry.Loaded"/>). 아직 받지 않았으면 null. <see cref="PropertyRegistry"/>의 잠금 아래에서만 읽고 바꾼다.</summary>
    public string? Variant { get; set; }

    /// <summary>참조한 라이브러리(<see cref="PropertyRegistry.Loaded"/>). <see cref="PropertyRegistry"/>의 잠금 아래에서만 읽고 바꾼다.</summary>
    public Dictionary<(string Assembly, string Variant), ReferencedLibrary> Libraries { get; } = [];

    /// <summary>
    /// 빌드가 배포한 라이브러리를 <see cref="Libraries"/>에 더했는지(Q516). 세션이 있는 목록을 처음 쓸 때 한 번 더한다. <see cref="PropertyRegistry"/>의
    /// 잠금 아래에서만 바꾼다.
    /// </summary>
    bool deployedAdded;

    /// <summary>이 어셈블리의 배포 집합을 확인하지 못한 까닭(<see cref="DeployedLibraries"/>), 확인했으면 null. <see cref="PropertyRegistry"/>의 잠금 아래에서만 읽고 바꾼다.</summary>
    public string? DeploymentUnknown { get; private set; }

    /// <summary>
    /// 빌드가 배포한 라이브러리를 더한다. 컴파일 참조로 찾은 것은 그대로 두고, 같은 이름과 표지의 것은 하나로 남는다. 앱이 배포한 파일에는 더하지 않는다
    /// (앱의 목록이 싣는다). 배포 집합을 확인하지 못하면 그 까닭을 둔다.
    /// 파일을 읽는 동안에는 잠그지 않는다. 읽기는 프로세스에서 한 번이다.
    /// </summary>
    void AddDeployed()
    {
        lock (PropertyRegistry.Gate)
            if (deployedAdded) return;
        var deployed = DeployedLibraries.Of(Name, context);
        lock (PropertyRegistry.Gate)
        {
            if (deployedAdded) return;
            deployedAdded = true;
            if (deployed is not { } found) return;
            DeploymentUnknown = found.Problem;
            foreach (var library in found.Libraries) Libraries.TryAdd((library.Assembly, library.Variant), library);
        }
    }

    /// <summary>같은 문맥에 등록한 어셈블리, 자신도 있다. <see cref="PropertyRegistry"/>의 잠금 아래에서만 읽고 바꾼다.</summary>
    public Dictionary<string, PropertyOwner> Neighbours { get; } = neighbours;

    readonly ConcurrentDictionary<string, (Lock Gate, OwnFile File)> lists = [];
    readonly ConcurrentDictionary<(string Folder, string Id), PropertyRecord> records = [];

    /// <summary>이 실행의 ID 목록을 결과 폴더에 쓴다. 참조한 라이브러리 가운데 이미 불러온 것의 목록을 먼저 쓴다. 건너서 참조한 것도 제 목록에 있으므로 따라 들어가지 않는다.</summary>
    public void WriteList(string folder)
    {
        foreach (var (_, loaded) in PropertyRegistry.LibrariesOf(this)) loaded?.WriteOwnList(folder);
        WriteOwnList(folder);
    }

    /// <summary>이 실행의 ID 목록만 결과 폴더에 쓴다.</summary>
    public void WriteOwnList(string folder)
    {
        var (gate, file) = lists.GetOrAdd(folder, f => (new Lock(), new OwnFile(f, Name, ResultFiles.ListSuffix)));
        lock (gate)
        {
            var session = ResultFiles.Session();
            // 세션 없는 목록은 아무도 판정하지 않으므로 배포 집합을 읽는 비용을 들이지 않는다.
            if (session is not null) AddDeployed();
            file.Write(ResultFiles.ListBytes(this, session), session);
        }
    }

    /// <summary>
    /// property 하나의 실행이 시작했다고 결과 폴더에 적고, 결과를 적을 대리자를 돌려준다(<see cref="PropertyRecord"/>). 기본 폴더에 목록을 쓰지 못했으면
    /// null이고 아무것도 적지 않는다. 목록 없는 결과는 어느 실행의 것인지 알 수 없다. 세션이 봉인됐으면 아무것도 적지 않고
    /// <see cref="SealedSessionException"/>을 던진다(Q507).
    /// </summary>
    public Action<PropertyResult>? Begin(string propertyId)
    {
        var (folder, configured) = ResultFiles.Folder();
        if (!ResultFiles.WriteOrSkip(folder, configured, () => WriteList(folder))) return null;
        return records.GetOrAdd((folder, propertyId), key => new PropertyRecord(this, key.Folder, key.Id)).Begin(configured);
    }
}
