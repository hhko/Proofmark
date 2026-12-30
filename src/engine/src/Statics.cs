using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Proofmark;

/// <summary>
/// 앱의 정적 상태를 처음으로 되돌린다(#268, #277). 틀린 코드를 바꿀 때마다 새 상태에서 시작해야, 앞에서 받아 둔 답이 뒤의 결과를 정하지 않는다.
/// CLI가 고쳐 쓴 정적 생성자가 시작과 끝을 알려 오므로(<see cref="ResultFormat.StaticKey"/>), 돈 적이 있는 것만 끝난 차례대로 다시 돌린다. 돈 적 없는 것까지 돌리면 앱이 하지 않던 일(서버에
/// 접속하기)을 하고, 끝난 차례가 아니면 아직 새로 하지 않은 형식의 옛 답을 받아 둔다.
/// 되돌리지 못한 상태는 틀린 증명으로 이어질 수 있다. 원래 코드로 견줄 때 받아 둔 답이 남으면, 앞의 답과 지금의 답이 같은지만 보는 약한 property가 그 뒤의 틀린 코드에서만 실패한다. 제네릭 메서드 안에서만 인자가 정해지는
/// 형식(<see cref="ClosedIn"/>)과 앱이 만든 스레드의 필드(<see cref="ForgetThreads"/>)는 되돌리지 못한다.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2070", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2072", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = StubRun.NotTrimmed)]
[UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = StubRun.NotTrimmed)]
internal static class Statics
{
    const BindingFlags Own = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    static readonly Lock Gate = new();
    static readonly List<Type> Settled = [];
    static readonly HashSet<FieldInfo> PerThread = [];
    static readonly Dictionary<Assembly, List<Type>> Closed = [];

    /// <summary>AppDomain.SetData와 AppContext.SetData가 담는 곳. 지우는 공개 API는 없다.</summary>
    static readonly FieldInfo? Data = typeof(AppContext).GetField("s_dataStore", BindingFlags.Static | BindingFlags.NonPublic);

    static HashSet<string> given = [];

    /// <summary>첫 property가 시작할 때의 환경 변수와 현재 폴더(<see cref="Reach"/>).</summary>
    static volatile Tuple<Dictionary<string, string>, string>? reached;

    static volatile bool broken;

    [ThreadStatic]
    static Type? inner;

    [ThreadStatic]
    static int depth;

    /// <summary>이 스레드가 되돌리면서 제 손으로 다시 부르는 정적 생성자의 형식.</summary>
    [ThreadStatic]
    static Type? renewed;

    /// <summary>이 스레드가 그 정적 생성자를 다시 부르는 동안, 끊었는지 적는 곳. 어느 property의 것도 아니다.</summary>
    [ThreadStatic]
    static PropertySight? renewal;

    /// <summary>이 스레드가 새 문맥에서 정적 생성자를 시험해 보는 중인가(<see cref="IsHopeless"/>).</summary>
    [ThreadStatic]
    static bool isProbing;

    /// <summary>
    /// 되돌린 뒤에 정적 생성자 하나가 예외로 끝났는가. 진짜 프로그램이면 그 형식에 닿는 것은 모두 예외인데, 여기서는 빈 필드가 보인다. 그 상태에서 나온 결과는 쓰지 않는다.
    /// </summary>
    public static bool IsBroken => broken;

    /// <summary>이 스레드가 정적 생성자나, 다시 부른 모듈 초기화 안에 있는가.</summary>
    public static bool IsRunning => depth > 0;

    /// <summary>이 스레드가 다시 부른 정적 생성자를 끊었는가. 그러면 거기서 부르는 제품은 모두 던진다.</summary>
    public static bool IsCut => renewal?.IsCut == true;

    /// <summary>앱의 코드가 돌기 전에 부른다. 그때 AppContext에 있던 것은 앱이 담은 것이 아니므로 되돌릴 때 지우지 않는다.</summary>
    public static void Watch()
    {
        given = [with(StringComparer.Ordinal), .. (Data?.GetValue(null) as Dictionary<string, object?>)?.Keys ?? Enumerable.Empty<string>()];
        AppContext.SetData(ResultFormat.StaticKey, (Func<object, object?, object?>)Told);
    }

    /// <summary>
    /// property 하나가 시작하려 한다. 첫 번째면 그때의 환경 변수와 현재 폴더를 기억해 되돌릴 때 쓴다. 앱이 시작하기 전의 것으로 되돌리지 않는 까닭: 앱의 시작점이나 어셈블리의 준비가 정한 것은, 그것을 다시 돌리지 않고
    /// 바로 부르는 property에도 있어야 한다.
    /// </summary>
    public static void Reach()
    {
        if (reached is not null) return;
        lock (Gate) reached ??= new(Variables(), Environment.CurrentDirectory);
    }

    /// <summary>앱의 어셈블리를 새 문맥에 불러오려 한다. 정적 생성자는 거기서 저절로 다시 돈다.</summary>
    public static void Begin() => broken = false;

    /// <summary>
    /// 정적 생성자 하나가 시작했거나(<paramref name="ended"/>가 null) 끝났다(예외나 빈 문자열). 시작할 때 null이 아닌 것을 돌려주면 그 생성자는 제 본문을 스스로 한 번 부르고 끝을 알린다. 그
    /// 안쪽 부름의 시작에는 null을 돌려주어 본문을 돌게 한다. 끝에 예외를 돌려주면 그 생성자는 그것을 런타임에 던진다.
    /// </summary>
    static object? Told(object type, object? ended)
    {
        var which = (Type)type;
        var error = ended as Exception;
        if (ended is null)
        {
            if (inner == which)
            {
                inner = null;
                return null;
            }

            depth++;
            return inner = which;
        }

        var isLost = isProbing || (error is not null && IsHopeless(which, error));
        depth--;
        if (isLost) return error;
        lock (Gate)
        {
            Settled.Remove(which);
            Settled.Add(which);
            if (error is not null) broken = true;
        }

        if (error is not null && StubRun.Sight is { } waker) waker.Fault ??= error;
        return null;
    }

    /// <summary>
    /// 이 정적 생성자가 바깥에 닿으려다 막혔는데, 원래 코드에서도 똑같이 막히는가. 그러면 예외를 런타임에 넘긴다: 진짜 프로그램처럼 그 형식을 쓰는 것만 예외를 받고, 상관없는 property는 증명을 잃지 않는다. 넘기면 되돌릴 수 없으므로,
    /// 앱을 새로 불러온 문맥에서 원래 코드로 돌려 보고 정한다. 여기서 바로 다시 돌리면 틀린 코드가 정적 필드에 남긴 답을 본다.
    /// </summary>
    static bool IsHopeless(Type type, Exception error)
    {
        if (type == renewed || type.IsGenericType || StubBlockedException.In(error) is not { } blocked || AssemblyLoadContext.GetLoadContext(type.Assembly) != AssemblyLoadContext.Default) return false;
        isProbing = true;
        try
        {
            return StubBlockedException.In(DirectCalls.Initialize(type))?.What == blocked.What;
        }
        finally
        {
            isProbing = false;
        }
    }

    /// <summary>
    /// 이 어셈블리들의 정적 필드와 프로세스에 하나뿐인 다른 상태를 비우고, 돈 적 있는 정적 생성자를 끝난 차례대로 다시 돌린다. 생성자가 있는데 돈 적 없는 형식은 건드리지 않는다: 필드에 손대기만 해도 돈다.
    /// </summary>
    public static void Renew(IReadOnlyCollection<Assembly> own)
    {
        List<Type> again;
        lock (Gate)
        {
            again = [.. Settled.Where(t => own.Contains(t.Assembly) && !IsGenerated(t))];
            Settled.RemoveAll(again.Contains);
            broken = false;
        }

        foreach (var type in own.SelectMany(static a => TypesOf(a).Concat(ClosedIn(a))))
            if (!type.ContainsGenericParameters && type.TypeInitializer is null && type.Name is not ("<Module>" or ResultFormat.SwitchType) && !IsGenerated(type)) Clear(type);
        foreach (var type in again) Clear(type);
        // 정적 생성자가 여기에 담거나 여기서 읽을 수 있으므로 먼저 되돌린다.
        ForgetData();
        ForgetProcess();
        ForgetThreads();
        // Longest까지 기다리지 않는다: 박동은 시계보다 늦어서, 하나만 끝나지 않아도 CLI가 나아가지 않는 호스트로 보는 1분에 가까워진다.
        var most = Endless.Own;
        foreach (var type in again)
        {
            if (!Run(type, most)) most = Endless.First;
        }
    }

    /// <summary>
    /// 정적 생성자 하나를 제 손으로 다시 부른다. 틀린 답을 기다리느라 끝나지 않으면 한도에서 끊고, 예외로 끝난 것과 같이 둔다. 끊었으면 거짓이다. 그 상태에서 나온 결과는 쓰지 않으므로 나머지는 짧게만 기다린다:
    /// 끝나지 않는 것이 여럿이면 CLI가 호스트를 나아가지 않는 것으로 본다.
    /// </summary>
    static unsafe bool Run(Type type, TimeSpan most)
    {
        var before = depth;
        (renewed, renewal) = (type, new(""));
        Exception? error;
        try
        {
            error = Endless.Run(() =>
            {
                try
                {
                    // Invoke로 부르면 런타임이 이미 돈 것으로 알고 넘긴다.
                    ((delegate*<void>)type.TypeInitializer!.MethodHandle.GetFunctionPointer())();
                    return null;
                }
                catch (Exception thrown)
                {
                    return thrown;
                }
            }, most, renewal);
        }
        finally
        {
            (renewed, renewal) = (null, null);
        }

        if (error is null) return true;
        // 강제로 끊긴 것은 끝을 알리지 못한다(Told). 다음에 되돌릴 때 다시 불러야 한다.
        (depth, inner) = (before, null);
        lock (Gate)
        {
            if (!Settled.Contains(type)) Settled.Add(type);
            broken = true;
        }

        return error is not EndlessCaseException;
    }

    /// <summary>
    /// 앱의 모듈 초기화 메서드([ModuleInitializer])를 다시 부른다. 거기서 패키지에 등록한 것(매핑, 형식 처리기)은 패키지의 캐시를 비울 때(<see cref="PackageCaches"/>) 함께 없어지고, 런타임은 다시
    /// 부르지 않는다. 두 번 등록하지 못해 난 예외는 넘긴다: 비우지 않은 곳에는 처음 등록한 것이 그대로 있다.
    /// </summary>
    public static void Initialize(IEnumerable<Assembly> own)
    {
        foreach (var method in own.SelectMany(TypesOf).Where(static t => !t.ContainsGenericParameters && !IsGenerated(t)).SelectMany(static t => t.GetMethods(Own))
            .Where(static m => Has<ModuleInitializerAttribute>(m) == true && !IsGenerated(m)))
        {
            // 정적 생성자처럼 준비다. 견주는 때에는 원래 코드로 돈다.
            depth++;
            try
            {
                method.Invoke(null, null);
            }
            catch (TargetInvocationException)
            {
            }
            finally
            {
                depth--;
            }
        }
    }

    /// <summary>
    /// 이 어셈블리의 형식 가운데 불러올 수 있는 것. 앱과 패키지는 쓰지 않는 기능의 어셈블리를 두지 않기도 한다. 거기 있는 것을 물려받는 형식은 앱도 쓰지 못하고, 나머지는 잘 돈다.
    /// </summary>
    public static IEnumerable<Type> TypesOf(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException error)
        {
            return error.Types.OfType<Type>();
        }
    }

    /// <summary>하나를 묻다가 던지면 그 하나만 모르는 것(null, 거짓)으로 둔다. 두지 않은 어셈블리의 형식이나 특성이 들어 있으면 .NET이 던진다(<see cref="TypesOf"/>).</summary>
    public static T? Try<T>(Func<T?> ask)
    {
        try
        {
            return ask();
        }
        catch (Exception)
        {
            return default;
        }
    }

    /// <summary>필드의 형식. 두지 않은 어셈블리의 것이면 null이다. 그런 필드에는 아무도 담지 못한다.</summary>
    public static Type? TypeOf(FieldInfo field) => Try(() => field.FieldType);

    /// <summary>이 표시가 붙어 있는가. 두지 않은 어셈블리의 특성과 함께 붙어 있으면 알 수 없어 null이다.</summary>
    static bool? Has<T>(MemberInfo member) where T : Attribute => Try<bool?>(() => member.IsDefined(typeof(T), false));

    /// <summary>
    /// 도구가 만든 것인가. 거기에는 앱의 답이 없다. [ExcludeFromCodeCoverage]는 사용자도 붙이므로 도구의 표시로 보지 않는다.
    /// 프레임워크에 테스트를 등록하는 것을 다시 돌리면 같은 테스트가 거듭 등록된다. 그 가운데 TUnit의 정적 생성자와 MSTest 소스 생성의 모듈 초기화는 도구의 표시 없이 나오므로 이름 공간으로 안다.
    /// </summary>
    static bool IsGenerated(MemberInfo member) => (member as Type ?? member.DeclaringType)?.Namespace is "TUnit.Generated" or "Microsoft.VisualStudio.TestPlatform.MSTestAdapter.PlatformServices.SourceGeneration.Generated.Aot"
        || Has<System.CodeDom.Compiler.GeneratedCodeAttribute>(member) == true || Has<CompilerGeneratedAttribute>(member) == true;

    static void ForgetData()
    {
        if (Data?.GetValue(null) is not Dictionary<string, object?> all) return;
        lock (all)
            foreach (var name in all.Keys.Where(static name => !given.Contains(name) && !name.StartsWith("Proofmark.", StringComparison.Ordinal) && name != "APP_CONTEXT_BASE_DIRECTORY").ToList()) all.Remove(name);
    }

    /// <summary>앱이 바꾼 환경 변수와 현재 폴더를 되돌린다.</summary>
    static void ForgetProcess()
    {
        if (reached is not { } first) return;
        var now = Variables();
        foreach (var name in now.Keys.Except(first.Item1.Keys, first.Item1.Comparer).ToList()) Environment.SetEnvironmentVariable(name, null);
        foreach (var (name, value) in first.Item1)
            if (now.GetValueOrDefault(name) != value) Environment.SetEnvironmentVariable(name, value);
        if (Environment.CurrentDirectory != first.Item2 && Directory.Exists(first.Item2)) Environment.CurrentDirectory = first.Item2;
    }

    /// <summary>환경 변수. 임시 폴더는 엔진이 새것으로 바꾸고(<see cref="StubShadow.Renew"/>), CLI가 건넨 것은 엔진이 이미 거두었다(<see cref="RunVariables"/>).</summary>
    static Dictionary<string, string> Variables() => Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
        .Where(static one => one.Key is not ("TEMP" or "TMP" or "TMPDIR") && !((string)one.Key).StartsWith("PROOFMARK_", StringComparison.Ordinal))
        .ToDictionary(static one => (string)one.Key, static one => (string?)one.Value ?? "", OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    /// <summary>
    /// 스레드마다 따로인 정적 필드([ThreadStatic])는 그 스레드에서만 비울 수 있다. 테스트는 스레드 풀에서 돌므로, 풀의 스레드 수만큼 함께 붙잡아 저마다 비우게 한다. 앱이 스스로 만든 스레드의 것은
    /// 비우지 못한다.
    /// </summary>
    static void ForgetThreads()
    {
        if (PerThread.Count == 0) return;
        var count = Math.Max(1, ThreadPool.ThreadCount);
        using var together = new CountdownEvent(count);
        using var done = new CountdownEvent(count);
        for (var i = 0; i < count; i++)
            ThreadPool.UnsafeQueueUserWorkItem(_ =>
            {
                together.Signal();
                together.Wait(TimeSpan.FromMilliseconds(100));
                foreach (var field in PerThread) Clear(field);
                done.Signal();
            }, null);
        done.Wait();
    }

    /// <summary>
    /// 이 어셈블리의 코드가 쓰는, 인자가 정해진 제네릭 형식(Memo&lt;int&gt;). 인자마다 정적 필드가 따로 있는데 형식의 목록에는 열린 것만 있어서 메타데이터의 TypeSpec에서 찾는다. 제네릭 메서드
    /// 안에서만 인자가 정해지는 것은 알지 못한다.
    /// </summary>
    static List<Type> ClosedIn(Assembly assembly)
    {
        if (Closed.TryGetValue(assembly, out var known)) return known;
        HashSet<Type> found = [];
        using var pe = new PEReader(File.OpenRead(assembly.Location));
        var reader = pe.GetMetadataReader();
        for (var row = 1; row <= reader.GetTableRowCount(TableIndex.TypeSpec); row++)
        {
            var handle = MetadataTokens.TypeSpecificationHandle(row);
            var signature = reader.GetBlobBytes(reader.GetTypeSpecification(handle).Signature);
            // 0x15는 제네릭 인스턴스, 0x13과 0x1E는 열린 인자다. 다른 뜻의 바이트일 수도 있고, 그러면 하나를 놓친다.
            if (signature[0] != 0x15 || signature.Contains((byte)0x13) || signature.Contains((byte)0x1E)) continue;
            if (Try(() => assembly.ManifestModule.ResolveType(MetadataTokens.GetToken(handle))) is { ContainsGenericParameters: false } type && (type.Assembly == assembly || BodySwitch.Products.Contains(type.Assembly))
                && type.GetFields(Own).Length > 0) found.Add(type);
        }

        return Closed[assembly] = [.. found];
    }

    static void Clear(Type type)
    {
        foreach (var field in type.GetFields(Own))
        {
            // readonly는 생성자가 다시 채운다. 런타임은 리플렉션으로 쓰는 것을 막는다.
            if (field.IsLiteral || field.IsInitOnly || (field.Attributes & FieldAttributes.HasFieldRVA) != 0) continue;
            Clear(field);
            // 알 수 없으면 스레드마다 비운다. 보통의 필드라면 여러 번 비울 뿐이다.
            if (Has<ThreadStaticAttribute>(field) != false) PerThread.Add(field);
        }
    }

    /// <summary>값 형식이면 기본값이 담긴다. 태어날 때처럼 그 형식의 생성자는 부르지 않는다.</summary>
    static void Clear(FieldInfo field)
    {
        // 함수 포인터에 null을 담으면 .NET이 두 번째부터 던진다.
        if (TypeOf(field) is { } type) field.SetValue(null, type.IsFunctionPointer ? nint.Zero : null);
    }
}
