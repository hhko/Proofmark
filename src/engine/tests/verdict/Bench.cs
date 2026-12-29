using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Proofmark.Cli;
using Proofmark.Cli.Tests;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// 판정 장비의 작업대. 사용자 저장소 하나를 흉내 낸다: 제품 코드(Built.Product)를 제품 어셈블리로, 그것을 검사하는 property(Built.Props)를
/// 그 어셈블리를 참조하는 테스트 어셈블리로 컴파일하고, 결과 폴더에 돌린 뒤 CLI의 판정을 받는다. 단언은 실제 MSTest의 Assert다.
/// #226(`ADR draft-evidence-by-rejection`): 증거는 거부다. proofmark test는 구현을 돌린 뒤 같은 세션에서 제품을 stub으로 바꿔 넣고 테스트를 다시 돌린다
/// (stub 실행). 작업대는 같은 테스트 빌드에 사람이 쓴 stub 제품을 실어 그 일을 흉내 내고(<see cref="RunStubs"/>), 엔진이 IL에서 만든 stub은
/// <see cref="Build.RunStubsInto"/>로 돌린다. red 기록 단계는 없다.
/// </summary>
internal static class Bench
{
    /// <summary>
    /// report와 proofmark test가 받는 옛 스위치(Q401). #226 뒤로는 받기만 하고 아무것도 쓰지 않는다(표준 오류에 그 스위치를 대는 줄 하나).
    /// 사용법 규칙(--retrofit은 --record와 함께, --record와 --no-gates는 함께 못 씀)은 그대로다.
    /// </summary>
    public const string Record = "--record";

    public const string SumId = "Sample.Verdict.Sum";
    public const string OtherId = "Sample.Verdict.Other";

    /// <summary>사람이 쓴 default stub: 기본값을 돌려준다. 덧셈 property의 단언이 거부한다.</summary>
    public const string Stub = "public static int Add(int a, int b) => 0;";

    /// <summary>사람이 쓴 negative stub: -1을 돌려준다.</summary>
    public const string Minus = "public static int Add(int a, int b) => -1;";

    /// <summary>구현.</summary>
    public const string Impl = "public static int Add(int a, int b) => a + b;";

    /// <summary>NotImplementedException을 던지는 stub. 단언이 거부한 것이 아니므로 거부로 세지 않는다.</summary>
    public const string Missing = "public static int Add(int a, int b) => throw new NotImplementedException();";

    /// <summary>덧셈 property의 본문. 문화권(tr-TR의 I/ı)과 문자열 안의 공백이 섞이도록 식별자 Items와 문자열 "I i"를 둔다.</summary>
    public const string SumBody = """
        d =>
            {
                var Items = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(Items + b, Product.Add(Items, b), "I i");
            }
        """;

    /// <summary>늘 통과하는 본문. 제품을 부르지 않으므로 어떤 stub도 거부하지 못한다.</summary>
    public const string PassingBody = "d => d.Draw(Gen.Int(0, 9))";

    /// <summary>[Proposition] 메서드 P{index} 하나. options는 Prop.Check의 둘째 인자 식이다.</summary>
    public static string Member(int index, string id, string body, string? options = null) =>
        $"    [Proposition(Id = {SymbolDisplay.FormatLiteral(id, quote: true)})]\n    public static void P{index}() => Prop.Check({body}{(options is null ? "" : ", " + options)});\n";

    /// <summary>
    /// 제품 코드의 파일. 제품은 테스트 어셈블리 밖의 어셈블리(Build.ProductAssembly)로 따로 컴파일한다. 사용자 저장소에서 제품이 테스트
    /// 프로젝트 밖에 있는 것과 같다. stub은 이 어셈블리만 바꾼다.
    /// </summary>
    public static (string Path, string Source)[] ProductFiles(string product) =>
        [("/repo/src/Product.cs", "namespace Built;\n\npublic static class Product\n{\n    " + product + "\n}\n")];

    /// <summary>사람이 쓴 stub 제품 <paramref name="product"/>의 어셈블리 바이트. <see cref="Build.RunStubInto"/>에 넣는다.</summary>
    public static byte[] StubImage(string product) => Build.Product(ProductFiles(product));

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

    /// <summary>테스트 프로젝트 폴더 하나. #226 뒤로 판정은 그 안의 무엇도 읽거나 쓰지 않는다.</summary>
    public static DirectoryInfo NewProject() => Directory.CreateTempSubdirectory("proofmark-project-");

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

    /// <summary>덧셈 제품의 사람 stub 묶음: 엔진 stub과 같은 이름의 default(0)와 negative(-1). <see cref="SumBody"/>는 둘 다 거부한다.</summary>
    public static readonly (string Name, string Product)[] AddStubs = [(EngineStubs.Default, Stub), (EngineStubs.Negative, Minus)];

    /// <summary>구현 단계: 빌드를 돌려 고른 property(없으면 전부)가 모두 통과하는지 확인한다.</summary>
    public static void Pass(Build build, DirectoryInfo results, IEnumerable<string>? which = null)
    {
        foreach (var (id, outcome) in build.RunInto(results.FullName, which))
            Assert.IsNull(outcome, $"Precondition: {id} passes on the implementation: {outcome}");
    }

    /// <summary>
    /// proofmark test가 구현을 돌린 뒤 하는 일을 사람 stub으로 흉내 낸다: stub 이름들을 이 빌드에 적고(<see cref="DeclareStubs"/>), stub마다 같은 세션에서
    /// 같은 테스트 빌드에 그 제품을 실어 돌린다. <paramref name="stubs"/>가 없으면 <see cref="AddStubs"/>다. stub 이름마다 결과를 돌려준다.
    /// </summary>
    public static Dictionary<string, Dictionary<string, Exception?>> RunStubs(Build build, DirectoryInfo results, (string Name, string Product)[]? stubs = null,
        IEnumerable<string>? which = null, int parallelism = 1)
    {
        stubs ??= AddStubs;
        DeclareStubs(results.FullName, build, [.. stubs.Select(s => s.Name)]);
        Dictionary<string, Dictionary<string, Exception?>> outcomes = [with(StringComparer.Ordinal)];
        foreach (var (name, product) in stubs)
            outcomes[name] = build.RunStubInto(results.FullName, name, StubImage(product), which, parallelism);
        return outcomes;
    }

    /// <summary>구현만 돌린 판정: 모두 통과하는지 확인하고 판정한다. 이 빌드에 stub을 적지 않았으므로 stub은 0개이고 증명되지 않는다.</summary>
    public static CliRun Green(Build build, DirectoryInfo results, DirectoryInfo project, params string[] flags)
    {
        Pass(build, results);
        return Report(results.FullName, project.FullName, flags);
    }

    /// <summary>proofmark test 한 번: 구현이 모두 통과하는지 확인하고, 같은 세션에 stub 실행(<see cref="RunStubs"/>)을 돌리고, 판정한다.</summary>
    public static CliRun Proved(Build build, DirectoryInfo results, DirectoryInfo project, (string Name, string Product)[]? stubs = null, params string[] flags)
    {
        Pass(build, results);
        RunStubs(build, results, stubs);
        return Report(results.FullName, project.FullName, flags);
    }

    extension(CliRun run)
    {
        /// <summary>리포트 항목의 stubs: (거부한 stub 수, 전체 stub 수). 필드가 없거나 모양이 다르면 실패한다.</summary>
        public (int Rejected, int Total) StubsOf(string id)
        {
            Assert.IsTrue(run.Entry(id).TryGetProperty("stubs", out var stubs), $"{id} has no \"stubs\" in the report:\n{run.Stdout}");
            CollectionAssert.AreEqual((string[])["rejected", "total"], stubs.EnumerateObject().Select(p => p.Name).ToArray(), run.Stdout);
            return (stubs.GetProperty("rejected").GetInt32(), stubs.GetProperty("total").GetInt32());
        }

        /// <summary>리포트 항목의 notRejected: 거부하지 못한 stub의 (이름, variant). 필드가 없으면 빈 목록이다.</summary>
        public List<(string Stub, string? Variant)> NotRejectedOf(string id) =>
            run.Entry(id).TryGetProperty("notRejected", out var names)
                ? [.. names.EnumerateArray().Select(n => (n.GetProperty("stub").GetString()!, n.TryGetProperty("variant", out var v) ? v.GetString() : null))]
                : [];

        /// <summary>리포트 항목의 필드 이름, 순서대로.</summary>
        public List<string> FieldsOf(string id) => [.. run.Entry(id).EnumerateObject().Select(p => p.Name)];
    }
}
