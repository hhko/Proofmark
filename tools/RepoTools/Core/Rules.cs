namespace RepoTools.Core;

/// <summary>도구가 강제하는 규칙 하나. 키는 "명령#이름"이고, 그 규칙을 어긴 문제 메시지는 "[키] "로 시작한다.</summary>
internal sealed record Rule(string Key, string Reason)
{
    /// <summary>설명 문장은 Messages/&lt;언어&gt;.json의 "rule.&lt;키&gt;"에 있다.</summary>
    public string Text => Msg.T("rule." + Key);
}

/// <summary>
/// 도구가 강제하는 규칙의 목록(ADR 0010). 규칙의 주인은 이 코드이고, 설명은 `dotnet tasks.cs -- rules`가 보여 준다.
/// 규칙마다 도구 테스트(tools/RepoTools.Tests)에 어기는 사례(반드시 이 키로 실패)와 지키는 사례(이 키로 실패하지 않음)가 하나 이상 있어야 한다.
/// 먼저 실패하는 것을 보지 못한 규칙은 강제된다고 말하지 않는다.
/// </summary>
internal static class Rules
{
    public static readonly Rule ProseRef = new("refs check#prose-ref", "ADR 0008");
    public static readonly Rule Annotation = new("refs check#annotation", "ADR 0010");
    public static readonly Rule DecisionReason = new("refs check#decision-reason", "ADR 0009");
    public static readonly Rule AdrFile = new("refs check#adr-file", "ADR 0009");
    public static readonly Rule AdrRelation = new("refs check#adr-relation", "ADR 0009");
    public static readonly Rule AdrFrozen = new("refs check#adr-frozen", "ADR 0009");
    public static readonly Rule Snapshot = new("refs check#snapshot", "ADR 0009");
    public static readonly Rule PathLink = new("refs check#link", "ADR 0016");
    public static readonly Rule InterviewFile = new("interview check#file", "ADR 0008");
    public static readonly Rule InterviewRelation = new("interview check#relation", "ADR 0009");
    public static readonly Rule InterviewLink = new("interview check#link", "ADR 0016");
    public static readonly Rule InterviewCited = new("interview check#cited", "ADR 0008");
    public static readonly Rule InterviewGenerated = new("interview check#generated", "ADR 0008");
    public static readonly Rule RootRegistered = new("layout check#root-registered", "ADR 0007");
    public static readonly Rule RecordAppendOnly = new("layout check#record-append-only", "ADR 0006");
    public static readonly Rule ProductExperiment = new("layout check#product-experiment", "ADR 0007");
    public static readonly Rule ExperimentLifecycle = new("experiments check#lifecycle", "ADR 0007");
    public static readonly Rule CriteriaFile = new("criteria lint#file", "ADR 0006");
    public static readonly Rule CriteriaChange = new("criteria lint#change", "ADR 0006");
    public static readonly Rule RoadmapGenerated = new("roadmap check#generated", "ADR 0006");
    public static readonly Rule ReleaseVerdict = new("release check#verdict", "ADR 0010");
    public static readonly Rule Schema = new("ssot validate#schema", DocSyntax.Commit + " 4aa6e08");
    public static readonly Rule MessagesParity = new("messages check#parity", "ADR 0010");
    public static readonly Rule ReferenceSources = new("reference check#sources", "ADR 0010");
    public static readonly Rule MatrixData = new("matrix check#data", "ADR 0013");
    public static readonly Rule MatrixGenerated = new("matrix check#generated", "ADR 0013");
    public static readonly Rule MilestonePlan = new("matrix check#plan", "ADR 0017");
    public static readonly Rule LocalSetup = new("hooks check#setup", "ADR 0019");
    public static readonly Rule CiGate = new("hooks check#ci", "ADR 0019");
    public static readonly Rule PushBranch = new("hooks pre-push#main", "ADR 0019");
    public static readonly Rule DraftReason = new("refs check#draft-reason", "ADR 0019");
    public static readonly Rule MilestoneProse = new("refs check#milestone-prose", "ADR 0019");
    public static readonly Rule SsotEntry = new("layout check#ssot-entry", "ADR 0019");
    public static readonly Rule LlmHarness = new("experiments check#llm-harness", "ADR 0019");
    public static readonly Rule CopyleftEvidence = new("refs check#copyleft-evidence", "ADR 0019");
    public static readonly Rule AdrScope = new("refs check#adr-scope", "ADR 0020");
    public static readonly Rule AdrSections = new("refs check#adr-sections", "ADR 0019");
    public static readonly Rule ResearchFrozen = new("refs check#research-frozen", "ADR 0019");
    public static readonly Rule PermissiveEvidence = new("refs check#permissive-evidence", "ADR 0019");
    public static readonly Rule ReferenceBuild = new("reference check#no-build", "ADR 0019");
    public static readonly Rule ProjectsBuilt = new("layout check#projects-built", "ADR 0019");
    public static readonly Rule GithubSettings = new("github check#settings", "ADR 0019");
    public static readonly Rule ReleaseClose = new("release check#close", "ADR 0019");
    public static readonly Rule CommitSubject = new("commits check#subject", "ADR 0011");
    public static readonly Rule CommitBody = new("commits check#body", "ADR 0011");
    public static readonly Rule CommitLanguage = new("commits check#language", "ADR 0011");
    public static readonly Rule CommitEvidenceRef = new("commits check#evidence-ref", "ADR 0011");
    public static readonly Rule CommitEvidence = new("commits check#evidence", "ADR 0011");
    public static readonly Rule CommitRounds = new("commits check#rounds", DocSyntax.Commit + " 1939131");
    public static readonly Rule TutorialSnippet = new("tutorial check#snippet", "ADR 0007");
    public static readonly Rule TutorialLocal = new("tutorial check#local", "ADR 0007");
    public static readonly Rule TutorialMarker = new("tutorial check#marker", "ADR 0007");
    public static readonly Rule TutorialReportArgs = new("tutorial check#report-args", "ADR 0006");
    public static readonly Rule TutorialRed = new("tutorial run#red", "ADR 0006");
    public static readonly Rule TutorialRecords = new("tutorial run#records", "ADR 0006");
    public static readonly Rule TutorialGreen = new("tutorial run#green", "ADR 0006");
    public static readonly Rule TutorialReadme = new("tutorial run#readme", "ADR 0006");
    public static readonly Rule TutorialStubRefutes = new("tutorial run#stub-refutes", "ADR 0006");

    /// <summary>모든 규칙. 위 필드보다 뒤에 둔다(정적 필드는 선언 순서로 초기화된다).</summary>
    public static readonly Rule[] All =
    [
        ProseRef,
        Annotation,
        DecisionReason,
        AdrFile,
        AdrRelation,
        AdrFrozen,
        Snapshot,
        PathLink,
        InterviewFile,
        InterviewRelation,
        InterviewLink,
        InterviewCited,
        InterviewGenerated,
        RootRegistered,
        RecordAppendOnly,
        ProductExperiment,
        ExperimentLifecycle,
        CriteriaFile,
        CriteriaChange,
        RoadmapGenerated,
        ReleaseVerdict,
        Schema,
        MessagesParity,
        ReferenceSources,
        MatrixData,
        MatrixGenerated,
        MilestonePlan,
        LocalSetup,
        CiGate,
        PushBranch,
        DraftReason,
        MilestoneProse,
        SsotEntry,
        LlmHarness,
        ReleaseClose,
        AdrScope,
        AdrSections,
        ResearchFrozen,
        PermissiveEvidence,
        ReferenceBuild,
        GithubSettings,
        ProjectsBuilt,
        CopyleftEvidence,
        CommitSubject,
        CommitBody,
        CommitLanguage,
        CommitEvidenceRef,
        CommitEvidence,
        CommitRounds,
        TutorialSnippet,
        TutorialLocal,
        TutorialMarker,
        TutorialReportArgs,
        TutorialRed,
        TutorialRecords,
        TutorialGreen,
        TutorialReadme,
        TutorialStubRefutes,
    ];

    /// <summary>규칙을 어긴 문제 메시지. 규칙 객체만 받으므로 등록하지 않은 규칙으로는 태그할 수 없다(컴파일 오류).</summary>
    public static string Tag(Rule rule, string message) => $"[{rule.Key}] {message}";

    public static int List(Args a)
    {
        a.Only();
        foreach (var g in All.GroupBy(r => r.Key[..r.Key.IndexOf('#')]))
        {
            Console.WriteLine(g.Key);
            foreach (var r in g) Console.WriteLine(Msg.T("rules.line", ("p", r.Key[(r.Key.IndexOf('#') + 1)..]), ("text", r.Text), ("reason", r.Reason.StartsWith(DocSyntax.Commit + " ", StringComparison.Ordinal) ? Msg.T("rules.commit", ("hash", r.Reason[(DocSyntax.Commit.Length + 1)..])) : r.Reason)));
        }
        Console.WriteLine(Msg.T("rules.summary", ("length", All.Length)));
        Console.WriteLine(Msg.T("rules.build"));
        return 0;
    }
}
