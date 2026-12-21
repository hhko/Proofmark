using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Proofmark;

/// <summary>
/// 빌드가 배포한, property가 있는 라이브러리(Q516). 테스트 실행이 불러올 수 있는 라이브러리는 컴파일러에 넘긴 참조가 아니라 빌드가 출력 폴더와
/// deps.json에 실은 집합이다. 둘은 다를 수 있다. 건너는 프로젝트 참조를 끄거나(DisableTransitiveProjectReferences), 중간 라이브러리가 참조를
/// PrivateAssets로 숨기거나, 경로가 심볼릭 링크를 지나 restore가 참조를 떨어뜨리면(macOS의 /var → /private/var) 컴파일러는 라이브러리를 보지 못하지만
/// 빌드는 그것을 배포한다. 생성기는 컴파일러가 본 것만 옮기므로, 그 라이브러리의 property를 아무도 돌리지 않아도 리포트에 없고 0이 됐다.
/// 그래서 런타임이 deps.json으로 정한 집합(호스트가 준 TRUSTED_PLATFORM_ASSEMBLIES)에서, 프레임워크 밖의 파일마다 제 블록
/// (<c>Proofmark.Propositions</c> 키의 AssemblyMetadata, 생성기의 LibraryBlocks 형식)을 메타데이터에서만 읽는다. 어셈블리는 불러오지 않는다(Q505).
/// 옮겨 실은 블록(Q508의 다른 키)은 읽지 않는다. 그 어셈블리가 배포됐으면 제 파일에서 읽고, 배포되지 않았으면 이 실행이 불러올 수 없다.
/// 앱의 deps.json을 읽을 수 없으면(NativeAOT, 단일 파일, deps.json을 만들지 않은 빌드) 집합을 모른다고 표시한다. 리포트는 그 실행을 0으로 끝내지 않는다.
/// 컴파일 참조로 조용히 물러나면 틀린 0이 그 환경에 남기 때문이다.
/// 프로세스에서 한 번만 읽는다. 세션이 있는 실행만 읽는다(<see cref="PropertyOwner.WriteOwnList"/>). 세션 없는 목록은 아무도 판정하지 않는다.
/// </summary>
internal static class DeployedLibraries
{
    /// <summary>생성기의 LibraryBlocks.Key와 같다. 제 블록만 이 키를 쓴다.</summary>
    const string Key = "Proofmark.Propositions";

    const string DepsSuffix = ".deps.json";

    static readonly Lazy<Deployment> Current = new(Read);

    /// <summary>앱 이름(deps.json 이름에서 .deps.json을 뺀 것)과 배포된 라이브러리의 블록. 앱의 deps.json을 읽을 수 없으면 App이 null이다.</summary>
    sealed record Deployment(string? App, IReadOnlyList<ReferencedLibrary> Libraries);

    /// <summary>
    /// 어셈블리 하나가 배포한 라이브러리. 이 프로세스의 앱(deps.json이 그 어셈블리의 것)이면 그 집합이고, 집합을 모르는 앱(진입 어셈블리인데 제 deps.json을
    /// 읽을 수 없다)이면 Unknown이 참이다. 앱이 아닌 어셈블리(앱이 배포한 라이브러리, 경로로 불러온 플러그인)는 null이다. 그 배포는 앱이 정한다.
    /// </summary>
    public static (IReadOnlyList<ReferencedLibrary> Libraries, bool Unknown)? Of(string name, bool entry)
    {
        var deployment = Current.Value;
        if (deployment.App is { } app && string.Equals(app, name, StringComparison.Ordinal)) return (deployment.Libraries, false);
        return entry ? ([], true) : null;
    }

    static Deployment Read()
    {
        // 호스트는 앱의 deps.json을 먼저, 프레임워크의 것을 뒤에 둔다. 앱에 deps.json이 없으면 첫 것도 프레임워크의 것이고, 그 이름의 어셈블리는 없다.
        if (AppContext.GetData("APP_CONTEXT_DEPS_FILES") is not string files
            || files.Split(';', StringSplitOptions.RemoveEmptyEntries) is not [var appDeps, .. var frameworkDeps]
            || !appDeps.EndsWith(DepsSuffix, StringComparison.OrdinalIgnoreCase) || !File.Exists(appDeps)
            || AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is not string trusted)
            return new(null, []);

        var app = Path.GetFileName(appDeps)[..^DepsSuffix.Length];
        HashSet<string> frameworks = [with(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal),
            .. frameworkDeps.Select(Path.GetDirectoryName).OfType<string>().Select(Path.TrimEndingDirectorySeparator)];
        List<ReferencedLibrary> libraries = [];
        foreach (var path in trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal))
        {
            if (Path.GetDirectoryName(path) is not { } folder || frameworks.Contains(Path.TrimEndingDirectorySeparator(folder))) continue;
            try
            {
                if (BlockIn(path) is { } block && block.Assembly != app) libraries.Add(block);
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                // 호스트가 준 파일이 없으면 호스트도 불러올 수 없다.
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // 배포된 파일을 읽지 못하면 그 속에 무엇이 있는지 모른다. 모른다고 표시한다.
                return new(null, []);
            }
        }

        return new(app, libraries);
    }

    /// <summary>
    /// 어셈블리 파일 하나의 제 블록. 블록이 없거나, 관리 코드 어셈블리가 아니거나, 블록의 이름이 그 어셈블리의 이름과 다르면 null. 파일을 열지 못하면 던진다.
    /// </summary>
    static ReferencedLibrary? BlockIn(string path)
    {
        using var stream = File.OpenRead(path);
        try
        {
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata) return null;
            var reader = pe.GetMetadataReader();
            if (!reader.IsAssembly) return null;
            var definition = reader.GetAssemblyDefinition();
            foreach (var handle in definition.GetCustomAttributes())
            {
                var attribute = reader.GetCustomAttribute(handle);
                if (!IsAssemblyMetadata(reader, attribute.Constructor)) continue;
                var blob = reader.GetBlobReader(attribute.Value);
                if (blob.Length < 2 || blob.ReadUInt16() != 1) continue;
                if (blob.ReadSerializedString() != Key || blob.ReadSerializedString() is not { } value) continue;
                var library = ReferencedLibrary.Parse(value);
                return library.Assembly == reader.GetString(definition.Name) ? library : null;
            }

            return null;
        }
        catch (BadImageFormatException)
        {
            // 관리 코드 어셈블리가 아니거나 망가졌다. 호스트도 불러올 수 없다.
            return null;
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
