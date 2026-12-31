using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace Proofmark.Tests;

/// <summary>고정 버전의 테스트 프레임워크 하나: 앱이 참조하는 어셈블리, 모든 파일에 들여오는 이름, 생성기. 버전은 app-packages/Versions.props에만 있고, MSTest는 이 프로젝트가 스스로 쓰는 것이다.</summary>
/// <param name="Usings">프로젝트의 모든 파일에 자동으로 들여오는 이름.</param>
/// <param name="Test">property 메서드에 붙이는 프레임워크의 특성.</param>
/// <param name="Files">프레임워크의 어셈블리.</param>
/// <param name="Beside">프레임워크가 앱에 함께 놓는 .NET의 어셈블리.</param>
internal sealed record ToolPackages(string Name, string Usings, string Test, IReadOnlyList<string> Files, IReadOnlyList<string> Beside, IReadOnlyList<ISourceGenerator> Generators)
{
    static readonly XElement versions = XElement.Load(Path.Combine(PackageTests.RepositoryRoot(), "src", "engine", "tests", "app-packages", "Versions.props"));

    static readonly string nunit = Version("NUnit"), tunit = Version("TUnit"), xunit = Version("xunit.v3");

    /// <summary>TUnit이 들여오는 이름은 패키지의 빌드 파일에서 읽는다. 버전을 올리면 그 버전의 것이 된다.</summary>
    public static ToolPackages TUnit { get; } = new("TUnit", UsingsIn(OfPackage("tunit.core", tunit, "buildTransitive/net11.0/TUnit.Core.targets"), OfPackage("tunit.assertions", tunit, "buildTransitive/net11.0/TUnit.Assertions.targets")), "Test",
        [
            OfPackage("tunit", tunit, "lib/net11.0/TUnit.dll"), OfPackage("tunit.core", tunit, "lib/net11.0/TUnit.Core.dll"),
            OfPackage("tunit.assertions", tunit, "lib/net11.0/TUnit.Assertions.dll"), OfPackage("tunit.engine", tunit, "lib/net11.0/TUnit.Engine.dll"),
        ], [], [.. GeneratorsIn(OfPackage("tunit.core", tunit, "analyzers/dotnet/roslyn4.14/cs/TUnit.Core.SourceGenerator.dll"))]);

    public static ToolPackages MSTest { get; } = new("MSTest", "global using Microsoft.VisualStudio.TestTools.UnitTesting;\n", "TestMethod",
        [typeof(TestClassAttribute).Assembly.Location, Path.Combine(AppContext.BaseDirectory, "MSTest.TestFramework.Extensions.dll")], [], []);

    public static ToolPackages XUnit { get; } = new("xUnit", "global using Xunit;\n", "Fact",
        [
            OfPackage("xunit.v3.assert", xunit, "lib/net8.0/xunit.v3.assert.dll"), OfPackage("xunit.v3.common", xunit, "lib/netstandard2.0/xunit.v3.common.dll"),
            OfPackage("xunit.v3.extensibility.core", xunit, "lib/netstandard2.0/xunit.v3.core.dll"), OfPackage("xunit.v3.runner.common", xunit, "lib/netstandard2.0/xunit.v3.runner.common.dll"),
        ], [OfPackage("microsoft.bcl.asyncinterfaces", Version("Microsoft.Bcl.AsyncInterfaces"), "lib/netstandard2.1/Microsoft.Bcl.AsyncInterfaces.dll")], []);

    public static ToolPackages NUnit { get; } = new("NUnit", "global using NUnit.Framework;\n", "Test",
        [OfPackage("nunit", nunit, "lib/net10.0/nunit.framework.dll"), OfPackage("nunit", nunit, "lib/net10.0/nunit.framework.legacy.dll")], [], []);

    public static ToolPackages Named(string name) => name switch { "MSTest" => MSTest, "xUnit" => XUnit, "NUnit" => NUnit, "TUnit" => TUnit, _ => throw new ArgumentOutOfRangeException(nameof(name), name, null) };

    /// <summary>어셈블리의 공개 형식의 전체 이름. 다른 형식 안의 것은 그 이름만으로 쓸 수 없으므로 뺀다.</summary>
    public static IReadOnlyList<string> PublicTypes(string file)
    {
        using var pe = new PEReader(File.OpenRead(file));
        var reader = pe.GetMetadataReader();
        return
        [
            .. reader.TypeDefinitions.Select(reader.GetTypeDefinition).Where(t => (t.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public)
                .Select(t => (t.Namespace.IsNil ? "" : reader.GetString(t.Namespace) + ".") + reader.GetString(t.Name)),
        ];
    }

    static string Version(string id) => (string)versions.Descendants(id.Replace(".", "", StringComparison.Ordinal) + "Version").Single();

    static string UsingsIn(params IEnumerable<string> files) => string.Concat(files.SelectMany(f => XElement.Load(f).Descendants("Using"))
        .Select(u => $"global using {((string?)u.Attribute("Static") == "True" ? "static " : "")}{(string)u.Attribute("Include")!};\n"));

    /// <summary>csproj의 PackageDownload가 내려받아 둔 패키지 안의 파일.</summary>
    static string OfPackage(string id, string version, string file) => Path.Combine(
        Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } given ? given : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages"), id, version, file);

    static IEnumerable<ISourceGenerator> GeneratorsIn(string file)
    {
        List<ISourceGenerator> found = [];
        foreach (var type in Types().Where(t => !t.IsAbstract && t.IsDefined(typeof(GeneratorAttribute))))
            if (Activator.CreateInstance(type, nonPublic: true) is IIncrementalGenerator made) found.Add(made.AsSourceGenerator());
        return found.Count > 0 ? found : throw new InvalidOperationException($"{file} has no source generator.");

        // 분석기만 쓰는 것을 참조한 형식은 그 어셈블리가 없어 불러오지 못한다.
        IEnumerable<Type> Types()
        {
            try
            {
                return Assembly.LoadFrom(file).GetTypes();
            }
            catch (ReflectionTypeLoadException some)
            {
                return some.Types.OfType<Type>();
            }
        }
    }
}
