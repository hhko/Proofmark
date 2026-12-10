namespace RepoTools.Core;

/// <summary>
/// 저장소 문서의 문법 표식. 도구는 이 문자열을 문서에서 읽거나 문서에 쓴다. 출력 문장이 아니라 문서의 일부라서
/// 출력 언어(REPOTOOLS_LANG)와 상관없이 저장소 문서의 언어(한국어)로 고정이다. 범위는 Msg.cs 머리 주석.
/// </summary>
internal static class DocSyntax
{
    /// <summary>규칙 줄의 근거 표시: (검사: 키 | 리뷰) (이유: `ADR NNNN` | 커밋 hash).</summary>
    public const string Check = "검사";
    public const string Reason = "이유";
    public const string Review = "리뷰";
    public const string Commit = "커밋";

    public const string AnnotationPattern = @"\((?<k>" + Check + "|" + Reason + @"): (?<v>[^()]+)\)";
    public const string CommitItemPattern = "^" + Commit + " (?<h>[0-9a-f]{7,40})$";

    /// <summary>연구 문서의 첫머리 줄: &gt; 스냅숏(YYYY-MM-DD, 커밋 hash 기준).</summary>
    public const string SnapshotPattern = @"^> 스냅숏\((?<date>\d{4}-\d{2}-\d{2}), " + Commit + @" (?<commit>[0-9a-f]{7,40}) 기준\)";

    /// <summary>동결 뒤에도 더할 수 있는 정정 줄의 머리.</summary>
    /// <summary>copyleft 비교 기록(&lt;이름&gt;.similarity.md)의 필수 줄 머리: 비교한 사람과 비교한 원본 커밋.</summary>
    public const string SimilarityReviewer = "리뷰어:";
    public const string SimilaritySource = "원본:";

    public const string ErrataPrefix = "> 정정(";

    /// <summary>ADR 초안의 절 제목(## 뒤). ADR은 이유만 담는다.</summary>
    public static readonly string[] AdrSections = ["배경", "결정", "기각한 안", "결과"];

    /// <summary>옛 ADR 파일 안에서 도구가 쓰는 구역(대체·보완 표시). 동결 검사는 이 구역을 빼고 비교한다.</summary>
    public const string BannerStart = "<!-- 생성: refs render. 직접 고치지 마세요 -->";
    public const string BannerEnd = "<!-- /생성 -->";

    /// <summary>AGENTS.md에서 ADR 없는 결정 목록을 시작하는 줄.</summary>
    public const string DecisionHeading = "ADR 없는 결정";

    /// <summary>README.md에서 약속 목록의 제목. roadmap.json promises와 이름·순서를 대조한다.</summary>
    public const string PromisesHeading = "## 세 가지 약속";
}
