using System.IO.Pipes;
using System.Text.Json;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 구현을 돌린 테스트 앱들이 자신을 알리는 파이프(<see cref="TestHosts"/>, #226)는 알림을 하나도 잃지 않는다. 잃으면 그 앱의 property가 모두 까닭 없이 증명되지 않는다.
/// 앱은 알리자마자 끝날 수 있고, 솔루션의 앱들은 거의 동시에 알리고, proofmark test는 dotnet test가 끝난 바로 뒤에 그만 듣는다. Unix에서는 받는 쪽이 받기 전에 앱이 다 쓰고 끝날 수 있어, 그때 줄에
/// 남아 있던 것이 사라진 적이 있다.
/// 운에 기대지 않는다: 알리는 스레드들을 장벽으로 맞추어 같은 순간에 잇고, 모두 끝난 바로 뒤에 <c>Finish</c>를 부르고, 여러 번 되풀이한다. dotnet을 띄우지 않는다.
/// </summary>
[TestClass]
public sealed class TestHostsTests
{
    /// <summary>잃은 바퀴가 이만큼이면 그만한다. 이을 곳이 사라지면 앱이 저마다 한도까지 기다리므로 다 돌면 오래 걸린다.</summary>
    const int Enough = 3;

    /// <summary>되풀이하는 수는 가설이다. 알림을 잃던 코드는 Linux에서 한 앱이 200바퀴 가운데 190바퀴를 잃었다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(1, 200, DisplayName = "one app")]
    [DataRow(8, 50, DisplayName = "eight apps at the same moment")]
    public void No_app_is_lost_when_the_apps_end_right_after_telling(int count, int rounds)
    {
        List<string> apps = [.. Enumerable.Range(0, count).Select(i => $"App{i}.Tests")];
        List<string> wrong = [];
        var round = 0;
        for (; round < rounds && wrong.Count < Enough; round++)
        {
            using var hosts = new TestHosts();
            using var together = new Barrier(count);
            // 스레드 풀이 바쁘면 장벽에 모이지 못하므로 앱마다 제 스레드를 쓴다.
            var telling = apps.Select(app => Task.Factory.StartNew(() =>
            {
                together.SignalAndWait();
                return Tell(hosts.Pipe, app);
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
            Task.WaitAll(telling);

            var (found, problems) = hosts.Finish();

            List<string> names = [.. found.Select(h => h.App).Order(StringComparer.Ordinal)];
            if (!names.SequenceEqual(apps) || problems.Count > 0)
                wrong.Add($"round {round}: heard [{string.Join(", ", names)}]; the apps saw [{string.Join("; ", telling.Select(t => t.Result).OfType<string>())}]; problems [{string.Join("; ", problems)}]");
        }

        Assert.IsEmpty(wrong, $"{wrong.Count} of the first {round} rounds lost an app:\n" + string.Join("\n", wrong));
    }

    /// <summary>
    /// 엔진의 HostNotice가 하는 그대로 알린다: 잇고, 다 쓰고, 답을 기다리지 않고 닫는다. 알리지 못해도 앱은 그대로 끝나므로 던지지 않고 까닭을 돌려준다.
    /// 엔진의 것은 그 뒤로 이 프로세스가 불러오는 어셈블리를 계속 알리므로 여기서 부르지 않는다.
    /// </summary>
    static string? Tell(string pipe, string app)
    {
        var notice = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["host"] = Guid.NewGuid().ToString("N"),
            ["stubRuns"] = 1,
            ["build"] = Guid.NewGuid(),
            ["run"] = Guid.NewGuid(),
            ["location"] = $"/apps/{app}/{app}.dll",
            ["process"] = "/usr/bin/dotnet",
            ["entry"] = app,
            ["started"] = DateTime.UtcNow.Ticks,
            ["directory"] = "/apps",
            ["base"] = $"/apps/{app}",
            ["deps"] = "",
            ["arguments"] = new[] { "--no-progress" },
            ["environment"] = new Dictionary<string, string> { ["PATH"] = "/usr/bin" },
        });
        try
        {
            using var stream = new NamedPipeClientStream(".", pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            stream.Connect(10_000);
            stream.Write(notice);
            return null;
        }
        catch (Exception error) when (error is IOException or TimeoutException)
        {
            return $"{app}: {error.Message}";
        }
    }
}
