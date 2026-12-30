using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Emit;

namespace Proofmark.Tests;

/// <summary>
/// 생성기 테스트의 작업대. 샘플 소스를 사용자 프로젝트처럼 컴파일한다: Proofmark를 참조하고, 생성기와 분석기를 붙이고,
/// 인터셉터 기능을 생성된 네임스페이스에 켠다. 결과를 메모리에 내보내 수집 가능한 로드 문맥에 불러와 property를 실제로 돌린다.
/// 생성기와 분석기는 형식 이름이 아니라 Proofmark.Generators 어셈블리에서 찾으므로, 구현이 형식을 나누거나 이름을 바꿔도 된다.
/// </summary>
internal static class Sample
{
    /// <summary>생성된 인터셉터의 네임스페이스. 패키지의 build/Proofmark.targets가 InterceptorsNamespaces에 더하는 값이다.</summary>
    public const string InterceptorsNamespace = "Proofmark.Generated";

    /// <summary>모든 샘플 앞에 붙이는 using. 샘플의 줄은 여기서 세 줄 밀린다.</summary>
    public const string Usings = "using System;\nusing System.Threading.Tasks;\nusing Proofmark;\n";

    public const string DefaultPath = "/repo/tests/Props.cs";

    static readonly Assembly GeneratorAssembly = Assembly.Load("Proofmark.Generators");

    /// <summary>실행 중인 테스트와 같은 런타임 어셈블리를 참조한다. 테스트 어셈블리 자신은 생성된 형식이 겹치지 않게 뺀다.</summary>
    static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileNameWithoutExtension(p) is not ("Proofmark" or "Proofmark.Tests"))
            .Select(p => MetadataReference.CreateFromFile(p)),
        MetadataReference.CreateFromFile(typeof(Prop).Assembly.Location),
    ];

    static readonly CSharpCompilationOptions Options = new(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable);

    /// <summary>패키지의 targets가 켜는 것과 같이, 생성된 네임스페이스에서만 인터셉터를 허용한다.</summary>
    public static CSharpParseOptions ParseOptions { get; } =
        new CSharpParseOptions(LanguageVersion.Preview).WithFeatures([new("InterceptorsNamespaces", InterceptorsNamespace)]);

    public static SyntaxTree Parse(string source, string path = DefaultPath) =>
        CSharpSyntaxTree.ParseText(Usings + source, ParseOptions, path, Encoding.UTF8);

    /// <summary><paramref name="references"/>는 런타임 어셈블리 밖에 더 참조할 어셈블리다(다른 어셈블리에 둔 제품 코드 등).</summary>
    public static CSharpCompilation Compilation(IEnumerable<(string Path, string Source)> files, string assemblyName = "Sample", IEnumerable<MetadataReference>? references = null) =>
        CSharpCompilation.Create(assemblyName, [.. files.Select(f => Parse(f.Source, f.Path))], [.. References, .. references ?? []], Options);

    public static GeneratorDriver Driver() => CSharpGeneratorDriver.Create(Generators(), parseOptions: ParseOptions);

    /// <summary>
    /// 빌드 속성을 생성기에 넘기는 드라이버. MSBuild는 CompilerVisibleProperty로 고른 속성을 생성된 .editorconfig의 전역 옵션
    /// <c>build_property.&lt;이름&gt; = &lt;값&gt;</c>으로 넘기고, 고른 속성이 정의되지 않았으면 빈 값으로 넘긴다. 키는 대소문자를 가리지 않는다.
    /// </summary>
    public static GeneratorDriver Driver(IReadOnlyDictionary<string, string> buildProperties) =>
        CSharpGeneratorDriver.Create(Generators(), parseOptions: ParseOptions, optionsProvider: new BuildProperties(buildProperties));

    /// <summary>
    /// 빌드 속성이 Proofmark의 분석기를 끄는가. MSBuild(Microsoft.Managed.Core.targets)는 RunAnalyzers나, 명령줄 빌드에서
    /// RunAnalyzersDuringBuild가 'false'면(MSBuild 비교라 대소문자를 가리지 않는다) 컴파일러에 분석기를 넘기지 않는다. 생성기는 그래도 돈다.
    /// </summary>
    public static bool AnalyzersOff(IReadOnlyDictionary<string, string>? buildProperties) =>
        buildProperties is not null && buildProperties.Any(p => p.Key is "RunAnalyzers" or "RunAnalyzersDuringBuild" && string.Equals(p.Value, "false", StringComparison.OrdinalIgnoreCase));

    public static SampleBuild Compile(string source, string path = DefaultPath, string assemblyName = "Sample") =>
        Compile([(path, source)], assemblyName);

    /// <summary>사용자 프로젝트의 설정(NoWarn, .editorconfig 심각도)을 바꾼 컴파일 옵션으로 컴파일한다.</summary>
    public static SampleBuild CompileWith(IEnumerable<(string Path, string Source)> files, Func<CSharpCompilationOptions, CSharpCompilationOptions> configure) =>
        Run(Driver(), Compilation(files).WithOptions(configure(Options))).Build;

    /// <summary>
    /// <paramref name="generators"/>는 Proofmark 생성기 옆에 붙일 다른 소스 생성기다(#205). 사용자 프로젝트에서처럼 모든 생성기가 같은 입력
    /// 컴파일을 받으므로, Proofmark 생성기는 그 출력을 보지 못하고 분석기는 본다.
    /// </summary>
    public static SampleBuild Compile(IEnumerable<(string Path, string Source)> files, string assemblyName = "Sample", IEnumerable<MetadataReference>? references = null,
        IEnumerable<ISourceGenerator>? generators = null) =>
        Run(generators is null ? Driver() : Driver().AddGenerators([.. generators]), Compilation(files, assemblyName, references)).Build;

    /// <summary>
    /// SDK가 모든 net11.0 프로젝트에 붙이는 소스 생성기(#205): Microsoft.NETCore.App.Ref 팩의 analyzers/dotnet/cs/에 있는 어셈블리 이름으로 고른다.
    /// 예: System.Text.RegularExpressions.Generator([GeneratedRegex]), System.Text.Json.SourceGeneration(JsonSerializerContext).
    /// 팩은 실행 중인 런타임과 같은 주 버전 중 가장 높은 것이다. 생성기 형식만 만들고, 같은 어셈블리의 코드 수정기(Workspaces 참조)는 불러오지 않는다.
    /// </summary>
    public static IReadOnlyList<ISourceGenerator> SdkGenerators(params string[] assemblies)
    {
        var frameworkDirectory = RuntimeEnvironment.GetRuntimeDirectory();
        var root = new DirectoryInfo(frameworkDirectory).Parent!.Parent!.Parent!.FullName;
        var packs = new DirectoryInfo(Path.Combine(root, "packs", "Microsoft.NETCore.App.Ref"));
        var pack = packs.GetDirectories()
            .Select(d => (Folder: d, Version: Version.TryParse(d.Name.Split('-')[0], out var v) ? v : null))
            .Where(p => p.Version is { } v && v.Major == Environment.Version.Major)
            .OrderByDescending(p => p.Version)
            .Select(p => p.Folder)
            .FirstOrDefault() ?? throw new AssertFailedException($"No Microsoft.NETCore.App.Ref {Environment.Version.Major}.x pack under {packs.FullName}.");
        List<ISourceGenerator> found = [];
        foreach (var name in assemblies)
        {
            var path = Path.Combine(pack.FullName, "analyzers", "dotnet", "cs", name + ".dll");
            Assert.IsTrue(File.Exists(path), path);
            var assembly = Assembly.LoadFrom(path);
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException partial)
            {
                types = [.. partial.Types.OfType<Type>()];
            }

            var generators = types
                .Where(t => !t.IsAbstract && t.IsDefined(typeof(GeneratorAttribute), inherit: false))
                .OrderBy(t => t.FullName, StringComparer.Ordinal)
                .Select(t => Activator.CreateInstance(t, nonPublic: true) switch
                {
                    IIncrementalGenerator incremental => incremental.AsSourceGenerator(),
                    ISourceGenerator generator => generator,
                    var other => throw new InvalidOperationException($"{t} is marked [Generator] but is {other?.GetType()}."),
                })
                .ToList();
            Assert.IsNotEmpty(generators, $"{path} has no source generator.");
            found.AddRange(generators);
        }

        return found;
    }

    /// <summary>
    /// 드라이버로 생성기를 돌리고 분석기를 붙인다. 증분 테스트는 돌려받은 드라이버를 다음 실행에 다시 쓴다.
    /// <paramref name="analyzers"/>가 false면 RunAnalyzers=false인 빌드처럼 분석기를 붙이지 않는다. 생성기는 그래도 돈다.
    /// </summary>
    public static (GeneratorDriver Driver, SampleBuild Build) Run(GeneratorDriver driver, Compilation compilation, bool analyzers)
    {
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);
        var attached = analyzers ? Analyzers() : [];
        ImmutableArray<Diagnostic> analyzerDiagnostics = attached.IsEmpty ? [] : output.WithAnalyzers(attached).GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult();
        List<GeneratedFile> generated =
        [
            .. driver.GetRunResult().Results
                .SelectMany(r => r.GeneratedSources)
                .Select(s => new GeneratedFile(s.HintName, s.SourceText.ToString()))
                .OrderBy(s => s.HintName, StringComparer.Ordinal)
                .ThenBy(s => s.Text, StringComparer.Ordinal),
        ];
        return (driver, new SampleBuild(compilation, output, [.. generatorDiagnostics, .. output.GetDiagnostics(), .. analyzerDiagnostics], generated));
    }

    /// <summary>
    /// 빌드 속성(<see cref="Driver(IReadOnlyDictionary{string, string})"/>)을 준 사용자 프로젝트처럼 컴파일한다. 속성이 분석기를 끄면
    /// (<see cref="AnalyzersOff"/>) 분석기를 붙이지 않는다.
    /// </summary>
    public static SampleBuild CompileWithBuildProperties(IEnumerable<(string Path, string Source)> files, IReadOnlyDictionary<string, string> buildProperties,
        string assemblyName = "Sample", IEnumerable<MetadataReference>? references = null) =>
        Run(Driver(buildProperties), Compilation(files, assemblyName, references), analyzers: !AnalyzersOff(buildProperties)).Build;

    /// <summary>드라이버로 생성기를 돌리고 분석기를 붙인다. 증분 테스트는 돌려받은 드라이버를 다음 실행에 다시 쓴다.</summary>
    public static (GeneratorDriver Driver, SampleBuild Build) Run(GeneratorDriver driver, Compilation compilation) => Run(driver, compilation, analyzers: true);

    /// <summary>생성기 어셈블리가 내보내는 모든 진단 규칙. 필드와 속성에 둔 서술자를 모두 모은다.</summary>
    public static IReadOnlyList<DiagnosticDescriptor> Descriptors()
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var types = GeneratorAssembly.GetTypes().Where(t => !t.ContainsGenericParameters).ToList();
        IEnumerable<object?> values =
        [
            .. types.SelectMany(t => t.GetFields(all)).Where(f => f.FieldType == typeof(DiagnosticDescriptor)).Select(f => f.GetValue(null)),
            .. types.SelectMany(t => t.GetProperties(all)).Where(p => p.PropertyType == typeof(DiagnosticDescriptor) && p.GetIndexParameters().Length == 0).Select(p => p.GetValue(null)),
            .. Analyzers().SelectMany(a => a.SupportedDiagnostics),
        ];
        return [.. values.OfType<DiagnosticDescriptor>().DistinctBy(d => d.Id).OrderBy(d => d.Id, StringComparer.Ordinal)];
    }

    static IEnumerable<ISourceGenerator> Generators() =>
        GeneratorAssembly.GetTypes()
            .Where(t => !t.IsAbstract && t.IsDefined(typeof(GeneratorAttribute), inherit: false))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .Select(t => Activator.CreateInstance(t) switch
            {
                IIncrementalGenerator incremental => incremental.AsSourceGenerator(),
                ISourceGenerator generator => generator,
                var other => throw new InvalidOperationException($"{t} is marked [Generator] but is {other?.GetType()}."),
            });

    static ImmutableArray<DiagnosticAnalyzer> Analyzers() =>
    [
        .. GeneratorAssembly.GetTypes()
            .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(DiagnosticAnalyzer)) && t.IsDefined(typeof(DiagnosticAnalyzerAttribute), inherit: false))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .Select(t => (DiagnosticAnalyzer)Activator.CreateInstance(t)!),
    ];
}

internal sealed record GeneratedFile(string HintName, string Text);

/// <summary>생성기를 돌린 컴파일 하나. 진단은 컴파일러, 생성기, 분석기의 것을 모두 담는다.</summary>
internal sealed record SampleBuild(Compilation Input, Compilation Output, IReadOnlyList<Diagnostic> Diagnostics, IReadOnlyList<GeneratedFile> Generated)
{
    public List<Diagnostic> Errors => [.. Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)];

    /// <summary>Proofmark 생성기와 분석기의 진단(PMG 계열).</summary>
    public List<Diagnostic> ProofmarkDiagnostics => [.. Diagnostics.Where(d => d.Id.StartsWith("PMG", StringComparison.Ordinal))];

    /// <summary>같은 규칙을 같은 자리에 두 번 이상 알린 것. 생성기와 분석기가 같은 잘못을 저마다 알리면 그렇게 된다.</summary>
    public List<Diagnostic> ReportedTwice => [.. ProofmarkDiagnostics.GroupBy(d => (d.Id, d.Location.GetLineSpan().Path, d.Location.GetLineSpan().Span)).Where(same => same.Count() > 1).Select(same => same.First())];

    public string GeneratedText => string.Concat(Generated.Select(g => g.Text));

    /// <summary>
    /// 사용자 소스에서 공개 진입점(Prop.Check, Prop.CheckAsync)을 부르는 곳마다, 생성된 네임스페이스의 인터셉터가 붙었는지 확인한다.
    /// 인터셉터는 숨긴 진입점(PropertyEntry의 같은 이름 메서드)을 직접 부르고, 첫 인자로 컴파일할 때 정한 상수 ID를 넘긴다.
    /// 넘긴 ID들을 돌려준다. 인터셉터가 없으면 실행할 때 파일과 줄로 ID를 찾는 옛 경로가 남아 있다는 뜻이다.
    /// </summary>
    public List<string> AssertIntercepted()
    {
        List<string> ids = [];
        foreach (var tree in Input.SyntaxTrees)
        {
            // 생성기는 트리를 더하기만 하므로, 사용자 트리는 결과 컴파일에도 그대로 있다.
            var model = Output.GetSemanticModel(tree);
            foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol { ContainingType: { Name: "Prop", ContainingNamespace.Name: "Proofmark" }, DeclaredAccessibility: Accessibility.Public } method) continue;
                var where = $"{method.Name} at {call.GetLocation().GetLineSpan()}";
#pragma warning disable RSEXPERIMENTAL002 // 인터셉터 조회는 실험 API다. 테스트에서만 쓴다.
                var interceptor = model.GetInterceptorMethod(call);
#pragma warning restore RSEXPERIMENTAL002
                Assert.IsNotNull(interceptor, $"{where} has no interceptor.");
                Assert.AreEqual(Sample.InterceptorsNamespace, interceptor.ContainingNamespace.ToDisplayString(), where);
                ids.Add(EntryIdPassedBy(interceptor, method.Name, where));
            }
        }

        Assert.IsNotEmpty(ids, "The sample has no public Prop.Check or Prop.CheckAsync call.");
        return ids;
    }

    /// <summary>인터셉터 본문에서 PropertyEntry.{name}을 부르는 곳은 하나이고, 첫 인자는 비지 않은 문자열 상수다.</summary>
    string EntryIdPassedBy(IMethodSymbol interceptor, string name, string where)
    {
        List<object?> passed = [];
        foreach (var reference in interceptor.DeclaringSyntaxReferences)
        {
            var model = Output.GetSemanticModel(reference.SyntaxTree);
            foreach (var call in reference.GetSyntax().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol { ContainingType: { Name: nameof(PropertyEntry), ContainingNamespace.Name: "Proofmark" } } entry || entry.Name != name) continue;
                var first = call.ArgumentList.Arguments.FirstOrDefault();
                passed.Add(first is null ? null : model.GetConstantValue(first.Expression) is { HasValue: true } constant ? constant.Value : null);
            }
        }

        Assert.HasCount(1, passed, $"The interceptor of {where} must call PropertyEntry.{name} once.");
        return passed[0] is string { Length: > 0 } id ? id : throw new AssertFailedException($"The interceptor of {where} passes no constant property ID.");
    }

    /// <summary>
    /// 오류 없이 컴파일되었는지 보고, 메모리에 내보내 수집 가능한 문맥에 불러온다. Proofmark는 기본 문맥의 것을 함께 쓴다.
    /// <paramref name="symbols"/>면 portable PDB를 함께 내보내고 불러온다. 빌드가 PDB를 내는 사용자 프로젝트처럼 스택에 샘플의 파일과 줄이 보인다.
    /// </summary>
    public LoadedSample Load(bool symbols = false)
    {
        var errors = Errors;
        Assert.IsEmpty(errors, string.Join("\n", errors));
        using var image = new MemoryStream();
        using var pdb = symbols ? new MemoryStream() : null;
        var emitted = pdb is null
            ? Output.Emit(image)
            : Output.Emit(image, pdb, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        image.Position = 0;
        pdb?.Position = 0;
        var context = new AssemblyLoadContext($"proofmark-sample-{Output.AssemblyName}", isCollectible: true);
        var assembly = context.LoadFromStream(image, pdb);
        // 빌드가 배포하는 것과 같이, 이 앱 하나를 실었다고 모듈 초기화 전에 엔진에 알린다.
        DeployedLibraries.Declare(assembly, image.ToArray());
        return new(context, assembly);
    }
}

/// <summary>불러온 샘플 어셈블리. 끝나면 문맥을 내린다.</summary>
internal sealed class LoadedSample(AssemblyLoadContext context, Assembly assembly) : IDisposable
{
    const BindingFlags AllMethods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    public Assembly Assembly => assembly;

    public void Dispose() => context.Unload();

    /// <summary>모듈 초기화를 돌린다. 생성된 코드는 여기서 property ID를 등록한다.</summary>
    public void Initialize() => RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);

    /// <summary>이름이 member인 [Proposition] 메서드. 오버로드가 있으면 매개변수 없는 것을 고른다.</summary>
    public MethodInfo Proposition(string member = "P", string? type = null)
    {
        List<MethodInfo> candidates =
        [
            .. assembly.GetTypes()
                .Where(t => type is null || t.FullName == type)
                .SelectMany(t => t.GetMethods(AllMethods))
                .Where(m => m.Name == member && m.CustomAttributes.Any(a => a.AttributeType == typeof(PropositionAttribute))),
        ];
        return candidates.Count == 1
            ? candidates[0]
            : candidates.SingleOrDefault(m => m.GetParameters().Length == 0)
                ?? throw new AssertFailedException($"Expected one [Proposition] method named {member}, found {candidates.Count}.");
    }

    /// <summary>[Proposition] 메서드를 돌려, 실패 예외가 알리는 property ID를 돌려준다. 샘플의 property는 늘 실패한다.</summary>
    public string FailingId(string member = "P", string? type = null) => Failure(member, type).PropertyId;

    /// <summary>[Proposition] 메서드를 돌려 그 실패 예외를 돌려준다. 샘플의 property는 늘 실패한다.</summary>
    public PropertyFailedException Failure(string member = "P", string? type = null) => Fail(Proposition(member, type));

    static PropertyFailedException Fail(MethodInfo method)
    {
        if (method.IsGenericMethodDefinition) method = method.MakeGenericMethod([.. method.GetGenericArguments().Select(_ => typeof(object))]);
        var target = method.IsStatic ? null : Activator.CreateInstance(method.DeclaringType!, nonPublic: true);
        object?[] arguments = [.. method.GetParameters().Select(p => DefaultOf(p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType))];
        try
        {
            if (method.Invoke(target, arguments) is Task task) task.GetAwaiter().GetResult();
        }
        catch (TargetInvocationException wrapped) when (wrapped.InnerException is not null)
        {
            return Expect(wrapped.InnerException);
        }
        catch (Exception direct)
        {
            return Expect(direct);
        }

        throw new AssertFailedException($"{method} returned normally, but every sample property fails.");
    }

    static PropertyFailedException Expect(Exception thrown) =>
        thrown as PropertyFailedException ?? throw new AssertFailedException($"Expected {nameof(PropertyFailedException)}, got {thrown}");

    static object? DefaultOf(Type type) => type.IsValueType ? Activator.CreateInstance(type) : null;
}

/// <summary>MSBuild가 생성한 .editorconfig의 전역 옵션처럼 빌드 속성을 <c>build_property.&lt;이름&gt;</c> 키로 내준다. 파일마다의 옵션은 없다.</summary>
internal sealed class BuildProperties(IReadOnlyDictionary<string, string> properties) : AnalyzerConfigOptionsProvider
{
    readonly Options global = new(properties.ToDictionary(p => "build_property." + p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase));

    public override AnalyzerConfigOptions GlobalOptions => global;

    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Options.Empty;

    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Options.Empty;

    sealed class Options(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public static readonly Options Empty = new([]);

        public override bool TryGetValue(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);

        public override IEnumerable<string> Keys => values.Keys;
    }
}
