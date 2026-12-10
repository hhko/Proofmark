using System.Text.Json;
using RepoTools.Core;

namespace RepoTools.Reference;

/// <summary>
/// reference/ 관리: references.json의 고정 커밋으로 받기(fetch), 상태 검사(status), 코드 인덱싱(index).
/// reference/는 git에 올리지 않으므로(목록은 ssot/references.json) 새 클론과 CI는 fetch로 같은 소스를 받는다.
/// </summary>
internal static class ReferenceCommands
{
    /// <summary>
    /// 저장소마다: git init → 고정 커밋만 얕게 fetch → 분리된 HEAD로 checkout(skipPaths는 제외 pathspec)
    /// → _LICENSE_POLICY.md 기록. 이미 받은 저장소는 커밋만 맞춘다. 모든 OS에서 같은 파일 집합이 되도록 skipPaths는 OS와 무관하게 적용한다.
    /// </summary>
    public static int Fetch(Args a)
    {
        a.Only("only", "dry-run");
        var dry = a.Has("dry-run");
        var failed = 0;
        foreach (var r in Sources.Select(Sources.Load(), a.Get("only")))
        {
            Console.WriteLine($"== {r.Category}/{r.Dir} @ {r.Commit[..12]} ({r.License})");
            if (!dry) Directory.CreateDirectory(r.Path);
            List<string[]> steps = [];
            // 이미 고정 커밋에 있으면 받지 않고 정책 표식만 다시 쓴다(정책 문구가 바뀐 경우).
            var atCommit = Directory.Exists(System.IO.Path.Combine(r.Path, ".git"))
                && Proc.Capture("git", ["-C", r.Path, "rev-parse", "HEAD"]) is (0, var h, _) && h.Trim() == r.Commit;
            if (atCommit) Console.WriteLine(Msg.T("reference.alreadyPinned"));
            else if (!Directory.Exists(System.IO.Path.Combine(r.Path, ".git")))
            {
                steps.Add(["init", "-q"]);
                steps.Add(["remote", "add", "origin", r.Url]);
            }
            if (!atCommit) steps.Add(["fetch", "-q", "--depth", "1", "origin", r.Commit]);
            if (atCommit) { }
            else if (r.SkipPaths is { Count: > 0 })
            {
                // Windows 예약 이름(aux 등)은 sparse-checkout으로도 경로 검사를 피하지 못한다.
                // HEAD만 고정 커밋으로 옮기고, 제외 pathspec으로 나머지 파일을 받는다. 결과 파일 집합은 OS와 무관하게 같다.
                steps.Add(["update-ref", "--no-deref", "HEAD", "FETCH_HEAD"]);
                steps.Add(["checkout", "-q", "--force", "FETCH_HEAD", "--", ".", .. r.SkipPaths.Select(p => ":(exclude)" + p)]);
            }
            else
                steps.Add(["-c", "advice.detachedHead=false", "checkout", "-q", "--force", "FETCH_HEAD"]);
            var ok = true;
            foreach (var s in steps)
                if (Proc.Run("git", ["-C", r.Path, .. s], dry) != 0) { ok = false; break; }
            if (!ok) { failed++; Console.Error.WriteLine(Msg.T("reference.failedOne", ("dir", r.Dir))); continue; }
            var policy = System.IO.Path.Combine(r.Path, Sources.PolicyFileName);
            Console.WriteLine("> write " + Repo.Rel(policy));
            if (!dry) File.WriteAllText(policy, Sources.PolicyText(r));
        }
        Console.WriteLine(failed == 0 ? Msg.T("reference.fetchDone") : Msg.T("reference.fetchFailed", ("failed", failed)));
        return failed == 0 ? 0 : 1;
    }

    /// <summary>SOURCES.md의 생성 구역이 references.json과 같은가(순수 함수). 로컬 폴더가 필요 없어 커밋 전 hook에서도 돈다.</summary>
    internal static string? SourcesProblem(string? doc, SourcesFile file) =>
        doc is null ? Rules.Tag(Rules.ReferenceSources, Msg.T("reference.sourcesMissing", ("path", Sources.SourcesDocPath)))
        : Sources.FillTable(doc, file) is not { } filled ? Rules.Tag(Rules.ReferenceSources, Msg.T("reference.sourcesNoRegion", ("path", Sources.SourcesDocPath), ("start", Sources.TableStart)))
        : filled != doc ? Rules.Tag(Rules.ReferenceSources, Msg.T("reference.sourcesStale", ("path", Sources.SourcesDocPath)))
        : null;

    static string? ReadSourcesDoc() => File.Exists(Repo.P(Sources.SourcesDocPath)) ? File.ReadAllText(Repo.P(Sources.SourcesDocPath)).ReplaceLineEndings("\n") : null;

    public static int Check(Args a)
    {
        a.Only();
        var problem = SourcesProblem(ReadSourcesDoc(), Sources.Load());
        Console.WriteLine(problem is null ? Msg.T("reference.sourcesOk") : "✗ " + problem);
        var build = Ids.IdsCommands.ReferenceBuildProblems(Ids.IdsCommands.BuildFiles()).ToList();
        foreach (var b in build) Console.WriteLine("✗ " + b);
        return problem is null && build.Count == 0 ? 0 : 1;
    }

    public static int Render(Args a)
    {
        a.Only("dry-run");
        var doc = ReadSourcesDoc();
        var filled = (doc is null ? null : Sources.FillTable(doc, Sources.Load())) ?? throw new ToolException(SourcesProblem(doc, Sources.Load())!);
        Console.WriteLine("> write " + Sources.SourcesDocPath);
        if (!a.Has("dry-run")) File.WriteAllText(Repo.P(Sources.SourcesDocPath), filled);
        return 0;
    }

    /// <summary>각 저장소가 고정 커밋에 있는지, 라이선스 파일과 정책 표식이 있고 현재 정책 문구와 같은지, 분류 밖 폴더가 없는지 검사한다. 문제가 있으면 1.</summary>
    public static int Status(Args a)
    {
        a.Only("only");
        var file = Sources.Load();
        var problems = 0;
        foreach (var r in Sources.Select(file, a.Get("only")))
        {
            string state;
            if (!Directory.Exists(System.IO.Path.Combine(r.Path, ".git"))) state = Msg.T("reference.stateMissing");
            else
            {
                var (code, head, _) = Proc.Capture("git", ["-C", r.Path, "rev-parse", "HEAD"]);
                head = head.Trim();
                state = code != 0 ? Msg.T("reference.stateGitError")
                    : head != r.Commit ? Msg.T("reference.stateDrift", ("head", head[..Math.Min(12, head.Length)]), ("commit", r.Commit[..12]))
                    : r.LicenseFile is not null && !File.Exists(System.IO.Path.Combine(r.Path, r.LicenseFile)) ? Msg.T("reference.stateNoLicense", ("file", r.LicenseFile))
                    : !File.Exists(System.IO.Path.Combine(r.Path, Sources.PolicyFileName)) ? Msg.T("reference.stateNoPolicy", ("file", Sources.PolicyFileName))
                    : File.ReadAllText(System.IO.Path.Combine(r.Path, Sources.PolicyFileName)) != Sources.PolicyText(r) ? Msg.T("reference.stateStalePolicy", ("file", Sources.PolicyFileName))
                    : "ok";
            }
            if (state != "ok") problems++;
            Console.WriteLine($"{(state == "ok" ? "✓" : "✗")} {r.Category + "/" + r.Dir,-30} {r.License,-18} {state}");
        }
        foreach (var cat in Sources.Categories)
        {
            var dir = Repo.P("reference", cat);
            if (!Directory.Exists(dir)) continue;
            foreach (var d in Directory.GetDirectories(dir))
                if (!file.Repos.Any(r => r.Category == cat && r.Dir == System.IO.Path.GetFileName(d)))
                {
                    problems++;
                    Console.WriteLine(Msg.T("reference.unregistered", ("p", Repo.Rel(d))));
                }
        }
        Console.WriteLine(problems == 0 ? Msg.T("reference.ok") : Msg.T("reference.problems", ("problems", problems)));
        return problems == 0 ? 0 : 1;
    }

    /// <summary>
    /// codebase-memory-mcp로 각 저장소를 인덱싱한다. 실행 파일은 CBM_EXE, PATH, 기본 설치 위치 순으로 찾는다.
    /// v0.12.x는 Windows에서 캐시·런타임 폴더와 그 상위 폴더의 권한을 검사하고, 기본 위치(사용자 프로필 아래)는 이를 통과하지 못할 수 있다.
    /// 그래서 Windows에서는 CBM_CACHE_DIR, CBM_RUNTIME_DIR을 요구한다(CLAUDE.md). 다른 OS는 기본 위치를 쓴다.
    /// </summary>
    public static int Index(Args a)
    {
        a.Only("only", "dry-run");
        var dry = a.Has("dry-run");
        var exe = FindCbm() ?? throw new ToolException(Msg.T("reference.cbmMissing"));
        if (OperatingSystem.IsWindows() && (Environment.GetEnvironmentVariable("CBM_CACHE_DIR") is null || Environment.GetEnvironmentVariable("CBM_RUNTIME_DIR") is null))
            throw new ToolException(Msg.T("reference.cbmEnv"));
        var failed = 0;
        foreach (var r in Sources.Select(Sources.Load(), a.Get("only")))
        {
            if (!Directory.Exists(r.Path)) { Console.Error.WriteLine(Msg.T("reference.notFetched", ("dir", r.Dir))); failed++; continue; }
            string[] args = ["cli", "index_repository", "--repo-path", r.Path.Replace('\\', '/')];
            Console.WriteLine("> " + Proc.Format(exe, args));
            if (dry) continue;
            var (code, output, err) = Proc.Capture(exe, args);
            var last = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
            try
            {
                using var doc = JsonDocument.Parse(last);
                var root = doc.RootElement;
                Console.WriteLine($"  {root.GetProperty("project").GetString()} nodes={root.GetProperty("nodes")} edges={root.GetProperty("edges")} status={root.GetProperty("status").GetString()}");
                if (code != 0 || root.GetProperty("status").GetString() != "indexed") failed++;
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                failed++;
                Console.Error.WriteLine(Msg.T("reference.indexFailed", ("code", code), ("p", (err.Trim().Length > 0 ? err.Trim() : last))));
            }
        }
        return failed == 0 ? 0 : 1;
    }

    static string? FindCbm()
    {
        if (Environment.GetEnvironmentVariable("CBM_EXE") is { Length: > 0 } env) return env;
        if (Proc.Which("codebase-memory-mcp") is { } onPath) return onPath;
        var local = OperatingSystem.IsWindows()
            ? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "codebase-memory-mcp", "codebase-memory-mcp.exe")
            : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "codebase-memory-mcp");
        return File.Exists(local) ? local : null;
    }
}
