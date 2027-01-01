using System.Text.Json;
using RepoTools.Commits;
using RepoTools.Core;
using RepoTools.Experiments;
using RepoTools.Github;
using RepoTools.Ids;
using RepoTools.Interview;
using RepoTools.Layout;
using RepoTools.Matrix;
using RepoTools.Quality;
using RepoTools.Reference;
using RepoTools.Schemas;
using RepoTools.Tutorials;

namespace RepoTools.Tests;

/// <summary>
/// 규칙 하나의 사례. Violates가 참이면 그 규칙의 키로 실패해야 하고(어기는 사례), 거짓이면 그 키로 실패하지 않아야 한다(지키는 사례).
/// 규칙마다 두 종류가 하나 이상 있어야 "강제된다"고 말한다(`ADR 0010`).
/// </summary>
internal sealed record RuleCase(Rule Rule, bool Violates, string Name, Func<IEnumerable<string>> Run);

internal static class RuleCases
{
    static RuleCase Red(Rule rule, string name, Func<IEnumerable<string>> run) => new(rule, true, name, run);
    static RuleCase Green(Rule rule, string name, Func<IEnumerable<string>> run) => new(rule, false, name, run);
    static IEnumerable<string> One(string? problem) => problem is null ? [] : [problem];

    static readonly IdsCommands.Known Known = IdsCommands.Known.Empty with
    {
        Adrs = ["0008", "0009"],
        Exps = ["choice-sequence-shrink"],
        CommitExists = h => h == "1196fa1",
    };

    static IEnumerable<string> CommitProblems(string message) => Commits.CommitMessage.Lint(message).Problems;

    static readonly Evidence.Registry FakeRegistry = new(["runner.frameworks"], ["red-check-value"]);

    static IEnumerable<string> EvidenceProblems(string message, Evidence.Change change) => Evidence.Problems(Commits.CommitMessage.Clean(message), change, FakeRegistry);

    /// <summary>커밋을 오래된 것부터 "제목|바뀐 파일"로 적는다. 꼬리말이 있으면 "제목|바뀐 파일|결정 번호"다. Q1은 이 이슈에 대한 메인테이너의 결정, Q2는 맡긴 결정, Q3은 다른 이슈의 것이다.</summary>
    static IEnumerable<string> RoundProblems(params string[] commits) => Rounds.Problems(
        commits.Select(c => c.Split('|')).Select((c, i) => new CommitsCommands.Commit($"{i}", null, c[0] + "\n\n본문.\n\nRefs #7" + (c.Length > 2 ? "\n\nDecision: " + c[2] : ""), [c[1]])),
        id => id switch { 1 => new("maintainer", [7]), 2 => new("delegated", [7]), 3 => new("maintainer", [8]), _ => null });

    const string Fix = "fix(collab): x|src/collab/src/A.cs", Attack = "test(collab): x|src/collab/tests/T/A.cs";

    static IEnumerable<string> Inspect(string path, string line) => IdsCommands.Inspect(path, line, Known, out _);

    /// <summary>문서 한 편을 refs check처럼 줄마다 검사한다.</summary>
    static IEnumerable<string> InspectDoc(string path, params string[] lines)
    {
        var fenced = IdsCommands.FencedLines(lines);
        return lines.SelectMany((l, i) => IdsCommands.Inspect(path, l, Known, out _, fenced[i]));
    }

    static readonly GithubFile Gh = new("o/r", "main", ["check (a)", "check (b)"], true, true, true, false, false, true);

    static readonly List<AdrScope> Scopes = [new("product", "P", "m", Ids.Ids.EvidenceClose), new("repo", "R", "m", Ids.Ids.FirstEnforcement)];

    /// <summary>사례용 증거 항목: 가짜 기준 a.b만 마일스톤이 있고, 나머지는 없다.</summary>
    static string? Ev(string evidence) => evidence == "crit:a.b" ? "0.2.0" : null; // refs-ignore: 사례용 증거 항목

    static Adr Draft(string slug, string scope, string evidence = "") => new("", slug, $"ssot/adr/draft-{slug}.md", "T", [], [], scope, evidence); // refs-ignore: 사례용 가짜 초안

    static IEnumerable<string> ParseAdr(string text)
    {
        List<string> problems = [];
        Ids.Ids.ParseAdr("0011", "x", "ssot/adr/0011-x.md", text, problems); // refs-ignore: 사례용 가짜 ADR
        return problems;
    }

    static Adr Adr(string number, string[]? supersedes = null, string[]? amends = null) =>
        new(number, "s" + number, $"ssot/adr/{number}-s{number}.md", "T", [.. supersedes ?? []], [.. amends ?? []]);

    static Experiment Exp(string status, string? started = null, string? deadline = null, string? verdict = null, string? result = null) =>
        new(2, "x", "T", "2026-12-01", "가설", "반증 조건", status, started, deadline, [], verdict, result, null, null) { Folder = "experiments/x" };

    static IEnumerable<string> LintExp(Experiment e)
    {
        List<string> problems = [];
        Experiments.Experiments.Lint([e], (HashSet<string>)[], new DateOnly(2026, 12, 9), problems, [], _ => true);
        return problems;
    }

    static readonly Lazy<RoadmapFile> Roadmap = new(() => Quality.Quality.LoadRoadmap());
    static readonly Lazy<CriteriaFile> Criteria = new(() => Quality.Quality.LoadCriteria());

    static CriteriaFile WithFirst(Func<Criterion, Criterion?> change)
    {
        var all = Criteria.Value.Criteria;
        var first = change(all[0]);
        return Criteria.Value with { Criteria = first is null ? [.. all.Skip(1)] : [first, .. all.Skip(1)] };
    }

    static IEnumerable<string> Verdict(Func<string, string> verdictOf)
    {
        var due = Criteria.Value.Criteria;
        var results = due.Select(c => new Result(c.Id, verdictOf(c.Id), "1196fa1", "2026-12-09")).ToList();
        return QualityCommands.Verdict(due, results).Lines;
    }

    static IEnumerable<string> Schema(string value)
    {
        using var schema = JsonDocument.Parse("""{"type":"object","properties":{"a":{"type":"string"}},"required":["a"],"additionalProperties":false}""");
        using var doc = JsonDocument.Parse(value);
        List<string> problems = [];
        SchemaCommands.Check(schema.RootElement, doc.RootElement, "$", "x.json", "x.schema.json", problems);
        return problems;
    }

    static string RoadmapDoc() => File.ReadAllText(Repo.P(Quality.Quality.RoadmapDocPath)).ReplaceLineEndings("\n");
    static string SourcesDoc() => File.ReadAllText(Repo.P(Sources.SourcesDocPath)).ReplaceLineEndings("\n");
    static string? Text(string rel) => File.Exists(Repo.P(rel)) ? File.ReadAllText(Repo.P(rel)).ReplaceLineEndings("\n") : null;

    static readonly Lazy<MatrixFile> MatrixSource = new(() => Matrix.Matrix.Load());
    /// <summary>저장소의 첫 기준을 증거로 가리키는 사례용 초안과, 그 기준의 마일스톤.</summary>
    static readonly Lazy<Criterion> FirstCriterion = new(() => Criteria.Value.Criteria.First(c => c.Status != "retired"));
    static readonly Lazy<Adr> EvidenceDraft = new(() => Draft("x", "product", "crit:" + FirstCriterion.Value.Id)); // refs-ignore: 사례용 증거 항목
    static readonly Lazy<string> EvidenceDue = new(() => FirstCriterion.Value.Milestone);

    static readonly Dictionary<string, string> Concluded = new() { ["deterministic-scheduler"] = "concluded" };

    /// <summary>기능 하나(id)를 바꾸고, 필요하면 로드맵과 실험 상태도 바꿔 계획 규칙을 돌린다.</summary>
    static List<string> LintPlan(string id, Func<Feature, Feature> change, Func<RoadmapFile, RoadmapFile>? roadmap = null, Dictionary<string, string>? experiments = null)
    {
        var m = MatrixSource.Value;
        var changed = m with { Features = [.. m.Features.Select(f => f.Id == id ? change(f) : f)] };
        return Matrix.Plan.Lint(changed, (roadmap ?? (r => r))(Roadmap.Value), Criteria.Value, experiments ?? Concluded);
    }

    /// <summary>
    /// 설계 묶음(ids)의 결정을 adr 하나로 바꾼 로드맵. 저장소의 묶음은 마일스톤을 진행하며 초안에서 수락으로 바뀌므로, 묶음의 상태에 기대는
    /// 사례는 그 상태를 여기서 만든다.
    /// </summary>
    static RoadmapFile Decided(RoadmapFile r, string adr, params string[] ids) =>
        r with { Designs = [.. (r.Designs ?? []).Select(d => ids.Contains(d.Id) ? d with { Adrs = [adr] } : d)] };

    static List<string> LintMatrix(Func<Feature, Feature> change)
    {
        var m = MatrixSource.Value;
        return Matrix.Matrix.Lint(m with { Features = [change(m.Features[0]), .. m.Features.Skip(1)] }, Roadmap.Value, Criteria.Value, Sources.Load());
    }

    static List<string> MatrixGenerated(Func<string, string> readme) =>
        MatrixCommands.GeneratedProblems(readme(Text(MatrixDoc.ReadmePath)!), Text(MatrixDoc.DocPath), MatrixSource.Value, Roadmap.Value, Criteria.Value, Quality.Quality.LoadResults(), Sources.Load());

    /// <summary>사례용 튜토리얼 README 한 편(tutorials/t/README.md)을 검사한다. files는 저장소 기준 경로와 내용.</summary>
    static IEnumerable<string> Tutorial(string readme, params (string Path, string Text)[] files) =>
        Tutorials.Tutorials.CheckReadme("tutorials/t/README.md", readme, p => files.FirstOrDefault(f => f.Path == p).Text, out _, out _);

    const string OrderCs = "class Order\n{\n    #region total\n    public decimal Total => 0m;\n\n    public int Count => 0;\n    #endregion\n}\n";
    static readonly (string, string) OrderFile = ("tutorials/t/src/Order.cs", OrderCs);

    static IEnumerable<string> ReportLine(string line) => Tutorials.Tutorials.ReportArgProblems("README.md:1", Tutorials.Tutorials.CommandArgs(line)!);

    /// <summary>사례용 인터뷰 결정. 주제는 "주제" 하나뿐이다.</summary>
    internal static InterviewItem Question(int id, int[]? replaces = null, int[]? amends = null, int[]? related = null, string topic = "주제") =>
        new(Interview.Interview.SchemaRef, id, "2026-12-20", null, null, $"질문 {id}", $"결정 {id}", Interview.Interview.Maintainer, null, null, topic,
            Replaces: replaces is null ? null : [.. replaces], Amends: amends is null ? null : [.. amends], Related: related is null ? null : [.. related]);

    static IEnumerable<string> ParseQuestions(params (string Name, string Text)[] files)
    {
        List<string> problems = [];
        Interview.Interview.Parse(files, ["주제"], (HashSet<string>)["0.1.0"], problems);
        return problems;
    }

    static IEnumerable<string> Cited(string path, string text) => Interview.Interview.CitedProblems([(path, text)], (HashSet<int>)[1, 2]);

    static IEnumerable<string> QuestionLinks(InterviewItem item) =>
        Interview.Interview.LinkProblems([item], Links.Expand(["docs/x.md"]), (HashSet<string>)["0008"], h => h == "1196fa1");

    const string ProvenReport = """{"properties":[{"id":"A.p","verdict":"proven","red":"recorded"}]}""";

    public static readonly RuleCase[] All =
    [
        Red(Rules.ProseRef, "ADR without backticks", () => Inspect("README.md", "참고 ADR 0008")),
        Red(Rules.ProseRef, "unknown experiment", () => Inspect("README.md", "참고 `exp:no-such`")), // refs-ignore: 위반 사례
        Green(Rules.ProseRef, "ADR in backticks", () => Inspect("README.md", "참고 `ADR 0008`")),
        Green(Rules.ProseRef, "code comment is not prose", () => Inspect("tools/X.cs", "// ADR 0008")),
        Green(Rules.ProseRef, "requirement in a code fence is code", () => InspectDoc("docs/x.md", "```csharp", "[Covers(\"req~order-total~1\")]", "```")),
        Red(Rules.ProseRef, "requirement outside a code fence", () => InspectDoc("docs/x.md", "```csharp", "```", "[Covers(\"req~order-total~1\")]")),
        Red(Rules.ProseRef, "unknown ADR in a code fence", () => InspectDoc("docs/x.md", "```text", "`ADR 9999`", "```")), // refs-ignore: 위반 사례

        Red(Rules.Annotation, "unknown check", () => Inspect("AGENTS.md", "- 줄. (검사: nope check)")),
        Red(Rules.Annotation, "reason commit missing", () => Inspect("AGENTS.md", "- 줄. (검사: 리뷰) (이유: 커밋 abcdef1)")),
        Green(Rules.Annotation, "review and ADR reason", () => Inspect("AGENTS.md", "- 줄. (검사: 리뷰) (이유: `ADR 0008`)")),
        Green(Rules.Annotation, "rule key", () => Inspect("AGENTS.md", "- 줄. (검사: `layout check#root-registered`) (이유: 커밋 1196fa1)")),

        Red(Rules.DecisionReason, "decision without reason", () => IdsCommands.DecisionReasonProblems(["ADR 없는 결정:", "- 결정 (이유: 커밋 1196fa1)", "- 이유 없음"])),
        Red(Rules.DecisionReason, "no decision list", () => IdsCommands.DecisionReasonProblems(["# 규칙"])),
        Green(Rules.DecisionReason, "every decision has a reason", () => IdsCommands.DecisionReasonProblems(["ADR 없는 결정:", "- 결정 (이유: 커밋 1196fa1)", "", "## 다음"])),

        Red(Rules.AdrFile, "status in front matter", () => ParseAdr("---\nstatus: accepted\n---\n\n# X\n")),
        Red(Rules.AdrFile, "no title", () => ParseAdr("본문만\n")),
        Green(Rules.AdrFile, "relations only", () => ParseAdr("---\namends: [0009]\n---\n\n# X\n")),

        Red(Rules.AdrRelation, "target missing", () => IdsCommands.AdrRelationProblems([Adr("0011", supersedes: ["0099"])])),
        Red(Rules.AdrRelation, "duplicate number", () => IdsCommands.AdrRelationProblems([Adr("0011"), Adr("0011") with { Slug = "other" }])),
        Green(Rules.AdrRelation, "target exists", () => IdsCommands.AdrRelationProblems([Adr("0009"), Adr("0011", amends: ["0009"])])),

        Red(Rules.AdrFrozen, "body changed after freeze", () => One(IdsCommands.FrozenProblem("a.md", "abc1234", "# X\n본문\n", "# X\n바뀐 본문\n"))),
        Green(Rules.AdrFrozen, "errata line added", () => One(IdsCommands.FrozenProblem("a.md", "abc1234", "# X\n본문\n", "# X\n본문\n> 정정(2026-12-09) 오타\n"))),
        Green(Rules.AdrFrozen, "banner rewritten", () => One(IdsCommands.FrozenProblem("a.md", "abc1234", "# X\n본문\n", Ids.Ids.WithBanner("# X\n본문\n", $"{Ids.Ids.BannerStart}\n> 표시\n{Ids.Ids.BannerEnd}\n")))),

        Red(Rules.Snapshot, "no snapshot line", () => IdsCommands.SnapshotProblems("docs/research/a.md", ["# 조사", "", "본문"], _ => true)),
        Red(Rules.Snapshot, "snapshot commit missing", () => IdsCommands.SnapshotProblems("docs/research/a.md", ["# 조사", "", "> 스냅숏(2026-12-09, 커밋 1234567 기준)"], _ => false)),
        Green(Rules.Snapshot, "snapshot line with commit", () => IdsCommands.SnapshotProblems("docs/research/a.md", ["# 조사", "", "> 스냅숏(2026-12-09, 커밋 1234567 기준)"], _ => true)),

        Red(Rules.RootRegistered, "stray root file", () => LayoutCommands.UnregisteredRoots((HashSet<string>)["src"], ["src", "stray.txt"])),
        Green(Rules.RootRegistered, "registered and .git", () => LayoutCommands.UnregisteredRoots((HashSet<string>)["src"], ["src", ".git"])),

        Red(Rules.RecordAppendOnly, "record modified", () => LayoutCommands.RecordChanges("M\tresults/0.1.json")),
        Red(Rules.RecordAppendOnly, "record deleted", () => LayoutCommands.RecordChanges("D\treleases/0.1.0/metrics.json")),
        Green(Rules.RecordAppendOnly, "record added", () => LayoutCommands.RecordChanges("A\tresults/0.2.json")),

        Red(Rules.ProductExperiment, "product references experiment", () => One(LayoutCommands.ProductReferencesExperiment("src/engine/P.csproj", """<ProjectReference Include="experiments/x/x.csproj" />"""))),
        Green(Rules.ProductExperiment, "experiment references product", () => One(LayoutCommands.ProductReferencesExperiment("src/engine/experiments/x/x.csproj", """<ProjectReference Include="../../P.csproj" />"""))),

        Red(Rules.ExperimentLifecycle, "concluded without verdict", () => LintExp(Exp("concluded", "2026-12-01", "2026-12-20"))),
        Red(Rules.ExperimentLifecycle, "running without deadline", () => LintExp(Exp("running", "2026-12-01"))),
        Green(Rules.ExperimentLifecycle, "proposed", () => LintExp(Exp("proposed"))),
        Green(Rules.ExperimentLifecycle, "concluded with verdict", () => LintExp(Exp("concluded", "2026-12-01", "2026-12-20", "confirmed", "결과"))),

        Red(Rules.CriteriaFile, "unknown milestone", () => Quality.Quality.Lint(Roadmap.Value, WithFirst(c => c with { Milestone = "9.9" }), null)),
        Red(Rules.CriteriaFile, "relative without baseline", () => Quality.Quality.Lint(Roadmap.Value, WithFirst(c => c with { Rule = "relative", Baseline = null }), null)),
        Red(Rules.CriteriaFile, "current is not a milestone", () => Quality.Quality.Lint(Roadmap.Value with { Current = "9.9" }, Criteria.Value, null)),
        Red(Rules.CriteriaFile, "goal measured by an unknown criterion", () => Quality.Quality.Lint(Roadmap.Value with { GoalMeasures = [new("mission", ["no.such"])] }, Criteria.Value, null)),
        Green(Rules.CriteriaFile, "repository criteria", () => Quality.Quality.Lint(Roadmap.Value, Criteria.Value, null)),

        Red(Rules.CriteriaChange, "criterion deleted", () => Quality.Quality.Lint(Roadmap.Value, WithFirst(_ => null), Criteria.Value)),
        Red(Rules.CriteriaChange, "threshold changed without history", () => Quality.Quality.Lint(Roadmap.Value, WithFirst(c => c with { Threshold = "다른 문턱" }), Criteria.Value)),
        Red(Rules.CriteriaChange, "definition changed without version", () => Quality.Quality.Lint(Roadmap.Value, WithFirst(c => c with { Definition = "다른 정의" }), Criteria.Value)),
        Green(Rules.CriteriaChange, "no change", () => Quality.Quality.Lint(Roadmap.Value, Criteria.Value, Criteria.Value)),
        Green(Rules.CriteriaChange, "definition's draft reference renamed when that draft was accepted", () => Quality.Quality.Lint(Roadmap.Value, WithFirst(c => c with { Definition = "`ADR 0012` 정의" }), WithFirst(c => c with { Definition = "`ADR draft-csharp15-enforcement` 정의" }))), // refs-ignore: 사례용 ADR 이름
        Red(Rules.CriteriaChange, "definition's draft reference renamed to another number", () => Quality.Quality.Lint(Roadmap.Value, WithFirst(c => c with { Definition = "`ADR 0013` 정의" }), WithFirst(c => c with { Definition = "`ADR draft-csharp15-enforcement` 정의" }))), // refs-ignore: 사례용 ADR 이름
        Red(Rules.CriteriaChange, "longer draft name in a definition is not the accepted one", () => Quality.Quality.Lint(Roadmap.Value, WithFirst(c => c with { Definition = "`ADR 0012-two` 정의" }), WithFirst(c => c with { Definition = "`ADR draft-csharp15-enforcement-two` 정의" }))), // refs-ignore: 사례용 ADR 이름

        Red(Rules.RoadmapGenerated, "hand edit in generated region", () => One(QualityCommands.RoadmapProblem(RoadmapDoc().Replace("<!-- generated:customers -->\n", "<!-- generated:customers -->\n손으로 넣은 줄\n"), Roadmap.Value, Criteria.Value, MatrixSource.Value))),
        Green(Rules.RoadmapGenerated, "repository roadmap", () => One(QualityCommands.RoadmapProblem(RoadmapDoc(), Roadmap.Value, Criteria.Value, MatrixSource.Value))),

        Red(Rules.ReleaseVerdict, "one recorded fail", () => Verdict(id => id == "repo.doctor" ? "fail" : "pass")),
        Green(Rules.ReleaseVerdict, "all pass", () => Verdict(_ => "pass")),

        Red(Rules.Schema, "undefined property", () => Schema("""{"a":"x","b":1}""")),
        Red(Rules.Schema, "wrong type", () => Schema("""{"a":1}""")),
        Green(Rules.Schema, "valid", () => Schema("""{"a":"x"}""")),

        Red(Rules.MessagesParity, "missing key", () => Msg.Problems(new() { ["a"] = "x", ["b"] = "y" }, "ko", new() { ["a"] = "x" })),
        Red(Rules.MessagesParity, "placeholder differs", () => Msg.Problems(new() { ["a"] = "{n} items" }, "ko", new() { ["a"] = "항목 {count}개" })),
        Green(Rules.MessagesParity, "same keys and placeholders", () => Msg.Problems(new() { ["a"] = "{n,-5} items" }, "ko", new() { ["a"] = "항목 {n}개" })),

        Red(Rules.ReferenceSources, "table edited by hand", () => One(ReferenceCommands.SourcesProblem(SourcesDoc().Replace("| CsCheck |", "| CsCheck2 |"), Sources.Load()))),
        Red(Rules.ReferenceSources, "no generated region", () => One(ReferenceCommands.SourcesProblem("# Sources\n", Sources.Load()))),
        Green(Rules.ReferenceSources, "repository SOURCES.md", () => One(ReferenceCommands.SourcesProblem(SourcesDoc(), Sources.Load()))),

        Red(Rules.MatrixData, "planned without milestone", () => LintMatrix(f => f with { Scope = "planned", Milestone = null, RoadmapLater = null })),
        Red(Rules.MatrixData, "unknown criterion", () => LintMatrix(f => f with { Scope = "planned", Milestone = "0.1.0", RoadmapLater = null, Criteria = ["no.such"] })),
        Red(Rules.MatrixData, "package without a cell", () => LintMatrix(f => f with { Cells = f.Cells.Skip(1).ToDictionary() })),
        Red(Rules.MatrixData, "later not on the roadmap", () => LintMatrix(f => f with { Scope = "later", Milestone = null, Criteria = null, RoadmapLater = "no such item" })),
        Red(Rules.MatrixData, ".NET parity feature left undecided", () => LintMatrix(f => f with { Scope = "undecided", Milestone = null, Criteria = null })),
        Green(Rules.MatrixData, "repository matrix", () => Matrix.Matrix.Lint(MatrixSource.Value, Roadmap.Value, Criteria.Value, Sources.Load())),

        Red(Rules.MilestonePlan, "criterion due before its feature", () => LintPlan("stateful", f => f with { Criteria = ["det.same-seed"] })),
        Red(Rules.MilestonePlan, "requires a later feature", () => LintPlan("generators", f => f with { Requires = ["stateful"] })),
        Red(Rules.MilestonePlan, "unknown design", () => LintPlan("generators", f => f with { Design = "no-such" })),
        Red(Rules.MilestonePlan, "risk still open when its milestone is current", () => LintPlan("stateful", f => f, r => r with { Current = "0.7.0" }, new() { ["deterministic-scheduler"] = "proposed" })),
        Red(Rules.MilestonePlan, "feature serves nothing", () => LintPlan("generators", f => f with { Serves = null })),
        Red(Rules.MilestonePlan, "two new designs in one milestone", () => LintPlan("statistics", f => f with { Milestone = "0.1.0" }, r => Decided(r, "ADR draft-x", "core-contract", "vacuity-measures"))), // refs-ignore: 사례용 ADR 이름
        Red(Rules.MilestonePlan, "first milestone misses a promise", () => LintPlan("red-proof", f => f with { Milestone = "0.2.0" })),
        Red(Rules.MilestonePlan, "milestone adds features without a tutorial", () => LintPlan("generators", f => f, r => r with { Milestones = [.. r.Milestones.Select(x => x.Id == "0.2.0" ? x with { Tutorial = null } : x)] })),
        Red(Rules.MilestonePlan, "release with a design still in draft", () => Matrix.Plan.OpenDesigns(MatrixSource.Value, Decided(Roadmap.Value, "ADR draft-x", "core-contract"), "0.1.0")), // refs-ignore: 사례용 ADR 이름
        Green(Rules.MilestonePlan, "release with every design accepted", () => Matrix.Plan.OpenDesigns(MatrixSource.Value, Decided(Roadmap.Value, "ADR 0001", "engine-core", "core-contract", "requirements"), "0.1.0")),
        Green(Rules.MilestonePlan, "repository plan", () => Matrix.Plan.Lint(MatrixSource.Value, Roadmap.Value, Criteria.Value, MatrixCommands.ExperimentStatus())),
        Green(Rules.MilestonePlan, "release before any design starts", () => Matrix.Plan.OpenDesigns(MatrixSource.Value, Roadmap.Value, "pre-0.1.0")),
        Red(Rules.MilestonePlan, "release while a decision's evidence item is due", () => Matrix.Plan.OpenEvidence([EvidenceDraft.Value], MatrixSource.Value, Criteria.Value, Roadmap.Value, EvidenceDue.Value)),
        Green(Rules.MilestonePlan, "release before a decision's evidence item is due", () => Matrix.Plan.OpenEvidence([EvidenceDraft.Value], MatrixSource.Value, Criteria.Value, Roadmap.Value, "pre-0.1.0")),

        Red(Rules.PathLink, "broken relative link", () => Links.Problems("docs/x.md", ["see [a](../nope.md)"], Links.Expand(["docs/x.md", "README.md"]), out _)),
        Red(Rules.PathLink, "existing path in a guide without a link", () => Links.Problems("README.md", ["see `docs/x.md`"], Links.Expand(["docs/x.md", "README.md"]), out _)),
        Green(Rules.PathLink, "linked path and missing path in backticks", () => Links.Problems("README.md", ["see [`docs/x.md`](docs/x.md) and `results/`", "```", "`docs/x.md`", "```"], Links.Expand(["docs/x.md", "README.md"]), out _)),
        Green(Rules.PathLink, "backticks outside guides stay as they are", () => Links.Problems("docs/y.md", ["see `docs/x.md` and [up](../README.md)"], Links.Expand(["docs/x.md", "docs/y.md", "README.md"]), out _)),

        Red(Rules.InterviewFile, "two branches took the same number and the conflict was committed", () => ParseQuestions(("0001-0099/Q1.json", "<<<<<<< HEAD\n" + Interview.Interview.Write(Question(1)) + "=======\n{}\n>>>>>>> other\n"))), // refs-ignore: 사례용 번호
        Red(Rules.InterviewFile, "file name is not the id", () => ParseQuestions(("0001-0099/Q2.json", Interview.Interview.Write(Question(1))))), // refs-ignore: 사례용 번호
        Red(Rules.InterviewFile, "one number in two files", () => ParseQuestions(("0001-0099/Q1.json", Interview.Interview.Write(Question(1))), ("0001-0099/Q2.json", Interview.Interview.Write(Question(1))))), // refs-ignore: 사례용 번호
        Red(Rules.InterviewFile, "file name with a leading zero", () => ParseQuestions(("0001-0099/Q01.json", Interview.Interview.Write(Question(1))))),
        Red(Rules.InterviewFile, "copy that git leaves beside the conflict", () => ParseQuestions(("0001-0099/Q1.json~other", Interview.Interview.Write(Question(1))))), // refs-ignore: 사례용 번호
        Red(Rules.InterviewFile, "unknown topic", () => ParseQuestions(("0001-0099/Q1.json", Interview.Interview.Write(Question(1, topic: "없는 주제"))))), // refs-ignore: 사례용 번호
        Red(Rules.InterviewFile, "broken JSON", () => ParseQuestions(("0001-0099/Q1.json", "{"))), // refs-ignore: 사례용 번호
        Red(Rules.InterviewFile, "file in the folder of other numbers", () => ParseQuestions(("0100-0199/Q1.json", Interview.Interview.Write(Question(1))))), // refs-ignore: 사례용 번호
        Red(Rules.InterviewFile, "file outside the number folders", () => ParseQuestions(("Q1.json", Interview.Interview.Write(Question(1))))), // refs-ignore: 사례용 번호
        Red(Rules.InterviewFile, "unknown milestone", () => ParseQuestions(("0001-0099/Q1.json", Interview.Interview.Write(Question(1) with { Milestone = "9.9.9" })))), // refs-ignore: 사례용 번호
        Red(Rules.InterviewFile, "milestone left out of a later decision", () => ParseQuestions(("0001-0099/Q1.json", Interview.Interview.Write(Question(1) with { Milestone = "0.1.0" })), ("0001-0099/Q2.json", Interview.Interview.Write(Question(2))))), // refs-ignore: 사례용 번호
        Green(Rules.InterviewFile, "decisions from before the roadmap have no milestone", () => ParseQuestions(("0001-0099/Q99.json", Interview.Interview.Write(Question(99))), ("0100-0199/Q100.json", Interview.Interview.Write(Question(100) with { Milestone = "0.1.0" })), ("1000-1099/Q1000.json", Interview.Interview.Write(Question(1000) with { Milestone = "0.1.0" })))), // refs-ignore: 사례용 번호
        Green(Rules.InterviewFile, "one decision per file", () => ParseQuestions(("0001-0099/Q1.json", Interview.Interview.Write(Question(1))), ("0001-0099/Q2.json", Interview.Interview.Write(Question(2))))), // refs-ignore: 사례용 번호

        Red(Rules.InterviewRelation, "replaces a number that does not exist", () => Interview.Interview.RelationProblems([Question(2, replaces: [1])])),
        Red(Rules.InterviewRelation, "relation written on the older decision", () => Interview.Interview.RelationProblems([Question(1, related: [2]), Question(2)])),
        Red(Rules.InterviewRelation, "two decisions replace each other", () => Interview.Interview.RelationProblems([Question(1, replaces: [2]), Question(2, replaces: [1])])),
        Red(Rules.InterviewRelation, "decision replaces itself", () => Interview.Interview.RelationProblems([Question(1, replaces: [1])])),
        Red(Rules.InterviewRelation, "one target in two relations", () => Interview.Interview.RelationProblems([Question(1), Question(2, amends: [1], related: [1])])),
        Red(Rules.InterviewRelation, "round names a later number", () => Interview.Interview.RelationProblems([Question(1) with { Round = 2 }, Question(2)])),
        Red(Rules.InterviewRelation, "hand-written state beside a computed one", () => Interview.Interview.RelationProblems([Question(1) with { Ended = Interview.Interview.Replaced }, Question(2, replaces: [1])])),
        Green(Rules.InterviewRelation, "newer decision names older ones", () => Interview.Interview.RelationProblems([Question(1), Question(2, amends: [1]), Question(3, replaces: [2], related: [1]) with { Round = 1 }])),

        Red(Rules.InterviewLink, "file git does not track", () => QuestionLinks(Question(1) with { Files = ["docs/gone.md"] })),
        Red(Rules.InterviewLink, "unknown ADR", () => QuestionLinks(Question(1) with { Adrs = ["9999"] })),
        Red(Rules.InterviewLink, "commit outside the history", () => QuestionLinks(Question(1) with { Commits = ["abcdef1"] })),
        Green(Rules.InterviewLink, "tracked file and folder, ADR and commit", () => QuestionLinks(Question(1) with { Files = ["docs/x.md", "docs"], Adrs = ["0008"], Commits = ["1196fa1"] })),

        Red(Rules.InterviewCited, "cited number without a decision", () => Cited("src/X.cs", "// 세션만 센다(Q3)")), // refs-ignore: 위반 사례
        Red(Rules.InterviewCited, "Korean particle right after the number", () => Cited("docs/x.md", "Q3이 바꿨다")), // refs-ignore: 위반 사례
        Red(Rules.InterviewCited, "end of a range", () => Cited("docs/x.md", "Q1~Q3")), // refs-ignore: 위반 사례
        Green(Rules.InterviewCited, "known numbers, other identifiers and a marked line", () => Cited("docs/x.md", "Q1, Q2에서\nIQ3 Q3_x Q30000\nQ3 refs-ignore")), // refs-ignore: 사례용 번호

        Red(Rules.InterviewGenerated, "generated document edited by hand", () => Interview.Interview.GeneratedProblems(new Dictionary<string, string> { ["a"] = "x" }, new Dictionary<string, string> { ["a"] = "y" })),
        Red(Rules.InterviewGenerated, "generated document missing", () => Interview.Interview.GeneratedProblems(new Dictionary<string, string> { ["a"] = "x" }, new Dictionary<string, string>())),
        Red(Rules.InterviewGenerated, "document nobody generates", () => Interview.Interview.GeneratedProblems(new Dictionary<string, string>(), new Dictionary<string, string> { ["b"] = "x" })),
        Green(Rules.InterviewGenerated, "documents equal", () => Interview.Interview.GeneratedProblems(new Dictionary<string, string> { ["a"] = "x" }, new Dictionary<string, string> { ["a"] = "x" })),

        Red(Rules.LocalSetup, "pre-push hook missing", () => Hooks.SetupProblems([("pre-commit", "# RepoTools hook\nexec dotnet tasks.cs -- hooks pre-commit"), ("pre-push", null)], "true")),
        Red(Rules.LocalSetup, "push.followTags off", () => Hooks.SetupProblems([("pre-commit", "# RepoTools hook\nexec dotnet tasks.cs -- hooks pre-commit")], "")),
        Green(Rules.LocalSetup, "hooks installed and followTags on", () => Hooks.SetupProblems([("pre-commit", "# RepoTools hook\nexec dotnet tasks.cs -- hooks pre-commit"), ("pre-push", "# RepoTools hook\nexec dotnet tasks.cs -- hooks pre-push \"$1\" \"$2\"")], "true")),

        Red(Rules.PushBranch, "push to main", () => One(Hooks.PushProblem(["refs/heads/main"]))),
        Green(Rules.PushBranch, "push a branch and a tag", () => One(Hooks.PushProblem(["refs/heads/audit-fixes", "refs/tags/exp/x"]))),

        Red(Rules.DraftReason, "rule reason is a draft", () => IdsCommands.DraftReasonProblems([("Rules.cs x#y", "ADR draft-x")])), // refs-ignore: 사례용 가짜 초안
        Red(Rules.DraftReason, "AGENTS.md line gives a draft", () => IdsCommands.DraftReasonProblems([("AGENTS.md:3", "- 규칙. (검사: 리뷰) (이유: ADR draft-x)")])), // refs-ignore: 사례용 가짜 초안
        Green(Rules.DraftReason, "accepted ADR as reason", () => IdsCommands.DraftReasonProblems([("Rules.cs x#y", "ADR 0019"), ("AGENTS.md:3", "- 규칙. (검사: 리뷰) (이유: `ADR 0019`)")])),

        Red(Rules.MilestoneProse, "feature paired with a milestone", () => IdsCommands.MilestoneProseProblems("ssot/adr/draft-x.md", ["명시 예제는 0.3.0에 넣는다."], (HashSet<string>)["0.3.0", "1.0.0"])),
        Red(Rules.MilestoneProse, "pre-release milestone", () => IdsCommands.MilestoneProseProblems("README.md", ["pre-0.1.0에 실험한다."], (HashSet<string>)["pre-0.1.0"])),
        Green(Rules.MilestoneProse, "versions, generated regions and code are fine", () => IdsCommands.MilestoneProseProblems("README.md", ["Conventional Commits v1.0.0, MPL-2.0, `v1.0.0` 태그, 0.5% 이하", "<!-- generated:x -->", "| 0.3.0 |", "<!-- /generated:x -->", "```", "0.3.0", "```"], (HashSet<string>)["0.3.0", "0.5.0", "1.0.0"])),

        Red(Rules.SsotEntry, "file under ssot without its own entry", () => Layout.Layout.SsotEntryProblems(["ssot/feature-matrix.json"], new([new("ssot", "source", "원본")]))),
        Green(Rules.SsotEntry, "every child has an entry", () => Layout.Layout.SsotEntryProblems(["ssot/feature-matrix.json"], new([new("ssot", "source", "원본"), new("ssot/feature-matrix.json", "source", "비교표")]))),

        Red(Rules.LlmHarness, "code runs claude without llm: true", () => Llm.LlmCommands.HarnessProblems("x", false, [("experiments/x/h/Run.cs", "Process.Start(\"claude\")")])),
        Red(Rules.LlmHarness, "llm experiment without the shared gate", () => Llm.LlmCommands.HarnessProblems("x", true, [("experiments/x/subjects.json", "{}"), ("experiments/x/h/H.csproj", "<Project />")])),
        Green(Rules.LlmHarness, "llm experiment on the shared gate", () => Llm.LlmCommands.HarnessProblems("x", true, [("experiments/x/subjects.json", "{}"), ("experiments/x/h/H.csproj", "<ProjectReference Include=\"..\\..\\..\\tools\\LlmRun\\LlmRun.csproj\" />")])),
        Green(Rules.LlmHarness, "experiment without LLM", () => Llm.LlmCommands.HarnessProblems("x", false, [("experiments/x/h/Run.cs", "Process.Start(\"dotnet\")")])),

        Red(Rules.ReleaseClose, "versions not re-checked and no tag", () => QualityCommands.CloseObligations("0.1.0", false, null, [])),
        Red(Rules.ReleaseClose, "LLM subjects checked for an older milestone", () => QualityCommands.CloseObligations("0.2.0", true, "0.2.0", [("x", "0.1.0")])),
        Green(Rules.ReleaseClose, "every closing duty done", () => QualityCommands.CloseObligations("0.2.0", true, "0.2.0", [("x", "0.2.0")], [], true, [], "0.2.0")),
        Red(Rules.ReleaseClose, "GitHub settings not checked in this milestone", () => QualityCommands.CloseObligations("0.2.0", true, "0.2.0", [], [], true, [], "0.1.0")),

        Red(Rules.AdrScope, "front matter without scope", () => IdsCommands.ScopeProblems([new("0003", "x", "a.md", "T", [], [])], Scopes, (HashSet<string>)[], Ev)),
        Red(Rules.AdrScope, "scope with an acceptance event the tools do not judge", () => IdsCommands.ScopeProblems([], (List<AdrScope>)[new("x", "X", "m", "someday")], (HashSet<string>)[], Ev)),
        Red(Rules.AdrScope, "product draft outside any design bundle", () => IdsCommands.ScopeProblems([new("", "x", "ssot/adr/draft-x.md", "T", [], [], "product")], Scopes, (HashSet<string>)[], Ev)),
        Red(Rules.AdrScope, "bundled ADR marked repo", () => IdsCommands.ScopeProblems([new("0003", "x", "`ADR 0003`", "T", [], [], "repo")], Scopes, (HashSet<string>)["ADR 0003"], Ev)),
        Green(Rules.AdrScope, "declared scopes that match the bundles", () => IdsCommands.ScopeProblems([new("", "x", "ssot/adr/draft-x.md", "T", [], [], "product"), new("0004", "y", "b.md", "T", [], [], "repo")], Scopes, (HashSet<string>)["ADR draft-x"], Ev)), // refs-ignore: 사례용 가짜 초안
        Red(Rules.AdrScope, "product draft in a design bundle that also names evidence", () => IdsCommands.ScopeProblems([Draft("x", "product", "crit:a.b")], Scopes, (HashSet<string>)["ADR draft-x"], Ev)), // refs-ignore: 사례용 가짜 초안
        Red(Rules.AdrScope, "evidence that names no criterion or feature with a milestone", () => IdsCommands.ScopeProblems([Draft("x", "product", "crit:none")], Scopes, (HashSet<string>)[], Ev)), // refs-ignore: 사례용 증거 항목
        Red(Rules.AdrScope, "repo draft that names evidence", () => IdsCommands.ScopeProblems([Draft("x", "repo", "crit:a.b")], Scopes, (HashSet<string>)[], Ev)), // refs-ignore: 사례용 증거 항목
        Green(Rules.AdrScope, "product draft outside bundles whose evidence is a criterion", () => IdsCommands.ScopeProblems([Draft("x", "product", "crit:a.b")], Scopes, (HashSet<string>)[], Ev)), // refs-ignore: 사례용 증거 항목
        Red(Rules.AdrFrozen, "scope changed after it was frozen", () => One(IdsCommands.FrozenProblem("a.md", "abc1234", "---\nscope: repo\n---\n# X\n본문\n", "---\nscope: product\n---\n# X\n본문\n"))),
        Green(Rules.AdrFrozen, "draft reference renamed when that draft was accepted", () => One(IdsCommands.FrozenProblem("a.md", "abc1234", "# X\n`ADR draft-ids` 본문\n", "# X\n`ADR 0022` 본문\n", new Dictionary<string, string> { ["ADR draft-ids"] = "ADR 0022" }))), // refs-ignore: 사례용 ADR 이름
        Red(Rules.AdrFrozen, "draft reference renamed to another number", () => One(IdsCommands.FrozenProblem("a.md", "abc1234", "# X\n`ADR draft-ids` 본문\n", "# X\n`ADR 0023` 본문\n", new Dictionary<string, string> { ["ADR draft-ids"] = "ADR 0022" }))), // refs-ignore: 사례용 ADR 이름
        Red(Rules.AdrFrozen, "longer draft name is not the accepted one", () => One(IdsCommands.FrozenProblem("a.md", "abc1234", "# X\n`ADR draft-ids-two` 본문\n", "# X\n`ADR 0022-two` 본문\n", new Dictionary<string, string> { ["ADR draft-ids"] = "ADR 0022" }))), // refs-ignore: 사례용 ADR 이름
        Green(Rules.AdrFrozen, "scope line added once to a frozen ADR", () => One(IdsCommands.FrozenProblem("a.md", "abc1234", "# X\n본문\n", "---\nscope: product\n---\n\n# X\n본문\n"))),
        Red(Rules.ReleaseClose, "branch left open at close", () => QualityCommands.CloseObligations("0.2.0", true, "0.2.0", [], [], true, ["origin/x"])),
        Green(Rules.ReleaseClose, "tag named after the milestone closes it", () => QualityCommands.CloseObligations("0.2.0", QualityCommands.MilestoneTags("0.2.0", ["v0.1.0", "v0.2.0"]).Any(), "0.2.0", [], [], true, [], "0.2.0")),
        Red(Rules.ReleaseClose, "minor-only tag is not the release tag", () => QualityCommands.CloseObligations("0.2.0", QualityCommands.MilestoneTags("0.2.0", ["v0.2"]).Any(), "0.2.0", [], [], true, [], "0.2.0")),
        Red(Rules.ReleaseClose, "patch or pre-release tag belongs to another milestone", () => QualityCommands.CloseObligations("0.2.0", QualityCommands.MilestoneTags("0.2.0", ["v0.2.1", "v0.20.0", "v0.2.0-rc.1"]).Any(), "0.2.0", [], [], true, [], "0.2.0")),
        Red(Rules.ReleaseClose, "release tag not on main", () => QualityCommands.CloseObligations("0.2.0", true, "0.2.0", [], [], false, [])),
        Red(Rules.CiGate, "CI workflow without doctor", () => Hooks.CiProblems(string.Join("\n", Hooks.CiRequired.Where(r => !r.Contains("doctor", StringComparison.Ordinal)).Append("os-a")), ["os-a"])),
        Red(Rules.CiGate, "CI step only in a comment", () => Hooks.CiProblems(string.Join("\n", Hooks.CiRequired.Select(r => r.Contains("doctor", StringComparison.Ordinal) ? "# " + r : r).Append("os-a")), ["os-a"])),
        Red(Rules.CiGate, "CI workflow misses an OS that branch protection requires", () => Hooks.CiProblems(string.Join("\n", Hooks.CiRequired), ["os-a"])),
        Green(Rules.CiGate, "CI workflow runs every gate", () => Hooks.CiProblems(string.Join("\n", Hooks.CiRequired.Append("os-a")), ["os-a"])),
        Red(Rules.AdrSections, "draft without the rejected options", () => IdsCommands.AdrSectionProblems([("d.md", "# X\n## 배경\n## 결정\n## 결과\n")])),
        Green(Rules.AdrSections, "draft with every section", () => IdsCommands.AdrSectionProblems([("d.md", "# X\n## 배경\n## 결정\n## 기각한 안\n## 결과\n")])),
        Red(Rules.ResearchFrozen, "research document edited after its snapshot", () => One(IdsCommands.ResearchFrozenProblem("r.md", "abc1234", "a\nb\n", "a\nc\n"))),
        Green(Rules.ResearchFrozen, "correction line added to a research document", () => One(IdsCommands.ResearchFrozenProblem("r.md", "abc1234", "a\nb\n", "a\nb\n> 정정(2026-12-10): x\n"))),
        Red(Rules.PermissiveEvidence, "permissive code without a source commit", () => IdsCommands.PermissiveEvidenceProblems([("x.cs", "// from reference/permissive/CsCheck/Gen.cs")], "CsCheck")),
        Red(Rules.PermissiveEvidence, "permissive library missing from the notices", () => IdsCommands.PermissiveEvidenceProblems([("x.cs", "// from reference/permissive/CsCheck/Gen.cs @ 0123abc")], null)),
        Green(Rules.PermissiveEvidence, "permissive code with commit and notice", () => IdsCommands.PermissiveEvidenceProblems([("x.cs", "// from reference/permissive/CsCheck/Gen.cs @ 0123abc")], "## CsCheck")),
        Red(Rules.ReferenceBuild, "project reference into reference/", () => IdsCommands.ReferenceBuildProblems([("a.csproj", "<ProjectReference Include=\"../reference/permissive/x/x.csproj\" />")])),
        Red(Rules.ReferenceBuild, "file-based app pulling reference/", () => IdsCommands.ReferenceBuildProblems([("t.cs", "#:project reference/permissive/x")])),
        Green(Rules.ReferenceBuild, "builds that stay outside reference/", () => IdsCommands.ReferenceBuildProblems([("a.csproj", "<ProjectReference Include=\"../tools/LlmRun/LlmRun.csproj\" />"), ("reference/x/x.csproj", "<Compile Include=\"reference/y.cs\" />")])),
        Red(Rules.ProjectsBuilt, "project missing from the solution", () => LayoutCommands.ProjectsBuiltProblems(["tools/A/A.csproj", "tools/B/B.csproj"], """<Solution><Project Path="tools/A/A.csproj" /></Solution>""")),
        Red(Rules.ProjectsBuilt, "no solution", () => LayoutCommands.ProjectsBuiltProblems(["tools/A/A.csproj"], null)),
        Green(Rules.ProjectsBuilt, "every project in the solution", () => LayoutCommands.ProjectsBuiltProblems(["tools/A/A.csproj"], """<Solution><Folder Name="/tools/"><Project Path="tools\A\A.csproj" /></Folder></Solution>""")),
        Red(Rules.GithubSettings, "rebase merge left on", () => GithubCommands.SettingsProblems(Gh, Gh with { AllowRebaseMerge = true })),
        Red(Rules.GithubSettings, "a required check missing", () => GithubCommands.SettingsProblems(Gh, Gh with { RequiredChecks = ["check (a)"] })),
        Green(Rules.GithubSettings, "settings equal, checks in another order", () => GithubCommands.SettingsProblems(Gh, Gh with { RequiredChecks = ["check (b)", "check (a)"] })),
        Red(Rules.ReleaseClose, "repo draft left at close", () => QualityCommands.CloseObligations("0.2.0", true, "0.2.0", [], ["ssot/adr/draft-x.md"])),

        Red(Rules.CopyleftEvidence, "copyleft-inspired code without a record", () => IdsCommands.CopyleftEvidenceProblems([("src/engine/X.cs", "// idea: reference/copyleft/hypothesis/x.py")], _ => null)),
        Red(Rules.CopyleftEvidence, "record without reviewer", () => IdsCommands.CopyleftEvidenceProblems([("src/engine/X.cs", "// idea: reference/copyleft/hypothesis/x.py")], _ => "원본: abc1234\n")),
        Green(Rules.CopyleftEvidence, "record with reviewer and source commit", () => IdsCommands.CopyleftEvidenceProblems([("src/engine/X.cs", "// idea: reference/copyleft/hypothesis/x.py")], p => p == "src/engine/X.similarity.md" ? "리뷰어: 별도 에이전트 (claude-opus-5-5)\n원본: abc1234\n" : null)),

        Red(Rules.MatrixGenerated, "README table edited by hand", () => MatrixGenerated(r => r.Replace("| ○ 0/3 | 0.1.0 |", "| ● 3/3 | 0.1.0 |"))),
        Red(Rules.MatrixGenerated, "goal measures edited by hand", () => MatrixGenerated(r => r.Replace("| 측정 안 함 |", "| pass |"))),
        Red(Rules.MatrixGenerated, "README without region", () => MatrixGenerated(r => r.Replace(MatrixDoc.RegionStart, ""))),
        Green(Rules.MatrixGenerated, "repository README and doc", () => MatrixGenerated(r => r)),
        Red(Rules.CommitSubject, "no type", () => CommitProblems("add a thing")),
        Red(Rules.CommitSubject, "unknown type", () => CommitProblems("feature: add a thing")),
        Red(Rules.CommitSubject, "unknown scope", () => CommitProblems("feat(experiments): add a thing")),
        Red(Rules.CommitSubject, "final period", () => CommitProblems("feat: add a thing.")),
        Red(Rules.CommitSubject, "over 72 characters", () => CommitProblems("feat: " + new string('a', 67))),
        Green(Rules.CommitSubject, "scope from the list, 51 to 72 characters only warns", () => CommitProblems("feat(tools): " + new string('a', 45))),
        Green(Rules.CommitSubject, "breaking change marker", () => CommitProblems("feat(engine)!: drop the old entry point")),
        Green(Rules.CommitSubject, "merge commit is exempt", () => CommitProblems("Merge branch 'x'")),
        Red(Rules.CommitBody, "no blank second line", () => CommitProblems("feat: add a thing\n본문은 한국어로 쓴다.")),
        Red(Rules.CommitBody, "Korean line over 72 columns", () => CommitProblems("feat: add a thing\n\n" + string.Concat(Enumerable.Repeat("가나다 ", 13)))),
        Green(Rules.CommitBody, "Korean line at 72 columns", () => CommitProblems("feat: add a thing\n\n" + string.Concat(Enumerable.Repeat("가나다 ", 9)) + "가나다라a")),
        Green(Rules.CommitBody, "long word without spaces", () => CommitProblems("feat: add a thing\n\n본문은 한국어로 쓴다.\nhttps://example.com/" + new string('a', 80))),
        Red(Rules.CommitLanguage, "English body", () => CommitProblems("feat: add a thing\n\nAdd the thing because it was missing.\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>")),
        Green(Rules.CommitLanguage, "Korean body with English trailer", () => CommitProblems("feat: add a thing\n\n본문은 한국어로 쓴다.\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>")),
        Green(Rules.CommitLanguage, "subject only", () => CommitProblems("feat: add a thing\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>")),
        Red(Rules.CommitEvidenceRef, "unknown criterion", () => EvidenceProblems("feat: add a thing\n\n본문.\n\nCriterion: crit:no.such\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>", Evidence.Change.None)), // refs-ignore: 꼬리말 사례
        Red(Rules.CommitEvidenceRef, "experiment without prefix", () => EvidenceProblems("feat: add a thing\n\n본문.\n\nExperiment: red-check-value\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>", Evidence.Change.None)),
        Green(Rules.CommitEvidenceRef, "known criterion with its record", () => EvidenceProblems("feat: add a thing\n\n본문.\n\nCriterion: crit:runner.frameworks\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>", new(["runner.frameworks"], [], []))), // refs-ignore: 꼬리말 사례
        Green(Rules.CommitEvidenceRef, "requirement in OpenFastTrace form", () => EvidenceProblems("feat: add a thing\n\n본문.\n\nRequirement: req~cart-total~1\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>", Evidence.Change.None)),
        Red(Rules.CommitEvidence, "verdict record without trailer", () => EvidenceProblems("feat: add a thing\n\n본문.\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>", new(["runner.frameworks"], [], []))),
        Red(Rules.CommitEvidence, "trailer without record", () => EvidenceProblems("feat: add a thing\n\n본문.\n\nCriterion: crit:runner.frameworks\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>", Evidence.Change.None)), // refs-ignore: 꼬리말 사례
        Red(Rules.CommitEvidence, "experiment verdict without trailer", () => EvidenceProblems("feat: add a thing\n\n본문.\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>", new([], ["red-check-value"], []))),
        Red(Rules.CommitEvidence, "run records found by path without trailer", () => EvidenceProblems("feat: add a thing\n\n본문.\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>", Evidence.Diff(["experiments/red-check-value/results/runs.jsonl"], (_, before) => before ? null : "{}"))),
        Green(Rules.CommitEvidence, "run records with trailer", () => EvidenceProblems("feat: add a thing\n\n본문.\n\nExperiment: exp:red-check-value\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>", new([], [], ["red-check-value"]))), // refs-ignore: 꼬리말 사례
        Green(Rules.CommitEvidence, "no evidence change, no trailer", () => EvidenceProblems("feat: add a thing\n\n본문.\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>", Evidence.Change.None)),
        Red(Rules.CommitRounds, "third round", () => RoundProblems(Attack, Fix, Attack, Fix, Attack, Fix, Attack)),
        Red(Rules.CommitRounds, "third round with a delegated decision", () => RoundProblems(Fix, Attack, Fix, Attack, Fix, Attack + "|Q2")),
        Red(Rules.CommitRounds, "third round with a decision on another issue", () => RoundProblems(Fix, Attack, Fix, Attack, Fix, Attack + "|Q3")),
        Red(Rules.CommitRounds, "decision that does not exist", () => RoundProblems(Fix, Attack + "|Q4")),
        Red(Rules.CommitRounds, "the same decision twice", () => RoundProblems(Fix, Attack, Fix, Attack, Fix, Attack + "|Q1", Fix, Attack, Fix, Attack + "|Q1")),
        Red(Rules.CommitRounds, "third round after the decision", () => RoundProblems(Fix, Attack + "|Q1", Fix, Attack, Fix, Attack)),
        Green(Rules.CommitRounds, "first tests and two rounds", () => RoundProblems(Attack, Fix, Attack, Fix, Attack, Fix)),
        Green(Rules.CommitRounds, "tests in a row are one round", () => RoundProblems(Fix, Attack, Attack, Attack, Attack)),
        Green(Rules.CommitRounds, "fixes outside the product are no round", () => RoundProblems("fix(tools): x|tools/A.cs", Attack, "fix(tools): x|tools/A.cs", Attack, "fix(tools): x|tools/A.cs", Attack)),
        Green(Rules.CommitRounds, "maintainer's decision on this issue", () => RoundProblems(Fix, Attack, Fix, Attack, Fix, Attack + "|Q1")),
        Red(Rules.TutorialSnippet, "block differs from the region", () => Tutorial("<!-- snippet: src/Order.cs#total -->\n```csharp\npublic decimal Total => 1m;\n\npublic int Count => 0;\n```", OrderFile)),
        Red(Rules.TutorialSnippet, "block is longer than the region", () => Tutorial("<!-- snippet: src/Order.cs#total -->\n```csharp\npublic decimal Total => 0m;\n\npublic int Count => 0;\nextra\n```", OrderFile)),
        Red(Rules.TutorialSnippet, "region missing", () => Tutorial("<!-- snippet: src/Order.cs#none -->\n```csharp\nx\n```", OrderFile)),
        Red(Rules.TutorialSnippet, "source missing", () => Tutorial("<!-- snippet: src/Gone.cs -->\n```csharp\nx\n```", OrderFile)),
        Red(Rules.TutorialSnippet, "marker not right before a block", () => Tutorial("<!-- snippet: src/Order.cs -->\n\n```text\nx\n```", OrderFile)),
        Green(Rules.TutorialSnippet, "dedented region equals the block", () => Tutorial("<!-- snippet: src/Order.cs#total -->\n```csharp\npublic decimal Total => 0m;\n\npublic int Count => 0;\n```", OrderFile)),
        Green(Rules.TutorialSnippet, "whole file equals the block", () => Tutorial("<!-- snippet: requirements/a.req.md -->\n```markdown\n# A\n\n<!-- note -->\n```", ("tutorials/t/requirements/a.req.md", "# A\r\n\r\n<!-- note -->\r\n"))),

        Red(Rules.TutorialLocal, "path leaves the tutorial folder", () => Tutorial("<!-- snippet: ../other/src/Order.cs -->\n```csharp\nx\n```", ("tutorials/other/src/Order.cs", "x"))),
        Red(Rules.TutorialLocal, "absolute path", () => Tutorial("<!-- snippet: /tutorials/t/src/Order.cs -->\n```csharp\nx\n```", OrderFile)),
        Green(Rules.TutorialLocal, "path with .. that stays inside", () => Tutorial("<!-- snippet: src/../src/Order.cs#total -->\n```csharp\npublic decimal Total => 0m;\n\npublic int Count => 0;\n```", OrderFile)),

        Red(Rules.TutorialMarker, "csharp block without a marker", () => Tutorial("text\n\n```csharp\nvar x = 1;\n```")),
        Red(Rules.TutorialMarker, "cs block without a marker", () => Tutorial("```cs\nvar x = 1;\n```")),
        Green(Rules.TutorialMarker, "shell and xml blocks need no marker", () => Tutorial("```sh\ndotnet test\n```\n\n```xml\n<A />\n```")),
        Green(Rules.TutorialMarker, "csharp text inside another fence is not a block", () => Tutorial("````markdown\n```csharp\nvar x = 1;\n```\n````")),

        Red(Rules.TutorialReportArgs, "unknown argument", () => ReportLine("dotnet proofmark report --results r --session s --out x")),
        Red(Rules.TutorialReportArgs, "valued argument without a value", () => ReportLine("dotnet proofmark report --results r --session s --project")),
        Red(Rules.TutorialReportArgs, "argument given twice", () => ReportLine("dotnet proofmark report --results r --session s --record --record --project p")),
        Red(Rules.TutorialReportArgs, "results missing", () => ReportLine("dotnet proofmark report --project p --session s")),
        Red(Rules.TutorialReportArgs, "neither report nor test", () => ReportLine("dotnet proofmark check --results r")),
        Red(Rules.TutorialReportArgs, "unknown argument in a README", () => Tutorial("```sh\ndotnet test\ndotnet proofmark report --results r --session s --verbose\n```")),
        // Q444: 세션 없는 report는 판정하지 않는다(64). README가 쓰는 명령은 proofmark test이고, report는 --session과 함께만 쓴다.
        Red(Rules.TutorialReportArgs, "report without a session", () => ReportLine("dotnet proofmark report --results r --project p")),
        Red(Rules.TutorialReportArgs, "record through report without a session", () => ReportLine("dotnet proofmark report --results tests/A/bin/Debug/net11.0/proofmark --project tests/A --record")),
        Red(Rules.TutorialReportArgs, "test with an unknown argument before --", () => ReportLine("dotnet proofmark test --project tests/A")),
        Red(Rules.TutorialReportArgs, "test with a session", () => ReportLine("dotnet proofmark test --session s")),
        Red(Rules.TutorialReportArgs, "test argument given twice", () => ReportLine("dotnet proofmark test --record --record")),
        Red(Rules.TutorialReportArgs, "test results without a value", () => ReportLine("dotnet proofmark test --results -- --project tests/A")),
        Green(Rules.TutorialReportArgs, "tutorial red line", () => ReportLine("dotnet proofmark test --record -- --project tests/A -p:RedStub=zero")),
        Green(Rules.TutorialReportArgs, "tutorial green line", () => ReportLine("dotnet proofmark test -- --project tests/A")),
        Green(Rules.TutorialReportArgs, "test alone", () => ReportLine("dotnet proofmark test")),
        Green(Rules.TutorialReportArgs, "dotnet test arguments after -- are not checked", () => ReportLine("dotnet proofmark test --results \"r s\" -- --results x --frobnicate --record --record")),
        Green(Rules.TutorialReportArgs, "every accepted report argument", () => ReportLine("dotnet proofmark report --results \"r s\" --session s --project p --record --retrofit --no-gates")),
        Green(Rules.TutorialReportArgs, "test in a README", () => Tutorial("```sh\ndotnet proofmark test --record -- --project tests/A -p:RedStub=zero\ndotnet proofmark test -- --project tests/A\n```")),

        Red(Rules.TutorialRed, "failed without a replay command", () => Tutorials.Tutorials.RedProblems("p", "zero", 1, "error CS1002: ; expected", 2)),
        Red(Rules.TutorialRed, "report ended with a usage error", () => Tutorials.Tutorials.RedProblems("p", "zero", 0, "", 64)),
        Red(Rules.TutorialRed, "report could not write records", () => Tutorials.Tutorials.RedProblems("p", "zero", 0, "", 73)),
        Green(Rules.TutorialRed, "refuted with a replay command", () => Tutorials.Tutorials.RedProblems("p", "negative", 2, "  Replay: dotnet test -e PROOFMARK_REPLAY=pm1.abc\n", 1)),
        Green(Rules.TutorialRed, "stub that passes leaves work", () => Tutorials.Tutorials.RedProblems("p", "zero", 0, "passed", 2)),

        Red(Rules.TutorialRecords, "committed record changed", () => Tutorials.Tutorials.RecordProblems("p", " M p/.proofmark/red/A.json\n")),
        Red(Rules.TutorialRecords, "new record", () => Tutorials.Tutorials.RecordProblems("p", "?? p/.proofmark/red/B.json\n")),
        Green(Rules.TutorialRecords, "records reproduced", () => Tutorials.Tutorials.RecordProblems("p", "")),

        Red(Rules.TutorialGreen, "property not proven", () => Tutorials.Tutorials.GreenProblems("p", 0, 2, """{"properties":[{"id":"A.p","verdict":"not-proven","red":"missing"}]}""")),
        Red(Rules.TutorialGreen, "tests fail on the implementation", () => Tutorials.Tutorials.GreenProblems("p", 2, 0, ProvenReport)),
        Red(Rules.TutorialGreen, "report without properties", () => Tutorials.Tutorials.GreenProblems("p", 0, 0, """{"properties":[]}""")),
        Red(Rules.TutorialGreen, "report is not JSON", () => Tutorials.Tutorials.GreenProblems("p", 0, 0, "")),
        Green(Rules.TutorialGreen, "every property proven", () => Tutorials.Tutorials.GreenProblems("p", 0, 0, ProvenReport)),

        Red(Rules.TutorialReadme, "usage error", () => One(Tutorials.Tutorials.ReadmeCommandProblem("README.md:3", 64))),
        Green(Rules.TutorialReadme, "verdict exit", () => One(Tutorials.Tutorials.ReadmeCommandProblem("README.md:3", 2))),

        Red(Rules.TutorialStubRefutes, "no stub refutes a proven property", () => Tutorials.Tutorials.RefutedProblems("p", [("zero", """{"properties":[{"id":"A.p","verdict":"not-proven"}]}""")], ProvenReport)),
        Red(Rules.TutorialStubRefutes, "no stubs", () => Tutorials.Tutorials.RefutedProblems("p", [], ProvenReport)),
        Red(Rules.TutorialStubRefutes, "stub report is not JSON", () => Tutorials.Tutorials.RefutedProblems("p", [("zero", "")], ProvenReport)),
        Green(Rules.TutorialStubRefutes, "one stub passes, another refutes", () => Tutorials.Tutorials.RefutedProblems("p", [("zero", """{"properties":[{"id":"A.p","verdict":"not-proven"}]}"""), ("negative", """{"properties":[{"id":"A.p","verdict":"failed"}]}""")], ProvenReport)),
    ];
}
