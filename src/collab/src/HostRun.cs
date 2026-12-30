using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>호스트 하나가 끝나고 남긴 것.</summary>
/// <param name="Code">종료 코드. 나아가지 않아 끊었으면 null이다.</param>
/// <param name="IsDone">엔진이 property를 모두 가려 적었는가(엔진의 Alive). 그 뒤에 어떻게 끝났는지는 결과와 상관없다.</param>
/// <param name="Running">다 가리지 못하고 끝날 때 돌던 property.</param>
/// <param name="Cut">그 가운데, 끝나지 않아 엔진이 끊던 것.</param>
/// <param name="Rows">적은 결과. 시작했다고만 적은 것도 있다.</param>
/// <param name="Blocks">막은 일.</param>
/// <param name="Output">출력의 끝.</param>
/// <param name="Changed">도는 동안 사본에서 바뀐 실행 파일. 있으면 무엇을 돌렸는지 모르므로 결과를 쓰지 않는다.</param>
internal sealed record HostEnd(int? Code, bool IsDone, IReadOnlyCollection<string> Running, IReadOnlyCollection<string> Cut, IReadOnlyList<StubRow> Rows, IReadOnlyList<StubBlock> Blocks, IReadOnlyList<string> Output,
    string? Changed);

/// <summary>
/// stub 호스트 하나를 띄우고 거둔다(#226). 띄울 때마다 그 호스트만의 것을 새로 만든다: 할 일(<see cref="StubPlan"/>), 결과를 적을 폴더, 임시 폴더, 막은 일과 새로 만든 파일의 목록. 그래서 죽은 호스트가
/// 적다 만 것이 다시 띄운 호스트의 것에 섞이지 않고, 두 호스트가 서로의 것을 보지 않는다.
/// </summary>
internal sealed class HostRun : IDisposable
{
    /// <summary>호스트가 서서 앱의 코드 앞까지 오는 데 주는 시간. 가설이다.</summary>
    static readonly TimeSpan StandLimit = TimeSpan.FromMinutes(1);

    readonly StubSession session;
    readonly StubApp app;
    readonly StubSeat seat;
    readonly string record;
    readonly StubHost host;
    readonly NamedPipeServerStream reached;
    readonly Task<TimeSpan?> reaching;
    readonly CancellationTokenSource stop = new();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly DateTime from = DateTime.UtcNow;
    TimeSpan opened;
    Task? clearing;

    HostRun(StubSession session, StubApp app, StubSeat seat, string record, ProcessStartInfo info, string pipe)
    {
        (this.session, this.app, this.seat, this.record) = (session, app, seat, record);
        reached = new(pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            host = StubHost.Park(info, seat.Holders);
        }
        catch
        {
            reached.Dispose();
            stop.Dispose();
            throw;
        }

        reaching = Reach();
    }

    public string Stub => app.Stubs[seat.Stub].Name;

    /// <inheritdoc cref="HostStart.IsNarrow"/>
    public bool IsNarrow { get; private init; }

    /// <summary>가장 많이 쓴 메모리. 끝났으면 0이다.</summary>
    public long Size => host.Size;

    string Results => record + ".ahead";

    string Marks => record + ".plan" + ResultFormat.RunningSuffix;

    /// <summary>막은 일을 적는 파일과, 새로 만든 파일을 적는 파일.</summary>
    string Events => record + ".blocks";

    /// <inheritdoc cref="Events"/>
    string Made => record + StubWorkspace.Made;

    /// <summary>엔진이 보낸 경로의 것을 두는 폴더.</summary>
    string Shadow => record + ".shadow";

    /// <summary>
    /// 띄워서, 앱의 코드가 첫 문(엔진의 Turn)까지 돌게 한다. 한도 안에 서지 못하면 던진다. 세우지 않고 돌리는 길은 없다: 차례를 지키지 않는 호스트는 사용자의 테스트나 다른 stub과 부딪힐 수 있다.
    /// </summary>
    /// <param name="tests">부를 테스트. null이면 구현 실행이 부른 것을 모두 부른다.</param>
    /// <param name="isLow">사용자의 테스트가 아직 도는가.</param>
    public static HostRun Start(StubSession session, StubApp app, AllowedPlaces places, StubSeat seat, StubPlan plan, IReadOnlyCollection<TestName>? tests, bool isLow)
    {
        var (record, pipe) = (session.NewRecord(), TestHosts.NewPipe());
        try
        {
            var temporary = StubWorkspace.MakeTemporary(record);
            var start = HostStart.Of(app.Host, app.Hooks, seat.Folder, temporary, tests);
            HostRun run = new(session, app, seat, record, start.Info, pipe) { IsNarrow = start.IsNarrow };
            try
            {
                if (isLow) session.Lower(run.host);
                if (run.host.Release(run.Variables(places, plan with { Filter = start.Filter }, pipe, temporary), StandLimit)) return run;
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"the test host of {app.Host.App} did not start in {StandLimit.TotalSeconds:F0} s.{EndOf(run.host.Output)}"));
            }
            catch
            {
                run.Dispose();
                throw;
            }
        }
        catch
        {
            StubWorkspace.DeleteTemporary(record);
            throw;
        }
    }

    /// <summary>오류에 붙일 출력의 끝.</summary>
    public static string EndOf(IReadOnlyList<string> output) => output.Count == 0 ? "" : " The end of its output:\n" + string.Join('\n', output.Select(static line => "  " + line));

    /// <summary>엔진에 줄 것을 적고, 그 자리들을 알린다. 엔진은 풀려난 뒤에 읽는다.</summary>
    Dictionary<string, string> Variables(AllowedPlaces places, StubPlan plan, string pipe, string temporary)
    {
        Directory.CreateDirectory(Results);
        using (var file = File.Create(record + ".plan")) plan.Write(file);
        var (sent, test) = (record + ".shadows", app.Host);
        File.WriteAllLines(sent, places.Sent.OrderBy(static s => s.Key, StringComparer.Ordinal).Select(static s => $"[{Quote(s.Key)},{(s.Value is null ? "null" : Quote(s.Value))}]"));
        Dictionary<string, string> variables = new(StringComparer.Ordinal)
        {
            [ResultFormat.SessionVariable] = session.Id,
            [ResultFormat.Variable] = Results,
            [ResultFormat.HostVariable] = pipe,
            [ResultFormat.StubVariable] = Stub,
            [ResultFormat.StubPlanVariable] = record + ".plan",
            [ResultFormat.StubBaseVariable] = HostStart.InCopy(test.Base, test.Folder, seat.Folder),
            [ResultFormat.StubDiskVariable] = string.Create(CultureInfo.InvariantCulture, $"{test.Started}\n{seat.Folder}\n{test.Folder}"),
            [ResultFormat.StubPathsVariable] = Events + "\n" + Made + "\n" + session.LeftBefore,
            [ResultFormat.StubAllowVariable] = places.Lines,
            [ResultFormat.StubShadowVariable] = Shadow + "\n" + sent + "\n" + (app.ReadsUnseen ? "hold" : ""),
            [ResultFormat.StubTemporaryVariable] = temporary,
        };
        if (app.Loads.Sent.Count == 0) return variables;
        variables[ResultFormat.StubLoadsVariable] = record + ".loads";
        File.WriteAllLines(record + ".loads", app.Loads.Sent.Select(s => $"[{Quote(s.From)},{Quote(Path.Combine(seat.Folder, s.Name))}]"));
        return variables;
    }

    static string Quote(string text) => "\"" + JsonEncodedText.Encode(text) + "\"";

    /// <summary>엔진은 첫 property에 닿으면 이 파이프에 잇기만 한다. 닿지 않고 끝나면 null이다.</summary>
    async Task<TimeSpan?> Reach()
    {
        try
        {
            await reached.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
            return clock.Elapsed;
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>사용자의 테스트가 끝났다. 첫 문을 열고, 그때부터 걸린 시간을 센다.</summary>
    public void Open()
    {
        opened = clock.Elapsed;
        host.IsLow = false;
        host.Open(1);
    }

    /// <summary>메모리가 모자라 그만둔다. 둘째 문 안쪽이라 언제 끊어도 바깥에 남는 것이 없다.</summary>
    public void Stop() => host.Stop();

    /// <summary>다른 stub 호스트가 모두 끝났다. 둘째 문을 열고, 끝날 때까지 기다려 남긴 것을 거둔다.</summary>
    /// <param name="limit">이만큼 나아가지 않으면 끊는다: property가 하나도 시작하거나 끝나지 않은 시간이다.</param>
    public HostEnd End(TimeSpan limit)
    {
        host.Open(2);
        var code = host.Wait(limit, Count, IsCloning);
        var ended = clock.Elapsed;
        stop.Cancel();
        var first = reaching.GetAwaiter().GetResult() is { } at ? (at > opened ? at : opened) : ended;
        session.Ran(first - opened, ended - first);
        var (isDone, running, cut) = Lives();
        var blocks = Blocks();
        var output = host.Output;
        foreach (var line in output.Where(static l => l.StartsWith(ResultFormat.StoppedMark, StringComparison.Ordinal)))
            session.Tell($"a run on stub \"{Stub}\" was stopped before it could {line[ResultFormat.StoppedMark.Length..]}, because a stub gives wrong values that could damage data outside the tests.");
        HostEnd end = new(code, isDone, running, cut, Rows(), blocks, output, app.ChangedIn(seat));
        Clear();
        return end;
    }

    /// <summary>엔진이 지금까지 시작하고 끝낸 property의 수.</summary>
    long Count()
    {
        try
        {
            using var marks = File.OpenHandle(Marks, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> count = stackalloc byte[sizeof(long)];
            return RandomAccess.Read(marks, count, ResultFormat.RunningCount) == count.Length ? BinaryPrimitives.ReadInt64LittleEndian(count) : 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // 엔진이 아직 시작하지 않았다.
            return 0;
        }
    }

    /// <summary>서버가 DB를 베끼는 중인가. 큰 DB는 오래 걸리고, 제품이나 property와 상관없다.</summary>
    bool IsCloning()
    {
        try
        {
            using var file = new FileStream(Events, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var lines = new StreamReader(file);
            var clones = lines.ReadToEnd().Split('\n').Select(StubBlock.Read).OfType<StubBlock>().Where(static b => b.What.Length == 0).ToLookup(static b => b.Place);
            return clones[ResultFormat.CloneMade].Count() > clones[ResultFormat.CloneReady].Count();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    (bool IsDone, HashSet<string> Running, HashSet<string> Cut) Lives()
    {
        HashSet<string> running = [with(StringComparer.Ordinal)], cut = [with(StringComparer.Ordinal)];
        var bytes = File.Exists(Marks) ? File.ReadAllBytes(Marks) : [];
        if (bytes is [ResultFormat.RunningDone, ..]) return (true, running, cut);
        for (var at = ResultFormat.RunningSize; at < bytes.Length; at += ResultFormat.RunningSize)
        {
            if (bytes[at] is not (ResultFormat.RunningNow or ResultFormat.RunningCut)) continue;
            var id = Encoding.UTF8.GetString(bytes.AsSpan(at + 1, ResultFormat.RunningSize - 1)).TrimEnd('\0');
            running.Add(id);
            if (bytes[at] == ResultFormat.RunningCut) cut.Add(id);
        }

        return (false, running, cut);
    }

    List<StubRow> Rows()
    {
        List<StubRow> rows = [];
        foreach (var file in Directory.EnumerateFiles(Results, "*" + ResultFormat.StubResultsSuffix).Order(StringComparer.Ordinal))
        {
            try
            {
                rows.AddRange(StubLogReader.Read(file));
            }
            catch (Exception error) when (error is JsonException or InvalidDataException or KeyNotFoundException or FormatException)
            {
                throw new InvalidOperationException($"the results that stub \"{Stub}\" wrote are broken: {error.Message}", error);
            }
        }

        return rows;
    }

    /// <summary>막은 일을 읽는다. 끝난 호스트가 지우지 못한 PostgreSQL의 복제본은 알린다.</summary>
    List<StubBlock> Blocks()
    {
        if (!File.Exists(Events)) return [];
        var all = File.ReadLines(Events).Select(StubBlock.Read).OfType<StubBlock>().ToList();
        SortedSet<string> clones = [with(StringComparer.Ordinal)];
        foreach (var one in all.Where(static b => b.What.Length == 0))
        {
            if (one.Place == ResultFormat.CloneMade) clones.Add(one.Database!);
            else if (one.Place == ResultFormat.CloneDropped) clones.Remove(one.Database!);
        }

        foreach (var clone in clones)
            session.Tell($"a run on stub \"{Stub}\" may have left the PostgreSQL database {clone}. The next proofmark test on this computer that uses the server deletes it; delete it yourself if there is none.");
        return [.. all.Where(static b => b.What.Length > 0)];
    }

    /// <summary>
    /// 이 호스트가 남긴 것을 지운다. 바깥에 새로 만든 파일은 다음 호스트가 둘째 문을 지나기 전에 없어야 하므로 여기서 지우고, 이 호스트만 쓰던 폴더는 뒤에서 지운다: DB가 크면 오래 걸린다.
    /// </summary>
    void Clear()
    {
        if (clearing is not null) return;
        session.Sweep(Stub, Made, from);
        app.Leave(seat);
        clearing = Task.Run(() =>
        {
            StubWorkspace.DeleteTemporary(record);
            FolderCopy.Delete(Shadow);
        });
    }

    public void Dispose()
    {
        host.Dispose();
        stop.Cancel();
        reached.Dispose();
        Clear();
        clearing?.Wait();
        stop.Dispose();
    }
}
