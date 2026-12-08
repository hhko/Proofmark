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
        foreach (var entry in Directory.EnumerateFileSystemEntries(Repo.Root).Select(System.IO.Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal))
            if (entry != ".git" && !topLevel.Contains(entry))
                Report(false, entry, "ssot/layout.json에 없는 루트 항목(분류를 정해 등록합니다)");

        foreach (var e in inRepo)
        {
            var paths = Layout.Expand(e.Path).ToList();
            if (paths.Count == 0) { Console.WriteLine($"· {e.Path,-30} 아직 없음"); continue; }
            foreach (var p in paths)
            {
                var ignored = IsIgnored(Directory.Exists(Repo.P(p)) ? p + "/" + Probe : p);
                Report(ignored != e.Tracked, p, ignored == e.Tracked
                    ? (e.Tracked ? "git이 무시하지만 분류는 추적(" : "git이 추적하지만 분류는 무시(") + e.Kind + "). .gitignore를 고칩니다."
                    : e.Kind);
            }
        }

        // record: 마지막 커밋에 있던 기록 파일은 바꾸거나 지울 수 없다(추가만). 커밋이 없으면 건너뛴다.
        foreach (var e in inRepo.Where(e => e.Kind == "record"))
            foreach (var p in Layout.Expand(e.Path).DefaultIfEmpty(e.Path))
            {
                var (code, changed, _) = Proc.Capture("git", ["-C", Repo.Root, "diff", "--name-status", "HEAD", "--", p]);
                if (code != 0) continue;
                foreach (var line in changed.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => !l.StartsWith('A')))
                    Report(false, p, "기록은 추가만 할 수 있습니다: " + line);
            }

        // experiment: 제품 프로젝트(experiments 밖의 .csproj)가 실험 프로젝트를 참조하면 안 된다. 실험 → 제품 참조는 허용.
        foreach (var proj in Directory.EnumerateFiles(Repo.P("src"), "*.csproj", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var rel = Repo.Rel(proj);
            if (rel.Contains("/experiments/", StringComparison.Ordinal)) continue;
            if (File.ReadAllText(proj).Contains("experiments", StringComparison.OrdinalIgnoreCase))
                Report(false, rel, "제품 프로젝트가 experiments(실험)를 참조합니다.");
        }

        // ADR 번호는 저장소 전체에서 하나의 순번이다. 위치(전역, 컴포넌트)가 달라도 같은 번호를 쓸 수 없다.
        var adrs = Layout.Expand("ssot/adr").Concat(Layout.Expand("src/*/ssot/adr"))
            .SelectMany(d => Directory.GetFiles(Repo.P(d), "*.md").Select(f => d + "/" + System.IO.Path.GetFileName(f)))
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(System.IO.Path.GetFileName(f), @"^\d{4}-"))
            .ToList();
        foreach (var g in adrs.GroupBy(f => System.IO.Path.GetFileName(f)[..4]).Where(g => g.Count() > 1).OrderBy(g => g.Key, StringComparer.Ordinal))
            Report(false, "ADR " + g.Key, "번호 중복: " + string.Join(", ", g.Order(StringComparer.Ordinal)));
        Console.WriteLine($"· ADR {adrs.Count}개, 다음 번호 {(adrs.Count == 0 ? 1 : adrs.Max(f => int.Parse(System.IO.Path.GetFileName(f)[..4])) + 1):D4}");

        // 원본 JSON(ssot의 원본과 스키마, 실험 원본)은 모두 JSON으로 읽혀야 한다. 도구가 읽지 않는 스키마도 여기서 잡는다.
        var jsonSources = Directory.EnumerateFiles(Repo.P("ssot"), "*.json", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Repo.Root, "experiment.json", SearchOption.AllDirectories)
                .Where(f => !Repo.Rel(f).StartsWith("reference/", StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal);
        foreach (var f in jsonSources)
        {
            try { using var _ = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f), new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip }); }
            catch (System.Text.Json.JsonException ex) { Report(false, Repo.Rel(f), "JSON 형식 오류: " + ex.Message); }
        }

        var rendered = Repo.P(Layout.RenderedPath);
        var expected = Layout.Render(file);
        Report(File.Exists(rendered) && File.ReadAllText(rendered).ReplaceLineEndings("\n") == expected, Layout.RenderedPath,
            File.Exists(rendered) ? "생성물 일치 여부 (불일치면 layout render)" : "없음 (layout render)");

        foreach (var e in file.Entries.Where(e => e.External))
        {
            var value = Environment.GetEnvironmentVariable(e.Path[1..]);
            Console.WriteLine(value is null
                ? $"· {e.Path,-30} 설정 안 됨 (이 도구를 쓸 때만 필요, 기본값 {e.Default})"
                : $"· {e.Path,-30} {value} {(Directory.Exists(value) ? "있음" : "없음")}");
        }

        Console.WriteLine(problems == 0 ? "layout: 모두 정상" : $"layout: 문제 {problems}건");
        return problems == 0 ? 0 : 1;
    }

    public static int Render(Args a)
    {
        a.Only("dry-run");
        var path = Repo.P(Layout.RenderedPath);
        Console.WriteLine("> write " + Layout.RenderedPath);
        if (a.Has("dry-run")) return 0;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Layout.Render(Layout.Load()));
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
            _ => throw new ToolException("git check-ignore 실패: " + err.Trim()),
        };
    }
}
