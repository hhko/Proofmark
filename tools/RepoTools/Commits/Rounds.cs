using System.Globalization;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Commits;

/// <summary>
/// 한 PR에서 공격과 고침을 되풀이한 수. 적어 넣는 값이 아니라 커밋에서 센다: 규칙을 어기는 사람이 세는 일까지 맡으면 둘을 함께 잊는다.
/// 제품을 고친 커밋(feat, fix) 뒤에 온 시험만의 커밋(test)이 한 바퀴다. 시험과 고침을 한 커밋에 담으면 세지 못한다.
/// 한도를 넘기면 메인테이너의 결정을 꼬리말 `Decision: Q번호`로 대야 하고, 그 커밋부터 다시 센다.
/// </summary>
internal static partial class Rounds
{
    public const string DecisionKey = "Decision";

    /// <summary>묻지 않고 돌 수 있는 바퀴. 값은 how-we-work의 "되풀이를 끝내기"가 정한다.</summary>
    public const int Limit = 2;

    /// <summary>인터뷰의 결정 가운데 여기서 보는 것.</summary>
    internal sealed record Ruling(string By, IReadOnlyCollection<int> Issues);

    [GeneratedRegex(@"^(?<type>[a-z]+)(\([^)]*\))?!?: ")]
    private static partial Regex Subject();

    [GeneratedRegex(@"^src/[^/]+/(src|gen)/")]
    private static partial Regex ProductPath();

    [GeneratedRegex(@"^src/[^/]+/tests/")]
    private static partial Regex TestPath();

    [GeneratedRegex(@"#(\d+)")]
    private static partial Regex IssueNumber();

    /// <param name="commits">main에 아직 없는 커밋. 오래된 것부터.</param>
    /// <param name="rulings">번호로 결정을 찾는다. 없으면 null.</param>
    public static List<string> Problems(IEnumerable<CommitsCommands.Commit> commits, Func<int, Ruling?> rulings)
    {
        List<string> problems = [];
        HashSet<int> spent = [];
        var rounds = 0;
        var isFixed = false;
        foreach (var commit in commits)
        {
            var lines = CommitMessage.Clean(commit.Message);
            foreach (var (_, value) in Evidence.Trailers(lines).Where(t => t.Key == DecisionKey))
            {
                var isNumber = int.TryParse(value.AsSpan(value.StartsWith('Q') ? 1 : 0), NumberStyles.None, CultureInfo.InvariantCulture, out var id);
                var issues = IssueNumber().Matches(string.Join('\n', lines)).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
                if (isNumber && rulings(id) is { By: "maintainer" } ruling && ruling.Issues.Intersect(issues).Any() && spent.Add(id)) rounds = 0;
                else problems.Add(Rules.Tag(Rules.CommitRounds, Msg.T("commits.roundsDecision", ("commit", Name(commit)), ("value", value))));
            }

            var type = lines.Count > 0 ? Subject().Match(lines[0]).Groups["type"].Value : "";
            var touchesProduct = commit.Changed.Any(ProductPath().IsMatch);
            if (type is "feat" or "fix" && touchesProduct) isFixed = true;
            else if (type == "test" && isFixed && !touchesProduct && commit.Changed.Any(TestPath().IsMatch))
            {
                isFixed = false;
                if (++rounds > Limit) problems.Add(Rules.Tag(Rules.CommitRounds, Msg.T("commits.rounds", ("commit", Name(commit)), ("rounds", rounds), ("limit", Limit))));
            }
        }

        return problems;
    }

    static string Name(CommitsCommands.Commit commit) => commit.Hash.Length > 7 ? commit.Hash[..7] : commit.Hash;
}
