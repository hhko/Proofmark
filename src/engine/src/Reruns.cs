using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Proofmark;

/// <summary>
/// 시제품(#268): 사례 단위로 갈리지 않은 property를, 정적 상태와 픽스처까지 새로 해서 가른다. 앱이 끝난 뒤 같은 프로세스에서 시작점을 여러 번 더 부른다. 부르기 전마다 테스트와 제품 어셈블리의
/// 정적 필드를 비우고 정적 생성자를 다시 돌린다. 스위치의 순서는 미리 뽑는다. 상태가 덜 지워져도 한계는 그대로다: 결과가 본문과 무관하면 순서와 우연히 맞아야 한다.
/// </summary>
internal static class Reruns
{
    static readonly Dictionary<string, PropertyRun> Rest = [with(StringComparer.Ordinal)];
    static readonly Dictionary<string, bool> Failed = [with(StringComparer.Ordinal)];
    static readonly HashSet<Assembly> Own = [];
    static int armed;

    public static bool Active { get; private set; }

    public static void Add(PropertyRun run, Assembly? test)
    {
        lock (Rest)
        {
            Rest[run.PropertyId] = run;
            if (test is not null) Own.Add(test);
        }

        if (Interlocked.Exchange(ref armed, 1) == 0) AppDomain.CurrentDomain.ProcessExit += static (_, _) => Finish();
    }

    static int finished;

    /// <summary>앱이 끝났다. 처음 부를 때 한 번만 한다.</summary>
    public static void Finish()
    {
        if (Volatile.Read(ref armed) == 0 || Interlocked.Exchange(ref finished, 1) != 0) return;
        try
        {
            Go();
        }
        catch (Exception error)
        {
            File.AppendAllText(Environment.GetEnvironmentVariable("PM_RE")!, $"r ERROR {error.ToString().ReplaceLineEndings(" ")}\n");
        }
    }

    public static PropertyRun? Of(string id) => Rest.GetValueOrDefault(id);

    public static void Note(string id, bool failed)
    {
        lock (Rest) Failed[id] = failed;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    static void Go()
    {
        if (Assembly.GetEntryAssembly()?.EntryPoint is not { } main || Environment.GetEnvironmentVariable("PM_RE") is not { } log) return;
        Trace("go");
        Active = true;
        var output = Console.Out;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Console.SetOut(TextWriter.Null);
        // 처음 한 번은 세지 않는다. 준비에 드는 시간을 알아, 순서를 뽑기 전에 횟수를 정한다.
        var stage = BodySwitch.Answers ? 1 : 0;
        Round(main, false, stage);
        var one = clock.Elapsed;
        var count = int.TryParse(Environment.GetEnvironmentVariable("PM_RET"), out var given) ? given : Math.Clamp((int)(TimeSpan.FromSeconds(1) / one), 3, 20);
        Dictionary<string, string> lines = [];
        List<string> open = [.. Rest.Keys];
        for (; ; stage++)
        {
            var order = BodySwitch.Group.Draw(count);
            var fits = open.ToDictionary(id => id, static _ => 0, StringComparer.Ordinal);
            var ran = 0;
            foreach (var off in order)
            {
                Round(main, off, stage);
                ran++;
                foreach (var id in open)
                    if (Failed.TryGetValue(id, out var failed) && failed == !off) fits[id]++;
                    else if (fits[id] < count) fits[id] = -1000;
                if (fits.Values.All(static n => n < 0)) break;
            }

            foreach (var (id, fit) in fits)
                lines[id] = $"r {id} {(fit == count ? "OK" : "NO")} {ran}/{count} first {one.TotalMilliseconds:F0} all {clock.ElapsedMilliseconds} order {string.Concat(order.Select(static o => o ? 'o' : 'x'))} stage {stage}\n";
            open = [.. fits.Where(f => f.Value != count && Rest[f.Key].Silent).Select(static f => f.Key)];
            if (stage != 1 || open.Count == 0) break;
        }

        BodySwitch.Set(false);
        Console.SetOut(output);
        File.AppendAllText(log, string.Concat(lines.Values));
    }

    static void Trace(string at)
    {
        if (Environment.GetEnvironmentVariable("PM_TRACE") is { } file) File.AppendAllText(file, $"{Environment.ProcessId} {at}\n");
    }

    static void Round(MethodInfo main, bool off, int stage)
    {
        lock (Rest) Failed.Clear();
        BodySwitch.Answer(off, stage);
        Statics.Renew([.. BodySwitch.Products.Concat(Own).Distinct()]);
        Trace("main");
        try
        {
            if (main.Invoke(null, main.GetParameters().Length == 0 ? null : [Environment.GetCommandLineArgs()[1..]]) is Task task) task.GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // 이 차례는 결과가 없는 것으로 남는다.
        }
    }

    static readonly FieldInfo? Data = typeof(AppContext).GetField("s_dataStore", BindingFlags.Static | BindingFlags.NonPublic);
    static HashSet<string> given = [];

    /// <summary>앱의 코드가 돌기 전에 있던 것.</summary>
    internal static void Remember() => given = [with(StringComparer.Ordinal), .. (Data?.GetValue(null) as Dictionary<string, object?>)?.Keys ?? Enumerable.Empty<string>()];

    /// <summary>앱의 코드가 AppDomain과 AppContext에 담아 둔 것을 버린다. 시작할 때 있던 것과 우리의 것은 둔다.</summary>
    internal static void Forget()
    {
        if (Data?.GetValue(null) is not Dictionary<string, object?> all) return;
        lock (all)
            foreach (var name in all.Keys.Where(static name => !given.Contains(name) && !name.StartsWith("Proofmark.", StringComparison.Ordinal) && name != "APP_CONTEXT_BASE_DIRECTORY").ToList()) all.Remove(name);
        ForgetThreads();
    }

    /// <summary>
    /// 앱의 모듈 초기화 메서드([ModuleInitializer])를 다시 부른다. 거기서 패키지에 등록한 것(매핑, 형식 처리기)은 패키지의 캐시를 비울 때 함께 없어지고, 런타임은 다시 부르지 않는다.
    /// 다시 등록하지 못해 난 예외는 넘긴다: 비우지 않은 곳에는 처음 등록한 것이 그대로 있다.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("Trimming", "IL2075")]
    internal static void Initialize()
    {
        foreach (var assembly in BodySwitch.Products.Append(Assembly.GetEntryAssembly()).OfType<Assembly>())
            foreach (var type in assembly.GetTypes().Where(static t => !t.ContainsGenericParameters && !IsGenerated(t)))
                foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (method.IsDefined(typeof(System.Runtime.CompilerServices.ModuleInitializerAttribute), false) && !IsGenerated(method))
                        try
                        {
                            method.Invoke(null, null);
                        }
                        catch (TargetInvocationException)
                        {
                        }
    }

    /// <summary>생성기가 넣은 것에는 답이 없고, 프레임워크에 테스트를 등록하기도 한다(TUnit). 다시 돌리면 같은 테스트가 거듭 등록된다.</summary>
    internal static bool IsGenerated(MemberInfo member) => member.IsDefined(typeof(System.CodeDom.Compiler.GeneratedCodeAttribute), false)
        || member.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false) || member.IsDefined(typeof(ExcludeFromCodeCoverageAttribute), false);

    static readonly HashSet<FieldInfo> PerThread = [];

    /// <summary>
    /// 스레드마다 따로인 정적 필드([ThreadStatic])는 그 스레드에서만 비울 수 있다. 테스트는 스레드 풀에서 돌므로, 풀의 스레드 수만큼 함께 붙잡아 저마다 비우게 한다. 그런 필드가 없으면
    /// 아무 일도 하지 않는다. 앱이 만든 스레드의 것은 비우지 못한다.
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

    [UnconditionalSuppressMessage("Trimming", "IL2072")]
    static void Clear(FieldInfo field) => field.SetValue(null, field.FieldType.IsValueType ? Activator.CreateInstance(field.FieldType) : null);

    static readonly Dictionary<Assembly, List<Type>> Closed = [];

    /// <summary>
    /// 이 어셈블리의 코드가 쓰는, 인자가 정해진 제네릭 형식(Memo&lt;int&gt;). 인자마다 정적 필드가 따로 있는데 형식의 목록에는 열린 것만 있다. 메타데이터의 TypeSpec에서 찾는다.
    /// 제네릭 메서드 안에서만 인자가 정해지는 것은 알지 못한다.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("Trimming", "IL2070")]
    [UnconditionalSuppressMessage("SingleFile", "IL3000")]
    internal static List<Type> ClosedIn(Assembly assembly)
    {
        if (Closed.TryGetValue(assembly, out var known)) return known;
        HashSet<Type> found = [];
        using var pe = new System.Reflection.PortableExecutable.PEReader(File.OpenRead(assembly.Location));
        var reader = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
        for (var row = 1; row <= System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetTableRowCount(reader, System.Reflection.Metadata.Ecma335.TableIndex.TypeSpec); row++)
        {
            var blob = reader.GetBlobBytes(reader.GetTypeSpecification(System.Reflection.Metadata.Ecma335.MetadataTokens.TypeSpecificationHandle(row)).Signature);
            // 0x15 제네릭 인스턴스, 0x13과 0x1E는 열린 인자다. 다른 뜻의 바이트일 수도 있지만, 그러면 하나를 놓칠 뿐이다.
            if (blob[0] != 0x15 || blob.Contains((byte)0x13) || blob.Contains((byte)0x1E)) continue;
            if (assembly.ManifestModule.ResolveType(0x1B000000 | row) is { ContainsGenericParameters: false } type && (type.Assembly == assembly || BodySwitch.Products.Contains(type.Assembly))
                && type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Length > 0) found.Add(type);
        }

        return Closed[assembly] = [.. found];
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070")]
    internal static void ClearAll(Type type)
    {
        foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (field.IsLiteral || field.IsInitOnly || (field.Attributes & FieldAttributes.HasFieldRVA) != 0) continue;
            Clear(field);
            if (field.IsDefined(typeof(ThreadStaticAttribute), false)) PerThread.Add(field);
        }
    }
}
