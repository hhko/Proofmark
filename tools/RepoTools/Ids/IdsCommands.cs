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
    [GeneratedRegex(@"`(?<t>exp|crit|ms|cust|promise|tut|rel):(?<n>[^`\s]+)`")]
    private static partial Regex TypedRef();

    [GeneratedRegex(@"^\d\. \*\*(?<name>.+?)\*\*")]
    private static partial Regex ReadmePromise();

    [GeneratedRegex(@"^[a-z0-9][a-z0-9.-]*$")]
    private static partial Regex ItemName();

    [GeneratedRegex(@"(?<![`\w])(?<t>exp|crit|ms|cust|promise|tut|rel):[a-z0-9]")]
    private static partial Regex BareTypedRef();

    [GeneratedRegex(@"(?<![\w-])ADR (?<n>\d{4})(?!\d)")]
    private static partial Regex AdrRef();

    [GeneratedRegex(@"(?<![\w-])ADR draft-(?<s>[a-z0-9]+(?:-[a-z0-9]+)*)")]
    private static partial Regex DraftRef();

    /// <summary>규칙 줄의 근거 표시: (검사: `refs check` | 리뷰), (이유: ADR 0009 | 커밋 4c55079).</summary>
    [GeneratedRegex(DocSyntax.AnnotationPattern)]
    private static partial Regex Annotation();

    [GeneratedRegex(@"(?<![\w`-])req~[^\s`]*|`req~[^`]*`")]
    private static partial Regex ReqRef();

    [GeneratedRegex(@"^`req~[a-z0-9]+(?:-[a-z0-9]+)*~[1-9]\d*`$")]
    private static partial Regex ReqForm();

    [GeneratedRegex(DocSyntax.CommitItemPattern)]
    private static partial Regex CommitItem();

    [GeneratedRegex(@"^`?ADR (?:\d{4}|draft-[a-z0-9-]+)`?$")]
    private static partial Regex AdrItem();

    [GeneratedRegex(@"`?(?<![\w/-])(?:src/[a-z]+/)?ssot/adr/(?<n>\d{4})(?:-[a-z0-9-]+)?(?:\.md)?`?")]
    private static partial Regex AdrPath();

    /// <summary>refs check가 읽는 파일: 용어집 검사 범위(문서와 코드)에 원본 JSON을 더한 것. 범위는 용어집과 하나로 공유한다.</summary>
    static readonly string[] ExtraInclude = ["ssot/*.json", "**/experiment.json"];

    [GeneratedRegex(DocSyntax.SnapshotPattern)]
    private static partial Regex SnapshotLine();

    /// <summary>연구 문서는 날짜 있는 스냅숏이다(규칙 원천이 아니므로 참조·용어 검사에서 뺀다). 대신 첫 줄들에 기준 날짜와 실재하는 커밋을 적어야 한다.</summary>
    static readonly string[] SnapshotRoots = ["docs/research", "src/*/docs/research"];

    static void CheckSnapshots(List<string> problems)
    {
        List<string> docs = [];
        foreach (var dir in SnapshotRoots.SelectMany(RepoTools.Layout.Layout.Expand))
            foreach (var f in Directory.EnumerateFiles(Repo.P(dir), "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                docs.Add(Repo.Rel(f));
                problems.AddRange(SnapshotProblems(Repo.Rel(f), File.ReadLines(f).Take(10), CommitExists));
            }
        CheckResearchFrozen(docs, problems);
    }

    /// <summary>연구 문서 하나의 스냅숏 줄 검사(순수 함수, selftest가 쓴다).</summary>
    internal static IEnumerable<string> SnapshotProblems(string rel, IEnumerable<string> head, Func<string, bool> commitExists)
    {
        var m = head.Select(l => SnapshotLine().Match(l)).FirstOrDefault(x => x.Success);
        if (m is null) yield return Rules.Tag(Rules.Snapshot, Msg.T("snapshot.missing", ("rel", rel)));
        else if (!commitExists(m.Groups["commit"].Value)) yield return Rules.Tag(Rules.Snapshot, Msg.T("snapshot.commitMissing", ("rel", rel), ("p", m.Groups["commit"].Value)));
    }

    internal sealed record Known(HashSet<string> Adrs, HashSet<string> Drafts, HashSet<string> Exps, Dictionary<string, string> Aliases, HashSet<string> Crits, HashSet<string> Milestones, HashSet<string> Customers, HashSet<string> Promises, HashSet<string> Tutorials, HashSet<string> Releases, Func<string, bool> CommitExists)
    {
        public static Known Empty => new([], [], [], [], [], [], [], [], [], [], _ => false);
    }

    public static int Check(Args a)
    {
        a.Only();
        List<string> problems = [];
        var adrs = CheckStructure(problems, out var known);
        CheckSnapshots(problems);
        problems.AddRange(DecisionReasonProblems(File.ReadAllLines(Repo.P("AGENTS.md"))));
        problems.AddRange(DraftReasonProblems(Rules.All.Select(r => ("Rules.cs " + r.Key, r.Reason)).Concat(File.ReadAllLines(Repo.P("AGENTS.md")).Select((l, i) => ($"AGENTS.md:{i + 1}", l)))));
        var milestones = MilestoneIds();
        foreach (var path in ProsePaths(adrs))
            problems.AddRange(MilestoneProseProblems(path, File.ReadAllLines(Repo.P(path)), milestones));
        var code = Links.Tracked.Where(f => f.EndsWith(".cs", StringComparison.Ordinal) && !f.StartsWith("reference/", StringComparison.Ordinal) && !f.StartsWith("tools/RepoTools", StringComparison.Ordinal))
            .Select(f => (f, File.ReadAllText(Repo.P(f))));
        var codeFiles = code.ToList();
        problems.AddRange(CopyleftEvidenceProblems(codeFiles, p => File.Exists(Repo.P(p)) ? File.ReadAllText(Repo.P(p)) : null));
        problems.AddRange(PermissiveEvidenceProblems(codeFiles, File.Exists(Repo.P(NoticesPath)) ? File.ReadAllText(Repo.P(NoticesPath)) : null));
        problems.AddRange(AdrSectionProblems(adrs.Where(x => x.IsDraft).Select(x => (x.Path, File.ReadAllText(Repo.P(x.Path))))));
        var files = ScanFiles();
        foreach (var path in files)
        {
            var lines = File.ReadAllLines(Repo.P(path));
            var fenced = FencedLines(lines);
            for (var i = 0; i < lines.Length; i++)
                foreach (var p in Inspect(path, lines[i], known, out _, fenced[i]))
                    problems.Add($"{path}:{i + 1}: {p}");
            if (path.EndsWith(".md", StringComparison.Ordinal))
                problems.AddRange(Links.Problems(path, lines, Links.Tracked, out _));
        }
        var rendered = Repo.P(Ids.DecisionsPath);
        if (!File.Exists(rendered) || File.ReadAllText(rendered).ReplaceLineEndings("\n") != Ids.RenderDecisions(adrs, Ids.LoadAdrScopes()))
            problems.Add(Rules.Tag(Rules.AdrRelation, Msg.T("refs.decisionsStale", ("decisionsPath", Ids.DecisionsPath))));
        foreach (var adr in adrs.Where(x => !x.IsDraft))
            if (File.ReadAllText(Repo.P(adr.Path)).ReplaceLineEndings("\n") is var t && Ids.WithBanner(t, Ids.Banner(adr, adrs, t, milestones)) != t)
                problems.Add(Rules.Tag(Rules.AdrRelation, Msg.T("refs.bannerStale", ("adrPath", adr.Path))));
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        // 안내는 초안의 범주가 고른 수락 사건에서 만든다. 범주 이름을 문구에 다시 적지 않는다(ADR 0019).
        var accepts = Ids.LoadAdrScopes().GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().Accept, StringComparer.Ordinal);
        foreach (var d in adrs.Where(x => x.IsDraft))
        {
            var key = accepts.GetValueOrDefault(d.Scope) switch
            {
                Ids.EvidenceClose => "refs.draftEvidenceClose",
                Ids.FirstEnforcement => "refs.draftFirstEnforcement",
                _ => "refs.draftUnknown",
            };
            Console.WriteLine(Msg.T(key, ("dPath", d.Path), ("slug", d.Slug), ("scope", d.Scope)));
        }
        Console.WriteLine(problems.Count == 0
            ? Msg.T("refs.ok", ("adrsCount", adrs.Count), ("expsCount", known.Exps.Count), ("critsCount", known.Crits.Count), ("filesCount", files.Count))
            : Msg.T("refs.problems", ("problemsCount", problems.Count), ("ignoreMarker", Ids.IgnoreMarker)));
        return problems.Count == 0 ? 0 : 1;
    }

    /// <summary>옛 이름(별칭)과 ADR 경로를 정식 표기로 바꾼다. 없는 항목을 가리키는 참조는 고치지 않는다(사람이 판단).</summary>
    public static int Fix(Args a)
    {
        a.Only("dry-run");
        List<string> structure = [];
        CheckStructure(structure, out var known);
        if (structure.Count > 0)
            throw new ToolException(Msg.T("refs.fixStructureFirst") + Environment.NewLine + string.Join(Environment.NewLine, structure));
        var changed = 0;
        foreach (var path in ScanFiles())
        {
            var full = Repo.P(path);
            var text = File.ReadAllText(full);
            var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var lines = text.ReplaceLineEndings("\n").Split('\n');
            var edits = 0;
            var fenced = FencedLines(lines);
            for (var i = 0; i < lines.Length; i++)
            {
                Inspect(path, lines[i], known, out var fixedLine, fenced[i]);
                if (fixedLine != lines[i]) { lines[i] = fixedLine; edits++; }
            }
            if (path.EndsWith(".md", StringComparison.Ordinal))
            {
                Links.Problems(path, lines, Links.Tracked, out var linked);
                edits += linked.Where((l, i) => l != lines[i]).Count();
                lines = linked;
            }
            if (edits == 0) continue;
            changed++;
            Console.WriteLine(Msg.T("refs.fixFile", ("path", path), ("edits", edits)));
            if (!a.Has("dry-run")) File.WriteAllText(full, string.Join(newline, lines));
        }
        Console.WriteLine(Msg.T("refs.fixSummary", ("changed", changed)));
        return 0;
    }

    public static int Render(Args a)
    {
        a.Only("dry-run");
        Console.WriteLine("> write " + Ids.DecisionsPath);
        if (a.Has("dry-run")) return 0;
        List<string> problems = [];
        var adrs = Ids.LoadAdrs(problems);
        var text = Ids.RenderDecisions(adrs, Ids.LoadAdrScopes());
        if (problems.Count > 0) throw new ToolException(string.Join(Environment.NewLine, problems));
        foreach (var adr in adrs.Where(x => !x.IsDraft))
        {
            var full = Repo.P(adr.Path);
            var old = File.ReadAllText(full).ReplaceLineEndings("\n");
            var updated = Ids.WithBanner(old, Ids.Banner(adr, adrs, old, MilestoneIds()));
            if (updated == old) continue;
            Console.WriteLine("> write " + adr.Path + Msg.T("refs.bannerWritten"));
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
        foreach (var g in types.Types.GroupBy(t => t.Id).Where(g => g.Count() > 1)) problems.Add(Msg.T("types.duplicate", ("itemTypesPath", Ids.ItemTypesPath), ("gKey", g.Key)));
        foreach (var t in types.Types)
        {
            if (!Ids.Classes.Contains(t.Class)) problems.Add(Msg.T("types.class", ("itemTypesPath", Ids.ItemTypesPath), ("tId", t.Id), ("p", string.Join(", ", Ids.Classes))));
            if (t.Term is { } term && !terms.Contains(term)) problems.Add(Msg.T("types.term", ("itemTypesPath", Ids.ItemTypesPath), ("tId", t.Id), ("term", term)));
            foreach (var l in t.Layout.Where(l => !layoutPaths.Contains(l))) problems.Add(Msg.T("types.layout", ("itemTypesPath", Ids.ItemTypesPath), ("tId", t.Id), ("l", l)));
        }

        // ADR: 번호 유일, 관계는 새 쪽에만(supersedes, amends)이고 대상은 병합된 다른 ADR. 동결 뒤에는 본문을 바꾸지 않는다.
        var adrs = Ids.LoadAdrs(problems);
        problems.AddRange(AdrRelationProblems(adrs));
        var (evMatrix, evCriteria) = (Matrix.Matrix.Load(), QualityData.LoadCriteria());
        problems.AddRange(ScopeProblems(adrs, Ids.LoadAdrScopes(), BundledAdrs(), e => Matrix.Plan.EvidenceMilestone(e, evMatrix, evCriteria)));
        var numbers = adrs.Where(x => !x.IsDraft).Select(x => x.Number).ToHashSet(StringComparer.Ordinal);
        CheckFrozen(adrs, problems);

        // 실험(별칭 포함), 기준, 마일스톤, 고객. 실험 자체의 규칙은 experiments check가 본다.
        var exps = ExperimentsData.LoadAll([]);
        Dictionary<string, string> aliases = [with(StringComparer.Ordinal)];
        var expIds = exps.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var e in exps)
            foreach (var al in e.Aliases ?? [])
            {
                // 별칭이 다른 식별자나 별칭과 겹치면 옛 이름을 고칠 대상이 모호하므로 쓰지 않는다(experiments check가 중복을 보고).
                if (expIds.Contains(al) || aliases.ContainsKey(al)) { problems.Add(Msg.T("refs.aliasClash", ("al", al))); continue; }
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
            roadmap.Milestones.Where(m => m.Tutorial is not null).Select(m => m.Tutorial!.Id).ToHashSet(StringComparer.Ordinal),
            ReleaseVersions(Directory.Exists(Repo.P("releases")) ? Directory.EnumerateFiles(Repo.P("releases"), "*.json", SearchOption.AllDirectories).Select(Repo.Rel) : []),
            CommitExists);

        // 약속: 문장은 README가 소유하고 식별자는 roadmap.json이 소유한다. 이름과 순서가 같아야 한다.
        var readme = File.ReadAllLines(Repo.P("README.md")).SkipWhile(l => l != DocSyntax.PromisesHeading).Skip(1).TakeWhile(l => !l.StartsWith("## ", StringComparison.Ordinal))
            .Select(l => ReadmePromise().Match(l)).Where(m => m.Success).Select(m => m.Groups["name"].Value.TrimEnd('.')).ToList();
        var names = roadmap.Promises.Select(p => p.Name).ToList();
        if (!readme.SequenceEqual(names))
            problems.Add(Msg.T("refs.promiseMismatch", ("p", string.Join(" / ", readme)), ("p2", string.Join(" / ", names))));
        return adrs;
    }

    /// <summary>출시한 버전(순수 함수): releases/&lt;버전&gt;/metrics.json이 있는 폴더의 이름. 노트만 있는 폴더는 아직 출시가 아니다.</summary>
    internal static HashSet<string> ReleaseVersions(IEnumerable<string> files) =>
        files.Select(f => f.Split('/')).Where(p => p is ["releases", _, "metrics.json"]).Select(p => p[1]).ToHashSet(StringComparer.Ordinal);

    static readonly Dictionary<string, bool> Commits = [with(StringComparer.Ordinal)];

    internal static bool CommitExists(string hash)
    {
        if (!Commits.TryGetValue(hash, out var ok))
            // 이 머신에 있는 것으로는 부족하다. 브랜치를 지우면 사라지는 커밋을 가리키지 않도록, HEAD의 역사에서 닿아야 한다(ADR 0019).
            Commits[hash] = ok = Proc.Capture("git", ["-C", Repo.Root, "cat-file", "-e", hash + "^{commit}"]).Item1 == 0
                && Proc.Capture("git", ["-C", Repo.Root, "merge-base", "--is-ancestor", hash, "HEAD"]).Item1 == 0;
        return ok;
    }

    /// <summary>
    /// 수락한 ADR은 수락 커밋부터 동결된다(손으로 적는 동결 시점 없음, git에서 계산). 비교 기준은 수락 커밋의 판이다.
    /// 허용: 도구가 쓰는 대체·보완 구역, 새로 더한 정정 줄("> 정정(").
    /// </summary>
    /// <summary>
    /// 첫 원격 push(ADR 0009의 동결 시점). 이미 일어난 사건이라 상수다. 그 전에 수락한 ADR은 이 커밋의 판이 기준이고,
    /// 그 뒤에 수락한 ADR은 수락 커밋의 판이 기준이다. 손으로 채울 필드가 없으므로 동결이 조용히 꺼질 수 없다.
    /// </summary>
    public const string FreezeStart = "a015133";

    /// <summary>계획 사실(기능과 마일스톤의 짝)을 적으면 안 되는 사람 문서: 동결될 초안 ADR, 안내 문서, 지도와 규칙 문서.</summary>
    static IEnumerable<string> ProsePaths(List<Adr> adrs) =>
        adrs.Where(x => x.IsDraft).Select(x => x.Path).Concat(Links.Guides).Concat(["ssot/roadmap.md", "ssot/README.md", "AGENTS.md"]).Distinct().Where(p => File.Exists(Repo.P(p)));

    /// <summary>
    /// 사람이 쓴 문장의 마일스톤 번호. 마일스톤의 내용은 계획 연결에서 계산되므로 번호를 산문에 적으면 다시 나눌 때 조용히 낡는다.
    /// 생성 구역과 코드 블록은 보지 않는다. 버전 표기(`v1.0.0`)는 마일스톤이 아니라 출시 버전이다(순수 함수).
    /// </summary>
    internal static IEnumerable<string> MilestoneProseProblems(string path, string[] lines, IReadOnlySet<string> milestones)
    {
        var generated = false;
        var fence = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var l = lines[i];
            if (l.TrimStart().StartsWith("```", StringComparison.Ordinal)) { fence = !fence; continue; }
            if (l.Contains("<!-- generated:", StringComparison.Ordinal)) { generated = true; continue; }
            if (l.Contains("<!-- /generated:", StringComparison.Ordinal)) { generated = false; continue; }
            if (fence || generated) continue;
            foreach (var m in Ids.MilestoneMentions(l, milestones).Distinct())
                yield return Rules.Tag(Rules.MilestoneProse, Msg.T("refs.milestoneProse", ("path", path), ("line", i + 1), ("m", m)));
        }
    }

    /// <summary>copyleft 비교 기록의 파일 이름: 코드 파일과 같은 폴더의 &lt;이름&gt;.similarity.md.</summary>
    public static string SimilarityPath(string codePath) => codePath[..codePath.LastIndexOf('.')] + ".similarity.md";

    /// <summary>
    /// copyleft 참조 소스(reference/copyleft/)를 인용한 코드에는 옆에 비교 기록이 있어야 한다. 기록에는 비교한 사람(리뷰어: 사람 이름 또는 에이전트와 모델)과
    /// 비교한 원본 커밋(원본: 40자 또는 7자 이상 해시)이 있다. 비교의 내용 판단은 리뷰가 하고, 기록이 있는지만 기계가 본다(순수 함수).
    /// </summary>
    internal static IEnumerable<string> CopyleftEvidenceProblems(IEnumerable<(string Path, string Text)> code, Func<string, string?> read)
    {
        foreach (var (path, text) in code.Where(c => c.Text.Contains("reference/copyleft/", StringComparison.Ordinal)))
        {
            var record = SimilarityPath(path);
            var body = read(record);
            if (body is null) { yield return Rules.Tag(Rules.CopyleftEvidence, Msg.T("refs.copyleftMissing", ("path", path), ("record", record))); continue; }
            var lines = body.ReplaceLineEndings("\n").Split('\n');
            if (!lines.Any(l => l.StartsWith(DocSyntax.SimilarityReviewer, StringComparison.Ordinal) && l.Length > DocSyntax.SimilarityReviewer.Length + 1)
                || !lines.Any(l => l.StartsWith(DocSyntax.SimilaritySource, StringComparison.Ordinal) && CommitHash().IsMatch(l)))
                yield return Rules.Tag(Rules.CopyleftEvidence, Msg.T("refs.copyleftFields", ("record", record)));
        }
    }

    [GeneratedRegex(@"\b[0-9a-f]{7,40}\b")]
    private static partial Regex CommitHash();

    /// <summary>강제되는 규칙의 이유는 수락한 ADR이어야 한다. 초안을 이유로 대면 결정이 확정되지 않은 채 강제된다(순수 함수).</summary>
    internal static IEnumerable<string> DraftReasonProblems(IEnumerable<(string Where, string Text)> reasons) =>
        reasons.Where(r => r.Text.Contains(DocSyntax.Reason + ": ADR draft-", StringComparison.Ordinal) || r.Text.StartsWith("ADR draft-", StringComparison.Ordinal))
            .Select(r => Rules.Tag(Rules.DraftReason, Msg.T("refs.draftReason", ("where", r.Where))));

    /// <summary>
    /// 범주와 증거 항목의 일치(순수 함수). evidence-close 초안은 증거 항목을 꼭 하나 가져야 끝나는 사건이 계산된다:
    /// 설계 묶음에 들거나, 머리말 evidence가 마일스톤이 있는 기준이나 기능을 가리킨다. 묶음에 든 ADR과 evidence를 쓴 초안은 evidence-close 범주다.
    /// evidenceMilestone은 증거 항목의 마일스톤(없으면 null)이다.
    /// </summary>
    internal static IEnumerable<string> ScopeProblems(IEnumerable<Adr> adrs, IReadOnlyList<AdrScope> scopes, IReadOnlySet<string> bundled, Func<string, string?> evidenceMilestone)
    {
        // 등록부: 범주마다 코드가 아는 수락 사건 하나, id는 겹치지 않는다.
        if (scopes.Count == 0) yield return Rules.Tag(Rules.AdrScope, Msg.T("adr.scopesMissing", ("p", Ids.ItemTypesPath)));
        foreach (var s in scopes.Where(s => !Ids.AcceptEvents.Contains(s.Accept)))
            yield return Rules.Tag(Rules.AdrScope, Msg.T("adr.scopeAccept", ("scope", s.Id), ("accept", s.Accept), ("events", string.Join(", ", Ids.AcceptEvents))));
        foreach (var g in scopes.GroupBy(s => s.Id).Where(g => g.Count() > 1))
            yield return Rules.Tag(Rules.AdrScope, Msg.T("adr.scopeDuplicate", ("scope", g.Key)));
        var byId = scopes.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First().Accept, StringComparer.Ordinal);
        foreach (var a in adrs)
        {
            if (!byId.TryGetValue(a.Scope, out var accept))
            {
                yield return Rules.Tag(Rules.AdrScope, Msg.T("adr.scope", ("rel", a.Path), ("scope", a.Scope), ("scopes", string.Join(", ", byId.Keys))));
                continue;
            }
            var hasEvidence = a.Evidence.Length > 0;
            if (a.IsDraft && accept == Ids.EvidenceClose && !bundled.Contains(a.Ref) && !hasEvidence) yield return Rules.Tag(Rules.AdrScope, Msg.T("adr.productUnbundled", ("rel", a.Path), ("scope", a.Scope)));
            if (a.IsDraft && bundled.Contains(a.Ref) && hasEvidence) yield return Rules.Tag(Rules.AdrScope, Msg.T("adr.evidenceTwice", ("rel", a.Path), ("evidence", a.Evidence)));
            if (a.IsDraft && hasEvidence && accept == Ids.EvidenceClose && evidenceMilestone(a.Evidence) is null) yield return Rules.Tag(Rules.AdrScope, Msg.T("adr.evidenceUnknown", ("rel", a.Path), ("evidence", a.Evidence)));
            if (a.IsDraft && hasEvidence && accept != Ids.EvidenceClose) yield return Rules.Tag(Rules.AdrScope, Msg.T("adr.evidenceScope", ("rel", a.Path), ("scope", a.Scope)));
            if (bundled.Contains(a.Ref) && accept != Ids.EvidenceClose) yield return Rules.Tag(Rules.AdrScope, Msg.T("adr.repoBundled", ("rel", a.Path), ("scope", a.Scope)));
        }
    }

    /// <summary>설계 묶음에 든 ADR(문서 표기).</summary>
    static IReadOnlySet<string> BundledAdrs() => (QualityData.LoadRoadmap().Designs ?? []).SelectMany(d => d.Adrs).ToHashSet(StringComparer.Ordinal);

    internal static IReadOnlySet<string> MilestoneIds() => QualityData.LoadRoadmap().Milestones.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);

    static void CheckFrozen(List<Adr> adrs, List<string> problems)
    {
        // 수락한 초안의 옛 이름(ADR draft-<slug>) → 지금 이름(ADR <번호>). adr accept가 동결된 ADR의 참조를 이 이름으로 바꾼다.
        var renamed = adrs.Where(x => !x.IsDraft).ToDictionary(x => "ADR draft-" + x.Slug, x => x.Ref, StringComparer.Ordinal);
        foreach (var adr in adrs.Where(x => !x.IsDraft))
        {
            // 수락 커밋: 번호 있는 파일이 처음 생긴 커밋. 아직 커밋되지 않은 수락은 동결 전이다.
            var (_, log, _) = Proc.Capture("git", ["-C", Repo.Root, "log", "--diff-filter=A", "--format=%h", "--", adr.Path]);
            var accepted = log.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
            if (accepted is null) continue;
            if (Proc.Capture("git", ["-C", Repo.Root, "merge-base", "--is-ancestor", accepted, FreezeStart]).Item1 == 0) accepted = FreezeStart;
            var baseText = Proc.Capture("git", ["-C", Repo.Root, "show", $"{accepted}:{adr.Path}"]).Item2;
            if (FrozenProblem(adr.Path, accepted, baseText, File.ReadAllText(Repo.P(adr.Path)), renamed) is { } problem) problems.Add(problem);
        }
    }

    /// <summary>
    /// 동결 뒤 ADR 본문이 바뀌었으면 문제 메시지(순수 함수). <paramref name="renamed"/>는 수락한 초안의 옛 이름과 지금 이름이다. 동결 판의 옛
    /// 이름을 지금 이름으로 맞춘 뒤 비교하므로, adr accept가 참조를 새 번호로 바꾼 것은 변경이 아니다. 같은 결정을 가리키는 이름표만 바뀌었다.
    /// </summary>
    internal static string? FrozenProblem(string adrPath, string frozen, string baseText, string current, IReadOnlyDictionary<string, string>? renamed = null) =>
        FrozenChanged(Renamed(baseText, renamed), current) ? Rules.Tag(Rules.AdrFrozen, Msg.T("adr.frozenChanged", ("adrPath", adrPath), ("frozen", frozen), ("errataPrefix", Ids.ErrataPrefix))) : null;

    static string Renamed(string text, IReadOnlyDictionary<string, string>? renamed)
    {
        if (renamed is null) return text;
        // 긴 이름부터 바꿔 draft-a가 draft-ab의 앞부분을 바꾸지 않게 한다. 이름 뒤가 slug 문자면 다른 slug다.
        foreach (var (from, to) in renamed.OrderByDescending(kv => kv.Key.Length))
            text = Regex.Replace(text, Regex.Escape(from) + @"(?![a-z0-9-])", to.Replace("$", "$$", StringComparison.Ordinal));
        return text;
    }

    /// <summary>동결된 ADR의 두 판을 비교한다. 도구가 쓰는 표시 구역과 정정 줄은 빼고 본다(순수 함수).</summary>
    internal static bool FrozenChanged(string baseText, string current)
    {
        static string Norm(string t) => string.Join("\n", Ids.StripBanner(t.ReplaceLineEndings("\n")).Split('\n').Where(l => !l.StartsWith(Ids.ErrataPrefix, StringComparison.Ordinal))).Trim('\n');
        // 머리말의 scope 줄은 범주를 도입하기 전에 동결된 ADR에 한 번만 더할 수 있다(ADR 0019). 수락 판에 이미 있으면 바꿀 수 없다.
        static bool HasScope(string t) => t.ReplaceLineEndings("\n").Split('\n').Any(l => l.StartsWith("scope:", StringComparison.Ordinal));
        static string DropScope(string t) => t.ReplaceLineEndings("\n").Split('\n').Where(l => !l.StartsWith("scope:", StringComparison.Ordinal)).Aggregate("", (a, l) => a + l + "\n").Replace("---\n---\n", "");
        return Norm(baseText) != Norm(HasScope(baseText) ? current : DropScope(current));
    }

    /// <summary>ADR 번호·slug 유일, 관계 대상 실재(순수 함수).</summary>
    internal static IEnumerable<string> AdrRelationProblems(List<Adr> adrs)
    {
        foreach (var g in adrs.Where(x => !x.IsDraft).GroupBy(x => x.Number).Where(g => g.Count() > 1))
            yield return Rules.Tag(Rules.AdrRelation, Msg.T("adr.duplicateNumber", ("gKey", g.Key), ("p", string.Join(", ", g.Select(x => x.Path)))));
        foreach (var g in adrs.GroupBy(x => x.Slug).Where(g => g.Count() > 1))
            yield return Rules.Tag(Rules.AdrRelation, Msg.T("adr.duplicateSlug", ("gKey", g.Key), ("p", string.Join(", ", g.Select(x => x.Path)))));
        var numbers = adrs.Where(x => !x.IsDraft).Select(x => x.Number).ToHashSet(StringComparer.Ordinal);
        foreach (var adr in adrs)
            foreach (var x in adr.Supersedes.Concat(adr.Amends))
                if (!numbers.Contains(x) || x == adr.Number)
                    yield return Rules.Tag(Rules.AdrRelation, Msg.T("adr.badRelation", ("adrPath", adr.Path), ("x", x)));
    }

    /// <summary>AGENTS.md의 'ADR 없는 결정' 목록의 줄마다 (이유: …)가 있어야 한다(순수 함수). 값의 실재는 Inspect가 본다.</summary>
    internal static IEnumerable<string> DecisionReasonProblems(string[] lines)
    {
        var start = Array.FindIndex(lines, l => l.StartsWith(DecisionHeading, StringComparison.Ordinal));
        if (start < 0) { yield return Rules.Tag(Rules.DecisionReason, Msg.T("refs.decisionListMissing", ("decisionHeading", DecisionHeading))); yield break; }
        for (var i = start + 1; i < lines.Length && lines[i].StartsWith("- ", StringComparison.Ordinal); i++)
            if (!Annotation().Matches(lines[i]).Any(m => m.Groups["k"].Value == DocSyntax.Reason))
                yield return Rules.Tag(Rules.DecisionReason, Msg.T("refs.decisionReason", ("p", i + 1)));
    }

    /// <summary>AGENTS.md에서 ADR 없는 결정 목록을 시작하는 줄.</summary>
    public const string DecisionHeading = DocSyntax.DecisionHeading;

    /// <summary>adr accept &lt;slug&gt;: 초안 draft-slug.md에 다음 번호를 주고, 저장소의 `ADR draft-&lt;slug&gt;` 참조를 `ADR NNNN`으로 바꾼다.</summary>
    public static int Accept(Args a)
    {
        a.Only("dry-run");
        var slug = a.Sub(1);
        if (slug.Length == 0) throw new ToolException(Msg.T("adr.acceptUsage"));
        List<string> problems = [];
        var adrs = Ids.LoadAdrs(problems);
        var draft = adrs.FirstOrDefault(x => x.IsDraft && x.Slug == slug) ?? throw new ToolException(Msg.T("adr.draftMissing", ("adrDir", Ids.AdrDir), ("slug", slug)));
        var number = ((adrs.Where(x => !x.IsDraft).Select(x => int.Parse(x.Number, System.Globalization.CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max()) + 1).ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
        var target = $"{Ids.AdrDir}/{number}-{slug}.md";
        Console.WriteLine($"> {draft.Path} → {target}");
        var from = "ADR draft-" + slug;
        var files = ScanFiles().Where(f => File.ReadAllText(Repo.P(f)).Contains(from, StringComparison.Ordinal)).ToList();
        foreach (var f in files) Console.WriteLine($"> fix {f} ({from} → ADR {number})");
        if (a.Has("dry-run")) return 0;
        var tracked = Proc.Capture("git", ["-C", Repo.Root, "ls-files", "--error-unmatch", draft.Path]).Item1 == 0;
        if (tracked) { if (Proc.Capture("git", ["-C", Repo.Root, "mv", draft.Path, target]).Item1 != 0) throw new ToolException(Msg.T("adr.gitMvFailed")); }
        else File.Move(Repo.P(draft.Path), Repo.P(target));
        foreach (var f in files.Select(f => f == draft.Path ? target : f))
        {
            var full = Repo.P(f);
            File.WriteAllText(full, DraftRef().Replace(File.ReadAllText(full), m => m.Groups["s"].Value == slug ? "ADR " + number : m.Value));
        }
        Console.WriteLine(Msg.T("adr.accepted", ("number", number)));
        return 0;
    }

    static List<string> ScanFiles()
    {
        var scope = GlossaryData.Load().Scope;
        var include = scope.Include.Concat(ExtraInclude).Select(GlossaryData.Glob).ToList();
        var exclude = (scope.Exclude ?? []).Select(GlossaryData.Glob).ToList();
        var (code, output, err) = Proc.Capture("git", ["-C", Repo.Root, "ls-files", "--cached", "--others", "--exclude-standard"]);
        if (code != 0) throw new ToolException(Msg.T("git.lsFilesFailed") + err.Trim());
        return [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => include.Any(g => g.IsMatch(p)) && !exclude.Any(g => g.IsMatch(p)) && File.Exists(Repo.P(p)))
            .Distinct()
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// 마크다운의 줄마다 코드 블록 안인지 표시한다. 여는 줄과 닫는 줄도 코드 블록으로 센다.
    /// 마크다운이 아닌 파일은 모두 밖이다(순수 함수).
    /// </summary>
    internal static bool[] FencedLines(IReadOnlyList<string> lines)
    {
        var fenced = new bool[lines.Count];
        var inside = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var marker = lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal);
            fenced[i] = inside || marker;
            if (marker) inside = !inside;
        }
        return fenced;
    }

    /// <summary>
    /// 한 줄의 참조 문제를 찾고, 고칠 수 있는 것(옛 이름, ADR 경로, ADR 백틱)을 고친 줄을 함께 돌려준다(순수 함수, selftest가 쓴다).
    /// <paramref name="fenced"/>는 마크다운 코드 블록 안의 줄이다. 코드이므로 산문의 표기 규칙은 보지 않고 실재만 본다.
    /// </summary>
    internal static List<string> Inspect(string path, string line, Known known, out string fixedLine, bool fenced = false)
    {
        fixedLine = line;
        List<string> problems = [];
        void P(string m) => problems.Add(Rules.Tag(Rules.ProseRef, m));
        if (line.Contains(Ids.IgnoreMarker, StringComparison.Ordinal)) return problems;
        // 표기 규칙(백틱, 근거 표시, 요구사항 형식)은 사람이 읽는 산문(.md)에만 적용한다. 코드 주석과 JSON 필드 값에는 실재만 본다.
        var prose = path.EndsWith(".md", StringComparison.Ordinal) && !fenced;

        // 옛 이름: 바꿀 수 없는 기록(커밋 메시지)을 위해 experiment.json의 aliases에만 남긴다.
        if (!path.EndsWith("experiment.json", StringComparison.Ordinal))
            foreach (var (alias, id) in known.Aliases)
            {
                var rx = new Regex($@"`?(?<![\w-]){Regex.Escape(alias)}(?![\w-])`?");
                if (!rx.IsMatch(fixedLine)) continue;
                P(Msg.T("refs.oldName", ("alias", alias), ("id", id)));
                fixedLine = rx.Replace(fixedLine, $"`exp:{id}`");
            }

        // ADR 경로: 손으로 쓰는 문서와 원본에서는 `ADR NNNN`으로 부른다(경로 링크는 생성 문서만).
        foreach (Match m in AdrPath().Matches(fixedLine))
            P(Msg.T("refs.adrPath", ("p", m.Value.Trim('`')), ("p2", m.Groups["n"].Value)));
        fixedLine = AdrPath().Replace(fixedLine, m => $"`ADR {m.Groups["n"].Value}`");

        // ADR 참조도 다른 항목처럼 백틱 안에 쓴다.
        foreach (var rx in prose ? new[] { AdrRef(), DraftRef() } : [])
        {
            var current = fixedLine;
            bool Bare(Match m) => !(m.Index > 0 && current[m.Index - 1] == '`' && m.Index + m.Length < current.Length && current[m.Index + m.Length] == '`');
            foreach (Match m in rx.Matches(current).Where(Bare)) P(Msg.T("refs.adrBacktick", ("mValue", m.Value)));
            fixedLine = rx.Replace(current, m => Bare(m) ? $"`{m.Value}`" : m.Value);
        }

        foreach (Match m in AdrRef().Matches(fixedLine))
            if (!known.Adrs.Contains(m.Groups["n"].Value)) P(Msg.T("refs.unknownAdr", ("mValue", m.Value)));
        foreach (Match m in DraftRef().Matches(fixedLine))
            if (!known.Drafts.Contains(m.Groups["s"].Value)) P(Msg.T("refs.unknownDraft", ("mValue", m.Value)));
        foreach (Match m in prose ? Annotation().Matches(fixedLine) : Enumerable.Empty<Match>())
            foreach (var item in m.Groups["v"].Value.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (item.Contains('<') || item.Contains('…') || item.Contains("NNNN", StringComparison.Ordinal)) continue; // 형식 설명의 자리표시자
                if (m.Groups["k"].Value == DocSyntax.Check)
                {
                    if (item != DocSyntax.Review && !Rules.All.Any(r => r.Key == item.Trim('`')))
                        problems.Add(Rules.Tag(Rules.Annotation, Msg.T("refs.badCheckAnnotation", ("item", item))));
                }
                else if (CommitItem().Match(item) is { Success: true } c) { if (!known.CommitExists(c.Groups["h"].Value)) problems.Add(Rules.Tag(Rules.Annotation, Msg.T("refs.reasonCommitMissing", ("p", c.Groups["h"].Value)))); }
                else if (!AdrItem().IsMatch(item)) problems.Add(Rules.Tag(Rules.Annotation, Msg.T("refs.badReason", ("item", item))));
            }
        foreach (Match m in TypedRef().Matches(fixedLine))
        {
            var (t, n) = (m.Groups["t"].Value, m.Groups["n"].Value);
            if (!ItemName().IsMatch(n)) continue; // 자리표시자(`exp:<slug>`, 코드의 `{id}`, `이름`)는 규칙 설명이지 참조가 아니다
            var set = t switch { "exp" => known.Exps, "crit" => known.Crits, "ms" => known.Milestones, "promise" => known.Promises, "tut" => known.Tutorials, "rel" => known.Releases, _ => known.Customers };
            if (!set.Contains(n)) P(Msg.T("refs.unknownItem", ("mValue", m.Value)));
        }
        foreach (Match m in BareTypedRef().Matches(fixedLine))
            P(Msg.T("refs.typedBacktick", ("p", m.Groups["t"].Value)));
        // 요구사항(0.3.0)은 아직 실재를 볼 원본이 없으므로 형식만 본다: `req~이름~리비전`.
        foreach (Match m in prose ? ReqRef().Matches(fixedLine) : Enumerable.Empty<Match>())
            if (!m.Value.Any(ch => ch is '<' or '…' or '.' or > (char)127) && !ReqForm().IsMatch(m.Value)) P(Msg.T("refs.badReq", ("mValue", m.Value)));
        return problems;
    }
}
