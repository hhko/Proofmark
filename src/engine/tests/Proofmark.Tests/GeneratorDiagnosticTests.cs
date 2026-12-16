using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace Proofmark.Tests;

/// <summary>
/// 생성기가 빌드 오류로 막는 것들(PMG 계열). property ID가 하나의 메서드, 하나의 호출, 하나의 구체 형식에 묶여야
/// 회귀 기억과 red 기록이 다른 property를 가리키지 않는다(Q352, Q353, Q355, Q361, Q363). 규칙 번호는 Q364가 받아들였고,
/// PMG008은 테스트 에이전트가 더한 번호다.
/// </summary>
[TestClass]
public sealed partial class GeneratorDiagnosticTests
{
    /// <summary>Prop.Check나 Prop.CheckAsync를 [Proposition] 메서드 밖에서 부른다.</summary>
    const string CallOutsideProposition = "PMG001";

    /// <summary>[Proposition] 메서드 하나에서 진입점을 두 번 이상 부른다.</summary>
    const string SecondCall = "PMG002";

    /// <summary>[Proposition] 메서드가 진입점을 부르지 않는다. 증거 없는 통과다.</summary>
    const string NoCall = "PMG003";

    /// <summary>[Proposition]이 일반 메서드가 아닌 곳(로컬 함수, 람다, 명시적 인터페이스 구현, 속성·이벤트 접근자, 연산자, 종료자)에 붙었다.</summary>
    const string NotAMethod = "PMG004";

    /// <summary>[Proposition]이 여러 형식이 함께 쓰는 형식(추상, 제네릭, 이 컴파일에서 상속되는 클래스, 인터페이스)에 있다.</summary>
    const string SharedType = "PMG005";

    /// <summary>한 컴파일 안에서 두 property의 ID가 같다.</summary>
    const string DuplicateId = "PMG006";

    /// <summary>명시적 ID가 비었거나, 공백뿐이거나, 앞뒤에 공백이 있거나, 줄바꿈을 담았다.</summary>
    const string InvalidId = "PMG007";

    /// <summary>
    /// [Proposition] 안의 진입점 호출이 한 번 돌고 실패가 그대로 전해진다고 볼 수 없는 자리에 있다(Q365, Q366):
    /// 반복, 조건(if, switch 문과 식, ?:, ??), 람다, 로컬 함수 안이거나, catch가 있는 try의 본문이나 catch 블록 안이다.
    /// 기다리지 않거나 변수에 담은 CheckAsync도 실패를 보지 못하므로 여기에 든다.
    /// catch 없는 try/finally(본문과 finally 모두), using 블록, lock 블록, 맨 블록, 호출 뒤의 문장은 허용한다.
    /// </summary>
    const string NotTopLevel = "PMG008";

    /// <summary>컴파일러가 먼저 막는 곳: 특성의 AttributeUsage가 Method뿐이라 생성자와 속성 자체에는 붙일 수 없다.</summary>
    const string AttributeTargetMismatch = "CS0592";

    static readonly string[] AllRules = [CallOutsideProposition, SecondCall, NoCall, NotAMethod, SharedType, DuplicateId, InvalidId, NotTopLevel];

    static SampleBuild Build(string[] sources) => Sample.Compile(sources.Select((source, i) => ($"/repo/tests/File{i}.cs", source)));

    static string Props(string members, string head = "public class OrderProperties") => $$"""
        namespace Shop.Tests;

        {{head}}
        {
            {{members}}
        }
        """;

    public static IEnumerable<object[]> Errors() =>
    [
        // 진입점을 [Proposition] 밖에서 부름
        ["call in a plain method", CallOutsideProposition, "", (string[])[Props("public void Run() => Prop.Check(d => { });")]],
        ["call in a field initializer", CallOutsideProposition, "", (string[])[Props("static readonly Action Run = () => Prop.Check(d => { });")]],
        ["async call in a plain method", CallOutsideProposition, "", (string[])[Props("public async Task Run() => await Prop.CheckAsync((d, _) => Task.CompletedTask);")]],
        ["call in a local function of a plain method", CallOutsideProposition, "", (string[])[Props("public void Run() { Local(); void Local() => Prop.Check(d => { }); }")]],
        ["call in a lambda of a plain method", CallOutsideProposition, "", (string[])[Props("public void Run() { Action check = () => Prop.Check(d => { }); check(); }")]],

        // 한 property에서 두 번 부름
        ["two calls in sequence", SecondCall, "", (string[])[Props("[Proposition]\n    public void P() { Prop.Check(d => { }); Prop.Check(d => { }); }")]],
        ["Check and CheckAsync", SecondCall, "", (string[])[Props("[Proposition]\n    public async Task P() { Prop.Check(d => { }); await Prop.CheckAsync((d, _) => Task.CompletedTask); }")]],
        ["two calls with setup between", SecondCall, "", (string[])[Props("[Proposition]\n    public void P() { Prop.Check(d => { }); var options = new PropertyOptions { Examples = 5 }; Prop.Check(d => { }, options); }")]],

        // 부르지 않음
        ["empty body", NoCall, "", (string[])[Props("[Proposition]\n    public void P() { }")]],
        ["call only in a helper", NoCall, "", (string[])[Props("[Proposition]\n    public void P() => Helper();\n\n    static void Helper() => Prop.Check(d => { });")]],
        ["partial method whose implementation does not call", NoCall, "",
            (string[])[Props("[Proposition]\n    public partial void P();", "public partial class OrderProperties"), Props("public partial void P() { }", "public partial class OrderProperties")]],

        // 일반 메서드가 아닌 곳
        ["local function", NotAMethod, "", (string[])[Props("public void Outer() { P(); [Proposition] void P() => Prop.Check(d => { }); }")]],
        ["lambda", NotAMethod, "", (string[])[Props("public void Outer() { Action p = [Proposition] () => Prop.Check(d => { }); p(); }")]],
        ["explicit interface implementation", NotAMethod, "",
            (string[])["namespace Shop.Tests;\n\npublic interface IProperties { void P(); }\n\npublic class OrderProperties : IProperties\n{\n    [Proposition]\n    void IProperties.P() => Prop.Check(d => { });\n}\n"]],
        ["property accessor", NotAMethod, "", (string[])[Props("public int Count\n    {\n        [Proposition]\n        get { Prop.Check(d => { }); return 0; }\n    }")]],
        ["event accessor", NotAMethod, "", (string[])[Props("public event Action Changed\n    {\n        [Proposition]\n        add => Prop.Check(d => { });\n        remove { }\n    }")]],
        ["operator", NotAMethod, "", (string[])[Props("[Proposition]\n    public static OrderProperties operator +(OrderProperties a, OrderProperties b) { Prop.Check(d => { }); return a; }")]],
        ["conversion operator", NotAMethod, "", (string[])[Props("[Proposition]\n    public static implicit operator int(OrderProperties a) { Prop.Check(d => { }); return 0; }")]],
        ["finalizer", NotAMethod, "", (string[])[Props("[Proposition]\n    ~OrderProperties() => Prop.Check(d => { });")]],
        ["constructor", AttributeTargetMismatch, "", (string[])[Props("[Proposition]\n    public OrderProperties() => Prop.Check(d => { });")]],
        ["property", AttributeTargetMismatch, "", (string[])[Props("[Proposition]\n    public int Count => 0;")]],

        // 여러 형식이 함께 쓰는 형식
        ["abstract class", SharedType, "", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });", "public abstract class OrderProperties")]],
        ["generic class", SharedType, "", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });", "public class OrderProperties<T>")]],
        ["class nested in a generic class", SharedType, "",
            (string[])["namespace Shop.Tests;\n\npublic class Outer<T>\n{\n    public class OrderProperties\n    {\n        [Proposition]\n        public void P() => Prop.Check(d => { });\n    }\n}\n"]],
        ["class derived from in the same file", SharedType, "",
            (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });") + "\n\npublic sealed class CartProperties : OrderProperties { }\n"]],
        ["class derived from in another file", SharedType, "",
            (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });"), "namespace Shop.Carts;\n\npublic sealed class CartProperties : Shop.Tests.OrderProperties { }\n"]],
        ["interface default method", SharedType, "", (string[])[Props("[Proposition]\n    void P() => Prop.Check(d => { });", "public interface IOrderProperties")]],

        // 같은 ID
        ["explicit ID equal to a generated one", DuplicateId, "Shop.Tests.OrderProperties.P",
            (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });\n\n    [Proposition(Id = \"Shop.Tests.OrderProperties.P\")]\n    public void Q() => Prop.Check(d => { });")]],
        ["two explicit IDs in two files", DuplicateId, "orders.total",
            (string[])[Props("[Proposition(Id = \"orders.total\")]\n    public void P() => Prop.Check(d => { });"), Props("[Proposition(Id = \"orders.total\")]\n    public void P() => Prop.Check(d => { });", "public class CartProperties")]],
        ["explicit IDs equal through a constant", DuplicateId, "orders.total",
            (string[])[Props("const string Prefix = \"orders.\";\n\n    [Proposition(Id = Prefix + \"total\")]\n    public void P() => Prop.Check(d => { });\n\n    [Proposition(Id = \"orders.total\")]\n    public void Q() => Prop.Check(d => { });")]],
        ["explicit IDs that differ only by case", DuplicateId, "orders.total",
            (string[])[Props("[Proposition(Id = \"orders.total\")]\n    public void P() => Prop.Check(d => { });\n\n    [Proposition(Id = \"Orders.Total\")]\n    public void Q() => Prop.Check(d => { });")]],
        ["generated IDs that differ only by case", DuplicateId, "",
            (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });"), Props("[Proposition]\n    public void P() => Prop.Check(d => { });", "public class orderProperties")]],
        ["file-local classes of the same name in two files", DuplicateId, "Shop.Tests.OrderProperties.P",
            (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });", "file sealed class OrderProperties"), Props("[Proposition]\n    public void P() => Prop.Check(d => { });", "file sealed class OrderProperties")]],

        // 쓸 수 없는 명시적 ID
        ["empty ID", InvalidId, "", (string[])[Props("[Proposition(Id = \"\")]\n    public void P() => Prop.Check(d => { });")]],
        ["spaces only", InvalidId, "", (string[])[Props("[Proposition(Id = \"   \")]\n    public void P() => Prop.Check(d => { });")]],
        ["tab only", InvalidId, "", (string[])[Props("[Proposition(Id = \"\\t\")]\n    public void P() => Prop.Check(d => { });")]],
        ["line feed", InvalidId, "", (string[])[Props("[Proposition(Id = \"orders\\ntotal\")]\n    public void P() => Prop.Check(d => { });")]],
        ["carriage return and line feed", InvalidId, "", (string[])[Props("[Proposition(Id = \"orders\\r\\ntotal\")]\n    public void P() => Prop.Check(d => { });")]],
        ["carriage return", InvalidId, "", (string[])[Props("[Proposition(Id = \"orders\\rtotal\")]\n    public void P() => Prop.Check(d => { });")]],
        ["line separator", InvalidId, "", (string[])[Props("[Proposition(Id = \"orders\\u2028total\")]\n    public void P() => Prop.Check(d => { });")]],
        ["next line", InvalidId, "", (string[])[Props("[Proposition(Id = \"orders\\u0085total\")]\n    public void P() => Prop.Check(d => { });")]],
        ["leading space", InvalidId, "", (string[])[Props("[Proposition(Id = \" orders.total\")]\n    public void P() => Prop.Check(d => { });")]],
        ["trailing space", InvalidId, "", (string[])[Props("[Proposition(Id = \"orders.total \")]\n    public void P() => Prop.Check(d => { });")]],
        ["trailing tab", InvalidId, "", (string[])[Props("[Proposition(Id = \"orders.total\\t\")]\n    public void P() => Prop.Check(d => { });")]],
        ["line break from a constant", InvalidId, "", (string[])[Props("const string Bad = \"orders\\n\";\n\n    [Proposition(Id = Bad + \"total\")]\n    public void P() => Prop.Check(d => { });")]],

        // 한 번 돌고 실패가 그대로 전해진다고 볼 수 없는 자리
        ["inside a lambda", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() { Action run = () => Prop.Check(d => { }); run(); }")]],
        ["inside an async lambda", NotTopLevel, "", (string[])[Props("[Proposition]\n    public async Task P() => await Task.Run(async () => await Prop.CheckAsync((d, _) => Task.CompletedTask));")]],
        ["inside a local function", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() { Run(); void Run() => Prop.Check(d => { }); }")]],
        ["inside the body of another check", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => Prop.Check(e => { }));")]],
        ["inside an if", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P(bool run) { if (run) Prop.Check(d => { }); }")]],
        ["one call in each branch", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P(bool fast) { if (fast) Prop.Check(d => { }); else Prop.Check(d => { }, new PropertyOptions { Examples = 5 }); }")]],
        ["inside a switch statement", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P(int mode) { switch (mode) { case 0: Prop.Check(d => { }); break; } }")]],
        ["inside a switch expression", NotTopLevel, "", (string[])[Props("[Proposition]\n    public Task P(int mode) => mode switch { 0 => Prop.CheckAsync((d, _) => Task.CompletedTask), _ => Task.CompletedTask };")]],
        ["inside a conditional expression", NotTopLevel, "", (string[])[Props("[Proposition]\n    public Task P(bool run) => run ? Prop.CheckAsync((d, _) => Task.CompletedTask) : Task.CompletedTask;")]],
        ["inside a null-coalescing expression", NotTopLevel, "", (string[])[Props("[Proposition]\n    public Task P() => Prop.CheckAsync((d, _) => Task.CompletedTask) ?? Task.CompletedTask;")]],
        ["inside a for loop", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() { for (var i = 0; i < 2; i++) Prop.Check(d => { }); }")]],
        ["inside a foreach loop", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() { foreach (var examples in (int[])[5]) Prop.Check(d => { }, new PropertyOptions { Examples = examples }); }")]],
        ["inside a while loop", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() { var again = true; while (again) { again = false; Prop.Check(d => { }); } }")]],
        ["inside try/catch", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() { try { Prop.Check(d => { }); } catch (Exception) { } }")]],
        ["inside try/catch/finally", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() { try { Prop.Check(d => { }); } catch (InvalidOperationException) { throw; } finally { } }")]],
        ["inside a catch block", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() { try { _ = new object(); } catch (Exception) { Prop.Check(d => { }); } }")]],
        ["CheckAsync not awaited in an async method", NotTopLevel, "", (string[])[Props("[Proposition]\n    public async Task P() { _ = Prop.CheckAsync((d, _) => Task.CompletedTask); await Task.Yield(); }")]],
        ["CheckAsync dropped in a sync method", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() { Prop.CheckAsync((d, _) => Task.CompletedTask); }")]],
        ["CheckAsync stored and awaited later", NotTopLevel, "", (string[])[Props("[Proposition]\n    public async Task P() { var run = Prop.CheckAsync((d, _) => Task.CompletedTask); await run; }")]],

        // 기다려도 실패를 삼키는 설정. ConfigureAwaitOptions.SuppressThrowing은 실패한 작업을 성공처럼 끝내므로 증거 없는 통과가 된다(Q365, Q366).
        ["CheckAsync awaited with SuppressThrowing", NotTopLevel, "", (string[])[Props("[Proposition]\n    public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);")]],
        ["CheckAsync awaited with SuppressThrowing among other options", NotTopLevel, "", (string[])[Props("[Proposition]\n    public async Task P() { await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing); }")]],
        ["CheckAsync waited synchronously with SuppressThrowing", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() { Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult(); }")]],
    ];

    [TestMethod]
    [DynamicData(nameof(Errors))]
    public void Build_fails_with(string mistake, string rule, string mentions, string[] sources)
    {
        var build = Build(sources);

        var found = build.Diagnostics.Where(d => d.Id == rule).ToList();
        Assert.IsNotEmpty(found, $"{mistake}: expected {rule}, got:\n{string.Join("\n", build.Diagnostics)}");
        Assert.IsTrue(found.All(d => d.Severity == DiagnosticSeverity.Error), $"{mistake}: {string.Join("\n", found)}");
        if (mentions.Length > 0)
            Assert.IsTrue(found.Any(d => d.GetMessage(CultureInfo.InvariantCulture).Contains(mentions, StringComparison.Ordinal)), $"{mistake}: no {rule} names {mentions}:\n{string.Join("\n", found)}");
    }

    public static IEnumerable<object[]> Allowed() =>
    [
        ["one call", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });")]],
        ["one async call", (string[])[Props("[Proposition]\n    public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask);")]],
        ["task returned from the expression body", (string[])[Props("[Proposition]\n    public Task P() => Prop.CheckAsync((d, _) => Task.CompletedTask);")]],
        ["task returned from a block", (string[])[Props("[Proposition]\n    public Task P() { var options = new PropertyOptions(); return Prop.CheckAsync((d, _) => Task.CompletedTask, options); }")]],
        ["awaited with ConfigureAwait", (string[])[Props("[Proposition]\n    public async Task P() { await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(false); }")]],
        ["setup statements before the call", (string[])[Props("[Proposition]\n    public void P() { var options = new PropertyOptions { Examples = 5 }; options = options with { Seed = 3 }; Prop.Check(d => { }, options); }")]],
        ["using declaration before the call", (string[])[Props("[Proposition]\n    public void P() { using var stream = new System.IO.MemoryStream(); Prop.Check(d => { }); }")]],
        ["statements after the call", (string[])[Props("[Proposition]\n    public void P() { Prop.Check(d => { }); var checkedOnce = true; _ = checkedOnce; }")]],
        ["inside try/finally", (string[])[Props("[Proposition]\n    public void P() { try { Prop.Check(d => { }); } finally { _ = new object(); } }")]],
        ["inside a finally block", (string[])[Props("[Proposition]\n    public void P() { try { _ = new object(); } finally { Prop.Check(d => { }); } }")]],
        ["inside a using block", (string[])[Props("[Proposition]\n    public void P() { using (var stream = new System.IO.MemoryStream()) { Prop.Check(d => { }); } }")]],
        ["inside a lock", (string[])[Props("static readonly object Gate = new();\n\n    [Proposition]\n    public void P() { lock (Gate) { Prop.Check(d => { }); } }")]],
        ["inside a plain block", (string[])[Props("[Proposition]\n    public void P() { { Prop.Check(d => { }); } }")]],
        ["awaited with ConfigureAwaitOptions that keep failures", (string[])[Props("[Proposition]\n    public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);")]],
        ["CheckAsync waited synchronously", (string[])[Props("[Proposition]\n    public void P() { Prop.CheckAsync((d, _) => Task.CompletedTask).GetAwaiter().GetResult(); }")]],
        ["overloads with their own IDs", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });\n\n    [Proposition]\n    public void P(int x) => Prop.Check(d => { });")]],
        ["struct", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });", "public struct OrderProperties")]],
        ["static class", (string[])[Props("[Proposition]\n    public static void P() => Prop.Check(d => { });", "public static class OrderProperties")]],
        ["sealed class derived from another", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });", "public sealed class OrderProperties : Base") + "\n\npublic class Base { }\n"]],
        ["partial method", (string[])[Props("[Proposition]\n    public partial void P();", "public partial class OrderProperties"), Props("public partial void P() => Prop.Check(d => { });", "public partial class OrderProperties")]],
        ["IDs that differ from each other", (string[])[Props("[Proposition(Id = \"orders.total\")]\n    public void P() => Prop.Check(d => { });\n\n    [Proposition(Id = \"orders.count\")]\n    public void Q() => Prop.Check(d => { });")]],
        ["ID with inner spaces", (string[])[Props("[Proposition(Id = \"orders total\")]\n    public void P() => Prop.Check(d => { });")]],
    ];

    [TestMethod]
    [DynamicData(nameof(Allowed))]
    public void Build_succeeds_with(string usage, string[] sources)
    {
        var build = Build(sources);

        Assert.IsEmpty(build.Errors, $"{usage}:\n{string.Join("\n", build.Errors)}");
        Assert.IsEmpty(build.ProofmarkDiagnostics, $"{usage}:\n{string.Join("\n", build.ProofmarkDiagnostics)}");
    }

    /// <summary>규칙은 모두 오류이고 기본으로 켜져 있으며, 출시 전 목록(AnalyzerReleases.Unshipped.md)에 같은 순서로 있다. 옛 PMG001은 없다.</summary>
    [TestMethod]
    public void Rules_are_errors_listed_as_unshipped()
    {
        var descriptors = Sample.Descriptors().Where(d => d.Id.StartsWith("PMG", StringComparison.Ordinal)).ToList();
        CollectionAssert.AreEqual(AllRules, descriptors.Select(d => d.Id).ToList());
        foreach (var descriptor in descriptors)
        {
            Assert.AreEqual(DiagnosticSeverity.Error, descriptor.DefaultSeverity, descriptor.Id);
            Assert.IsTrue(descriptor.IsEnabledByDefault, descriptor.Id);
        }

        var unshipped = File.ReadAllLines(Path.Combine(PackageTests.RepositoryRoot(), "src", "engine", "gen", "AnalyzerReleases.Unshipped.md"));
        List<string> listed = [.. unshipped.Select(l => ReleaseRow().Match(l)).Where(m => m.Success).Select(m => m.Groups["id"].Value)];
        CollectionAssert.AreEqual(AllRules, listed);
        Assert.IsFalse(unshipped.Any(l => l.Contains("줄 범위", StringComparison.Ordinal)), "The old PMG001 (overlapping line ranges) is gone.");
    }

    [GeneratedRegex(@"^(?<id>PMG\d{3})\s*\|\s*Proofmark\s*\|\s*Error\s*\|")]
    private static partial Regex ReleaseRow();
}
