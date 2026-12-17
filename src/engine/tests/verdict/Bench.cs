using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// 판정 장비의 작업대. 사용자 저장소 하나를 흉내 낸다: 제품 코드(Built.Product)를 제품 어셈블리로, 그것을 검사하는 property(Built.Props)를
/// 그 어셈블리를 참조하는 테스트 어셈블리로 컴파일하고, 결과 폴더에 돌린 뒤, 테스트 프로젝트 폴더를 주어 CLI의 report를 부른다. 제품만 바꾼
/// 두 빌드는 property 본문이 같으므로, red(구현 전의 stub) 다음 green(구현)을 그대로 재현한다. 단언은 실제 MSTest의 Assert다.
/// 초안 밖 가정(#52): red 기록은 테스트 프로젝트의 .proofmark/red/ 아래 property마다 JSON 파일 하나이고, 필드는 format, id, body(본문 해시),
/// replay(반증한 재현 토큰), retrofit(이미 있던 구현에 stub을 바꿔 넣어 얻었을 때만 true)이다. 해시 필드는 codeHash다(Q411).
/// </summary>
internal static class Bench
{
    /// <summary>
    /// red 기록을 쓰게 하는 report의 플래그(Q401). 없으면 report는 .proofmark/red/를 읽기만 한다. CI는 이 플래그 없이 부른다.
    /// 초안 밖 가정: --retrofit은 --record와 함께만 쓴다(쓰지 않는 실행에 표시할 기록이 없다). 따로 주면 사용법 오류다.
    /// </summary>
    public const string Record = "--record";

    public const string SumId = "Sample.Verdict.Sum";
    public const string OtherId = "Sample.Verdict.Other";

    /// <summary>구현 전의 stub: 기본값을 돌려준다(튜토리얼 3절). 단언이 반증하므로 red가 된다.</summary>
    public const string Stub = "public static int Add(int a, int b) => 0;";

    /// <summary>구현.</summary>
    public const string Impl = "public static int Add(int a, int b) => a + b;";

    /// <summary>NotImplementedException을 던지는 stub. 단언이 반증한 것이 아니므로 red가 아니다(`ADR draft-evidence-record`).</summary>
    public const string Missing = "public static int Add(int a, int b) => throw new NotImplementedException();";

    /// <summary>
    /// 덧셈 property의 본문. 식별자 Items와 문자열 "I i"는 문화권(tr-TR의 I/ı)과 문자열 안의 공백이 본문 해시에 스며드는지 보려고 둔다.
    /// </summary>
    public const string SumBody = """
        d =>
            {
                var Items = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(Items + b, Product.Add(Items, b), "I i");
            }
        """;

    /// <summary>늘 통과하는 본문.</summary>
    public const string PassingBody = "d => d.Draw(Gen.Int(0, 9))";

    /// <summary>[Proposition] 메서드 P{index} 하나. options는 Prop.Check의 둘째 인자 식이다.</summary>
    public static string Member(int index, string id, string body, string? options = null) =>
        $"    [Proposition(Id = {SymbolDisplay.FormatLiteral(id, quote: true)})]\n    public static void P{index}() => Prop.Check({body}{(options is null ? "" : ", " + options)});\n";

    /// <summary>
    /// 제품 코드의 파일. 제품은 테스트 어셈블리 밖의 어셈블리(Build.ProductAssembly)로 따로 컴파일한다. 사용자 저장소에서 제품이 테스트
    /// 프로젝트 밖에 있는 것과 같다. 본문 해시는 테스트 컴파일 안의 코드만 따라가므로(Q406), 제품을 stub에서 구현으로 바꿔도 red 기록은 남는다.
    /// </summary>
    public static (string Path, string Source)[] ProductFiles(string product) =>
        [("/repo/src/Product.cs", "namespace Built;\n\npublic static class Product\n{\n    " + product + "\n}\n")];

    /// <summary>테스트 어셈블리의 소스 하나: 손으로 쓴 property 멤버들(Built.Props)과 그 밖의 테스트 코드.</summary>
    public static string Props(string members, string extra = "") =>
        "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Built;\n\npublic static class Props\n{\n" + members + "}\n" + extra;

    /// <summary>제품 어셈블리와, 그것을 참조하는 테스트 어셈블리를 컴파일한다.</summary>
    public static Build Compile(string product, IEnumerable<(string Path, string Source)> tests, IReadOnlyList<string> propertyIds) =>
        Build.FromSource(tests, propertyIds, product: ProductFiles(product));

    /// <summary>제품 어셈블리와, Built.Props에 <paramref name="members"/>를 둔 테스트 파일 하나를 컴파일한다.</summary>
    public static Build Compile(string product, string members, params string[] propertyIds) =>
        Compile(product, [(Sample.DefaultPath, Props(members))], propertyIds);

    /// <summary>property마다 표준 멤버(P0, P1, ...)를 두고 컴파일한다.</summary>
    public static Build Of(string product, params (string Id, string Body)[] properties) =>
        Of(product, properties.Select(p => (p.Id, p.Body, (string?)null)).ToArray());

    public static Build Of(string product, (string Id, string Body, string? Options)[] properties)
    {
        var members = new StringBuilder();
        for (var i = 0; i < properties.Length; i++) members.Append(Member(i, properties[i].Id, properties[i].Body, properties[i].Options));
        return Compile(product, members.ToString(), [.. properties.Select(p => p.Id)]);
    }

    /// <summary>테스트 프로젝트 폴더 하나. red 기록은 그 안의 .proofmark/red/에 쓰인다.</summary>
    public static DirectoryInfo NewProject() => Directory.CreateTempSubdirectory("proofmark-project-");

    public static string RedFolder(DirectoryInfo project) => Path.Combine(project.FullName, ".proofmark", "red");

    /// <summary>red 기록 폴더의 모든 파일(하위 폴더 포함), 경로의 서수 순.</summary>
    public static List<FileInfo> RecordFiles(DirectoryInfo project)
    {
        var folder = new DirectoryInfo(RedFolder(project));
        return folder.Exists ? [.. folder.GetFiles("*", SearchOption.AllDirectories).OrderBy(f => f.FullName, StringComparer.Ordinal)] : [];
    }

    /// <summary>red 기록을 property ID로 찾는다. 한 ID에 파일이 둘 이상이면 실패한다.</summary>
    public static Dictionary<string, (FileInfo File, JsonElement Record)> Records(DirectoryInfo project)
    {
        Dictionary<string, (FileInfo, JsonElement)> found = [with(StringComparer.Ordinal)];
        foreach (var file in RecordFiles(project))
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
            var record = document.RootElement.Clone();
            var id = record.GetProperty("id").GetString()!;
            Assert.IsTrue(found.TryAdd(id, (file, record)), $"Two red records for {id}: {found.GetValueOrDefault(id).Item1?.Name} and {file.Name}");
        }

        return found;
    }

    /// <summary>property 하나의 red 기록. 없으면 실패한다.</summary>
    public static (FileInfo File, JsonElement Record) RecordOf(DirectoryInfo project, string id) =>
        Records(project).TryGetValue(id, out var found)
            ? found
            : throw new AssertFailedException($"No red record for {id} in {RedFolder(project)}: [{string.Join(", ", RecordFiles(project).Select(f => f.Name))}]");

    /// <summary>결과 폴더와 테스트 프로젝트 폴더 하나씩.</summary>
    public static void WithRepository(Action<DirectoryInfo, DirectoryInfo> action)
    {
        var results = NewDirectory();
        var project = NewProject();
        try
        {
            action(results, project);
        }
        finally
        {
            Delete(results);
            Delete(project);
        }
    }

    /// <summary>
    /// red 단계: stub 빌드를 돌려 실패를 확인하고, report --record로 red 기록을 쓴다. report는 실패가 있으므로 1이다.
    /// 돌린 property가 모두 실패했는지 확인하고, 각 실패를 돌려준다.
    /// </summary>
    public static Dictionary<string, PropertyFailedException> Red(Build build, DirectoryInfo results, DirectoryInfo project, params string[] flags)
    {
        var outcomes = build.RunInto(results.FullName);
        Dictionary<string, PropertyFailedException> failures = [with(StringComparer.Ordinal)];
        foreach (var (id, outcome) in outcomes)
            failures[id] = outcome as PropertyFailedException ?? throw new AssertFailedException($"Precondition: {id} fails before the implementation, but it gave {outcome?.ToString() ?? "a pass"}.");
        var run = Report(results.FullName, project.FullName, [Record, .. flags]);
        Assert.AreEqual(1, run.ExitCode, $"Precondition: the red run reports its failures.\n{run.Stdout}\n{run.Stderr}");
        return failures;
    }

    /// <summary>green 단계: 구현 빌드를 돌려 모두 통과하는지 확인하고 report를 받는다. CI처럼 기록을 읽기만 한다(플래그로 --record를 주지 않으면).</summary>
    public static CliRun Green(Build build, DirectoryInfo results, DirectoryInfo project, params string[] flags)
    {
        foreach (var (id, outcome) in build.RunInto(results.FullName))
            Assert.IsNull(outcome, $"Precondition: {id} passes after the implementation: {outcome}");
        return Report(results.FullName, project.FullName, flags);
    }

    extension(CliRun run)
    {
        /// <summary>리포트 항목의 red 필드. 없으면 null.</summary>
        public string? RedOf(string id) => run.Entry(id).TryGetProperty("red", out var red) ? red.GetString() : null;
    }

    /// <summary>파일 이름이 OS와 파일 시스템에 관계없이 쓸 수 있는가: ASCII 영숫자와 . _ -만, 점으로 시작하지 않음, 길이 상한.</summary>
    public static bool IsPortableName(string name) =>
        name.Length is > 0 and <= 128 && name[0] != '.' && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')
        && name.Split('.')[0].ToUpperInvariant() is not ("CON" or "PRN" or "AUX" or "NUL");
}
