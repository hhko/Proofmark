using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Proofmark.Tests;

/// <summary>
/// #205: 본문이 다른 소스 생성기가 만든 멤버를 쓰는 property. Proofmark 생성기는 다른 생성기의 출력을 보지 못하고(모든 생성기가 같은 입력
/// 컴파일을 받는다), 분석기(PMG011)와 컴파일러는 본다. 그래서 생성기의 눈에는 [GeneratedRegex]의 부분 메서드에 구현이 없고,
/// JsonSerializerContext의 Default 같은 멤버는 아예 없다. 맞게 쓴 property는 그래도 등록되고(ID 목록, 가로챈 호출), 오류 없이 빌드되며,
/// 실행하면 그 ID로 돈다. 등록할 수 없는 property(ID, [Proposition], Prop.Check 호출, [Requirement]가 다른 생성기의 출력에 있다)는 실행까지 가지 않고
/// 빌드 오류로 까닭을 알린다.
/// 샘플은 SDK의 실제 생성기([GeneratedRegex], JsonSerializerContext, LoggerMessage, <see cref="Sample.SdkGenerators"/>)와 사용자 생성기(<see cref="OtherGenerators"/>)를 붙여 컴파일하고, 불러와 돌린다.
/// 샘플의 property는 생성된 코드가 제 일을 했을 때만 실패하므로, 실패 예외의 ID가 곧 "등록되어 생성된 코드와 함께 돌았다"는 증거다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>등록하지 못한 property의 빌드 오류는 새 규칙 PMG013이다. 다른 규칙처럼 오류이고 끌 수 없다. 메시지는 그 property의 ID(명시적 ID면 그 값)를 담는다.
/// 그 property에 PMG001, PMG003 같은 다른 까닭을 대지 않는다.</item>
/// <item>다른 생성기의 출력을 보아야 드러나는 잘못(기다리지 않는 생성된 Task, 겹친 ID)은 사용자 소스에서와 같은 규칙으로 알린다. 어느 규칙이든 한 번만 알린다.
/// 겹친 ID가 생성된 상수면 PMG006과 PMG013이 함께 나올 수 있다.</item>
/// <item>코드 해시는 사용자 소스에 적힌 것만 덮는다. 본문이 닿는 생성된 멤버의 뜻을 정하는 특성(JsonSerializerContext에 붙인 것)은 덮는다. 생성된 코드
/// 자체가 바뀌어 본문의 뜻이 달라질 수 있는 범위는 리포트의 "generated"가 알린다(판정 장비의 GeneratedMemberVerdictTests).</item>
/// <item>형식을 모르는 값에 쓴 사용자의 연산자, 인덱서, 생성자도 해시가 덮는다. foreach, await, using처럼 이름 없이 부르는 자리와, 생성된 메서드에 넘길 때의 변환과 컬렉션 식과 보간 처리기도
/// 같다. 어느 것인지 몰라 더 넓게 덮어도 된다. 얼마나 넓게 덮는지는 정하지 않고, 덮으면 안 되는 것(어셈블리 특성, 도구가 obj/에 쓴 이름, 닿지 않는 JsonSerializerContext, 형식을 적은 값의 이웃,
/// 모르는 값을 옮기거나 이름으로만 쓰는 본문의 이웃)만 본다. 그런 본문에서도 프로젝트의 암시적 변환은 덮어도 된다. obj/의 using과, 생성되었다는 머리말이 있어도 obj/ 밖에 있는 파일은 덮는다.
/// 형식을 적은 값에서 그런 자리가 해시에 들지 않는 것은 전부터 있던 구멍이고, 여기서 보지 않는다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class GeneratedMemberTests
{
    const string RegexGenerator = "System.Text.RegularExpressions.Generator";
    const string JsonGenerator = "System.Text.Json.SourceGeneration";
    const string LoggerGenerator = "Microsoft.Extensions.Logging.Generators";
    const string Unregistered = "PMG013";

    static readonly Lazy<IReadOnlyList<ISourceGenerator>> Sdk = new(() => Sample.SdkGenerators(RegexGenerator, JsonGenerator, LoggerGenerator));

    /// <summary>늘 실패하는 끝: 생성된 코드가 맞게 돌았을 때만 닿는다.</summary>
    const string Fail = "throw new InvalidOperationException(\"always\");";

    const string RegexUsings = "using System.Text.RegularExpressions;\n\n";

    const string JsonUsings = "using System.Collections.Generic;\nusing System.IO;\nusing System.Text.Json;\nusing System.Text.Json.Serialization;\n\n";

    const string Order = "\npublic sealed record Order(int Total);\n";

    const string OrderJson = "\n[JsonSerializable(typeof(Order))]\ninternal partial class OrderJson : JsonSerializerContext;\n";

    /// <summary>SDK 생성기와 <paramref name="others"/>를 붙여 컴파일한다. 파일 경로는 /repo/tests/File{i}.cs다.</summary>
    static SampleBuild Compile(string[] sources, params ISourceGenerator[] others) =>
        Sample.Compile(sources.Select((source, i) => ($"/repo/tests/File{i}.cs", source)), generators: [.. Sdk.Value, .. others]);

    /// <summary>
    /// 맞게 쓴 property: 오류도 PMG 진단도 없고, 공개 진입점 호출이 모두 가로채졌고, 생성된 모듈 초기화가 그 ID를 등록하고, 돌리면 그 ID로 실패한다.
    /// </summary>
    static void AssertRegisteredAndRuns(SampleBuild build, string expectedId, string member = "P")
    {
        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        Assert.IsEmpty(build.ProofmarkDiagnostics, string.Join("\n", build.ProofmarkDiagnostics));
        var passed = build.AssertIntercepted();
        Assert.Contains(expectedId, passed, "The interceptor must pass the property ID.");
        Assert.IsNotNull(RegisteredId(build, expectedId), $"The module initializer must register {expectedId}.\n{build.GeneratedText}");
        using var sample = build.Load();
        sample.Initialize();
        Assert.AreEqual(expectedId, sample.FailingId(member));
    }

    /// <summary>등록하지 못한 property: 빌드가 PMG013 오류로 멈추고, 메시지가 ID를 대며, 다른 PMG 까닭을 대지 않는다.</summary>
    static void AssertUnregisteredFailsTheBuild(SampleBuild build, string id)
    {
        var all = string.Join("\n", build.Diagnostics);
        var found = build.Diagnostics.Where(d => d.Id == Unregistered).ToList();
        Assert.IsNotEmpty(found, $"A property that cannot be registered must fail the build with {Unregistered}.\n{all}");
        Assert.HasCount(1, found, "Say it once.\n" + all);
        Assert.IsTrue(found.All(d => d.Severity == DiagnosticSeverity.Error && !d.IsSuppressed), all);
        Assert.IsTrue(found.Any(d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains(id, StringComparison.Ordinal)),
            $"The message must name property {id}.\n{all}");
        Assert.IsEmpty(build.ProofmarkDiagnostics.Where(d => d.Id != Unregistered).ToList(), "Give the real reason only.\n" + all);
    }

    /// <summary>생성된 모듈 초기화가 <paramref name="id"/>를 등록했으면 그 ID, 아니면 null. 등록 호출의 나머지 인자는 보지 않는다.</summary>
    static string? RegisteredId(SampleBuild build, string id)
    {
        var literal = Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(id, quote: true);
        return build.GeneratedText.Contains("PropertyRegistry.Register(typeof(Propositions).Assembly, " + literal, StringComparison.Ordinal) ? id : null;
    }

    // ---- [GeneratedRegex] ----

    public static IEnumerable<object[]> RegexUses() =>
    [
        ["static partial method in the property type", "Shop.Tests.OrderProperties.P", (string[])[RegexUsings + $$"""
            namespace Shop.Tests;

            public partial class OrderProperties
            {
                [GeneratedRegex(@"^\d+$")]
                private static partial Regex Digits();

                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    if (Digits().IsMatch(d.Draw(Gen.Int(0, 9)).ToString())) {{Fail}}
                });
            }
            """]],
        ["partial property", "Shop.Tests.OrderProperties.P", (string[])[RegexUsings + $$"""
            namespace Shop.Tests;

            public partial class OrderProperties
            {
                [GeneratedRegex(@"^\d+$")]
                private static partial Regex Digits { get; }

                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    if (Digits.IsMatch(d.Draw(Gen.Int(0, 9)).ToString())) {{Fail}}
                });
            }
            """]],
        ["member of another type in another file", "Shop.Tests.OrderProperties.P", (string[])[
            $$"""
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    if (Patterns.Digits().IsMatch(d.Draw(Gen.Int(0, 9)).ToString())) {{Fail}}
                });
            }
            """,
            RegexUsings + """
            namespace Shop.Tests;

            internal static partial class Patterns
            {
                [GeneratedRegex(@"^\d+$")]
                internal static partial Regex Digits();
            }
            """]],
        ["nested type", "Shop.Tests.Outer+Inner.P", (string[])[RegexUsings + $$"""
            namespace Shop.Tests;

            public partial class Outer
            {
                public partial class Inner
                {
                    [GeneratedRegex(@"^\d+$")]
                    private static partial Regex Digits();

                    [Proposition]
                    public void P() => Prop.Check(d =>
                    {
                        if (Digits().IsMatch(d.Draw(Gen.Int(0, 9)).ToString())) {{Fail}}
                    });
                }
            }
            """]],
        ["reached through a helper", "Shop.Tests.OrderProperties.P", (string[])[RegexUsings + $$"""
            namespace Shop.Tests;

            public partial class OrderProperties
            {
                [GeneratedRegex(@"^\d+$")]
                private static partial Regex Digits();

                static bool IsNumber(string text) => Digits().IsMatch(text);

                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    if (IsNumber(d.Draw(Gen.Int(0, 9)).ToString())) {{Fail}}
                });
            }
            """]],
        ["generic property method", "Shop.Tests.OrderProperties.P`1", (string[])[RegexUsings + $$"""
            namespace Shop.Tests;

            public partial class OrderProperties
            {
                [GeneratedRegex(@"^\d+$")]
                private static partial Regex Digits();

                [Proposition]
                public void P<T>() => Prop.Check(d =>
                {
                    if (Digits().IsMatch(d.Draw(Gen.Int(0, 9)).ToString())) {{Fail}}
                });
            }
            """]],
        ["inside a generator lambda", "Shop.Tests.OrderProperties.P", (string[])[RegexUsings + $$"""
            namespace Shop.Tests;

            public partial class OrderProperties
            {
                [GeneratedRegex(@"^\d+$")]
                private static partial Regex Digits();

                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    if (d.Draw(Gen.Int(0, 9).Select(i => Digits().IsMatch(i.ToString())))) {{Fail}}
                });
            }
            """]],
        ["async body", "Shop.Tests.OrderProperties.P", (string[])[RegexUsings + $$"""
            namespace Shop.Tests;

            public partial class OrderProperties
            {
                [GeneratedRegex(@"^\d+$")]
                private static partial Regex Digits();

                [Proposition]
                public async Task P() => await Prop.CheckAsync(async (d, cancellationToken) =>
                {
                    await Task.Yield();
                    if (Digits().IsMatch(d.Draw(Gen.Int(0, 9)).ToString())) {{Fail}}
                });
            }
            """]],
    ];

    /// <summary>완료 조건 1: 본문이 [GeneratedRegex]의 멤버를 써도 property가 등록되고 그 ID로 돈다.</summary>
    [TestMethod]
    [DynamicData(nameof(RegexUses))]
    public void Body_using_a_GeneratedRegex_member_is_registered_and_runs(string use, string id, string[] sources)
    {
        AssertRegisteredAndRuns(Compile(sources), id);
    }

    // ---- JsonSerializerContext ----

    public static IEnumerable<object[]> JsonUses() =>
    [
        ["Default and a type info as an argument", (string[])[JsonUsings + $$"""
            namespace Shop.Tests;
            {{Order}}{{OrderJson}}
            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    var text = JsonSerializer.Serialize(new Order(d.Draw(Gen.Int(1, 9))), OrderJson.Default.Order);
                    if (text.Contains("\"Total\"", StringComparison.Ordinal)) {{Fail}}
                });
            }
            """]],
        ["context nested in the property type", (string[])[JsonUsings + $$"""
            namespace Shop.Tests;
            {{Order}}
            public partial class OrderProperties
            {
                [JsonSerializable(typeof(Order))]
                internal partial class Json : JsonSerializerContext;

                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    var text = JsonSerializer.Serialize(new Order(d.Draw(Gen.Int(1, 9))), Json.Default.Order);
                    if (text.Contains("\"Total\"", StringComparison.Ordinal)) {{Fail}}
                });
            }
            """]],
        ["type argument inferred from a generated member inside a generator lambda", (string[])[JsonUsings + $$"""
            namespace Shop.Tests;
            {{Order}}{{OrderJson}}
            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    var order = d.Draw(Gen.Int(1, 9).Select(i => JsonSerializer.Deserialize("{\"Total\":" + i + "}", OrderJson.Default.Order)!));
                    if (order.Total > 0) {{Fail}}
                });
            }
            """]],
        ["generated member of a generic type", (string[])[JsonUsings + $$"""
            namespace Shop.Tests;
            {{Order}}
            [JsonSerializable(typeof(List<Order>))]
            internal partial class OrderJson : JsonSerializerContext;

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    var text = JsonSerializer.Serialize(new List<Order> { new(d.Draw(Gen.Int(1, 9))) }, OrderJson.Default.ListOrder);
                    if (text.StartsWith("[", StringComparison.Ordinal)) {{Fail}}
                });
            }
            """]],
        ["options on the context", (string[])[JsonUsings + $$"""
            namespace Shop.Tests;
            {{Order}}
            [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
            [JsonSerializable(typeof(Order))]
            internal partial class OrderJson : JsonSerializerContext;

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    var text = JsonSerializer.Serialize(new Order(d.Draw(Gen.Int(1, 9))), OrderJson.Default.Order);
                    if (text.Contains("\"total\"", StringComparison.Ordinal)) {{Fail}}
                });
            }
            """]],
        ["async body", (string[])[JsonUsings + $$"""
            namespace Shop.Tests;
            {{Order}}{{OrderJson}}
            public class OrderProperties
            {
                [Proposition]
                public async Task P() => await Prop.CheckAsync(async (d, cancellationToken) =>
                {
                    using var stream = new MemoryStream();
                    await JsonSerializer.SerializeAsync(stream, new Order(d.Draw(Gen.Int(1, 9))), OrderJson.Default.Order, cancellationToken);
                    if (stream.Length > 0) {{Fail}}
                });
            }
            """]],
    ];

    /// <summary>완료 조건 2: 본문이 JsonSerializerContext의 멤버를 써도 property가 등록되고 그 ID로 돈다.</summary>
    [TestMethod]
    [DynamicData(nameof(JsonUses))]
    public void Body_using_a_JsonSerializerContext_member_is_registered_and_runs(string use, string[] sources)
    {
        AssertRegisteredAndRuns(Compile(sources), "Shop.Tests.OrderProperties.P");
    }

    // ---- LoggerMessage ----

    /// <summary>LoggerMessage가 쓰는 ILogger는 net11.0 공유 프레임워크(Microsoft.Extensions.Logging.Abstractions)에 있다. 메시지를 모으는 사용자 로거.</summary>
    const string Capture = """

        public sealed class Capture : ILogger
        {
            public System.Collections.Generic.List<string> Lines { get; } = [];

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                Lines.Add(formatter(state, exception));
        }
        """;

    public static IEnumerable<object[]> LoggerUses() =>
    [
        ["static partial method that takes the logger", (string[])["using System.Linq;\nusing Microsoft.Extensions.Logging;\n\n" + $$"""
            namespace Shop.Tests;
            {{Capture}}

            internal static partial class Log
            {
                [LoggerMessage(Level = LogLevel.Information, Message = "Total {Total}")]
                internal static partial void Total(ILogger logger, int total);
            }

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    var capture = new Capture();
                    var total = d.Draw(Gen.Int(1, 9));
                    Log.Total(capture, total);
                    if (capture.Lines.Single() == "Total " + total) {{Fail}}
                });
            }
            """]],
        ["instance partial method that reads a logger field", (string[])["using System.Linq;\nusing Microsoft.Extensions.Logging;\n\n" + $$"""
            namespace Shop.Tests;
            {{Capture}}

            internal sealed partial class OrderLog
            {
                private readonly ILogger _logger;

                public OrderLog(ILogger logger) => _logger = logger;

                [LoggerMessage(Level = LogLevel.Warning, Message = "Empty order {Id}")]
                internal partial void Empty(int id);
            }

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    var capture = new Capture();
                    var id = d.Draw(Gen.Int(1, 9));
                    new OrderLog(capture).Empty(id);
                    if (capture.Lines.Single() == "Empty order " + id) {{Fail}}
                });
            }
            """]],
    ];

    /// <summary>본문이 LoggerMessage가 채운 부분 메서드를 써도 property가 등록되고 그 ID로 돈다.</summary>
    [TestMethod]
    [DynamicData(nameof(LoggerUses))]
    public void Body_using_a_LoggerMessage_member_is_registered_and_runs(string use, string[] sources)
    {
        AssertRegisteredAndRuns(Compile(sources), "Shop.Tests.OrderProperties.P");
    }

    // ---- 사용자 생성기 ----

    const string GeneratedHead = "// <auto-generated/>\nusing System;\nusing System.Threading.Tasks;\nusing Proofmark;\n\nnamespace Shop.Tests;\n\n";

    public static IEnumerable<object[]> UserGeneratorUses() =>
    [
        ["partial method implemented by the generator",
            $$"""
            namespace Shop.Tests;

            public static partial class Numbers
            {
                public static partial int Answer();
            }

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d => { if (Numbers.Answer() == 42) {{Fail}} });
            }
            """,
            GeneratedHead + "public static partial class Numbers\n{\n    public static partial int Answer() => 42;\n}\n"],
        ["partial property implemented by the generator",
            $$"""
            namespace Shop.Tests;

            public static partial class Numbers
            {
                public static partial int Answer { get; }
            }

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d => { if (Numbers.Answer == 42) {{Fail}} });
            }
            """,
            GeneratedHead + "public static partial class Numbers\n{\n    public static partial int Answer { get => 42; }\n}\n"],
        ["type the generator writes",
            $$"""
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d => { if (Generated.Answer() == 42) {{Fail}} });
            }
            """,
            GeneratedHead + "internal static class Generated\n{\n    public static int Answer() => 42;\n}\n"],
        ["generic method the generator writes",
            $$"""
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d => { if (Same.Of(d.Draw(Gen.Int(1, 9))) > 0) {{Fail}} });
            }
            """,
            GeneratedHead + "internal static class Same\n{\n    public static T Of<T>(T value) => value;\n}\n"],
        ["generic type the generator writes",
            $$"""
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d => { if (new Box<int>(d.Draw(Gen.Int(1, 9))).Value > 0) {{Fail}} });
            }
            """,
            GeneratedHead + "internal sealed class Box<T>(T value)\n{\n    public T Value => value;\n}\n"],
        ["extension method the generator writes",
            $$"""
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d => { if (d.Draw(Gen.Int(1, 9)).Doubled() % 2 == 0) {{Fail}} });
            }
            """,
            GeneratedHead + "internal static class Doubling\n{\n    public static int Doubled(this int value) => value * 2;\n}\n"],
        ["nested type the generator adds to the property type",
            $$"""
            namespace Shop.Tests;

            public partial class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d => { if (Table.Answer == 42) {{Fail}} });
            }
            """,
            GeneratedHead + "public partial class OrderProperties\n{\n    internal static class Table\n    {\n        public const int Answer = 42;\n    }\n}\n"],
        ["body is a method group the generator writes",
            """
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(Bodies.Always);
            }
            """,
            GeneratedHead + "internal static class Bodies\n{\n    public static void Always(Drawer d) => throw new InvalidOperationException(\"always\");\n}\n"],
        ["async body awaits a method the generator writes",
            $$"""
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                public async Task P() => await Prop.CheckAsync(async (d, cancellationToken) => { if (await Generated.AnswerAsync() == 42) {{Fail}} });
            }
            """,
            GeneratedHead + "internal static class Generated\n{\n    public static async Task<int> AnswerAsync() { await Task.Yield(); return 42; }\n}\n"],
        ["body waits for the Task of a method the generator writes",
            $$"""
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d => { if (Generated.AnswerAsync().GetAwaiter().GetResult() == 42) {{Fail}} });
            }
            """,
            GeneratedHead + "internal static class Generated\n{\n    public static async Task<int> AnswerAsync() { await Task.Yield(); return 42; }\n}\n"],
        ["expression lambda calls a void method the generator writes",
            """
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                public void P() => Prop.Check(d => Bodies.Always(d));
            }
            """,
            GeneratedHead + "internal static class Bodies\n{\n    public static void Always(Drawer d) => throw new InvalidOperationException(\"always\");\n}\n"],
        ["CheckAsync awaited with a generated constant that lets failures through",
            $$"""
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                public async Task P() => await Prop.CheckAsync((d, cancellationToken) => { {{Fail}} }).ConfigureAwait(Options.Yielding);
            }
            """,
            GeneratedHead + "internal static class Options\n{\n    public const ConfigureAwaitOptions Yielding = ConfigureAwaitOptions.ForceYielding;\n}\n"],
        ["generated method named Check called beside the entry call",
            $$"""
            namespace Shop.Tests;

            public partial class OrderProperties
            {
                [Proposition]
                public void P()
                {
                    Check(3);
                    Prop.Check(d => { {{Fail}} });
                }
            }
            """,
            GeneratedHead + "public partial class OrderProperties\n{\n    static void Check(int count) { }\n}\n"],
    ];

    /// <summary>
    /// 사용자 생성기의 멤버(LoggerMessage처럼 부분 멤버를 채우는 것 포함): 부분 멤버, 생성기가 쓴 형식, 제네릭, 확장 메서드, property 형식에 더한 중첩 형식,
    /// 본문으로 넘긴 메서드 그룹, async 본문. property를 쓴 [Proposition] 메서드와 Prop.Check 호출은 사용자 소스에 있으므로 등록할 수 있다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(UserGeneratorUses))]
    public void Body_using_a_member_of_a_user_generator_is_registered_and_runs(string use, string source, string generated)
    {
        AssertRegisteredAndRuns(Compile([source], OtherGenerators.Adding(generated)), "Shop.Tests.OrderProperties.P");
    }

    /// <summary>한 컴파일에 여러 생성기의 멤버를 쓰는 property 여럿과, 생성된 코드를 쓰지 않는 property가 함께 있어도 모두 등록되고 돈다.</summary>
    [TestMethod]
    public void Properties_using_several_generators_are_all_registered()
    {
        const string source = RegexUsings + JsonUsings + $$"""
            namespace Shop.Tests;
            {{Order}}{{OrderJson}}
            public partial class OrderProperties
            {
                [GeneratedRegex(@"^\d+$")]
                private static partial Regex Digits();

                [Proposition]
                public void UsesRegex() => Prop.Check(d => { if (Digits().IsMatch("7")) {{Fail}} });

                [Proposition]
                public void UsesJson() => Prop.Check(d => { if (JsonSerializer.Serialize(new Order(1), OrderJson.Default.Order).Length > 0) {{Fail}} });

                [Proposition]
                public void UsesUserGenerator() => Prop.Check(d => { if (Generated.Answer() == 42) {{Fail}} });

                [Proposition]
                public void Plain() => Prop.Check(d => { {{Fail}} });
            }
            """;
        var build = Compile([source], OtherGenerators.Adding(GeneratedHead + "internal static class Generated\n{\n    public static int Answer() => 42;\n}\n"));

        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        Assert.IsEmpty(build.ProofmarkDiagnostics, string.Join("\n", build.ProofmarkDiagnostics));
        Assert.HasCount(4, build.AssertIntercepted());
        using var sample = build.Load();
        sample.Initialize();
        foreach (var member in (string[])["UsesRegex", "UsesJson", "UsesUserGenerator", "Plain"])
            Assert.AreEqual("Shop.Tests.OrderProperties." + member, sample.FailingId(member));
    }

    // ---- 등록하지 못하는 property ----

    public static IEnumerable<object[]> UnregisterableProperties() =>
    [
        ["the whole [Proposition] method is generated", "Shop.Tests.OrderProperties.Generated",
            "namespace Shop.Tests;\n\npublic partial class OrderProperties\n{\n}\n",
            GeneratedHead + $$"""
            public partial class OrderProperties
            {
                [Proposition]
                public void Generated() => Prop.Check(d => { {{Fail}} });
            }
            """],
        ["the part that calls Prop.Check is generated", "Shop.Tests.OrderProperties.P",
            "namespace Shop.Tests;\n\npublic partial class OrderProperties\n{\n    [Proposition]\n    public partial void P();\n}\n",
            GeneratedHead + $$"""
            public partial class OrderProperties
            {
                public partial void P() => Prop.Check(d => { {{Fail}} });
            }
            """],
        ["[Proposition] is on the generated part", "Shop.Tests.OrderProperties.P",
            $$"""
            namespace Shop.Tests;

            public partial class OrderProperties
            {
                public partial void P() => Prop.Check(d => { {{Fail}} });
            }
            """,
            GeneratedHead + "public partial class OrderProperties\n{\n    [Proposition]\n    public partial void P();\n}\n"],
        ["the explicit ID is a generated constant", "orders.total",
            $$"""
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition(Id = Ids.Total)]
                public void P() => Prop.Check(d => { {{Fail}} });
            }
            """,
            GeneratedHead + "internal static class Ids\n{\n    public const string Total = \"orders.total\";\n}\n"],
        ["a requirement is a generated constant", "Shop.Tests.OrderProperties.P",
            $$"""
            namespace Shop.Tests;

            public class OrderProperties
            {
                [Proposition]
                [Requirement(Requirements.Total)]
                public void P() => Prop.Check(d => { {{Fail}} });
            }
            """,
            GeneratedHead + "internal static class Requirements\n{\n    public const string Total = \"req~order-total~1\";\n}\n"],
    ];

    /// <summary>
    /// 완료 조건 4: property의 ID, [Proposition], Prop.Check 호출, [Requirement] 중 하나가 다른 생성기의 출력에 있으면 Proofmark 생성기는 그것을 보지 못해
    /// 등록할 수 없다. 그런 property는 실행까지 가지 않는다. 빌드가 그 property를 대며 PMG013으로 멈추고, 보지 못한 탓에 생긴 엉뚱한 까닭
    /// (PMG003 "Prop.Check를 부르지 않는다", PMG001 "[Proposition] 밖에서 부른다", 잘못된 ID나 빠진 요구사항으로 한 등록)을 대지 않는다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(UnregisterableProperties))]
    public void Property_that_cannot_be_registered_fails_the_build_with_the_reason(string where, string id, string source, string generated)
    {
        var build = Compile([source], OtherGenerators.Adding(generated));

        AssertUnregisteredFailsTheBuild(build, id);
    }

    /// <summary>
    /// 완료 조건 4: 사용자 소스에서는 바깥 네임스페이스의 상수로 풀리던 이름이, 다른 생성기가 가까운 네임스페이스에 같은 이름을 더하면 다른 값이 된다. Proofmark 생성기는 옛 값으로 등록했으므로 그
    /// ID와 요구사항은 틀렸다. 풀리지 않는 이름이 없어 생성기는 이상을 모른다. 조용히 넘기면 다른 ID나 다른 요구사항의 증거가 된다.
    /// </summary>
    [TestMethod]
    [DataRow("ID", "[Proposition(Id = Names.One)]", "orders.near", "[Proposition]")]
    [DataRow("requirement", "[Proposition(Id = \"orders.total\")]\n    [Requirement(Names.One)]", "orders.total", "[Requirement]")]
    public void Property_registered_with_a_value_that_generated_code_changes_fails_the_build(string what, string attributes, string id, string attribute)
    {
        var build = Compile(
            ["namespace Shop\n{\n    internal static class Names { public const string One = \"orders.far\"; }\n}\n\nnamespace Shop.Tests\n{\n    public class OrderProperties\n    {\n    " + attributes
                + "\n    public void P() => Prop.Check(d => { });\n    }\n}\n"],
            OtherGenerators.Adding("namespace Shop.Tests;\n\ninternal static class Names\n{\n    public const string One = \"orders.near\";\n}\n"));

        Assert.IsEmpty(build.Errors.Where(d => d.Id.StartsWith("CS", StringComparison.Ordinal)).ToList(), $"Precondition: the compiler accepts the {what}.\n{string.Join("\n", build.Diagnostics)}");
        // 틀린 ID로 등록한 호출에는 PMG011도 함께 난다. 까닭은 PMG013이 대므로 그것은 정하지 않는다.
        var found = build.ProofmarkDiagnostics.Where(d => d.Id == Unregistered && d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.HasCount(1, found, $"{what}:\n{string.Join("\n", build.Diagnostics)}");
        var message = found[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains(id, message, what);
        Assert.Contains(attribute, message, "Name the attribute whose value changed.");
    }

    /// <summary>다른 생성기의 코드가 더해지면, Proofmark 생성기가 가로챈 호출이 그 property의 것이 아니게 되는 소스.</summary>
    public static IEnumerable<object[]> PropertiesWhoseInterceptedCallIsNotTheirs() =>
    [
        ["another call becomes the entry call", "Its call to Prop.Check", (string[])["Shop.Tests.OrderProperties.P"],
            "namespace Shop.Tests;\n\npublic class OrderProperties\n{\n    [Proposition]\n    public void P() { Prop.Check(d => { }); Entry.Check(d => { }); }\n}\n",
            "global using Entry = Proofmark.Prop;\n\nnamespace Shop.Tests;\n\ninternal static class Prop\n{\n    public static void Check(System.Action<Proofmark.Drawer> body, Proofmark.PropertyOptions? options = null) { }\n}\n"],
        ["two properties exchange their IDs", "Its Id", (string[])["orders.a", "orders.b"],
            "namespace Shop\n{\n    internal static class Names { public const string One = \"orders.a\"; public const string Two = \"orders.b\"; }\n}\n\nnamespace Shop.Tests\n{\n    public class OrderProperties\n    {\n        [Proposition(Id = Names.One)]\n        public void P() => Prop.Check(d => { });\n\n        [Proposition(Id = Names.Two)]\n        public void Q() => Prop.Check(d => { });\n    }\n}\n",
            "namespace Shop.Tests;\n\ninternal static class Names\n{\n    public const string One = \"orders.b\";\n    public const string Two = \"orders.a\";\n}\n"],
    ];

    /// <summary>
    /// 완료 조건 4: 가로챈 호출이 완성된 코드에서는 진입점 호출이 아니거나, 다른 property의 ID로 가로챈 것이다. 숨은 진입점을 부른다는 PMG011도 함께 나지만 사용자는 그것을 부르지 않았으므로 고칠
    /// 곳을 알 수 없다. 빌드는 property마다 PMG013 하나로 다른 생성기의 코드에 달린 부분을 댄다. ID가 달라졌는데 호출을 대면 사용자는 제 소스에 이미 있는 호출을 보며 고칠 곳을 찾지 못한다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(PropertiesWhoseInterceptedCallIsNotTheirs))]
    public void Property_whose_intercepted_call_is_not_its_own_fails_the_build_with_the_reason(string what, string part, string[] ids, string source, string generated)
    {
        var build = Compile([source], OtherGenerators.Adding(generated));

        var all = $"{what}:\n{string.Join("\n", build.Diagnostics)}";
        Assert.IsEmpty(build.Errors.Where(d => d.Id.StartsWith("CS", StringComparison.Ordinal)).ToList(), "Precondition: the compiler accepts the code. " + all);
        var reasons = build.ProofmarkDiagnostics.Where(d => d.Id == Unregistered && d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.HasCount(ids.Length, reasons, all);
        foreach (var id in ids) Assert.Contains(part + " depends on code that another source generator writes", Assert.ContainsSingle(r => r.Contains(id, StringComparison.Ordinal), reasons, all), all);
    }

    /// <summary>
    /// 완료 조건 4: Proofmark 생성기가 예외로 끝나면 컴파일러는 경고(CS8785)만 내고 아무 property도 등록되지 않는다. 분석기가 그 까닭을 오류로 알려야 실행까지 가지 않는다. 생성기를 붙이지
    /// 않은 컴파일로 흉내 낸다. 출력이 없는 것은 같다.
    /// </summary>
    [TestMethod]
    public void Property_in_a_build_whose_generator_did_not_finish_fails_the_build()
    {
        var compilation = Sample.Compilation([(Sample.DefaultPath, "namespace Shop.Tests;\n\npublic class OrderProperties\n{\n    [Proposition]\n    public void P() => Prop.Check(d => { });\n}\n")]);

        var (_, build) = Sample.Run(CSharpGeneratorDriver.Create([], parseOptions: Sample.ParseOptions), compilation);

        AssertUnregisteredFailsTheBuild(build, "Shop.Tests.OrderProperties.P");
        Assert.Contains("CS8785", build.ProofmarkDiagnostics[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture), "The message must tell where to look.");
    }

    /// <summary>
    /// 완료 조건 4: 분석기는 생성기가 이미 오류를 냈는지를 생성된 파일의 주석에서 읽는다. 사용자가 이름이 같은 파일에 그 주석을 적어도 등록하지 못한 property를 조용히 넘기지 않는다.
    /// </summary>
    [TestMethod]
    public void File_named_like_the_generated_one_does_not_silence_a_property_that_cannot_be_registered()
    {
        const string Forged = "// Proofmark reported errors in this project.\nnamespace Shop.Tests;\n\ninternal static class Nothing { }\n";
        var compilation = Sample.Compilation([(Sample.DefaultPath, "namespace Shop.Tests;\n\npublic class OrderProperties\n{\n    [Proposition(Id = Ids.Total)]\n    public void P() => Prop.Check(d => { });\n}\n")])
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText(Forged, Sample.ParseOptions, "/repo/tests/Proofmark.Propositions.g.cs", Encoding.UTF8));

        var (_, build) = Sample.Run(Sample.Driver().AddGenerators([OtherGenerators.Adding("namespace Shop.Tests;\n\ninternal static class Ids\n{\n    public const string Total = \"orders.total\";\n}\n")]), compilation);

        AssertUnregisteredFailsTheBuild(build, "orders.total");
    }

    public static IEnumerable<object[]> GeneratedMembersNamedCheck() =>
    [
        ["method the generator adds to the property type",
            "namespace Shop.Tests;\n\npublic partial class OrderProperties\n{\n    [Proposition]\n    public void P() => Check(3);\n}\n",
            GeneratedHead + "public partial class OrderProperties\n{\n    static void Check(int count) { }\n}\n"],
        ["method inherited from a type the generator writes",
            "namespace Shop.Tests;\n\npublic class OrderProperties : Checks\n{\n    [Proposition]\n    public void P() => Check(3);\n}\n",
            GeneratedHead + "public class Checks\n{\n    protected static void Check(int count) { }\n}\n"],
        ["method of a type the generator writes",
            "namespace Shop.Tests;\n\npublic class OrderProperties\n{\n    [Proposition]\n    public void P() => Checks.Check(3);\n}\n",
            GeneratedHead + "internal static class Checks\n{\n    public static void Check(int count) { }\n}\n"],
    ];

    /// <summary>
    /// 완료 조건 4: 이름이 Check인 생성된 멤버만 부르는 property는 Prop.Check를 부르지 않는다. Proofmark 생성기의 눈에는 그 이름이 풀리지 않아 컴파일러 오류가
    /// 설명할 호출처럼 보이지만, 그 오류는 나지 않는다. 빌드가 알리지 않으면 등록되지 않은 채 증거 없이 통과한다. 까닭은 하나이고 그 property를 댄다. 부르지
    /// 않는다(PMG003)와 등록할 수 없다(PMG013) 가운데 어느 것인지는 정하지 않는다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(GeneratedMembersNamedCheck))]
    public void Property_that_calls_only_a_generated_member_named_Check_fails_the_build(string member, string source, string generated)
    {
        var build = Compile([source], OtherGenerators.Adding(generated));

        var all = $"{member}:\n{string.Join("\n", build.Diagnostics)}";
        Assert.IsEmpty(build.Errors.Where(d => d.Id.StartsWith("CS", StringComparison.Ordinal)).ToList(), "Precondition: the compiler accepts the call. " + all);
        Assert.HasCount(1, build.ProofmarkDiagnostics, all);
        var found = build.ProofmarkDiagnostics[0];
        Assert.Contains(found.Id, (string[])["PMG003", Unregistered], all);
        Assert.AreEqual(DiagnosticSeverity.Error, found.Severity, all);
        Assert.Contains("Shop.Tests.OrderProperties.P", found.GetMessage(System.Globalization.CultureInfo.InvariantCulture), all);
    }

    // ---- 다른 생성기의 출력을 보아야 드러나는 잘못 ----

    /// <summary>다른 생성기가 쓴 것들. 사용자 소스에 있었다면 Proofmark 생성기가 잘못을 알아본다.</summary>
    const string Made = GeneratedHead + """
        internal static class Made
        {
            public const ConfigureAwaitOptions Quiet = ConfigureAwaitOptions.SuppressThrowing;

            public const string Same = "Same";

            public const string IdOfQ = "Shop.Tests.OrderProperties.Q";

            public static ConfigureAwaitOptions Options => ConfigureAwaitOptions.None;

            public static async Task AnswerAsync() { await Task.Yield(); throw new InvalidOperationException("lost"); }

            public static async Task<int> CountAsync() { await Task.Yield(); throw new InvalidOperationException("lost"); }

            public static ValueTask SaveAsync() => ValueTask.FromException(new InvalidOperationException("lost"));

            public static async void Void(Drawer d) { await Task.Yield(); throw new InvalidOperationException("lost"); }
        }

        public sealed class Kind;
        """;

    static string InProperties(string members) => "namespace Shop.Tests;\n\npublic partial class OrderProperties\n{\n    " + members + "\n}\n";

    public static IEnumerable<object[]> MistakesSeenThroughGeneratedCode() =>
    [
        // 본문이 기다리지 않는 것: 실패가 사라지고 통과한다
        ["expression lambda returning the Task of a generated method", "PMG009", "CheckAsync", InProperties("[Proposition]\n    public void P() => Prop.Check(d => Made.AnswerAsync());"), Made],
        ["expression lambda returning the Task<int> of a generated method", "PMG009", "CheckAsync", InProperties("[Proposition]\n    public void P() => Prop.Check(d => Made.CountAsync());"), Made],
        ["statement lambda dropping the Task of a generated method", "PMG009", "CheckAsync", InProperties("[Proposition]\n    public void P() => Prop.Check(d => { Made.AnswerAsync(); });"), Made],
        ["statement lambda discarding the ValueTask of a generated method with _ =", "PMG009", "CheckAsync", InProperties("[Proposition]\n    public void P() => Prop.Check(d => { _ = Made.SaveAsync(); });"), Made],
        ["Task of a generated method in a local never read", "PMG009", "CheckAsync", InProperties("[Proposition]\n    public void P() => Prop.Check(d => { var pending = Made.AnswerAsync(); });"), Made],
        ["generated async void method as the body", "PMG009", "CheckAsync", InProperties("[Proposition]\n    public void P() => Prop.Check(Made.Void);"), Made],
        ["generated async void method as the body through a local", "PMG009", "CheckAsync", InProperties("[Proposition]\n    public void P() { Action<Drawer> body = Made.Void; Prop.Check(body); }"), Made],
        ["partial method whose generated implementation is async void", "PMG009", "CheckAsync", InProperties("[Proposition]\n    public void P() => Prop.Check(Body);\n\n    static partial void Body(Drawer d);"),
            GeneratedHead + "public partial class OrderProperties\n{\n    static async partial void Body(Drawer d) { await Task.Yield(); throw new InvalidOperationException(\"lost\"); }\n}\n"],

        // 기다려도 실패를 던지지 않는 CheckAsync
        ["CheckAsync awaited with a generated constant that suppresses throwing", "PMG008", "", InProperties("[Proposition]\n    public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(Made.Quiet);"), Made],
        ["CheckAsync awaited with a generated constant among other options", "PMG008", "",
            InProperties("[Proposition]\n    public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | Made.Quiet);"), Made],
        // 상수가 아니면 무엇인지 알 수 없다. 사용자 소스에서도 그렇다
        ["CheckAsync awaited with a generated property", "PMG008", "", InProperties("[Proposition]\n    public async Task P() => await Prop.CheckAsync((d, _) => Task.CompletedTask).ConfigureAwait(Made.Options);"), Made],

        ["parameter of a generated type", "PMG012", "kind", InProperties("[Proposition]\n    public void P(Kind kind) => Prop.Check(d => { });"), Made],
    ];

    /// <summary>
    /// 사용자 소스에 있으면 빌드가 막는 잘못은, 다른 생성기의 출력을 보아야 드러나도 같은 규칙으로 막는다. Proofmark 생성기의 눈에는 그 이름이 풀리지 않아
    /// 잘못인지 알 수 없다. 거기서 지나가면 기다리지 않은 본문의 실패가 사라지고 통과한다. 까닭은 하나이고 한 번만 알린다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(MistakesSeenThroughGeneratedCode))]
    public void Mistake_seen_only_through_generated_code_fails_the_build_with_the_same_rule(string mistake, string rule, string mentions, string source, string generated)
    {
        var build = Compile([source], OtherGenerators.Adding(generated));

        var all = $"{mistake}:\n{string.Join("\n", build.Diagnostics)}";
        Assert.IsEmpty(build.Errors.Where(d => d.Id.StartsWith("CS", StringComparison.Ordinal)).ToList(), "Precondition: the compiler accepts the code. " + all);
        Assert.HasCount(1, build.ProofmarkDiagnostics, all);
        var found = build.ProofmarkDiagnostics[0];
        Assert.AreEqual(rule, found.Id, all);
        Assert.AreEqual(DiagnosticSeverity.Error, found.Severity, all);
        Assert.Contains(mentions, found.GetMessage(System.Globalization.CultureInfo.InvariantCulture), all);
    }

    public static IEnumerable<object[]> DuplicateIdsSeenThroughGeneratedCode() =>
    [
        ["generated constant that differs only by case", InProperties("[Proposition(Id = \"same\")]\n    public void P() => Prop.Check(d => { });\n\n    [Proposition(Id = Made.Same)]\n    public void Q() => Prop.Check(d => { });")],
        ["the same generated constant twice", InProperties("[Proposition(Id = Made.Same)]\n    public void P() => Prop.Check(d => { });\n\n    [Proposition(Id = Made.Same)]\n    public void Q() => Prop.Check(d => { });")],
        ["generated constant equal to the generated ID of another property", InProperties("[Proposition(Id = Made.IdOfQ)]\n    public void P() => Prop.Check(d => { });\n\n    [Proposition]\n    public void Q() => Prop.Check(d => { });")],
    ];

    /// <summary>
    /// 다른 생성기가 쓴 상수를 보아야 겹치는 것을 아는 ID도 사용자 소스에서처럼 두 property의 이름 자리에 하나씩 알린다. 그런 상수를 ID로 쓴 property는 등록할
    /// 수도 없으므로 PMG013이 함께 나올 수 있다(<see cref="UnregisterableProperties"/>). 다른 까닭은 대지 않는다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(DuplicateIdsSeenThroughGeneratedCode))]
    public void Duplicate_ID_seen_only_through_generated_code_is_reported_on_both_properties(string where, string source)
    {
        var build = Compile([source], OtherGenerators.Adding(Made));

        var all = $"{where}:\n{string.Join("\n", build.Diagnostics)}";
        var names = build.Diagnostics.Where(d => d.Id == "PMG006").Select(d => d.Location.IsInSource ? d.Location.SourceTree!.GetText().ToString(d.Location.SourceSpan) : "outside the source").Order(StringComparer.Ordinal);
        Assert.AreEqual("P Q", string.Join(' ', names), all);
        Assert.IsEmpty(build.ProofmarkDiagnostics.Where(d => d.Id is not ("PMG006" or Unregistered)).ToList(), "Give the real reasons only. " + all);
        Assert.IsEmpty(build.ReportedTwice, all);
    }

    // ---- 코드 해시 ----

    /// <summary>
    /// 생성기가 정한 P의 코드 해시. 사용자 프로젝트처럼 분석기까지 붙여 오류 없이 빌드하고, 불러와 모듈 초기화가 등록한 값을 읽는다. SDK 생성기와 <paramref name="others"/>를 붙인다.
    /// </summary>
    static string HashOf(IEnumerable<(string Path, string Source)> files, params ISourceGenerator[] others)
    {
        using var sample = Sample.Compile(files, generators: [.. Sdk.Value, .. others]).Load();
        return RegisteredHash(sample);
    }

    /// <summary>모듈 초기화를 돌려, 그것이 등록한 P의 코드 해시를 읽는다.</summary>
    static string RegisteredHash(LoadedSample sample)
    {
        sample.Initialize();
        return PropertyRegistry.Owner(sample.Assembly)?.CodeHashOf("Shop.Tests.OrderProperties.P") ?? throw new AssertFailedException("The module initializer must register the code hash of P.");
    }

    /// <summary>
    /// 본문이 OrderJson에 닿는 property와, <paramref name="contexts"/>를 하나씩 담은 파일들. 본문은 생성된 멤버를 바로 쓰거나(<paramref name="helper"/>가 false),
    /// 그것을 쓰는 도우미를 부른다.
    /// </summary>
    static (string Path, string Source)[] JsonFiles(bool helper, params string[] contexts) =>
    [
        ("/repo/tests/OrderProperties.cs", JsonUsings + $$"""
            namespace Shop.Tests;
            {{Order}}
            public class OrderProperties
            {
                static string Write(Order order) => {{(helper ? "JsonSerializer.Serialize(order, OrderJson.Default.Order)" : "order.ToString()")}};

                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    var order = new Order(d.Draw(Gen.Int(1, 9)));
                    if ({{(helper ? "Write(order)" : "JsonSerializer.Serialize(order, OrderJson.Default.Order)")}}.Length > 0) {{Fail}}
                });
            }
            """),
        .. contexts.Select((context, i) => ($"/repo/tests/Json{i}.cs", JsonUsings + "namespace Shop.Tests;\n\n" + context)),
    ];

    /// <summary>JsonSerializerContext 선언 하나. 특성은 <paramref name="attributes"/>다.</summary>
    static string Context(string attributes, string name = "OrderJson") => attributes + "\ninternal partial class " + name + " : JsonSerializerContext;\n";

    const string CamelCase = "[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]\n";
    const string SnakeCase = "[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]\n";
    const string OfOrder = "[JsonSerializable(typeof(Order))]";

    public static IEnumerable<object[]> ContextAttributeChanges() =>
        ((bool[])[false, true]).SelectMany(helper => (object[][])
        [
            ["naming policy", helper, (string[])[Context(CamelCase + OfOrder)], (string[])[Context(SnakeCase + OfOrder)]],
            ["options added", helper, (string[])[Context(OfOrder)], (string[])[Context("[JsonSourceGenerationOptions(WriteIndented = true)]\n" + OfOrder)]],
            ["setting of a serialized type", helper, (string[])[Context(OfOrder)], (string[])[Context("[JsonSerializable(typeof(Order), GenerationMode = JsonSourceGenerationMode.Metadata)]")]],
            ["options on another part of the context", helper,
                (string[])[Context(OfOrder), CamelCase + "internal partial class OrderJson;\n"], (string[])[Context(OfOrder), SnakeCase + "internal partial class OrderJson;\n"]],
        ]);

    /// <summary>
    /// 본문이 닿는 JsonSerializerContext의 특성은 직렬화한 글을 바꾸므로 본문의 뜻을 바꾼다. 해시가 그대로면 특성을 고쳐 약해진 property에 옛 red 기록이
    /// 남는다. [GeneratedRegex]의 무늬처럼 부분 메서드에 붙인 특성은 그 선언과 함께 이미 덮는다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ContextAttributeChanges))]
    public void Changing_an_attribute_of_the_JsonSerializerContext_the_body_reaches_changes_the_code_hash(string change, bool helper, string[] before, string[] after)
    {
        Assert.AreNotEqual(HashOf(JsonFiles(helper, before)), HashOf(JsonFiles(helper, after)), $"{change}: the body means something else, but its code hash is the same.");
    }

    public static IEnumerable<object[]> ChangesOfNoMeaning() =>
        ((bool[])[false, true]).SelectMany(helper => (object[][])
        [
            ["files in another order", helper, (string[])[Context(OfOrder), CamelCase + "internal partial class OrderJson;\n"], (string[])[Context(OfOrder), CamelCase + "internal partial class OrderJson;\n"], true],
            ["attributes laid out differently", helper, (string[])[Context(CamelCase + OfOrder)],
                (string[])[Context("// names in camel case\n[ JsonSourceGenerationOptions(\n    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase) ] /* options */\n" + OfOrder)], false],
            ["a context the body does not reach", helper, (string[])[Context(OfOrder), Context(CamelCase + OfOrder, "OtherJson")], (string[])[Context(OfOrder), Context(SnakeCase + OfOrder, "OtherJson")], false],
        ]);

    /// <summary>
    /// 뜻이 같은 고침은 해시를 바꾸지 않는다. 컴파일러가 파일을 받는 순서는 폴더와 프로젝트 파일에 따라 다르므로, 특성이 여러 파일에 나뉜 형식도 순서를 타면
    /// 안 된다. 본문이 닿지 않는 JsonSerializerContext는 덮지 않는다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ChangesOfNoMeaning))]
    public void Change_of_no_meaning_near_a_JsonSerializerContext_keeps_the_code_hash(string change, bool helper, string[] before, string[] after, bool isReversed)
    {
        var files = JsonFiles(helper, after);

        Assert.AreEqual(HashOf(JsonFiles(helper, before)), HashOf(isReversed ? Enumerable.Reverse(files) : files), $"{change}: the body means the same, but its code hash changed.");
    }

    /// <summary>다른 생성기의 멤버가 없어도 파일의 순서는 해시를 바꾸지 않는다. 도우미, 상수, 부분 메서드의 두 쪽이 서로 다른 파일에 있다.</summary>
    [TestMethod]
    public void Order_of_the_files_does_not_change_the_code_hash()
    {
        (string Path, string Source)[] files =
        [
            ("/repo/tests/OrderProperties.cs", $$"""
                namespace Shop.Tests;

                public class OrderProperties
                {
                    [Proposition]
                    public void P() => Prop.Check(d => { if (Checks.Sum(d.Draw(Gen.Int(Limits.Low, 9))) > 0) {{Fail}} });
                }
                """),
            ("/repo/tests/Checks.cs", "namespace Shop.Tests;\n\npublic static partial class Checks\n{\n    public static partial int Sum(int count);\n}\n"),
            ("/repo/tests/Checks.Sum.cs", "namespace Shop.Tests;\n\npublic static partial class Checks\n{\n    public static partial int Sum(int count) => count + Limits.Low;\n}\n"),
            ("/repo/tests/Limits.cs", "namespace Shop.Tests;\n\npublic static class Limits\n{\n    public const int Low = 1;\n}\n"),
        ];

        Assert.AreEqual(HashOf(files), HashOf(Enumerable.Reverse(files)));
    }

    // ---- 코드 해시: 형식을 모르는 값에 쓴 사용자의 코드 ----

    /// <summary>값 a(1)와 b(2). JSON 생성기의 멤버가 형식을 정하므로 Proofmark 생성기는 var가 무엇인지 모른다.</summary>
    const string Values = """
        var a = JsonSerializer.Deserialize("{\"Cents\":1}", MoneyJson.Default.Money);
        var b = JsonSerializer.Deserialize("{\"Cents\":2}", MoneyJson.Default.Money);

        """;

    /// <summary>다른 생성기가 쓴 멤버. 사용자의 형식을 받거나 돌려준다.</summary>
    const string Limits = """
        namespace Shop.Tests;

        internal static class Limits
        {
            public static bool IsOver(Limit limit, int value) => value > limit.Max;

            public static Money Least() => new() { Cents = 1 };
        }
        """;

    /// <summary>
    /// 본문이 a와 b에 쓰는 사용자의 형식 Money와, <see cref="Limits"/>에 넘기는 Limit. <paramref name="members"/>와 <paramref name="limit"/>를 뺀 나머지는 늘 같다.
    /// </summary>
    static string Money(string members = "", string limit = "(int max) { public readonly int Max = max; }", string modifiers = "public") => $$"""
        {{modifiers}} struct Money
        {
            public int Cents { get; set; }

            {{members}}
        }

        public sealed class Limit{{limit}}
        """;

    const string Plus = "public static Money operator +(Money a, Money b) => ";

    static string Equal(string body) => "public static bool operator ==(Money a, Money b) => " + body
        + ";\n    public static bool operator !=(Money a, Money b) => a.Cents != b.Cents;\n    public override bool Equals(object? other) => other is Money money && money.Cents == Cents;\n    public override int GetHashCode() => Cents;";

    /// <summary>
    /// <paramref name="use"/>를 하는 property와, 그것이 쓰는 형식을 담은 <paramref name="declarations"/>. 본문에 바로 쓰거나 본문이 부르는 도우미 안에서(<paramref name="helper"/>가
    /// true) 쓴다.
    /// </summary>
    static (string Path, string Source)[] MoneyFiles(bool helper, string use, params (string Path, string Source)[] declarations) =>
    [
        ("/repo/tests/MoneyProperties.cs", JsonUsings + $$"""
            namespace Shop.Tests;

            public class OrderProperties
            {
                static void Use()
                {
                    {{(helper ? use : "")}}
                }

                [Proposition]
                public void P() => Prop.Check(d =>
                {
                    {{(helper ? "Use();" : use)}}
                    if (d.Draw(Gen.Int(1, 9)) > 0) {{Fail}}
                });
            }
            """),
        ("/repo/tests/MoneyJson.cs", JsonUsings + "namespace Shop.Tests;\n\n[JsonSerializable(typeof(Money))]\ninternal partial class MoneyJson : JsonSerializerContext;\n"),
        .. declarations.Select(d => (d.Path, "namespace Shop.Tests;\n\n" + d.Source)),
    ];

    static string MoneyHash(IEnumerable<(string Path, string Source)> files) => HashOf(files, OtherGenerators.Adding(Limits));

    /// <summary>같은 파일들에 형식만 적었을 때의 해시. 그러면 생성기가 어느 선언인지 안다.</summary>
    static string HashWithTypes(IEnumerable<(string Path, string Source)> files) => MoneyHash(files.Select(f =>
        (f.Path, f.Source.Replace("var ", "Money ", StringComparison.Ordinal).Replace("new(5)", "new Limit(5)", StringComparison.Ordinal))));

    public static IEnumerable<object[]> UserCodeOnValuesOfUnknownType() =>
        ((bool[])[false, true]).SelectMany(helper => (object[][])
        [
            ["binary operator: a + b", helper, Values + "if ((a + b).Cents != 3) throw new InvalidOperationException();", Money(Plus + "new() { Cents = a.Cents + b.Cents };"), Money(Plus + "a;")],
            ["operator on a value whose type the body does not name: a + a", helper, "var a = Limits.Least();\nif ((a + a).Cents != 2) throw new InvalidOperationException();",
                Money(Plus + "new() { Cents = a.Cents + b.Cents };"), Money(Plus + "a;")],
            ["method that the operator calls: a + b", helper, Values + "if ((a + b).Cents != 3) throw new InvalidOperationException();",
                Money(Plus + "Sum(a, b);\n\n    static Money Sum(Money a, Money b) => new() { Cents = a.Cents + b.Cents };"), Money(Plus + "Sum(a, b);\n\n    static Money Sum(Money a, Money b) => a;")],
            ["comparison: a == b", helper, Values + "if (a == b) throw new InvalidOperationException();", Money(Equal("a.Cents == b.Cents")), Money(Equal("false"))],
            ["unary operator: -a", helper, Values + "if ((-a).Cents != -1) throw new InvalidOperationException();",
                Money("public static Money operator -(Money a) => new() { Cents = -a.Cents };"), Money("public static Money operator -(Money a) => a;")],
            ["increment: a++", helper, Values + "a++;\nif (a.Cents != 2) throw new InvalidOperationException();",
                Money("public static Money operator ++(Money a) => new() { Cents = a.Cents + 1 };"), Money("public static Money operator ++(Money a) => a;")],
            ["increment through an instance operator: a++", helper, Values + "a++;\nif (a.Cents != 2) throw new InvalidOperationException();",
                Money("public void operator ++() => Cents += 1;"), Money("public void operator ++() => Cents += 0;")],
            ["compound assignment: a += b", helper, Values + "a += b;\nif (a.Cents != 3) throw new InvalidOperationException();",
                Money(Plus + "new() { Cents = a.Cents + b.Cents };"), Money(Plus + "a;")],
            ["compound assignment through an instance operator: a += b", helper, Values + "a += b;\nif (a.Cents != 3) throw new InvalidOperationException();",
                Money("public void operator +=(Money b) => Cents += b.Cents;"), Money("public void operator +=(Money b) => Cents += 0;")],
            ["indexer: a[0]", helper, Values + "if (a[0] != 1) throw new InvalidOperationException();", Money("public int this[int index] => Cents + index;"), Money("public int this[int index] => 1;")],
            ["constructor: new(5) passed to a generated method", helper, Values + "if (Limits.IsOver(new(5), a.Cents)) throw new InvalidOperationException();",
                Money(limit: " { public readonly int Max; public Limit(int max) { Max = max; } }"), Money(limit: " { public readonly int Max; public Limit(int max) { Max = max + 1000; } }")],
            ["primary constructor: new(5) passed to a generated method", helper, Values + "if (Limits.IsOver(new(5), a.Cents)) throw new InvalidOperationException();",
                Money(limit: "(int max) { public readonly int Max = max; }"), Money(limit: "(int max) { public readonly int Max = max + 1000; }")],
        ]);

    /// <summary>
    /// 생성기가 형식을 모르는 값에 쓴 사용자의 코드도 본문의 뜻이다. 이름으로 부르지 않는 것(연산자, 인덱서, new(...))을 해시가 빠뜨리면, 테스트 쪽 연산자를 약하게 고쳐 틀린 제품이 통과해도 옛
    /// red 기록으로 증명된다. 형식을 적은 같은 코드에서는 해시가 바뀌므로, 고친 것이 본문이 닿는 선언임을 먼저 본다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(UserCodeOnValuesOfUnknownType))]
    public void Changing_user_code_used_on_a_value_of_unknown_type_changes_the_code_hash(string code, bool helper, string use, string before, string after)
    {
        var (from, to) = (MoneyFiles(helper, use, ("/repo/tests/Money.cs", before)), MoneyFiles(helper, use, ("/repo/tests/Money.cs", after)));

        Assert.AreNotEqual(HashWithTypes(from), HashWithTypes(to), $"Precondition: the body reaches the change, so the code hash shows it when the types are written. {code}");
        Assert.AreNotEqual(MoneyHash(from), MoneyHash(to), $"{code}: the body means something else, but its code hash is the same.");
    }

    /// <summary>형식을 모르는 값에 사용자의 코드를 종류마다 하나씩 쓴다.</summary>
    const string EveryUse = Values + """
        if ((a + b).Cents != 3 || a == b || (-a).Cents != -1 || a[0] != 1) throw new InvalidOperationException();
        a++;
        a += b;

        """;

    const string PassesLimit = "if (Limits.IsOver(new(5), a.Cents)) throw new InvalidOperationException();";

    /// <summary>본문이 닿지 않는 이웃 형식. Money와 같은 종류의 연산자와 인덱서, 같은 이름의 멤버를 가진다.</summary>
    static string Weight(string cents = "{ get; set; }", string plus = "a", string indexer = "index", string constructor = "cents") => $$"""
        public struct Weight
        {
            public Weight(int cents) { Cents = {{constructor}}; }

            public int Cents {{cents}}

            public static Weight operator +(Weight a, Weight b) => {{plus}};
            public static Weight operator -(Weight a) => a;
            public static Weight operator ++(Weight a) => a;
            public int this[int index] => {{indexer}};
        }
        """;

    /// <summary><see cref="EveryUse"/>가 쓰는 형식들과 이웃. 선언이 여러 파일에 나뉘어 있고, 형식을 모르는 생성기에는 Money의 것과 이웃의 것이 모두 후보다.</summary>
    static (string Path, string Source)[] Declarations(string weight) =>
    [
        ("/repo/tests/Money.cs", Money(Plus + "new() { Cents = a.Cents + b.Cents };\n    " + Equal("a.Cents == b.Cents"), modifiers: "public partial")),
        ("/repo/tests/Money.More.cs", "public partial struct Money\n{\n    public static Money operator +(Money a, int b) => a;\n    public static Money operator -(Money a) => new() { Cents = -a.Cents };\n"
            + "    public static Money operator ++(Money a) => a + 1;\n    public int this[int index] => Cents + index;\n}\n"),
        ("/repo/tests/Weight.cs", weight),
    ];

    /// <summary>형식을 모르면 후보가 여럿이고 여러 파일에 있다. 컴파일러가 파일을 받는 순서는 컴퓨터마다 다를 수 있으므로 해시가 그것을 따르면 안 된다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Order_of_the_files_does_not_change_the_code_hash_of_a_body_with_values_of_unknown_type(bool helper)
    {
        var files = MoneyFiles(helper, EveryUse + PassesLimit, Declarations(Weight()));

        var hash = MoneyHash(files);

        Assert.AreEqual(hash, MoneyHash(Enumerable.Reverse(files)), "The files came in the reverse order.");
        Assert.AreEqual(hash, MoneyHash([.. files.Skip(3), .. files.Take(3)]), "The files came in another order.");
    }

    /// <summary>
    /// 형식을 몰라 넓게 덮어도 어셈블리 특성은 들지 않는다. SDK가 obj/에 쓰는 AssemblyInfo.cs의 버전에는 커밋 해시가 들어 있어, 그것이 들면 커밋할 때마다 red 기록이 무효가 된다.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Assembly_attributes_do_not_change_the_code_hash_of_a_body_with_values_of_unknown_type(bool helper)
    {
        string HashAt(string commit) => MoneyHash(
        [
            .. MoneyFiles(helper, EveryUse + PassesLimit, Declarations(Weight())),
            ("/repo/tests/obj/Debug/net11.0/Shop.Tests.AssemblyInfo.cs", $"""
                [assembly: System.Reflection.AssemblyCompanyAttribute("Shop.Tests")]
                [assembly: System.Reflection.AssemblyInformationalVersionAttribute("1.0.0+{commit}")]
                """),
        ]);

        Assert.AreEqual(HashAt("0a1b2c3d4e5f60718293a4b5c6d7e8f901234567"), HashAt("fedcba9876543210fedcba9876543210fedcba98"), "Only the commit in the assembly version changed.");
    }

    public static IEnumerable<object[]> ChangesOfAnotherType() =>
        ((bool[])[false, true]).SelectMany(helper => (object[][])
        [
            ["operator of the same kind", helper, Weight(plus: "b")],
            ["member of the same name", helper, Weight(cents: "{ get => field; set => field = value + 1; }")],
            ["indexer", helper, Weight(indexer: "0")],
            ["constructor", helper, Weight(constructor: "cents + 1")],
        ]);

    /// <summary>
    /// 형식을 적은 값이면 생성기가 어느 선언인지 알므로, 같은 종류의 연산자나 같은 이름의 멤버를 가진 다른 형식을 고쳐도 해시는 그대로다. 관계없는 고침이 red 기록을 무효로 만들면 안 된다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ChangesOfAnotherType))]
    public void Change_of_another_type_keeps_the_code_hash_when_the_types_of_the_values_are_written(string change, bool helper, string weight)
    {
        var (from, to) = (MoneyFiles(helper, EveryUse, Declarations(Weight())), MoneyFiles(helper, EveryUse, Declarations(weight)));

        Assert.AreEqual(HashWithTypes(from), HashWithTypes(to), $"{change}: the body does not reach Weight, but its code hash changed.");
    }

    // ---- 코드 해시: 본문이 이름 없이 부르는 사용자의 코드 ----

    /// <summary>다른 생성기가 쓴 형식.</summary>
    const string Quote = "namespace Shop.Tests;\n\npublic sealed class Quote\n{\n    public static Quote Latest() => new();\n}\n";

    /// <summary>불린 멤버가 남기는 표시. 이 문장을 지우는 것이 그 멤버를 약하게 고치는 것이다.</summary>
    const string Mark = "Calls.Seen++;";

    /// <summary>형식을 모르는 값 a. 본문에는 그 형식의 이름이 없다.</summary>
    const string Least = "var a = Limits.Least();\n";

    const string Conversion = "public static implicit operator Limit(int max) { Calls.Seen++; return new(max); }";

    /// <summary>기다리는 문장 하나를 본문 안의 로컬 함수에서 하고, 끝나기를 기다린다.</summary>
    static string Waiting(string statement) => "async Task Wait() { " + statement + " }\nWait().GetAwaiter().GetResult();";

    /// <summary>
    /// 사용자의 형식 Money와 Limit. 본문이 이름 없이 부르는 멤버를 <paramref name="members"/>, <paramref name="limitMembers"/>, <paramref name="others"/>에 적는다. 그 멤버는 불리면
    /// <see cref="Mark"/>를 남긴다.
    /// </summary>
    static string Callable(string members = "", string bases = "", string limitMembers = "", string others = "") => $$"""
        using System.Collections.Generic;
        using System.Runtime.CompilerServices;

        public static class Calls
        {
            public static int Seen;
        }

        public sealed class Money{{bases}}
        {
            public int Cents { get; set; }

            {{members}}
        }

        public sealed class Limit(int max)
        {
            public readonly int Max = max;

            {{limitMembers}}
        }

        {{others}}
        """;

    /// <summary>
    /// P의 코드 해시와, P를 돌렸을 때 본문이 던진 예외의 글. 본문은 <paramref name="use"/>를 하고, 불린 멤버가 남긴 표시가 없으면 "not called"를, 있으면 "always"를 던진다. 표시만 보고
    /// 답하므로 형식을 모르는 값을 이름 없이 쓰는 자리는 <paramref name="use"/>의 하나뿐이다. <paramref name="generated"/>는 이 표본에만 더하는 생성된 코드다.
    /// </summary>
    static (string Hash, string? Thrown) HashAndRun(bool helper, string use, string declarations, string generated)
    {
        var body = "Calls.Seen = 0;\n" + use + "\nif (Calls.Seen == 0) throw new InvalidOperationException(\"not called\");";
        var files = MoneyFiles(helper, body, ("/repo/tests/Money.cs", declarations));
        using var sample = Sample.Compile(files, generators: [.. Sdk.Value, OtherGenerators.Adding(("Limits.g.cs", Limits), ("Quote.g.cs", Quote), ("Made.g.cs", "namespace Shop.Tests;\n\n" + generated))]).Load();
        return (RegisteredHash(sample), sample.Failure().InnerException?.Message);
    }

    /// <summary>
    /// 고친 뒤에 본문의 답이 "always"에서 <paramref name="weakened"/>로 달라졌으면 해시도 달라야 한다. 답을 먼저 보므로, 본문이 닿지 않는 것을 고친 표본은 전제에서 떨어진다.
    /// </summary>
    static void AssertHashFollows(string change, (string Hash, string? Thrown) before, (string Hash, string? Thrown) after, string weakened)
    {
        Assert.AreEqual("always", before.Thrown, $"Precondition: the body calls the code that is about to change. {change}");
        Assert.AreEqual(weakened, after.Thrown, $"Precondition: the answer of the body shows the change. {change}");
        Assert.AreNotEqual(before.Hash, after.Hash, $"{change}: the body means something else, but its code hash is the same.");
    }

    /// <summary>마지막 칸은 그 줄만 쓰는 생성된 코드이고, 없는 줄에는 빈 글을 채운다.</summary>
    public static IEnumerable<object[]> UserCodeCalledWithoutItsName() =>
        ((bool[])[false, true]).SelectMany(helper => (object[][])
        [
            ["foreach: GetEnumerator", helper, Least + "foreach (var coin in a) { }", Callable("public IEnumerator<int> GetEnumerator() { Calls.Seen++; yield break; }")],
            ["foreach: MoveNext of the enumerator", helper, Least + "foreach (var coin in a) { }",
                Callable("public Coins GetEnumerator() => new();", others: "public sealed class Coins { public int Current => 0; public bool MoveNext() { Calls.Seen++; return false; } }")],
            ["await foreach: GetAsyncEnumerator", helper, Least + Waiting("await foreach (var coin in a) { }"),
                Callable("public async IAsyncEnumerator<int> GetAsyncEnumerator() { Calls.Seen++; await Task.CompletedTask; yield break; }")],
            ["await: GetAwaiter", helper, Least + Waiting("await a;"), Callable("public TaskAwaiter GetAwaiter() { Calls.Seen++; return Task.CompletedTask.GetAwaiter(); }")],
            ["await: GetResult of the awaiter", helper, Least + Waiting("await a;"),
                Callable("public Paid GetAwaiter() => new();", others: "public sealed class Paid : INotifyCompletion\n{\n    public bool IsCompleted => true;\n"
                    + "    public void OnCompleted(Action continuation) => continuation();\n    public void GetResult() { Calls.Seen++; }\n}")],
            ["using statement: Dispose", helper, Least + "using (a) { }", Callable("public void Dispose() { Calls.Seen++; }", bases: " : IDisposable")],
            ["using declaration: Dispose", helper, "{\n    using var a = Limits.Least();\n}", Callable("public void Dispose() { Calls.Seen++; }", bases: " : IDisposable")],
            ["await using: DisposeAsync", helper, Least + Waiting("await using (a) { }"),
                Callable("public ValueTask DisposeAsync() { Calls.Seen++; return default; }", bases: " : IAsyncDisposable")],
            ["deconstruction: an extension Deconstruct", helper, Least + "var (x, y) = a;",
                Callable(others: "public static class Parts\n{\n    public static void Deconstruct(this Money money, out int x, out int y) { Calls.Seen++; x = 1; y = 2; }\n}")],
            ["positional pattern: Deconstruct", helper, Least + "var same = a is (1, 2);", Callable("public void Deconstruct(out int x, out int y) { Calls.Seen++; x = 1; y = 2; }")],
            ["string interpolation: ToString", helper, Least + "var text = $\"{a}\";", Callable("public override string ToString() { Calls.Seen++; return \"\"; }")],
            ["list pattern: the indexer", helper, Least + "var first = a is [1, ..];",
                Callable("public int Length => 1;\n    public int this[int index] { get { Calls.Seen++; return 1; } }")],
            ["list pattern: Length", helper, Least + "var first = a is [1, ..];",
                Callable("public int Length { get { Calls.Seen++; return 1; } }\n    public int this[int index] => 1;")],
            ["conditional access: a?[0]", helper, Least + "var first = a?[0];", Callable("public int this[int index] { get { Calls.Seen++; return 1; } }")],
            ["indexer whose result is only passed on: a[0]", helper, Least + "GC.KeepAlive(a[0]);", Callable("public int this[int index] { get { Calls.Seen++; return 1; } }")],
            ["binary operator whose result is only passed on: a + a", helper, Least + "GC.KeepAlive(a + a);", Callable("public static Money operator +(Money a, Money b) { Calls.Seen++; return a; }")],
            ["unary operator whose result is only passed on: -a", helper, Least + "GC.KeepAlive(-a);", Callable("public static Money operator -(Money a) { Calls.Seen++; return a; }")],
            ["constructor: new(5) passed to a generated method whose result is only kept", helper, "var one = Made.Of(new(5));", Callable(others: "public sealed class Cap\n{\n    public Cap(int max) { Calls.Seen++; }\n}"),
                "internal static class Made\n{\n    public static int Of(Cap cap) => 1;\n}\n"],
            ["one of the overloads of a helper that takes the value", helper, Least + "Till.Put(a);",
                Callable(others: "public sealed class Amount { }\n\npublic static class Till\n{\n    public static void Put(Amount amount) { }\n    public static void Put(Money money) { Calls.Seen++; }\n    public static void Put(int cents) { }\n}")],
            ["cast: the explicit conversion", helper, Least + "var cents = (int)a;", Callable("public static explicit operator int(Money a) { Calls.Seen++; return 1; }")],
            ["if: operator true", helper, Least + "if (a) { }",
                Callable("public static bool operator true(Money a) { Calls.Seen++; return true; }\n    public static bool operator false(Money a) => false;")],
            ["condition of ?: : operator true", helper, Least + "var one = a ? 1 : 2;",
                Callable("public static bool operator true(Money a) { Calls.Seen++; return true; }\n    public static bool operator false(Money a) => false;")],
            ["argument of a generated method: the conversion of 5", helper, "var over = Limits.IsOver(5, 7);", Callable(limitMembers: Conversion)],
            ["argument of a generated method beside a value of unknown type: the conversion of 5", helper, Least + "var over = Limits.IsOver(5, a.Cents);", Callable(limitMembers: Conversion)],
            ["operator + on the result of a helper that takes a generated type", helper, "Money money = Limits.Least();\nvar sum = Money.Price(Quote.Latest()) + money;",
                Callable("public static Money Price(Quote quote) => Limits.Least();\n    public static Money operator +(Money a, Money b) { Calls.Seen++; return a; }")],
            ["argument of a generated method: Create of the builder of [1, 2]", helper, "var sum = Made.Sum([1, 2]);",
                Callable(others: "[CollectionBuilder(typeof(BagBuilder), \"Create\")]\npublic sealed class Bag\n{\n    public IEnumerator<int> GetEnumerator() { yield break; }\n}\n\n"
                    + "public static class BagBuilder\n{\n    public static Bag Create(ReadOnlySpan<int> values) { Calls.Seen++; return new(); }\n}"),
                "internal static class Made\n{\n    public static int Sum(Bag bag)\n    {\n        var sum = 0;\n        foreach (var one in bag) sum += one;\n        return sum;\n    }\n}\n"],
            ["collection initializer of a generated type: an extension Add", helper, "var box = new Box { 5 };",
                Callable(others: "public static class Boxes\n{\n    public static void Add(this Box box, int item) { Calls.Seen++; }\n}"),
                "public sealed class Box : System.Collections.IEnumerable\n{\n    public System.Collections.IEnumerator GetEnumerator() => System.Array.Empty<int>().GetEnumerator();\n}\n"],
        ]).Select(row => row.Length == 4 ? [.. row, ""] : row);

    /// <summary>
    /// 이름이 없는 자리(foreach, await, using, 분해, 문자열 보간, 목록 패턴, a?[0], 컬렉션 초기화, 생성된 메서드에 넘길 때의 변환과 컬렉션 식)도 사용자의 코드를 부른다.
    /// 생성기가 그 자리를 풀지 못해 해시에서 빠뜨리면 그 코드를 약하게 고쳐도 옛 red 기록이 남는다. 형식을 적어도 이런 자리는 해시에 들지 않으므로 앞의 전제를 쓰지 못한다.
    /// 그래서 표본을 돌려, 고친 코드가 정말 그 자리에서 불리는지 본다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(UserCodeCalledWithoutItsName))]
    public void Changing_user_code_that_the_body_calls_without_its_name_changes_the_code_hash(string place, bool helper, string use, string declarations, string generated) =>
        AssertHashFollows(place, HashAndRun(helper, use, declarations, generated), HashAndRun(helper, use, declarations.Replace(Mark, "", StringComparison.Ordinal), generated), "not called");

    /// <summary>
    /// 형식을 모르는 값에 이름으로 부른 멤버. 이름이 같은 멤버를 가진 형식이 여럿이면 생성기는 어느 것인지 모르므로 모두 덮는다. 하나만 덮으면 정말 불리는 것을 약하게 고쳐도 옛 red 기록이
    /// 남는다. 부르는 것 말고는 이름 없이 쓰는 자리가 없다.
    /// </summary>
    [TestMethod]
    [DataRow("method", "a.Settle();", "public void Settle() { Calls.Seen++; }", false)]
    [DataRow("method", "a.Settle();", "public void Settle() { Calls.Seen++; }", true)]
    [DataRow("property", "GC.KeepAlive(a.Settled);", "public int Settled { get { Calls.Seen++; return 1; } }", false)]
    [DataRow("property", "GC.KeepAlive(a.Settled);", "public int Settled { get { Calls.Seen++; return 1; } }", true)]
    public void Changing_a_member_named_on_a_value_of_unknown_type_changes_the_code_hash(string kind, string use, string member, bool helper)
    {
        // 이웃 둘의 이름은 Money의 앞과 뒤에 온다.
        var neighbour = member.Replace(Mark, "", StringComparison.Ordinal);
        var others = $"public sealed class Amount {{ {neighbour} }}\n\npublic sealed class Weight {{ {neighbour} }}";

        AssertHashFollows($"{kind} named on a value of unknown type", HashAndRun(helper, Least + use, Callable(member, others: others), ""),
            HashAndRun(helper, Least + use, Callable(neighbour, others: others), ""), "not called");
    }

    /// <summary>생성된 메서드가 사용자의 보간 처리기를 받으면, 넘긴 보간 문자열의 값마다 컴파일러가 그 처리기의 AppendFormatted를 부른다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Changing_the_interpolated_string_handler_that_a_generated_method_takes_changes_the_code_hash(bool helper)
    {
        (string Hash, string? Thrown) With(string append) => HashAndRun(helper, "Made.Log($\"{1}\");", Callable(others: $$"""
            [InterpolatedStringHandler]
            public ref struct Line
            {
                public Line(int literalLength, int formattedCount) { }

                public void AppendFormatted(int value) { {{append}} }
            }
            """), "internal static class Made\n{\n    public static void Log(Line line) { }\n}\n");

        AssertHashFollows("argument of a generated method: AppendFormatted of the handler of $\"{1}\"", With(Mark), With(""), "not called");
    }

    /// <summary>
    /// 본문이 닿지 않는 형식. 이름 없이 불릴 수 있는 멤버를 종류마다 하나씩 가진다. int에서 오는 암시적 변환만 표시가 없고, 표시가 있는 생성자에도 닿지 않는다. back.Cents가 Crate라면
    /// Assert.AreEqual에 넘길 때 컴파일러가 그 변환을 부르는데, 생성기는 Crate가 아니라고 말할 수 없으므로 그것을 고치면 해시가 바뀌는 것이 맞다.
    /// </summary>
    const string Unreached = """
        using System.Collections.Generic;
        using System.Runtime.CompilerServices;

        public static class Calls
        {
            public static int Seen;
        }

        public sealed class Crate : IDisposable, IAsyncDisposable
        {
            public Crate(int size) { Calls.Seen++; }

            public int Length { get { Calls.Seen++; return 1; } }
            public int this[int index] { get { Calls.Seen++; return 1; } }

            public static Crate operator +(Crate a, Crate b) { Calls.Seen++; return a; }
            public static Crate operator -(Crate a) { Calls.Seen++; return a; }
            public static Crate operator ++(Crate a) { Calls.Seen++; return a; }
            public static bool operator ==(Crate a, Crate b) { Calls.Seen++; return true; }
            public static bool operator !=(Crate a, Crate b) { Calls.Seen++; return false; }
            public static implicit operator Crate(int size) => null!;
            public static explicit operator int(Crate a) { Calls.Seen++; return 1; }

            public IEnumerator<int> GetEnumerator() { Calls.Seen++; yield break; }
            public async IAsyncEnumerator<int> GetAsyncEnumerator() { Calls.Seen++; await Task.CompletedTask; yield break; }
            public TaskAwaiter GetAwaiter() { Calls.Seen++; return Task.CompletedTask.GetAwaiter(); }
            public void Deconstruct(out int x, out int y) { Calls.Seen++; x = 1; y = 2; }
            public void Dispose() { Calls.Seen++; }
            public ValueTask DisposeAsync() { Calls.Seen++; return default; }
            public override string ToString() { Calls.Seen++; return ""; }
            public override bool Equals(object? other) { Calls.Seen++; return true; }
            public override int GetHashCode() { Calls.Seen++; return 1; }
        }
        """;

    /// <summary>형식을 아는 값 order와 모르는 값 back.</summary>
    const string OrderAndBack = "Money order = new() { Cents = 1 };\nvar back = JsonSerializer.Deserialize(\"{\\\"Cents\\\":1}\", MoneyJson.Default.Money);\n";

    /// <summary>
    /// 형식을 모르는 값을 옮기거나(변수에 담기, 라이브러리 메서드에 넘기기) 이름으로만 쓰는 본문은, 암시적 변환 말고는 이름 없이 부르는 사용자의 코드가 없다. 값을 되읽어 견주는 흔한 property가
    /// 이 꼴이므로, 닿지 않는 형식을 고칠 때마다 red 기록이 무효가 되면 안 된다.
    /// </summary>
    [TestMethod]
    [DataRow("moved", false, "Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(order, back);")]
    [DataRow("moved", true, "Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(order, back);")]
    [DataRow("used by name", false, "Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(order.Cents, back.Cents);")]
    [DataRow("used by name", true, "Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AreEqual(order.Cents, back.Cents);")]
    public void Change_of_an_unreached_type_keeps_the_code_hash_when_a_value_of_unknown_type_is_only_moved_or_named(string how, bool helper, string use)
    {
        string HashWith(string unreached) => MoneyHash(MoneyFiles(helper, OrderAndBack + use, ("/repo/tests/Money.cs", Money()), ("/repo/tests/Crate.cs", unreached)));

        Assert.AreEqual(HashWith(Unreached), HashWith(Unreached.Replace(Mark, "", StringComparison.Ordinal)), $"{how}: the body does not reach Crate, but its code hash changed.");
    }

    // ---- 코드 해시: 도구가 obj/에 쓴 파일 ----

    /// <summary>a + b가 3이 아니면 "not 3"을, 맞으면 끝까지 가서 "always"를 던지는 본문. a와 b의 형식은 생성기가 모른다.</summary>
    const string Adds = Values + "if ((a + b).Cents != 3) throw new InvalidOperationException(\"not 3\");";

    /// <summary>
    /// <paramref name="files"/> 옆에 <paramref name="text"/>를 적힌 그대로 둔 표본에서, P의 코드 해시와 본문이 던진 예외의 글. <see cref="Sample.Parse"/>를 거치면 파일마다 앞에 using이 붙어,
    /// 머리말이 맨 앞에 오지 못하고 global using도 쓸 수 없다.
    /// </summary>
    static (string Hash, string? Thrown) HashAndRunAsWritten(IEnumerable<(string Path, string Source)> files, string path, string text)
    {
        var compilation = Sample.Compilation(files).AddSyntaxTrees(CSharpSyntaxTree.ParseText(text, Sample.ParseOptions, path, Encoding.UTF8));
        using var sample = Sample.Run(Sample.Driver().AddGenerators([.. Sdk.Value, OtherGenerators.Adding(Limits)]), compilation).Build.Load();
        return (RegisteredHash(sample), sample.Failure().InnerException?.Message);
    }

    /// <summary>xUnit v3가 쓰는 진입점의 모양. 네임스페이스를 프로젝트의 전체 경로에서 정하므로 컴퓨터마다 다르다.</summary>
    static string EntryPoint(string name) => $$"""
        // <auto-generated> This file was written by a test framework. </auto-generated>

        namespace {{name}}
        {
            internal class XunitAutoGeneratedEntryPoint
            {
                public static int Main(string[] args) => args.Length;
            }
        }
        """;

    /// <summary>버전 도구가 쓰는 파일의 모양. 커밋 해시가 상수에 들어 있다.</summary>
    static string ThisAssembly(string commit) => $$"""
        // <auto-generated/>

        internal static class ThisAssembly
        {
            internal const string GitCommitId = "{{commit}}";
        }
        """;

    public static IEnumerable<object[]> NamesThatToolsWrite() =>
        ((bool[])[false, true]).SelectMany(helper => (object[][])
        [
            ["namespace of the xUnit v3 entry point", helper, "/repo/tests/obj/Debug/net11.0/XunitAutoGeneratedEntryPoint.cs", EntryPoint("X_uuBwC04Pa"), EntryPoint("X_8KOVqUjmT")],
            ["namespace of the xUnit v3 entry point under a Windows path", helper, @"C:\repo\tests\obj\Debug\net11.0\XunitAutoGeneratedEntryPoint.cs", EntryPoint("X_uuBwC04Pa"), EntryPoint("X_8KOVqUjmT")],
            ["commit in a constant of the version tool", helper, "/repo/tests/obj/Debug/net11.0/ThisAssembly.g.cs",
                ThisAssembly("0a1b2c3d4e5f60718293a4b5c6d7e8f901234567"), ThisAssembly("fedcba9876543210fedcba9876543210fedcba98")],
        ]);

    /// <summary>
    /// 도구가 빌드할 때 obj/에 쓰는 파일에는 컴퓨터나 커밋마다 다른 이름이 있다. 형식을 몰라 넓게 덮을 때 그것이 들면, 아무도 고치지 않은 property의 red 기록이 다른 컴퓨터에서 무효가 된다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(NamesThatToolsWrite))]
    public void Name_that_a_tool_writes_into_obj_does_not_change_the_code_hash_of_a_body_with_values_of_unknown_type(string name, bool helper, string path, string here, string there)
    {
        string HashWith(string text) => HashAndRunAsWritten(MoneyFiles(helper, EveryUse + PassesLimit, Declarations(Weight())), path, text).Hash;

        Assert.AreEqual(HashWith(here), HashWith(there), $"Only the {name} changed.");
    }

    /// <summary>
    /// obj/의 파일이어도 using은 덮는다. SDK는 프로젝트 파일의 Using을 GlobalUsings.g.cs에 적고, 본문이 이름 없이 부르는 확장 연산자와 확장 메서드가 어디서 오는지를 그것이 정한다.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Changing_a_global_using_in_obj_changes_the_code_hash_of_a_body_with_values_of_unknown_type(bool helper)
    {
        static (string Path, string Source) Sums(string space, string plus) => ($"/repo/tests/{space}.cs", $$"""
            using Shop.Tests;

            namespace {{space}};

            public static class Sums
            {
                extension(Money)
                {
                    public static Money operator +(Money a, Money b) => {{plus}};
                }
            }
            """);
        (string Path, string Source)[] files = [.. MoneyFiles(helper, Adds, ("/repo/tests/Money.cs", Money())), Sums("Shop.Exact", "new() { Cents = a.Cents + b.Cents }"), Sums("Shop.Rough", "a")];
        (string Hash, string? Thrown) With(string space) =>
            HashAndRunAsWritten(files, "/repo/tests/obj/Debug/net11.0/Shop.Tests.GlobalUsings.g.cs", $"// <auto-generated/>\nglobal using System;\nglobal using {space};\n");

        AssertHashFollows("global using of the extension operator +", With("Shop.Exact"), With("Shop.Rough"), "not 3");
    }

    /// <summary>
    /// 생성되었다는 머리말은 사용자도 손으로 단다. 머리말만 보고 obj/ 밖의 파일을 빼면, 그 파일의 연산자를 약하게 고쳐도 옛 red 기록이 남는다.
    /// </summary>
    [TestMethod]
    [DataRow("/repo/tests/Money.cs", false)]
    [DataRow("/repo/tests/Money.cs", true)]
    [DataRow("/repo/tests/objects/Money.cs", false)]
    [DataRow("/repo/tests/objects/Money.cs", true)]
    public void Changing_an_operator_in_a_file_outside_obj_changes_the_code_hash_even_if_the_file_is_marked_as_generated(string path, bool helper)
    {
        (string Hash, string? Thrown) With(string plus) => HashAndRunAsWritten(MoneyFiles(helper, Adds), path, "// <auto-generated/>\n\nnamespace Shop.Tests;\n\n" + Money(Plus + plus));

        AssertHashFollows($"operator + in {path}", With("new() { Cents = a.Cents + b.Cents };"), With("a;"), "not 3");
    }
}
