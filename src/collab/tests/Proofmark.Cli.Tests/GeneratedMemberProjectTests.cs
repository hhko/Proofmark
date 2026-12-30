using System.Text;
using System.Text.Json;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #205 완료 조건 5: 본문이 다른 소스 생성기가 만든 멤버를 쓰는 property를 네 프레임워크(MSTest, xUnit v3, NUnit, TUnit)의 실제 테스트 프로젝트에서
/// 진짜 <c>proofmark test</c>(그 안의 dotnet test)로 돌린다. 생성기는 SDK의 실제 것([GeneratedRegex], JsonSerializerContext, LoggerMessage)과 같은
/// 저장소의 사용자 생성기 프로젝트 하나다. 프레임워크 자신의 생성기(MSTest, xUnit, TUnit의 것)도 함께 돈다.
/// 단계마다 dotnet test가 한 번 돈다.
/// 1) <c>-p:Unregistered=true</c>: 사용자 생성기가 [Proposition] 메서드를 통째로 쓴다. Proofmark 생성기는 그것을 볼 수 없으므로 등록할 수 없고(완료 조건 4),
///    빌드가 PMG013과 그 property ID로 멈춘다. 1이고, 그 property는 돌지 않는다("ran without a property ID"가 없다).
/// 2) 구현으로 <c>test</c>: 다섯 property가 모두 등록되어 그 ID로 돌고 통과한다(완료 조건 1, 2). 1이 아니고, not-run, failed, rejected가 없다.
///    생성된 코드를 쓰는 넷의 항목은 "generated"에 그 멤버를 댄다(완료 조건 3). 증명됨 판정은 보지 않는다. red 증거를 판정마다 엔진 stub으로 다시
///    확인하도록 바뀌므로(#226) red 다음 green 경로에 기대지 않는다.
/// 저장소의 엔진과 생성기를 프로젝트로 참조하고 저장소의 global.json(Microsoft.Testing.Platform)을 옮겨 둔다. NuGet에서 프레임워크 패키지를 받는다.
/// LoggerMessage의 ILogger(Microsoft.Extensions.Logging.Abstractions)는 net11.0 공유 프레임워크에 들어 있어 패키지를 참조하지 않는다(참조하면 NU1510).
/// 초안 밖 가정(테스트 에이전트): 리포트의 "generated"와 규칙 PMG013은 엔진 테스트(GeneratedMemberTests)와 판정 장비(GeneratedMemberVerdictTests)의 것과 같다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class GeneratedMemberProjectTests
{
    const string RegexId = "Shop.Tests.Regex";
    const string JsonId = "Shop.Tests.Json";
    const string LoggerId = "Shop.Tests.Logger";
    const string UserId = "Shop.Tests.User";
    const string PlainId = "Shop.Tests.Plain";
    const string UnregisteredId = "Shop.Tests.Unregistered.Total";

    static readonly string[] Ids = [RegexId, JsonId, LoggerId, UserId, PlainId];

    /// <summary>생성된 코드를 쓰는 property와, 그 항목의 "generated"가 대야 할 멤버.</summary>
    static readonly (string Id, string Member)[] GeneratedMembers =
    [
        (RegexId, "Shop.Tests.Patterns.Digits"),
        (JsonId, "Shop.Tests.AmountJson.Default"),
        (LoggerId, "Shop.Tests.Log.Total"),
        (UserId, "Shop.Tests.Numbers.Twice"),
    ];

    [TestMethod]
    [DataRow("mstest")]
    [DataRow("xunit")]
    [DataRow("nunit")]
    [DataRow("tunit")]
    [Timeout(1_200_000, CooperativeCancellation = true)]
    public void Properties_using_generated_members_run_under_their_ids_in_a_real_project(string framework)
    {
        var root = Directory.CreateTempSubdirectory("proofmark-generated-" + framework + "-");
        try
        {
            var tests = Repository.Create(root.FullName, Framework.Of(framework));

            var unregistered = RunCli("test", "--", "--project", tests, "-p:Unregistered=true");

            Assert.AreEqual(1, unregistered.ExitCode, unregistered.Stderr);
            StringAssert.Contains(unregistered.Stderr, "PMG013", "A property that cannot be registered fails the build with its reason.");
            StringAssert.Contains(unregistered.Stderr, UnregisteredId, "The build error names the property.");
            Assert.DoesNotContain("ran without a property ID", unregistered.Stderr, "The property must not get as far as running.");

            var run = RunCli("test", "--", "--project", tests);

            Assert.AreNotEqual(1, run.ExitCode, run.Stdout + run.Stderr);
            Assert.DoesNotContain("ran without a property ID", run.Stderr, framework);
            foreach (var id in Ids)
                Assert.IsTrue(run.Verdict(id) is not (NotRun or "failed" or Rejected), $"{framework}: {id} must be registered, run under its ID and pass.\n{run.Stdout}\n{run.Stderr}");
            foreach (var (id, member) in GeneratedMembers)
            {
                var entry = run.Entry(id);
                Assert.IsTrue(entry.TryGetProperty("generated", out var generated) && generated.ValueKind == JsonValueKind.Array, $"{framework}: {id} must name its generated code.\n{run.Stdout}");
                Assert.Contains(member, generated.EnumerateArray().Select(e => e.GetString()).ToList(), $"{framework}: {id}\n{run.Stdout}");
            }

            Assert.IsFalse(run.Entry(PlainId).TryGetProperty("generated", out _), $"{framework}: {PlainId} reaches no generated code.\n{run.Stdout}");
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 테스트 쪽 연산자를 약하게 고친 property는 옛 red 기록으로 증명되지 않는다. 값의 형식을 JSON 생성기의 멤버가 정하면 Proofmark 생성기는
    /// 그 값에 쓴 연산자가 어느 것인지 모른다. 그것이 코드 해시에서 빠지면, 제품과 연산자를 함께 틀리게 고친 뒤에도 통과와 옛 기록만 보고
    /// 증명되었다고 한다. 제품만 고친 실행에서는 처음부터 다시 빌드해도 옛 기록으로 증명되므로, 해시가 빌드마다 달라서 증명 아님이 된 것이 아니다.
    /// 아무도 고치지 않은 Zero는 연산자를 고친 실행에서도 증명되므로, 기록을 잃어서 증명 아님이 된 것도 아니다.
    /// 커밋한 red 기록으로 판정하는 동안의 테스트다. 판정이 그 기록을 보지 않게 되면(#226) 기대를 다시 정한다. 프레임워크와 무관해 MSTest로만
    /// 본다. dotnet test가 세 번 돈다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Property_whose_test_operator_was_weakened_is_not_proven_by_its_old_red()
    {
        const string Sum = "Shop.Tests.Sum";
        const string Zero = "Shop.Tests.Zero";
        var root = Directory.CreateTempSubdirectory("proofmark-weakened-");
        try
        {
            var tests = TestCommandTests.Repository.Create(root.FullName);
            var product = Path.Combine(root.FullName, "src", "Shop", "Order.cs");
            var money = Path.Combine(tests, "Money.cs");
            File.WriteAllText(money, """
                using System.Text.Json.Serialization;

                namespace Shop.Tests;

                public readonly record struct Money(int Cents)
                {
                    public static Money operator +(Money a, Money b) => new(a.Cents + b.Cents);
                }

                [JsonSerializable(typeof(Money))]
                internal partial class MoneyJson : JsonSerializerContext;
                """);
            File.WriteAllText(Path.Combine(tests, "OrderProperties.cs"), $$"""
                using System.Text.Json;
                using Microsoft.VisualStudio.TestTools.UnitTesting;
                using Proofmark;
                using Shop;

                namespace Shop.Tests;

                [TestClass]
                public sealed class OrderProperties
                {
                    [TestMethod, Proposition(Id = "{{Sum}}")]
                    public void Sum_adds_both() => Prop.Check(d =>
                    {
                        var a = JsonSerializer.Deserialize("{\"Cents\":" + d.Draw(Gen.Int(1, 100)) + "}", MoneyJson.Default.Money);
                        var b = JsonSerializer.Deserialize("{\"Cents\":" + d.Draw(Gen.Int(1, 100)) + "}", MoneyJson.Default.Money);
                        Assert.AreEqual((a + b).Cents, Order.Add(a.Cents, b.Cents));
                    });

                    [TestMethod, Proposition(Id = "{{Zero}}")]
                    public void Adding_zero_keeps_the_value() => Prop.Check(d =>
                    {
                        var a = d.Draw(Gen.Int(1, 100));
                        Assert.AreEqual(a, Order.Add(a, 0));
                    });
                }
                """);
            var red = RunCli("test", "--record", "--", "--project", tests, "-p:Stub=true");
            Assert.AreEqual(1, red.ExitCode, red.Stdout + red.Stderr);
            Assert.HasCount(2, Directory.GetFiles(Path.Combine(tests, ".proofmark", "red")), "Precondition: both reds are recorded.\n" + red.Stderr);

            // 다른 컴퓨터에서 처음 빌드하는 것처럼 obj/를 지운다. 제품만 바뀌면 MSBuild가 테스트 프로젝트를 다시 컴파일하지 않을 수 있고, 그러면 앞에서 정한 해시를 그대로 쓴다.
            Delete(new DirectoryInfo(Path.Combine(tests, "obj")));
            var fixedProduct = RunCli("test", "--", "--project", tests);

            Assert.AreEqual(Proven, fixedProduct.Verdict(Sum), "Only the product changed since the red, so the red still proves the property.\n" + fixedProduct.Stdout + fixedProduct.Stderr);

            Edit(product, "=> a + b;", "=> a;");
            Edit(money, "=> new(a.Cents + b.Cents);", "=> a;");
            var run = RunCli("test", "--", "--project", tests);

            Assert.AreEqual(Proven, run.Verdict(Zero), "Precondition: the record of a property that nobody edited still counts.\n" + run.Stdout + run.Stderr);
            Assert.AreEqual(NotProven, run.Verdict(Sum), "The product is wrong and the property passes only because its operator + was weakened, so its old red must not prove it.\n" + run.Stdout + run.Stderr);
            Assert.AreEqual(2, run.ExitCode, run.Stderr);
        }
        finally
        {
            Delete(root);
        }

        static void Edit(string path, string from, string to)
        {
            var text = File.ReadAllText(path);
            Assert.Contains(from, text, path);
            File.WriteAllText(path, text.Replace(from, to, StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// 프레임워크 하나의 차이: 테스트 프로젝트 파일, using, 클래스와 메서드의 특성, 단언. TUnit의 단언은 기다려야 하므로 TUnit의 property는 CheckAsync를 쓴다.
    /// 판은 저장소가 확인한 판(src/engine/src/README.md)이다.
    /// </summary>
    sealed record Framework(string Name, string Project, string Usings, string ClassAttribute, string TestAttribute, bool Async, Func<string, string, string> Equal)
    {
        const string Common = """
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
              </PropertyGroup>
              <PropertyGroup Condition="'$(Unregistered)' == 'true'">
                <DefineConstants>$(DefineConstants);UNREGISTERED</DefineConstants>
              </PropertyGroup>
            """;

        public static Framework Of(string name) => name switch
        {
            "mstest" => new(name, "<Project Sdk=\"MSTest.Sdk/4.5.3\">\n" + Common + "\n", "using Microsoft.VisualStudio.TestTools.UnitTesting;", "[global::Microsoft.VisualStudio.TestTools.UnitTesting.TestClass]", "TestMethod", false,
                (expected, actual) => $"Assert.AreEqual({expected}, {actual});"),
            "xunit" => new(name, "<Project Sdk=\"Microsoft.NET.Sdk\">\n" + Common + "\n  <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>\n  <ItemGroup><PackageReference Include=\"xunit.v3\" Version=\"4.0.2\" /></ItemGroup>\n",
                "using Xunit;", "", "Fact", false, (expected, actual) => $"Assert.Equal({expected}, {actual});"),
            "nunit" => new(name, "<Project Sdk=\"Microsoft.NET.Sdk\">\n" + Common
                + "\n  <PropertyGroup><OutputType>Exe</OutputType><EnableNUnitRunner>true</EnableNUnitRunner></PropertyGroup>\n  <ItemGroup>\n    <PackageReference Include=\"NUnit\" Version=\"4.6.1\" />\n    <PackageReference Include=\"NUnit3TestAdapter\" Version=\"6.4.0\" />\n  </ItemGroup>\n",
                "using NUnit.Framework;", "[global::NUnit.Framework.TestFixture]", "Test", false, (expected, actual) => $"Assert.That({actual}, Is.EqualTo({expected}));"),
            "tunit" => new(name, "<Project Sdk=\"Microsoft.NET.Sdk\">\n" + Common + "\n  <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>\n  <ItemGroup><PackageReference Include=\"TUnit\" Version=\"1.90.3\" /></ItemGroup>\n",
                "", "", "Test", true, (expected, actual) => $"await Assert.That({actual}).IsEqualTo({expected});"),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        };

        /// <summary>[Proposition] 메서드 하나. <paramref name="body"/>는 Drawer d를 받는 본문의 문장들이다.</summary>
        public string Property(string id, string method, string body) => Async
            ? $"    [{TestAttribute}, Proposition(Id = \"{id}\")]\n    public async Task {method}() => await Prop.CheckAsync(async (d, cancellationToken) =>\n    {{\n{body}\n    }});\n\n"
            : $"    [{TestAttribute}, Proposition(Id = \"{id}\")]\n    public void {method}() => Prop.Check(d =>\n    {{\n{body}\n    }});\n\n";
    }

    /// <summary>
    /// 임시 폴더의 작은 사용자 저장소: src/Shop(제품, -p:Stub=true면 stub), tests/Shop.Generators(사용자 생성기), tests/Shop.Tests(그 프레임워크의 테스트 프로젝트).
    /// 사용자 생성기는 Numbers.Twice의 구현을 쓰고, 테스트 컴파일에 Shop.Tests.Unregistered가 있으면 그 안에 [Proposition] 메서드 Total을 통째로 쓴다.
    /// </summary>
    static class Repository
    {
        public static string Create(string root, Framework framework)
        {
            var repo = RepositoryRoot();
            File.Copy(Path.Combine(repo, "global.json"), Path.Combine(root, "global.json"));
            Write(root, "src/Shop/Shop.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                    <Nullable>enable</Nullable>
                  </PropertyGroup>
                  <PropertyGroup Condition="'$(Stub)' == 'true'">
                    <DefineConstants>$(DefineConstants);STUB</DefineConstants>
                  </PropertyGroup>
                </Project>
                """);
            Write(root, "src/Shop/Order.cs", """
                namespace Shop;

                public static class Order
                {
                #if STUB
                    public static int Add(int a, int b) => 0;
                #else
                    public static int Add(int a, int b) => a + b;
                #endif
                }
                """);
            Write(root, "tests/Shop.Generators/Shop.Generators.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>netstandard2.0</TargetFramework>
                    <IsRoslynComponent>true</IsRoslynComponent>
                    <EnforceExtendedAnalyzerRules>true</EnforceExtendedAnalyzerRules>
                    <LangVersion>latest</LangVersion>
                  </PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="Microsoft.CodeAnalysis.CSharp" Version="5.0.0" PrivateAssets="all" />
                  </ItemGroup>
                </Project>
                """);
            Write(root, "tests/Shop.Generators/NumbersGenerator.cs", """
                using Microsoft.CodeAnalysis;

                namespace Shop.Generators;

                [Generator(LanguageNames.CSharp)]
                public sealed class NumbersGenerator : IIncrementalGenerator
                {
                    public void Initialize(IncrementalGeneratorInitializationContext context) =>
                        context.RegisterSourceOutput(context.CompilationProvider, static (output, compilation) =>
                        {
                            output.AddSource("Numbers.g.cs", "namespace Shop.Tests;\n\npublic static partial class Numbers\n{\n    public static partial int Twice(int value) => value + value;\n}\n");
                            if (compilation.GetTypeByMetadataName("Shop.Tests.Unregistered") is null) return;
                            var test =
                                compilation.GetTypeByMetadataName("Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute") is not null ? "global::Microsoft.VisualStudio.TestTools.UnitTesting.TestMethod"
                                : compilation.GetTypeByMetadataName("Xunit.FactAttribute") is not null ? "global::Xunit.Fact"
                                : compilation.GetTypeByMetadataName("NUnit.Framework.TestAttribute") is not null ? "global::NUnit.Framework.Test"
                                : "global::TUnit.Core.Test";
                            output.AddSource("Unregistered.g.cs", "namespace Shop.Tests;\n\npublic partial class Unregistered\n{\n    [" + test + ", global::Proofmark.Proposition]\n    public void Total() => global::Proofmark.Prop.Check(d => { });\n}\n");
                        });
                }
                """);
            var engine = Path.Combine(repo, "src", "engine");
            Write(root, "tests/Shop.Tests/Shop.Tests.csproj", framework.Project + $$"""
                  <ItemGroup>
                    <ProjectReference Include="../../src/Shop/Shop.csproj" />
                    <ProjectReference Include="../Shop.Generators/Shop.Generators.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
                    <ProjectReference Include="{{Path.Combine(engine, "src", "Proofmark.csproj")}}" />
                    <ProjectReference Include="{{Path.Combine(engine, "gen", "Proofmark.Generators.csproj")}}" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
                  </ItemGroup>
                </Project>
                """);
            Write(root, "tests/Shop.Tests/Unregistered.cs", $$"""
                namespace Shop.Tests;

                #if UNREGISTERED
                {{framework.ClassAttribute}}
                public partial class Unregistered
                {
                }
                #endif
                """);
            Write(root, "tests/Shop.Tests/Generated.cs", """
                using System.Text.Json.Serialization;
                using System.Text.RegularExpressions;
                using Microsoft.Extensions.Logging;

                namespace Shop.Tests;

                public sealed record Amount(int Value);

                [JsonSerializable(typeof(Amount))]
                internal partial class AmountJson : JsonSerializerContext;

                internal static partial class Patterns
                {
                    [GeneratedRegex(@"^\d+$")]
                    internal static partial Regex Digits();
                }

                internal static partial class Log
                {
                    [LoggerMessage(Level = LogLevel.Information, Message = "Total {Total}")]
                    internal static partial void Total(ILogger logger, int total);
                }

                public static partial class Numbers
                {
                    public static partial int Twice(int value);
                }

                internal sealed class Capture : ILogger
                {
                    public List<string> Lines { get; } = [];

                    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

                    public bool IsEnabled(LogLevel logLevel) => true;

                    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                        Lines.Add(formatter(state, exception));
                }
                """);
            const string draw = "        var a = d.Draw(Gen.Int(1, 100));\n        var b = d.Draw(Gen.Int(1, 100));\n";
            var properties = new StringBuilder()
                .AppendLine("using System.Text.Json;")
                .AppendLine("using Proofmark;")
                .AppendLine("using Shop;")
                .AppendLine(framework.Usings)
                .AppendLine()
                .AppendLine("namespace Shop.Tests;")
                .AppendLine()
                .AppendLine(framework.ClassAttribute)
                .AppendLine("public sealed class OrderProperties")
                .AppendLine("{")
                .Append(framework.Property(RegexId, "Regex", draw + "        " + framework.Equal("(a + b).ToString()", "Patterns.Digits().Match(Order.Add(a, b).ToString()).Value")))
                .Append(framework.Property(JsonId, "Json", draw + "        var text = JsonSerializer.Serialize(new Amount(Order.Add(a, b)), AmountJson.Default.Amount);\n        "
                    + framework.Equal("a + b", "JsonSerializer.Deserialize(text, AmountJson.Default.Amount)!.Value")))
                .Append(framework.Property(LoggerId, "Logger", draw + "        var capture = new Capture();\n        Log.Total(capture, Order.Add(a, b));\n        "
                    + framework.Equal("\"Total \" + (a + b)", "capture.Lines.Single()")))
                .Append(framework.Property(UserId, "User", draw + "        " + framework.Equal("Numbers.Twice(a)", "Order.Add(a, a)")))
                .Append(framework.Property(PlainId, "Plain", draw + "        " + framework.Equal("a + b", "Order.Add(a, b)")))
                .AppendLine("}");
            Write(root, "tests/Shop.Tests/OrderProperties.cs", properties.ToString());
            return Path.Combine(root, "tests", "Shop.Tests");
        }

        static void Write(string root, string relative, string text)
        {
            var path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.ReplaceLineEndings("\n") + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        static string RepositoryRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "Proofmark.slnx"))) return dir.FullName;
            throw new InvalidOperationException("Proofmark.slnx was not found above " + AppContext.BaseDirectory);
        }
    }
}
