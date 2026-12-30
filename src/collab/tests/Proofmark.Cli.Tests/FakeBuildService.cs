using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Proofmark.Cli.Tests;

/// <summary>AppVeyor의 빌드 서비스인 척하는 서버. xUnit은 환경 변수(<see cref="Environment"/>)를 보고 테스트 결과를 여기로 보낸다. 받은 글을 모은다. 이 컴퓨터 안에서만 듣는다.</summary>
internal sealed class FakeBuildService : IDisposable
{
    readonly TcpListener listener = new(IPAddress.Loopback, 0);
    readonly CancellationTokenSource stop = new();
    readonly Task accepting;
    readonly StringBuilder reports = new();

    public FakeBuildService()
    {
        listener.Start();
        accepting = Accept();
    }

    public Dictionary<string, string?> Environment => new() { ["APPVEYOR_API_URL"] = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/") };

    public string Reports
    {
        get
        {
            lock (reports) return reports.ToString();
        }
    }

    async Task Accept()
    {
        var answer = "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray();
        while (true)
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false);
                // 길이는 바이트의 수다. 한 바이트를 한 글자로 읽어 세고, 다 읽은 뒤에 UTF-8로 읽는다.
                using var reader = new StreamReader(client.GetStream(), Encoding.Latin1, leaveOpen: true);
                var length = 0;
                while (await reader.ReadLineAsync(stop.Token).ConfigureAwait(false) is { Length: > 0 } line)
                {
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line.AsSpan(15), CultureInfo.InvariantCulture);
                }

                var body = new char[length];
                var read = await reader.ReadBlockAsync(body, stop.Token).ConfigureAwait(false);
                lock (reports) reports.AppendLine(Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(body, 0, read)));
                await client.GetStream().WriteAsync(answer, stop.Token).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or SocketException)
            {
                // 보내던 앱이 끊었다. 받은 것은 남는다.
            }
            catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        accepting.GetAwaiter().GetResult();
        listener.Dispose();
        stop.Dispose();
    }
}
