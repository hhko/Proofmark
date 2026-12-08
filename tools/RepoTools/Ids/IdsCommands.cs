using System.Text.RegularExpressions;
using RepoTools.Core;
using ExperimentsData = RepoTools.Experiments.Experiments;
using GlossaryData = RepoTools.Glossary.Glossary;
using LayoutData = RepoTools.Layout.Layout;
using QualityData = RepoTools.Quality.Quality;

namespace RepoTools.Ids;

/// <summary>
/// 항목 식별자와 참조 검사(ADR 0008).
/// 등록부(item-types.json), ADR 머리말, 그리고 문서와 원본 JSON 안의 참조를 본다:
/// 백틱 안의 `exp:이름`, `crit:이름`, `ms:이름`, `cust:이름`과 `ADR NNNN`이 실재하는가,
/// 옛 이름(별칭)이나 ADR 경로를 쓰지 않았는가. 옛 이름과 경로는 refs fix가 정식 표기로 고친다.
/// </summary>
internal static partial class IdsCommands
{
    [GeneratedRegex(@"`(?<t>exp|crit|ms|cust|promise|tut):(?<n>[^`\s]+)`")]
    private static partial Regex TypedRef();

    [GeneratedRegex(@"^\d\. \*\*(?<name>.+?)\*\*")]
    private static partial Regex ReadmePromise();

    [GeneratedRegex(@"^[a-z0-9][a-z0-9.-]*$")]
    private static partial Regex ItemName();

    [GeneratedRegex(@"(?<![`\w])(?<t>exp|crit|ms|cust|promise|tut):[a-z0-9]")]
    private static partial Regex BareTypedRef();

    [GeneratedRegex(@"(?<![\w-])ADR (?<n>\d{4})(?!\d)")]
    private static partial Regex AdrRef();

    [GeneratedRegex(@"`?(?<![\w/-])(?:src/[a-z]+/)?ssot/adr/(?<n>\d{4})(?:-[a-z0-9-]+)?(?:\.md)?`?")]
    private static partial Regex AdrPath();

    /// <summary>refs check가 읽는 파일: 용어집 검사 범위(문서와 코드)에 원본 JSON을 더한 것. 범위는 용어집과 하나로 공유한다.</summary>
    static readonly string[] ExtraInclude = ["ssot/*.json", "**/experiment.json"];

    [GeneratedRegex(@"^> 스냅숏\((?<date>\d{4}-\d{2}-\d{2}), 커밋 (?<commit>[0-9a-f]{7,40}) 기준\)")]
    private static partial Regex SnapshotLine();

    /// <summary>연구 문서는 날짜 있는 스냅숏이다(규칙 원천이 아니므로 참조·용어 검사에서 뺀다). 대신 첫 줄들에 기준 날짜와 실재하는 커밋을 적어야 한다.</summary>
    static readonly string[] SnapshotRoots = ["docs/research", "src/*/docs/research"];

    static void CheckSnapshots(List<string> problems)
    {
        foreach (var dir in SnapshotRoots.SelectMany(RepoTools.Layout.Layout.Expand))
            foreach (var f in Directory.EnumerateFiles(Repo.P(dir), "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                var rel = Repo.Rel(f);
                var m = File.ReadLines(f).Take(10).Select(l => SnapshotLine().Match(l)).FirstOrDefault(x => x.Success);
                if (m is null) { problems.Add($"{rel}: 연구 문서 머리에 '> 스냅숏(YYYY-MM-DD, 커밋 <hash> 기준)' 줄이 없습니다."); continue; }
                if (Proc.Capture("git", ["-C", Repo.Root, "cat-file", "-e", m.Groups["commit"].Value + "^{commit}"]).Item1 != 0)
                    problems.Add($"{rel}: 스냅숏 커밋 {m.Groups["commit"].Value}이 저장소에 없습니다.");
            }
    }

    sealed record Known(HashSet<string> Adrs, HashSet<string> Exps, Dictionary<string, string> Aliases, HashSet<string> Crits, HashSet<string> Milestones, HashSet<string> Customers, HashSet<string> Promises, HashSet<string> Tutorials);

    public static int Check(Args a)
    {
        a.Only();
        var problems = new List<string>();
        var adrs = CheckStructure(problems, out var known);
        CheckSnapshots(problems);
        var files = ScanFiles();
        foreach (var path in files)
        {
            var lines = File.ReadAllLines(Repo.P(path));
            for (var i = 0; i < lines.Length; i++)
                foreach (var p in Inspect(path, lines[i], known, out _))
                    problems.Add($"{path}:{i + 1}: {p}");
        }
        var rendered = Repo.P(Ids.DecisionsPath);
        if (!File.Exists(rendered) || File.ReadAllText(rendered).ReplaceLineEndings("\n") != Ids.RenderDecisions(adrs))
            problems.Add($"{Ids.DecisionsPath}: ADR 머리말과 다릅니다 (refs render)");
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        Console.WriteLine(problems.Count == 0
            ? $"refs: 모두 정상 (ADR {adrs.Count}개, 실험 {known.Exps.Count}개, 기준 {known.Crits.Count}개, 파일 {files.Count}개 검사)"
            : $"refs: 문제 {problems.Count}건 (옛 이름과 ADR 경로는 refs fix, 일부러 인용하면 그 줄에 {Ids.IgnoreMarker})");
        return problems.Count == 0 ? 0 : 1;
    }

    /// <summary>옛 이름(별칭)과 ADR 경로를 정식 표기로 바꾼다. 없는 항목을 가리키는 참조는 고치지 않는다(사람이 판단).</summary>
    public static int Fix(Args a)
    {
        a.Only("dry-run");
        var structure = new List<string>();
        CheckStructure(structure, out var known);
        if (structure.Count > 0)
            throw new ToolException("구조 문제를 먼저 고칩니다(refs check):" + Environment.NewLine + string.Join(Environment.NewLine, structure));
        var changed = 0;
        foreach (var path in ScanFiles())
        {
            var full = Repo.P(path);
            var text = File.ReadAllText(full);
            var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var lines = text.ReplaceLineEndings("\n").Split('\n');
            var edits = 0;
            for (var i = 0; i < lines.Length; i++)
            {
                Inspect(path, lines[i], known, out var fixedLine);
                if (fixedLine != lines[i]) { lines[i] = fixedLine; edits++; }
            }
            if (edits == 0) continue;
            changed++;
            Console.WriteLine($"> fix {path} ({edits}줄)");
            if (!a.Has("dry-run")) File.WriteAllText(full, string.Join(newline, lines));
        }
        Console.WriteLine($"refs fix: 파일 {changed}개");
        return 0;
    }

    public static int Render(Args a)
    {
        a.Only("dry-run");
        Console.WriteLine("> write " + Ids.DecisionsPath);
        if (a.Has("dry-run")) return 0;
        var problems = new List<string>();
        var text = Ids.RenderDecisions(Ids.LoadAdrs(problems));
        if (problems.Count > 0) throw new ToolException(string.Join(Environment.NewLine, problems));
        Directory.CreateDirectory(Path.GetDirectoryName(Repo.P(Ids.DecisionsPath))!);
        File.WriteAllText(Repo.P(Ids.DecisionsPath), text);
        return 0;
    }

    /// <summary>등록부, ADR 머리말, 식별자 유일성을 검사하고 참조 검사에 쓸 항목 집합을 만든다.</summary>
    static List<Adr> CheckStructure(List<string> problems, out Known known)
    {
        // 등록부: 유형 id 유일, 부류, 용어집 용어, layout.json 항목(경로를 다시 적지 않고 가리키기만 한다)
        var types = Ids.LoadItemTypes();
        var terms = GlossaryData.Load().Terms.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var layoutPaths = LayoutData.Load().Entries.Select(e => e.Path).ToHashSet(StringComparer.Ordinal);
        foreach (var g in types.Types.GroupBy(t => t.Id).Where(g => g.Count() > 1)) problems.Add($"{Ids.ItemTypesPath}: 유형 id 중복 '{g.Key}'");
        foreach (var t in types.Types)
        {
            if (!Ids.Classes.Contains(t.Class)) problems.Add($"{Ids.ItemTypesPath}: {t.Id}의 class는 {string.Join(", ", Ids.Classes)} 중 하나");
            if (t.Term is { } term && !terms.Contains(term)) problems.Add($"{Ids.ItemTypesPath}: {t.Id}의 term '{term}'이 용어집에 없습니다.");
            foreach (var l in t.Layout.Where(l => !layoutPaths.Contains(l))) problems.Add($"{Ids.ItemTypesPath}: {t.Id}의 layout '{l}'이 ssot/layout.json 항목이 아닙니다.");
        }

        // ADR: 번호는 위치(전역, 컴포넌트)와 무관하게 유일. 머리말의 상태, 주제, 관계 대상.
        var adrs = Ids.LoadAdrs(problems);
        foreach (var g in adrs.GroupBy(x => x.Number).Where(g => g.Count() > 1))
            problems.Add($"ADR {g.Key}: 번호 중복 {string.Join(", ", g.Select(x => x.Path))} (번호는 병합 직전에 받습니다)");
        var numbers = adrs.Select(x => x.Number).ToHashSet(StringComparer.Ordinal);
        foreach (var adr in adrs)
        {
            void P(string m) => problems.Add($"{adr.Path}: {m}");
            if (adr.Status is null || !Ids.AdrStatuses.Contains(adr.Status)) P($"status는 {string.Join(", ", Ids.AdrStatuses)} 중 하나");
            if (adr.Topics.Count == 0 || adr.Topics.Any(t => !ExperimentsData.Slug().IsMatch(t))) P("topics에 주제 slug가 하나 이상 필요합니다.");
            foreach (var x in adr.SupersededBy.Concat(adr.AmendedBy))
                if (!numbers.Contains(x) || x == adr.Number) P($"관계 대상 ADR {x}이 없거나 자기 자신입니다.");
            if (adr.SupersededBy.Count > 0 != (adr.Status == "superseded")) P("superseded-by가 있으면 status는 superseded이고, 그 반대도 같습니다.");
        }

        // 실험(별칭 포함), 기준, 마일스톤, 고객. 실험 자체의 규칙은 experiments check가 본다.
        var exps = ExperimentsData.LoadAll([]);
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        var expIds = exps.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var e in exps)
            foreach (var al in e.Aliases ?? [])
            {
                // 별칭이 다른 식별자나 별칭과 겹치면 옛 이름을 고칠 대상이 모호하므로 쓰지 않는다(experiments check가 중복을 보고).
                if (expIds.Contains(al) || aliases.ContainsKey(al)) { problems.Add($"실험 별칭 '{al}'이 다른 식별자·별칭과 겹칩니다."); continue; }
                aliases[al] = e.Id;
            }
        var roadmap = QualityData.LoadRoadmap();
        known = new Known(
            numbers,
            exps.Select(e => e.Id).ToHashSet(StringComparer.Ordinal),
            aliases,
            QualityData.LoadCriteria().Criteria.Select(c => c.Id).ToHashSet(StringComparer.Ordinal),
            roadmap.Milestones.Select(m => m.Id).ToHashSet(StringComparer.Ordinal),
            roadmap.Customers.Select(c => c.Id).ToHashSet(StringComparer.Ordinal),
            roadmap.Promises.Select(p => p.Id).ToHashSet(StringComparer.Ordinal),
            roadmap.Milestones.Where(m => m.Tutorial is not null).Select(m => m.Tutorial!.Id).ToHashSet(StringComparer.Ordinal));

        // 약속: 문장은 README가 소유하고 식별자는 roadmap.json이 소유한다. 이름과 순서가 같아야 한다.
        var readme = File.ReadAllLines(Repo.P("README.md")).SkipWhile(l => l != "## 세 가지 약속").Skip(1).TakeWhile(l => !l.StartsWith("## ", StringComparison.Ordinal))
            .Select(l => ReadmePromise().Match(l)).Where(m => m.Success).Select(m => m.Groups["name"].Value.TrimEnd('.')).ToList();
        var names = roadmap.Promises.Select(p => p.Name).ToList();
        if (!readme.SequenceEqual(names))
            problems.Add($"README.md '세 가지 약속'({string.Join(" / ", readme)})과 roadmap.json promises({string.Join(" / ", names)})의 이름·순서가 다릅니다.");
        return adrs;
    }

    static List<string> ScanFiles()
    {
        var scope = GlossaryData.Load().Scope;
        var include = scope.Include.Concat(ExtraInclude).Select(GlossaryData.Glob).ToList();
        var exclude = (scope.Exclude ?? []).Select(GlossaryData.Glob).ToList();
        var (code, output, err) = Proc.Capture("git", ["-C", Repo.Root, "ls-files", "--cached", "--others", "--exclude-standard"]);
        if (code != 0) throw new ToolException("git ls-files 실패: " + err.Trim());
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => include.Any(g => g.IsMatch(p)) && !exclude.Any(g => g.IsMatch(p)) && File.Exists(Repo.P(p)))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>한 줄의 참조 문제를 찾고, 고칠 수 있는 것(옛 이름, ADR 경로)을 고친 줄을 함께 돌려준다.</summary>
    static List<string> Inspect(string path, string line, Known known, out string fixedLine)
    {
        fixedLine = line;
        var problems = new List<string>();
        if (line.Contains(Ids.IgnoreMarker, StringComparison.Ordinal)) return problems;

        // 옛 이름: 바꿀 수 없는 기록(커밋 메시지)을 위해 experiment.json의 aliases에만 남긴다.
        if (!path.EndsWith("experiment.json", StringComparison.Ordinal))
            foreach (var (alias, id) in known.Aliases)
            {
                var rx = new Regex($@"`?(?<![\w-]){Regex.Escape(alias)}(?![\w-])`?");
                if (!rx.IsMatch(fixedLine)) continue;
                problems.Add($"옛 이름 '{alias}' → `exp:{id}`");
                fixedLine = rx.Replace(fixedLine, $"`exp:{id}`");
            }

        // ADR 경로: 손으로 쓰는 문서와 원본에서는 `ADR NNNN`으로 부른다(경로 링크는 생성 문서만).
        foreach (Match m in AdrPath().Matches(fixedLine))
            problems.Add($"ADR 경로 '{m.Value.Trim('`')}' → `ADR {m.Groups["n"].Value}`");
        fixedLine = AdrPath().Replace(fixedLine, m => $"`ADR {m.Groups["n"].Value}`");

        foreach (Match m in AdrRef().Matches(fixedLine))
            if (!known.Adrs.Contains(m.Groups["n"].Value)) problems.Add($"없는 ADR '{m.Value}'");
        foreach (Match m in TypedRef().Matches(fixedLine))
        {
            var (t, n) = (m.Groups["t"].Value, m.Groups["n"].Value);
            if (!ItemName().IsMatch(n)) continue; // 자리표시자(`exp:<slug>`, 코드의 `{id}`, `이름`)는 규칙 설명이지 참조가 아니다
            var set = t switch { "exp" => known.Exps, "crit" => known.Crits, "ms" => known.Milestones, "promise" => known.Promises, "tut" => known.Tutorials, _ => known.Customers };
            if (!set.Contains(n)) problems.Add($"없는 항목 '{m.Value}'");
        }
        foreach (Match m in BareTypedRef().Matches(fixedLine))
            problems.Add($"참조 '{m.Groups["t"].Value}:…'는 백틱으로 감쌉니다");
        return problems;
    }
}
