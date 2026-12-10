using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RepoTools.Core;

namespace RepoTools.Github;

/// <summary>
/// ssot/github.json: GitHub 저장소 설정의 원본(ADR 0019). 관문의 일부(필수 검사, 병합 방식, 관리자 적용, 브랜치 자동 삭제)가 저장소 밖에 있으므로
/// 기대하는 값을 여기 두고, github check가 실제 설정과 비교한다. 네트워크와 인증이 필요해 doctor는 돌리지 않고,
/// 일치를 확인한 마일스톤(checkedFor)을 남겨 release check가 마일스톤을 닫을 때 본다.
/// </summary>
internal sealed record GithubFile(
    string Repo,
    string Branch,
    List<string> RequiredChecks,
    bool Strict,
    bool EnforceAdmins,
    bool AllowMergeCommit,
    bool AllowSquashMerge,
    bool AllowRebaseMerge,
    bool DeleteBranchOnMerge,
    string? CheckedFor = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(GithubFile))]
internal sealed partial class GithubJson : JsonSerializerContext;

internal static partial class GithubCommands
{
    public const string Path = "ssot/github.json";

    public static GithubFile Load()
    {
        if (!File.Exists(Repo.P(Path))) throw new ToolException(Path + Msg.T("file.missing"));
        try { return JsonSerializer.Deserialize(File.ReadAllText(Repo.P(Path)), GithubJson.Default.GithubFile) ?? throw new ToolException(Path + Msg.T("file.cannotRead")); }
        catch (JsonException e) { throw new ToolException(Path + Msg.T("file.badFormat") + e.Message); }
    }

    /// <summary>원본이 기대하는 값과 실제 설정의 차이(순수 함수). 필수 검사는 순서와 상관없이 집합으로 본다.</summary>
    internal static IEnumerable<string> SettingsProblems(GithubFile expected, GithubFile actual)
    {
        string P(string field, object want, object got) => Rules.Tag(Rules.GithubSettings, Msg.T("github.differs", ("field", field), ("want", want), ("got", got)));
        if (!expected.RequiredChecks.ToHashSet(StringComparer.Ordinal).SetEquals(actual.RequiredChecks))
            yield return P("requiredChecks", string.Join(", ", expected.RequiredChecks), string.Join(", ", actual.RequiredChecks));
        if (expected.Strict != actual.Strict) yield return P("strict", expected.Strict, actual.Strict);
        if (expected.EnforceAdmins != actual.EnforceAdmins) yield return P("enforceAdmins", expected.EnforceAdmins, actual.EnforceAdmins);
        if (expected.AllowMergeCommit != actual.AllowMergeCommit) yield return P("allowMergeCommit", expected.AllowMergeCommit, actual.AllowMergeCommit);
        if (expected.AllowSquashMerge != actual.AllowSquashMerge) yield return P("allowSquashMerge", expected.AllowSquashMerge, actual.AllowSquashMerge);
        if (expected.AllowRebaseMerge != actual.AllowRebaseMerge) yield return P("allowRebaseMerge", expected.AllowRebaseMerge, actual.AllowRebaseMerge);
        if (expected.DeleteBranchOnMerge != actual.DeleteBranchOnMerge) yield return P("deleteBranchOnMerge", expected.DeleteBranchOnMerge, actual.DeleteBranchOnMerge);
    }

    /// <summary>gh로 실제 설정을 읽는다. gh가 없거나 인증되지 않았으면 null.</summary>
    static GithubFile? Fetch(GithubFile expected)
    {
        var (c1, repo, _) = Proc.Capture("gh", ["api", "repos/" + expected.Repo]);
        var (c2, protection, _) = Proc.Capture("gh", ["api", $"repos/{expected.Repo}/branches/{expected.Branch}/protection"]);
        if (c1 != 0) return null;
        using var r = JsonDocument.Parse(repo);
        bool B(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        List<string> checks = [];
        bool strict = false, admins = false;
        if (c2 == 0)
        {
            using var p = JsonDocument.Parse(protection);
            if (p.RootElement.TryGetProperty("required_status_checks", out var rsc))
            {
                strict = B(rsc, "strict");
                if (rsc.TryGetProperty("contexts", out var ctx)) checks = [.. ctx.EnumerateArray().Select(x => x.GetString() ?? "")];
            }
            admins = p.RootElement.TryGetProperty("enforce_admins", out var ea) && B(ea, "enabled");
        }
        return new GithubFile(expected.Repo, expected.Branch, checks, strict, admins,
            B(r.RootElement, "allow_merge_commit"), B(r.RootElement, "allow_squash_merge"), B(r.RootElement, "allow_rebase_merge"), B(r.RootElement, "delete_branch_on_merge"));
    }

    /// <summary>실제 설정을 원본과 비교한다. 같으면 지금 마일스톤을 checkedFor로 남긴다. 0 같음, 1 다름 또는 조회 실패.</summary>
    public static int Check(Args a)
    {
        a.Only();
        var expected = Load();
        if (Fetch(expected) is not { } actual)
        {
            Console.WriteLine("✗ " + Msg.T("github.lookupFailed", ("repo", expected.Repo)));
            return 1;
        }
        var problems = SettingsProblems(expected, actual).ToList();
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        if (problems.Count > 0) return 1;
        var current = Quality.Quality.LoadRoadmap().Current ?? "";
        if (expected.CheckedFor != current)
            File.WriteAllText(Repo.P(Path), WithCheckedFor(File.ReadAllText(Repo.P(Path)).ReplaceLineEndings("\n"), current));
        Console.WriteLine(Msg.T("github.ok", ("repo", expected.Repo), ("milestone", current)));
        return 0;
    }

    /// <summary>checkedFor 값을 넣거나 바꾼 원본 텍스트. 나머지 서식은 그대로 둔다(순수 함수).</summary>
    internal static string WithCheckedFor(string json, string milestone)
    {
        var line = $"  \"checkedFor\": \"{milestone}\"";
        if (CheckedForLine().IsMatch(json)) return CheckedForLine().Replace(json, line, 1);
        var end = json.LastIndexOf("\n}", StringComparison.Ordinal);
        return json[..end] + ",\n" + line + json[end..];
    }

    [GeneratedRegex("^  \"checkedFor\": (\"[^\"]*\"|null)", RegexOptions.Multiline)]
    private static partial Regex CheckedForLine();

    [GeneratedRegex(@"^check \((?<os>[^)]+)\)$")]
    private static partial Regex CheckName();

    /// <summary>필수 검사 이름("check (&lt;os&gt;)")에서 CI가 돌아야 할 OS. CI 워크플로 검사가 쓴다.</summary>
    public static IEnumerable<string> CiOperatingSystems(GithubFile file) =>
        file.RequiredChecks.Select(c => CheckName().Match(c)).Where(m => m.Success).Select(m => m.Groups["os"].Value);
}
