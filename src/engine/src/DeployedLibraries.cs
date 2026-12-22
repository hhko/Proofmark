using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Proofmark;

/// <summary>
/// 빌드가 배포한, property가 있는 라이브러리(Q516). 테스트 실행이 불러올 수 있는 라이브러리는 컴파일러에 넘긴 참조가 아니라 빌드가 출력 폴더와
/// deps.json에 실은 집합이다. 둘은 다를 수 있다. 건너는 프로젝트 참조를 끄거나(DisableTransitiveProjectReferences), 중간 라이브러리가 참조를
/// PrivateAssets로 숨기거나, 경로가 심볼릭 링크를 지나 restore가 참조를 떨어뜨리면(macOS의 /var → /private/var) 컴파일러는 라이브러리를 보지 못하지만
/// 빌드는 그것을 배포한다. 생성기는 컴파일러가 본 것만 옮기므로, 그 라이브러리의 property를 아무도 돌리지 않아도 리포트에 없고 0이 됐다.
/// 그래서 런타임이 deps.json으로 정한 집합(호스트가 준 TRUSTED_PLATFORM_ASSEMBLIES)에서, 프레임워크 밖의 파일마다 제 블록
/// (<c>Proofmark.Propositions</c> 키의 AssemblyMetadata, 생성기의 LibraryBlocks 형식)을 메타데이터에서만 읽는다. 어셈블리는 불러오지 않는다(Q505).
/// 옮겨 실은 블록(Q508의 다른 키)은 읽지 않는다. 그 어셈블리가 배포됐으면 제 파일에서 읽고, 배포되지 않았으면 이 실행이 불러올 수 없다.
/// Proofmark를 쓰는 어셈블리마다 그 배포 집합을 확인한다. 어셈블리가 앱(deps.json 이름이 같은 것)이면 앱의 집합이고, 앱이 배포한 파일이면 앱의 목록이
/// 이미 그 집합을 싣는다. 어느 길로도 확인하지 못하면 그 어셈블리의 목록에 까닭을 표시하고, 리포트는 그 실행을 0으로 끝내지 않는다. 진입 어셈블리인지는
/// 따지지 않는다(VSTest의 진입은 testhost다). 컴파일 참조로 조용히 물러나면 틀린 0이 그 환경에 남기 때문이다. 까닭은 <see cref="NoDeps"/>,
/// <see cref="MissingFile"/>, <see cref="UnreadableFile"/>, <see cref="Outside"/>이다.
/// 테스트 장치가 메모리에서 불러온 앱은 <see cref="Declare"/>로 함께 실은 어셈블리를 알린다. 그러면 그 문맥에서는 그것을 deps.json 대신 쓴다.
/// 프로세스에서 한 번만 읽는다. 세션이 있는 실행만 읽는다(<see cref="PropertyOwner.WriteOwnList"/>). 세션 없는 목록은 아무도 판정하지 않는다.
/// </summary>
internal static class DeployedLibraries
{
    /// <summary>런타임이 디스크의 deps.json을 앱에 주지 않았다(NativeAOT, 단일 파일 번들 안의 deps.json, deps.json을 만들지 않은 빌드).</summary>
    public const string NoDeps = "no-deps";

    /// <summary>
    /// 런타임이 준 배포 파일이 디스크에 없다. 보통 실행에서는 호스트가 파일이 없으면 시작하지 않으므로, 단일 파일 번들처럼 파일 밖에서 불러오는 경우다.
    /// 같은 폴더에 예전 게시의 deps.json이 남아 있어도 앱 자신이 디스크에서 읽히지 않으므로 이 까닭이 된다.
    /// </summary>
    public const string MissingFile = "missing-file";

    /// <summary>배포된 파일을 열지 못했다(다른 프로세스가 독점으로 열어 둠, 권한).</summary>
    public const string UnreadableFile = "unreadable-file";

    /// <summary>
    /// 어셈블리가 이 프로세스의 앱도, 앱이 배포한 파일도 아니다. 경로로 불러온 플러그인이거나, 한 프로세스에 테스트 어셈블리를 여럿 싣는 러너(호스트의
    /// deps.json이 테스트 어셈블리의 것이 아님)다. 그 어셈블리가 무엇을 배포했는지 런타임은 알려 주지 않는다.
    /// </summary>
    public const string Outside = "outside";

    /// <summary>생성기의 LibraryBlocks.Key와 같다. 제 블록만 이 키를 쓴다.</summary>
    const string Key = "Proofmark.Propositions";

    const string DepsSuffix = ".deps.json";

    static readonly Lazy<Deployment> Current = new(Read);

    /// <summary>
    /// 앱 이름(deps.json 이름에서 .deps.json을 뺀 것), 배포된 파일의 어셈블리 이름(프레임워크 밖), 그 가운데 블록이 있는 라이브러리. 집합을 확인하지
    /// 못했으면 Problem이 까닭이고 나머지는 비었다.
    /// </summary>
    sealed record Deployment(string? App, IReadOnlySet<string> Names, IReadOnlyList<ReferencedLibrary> Libraries, string? Problem);

    /// <summary>
    /// 어셈블리 하나의 배포 집합. 이 프로세스의 앱이면 배포된 라이브러리를 돌려준다. 앱이 배포한 파일이면 null이다(앱의 목록이 싣는다). 확인하지 못하면
    /// Problem이 까닭이다.
    /// </summary>
    public static (IReadOnlyList<ReferencedLibrary> Libraries, string? Problem)? Of(string name, AssemblyLoadContext? context)
    {
        if (context is not null && Declared.TryGetValue(context, out var declared))
        {
            lock (declared)
            {
                if (declared.TryGetValue(name, out var own)) return (own.Libraries, null);
                if (declared.Values.Any(d => d.Names.Contains(name))) return null;
            }
        }

        var deployment = Current.Value;
        if (deployment.Problem is { } problem) return ([], problem);
        if (string.Equals(deployment.App, name, StringComparison.Ordinal)) return (deployment.Libraries, null);
        return deployment.Names.Contains(name) ? null : ([], Outside);
    }

    static Deployment Read()
    {
        // 앱의 deps.json은 프레임워크 폴더(공유 프레임워크의 shared 아래) 밖의 것이다. 호스트는 앱의 것을 먼저 두지만, 앱에 deps.json이 없으면 프레임워크의
        // 것만 남으므로 순서로 고르지 않는다. 디스크에 없으면(단일 파일 번들 안) 읽을 수 없다.
        var shared = SharedRoot();
        if (AppContext.GetData("APP_CONTEXT_DEPS_FILES") is not string files
            || files.Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(f => !Under(f, shared)) is not { } appDeps
            || !appDeps.EndsWith(DepsSuffix, StringComparison.OrdinalIgnoreCase) || !File.Exists(appDeps)
            || AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is not string trusted)
            return Unknown(NoDeps);

        var app = Path.GetFileName(appDeps)[..^DepsSuffix.Length];
        HashSet<string> names = [with(StringComparer.Ordinal)];
        List<ReferencedLibrary> libraries = [];
        foreach (var path in trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal))
        {
            if (Under(path, shared)) continue;
            try
            {
                var (name, block) = Describe(path);
                if (name is not null) names.Add(name);
                if (block is not null && block.Assembly != app) libraries.Add(block);
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                return Unknown(MissingFile);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return Unknown(UnreadableFile);
            }
        }

        // 앱 자신도 배포된 파일이다. 디스크에서 읽지 못했으면 deps.json이 지금의 앱 것이 아니다(번들 옆에 남은 예전 게시의 deps.json 등).
        return names.Contains(app) ? new(app, names, libraries, null) : Unknown(MissingFile);
    }

    /// <summary>
    /// 공유 프레임워크의 뿌리(dotnet/shared). 런타임이 준 기본 프레임워크의 deps.json(shared/이름/버전/이름.deps.json)에서 세 단계 위다. 자체 포함 앱처럼
    /// 공유 프레임워크를 쓰지 않으면 null이고, 그때는 프레임워크 파일도 앱 폴더에 있어 모두 읽는다.
    /// </summary>
    static string? SharedRoot() =>
        AppContext.GetData("FX_DEPS_FILE") is string fx && !string.IsNullOrEmpty(fx)
            && Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(fx)))) is { } root
            ? Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar
            : null;

    static bool Under(string path, string? root) =>
        root is not null && Path.GetFullPath(path).StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>문맥마다 테스트 장치가 알린 배포 집합, 앱 이름으로 찾는다(<see cref="Declare"/>). 문맥을 붙잡지 않는다.</summary>
    static readonly ConditionalWeakTable<AssemblyLoadContext, Dictionary<string, Deployment>> Declared = [];

    /// <summary>
    /// 테스트 장치(작업대 하니스) 전용 이음매. 파일 없이 메모리에서 컴파일해 한 문맥에 불러온 앱이 함께 실은 어셈블리의 이미지를 알린다. 빌드가 출력 폴더에
    /// 배포한 파일과 같은 것이다. 엔진은 그 이미지에서 제 블록을 읽어 런타임의 deps.json 대신 쓴다. 그래서 하니스가 돌린 앱도 사용자가 받는 것과 같이 판정된다.
    /// 배포된 라이브러리의 property를 아무도 돌리지 않으면 not-run이고, 알리지 않은 어셈블리는 <see cref="Outside"/>다.
    /// 그 어셈블리의 형식을 처음 쓰기 전에(모듈 초기화 전에) 불러야 한다. 엔진은 세션이 있는 목록을 처음 쓸 때 배포 집합을 한 번 정한다.
    /// internal이고, 엔진은 Release가 아닌 빌드에서만 테스트 어셈블리에 internal을 연다(Proofmark.csproj). 출시한 엔진에서 사용자 코드가 이것으로 배포 집합을
    /// 지어낼 수 없다.
    /// </summary>
    /// <param name="app">메모리에서 불러온 테스트 앱.</param>
    /// <param name="images">앱과 함께 실은 어셈블리의 이미지(앱 자신은 넣어도 넣지 않아도 된다).</param>
    internal static void Declare(Assembly app, params IEnumerable<byte[]> images)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(images);
        var name = app.GetName().Name ?? string.Empty;
        HashSet<string> names = [with(StringComparer.Ordinal), name];
        List<ReferencedLibrary> libraries = [];
        foreach (var image in images)
        {
            using var stream = new MemoryStream(image, writable: false);
            var (library, block) = Describe(stream);
            if (library is not null) names.Add(library);
            if (block is not null && block.Assembly != name) libraries.Add(block);
        }

        var declared = Declared.GetValue(AssemblyLoadContext.GetLoadContext(app) ?? AssemblyLoadContext.Default, static _ => [with(StringComparer.Ordinal)]);
        lock (declared) declared[name] = new(name, names, libraries, null);
    }

    static Deployment Unknown(string problem)
    {
        HashSet<string> none = [];
        return new(null, none, [], problem);
    }

    /// <summary>
    /// 어셈블리 파일 하나의 이름과 제 블록. 관리 코드 어셈블리가 아니면 둘 다 null이다. 블록이 없거나 블록의 이름이 그 어셈블리의 이름과 다르면 블록이
    /// null이다. 파일을 열지 못하면 던진다.
    /// </summary>
    static (string? Name, ReferencedLibrary? Block) Describe(string path)
    {
        using var stream = File.OpenRead(path);
        return Describe(stream);
    }

    /// <summary>어셈블리 이미지 하나의 이름과 제 블록(<see cref="Describe(string)"/>).</summary>
    static (string? Name, ReferencedLibrary? Block) Describe(Stream stream)
    {
        try
        {
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata) return (null, null);
            var reader = pe.GetMetadataReader();
            if (!reader.IsAssembly) return (null, null);
            var definition = reader.GetAssemblyDefinition();
            var name = reader.GetString(definition.Name);
            foreach (var handle in definition.GetCustomAttributes())
            {
                var attribute = reader.GetCustomAttribute(handle);
                if (!IsAssemblyMetadata(reader, attribute.Constructor)) continue;
                var blob = reader.GetBlobReader(attribute.Value);
                if (blob.Length < 2 || blob.ReadUInt16() != 1) continue;
                if (blob.ReadSerializedString() != Key || blob.ReadSerializedString() is not { } value) continue;
                var library = ReferencedLibrary.Parse(value);
                return (name, library.Assembly == name ? library : null);
            }

            return (name, null);
        }
        catch (BadImageFormatException)
        {
            // 관리 코드 어셈블리가 아니거나 망가졌다. 호스트도 불러올 수 없다.
            return (null, null);
        }
    }

    static bool IsAssemblyMetadata(MetadataReader reader, EntityHandle constructor)
    {
        if (constructor.Kind != HandleKind.MemberReference) return false;
        var parent = reader.GetMemberReference((MemberReferenceHandle)constructor).Parent;
        if (parent.Kind != HandleKind.TypeReference) return false;
        var type = reader.GetTypeReference((TypeReferenceHandle)parent);
        return reader.StringComparer.Equals(type.Name, "AssemblyMetadataAttribute") && reader.StringComparer.Equals(type.Namespace, "System.Reflection");
    }
}
