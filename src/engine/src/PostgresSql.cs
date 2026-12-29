using System.Text;
using System.Text.RegularExpressions;

namespace Proofmark;

/// <summary>
/// PostgreSQL에 보내려는 SQL이 복제한 DB(<see cref="PostgresClones"/>) 밖에 닿는지 본다(#226). 역할, 테이블스페이스, 다른 DB, 서버의 파일과 설정은 복제되지 않는다. 문장마다 앞을 보고,
/// 문자열, 주석, 따옴표를 친 이름 안은 보지 않는다: users 표나 role 열을 쓰는 SQL은 그대로 간다. DB를 만들고 지우는 문장(EF Core의 EnsureCreated와 EnsureDeleted)은 이름만 복제본으로 바꾼다.
/// 서버 안의 함수가 만들어 실행하는 SQL은 보지 못한다.
/// </summary>
internal static partial class PostgresSql
{
    /// <summary>글자 대신 넣는 것. 문자열 안과 따옴표를 친 이름 안이다.</summary>
    const char Hidden = '\u0001';

    [GeneratedRegex("""
        ^\s*(?:
            (?<what>(?:create|alter|drop)\s+(?:role|user|group|database|tablespace|subscription|server|foreign\s+(?:data|server))\b)
          | (?<what>alter\s+system\b)
          | (?<what>(?:grant|revoke|comment|security\s+label)\b.*?\bon\s+(?:database|tablespace|role|parameter|foreign|subscription|server)\s+(?!(?:to|from|is)\b))
          | (?<what>(?:grant|revoke)\b(?!.*\bon\b))
          | (?<what>(?:reassign|drop)\s+owned\b)
          | (?<what>import\s+foreign\b)
          | (?<what>load\b)
          | (?<what>prepare\s+transaction\b)
          | (?<what>(?:commit|rollback)\s+prepared\b)
          | (?<what>(?:create|alter|drop|read)_replication_slot\b|start_replication\b|base_backup\b)
          | (?<what>copy\b.*\b(?:from|to)\s+(?:program\b|(?:[eu]&?)?'|\$))
        )
        """, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Shared { get; }

    /// <summary>이 DB 밖에 닿는 서버의 함수. 문장 어디에나 올 수 있다.</summary>
    [GeneratedRegex("""\b(?<what>pg_terminate_backend|pg_cancel_backend|pg_reload_conf|pg_rotate_logfile|pg_promote|pg_switch_wal|pg_create_restore_point|pg_backup_\w+|pg_(?:create|copy|drop)_\w*replication_slot|pg_replication_\w+|pg_logical_\w+|pg_file_\w+|pg_read_(?:binary_)?file|lo_export|lo_import|dblink(?:_(?:connect(?:_u)?|exec|open|fetch|send_query|get_result))?)"?\s*\(""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Functions { get; }

    [GeneratedRegex("""^\s*create\s+(?:(?<kind>extension)|(?:or\s+replace\s+)?(?:trusted\s+)?(?:procedural\s+)?(?<kind>language))\s+(?:if\s+not\s+exists\s+)?(?<name>"[^"]*"|[\w-]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Additions { get; }

    [GeneratedRegex("""^\s*(?<verb>create|drop)\s+database\s+(?<if>if\s+exists\s+)?(?<name>"[^"]*"(?:"[^"]*")*|[a-z_]\w*)(?<rest>.*)$""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Databases { get; }

    [GeneratedRegex("""^\s*(?:(?:with\s*)?\(\s*force\s*\)\s*)?$""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Force { get; }

    [GeneratedRegex("""^\s*(?:set|reset|show|begin|start\s+transaction|commit|rollback|end|discard)\b|^\s*select\s+(?:1|null|version\s*\(\s*\))\s*$""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Harmless { get; }

    /// <summary>복제한 DB 밖에 닿을 수 있는 언어와 확장. 복제할 때도 본다.</summary>
    public static bool Leaves(string addition) => addition.EndsWith("_fdw", StringComparison.Ordinal)
        || addition is "dblink" or "adminpack" or "http" or "pg_net" or "pg_cron" or "pg_background" or "pg_partman_bgw" or "aws_s3" or "aws_lambda" or "plsh" or "plperlu" or "pltclu" or "plpythonu" or "plpython2u" or "plpython3u";

    /// <summary>
    /// 보낼 SQL과, 막아야 하면 막은 까닭. <paramref name="maintenance"/>는 관리용 DB에 붙은 접속이다: 그 DB는 복제하지 않으므로 DB를 만들고 지우는 문장만 된다.
    /// <paramref name="cloneOf"/>는 DB의 이름을 복제본의 이름으로 바꾼다.
    /// </summary>
    public static (string Sql, string? Stopped) Read(string sql, bool maintenance, Func<string, string> cloneOf)
    {
        var (masked, bodies) = Mask(sql);
        List<(int At, int Length, string Name)> names = [];
        var start = 0;
        while (start < masked.Length)
        {
            var end = masked.IndexOf(';', start);
            if (end < 0) end = masked.Length;
            var statement = masked[start..end];
            if (Databases.Match(statement) is { Success: true } database && (database.Groups["verb"].Value.Equals("drop", StringComparison.OrdinalIgnoreCase) ? Force.IsMatch(database.Groups["rest"].Value) : !database.Groups["if"].Success))
            {
                var name = database.Groups["name"];
                var written = sql.Substring(start + name.Index, name.Length);
                names.Add((start + name.Index, name.Length, written.StartsWith('"') ? written[1..^1].Replace("\"\"", "\"") : written.ToLowerInvariant()));
            }
            else if (Stopped(statement, sql[start..end]) is { } what) return (sql, $"run \"{what}\" on PostgreSQL, which reaches beyond the one database that Proofmark copies for this run");
            else if (maintenance && statement.AsSpan().Trim().Length > 0 && !Harmless.IsMatch(statement))
                return (sql, "use a maintenance database of PostgreSQL (postgres, template0, template1) for more than creating and dropping a database; keep the tables of the tests in a database of their own");
            // DO의 본문은 문자열이지만 여기서 바로 돈다.
            if (statement.AsSpan().TrimStart().StartsWith("do", StringComparison.OrdinalIgnoreCase) && statement.AsSpan().TrimStart()[2..] is [var next, ..] && (char.IsWhiteSpace(next) || next is '$' or '\''))
                foreach (var body in bodies.Where(b => b.At >= start && b.At < end))
                    foreach (var part in Steps.Split(Mask(body.Text).Masked))
                        if (Stopped(part, part) is { } inside) return (sql, $"run \"{inside}\" on PostgreSQL, which reaches beyond the one database that Proofmark copies for this run");
            start = end + 1;
        }

        if (names.Count == 0) return (sql, null);
        var changed = new StringBuilder(sql);
        foreach (var (at, length, name) in names.OrderByDescending(n => n.At))
        {
            if (PostgresClones.IsMaintenance(name)) return (sql, $"create or drop {name}, a maintenance database of PostgreSQL");
            changed.Remove(at, length).Insert(at, '"' + cloneOf(name) + '"');
        }

        return (changed.ToString(), null);
    }

    /// <summary>PL/pgSQL에서 문장이 새로 시작할 수 있는 자리.</summary>
    [GeneratedRegex("""(?:;|\b(?:begin|then|else|loop)\b)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Steps { get; }

    static string? Stopped(string statement, string written)
    {
        if (Shared.Match(statement) is { Success: true } shared) return Short(shared.Groups["what"].Value);
        if (Functions.Match(statement) is { Success: true } function) return function.Groups["what"].Value;
        if (Additions.Match(statement) is { Success: true } addition && addition.Groups["name"] is var name && Leaves(written.Substring(name.Index, name.Length).Trim('"').ToLowerInvariant()))
            return Short(statement[..name.Index]) + " " + written.Substring(name.Index, name.Length);
        return null;
    }

    /// <summary>안내에는 문장의 앞만 싣는다. 값과 암호가 있을 수 있다.</summary>
    static string Short(string text)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Take(2)).ToUpperInvariant() + (words.Length > 2 && words[^2].Equals("on", StringComparison.OrdinalIgnoreCase) ? " ... ON " + words[^1].ToUpperInvariant() : "");
    }

    /// <summary>길이는 그대로 두고 주석은 빈칸으로, 문자열과 따옴표를 친 이름의 안은 <see cref="Hidden"/>으로 바꾼다. 달러 따옴표의 본문은 따로 준다.</summary>
    static (string Masked, List<(int At, string Text)> Bodies) Mask(string sql)
    {
        var text = sql.ToCharArray();
        List<(int, string)> bodies = [];
        void Fill(int from, int to, char with)
        {
            for (var i = from; i < to && i < text.Length; i++) text[i] = with;
        }

        for (var at = 0; at < sql.Length;)
        {
            var end = at + 1;
            switch (sql[at])
            {
                case '-' when Next(at) == '-':
                    while (end < sql.Length && sql[end] is not ('\n' or '\r')) end++;
                    Fill(at, end, ' ');
                    break;
                case '/' when Next(at) == '*':
                    // 주석은 겹칠 수 있다.
                    end = at + 2;
                    for (var depth = 1; depth > 0 && end < sql.Length;)
                        if (sql[end] == '*' && Next(end) == '/') (depth, end) = (depth - 1, end + 2);
                        else if (sql[end] == '/' && Next(end) == '*') (depth, end) = (depth + 1, end + 2);
                        else end++;
                    Fill(at, end, ' ');
                    break;
                case '\'':
                    // E'...'에서만 역슬래시가 뜻이 있다.
                    var escapes = at > 0 && sql[at - 1] is 'e' or 'E' && (at == 1 || !IsWord(sql[at - 2]));
                    while (end < sql.Length && sql[end] != '\'') end += escapes && sql[end] == '\\' ? 2 : 1;
                    end = Math.Min(end + 1, sql.Length);
                    // 문자열 안의 ''는 다음 바퀴가 새 문자열로 이어서 읽는다.
                    bodies.Add((at, sql[(at + 1)..Math.Max(at + 1, end - 1)]));
                    Fill(at + 1, end, Hidden);
                    break;
                case '"':
                    while (end < sql.Length && sql[end] != '"') end++;
                    // 평범한 이름은 남긴다: "pg_terminate_backend"(1)도 부르는 것이다. 따옴표가 남으므로 문장의 낱말과는 섞이지 않는다.
                    if (!sql.AsSpan(at + 1, Math.Min(end, sql.Length) - at - 1).ToArray().All(IsWord)) Fill(at + 1, end, Hidden);
                    end++;
                    break;
                case '$' when at == 0 || !IsWord(sql[at - 1]):
                    while (end < sql.Length && IsWord(sql[end]) && !(end == at + 1 && char.IsAsciiDigit(sql[end]))) end++;
                    if (end >= sql.Length || sql[end] != '$') break;
                    var tag = sql[at..(end + 1)];
                    var close = sql.IndexOf(tag, end + 1, StringComparison.Ordinal);
                    bodies.Add((at, sql[(end + 1)..(close < 0 ? sql.Length : close)]));
                    end = close < 0 ? sql.Length : close + tag.Length;
                    Fill(at + 1, end, Hidden);
                    break;
            }

            at = Math.Max(end, at + 1);
        }

        return (new(text), bodies);

        char Next(int at) => at + 1 < sql.Length ? sql[at + 1] : '\0';
        static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';
    }
}
