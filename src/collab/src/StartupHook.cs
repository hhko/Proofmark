using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Reflection;
using System.Text;
using Proofmark.Cli;

/// <summary>
/// 미리 띄운 테스트 호스트를 Main 직전에 세워 둔다(#226의 비용). CLI가 이 어셈블리를 DOTNET_STARTUP_HOOKS로 걸면 .NET이 앱의 코드보다 먼저 <see cref="Initialize"/>를
/// 부르고, 돌아오면 앱의 Main을 부른다(이름과 자리는 .NET이 정한 것이다).
/// <list type="bullet">
/// <item>세워 둔 동안 앱의 어셈블리를 올리지 않는다. 모듈 초기화, 정적 생성자, 픽스처, property는 모두 CLI가 풀어 준 뒤에 돈다.</item>
/// <item>엔진이 읽을 변수(세션, 결과 폴더, stub의 이름)는 풀어 줄 때 받는다. 풀려나지 않은 호스트는 결과를 남길 수 없다.</item>
/// <item>CLI가 어떻게 끝나든 파이프가 끊기고, 그러면 이 호스트도 끝난다. 세워 둔 때도, 테스트를 돌리는 때도 그렇다.</item>
/// </list>
/// </summary>
[SuppressMessage("Design", "CA1050:Declare types in namespaces", Justification = ".NET looks for a type named StartupHook without a namespace.")]
internal static class StartupHook
{
    public const string HooksVariable = "DOTNET_STARTUP_HOOKS";

    /// <summary>풀어 줄 때까지 기다릴 파이프의 이름.</summary>
    const string GateVariable = "PROOFMARK_STUB_GATE";

    /// <summary>호스트가 끝날 때까지 열어 둘 파일(<c>AppImage.Holders</c>).</summary>
    const string HoldVariable = "PROOFMARK_STUB_HOLD";

    /// <summary>앱이 스스로 정한 <see cref="HooksVariable"/>의 값. 우리 훅이 맨 먼저 돌며 이 값으로 되돌린다. 앱의 훅은 그 뒤에, 지켜보는 가운데 돈다(<c>AppHooks</c>).</summary>
    internal const string TheirsVariable = "PROOFMARK_STUB_HOOKS";

    static FileStream? held;

    /// <summary>앱의 훅이 모두 돈 뒤에 할 일.</summary>
    static Action? last;

    /// <summary>시제품(성능): 구현 실행이 끝나면 열리는 문과, 이 호스트 혼자 남으면 열리는 문. 구현이 끝나기 전에 풀려난 호스트에만 있다.</summary>
    static ManualResetEventSlim[]? turn;

    /// <summary>CLI의 파이프에 잇는 한도(밀리초). 파이프는 호스트보다 먼저 있으므로, 잇지 못하면 CLI가 이미 없다. 가설이다.</summary>
    const int ConnectLimit = 10_000;

    /// <summary>CLI가 부른다. 띄울 호스트가 <paramref name="gate"/>에서 기다리고(null이면 기다리지 않는다) <paramref name="holders"/>를 열어 두게 한다.</summary>
    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "The tool is deployed as files.")]
    internal static void Hold(IDictionary<string, string?> environment, string? gate, string? holders)
    {
        if (gate is not null) environment[GateVariable] = gate;
        if (holders is not null) environment[HoldVariable] = holders;
        var ours = typeof(StartupHook).Assembly.Location;
        // .NET은 적힌 순서대로 돌린다. 앱의 훅이 있으면 우리 것을 뒤에 한 번 더 적는다: 앱의 시작점은 그것이 부른다.
        environment[HooksVariable] = environment.TryGetValue(HooksVariable, out var theirs) && theirs is { Length: > 0 } ? ours + Path.PathSeparator + theirs + (environment.ContainsKey("PM_DEFER") ? Path.PathSeparator + ours : "") : ours;
    }

    /// <summary>CLI가 부른다. 이어진 호스트를 풀어 준다. 호스트는 <paramref name="variables"/>를 엔진에 넘기고 Main으로 간다.</summary>
    internal static void Release(Stream gate, IReadOnlyDictionary<string, string> variables)
    {
        using var message = new MemoryStream();
        using (var writer = new BinaryWriter(message, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(variables.Count);
            foreach (var (name, value) in variables)
            {
                writer.Write(name);
                writer.Write(value);
            }
        }

        gate.Write(message.GetBuffer().AsSpan(0, (int)message.Length));
        gate.Flush();
    }

    static readonly List<string> marks = [];
    static void At(string name) { if (Environment.GetEnvironmentVariable("PM_LIGHTLOG") is not null) marks.Add(name + " " + DateTime.UtcNow.Ticks); }

    public static void Initialize()
    {
        if (last is not null)
        {
            last();
            return;
        }

        At("hook"); AppContext.SetData("pm.marks", marks);
        var hooks = Environment.GetEnvironmentVariable(HooksVariable)?.Split(Path.PathSeparator) ?? [];
        var again = hooks.Length > 1 && hooks[0] == hooks[^1];
        // 테스트가 띄우는 프로세스에는 걸리지 않게 하고, 앱이 정한 값을 보게 한다.
        Environment.SetEnvironmentVariable(HooksVariable, Environment.GetEnvironmentVariable(TheirsVariable));
        Environment.SetEnvironmentVariable(TheirsVariable, null);
        if (Environment.GetEnvironmentVariable(HoldVariable) is { Length: > 0 } holders)
        {
            Environment.SetEnvironmentVariable(HoldVariable, null);
            try
            {
                held = new(holders, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // CLI가 끊겼고 다음 명령이 벌써 이 폴더를 쓴다.
                Environment.Exit(1);
            }
        }

        if (Environment.GetEnvironmentVariable(GateVariable) is not { Length: > 0 } name)
        {
            WatchDisk();
            return;
        }

        Environment.SetEnvironmentVariable(GateVariable, null);
        var gate = new NamedPipeClientStream(".", name, PipeDirection.In, PipeOptions.CurrentUserOnly);
        try
        {
            gate.Connect(ConnectLimit);
            At("parked");
            var prep = Prep.Start();
            using var reader = new BinaryReader(gate, Encoding.UTF8, leaveOpen: true);
            var count = reader.ReadInt32();
            prep();
            // 환경에 두지 않는다. 앱의 코드가 볼 까닭이 없고, 값이 호스트마다 다르다(엔진의 RunVariables).
            Dictionary<string, string> variables = [];
            for (var left = count; left > 0; left--) variables[reader.ReadString()] = reader.ReadString();
            AppContext.SetData(ResultFormat.TakenVariables, variables);
            if (variables.ContainsKey(ResultFormat.StubTurnVariable)) AppContext.SetData(ResultFormat.TurnKey, turn = [new(), new()]);
            At("released");
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException)
        {
            Environment.Exit(1);
        }

        WatchDisk();
        At("watched");
        new Thread(() => EndWith(gate)) { IsBackground = true, Name = "Proofmark gate" }.UnsafeStart();
        if (Environment.GetEnvironmentVariable("PM_DEFER") == "1" && turn is not null && Environment.GetEnvironmentVariable("PM_ATEXIT") != "1")
        {
            if (again) last = Whole;
            else Whole();
        }

        if (Environment.GetEnvironmentVariable("PM_LIGHT") == "1" && Environment.GetEnvironmentVariable("PM_LIGHTAPP") is { Length: > 0 } app && Light(app)) Environment.Exit(0);
    }

    /// <summary>
    /// 앱의 Main을 여기서 부르고, 돌아오면 되풀이를 마친 뒤 끝낸다. .NET에 맡기면 되풀이할 자리가 앱의 종료 처리기 뒤밖에 없는데, 그때는 앱이 치운 것(임시 폴더, 서버)이 없다.
    /// 앱이 스스로 프로세스를 끝내면 엔진이 종료 처리기에서 되풀이한다.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Runs only in a test host that is not trimmed.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Runs only in a test host that is not trimmed.")]
    [UnconditionalSuppressMessage("Trimming", "IL2059", Justification = "Runs only in a test host that is not trimmed.")]
    static void Whole()
    {
        if (Assembly.GetEntryAssembly()?.EntryPoint is not { } main) return;
        // 픽스처는 첫 검사보다 먼저 돈다. 준비 코드를 온전히 두려면 앱의 코드보다 먼저 스위치를 켜야 한다.
        if (Environment.GetEnvironmentVariable("PM_FACE") == "1") System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(Assembly.Load("Proofmark").GetType("Proofmark.BodySwitch")!.TypeHandle);
        var code = main.Invoke(null, BindingFlags.DoNotWrapExceptions, null, main.GetParameters().Length == 0 ? null : [Environment.GetCommandLineArgs()[1..]], null) is int given ? given : Environment.ExitCode;
        Assembly.Load("Proofmark").GetType("Proofmark.Later")?.GetMethod("Finish")?.Invoke(null, null);
        Environment.Exit(code);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Runs only in a test host that is not trimmed.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Runs only in a test host that is not trimmed.")]
    static bool Light(string app) => Assembly.Load("Proofmark").GetType("Proofmark.Direct")?.GetMethod("Run")?.Invoke(null, [app]) is true;

    /// <summary>
    /// 엔진이 앞 실행이 디스크에 남긴 것을 지켜보게 한다. 생성된 모듈 초기화가 부르면 같은 어셈블리의 다른 모듈 초기화가 본 것을 놓친다. 풀려난 뒤여야 한다: 지켜보기
    /// 시작한 시각이 "앞 실행"의 끝이다.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Runs only in a test host that is not trimmed.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Runs only in a test host that is not trimmed.")]
    static void WatchDisk()
    {
        try
        {
            Assembly.Load("Proofmark").GetType("Proofmark.DiskTrace")?.GetMethod("Watch")?.Invoke(null, null);
        }
        catch (Exception error) when (error is IOException or BadImageFormatException)
        {
            // 앱 폴더에 엔진이 따로 없다. 모듈 초기화가 부른다.
        }
    }

    /// <summary>CLI는 이 호스트가 끝난 뒤에만 파이프를 닫는다. 먼저 끊겼으면 CLI가 없으므로 끝낸다. 테스트의 코드가 막지 못하게 종료 처리기를 기다리지 않는다.</summary>
    static void EndWith(Stream gate)
    {
        try
        {
            while (gate.ReadByte() is (1 or 2) and var level) turn?[level - 1].Set();
        }
        catch (IOException)
        {
        }

        using var self = Process.GetCurrentProcess();
        self.Kill();
    }
}

// 시제품(5번). PM_PREP=폴더: methods.txt가 있으면 준비하고, 없으면 이번에 컴파일한 것을 적는다. PM_ONLY=fw면 공유 프레임워크만.
#pragma warning disable
internal static class Prep
{
    static volatile bool stop;
    public static Action Start()
    {
        if (Environment.GetEnvironmentVariable("PM_PREP") is not { Length: > 0 } root) return () => { };
        var file = Path.Combine(root, "methods.txt");
        if (!File.Exists(file)) { _ = new Lis(file); return () => { }; }
        var fw = Environment.GetEnvironmentVariable("PM_ONLY") == "fw";
        int ok = 0, no = 0; long ms = 0; var done = false;
        var work = new Thread(() =>
        {
            var t = Stopwatch.GetTimestamp();
            Dictionary<string, Assembly?> asms = [];
            foreach (var l in File.ReadLines(file))
            {
                if (stop) break;
                var p = l.Split('\t');
                if (p.Length != 3) continue;
                if (fw && p[0][0] != 'F') { no++; continue; }
                try
                {
                    if (!asms.TryGetValue(p[0], out var a)) asms[p[0]] = a = Take(Assembly.Load(p[0][1..]));
                    if (a is null || a.ManifestModule.ModuleVersionId.ToString() != p[1]) { no++; continue; }
                    var m = a.ManifestModule.ResolveMethod(Convert.ToInt32(p[2], 16));
                    if (m is null || m.ContainsGenericParameters || m.DeclaringType is null or { ContainsGenericParameters: true } || m.IsAbstract || (m.IsConstructor && m.IsStatic)) { no++; continue; }
                    System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle); ok++;
                }
                catch { no++; }
            }
            done = !stop; ms = (long)Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        }) { IsBackground = true };
        work.Start();
        return () =>
        {
            var t = Stopwatch.GetTimestamp(); stop = true; work.Join();
            try { File.AppendAllText(Path.Combine(root, "log.txt"), $"prepared {ok} skipped {no} in {ms} ms, all {done}, joined {Stopwatch.GetElapsedTime(t).TotalMilliseconds:F0} ms\n"); } catch (IOException) { }
        };
    }
    // 모듈 초기화가 있으면 준비가 그것을 돌리므로 뺀다.
    static unsafe Assembly? Take(Assembly a)
    {
        if (!System.Reflection.Metadata.AssemblyExtensions.TryGetRawMetadata(a, out var blob, out var length)) return null;
        var r = new System.Reflection.Metadata.MetadataReader(blob, length);
        foreach (var h in r.GetTypeDefinition(System.Reflection.Metadata.Ecma335.MetadataTokens.TypeDefinitionHandle(1)).GetMethods())
            if (r.GetString(r.GetMethodDefinition(h).Name) == ".cctor") return null;
        return a;
    }
    sealed class Lis : System.Diagnostics.Tracing.EventListener
    {
        static readonly System.Collections.Concurrent.ConcurrentQueue<(ulong, string, uint)> Q = [];
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Seen = [];
        public Lis(string f) => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            var by = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && a.Location.Length > 0).ToList();
            var shared = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
            Dictionary<string, Assembly?> of = [];
            List<string> lines = [];
            foreach (var (_, type, token) in Q)
            {
                if (type.Contains('`') || type.Contains('[')) continue;
                if (!of.TryGetValue(type, out var a)) of[type] = a = by.FirstOrDefault(x => x.GetType(type) is not null);
                if (a is null) continue;
                var n = a.GetName().Name!; var f0 = a.Location.StartsWith(shared, StringComparison.OrdinalIgnoreCase);
                if (!f0 && !(n.StartsWith("Microsoft.Testing.") || n.StartsWith("MSTest") || n.StartsWith("Microsoft.VisualStudio.TestPlatform") || n.StartsWith("Microsoft.TestPlatform"))) continue;
                lines.Add((f0 ? "F" : "P") + n + "\t" + a.ManifestModule.ModuleVersionId + "\t" + token.ToString("x"));
            }
            try { File.WriteAllLines(f, lines.Distinct()); } catch (IOException) { }
        };
        protected override void OnEventSourceCreated(System.Diagnostics.Tracing.EventSource s) { if (s.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(s, System.Diagnostics.Tracing.EventLevel.Verbose, (System.Diagnostics.Tracing.EventKeywords)0x10); }
        protected override void OnEventWritten(System.Diagnostics.Tracing.EventWrittenEventArgs a) { if (a.EventName is "MethodLoadVerbose_V1" or "MethodLoadVerbose_V2") Q.Enqueue(((ulong)a.Payload![1]!, (string)a.Payload[6]!, (uint)a.Payload[4]!)); }
    }
}
