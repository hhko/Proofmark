using System.Diagnostics;
using System.Text;

namespace Proofmark.Cli;

/// <summary>
/// stub 호스트를 띄우는 방법(#226): 구현을 돌린 호스트(<see cref="TestHost"/>)와 같은 실행 파일, 인자, 환경 변수로, 사본에서 띄운다. dotnet test를 다시 부르지 않으므로 MSBuild의 평가와 빌드
/// 확인이 되풀이되지 않는다. 그래서 Microsoft.Testing.Platform만 지원한다(<see cref="TestRunner"/>).
/// </summary>
/// <param name="Info">띄울 것.</param>
/// <param name="Filter">엔진이 이 앱을 다시 돌 때 필요한 테스트만 부르는 방법(<see cref="StubPlan.Filter"/>). 이름으로 고르지 않으면 null이다.</param>
/// <param name="IsNarrow">property의 테스트만 부르는가.</param>
internal sealed record HostStart(ProcessStartInfo Info, TestFilter? Filter, bool IsNarrow)
{
    /// <summary>테스트를 고르는 인자를 더한 명령줄의 최대 길이. Windows의 한도(32767자)에 실행 파일과 따옴표의 자리를 남긴다. 넘으면 처음 한 번은 모두 부른다.</summary>
    const int Longest = 24_000;

    /// <summary>엔진이 읽을 변수는 비워 둔다. 풀어 줄 때 준다(<see cref="StubHost.Release"/>).</summary>
    /// <param name="folder">출력 폴더의 사본.</param>
    /// <param name="temporary">이 호스트만의 임시 폴더.</param>
    /// <param name="tests">부를 테스트. null이면 구현 실행이 부른 것을 모두 부른다. 어느 쪽이든 돌릴 property는 엔진이 계획(<see cref="StubPlan"/>)으로 가린다.</param>
    public static HostStart Of(TestHost host, AppHooks hooks, string folder, string temporary, IReadOnlyCollection<TestName>? tests)
    {
        ProcessStartInfo info = new()
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // 엔진은 멈춘 까닭을 UTF-8로 적는다. 정하지 않으면 콘솔의 코드 페이지로 읽는다.
            StandardErrorEncoding = Encoding.UTF8,
            RedirectStandardInput = true,
            WorkingDirectory = InCopy(host.Directory, host.Folder, folder),
        };
        SetEnvironment(info.Environment, host, hooks, folder, temporary);
        SetProgram(info, host, folder);
        var known = FilterOf(host, folder, out var isKnown);
        var filter = isKnown && tests is not null ? known : null;
        // 식은 사용자의 것과 함께 걸 수 있다. 다른 방법은 하나만 받으므로 사용자가 고른 것을 처음 한 번 그대로 부른다. 거기서 돈 property만 되풀이한다.
        var chosen = filter is null || (filter.Style != FilterStyle.Expression && filter.Given.Count > 0) ? null : filter.Of(tests!);
        if (chosen?.Sum(static one => one.Length + 3) > Longest) chosen = null;
        foreach (var argument in chosen ?? known.Whole) info.ArgumentList.Add(argument);
        return new(info, filter, chosen is not null);
    }

    /// <summary>출력 폴더 안의 폴더면 사본의 같은 자리, 아니면 그대로.</summary>
    public static string InCopy(string path, string folder, string copy)
    {
        var relative = Path.GetRelativePath(folder, path);
        if (Path.IsPathRooted(relative) || relative.Split(Path.DirectorySeparatorChar)[0] == "..") return path;
        // AppContext.BaseDirectory는 구분자로 끝난다. 그것까지 같아야 한다.
        var target = relative == "." ? copy : Path.Combine(copy, relative);
        return Path.EndsInDirectorySeparator(path) && !Path.EndsInDirectorySeparator(target) ? target + Path.DirectorySeparatorChar : target;
    }

    static void SetEnvironment(IDictionary<string, string?> environment, TestHost host, AppHooks hooks, string folder, string temporary)
    {
        environment.Clear();
        foreach (var (name, value) in host.Environment)
            if (!IsTool(name) && !IsOurs(name)) environment[name] = value;
        // 이름이 무엇이든(.NET 11은 DOTNET_ENABLE_PROFILING도 읽는다) 프로파일러와 진단 도구가 앱의 코드보다 먼저 들어오지 못한다.
        environment["DOTNET_EnableDiagnostics_Profiler"] = environment["DOTNET_EnableDiagnostics_IPC"] = "0";
        if (hooks.Off && environment.Remove(StartupHook.HooksVariable, out var unused)) environment[StartupHook.TheirsVariable] = unused;
        if (hooks.In(folder) is { } inside)
        {
            if (environment.TryGetValue(StartupHook.HooksVariable, out var theirs)) environment[StartupHook.TheirsVariable] = theirs;
            environment[StartupHook.HooksVariable] = inside;
        }

        // 사례를 돌리는 것과 상관없는 일을 줄인다: 오래 도는 프로세스를 위한 계측. 사용자가 정한 값은 그대로 둔다.
        environment.TryAdd("DOTNET_TieredPGO", "0");
        // 엔진이 바깥으로 잇는 것을 모두 막으므로, 플랫폼이 사용 통계를 보내려 하면 호스트가 끝난다.
        environment["TESTINGPLATFORM_TELEMETRY_OPTOUT"] = "1";
        // stub에서 실패한 스냅숏 도구(Verify, ApprovalTests)가 비교 창을 띄우거나 클립보드를 바꾸지 않게 한다.
        environment["DiffEngine_Disabled"] = "true";
        environment["Verify_DisableClipboard"] = "true";
        // Host.CreateApplicationBuilder와 WebApplication.CreateBuilder는 Windows에서 이벤트 로그의 로거를 스스로 넣는다. 그 로거는 감싸지 않은 프레임워크가 쓴다.
        environment["Logging__EventLog__LogLevel__Default"] = "None";
        // .NET은 Windows에서 TMP와 TEMP를, 다른 운영체제에서 TMPDIR을 읽는다. 다른 이름은 사용자가 정해 두었을 때만 바꾼다.
        foreach (var name in (string[])["TEMP", "TMP", "TMPDIR", "ASPNETCORE_TEMP"])
        {
            var isRead = OperatingSystem.IsWindows() ? name is "TEMP" or "TMP" : name is "TMPDIR";
            if (isRead || environment.ContainsKey(name)) environment[name] = name == "TMPDIR" ? temporary + "/" : temporary;
        }
    }

    /// <summary>이 도구가 구현 실행에 정한 것과, 이 도구가 다른 stub 호스트 안에서 불렸을 때 거기 있던 것.</summary>
    static bool IsOurs(string name) => name is ResultFormat.SessionVariable or ResultFormat.Variable or ResultFormat.HostVariable || name.StartsWith(ResultFormat.StubVariable, StringComparison.Ordinal);

    /// <summary>
    /// 런타임에 붙는 도구의 변수인가: 커버리지 같은 프로파일러(stub 실행의 것을 구현의 것에 섞는다), 진단 도구의 포트, 정해진 이름의 파일에 쓰는 것(구현 실행의 기록을 덮는다). 이것이 없으면
    /// 통과하지 못하는 property는 원래 코드로 돌아온 자리에서 걸린다(엔진의 Judgement).
    /// </summary>
    static bool IsTool(string name)
    {
        if (name.StartsWith("CORECLR_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("COR_", StringComparison.OrdinalIgnoreCase)) return true;
        var bare = name.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase) ? name[7..] : name.StartsWith("COMPlus_", StringComparison.OrdinalIgnoreCase) ? name[8..] : null;
        return bare is not null && Tools.Contains(bare);
    }

    static readonly HashSet<string> Tools =
        [with(StringComparer.OrdinalIgnoreCase), "ENABLE_PROFILING", "ENABLE_NOTIFICATION_PROFILERS", "DiagnosticPorts", "EnableEventPipe", "DbgEnableMiniDump", "PerfMapEnabled", "StressLog", "MultiCoreJitProfile"];

    /// <summary>테스트 앱이 곧 실행 파일이다.</summary>
    static void SetProgram(ProcessStartInfo info, TestHost host, string folder)
    {
        if (string.Equals(Path.GetFileNameWithoutExtension(host.Process), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            info.FileName = host.Process;
            info.ArgumentList.Add("exec");
            info.ArgumentList.Add(Path.Combine(folder, host.Entry + ".dll"));
        }
        else
        {
            info.FileName = Path.Combine(folder, Path.GetFileName(host.Process));
        }
    }

    /// <summary>앱에 줄 인자: 구현 실행의 것에서 dotnet test와의 연결, 리포트, 커버리지처럼 stub에 뜻이 없는 것을 뺀다. <paramref name="isKnown"/>은 이 앱에서 테스트를 이름으로 고를 줄 아는가다.</summary>
    static TestFilter FilterOf(TestHost host, string folder, out bool isKnown)
    {
        var style = ProductAssemblies.FilterOf(Path.Combine(host.Folder, host.App + ".dll"));
        isKnown = style is not null;
        var (rest, given) = style == FilterStyle.Method ? ForXunit(host.Arguments) : Split(host.Arguments);
        // 스스로 켜지는 리포터는 CI의 서버에 결과를 보낸다.
        if (style == FilterStyle.Method) rest.Add("-noAutoReporters");
        else rest.AddRange(["--results-directory", Path.Combine(folder, AppImage.Results)]);
        return new(style ?? default, rest, given);
    }

    /// <summary>Microsoft.Testing.Platform의 인자를, 테스트를 고르는 것과 나머지로 가른다.</summary>
    static (List<string> Others, List<string> Given) Split(IReadOnlyList<string> arguments)
    {
        List<string> rest = [], given = [];
        List<string>? into = rest;
        foreach (var argument in arguments)
        {
            if (argument.StartsWith('-')) into = Dropped.Any(d => argument.StartsWith(d, StringComparison.OrdinalIgnoreCase)) ? null : Selects(argument) ? given : rest;
            into?.AddRange(into == given ? Parts(argument) : [argument]);
        }

        return (rest, given);

        static bool Selects(string argument) => argument.StartsWith(TestFilter.Expression, StringComparison.OrdinalIgnoreCase) || argument.StartsWith(TestFilter.Path, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary><c>--이름=값</c>과 <c>--이름:값</c>은 이름과 값으로 가른다.</summary>
    static string[] Parts(string argument) => argument.StartsWith('-') && argument.IndexOfAny(['=', ':']) is > 0 and var at ? [argument[..at], argument[(at + 1)..]] : [argument];

    /// <summary>
    /// dotnet test가 붙이는 --server가 없으면 xUnit의 Main은 인자를 제 명령줄로 읽고, 모르는 인자가 있으면 끝난다. 그래서 무엇을 어떻게 돌릴지 정하는 것만 그 이름으로 바꾸고 나머지는 뺀다.
    /// </summary>
    static (List<string> Others, List<string> Given) ForXunit(IReadOnlyList<string> arguments)
    {
        List<string> rest = [], given = [];
        string? name = null;
        foreach (var part in arguments.SelectMany(Parts))
        {
            if (part.StartsWith("--", StringComparison.Ordinal)) name = Xunit.GetValueOrDefault(part);
            else if (name is not null) (name is "-explicit" or "-culture" ? rest : given).AddRange([name, part]);
        }

        return (rest, given);
    }

    /// <summary>xUnit v3를 Microsoft.Testing.Platform으로 돌릴 때의 인자 가운데 stub에서도 뜻이 있는 것과, xUnit이 스스로 읽는 명령줄의 이름.</summary>
    static readonly Dictionary<string, string> Xunit = new(StringComparer.OrdinalIgnoreCase)
    {
        ["--filter-class"] = "-class", ["--filter-not-class"] = "-class-", ["--filter-method"] = "-method", ["--filter-not-method"] = "-method-",
        ["--filter-namespace"] = "-namespace", ["--filter-not-namespace"] = "-namespace-", ["--filter-trait"] = "-trait", ["--filter-not-trait"] = "-trait-",
        ["--filter-display-name"] = "-displayName", ["--filter-not-display-name"] = "-displayName-", ["--filter-query"] = "-filter", ["--filter"] = "-filterVSTest",
        ["--explicit"] = "-explicit", ["--culture"] = "-culture",
    };

    /// <summary>
    /// stub 실행에 넘기지 않는 Microsoft.Testing.Platform 인자의 앞부분. 값도 함께 뺀다. 재시도는 stub에서 난 실패를 다시 돌리느라 시간만 쓰고, 최대 실패 수는
    /// 거부 몇 개 만에 실행을 멈춘다.
    /// </summary>
    static readonly string[] Dropped =
    [
        "--server", "--dotnet-test-pipe", "--client-", "--internal-", "--report-", "--coverage", "--crashdump", "--hangdump", "--retry-", "--results-directory", "--minimum-expected-tests",
        "--maximum-failed-tests", "--diagnostic", "--exit-on-process-exit", "--timeout",
    ];
}
