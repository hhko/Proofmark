using System.Text.RegularExpressions;
using RepoTools.Core;
using RepoTools.Ids;
using RepoTools.Interview;

namespace RepoTools.Tests;

/// <summary>인터뷰에서 정한 것의 문서 생성(docs/interview/). 규칙의 사례는 RuleCases에 있다.</summary>
[TestClass]
public sealed partial class InterviewTests
{
    static readonly Interview.Interview.RenderContext Context = new([new ItemTopic("one", "주제"), new ItemTopic("two", "다른 주제")], [new("0.1.0", "처음", "", [], []), new("0.2.0", "다음", "", [], [])], "o/r",
        new Dictionary<string, string> { ["0008"] = "ssot/adr/0008-x.md" }, Links.Expand(["docs/x.md", "src/X.cs"]), new[] { (Id: 7, Path: "src/X.cs"), (Id: 7, Path: "docs/x.md") }.ToLookup(x => x.Id, x => x.Path)); // refs-ignore: 사례용 ADR 경로

    static InterviewItem Question(int id, int[]? replaces = null, int[]? amends = null, int[]? related = null, string topic = "주제") => RuleCases.Question(id, replaces, amends, related, topic);

    static SortedDictionary<string, string> Render(params InterviewItem[] items) => Interview.Interview.Render(items, Context);

    [GeneratedRegex(@"\]\((?<f>[a-z-]+\.md|README\.md)?(?:#(?<a>q\d+))?\)")]
    private static partial Regex InnerLink();

    /// <summary>저장소의 원본으로 만든 문서에서, 문서 사이의 링크와 주소(#qn)가 모두 실재한다.</summary>
    [TestMethod]
    public void EveryInnerLinkOfTheRepositoryResolves()
    {
        List<string> problems = [];
        var topics = Ids.Ids.LoadItemTypes().Types.Single(t => t.Id == "interview").Topics!;
        var items = Interview.Interview.Parse(Interview.Interview.ReadSource(), topics.Select(t => t.Title), IdsCommands.MilestoneIds(), problems);
        Assert.IsEmpty(problems);
        var docs = InterviewCommands.Render(items, InterviewCommands.CitingFiles());
        var broken = docs.SelectMany(d => InnerLink().Matches(d.Value).Where(m =>
        {
            var target = m.Groups["f"].Success ? Interview.Interview.DocDir + "/" + m.Groups["f"].Value : d.Key;
            return !docs.TryGetValue(target, out var text) || (m.Groups["a"].Success && !text.Contains($"<a name=\"{m.Groups["a"].Value}\"></a>", StringComparison.Ordinal));
        }).Select(m => d.Key + " " + m.Value)).ToList();
        Assert.IsEmpty(broken, string.Join("\n", broken));
        Assert.HasCount(items.Count, docs.Values.SelectMany(t => Regex.Matches(t, "<a name=\"q")));
    }

    /// <summary>상태와 반대 방향은 새 결정 쪽에 적은 관계에서 계산한다. 다시 바뀐 결정은 마지막 번호를 가리킨다.</summary>
    [TestMethod]
    public void StatesAndReverseRelationsAreComputed()
    {
        var docs = Render(Question(1), Question(2, replaces: [1]), Question(3, replaces: [2], related: [1]), Question(4, topic: "다른 주제"), Question(5, amends: [4], topic: "다른 주제"),
            Question(6) with { Ended = Interview.Interview.Withdrawn });
        var index = docs["docs/interview/README.md"];
        StringAssert.Contains(index, "\n## 주제\n\n- [Q3](one.md#q3) 질문 3\n\n바뀌거나 거둔 결정:\n\n- [Q1](one.md#q1) 질문 1 (바뀜, 지금은 [Q3](one.md#q3))\n- [Q2](one.md#q2) 질문 2 (바뀜, 지금은 [Q3](one.md#q3))\n- [Q6](one.md#q6) 질문 6 (거둠)\n"); // refs-ignore: 사례용 번호
        StringAssert.Contains(index, "- [Q4](two.md#q4) 질문 4 (일부 바뀜: [Q5](two.md#q5))\n"); // refs-ignore: 사례용 번호
        var one = docs["docs/interview/one.md"];
        StringAssert.Contains(one, "## Q1. 질문 1\n\n`바뀜` · 2026-12-20 · 메인테이너가 정함\n\n> **이 결정을 바꾼 결정:** [Q2](#q2) 질문 2\n"); // refs-ignore: 사례용 번호
        StringAssert.Contains(one, "- 이 결정을 참고한 것: [Q3](#q3)\n"); // refs-ignore: 사례용 번호
        StringAssert.Contains(one, "- 이 결정이 바꾼 것: [Q2](#q2)\n- 참고한 결정: [Q1](#q1)\n"); // refs-ignore: 사례용 번호
        StringAssert.Contains(docs["docs/interview/two.md"], "> **일부를 바꾼 결정:** [Q5](#q5) 질문 5\n"); // refs-ignore: 사례용 번호
    }

    /// <summary>글이 Markdown으로 깨지지 않는다: 백틱 밖의 꺾쇠, 별표, 물결표. 안과 그 이유는 줄을 나눈다. 글 속의 번호는 링크가 된다.</summary>
    [TestMethod]
    public void TextIsSafeMarkdownAndReasonsStandApart()
    {
        var text = Render(Question(1), Question(2) with
        {
            Decision = "Gen<T>와 `Gen<T>`, src/*/a, T1~T3. Q1이 먼저다. `Q1`은 그대로.", // refs-ignore: 사례용 번호
            Options = [new("마침표 없는 안", true, "까닭"), new("다른 안", false)],
        })["docs/interview/one.md"];
        StringAssert.Contains(text, "**결정:** Gen\\<T>와 `Gen<T>`, src/\\*/a, T1\\~T3. [Q1](#q1)이 먼저다. `Q1`은 그대로.\n"); // refs-ignore: 사례용 번호
        StringAssert.Contains(text, "- **택함:** 마침표 없는 안\n  - 이유: 까닭\n- **버림:** 다른 안\n");
    }

    [TestMethod]
    public void LinksPointToGitHubAndTrackedPaths()
    {
        var text = Render(Question(1) with { Issues = [7], Pulls = [8], Files = ["docs/x.md"], Commits = ["1196fa1"], Adrs = ["0008"] })["docs/interview/one.md"];
        StringAssert.Contains(text, "- 이슈와 PR: [#7](https://github.com/o/r/issues/7), [PR #8](https://github.com/o/r/pull/8)\n- ADR: [`ADR 0008`](../../ssot/adr/0008-x.md)\n- 담은 파일: [`docs/x.md`](../../docs/x.md)\n- 커밋: [`1196fa1`](https://github.com/o/r/commit/1196fa1)\n"); // refs-ignore: 사례용 ADR 경로
    }

    /// <summary>번호를 인용한 파일은 원본에 적지 않고 찾는다. 담은 파일로 적은 것은 되풀이하지 않는다.</summary>
    [TestMethod]
    public void CitingFilesAreComputed()
    {
        var text = Render(Question(7) with { Files = ["docs/x.md"] })["docs/interview/one.md"];
        StringAssert.Contains(text, "- 담은 파일: [`docs/x.md`](../../docs/x.md)\n- 인용한 파일: [`src/X.cs`](../../src/X.cs)\n");
    }

    /// <summary>위임한 결정과, 정한 사람에 덧붙인 말이 있는 결정이 최근 것부터 나온다.</summary>
    [TestMethod]
    public void DelegatedDecisionsAreListed()
    {
        var text = Render(Question(1) with { By = Interview.Interview.Delegated }, Question(2), Question(3) with { ByNote = "일부는 위임" })["docs/interview/delegated.md"];
        StringAssert.Contains(text, "\n- [Q3](one.md#q3) 질문 3\n  - 결정 3 (메인테이너가 정함(일부는 위임))\n- [Q1](one.md#q1) 질문 1\n  - 결정 1\n"); // refs-ignore: 사례용 번호
        Assert.DoesNotContain("[Q2]", text); // refs-ignore: 사례용 번호
    }

    /// <summary>마일스톤마다 그때 정한 것을 로드맵 순서로 모은다. 결정이 없는 마일스톤은 빼고, 마일스톤이 없는 결정은 끝에 둔다.</summary>
    [TestMethod]
    public void DecisionsAreGroupedByMilestone()
    {
        var docs = Render(Question(1), Question(2, replaces: [1]) with { Milestone = "0.1.0" }, Question(3, topic: "다른 주제") with { Milestone = "0.1.0" });
        var text = docs["docs/interview/milestones.md"];
        StringAssert.Contains(text, "\n## 0.1.0 처음\n\n- [Q2](one.md#q2) 질문 2\n- [Q3](two.md#q3) 질문 3\n\n## 마일스톤이 없을 때\n"); // refs-ignore: 사례용 번호
        StringAssert.Contains(text, "- [Q1](one.md#q1) 질문 1 (바뀜, 지금은 [Q2](one.md#q2))\n"); // refs-ignore: 사례용 번호
        Assert.DoesNotContain("0.2.0", text);
        StringAssert.Contains(docs["docs/interview/one.md"], "`지금 유효` · 2026-12-20 · 0.1.0 · 메인테이너가 정함\n");
        StringAssert.Contains(docs["docs/interview/README.md"], "](milestones.md)");
    }

    /// <summary>번호 100개마다 폴더 하나. 번호만 알면 경로를 안다.</summary>
    [TestMethod]
    [DataRow(1, "0001-0099/Q1.json")] // refs-ignore: 사례용 번호
    [DataRow(99, "0001-0099/Q99.json")]
    [DataRow(100, "0100-0199/Q100.json")]
    [DataRow(484, "0400-0499/Q484.json")]
    [DataRow(1000, "1000-1099/Q1000.json")] // refs-ignore: 사례용 번호
    [DataRow(12345, "12300-12399/Q12345.json")]
    public void FolderFollowsFromTheNumber(int id, string path) => Assert.AreEqual("ssot/interview/" + path, Interview.Interview.PathOf(id));

    /// <summary>interview add가 쓰는 글: 한글을 그대로 두고 줄 끝은 LF다. 다시 읽으면 같다. 건너뛴 번호는 쓰지 않는다.</summary>
    [TestMethod]
    public void WrittenSourceIsReadableAndStable()
    {
        var text = Interview.Interview.Write(Question(477, amends: [473]) with { Reason = "\"증명됨\" <T>" });
        StringAssert.Contains(text, "\n  \"question\": \"질문 477\",\n");
        StringAssert.Contains(text, "\\\"증명됨\\\" <T>");
        Assert.DoesNotContain("\r", text);
        Assert.EndsWith("}\n", text);
        Assert.AreEqual(text, Interview.Interview.Write(Interview.Interview.Parse([("0400-0499/Q477.json", text)], ["주제"], (HashSet<string>)[], []).Single())); // refs-ignore: 사례용 번호
        Assert.AreEqual(487, Interview.Interview.NextId([1, 486, 477]));
    }
}
