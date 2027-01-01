using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 사용자의 실행에서 돌지 않던 다른 패키지의 시작 코드(모듈 초기화)는 판정 때문에 돌지 않는다. 거기서 파일을 쓰는 패키지가 있으면 판정할 때마다 사용자의 파일이 바뀐다. 그 property를 고르지 않아도 되고, 골라서 시작 코드가 돌지 않게 해도 된다.
/// 패키지의 형식이 제품 메서드의 서명에만 있고 도는 코드에는 없으면 .NET은 시작 코드를 돌리지 않는다. 그 형식으로 제네릭을 만들면 돌린다. 답을 보는 코드(<see cref="Answers"/>)는 원래 코드에서, 빈 값을 만드는 코드(<see cref="EngineStubs"/>)는 틀린 코드에서 그렇게 할 수 있다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>제품이 참조하는 사용자의 다른 프로젝트도 패키지와 같다.</item>
/// <item>시작 코드가 계산만 하면 빼지 않는다. 돌려도 바깥이 바뀌지 않는다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunPackageStartTests
{
    const string Throws = "=> throw new ArgumentOutOfRangeException(nameof(x));";

    /// <summary>서명에만 있는 모양들: 제품의 멤버와 property의 본문. 어느 본문에도 그 형식을 가리키는 IL이 없고, 답을 보지 않는 원래 코드로 돌려 보면 시작 코드가 돌지 않는다.</summary>
    static readonly (string Name, string Members, string Body)[] Shapes =
    [
        ("an array", "public static Piece[]? Find(int x) => null;", "Assert.IsNull(Depot.Find(x));"),
        ("a class", "public static Crate? Find(int x) => null;", "Assert.IsNull(Depot.Find(x));"),
        ("an enum", "public static Kind Find(int x) => Kind.Large;", "Assert.IsTrue(Depot.Find(x) == Kind.Large);"),
        ("a collection", "public static IEnumerable<Piece>? Find(int x) => null;", "Assert.IsNull(Depot.Find(x));"),
        ("a task that is never returned", "public static Task<List<Piece>> Find(int x) " + Throws, "await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => Depot.Find(x));"),
        ("a nullable that is never returned", "public static Piece? Find(int x) " + Throws, "Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => { Depot.Find(x); });"),
        ("a place", "static Piece[]? kept; public static ref Piece[]? Find(int x) => ref kept;", "Assert.IsNull(Depot.Find(x));"),
        ("an out argument", "public static bool Find(int x, out List<Piece>? some) { some = null; return x > 0; }", "Assert.IsTrue(Depot.Find(x, out _));"),
        // 생성자는 틀리게 하지 않으므로, 테스트가 부르지 않는 메서드가 틀린 코드로 돈다.
        ("a method that only a constructor calls", "public sealed class Shelf { public bool IsEmpty { get; } = Find() is null; static List<Piece>? Find() => null; }", "Assert.IsTrue(new Depot.Shelf().IsEmpty);"),
        // 다른 제품의 시작 코드는 틀린 코드에서 비워지지만 원래 코드에서는 그대로다.
        ("a class of another product", "public static Models.Report? Find(int x) => null;", "Assert.IsNull(Depot.Find(x));"),
    ];

    const string Types = "public struct Piece { public int Size; } public enum Kind { Small, Large } public sealed class Crate { public int Size; }";

    /// <summary>모듈 초기화가 돌 때마다 부른 자리를 적은 파일을 하나 만드는 어셈블리.</summary>
    static byte[] Starting(string name, string types, string folder) => TestApps.Compile(name, $$"""
        namespace {{name}};

        {{types}}

        static class Start
        {
            [System.Runtime.CompilerServices.ModuleInitializer]
            internal static void Run() => System.IO.File.WriteAllText(System.IO.Path.Combine({{SymbolDisplay.FormatLiteral(folder, quote: true)}}, System.Guid.NewGuid().ToString("N")), System.Environment.StackTrace);
        }
        """);

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Asking_a_property_does_not_start_a_package_that_it_does_not_use()
    {
        var made = Directory.CreateTempSubdirectory("proofmark-package-start-");
        try
        {
            byte[] parts = Starting("Parts", Types, made.FullName), models = Starting("Models", "public sealed class Report { public int Total; }", made.FullName);
            (string Name, string Members, string Body)[] all = [.. Shapes, ("it uses the package", "public static Piece Find(int x) => default;", "_ = Depot.Find(x);")];
            var product = TestApps.Compile("Depots", "using System.Collections.Generic;\nusing Parts;\nnamespace Depots;\n" + string.Join("\n", all.Select((s, i) => $"public static class Depot{i} {{ {s.Members} }}")), [parts, models]);
            using var app = new FreshApp(TestFramework.MSTest, "using Depots;\nusing Parts;\n" + CodeOf(all.Select((s, i) => (s.Name, Check(s.Body.Replace("Depot.", $"Depot{i}.", StringComparison.Ordinal))))),
                added: [new("Parts", parts, IsProduct: false, IsPackage: true), new("Models", models, IsProduct: true), new("Depots", product, IsProduct: true)]);

            app.Judge(all[^1].Name);
            Assert.IsNotEmpty(made.GetFiles(), "Precondition: this test sees the package start.");
            foreach (var file in made.GetFiles()) file.Delete();

            string[] chosen = [.. app.With().Properties.Where(p => p.LeftOut is null).Select(p => p.Id!)];
            if (chosen.Length > 0) app.Judge(chosen);
            var started = made.GetFiles().Select(f => Regex.Match(File.ReadAllText(f.FullName), @"Depots\.Depot(\d+)")).GroupBy(m => m.Success ? all[int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)].Name : "?", StringComparer.Ordinal).Select(g => $"{g.Key}: in {g.Count()} of 3 processes");
            Assert.IsEmpty(started, "The package started, and it changes a file:\n" + string.Join("\n", started.Order(StringComparer.Ordinal)));
        }
        finally
        {
            made.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 시작 코드가 없는 패키지의 형식을 돌려주는 제품은 지금처럼 판정한다: 골라지고, 맞는 property가 거부하고, 늘 빈 값만 낸 메서드를 알린다.
    /// 패키지의 형식이 답이면 모두 빼거나 답을 보지 않는 것으로 위의 시험을 통과하면, 앞의 둘이나 마지막 하나가 떨어진다.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void A_package_without_a_start_changes_no_verdict()
    {
        var parts = TestApps.Compile("Parts", "namespace Parts;\n" + Types);
        var product = TestApps.Compile("Depots", """
            using System.Collections.Generic;
            using System.Linq;
            using Parts;

            namespace Depots;

            public static class Depot
            {
                public static List<Piece> Cut(int count) => [.. Enumerable.Range(1, count).Select(size => new Piece { Size = size })];

                public static Piece? Find(int size) => new Piece { Size = size };

                public static List<Piece> Lost(int count) => [];

                public static Piece? Missing(int size) => null;
            }
            """, [parts]);
        using var app = new FreshApp(TestFramework.MSTest, "using Depots;\n" + CodeOf(
            ("a list", Check("Assert.HasCount(x, Depot.Cut(x));")),
            ("b nullable", Check("Assert.AreEqual(x, Depot.Find(x)?.Size);")),
            ("c blank", Check("Assert.IsEmpty(Depot.Lost(x)); Assert.IsNull(Depot.Missing(x));"))),
            added: [new("Parts", parts, IsProduct: false, IsPackage: true), new("Depots", product, IsProduct: true)]);
        foreach (var property in app.With().Properties) Assert.IsNull(property.LeftOut, property.Id);
        var verdicts = app.Judge();
        AssertVerdict(verdicts, "a list", Expected.Rejected);
        AssertVerdict(verdicts, "b nullable", Expected.Rejected);
        CollectionAssert.AreEquivalent(new[] { ("Depots.Depot.Lost(int)", false), ("Depots.Depot.Missing(int)", false) }, verdicts.Single(v => v.Id == "c blank").Called.Select(c => (c.Name, c.GaveNonBlank)).ToArray());
    }

    /// <summary>시작 코드가 있다고 모두 빼지는 않는다. 코드는 컴파일만 하고 돌리지 않는다.</summary>
    [TestMethod]
    public void A_package_that_only_computes_does_not_leave_a_property_out()
    {
        var property = TestApps.Property(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Assert.IsNull(Store.Depot.Find(x));"),
            product: "namespace Store; public static class Depot { public static Acme.Piece[]? Find(int x) => null; }",
            package: "namespace Acme; public struct Piece { public int Size; } static class Start { static int ready; [System.Runtime.CompilerServices.ModuleInitializer] internal static void Run() => ready++; }");
        Assert.AreEqual(PropertyReach.Closed | PropertyReach.Direct, property.Reach & (PropertyReach.Closed | PropertyReach.Direct), $"This only computes, but it is left out: {property.Reach}.");
        Assert.IsNull(property.LeftOut);
    }
}
