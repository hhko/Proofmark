using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>시험용 제품을 빌드하는 방식. 같은 소스라도 본문의 모양이 다르다: 최적화는 지역 변수를 없애고, 런타임이 async를 맡으면 상태 기계 대신 본문이 그대로 남는다.</summary>
public enum ProductBuild
{
    Debug,
    Release,
    RuntimeAsync,
}

/// <summary>
/// 고친 제품을 제 문맥에 불러와 스위치를 정하는 작은 엔진. 진짜 엔진(BodySwitch) 없이 고친 본문만 시험하려고 스위치의 약속(<see cref="ResultFormat.SwitchType"/>)만 지킨다: 제품의 코드가 처음 도는 순간에
/// 필드를 정하고, 메서드가 시작할 때 <see cref="Way"/>로 답하고, 답을 바꾸는 부름 안에서 다시 부르는 제품 메서드에는 원래 본문을 준다. 진짜 엔진과 다른 것 하나: 작업은 끝나기를 기다렸다가 바꾼다.
/// </summary>
internal sealed class StubbedProduct : IDisposable
{
    /// <summary>끝나지 않는 작업을 실패로 바꾸는 한도. 값은 가설이다.</summary>
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    static readonly ConcurrentDictionary<AssemblyLoadContext, StubbedProduct> Living = [];

    readonly object? before = AppContext.GetData(ResultFormat.SwitchKey);
    readonly AssemblyLoadContext context;
    readonly Dictionary<string, Assembly> assemblies = [with(StringComparer.Ordinal)];
    readonly ConcurrentDictionary<(Module Module, int Row), MethodBase> methods = [];
    readonly ConcurrentDictionary<MethodBase, int> asked = [];
    readonly List<FieldInfo> modes = [];
    readonly AsyncLocal<bool> answering = new();

    [ThreadStatic]
    static MethodBase? again;

    /// <summary>제품과 그것을 부르는 어셈블리들(PE 바이트)을 불러온다. 코드는 아직 돌지 않는다.</summary>
    public StubbedProduct(params IEnumerable<byte[]> images) : this(isTiered: false, images)
    {
    }

    /// <param name="isTiered">보통의 앱처럼 덜 최적화한 코드로 돌기 시작하는가. 그러려면 내릴 수 없는 문맥이어야 한다: 내릴 수 있는 문맥의 코드는 런타임이 처음부터 최적화한다.</param>
    /// <param name="images">제품과 그것을 부르는 어셈블리들.</param>
    public StubbedProduct(bool isTiered, params IEnumerable<byte[]> images)
    {
        context = new("stubbed-product", isCollectible: !isTiered);
        context.Resolving += (_, wanted) => assemblies.GetValueOrDefault(wanted.Name ?? "");
        foreach (var image in images)
        {
            var assembly = context.LoadFromStream(new MemoryStream(image));
            assemblies.Add(assembly.GetName().Name!, assembly);
        }

        Living[context] = this;
        AppContext.SetData(ResultFormat.SwitchKey, (Action<object>)Attach);
    }

    public void Dispose()
    {
        AppContext.SetData(ResultFormat.SwitchKey, before);
        Living.TryRemove(context, out _);
        if (context.IsCollectible) context.Unload();
    }

    /// <summary>메서드 하나가 시작할 때 할 일(<see cref="ResultFormat.WayOriginal"/> 등). 처음에는 모두 원래 본문이다.</summary>
    public Func<MethodBase, int> Way { get; set; } = static _ => ResultFormat.WayOriginal;

    /// <summary>모든 부름을, 안쪽의 것까지, 대조로 돌린다. 진짜 엔진은 가장 바깥 부름만 대조로 돌리지만, 이렇게 하면 모든 메서드의 갈림을 한 번에 지난다.</summary>
    public bool KeepsEveryCall { get; init; }

    /// <summary>묻지 않고 정하는 방식(<see cref="ResultFormat.ModeStub"/>, <see cref="ResultFormat.ModeOriginal"/>)이나 메서드마다 묻기. 도는 중에도 바꿀 수 있다.</summary>
    public int Mode
    {
        get;
        set
        {
            field = value;
            lock (modes) modes.ForEach(mode => mode.SetValue(null, value));
        }
    } = ResultFormat.ModeAsk;

    /// <summary>할 일을 물어 온 메서드들.</summary>
    public IReadOnlyCollection<MethodBase> Asked => [.. asked.Keys];

    /// <summary>제품이나 부르는 쪽의 형식.</summary>
    public Type Type(string name) => assemblies.Values.Select(a => a.GetType(name)).OfType<Type>().Single();

    public Assembly Assembly(string name) => assemblies[name];

    /// <summary>정적 메서드를 부른다. 제품의 예외는 싸지 않고 그대로 온다.</summary>
    public object? Call(string type, string method, params object?[] arguments) => Call(Type(type).GetMethod(method)!, null, arguments);

    public static object? Call(MethodInfo method, object? target, params object?[] arguments) => method.Invoke(target, BindingFlags.DoNotWrapExceptions, null, arguments, null);

    static void Attach(object type)
    {
        var holder = (Type)type;
        if (AssemblyLoadContext.GetLoadContext(holder.Assembly) is { } context && Living.TryGetValue(context, out var product)) product.Join(holder);
    }

    void Join(Type holder)
    {
        var module = holder.Module;
        Set(ResultFormat.SwitchEnter, (Func<int, int>)(row => Enter(MethodAt(module, row), isSilent: false)));
        Set(ResultFormat.SwitchEnterSilent, (Func<int, int>)(row => Enter(MethodAt(module, row), isSilent: true)));
        Set(ResultFormat.SwitchLeave, (Action<int>)(_ => answering.Value = false));
        Set(ResultFormat.SwitchAfter, (Func<object?, object?, int, object?, object?>)After);
        Set(ResultFormat.SwitchMode, Mode);
        lock (modes) modes.Add(holder.GetField(ResultFormat.SwitchMode)!);

        void Set(string field, object value) => holder.GetField(field)!.SetValue(null, value);
    }

    MethodBase MethodAt(Module module, int row) => methods.GetOrAdd((module, row), static at => at.Module.ResolveMethod(0x06000000 | at.Row)!);

    int Enter(MethodBase method, bool isSilent)
    {
        asked[method] = 0;
        if (KeepsEveryCall)
        {
            // 자신을 다시 부른 안쪽 부름은 원래 본문을 돌린다. 그 사이에 다른 코드는 돌지 않는다.
            if (again == method)
            {
                again = null;
                return ResultFormat.WayOriginal;
            }

            again = method;
            return isSilent ? ResultFormat.WayWhole : ResultFormat.WayKept;
        }

        var way = Way(method);
        // 답이 없는 메서드의 답만 바꾸는 것은 아무 일도 하지 않는 것이다.
        if (isSilent) return way is ResultFormat.WayBlank || (way is ResultFormat.WaySwapped && !answering.Value) ? ResultFormat.WayBlank : ResultFormat.WayOriginal;
        if (way is not (ResultFormat.WayKept or ResultFormat.WaySwapped)) return way;
        if (answering.Value) return ResultFormat.WayOriginal;
        answering.Value = true;
        return way;
    }

    static object? After(object? own, object? stub, int way, object? error)
    {
        if (way == ResultFormat.WayKept)
        {
            if (error is Exception thrown) ExceptionDispatchInfo.Throw(thrown);
            return own;
        }

        try
        {
            if (own is not null) (own as Task ?? (Task)own.GetType().GetMethod(nameof(ValueTask.AsTask))!.Invoke(own, null)!).Wait(Limit);
        }
        catch (AggregateException)
        {
            // 원래 작업의 실패도 답이라 함께 바꾼다.
        }

        return stub;
    }

    // ---- 이미지 ----

    /// <summary>C# 소스를 제품 어셈블리로 컴파일한다. <paramref name="references"/>는 먼저 컴파일한 다른 어셈블리다.</summary>
    public static byte[] Compile(string assembly, string source, ProductBuild build = ProductBuild.Debug, OutputKind kind = OutputKind.DynamicallyLinkedLibrary, params IEnumerable<byte[]> references)
    {
        var compilation = Sample.Compilation([($"/repo/src/{assembly}.cs", source)], assembly, references.Select(r => MetadataReference.CreateFromImage(r)));
        compilation = compilation.WithOptions(compilation.Options.WithAllowUnsafe(true).WithOutputKind(kind).WithOptimizationLevel(build == ProductBuild.Debug ? OptimizationLevel.Debug : OptimizationLevel.Release));
        if (build == ProductBuild.RuntimeAsync)
        {
            var options = Sample.ParseOptions.WithFeatures([.. Sample.ParseOptions.Features, new("runtime-async", "on")]);
            compilation = compilation.RemoveAllSyntaxTrees().AddSyntaxTrees(compilation.SyntaxTrees.Select(t => CSharpSyntaxTree.ParseText(t.GetText(), options, t.FilePath)));
        }

        using var image = new MemoryStream();
        var emitted = compilation.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return image.ToArray();
    }

    /// <summary>제품 하나로 만든 stub들의 이미지. 열쇠는 stub의 이름이다.</summary>
    public static IReadOnlyDictionary<string, byte[]> StubsOf(byte[] product) => EngineStubs.Of([product]).ToDictionary(s => s.Name, s => s.Assemblies.Single().Image, StringComparer.Ordinal);

    /// <summary>본문이 있는 메서드마다 이름(바깥+안.메서드)과 본문의 IL. 메서드의 순서대로다.</summary>
    public static List<(string Name, byte[] Code)> Bodies(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        var reader = pe.GetMetadataReader();
        return [.. reader.MethodDefinitions.Select(reader.GetMethodDefinition).Where(m => m.RelativeVirtualAddress != 0)
            .Select(m => (NameOf(reader, m.GetDeclaringType()) + "." + reader.GetString(m.Name), pe.GetMethodBody(m.RelativeVirtualAddress).GetILBytes()!))];

        static string NameOf(MetadataReader reader, TypeDefinitionHandle handle) =>
            reader.GetTypeDefinition(handle) is var type && type.GetDeclaringType() is { IsNil: false } outer ? NameOf(reader, outer) + "+" + reader.GetString(type.Name) : reader.GetString(type.Name);
    }

    /// <summary>본문이 달라진 메서드가 이것들뿐인가. 이름은 <see cref="Bodies"/>의 것이고 차례는 보지 않는다.</summary>
    public static void AssertChanged(byte[] product, byte[] stubbed, string label, params IEnumerable<string> methods) =>
        Assert.AreEqual(Listed(methods), Listed(Bodies(product).Zip(Bodies(stubbed)).Where(pair => !pair.First.Code.AsSpan().SequenceEqual(pair.Second.Code)).Select(pair => pair.First.Name)), $"{label}: the changed methods.");

    static string Listed(IEnumerable<string> methods) => string.Join('\n', methods.Order(StringComparer.Ordinal));
}
