using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Proofmark.Cli;

/// <summary>
/// 새 프로세스 안에서 property 하나를 부르는 쪽(#246). 띄우고 읽는 쪽은 <see cref="FreshProcesses"/>다.
/// 이 CLI가 그 프로세스의 진입점이다. 앱의 Main은 부르지 않고(Q669), 앱이 진입점 없는 DLL이어도 된다. 앱의 어셈블리는 출력 폴더의 것을 그대로 읽고, 틀리게 한 제품만 다른 폴더에서 읽는다.
/// 그래서 출력 폴더를 복사하지 않고, 정적 초기화까지 처음부터 틀린 코드로 돈다.
/// property의 결과는 엔진이 결과 파일에 적는다. 여기서는 그 메서드가 어떻게 끝났는지만 기록 파일에 한 줄씩 적는다. 적은 뒤에는 앱이 남긴 스레드나 종료 처리를 기다리지 않고 바로 끝낸다.
/// </summary>
internal static partial class FreshHost
{
    /// <summary>진입점이 이 일을 알아보는 첫 인자. 사용자가 부르는 명령이 아니므로 사용법에 적지 않는다.</summary>
    public const string Command = "call-one-property";

    /// <summary>
    /// 기록의 줄. 앱을 읽고 메서드를 찾았으면 부르기 직전에 Called를 적는다. 그 앞에서 실패했으면 그 까닭이 첫 줄이다. 메서드가 끝나면 두 줄을 적는다: 그동안 제품에 대해 본 것(원래 코드면 <see cref="Answers.Told"/>이고 스택의 끝에 닿은 일이 있었으면 뒤에 Bottom이 붙는다, 틀린 코드면 NotRan이거나, Ran과 마지막 사례의 번호이거나, 답으로 만들지 못한 형식이 있으면 Unmade와 그 이름)과, 돌아왔는지 던졌는지다.
    /// 끝나기 전에 멈춘 것이면 까닭 한 줄만 적는다: 메모리의 한도에 닿음, 스택의 끝에 닿음, 돌지 못하는 틀린 코드가 낸 예외의 형식, 떨어진 Debug.Assert, 다른 스레드가 잡지 않은 예외의 형식.
    /// 그 줄이 없으면 이 프로세스가 볼 수 없는 방식으로 끝난 것이다.
    /// </summary>
    public const string Called = "called", Ran = "ran at ", NotRan = "not ran", Unmade = "unmade ", Returned = "returned", Threw = "threw ", Full = "full", Bottom = "bottom", Broken = "broken ", Asserted = "asserted", Crashed = "crashed ";

    /// <summary>답을 보기만 하고 감싸지 않게 하는 표시(<see cref="Answers"/>). 뒤에 먼저 펼쳐 볼 메서드의 번호를 쉼표로 잇는다.</summary>
    public const char AsGiven = '=';

    const string NotTrimmed = "The CLI is a dotnet tool: it is neither trimmed nor compiled ahead of time, and it loads the build output of the user.";

    /// <summary>사용자가 정한 한도에서는 살아 있는 것이 그 이만큼을 넘으면 닿은 것이다. 끝없이 받는 것 여섯 가지에서 받지 못한 때의 힙은 한도의 0.977~0.996이었다(Windows, Ubuntu, macOS, 한도 200~517MB).</summary>
    const double Fullness = 0.9;

    /// <summary>메모리가 가득 찬 때에 적을 줄. 그때는 글자를 바이트로 바꿀 자리도 없다.</summary>
    static readonly byte[] fullLine = Bytes(Full);

    static SafeFileHandle report = null!;

    /// <summary>고친 제품의 폴더.</summary>
    static string product = null!;
    static long written;
    static int isOver;
    static bool metBottom;

    /// <summary>마지막에 시작한 사례의 번호. 사례를 돌지 않았거나 번호를 알리지 않는 엔진이면 -1이다.</summary>
    static int lastCase = NoCase;

    /// <summary>띄운 쪽이 죽으면 운영체제가 이 프로세스도 끝내는가(<see cref="ProcessStartInfo.KillOnParentExit"/>). macOS에는 그런 것이 없어, 띄운 쪽이 쥔 표준 입력이 끊기는 것으로 안다.</summary>
    [SupportedOSPlatformGuard("windows")]
    [SupportedOSPlatformGuard("linux")]
    public static bool DiesWithParent => OperatingSystem.IsWindows() || OperatingSystem.IsLinux();

    /// <summary>인자: 기록 파일, 메모리의 한도(바이트), 앱의 출력 폴더, 고친 제품의 폴더, 답을 보는 메서드의 수(답을 감싸지 않을 것이면 뒤에 AsGiven과 먼저 펼쳐 볼 메서드의 번호들이 붙는다, 틀린 코드면 빈 글자이고, 스택의 끝에 닿아도 이어 갈 것이면 Bottom), property의 어셈블리 이름과 빌드, 메서드의 토큰, 첫 실행이 새로 고른 seed(없으면 빈 글자). 거듭 부를 것이면 뒤에 <see cref="Again"/>이 붙는다.</summary>
    public static int Run(string[] args)
    {
        if (args is not [Command, var file, var memory, var folder, var changed, var places, var assembly, var build, var token, var seed, .. var times]) return ExitCodes.Usage;
        product = changed;
        var isWrong = places is "" or Bottom;
        report = File.OpenHandle(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        LeaveNoTrace();
        EndWhenFull(LimitMemory(long.Parse(memory, CultureInfo.InvariantCulture)));
        if (places != Bottom) SeeBottom(isWrong);
        if (isWrong)
        {
            EndWhenUnanswered();
            AppContext.SetData(ResultFormat.CaseKey, (Action<int>)(static at => lastCase = at));
        }
        else
        {
            var parts = places.Split(AsGiven);
            Answers.Begin(int.Parse(parts[0], CultureInfo.InvariantCulture), product, parts is [_, var ahead] ? ahead.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(static at => int.Parse(at, CultureInfo.InvariantCulture)) : null);
        }

        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", folder + Path.DirectorySeparatorChar);
        AppContext.SetSwitch(ResultFormat.NoShrinkingKey, true);
        AppContext.SetSwitch(ResultFormat.PassOverKey, isWrong);
        if (seed.Length > 0) AppContext.SetData(ResultFormat.ExploredSeedKey, ulong.Parse(seed, CultureInfo.InvariantCulture));
        LoadFrom(product, folder);
        // 테스트 도구는 스레드 풀에서 부른다. 주 스레드는 스택의 크기가 달라, 깊은 재귀가 여기서만 넘칠 수 있다.
        var property = new Thread(() => Call(assembly, Guid.Parse(build), int.Parse(token, CultureInfo.InvariantCulture), isWrong, times is [Again]));
        property.Start();
        if (times is [Again] && !DiesWithParent) TakeTurns();
        if (DiesWithParent) property.Join();
        else
        {
            using var parent = Console.OpenStandardInput();
            // 띄운 쪽은 아무것도 쓰지 않는다. 읽기가 돌아오면 그쪽이 죽은 것이다.
            _ = parent.ReadByte();
            Exit(really: true);
        }

        return 0;
    }

    /// <summary>
    /// 틀린 코드가 이 프로세스를 죽여도 사용자의 컴퓨터에 기록을 남기지 않는다. 여기서 볼 수 있는 죽음(Debug.Assert, 다른 스레드의 예외)은 까닭을 적고 조용히 끝낸다. 볼 수 없는 것(끝없는 재귀, FailFast)은 운영체제가 적지 않게 한다: Windows의 오류 보고, Linux의 코어 덤프.
    /// .NET이 적는 것은 띄우는 쪽이 환경 변수로 끈다. 기본 청취자를 떼면 Debug.WriteLine이 Linux의 시스템 로그에 적는 것도 없어진다.
    /// </summary>
    static void LeaveNoTrace()
    {
        if (OperatingSystem.IsWindows()) _ = SetErrorMode(NoErrorReport);
        else if (OperatingSystem.IsLinux()) _ = ControlProcess(SetDumpable, 0, 0, 0, 0);
        Trace.Listeners.Clear();
        Trace.Listeners.Add(new Asserts());
        AppDomain.CurrentDomain.UnhandledException += static (_, e) => End(e.ExceptionObject is OutOfMemoryException ? fullLine : Bytes(Crashed + e.ExceptionObject.GetType().FullName));
    }

    /// <summary>
    /// 메모리의 한도를 두고, 살아 있는 것이 얼마를 넘으면 거기 닿은 것인지 돌려준다. 사용자가 정한 한도가 있으면 그것이 한도이고, 없을 때만 <paramref name="limit"/>을 둔다.
    /// .NET에는 그 두 배를 한도로 준다. .NET의 한도는 살아 있는 것이 아니라 잡아 둔 자리를 모두 세고, 거기 닿으면 비운 자리를 제때 돌려주지 않아 힙의 절반만 살아 있어도 받지 못하는 때가 있다. 두 배에서도 230MB 넘게 쥐고 큰 배열을 거듭 받는 맞는 property는 드물게 그렇다: 많이 쓰는 것을 네 OS에서 396번씩 돌려 macOS에서만 3번이었다. 힙이 덜 자라게 하면(GCConserveMemory) 없어지지만, Ubuntu에서 프로세스 하나가 약 2ms(1~2%) 느려져 두지 않는다.
    /// 환경 변수는 앱의 설정 파일을 이기므로, 띄우는 쪽이 환경 변수로 주지 않고 여기서 둘 다 보고 정한다.
    /// </summary>
    static long LimitMemory(long limit)
    {
        string[] kinds = ["", "Percent", "SOH", "SOHPercent", "LOH", "LOHPercent", "POH", "POHPercent"];
        if (kinds.Any(static kind => AppContext.GetData("System.GC.HeapHardLimit" + kind) is not null)
            || Environment.GetEnvironmentVariables().Keys.Cast<string>().Any(static name => name.Contains("GCHeapHardLimit", StringComparison.OrdinalIgnoreCase))) return (long)(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes * Fullness);
        AppContext.SetData("GCHeapHardLimit", (ulong)limit * 2);
        GC.RefreshMemoryLimit();
        return limit;
    }

    /// <summary>
    /// 살아 있는 것이 <paramref name="full"/>을 넘으면 까닭을 적고 끝낸다. 원래 코드에서는 이것만 본다: 너무 큰 것을 받지 못하기를 바라는 property는 그대로 통과한다.
    /// </summary>
    static void EndWhenFull(long full)
    {
        Exit(really: false);
        _ = new Watch(full);
    }

    /// <summary>
    /// 틀린 코드의 답이 아닌 예외가 나면 그 자리에서 까닭을 적고 끝낸다: 메모리가 모자람, 우리가 잘못 만들어 돌지 못하는 본문. 던지게 두면 본문이 그것을 단언으로 바꿀 수 있다: Assert.Throws는 모든 예외를 잡는다.
    /// </summary>
    static void EndWhenUnanswered() => AppDomain.CurrentDomain.FirstChanceException += static (_, e) =>
    {
        switch (e.Exception)
        {
            case OutOfMemoryException:
                End(fullLine);
                break;
            case InvalidProgramException or TypeLoadException or MemberAccessException or BadImageFormatException or FileNotFoundException or FileLoadException:
                if (IsThrownInProduct(e.Exception)) End(Bytes(Broken + e.Exception.GetType().FullName));
                break;
        }
    };

    /// <summary>
    /// 틀린 코드가 스택의 끝까지 내려가게 한 것도 답이 아니므로 거기서 끝낸다. 원래 코드에서는 닿았다는 것만 적어 둔다: 스스로 거기까지 가 보고 예외를 잡는 맞는 property가 있다. 그런 것은 틀린 코드로 다시 부르고, 그때는 이것을 부르지 않는다.
    /// </summary>
    static void SeeBottom(bool ends) => AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
    {
        if (e.Exception is not InsufficientExecutionStackException) return;
        metBottom = true;
        if (ends) End(Bytes(Bottom));
    };

    /// <summary>본문을 컴파일하지 못해 나는 예외의 맨 위 프레임은 그 메서드다. 테스트가 스스로 만난 같은 예외(없는 생성자를 찾는 것 등)는 다른 곳에서 난다.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = NotTrimmed)]
    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = NotTrimmed)]
    static bool IsThrownInProduct(Exception error) => new StackTrace(error, false).GetFrame(0)?.GetMethod()?.Module.Assembly is { IsDynamic: false } thrower && Path.GetDirectoryName(thrower.Location) == product;

    /// <summary>앱의 어셈블리를 찾는 곳. 프레임워크의 것은 런타임이 먼저 찾는다. 문화권마다의 리소스 어셈블리는 그 이름의 폴더에 있다.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = NotTrimmed)]
    static void LoadFrom(params string[] folders) => AssemblyLoadContext.Default.Resolving += (context, name) =>
    {
        foreach (var folder in folders)
        {
            if (folder.Length > 0 && Path.Combine(folder, name.CultureName ?? "", name.Name + ".dll") is var path && File.Exists(path)) return context.LoadFromAssemblyPath(path);
        }

        return null;
    };

    static void Call(string assembly, Guid build, int token, bool isWrong, bool isAgain)
    {
        MethodBase method;
        try
        {
            method = Find(assembly, build, token);
        }
        catch (Exception error)
        {
            End(Bytes(error.Message));
            return;
        }

        Write(Bytes(Called));
        if (isAgain) CallAgain(method, isWrong);
        End([.. Result(method, isWrong)]);
    }

    /// <summary>메서드를 부르고, 적을 두 줄을 돌려준다.</summary>
    static byte[] Result(MethodBase method, bool isWrong)
    {
        var last = Returned;
        try
        {
            Invoke(method);
        }
        catch (Exception error)
        {
            last = Threw + error.GetType().FullName;
        }

        return [.. Bytes(isWrong ? WrongCode.Unmade is { } type ? Unmade + type : WrongCode.HasRun ? Ran + lastCase.ToString(CultureInfo.InvariantCulture) : NotRan : Answers.Told() + (metBottom ? Bottom : "")), .. Bytes(last)];
    }

    /// <summary>엔진을 먼저 읽는다. 읽지 못하는 엔진을 메서드가 부를 때 알면, property가 던진 것과 가릴 수 없다.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = NotTrimmed)]
    static MethodBase Find(string assembly, Guid build, int token)
    {
        AssemblyLoadContext.Default.LoadFromAssemblyName(new() { Name = "Proofmark" });
        var module = AssemblyLoadContext.Default.LoadFromAssemblyName(new() { Name = assembly }).ManifestModule;
        // 계획을 세운 뒤에 다시 빌드했으면 같은 토큰이 다른 메서드일 수 있다.
        return module.ModuleVersionId == build ? module.ResolveMethod(token)! : throw new InvalidOperationException($"{assembly} was built again while it was being judged");
    }

    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = NotTrimmed)]
    static void Invoke(MethodBase method)
    {
        var instance = method.IsStatic ? null : Activator.CreateInstance(method.DeclaringType!, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DoNotWrapExceptions, null, null, null);
        switch (method.Invoke(instance, BindingFlags.DoNotWrapExceptions, null, null, null))
        {
            case Task task:
                task.GetAwaiter().GetResult();
                break;
            case ValueTask task:
                task.AsTask().GetAwaiter().GetResult();
                break;
        }
    }

    static byte[] Bytes(string line) => Encoding.UTF8.GetBytes(OneLine(line) + "\n");

    /// <summary>앱과 .NET이 준 글을 한 줄로 만든다. 터미널을 바꿀 수 있는 제어 문자는 빈칸이 된다.</summary>
    public static string OneLine(string text) => string.Join(' ', string.Concat(text.Select(static c => char.IsControl(c) ? ' ' : c)).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    static void Write(byte[] line)
    {
        RandomAccess.Write(report, line, written);
        written += line.Length;
    }

    /// <summary>마지막 줄을 적고 프로세스를 바로 끝낸다. 먼저 온 하나만 적는다. 힙이 가득 찬 때에도 부르므로 여기서부터는 관리 메모리를 새로 받지 않는다.</summary>
    static void End(byte[] line)
    {
        if (Interlocked.Exchange(ref isOver, 1) == 0)
        {
            try
            {
                Write(line);
            }
            finally
            {
                Exit(really: true);
            }
        }

        Thread.Sleep(Timeout.Infinite);
    }

    /// <summary>
    /// 종료 처리(ProcessExit, 남은 스레드) 없이 끝낸다. <paramref name="really"/>가 아니면 같은 함수를 아무 일도 하지 않는 값으로 부른다: 없는 프로세스, 신호 0.
    /// 힙이 비어 있을 때 그렇게 한 번 불러 둔다. .NET은 운영체제의 함수를 처음 부를 때 그 주소를 찾으며 관리 메모리를 받고, Marshal.Prelink는 그것까지 하지 않는다. 가득 찬 힙에서 처음 부르면 다섯에 하나는 까닭을 적고도 끝나지 않았다.
    /// </summary>
    static void Exit(bool really)
    {
        if (OperatingSystem.IsWindows())
        {
            var self = GetCurrentProcess();
            _ = TerminateProcess(really ? self : 0, 0);
        }
        else _ = SendSignal(Environment.ProcessId, really ? KillSignal : 0);
    }

    /// <summary>떨어진 Debug.Assert는 프로세스를 끝낸다. 예외를 던지는 것으로 바꾸지 않는다: 본문이 잡으면 .NET에서와 다르게 이어진다.</summary>
    sealed class Asserts : TraceListener
    {
        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
        }

        public override void Fail(string? message, string? detailMessage) => End(Bytes(Asserted));
    }

    /// <summary>
    /// GC가 끝날 때마다 종료자 스레드에서 살아 있는 것이 한도를 넘었는지 본다. 예외만 기다릴 수는 없다: 힙이 가득 차면 예외를 알리는 일조차 메모리가 모자라 건너뛸 수 있다(.NET 11의 AppContext.OnFirstChanceException).
    /// 가득 차기 전에 알아야 한다. 그 뒤에는 받지 못할 때마다 전체 GC가 돌고 예외 하나를 던지는 데도 여러 번 받으려 해서, 까닭을 적기까지 13초가 걸리는 때가 있었다.
    /// 그래서 볼 때마다 새로 만든다. 새것은 0세대에 있어 어느 GC나 찾고, 살아남아 오래된 것은 전체 GC만 찾는다.
    /// </summary>
    sealed class Watch(long full)
    {
        ~Watch()
        {
            if (GC.GetTotalMemory(forceFullCollection: false) >= full && IsFull()) End(fullLine);
            _ = new Watch(full);
        }

        /// <summary>
        /// 한도를 넘어 보이는 힙에는 아직 치우지 않은 것이 섞여 있다. 모두 치우고 그 사이에 받은 것을 뺀다. 그러지 않으면 많이 받고 버리는 맞는 property가 한도를 넘은 것으로 보인다.
        /// </summary>
        bool IsFull()
        {
            var before = GC.GetTotalAllocatedBytes();
            GC.Collect();
            var heap = GC.GetTotalMemory(forceFullCollection: false);
            return heap - (GC.GetTotalAllocatedBytes() - before) >= full;
        }
    }

    /// <summary>SEM_FAILCRITICALERRORS, SEM_NOGPFAULTERRORBOX, SEM_NOOPENFILEERRORBOX</summary>
    const uint NoErrorReport = 0x8003;

    [DllImport("kernel32", ExactSpelling = true)]
    static extern uint SetErrorMode(uint mode);

    [DllImport("kernel32", ExactSpelling = true)]
    static extern nint GetCurrentProcess();

    [DllImport("kernel32", ExactSpelling = true)]
    static extern int TerminateProcess(nint process, uint exitCode);

    /// <summary>PR_SET_DUMPABLE</summary>
    const int SetDumpable = 4;

    [DllImport("libc", EntryPoint = "prctl", ExactSpelling = true)]
    static extern int ControlProcess(int option, nuint first, nuint second, nuint third, nuint fourth);

    /// <summary>SIGKILL</summary>
    const int KillSignal = 9;

    [DllImport("libc", EntryPoint = "kill", ExactSpelling = true)]
    static extern int SendSignal(int process, int signal);
}
