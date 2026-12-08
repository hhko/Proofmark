using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Harness;

/// <summary>경로, 외부 명령, 해시. 외부 명령은 영어 출력으로 고정하고 시간 상한을 둔다.</summary>
internal static class Shell
{
    /// <summary>experiment.json이 있는 실험 폴더.</summary>
    public static readonly string Experiment = FindUp(AppContext.BaseDirectory, "experiment.json");

    /// <summary>저장소 루트(AGENTS.md가 있는 곳).</summary>
    public static readonly string Repo = FindUp(Experiment, "AGENTS.md");

    /// <summary>원시 기록(git 무시). 과제 내용이 들어 있으므로 외부에 올리지 않는다.</summary>
    public static readonly string Artifacts = Path.Combine(Repo, "artifacts", "experiments", "red-check-value");

    static string FindUp(string start, string marker)
    {
        for (var d = new DirectoryInfo(start); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, marker))) return d.FullName;
        throw new InvalidOperationException("not found: " + marker);
    }

    public sealed record Result(int Code, string Output, bool TimedOut);

    public static Result Run(string dir, string exe, IEnumerable<string> args, TimeSpan timeout, IReadOnlyDictionary<string, string?>? env = null)
    {
        ProcessStartInfo s = new(exe) { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args) s.ArgumentList.Add(a);
        s.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        s.Environment["DOTNET_NOLOGO"] = "1";
        if (env is not null)
            foreach (var (k, v) in env)
                if (v is null) s.Environment.Remove(k);
                else s.Environment[k] = v;
        using var p = Process.Start(s)!;
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeout))
        {
            p.Kill(entireProcessTree: true);
            return new(-1, "", true);
        }
        return new(p.ExitCode, output.Result + error.Result, false);
    }

    public static Result Dotnet(string dir, params string[] args) => Run(dir, "dotnet", args, TimeSpan.FromMinutes(5));

    public static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public static void CopyTree(string from, string to)
    {
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, f);
            if (rel.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")) continue;
            var target = Path.Combine(to, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(f, target, overwrite: true);
        }
    }

    /// <summary>tests/ 아래 파일(bin, obj 제외)의 경로와 내용 해시. red 검사 도구(redcheck/Program.cs)와 같은 방식이다.</summary>
    public static string TestsHash(string workspace)
    {
        var dir = Path.Combine(workspace, "tests");
        var sb = new StringBuilder();
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/'))
            .Where(r => !r.Split('/').Any(p => p is "bin" or "obj"))
            .Order(StringComparer.Ordinal))
            sb.Append(f).Append('\n').Append(File.ReadAllText(Path.Combine(dir, f)).ReplaceLineEndings("\n")).Append('\n');
        return Sha256(sb.ToString());
    }

    /// <summary>문자열 seed에서 판정용 정수 seed. 과제마다 다르게 섞는다.</summary>
    public static int IntSeed(string seed, string salt) =>
        BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes(seed + "/" + salt)), 0) & int.MaxValue;

    public static void TryDelete(string dir)
    {
        try { Directory.Delete(dir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
