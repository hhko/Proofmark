using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 테스트 앱 하나에서 틀리게 할 제품의 파일을 고른다(#226): 사용자의 프로젝트(<see cref="TestApp.Projects"/>) 가운데 앱도 테스트의 도구도 아닌 것.
/// <list type="bullet">
/// <item>패키지와 프레임워크는 제품이 아니다. 사용자가 고칠 코드가 아니고, 그것이 틀리면 property가 무엇을 재는지 알 수 없다.</item>
/// <item>테스트 프레임워크나 Proofmark를 참조하는 프로젝트는 제품이 아니다. 단언 도우미의 본문이 틀리면 단언이 사라지고, 생성기 모음이 틀리면 null을 뽑는다.</item>
/// </list>
/// </summary>
internal static class ProductAssemblies
{
    /// <summary>참조하면 테스트의 도구인 어셈블리의 이름(서수, 대소문자 무시). '.'으로 끝나면 그 앞부분이 같은 모든 이름이다.</summary>
    static readonly string[] Frameworks =
        ["Proofmark", "MSTest.TestFramework", "Microsoft.VisualStudio.TestPlatform.TestFramework", "nunit.framework", "xunit.", "TUnit.", "TUnit", "Microsoft.Testing.Platform"];

    /// <summary>제품의 파일 이름과, 제품에서 뺀 프로젝트마다 까닭. 둘 다 서수 순이다.</summary>
    /// <param name="tools">테스트 도구의 파일(<see cref="TestTools"/>). 뺀 것으로 알리지 않는다.</param>
    /// <exception cref="IOException">있는 파일을 읽지 못했다. 빼고 물으면 그 프로젝트의 코드를 틀리게 하지 않은 답이 나온다.</exception>
    public static (IReadOnlyList<string> Files, IReadOnlyList<string> Others) Of(TestApp app, IReadOnlySet<string> tools)
    {
        List<string> products = [], others = [];
        foreach (var file in app.Projects.Where(file => !tools.Contains(file) && !string.Equals(Path.GetFileNameWithoutExtension(file), app.Name, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            if (Unfit(Path.Combine(app.Folder, file)) is { } why) others.Add(file + " " + why);
            else products.Add(file);
        }

        return (products, others);
    }

    /// <summary>사용자의 프로젝트지만 틀리게 하지 않는 까닭. 제품이면 null이다.</summary>
    static string? Unfit(string file)
    {
        if (!File.Exists(file)) return "is not next to the test project";
        try
        {
            using var pe = new PEReader(File.OpenRead(file));
            // 네이티브 코드가 섞인 어셈블리(C++/CLI)의 본문은 바꾸지 못한다.
            if (!pe.HasMetadata || ((pe.PEHeaders.CorHeader!.Flags & CorFlags.ILOnly) == 0 && pe.PEHeaders.CorHeader.ManagedNativeHeaderDirectory.Size == 0)) return "holds native code";
            var reader = pe.GetMetadataReader();
            if (!reader.IsAssembly) return "is not an assembly";
            return IsTestTool(reader.GetString(reader.GetAssemblyDefinition().Name)) || reader.AssemblyReferences.Any(r => IsTestTool(reader.GetString(reader.GetAssemblyReference(r).Name))) ? "uses a test framework or Proofmark" : null;
        }
        catch (BadImageFormatException)
        {
            return "is not an assembly";
        }
    }

    static bool IsTestTool(string name) =>
        Frameworks.Any(tool => tool.EndsWith('.') ? name.StartsWith(tool, StringComparison.OrdinalIgnoreCase) : string.Equals(name, tool, StringComparison.OrdinalIgnoreCase));
}
