using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 테스트 앱 하나에서 stub으로 바꿀 제품 어셈블리를 고른다(#226): 앱의 deps.json이 project라고 적은 어셈블리(건너서 참조한 것도 있다) 가운데 테스트의 도구가 아닌 것.
/// <list type="bullet">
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

    /// <summary>파일 이름과 바이트, 파일 이름의 서수 순.</summary>
    public static IReadOnlyList<(string File, byte[] Image)> Of(string folder, string app)
    {
        List<(string, byte[])> product = [];
        var deps = Path.Combine(folder, app + ".deps.json");
        foreach (var file in Projects(deps))
        {
            if (string.Equals(Path.GetFileNameWithoutExtension(file), app, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var image = File.ReadAllBytes(Path.Combine(folder, file));
                if (IsProduct(image)) product.Add((file, image));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException)
            {
            }
        }

        return [.. product.OrderBy(p => p.Item1, StringComparer.Ordinal)];
    }

    static bool IsProduct(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        // 네이티브 코드가 섞인 어셈블리(C++/CLI)의 본문은 바꾸지 못한다.
        if (!pe.HasMetadata || (pe.PEHeaders.CorHeader!.Flags & CorFlags.ILOnly) == 0 && pe.PEHeaders.CorHeader.ManagedNativeHeaderDirectory.Size == 0) return false;
        var reader = pe.GetMetadataReader();
        if (!reader.IsAssembly || IsTestTool(reader.GetString(reader.GetAssemblyDefinition().Name))) return false;
        return !reader.AssemblyReferences.Any(r => IsTestTool(reader.GetString(reader.GetAssemblyReference(r).Name)));
    }

    static bool IsTestTool(string name) =>
        Frameworks.Any(tool => tool.EndsWith('.') ? name.StartsWith(tool, StringComparison.OrdinalIgnoreCase) : string.Equals(name, tool, StringComparison.OrdinalIgnoreCase));

    /// <summary>deps.json이 project라고 적은 라이브러리의 런타임 어셈블리의 파일 이름. 읽지 못하면 비어 있다.</summary>
    internal static List<string> Projects(string deps)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(deps));
            var root = document.RootElement;
            HashSet<string> projects = [with(StringComparer.Ordinal), .. root.GetProperty("libraries").EnumerateObject()
                .Where(l => l.Value.TryGetProperty("type", out var type) && type.GetString() == "project").Select(l => l.Name)];
            return [.. root.GetProperty("targets").EnumerateObject().SelectMany(target => target.Value.EnumerateObject())
                .Where(library => projects.Contains(library.Name) && library.Value.TryGetProperty("runtime", out _)) // glossary-ignore: deps.json의 키
                .SelectMany(library => library.Value.GetProperty("runtime").EnumerateObject().Select(asset => Path.GetFileName(asset.Name))) // glossary-ignore: deps.json의 키
                .Distinct(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return [];
        }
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
