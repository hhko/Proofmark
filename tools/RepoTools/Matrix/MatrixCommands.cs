using System.Text.Json;
using System.Text.RegularExpressions;
using RepoTools.Core;
using RepoTools.Quality;
using RepoTools.Reference;

namespace RepoTools.Matrix;

/// <summary>matrix check, matrix render, reference outdated.</summary>
internal static partial class MatrixCommands
{
    static string? Read(string rel) => File.Exists(Repo.P(rel)) ? File.ReadAllText(Repo.P(rel)).ReplaceLineEndings("\n") : null;

    /// <summary>README의 생성 구역과 docs/feature-matrix.md가 원본에서 만든 것과 같은가(순수 함수).</summary>
    internal static List<string> GeneratedProblems(string? readme, string? doc, MatrixFile m, RoadmapFile roadmap, CriteriaFile criteria, List<Result> results, SourcesFile sources)
    {
        List<string> problems = [];
        void P(string message) => problems.Add(Rules.Tag(Rules.MatrixGenerated, message));
        var filled = readme is null ? null : MatrixDoc.FillReadme(readme, m, roadmap, criteria, results, sources);
        if (filled is null) P(Msg.T("matrix.noRegion", ("path", MatrixDoc.ReadmePath), ("start", MatrixDoc.GoalStart + ", " + MatrixDoc.RegionStart)));
        else if (filled != readme) P(Msg.T("matrix.stale", ("path", MatrixDoc.ReadmePath)));
        if (doc != MatrixDoc.Full(m, roadmap, results, sources)) P(Msg.T("matrix.stale", ("path", MatrixDoc.DocPath)));
        return problems;
    }

    /// <summary>실험 ID에서 상태로. 별칭은 넣지 않는다. 읽기 문제는 experiments check가 낸다.</summary>
    internal static Dictionary<string, string> ExperimentStatus() =>
        Experiments.Experiments.LoadAll([]).ToDictionary(e => e.Id, e => e.Status, StringComparer.Ordinal);

    public static int Check(Args a)
    {
        a.Only();
        var m = Matrix.Load();
        var roadmap = Quality.Quality.LoadRoadmap();
        var sources = Sources.Load();
        var criteria = Quality.Quality.LoadCriteria();
        var problems = Matrix.Lint(m, roadmap, criteria, sources);
        problems.AddRange(Plan.Lint(m, roadmap, criteria, ExperimentStatus()));
        problems.AddRange(GeneratedProblems(Read(MatrixDoc.ReadmePath), Read(MatrixDoc.DocPath), m, roadmap, criteria, Quality.Quality.LoadResults(), sources));
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        Console.WriteLine(problems.Count == 0 ? Msg.T("matrix.ok", ("features", m.Features.Count), ("packages", m.Packages.Count)) : Msg.T("matrix.problems", ("count", problems.Count)));
        return problems.Count == 0 ? 0 : 1;
    }

    public static int Render(Args a)
    {
        a.Only("dry-run");
        var m = Matrix.Load();
        var roadmap = Quality.Quality.LoadRoadmap();
        var sources = Sources.Load();
        var criteria = Quality.Quality.LoadCriteria();
        var lint = Matrix.Lint(m, roadmap, criteria, sources);
        lint.AddRange(Plan.Lint(m, roadmap, criteria, ExperimentStatus()));
        if (lint.Count > 0) throw new ToolException(string.Join(Environment.NewLine, lint));
        var results = Quality.Quality.LoadResults();
        var readme = Read(MatrixDoc.ReadmePath);
        var filled = (readme is null ? null : MatrixDoc.FillReadme(readme, m, roadmap, criteria, results, sources))
            ?? throw new ToolException(Msg.T("matrix.noRegion", ("path", MatrixDoc.ReadmePath), ("start", MatrixDoc.GoalStart + ", " + MatrixDoc.RegionStart)));
        foreach (var (path, text) in new[] { (MatrixDoc.ReadmePath, filled), (MatrixDoc.DocPath, MatrixDoc.Full(m, roadmap, results, sources)) })
        {
            Console.WriteLine("> write " + path);
            if (!a.Has("dry-run")) File.WriteAllText(Repo.P(path), text);
        }
        return 0;
    }

    [GeneratedRegex(@"\d+(\.\d+)*")]
    private static partial Regex VersionPart();

    /// <summary>태그 이름에서 버전 숫자열을 뽑는다(v5.0.2, CsCheck-5.0.2, 5.0.2 모두 5.0.2). 숫자가 없으면 null.</summary>
    internal static Version? ParseTag(string tag)
    {
        var m = VersionPart().Match(tag);
        if (!m.Success) return null;
        var parts = m.Value.Split('.').Take(4).Select(p => int.TryParse(p, out var n) ? n : 0).ToList();
        while (parts.Count < 2) parts.Add(0);
        return new Version(string.Join('.', parts));
    }

    /// <summary>패키지 저장소의 최신 안정 버전을 묻는 주소와, 응답 JSON에서 버전을 꺼내는 방법.</summary>
    internal static (string Url, Func<JsonElement, string?> Pick)? RegistryQuery(string registry)
    {
        var colon = registry.IndexOf(':');
        var (kind, id) = (registry[..colon], registry[(colon + 1)..]);
        return kind switch
        {
            "nuget" => ($"https://api.nuget.org/v3-flatcontainer/{id.ToLowerInvariant()}/index.json",
                j => j.GetProperty("versions").EnumerateArray().Select(v => v.GetString()!).LastOrDefault(v => !v.Contains('-'))),
            "pypi" => ($"https://pypi.org/pypi/{id}/json", j => j.GetProperty("info").GetProperty("version").GetString()),
            "crates" => ($"https://crates.io/api/v1/crates/{id}", j => j.GetProperty("crate").GetProperty("max_stable_version").GetString()),
            "npm" => ($"https://registry.npmjs.org/{id}/latest", j => j.GetProperty("version").GetString()),
            _ => null,
        };
    }

    static string? LatestFromRegistry(string registry)
    {
        if (RegistryQuery(registry) is not { } q) return null;
        Console.WriteLine("> GET " + q.Url);
        using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("proofmark-repotools");
        try
        {
            using var doc = JsonDocument.Parse(http.GetStringAsync(q.Url).GetAwaiter().GetResult());
            return q.Pick(doc.RootElement);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    static string? LatestFromTags(string repo)
    {
        string[] args = ["ls-remote", "--tags", "--refs", "https://github.com/" + repo];
        Console.WriteLine("> " + Proc.Format("git", args));
        var (code, output, _) = Proc.Capture("git", args);
        if (code != 0) return null;
        var tags = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l[(l.LastIndexOf('/') + 1)..].Trim());
        return LatestReleaseTag(tags, repo[(repo.LastIndexOf('/') + 1)..]);
    }

    /// <summary>
    /// 저장소 태그 가운데 이 패키지의 출시 태그에서 가장 높은 것. 없으면 "".
    /// 출시 태그는 버전 숫자뿐이거나(v 접두 허용) 저장소 이름 뒤에 붙은 버전이다(1.2.1, v1.1.3, test.check-1.1.0).
    /// 다른 이름이 붙은 태그(exhaustive-v2)와 사전 출시 꼬리(1.15.0-RC1)는 이 패키지의 출시가 아니다.
    /// </summary>
    internal static string LatestReleaseTag(IEnumerable<string> tags, string package)
    {
        var releases = tags.Where(t => ReleaseTagVersion(t, package) is not null).ToList();
        return releases.Count == 0 ? "" : releases.MaxBy(t => ReleaseTagVersion(t, package))!;
    }

    static Version? ReleaseTagVersion(string tag, string package)
    {
        var prefix = package + "-";
        var rest = tag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? tag[prefix.Length..] : tag;
        return ReleaseVersion().IsMatch(rest) ? ParseTag(rest) : null;
    }

    [GeneratedRegex(@"^v?\d+(\.\d+)*$")]
    private static partial Regex ReleaseVersion();

    /// <summary>
    /// 비교 버전을 상류의 최신 버전과 대조한다. 패키지 저장소가 있으면 거기서, 없으면 git 태그에서 찾는다.
    /// 네트워크가 필요하므로 doctor와 커밋 훅에 들지 않는다. 반환: 0 모두 최신 · 2 재평가할 패키지가 있음 · 1 조회 실패.
    /// </summary>
    public static int Outdated(Args a)
    {
        a.Only("only");
        var m = Matrix.Load();
        var sources = Sources.Load();
        var only = a.Get("only")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var stale = 0;
        var failed = 0;
        foreach (var p in m.Packages.Where(p => only is null || only.Contains(p.Reference)))
        {
            var latest = p.Registry is { } reg ? LatestFromRegistry(reg) : LatestFromTags(sources.Repos.First(r => r.Dir == p.Reference).Repo);
            if (latest is null) { failed++; Console.WriteLine("✗ " + Msg.T("outdated.failed", ("name", p.Name))); continue; }
            if (latest.Length == 0) { Console.WriteLine("  " + Msg.T("outdated.noTags", ("name", p.Name))); continue; }
            var (have, upstream) = (p.Version is null ? null : ParseTag(p.Version), ParseTag(latest));
            if (have is null) Console.WriteLine("  " + Msg.T("outdated.noVersion", ("name", p.Name), ("latest", latest)));
            else if (upstream > have) { stale++; Console.WriteLine("  " + Msg.T("outdated.newer", ("name", p.Name), ("version", p.Version), ("latest", latest))); }
            else Console.WriteLine("  " + Msg.T("outdated.current", ("name", p.Name), ("version", p.Version)));
        }
        Console.WriteLine(Msg.T("outdated.summary", ("stale", stale), ("failed", failed)));
        var code = failed > 0 ? 1 : stale > 0 ? 2 : 0;
        // 모든 비교 대상이 최신임을 확인했으면 그 사실을 원본에 남긴다. release check는 이 기록으로 "닫기 전에 다시 확인했나"를 판정한다.
        if (code == 0 && only is null)
        {
            var current = Quality.Quality.LoadRoadmap().Current ?? "";
            Console.WriteLine("> write " + Matrix.Path + Msg.T("tool.checkedFor", ("field", "assessment.checkedFor"), ("value", current)));
            File.WriteAllText(Repo.P(Matrix.Path), WithCheckedFor(File.ReadAllText(Repo.P(Matrix.Path)).ReplaceLineEndings("\n"), current));
        }
        return code;
    }

    /// <summary>assessment.checkedFor 값을 넣거나 바꾼 원본 텍스트. 나머지 서식은 그대로 둔다(순수 함수).</summary>
    internal static string WithCheckedFor(string json, string milestone)
    {
        var line = $"    \"checkedFor\": \"{milestone}\"";
        if (CheckedForLine().IsMatch(json)) return CheckedForLine().Replace(json, line, 1);
        var at = json.IndexOf("\"assessment\": {", StringComparison.Ordinal);
        var end = json.IndexOf("\n  }", at, StringComparison.Ordinal);
        return json[..end] + ",\n" + line + json[end..];
    }

    [System.Text.RegularExpressions.GeneratedRegex("^    \"checkedFor\": \"[^\"]*\"", System.Text.RegularExpressions.RegexOptions.Multiline)]
    private static partial System.Text.RegularExpressions.Regex CheckedForLine();
}
