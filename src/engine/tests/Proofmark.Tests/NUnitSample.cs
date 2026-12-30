using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace Proofmark.Tests;

/// <summary>
/// NUnit 프로젝트의 작업대(#130). 샘플을 진짜 NUnit을 참조하는 사용자 프로젝트처럼 컴파일하고, NUnit 자신의 실행기로 돌려 NUnit이 테스트마다
/// 남기는 결과(XML)를 읽는다. 예외의 메시지만 보면 단언이 예외를 던지기 전에 테스트 문맥에 적은 것을 보지 못한다.
/// NUnit은 이 테스트 프로젝트의 참조가 아니다. 프로젝트가 패키지를 내려받아 nunit/ 아래의 버전마다 다른 폴더에 어셈블리만 복사하고, 샘플마다 자기 로드
/// 문맥에 불러온다. 그래서 MSTest로 쓴 테스트의 using과 형식 이름, 실행기에 섞이지 않고, 여러 버전을 한 프로세스에서 쓴다.
/// </summary>
internal sealed class NUnitSample : IDisposable
{
    /// <summary>최신 안정판. 이 이름들은 nunit/ 아래의 폴더이고, 버전은 ../app-packages/Versions.props에 있다.</summary>
    public const string Current = "latest";

    /// <summary>앞선 4.x. 최신판과 결과가 같은지 본다.</summary>
    public const string Previous = "4";

    /// <summary>3.x의 마지막 버전. EnterMultipleScope가 없다.</summary>
    public const string Older = "3";

    /// <summary>샘플 밖의 어셈블리로 컴파일해, 샘플에는 사용자가 쓴 코드와 생성된 코드만 둔다.</summary>
    const string HostSource = """
        using System.Collections.Generic;
        using System.Reflection;
        using NUnit.Framework.Api;
        using NUnit.Framework.Internal;

        public static class Host
        {
            public static string Run(Assembly tests, int workers)
            {
                var runner = new NUnitTestAssemblyRunner(new DefaultTestAssemblyBuilder());
                runner.Load(tests, new Dictionary<string, object> { ["NumberOfTestWorkers"] = workers });
                return runner.Run(TestListener.NULL, TestFilter.Empty).ToXml(true).OuterXml;
            }
        }
        """;

    readonly MethodInfo host;

    NUnitSample(LoadedSample loaded, MethodInfo host)
    {
        Loaded = loaded;
        this.host = host;
    }

    public LoadedSample Loaded { get; }

    public static MetadataReference Reference(string version = Current) => MetadataReference.CreateFromFile(FrameworkPath(version));

    public static SampleBuild Compile(string source, string version = Current) => Sample.Compile([(Sample.DefaultPath, source)], references: [Reference(version)]);

    /// <summary><paramref name="product"/>를 주면 테스트 어셈블리 밖의 제품 어셈블리로 따로 컴파일해 참조한다. 제품만 바꾼 두 빌드는 본문 해시가 같다.</summary>
    public static NUnitSample Load(string source, string version = Current, string? product = null)
    {
        if (product is null) return Load(Compile(source, version), version);
        var image = Emit(Sample.Compile(product, "/repo/src/Product.cs", "Shop"));
        return Load(Sample.Compile([(Sample.DefaultPath, source)], references: [Reference(version), MetadataReference.CreateFromImage(image)]), version, image);
    }

    public static NUnitSample Load(SampleBuild build, string version = Current, byte[]? product = null)
    {
        var tests = Emit(build);
        var hostImage = Emit(Sample.Compile([("/host/Host.cs", HostSource)], "NUnitHost", [Reference(version)]));
        var context = new AssemblyLoadContext($"proofmark-nunit-{version}", isCollectible: true);
        var framework = context.LoadFromAssemblyPath(FrameworkPath(version));
        var shop = product is null ? null : context.LoadFromStream(new MemoryStream(product));
        context.Resolving += (_, wanted) => wanted.Name == framework.GetName().Name ? framework : wanted.Name == shop?.GetName().Name ? shop : null;
        var run = context.LoadFromStream(new MemoryStream(hostImage)).GetType("Host")!.GetMethod("Run")!;
        var app = context.LoadFromStream(new MemoryStream(tests));
        // 빌드가 배포하는 것과 같이, 함께 실은 어셈블리(실행기, 제품)를 모듈 초기화 전에 엔진에 알린다. NUnit 프레임워크에는 property가 없다.
        DeployedLibraries.Declare(app, product is null ? [tests, hostImage] : [tests, hostImage, product]);
        return new(new LoadedSample(context, app), run);
    }

    /// <summary>
    /// 어셈블리의 모든 NUnit 테스트를 NUnit의 실행기로 돌리고 메서드 이름으로 결과를 돌려준다. <paramref name="workers"/>가 0이면 차례로 돈다.
    /// </summary>
    public IReadOnlyDictionary<string, NUnitResult> Run(int workers = 0)
    {
        var xml = XDocument.Parse((string)host.Invoke(null, [Loaded.Assembly, workers])!, LoadOptions.PreserveWhitespace);
        var results = xml.Descendants("test-case").Select(NUnitResult.Read).ToDictionary(r => r.Name, StringComparer.Ordinal);
        Assert.IsNotEmpty(results, $"NUnit ran no test:\n{xml}");
        return results;
    }

    public void SetField(string type, string name, object? value) => Loaded.Assembly.GetType(type)!.GetField(name)!.SetValue(null, value);

    public T Field<T>(string type, string name) => (T)Loaded.Assembly.GetType(type)!.GetField(name)!.GetValue(null)!;

    public void Dispose() => Loaded.Dispose();

    static string FrameworkPath(string version)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "nunit", version, "nunit.framework.dll");
        Assert.IsTrue(File.Exists(path), path);
        return path;
    }

    static byte[] Emit(SampleBuild build)
    {
        Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
        using var image = new MemoryStream();
        var emitted = build.Output.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    }
}

/// <summary>
/// NUnit이 테스트 하나에 남긴 결과. <paramref name="Message"/>와 <paramref name="Stack"/>은 실행기와 IDE가 보이는 텍스트이고,
/// <paramref name="Assertions"/>는 NUnit이 그 테스트에 따로 적은 단언 기록(실패, 오류, 경고)의 메시지다. <paramref name="Output"/>은 테스트가 쓴 출력이다.
/// </summary>
internal sealed partial record NUnitResult(string Name, string Outcome, string Message, string Stack, IReadOnlyList<string> Assertions, string Output = "")
{
    public static NUnitResult Read(XElement test) => new(
        (string)test.Attribute("methodname")!,
        (string)test.Attribute("result")!,
        Text((test.Element("failure") ?? test.Element("reason"))?.Element("message")),
        Text(test.Element("failure")?.Element("stack-trace")),
        [.. test.Elements("assertions").Elements("assertion").Select(a => Text(a.Element("message")))],
        Text(test.Element("output")));

    /// <summary>
    /// 처음 실패를 보이는 부분(Q449)을 뺀 메시지. 줄인 실패의 메시지가 처음 실패와 다르면 엔진은 처음 실패의 예외 줄을 그 재현 토큰과 함께 따로
    /// 보인다. 그것은 쌓인 기록이 아니라 정한 내용이므로, 최소 반례의 단언만 세는 검사에서 뺀다.
    /// </summary>
    public string WithoutFirstFailure => FirstFailure.Replace(Message, string.Empty);

    /// <summary>property의 반례부터 재현 토큰 앞까지: 엔진이 쓴 최소 반례와 그 예외. NUnit은 그 뒤에 안쪽 예외의 메시지를 한 번 더 붙인다.</summary>
    public string EnginePart => WithoutFirstFailure.Split("Replay token:")[0];

    public override string ToString() => $"{Name}: {Outcome}\nMessage:\n{Message}\nStack:\n{Stack}\nAssertions ({Assertions.Count}):\n{string.Join("\n--\n", Assertions)}";

    static string Text(XElement? element) => (element?.Value ?? string.Empty).ReplaceLineEndings("\n");

    [GeneratedRegex(@"^First failure: .*?^First failure token: \S+\n", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex FirstFailure { get; }
}
