using System.Diagnostics;
using System.Text;

namespace RepoTools.Core;

/// <summary>
/// 외부 명령 실행. 실행할 명령을 먼저 출력하고(명령 투명성), dryRun이면 출력만 한다.
/// 셸을 거치지 않고 ArgumentList로 넘기므로 OS와 셸에 따른 인용 차이가 없다.
/// </summary>
internal static class Proc
{
    public static string Quote(string arg) =>
        arg.Length == 0 ? "\"\"" : arg.Any(ch => char.IsWhiteSpace(ch) || "*?[]&|;<>()!'`".Contains(ch)) ? "\"" + arg + "\"" : arg;

    public static string Format(string exe, IEnumerable<string> args) => string.Join(' ', [exe, .. args.Select(Quote)]);

    /// <summary>출력을 그대로 콘솔에 흘리는 실행.</summary>
    public static int Run(string exe, IReadOnlyList<string> args, bool dryRun, string? workDir = null, IReadOnlyDictionary<string, string>? env = null)
    {
        Console.WriteLine("> " + Format(exe, args));
        Console.Out.Flush();
        if (dryRun) return 0;
        using var p = Process.Start(Start(exe, args, workDir, env, redirect: false)) ?? throw new ToolException("실행하지 못했습니다: " + exe);
        p.WaitForExit();
        return p.ExitCode;
    }

    /// <summary>출력을 모아 돌려주는 실행(조회용). 명령은 출력하지 않는다.</summary>
    public static (int Code, string Out, string Err) Capture(string exe, IReadOnlyList<string> args, string? workDir = null, IReadOnlyDictionary<string, string>? env = null)
    {
        using var p = Process.Start(Start(exe, args, workDir, env, redirect: true)) ?? throw new ToolException("실행하지 못했습니다: " + exe);
        var err = p.StandardError.ReadToEndAsync();
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, output, err.Result);
    }

    static ProcessStartInfo Start(string exe, IReadOnlyList<string> args, string? workDir, IReadOnlyDictionary<string, string>? env, bool redirect)
    {
        ProcessStartInfo s = new(exe) { WorkingDirectory = workDir ?? Repo.Root, UseShellExecute = false };
        foreach (var a in args) s.ArgumentList.Add(a);
        if (redirect)
        {
            s.RedirectStandardOutput = true;
            s.RedirectStandardError = true;
            s.StandardOutputEncoding = Encoding.UTF8;
            s.StandardErrorEncoding = Encoding.UTF8;
        }
        if (env is not null)
            foreach (var (k, v) in env) s.Environment[k] = v;
        return s;
    }

    /// <summary>PATH에서 실행 파일을 찾는다(Windows는 PATHEXT 확장자도 시도).</summary>
    public static string? Which(string name)
    {
        var exts = OperatingSystem.IsWindows()
            ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE").Split(';', StringSplitOptions.RemoveEmptyEntries)
            : [""];
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            foreach (var ext in exts)
            {
                var candidate = Path.Combine(dir, name + ext);
                if (File.Exists(candidate)) return candidate;
            }
        return null;
    }
}
