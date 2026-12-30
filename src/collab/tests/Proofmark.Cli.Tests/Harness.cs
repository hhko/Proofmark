using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 빌드에 넣을 property 하나. <paramref name="Body"/>는 Prop.Check(또는 Async이면 Prop.CheckAsync)에 넘길 C# 람다,
/// <paramref name="Options"/>는 PropertyOptions 식이다. Async이면 취소 토큰으로 Hooks.Cancel.Token을 넘긴다.
/// <paramref name="Covers"/>의 문자열마다 [Covers("...")] 한 줄을 [Proposition] 위에 적힌 순서대로 붙인다(#89).
/// </summary>
internal sealed record Spec(string Id, string Body, string? Options = null, bool Async = false, IReadOnlyList<string>? Covers = null);

/// <summary>CLI를 한 번 부른 결과.</summary>
internal sealed record CliRun(int ExitCode, string Stdout, string Stderr)
{
    /// <summary>표준 출력 전체를 JSON 문서 하나로 읽는다. 문서 뒤에 다른 것이 있으면 실패한다.</summary>
    public JsonElement Root
    {
        get
        {
            try
            {
                using var document = JsonDocument.Parse(Stdout);
                return document.RootElement.Clone();
            }
            catch (JsonException error)
            {
                throw new AssertFailedException($"The standard output is not one JSON report ({error.Message}). Exit code {ExitCode}.\n{Stdout}\n{Stderr}", error);
            }
        }
    }

    /// <summary>리포트의 property 항목, 리포트에 적힌 순서대로.</summary>
    public List<JsonElement> Properties => [.. Root.GetProperty("properties").EnumerateArray()];

    public List<string> Ids => [.. Properties.Select(p => p.GetProperty("id").GetString()!)];

    public JsonElement Entry(string id)
    {
        var found = Properties.Where(p => p.GetProperty("id").GetString() == id).ToList();
        Assert.HasCount(1, found, $"Expected one entry for [{id}] in:\n{Stdout}");
        return found[0];
    }

    public string Verdict(string id) => Entry(id).GetProperty("verdict").GetString()!;

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CliRun, object> Shown = [];

    /// <summary>
    /// 표준 오류 전체. 같은 실행에서 처음 부를 때만 모두 주고, 그 뒤에는 앞에 있다고만 말한다: 한 실행을 나눠 보는 행 수백 개가 함께 떨어지면 기록이 수십 MB가 된다. 떨어질 때만 부른다.
    /// </summary>
    public string WholeStderr() => Shown.TryAdd(this, this) ? "The whole standard error of the command:\n" + Stderr : "The whole standard error of the command is in the first failure that uses this run.";
}

/// <summary>
/// 사용자의 테스트 어셈블리 하나. 엔진 테스트의 작업대(Sample)로 [Proposition] 메서드를 실제로 컴파일하고(소스 생성기, 인터셉터),
/// 수집 가능한 문맥에 불러와 모듈 초기화로 ID를 등록한다. 한 번 불러온 어셈블리는 한 빌드(MVID 하나)다. 같은 소스를 다시
/// 컴파일하면 다른 빌드가 된다.
/// 한 번 불러온 어셈블리가 테스트 실행 하나다(테스트 호스트 프로세스는 테스트 어셈블리를 한 번 불러온다). 같은 Build의 RunInto를
/// 여러 번 부르면 한 실행 안에서 property를 나눠 돈 것이고, <see cref="Rerun"/>은 같은 빌드(같은 바이트, 같은 MVID)의 새 실행이다.
/// </summary>
internal sealed class Build : IDisposable
{
    /// <summary>다른 어셈블리에 둔 제품 코드의 어셈블리 이름. 테스트 어셈블리가 이 이름으로 참조한다.</summary>
    public const string ProductAssembly = "Built.Product";

    readonly LoadedSample loaded;
    readonly byte[] image;
    readonly byte[]? productImage;
    readonly Dictionary<string, MethodInfo> methods = [with(StringComparer.Ordinal)];
    readonly List<string> ids = [];
    readonly string name;

    /// <summary><paramref name="propertyIds"/>의 i번째 ID는 Built.Props의 메서드 P{i}의 것이다. 제품 어셈블리가 있으면 같은 문맥에 먼저 불러온다.</summary>
    Build(byte[] image, IReadOnlyList<string> propertyIds, string name, byte[]? productImage = null)
    {
        this.image = image;
        this.name = name;
        this.productImage = productImage;
        var context = new System.Runtime.Loader.AssemblyLoadContext($"proofmark-sample-{name}", isCollectible: true);
        if (productImage is not null)
        {
            var product = context.LoadFromStream(new MemoryStream(productImage));
            context.Resolving += (_, wanted) => wanted.Name == ProductAssembly ? product : null;
        }

        loaded = new LoadedSample(context, context.LoadFromStream(new MemoryStream(image)));
        // 빌드가 출력 폴더에 배포하는 것과 같이, 이 앱과 함께 실은 어셈블리를 모듈 초기화 전에 엔진에 알린다.
        DeployedLibraries.Declare(loaded.Assembly, productImage is null ? [image] : [image, productImage]);
        loaded.Initialize();
        var props = loaded.Assembly.GetType("Built.Props")!;
        for (var i = 0; i < propertyIds.Count; i++)
        {
            methods[propertyIds[i]] = props.GetMethod($"P{i}", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
            ids.Add(propertyIds[i]);
        }
    }

    public static Build Of(IReadOnlyList<Spec> specs, string assemblyName = "Sample", string note = "")
    {
        var source = new StringBuilder()
            .AppendLine("namespace Built;")
            .Append("// ").AppendLine(note)
            .AppendLine("public sealed record Line(decimal Price, int Quantity);")
            .AppendLine("public static class Hooks")
            .AppendLine("{")
            .AppendLine("    public static ulong? Seed;")
            .AppendLine("    public static int Cases;")
            .AppendLine("    public static System.Threading.CancellationTokenSource Cancel = new();")
            .AppendLine("    public static System.Collections.Generic.List<string> Drawn = new();")
            .AppendLine("}")
            .AppendLine("public static class Props")
            .AppendLine("{");
        for (var i = 0; i < specs.Count; i++)
        {
            var spec = specs[i];
            var id = SymbolDisplay.FormatLiteral(spec.Id, quote: true);
            var options = spec.Options ?? "null";
            foreach (var requirement in spec.Covers ?? []) source.Append("    [Covers(").Append(SymbolDisplay.FormatLiteral(requirement, quote: true)).AppendLine(")]");
            source.Append("    [Proposition(Id = ").Append(id).AppendLine(")]");
            source.AppendLine(spec.Async
                ? $"    public static async Task P{i}() => await Prop.CheckAsync({spec.Body}, {options}, Hooks.Cancel.Token);"
                : $"    public static void P{i}() => Prop.Check({spec.Body}, {options});");
        }

        source.AppendLine("}");
        return FromSource([(Sample.DefaultPath, source.ToString())], [.. specs.Select(s => s.Id)], assemblyName);
    }

    /// <summary>
    /// 손으로 쓴 소스 파일들을 사용자 테스트 프로젝트처럼 컴파일한다. 소스는 정적 클래스 Built.Props에 [Proposition] 메서드 P0, P1, ...을
    /// 두고, <paramref name="propertyIds"/>의 i번째가 P{i}의 property ID다. 본문의 모양(공백, 주석, 줄바꿈, 파일 경로)을 그대로 두어야 하는
    /// 테스트가 쓴다. <paramref name="product"/>를 주면 그 파일들은 따로 컴파일한 제품 어셈블리(<see cref="ProductAssembly"/>)가 되고
    /// 테스트 어셈블리가 그것을 참조한다. 사용자의 제품 코드가 테스트 프로젝트 밖의 어셈블리에 있는 것과 같다.
    /// <paramref name="buildProperties"/>를 주면 테스트 프로젝트의 MSBuild 속성(RunAnalyzers 등)을 생성기에 넘기고, 그 속성이 분석기를 끄면
    /// 분석기 없이 컴파일한다(<see cref="Sample.CompileWithBuildProperties"/>).
    /// <paramref name="sharing"/>을 주면 제품 어셈블리를 새로 컴파일하지 않고 그 빌드의 것을 쓴다. 두 테스트 프로젝트가 한 라이브러리의 같은 빌드를 참조하는 것과 같다.
    /// </summary>
    public static Build FromSource(IEnumerable<(string Path, string Source)> files, IReadOnlyList<string> propertyIds, string assemblyName = "Sample",
        IEnumerable<(string Path, string Source)>? product = null, IReadOnlyDictionary<string, string>? buildProperties = null, Build? sharing = null)
    {
        var productImage = sharing is not null ? sharing.productImage : product is null ? null : Emit(Sample.Compile(product, ProductAssembly));
        IEnumerable<MetadataReference>? references = productImage is null ? null : [MetadataReference.CreateFromImage(productImage)];
        var compiled = buildProperties is null
            ? Sample.Compile(files, assemblyName, references)
            : Sample.CompileWithBuildProperties(files, buildProperties, assemblyName, references);
        return new(Emit(compiled), propertyIds, assemblyName, productImage);
    }

    static byte[] Emit(SampleBuild compiled)
    {
        Assert.IsEmpty(compiled.Errors, string.Join("\n", compiled.Errors));
        using var image = new MemoryStream();
        var emitted = compiled.Output.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    }

    /// <summary>같은 빌드의 새 실행: 같은 바이트(같은 MVID)를 새 문맥에 불러온다. Hooks도 새로 시작한다.</summary>
    public Build Rerun() => new(image, ids, name, productImage);

    /// <summary>테스트 어셈블리의 바이트를 파일에 쓴다. 따로 띄운 프로세스가 <see cref="Load"/>로 같은 빌드(같은 MVID)를 불러온다. 제품 어셈블리는 싣지 않는다.</summary>
    public void Save(string path) => File.WriteAllBytes(path, image);

    /// <summary><see cref="Save"/>로 쓴 빌드를 이 프로세스에 불러온다.</summary>
    public static Build Load(string path, IReadOnlyList<string> propertyIds, string assemblyName) => new(File.ReadAllBytes(path), propertyIds, assemblyName);

    /// <summary>이 빌드의 MVID. 결과 파일이 빌드를 알아보는 값이다.</summary>
    public Guid Mvid => loaded.Assembly.ManifestModule.ModuleVersionId;

    public IReadOnlyList<string> Ids => ids;

    public void Dispose() => loaded.Dispose();

    /// <summary>property 하나를 돌린다. 통과하면 null, 아니면 던진 예외(실패, 취소).</summary>
    public Exception? Run(string id)
    {
        try
        {
            if (methods[id].Invoke(null, null) is Task task) task.GetAwaiter().GetResult();
            return null;
        }
        catch (TargetInvocationException wrapped) when (wrapped.InnerException is not null)
        {
            return wrapped.InnerException;
        }
        catch (Exception direct)
        {
            return direct;
        }
    }

    public PropertyFailedException? Fail(string id) => Run(id) switch
    {
        null => null,
        PropertyFailedException failure => failure,
        var other => throw new AssertFailedException($"{id} threw {other}"),
    };

    /// <summary>결과 폴더를 정하고 고른 property들(없으면 전부)을 그 폴더의 세션(<see cref="Harness.InSession"/>)으로 돌린다. 순서와 병렬 정도를 바꿀 수 있다.</summary>
    public Dictionary<string, Exception?> RunInto(string directory, IEnumerable<string>? which = null, int parallelism = 1, bool reverse = false)
    {
        var chosen = (which ?? ids).ToList();
        if (reverse) chosen.Reverse();
        Dictionary<string, Exception?> outcomes = [with(StringComparer.Ordinal)];
        var gate = new Lock();
        Harness.InSession(directory, () => Harness.WithVariable(Harness.ResultsVariable, directory, () =>
            Parallel.ForEach(chosen, new ParallelOptions { MaxDegreeOfParallelism = parallelism }, id =>
            {
                var outcome = Run(id);
                lock (gate) outcomes[id] = outcome;
            })));
        return outcomes;
    }

    /// <summary>
    /// stub 실행 하나(#226): 같은 테스트 빌드(같은 바이트, 같은 MVID)의 새 실행에 제품 <paramref name="productImage"/>(없으면 이 빌드의 제품)를 싣고,
    /// PROOFMARK_STUB(<see cref="Harness.StubVariable"/>)을 <paramref name="stub"/>으로 둔 채 고른 property들(없으면 전부)을 이 폴더의 세션으로 돌린다.
    /// proofmark test가 제품을 엔진 stub으로 바꿔 넣고 테스트를 다시 돌리는 것과 같다. 사람이 쓴 stub(<see cref="Product"/>)을 넣으면 IL 변환과 상관없이
    /// 판정만 본다. 묶음은 따로 적는다(<see cref="Harness.DeclareStubs"/>). <paramref name="trusted"/>를 끄면 제 stub을 믿으라고 말하지 않는다(<see cref="Harness.OnStub"/>).
    /// </summary>
    public Dictionary<string, Exception?> RunStubInto(string directory, string stub, byte[]? productImage = null, IEnumerable<string>? which = null, int parallelism = 1, bool reverse = false, bool trusted = true)
    {
        Dictionary<string, Exception?> outcomes = null!;
        if (trusted) Harness.OnStub(stub, Go);
        else Harness.WithVariable(Harness.StubVariable, stub, Go);
        return outcomes;

        void Go()
        {
            using var run = new Build(image, ids, name, productImage ?? this.productImage);
            outcomes = run.RunInto(directory, which, parallelism, reverse);
        }
    }

    /// <summary>
    /// proofmark test가 구현을 돌린 뒤 하는 일(#226): 이 빌드의 제품으로 엔진 stub 묶음을 만들고(<see cref="EngineStubs.Of"/>), 그 이름을 이 폴더의 세션에 적고,
    /// stub마다 stub 실행을 돈다. 제품 어셈블리가 있는 빌드(<see cref="FromSource"/>의 product)만 쓴다. 만든 묶음을 돌려준다.
    /// </summary>
    public IReadOnlyList<EngineStub> RunStubsInto(string directory, IEnumerable<string>? which = null)
    {
        Assert.IsNotNull(productImage, "Engine stubs are made from the product assembly, and this build has none.");
        var stubs = EngineStubs.Of([productImage]);
        Harness.DeclareStubs(directory, this, [.. stubs.Select(s => s.Name)]);
        foreach (var stub in stubs) RunStubInto(directory, stub.Name, stub.Assemblies.Single().Image, which);
        return stubs;
    }

    /// <summary>제품 어셈블리(<see cref="ProductAssembly"/>)만 컴파일한 바이트. 사람이 쓴 stub을 <see cref="RunStubInto"/>에 넣을 때 쓴다.</summary>
    public static byte[] Product(IEnumerable<(string Path, string Source)> files) => Emit(Sample.Compile(files, ProductAssembly));

    public T Hook<T>(string name) => (T)loaded.Assembly.GetType("Built.Hooks")!.GetField(name)!.GetValue(null)!;

    public void SetHook(string name, object? value) => loaded.Assembly.GetType("Built.Hooks")!.GetField(name)!.SetValue(null, value);
}

/// <summary>
/// CLI 테스트의 작업대. 빌드의 property를 엔진으로 실제로 돌려 결과 파일을 만들고(환경 변수 PROOFMARK_RESULTS가 가리키는 폴더),
/// CLI를 프로세스 안에서 부르거나 따로 띄운다.
/// </summary>
internal static class Harness
{
    public const string ResultsVariable = "PROOFMARK_RESULTS";
    public const string ReplayVariable = "PROOFMARK_REPLAY";

    /// <summary>
    /// 이번 실행의 세션(Q439). 있으면 엔진이 그 값을 ID 목록과 결과 파일에 적고, report --session &lt;값&gt;은 그 값이 적힌 파일만 증거로 센다.
    /// 초안 밖 가정(#80): 엔진은 PROOFMARK_RESULTS처럼 파일을 쓸 때 읽는다. 비었거나 공백뿐이면 없는 것으로 본다.
    /// </summary>
    public const string SessionVariable = "PROOFMARK_SESSION";

    /// <summary>stub 실행의 stub 이름(#226, <see cref="ResultFormat.StubVariable"/>). 작업대는 <see cref="OnStub"/> 안에서만 정한다.</summary>
    public const string StubVariable = "PROOFMARK_STUB";

    /// <summary>
    /// 이 프로세스에서 <paramref name="stub"/>의 stub 실행으로 돌린다. 엔진은 같은 프로세스에서 원래 코드와 견준 실패만 거부로 센다. 사람이 쓴 틀린 제품을 싣는 이 길에는 견줄 원래 코드가 없으므로, 작업대가 제 stub을
    /// 믿으라고 말한다(<see cref="StubRun.IsTrusted"/>, Q584). 프로세스 전체의 값이라 병렬로 돌리지 않는 테스트만 쓴다.
    /// </summary>
    public static void OnStub(string? stub, Action action)
    {
        var saved = StubRun.IsTrusted;
        StubRun.IsTrusted = true;
        try
        {
            WithVariable(StubVariable, stub, action);
        }
        finally
        {
            StubRun.IsTrusted = saved;
        }
    }

    /// <summary>
    /// 이 결과 폴더의 지금 세션에 빌드 <paramref name="build"/>가 거부해야 할 stub 묶음을 적는다(<see cref="HarnessEntry.DeclareStubs"/>). proofmark test가
    /// stub을 돌리기 전에 하는 일이다. 판정한 뒤면 다음 세션에 적는다(<see cref="InSession"/>).
    /// </summary>
    public static void DeclareStubs(string directory, Build build, params string[] stubs) =>
        InSession(directory, () => HarnessEntry.DeclareStubs(directory, Environment.GetEnvironmentVariable(SessionVariable) ?? Session, build.Mvid, stubs));

    /// <summary>파일의 글자. 엔진이 이 프로세스에서 그 파일을 쓰려고 열어 두었어도 읽는다. File.ReadAllText는 쓰는 쪽이 있으면 열지 못한다.</summary>
    public static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// 결과 폴더의 stub 결과 파일들(<see cref="ResultFormat.StubResultsSuffix"/>)이 담은 결과. 같은 파일, 빌드, 실행, property의 줄이 여럿이면 마지막 줄이다. 줄바꿈으로 끝나지 않은 파일은
    /// 판정과 같이 건너뛴다. 세션이 있는 stub 실행만 여기에 적는다.
    /// </summary>
    public static List<JsonElement> StubResults(string directory)
    {
        List<JsonElement> results = [];
        foreach (var file in Directory.GetFiles(directory, "*" + ResultFormat.StubResultsSuffix).Order(StringComparer.Ordinal))
        {
            var text = ReadShared(file);
            Dictionary<(string?, string?, string?), JsonElement> last = [];
            if (!text.EndsWith('\n')) continue;
            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement.Clone();
                last[(root.GetProperty("build").GetString(), root.GetProperty("run").GetString(), root.GetProperty("id").GetString())] = root;
            }

            results.AddRange(last.Values);
        }

        return results;
    }

    /// <summary>결과 폴더의 ID 목록에서 어셈블리 <paramref name="assembly"/>의 빌드 <paramref name="build"/>가 적은 빌드 표지(variant). 리포트가 stub을 부를 때 쓴다.</summary>
    public static string VariantOf(string directory, Build build)
    {
        foreach (var file in Directory.EnumerateFiles(directory, "*" + ResultFormat.ListSuffix))
        {
            using var list = JsonDocument.Parse(File.ReadAllBytes(file));
            if (list.RootElement.GetProperty("build").GetString() == build.Mvid.ToString("D") && list.RootElement.TryGetProperty("variant", out var variant))
                return variant.GetString()!;
        }

        throw new AssertFailedException($"No ID list of build {build.Mvid} with a variant in {directory}.");
    }

    /// <summary>
    /// 리포트 항목에 올 수 있는 필드: 결정적인 값만(`ADR 0025`의 실패 메시지). #226(`ADR draft-evidence-by-rejection`)으로 "red"(red 기록의 상태)는 없어졌다.
    /// "stubs"는 통과한 property가 거부한 엔진 stub 수와 전체 stub 수({"rejected": n, "total": m}), "notRejected"는 거부하지 못한 stub({"stub", "variant", "reason", "exception"})이다
    /// (초안 밖 가정, 테스트 에이전트: 관문을 켠 판정에서 통과한 항목에만 싣고, notRejected는 비면 싣지 않는다). "covers"는 [Covers]가 표시한
    /// 요구사항 ID다(#89). 컴파일할 때 정해지므로 결정적이다. 다시 실패하지 않은 실패에만 붙는 "reproduced"(Q484)는 여기 없다. 이 목록으로
    /// 검사하는 Mixed에는 그런 실패가 없어, 있으면 잘못이다. 그 필드는 ReproducedTests가 본다.
    /// </summary>
    public static readonly HashSet<string> AllowedFields =
    [
        with(StringComparer.Ordinal), "id", "covers", "verdict", "stubs", "notRejected", "counterexample", "exception", "replay", "signature", "stale", "seed",
    ];

    /// <summary>ID 목록에 있지만 이 빌드의 결과가 없는 property의 판정(남은 작업).</summary>
    public const string NotRun = "not-run";

    /// <summary>이번 세션에서 구현으로 통과했고, 그 빌드의 엔진 stub을 모두 단언으로 거부했다(#226). 종료 코드 0을 허락하는 유일한 판정이다.</summary>
    public const string Proven = "proven";

    /// <summary>이번 세션에서 통과했지만 거부하지 못한 엔진 stub이 있거나 stub이 하나도 없다(#226). 남은 작업(2)이다.</summary>
    public const string NotProven = "not-proven";

    /// <summary>검사한 사례가 하나도 없다. 테스트는 실패하고 리포트는 1이다.</summary>
    public const string Rejected = "rejected";

    public static DirectoryInfo NewDirectory() => Directory.CreateTempSubdirectory("proofmark-results-");

    public static void Delete(DirectoryInfo directory)
    {
        if (directory.Exists) directory.Delete(recursive: true);
    }

    /// <summary>
    /// 작업대의 첫 세션. 테스트 프로세스는 시작할 때 PROOFMARK_SESSION을 이 값으로 정하고(<see cref="HarnessSession"/>), 작업대의 판정(<see cref="Judge"/>)은
    /// --session으로 그 폴더의 세션을 준다. Q444: 세션 없는 report는 판정하지 않으므로(64), 작업대가 돌린 것에는 모두 세션이 있다. 세션을 다루는
    /// 테스트는 변수를 직접 바꾸고 --session을 직접 준다.
    /// proofmark test 한 번은 테스트를 돌리고 판정하는 것까지다. 그래서 작업대가 판정한(<see cref="Report(string)"/>) 폴더에 다시 돌리면 다음 세션이
    /// 열린다. red를 기록한 뒤 구현해 돌리는 두 단계는 세션 둘이다. 한 세션의 실패는 남으므로(Q489) 둘을 한 세션에 두면 green이 없다.
    /// </summary>
    public const string Session = "harness-session";

    /// <summary>결과 폴더마다 지금 세션의 번호와, 그 세션을 이미 판정했는지.</summary>
    static readonly Dictionary<string, (int Number, bool Judged)> Sessions = [with(StringComparer.Ordinal)];
    static readonly Lock SessionsGate = new();

    /// <summary>작업대가 이 결과 폴더에 마지막으로 연 세션.</summary>
    public static string SessionOf(string directory)
    {
        lock (SessionsGate) return NameOf(Sessions.GetValueOrDefault(Path.GetFullPath(directory)).Number);
    }

    static string NameOf(int number) => number == 0 ? Session : string.Create(CultureInfo.InvariantCulture, $"{Session}-{number + 1}");

    /// <summary>이 결과 폴더의 세션을 판정했다고 적는다. 다음 실행은 새 세션이다.</summary>
    static string Judging(string directory)
    {
        var folder = Path.GetFullPath(directory);
        lock (SessionsGate)
        {
            var number = Sessions.GetValueOrDefault(folder).Number;
            Sessions[folder] = (number, true);
            return NameOf(number);
        }
    }

    /// <summary>이 결과 폴더의 세션으로 돌린다. 판정한 뒤면 새 세션을 연다. 테스트가 세션을 직접 정했으면 그대로 둔다.</summary>
    public static void InSession(string directory, Action action)
    {
        if (Environment.GetEnvironmentVariable(SessionVariable) != Session)
        {
            action();
            return;
        }

        var folder = Path.GetFullPath(directory);
        string session;
        lock (SessionsGate)
        {
            var (number, judged) = Sessions.GetValueOrDefault(folder);
            if (judged) Sessions[folder] = (++number, false);
            session = NameOf(number);
        }

        WithVariable(SessionVariable, session, action);
    }

    /// <summary>
    /// 그 폴더의 세션을 proofmark test가 제 세션을 판정하듯 판정하고(<see cref="Judge"/>) 작업대의 세션을 닫는다. red 기록을 읽거나 쓸 테스트 프로젝트를 주지 않는다.
    /// </summary>
    public static CliRun Report(string directory) => Judge("--results", directory, "--session", Judging(directory));

    /// <summary>세션을 닫지 않고 지금까지의 결과를 판정한다. 다음 실행도 같은 세션이다.</summary>
    public static CliRun Peek(string directory) => Judge("--results", directory, "--session", SessionOf(directory));

    /// <summary>
    /// 테스트 프로젝트 폴더(<paramref name="project"/>)를 주고 <see cref="Judge"/>로 판정한다. CLI는 그 폴더의 .proofmark/red/에서 red 기록을 읽는다.
    /// <paramref name="flags"/>에 --record가 있을 때만 이번 실행에서 단언으로 반증된 실패를 그곳에 red 기록으로 쓴다(Q401).
    /// <paramref name="flags"/>에 --session이 없으면 그 폴더의 세션을 주고 닫는다.
    /// </summary>
    public static CliRun Report(string directory, string project, params string[] flags) =>
        Judge(["--results", directory, "--project", project, .. flags, .. flags.Contains("--session") ? (string[])[] : ["--session", Judging(directory)]]);

    /// <summary>
    /// Q507(수정): report --session은 proofmark test가 봉인한 세션만 판정하고, 증명됨과 0은 proofmark test 한 번만 낸다. 작업대는 세션을 손으로 정하므로
    /// 테스트 전용 진입점(<see cref="HarnessEntry.Judge"/>)으로 proofmark test가 제 세션에 내리는 판정을 받는다. 인자는 report의 것과 같다(명령 이름은 없다).
    /// </summary>
    public static CliRun Judge(params string[] args)
    {
        using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        using var stderr = new StringWriter(CultureInfo.InvariantCulture);
        var exitCode = HarnessEntry.Judge(args, stdout, stderr);
        return new(exitCode, stdout.ToString(), stderr.ToString());
    }

    /// <summary>손으로 정한 세션을 proofmark test가 dotnet test 뒤에 하듯 봉인한다(<see cref="HarnessEntry.Seal"/>). 그 뒤 report --session은 그 세션을 다시 판정할 수 있다.</summary>
    public static void Seal(string directory, string session) => HarnessEntry.Seal(directory, session);

    public static CliRun RunCli(params string[] args)
    {
        using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        using var stderr = new StringWriter(CultureInfo.InvariantCulture);
        var exitCode = Program.Run(args, stdout, stderr);
        return new(exitCode, stdout.ToString(), stderr.ToString());
    }

    /// <summary>
    /// 이미 빌드한 솔루션을 <paramref name="directory"/>에서 다시 빌드하지 않고 proofmark test처럼 돌려 판정한다(<see cref="HarnessEntry.TestBuilt"/>, #188).
    /// 명령줄은 <c>--no-build</c>를 거부하므로 프로세스 안에서 부른다. 환경 변수와 현재 폴더를 잠시 바꾸므로 병렬로 돌리지 않는 테스트만 쓴다.
    /// 작업대가 환경에 둔 세션과 결과 폴더는 지운다.
    /// </summary>
    public static CliRun TestBuilt(string directory, Dictionary<string, string?> environment, params string[] args) => TestBuiltTogether(directory, environment, args)[0];

    /// <summary>명령 여럿을 나란히 돌리는 <see cref="TestBuilt"/>. 환경 변수와 현재 폴더는 모든 명령에 같다. 명령마다 다른 앱을 돌려야 한다: 같은 앱의 사본은 한 명령만 쓴다.</summary>
    public static CliRun[] TestBuiltTogether(string directory, Dictionary<string, string?> environment, params string[][] commands)
    {
        var runs = new CliRun[commands.Length];
        Action run = () => Task.WaitAll([.. commands.Index().Select(command => Task.Factory.StartNew(() => Run(command.Index, command.Item), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))]);
        foreach (var (name, value) in new Dictionary<string, string?>(environment) { [SessionVariable] = null, [ResultsVariable] = null })
        {
            var inner = run;
            run = () => WithVariable(name, value, inner);
        }

        var saved = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(directory);
        try
        {
            run();
        }
        finally
        {
            Directory.SetCurrentDirectory(saved);
        }

        return runs;

        void Run(int index, string[] args)
        {
            using var stdout = new StringWriter(CultureInfo.InvariantCulture);
            using var stderr = new StringWriter(CultureInfo.InvariantCulture);
            var exitCode = HarnessEntry.TestBuilt(args, stdout, stderr);
            runs[index] = new(exitCode, stdout.ToString(), stderr.ToString());
        }
    }

    /// <summary>CLI를 따로 띄워 표준 출력의 바이트를 그대로 받는다.</summary>
    public static (int ExitCode, byte[] Stdout, string Stderr) CliProcess(IEnumerable<string> args, IReadOnlyDictionary<string, string?>? environment = null, string? workingDirectory = null)
    {
        var cli = Path.Combine(AppContext.BaseDirectory, "Proofmark.Cli.dll");
        Assert.IsTrue(File.Exists(cli), cli);
        return Process("dotnet", ["exec", cli, .. args], environment, workingDirectory);
    }

    /// <summary>
    /// 자식 프로세스 하나를 기다리는 한도. [Timeout]은 협조적 취소라 멈춘 자식을 끝내지 못하므로, 한도가 없으면 멈추거나 굶은 dotnet 하나가 테스트 실행을
    /// 몇 시간씩 붙잡는다(#187에서 5시간). 근거는 한가한 머신의 실측이다: CLI 테스트 전체가 9~10분, 자식 프로세스를 띄우는 가장 긴 테스트가 46초,
    /// 테스트 밖(클래스 준비 등)이 모두 합쳐 84초였다. 15분은 가장 긴 테스트의 약 20배이고 전체 실행보다 길다. 부하가 큰 머신에서 테스트가 2~3배 느려진
    /// 것도 넉넉히 덮는다.
    /// </summary>
    public static readonly TimeSpan ChildLimit = TimeSpan.FromMinutes(15);

    /// <summary>클래스 준비(빌드와 red 기록)에 주는 한도. 위 실측에서 CLI 테스트 전체(9~10분)의 세 배다. <see cref="Deadline"/>으로 건다.</summary>
    public static readonly TimeSpan SetupLimit = TimeSpan.FromMinutes(30);

    static readonly AsyncLocal<DateTime?> Due = new();

    /// <summary>돌려준 값을 버릴 때까지, 그 안의 자식 프로세스는 모두 합쳐 <paramref name="limit"/> 안에 끝나야 한다. 이미 더 이른 한도가 있으면 그것을 쓴다.</summary>
    public static IDisposable Deadline(TimeSpan limit)
    {
        var saved = Due.Value;
        var at = DateTime.UtcNow + limit;
        Due.Value = saved is { } earlier && earlier < at ? earlier : at;
        return new Restore(() => Due.Value = saved);
    }

    sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }

    /// <summary>자식 프로세스 하나를 지금부터 기다릴 수 있는 시간. <see cref="Process"/>를 거치지 않고 띄운 것도 이만큼만 기다린다.</summary>
    public static TimeSpan ChildTime
    {
        get
        {
            var left = Due.Value is { } due && due - DateTime.UtcNow < ChildLimit ? due - DateTime.UtcNow : ChildLimit;
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>
    /// <paramref name="setup"/>을 제 스레드에서 돌리고, <paramref name="limit"/> 안에 끝나지 않으면 두고 실패한다. <see cref="Deadline"/>은 자식 프로세스만 끊고 [Timeout]은 취소를 듣는 코드만 끊는다. 이 프로세스가 스스로 멈추면
    /// (상대가 없는 이름 있는 파이프를 여는 것 등) 둘 다 듣지 않아 CI가 제 한도까지 기다린다. 두고 가는 스레드는 배경이라 테스트 프로세스가 끝나는 것을 막지 않는다. 그것이 바꾼 환경 변수와 현재 폴더는 되돌아오지 않을 수
    /// 있으므로, 이렇게 끝난 뒤의 다른 실패는 믿지 않는다. 자식이 한도에서 끊기면 그때까지의 출력과 함께 실패하므로, 그것을 볼 수 있게 <paramref name="more"/>(없으면 20초)만큼 더 기다린다.
    /// </summary>
    public static void Within(TimeSpan limit, Action setup, TimeSpan? more = null)
    {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? thrown = null;
        var thread = new Thread(() =>
        {
            using var _ = Deadline(limit);
            try
            {
                setup();
            }
            catch (Exception error)
            {
                thrown = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error);
            }
        }) { IsBackground = true, Name = "setup" };
        thread.Start();
        if (!thread.Join(limit + (more ?? TimeSpan.FromSeconds(20)))) Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"The setup did not end within {limit}. This process itself or a command that it called without a process of its own is stuck."));
        thrown?.Throw();
    }

    /// <summary>
    /// 자식 프로세스를 돌리고 표준 출력의 바이트와, 콘솔의 코드 페이지와 관계없이 UTF-8로 읽은 표준 오류를 받는다(#221). <see cref="ChildLimit"/>(<see cref="Deadline"/>이 더 이르면 그것) 안에 끝나지 않으면,
    /// 그 자식과 손자를 모두 끝내고 그때까지 받은 출력과 함께 실패한다.
    /// </summary>
    public static (int ExitCode, byte[] Stdout, string Stderr) Process(string fileName, IEnumerable<string> args, IReadOnlyDictionary<string, string?>? environment = null, string? workingDirectory = null)
    {
        var (exitCode, stdout, stderr) = ProcessBytes(fileName, args, environment, workingDirectory);
        return (exitCode, stdout, Encoding.UTF8.GetString(stderr));
    }

    /// <summary>
    /// <see cref="Process"/>와 같되 표준 오류도 바이트 그대로 돌려준다. <paramref name="ownConsole"/>이면 Windows에서 자식에게 창 없는 새 콘솔을 준다.
    /// 그 안에서 코드 페이지를 바꿔도 이 테스트가 도는 콘솔과 병렬로 도는 다른 테스트에는 닿지 않는다(#221).
    /// </summary>
    public static (int ExitCode, byte[] Stdout, byte[] Stderr) ProcessBytes(string fileName, IEnumerable<string> args, IReadOnlyDictionary<string, string?>? environment = null, string? workingDirectory = null, bool ownConsole = false)
    {
        var start = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = ownConsole,
            WorkingDirectory = workingDirectory ?? "",
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        foreach (var (name, value) in environment ?? ReadOnlyDictionary<string, string?>.Empty)
        {
            if (value is null) start.Environment.Remove(name);
            else start.Environment[name] = value;
        }

        var limit = ChildTime;
        var clock = Stopwatch.StartNew();
        using var process = System.Diagnostics.Process.Start(start)!;
        var stdout = new MemoryStream();
        var stderr = new MemoryStream();
        var reading = Task.WhenAll(
            Task.Run(() => Copy(process.StandardOutput.BaseStream, stdout)),
            Task.Run(() => Copy(process.StandardError.BaseStream, stderr)));

        // 끝난 뒤에도 출력을 물려받은 손자(빌드 서버 등)가 살아 있으면 파이프가 닫히지 않는다. 그것도 같은 한도 안에서 기다린다.
        if (process.WaitForExit(limit) && reading.Wait(Remaining())) return (process.ExitCode, Snapshot(stdout), Snapshot(stderr));

        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // 이미 끝났다. 파이프를 붙잡은 손자는 남을 수 있다.
        }

        reading.Wait(TimeSpan.FromSeconds(10));
        throw new AssertFailedException(string.Create(CultureInfo.InvariantCulture,
            $"{fileName} {string.Join(' ', start.ArgumentList)} did not end within {limit} (in {workingDirectory ?? Environment.CurrentDirectory}), so it was stopped with its child processes. Output so far:\n{Encoding.UTF8.GetString(Snapshot(stdout))}\n{Encoding.UTF8.GetString(Snapshot(stderr))}"));

        TimeSpan Remaining() => limit - clock.Elapsed is var left && left > TimeSpan.Zero ? left : TimeSpan.Zero;

        static void Copy(Stream from, MemoryStream to)
        {
            var buffer = new byte[8192];
            int read;
            while ((read = from.Read(buffer)) > 0)
                lock (to) to.Write(buffer, 0, read);
        }

        static byte[] Snapshot(MemoryStream from)
        {
            lock (from) return from.ToArray();
        }
    }

    public static void WithVariable(string name, string? value, Action action)
    {
        var saved = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
        try
        {
            action();
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, saved);
        }
    }

    /// <summary>현재 스레드와 새 스레드(Parallel의 작업 스레드)의 문화권을 함께 바꾼다. 빈 이름은 고정 문화권이다.</summary>
    public static T WithCulture<T>(string name, Func<T> action)
    {
        var culture = name.Length == 0 ? CultureInfo.InvariantCulture : new CultureInfo(name);
        var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture, CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
        try
        {
            return action();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture, CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture) = saved;
        }
    }

    public const string Passes = "d => d.Draw(Gen.Int(0, 10))";
    public const string Throws = """_ => throw new InvalidOperationException("MESSAGE-MARKER")""";

    /// <summary>
    /// 리포트의 결정성을 흔드는 property 묶음(어셈블리 MixedA). 실패 메시지는 문화권, 시각, 머신에 따라 달라지고, 반례에는 decimal,
    /// double, 제어 문자가 든 문자열이 있다. ID에는 유니코드 정규화만 다른 것, 파일 이름에 쓸 수 없는 문자, Windows 예약 이름,
    /// 점으로 끝나는 것, 아주 긴 것이 있다. 대소문자만 다른 ID는 한 어셈블리에 둘 수 없으므로(PMG006) MixedB에 둔다.
    /// 실패와 거부에는 [Covers]가 있다(<see cref="MixedCovers"/>). 순서가 뒤섞이고 겹치며, 문화권 정렬이면 순서가 바뀌는 대소문자와
    /// 숫자, 한글이 섞여 있다. 빌드하는 문화권이 covers 순서에 스며들면 문화권을 바꾼 리포트가 다른 바이트가 된다.
    /// </summary>
    public static IReadOnlyList<Spec> MixedA { get; } =
    [
        new("Sample.Report.Passing", "d => d.Draw(Gen.Int(0, 100))"),
        new("Sample.Report.Failing", Covers: ["req~order-total~1"], Body: """
            d =>
            {
                var x = d.Draw(Gen.Int(0, 1_000_000));
                if (x > 500_000) throw new InvalidOperationException(string.Create(System.Globalization.CultureInfo.CurrentCulture, $"MESSAGE-MARKER {x / 100m:N2} at {DateTime.Now:F} on {Environment.MachineName}"));
            }
            """),
        new("Sample.Report.Values", """
            d =>
            {
                var line = d.Draw(Gen.Compose(e => new Line(e.Draw(Gen.Int(1, 99_999)) / 100m, e.Draw(Gen.Int(1, 9)))));
                d.Draw(Gen.Int(1, 999).Select(i => i / 7.0));
                d.Draw(Gen.Element("plain", "quote \" and \\ back", "line\r\nbreak", "tab\tand \u0000 nul", "주문"));
                if (line.Quantity > 0) throw new ArgumentOutOfRangeException(nameof(d), line, "MESSAGE-MARKER");
            }
            """, Covers: ["req~order-total~2", "req~Order-total~1", "req~주문-총액~1", "req~order-total~10", "req~order-total~2", "req~ı~1", "req~I~1", "req~i~1"]),
        new("Sample.Report.NothingChecked", "d => d.Draw(Gen.Int(0, 10).Where(_ => false))", Covers: ["req~nothing~1"]),
        new("Sample.Report.주문+총액", Passes),
        new("Sample.Report.case", Passes),
        new("Sample.Report.é", Passes),
        new("Sample.Report.é", Throws),
        new("CON", Passes),
        new("Sample.Report/slash\\back:colon*star?q\"quote<lt>gt|pipe", Throws),
        new("Sample.Report.ends with a dot.", Passes),
        new("Sample.Report." + new string('x', 400), Throws),
        new("Sample.Report.Outer+Inner.M`1(System.Int32,System.String[])", Passes),
    ];

    /// <summary>Mixed에서 [Covers]를 단 property와 리포트에 기대하는 covers: 서수 순, 겹침 없음, 받은 글자 그대로(#89).</summary>
    public static IReadOnlyDictionary<string, string[]> MixedCovers { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Sample.Report.Failing"] = ["req~order-total~1"],
        ["Sample.Report.Values"] = ["req~I~1", "req~Order-total~1", "req~i~1", "req~order-total~10", "req~order-total~2", "req~ı~1", "req~주문-총액~1"],
        ["Sample.Report.NothingChecked"] = ["req~nothing~1"],
    };

    /// <summary>같은 결과 폴더에 쓰는 두 번째 테스트 어셈블리(MixedB).</summary>
    public static IReadOnlyList<Spec> MixedB { get; } = [new("Sample.Report.CASE", Throws)];

    /// <summary>Mixed의 property마다 기대하는 판정. 제품도 stub 실행도 없으므로(stub 0개) 통과한 property는 증명 아님이다(#226).</summary>
    public static IReadOnlyDictionary<string, string> MixedVerdicts { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Sample.Report.Passing"] = NotProven,
        ["Sample.Report.Failing"] = "failed",
        ["Sample.Report.Values"] = "failed",
        ["Sample.Report.NothingChecked"] = Rejected,
        ["Sample.Report.주문+총액"] = NotProven,
        ["Sample.Report.case"] = NotProven,
        ["Sample.Report.CASE"] = "failed",
        ["Sample.Report.é"] = NotProven,
        ["Sample.Report.é"] = "failed",
        ["CON"] = NotProven,
        ["Sample.Report/slash\\back:colon*star?q\"quote<lt>gt|pipe"] = "failed",
        ["Sample.Report.ends with a dot."] = NotProven,
        ["Sample.Report." + new string('x', 400)] = "failed",
        ["Sample.Report.Outer+Inner.M`1(System.Int32,System.String[])"] = NotProven,
    };

    static readonly Lazy<(Build A, Build B)> MixedBuilds = new(() => (Build.Of(MixedA, "MixedA"), Build.Of(MixedB, "MixedB")));

    /// <summary>한 프로세스에서 한 번만 컴파일한 Mixed 빌드 둘.</summary>
    public static (Build A, Build B) Mixed => MixedBuilds.Value;

    /// <summary>Mixed의 두 어셈블리를 한 폴더에 돌린다.</summary>
    public static void RunMixed(string directory, int parallelism = 1, bool reverse = false)
    {
        var (a, b) = Mixed;
        if (reverse)
        {
            b.RunInto(directory, parallelism: parallelism, reverse: true);
            a.RunInto(directory, parallelism: parallelism, reverse: true);
        }
        else
        {
            a.RunInto(directory, parallelism: parallelism);
            b.RunInto(directory, parallelism: parallelism);
        }
    }

    /// <summary>Mixed를 새 폴더에 돌리고 그 리포트를 받는다. 문화권은 property와 CLI 모두에 걸린다.</summary>
    public static CliRun MixedReport(string culture = "en-US", int parallelism = 1, bool reverse = false)
    {
        var directory = NewDirectory();
        try
        {
            return WithCulture(culture, () =>
            {
                RunMixed(directory.FullName, parallelism, reverse);
                return Report(directory.FullName);
            });
        }
        finally
        {
            Delete(directory);
        }
    }
}

/// <summary>
/// 테스트 프로세스를 작업대의 세션 하나로 연다(Q444). 엔진은 파일을 쓸 때 PROOFMARK_SESSION을 읽으므로, 이 값이 테스트가 돌린 모든 property의
/// 결과에 적힌다. 따로 띄운 자식 프로세스는 이 환경을 물려받는다.
/// </summary>
[TestClass]
public sealed class HarnessSession
{
    [AssemblyInitialize]
    public static void Open(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Environment.SetEnvironmentVariable(Harness.SessionVariable, Harness.Session);
    }
}
