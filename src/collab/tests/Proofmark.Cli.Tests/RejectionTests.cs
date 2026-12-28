using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226(`ADR draft-evidence-by-rejection`): 증거는 거부다. 구현에서 통과하고, 그 빌드의 엔진 stub을 모두 단언으로 거부한 property만 증명됨이다. 하나라도 통과하면
/// 증명 아님이고, 거부하지 못한 stub이 리포트에 이름으로 나온다. 단언이 아닌 실패(준비 코드의 예외, 없는 파일, 구현이 없어 던진 예외, 검사 0회, 취소, 다시
/// 실패하지 않은 실패)는 거부로 세지 않는다(#191). 대상 프레임워크처럼 빌드가 다르면 빌드마다 그 빌드의 stub으로 따로 판정한다(#203). 커밋한 red 기록은
/// 판정에 쓰지 않는다.
/// 여기서는 판정만 본다. stub 실행에는 사람이 쓴 stub을 넣어(<see cref="Build.RunStubInto"/>) IL 변환(<see cref="EngineStubsTests"/>)과 상관없이 판정 규칙을 잰다.
/// proofmark test가 하는 일(묶음을 적고 stub 실행을 돌림)은 <see cref="HarnessEntry.DeclareStubs"/>와 PROOFMARK_STUB이 대신한다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>리포트 항목의 "stubs"는 {"rejected": n, "total": m}이고, 관문을 켠 판정에서 통과한 항목에만 있다. total은 그 property를 통과시킨 빌드마다 적힌 묶음의 합이다.</item>
/// <item>"notRejected"는 거부하지 못한 stub마다 {"stub": 이름, "variant": 그 빌드의 표지, "reason": 까닭, "exception": threw일 때의 예외 형식}이고, stub, variant의 서수 순이다. 비면 없다.
/// 까닭은 stub에서 통과했으면 "passed", 단언 전에 예외로 끝났으면 "threw"이고, 다시 실패하지 않음, 검사 0회, 취소, 결과 없음은 그 둘이 아닌 다른 값이다.</item>
/// <item>stub 하나는 그 빌드, 이번 세션의 stub 실행 결과가 하나 이상 있고 모두 단언으로 다시 실패했을 때만 거부다. 결과가 없거나 하나라도 통과, 거부, 취소,
/// 끝나지 않음, 단언이 아닌 실패, 다시 실패하지 않은 실패면 거부가 아니다.</item>
/// <item>통과한 빌드 가운데 stub이 하나도 없는 빌드가 있으면 증명 아님이다(빈 묶음은 아무것도 거부하지 않았다).</item>
/// <item>stub 실행의 결과는 구현의 판정(failed, not-run 등)에 들지 않는다. 적지 않은 이름의 stub 실행과 다른 세션의 stub 실행은 세지 않는다.</item>
/// <item>report --project는 받지만 red 기록을 읽지도 쓰지도 않는다. --record와 --retrofit은 받지만 아무것도 쓰지 않고, 표준 오류에 그 스위치를 대는 한 줄을 쓴다.</item>
/// </list>
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RejectionTests
{
    const string Sum = "Sample.Rejection.Sum";
    const string NonNegative = "Sample.Rejection.NonNegative";
    const string Fails = "Sample.Rejection.Fails";
    const string Empty = "Sample.Rejection.Empty";

    const string SumBody = """
        d =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                var b = d.Draw(Gen.Int(1, 100));
                Assert.AreEqual(a + b, Product.Add(a, b));
            }
        """;

    /// <summary>0을 돌려주는 stub은 어기지 않고 -1을 돌려주는 stub만 어기는 property.</summary>
    const string NonNegativeBody = """
        d =>
            {
                var a = d.Draw(Gen.Int(0, 100));
                var b = d.Draw(Gen.Int(0, 100));
                Assert.IsTrue(Product.Add(a, b) >= 0);
            }
        """;

    const string Impl = "public static int Add(int a, int b) => a + b;\n    public static string Label(int a) => \"#\" + a;";
    const string Zero = "public static int Add(int a, int b) => 0;\n    public static string Label(int a) => null!;";
    const string Minus = "public static int Add(int a, int b) => -1;\n    public static string Label(int a) => null!;";

    static (string Path, string Source)[] ProductFiles(string members) =>
        [("/repo/src/Product.cs", "namespace Built;\n\npublic static class Product\n{\n    " + members + "\n}\n")];

    static byte[] Stub(string members) => Build.Product(ProductFiles(members));

    /// <summary>제품 어셈블리와 그것을 참조하는 테스트 어셈블리. property마다 (ID, 본문, async인가). async 본문은 (d, token) 람다이고 Hooks.Cancel.Token을 받는다.</summary>
    static Build Compile(string product, string assembly, params (string Id, string Body, bool Async)[] properties)
    {
        var source = new StringBuilder("using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Built;\n\n")
            .AppendLine("public static class Hooks")
            .AppendLine("{")
            .AppendLine("    public static int Cases;")
            .AppendLine("    public static System.Threading.CancellationTokenSource Cancel = new();")
            .AppendLine("}")
            .AppendLine("public static class Props")
            .AppendLine("{");
        for (var i = 0; i < properties.Length; i++)
        {
            var (id, body, async) = properties[i];
            source.Append("    [Proposition(Id = ").Append(SymbolDisplay.FormatLiteral(id, quote: true)).AppendLine(")]");
            source.AppendLine(async
                ? $"    public static async Task P{i}() => await Prop.CheckAsync({body}, null, Hooks.Cancel.Token);"
                : $"    public static void P{i}() => Prop.Check({body});");
        }

        source.AppendLine("}");
        return Build.FromSource([(Sample.DefaultPath, source.ToString())], [.. properties.Select(p => p.Id)], assembly, product: ProductFiles(product));
    }

    static Build Compile(params (string Id, string Body)[] properties) => Compile(Impl, "Rejection.Tests", [.. properties.Select(p => (p.Id, p.Body, false))]);

    /// <summary>구현을 돌리고, default(Zero)와 negative(Minus)를 적고 stub 실행으로 돌린 뒤 판정한다. proofmark test 한 번과 같다.</summary>
    static CliRun Judged(Build impl, string results, string zero = Zero, string minus = Minus)
    {
        impl.RunInto(results);
        DeclareStubs(results, impl, EngineStubs.Default, EngineStubs.Negative);
        impl.RunStubInto(results, EngineStubs.Default, Stub(zero));
        impl.RunStubInto(results, EngineStubs.Negative, Stub(minus));
        return Report(results);
    }

    /// <summary>
    /// 전제: 그 세션의 stub 실행 <paramref name="stub"/>이 property <paramref name="id"/>의 결과를 하나 남겼고, 그 결과는 단언의 실패다(<paramref name="passed"/>면 통과다).
    /// 세지 않아야 할 실행이 정말 있었는지 본다. 실행이 아무것도 남기지 않으면 "세지 않았다"는 저절로 참이다. 판정하기 전에 부른다.
    /// </summary>
    static void AssertStubRunLeft(string results, string id, string stub, bool passed = false, string? session = null)
    {
        session ??= SessionOf(results);
        var all = StubResults(results);
        var found = 0;
        foreach (var root in all)
        {
            if (Text(root, "id") != id || Text(root, "stub") != stub || Text(root, "session") != session) continue;
            var refuted = Text(root, "outcome") == "failed" && root.TryGetProperty("assertion", out var assertion) && assertion.ValueKind == System.Text.Json.JsonValueKind.True;
            if (passed ? Text(root, "outcome") == "passed" : refuted) found++;
        }

        Assert.AreEqual(1, found, $"Precondition: the run of stub \"{stub}\" in session {session} left one result where {id} {(passed ? "passes" : "is refuted by an assertion")}.\n{string.Join("\n", all)}");

        static string? Text(System.Text.Json.JsonElement root, string name) => root.TryGetProperty(name, out var value) ? value.GetString() : null;
    }

    static void InFolder(Action<string> action)
    {
        var results = NewDirectory();
        try
        {
            action(results.FullName);
        }
        finally
        {
            Delete(results);
        }
    }

    /// <summary>리포트 항목의 stubs: (거부한 수, 전체 수). 없으면 실패한다.</summary>
    internal static (int Rejected, int Total) Counts(CliRun run, string id)
    {
        Assert.IsTrue(run.Entry(id).TryGetProperty("stubs", out var stubs), $"{id} has no \"stubs\" in the report:\n{run.Stdout}");
        CollectionAssert.AreEqual((string[])["rejected", "total"], stubs.EnumerateObject().Select(p => p.Name).ToArray(), run.Stdout);
        return (stubs.GetProperty("rejected").GetInt32(), stubs.GetProperty("total").GetInt32());
    }

    /// <summary>리포트 항목의 notRejected: (stub, variant) 목록. 없으면 빈 목록이다.</summary>
    internal static List<(string Stub, string? Variant)> NotRejected(CliRun run, string id) =>
        run.Entry(id).TryGetProperty("notRejected", out var names)
            ? [.. names.EnumerateArray().Select(n => (n.GetProperty("stub").GetString()!, n.TryGetProperty("variant", out var v) ? v.GetString() : null))]
            : [];

    /// <summary>
    /// 리포트 항목의 notRejected: (stub, reason, exception) 목록. reason은 "passed"(stub에서 통과)나 "threw"(단언 전에 예외로 끝남) 등이고, exception은 threw일 때의
    /// 예외 형식 이름이다. 항목의 필드 순서는 stub, variant, reason, exception이다(초안 밖 가정).
    /// </summary>
    internal static List<(string Stub, string? Reason, string? Exception)> Reasons(CliRun run, string id)
    {
        if (!run.Entry(id).TryGetProperty("notRejected", out var names)) return [];
        List<(string, string?, string?)> reasons = [];
        foreach (var name in names.EnumerateArray())
        {
            string[] order = ["stub", "variant", "reason", "exception"];
            var fields = name.EnumerateObject().Select(p => p.Name).ToArray();
            CollectionAssert.AreEqual(order.Where(fields.Contains).ToArray(), fields, $"Fields of a notRejected item are in the order {string.Join(", ", order)}:\n{run.Stdout}");
            reasons.Add((name.GetProperty("stub").GetString()!, name.TryGetProperty("reason", out var reason) ? reason.GetString() : null,
                name.TryGetProperty("exception", out var exception) ? exception.GetString() : null));
        }

        return reasons;
    }

    /// <summary>표준 오류에서 그 property가 그 stub을 거부하지 못했다고 알리는 한 줄. 문구 전체가 아니라 property ID와 stub 이름으로 찾는다.</summary>
    internal static string ExplainLine(CliRun run, string id, string stub)
    {
        var lines = run.Stderr.Split('\n').Where(l => l.Contains(id, StringComparison.Ordinal) && l.Contains($"did not reject stub \"{stub}\"", StringComparison.Ordinal)).ToList();
        Assert.HasCount(1, lines, $"One line tells why {id} did not reject stub \"{stub}\":\n{run.Stderr}");
        return lines[0];
    }

    /// <summary>stub에서 통과해 거부하지 못한 까닭: 리포트는 "passed"이고 예외가 없다. 표준 오류는 "it passed there"라고 하고 예외를 말하지 않는다.</summary>
    internal static void AssertPassedThere(CliRun run, string id, string stub)
    {
        CollectionAssert.Contains(Reasons(run, id), (stub, (string?)"passed", (string?)null), $"{id} on {stub}:\n{run.Stdout}");
        var line = ExplainLine(run, id, stub);
        StringAssert.Contains(line, "it passed there", line);
        Assert.DoesNotContain("before an assertion refuted it", line, line);
    }

    /// <summary>제품을 부르지 않아 거부하지 못한 까닭(Q579): 리포트는 "not-called"이고 예외가 없다. 표준 오류도 한 줄로 알린다. 그 줄의 말은 고정하지 않는다.</summary>
    internal static void AssertNotCalledThere(CliRun run, string id, string stub)
    {
        CollectionAssert.Contains(Reasons(run, id), (stub, (string?)"not-called", (string?)null), $"{id} on {stub}:\n{run.Stdout}");
        _ = ExplainLine(run, id, stub);
    }

    /// <summary>
    /// 읽으려던 파일이 stub 실행에 없어 거부하지 못한 까닭: 리포트는 "blocked"이고 attempt에 <paramref name="file"/>이 있다. allow는 그 파일이 든 폴더를 허락하는 설정이다. <paramref name="folder"/>는 그 폴더의
    /// 경로 끝이고, null이면 allow가 없다: 허락해도 넣어 주지 않는 파일이다. 표준 오류의 한 줄도 같은 것을 말한다.
    /// </summary>
    internal static void AssertMissesFileThere(CliRun run, string id, string stub, string file, string? folder)
    {
        var told = $"{id} on {stub}:\n{run.Entry(id).GetRawText()}";
        var line = ExplainLine(run, id, stub);
        var item = run.Entry(id).GetProperty("notRejected").EnumerateArray().Single(n => n.GetProperty("stub").GetString() == stub);

        Assert.AreEqual("blocked", Text("reason"), told);
        Assert.Contains(file, Text("attempt") ?? "", told);
        Assert.Contains(file, line, line);
        if (folder is null)
        {
            Assert.IsNull(Text("allow"), told);
            Assert.DoesNotContain("ProofmarkStubFolders", line, line);
            return;
        }

        var allow = Text("allow") ?? "";
        Assert.StartsWith("ProofmarkStubFolders=", allow, told);
        Assert.EndsWith(folder, allow, told);
        Assert.Contains(allow["ProofmarkStubFolders=".Length..], line, line);

        string? Text(string name) => item.TryGetProperty(name, out var value) ? value.GetString() : null;
    }

    /// <summary>단언 전에 예외로 끝나 거부하지 못한 까닭: 리포트는 "threw"와 예외 형식이다. 표준 오류는 "it ended with 형식 before an assertion refuted it"이라고 한다.</summary>
    internal static void AssertThrewThere(CliRun run, string id, string stub, string exception)
    {
        CollectionAssert.Contains(Reasons(run, id), (stub, (string?)"threw", (string?)exception), $"{id} on {stub}:\n{run.Stdout}");
        var line = ExplainLine(run, id, stub);
        StringAssert.Contains(line, $"it ended with {exception} before an assertion refuted it", line);
        Assert.DoesNotContain("it passed there", line, line);
    }

    // ---- 1. 모두 거부해야 증명됨 ----

    /// <summary>stub 둘을 모두 단언으로 거부하고 구현에서 통과하면 증명됨이고 0이다. 리포트는 2개 가운데 2개를 거부했다고 싣고, 거부하지 못한 stub이 없다.</summary>
    [TestMethod]
    public void Property_that_rejects_every_stub_by_an_assertion_is_proven() => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody));

        var run = Judged(impl, results);

        Assert.AreEqual(Proven, run.Verdict(Sum), run.Stdout + run.Stderr);
        Assert.AreEqual((2, 2), Counts(run, Sum));
        Assert.IsEmpty(NotRejected(run, Sum), run.Stdout);
        Assert.IsFalse(run.Entry(Sum).TryGetProperty("notRejected", out _), "An empty notRejected is left out.\n" + run.Stdout);
        Assert.AreEqual(0, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 하나라도 통과한 stub이 있으면 증명 아님(2)이다. 0을 돌려주는 stub에서 "합은 음수가 아니다"는 참이라 거부하지 못한다. 사람은 -1 stub을 골랐겠지만 엔진은
    /// 두 stub을 모두 요구하므로, 다른 경우가 리포트에 이름으로 나온다: 거부하지 못한 stub과 그 빌드의 표지. 같은 빌드의 다른 property는 제 판정을 받는다.
    /// </summary>
    [TestMethod]
    public void Stub_that_passes_leaves_the_property_not_proven_and_is_named() => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody), (NonNegative, NonNegativeBody));

        var run = Judged(impl, results);

        Assert.AreEqual(NotProven, run.Verdict(NonNegative), run.Stdout + run.Stderr);
        Assert.AreEqual((1, 2), Counts(run, NonNegative));
        CollectionAssert.AreEqual(new[] { (EngineStubs.Default, (string?)VariantOf(results, impl)) }, NotRejected(run, NonNegative), run.Stdout);
        AssertPassedThere(run, NonNegative, EngineStubs.Default);
        Assert.AreEqual(Proven, run.Verdict(Sum), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// 원래 코드와 견주지 않은 실패는 거부로 세지 않는다(Q584). 이 파일의 다른 테스트가 보는 거부는 작업대가 제 stub을 믿으라고 말한 덕분이다(<see cref="OnStub"/>). 그 말이 없으면 단언으로 실패해도 까닭은 견주지 않음이다.
    /// </summary>
    [TestMethod]
    public void Failure_that_nobody_compared_with_the_original_is_not_counted() => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody));
        impl.RunInto(results);
        DeclareStubs(results, impl, EngineStubs.Default, EngineStubs.Negative);
        impl.RunStubInto(results, EngineStubs.Default, Stub(Zero), trusted: false);
        AssertStubRunLeft(results, Sum, EngineStubs.Default);
        impl.RunStubInto(results, EngineStubs.Negative, Stub(Minus));

        var run = Report(results);

        Assert.AreEqual(NotProven, run.Verdict(Sum), run.Stdout + run.Stderr);
        Assert.AreEqual((1, 2), Counts(run, Sum));
        CollectionAssert.AreEqual(new[] { (EngineStubs.Default, (string?)"not-compared") }, Reasons(run, Sum).Select(r => (r.Stub, r.Reason)).ToArray(), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>적힌 stub인데 stub 실행의 결과가 없으면(돌지 않았거나 결과를 남기기 전에 죽었다) 거부하지 못한 것이다. 결과가 사라졌다고 묶음이 작아지지 않는다.</summary>
    [TestMethod]
    public void Declared_stub_without_a_run_is_not_rejected() => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody));
        impl.RunInto(results);
        DeclareStubs(results, impl, EngineStubs.Default, EngineStubs.Negative);
        impl.RunStubInto(results, EngineStubs.Default, Stub(Zero));

        var run = Report(results);

        Assert.AreEqual(NotProven, run.Verdict(Sum), run.Stdout + run.Stderr);
        Assert.AreEqual((1, 2), Counts(run, Sum));
        CollectionAssert.AreEqual(new[] { EngineStubs.Negative }, NotRejected(run, Sum).Select(n => n.Stub).ToArray(), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>
    /// stub이 하나도 없으면 증명 아님이다. "모두 거부했다"가 빈 묶음에서 참이 되면 아무것도 거부하지 않은 property가 증명된다. 묶음을 적지 않았을 때, 빈 묶음을
    /// 적었을 때, 적지 않은 이름의 stub 실행만 있을 때 모두 0개 가운데 0개다.
    /// </summary>
    [TestMethod]
    [DataRow("not declared")]
    [DataRow("declared empty")]
    [DataRow("only an undeclared stub ran")]
    public void Without_a_stub_nothing_is_proven(string how) => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody));
        impl.RunInto(results);
        if (how == "declared empty") DeclareStubs(results, impl);
        if (how == "only an undeclared stub ran")
        {
            impl.RunStubInto(results, EngineStubs.Default, Stub(Zero));
            AssertStubRunLeft(results, Sum, EngineStubs.Default);
        }

        var run = Report(results);

        Assert.AreEqual(NotProven, run.Verdict(Sum), how + "\n" + run.Stdout + run.Stderr);
        Assert.AreEqual((0, 0), Counts(run, Sum), how);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    // ---- 2. 단언이 아닌 실패는 거부가 아니다(#191) ----

    /// <summary>
    /// stub 실행에서 실패했지만 단언이 반증한 것이 아니면 거부로 세지 않는다. 그런 실패는 제품이 틀려서가 아니라 준비 코드나 환경 때문에 나며, 제품을 한 줄도
    /// 고치지 않아도 같은 실패가 난다(#191). stub(default 하나)에서 그렇게 실패한 property는 증명 아님이고, 구현의 판정은 통과 그대로다.
    /// </summary>
    [TestMethod]
    [DataRow("the stub throws")]
    [DataRow("the stub is not implemented")]
    [DataRow("setup reads a file that is not there")]
    [DataRow("setup throws on the stub value")]
    [DataRow("no case is checked")]
    [DataRow("the failure does not repeat")]
    [DataRow("the run is cancelled")]
    public void Failure_that_is_not_an_assertion_is_no_rejection(string how) => InFolder(results =>
    {
        var (stub, body, async) = how switch
        {
            "the stub throws" => ("public static int Add(int a, int b) => throw new InvalidOperationException(\"stub\");\n    public static string Label(int a) => \"\";", SumBody, false),
            "the stub is not implemented" => ("public static int Add(int a, int b) => throw new NotImplementedException();\n    public static string Label(int a) => \"\";", SumBody, false),
            "setup reads a file that is not there" => (Zero, """
                d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var sum = Product.Add(a, 1);
                        var prices = sum == a + 1 ? "" : System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "prices-that-are-not-there.txt"));
                        Assert.AreEqual(a + 1, sum, prices);
                    }
                """, false),
            "setup throws on the stub value" => (Zero, """
                d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        var number = int.Parse(Product.Label(a).TrimStart('#'), System.Globalization.CultureInfo.InvariantCulture);
                        Assert.AreEqual(a, number);
                    }
                """, false),
            "no case is checked" => (Zero, """
                d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100).Where(_ => Product.Add(1, 1) == 2));
                        Assert.AreEqual(a + 1, Product.Add(a, 1));
                    }
                """, false),
            "the failure does not repeat" => (Zero, """
                d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        if (Product.Add(1, 1) != 2 && Hooks.Cases++ == 0) Assert.Fail("only the first time");
                    }
                """, false),
            _ => (Zero, """
                async (d, token) =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        if (Product.Add(1, 1) != 2) Hooks.Cancel.Cancel();
                        token.ThrowIfCancellationRequested();
                        await Task.Yield();
                        Assert.AreEqual(a + 1, Product.Add(a, 1));
                    }
                """, true),
        };
        using var impl = Compile(Impl, "Rejection.Tests", (Sum, body, async));
        Assert.IsNull(impl.RunInto(results)[Sum], $"Precondition: {how}: the implementation passes.");
        DeclareStubs(results, impl, EngineStubs.Default);
        Assert.IsNotNull(impl.RunStubInto(results, EngineStubs.Default, Stub(stub))[Sum], $"Precondition: {how}: the stub run does not pass.");

        var run = Report(results);

        Assert.AreEqual(NotProven, run.Verdict(Sum), how + "\n" + run.Stdout + run.Stderr);
        Assert.AreEqual((0, 1), Counts(run, Sum), how);
        CollectionAssert.AreEqual(new[] { EngineStubs.Default }, NotRejected(run, Sum).Select(n => n.Stub).ToArray(), how);
        var thrown = how switch
        {
            "the stub throws" => typeof(InvalidOperationException).FullName,
            "the stub is not implemented" => typeof(NotImplementedException).FullName,
            "setup reads a file that is not there" => typeof(FileNotFoundException).FullName,
            "setup throws on the stub value" => typeof(NullReferenceException).FullName,
            _ => null,
        };
        if (thrown is not null) AssertThrewThere(run, Sum, EngineStubs.Default, thrown);
        else Assert.IsFalse(Reasons(run, Sum).Any(r => r.Reason is "passed" or "threw"), $"{how}: neither passed nor threw.\n{run.Stdout}");
        Assert.AreEqual(2, run.ExitCode, how + "\n" + run.Stderr);
    });

    /// <summary>
    /// stub 실행의 실패는 구현의 실패가 아니다. 판정은 증명됨이고, 항목에 stub 실행의 반례, 예외, 재현 토큰이 없다. 요약 줄의 실패 수도 0이다. stub 실행만 불러온
    /// 어셈블리나 돌지 않은 property가 리포트에 더 나오지도 않는다.
    /// </summary>
    [TestMethod]
    public void Stub_run_failures_are_not_failures_of_the_implementation() => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody));

        var run = Judged(impl, results);

        Assert.AreEqual(Proven, run.Verdict(Sum), run.Stdout + run.Stderr);
        CollectionAssert.AreEqual(new[] { Sum }, run.Ids, run.Stdout);
        foreach (var field in (string[])["counterexample", "exception", "replay", "signature", "seed", "reproduced"])
            Assert.IsFalse(run.Entry(Sum).TryGetProperty(field, out _), $"The entry shows {field} from a stub run:\n{run.Stdout}");
        StringAssert.Contains(run.Stderr, " 0 failed", run.Stderr);
    });

    /// <summary>
    /// 같은 stub의 실행이 둘이고 하나는 실패, 하나는 통과하면(재시도, 두 프로세스) 거부가 아니다. 어느 쪽이 먼저 썼는지는 판정을 바꾸지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Stub_that_fails_once_and_passes_once_is_not_rejected(bool passFirst) => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody));
        impl.RunInto(results);
        DeclareStubs(results, impl, EngineStubs.Default);
        foreach (var product in passFirst ? (string[])[Impl, Zero] : [Zero, Impl]) impl.RunStubInto(results, EngineStubs.Default, Stub(product));
        AssertStubRunLeft(results, Sum, EngineStubs.Default);
        AssertStubRunLeft(results, Sum, EngineStubs.Default, passed: true);

        var run = Report(results);

        Assert.AreEqual(NotProven, run.Verdict(Sum), run.Stdout + run.Stderr);
        Assert.AreEqual((0, 1), Counts(run, Sum));
    });

    /// <summary>다른 세션의 stub 실행은 이번 판정의 거부가 아니다(Q439). 적지 않은 이름의 stub 실행은 전체 수에도, 거부 수에도 들지 않는다.</summary>
    [TestMethod]
    public void Only_declared_stubs_of_this_session_count() => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody));
        impl.RunInto(results);
        DeclareStubs(results, impl, EngineStubs.Default, EngineStubs.Negative);
        impl.RunStubInto(results, EngineStubs.Default, Stub(Zero));
        WithVariable(SessionVariable, "another-session", () => impl.RunStubInto(results, EngineStubs.Negative, Stub(Minus)));
        impl.RunStubInto(results, "extra", Stub(Minus));
        AssertStubRunLeft(results, Sum, EngineStubs.Negative, session: "another-session");
        AssertStubRunLeft(results, Sum, "extra");

        var run = Report(results);

        Assert.AreEqual(NotProven, run.Verdict(Sum), run.Stdout + run.Stderr);
        Assert.AreEqual((1, 2), Counts(run, Sum), "The other session's run and the undeclared stub do not count.");
        CollectionAssert.AreEqual(new[] { EngineStubs.Negative }, NotRejected(run, Sum).Select(n => n.Stub).ToArray(), run.Stdout);
    });

    // ---- 3. 빌드마다 그 빌드의 stub으로(#203) ----

    /// <summary>
    /// 이름이 같은 두 빌드(대상 프레임워크 둘)의 property 본문이 다르다. 한 빌드는 stub을 거부하고 다른 빌드는 거부하지 못하면 증명 아님이고, 거부하지 못한 쪽의
    /// 표지가 리포트에 나온다. 둘 다 거부하면 증명됨이고 전체 수는 두 빌드의 합이다. 한 빌드의 거부가 다른 빌드를 증명하지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Each_build_is_judged_with_its_own_stubs(bool bothReject) => InFolder(results =>
    {
        const string Weak = """
            d =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    var b = d.Draw(Gen.Int(1, 100));
                    Assert.IsTrue(Product.Add(a, b) <= 200);
                }
            """;
        using var net = Compile(Impl, "Calc.Tests", (Sum, SumBody, false));
        using var windows = Compile(Impl, "Calc.Tests", (Sum, bothReject ? SumBody.Replace("Gen.Int(1, 100)", "Gen.Int(1, 99)", StringComparison.Ordinal) : Weak, false));
        foreach (var build in (Build[])[net, windows])
        {
            build.RunInto(results);
            DeclareStubs(results, build, EngineStubs.Default, EngineStubs.Negative);
            build.RunStubInto(results, EngineStubs.Default, Stub(Zero));
            build.RunStubInto(results, EngineStubs.Negative, Stub(Minus));
        }

        var run = Report(results);

        Assert.AreEqual(bothReject ? Proven : NotProven, run.Verdict(Sum), run.Stdout + run.Stderr);
        Assert.AreEqual(bothReject ? (4, 4) : (2, 4), Counts(run, Sum));
        if (!bothReject)
        {
            var variant = VariantOf(results, windows);
            Assert.AreNotEqual(VariantOf(results, net), variant, "Precondition: the two builds have their own variants.");
            CollectionAssert.AreEqual(new[] { (EngineStubs.Default, (string?)variant), (EngineStubs.Negative, (string?)variant) }, NotRejected(run, Sum), run.Stdout);
        }
    });

    /// <summary>두 빌드가 통과했는데 한 빌드에만 stub 묶음이 있으면 다른 빌드는 아무것도 거부하지 않았으므로 증명 아님이다. 거부 수가 전체 수와 같아도 그렇다.</summary>
    [TestMethod]
    public void Build_without_stubs_is_not_proven_by_another_build() => InFolder(results =>
    {
        using var net = Compile(Impl, "Calc.Tests", (Sum, SumBody, false));
        using var windows = Compile(Impl, "Calc.Tests", (Sum, SumBody.Replace("Gen.Int(1, 100)", "Gen.Int(1, 99)", StringComparison.Ordinal), false));
        net.RunInto(results);
        windows.RunInto(results);
        DeclareStubs(results, net, EngineStubs.Default);
        net.RunStubInto(results, EngineStubs.Default, Stub(Zero));

        var run = Report(results);

        Assert.AreEqual((1, 1), Counts(run, Sum), "Precondition: the build with a stub rejected it.\n" + run.Stdout);
        Assert.AreEqual(NotProven, run.Verdict(Sum), run.Stdout + run.Stderr);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    // ---- 4. 결정성 ----

    /// <summary>
    /// 같은 결과는 같은 리포트다: stub 실행의 순서, 병렬 정도, 문화권(tr-TR, ko-KR, 고정)이 달라도 바이트가 같다. 거부하지 못한 stub의 이름과 표지도 글자 그대로다.
    /// </summary>
    [TestMethod]
    public void Report_is_the_same_in_any_order_culture_and_parallelism()
    {
        using var impl = Compile((Sum, SumBody), (NonNegative, NonNegativeBody), ("Sample.Rejection.주문+총액", SumBody));
        List<string> seen = [];
        foreach (var (culture, parallelism, reverse) in ((string, int, bool)[])[("en-US", 1, false), ("tr-TR", 4, true), ("ko-KR", 8, false), ("", 2, true)])
        {
            seen.Add(WithCulture(culture, () =>
            {
                var results = NewDirectory();
                try
                {
                    impl.RunInto(results.FullName, parallelism: parallelism, reverse: reverse);
                    DeclareStubs(results.FullName, impl, reverse ? (string[])[EngineStubs.Negative, EngineStubs.Default] : [EngineStubs.Default, EngineStubs.Negative]);
                    (string Name, string Product)[] stubs = [(EngineStubs.Default, Zero), (EngineStubs.Negative, Minus)];
                    foreach (var (name, product) in reverse ? Enumerable.Reverse(stubs) : stubs)
                        impl.RunStubInto(results.FullName, name, Stub(product), parallelism: parallelism, reverse: reverse);
                    return Report(results.FullName).Stdout;
                }
                finally
                {
                    Delete(results);
                }
            }));
        }

        foreach (var stdout in seen) Assert.AreEqual(seen[0], stdout);
        StringAssert.Contains(seen[0], "\"notRejected\"", seen[0]);
    }

    /// <summary>같은 빌드를 두 번 적어도 묶음은 하나다. 같은 이름이 겹치면 하나로 센다.</summary>
    [TestMethod]
    public void Declaring_the_same_stubs_twice_counts_them_once() => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody));
        impl.RunInto(results);
        DeclareStubs(results, impl, EngineStubs.Default, EngineStubs.Default);
        DeclareStubs(results, impl, EngineStubs.Default);
        impl.RunStubInto(results, EngineStubs.Default, Stub(Zero));

        var run = Report(results);

        Assert.AreEqual(Proven, run.Verdict(Sum), run.Stdout + run.Stderr);
        Assert.AreEqual((1, 1), Counts(run, Sum));
    });

    // ---- 5. 저장한 기록 없이 ----

    /// <summary>
    /// 커밋한 red 기록은 판정에 쓰지 않는다. stub을 거부하지 못한 property에 유효해 보이는 기록(형식, ID, 지금의 코드 해시, 재현 토큰)이 있어도 증명 아님이고,
    /// 기록이 없는 property도 stub을 모두 거부하면 증명됨이다. --record와 --retrofit을 주어도 판정은 같고 테스트 프로젝트 폴더는 바이트 하나 바뀌지 않는다.
    /// 표준 오류에 그 스위치를 대는 줄이 있다(아무것도 쓰지 않는다는 안내).
    /// </summary>
    [TestMethod]
    [DataRow("", DisplayName = "report --project")]
    [DataRow("--record", DisplayName = "report --project --record")]
    [DataRow("--record --retrofit", DisplayName = "report --project --record --retrofit")]
    public void Committed_red_records_neither_prove_nor_get_written(string switches) => InFolder(results =>
    {
        var flags = switches.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var project = Directory.CreateTempSubdirectory("proofmark-project-");
        try
        {
            using var impl = Compile((Sum, SumBody), (NonNegative, NonNegativeBody), (Fails, "d => { d.Draw(Gen.Int(0, 9)); Assert.Fail(\"refuted\"); }"));
            impl.RunInto(results);
            DeclareStubs(results, impl, EngineStubs.Default, EngineStubs.Negative);
            impl.RunStubInto(results, EngineStubs.Default, Stub(Zero));
            impl.RunStubInto(results, EngineStubs.Negative, Stub(Minus));
            var red = Path.Combine([project.FullName, .. ResultFormat.RedFolder]);
            Directory.CreateDirectory(red);
            File.WriteAllText(Path.Combine(red, ResultFormat.Stem(NonNegative) + ResultFormat.RedSuffix),
                $$"""{"format": 1, "id": "{{NonNegative}}", "codeHash": "{{CodeHashOf(results, NonNegative)}}", "replay": "pm1-planted"}""" + "\n");
            var before = Tree(project.FullName);

            var run = Report(results, project.FullName, flags);

            Assert.AreEqual(NotProven, run.Verdict(NonNegative), "A committed red record is not evidence.\n" + run.Stdout + run.Stderr);
            Assert.AreEqual(Proven, run.Verdict(Sum), "No red record is needed.\n" + run.Stdout + run.Stderr);
            Assert.AreEqual("failed", run.Verdict(Fails), run.Stdout);
            Assert.AreEqual(1, run.ExitCode, run.Stderr);
            CollectionAssert.AreEqual(before, Tree(project.FullName), "The report wrote into the test project.");
            foreach (var entry in run.Properties) Assert.IsFalse(entry.TryGetProperty("red", out _), "The report has no red field any more:\n" + run.Stdout);
            if (flags.Length > 0)
                Assert.IsTrue(run.Stderr.Split('\n').Any(line => line.Contains("--record", StringComparison.Ordinal)), "One line tells that --record writes nothing now.\n" + run.Stderr);
        }
        finally
        {
            Delete(project);
        }
    });

    static string CodeHashOf(string results, string id)
    {
        foreach (var file in Directory.EnumerateFiles(results, "*" + ResultFormat.ResultSuffix))
        {
            using var result = JsonDocument.Parse(File.ReadAllBytes(file));
            if (result.RootElement.GetProperty("id").GetString() == id && !result.RootElement.TryGetProperty("stub", out _) && result.RootElement.TryGetProperty("codeHash", out var hash))
                return hash.GetString()!;
        }

        throw new AssertFailedException($"No result of {id} with a code hash in {results}.");
    }

    /// <summary>폴더 아래 모든 파일의 상대 경로와 바이트, 경로의 서수 순.</summary>
    static List<string> Tree(string folder) =>
    [
        .. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(folder, path) + (File.Exists(path) ? "=" + Convert.ToHexString(File.ReadAllBytes(path)) : "/"))
            .Order(StringComparer.Ordinal),
    ];

    // ---- 6. 엔진이 stub 실행을 표시한다 ----

    /// <summary>
    /// PROOFMARK_STUB이 있는 실행의 결과(<see cref="StubResults"/>)와 ID 목록에는 "stub"이 받은 글자 그대로 있고, 없는 실행에는 멤버가 없다. 비었거나 공백뿐인 값은 stub 실행이 아니다.
    /// 테스트 빌드의 파일만 센다. 제품 어셈블리(Built.Product)도 Proofmark를 참조해 실행마다 제 ID 목록을 쓰기 때문이다(구현 에이전트의 이의).
    /// </summary>
    [TestMethod]
    public void Engine_marks_the_files_of_a_stub_run() => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody));
        impl.RunInto(results);
        impl.RunStubInto(results, "negative 주문 \"1\"", Stub(Minus));
        impl.RunStubInto(results, "  ", Stub(Minus));

        List<string?> resultStubs = [], listStubs = [];
        var lineStubs = StubResults(results).Where(line => line.GetProperty("build").GetString() == impl.Mvid.ToString()).Select(line => line.GetProperty("stub").GetString()).ToArray();
        foreach (var file in Directory.EnumerateFiles(results))
        {
            if (!file.EndsWith(ResultFormat.ResultSuffix, StringComparison.Ordinal) && !file.EndsWith(ResultFormat.ListSuffix, StringComparison.Ordinal)) continue;
            using var document = JsonDocument.Parse(File.ReadAllBytes(file));
            if (document.RootElement.GetProperty("build").GetString() != impl.Mvid.ToString()) continue;
            var stub = document.RootElement.TryGetProperty("stub", out var value) ? value.GetString() : null;
            (file.EndsWith(ResultFormat.ResultSuffix, StringComparison.Ordinal) ? resultStubs : listStubs).Add(stub);
        }

        CollectionAssert.AreEqual(new[] { "negative 주문 \"1\"" }, lineStubs, "Lines of stub runs: the stub run.");
        CollectionAssert.AreEqual(new string?[] { null, null }, resultStubs, "Result files: the implementation run, the blank stub run.");
        CollectionAssert.AreEquivalent(new string?[] { null, "negative 주문 \"1\"", null }, listStubs, "ID lists: one per run.");
    });

    // ---- 7. 다른 판정 경로 ----

    /// <summary>관문을 끄면 stub을 모두 거부해도 증명됨이 아니고 2다(Q403).</summary>
    [TestMethod]
    public void Gates_off_proves_nothing_even_when_every_stub_is_rejected() => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody));
        impl.RunInto(results);
        DeclareStubs(results, impl, EngineStubs.Default, EngineStubs.Negative);
        impl.RunStubInto(results, EngineStubs.Default, Stub(Zero));
        impl.RunStubInto(results, EngineStubs.Negative, Stub(Minus));

        var run = Judge("--results", results, "--session", SessionOf(results), "--no-gates");

        Assert.AreEqual(NotProven, run.Verdict(Sum), run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    });

    /// <summary>봉인한 세션을 report --session으로 다시 판정하면 같은 거부 수를 보이지만 증명됨이 아니다(Q507).</summary>
    [TestMethod]
    public void Judging_a_sealed_session_again_shows_the_counts_but_does_not_prove() => InFolder(results =>
    {
        using var impl = Compile((Sum, SumBody));
        impl.RunInto(results);
        DeclareStubs(results, impl, EngineStubs.Default, EngineStubs.Negative);
        impl.RunStubInto(results, EngineStubs.Default, Stub(Zero));
        impl.RunStubInto(results, EngineStubs.Negative, Stub(Minus));
        var session = SessionOf(results);
        Seal(results, session);

        var again = RunCli("report", "--results", results, "--session", session);

        Assert.AreEqual(NotProven, again.Verdict(Sum), again.Stdout + again.Stderr);
        Assert.AreEqual((2, 2), Counts(again, Sum));
        Assert.AreEqual(2, again.ExitCode, again.Stderr);
    });

    /// <summary>
    /// 검사 0회는 stub을 모두 거부해도 거부(1)다. 구현에서 증거가 없기 때문이다. Empty의 조건은 구현에서만 아무 값도 남기지 않으므로, stub에서는 단언까지 가서 실패한다.
    /// </summary>
    [TestMethod]
    public void Rejection_of_the_implementation_wins_over_rejected_stubs() => InFolder(results =>
    {
        using var impl = Compile((Empty, """
            d =>
                {
                    d.Draw(Gen.Int(0, 9).Where(_ => Product.Add(1, 1) != 2));
                    Assert.AreEqual(2, Product.Add(1, 1));
                }
            """), (Sum, SumBody));
        impl.RunInto(results);
        DeclareStubs(results, impl, EngineStubs.Default, EngineStubs.Negative);
        impl.RunStubInto(results, EngineStubs.Default, Stub(Zero));
        impl.RunStubInto(results, EngineStubs.Negative, Stub(Minus));
        AssertStubRunLeft(results, Empty, EngineStubs.Default);
        AssertStubRunLeft(results, Empty, EngineStubs.Negative);

        var run = Report(results);

        Assert.AreEqual(Rejected, run.Verdict(Empty), run.Stdout);
        Assert.AreEqual(Proven, run.Verdict(Sum), run.Stdout);
        Assert.AreEqual(1, run.ExitCode, run.Stderr);
    });
}
