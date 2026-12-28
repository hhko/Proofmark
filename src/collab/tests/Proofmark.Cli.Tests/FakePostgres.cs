using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Proofmark.Cli.Tests;

/// <summary>
/// PostgreSQL인 척하는 서버. 누가 언제 이었고 무엇을 시켰는지를 바깥에서 보려는 것이다(#275). 진짜 서버는 필요 없다. 무엇을 시켜도 되었다고 답하고 행은 주지 않는다.
/// 이은 계정의 권한(pg_roles)을 물을 때만 열마다 참인 행 하나를 준다: 도구는 DB의 사본을 만들기 전에 그럴 권한이 있는지를 묻는다.
/// 이 컴퓨터 안(루프백)에서만 듣는다. 프로토콜은 3.0이고, 암호와 암호화(SSL, GSS)는 묻지 않는다.
/// </summary>
internal sealed class FakePostgres : IDisposable
{
    readonly TcpListener listener = new(IPAddress.Loopback, 0);
    readonly Action<string, string> told;
    readonly CancellationTokenSource stop = new();

    /// <summary><paramref name="told"/>는 손님(이은 문자열의 Application Name)과 그가 한 일을, 답하기 전에 듣는다. 여러 스레드에서 불린다.</summary>
    public FakePostgres(Action<string, string> told)
    {
        this.told = told;
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync(stop.Token);
                _ = Task.Run(() => Serve(client));
            }
        });
    }

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    public void Dispose()
    {
        stop.Cancel();
        listener.Dispose();
        stop.Dispose();
    }

    async Task Serve(TcpClient client)
    {
        using var _ = client;
        var stream = client.GetStream();
        try
        {
            var who = await Greet(stream);
            var type = new byte[1];
            var asked = 0;
            while (await stream.ReadAtLeastAsync(type, 1, throwOnEndOfStream: false, stop.Token) == 1 && type[0] != 'X')
            {
                var body = await Body(stream);
                switch ((char)type[0])
                {
                    case 'Q':
                        told(who, "runs " + Text(body, 0));
                        asked = Columns(Text(body, 0));
                        await Send(stream, Description(asked, binary: false), Row(asked, "t"), Message('C', "SELECT 1\0"), Ready);
                        break;
                    case 'P':
                        // 문장의 이름 다음이 SQL이다.
                        var sql = Text(body, Array.IndexOf(body, (byte)0) + 1);
                        told(who, "runs " + sql);
                        asked = Columns(sql);
                        await Send(stream, Message('1', ""));
                        break;
                    case 'B':
                        await Send(stream, Message('2', ""));
                        break;
                    case 'D':
                        await Send(stream, body[0] == 'S' ? Message('t', "\0\0") : [], asked == 0 ? Message('n', "") : Description(asked, binary: true));
                        break;
                    case 'E':
                        await Send(stream, Row(asked, "\u0001"), Message('C', "SELECT 1\0"));
                        break;
                    case 'C':
                        await Send(stream, Message('3', ""));
                        break;
                    case 'S':
                        await Send(stream, Ready);
                        break;
                }
            }
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // 손님이 끊었거나 이 서버를 닫는다.
        }
    }

    /// <summary>암호화를 거절하고, 이은 사람의 이름을 받고, 들어오게 한다.</summary>
    async Task<string> Greet(NetworkStream stream)
    {
        byte[] body;
        while (Code(body = await Body(stream)) is 80877103 or 80877104) await stream.WriteAsync("N"u8.ToArray(), stop.Token);
        var said = Encoding.UTF8.GetString(body, 4, body.Length - 4).Split('\0');
        var who = Of("application_name");
        told(who, "connects to " + Of("database"));
        (string, string)[] settings = [("server_version", "17.0"), ("server_encoding", "UTF8"), ("client_encoding", "UTF8"), ("standard_conforming_strings", "on"), ("integer_datetimes", "on"), ("TimeZone", "UTC")];
        await Send(stream, Message('R', "\0\0\0\0"), [.. settings.SelectMany(s => Message('S', $"{s.Item1}\0{s.Item2}\0"))], Message('K', "\0\0\0\u0001\0\0\0\u0001"), Ready);
        return who;

        string Of(string name) => Array.IndexOf(said, name) is >= 0 and var at ? said[at + 1] : "";
    }

    /// <summary>권한을 묻는 select의 열의 수. 다른 문장은 0이다. 괄호 밖의 쉼표를 from까지 센다.</summary>
    static int Columns(string sql)
    {
        if (!sql.StartsWith("select ", StringComparison.OrdinalIgnoreCase) || !sql.Contains("pg_roles", StringComparison.Ordinal)) return 0;
        var (columns, depth) = (1, 0);
        for (var i = 0; i < sql.Length; i++)
        {
            depth += sql[i] switch { '(' => 1, ')' => -1, _ => 0 };
            if (depth > 0) continue;
            if (sql[i] == ',') columns++;
            if (string.Compare(sql, i, " from ", 0, 6, StringComparison.OrdinalIgnoreCase) == 0) break;
        }

        return columns;
    }

    /// <summary>열은 모두 bool이다. 하나의 자리: 이름, 표(4바이트), 열 번호(2), 형식(4), 크기(2), 덧붙임(4), 글인지 이진인지(2).</summary>
    static byte[] Description(int columns, bool binary)
    {
        var column = "is\0" + "\0\0\0\0" + "\0\0" + "\0\0\0\u0010" + "\0\u0001" + "\u00ff\u00ff\u00ff\u00ff" + (binary ? "\0\u0001" : "\0\0");
        return columns == 0 ? [] : Message('T', $"\0{(char)columns}{string.Concat(Enumerable.Repeat(column, columns))}");
    }

    static byte[] Row(int columns, string value) => columns == 0 ? [] : Message('D', $"\0{(char)columns}{string.Concat(Enumerable.Repeat("\0\0\0\u0001" + value, columns))}");

    static byte[] Ready => Message('Z', "I");

    static int Code(byte[] body) => BinaryPrimitives.ReadInt32BigEndian(body);

    static string Text(byte[] body, int from) => Encoding.UTF8.GetString(body, from, Array.IndexOf(body, (byte)0, from) - from);

    static byte[] Message(char type, string body)
    {
        var message = new byte[5 + body.Length];
        message[0] = (byte)type;
        BinaryPrimitives.WriteInt32BigEndian(message.AsSpan(1), 4 + body.Length);
        Encoding.Latin1.GetBytes(body, message.AsSpan(5));
        return message;
    }

    async Task<byte[]> Body(NetworkStream stream)
    {
        var length = new byte[4];
        await stream.ReadExactlyAsync(length, stop.Token);
        var body = new byte[BinaryPrimitives.ReadInt32BigEndian(length) - 4];
        await stream.ReadExactlyAsync(body, stop.Token);
        return body;
    }

    Task Send(NetworkStream stream, params byte[][] messages) => stream.WriteAsync((byte[])[.. messages.SelectMany(m => m)], stop.Token).AsTask();
}
