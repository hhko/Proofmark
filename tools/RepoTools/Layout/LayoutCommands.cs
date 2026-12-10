using RepoTools.Core;

namespace RepoTools.Layout;

/// <summary>폴더 정책(ssot/layout.json) 검사와 문서 생성.</summary>
internal static class LayoutCommands
{
    const string Probe = "~layout-probe";

    /// <summary>
    /// 1) 루트의 모든 항목이 정책에 등록되어 있는가
    /// 2) 각 경로의 git 무시 여부가 분류와 맞는가(원본·생성물은 추적, 재생성 가능·머신 로컬은 무시)
    /// 3) 생성물이 원본에서 다시 만든 결과와 같은가
    /// 4) 저장소 밖 위치는 환경변수와 존재 여부만 보고(문제로 세지 않음: 그 도구를 쓰는 사람만 필요)
    /// </summary>
    public const string SolutionPath = "Proofmark.slnx";

    /// <summary>솔루션에 빠진 프로젝트(순수 함수). 솔루션의 Project Path와 git이 추적하는 csproj를 비교한다.</summary>
    internal static IEnumerable<string> ProjectsBuiltProblems(IEnumerable<string> projects, string? solution)
    {
        if (solution is null) { yield return Rules.Tag(Rules.ProjectsBuilt, Msg.T("layout.solutionMissing", ("p", SolutionPath))); yield break; }
        var listed = System.Text.RegularExpressions.Regex.Matches(solution, "Path=\"(?<p>[^\"]+)\"").Select(m => m.Groups["p"].Value.Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
        foreach (var p in projects.Where(p => !listed.Contains(p)))
            yield return Rules.Tag(Rules.ProjectsBuilt, Msg.T("layout.projectNotBuilt", ("project", p), ("p", SolutionPath)));
    }

    public static int Check(Args a)
    {
        a.Only();
        var file = Layout.Load();
        var problems = 0;
        void Report(bool ok, string path, string message)
        {
            if (!ok) problems++;
            Console.WriteLine($"{(ok ? "✓" : "✗")} {path,-30} {message}");
        }

        var inRepo = file.Entries.Where(e => !e.External).ToList();
        var topLevel = inRepo.Select(e => e.Path.Split('/')[0]).ToHashSet(StringComparer.Ordinal);
        foreach (var p in UnregisteredRoots(topLevel, Directory.EnumerateFileSystemEntries(Repo.Root).Select(System.IO.Path.GetFileName).OfType<string>()))
            Report(false, "", p);

        foreach (var e in inRepo)
        {
            var paths = Layout.Expand(e.Path).ToList();
            if (paths.Count == 0) { Console.WriteLine(Msg.T("layout.notYet", ("ePath", e.Path))); continue; }
            foreach (var p in paths)
            {
                var ignored = IsIgnored(Directory.Exists(Repo.P(p)) ? p + "/" + Probe : p);
                Report(ignored != e.Tracked, p, ignored == e.Tracked
                    ? (e.Tracked ? Msg.T("layout.ignoredButTracked") : Msg.T("layout.trackedButIgnored")) + e.Kind + Msg.T("layout.fixGitignore")
                    : e.Kind);
            }
        }

        // record: 마지막 커밋에 있던 기록 파일은 바꾸거나 지울 수 없다(추가만). 커밋이 없으면 건너뛴다.
        foreach (var e in inRepo.Where(e => e.Kind == "record"))
            foreach (var p in Layout.Expand(e.Path).DefaultIfEmpty(e.Path))
            {
                var (code, changed, _) = Proc.Capture("git", ["-C", Repo.Root, "diff", "--name-status", "HEAD", "--", p]);
                if (code != 0) continue;
                foreach (var problem in RecordChanges(changed))
                    Report(false, p, problem);
            }

        // experiment: 제품 프로젝트(experiments 밖의 .csproj)가 실험 프로젝트를 참조하면 안 된다. 실험 → 제품 참조는 허용.
        foreach (var proj in Directory.EnumerateFiles(Repo.P("src"), "*.csproj", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (ProductReferencesExperiment(Repo.Rel(proj), File.ReadAllText(proj)) is { } problem) Report(false, "", problem);
        }

        // ADR 번호와 항목 식별자의 유일성은 refs check가 맡는다(ADR 0008).

        // 원본 JSON(ssot의 원본과 스키마, 실험 원본)은 모두 JSON으로 읽혀야 한다. 도구가 읽지 않는 스키마도 여기서 잡는다.
        var jsonSources = Directory.EnumerateFiles(Repo.P("ssot"), "*.json", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Repo.Root, "experiment.json", SearchOption.AllDirectories)
                .Where(f => !Repo.Rel(f).StartsWith("reference/", StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal);
        foreach (var f in jsonSources)
        {
            try { using var _ = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f), new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip }); }
            catch (System.Text.Json.JsonException ex) { Report(false, Repo.Rel(f), Msg.T("layout.badJson") + ex.Message); }
        }

        // ssot/ 바로 아래 항목(git이 추적하는 것)은 저마다 정책 항목이 있고, 원본 지도는 그 항목에서 생성된다.
        var (_, lsSsot, _) = Proc.Capture("git", ["-C", Repo.Root, "ls-files", "--cached", "--others", "--exclude-standard", "ssot"]);
        var children = lsSsot.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(f => File.Exists(Repo.P(f)))
            .Select(f => string.Join('/', f.Split('/').Take(2))).Distinct();
        foreach (var problem in Layout.SsotEntryProblems(children, file)) Report(false, "", problem);

        // 추적되는 프로젝트는 모두 솔루션에 들어 CI가 빌드한다. 빌드되지 않는 프로젝트 파일은 깨져도 green이 유지된다(ADR 0019).
        var (_, lsProj, _) = Proc.Capture("git", ["-C", Repo.Root, "ls-files", "--cached", "--others", "--exclude-standard", "*.csproj"]);
        var projects = lsProj.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(f => !f.StartsWith("reference/", StringComparison.Ordinal) && File.Exists(Repo.P(f)));
        var solution = Repo.P(SolutionPath);
        foreach (var problem in ProjectsBuiltProblems(projects, File.Exists(solution) ? File.ReadAllText(solution) : null)) Report(false, "", problem);
        var map = Repo.P(Layout.SsotMapPath);
        var mapText = File.Exists(map) ? File.ReadAllText(map).ReplaceLineEndings("\n") : "";
        var filled = Layout.FillSsotMap(mapText, file);
        Report(filled is not null && filled == mapText, Layout.SsotMapPath, filled is null ? Msg.T("layout.ssotMapMarkers") : Msg.T("layout.renderMatch"));

        var rendered = Repo.P(Layout.RenderedPath);
        var expected = Layout.Render(file);
        Report(File.Exists(rendered) && File.ReadAllText(rendered).ReplaceLineEndings("\n") == expected, Layout.RenderedPath,
            File.Exists(rendered) ? Msg.T("layout.renderMatch") : Msg.T("layout.renderMissing"));

        foreach (var e in file.Entries.Where(e => e.External))
        {
            var value = Environment.GetEnvironmentVariable(e.Path[1..]);
            Console.WriteLine(value is null
                ? Msg.T("layout.externalUnset", ("ePath", e.Path))
                : $"· {e.Path,-30} {value} {(Directory.Exists(value) ? Msg.T("layout.exists") : Msg.T("layout.absent"))}");
        }

        Console.WriteLine(problems == 0 ? Msg.T("layout.ok") : Msg.T("layout.problems", ("problems", problems)));
        return problems == 0 ? 0 : 1;
    }

    /// <summary>등록되지 않은 루트 항목(순수 함수).</summary>
    internal static IEnumerable<string> UnregisteredRoots(ISet<string> registered, IEnumerable<string> present) =>
        present.Where(e => e != ".git" && !registered.Contains(e)).Order(StringComparer.Ordinal)
            .Select(e => Rules.Tag(Rules.RootRegistered, Msg.T("layout.unregisteredRoot", ("e", e))));

    /// <summary>git diff --name-status HEAD 출력에서 기록 파일의 추가 아닌 변경(순수 함수).</summary>
    internal static IEnumerable<string> RecordChanges(string nameStatus) =>
        nameStatus.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => !l.StartsWith('A'))
            .Select(l => Rules.Tag(Rules.RecordAppendOnly, Msg.T("layout.recordChanged") + l));

    /// <summary>제품 프로젝트(experiments 밖의 .csproj)가 실험을 참조하는가(순수 함수).</summary>
    internal static string? ProductReferencesExperiment(string rel, string csproj) =>
        !rel.Contains("/experiments/", StringComparison.Ordinal) && csproj.Contains("experiments", StringComparison.OrdinalIgnoreCase)
            ? Rules.Tag(Rules.ProductExperiment, Msg.T("layout.productExperiment", ("rel", rel)))
            : null;

    public static int Render(Args a)
    {
        a.Only("dry-run");
        var path = Repo.P(Layout.RenderedPath);
        Console.WriteLine("> write " + Layout.RenderedPath);
        if (a.Has("dry-run")) return 0;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Layout.Render(Layout.Load()));
        var map = Repo.P(Layout.SsotMapPath);
        var filled = Layout.FillSsotMap(File.ReadAllText(map).ReplaceLineEndings("\n"), Layout.Load()) ?? throw new ToolException(Msg.T("layout.ssotMapMarkers"));
        Console.WriteLine("> write " + Layout.SsotMapPath);
        File.WriteAllText(map, filled);
        return 0;
    }

    /// <summary>git check-ignore: 0이면 무시됨, 1이면 추적 대상. 파일이 없어도 규칙만으로 판정한다.</summary>
    static bool IsIgnored(string relPath)
    {
        var (code, _, err) = Proc.Capture("git", ["-C", Repo.Root, "check-ignore", "-q", "--no-index", relPath]);
        return code switch
        {
            0 => true,
            1 => false,
            _ => throw new ToolException(Msg.T("layout.checkIgnoreFailed") + err.Trim()),
        };
    }
}
