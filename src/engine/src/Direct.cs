#pragma warning disable IL3002, IL2026, IL2067, IL2070, IL2072, IL2075, IL2077, IL2111
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Proofmark;

/// <summary>
/// 시제품(성능): stub 호스트에서 테스트 플랫폼을 띄우지 않고 [Proposition] 메서드만 부른다. 환경이 구현 실행과 똑같지 않아도 된다: 켬에서 실패하고 끔에서 통과한 것만 거부로 세고,
/// 순서는 무작위이므로, 환경 때문에 생긴 실패는 끔에서도 나와 떨어진다. 여기서 가르지 못한 것은 전처럼 앱을 통째로 띄운다.
/// </summary>
internal static class Direct
{
    /// <summary>시작 훅이 부른다. 모두 불렀으면 참이고, 그러면 앱의 Main은 부르지 않는다.</summary>
    public static bool Run(string app)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var test = Assembly.Load(new AssemblyName(app));
        RuntimeHelpers.RunModuleConstructor(test.ManifestModule.ModuleHandle);
        var loaded = clock.ElapsedMilliseconds;
        var all = In(test);
        Later.On = true;
        var workers = Workers(test);
        if (workers == 1) foreach (var at in all) at.Call();
        else
        {
            var next = -1;
            List<Thread> threads = [.. Enumerable.Range(0, Math.Min(workers, all.Count)).Select(_ => new Thread(() =>
            {
                for (var i = Interlocked.Increment(ref next); i < all.Count; i = Interlocked.Increment(ref next)) all[i].Call();
            }))];
            foreach (var thread in threads) thread.Start();
            foreach (var thread in threads) thread.Join();
        }

        var first = clock.ElapsedMilliseconds;
        Later.Go(ToCalls(all), () => InWorld(test));
        if (Environment.GetEnvironmentVariable("PM_LIGHTLOG") is { } log)
        {
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            var marks = (List<string>)AppContext.GetData("pm.marks")!;
            var from = DateTime.UtcNow.Ticks - clock.Elapsed.Ticks;
            File.AppendAllText($"{log}.{Environment.ProcessId}", string.Join('\n', (string[])["start " + self.StartTime.ToUniversalTime().Ticks, .. marks, "loaded " + (from + loaded * 10000), "first " + (from + first * 10000), "done " + (from + clock.Elapsed.Ticks)]) + "\n");
        }

        return true;
    }

    /// <summary>property마다 닿을 수 있는 것의 종류와 그 메서드의 토큰. CLI가 목록 옆에 적는다. 줄은 "종류 토큰 ID"다.</summary>
    public static Dictionary<string, (string Kinds, int Token)> Kinds()
    {
        Dictionary<string, (string, int)> kinds = [with(StringComparer.Ordinal)];
        if (RunVariables.Get(ResultFormat.StubOnlyVariable) is { Length: > 0 } list && Path.ChangeExtension(list, ".kinds") is var file && File.Exists(file))
            foreach (var line in File.ReadLines(file))
                if (line.Split(' ', 3) is [var kind, var token, var id]) kinds[id] = (kind, int.Parse(token, System.Globalization.CultureInfo.InvariantCulture));
        return kinds;
    }

    /// <summary>앱의 어셈블리를 새로 불러온 세계의 그것.</summary>
    public static IReadOnlyDictionary<string, Action> InWorld(Assembly test) => ToCalls(In(new World(Path.GetDirectoryName(test.ManifestModule.FullyQualifiedName)!).LoadFromAssemblyName(new AssemblyName(test.GetName().Name!))));

    static Dictionary<string, Action> ToCalls(IEnumerable<(string Id, Action Call)> all) => all.ToDictionary(static a => a.Id, static a => a.Call, StringComparer.Ordinal);

    /// <summary>이 어셈블리에서 돌릴 property와, 새 인스턴스로 그 메서드를 처음부터 부르는 것.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026")]
    [UnconditionalSuppressMessage("Trimming", "IL2072")]
    [UnconditionalSuppressMessage("Trimming", "IL2075")]
    public static List<(string Id, Action Call)> In(Assembly test)
    {
        RuntimeHelpers.RunModuleConstructor(test.ManifestModule.ModuleHandle);
        List<(string Id, Action Call)> all = [];
        if (PropertyRegistry.Owner(test) is not { } owner) return all;
        var known = Kinds();
        HashSet<string> ids = [with(StringComparer.Ordinal), .. PropertyRegistry.IdsOf(owner)];
        foreach (var (id, (kinds, token)) in known)
        {
            // 만들어진 등록부의 ID와 CLI가 메타데이터에서 읽은 ID가 같을 때만 부른다.
            if (!kinds.Contains('D') || !ids.Contains(id) || !StubRun.IsListed(id) || test.ManifestModule.ResolveMethod(token) is not MethodInfo { DeclaringType: { } type } method) continue;
            all.Add((id, () =>
            {
                try
                {
                    var it = method.IsStatic ? null : Activator.CreateInstance(type);
                    if (method.Invoke(it, null) is Task task) task.GetAwaiter().GetResult();
                }
                catch (Exception)
                {
                    // 결과는 엔진이 적었다.
                }
            }));
        }

        return all;
    }

    /// <summary>앱의 어셈블리를 새로 불러온 문맥. 정적 상태가 모두 새것이다. 엔진과 테스트 프레임워크와 .NET은 프로세스에 하나다: 닫힌 property는 그것들의 상태를 바꾸지 않는다.</summary>
    sealed class World(string folder) : System.Runtime.Loader.AssemblyLoadContext("world")
    {
        protected override Assembly? Load(AssemblyName name) =>
            name.Name is not { } own || own == "Proofmark" || IsFramework(own) || Path.Combine(folder, own + ".dll") is not { } file || !File.Exists(file) ? null : LoadFromAssemblyPath(file);
    }

    internal static bool IsFramework(string name) => name.StartsWith("MSTest", StringComparison.Ordinal) || name.StartsWith("Microsoft.VisualStudio.TestPlatform", StringComparison.Ordinal) || name.StartsWith("Microsoft.Testing.", StringComparison.Ordinal)
        || name.StartsWith("xunit", StringComparison.OrdinalIgnoreCase) || name.StartsWith("nunit", StringComparison.OrdinalIgnoreCase) || name.StartsWith("TUnit", StringComparison.Ordinal);

    static int Workers(Assembly test)
    {
        foreach (var attribute in test.GetCustomAttributesData())
            if (attribute.AttributeType.Name == "ParallelizeAttribute")
            {
                var given = attribute.NamedArguments.Where(static a => a.MemberName == "Workers").Select(static a => (int)a.TypedValue.Value!).FirstOrDefault();
                return given > 0 ? given : Environment.ProcessorCount;
            }

        return 1;
    }
}
