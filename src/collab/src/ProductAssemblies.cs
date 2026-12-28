using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 테스트 앱 하나에서 stub으로 바꿀 제품 어셈블리를 고른다(#226): 프로젝트로 참조한 어셈블리(건너서 참조한 것도 있다) 가운데 테스트의 도구가 아닌 것.
/// <list type="bullet">
/// <item>앱의 deps.json이 project라고 적은 것은 프로젝트다. reference라고 적은 것은 이것만으로 알 수 없다: 파일로 참조한 남의 DLL도, restore가 놓친 프로젝트도 그렇게 적힌다. 경로가 심볼릭
/// 링크를 지나거나(macOS의 /tmp와 /var) 중간 프로젝트가 참조를 숨기면 놓친다. 그래서 이번 빌드의 기록으로 가린다(<see cref="ThisBuild.ProjectsAmong"/>).</item>
/// <item>패키지와 프레임워크는 제품이 아니다. 사용자가 고칠 코드가 아니고, 그것이 틀리면 property가 무엇을 재는지 알 수 없다.</item>
/// <item>테스트 프레임워크나 Proofmark를 참조하는 프로젝트는 제품이 아니다. 단언 도우미의 본문을 비우면 단언이 사라지고, 생성기 모음을 비우면 null을 뽑는다.</item>
/// <item>deps.json이 없거나 읽지 못하면 제품도 테스트 도구도 가릴 수 없다. stub을 하나도 돌리지 않는다(<see cref="TestTools"/>).</item>
/// <item>열 수 없는 파일은 뺀다. 그 코드를 부르는 property는 stub에서도 통과해 증명되지 않는다.</item>
/// </list>
/// </summary>
internal static class ProductAssemblies
{
    /// <summary>참조하면 테스트의 도구인 어셈블리의 이름(서수, 대소문자 무시). '.'으로 끝나면 그 앞부분이 같은 모든 이름이다.</summary>
    static readonly string[] Frameworks =
        ["Proofmark", "MSTest.TestFramework", "Microsoft.VisualStudio.TestPlatform.TestFramework", "nunit.framework", "xunit.", "TUnit.", "TUnit", "Microsoft.Testing.Platform"];

    /// <summary>사용자의 프로젝트에서 나온 파일의 이름(앱의 것도 든다)과, 프로젝트가 아니라서 뺀 파일마다 까닭.</summary>
    /// <param name="tools">테스트 도구의 파일(<see cref="TestTools"/>).</param>
    /// <param name="build">이번 빌드의 기록. 빌드하지 않고 돌리는 길(<see cref="HarnessEntry.TestBuilt"/>)에는 없다.</param>
    public static (IReadOnlySet<string> Files, IReadOnlyList<string> Others) Projects(string folder, string app, IReadOnlySet<string> tools, ThisBuild? build)
    {
        var (projects, references) = Libraries(Path.Combine(folder, app + ".deps.json"));
        List<string> unsure = [.. references.Where(file => !projects.Contains(file) && !tools.Contains(file))];
        if (unsure.Count > 0) projects.UnionWith(build is null ? unsure.Where(file => IsBuiltHere(Path.Combine(folder, file))) : build.ProjectsAmong(folder, app, unsure));
        projects.Add(app + ".dll");
        return (projects, [.. unsure.Where(file => !projects.Contains(file)).Select(file => $"the build lists {file} as a file reference, not as a project reference")]);
    }

    /// <summary>프로젝트 가운데 제품의 파일 이름과 바이트(파일 이름의 서수 순), 그리고 제품에서 뺀 것마다 까닭. 까닭은 제품이 하나도 없을 때 알린다.</summary>
    /// <param name="projects"><see cref="Projects"/>가 가린 것.</param>
    /// <param name="tools">테스트 도구의 파일(<see cref="TestTools"/>).</param>
    public static (IReadOnlyList<(string File, byte[] Image)> Product, IReadOnlyList<string> Others) Of(string folder, string app, IReadOnlySet<string> projects, IReadOnlySet<string> tools)
    {
        List<(string File, byte[] Image)> product = [];
        List<string> others = [];
        foreach (var file in projects)
        {
            if (string.Equals(Path.GetFileNameWithoutExtension(file), app, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var image = File.ReadAllBytes(Path.Combine(folder, file));
                if (Unfit(image) is not { } why) product.Add((file, image));
                else if (!tools.Contains(file)) others.Add(file + why);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException)
            {
                others.Add(file + " cannot be read");
            }
        }

        return ([.. product.OrderBy(p => p.File, StringComparer.Ordinal)], [.. others.Order(StringComparer.Ordinal)]);
    }

    /// <summary>
    /// 이 컴퓨터에서 빌드했는가: 짝이 맞는 PDB가 적은 소스가 모두 디스크에 있다. 남의 DLL에는 PDB나 소스가 없다. 빌드 기록이 없을 때만 쓴다: 기록은 프로젝트로 참조했는지를 바로
    /// 말하지만, 이것은 사용자가 따로 빌드해 파일로 참조한 DLL도 프로젝트로 본다.
    /// </summary>
    static bool IsBuiltHere(string file) =>
        PortableBuild.Read(file, null).Sources?.Where(s => !s.Embedded).ToList() is { Count: > 0 } sources && sources.TrueForAll(s => File.Exists(s.Path));

    /// <summary>사용자의 프로젝트지만 stub으로 바꾸지 않는 까닭. 제품이면 null이다.</summary>
    static string? Unfit(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        // 네이티브 코드가 섞인 어셈블리(C++/CLI)의 본문은 바꾸지 못한다.
        if (!pe.HasMetadata || (pe.PEHeaders.CorHeader!.Flags & CorFlags.ILOnly) == 0 && pe.PEHeaders.CorHeader.ManagedNativeHeaderDirectory.Size == 0) return " holds native code";
        var reader = pe.GetMetadataReader();
        if (!reader.IsAssembly) return " is not an assembly";
        return IsTestTool(reader.GetString(reader.GetAssemblyDefinition().Name)) || reader.AssemblyReferences.Any(r => IsTestTool(reader.GetString(reader.GetAssemblyReference(r).Name)))
            ? " uses a test framework or Proofmark" : null;
    }

    static bool IsTestTool(string name) =>
        Frameworks.Any(tool => tool.EndsWith('.') ? name.StartsWith(tool, StringComparison.OrdinalIgnoreCase) : string.Equals(name, tool, StringComparison.OrdinalIgnoreCase));

    /// <summary>deps.json이 project라고 적은 라이브러리와 reference라고 적은 라이브러리의 런타임 어셈블리의 파일 이름. 읽지 못하면 비어 있다.</summary>
    static (HashSet<string> Projects, HashSet<string> References) Libraries(string deps)
    {
        HashSet<string> projects = [with(StringComparer.OrdinalIgnoreCase)], references = [with(StringComparer.OrdinalIgnoreCase)];
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(deps));
            var root = document.RootElement;
            var types = root.GetProperty("libraries").EnumerateObject().ToLookup(l => l.Name, l => l.Value.TryGetProperty("type", out var type) ? type.GetString() : null, StringComparer.Ordinal);
            foreach (var library in root.GetProperty("targets").EnumerateObject().SelectMany(target => target.Value.EnumerateObject()))
            {
                if (!library.Value.TryGetProperty("runtime", out var assets)) continue; // glossary-ignore: deps.json의 키
                var files = assets.EnumerateObject().Select(asset => Path.GetFileName(asset.Name));
                if (types[library.Name].Contains("project")) projects.UnionWith(files);
                else if (types[library.Name].Contains("reference")) references.UnionWith(files);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return ([], []);
        }

        return (projects, references);
    }

    /// <summary>테스트 어셈블리에서 [Proposition]이 있는 메서드의 이름. 읽지 못하면 비어 있다.</summary>
    public static IEnumerable<string> PropertyMethods(string file)
    {
        try
        {
            using var pe = new PEReader(new MemoryStream(File.ReadAllBytes(file), writable: false));
            var reader = pe.GetMetadataReader();
            return [.. reader.MethodDefinitions.Select(reader.GetMethodDefinition)
                .Where(m => m.GetCustomAttributes().Any(a => EngineStubs.AttributeType(reader, reader.GetCustomAttribute(a)) == ("Proofmark", "PropositionAttribute")))
                .Select(m => reader.GetString(m.Name))];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException)
        {
            return [];
        }
    }

    /// <summary>테스트 어셈블리의 AssemblyMetadata 하나의 값. 없으면 null.</summary>
    public static string? Metadata(string file, string name)
    {
        using var pe = new PEReader(new MemoryStream(File.ReadAllBytes(file), writable: false));
        var reader = pe.GetMetadataReader();
        foreach (var attribute in reader.GetAssemblyDefinition().GetCustomAttributes().Select(reader.GetCustomAttribute))
        {
            if (EngineStubs.AttributeType(reader, attribute) != ("System.Reflection", "AssemblyMetadataAttribute")) continue;
            var value = reader.GetBlobReader(attribute.Value);
            if (value.ReadUInt16() == 1 && value.ReadSerializedString() == name) return value.ReadSerializedString();
        }

        return null;
    }

    /// <summary>테스트 앱의 Main이 xUnit v3의 것이고, 직접 띄우면 xUnit의 명령줄로 도는가(UseMicrosoftTestingPlatformRunner를 켜지 않은 기본).</summary>
    public static bool HasXunitConsole(string file)
    {
        try
        {
            using var pe = new PEReader(new MemoryStream(File.ReadAllBytes(file), writable: false));
            var reader = pe.GetMetadataReader();
            return reader.TypeReferences.Select(reader.GetTypeReference)
                .Any(t => reader.StringComparer.Equals(t.Name, "ConsoleRunner") && reader.StringComparer.Equals(t.Namespace, "Xunit.Runner.InProc.SystemConsole"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>테스트 앱이 MSTest나 NUnit을 쓰는가. 둘은 Microsoft.Testing.Platform에서도 VSTest의 --filter 식을 받는다.</summary>
    public static bool TakesFilter(string file)
    {
        try
        {
            using var pe = new PEReader(new MemoryStream(File.ReadAllBytes(file), writable: false));
            var reader = pe.GetMetadataReader();
            return reader.AssemblyReferences.Select(r => reader.GetString(reader.GetAssemblyReference(r).Name))
                .Any(name => name is "MSTest.TestFramework" or "Microsoft.VisualStudio.TestPlatform.TestFramework" or "nunit.framework");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }
}
