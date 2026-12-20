using System.Text;
using System.Text.RegularExpressions;
using RepoTools.Core;
using RepoTools.Ids;
using RepoTools.Quality;

namespace RepoTools.Interview;

/// <summary>docs/interview/ 생성. 저장소 문서를 쓰는 코드라 문장은 저장소 문서 언어로 고정이다(출력 언어와 무관, Msg.cs 머리 주석).</summary>
internal static partial class Interview
{
    const string IndexName = "README.md";
    const string DelegatedName = "delegated.md";
    const string MilestonesName = "milestones.md";
    const string Generated = "<!-- 생성됨: ssot/interview/ → dotnet tasks.cs -- interview render. 직접 편집하지 마세요. -->\n";
    const string ToIndex = $"[색인으로]({IndexName})";

    /// <summary>문서 밖에서 오는 값: 주제(item-types.json), 마일스톤(roadmap.json의 순서), GitHub 저장소 이름(github.json), ADR 번호마다의 파일 경로, 추적하는 경로, 번호마다 그 번호를 인용한 파일.</summary>
    internal sealed record RenderContext(IReadOnlyList<ItemTopic> Topics, IReadOnlyList<Milestone> Milestones, string GithubRepo, IReadOnlyDictionary<string, string> AdrPaths, HashSet<string> Tracked, ILookup<int, string> CitedIn);

    /// <summary>docs/interview/의 모든 문서(저장소 경로 → 내용). 원본이 같으면 결과가 같다(순수 함수). Parse와 RelationProblems를 통과한 원본만 받는다.</summary>
    public static SortedDictionary<string, string> Render(IReadOnlyList<InterviewItem> items, RenderContext context) => new Book(items, context).Render();

    sealed partial class Book(IReadOnlyList<InterviewItem> items, RenderContext context)
    {
        readonly Dictionary<int, InterviewItem> _byId = items.ToDictionary(i => i.Id);
        readonly Dictionary<string, string> _files = context.Topics.ToDictionary(t => t.Title, t => t.Id + ".md", StringComparer.Ordinal);
        readonly ILookup<int, int> _replacedBy = Reverse(items, i => i.Replaces);
        readonly ILookup<int, int> _amendedBy = Reverse(items, i => i.Amends);
        readonly ILookup<int, int> _citedBy = Reverse(items, i => i.Related);

        static ILookup<int, int> Reverse(IEnumerable<InterviewItem> items, Func<InterviewItem, List<int>?> targets) =>
            items.SelectMany(i => (targets(i) ?? []).Select(t => (Target: t, i.Id))).ToLookup(x => x.Target, x => x.Id);

        public SortedDictionary<string, string> Render()
        {
            SortedDictionary<string, string> docs = [with(StringComparer.Ordinal)];
            void Add(string name, string text) => docs[$"{DocDir}/{name}"] = Generated + text.TrimEnd('\n') + "\n";
            foreach (var t in context.Topics) Add(_files[t.Title], Topic(t));
            Add(DelegatedName, DelegatedList());
            Add(MilestonesName, MilestoneList());
            Add(IndexName, Index());
            return docs;
        }

        bool Over(InterviewItem i) => i.Ended is not null || _replacedBy.Contains(i.Id);

        string State(InterviewItem i) => i.Ended == Withdrawn ? "거둠" : Over(i) ? "바뀜" : _amendedBy.Contains(i.Id) ? "일부 바뀜" : "지금 유효";

        static string Who(InterviewItem i) => i.By switch
        {
            Maintainer => "메인테이너가 정함",
            Delegated => "위임받아 에이전트가 정함",
            _ => "누가 정했는지 기록에서 확인하지 못함",
        } + (i.ByNote is null ? "" : $"({Prose(i.ByNote)})");

        string Title(InterviewItem i) => Prose(i.Title ?? i.Question);

        string Q(int id, string here) => _byId.TryGetValue(id, out var i) ? $"[Q{id}]({(_files[i.Topic] is var f && f == here ? "" : f)}#q{id})" : $"Q{id}";

        string Qs(IEnumerable<int> ids, string here) => string.Join(", ", ids.Order().Select(x => Q(x, here)));

        /// <summary>바뀐 결정을 끝까지 따라간 번호. 바꾼 결정도 다시 바뀌었으면 그다음을 본다. 관계가 늘 앞 번호를 가리키므로 끝난다.</summary>
        IEnumerable<int> Latest(int id) => _replacedBy[id].SelectMany(n => _replacedBy.Contains(n) ? Latest(n) : [n]).Distinct();

        /// <summary>문장 속 번호를 링크로.</summary>
        string Linked(string text, string here) => Prose(text, m => Q(int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture), here));

        [GeneratedRegex("(`[^`]*`)")]
        private static partial Regex Code();

        /// <summary>원본의 글을 Markdown 문장으로. 백틱 밖의 &lt;이름&gt;은 HTML 태그로, * 와 ~ 는 강조와 취소선으로 읽히므로 막는다.</summary>
        static string Prose(string text, MatchEvaluator? mention = null) =>
            string.Concat(Code().Split(text.ReplaceLineEndings(" ")).Select(part =>
            {
                if (part.StartsWith('`') && part.EndsWith('`') && part.Length > 1) return part;
                var safe = part.Replace("<", "\\<").Replace("*", "\\*").Replace("~", "\\~").Replace("](", "]\\(");
                return mention is null ? safe : Mention().Replace(safe, mention);
            }));

        string Topic(ItemTopic topic)
        {
            var here = _files[topic.Title];
            var mine = items.Where(i => i.Topic == topic.Title).ToList();
            var sb = new StringBuilder($"# {topic.Title}\n\n결정 {mine.Count}개입니다. {ToIndex}\n");
            foreach (var i in mine) Entry(sb, i, here);
            return sb.ToString();
        }

        void Entry(StringBuilder sb, InterviewItem i, string here)
        {
            sb.Append($"\n<a name=\"q{i.Id}\"></a>\n## Q{i.Id}. {Title(i)}\n\n`{State(i)}` · {i.Date} · {(i.Milestone is null ? "" : i.Milestone + " · ")}{Who(i)}\n");
            foreach (var r in _replacedBy[i.Id].Order()) sb.Append($"\n> **이 결정을 바꾼 결정:** {Q(r, here)} {Title(_byId[r])}\n");
            foreach (var r in _amendedBy[i.Id].Order()) sb.Append($"\n> **일부를 바꾼 결정:** {Q(r, here)} {Title(_byId[r])}\n");
            if (i.Title is not null) sb.Append($"\n**질문:** {Linked(i.Question, here)}\n");
            sb.Append($"\n**결정:** {Linked(i.Decision, here)}\n");
            if (i.Reason is not null) sb.Append($"\n**이유:** {Linked(i.Reason, here)}\n");
            if (i.Background is not null) sb.Append($"\n**배경:** {Linked(i.Background, here)}\n");
            if (i.Options is { Count: > 0 } options)
            {
                sb.Append("\n**검토한 안**\n\n");
                foreach (var o in options)
                {
                    sb.Append($"- **{(o.Chosen ? "택함" : "버림")}:** {Linked(o.Text, here)}\n");
                    if (o.Why is not null) sb.Append($"  - 이유: {Linked(o.Why, here)}\n");
                }
            }
            var relations = Relations(i, here).ToList();
            if (relations.Count > 0) sb.Append("\n**관계**\n\n").AppendJoin("", relations.Select(r => $"- {r.Label}: {r.Links}\n"));
            sb.Append($"\n{ToIndex}\n");
        }

        IEnumerable<(string Label, string Links)> Relations(InterviewItem i, string here)
        {
            var url = $"https://github.com/{context.GithubRepo}";
            var doc = $"{DocDir}/{here}";
            (string Label, IEnumerable<string> Links)[] all =
            [
                ("이 결정이 바꾼 것", (i.Replaces ?? []).Order().Select(x => Q(x, here))),
                ("이 결정이 일부를 바꾼 것", (i.Amends ?? []).Order().Select(x => Q(x, here))),
                ("참고한 결정", (i.Related ?? []).Order().Select(x => Q(x, here))),
                ("이 결정을 참고한 것", _citedBy[i.Id].Order().Select(x => Q(x, here))),
                ("이슈와 PR", [.. (i.Issues ?? []).Select(n => $"[#{n}]({url}/issues/{n})"), .. (i.Pulls ?? []).Select(n => $"[PR #{n}]({url}/pull/{n})")]),
                ("ADR", (i.Adrs ?? []).Select(n => context.AdrPaths.TryGetValue(n, out var p) ? $"[`ADR {n}`]({Links.Up(doc)}{p})" : $"`ADR {n}`")),
                ("담은 파일", (i.Files ?? []).Select(p => Links.Link(p, doc, context.Tracked))),
                ("인용한 파일", context.CitedIn[i.Id].Except(i.Files ?? []).Order(StringComparer.Ordinal).Select(p => Links.Link(p, doc, context.Tracked))),
                ("커밋", (i.Commits ?? []).Select(h => $"[`{h}`]({url}/commit/{h})")),
            ];
            return all.Select(x => (x.Label, Links: string.Join(", ", x.Links))).Where(x => x.Links.Length > 0);
        }

        string Line(InterviewItem i, string here)
        {
            var latest = Qs(Latest(i.Id), here);
            var state = Over(i) ? $" ({State(i)}{(latest.Length > 0 ? $", 지금은 {latest}" : "")})"
                : _amendedBy.Contains(i.Id) ? $" ({State(i)}: {Qs(_amendedBy[i.Id], here)})" : "";
            return $"- {Q(i.Id, here)} {Title(i)}{state}\n";
        }

        /// <summary>색인: 주제마다 지금 유효한 것을 먼저, 바뀌거나 거둔 것을 뒤에.</summary>
        string Index()
        {
            var sb = new StringBuilder("# 인터뷰에서 정한 것\n\n");
            sb.Append("이슈, PR, 커밋, 코드가 `Qn`으로 적은 번호의 질문과 결정입니다. 번호는 에이전트와 메인테이너가 나눈 인터뷰의 질문 번호이고, 라운드가 바뀌어도 이어서 매깁니다.\n\n");
            sb.Append($"결정 {items.Count}개를 주제로 나누었습니다. 지금 유효한 것을 먼저, 바뀌거나 거둔 것을 뒤에 둡니다. 에이전트가 위임으로 정한 것만 모은 목록은 [따로](" + DelegatedName + ") 있고, 정한 때의 마일스톤으로 모은 [목록](" + MilestonesName + ")도 있습니다.\n\n");
            sb.Append("- **원문이 아닙니다:** 질문과 결정을 짧게 줄였습니다. Q471까지는 2026-12-20에 대화 기록에서 되살렸고, 대화 기록은 공개하지 않습니다. 되살리지 못한 배경이나 이유는 지어내지 않고 뺐습니다.\n");
            sb.Append("- **정한 사람:** 메인테이너가 정한 것은 질문에 직접 답한 것이고, 위임은 메인테이너가 맡긴 범위에서 에이전트가 정한 것입니다. 위임한 번호의 질문은 물은 말이 아니라 무엇을 정했는지를 적은 것입니다.\n");
            sb.Append("- **효력:** 결정의 경위입니다. 지금의 규칙은 ADR, `AGENTS.md`, `ssot/`에 있고, 서로 다르면 그쪽이 맞습니다.\n");
            sb.Append("- **더하기:** 새 번호로 결정하면 그 결정을 담은 PR에서 `dotnet tasks.cs -- interview add`로 더합니다. 원본은 `ssot/interview/`의 번호마다 한 파일이고(번호 100개마다 폴더 하나), 이 폴더는 거기서 `interview render`로 생성합니다. 파일에서 번호를 새로 인용해도 다시 생성합니다(인용한 파일의 목록이 바뀝니다).\n\n");
            sb.Append("| 주제 | 결정 |\n|---|---|\n");
            foreach (var t in context.Topics) sb.Append($"| [{t.Title}]({_files[t.Title]}) | {items.Count(i => i.Topic == t.Title)} |\n");
            foreach (var t in context.Topics)
            {
                sb.Append($"\n## {t.Title}\n");
                Sections(sb, items.Where(i => i.Topic == t.Title), i => Line(i, IndexName));
            }
            return sb.ToString();
        }

        /// <summary>위임한 결정의 목록. 메인테이너가 나중에 훑어보는 문서라 최근 것부터, 정한 내용까지 보인다.</summary>
        string DelegatedList()
        {
            var mine = items.Where(i => i.By == Delegated || i.ByNote is not null).Reverse().ToList();
            var sb = new StringBuilder($"# 위임으로 정한 것\n\n메인테이너가 맡긴 범위에서 에이전트가 정한 결정 {mine.Count}개입니다. 정한 사람에 덧붙인 말이 있는 결정(일부만 위임 등)도 싣습니다. 최근 것부터 둡니다. {ToIndex}\n");
            Sections(sb, mine, i => $"{Line(i, DelegatedName)}  - {Linked(i.Decision, DelegatedName)}{(i.ByNote is null ? "" : $" ({Who(i)})")}\n");
            return sb.ToString();
        }

        /// <summary>정한 때의 마일스톤마다 모은 목록. 적용할 곳이 아니라 정한 때다. 로드맵의 순서로 둔다.</summary>
        string MilestoneList()
        {
            var sb = new StringBuilder($"# 마일스톤마다 정한 것\n\n결정을 정한 때의 마일스톤으로 모았습니다. 그때 정한 것이 다른 마일스톤의 일일 수도 있습니다. {ToIndex}\n");
            foreach (var (title, id) in context.Milestones.Select(m => ($"{m.Id} {m.Name}", (string?)m.Id)).Append(("마일스톤이 없을 때", null)))
                if (items.Where(i => i.Milestone == id).ToList() is { Count: > 0 } mine)
                {
                    sb.Append($"\n## {title}\n");
                    Sections(sb, mine, i => Line(i, MilestonesName));
                }
            return sb.ToString();
        }

        void Sections(StringBuilder sb, IEnumerable<InterviewItem> list, Func<InterviewItem, string> line)
        {
            var groups = list.ToLookup(Over);
            if (groups[false].Any()) sb.Append('\n').AppendJoin("", groups[false].Select(line));
            if (groups[true].Any()) sb.Append("\n바뀌거나 거둔 결정:\n\n").AppendJoin("", groups[true].Select(line));
        }
    }
}
