using System.Text.RegularExpressions;
using static Proofmark.Cli.Tests.EngineStubCommandTests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 테스트가 만드는 앱의 패키지 버전은 한 곳에만 있고(<see cref="AppPackages"/>), 두 패키지의 README는 그 버전을 시험했다고 적는다(#305). 저장소의 글만 읽는다.
/// </summary>
[TestClass]
public sealed partial class AppPackagesTests
{
    /// <summary>README에서 부르는 이름과, 테스트가 쓰는 버전들.</summary>
    static readonly (string Name, string[] Versions)[] Used =
    [
        ("MSTest", [AppPackages.Version("MSTest.TestFramework")]),
        ("xUnit v3", [AppPackages.Version("xunit.v3")]),
        ("NUnit", [AppPackages.Version("NUnit"), AppPackages.NUnit4]),
        ("TUnit", [AppPackages.Version("TUnit")]),
        ("Npgsql", [AppPackages.Version("Npgsql")]),
    ];

    /// <summary>앱을 만드는 코드에 버전을 적으면, 버전을 올릴 때 그 앱만 옛 버전에 남는다.</summary>
    [TestMethod]
    public void No_test_writes_the_version_of_a_package()
    {
        string[] found =
        [
            .. from folder in (string[])["src/collab/tests", "src/engine/tests"]
               from path in Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), folder), "*.cs", SearchOption.AllDirectories)
               let relative = Path.GetRelativePath(RepositoryRoot(), path).Replace('\\', '/')
               where !relative.Contains("/obj/", StringComparison.Ordinal) && !relative.Contains("/bin/", StringComparison.Ordinal)
               from line in File.ReadLines(path).Index()
               where Written.IsMatch(line.Item)
               select $"{relative}:{line.Index + 1}: {line.Item.Trim()}",
        ];

        Assert.IsEmpty(found, $"Write the version in src/engine/tests/app-packages/Versions.props and use AppPackages.Reference:\n{string.Join("\n", found)}");
    }

    /// <summary>
    /// 시험한 버전을 적는 README마다, 그 이름 뒤의 버전은 테스트가 쓰는 것이고(NUnit 5나 NUnit 5.0처럼 줄여 적어도 된다) 테스트가 쓰는 버전은 주 번호와 부 번호까지 적혀 있다. 엔진의 README는
    /// 테스트 프레임워크를, CLI의 README는 Npgsql을 적는다.
    /// </summary>
    [TestMethod]
    [DataRow("src/engine/src/README.md", new[] { "MSTest", "xUnit v3", "NUnit", "TUnit" })]
    [DataRow("src/collab/src/README.md", new[] { "Npgsql" })]
    public void README_says_the_versions_that_the_tests_use(string path, string[] told)
    {
        var text = File.ReadAllText(Path.Combine(RepositoryRoot(), path));
        List<string> wrong = [];
        foreach (var (name, versions) in Used)
        {
            var number = @"\d+(?:\.\d+)*";
            string[] stated = [.. from Match match in Regex.Matches(text, $@"\b{Regex.Escape(name)} ({number}(?:(?:,| and|, and) {number})*)") from Match one in Regex.Matches(match.Groups[1].Value, number) select one.Value];
            wrong.AddRange(stated.Where(s => !versions.Any(v => (v + ".").StartsWith(s + ".", StringComparison.Ordinal))).Select(s => $"{path} says {name} {s}, but the tests use {string.Join(" and ", versions)}."));
            if (told.Contains(name)) wrong.AddRange(from version in versions let tested = string.Join('.', version.Split('.')[..2]) where !stated.Contains(tested) select $"{path} does not say that the tests use {name} {tested}.");
        }

        Assert.IsEmpty(wrong, string.Join("\n", wrong));
    }

    [GeneratedRegex("""<Package(?:Reference|Download|Version)\b[^>]*\bVersion="\[?\d|\b\w+\.Sdk/\d""", RegexOptions.CultureInvariant)]
    private static partial Regex Written { get; }
}
