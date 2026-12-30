using System.Globalization;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 앱 여럿이 든 솔루션을 <c>proofmark test</c>로 한 번 돌린 결과. stub 실행을 보는 테스트들은 모양마다 앱을 따로 돌리지 않고 이것 하나를 나눠 본다.
/// 앱은 <see cref="StubApps.Here"/>로 어디서 돌았는지 쪽지를 남긴다: 자리(build는 빌드의 출력 폴더, copy는 다른 곳)_앱_프로세스.
/// </summary>
internal sealed record AppsRun(CliRun Cli, IReadOnlyList<string> Notes)
{
    /// <summary>
    /// <paramref name="root"/>의 솔루션 <paramref name="solution"/>을 빌드해 돌린다. 쪽지는 <see cref="StubApps.Telling"/>에서 받고, <paramref name="taking"/>은 쪽지를 남긴 앱이 기다리는 동안 불린다.
    /// 구현에서는 모든 테스트가 통과해야 한다. 떨어진 property는 그것을 보는 테스트가 전제로 알아채므로(<see cref="AssertProven"/>, <see cref="AssertNoneProven"/>) 여기서는 넘어간다: 하나 때문에 다른 앱의
    /// 테스트까지 넘어뜨리지 않는다. 보통 테스트가 떨어진 것은 거기서 보이지 않으므로 여기서 본다.
    /// </summary>
    public static AppsRun Of(string root, string solution, Action<string, string>? taking = null)
    {
        using var taken = new StubNotes(StubApps.Telling(root), taking);
        var run = RunCli("test", "--", "--solution", Path.Combine(root, solution));
        List<string> notes = [.. taken.Finish()];
        Assert.IsTrue(run.ExitCode != 1 || run.Properties.Any(p => p.GetProperty("verdict").GetString() == "failed"), $"Precondition: every ordinary test passes on the implementation.\n{run.Stdout}\n{run.Stderr}");
        return new(run, notes);
    }

    /// <summary>property 하나에 대해 리포트와 표준 오류가 말한 것. 행마다 모두를 찍으면 하나가 틀릴 때 기록이 수십 MB가 된다.</summary>
    public string About(string id) => !Cli.Ids.Contains(id)
        ? $"{id} is not in the report: {string.Join(" ", Cli.Ids)}\n{Cli.Stderr}"
        : string.Join("\n", Cli.Stderr.Split('\n').Where(l => l.Contains(id + " did not", StringComparison.Ordinal)).Prepend(Cli.Entry(id).GetRawText()));

    /// <summary>거부하지 못한 stub마다 까닭 하나. 거부한 stub은 없다.</summary>
    public string[] Reasons(string id) => Cli.Entry(id).TryGetProperty("notRejected", out var left) ? [.. left.EnumerateArray().Select(stub => stub.TryGetProperty("reason", out var reason) ? reason.GetString()! : "none")] : [];

    /// <summary>틀린 제품을 알아채는 property는 증명된다.</summary>
    public void AssertProven(string id)
    {
        Assert.Contains(id, Cli.Ids, About(id));
        if (Cli.Verdict(id) == "failed") Assert.Fail($"Precondition: {id} passes on the implementation.\n{About(id)}\n{Cli.WholeStderr()}");
        if (Cli.Verdict(id) != Proven) Assert.Fail($"{id} notices a wrong product, but it is not proven.\n{About(id)}\n{Cli.WholeStderr()}");
    }

    /// <summary>
    /// 약한 property들이 구현에서 통과했고, 그 앱의 stub이 돌았고(<paramref name="right"/>가 증명됐고), 하나도 증명되지 않았다. stub 하나를 거부했다고 나와도 안 된다: 이 property들은 제품의 답이 틀렸는지 보지 않으므로,
    /// 거부했다면 다른 까닭의 실패를 잘못 읽은 것이다. 그런 일이 두 stub에서 함께 나면 증명됨이 된다.
    /// </summary>
    public void AssertNoneProven(string app, string right, params string[] ids)
    {
        Assert.IsNotEmpty(ids);
        Assert.IsTrue(Notes.Any(n => n.StartsWith($"copy_{app}_", StringComparison.Ordinal)), $"Precondition: {app}.Tests ran outside its build output: {string.Join(" ", Notes)}");
        if (Cli.Verdict(right) != Proven) Assert.Fail($"Precondition: the stubs of {app}.Tests ran.\n{About(right)}\n{Cli.WholeStderr()}");
        string[] broken = [.. ids.Where(id => !Cli.Ids.Contains(id) || Cli.Verdict(id) is not (Proven or NotProven))];
        if (broken.Length > 0) Assert.Fail($"Precondition: a weak property passes on the implementation.\n{string.Join("\n", broken.Select(About))}\n{Cli.WholeStderr()}");
        string[] rejecting = [.. from id in ids let counts = RejectionTests.Counts(Cli, id) where counts.Rejected > 0 select $"{id} is {Cli.Verdict(id)} ({counts.Rejected} of {counts.Total} stubs)"];
        Assert.IsEmpty(rejecting, $"A wrong product would pass too, but the stubs count as rejected:\n{string.Join("\n", rejecting)}");
    }
}

/// <summary>테스트 프레임워크마다 다른 글. Equal과 True는 단언의 모양이고 자리에 식이 들어간다.</summary>
internal sealed record TestFramework(string Name, string Usings, string Class, string Test, string Equal, string True)
{
    public string Packages { get; init; } = "";
    public string Properties { get; init; } = "";

    /// <summary>앱의 이름. 한 프레임워크의 두 버전을 나란히 볼 때만 프레임워크의 이름과 다르다.</summary>
    public string App { get; init; } = Name;

    public static readonly string[] Names = ["MSTest", "NUnit", "TUnit", "XUnit"];

    /// <summary>앞선 NUnit으로 만드는 앱.</summary>
    public const string NUnit4 = "NUnit4";

    public static TestFramework Of(string name) => name switch
    {
        NUnit4 => Of("NUnit") with { App = NUnit4, Packages = AppPackages.Reference("NUnit", version: AppPackages.NUnit4) + AppPackages.Reference("NUnit3TestAdapter") },
        "NUnit" => new(name, "using NUnit.Framework;", "[TestFixture]", "Test", "Assert.That({1}, Is.EqualTo({0}));", "Assert.That({0}, Is.True);")
        {
            Packages = AppPackages.Reference("NUnit") + AppPackages.Reference("NUnit3TestAdapter"),
            Properties = "<EnableNUnitRunner>true</EnableNUnitRunner>",
        },
        // TUnit이 데려오는 코드 커버리지의 네이티브 파일을 뺀다(StubApps.NoExtensions와 같은 까닭).
        "TUnit" => new(name, "", "", "Test", "await Assert.That({1}).IsEqualTo({0});", "await Assert.That({0}).IsTrue();")
        {
            Packages = AppPackages.Reference("TUnit") + AppPackages.Reference("Microsoft.Testing.Extensions.CodeCoverage", "ExcludeAssets=\"native;build;analyzers\""),
        },
        "XUnit" => new(name, "using Xunit;", "", "Fact", "Assert.Equal({0}, {1});", "Assert.True({0});")
        {
            Packages = AppPackages.Reference("xunit.v3"),
        },
        _ => new("MSTest", "using Microsoft.VisualStudio.TestTools.UnitTesting;", "[TestClass]", "TestMethod", "Assert.AreEqual({0}, {1});", "Assert.IsTrue({0});")
        {
            Properties = StubApps.NoExtensions,
        },
    };

    public string AreEqual(string expected, string actual) => string.Format(CultureInfo.InvariantCulture, Equal, expected, actual);

    public string IsTrue(string condition) => string.Format(CultureInfo.InvariantCulture, True, condition);

    /// <summary>이 프레임워크의 테스트 프로젝트(csproj).</summary>
    public string Project(string items, string properties = "")
    {
        var project = TestProject(Packages + items, properties: Properties + properties);
        return Name == "MSTest"
            ? project
            : project.Replace(AppPackages.MSTestSdk, "Microsoft.NET.Sdk", StringComparison.Ordinal)
                .Replace("<Nullable>", "<OutputType>Exe</OutputType><IsTestProject>true</IsTestProject><Nullable>", StringComparison.Ordinal);
    }
}

/// <summary>stub 실행을 보는 테스트들이 앱을 만드는 데 함께 쓰는 글.</summary>
internal static class StubApps
{
    /// <summary>MSTest.Sdk의 기본 확장(코드 커버리지)을 뺀다. 여기서는 쓰지 않고, 출력 폴더마다 40MB를 더한다.</summary>
    public const string NoExtensions = "<TestingExtensionsProfile>None</TestingExtensionsProfile>";

    /// <summary>
    /// 화면 앞에 사람이 없는가. 제품이 제때 막지 못하면 Windows가 창을 띄우는 앱은 이때만 돌린다: 다른 컴퓨터가 들어올 수 있는 서버는 방화벽이 묻고, 잡지 않은 예외로 끝난 앱은 오류 창을 띄울 수 있다. Windows에서는 CI에서만 참이다.
    /// </summary>
    public static readonly bool Unattended = !OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("CI") is { Length: > 0 };

    /// <summary>앱이 쪽지를 남기는 폴더.</summary>
    public static string Telling(string root) => Path.Combine(root, "notes");

    /// <summary>
    /// 솔루션과, 그 앱들이 함께 쓰는 설정. 앱 이름이 <c>Weak</c>이면 프로젝트는 <c>tests/Weak.Tests</c>다. 앱마다 <see cref="Here"/>를 넣는다. <paramref name="others"/>는 앱이 참조하지 않지만 함께 빌드할 프로젝트의 경로다.
    /// </summary>
    public static void Solution(string root, string name, IEnumerable<string> apps, params string[] others)
    {
        Common(root);
        CacheOnly(root);
        Write(root, "Directory.Build.props", "<Project><PropertyGroup><SatelliteResourceLanguages>en</SatelliteResourceLanguages></PropertyGroup></Project>");
        // 패키지를 받은 프로젝트처럼 엔진의 빌드 파일을 들여온다. 프로젝트 파일에 적은 허락(ProofmarkStubFolders, ProofmarkStubHosts)은 이것이 읽는다.
        Write(root, "tests/Directory.Build.targets", $"""
            <Project>
              <Import Project="{Path.Combine(RepositoryRoot(), "src", "engine", "src", "build", "Proofmark.targets")}" />
            </Project>
            """);
        Write(root, name, $"""
            <Solution>
              {string.Join("\n  ", apps.Select(a => $"tests/{a}.Tests/{a}.Tests.csproj").Concat(others).Select(p => $"<Project Path=\"{p}\" />"))}
            </Solution>
            """);
        foreach (var app in apps) Here(root, app);
    }

    /// <summary>앱이 어디서 도는지 스스로 아는 코드와, 그것을 바깥에 알리는 쪽지.</summary>
    static void Here(string root, string app)
    {
        Write(root, $"tests/{app}.Tests/StubNote.cs", StubNotes.AppSource);
        Write(root, $"tests/{app}.Tests/Here.cs", $$"""
            using System.Diagnostics;

            internal static class Here
            {
                /// 빌드의 출력 폴더가 아닌 곳에서 도는가. 구현 실행은 늘 거기서 돈다.
                public static readonly bool Copy = Arrive();

                public static TimeSpan Age => DateTime.Now - Process.GetCurrentProcess().StartTime;

                [System.Runtime.CompilerServices.ModuleInitializer]
                internal static void Start() => _ = Copy;

                static bool Arrive()
                {
                    var copy = !AppContext.BaseDirectory.TrimEnd('/', '\\').EndsWith(Path.Combine("tests", "{{app}}.Tests", "bin", "Debug", "net11.0"), StringComparison.Ordinal);
                    StubNote.Leave(@"{{Telling(root)}}", $"{(copy ? "copy" : "build")}_{{app}}_{Environment.ProcessId}");
                    return copy;
                }
            }
            """);
    }
}
