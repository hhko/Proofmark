using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Proofmark.Benchmarks.Speed;

/// <summary>git에게 묻는 것. 기록의 열쇠는 커밋이고 tag는 그 커밋을 부르는 이름이다. 저장소의 작업 폴더, 가지, worktree 목록은 바꾸지 않는다.</summary>
internal static class Git
{
    /// <summary>사람이 승인한 기록을 두는 곳. 장비가 쓰는 것이지 재는 코드가 아니다.</summary>
    public const string Records = "src/collab/benchmarks/baselines";

    /// <summary>이 장비가 든 저장소: 장비의 파일부터 위로 Proofmark.slnx가 있는 첫 폴더. 저장소 밖에서 돌면 null이다.</summary>
    public static string? Root { get; } = Above(AppContext.BaseDirectory);

    static string? Above(string start)
    {
        for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "Proofmark.slnx"))) return folder.FullName;
        return null;
    }

    /// <summary>커밋 id(줄인 것도)나 tag가 지금 가리키는 커밋의 40자. 그런 것이 없거나 git 저장소가 아니면 null이다.</summary>
    public static string? Commit(string folder, string name) => Ask(folder, "rev-parse", "--verify", "--quiet", "--end-of-options", name + "^{commit}");

    /// <summary>
    /// 이 폴더의 코드가 든 커밋. <paramref name="file"/>이 그 저장소에 담긴 파일이 아니면 null이다. 다른 저장소가 무시하는 폴더에 코드의 사본을 두면, git은 그 사본이 아니라 바깥 저장소의 커밋을 답한다.
    /// </summary>
    public static string? Head(string folder, string file) => Ask(folder, "ls-files", "--error-unmatch", "--", file) is null ? null : Commit(folder, "HEAD");

    /// <summary>커밋하지 않은 고침이 없는가. git이 모르는 새 파일도 고침이다. 새로 쓴 기록은 코드가 아니므로 보지 않는다.</summary>
    public static bool IsClean(string folder) => Ask(folder, "status", "--porcelain", "--", ":/", $":(top,exclude){Records}") is "";

    /// <summary>이력이 모두 있는가. 얕게 받은 저장소에서는 MinVer가 판을 셈하지 못하고 가장 가까운 tag도 알 수 없다.</summary>
    public static bool HasHistory(string folder) => Ask(folder, "rev-parse", "--is-shallow-repository") is "false";

    /// <summary>그 커밋을 가리키는 tag 모두.</summary>
    public static IReadOnlyList<string> Tags(string folder, string commit) => [.. (Ask(folder, "tag", "--points-at", commit) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)];

    /// <summary>그 커밋이 GitHub의 main이나 어떤 tag에 들어 있는가. 아니면 가지를 지운 뒤에 커밋도 사라질 수 있다.</summary>
    public static bool IsKept(string folder, string commit) => Ask(folder, "merge-base", "--is-ancestor", commit, "origin/main") is not null || Ask(folder, "tag", "--contains", commit) is { Length: > 0 };

    /// <summary>가장 가까운 tag에서 몇 커밋 뒤인가: <c>&lt;tag&gt;-&lt;커밋 수&gt;-g&lt;줄인 커밋&gt;</c>.</summary>
    public static string Describe(string folder, string commit) => Ask(folder, "describe", "--tags", "--long", commit) ?? Unknown.Text;

    public static string Committed(string folder, string commit) =>
        DateTimeOffset.TryParse(Ask(folder, "show", "--no-patch", "--format=%cI", commit), CultureInfo.InvariantCulture, out var time) ? Unknown.Time(time) : Unknown.Text;

    /// <summary>그 커밋을 새 폴더에 꺼낸다. 이력과 tag까지 보이는 딴 저장소라 worktree를 만들지 않고, 원본의 객체를 함께 써서 내려받지 않는다.</summary>
    public static void CheckOut(string repository, string commit, string folder)
    {
        if (Ask(repository, "clone", "--quiet", "--shared", "--no-checkout", "-c", "core.longpaths=true", repository, folder) is null || Ask(folder, "checkout", "--quiet", "--detach", commit) is null)
            throw new NotMeasuredException($"git cannot check out {commit} in a new folder.");
    }

    /// <summary>git의 답에서 끝의 줄바꿈을 뗀 것. 실패하면 null이다.</summary>
    static string? Ask(string folder, params string[] arguments)
    {
        ProcessStartInfo start = new("git", arguments)
        {
            WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, UseShellExecute = false, CreateNoWindow = true,
        };
        // hook 안에서 부르면 git이 물려준 이 변수들이 다른 저장소를 가리킨다.
        foreach (var name in start.Environment.Keys.Where(name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray()) start.Environment.Remove(name);
        try
        {
            using var git = Process.Start(start)!;
            var error = git.StandardError.ReadToEndAsync();
            var answer = git.StandardOutput.ReadToEnd();
            error.Wait();
            git.WaitForExit();
            return git.ExitCode == 0 ? answer.TrimEnd('\r', '\n') : null;
        }
        catch (Win32Exception)
        {
            // 이 컴퓨터에 git이 없다.
            return null;
        }
    }
}
