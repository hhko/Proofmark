using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Proofmark.Benchmarks.Speed;

/// <summary>
/// 한 번 부른 것: 벽시계 시간(ms), 종료 코드, 끝난 그때까지 나온 표준 출력과 오류. 명령이 끝난 뒤에 켜 둔 프로그램이 이어서 쓴 답은 그 시간 안에 낸 답이 아니므로 들지 않는다.
/// After는 끝난 뒤에 켜 둔 프로그램이 쓴 CPU 시간(ms), Peak는 부름이 도는 동안 쓴 메모리(바이트)의 최댓값이고 보지 않았으면 0이다.
/// </summary>
internal sealed record Ran(double Time, int ExitCode, string Output, string Error, double After = 0, long Peak = 0)
{
    /// <summary>준비에 쓰는 명령(패키지 만들기, 설치)은 성공해야 한다. 아니면 출력의 끝을 보이고 멈춘다. 떨어지는 테스트가 든 앱의 dotnet test에서는 0이 아닌 <paramref name="expected"/>가 맞는 답이다.</summary>
    public void Succeeded(string what, int expected = 0)
    {
        if (ExitCode != expected) throw new NotMeasuredException($"{what} exited with {ExitCode}, not {expected}.\n{Tail()}");
    }

    /// <summary>출력의 마지막 스무 줄. 표준 오류가 뒤에 온다.</summary>
    public string Tail() => string.Join('\n', $"{Output}\n{Error}".Split('\n').Select(line => line.TrimEnd()).Where(line => line.Length > 0).TakeLast(20));
}

/// <summary>
/// 프로세스 하나를 띄우고 끝날 때까지의 시간. 출력은 파이프가 아니라 파일로 받는다. 파이프로 받으면 명령이 켜 둔 프로그램이 파이프를 쥐고 있는 동안 끝을 알 수 없다.
/// </summary>
internal static class Clock
{
    /// <summary>한 번 부르는 데 이보다 오래 걸리면 멈춘 것으로 보고 재기를 그만둔다. 이 값으로 판정하지 않는다.</summary>
    static readonly TimeSpan Limit = TimeSpan.FromMinutes(20);

    public static Ran Run(Call call, IReadOnlyList<string> arguments, string folder, IReadOnlyDictionary<string, string?> environment, string log)
    {
        ProcessStartInfo start = new(call.Program, [.. call.First, .. arguments]) { WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = !HasConsole };
        Surroundings.Apply(start.Environment, environment);
        using var input = File.OpenNullHandle();
        using var output = File.OpenHandle(log + ".out", FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        using var error = File.OpenHandle(log + ".err", FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        start.StandardInputHandle = input;
        start.StandardOutputHandle = output;
        start.StandardErrorHandle = error;

        var before = Stopwatch.GetTimestamp();
        using var process = Process.Start(start)!;
        if (!process.WaitForExit(Limit)) throw new NotMeasuredException($"{call.Name} {string.Join(' ', arguments)} did not end in {Limit.TotalMinutes} minutes.");
        var time = Stopwatch.GetElapsedTime(before).TotalMilliseconds;
        return new(time, process.ExitCode, Read(log + ".out"), Read(log + ".err"));
    }

    /// <summary>켜 둔 프로그램이 파일을 물려받아 쥐고 있어도 읽는다.</summary>
    static string Read(string file)
    {
        using StreamReader reader = new(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    /// <summary>
    /// 장비에 콘솔이 있으면 터미널에서 부를 때처럼 자식에게 물려준다. 없으면 자식마다 콘솔이 새로 생기므로 창이 뜨지 않게 한다. 콘솔의 코드 페이지를 물어서 안다. 창으로는 알 수 없다: CI의 콘솔에는
    /// 창이 없다.
    /// </summary>
    static bool HasConsole { get; } = !OperatingSystem.IsWindows() || GetConsoleCP() != 0;

    /// <summary>기록에 적을 말. 새 콘솔은 프로세스(conhost)를 하나 더 띄우므로 짧은 부름일수록 큰 몫을 차지한다.</summary>
    public static string Console => HasConsole ? "shared with the tool" : "new for every call";

    [DllImport("kernel32", ExactSpelling = true)]
    static extern uint GetConsoleCP();
}

/// <summary>부르는 방법 하나. First는 명령까지의 앞 인자다(<c>dotnet proofmark</c>의 proofmark).</summary>
internal sealed record Call(string Name, string Program, params string[] First);

/// <summary>자식 프로세스의 환경 변수. 모든 열이 같은 규칙으로 받는다.</summary>
internal static partial class Surroundings
{
    /// <summary>이 장비를 띄운 dotnet run이나 다른 측정이 남긴 것. 그대로 물려주면 사용자가 부를 때와 다르게 돈다.</summary>
    static bool Inherited(string name) =>
        name.StartsWith("PROOFMARK_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)
        || name.ToUpperInvariant() is "DOTNET_HOST_PATH" or "DOTNET_LAUNCH_PROFILE" or "DOTNET_CLI_TELEMETRY_SESSIONID";

    public static void Apply(IDictionary<string, string?> variables, IReadOnlyDictionary<string, string?> own)
    {
        foreach (var name in variables.Keys.Where(Inherited).ToArray()) variables.Remove(name);
        foreach (var (name, value) in own) variables[name] = value;
    }

    /// <summary>
    /// MSBuild 노드와 컴파일러 서버를 이 이름의 것만 쓰게 한다. 이 컴퓨터의 다른 빌드가 켜 둔 것을 빌려 쓰지도, 빌려주지도 않는다. 쓰는 프로그램과 하는 일은 그대로고 파이프의 이름만 다르다.
    /// </summary>
    public static Dictionary<string, string?> OwnServers(string name) => new() { ["MSBUILDNODEHANDSHAKESALT"] = name, ["SharedCompilationId"] = name };

    /// <summary>
    /// 재는 자리의 환경: 그 명령의 폴더(<paramref name="command"/>)에 둔 .NET CLI 홈과 NuGet 캐시, 그 자리만의 임시 폴더와 서버.
    /// 새 CLI 홈을 처음 쓰면 .NET이 개발용 인증서를 설치하고 사용자의 PATH를 고친다. 둘 다 끈다.
    /// </summary>
    public static Dictionary<string, string?> Of(string command, string temp, string servers)
    {
        var own = OwnServers(servers);
        own["DOTNET_CLI_HOME"] = Path.Combine(command, "home");
        own["DOTNET_NOLOGO"] = "1";
        own["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = "false";
        own["DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"] = "false";
        own["NUGET_PACKAGES"] = Path.Combine(command, "nuget");
        foreach (var name in (string[])["TMP", "TEMP", "TMPDIR"]) own[name] = temp;
        return own;
    }

    /// <summary>기록에 적을 이름. .NET, MSBuild, NuGet, 시험 러너가 읽고, CI라는 이름은 이것들이 하는 일을 바꾼다.</summary>
    static bool Affects(string name) =>
        ((string[])["DOTNET_", "COMPlus_", "MSBUILD", "NUGET_", "TESTINGPLATFORM_"]).Any(start => name.StartsWith(start, StringComparison.OrdinalIgnoreCase)) || name.Equals("CI", StringComparison.OrdinalIgnoreCase);

    /// <summary>값이 비밀일 수 있는 이름(NUGET_AUTH_TOKEN 같은 것).</summary>
    [GeneratedRegex("TOKEN|SECRET|PASSWORD|CREDENTIAL|KEY|AUTH|_PAT$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Secret();

    /// <summary>
    /// 재는 명령에 준 환경 변수 가운데 속도를 바꿀 수 있는 것과 이 장비가 스스로 준 것. 자리마다 다른 값은 그 자리를 가리키는 글자로 적는다. 기록은 공개 저장소에 두므로 비밀일 수 있는 값과 인터넷 주소는 적지 않는다.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Recorded(IDictionary<string, string?> inherited, Personal personal)
    {
        var own = Of("<command>", "<place>/tmp", "<place>");
        Apply(inherited, own);
        SortedDictionary<string, string> recorded = [with(StringComparer.Ordinal)];
        foreach (var (name, value) in inherited)
            if (own.ContainsKey(name)) recorded[name] = value!.Replace('\\', '/');
            else if (Affects(name)) recorded[name] = Secret().IsMatch(name) ? "<hidden>" : value!.Contains("://", StringComparison.Ordinal) ? "<address>" : personal.Hide(value);
        return recorded;
    }
}
