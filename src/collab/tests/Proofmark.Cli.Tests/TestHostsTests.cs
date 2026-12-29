using System.IO.Pipes;
using System.Text.Json;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 구현을 돌린 테스트 앱들이 자신을 알리는 파이프(<see cref="TestHosts"/>, #226)는 알림을 하나도 잃지 않는다. 잃으면 그 앱의 property가 모두 까닭 없이 증명되지 않는다.
/// 앱은 뜨자마자 알리고 도구가 놓아줄 때까지 기다린다(Q589). 그사이 도구가 앱의 자료 파일을 베낀다. 뒤늦게 불러온 어셈블리는 알리기만 하고 기다리지 않으므로, 앱은 그 말을 하자마자 끝날 수 있다. 솔루션의 앱들은 거의 동시에
/// 알리고, proofmark test는 dotnet test가 끝난 바로 뒤에 그만 듣는다. Unix에서는 받는 쪽이 받기 전에 앱이 다 쓰고 끝날 수 있어, 그때 줄에 남아 있던 것이 사라진 적이 있다.
/// 운에 기대지 않는다: 알리는 스레드들을 장벽으로 맞추어 같은 순간에 잇고, 모두 끝난 바로 뒤에 <c>Finish</c>를 부르고, 여러 번 되풀이한다. dotnet을 띄우지 않는다.
/// </summary>
[TestClass]
public sealed class TestHostsTests
{
    /// <summary>잃은 바퀴가 이만큼이면 그만한다. 이을 곳이 사라지면 앱이 저마다 한도까지 기다리므로 다 돌면 오래 걸린다.</summary>
    const int Enough = 3;

    /// <summary>엔진이 놓아주기를 기다리는 한도(Q589).</summary>
    static readonly TimeSpan HeldAtMost = TimeSpan.FromSeconds(10);

    /// <summary>앱마다 뜬 것을 알리고, 놓이면 뒤늦게 불러온 것을 알리고, 곧바로 끝난다. 되풀이하는 수는 가설이다. 알림을 잃던 코드는 Linux에서 한 앱이 200바퀴 가운데 190바퀴를 잃었다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(1, 200, DisplayName = "one app")]
    [DataRow(8, 50, DisplayName = "eight apps at the same moment")]
    public void Nothing_is_lost_when_the_apps_end_right_after_telling(int count, int rounds)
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
                var host = Guid.NewGuid().ToString("N");
                together.SignalAndWait();
                return Tell(hosts.Pipe, host, app) ?? TellLoaded(hosts.Pipe, host, LateFile(app));
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
            Task.WaitAll(telling);

            var (found, problems) = hosts.Finish();

            List<string> names = [.. found.Select(h => h.App).Order(StringComparer.Ordinal)];
            List<string> loaded = [.. found.SelectMany(h => h.Loaded.Select(file => h.App + " " + file)).Order(StringComparer.Ordinal)];
            if (!names.SequenceEqual(apps) || !loaded.SequenceEqual(apps.Select(app => app + " " + LateFile(app))) || problems.Count > 0)
                wrong.Add($"round {round}: heard [{string.Join(", ", names)}] and late [{string.Join(", ", loaded)}]; the apps saw [{string.Join("; ", telling.Select(t => t.Result).OfType<string>())}]; problems [{string.Join("; ", problems)}]");
        }

        Assert.IsEmpty(wrong, $"{wrong.Count} of the first {round} rounds lost something:\n" + string.Join("\n", wrong));
    }

    /// <summary>도구가 앱의 자료 파일을 다 베낄 때까지 앱은 놓이지 않는다. 먼저 놓이면 사용자의 테스트가 바꾼 파일을 베끼게 된다.</summary>
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void App_is_held_until_its_files_are_copied()
    {
        using var asked = new ManualResetEventSlim();
        var copied = new TaskCompletionSource();
        using var hosts = new TestHosts(_ =>
        {
            asked.Set();
            return copied.Task;
        });
        var telling = Task.Factory.StartNew(() => Tell(hosts.Pipe, Guid.NewGuid().ToString("N"), "App.Tests"), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(asked.Wait(TimeSpan.FromSeconds(30)), "Precondition: the tool heard the app.");

        // 놓였다면 0.5초 안에 보인다. 짧아서 못 보면 통과할 뿐이고, 맞는 도구가 이것 때문에 떨어지지는 않는다.
        Assert.IsFalse(telling.Wait(TimeSpan.FromMilliseconds(500)), "The app was let go before its files were copied.");
        copied.SetResult();

        Assert.IsTrue(telling.Wait(TimeSpan.FromSeconds(30)), "The app was not let go after its files were copied.");
        Assert.IsNull(telling.Result);
        Assert.HasCount(1, hosts.Finish().Hosts);
    }

    /// <summary>베끼는 일이 끝나지 않아도 도구는 앱을 10초쯤이면 놓아준다. 그 앱도 잃지 않는다. 여기서는 앱이 더 오래 기다리므로, 놓였다면 도구가 놓은 것이다.</summary>
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void App_is_let_go_although_its_files_are_never_copied()
    {
        var never = new TaskCompletionSource();
        using var hosts = new TestHosts(_ => never.Task);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var told = Tell(hosts.Pipe, Guid.NewGuid().ToString("N"), "App.Tests", patience: HeldAtMost * 3);

        // 두 배는 바쁜 기계를 위한 여유다.
        Assert.IsNull(told);
        Assert.IsLessThan(HeldAtMost * 2, clock.Elapsed, "The app was held far past the limit.");
        Assert.HasCount(1, hosts.Finish().Hosts);
        never.SetResult();
    }

    static string LateFile(string app) => $"/plugins/{app}.dll";

    /// <summary>
    /// 엔진이 앱이 뜰 때 하는 그대로 알린다: 두 방향으로 잇고, 한 줄을 쓰고, 도구가 파이프를 닫을 때까지 길어야 10초를 기다린다. 알리지 못해도 앱은 그대로 돌므로 던지지 않고 까닭을 돌려준다.
    /// 엔진의 것은 그 뒤로 이 프로세스가 불러오는 어셈블리를 계속 알리므로 여기서 부르지 않는다.
    /// </summary>
    static string? Tell(string pipe, string host, string app, TimeSpan? patience = null) => Send(app, pipe, patience ?? HeldAtMost, new()
    {
        ["host"] = host,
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

    /// <summary>엔진이 출력 폴더 밖에서 뒤늦게 불러온 어셈블리를 알리는 그대로다: 쓰기만 하고 기다리지 않는다.</summary>
    static string? TellLoaded(string pipe, string host, string file) => Send(file, pipe, patience: null, new() { ["host"] = host, ["loaded"] = new[] { file } });

    /// <summary><paramref name="patience"/>가 있으면 도구가 닫을 때까지 그만큼 기다리고, 없으면 쓰기만 한다.</summary>
    static string? Send(string who, string pipe, TimeSpan? patience, Dictionary<string, object> notice)
    {
        try
        {
            using var stream = new NamedPipeClientStream(".", pipe, patience is null ? PipeDirection.Out : PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            stream.Connect(10_000);
            stream.Write([.. JsonSerializer.SerializeToUtf8Bytes(notice), (byte)'\n']);
            stream.Flush();
            if (patience is not { } most) return null;
            using var limit = new CancellationTokenSource(most);
            return stream.ReadAsync(new byte[1], limit.Token).AsTask().GetAwaiter().GetResult() == 0 ? null : $"{who}: the tool answered instead of closing the pipe";
        }
        catch (OperationCanceledException)
        {
            return $"{who}: was not let go within {patience}";
        }
        catch (Exception error) when (error is IOException or TimeoutException)
        {
            return $"{who}: {error.Message}";
        }
    }
}
