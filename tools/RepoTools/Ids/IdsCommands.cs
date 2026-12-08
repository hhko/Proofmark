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

    [GeneratedRegex(@"(?<![\w-])ADR draft-(?<s>[a-z0-9]+(?:-[a-z0-9]+)*)")]
    private static partial Regex DraftRef();

    /// <summary>규칙 줄의 근거 표시: (검사: `refs check` | 리뷰), (이유: ADR 0009 | 커밋 1196fa1).</summary>
    [GeneratedRegex(@"\((?<k>검사|이유): (?<v>[^()]+)\)")]
    private static partial Regex Annotation();

    [GeneratedRegex(@"^커밋 (?<h>[0-9a-f]{7,40})$")]
    private static partial Regex CommitItem();

    [GeneratedRegex(@"^`?ADR (?:\d{4}|draft-[a-z0-9-]+)`?$")]
    private static partial Regex AdrItem();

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

    sealed record Known(HashSet<string> Adrs, HashSet<string> Drafts, HashSet<string> Exps, Dictionary<string, string> Aliases, HashSet<string> Crits, HashSet<string> Milestones, HashSet<string> Customers, HashSet<string> Promises, HashSet<string> Tutorials);

    public static int Check(Args a)
    {
        a.Only();
        var problems = new List<string>();
        var adrs = CheckStructure(problems, out var known);
        CheckSnapshots(problems);
        CheckDecisionReasons(problems);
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
        foreach (var adr in adrs.Where(x => !x.IsDraft))
            if (File.ReadAllText(Repo.P(adr.Path)).ReplaceLineEndings("\n") is var t && Ids.WithBanner(t, Ids.Banner(adr, adrs)) != t)
                problems.Add($"{adr.Path}: 대체·보완 표시 구역이 관계와 다릅니다 (refs render)");
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        foreach (var d in adrs.Where(x => x.IsDraft)) Console.WriteLine($"! {d.Path}: 초안입니다. 병합 직전에 adr accept {d.Slug}로 번호를 받습니다.");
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
        var adrs = Ids.LoadAdrs(problems);
        var text = Ids.RenderDecisions(adrs);
        if (problems.Count > 0) throw new ToolException(string.Join(Environment.NewLine, problems));
        foreach (var adr in adrs.Where(x => !x.IsDraft))
        {
            var full = Repo.P(adr.Path);
            var old = File.ReadAllText(full).ReplaceLineEndings("\n");
            var updated = Ids.WithBanner(old, Ids.Banner(adr, adrs));
            if (updated == old) continue;
            Console.WriteLine("> write " + adr.Path + " (대체·보완 표시)");
            File.WriteAllText(full, updated);
        }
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

        // ADR: 번호 유일, 관계는 새 쪽에만(supersedes, amends)이고 대상은 병합된 다른 ADR. 동결 뒤에는 본문을 바꾸지 않는다.
        var adrs = Ids.LoadAdrs(problems);
        foreach (var g in adrs.Where(x => !x.IsDraft).GroupBy(x => x.Number).Where(g => g.Count() > 1))
            problems.Add($"ADR {g.Key}: 번호 중복 {string.Join(", ", g.Select(x => x.Path))} (번호는 병합 직전에 adr accept로 받습니다)");
        foreach (var g in adrs.GroupBy(x => x.Slug).Where(g => g.Count() > 1))
            problems.Add($"ADR slug 중복 '{g.Key}': {string.Join(", ", g.Select(x => x.Path))}");
        var numbers = adrs.Where(x => !x.IsDraft).Select(x => x.Number).ToHashSet(StringComparer.Ordinal);
        foreach (var adr in adrs)
            foreach (var x in adr.Supersedes.Concat(adr.Amends))
                if (!numbers.Contains(x) || x == adr.Number) problems.Add($"{adr.Path}: 관계 대상 ADR {x}이 없거나 자기 자신입니다(대상은 번호가 있는 ADR).");
        if (types.Types.FirstOrDefault(t => t.Id == "adr")?.FrozenAt is { } frozen) CheckFrozen(adrs, frozen, problems);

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
            adrs.Where(x => x.IsDraft).Select(x => x.Slug).ToHashSet(StringComparer.Ordinal),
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

    static readonly Dictionary<string, bool> Commits = new(StringComparer.Ordinal);

    static bool CommitExists(string hash)
    {
        if (!Commits.TryGetValue(hash, out var ok))
            Commits[hash] = ok = Proc.Capture("git", ["-C", Repo.Root, "cat-file", "-e", hash + "^{commit}"]).Item1 == 0;
        return ok;
    }

    /// <summary>
    /// 동결(item-types.json adr.frozenAt) 뒤에는 병합된 ADR의 본문을 바꾸지 않는다. 비교 기준은 동결 커밋의 파일, 그 뒤에 생긴 ADR은 처음 커밋된 판이다.
    /// 허용: 도구가 쓰는 대체·보완 구역, 새로 더한 정정 줄("> 정정(").
    /// </summary>
    static void CheckFrozen(List<Adr> adrs, string frozen, List<string> problems)
    {
        if (!CommitExists(frozen)) { problems.Add($"{Ids.ItemTypesPath}: adr.frozenAt 커밋 {frozen}이 저장소에 없습니다."); return; }
        static string Norm(string t) => string.Join("\n", Ids.StripBanner(t.ReplaceLineEndings("\n")).Split('\n').Where(l => !l.StartsWith(Ids.ErrataPrefix, StringComparison.Ordinal))).TrimEnd();
        foreach (var adr in adrs.Where(x => !x.IsDraft))
        {
            var (code, atFreeze, _) = Proc.Capture("git", ["-C", Repo.Root, "show", $"{frozen}:{adr.Path}"]);
            string? baseText = code == 0 ? atFreeze : null;
            if (baseText is null)
            {
                var (_, log, _) = Proc.Capture("git", ["-C", Repo.Root, "log", "--diff-filter=A", "--format=%H", "--", adr.Path]);
                var first = log.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
                if (first is null) continue; // 아직 커밋되지 않은 새 ADR
                baseText = Proc.Capture("git", ["-C", Repo.Root, "show", $"{first}:{adr.Path}"]).Item2;
            }
            if (Norm(baseText) != Norm(File.ReadAllText(Repo.P(adr.Path))))
                problems.Add($"{adr.Path}: 동결(커밋 {frozen}) 뒤 본문이 바뀌었습니다. 의미를 바꾸려면 새 ADR(supersedes, amends), 오탈자는 '{Ids.ErrataPrefix}날짜) …' 줄로 더합니다.");
        }
    }

    /// <summary>AGENTS.md의 "Decisions without an ADR" 항목마다 (이유: …)가 있어야 한다(ADR 0009). 값의 실재는 Inspect가 본다.</summary>
    static void CheckDecisionReasons(List<string> problems)
    {
        var lines = File.ReadAllLines(Repo.P("AGENTS.md"));
        var start = Array.FindIndex(lines, l => l.StartsWith("Decisions without an ADR", StringComparison.Ordinal));
        if (start < 0) { problems.Add("AGENTS.md: 'Decisions without an ADR' 목록이 없습니다."); return; }
        for (var i = start + 1; i < lines.Length && lines[i].StartsWith("- ", StringComparison.Ordinal); i++)
            if (!Annotation().Matches(lines[i]).Any(m => m.Groups["k"].Value == "이유"))
                problems.Add($"AGENTS.md:{i + 1}: ADR 없는 결정에는 줄 끝에 (이유: 커밋 <hash> | ADR NNNN)를 붙입니다.");
    }

    /// <summary>adr accept &lt;slug&gt;: 초안 draft-slug.md에 다음 번호를 주고, 저장소의 `ADR draft-&lt;slug&gt;` 참조를 `ADR NNNN`으로 바꾼다.</summary>
    public static int Accept(Args a)
    {
        a.Only("dry-run");
        var slug = a.Sub(1);
        if (slug.Length == 0) throw new ToolException("사용법: adr accept <slug>");
        var problems = new List<string>();
        var adrs = Ids.LoadAdrs(problems);
        var draft = adrs.FirstOrDefault(x => x.IsDraft && x.Slug == slug) ?? throw new ToolException($"초안 {Ids.AdrDir}/draft-{slug}.md가 없습니다.");
        var number = ((adrs.Where(x => !x.IsDraft).Select(x => int.Parse(x.Number, System.Globalization.CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max()) + 1).ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
        var target = $"{Ids.AdrDir}/{number}-{slug}.md";
        Console.WriteLine($"> {draft.Path} → {target}");
        var from = "ADR draft-" + slug;
        var files = ScanFiles().Where(f => File.ReadAllText(Repo.P(f)).Contains(from, StringComparison.Ordinal)).ToList();
        foreach (var f in files) Console.WriteLine($"> fix {f} ({from} → ADR {number})");
        if (a.Has("dry-run")) return 0;
        var tracked = Proc.Capture("git", ["-C", Repo.Root, "ls-files", "--error-unmatch", draft.Path]).Item1 == 0;
        if (tracked) { if (Proc.Capture("git", ["-C", Repo.Root, "mv", draft.Path, target]).Item1 != 0) throw new ToolException("git mv 실패"); }
        else File.Move(Repo.P(draft.Path), Repo.P(target));
        foreach (var f in files.Select(f => f == draft.Path ? target : f))
        {
            var full = Repo.P(f);
            File.WriteAllText(full, DraftRef().Replace(File.ReadAllText(full), m => m.Groups["s"].Value == slug ? "ADR " + number : m.Value));
        }
        Console.WriteLine($"adr accept: ADR {number}. 이어서 refs render, doctor를 돌립니다.");
        return 0;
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
        foreach (Match m in DraftRef().Matches(fixedLine))
            if (!known.Drafts.Contains(m.Groups["s"].Value)) problems.Add($"없는 ADR 초안 '{m.Value}'");
        foreach (Match m in Annotation().Matches(fixedLine))
            foreach (var item in m.Groups["v"].Value.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (item.Contains('<') || item.Contains('…') || item.Contains("NNNN", StringComparison.Ordinal)) continue; // 형식 설명의 자리표시자
                if (m.Groups["k"].Value == "검사")
                {
                    if (item != "리뷰" && !Cli.Checks.Contains(item.Trim('`'))) problems.Add($"검사 '{item}'는 리뷰 또는 검사 명령({string.Join(", ", Cli.Checks)})이어야 합니다");
                }
                else if (CommitItem().Match(item) is { Success: true } c) { if (!CommitExists(c.Groups["h"].Value)) problems.Add($"이유의 커밋 {c.Groups["h"].Value}이 저장소에 없습니다"); }
                else if (!AdrItem().IsMatch(item)) problems.Add($"이유 '{item}'는 `ADR NNNN` 또는 '커밋 <hash>'여야 합니다");
            }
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
