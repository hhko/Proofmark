using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Proofmark;

/// <summary>
/// 허락한 PostgreSQL 서버(#236)에서 이 호스트가 쓰는 DB의 복제본. stub이 저장한 틀린 값은 되돌릴 수 없고, 남으면 다음 실행의 판정을 바꾼다. 그래서 원본에는 붙지 않는다.
/// <list type="bullet">
/// <item>Npgsql이 접속을 시작하기 전에(<see cref="Open"/>) <c>create database ... template 원본</c>으로 만든다. 접속 한도(Timeout)는 그 뒤에 시작하므로 큰 DB여도 된다.</item>
/// <item>서버에 DB의 이름을 알리는 자리(<see cref="Startup"/>)에서 이름을 바꾼다. 어떻게 연 접속이든 거기를 지나므로, 짝이 없으면 막는다.</item>
/// <item>한 호스트에서 원본과 복제본의 짝은 끝까지 같다. 원본이 없으면 만들지 않고, 테스트가 지운 것도 다시 만들지 않는다: 붙으면 서버가 그런 DB가 없다고 답하고, EnsureCreated가 만든다.</item>
/// <item>호스트가 끝날 때 지운다. 암호는 이 프로세스에만 있다. 강제로 끝나 남은 것은 같은 서버를 쓰는 다음 호스트가 지운다: 이름에 이 컴퓨터, 프로세스, 시작 시각이 있다.</item>
/// </list>
/// Npgsql을 참조하지 않으므로 리플렉션과 System.Data.Common으로 쓴다. 암호와 접속 문자열은 어디에도 적지 않고, 서버의 오류는 SQLSTATE만 적는다.
/// </summary>
internal static class PostgresClones
{
    /// <summary>다른 접속이 원본을 쓰고 있을 때(55006) 다시 해 보는 횟수. PostgreSQL도 스스로 5초를 기다린 뒤에 답한다. 다른 앱의 호스트가 같은 원본을 복제하는 중일 수 있다. 가설이다.</summary>
    const int Tries = 4;

    const string Prefix = "proofmark_";

    static readonly Lock Gate = new();
    static readonly Dictionary<string, Server> Servers = [with(StringComparer.OrdinalIgnoreCase)];
    static int count;

    /// <summary>엔진 스스로의 접속이다. 이름을 바꾸지 않고 SQL을 보지 않는다.</summary>
    [ThreadStatic]
    static bool own;

    /// <summary>바로 뒤의 SQL을 보낼 접속.</summary>
    [ThreadStatic]
    static object? connector;

    /// <summary>서버 하나.</summary>
    sealed class Server(string name, Type connection)
    {
        public string Name => name;

        /// <summary>DB의 이름과 이 호스트가 대신 쓰는 이름.</summary>
        public Dictionary<string, string> Clones { get; } = [with(StringComparer.Ordinal)];

        /// <summary>
        /// 그 접속으로 그 DB를 복제할 수 있는가(까닭, 할 수 있으면 null). 접속마다 스스로 할 수 있어야 한다: 다른 접속이 먼저 만들어 둔 것을 쓰게 하면 테스트가 도는 순서가 판정을 바꾼다.
        /// 다시 묻지 않는다: 사례마다 서버를 기다리게 된다.
        /// </summary>
        public Dictionary<(string Text, string Database), string?> Rights { get; } = [];

        /// <summary>끝날 때 지울 것과, 그것을 만든 접속.</summary>
        public List<(string Name, string Text)> Made { get; } = [];

        public bool Swept { get; set; }

        /// <summary>엔진의 접속을 열고 일한다. 동기로만 쓴다: <see cref="own"/>은 이 스레드의 것이다.</summary>
        public void With(string text, string database, Action<DbConnection> work)
        {
            DbConnectionStringBuilder parts = new() { ConnectionString = text };
            parts["Database"] = database;
            parts["Pooling"] = false;
            parts["Enlist"] = false;
            parts.Remove("Multiplexing");
            own = true;
            try
            {
                using var open = Make(connection, parts.ConnectionString);
                open.Open();
                work(open);
            }
            finally
            {
                own = false;
            }
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "A stub run is never trimmed: the CLI starts it from a copy of the build output.")]
    static DbConnection Make(Type type, string text) => (DbConnection)Activator.CreateInstance(type, text)!;

    public static bool IsPostgres(object connection) => connection.GetType() is { Namespace: "Npgsql" } type && type.Assembly.GetName().Name == "Npgsql";

    /// <summary>복제할 수 없고, DB를 만들고 지우려고 붙는 DB.</summary>
    public static bool IsMaintenance(string database) => database is "postgres" or "template0" or "template1";

    /// <summary>Npgsql이 접속을 열려 한다. 아직 서버에 가지 않았다.</summary>
    public static void Open(object connection)
    {
        if (own) return;
        var settings = Settings(connection);
        var server = ServerOf(settings, connection.GetType());
        if (settings["Database"] is not string { Length: > 0 } database)
        {
            OutsideGuard.Block("open a PostgreSQL connection whose connection string has no Database, so the server would choose one. Put Database=... in it");
            return;
        }

        if (!IsMaintenance(database)) CloneOf(server, settings, database);
    }

    /// <summary>서버에 알릴 DB의 이름. <paramref name="settings"/>는 이 접속의 NpgsqlConnectionStringBuilder다.</summary>
    public static string Startup(object settings)
    {
        var parts = (DbConnectionStringBuilder)settings;
        var database = parts["Database"] as string ?? "";
        if (own || IsMaintenance(database)) return database;
        lock (Gate)
            if (Servers.TryGetValue(Key(parts), out var server) && server.Clones.TryGetValue(database, out var clone)) return clone;
        OutsideGuard.Block("open a PostgreSQL connection in a way that Proofmark did not see, so it has no copy of the database for this run");
        return "";
    }

    public static void Connector(object value) => connector = value;

    /// <summary>보낼 SQL. 이 DB 밖에 닿으면 막고, DB를 만들고 지우는 문장은 이름을 바꾼다.</summary>
    public static string Sql(string sql)
    {
        var from = connector;
        connector = null;
        if (own) return sql;
        var settings = Settings(from!);
        var (changed, stopped) = PostgresSql.Read(sql, IsMaintenance(settings["Database"] as string ?? ""), name =>
        {
            // 접속을 열 때 이미 만난 서버다.
            Server? server;
            lock (Gate) Servers.TryGetValue(Key(settings), out server);
            if (server is null) OutsideGuard.Block("create or drop a PostgreSQL database on a server that Proofmark did not see being opened");
            return CloneOf(server!, settings, name);
        });
        if (stopped is not null) OutsideGuard.Block(stopped);
        return changed;
    }

    /// <summary>접속이나 커넥터의 설정. 암호까지 있다. DataSource가 만든 접속의 ConnectionString에는 암호가 없어 이것을 쓴다.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "A stub run is never trimmed: the CLI starts it from a copy of the build output.")]
    static DbConnectionStringBuilder Settings(object from)
    {
        if (from.GetType().GetProperty("Settings", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(from) is DbConnectionStringBuilder settings) return settings;
        OutsideGuard.Block("open PostgreSQL with a version of Npgsql that Proofmark does not know");
        return [];
    }

    static string Key(DbConnectionStringBuilder settings)
    {
        var host = settings["Host"] as string ?? "";
        return (host is "127.0.0.1" or "::1" ? "localhost" : host) + ":" + Convert.ToString(settings["Port"], CultureInfo.InvariantCulture);
    }

    static Server ServerOf(DbConnectionStringBuilder settings, Type connection)
    {
        var key = Key(settings);
        if (key.Contains(',')) OutsideGuard.Block("open a PostgreSQL connection that names several hosts");
        lock (Gate)
        {
            if (Servers.TryGetValue(key, out var known)) return known;
            if (Servers.Count == 0) AppDomain.CurrentDomain.ProcessExit += static (_, _) =>
            {
                // 다시 돌리기는 복제한 DB를 지우기 전에 한다.
                Later.Finish();
                Reruns.Finish();
                Drop();
            };
            return Servers[key] = new(key, connection);
        }
    }

    /// <summary>그 DB 대신 이 호스트가 쓰는 이름. 처음이면 복제한다.</summary>
    static string CloneOf(Server server, DbConnectionStringBuilder settings, string database)
    {
        DbConnectionStringBuilder rest = new() { ConnectionString = settings.ConnectionString };
        rest.Remove("Database");
        var text = rest.ConnectionString;
        lock (Gate)
        {
            if (!server.Rights.TryGetValue((text, database), out var failure))
                server.Rights[(text, database)] = failure = Try(server, () => server.With(text, "postgres", admin => Ask(server, admin, database)));
            if (failure is not null) OutsideGuard.Block(failure);
            if (server.Clones.TryGetValue(database, out var known)) return known;
            var name = $"{Prefix}{Machine}_{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}_{Started(Environment.ProcessId)?.ToString(CultureInfo.InvariantCulture)}_{(++count).ToString(CultureInfo.InvariantCulture)}";
            // 만들기 전에 적는다. 만드는 도중에 끊겨도 CLI가 이름을 안다.
            OutsideGuard.Record(new(null, "", ResultFormat.CloneMade, false, name + " on " + server.Name));
            server.Made.Add((name, text));
            failure = Try(server, () =>
            {
                var made = true;
                server.With(text, "postgres", admin =>
                {
                    for (var left = Tries; ; left--)
                    {
                        try
                        {
                            Run(admin, $"create database \"{name}\" template \"{database.Replace("\"", "\"\"")}\"");
                            return;
                        }
                        catch (DbException error) when (error.SqlState == "3D000")
                        {
                            made = false;
                            return;
                        }
                        catch (DbException error) when (error.SqlState == "55006" && left > 1)
                        {
                            Thread.Sleep(TimeSpan.FromSeconds(1));
                        }
                    }
                });
                if (made) server.With(text, name, Inspect);
            }, () => SizeOf(server, text, database));
            OutsideGuard.Record(new(null, "", ResultFormat.CloneReady, false, name + " on " + server.Name));
            if (failure is not null)
            {
                server.Rights[(text, database)] = failure;
                OutsideGuard.Block(failure);
            }

            return server.Clones[database] = name;
        }
    }

    const string Needs = "The test account needs two rights: to create databases (ALTER ROLE ... CREATEDB) and to own the original (ALTER DATABASE ... OWNER TO ...)";

    /// <summary>이 계정이 그 DB를 복제할 수 있는지 묻고, 처음이면 남은 것을 치운다.</summary>
    static void Ask(Server server, DbConnection admin, string database)
    {
        using (var command = admin.CreateCommand())
        {
            command.CommandText = "select r.rolcreatedb or r.rolsuper, coalesce((select r.rolsuper or d.datistemplate or pg_catalog.pg_has_role(d.datdba, 'usage') from pg_catalog.pg_database d where d.datname = '"
                + database.Replace("'", "''") + "'), true) from pg_catalog.pg_roles r where r.rolname = current_user";
            using var reader = command.ExecuteReader();
            if (!reader.Read() || !reader.GetBoolean(0)) throw new NoRightException("the account may not create databases. " + Needs);
            if (!reader.GetBoolean(1)) throw new NoRightException("the account does not own the original. " + Needs);
        }

        if (server.Swept) return;
        server.Swept = true;
        Sweep(admin);
    }

    sealed class NoRightException(string what) : Exception(what);

    /// <summary>복제한 DB 안에 밖으로 나가는 길이 있으면 막는다. SQL을 읽는 것으로는 외부 표나 함수에 숨은 것을 볼 수 없다.</summary>
    static void Inspect(DbConnection clone)
    {
        using var command = clone.CreateCommand();
        command.CommandText = "select 'the foreign server ' || srvname, '' from pg_catalog.pg_foreign_server union all select 'the extension ', extname from pg_catalog.pg_extension union all select 'the language ', lanname from pg_catalog.pg_language where not lanpltrusted";
        List<string> found = [];
        using (var reader = command.ExecuteReader())
            while (reader.Read())
                if (reader.GetString(1) is var name && (name.Length == 0 || PostgresSql.Leaves(name))) found.Add(reader.GetString(0) + name);
        if (found.Count > 0) throw new ReachesOutException(found[0]);
    }

    sealed class ReachesOutException(string what) : Exception(what);

    /// <summary>하지 못하면 까닭을 준다.</summary>
    static string? Try(Server server, Action work, Func<string>? size = null)
    {
        try
        {
            work();
            return null;
        }
        catch (ReachesOutException error)
        {
            return $"use a PostgreSQL database that has {error.Message}, which can reach data outside the copy that Proofmark makes for this run";
        }
        catch (NoRightException error)
        {
            return $"use PostgreSQL on {server.Name}, where Proofmark could not copy the database for this run: {error.Message}";
        }
        catch (DbException error)
        {
            return $"use PostgreSQL on {server.Name}, where Proofmark could not copy the database for this run: " + error.SqlState switch
            {
                "42501" => "the account has no right to do it (SQLSTATE 42501). " + Needs,
                "55006" => "another connection is using the original (SQLSTATE 55006). Close it, such as a running app or a database tool",
                "3D000" => "the server has no database named postgres to connect to while it copies (SQLSTATE 3D000)",
                // 공간이 모자랄 때의 답은 하나가 아니다. 복사 도중에 멈추면 53100이 아니라 58030이나 XX000으로 온다.
                "53100" => $"the server has no disk space left (SQLSTATE 53100). {Room(size)}",
                "28P01" or "28000" => $"the server refused the account (SQLSTATE {error.SqlState})",
                null => $"the server could not be reached with the connection string alone ({error.GetType().Name}). A password that code gives to an NpgsqlDataSource later cannot be used here; put a test password in the connection string",
                var state => $"the server answered SQLSTATE {state}. The server log says more. {Room(size)}",
            };
        }
        catch (Exception error) when (error is not StubBlockedException and (TargetInvocationException or ArgumentException or InvalidOperationException or NotSupportedException or IOException or System.Net.Sockets.SocketException or TimeoutException))
        {
            // 문장에 접속 문자열의 일부가 들 수 있다.
            return $"use PostgreSQL on {server.Name}, where Proofmark could not copy the database for this run ({error.GetType().Name})";
        }
    }

    static string Room(Func<string>? size) => $"Check the free disk space of the server: each run needs room for one more copy of the database{size?.Invoke()}";

    /// <summary>원본의 크기. 묻지 못하면 비운다: 앞의 까닭이 먼저다.</summary>
    static string SizeOf(Server server, string text, string database)
    {
        var size = "";
        try
        {
            server.With(text, "postgres", admin =>
            {
                using var command = admin.CreateCommand();
                command.CommandText = $"select pg_catalog.pg_database_size('{database.Replace("'", "''")}')";
                if (command.ExecuteScalar() is long bytes) size = string.Create(CultureInfo.InvariantCulture, $" ({Math.Max(1, bytes >> 20)} MB)");
            });
        }
        catch (Exception error) when (error is DbException or TargetInvocationException or ArgumentException or InvalidOperationException or NotSupportedException or IOException or System.Net.Sockets.SocketException or TimeoutException)
        {
        }

        return size;
    }

    [SuppressMessage("Security", "CA2100", Justification = "Every name is one that the engine made, or is quoted.")]
    static void Run(DbConnection on, string sql)
    {
        using var command = on.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 0;
        command.ExecuteNonQuery();
    }

    /// <summary>강제로 끝난 호스트가 남긴 것을 지운다. 이 컴퓨터의 것이고 그 프로세스가 없을 때만이다. 붙어 있는 접속이 있으면 서버가 거절하고, 그러면 둔다.</summary>
    static void Sweep(DbConnection admin)
    {
        List<string> names = [];
        using (var command = admin.CreateCommand())
        {
            command.CommandText = $"select datname from pg_catalog.pg_database where datname like '{(Prefix + Machine).Replace("_", "\\_")}\\_%'";
            using var reader = command.ExecuteReader();
            while (reader.Read()) names.Add(reader.GetString(0));
        }

        foreach (var name in names)
        {
            if (name[(Prefix.Length + Machine.Length + 1)..].Split('_') is not [var id, var started, var number] || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
                || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var process) || !long.TryParse(started, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) || number.Length == 0) continue;
            try
            {
                if (Started(process) is not { } now || now == ticks) continue;
                Run(admin, $"drop database if exists \"{name}\"");
            }
            catch (DbException)
            {
            }
        }
    }

    /// <summary>그 프로세스가 시작한 시각. 없으면 0, 알 수 없으면 null.</summary>
    static long? Started(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return process.StartTime.ToUniversalTime().Ticks;
        }
        catch (ArgumentException)
        {
            return 0;
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>이 컴퓨터를 가리는 여덟 글자. 이름 그대로는 서버의 다른 사용자에게 보이지 않게 한다.</summary>
    static readonly string Machine = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.MachineName + "\n" + (File.Exists("/etc/machine-id") ? File.ReadAllText("/etc/machine-id") : ""))))[..8];

    static void Drop()
    {
        foreach (var (server, name, text) in Servers.Values.SelectMany(server => server.Made.Select(made => (server, made.Name, made.Text))))
        {
            try
            {
                server.With(text, "postgres", admin =>
                {
                    try
                    {
                        Run(admin, $"drop database if exists \"{name}\" with (force)");
                    }
                    catch (DbException error) when (error.SqlState == "42601")
                    {
                        // PostgreSQL 12까지는 force가 없다.
                        Run(admin, $"select pg_catalog.pg_terminate_backend(pid) from pg_catalog.pg_stat_activity where datname = '{name}'");
                        Run(admin, $"drop database if exists \"{name}\"");
                    }
                });
                OutsideGuard.Record(new(null, "", ResultFormat.CloneDropped, false, name + " on " + server.Name));
            }
            catch (Exception error) when (error is DbException or InvalidOperationException or IOException or System.Net.Sockets.SocketException or TimeoutException)
            {
                // 지웠다고 적지 않았으므로 CLI가 이름을 알린다.
            }
        }
    }
}
