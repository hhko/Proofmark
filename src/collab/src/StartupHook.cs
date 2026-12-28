using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Reflection;
using System.Text;
using Proofmark.Cli;

/// <summary>
/// 미리 띄운 테스트 호스트를 Main 직전에 세워 두고, 풀려나면 그 Main을 부른다(#226의 비용, #275). CLI가 이 어셈블리를 DOTNET_STARTUP_HOOKS로 걸면 .NET이 앱의 코드보다 먼저
/// <see cref="Initialize"/>를 부른다(이름과 자리는 .NET이 정한 것이다).
/// <list type="bullet">
/// <item>세워 둔 동안 앱의 어셈블리를 올리지 않는다. 모듈 초기화, 정적 생성자, 픽스처, property는 모두 CLI가 풀어 준 뒤에 돈다.</item>
/// <item>엔진이 읽을 변수(세션, 결과 폴더, stub의 이름, 할 일)는 풀어 줄 때 받는다. 풀려나지 않은 호스트는 결과를 남길 수 없다.</item>
/// <item>풀려난 뒤에도 파이프로 문이 열리는 때를 듣는다(엔진의 Turn). CLI가 어떻게 끝나든 파이프가 끊기고, 그러면 이 호스트도 끝난다.</item>
/// </list>
/// </summary>
[SuppressMessage("Design", "CA1050:Declare types in namespaces", Justification = ".NET looks for a type named StartupHook without a namespace.")]
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Runs only in a test host that is not trimmed.")]
[UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "Runs only in a test host that is not trimmed.")]
internal static class StartupHook
{
    public const string HooksVariable = "DOTNET_STARTUP_HOOKS";

    /// <summary>풀어 줄 때까지 기다릴 파이프의 이름.</summary>
    const string GateVariable = "PROOFMARK_STUB_GATE";

    /// <summary>호스트가 끝날 때까지 열어 둘 파일(<c>AppImage.Holders</c>).</summary>
    const string HoldVariable = "PROOFMARK_STUB_HOLD";

    /// <summary>앱이 스스로 정한 <see cref="HooksVariable"/>의 값. 우리 훅이 맨 먼저 돌며 이 값으로 되돌린다. 앱의 훅은 그 뒤에, 지켜보는 가운데 돈다(<c>AppHooks</c>).</summary>
    internal const string TheirsVariable = "PROOFMARK_STUB_HOOKS";

    /// <summary>CLI의 파이프에 잇는 한도(밀리초). 파이프는 호스트보다 먼저 있으므로, 잇지 못하면 CLI가 이미 없다. 가설이다.</summary>
    const int ConnectLimit = 10_000;

    static FileStream? held;

    /// <summary>앱의 훅이 모두 돈 뒤에 할 일.</summary>
    static Action? last;

    /// <summary>엔진이 기다릴 문들(엔진의 Turn).</summary>
    static readonly ManualResetEventSlim[] Gates = [new(), new()];

    /// <summary>CLI가 부른다. 띄울 호스트가 <paramref name="gate"/>에서 기다리고 <paramref name="holders"/>를 열어 두게 한다.</summary>
    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "The tool is deployed as files.")]
    internal static void Hold(IDictionary<string, string?> environment, string gate, string? holders)
    {
        environment[GateVariable] = gate;
        if (holders is not null) environment[HoldVariable] = holders;
        var ours = typeof(StartupHook).Assembly.Location;
        // .NET은 적힌 순서대로 돌린다. 앱의 훅이 있으면 우리 것을 뒤에 한 번 더 적는다: 앱의 Main은 그것이 부른다.
        environment[HooksVariable] = environment.TryGetValue(HooksVariable, out var theirs) && theirs is { Length: > 0 } ? string.Join(Path.PathSeparator, ours, theirs, ours) : ours;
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

    public static void Initialize()
    {
        if (last is not null)
        {
            last();
            return;
        }

        var hooks = Environment.GetEnvironmentVariable(HooksVariable)?.Split(Path.PathSeparator) ?? [];
        // 테스트가 띄우는 프로세스에는 걸리지 않게 하고, 앱이 정한 값을 보게 한다.
        Environment.SetEnvironmentVariable(HooksVariable, Environment.GetEnvironmentVariable(TheirsVariable));
        Environment.SetEnvironmentVariable(TheirsVariable, null);
        if (Environment.GetEnvironmentVariable(GateVariable) is not { Length: > 0 } name) return;
        Environment.SetEnvironmentVariable(GateVariable, null);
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

        var gate = new NamedPipeClientStream(".", name, PipeDirection.In, PipeOptions.CurrentUserOnly);
        try
        {
            gate.Connect(ConnectLimit);
            using var reader = new BinaryReader(gate, Encoding.UTF8, leaveOpen: true);
            // 환경에 두지 않는다. 앱의 코드가 볼 까닭이 없고, 값이 호스트마다 다르다(엔진의 RunVariables).
            Dictionary<string, string> variables = [];
            for (var left = reader.ReadInt32(); left > 0; left--) variables[reader.ReadString()] = reader.ReadString();
            AppContext.SetData(ResultFormat.TakenVariables, variables);
            AppContext.SetData(ResultFormat.TurnKey, Gates);
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException)
        {
            Environment.Exit(1);
        }

        // 풀려난 뒤여야 한다: 지켜보기 시작한 시각이 "앞 실행"의 끝이다. 생성된 모듈 초기화가 부르면 같은 어셈블리의 다른 모듈 초기화가 본 것을 놓친다.
        Tell("DiskTrace", "Watch");
        new Thread(() => EndWith(gate)) { IsBackground = true, Name = "Proofmark gate" }.UnsafeStart();
        if (hooks.Length > 1) last = Whole;
        else Whole();
    }

    /// <summary>
    /// 앱의 Main을 여기서 부르고, 돌아오면 엔진이 property를 가리게 한 뒤(엔진의 Judge) 끝낸다. .NET에 맡기면 가릴 자리가 앱의 종료 처리기 뒤밖에 없는데, 그때는 앱이 치운 것(임시 폴더, 서버)이 없다.
    /// 앱이 스스로 프로세스를 끝내면 엔진이 종료 처리기에서 가린다.
    /// </summary>
    static void Whole()
    {
        // 픽스처는 첫 검사보다 먼저 돈다. 준비 코드를 온전히 두려면 앱의 코드보다 먼저 시작해야 한다. 엔진이 앱 폴더에 따로 없으면 .NET이 Main을 부르고, 생성된 모듈 초기화가 엔진을 시작한다.
        if (Assembly.GetEntryAssembly()?.EntryPoint is not { } main || !Tell("Judge", "Start")) return;
        object?[]? arguments = main.GetParameters().Length == 0 ? null : [Environment.GetCommandLineArgs()[1..]];
        var code = main.Invoke(null, BindingFlags.DoNotWrapExceptions, null, arguments, null) is int given ? given : Environment.ExitCode;
        Tell("Judge", "Finish");
        Environment.Exit(code);
    }

    /// <summary>엔진의 메서드를 부른다. 앱 폴더에 엔진이 따로 없으면 거짓이다.</summary>
    static bool Tell(string type, string method)
    {
        MethodInfo? found;
        try
        {
            found = Assembly.Load("Proofmark").GetType("Proofmark." + type)?.GetMethod(method);
        }
        catch (Exception error) when (error is IOException or BadImageFormatException)
        {
            return false;
        }

        found?.Invoke(null, BindingFlags.DoNotWrapExceptions, null, null, null);
        return found is not null;
    }

    /// <summary>
    /// 문이 열리는 때를 듣는다. CLI는 이 호스트가 끝난 뒤에만 파이프를 닫는다. 먼저 끊겼으면 CLI가 없으므로 끝낸다. 테스트의 코드가 막지 못하게 종료 처리기를 기다리지 않는다.
    /// </summary>
    static void EndWith(Stream gate)
    {
        try
        {
            while (gate.ReadByte() is (1 or 2) and var level) Gates[level - 1].Set();
        }
        catch (IOException)
        {
        }

        using var self = Process.GetCurrentProcess();
        self.Kill();
    }
}
