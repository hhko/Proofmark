using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Proofmark.Cli;

/// <summary>
/// 테스트 호스트 하나에서 stub 여럿을 차례로 돌린다(#226의 비용). CLI가 테스트 앱을 띄울 때 이 어셈블리를 DOTNET_STARTUP_HOOKS로 걸면, .NET이 앱의 Main보다 먼저
/// <see cref="Initialize"/>를 부른다(이름과 자리는 .NET이 정한 것이다). 여기서 stub마다 앱의 어셈블리 전부를 새 문맥에 올려 앱의 Main을 부르고, 다 돌면 프로세스를 끝낸다.
/// <list type="bullet">
/// <item>앱의 정적 상태는 문맥마다 새것이다. 함께 쓰는 것은 프레임워크뿐이고, 그 상태에 닿는 앱은 <see cref="SharedHost"/>가 여기로 보내지 않는다.</item>
/// <item>엔진은 stub의 이름을 문맥의 이름에서 읽는다. 앞 stub의 실행이 남긴 스레드가 늦게 결과를 적어도 뒤 stub의 이름으로 적지 않는다.</item>
/// <item>기본 문맥에는 앱의 어셈블리를 올리지 않는다. 그래도 올라갔으면 그 정적 상태는 stub끼리 함께 쓰므로 거기서 멈춘다. 남은 stub은 CLI가 새 프로세스에서 돌린다.
/// 앱 폴더의 제품은 구현 그대로이고, 문맥 밖에서 돈 결과는 어느 stub의 것도 아니다.</item>
/// <item>앞 stub에서 끝나지 않은 property가 있어도 멈춘다(<see cref="StillRunning"/>).</item>
/// <item>세션과 결과 폴더는 여기서 정한다. 훅이 돌지 않은 호스트는 아무 결과도 남기지 않는다.</item>
/// </list>
/// </summary>
[SuppressMessage("Design", "CA1050:Declare types in namespaces", Justification = ".NET looks for a type named StartupHook without a namespace.")]
internal static class StartupHook
{
    const string HooksVariable = "DOTNET_STARTUP_HOOKS";

    /// <summary>훅에 넘길 것의 파일. 한 줄에 하나: 진입 어셈블리의 이름, stub 어셈블리의 폴더(stub마다 하위 폴더), 세션, 결과 폴더, 파이프,
    /// property가 있는 어셈블리의 빌드들, 그 뒤로 stub의 이름들.</summary>
    const string PlanVariable = "PROOFMARK_STUB_PLAN";

    /// <summary>CLI가 부른다. 호스트의 환경 변수를 정하고 계획을 적는다.</summary>
    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "The tool is deployed as files.")]
    internal static void Prepare(IDictionary<string, string?> environment, string plan, string entry, string images, string session, string results, string pipe, IEnumerable<Guid> builds, IEnumerable<string> stubs)
    {
        File.WriteAllLines(plan, [entry, images, session, results, pipe, string.Join(',', builds.Select(b => b.ToString("D"))), .. stubs]);
        environment[PlanVariable] = plan;
        environment[HooksVariable] = typeof(StartupHook).Assembly.Location;
    }

    public static void Initialize()
    {
        // 테스트가 띄우는 프로세스에는 걸리지 않게 한다.
        Environment.SetEnvironmentVariable(HooksVariable, null);
        if (Environment.GetEnvironmentVariable(PlanVariable) is not { Length: > 0 } plan) return;
        Environment.SetEnvironmentVariable(PlanVariable, null);
        if (File.ReadAllLines(plan) is not [var entry, var images, var session, var results, var pipe, var builds, .. var stubs]) return;

        // 호스트가 정한 그대로의 경로를 쓴다. 앱의 것인지는 이 경로로 가르므로, 줄여 쓴 이름이나 링크로 달리 보이면 안 된다.
        var folder = AppContext.BaseDirectory;
        Dictionary<string, string> own = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (var file in (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            if (file.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) own[Path.GetFileNameWithoutExtension(file)] = file;
        if (!own.ContainsKey(entry)) Environment.Exit(1);

        Environment.SetEnvironmentVariable(ResultFormat.SessionVariable, session);
        Environment.SetEnvironmentVariable(ResultFormat.Variable, results);
        Environment.SetEnvironmentVariable(ResultFormat.HostVariable, pipe);
        // 이름 없는 stub. 문맥 밖에 올라간 엔진은 구현이나 다른 stub의 제품을 부르므로, 그 결과가 어느 stub의 것으로도 세어지지 않게 한다.
        Environment.SetEnvironmentVariable(ResultFormat.StubVariable, ResultFormat.StubContext);
        var (directory, output, error, input) = (Environment.CurrentDirectory, Console.Out, Console.Error, Console.In);
        var last = 0;
        for (var i = 0; i < stubs.Length; i++)
        {
            if (AssemblyLoadContext.Default.Assemblies.Any(a => own.ContainsKey(a.GetName().Name!) && !string.Equals(a.GetName().Name, entry, StringComparison.OrdinalIgnoreCase))) break;
            if (i > 0 && StillRunning(results, session, builds)) break;
            if (i > 0) Tell(pipe);
            AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", folder);
            Environment.CurrentDirectory = directory;
            last = Run(new Copy(stubs[i], own, Path.Combine(images, stubs[i])), entry);
            Console.SetOut(output);
            Console.SetError(error);
            Console.SetIn(input);
        }

        Environment.Exit(last);
    }

    /// <summary>앱의 Main을 새 스레드에서 끝까지 돌린다. 스레드에 딸린 상태(문화권, AsyncLocal)도 stub마다 새것이다.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Runs only in a test host that is not trimmed.")]
    static int Run(Copy copy, string entry)
    {
        var code = 1;
        var thread = new Thread(() =>
        {
            try
            {
                using var _ = copy.EnterContextualReflection();
                var app = copy.LoadFromAssemblyName(new AssemblyName(entry));
                Assembly.SetEntryAssembly(app);
                var main = app.EntryPoint!;
                object[] arguments = main.GetParameters().Length == 0 ? [] : [Environment.GetCommandLineArgs().Skip(1).ToArray()];
                code = main.Invoke(null, BindingFlags.DoNotWrapExceptions, null, arguments, null) as int? ?? 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
            }
        });
        thread.UnsafeStart();
        thread.Join();
        return code;
    }

    /// <summary>
    /// 이 앱의 빌드에서 시작하고 끝내지 않은 property가 있는가. 시간을 넘겨 테스트 프레임워크가 버린 property는 앞 stub 위에서 계속 돌며 같은 파일을 고칠 수 있다. 프로세스를
    /// 끝내야 멈춘다.
    /// </summary>
    static bool StillRunning(string results, string session, string builds)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(results, "*" + ResultFormat.ResultSuffix))
            {
                if (ResultFormat.PartsOf(Path.GetFileName(file), ResultFormat.ResultSuffix).Session != ResultFormat.SessionTag(session)) continue;
                using var result = JsonDocument.Parse(File.ReadAllBytes(file));
                if (result.RootElement.TryGetProperty("stub", out _) && builds.Contains(result.RootElement.GetProperty("build").GetString()!, StringComparison.Ordinal) && result.RootElement.GetProperty("outcome").GetString() == "started") return true;
            }

            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return true;
        }
    }

    /// <summary>다음 stub의 앱을 올리기 시작한다고 알린다. CLI는 준비한 시간과 property를 돌린 시간을 가른다. 알리지 못해도 된다.</summary>
    static void Tell(string pipe)
    {
        try
        {
            using var stream = new NamedPipeClientStream(".", pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            stream.Connect(1_000);
            stream.WriteByte(1);
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>stub 하나를 위한 앱의 새 사본. 제품은 stub의 폴더에서, 나머지는 앱의 폴더에서 올리고, 프레임워크는 기본 문맥의 것을 쓴다.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Runs only in a test host that is not trimmed.")]
    sealed class Copy(string stub, Dictionary<string, string> own, string images) : AssemblyLoadContext(ResultFormat.StubContext + stub)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            if (!own.TryGetValue(name.Name!, out var file)) return null;
            var stubbed = Path.Combine(images, Path.GetFileName(file));
            return LoadFromAssemblyPath(File.Exists(stubbed) ? stubbed : file);
        }
    }
}
