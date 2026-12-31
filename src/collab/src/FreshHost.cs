using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Proofmark.Cli;

/// <summary>
/// 새 프로세스 안에서 property 하나를 부르는 쪽(#246). 띄우고 결과를 읽는 쪽은 <see cref="FreshRuns"/>다.
/// 이 CLI가 그 프로세스의 진입점이다. 앱의 Main은 부르지 않고(Q669), 앱이 진입점 없는 DLL이어도 된다. 앱의 어셈블리는 출력 폴더의 것을 그대로 읽고, 틀리게 한 제품만 다른 폴더에서 읽는다.
/// 그래서 출력 폴더를 복사하지 않고, 정적 초기화까지 처음부터 틀린 코드로 돈다.
/// property의 결과는 엔진이 결과 파일에 적는다. 여기서는 그 메서드가 어떻게 끝났는지만 기록 파일에 한 줄씩 적는다. 적은 뒤에는 앱이 남긴 스레드나 종료 처리를 기다리지 않고 바로 끝낸다.
/// </summary>
internal static class FreshHost
{
    /// <summary>진입점이 이 일을 알아보는 첫 인자. 사용자가 부르는 명령이 아니므로 사용법에 적지 않는다.</summary>
    public const string Command = "call-one-property";

    /// <summary>기록의 줄. 앱을 읽고 메서드를 찾았으면 부르기 직전에 Called를 적는다. 그 앞에서 실패했으면 Broken과 까닭이다. 부른 뒤에는 나머지 가운데 하나만 적는다.</summary>
    public const string Called = "called", Broken = "broken ", Returned = "returned", Threw = "threw ";

    const string NotTrimmed = "The CLI is a dotnet tool: it is neither trimmed nor compiled ahead of time, and it loads the build output of the user.";

    static SafeFileHandle report = null!;
    static long written;
    static int isOver;

    /// <summary>인자: 기록 파일, 앱의 출력 폴더, 틀리게 한 제품의 폴더(원래 코드면 빈 글자), property의 어셈블리 이름, 메서드의 토큰.</summary>
    public static int Run(string[] args)
    {
        if (args is not [Command, var file, var folder, var wrong, var assembly, var token]) return ExitCodes.Usage;
        report = File.OpenHandle(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", folder + Path.DirectorySeparatorChar);
        AppContext.SetSwitch(ResultFormat.NoShrinkingKey, true);
        LoadFrom(wrong, folder);
        // 테스트 도구는 스레드 풀에서 부른다. 주 스레드는 스택의 크기가 달라, 깊은 재귀가 여기서만 넘칠 수 있다.
        var property = new Thread(() => Call(assembly, int.Parse(token, CultureInfo.InvariantCulture)));
        property.Start();
        property.Join();
        return 0;
    }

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

    static void Call(string assembly, int token)
    {
        MethodBase method;
        try
        {
            method = Find(assembly, token);
        }
        catch (Exception error)
        {
            End(Broken + error.Message.ReplaceLineEndings(" "));
            return;
        }

        Write(Called);
        try
        {
            Invoke(method);
        }
        catch (Exception error)
        {
            End(Threw + error.GetType().FullName);
        }

        End(Returned);
    }

    /// <summary>엔진을 먼저 읽는다. 읽지 못하는 엔진을 메서드가 부를 때 알면, property가 던진 것과 가릴 수 없다.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = NotTrimmed)]
    static MethodBase Find(string assembly, int token)
    {
        AssemblyLoadContext.Default.LoadFromAssemblyName(new() { Name = "Proofmark" });
        return AssemblyLoadContext.Default.LoadFromAssemblyName(new() { Name = assembly }).ManifestModule.ResolveMethod(token)!;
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

    static void Write(string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        RandomAccess.Write(report, bytes, written);
        written += bytes.Length;
    }

    /// <summary>마지막 줄을 적고 프로세스를 바로 끝낸다. 먼저 온 하나만 적는다.</summary>
    static void End(string line)
    {
        if (Interlocked.Exchange(ref isOver, 1) == 0)
        {
            Write(line);
            if (OperatingSystem.IsWindows()) TerminateProcess(GetCurrentProcess(), 0);
            else ExitNow(0);
        }

        Thread.Sleep(Timeout.Infinite);
    }

    [DllImport("kernel32", ExactSpelling = true)]
    static extern nint GetCurrentProcess();

    [DllImport("kernel32", ExactSpelling = true)]
    static extern int TerminateProcess(nint process, uint exitCode);

    [DllImport("libc", EntryPoint = "_exit", ExactSpelling = true)]
    static extern void ExitNow(int exitCode);
}
