using Microsoft.CodeAnalysis;

namespace Proofmark.Tests;

/// <summary>
/// #205: 본문이 다른 소스 생성기가 만든 멤버를 쓰는 property. Proofmark 생성기는 다른 생성기의 출력을 보지 못하고(모든 생성기가 같은 입력
/// 컴파일을 받는다), 분석기(PMG011)와 컴파일러는 본다. 그래서 생성기의 눈에는 [GeneratedRegex]의 부분 메서드에 구현이 없고,
/// JsonSerializerContext의 Default 같은 멤버는 아예 없다. 맞게 쓴 property는 그래도 등록되고(ID 목록, 가로챈 호출), 오류 없이 빌드되며,
/// 실행하면 그 ID로 돈다. 등록할 수 없는 property(ID, [Proposition], Prop.Check 호출, [Covers]가 다른 생성기의 출력에 있다)는 실행까지 가지 않고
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
                [Covers(Requirements.Total)]
                public void P() => Prop.Check(d => { {{Fail}} });
            }
            """,
            GeneratedHead + "internal static class Requirements\n{\n    public const string Total = \"req~order-total~1\";\n}\n"],
    ];

    /// <summary>
    /// 완료 조건 4: property의 ID, [Proposition], Prop.Check 호출, [Covers] 중 하나가 다른 생성기의 출력에 있으면 Proofmark 생성기는 그것을 보지 못해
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

    /// <summary>생성기가 정한 P의 코드 해시. 사용자 프로젝트처럼 분석기까지 붙여 오류 없이 빌드하고, 불러와 모듈 초기화가 등록한 값을 읽는다.</summary>
    static string HashOf(IEnumerable<(string Path, string Source)> files)
    {
        using var sample = Sample.Compile(files, generators: Sdk.Value).Load();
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
}
