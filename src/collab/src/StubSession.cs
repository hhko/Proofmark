using System.Globalization;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>proofmark test 한 번의 stub 실행이 모두 함께 쓰는 것: 세션, 결과 폴더, 작업 폴더(<see cref="StubWorkspace"/>), 알릴 곳, 걸린 시간.</summary>
/// <param name="project">테스트 프로젝트의 폴더. 작업 폴더에 적어 둔다.</param>
/// <param name="left">앞 명령의 stub이 남겼고 지우지 못한 것들의 경로.</param>
internal sealed class StubSession(string id, string results, string workspace, string? project, IReadOnlyCollection<string> left, TextWriter stderr)
{
    readonly Lock gate = new();
    readonly List<StubHost> low = [];
    bool ended;
    int records, runs;
    TimeSpan making, starting, running;

    public string Id => id;

    public string Results => results;

    /// <summary>앞 명령의 stub이 남긴 것의 목록. 엔진은 거기 적힌 것을 본 property의 실패를 거부로 세지 않는다.</summary>
    public string LeftBefore { get; } = Path.Combine(workspace, "left-before");

    /// <summary>호스트 하나의 파일들이 쓸, 겹치지 않는 이름의 앞부분. 작업 폴더는 처음 부를 때 만든다.</summary>
    public string NewRecord()
    {
        lock (gate)
        {
            if (records == 0)
            {
                StubWorkspace.Create(workspace, project);
                File.WriteAllLines(LeftBefore, left.Order(StringComparer.Ordinal).Select(static path => "\"" + JsonEncodedText.Encode(path) + "\""));
            }

            return Path.Combine(workspace, (++records).ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>사용자의 테스트가 도는 동안이면, 이 호스트가 남는 CPU만 쓰게 한다.</summary>
    public void Lower(StubHost host)
    {
        lock (low)
        {
            if (ended) return;
            host.IsLow = true;
            low.Add(host);
        }
    }

    /// <summary>
    /// 사용자의 테스트가 끝났다. 낮춰 둔 호스트를 모두 함께 되돌린다. 하나씩 차례로 되돌리면, 아직 서는 중인 낮은 호스트를 기다리는 동안 다른 프로그램이 CPU를 먼저 받는다.
    /// </summary>
    public void TestsEnded()
    {
        lock (low)
        {
            ended = true;
            foreach (var host in low) host.IsLow = false;
            low.Clear();
        }
    }

    public void Tell(string text)
    {
        lock (stderr) stderr.Write("proofmark: " + text + "\n");
    }

    /// <summary>끝난 호스트가 새로 만든 것을 지운다. 지우지 못한 것의 기록이 앱마다 하나가 아니라 하나뿐이라 차례로 한다.</summary>
    public void Sweep(string stub, string made, DateTime from)
    {
        if (!File.Exists(made)) return;
        lock (gate) StubWorkspace.Sweep(stderr, stub, made, from);
    }

    /// <summary>사용자의 테스트가 끝난 뒤에 stub을 만드느라 걸린 시간을 더한다.</summary>
    public void Made(TimeSpan took)
    {
        lock (gate) making += took;
    }

    /// <summary>호스트 하나가 끝났다. 사용자의 테스트가 끝난 뒤에 기다린 시간만 더한다: 첫 property에 닿기까지와 그 뒤.</summary>
    public void Ran(TimeSpan start, TimeSpan run)
    {
        lock (gate)
        {
            runs++;
            starting += start;
            running += run;
        }
    }

    /// <summary>걸린 시간을 한 줄로 알린다.</summary>
    /// <param name="tests">dotnet test가 걸린 시간.</param>
    /// <param name="took">그 뒤에 stub을 돌리느라 걸린 시간.</param>
    public void TellTimes(TimeSpan tests, TimeSpan took) => Tell(string.Create(CultureInfo.InvariantCulture,
        $"dotnet test took {tests.TotalSeconds:F1} s; {runs} {(runs == 1 ? "run" : "runs")} on engine stubs took {took.TotalSeconds:F1} s after it (summed over runs: making stubs {making.TotalSeconds:F1} s, starting test hosts {starting.TotalSeconds:F1} s, running properties {running.TotalSeconds:F1} s)."));
}
