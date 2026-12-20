namespace RepoTools.Core;

/// <summary>간단한 인자 해석: 위치 인자와 --옵션(--key value 또는 --key=value).</summary>
internal sealed class Args
{
    static readonly HashSet<string> Valued = [with(StringComparer.Ordinal), "only", "milestone", "file",
        "topic", "question", "decision", "by", "by-note", "title", "date", "round", "background", "recommended", "reason",
        "replaces", "amends", "related", "issues", "pulls", "files", "commits", "adrs"];

    readonly Dictionary<string, string?> _options = [with(StringComparer.Ordinal)];
    public List<string> Positional { get; } = [];

    public Args(IEnumerable<string> tokens)
    {
        var list = tokens.ToList();
        for (var i = 0; i < list.Count; i++)
        {
            var token = list[i];
            if (!token.StartsWith("--", StringComparison.Ordinal)) { Positional.Add(token); continue; }
            var key = token[2..];
            string? value = null;
            var eq = key.IndexOf('=', StringComparison.Ordinal);
            if (eq >= 0) { value = key[(eq + 1)..]; key = key[..eq]; }
            else if (Valued.Contains(key) && i + 1 < list.Count) value = list[++i];
            _options[key] = value;
        }
    }

    public bool Has(string key) => _options.ContainsKey(key);
    public string? Get(string key) => _options.TryGetValue(key, out var v) ? v : null;
    public string Sub(int index = 0) => index < Positional.Count ? Positional[index] : "";

    /// <summary>받지 않는 옵션이 있으면 오류. 옵션 이름 오타가 조용히 무시되는 것을 막는다.</summary>
    public Args Only(params string[] allowed)
    {
        var unknown = _options.Keys.Where(k => !allowed.Contains(k, StringComparer.Ordinal)).ToList();
        return unknown.Count == 0 ? this
            : throw new ToolException(Msg.T("args.unknownOption", ("p", string.Join(", ", unknown.Select(k => "--" + k))), ("p2", allowed.Length == 0 ? Msg.T("args.none") : string.Join(", ", allowed.Select(k => "--" + k)))));
    }
}
