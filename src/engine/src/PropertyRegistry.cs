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

    /// <summary>생성된 코드만 부른다. 어셈블리 하나의 property ID 하나를 목록에 더한다. 같은 ID를 다시 더해도 하나로 남는다.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Register(Assembly owner, string propertyId)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrEmpty(propertyId);
        lock (Gate)
        {
            AllIds.Add(propertyId);
            Owners.GetValue(owner, static assembly => new PropertyOwner(assembly)).Add(propertyId);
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
            Owners.GetValue(owner, static assembly => new PropertyOwner(assembly)).Add(propertyId, codeHash);
        }
    }

    /// <summary>
    /// 생성된 코드만 부른다. property ID 하나와 그 코드 해시, [Covers]가 표시한 요구사항 ID를 등록한다(#89). 엔진은 그 property의 결과 파일에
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
            var registered = Owners.GetValue(owner, static assembly => new PropertyOwner(assembly));
            if (codeHash is null) registered.Add(propertyId);
            else registered.Add(propertyId, codeHash);
            registered.Cover(propertyId, covers);
        }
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
        lock (Gate) Owners.GetValue(owner, static assembly => new PropertyOwner(assembly)).AnalyzersOff.Add(buildProperty);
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
        lock (Gate) Owners.GetValue(owner, static assembly => new PropertyOwner(assembly)).Isolate = isolate;
    }

    /// <summary>
    /// 생성된 모듈 초기화의 마지막 호출이다. 어셈블리를 불러왔으므로 그 ID 목록을 결과 폴더에 쓴다. 그래서 property가 하나도 돌지 않아도 리포트에 있다(Q490).
    /// <paramref name="libraries"/>는 컴파일할 때 참조한, property가 있는 라이브러리의 이름이다. 그 안의 코드가 돌지 않으면 라이브러리의 모듈 초기화도 돌지 않으므로,
    /// 여기서 불러와 돌린다. 불러오지 못하면 목록에 그렇게 적고, 리포트는 증명됨으로 끝나지 않는다. PROOFMARK_RESULTS로 정한 폴더에 쓰지 못할 때만 던진다.
    /// 판정할 것을 더하기만 하므로 생성된 코드 밖에서 불러도 위조가 되지 않는다.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Loaded(Assembly owner, params string[] libraries)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(libraries);
        PropertyOwner registered;
        lock (Gate) registered = Owners.GetValue(owner, static assembly => new PropertyOwner(assembly));
        foreach (var name in libraries)
        {
            var library = Load(owner, name);
            lock (Gate) registered.Libraries[name] = library;
        }

        var (folder, configured) = ResultFiles.Folder();
        ResultFiles.WriteOrSkip(folder, configured, () => registered.WriteList(folder));
    }

    /// <summary>라이브러리를 참조한 쪽의 문맥에서 불러와 모듈 초기화를 돌린다. 어떤 까닭으로든 되지 않으면 null이다. 참조한 쪽을 불러오는 일은 막지 않는다.</summary>
    static PropertyOwner? Load(Assembly owner, string name)
    {
        try
        {
            var library = (AssemblyLoadContext.GetLoadContext(owner) ?? AssemblyLoadContext.Default).LoadFromAssemblyName(new AssemblyName(name));
            RuntimeHelpers.RunModuleConstructor(library.ManifestModule.ModuleHandle);
            return Owner(library);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>어셈블리 하나가 참조하는, property가 있는 라이브러리, 이름의 서수 순. 불러오지 못한 것은 null이다.</summary>
    internal static IReadOnlyList<(string Name, PropertyOwner? Library)> LibrariesOf(PropertyOwner owner)
    {
        lock (Gate) return [.. owner.Libraries.Select(l => (l.Key, l.Value))];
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

    /// <summary>어셈블리 하나에서 [Covers]가 있는 property의 요구사항 ID, property ID의 서수 순.</summary>
    internal static IReadOnlyList<(string Id, IReadOnlyList<string> Covers)> CoversOf(PropertyOwner owner)
    {
        lock (Gate) return owner.CoversSnapshot();
    }
}

/// <summary>
/// property ID를 등록한 테스트 어셈블리나 라이브러리: 이름, 빌드(MVID), 실행, ID 목록. 목록은 <see cref="PropertyRegistry"/>의 잠금 아래에서만 바꾼다.
/// 불러온 어셈블리 하나에 하나씩 생긴다(등록이 어셈블리마다 처음 한 번 만든다).
/// </summary>
internal sealed class PropertyOwner(Assembly assembly)
{
    readonly SortedSet<string> ids = [with(StringComparer.Ordinal)];

    public string Name { get; } = assembly.GetName().Name ?? string.Empty;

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

    /// <summary>[Covers]가 있는 property마다 요구사항 ID, property ID의 서수 순. <see cref="PropertyRegistry"/>의 잠금 아래에서 부른다.</summary>
    public IReadOnlyList<(string Id, IReadOnlyList<string> Covers)> CoversSnapshot() =>
        [.. covers.Where(c => c.Value.Count > 0).OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => (c.Key, (IReadOnlyList<string>)[.. c.Value]))];

    /// <summary>property 하나의 코드 해시. 등록되지 않았으면 null.</summary>
    public string? CodeHashOf(string propertyId)
    {
        lock (PropertyRegistry.Gate) return codeHashes.GetValueOrDefault(propertyId);
    }

    public IReadOnlyList<string> Snapshot() => [.. ids];

    /// <summary>참조한 라이브러리(<see cref="PropertyRegistry.Loaded"/>). <see cref="PropertyRegistry"/>의 잠금 아래에서만 읽고 바꾼다.</summary>
    public SortedDictionary<string, PropertyOwner?> Libraries { get; } = [with(StringComparer.Ordinal)];

    readonly ConcurrentDictionary<string, (Lock Gate, OwnFile File)> lists = [];
    readonly ConcurrentDictionary<(string Folder, string Id), PropertyRecord> records = [];

    /// <summary>이 실행의 ID 목록을 결과 폴더에 쓴다. 참조한 라이브러리의 것을 먼저 쓴다.</summary>
    public void WriteList(string folder)
    {
        foreach (var (_, library) in PropertyRegistry.LibrariesOf(this)) library?.WriteList(folder);
        var (gate, file) = lists.GetOrAdd(folder, f => (new Lock(), new OwnFile(f, Name, ResultFiles.ListSuffix)));
        lock (gate)
        {
            var session = ResultFiles.Session();
            file.Write(ResultFiles.ListBytes(this, session), session);
        }
    }

    /// <summary>
    /// property 하나의 실행이 시작했다고 결과 폴더에 적고, 결과를 적을 대리자를 돌려준다(<see cref="PropertyRecord"/>). 기본 폴더에 목록을 쓰지 못했으면
    /// null이고 아무것도 적지 않는다. 목록 없는 결과는 어느 실행의 것인지 알 수 없다.
    /// </summary>
    public Action<PropertyResult>? Begin(string propertyId)
    {
        var (folder, configured) = ResultFiles.Folder();
        if (!ResultFiles.WriteOrSkip(folder, configured, () => WriteList(folder))) return null;
        return records.GetOrAdd((folder, propertyId), key => new PropertyRecord(this, key.Folder, key.Id)).Begin(configured);
    }
}
