using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Interview;

/// <summary>
/// 인터뷰에서 정한 것 하나(ssot/interview/&lt;폴더&gt;/Q&lt;번호&gt;.json). 결정마다 파일이 하나라서 브랜치끼리 부딪히지 않고, 주인은 새 결정만 본다.
/// 관계(Replaces, Amends, Related)는 새 결정 쪽에만 적고 반대 방향과 상태는 계산한다. 값의 뜻은 ssot/schemas/interview.schema.json에 있다.
/// </summary>
internal sealed record InterviewItem(
    [property: JsonPropertyName("$schema")] string Schema,
    int Id,
    string Date,
    string? Milestone,
    string? Title,
    string Question,
    string Decision,
    string By,
    string? ByNote,
    string? Ended,
    string Topic,
    int? Round = null,
    List<int>? Replaces = null,
    List<int>? Amends = null,
    List<int>? Related = null,
    string? Background = null,
    List<InterviewOption>? Options = null,
    string? Recommended = null,
    bool? Followed = null,
    string? Reason = null,
    List<int>? Issues = null,
    List<int>? Pulls = null,
    List<string>? Files = null,
    List<string>? Commits = null,
    List<string>? Adrs = null);

internal sealed record InterviewOption(string Text, bool Chosen, string? Why = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(InterviewItem))]
internal sealed partial class InterviewJson : JsonSerializerContext;

internal static partial class Interview
{
    public const string SourceDir = "ssot/interview";
    public const string DocDir = "docs/interview";
    public const string SchemaRef = "../../schemas/interview.schema.json";

    /// <summary>정한 사람(by)과, 이어받은 번호 없이 끝난 결정(ended)의 값. 스키마의 enum과 같다.</summary>
    public const string Maintainer = "maintainer";
    public const string Delegated = "delegated";
    public const string Withdrawn = "withdrawn";
    public const string Replaced = "replaced";

    [GeneratedRegex(@"^Q(?<n>[1-9]\d{0,5})\.json$")]
    private static partial Regex FileName();

    /// <summary>글 속의 번호(Qn). 뒤에 한글 조사가 바로 붙으므로 낱말 경계(\b) 대신 영문과 숫자만 막는다.</summary>
    [GeneratedRegex(@"(?<![A-Za-z0-9_])Q(?<n>[1-9]\d{0,3})(?![A-Za-z0-9_])")]
    internal static partial Regex Mention();

    /// <summary>문장의 다른 기호(한글 등)를 \uXXXX로 바꾸지 않고, 줄 끝은 OS와 상관없이 LF다.</summary>
    static readonly InterviewJson Writer = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
        NewLine = "\n",
    });

    public static string Write(InterviewItem item) => JsonSerializer.Serialize(item, Writer.InterviewItem) + "\n";

    /// <summary>번호 100개마다 폴더 하나(0400-0499). 번호만 알면 경로를 안다. 폴더 이름에 Q를 붙이면 인용한 번호로 읽히고, 네 자리로 맞춰야 이름순이 번호순이다(Q498).</summary>
    public static string PathOf(int id) => string.Create(CultureInfo.InvariantCulture, $"{SourceDir}/{Math.Max(1, id / 100 * 100):D4}-{id / 100 * 100 + 99:D4}/Q{id}.json");

    /// <summary>원본 폴더의 모든 파일(원본 폴더에서 본 경로와 내용). 이름 규칙을 어긴 파일도 돌려줘 Parse가 알린다.</summary>
    public static List<(string Name, string Text)> ReadSource() =>
        Directory.Exists(Repo.P(SourceDir))
            ? [.. Directory.GetFiles(Repo.P(SourceDir), "*", SearchOption.AllDirectories).Select(f => (Name: Repo.Rel(f)[(SourceDir.Length + 1)..], Text: File.ReadAllText(f))).OrderBy(f => f.Name, StringComparer.Ordinal)]
            : [];

    [GeneratedRegex("^(<{7}|={7}|>{7}|\\|{7})( |\r?$)", RegexOptions.Multiline)]
    private static partial Regex ConflictMark();

    /// <summary>git이 남긴 충돌 표식이 있는가. JSON의 줄은 이렇게 시작하지 않는다.</summary>
    public static bool Conflicted(string text) => ConflictMark().IsMatch(text);

    /// <summary>원본을 읽어 번호 순으로 돌려준다(순수 함수). 이름, 폴더, 남은 병합 충돌, 형식, 번호, 주제, 마일스톤의 문제를 problems에 더한다.</summary>
    public static List<InterviewItem> Parse(IEnumerable<(string Name, string Text)> files, IEnumerable<string> topics, IReadOnlySet<string> milestones, List<string> problems)
    {
        void Add(string key, params (string, object?)[] args) => problems.Add(Rules.Tag(Rules.InterviewFile, Msg.T(key, args)));
        var known = topics.ToList();
        List<(string Path, InterviewItem Item)> items = [];
        foreach (var (name, text) in files)
        {
            var path = $"{SourceDir}/{name}";
            var file = name[(name.LastIndexOf('/') + 1)..];
            var match = FileName().Match(file);
            if (!match.Success)
            {
                Add("interview.badName", ("path", path));
                continue;
            }
            if (Conflicted(text))
            {
                Add("interview.conflict", ("path", path), ("id", match.Groups["n"].Value));
                continue;
            }
            InterviewItem? item = null;
            var message = "null";
            try { item = JsonSerializer.Deserialize(text, InterviewJson.Default.InterviewItem); }
            catch (JsonException e) { message = e.Message; }
            if (item is null)
            {
                Add("interview.badFormat", ("path", path), ("message", message));
                continue;
            }
            if (match.Groups["n"].Value != item.Id.ToString(CultureInfo.InvariantCulture)) Add("interview.idMismatch", ("path", path), ("id", item.Id), ("name", file));
            else if (PathOf(item.Id) != path) Add("interview.wrongFolder", ("path", path), ("expected", PathOf(item.Id)));
            if (item.Milestone is not null && !milestones.Contains(item.Milestone)) Add("interview.milestone", ("path", path), ("milestone", item.Milestone), ("milestones", string.Join(", ", milestones)));
            if (!known.Contains(item.Topic, StringComparer.Ordinal)) Add("interview.topic", ("path", path), ("topic", item.Topic), ("topics", string.Join(", ", known)));
            items.Add((path, item));
        }
        foreach (var g in items.GroupBy(x => x.Item.Id).Where(g => g.Count() > 1))
            Add("interview.duplicateId", ("id", g.Key), ("paths", string.Join(", ", g.Select(x => x.Path))));
        // 로드맵이 생기기 전의 결정에만 마일스톤이 없다. 한 번 적기 시작하면 그 뒤의 번호는 모두 적는다.
        foreach (var (path, _) in items.OrderBy(x => x.Item.Id).SkipWhile(x => x.Item.Milestone is null).Where(x => x.Item.Milestone is null))
            Add("interview.milestoneMissing", ("path", path));
        return [.. items.Select(x => x.Item).OrderBy(i => i.Id)];
    }

    /// <summary>
    /// 관계의 문제(순수 함수). 모든 관계가 앞 번호만 가리키므로 순환은 생길 수 없고, 양쪽에 적는 일도 막힌다.
    /// </summary>
    public static IEnumerable<string> RelationProblems(IReadOnlyList<InterviewItem> items)
    {
        static string P(string key, params (string, object?)[] args) => Rules.Tag(Rules.InterviewRelation, Msg.T(key, args));
        var ids = items.Select(i => i.Id).ToHashSet();
        foreach (var i in items)
        {
            var path = PathOf(i.Id);
            (string Field, int Target)[] targets =
            [
                .. (i.Replaces ?? []).Select(t => ("replaces", t)),
                .. (i.Amends ?? []).Select(t => ("amends", t)),
                .. (i.Related ?? []).Select(t => ("related", t)),
            ];
            foreach (var (field, target) in i.Round is { } round ? [.. targets, ("round", round)] : targets)
                if (!ids.Contains(target)) yield return P("interview.targetMissing", ("path", path), ("field", field), ("target", target));
                else if (target >= i.Id) yield return P("interview.targetNotOlder", ("path", path), ("field", field), ("target", target));
            foreach (var g in targets.GroupBy(t => t.Target).Where(g => g.Count() > 1))
                yield return P("interview.targetTwice", ("path", path), ("target", g.Key));
            if (i.Ended is not null && items.FirstOrDefault(o => o.Replaces?.Contains(i.Id) == true) is { } by)
                yield return P("interview.endedTwice", ("path", path), ("ended", i.Ended), ("by", $"Q{by.Id}"), ("id", i.Id));
        }
    }

    /// <summary>결정이 가리키는 파일, ADR, 커밋의 문제(순수 함수). 이슈와 PR은 네트워크 없이 확인할 수 없어 보지 않는다.</summary>
    public static IEnumerable<string> LinkProblems(IReadOnlyList<InterviewItem> items, HashSet<string> tracked, IReadOnlySet<string> adrs, Func<string, bool> commitExists)
    {
        static string P(string key, InterviewItem i, string target) => Rules.Tag(Rules.InterviewLink, Msg.T(key, ("path", PathOf(i.Id)), ("target", target)));
        foreach (var i in items)
        {
            foreach (var f in i.Files ?? [])
                if (!Links.Exists(f, tracked)) yield return P("interview.fileMissing", i, f);
            foreach (var n in i.Adrs ?? [])
                if (!adrs.Contains(n)) yield return P("interview.adrMissing", i, n);
            foreach (var h in i.Commits ?? [])
                if (!commitExists(h)) yield return P("interview.commitMissing", i, h);
        }
    }

    /// <summary>저장소 파일이 인용한 번호 가운데 원본에 없는 것(순수 함수).</summary>
    public static IEnumerable<string> CitedProblems(IEnumerable<(string Path, string Text)> files, IReadOnlySet<int> known) =>
        Mentions(files).Where(m => !known.Contains(m.Id))
            .Select(m => Rules.Tag(Rules.InterviewCited, Msg.T("interview.unknownNumber", ("path", m.Path), ("line", m.Line), ("id", m.Id), ("ignoreMarker", Ids.Ids.IgnoreMarker))));

    /// <summary>파일이 줄마다 인용한 번호(순수 함수). refs-ignore 주석이 있는 줄은 보지 않는다.</summary>
    public static IEnumerable<(string Path, int Line, int Id)> Mentions(IEnumerable<(string Path, string Text)> files)
    {
        foreach (var (path, text) in files)
        {
            var lines = text.ReplaceLineEndings("\n").Split('\n');
            for (var n = 0; n < lines.Length; n++)
            {
                if (lines[n].Contains(Ids.Ids.IgnoreMarker, StringComparison.Ordinal)) continue;
                foreach (var id in Mention().Matches(lines[n]).Select(m => int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture)).Distinct())
                    yield return (path, n + 1, id);
            }
        }
    }

    /// <summary>생성 문서가 원본과 다르거나, 없거나, 만든 적 없는 파일이 있는 문제(순수 함수).</summary>
    public static IEnumerable<string> GeneratedProblems(IReadOnlyDictionary<string, string> expected, IReadOnlyDictionary<string, string> actual)
    {
        static string P(string key, string path) => Rules.Tag(Rules.InterviewGenerated, Msg.T(key, ("path", path)));
        foreach (var path in expected.Keys.Union(actual.Keys).Order(StringComparer.Ordinal))
            if (!expected.TryGetValue(path, out var want)) yield return P("interview.docExtra", path);
            else if (!actual.TryGetValue(path, out var got)) yield return P("interview.docMissing", path);
            else if (want != got) yield return P("interview.docStale", path);
    }

    /// <summary>다음 번호. 건너뛴 번호는 다시 쓰지 않는다(다른 브랜치나 이미 인용한 글의 번호일 수 있다).</summary>
    public static int NextId(IEnumerable<int> ids) => ids.DefaultIfEmpty(0).Max() + 1;
}
