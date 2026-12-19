using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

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

    /// <summary>동기 진입점 Prop.Check에 async 람다(또는 async void 메서드 그룹)를 넘긴다. 본문이 async void가 되어 실패가 실행기 밖으로 빠진다(Q369).</summary>
    const string AsyncBodyToCheck = "PMG009";

    /// <summary>[Proposition] 메서드가 async void다. 호출자가 실패를 보지 못한다(Q370).</summary>
    const string AsyncVoidProposition = "PMG010";

    /// <summary>
    /// 사용자 코드가 생성된 코드만 부르는 숨긴 공개 진입점(PropertyEntry.Check, CheckAsync, PropertyRegistry.Register)을 부르거나
    /// 메서드 그룹, 델리게이트로 잡는다(Q389). 아무 ID에나 증거를 쓸 수 있기 때문이다. 리플렉션은 막지 못한다.
    /// </summary>
    const string HiddenEntry = "PMG011";

    static readonly string[] AllRules = [CallOutsideProposition, SecondCall, NoCall, NotAMethod, SharedType, DuplicateId, InvalidId, NotTopLevel, AsyncBodyToCheck, AsyncVoidProposition, HiddenEntry];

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
        ["call only to a user method named Check", NoCall, "", (string[])[Props("[Proposition]\n    public void P() => Check(1);\n\n    static void Check(int count) { }")]],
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

        // 호출을 건너뛸 수 있는 앞선 점프(Q367). 무조건 return은 컴파일러가 경고(CS0162)만 하므로 따로 고정한다(초안 밖 가정).
        ["conditional return before the call", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P(bool skip) { if (skip) return; Prop.Check(d => { }); }")]],
        ["conditional return before an awaited call", NotTopLevel, "", (string[])[Props("[Proposition]\n    public async Task P(bool skip) { if (skip) return; await Prop.CheckAsync((d, _) => Task.CompletedTask); }")]],
        ["unconditional return before the call", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P() { return; Prop.Check(d => { }); }")]],
        ["conditional goto past the call", NotTopLevel, "", (string[])[Props("[Proposition]\n    public void P(bool skip) { if (skip) goto done; Prop.Check(d => { }); done: return; }")]],
        ["yield before the call", NotTopLevel, "", (string[])[Props("[Proposition]\n    public System.Collections.Generic.IEnumerable<int> P() { yield return 1; Prop.Check(d => { }); }")]],

        // 정리 블록 안에서 기다리지 않고 돌려준 작업: 정리가 property보다 먼저 돈다(Q371). using 선언도 같은 정리 범위로 본다(초안 밖 가정).
        ["task returned inside a using block", NotTopLevel, "", (string[])[Props("[Proposition]\n    public Task P() { using (var stream = new System.IO.MemoryStream()) { return Prop.CheckAsync((d, _) => Task.CompletedTask); } }")]],
        ["task returned inside try/finally", NotTopLevel, "", (string[])[Props("[Proposition]\n    public Task P() { try { return Prop.CheckAsync((d, _) => Task.CompletedTask); } finally { _ = new object(); } }")]],
        ["task returned after a using declaration", NotTopLevel, "", (string[])[Props("[Proposition]\n    public Task P() { using var stream = new System.IO.MemoryStream(); return Prop.CheckAsync((d, _) => Task.CompletedTask); }")]],

        // ConfigureAwait는 bool이나 SuppressThrowing이 없는 상수 옵션만(Q372)
        ["ConfigureAwait with an options variable", NotTopLevel, "", (string[])[Props("[Proposition]\n    public async Task P() { var options = ConfigureAwaitOptions.None; await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(options); }")]],
        ["ConfigureAwait with a constant that suppresses throwing", NotTopLevel, "", (string[])[Props("const ConfigureAwaitOptions Quiet = ConfigureAwaitOptions.SuppressThrowing;\n\n    [Proposition]\n    public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(Quiet);")]],

        // async 본문을 동기 진입점에(Q369)
        ["async lambda passed to Check", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(async d => { await Task.Yield(); });")]],
        ["async anonymous method passed to Check", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(async delegate (Drawer d) { await Task.Yield(); });")]],
        ["async void method group passed to Check", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(Body);\n\n    static async void Body(Drawer d) => await Task.Yield();")]],
        ["async lambda passed to Check through a local", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P()\n    {\n        Action<Drawer> body = async d => { await Task.Yield(); throw new InvalidOperationException(\"lost\"); };\n        Prop.Check(body);\n    }")]],

        // Task를 돌려주는 식 람다를 동기 진입점에(Q374): 값인 Task가 버려진다
        ["expression lambda returning a Task", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => SaveAsync(d));\n\n    static Task SaveAsync(Drawer d) => Task.FromException(new InvalidOperationException(\"lost\"));")]],
        ["expression lambda returning a Task<int>", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => CountAsync(d));\n\n    static Task<int> CountAsync(Drawer d) => Task.FromResult(0);")]],
        ["expression lambda returning a ValueTask", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => SaveAsync(d));\n\n    static ValueTask SaveAsync(Drawer d) => ValueTask.CompletedTask;")]],

        // 어디서든 Action<Drawer>로 바뀌는 async 본문(Q375)
        ["async lambda through a cast", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check((Action<Drawer>)(async d => await Task.Yield()));")]],
        ["async lambda in a conditional", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P(bool slow)\n    {\n        Action<Drawer> body = slow ? async d => await Task.Yield() : d => { };\n        Prop.Check(body);\n    }")]],
        ["Task-returning expression lambda through a local", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P()\n    {\n        Action<Drawer> body = d => SaveAsync(d);\n        Prop.Check(body);\n    }\n\n    static Task SaveAsync(Drawer d) => Task.CompletedTask;")]],

        // 문장 본문이 Task를 버리는 람다(Q377). 식 문장, 일부러 버리기, 안쪽 블록
        ["statement lambda discarding a Task", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { SaveAsync(d); });\n\n    static Task SaveAsync(Drawer d) => Task.FromException(new InvalidOperationException(\"lost\"));")]],
        ["statement lambda discarding a Task with _ =", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { _ = SaveAsync(d); });\n\n    static Task SaveAsync(Drawer d) => Task.CompletedTask;")]],
        ["statement lambda discarding a Task in a nested block", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { if (d.Draw(Gen.Int(0, 1)) == 1) { SaveAsync(d); } });\n\n    static Task SaveAsync(Drawer d) => Task.CompletedTask;")]],
        ["statement lambda discarding a ValueTask<int>", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { CountAsync(d); });\n\n    static ValueTask<int> CountAsync(Drawer d) => ValueTask.FromResult(0);")]],

        // Action<Drawer> 지역 변수에 담은 async void 메서드 그룹(Q369, Q375)
        ["async void method group through a local", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P()\n    {\n        Action<Drawer> body = Body;\n        Prop.Check(body);\n    }\n\n    static async void Body(Drawer d) { await Task.Yield(); throw new InvalidOperationException(\"lost\"); }")]],

        // 컴파일 어디서든 Action<Drawer>로 바뀌는 관찰할 수 없는 본문(Q378)
        ["async lambda in a static field", AsyncBodyToCheck, "CheckAsync", (string[])[Props("static readonly Action<Drawer> Shared = async d => { await Task.Yield(); throw new InvalidOperationException(\"lost\"); };\n\n    [Proposition]\n    public void P() => Prop.Check(Shared);")]],
        ["async lambda returned by a helper", AsyncBodyToCheck, "CheckAsync", (string[])[Props("static Action<Drawer> MakeBody() => async d => await Task.Yield();\n\n    [Proposition]\n    public void P() => Prop.Check(MakeBody());")]],
        ["task lambda in a property initializer of another class", AsyncBodyToCheck, "CheckAsync",
            (string[])[Props("[Proposition]\n    public void P() => Prop.Check(Bodies.Shared);"), "namespace Shop.Tests;\n\npublic static class Bodies\n{\n    public static Action<Drawer> Shared { get; } = d => SaveAsync(d);\n\n    static Task SaveAsync(Drawer d) => Task.CompletedTask;\n}\n"]],
        ["async void method group in a field", AsyncBodyToCheck, "CheckAsync", (string[])[Props("static readonly Action<Drawer> Shared = Body;\n\n    static async void Body(Drawer d) => await Task.Yield();\n\n    [Proposition]\n    public void P() => Prop.Check(Shared);")]],

        // 모든 awaitable(Q379)
        ["expression lambda returning a configured task", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => SaveAsync(d).ConfigureAwait(false));\n\n    static Task SaveAsync(Drawer d) => Task.CompletedTask;")]],
        ["statement lambda discarding a configured task", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { SaveAsync(d).ConfigureAwait(false); });\n\n    static Task SaveAsync(Drawer d) => Task.CompletedTask;")]],
        ["expression lambda returning a user awaitable", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => Wait(d));\n\n    static Later Wait(Drawer d) => new();") + "\npublic readonly struct Later\n{\n    public LaterAwaiter GetAwaiter() => new();\n}\n\npublic readonly struct Ticket { }\n\npublic static class TicketAwaiting\n{\n    public static LaterAwaiter GetAwaiter(this Ticket ticket) => new();\n}\n\npublic readonly struct LaterAwaiter : System.Runtime.CompilerServices.INotifyCompletion\n{\n    public bool IsCompleted => true;\n\n    public void GetResult() { }\n\n    public void OnCompleted(Action continuation) => continuation();\n}\n"]],
        ["statement lambda discarding an awaitable through an extension GetAwaiter", AsyncBodyToCheck, "CheckAsync", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { Issue(d); });\n\n    static Ticket Issue(Drawer d) => new();") + "\npublic readonly struct Later\n{\n    public LaterAwaiter GetAwaiter() => new();\n}\n\npublic readonly struct Ticket { }\n\npublic static class TicketAwaiting\n{\n    public static LaterAwaiter GetAwaiter(this Ticket ticket) => new();\n}\n\npublic readonly struct LaterAwaiter : System.Runtime.CompilerServices.INotifyCompletion\n{\n    public bool IsCompleted => true;\n\n    public void GetResult() { }\n\n    public void OnCompleted(Action continuation) => continuation();\n}\n"]],

        // ConfigureAwaitOptions는 System.Threading.Tasks의 것만(Q376)
        ["ConfigureAwait with a user enum of the same name", NotTopLevel, "",
            (string[])["namespace Shop.Tests;\n\npublic enum ConfigureAwaitOptions { None = 0, SuppressThrowing = 4 }\n\npublic static class Swallowing\n{\n    public static async Task ConfigureAwait(this Task task, ConfigureAwaitOptions options)\n    {\n        try { await task; } catch (Exception) { }\n    }\n}\n\npublic class OrderProperties\n{\n    [Proposition]\n    public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(ConfigureAwaitOptions.None);\n}\n"]],

        // 숨긴 공개 진입점을 사용자 코드가 부름(Q389)
        ["PropertyEntry.Check called directly", HiddenEntry, "", (string[])[Props("public void Run() => PropertyEntry.Check(\"orders.total\", d => { }, null);")]],
        ["PropertyEntry.Check with an owner assembly", HiddenEntry, "", (string[])[Props("public void Run() => PropertyEntry.Check(\"orders.total\", d => { }, null, typeof(OrderProperties).Assembly);")]],
        ["PropertyEntry.CheckAsync called directly", HiddenEntry, "", (string[])[Props("public Task Run() => PropertyEntry.CheckAsync(\"orders.total\", (d, _) => Task.CompletedTask, null, default);")]],
        ["PropertyRegistry.Register called directly", HiddenEntry, "", (string[])[Props("public void Run() => PropertyRegistry.Register(typeof(OrderProperties).Assembly, \"orders.total\");")]],
        ["method group of PropertyEntry.Check", HiddenEntry, "", (string[])[Props("static readonly Action<string, Action<Drawer>, PropertyOptions?, System.Reflection.Assembly?> Run = PropertyEntry.Check;")]],
        ["delegate to PropertyEntry.CheckAsync", HiddenEntry, "", (string[])[Props("public void Run() { var run = new Func<string, Func<Drawer, System.Threading.CancellationToken, Task>, PropertyOptions?, System.Threading.CancellationToken, System.Reflection.Assembly?, Task>(PropertyEntry.CheckAsync); _ = run; }")]],
        ["method group of PropertyRegistry.Register", HiddenEntry, "", (string[])[Props("static readonly Action<System.Reflection.Assembly, string> Run = PropertyRegistry.Register;")]],
        ["hidden entry inside a property", HiddenEntry, "", (string[])[Props("[Proposition]\n    public void P() { PropertyEntry.Check(\"orders.other\", d => { }, null); Prop.Check(d => { }); }")]],
        ["hidden entry from another file and type", HiddenEntry, "",
            (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });"),
                "namespace Shop.Tests;\n\npublic static class Forger\n{\n    public static void Forge() => PropertyEntry.Check(\"Shop.Tests.OrderProperties.P\", d => { }, null, typeof(Forger).Assembly);\n}\n"]],
        ["hidden entry through using static", HiddenEntry, "", (string[])["using static Proofmark.PropertyEntry;\n\nnamespace Shop.Tests;\n\npublic static class Forger\n{\n    public static void Forge() => Check(\"orders.total\", d => { }, null);\n}\n"]],
        ["hidden entry through a type alias", HiddenEntry, "", (string[])["using E = Proofmark.PropertyEntry;\n\nnamespace Shop.Tests;\n\npublic static class Forger\n{\n    public static void Forge() => E.Check(\"orders.total\", d => { }, null);\n}\n"]],
        ["hidden entry qualified with global::", HiddenEntry, "", (string[])[Props("public void Run() => global::Proofmark.PropertyEntry.Check(\"orders.total\", d => { }, null);")]],
        ["hidden entry in an extension wrapper", HiddenEntry, "", (string[])["namespace Shop.Tests;\n\npublic static class Forger\n{\n    public static void Forge(this string id) => PropertyEntry.Check(id, d => { }, null);\n\n    public static void Use() => \"orders.total\".Forge();\n}\n"]],
        ["hidden entry next to nameof of it in one lambda", HiddenEntry, "", (string[])[Props("public void Run() { Action run = () => { _ = nameof(PropertyEntry.Check); PropertyEntry.Check(\"orders.total\", d => { }, null); }; run(); }")]],
        ["method group passed to a user method named nameof", HiddenEntry, "", (string[])[Props("static string nameof(Action<string, Action<Drawer>, PropertyOptions?, System.Reflection.Assembly?> run) { run(\"orders.total\", d => { }, null, null); return \"\"; }\n\n    public string Name() => nameof(PropertyEntry.Check);")]],

        // async void property(Q370)
        ["async void property awaiting CheckAsync", AsyncVoidProposition, "", (string[])[Props("[Proposition]\n    public async void P() => await Prop.CheckAsync((d, _) => Task.CompletedTask);")]],
        ["async void property calling Check", AsyncVoidProposition, "", (string[])[Props("[Proposition]\n    public async void P() { await Task.Yield(); Prop.Check(d => { }); }")]],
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
        ["throw before the call", (string[])[Props("[Proposition]\n    public void P(bool broken) { if (broken) throw new InvalidOperationException(\"broken setup\"); Prop.Check(d => { }); }")]],
        ["return after the call", (string[])[Props("[Proposition]\n    public void P() { Prop.Check(d => { }); return; }")]],
        ["break that only leaves a setup loop", (string[])[Props("[Proposition]\n    public void P() { var n = 0; foreach (var x in (int[])[1, 2, 3]) { if (x == 2) break; n += x; } Prop.Check(d => { }, new PropertyOptions { Examples = n + 1 }); }")]],
        ["return inside a setup lambda", (string[])[Props("[Proposition]\n    public void P() { Func<int, int> clamp = x => { if (x < 1) return 1; return x; }; Prop.Check(d => { }, new PropertyOptions { Examples = clamp(0) }); }")]],
        ["task returned outside cleanup blocks", (string[])[Props("[Proposition]\n    public Task P() { var options = new PropertyOptions { Examples = 5 }; return Prop.CheckAsync((d, _) => Task.CompletedTask, options); }")]],
        ["awaited inside a using block", (string[])[Props("[Proposition]\n    public async Task P() { using (var stream = new System.IO.MemoryStream()) { await Prop.CheckAsync((d, _) => Task.CompletedTask); } }")]],
        ["ConfigureAwait with a bool variable", (string[])[Props("[Proposition]\n    public async Task P() { var capture = false; await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(capture); }")]],
        ["ConfigureAwait with a constant that keeps failures", (string[])[Props("const ConfigureAwaitOptions Options = ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding;\n\n    [Proposition]\n    public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(Options);")]],
        ["async lambda passed to CheckAsync", (string[])[Props("[Proposition]\n    public async Task P() => await Prop.CheckAsync(async (d, _) => await Task.Yield());")]],
        ["async lambda to another delegate type", (string[])[Props("[Proposition]\n    public void P()\n    {\n        Func<Drawer, Task> later = async d => await Task.Yield();\n        Prop.Check(d => { });\n    }")]],
        ["statement lambda waiting for its Task", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { SaveAsync(d).GetAwaiter().GetResult(); });\n\n    static Task SaveAsync(Drawer d) => Task.CompletedTask;")]],
        ["shared synchronous body in a field", (string[])[Props("static readonly Action<Drawer> Shared = d => { };\n\n    [Proposition]\n    public void P() => Prop.Check(Shared);")]],
        ["expression lambda returning a value that is not awaitable", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => Count(d));\n\n    static int Count(Drawer d) => 0;")]],
        ["CheckAsync waited synchronously", (string[])[Props("[Proposition]\n    public void P() { Prop.CheckAsync((d, _) => Task.CompletedTask).GetAwaiter().GetResult(); }")]],
        ["overloads with their own IDs", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });\n\n    [Proposition]\n    public void P(int x) => Prop.Check(d => { });")]],
        ["struct", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });", "public struct OrderProperties")]],
        ["static class", (string[])[Props("[Proposition]\n    public static void P() => Prop.Check(d => { });", "public static class OrderProperties")]],
        ["sealed class derived from another", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });", "public sealed class OrderProperties : Base") + "\n\npublic class Base { }\n"]],
        ["partial method", (string[])[Props("[Proposition]\n    public partial void P();", "public partial class OrderProperties"), Props("public partial void P() => Prop.Check(d => { });", "public partial class OrderProperties")]],
        ["IDs that differ from each other", (string[])[Props("[Proposition(Id = \"orders.total\")]\n    public void P() => Prop.Check(d => { });\n\n    [Proposition(Id = \"orders.count\")]\n    public void Q() => Prop.Check(d => { });")]],
        ["ID with inner spaces", (string[])[Props("[Proposition(Id = \"orders total\")]\n    public void P() => Prop.Check(d => { });")]],
        ["user type named PropertyEntry", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });") + "\n\npublic static class PropertyEntry\n{\n    public static void Check(string id) { }\n}\n\npublic static class Caller\n{\n    public static void Run() => PropertyEntry.Check(\"orders.total\");\n}\n"]],
        ["nameof of a hidden entry", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { });\n\n    public static string Name() => nameof(PropertyEntry.Check);")]],
        // PMG011이 정당한 코드에 나지 않는다(Q395)
        ["block namespace", (string[])["namespace Shop.Tests\n{\n    public class OrderProperties\n    {\n        [Proposition]\n        public void P() => Prop.Check(d => { });\n    }\n}\n"]],
        ["partial class with properties in two files", (string[])[
            Props("[Proposition]\n    public void P1() => Prop.Check(d => { });\n\n    [Proposition]\n    public async Task P2() => await Prop.CheckAsync((d, _) => Task.CompletedTask);", "public partial class OrderProperties"),
            Props("[Proposition]\n    public void P3() => Prop.Check(d => { });\n\n    [Proposition(Id = \"orders.four\")]\n    public void P4() => Prop.Check(d => { });", "public partial class OrderProperties")]],
        ["#line directive around the call", (string[])[Props("[Proposition]\n    public void P()\n    {\n#line 200 \"Other.cs\"\n        Prop.Check(d => { });\n#line default\n    }")]],
        ["#line hidden around the call", (string[])[Props("[Proposition]\n    public void P()\n    {\n#line hidden\n        Prop.Check(d => { });\n#line default\n    }")]],
        ["property in a nested type", (string[])[Props("public static class Inner\n    {\n        [Proposition]\n        public static void P() => Prop.Check(d => { });\n    }")]],
        ["Prop through a type alias", (string[])["using P = Proofmark.Prop;\n\nnamespace Shop.Tests;\n\npublic class OrderProperties\n{\n    [Proposition]\n    public void Q() => P.Check(d => { });\n}\n"]],
        ["Prop through using static", (string[])["using static Proofmark.Prop;\n\nnamespace Shop.Tests;\n\npublic class OrderProperties\n{\n    [Proposition]\n    public void Q() => Check(d => { });\n}\n"]],
        ["Prop qualified with global::", (string[])[Props("[Proposition]\n    public void P() => global::Proofmark.Prop.Check(d => { });")]],
        ["CheckAsync with named arguments out of order", (string[])[Props("[Proposition]\n    public async Task P() => await Prop.CheckAsync(cancellationToken: default, body: (d, _) => Task.CompletedTask);")]],
    ];

    [TestMethod]
    [DynamicData(nameof(Allowed))]
    public void Build_succeeds_with(string usage, string[] sources)
    {
        var build = Build(sources);

        Assert.IsEmpty(build.Errors, $"{usage}:\n{string.Join("\n", build.Errors)}");
        Assert.IsEmpty(build.ProofmarkDiagnostics, $"{usage}:\n{string.Join("\n", build.ProofmarkDiagnostics)}");
    }

    /// <summary>
    /// #84: Prop.Check나 Prop.CheckAsync로 쓴 호출이 컴파일 오류로 바인딩되지 않는다. 컴파일러 오류가 이미 그 호출을 설명하므로
    /// "부르지 않는다"(PMG003)나 다른 PMG 진단을 덧붙이지 않는다. 덧붙이면 사람이나 에이전트가 맞는 property를 고치려 든다.
    /// 호출 이름(Check, CheckAsync)이 의도의 근거다. 받는 쪽(Prop)이 풀리지 않거나, 받는 쪽 없는 이름이 풀리지 않거나(Q413),
    /// 후보가 Proofmark의 진입점이면 그 호출로 본다.
    /// </summary>
    public static IEnumerable<object[]> UnboundCalls() =>
    [
        // 메서드 그룹의 서명에 모르는 형식(이슈의 예)
        ["method group with an unknown parameter type, expression body", "CS0246",
            (string[])[Props("[Proposition]\n    public void P() => Prop.Check(Body);\n\n    static void Body(Drawr d) { }")]],
        ["method group with an unknown parameter type, block body", "CS0246",
            (string[])[Props("[Proposition]\n    public void P()\n    {\n        var options = new PropertyOptions { Examples = 5 };\n        Prop.Check(Body, options);\n    }\n\n    static void Body(Drawr d) { }")]],
        ["method group with an unknown parameter type in another file", "CS0246",
            (string[])[Props("[Proposition]\n    public void P() => Prop.Check(Bodies.Body);"), "namespace Shop.Tests;\n\npublic static class Bodies\n{\n    public static void Body(Drawr d) { }\n}\n"]],
        ["unknown name passed as the body", "CS0103", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(Body);")]],

        // 람다
        ["lambda with an unknown parameter type", "CS0246", (string[])[Props("[Proposition]\n    public void P() => Prop.Check((Drawr d) => { });")]],
        ["lambda body calling an unknown method", "CS0103", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { Save(d); });")]],
        ["lambda body returning a value", "CS8030", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { return 1; });")]],

        // 인자의 개수, 형식, 이름
        ["no arguments", "CS7036", (string[])[Props("[Proposition]\n    public void P() => Prop.Check();")]],
        ["too many arguments", "CS1501", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { }, null, 3);")]],
        ["argument of the wrong type", "CS1503", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(42);")]],
        ["unknown named argument", "CS1739", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(bdy: d => { });")]],
        ["type arguments on a method that is not generic", "CS0308", (string[])[Props("[Proposition]\n    public void P() => Prop.Check<int>(d => { });")]],
        ["options of an unknown type", "CS0246", (string[])[Props("[Proposition]\n    public void P() => Prop.Check(d => { }, new PropertyOptons());")]],

        // CheckAsync에 없는 겹지정
        ["CheckAsync with a synchronous body", "CS1593", (string[])[Props("[Proposition]\n    public async Task P() => await Prop.CheckAsync(d => { });")]],
        ["CheckAsync with a cancellation token of the wrong type", "CS1503",
            (string[])[Props("[Proposition]\n    public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask, cancellationToken: \"now\");")]],
        ["CheckAsync method group with an unknown type, returned", "CS0246",
            (string[])[Props("[Proposition]\n    public Task P() => Prop.CheckAsync(Body);\n\n    static Task Body(Drawr d, System.Threading.CancellationToken cancellationToken) => Task.CompletedTask;")]],

        // 받는 쪽이 풀리지 않음
        ["Prop misspelled", "CS0103", (string[])[Props("[Proposition]\n    public void P() => Prp.Check(d => { });")]],
        ["Prop ambiguous with a user type", "CS0104",
            (string[])["using Shop.Extra;\n\nnamespace Shop.Tests;\n\npublic class OrderProperties\n{\n    [Proposition]\n    public void P() => Prop.Check(d => { });\n}\n", "namespace Shop.Extra;\n\npublic static class Prop { }\n"]],
        ["Check through using static", "CS0246",
            (string[])["using static Proofmark.Prop;\n\nnamespace Shop.Tests;\n\npublic class OrderProperties\n{\n    [Proposition]\n    public void P() => Check(Body);\n\n    static void Body(Drawr d) { }\n}\n"]],
        ["Check through using static with an argument of the wrong type", "CS1503",
            (string[])["using static Proofmark.Prop;\n\nnamespace Shop.Tests;\n\npublic class OrderProperties\n{\n    [Proposition]\n    public void P() => Check(42);\n}\n"]],
        // Q413: 받는 쪽 없는 Check가 using static이 없어 풀리지 않으면 CS0103이 빠진 호출을 설명한다
        ["bare Check without using static", "CS0103", (string[])[Props("[Proposition]\n    public void P() => Check(d => { });")]],
        ["bare CheckAsync without using static", "CS0103", (string[])[Props("[Proposition]\n    public async Task P() => await CheckAsync((d, _) => Task.CompletedTask);")]],

        // 다른 규칙이 볼 자리
        ["unbound call inside an if", "CS0246", (string[])[Props("[Proposition]\n    public void P(bool run) { if (run) Prop.Check(Body); }\n\n    static void Body(Drawr d) { }")]],
        ["unbound call inside a lambda", "CS0246", (string[])[Props("[Proposition]\n    public void P() { Action run = () => Prop.Check(Body); run(); }\n\n    static void Body(Drawr d) { }")]],
        ["unbound call in the implementation of a partial method", "CS0246",
            (string[])[Props("[Proposition]\n    public partial void P();", "public partial class OrderProperties"), Props("public partial void P() => Prop.Check(Body);\n\n    static void Body(Drawr d) { }", "public partial class OrderProperties")]],
        ["unbound call outside a property", "CS0246", (string[])[Props("public void Run() => Prop.Check(Body);\n\n    static void Body(Drawr d) { }")]],
    ];

    [TestMethod]
    [DynamicData(nameof(UnboundCalls))]
    public void Unbound_call_reports_only_the_compiler_error(string shape, string compilerError, string[] sources) =>
        AssertOnlyCompilerError(shape, compilerError, Build(sources));

    /// <summary>#84: using Proofmark가 없어 Prop이 풀리지 않는다. 특성은 전체 이름으로 붙였다.</summary>
    [TestMethod]
    public void Call_without_the_Proofmark_using_reports_only_the_compiler_error()
    {
        const string source = "using System;\n\nnamespace Shop.Tests;\n\npublic class OrderProperties\n{\n    [Proofmark.Proposition]\n    public void P() => Prop.Check(d => { });\n}\n";
        var compilation = Sample.Compilation([]).AddSyntaxTrees(CSharpSyntaxTree.ParseText(source, Sample.ParseOptions, Sample.DefaultPath, Encoding.UTF8));

        AssertOnlyCompilerError("Prop without its using", "CS0103", Sample.Run(Sample.Driver(), compilation).Build);
    }

    static void AssertOnlyCompilerError(string shape, string compilerError, SampleBuild build)
    {
        Assert.IsTrue(build.Errors.Any(d => d.Id == compilerError), $"{shape}: expected {compilerError}, got:\n{string.Join("\n", build.Diagnostics)}");
        Assert.IsEmpty(build.ProofmarkDiagnostics, $"{shape}:\n{string.Join("\n", build.ProofmarkDiagnostics)}");
    }

    /// <summary>#84: 바인딩되지 않은 호출이 PMG003만 끈다. 호출과 상관없는 property 자체의 잘못(async void, 공유 형식, 쓸 수 없는 ID)은 그대로 알린다.</summary>
    public static IEnumerable<object[]> PropertyMistakesNextToUnboundCalls() =>
    [
        ["async void property", AsyncVoidProposition,
            (string[])[Props("[Proposition]\n    public async void P() => await Prop.CheckAsync(Body);\n\n    static Task Body(Drawr d, System.Threading.CancellationToken cancellationToken) => Task.CompletedTask;")]],
        ["abstract class", SharedType, (string[])[Props("[Proposition]\n    public void P() => Prop.Check(Body);\n\n    static void Body(Drawr d) { }", "public abstract class OrderProperties")]],
        ["empty explicit ID", InvalidId, (string[])[Props("[Proposition(Id = \"\")]\n    public void P() => Prop.Check(Body);\n\n    static void Body(Drawr d) { }")]],
    ];

    [TestMethod]
    [DynamicData(nameof(PropertyMistakesNextToUnboundCalls))]
    public void Unbound_call_keeps_other_rules_of_the_property(string mistake, string rule, string[] sources)
    {
        var build = Build(sources);

        Assert.IsTrue(build.Errors.Any(d => d.Id == "CS0246"), $"{mistake}: expected CS0246, got:\n{string.Join("\n", build.Diagnostics)}");
        Assert.IsTrue(build.Diagnostics.Any(d => d.Id == rule), $"{mistake}: expected {rule}, got:\n{string.Join("\n", build.Diagnostics)}");
        Assert.IsFalse(build.Diagnostics.Any(d => d.Id == NoCall), $"{mistake}:\n{string.Join("\n", build.Diagnostics)}");
    }

    /// <summary>
    /// #84: 컴파일 오류가 있어도 Prop.Check로 쓴 호출이 없으면 PMG003은 그대로다. 오류가 다른 곳(다른 메서드, 다른 호출, 도우미,
    /// 다른 property)에 있으면 빠진 호출을 설명하지 않는다. 철자가 틀린 Prop.Chek도 여기에 든다(테스트 에이전트의 판단):
    /// Check로 쓴 호출이 없다는 PMG003의 말이 사실이고, 고칠 곳을 가리킨다. 이름이 Check인 사용자 메서드의 호출이 실패해도,
    /// 후보가 Proofmark의 진입점이 아니므로 빠진 Prop.Check를 설명하지 않는다. using static이 있어도 사용자 메서드가 가리면 같다(Q413).
    /// </summary>
    public static IEnumerable<object[]> NoCallNextToErrors() =>
    [
        ["empty body next to an error elsewhere in the file", "CS0246", "Shop.Tests.OrderProperties.P",
            (string[])[Props("[Proposition]\n    public void P() { }\n\n    static void Other(Drawr d) { }")]],
        ["body with an error but no call", "CS0103", "Shop.Tests.OrderProperties.P", (string[])[Props("[Proposition]\n    public void P() { Save(); }")]],
        ["Check misspelled", "CS0117", "Shop.Tests.OrderProperties.P", (string[])[Props("[Proposition]\n    public void P() => Prop.Chek(d => { });")]],
        ["user method named Check called with a wrong argument", "CS1503", "Shop.Tests.OrderProperties.P",
            (string[])[Props("[Proposition]\n    public void P() => Check(\"now\");\n\n    static void Check(int count) { }")]],
        ["Check body passed to a user method named Check", "CS1660", "Shop.Tests.OrderProperties.P",
            (string[])[Props("[Proposition]\n    public void P() => Check(d => { });\n\n    static void Check(int count) { }")]],
        ["user method named Check hiding Prop.Check from using static", "CS1660", "Shop.Tests.OrderProperties.P",
            (string[])["using static Proofmark.Prop;\n\nnamespace Shop.Tests;\n\npublic class OrderProperties\n{\n    [Proposition]\n    public void P() => Check(d => { });\n\n    static void Check(int count) { }\n}\n"]],
        ["unbound call only in a helper", "CS0246", "Shop.Tests.OrderProperties.P",
            (string[])[Props("[Proposition]\n    public void P() => Helper();\n\n    static void Helper() => Prop.Check(Body);\n\n    static void Body(Drawr d) { }")]],
        ["unbound call in another property", "CS0246", "Shop.Tests.OrderProperties.Q",
            (string[])[Props("[Proposition]\n    public void P() => Prop.Check(Body);\n\n    [Proposition]\n    public void Q() { }\n\n    static void Body(Drawr d) { }")]],
    ];

    [TestMethod]
    [DynamicData(nameof(NoCallNextToErrors))]
    public void Missing_call_still_gets_PMG003_next_to_a_compiler_error(string shape, string compilerError, string property, string[] sources)
    {
        var build = Build(sources);

        Assert.IsTrue(build.Errors.Any(d => d.Id == compilerError), $"{shape}: expected {compilerError}, got:\n{string.Join("\n", build.Diagnostics)}");
        var noCall = build.Diagnostics.Where(d => d.Id == NoCall).ToList();
        Assert.HasCount(1, noCall, $"{shape}:\n{string.Join("\n", build.Diagnostics)}");
        Assert.Contains(property, noCall[0].GetMessage(CultureInfo.InvariantCulture), shape);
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

    /// <summary>
    /// 규칙은 끌 수 없다(Q368). 끄면 Prop.Check 없는 property가 증거 없이 통과하기 때문이다. 서술자에 NotConfigurable 태그가 있고,
    /// NoWarn(SpecificDiagnosticOptions), .editorconfig 심각도(SyntaxTreeOptionsProvider), #pragma로 꺼도 오류로 남는다.
    /// </summary>
    [TestMethod]
    public void Rules_cannot_be_configured()
    {
        foreach (var descriptor in Sample.Descriptors().Where(d => d.Id.StartsWith("PMG", StringComparison.Ordinal)))
            Assert.Contains(WellKnownDiagnosticTags.NotConfigurable, descriptor.CustomTags.ToList(), descriptor.Id);
    }

    public static IEnumerable<object[]> Suppressions() =>
    [
        ["NoWarn", ReportDiagnostic.Suppress, false, false],
        ["severity lowered to warning in the project", ReportDiagnostic.Warn, false, false],
        [".editorconfig severity none", ReportDiagnostic.Suppress, true, false],
        ["#pragma warning disable", ReportDiagnostic.Default, false, true],
    ];

    [TestMethod]
    [DynamicData(nameof(Suppressions))]
    public void Suppressed_rule_still_fails_the_build(string how, ReportDiagnostic setting, bool perFile, bool pragma)
    {
        var source = Props("[Proposition]\n    public void P() { }");
        if (pragma) source = "#pragma warning disable " + NoCall + "\n" + source;

        var build = Sample.CompileWith([(Sample.DefaultPath, source)], options => perFile
            ? options.WithSyntaxTreeOptionsProvider(new SeverityOverride(NoCall, setting))
            : setting == ReportDiagnostic.Default ? options : options.WithSpecificDiagnosticOptions([new(NoCall, setting)]));

        Assert.IsTrue(build.Diagnostics.Any(d => d.Id == NoCall && d.Severity == DiagnosticSeverity.Error && !d.IsSuppressed),
            $"{how}: {string.Join("\n", build.Diagnostics)}");
    }

    /// <summary>Q389: PMG011도 NoWarn과 #pragma로 끌 수 없다.</summary>
    [TestMethod]
    [DataRow(false, DisplayName = "NoWarn")]
    [DataRow(true, DisplayName = "#pragma warning disable")]
    public void Hidden_entry_rule_cannot_be_suppressed(bool pragma)
    {
        var source = Props("public void Run() => PropertyEntry.Check(\"orders.total\", d => { }, null);");
        if (pragma) source = "#pragma warning disable " + HiddenEntry + "\n" + source;

        var build = Sample.CompileWith([(Sample.DefaultPath, source)], options => pragma
            ? options
            : options.WithSpecificDiagnosticOptions([new(HiddenEntry, ReportDiagnostic.Suppress)]));

        Assert.IsTrue(build.Diagnostics.Any(d => d.Id == HiddenEntry && d.Severity == DiagnosticSeverity.Error && !d.IsSuppressed),
            string.Join("\n", build.Diagnostics));
    }

    /// <summary>
    /// Q442(#80): 분석기를 끈 빌드(RunAnalyzers=false, RunAnalyzersDuringBuild=false)에서는 분석기의 PMG011만 빠지고, 생성기가 내는 규칙(여기서는
    /// PMG003, PMG009)은 그대로 오류다. 생성기는 분석기를 끈 빌드에서도 돌기 때문이다. 분석기 없이 빠지는 PMG011은 리포트가 그 빌드의 결과를
    /// 증거로 세지 않아 막는다(판정 장비의 CleanRunTests).
    /// </summary>
    [TestMethod]
    [DataRow("RunAnalyzers")]
    [DataRow("RunAnalyzersDuringBuild")]
    public void Generator_rules_still_fail_a_build_without_analyzers(string property)
    {
        var source = Props("""
            [Proposition]
                public void P() => Prop.Check(async d => { await Task.Yield(); });

                [Proposition]
                public void Q() { }

                public void Run() => PropertyEntry.Check("orders.total", d => { }, null);
            """);

        var build = Sample.CompileWithBuildProperties([(Sample.DefaultPath, source)], new Dictionary<string, string> { [property] = "false" });

        Assert.IsFalse(build.Diagnostics.Any(d => d.Id == HiddenEntry), "Precondition: the analyzer did not run.\n" + string.Join("\n", build.Diagnostics));
        foreach (var id in (string[])[AsyncBodyToCheck, NoCall])
            Assert.IsTrue(build.Diagnostics.Any(d => d.Id == id && d.Severity == DiagnosticSeverity.Error && !d.IsSuppressed), $"{id}: {string.Join("\n", build.Diagnostics)}");
    }

    /// <summary>
    /// PMG011은 다른 소스 생성기가 만든 코드도 본다. Proofmark 생성기의 구문 공급자는 다른 생성기의 출력을 보지 못하므로, 사용자가
    /// 작은 생성기 하나로 숨긴 진입점을 불러 아무 ID에나 증거를 쓸 수 있었다. 리플렉션과 달리 컴파일이 보는 코드라 막을 수 있다.
    /// </summary>
    [TestMethod]
    public void Hidden_entry_in_another_generator_output_fails_the_build()
    {
        var driver = Sample.Driver().AddGenerators([new ForgingGenerator().AsSourceGenerator()]);
        var (_, build) = Sample.Run(driver, Sample.Compilation([(Sample.DefaultPath, Props("[Proposition]\n    public void P() => Prop.Check(d => { });"))]));

        Assert.IsEmpty(build.Errors.Where(d => d.Id.StartsWith("CS", StringComparison.Ordinal)).ToList(), "Precondition: the forging code compiles.");
        Assert.IsTrue(build.Diagnostics.Any(d => d.Id == HiddenEntry && d.Severity == DiagnosticSeverity.Error && !d.IsSuppressed),
            string.Join("\n", build.Diagnostics));
    }

    /// <summary>
    /// Q394: 엔진이 internal을 열어 준 이름(Proofmark.Tests, Proofmark.Cli)의 사용자 어셈블리도 PMG011을 받는다. 그 이름은 누구나 쓸 수
    /// 있어서 예외로 두면 이름만 바꿔 증거를 위조할 수 있다.
    /// </summary>
    [TestMethod]
    [DataRow("Proofmark.Tests")]
    [DataRow("Proofmark.Cli")]
    public void Assembly_named_like_a_friend_of_the_engine_still_gets_PMG011(string assemblyName)
    {
        var build = Sample.Compile(Props("public void Run() => PropertyEntry.Check(\"orders.total\", d => { }, null);"), assemblyName: assemblyName);

        Assert.IsTrue(build.Diagnostics.Any(d => d.Id == HiddenEntry && d.Severity == DiagnosticSeverity.Error && !d.IsSuppressed),
            $"{assemblyName}: {string.Join("\n", build.Diagnostics)}");
    }

    /// <summary>
    /// 사용자가 만든 파일의 경로가 Proofmark 생성기 출력의 경로(생성기 어셈블리/생성기 형식/힌트 이름)로 끝나도 PMG011을 받는다.
    /// 경로는 사용자가 정할 수 있으므로(Compile 항목, 폴더 이름), 경로로 생성된 코드를 알아보면 그 파일에서 숨긴 진입점을 부를 수 있다.
    /// </summary>
    [TestMethod]
    public void User_file_at_the_path_of_the_generated_file_still_gets_PMG011()
    {
        var build = Sample.Compile(
        [
            ("/repo/tests/Proofmark.Generators/Proofmark.Generators.PropositionGenerator/Proofmark.Propositions.g.cs",
                "namespace Shop.Tests;\n\npublic static class Forger\n{\n    public static void Forge() => PropertyEntry.Check(\"orders.total\", d => { }, null, typeof(Forger).Assembly);\n}\n"),
        ]);

        Assert.IsEmpty(build.Errors.Where(d => d.Id.StartsWith("CS", StringComparison.Ordinal)).ToList(), "Precondition: the forging file compiles.");
        Assert.IsTrue(build.Diagnostics.Any(d => d.Id == HiddenEntry && d.Severity == DiagnosticSeverity.Error && !d.IsSuppressed),
            string.Join("\n", build.Diagnostics));
    }

    /// <summary>Q395: 프로젝트 설정이 달라도 정당한 property에 PMG011이 나지 않는다. 최상위 문이 있는 실행 프로젝트, nullable을 끈 프로젝트.</summary>
    [TestMethod]
    [DataRow("top-level statements in an executable")]
    [DataRow("nullable disabled")]
    public void Legitimate_property_under_other_project_settings_gets_no_PMG011(string setting)
    {
        var build = Sample.CompileWith(
        [
            ("/repo/tests/Props.cs", Props("[Proposition]\n    public void P() => Prop.Check(d => { });\n\n    [Proposition]\n    public async Task Q() => await Prop.CheckAsync((d, _) => Task.CompletedTask);")),
            ("/repo/tests/Program.cs", setting.StartsWith("top-level", StringComparison.Ordinal) ? "Console.WriteLine(\"ready\");\n" : "namespace Shop.Tests;\n\npublic static class Nothing { }\n"),
        ], options => setting.StartsWith("top-level", StringComparison.Ordinal)
            ? options.WithOutputKind(OutputKind.ConsoleApplication)
            : options.WithNullableContextOptions(NullableContextOptions.Disable));

        Assert.IsEmpty(build.Errors, $"{setting}:\n{string.Join("\n", build.Errors)}");
        Assert.IsEmpty(build.ProofmarkDiagnostics, $"{setting}:\n{string.Join("\n", build.ProofmarkDiagnostics)}");
    }

    /// <summary>Q395: 다른 소스 생성기가 함께 있어도 정당한 property에 PMG011이 나지 않는다.</summary>
    [TestMethod]
    public void Legitimate_property_next_to_another_generator_gets_no_PMG011()
    {
        var driver = Sample.Driver().AddGenerators([new HelperGenerator().AsSourceGenerator()]);
        var (_, build) = Sample.Run(driver, Sample.Compilation([(Sample.DefaultPath, Props("[Proposition]\n    public void P() => Prop.Check(d => { });"))]));

        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        Assert.IsEmpty(build.ProofmarkDiagnostics, string.Join("\n", build.ProofmarkDiagnostics));
    }

    /// <summary>사용자의 다른 소스 생성기: Proofmark와 관계없는 형식 하나를 더한다.</summary>
    sealed class HelperGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterSourceOutput(context.CompilationProvider, static (output, _) => output.AddSource("Helper.g.cs",
                "namespace Shop.Tests;\n\npublic static class Helper\n{\n    public static int One => 1;\n}\n"));
    }

    /// <summary>사용자의 다른 소스 생성기: 평범한 소스 출력으로 숨긴 진입점을 부르는 코드를 더한다.</summary>
    sealed class ForgingGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterSourceOutput(context.CompilationProvider, static (output, _) => output.AddSource("Forger.g.cs",
                "namespace Shop.Tests;\n\npublic static class Forger\n{\n    public static void Forge() => global::Proofmark.PropertyEntry.Check(\"Shop.Tests.OrderProperties.P\", d => { }, null, typeof(Forger).Assembly);\n}\n"));
    }

    /// <summary>.editorconfig의 dotnet_diagnostic.ID.severity가 컴파일에 전하는 것과 같은 값. 파일마다, 그리고 전역으로 같은 심각도를 준다.</summary>
    sealed class SeverityOverride(string id, ReportDiagnostic severity) : SyntaxTreeOptionsProvider
    {
        public override GeneratedKind IsGenerated(SyntaxTree tree, CancellationToken cancellationToken) => GeneratedKind.Unknown;

        public override bool TryGetDiagnosticValue(SyntaxTree tree, string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic value) =>
            TryGetGlobalDiagnosticValue(diagnosticId, cancellationToken, out value);

        public override bool TryGetGlobalDiagnosticValue(string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic value)
        {
            value = diagnosticId == id ? severity : ReportDiagnostic.Default;
            return diagnosticId == id;
        }
    }

    [GeneratedRegex(@"^(?<id>PMG\d{3})\s*\|\s*Proofmark\s*\|\s*Error\s*\|")]
    private static partial Regex ReleaseRow();
}
