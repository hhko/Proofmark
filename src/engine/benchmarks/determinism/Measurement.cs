using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Proofmark.Benchmarks.Determinism;

/// <summary>모음을 도는 방식: 이름(결과 폴더 이름), property를 병렬로 돌리는지, 순서를 섞는 seed.</summary>
public sealed record Schedule(string Name, bool Parallel = false, int? Shuffle = null);

/// <summary>커밋한 재현 토큰 하나와 그 토큰이 다시 만들어야 할 반례(엔진이 쓴 글자).</summary>
public sealed record FixtureEntry(string Property, string Token, IReadOnlyList<string> Counterexample);

/// <summary>모음을 한 번 돈 결과: 정규화한 출력과, 고정 토큰 가운데 같은 반례를 다시 만든 수.</summary>
public sealed record SuiteOutput(string Text, int ReplayMatched, int ReplayTotal);

/// <summary>
/// 모음을 고정한 seed로 돌려 정규화한 출력을 만든다. 출력에는 시각, 경로, 머신이 없다. 블록은 맨 앞 칸에서 시작하는 줄 하나와 두 칸 들여 쓴 줄들이고,
/// 순서는 도는 순서와 관계없이 언제나 property 순, seed 순이다. 블록: property × seed마다 실행 하나(사례마다 뽑은 값, 판정, 실패면 재현 토큰,
/// 토큰의 선택 기록, 반례, 엔진의 실패 메시지), seed마다 CLI 리포트(그 seed의 결과 폴더), 고정 토큰마다 재생 결과.
/// 축소기가 생기면 반례가 축소 결과가 되고 출력도 그것을 담는다.
/// </summary>
public static class Measurement
{
    /// <summary>고정한 seed. property 10개 × seed 10개 = 실행 100회(`crit:det.same-seed`의 정의).</summary>
    public static IReadOnlyList<ulong> Seeds { get; } = [0, 1, 2, 42, 431, 432, 433, 434, 0x9E3779B97F4A7C15, ulong.MaxValue];

    /// <summary>병렬로 돌릴 때 동시에 도는 property의 수. 장비 안의 흉내이고, 실제 테스트 프레임워크의 병렬 실행은 Hosts가 잰다(Q436).</summary>
    const int ParallelWorkers = 8;

    /// <summary>엔진이 결과 파일을 쓰는 폴더의 환경 변수(엔진의 ResultFormat.Variable).</summary>
    public const string ResultsVariable = "PROOFMARK_RESULTS";

    /// <summary>엔진이 결과 파일에 적는 세션의 환경 변수(엔진의 ResultFormat.SessionVariable).</summary>
    public const string SessionVariable = "PROOFMARK_SESSION";

    /// <summary>
    /// 측정이 쓰는 세션. 리포트는 세션의 결과만 판정하므로(Q444) 측정도 세션 하나로 돈다. 값이 고정이라 결과 파일과 리포트의 바이트는 실행, 런타임,
    /// OS마다 같다. 바깥 환경의 세션은 쓰지 않는다.
    /// </summary>
    public const string Session = "determinism";

    /// <summary>
    /// 모음 전체를 돈다. 결과 폴더는 환경 변수로 정하므로 프로세스 전체에 걸린다. 그래서 seed마다 폴더를 바꾸고, 병렬은 한 seed 안의 property끼리만이다.
    /// <paramref name="scratch"/> 아래에 일정 이름의 폴더를 만들어 쓴다.
    /// </summary>
    public static SuiteOutput Run(Schedule schedule, IReadOnlyList<FixtureEntry> fixture, string scratch)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(fixture);
        var properties = Suite.All;
        var runs = new string[properties.Count * Seeds.Count];
        var reports = new string[Seeds.Count];
        var replays = new (bool Matched, string Text)[fixture.Count];
        var random = schedule.Shuffle is { } shuffle ? new Random(shuffle) : null;
        var root = Path.Combine(scratch, schedule.Name);
        Environment.SetEnvironmentVariable(SessionVariable, Session);
        try
        {
            foreach (var s in Order(Seeds.Count, random))
            {
                var folder = Path.Combine(root, s.ToString(CultureInfo.InvariantCulture));
                Environment.SetEnvironmentVariable(ResultsVariable, folder);
                Each(Order(properties.Count, random), schedule.Parallel, p => runs[(p * Seeds.Count) + s] = RunOne(properties[p], Seeds[s]));
                reports[s] = Report(folder, Seeds[s]);
            }

            Environment.SetEnvironmentVariable(ResultsVariable, Path.Combine(root, "replay"));
            Each(Order(fixture.Count, random), schedule.Parallel, i => replays[i] = Replay(fixture[i]));
        }
        finally
        {
            Environment.SetEnvironmentVariable(ResultsVariable, null);
            Environment.SetEnvironmentVariable(SessionVariable, null);
        }

        var text = new StringBuilder("proofmark-determinism 1\n")
            .Append(CultureInfo.InvariantCulture, $"properties {properties.Count} seeds {Seeds.Count} runs {runs.Length} fixture {fixture.Count}\n");
        foreach (var run in runs) text.Append(run);
        foreach (var report in reports) text.Append(report);
        foreach (var (_, replay) in replays) text.Append(replay);
        return new(text.ToString(), replays.Count(r => r.Matched), replays.Length);
    }

    /// <summary>두 출력에서 다른 블록의 수. 블록 수가 다르면 남는 블록도 다르다고 센다.</summary>
    public static int Differences(string expected, string actual)
    {
        var (a, b) = (Blocks(expected), Blocks(actual));
        return a.Zip(b).Count(pair => !string.Equals(pair.First, pair.Second, StringComparison.Ordinal)) + Math.Abs(a.Count - b.Count);
    }

    static List<string> Blocks(string text)
    {
        List<string> blocks = [];
        var current = new StringBuilder();
        foreach (var line in text.Split('\n'))
        {
            if (line.Length > 0 && line[0] != ' ' && current.Length > 0)
            {
                blocks.Add(current.ToString());
                current.Clear();
            }

            current.Append(line).Append('\n');
        }

        blocks.Add(current.ToString());
        return blocks;
    }

    /// <summary>고정 토큰 파일을 만든다: 실패하는 property마다 앞의 seed 두 개의 토큰과 반례.</summary>
    public static IReadOnlyList<FixtureEntry> Record(string scratch)
    {
        List<FixtureEntry> entries = [];
        Environment.SetEnvironmentVariable(ResultsVariable, Path.Combine(scratch, "fixture"));
        try
        {
            foreach (var property in Suite.All)
            {
                foreach (var seed in Seeds)
                {
                    if (entries.Count(e => e.Property == property.Name) >= 2) break;
                    try
                    {
                        property.Run(new(new() { Seed = seed }));
                    }
                    catch (PropertyFailedException failure) when (failure.ReplayToken is { } token)
                    {
                        entries.Add(new(property.Name, token, Tokens.Counterexample(failure.Message)));
                    }
                }
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(ResultsVariable, null);
        }

        return entries;
    }

    public static IReadOnlyList<FixtureEntry> ReadFixture(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        return
        [
            .. document.RootElement.GetProperty("entries").EnumerateArray().Select(e => new FixtureEntry(
                e.GetProperty("property").GetString()!,
                e.GetProperty("token").GetString()!,
                [.. e.GetProperty("counterexample").EnumerateArray().Select(v => v.GetString()!)])),
        ];
    }

    public static byte[] FixtureBytes(IReadOnlyList<FixtureEntry> entries, string recordedOn)
    {
        ArgumentNullException.ThrowIfNull(entries);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new() { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteString("recordedOn", recordedOn);
            writer.WriteStartArray("entries");
            foreach (var entry in entries)
            {
                writer.WriteStartObject();
                writer.WriteString("property", entry.Property);
                writer.WriteString("token", entry.Token);
                writer.WriteStartArray("counterexample");
                foreach (var value in entry.Counterexample) writer.WriteStringValue(value);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return [.. stream.ToArray(), (byte)'\n'];
    }

    static int[] Order(int count, Random? random)
    {
        int[] order = [.. Enumerable.Range(0, count)];
        random?.Shuffle(order);
        return order;
    }

    static void Each(int[] order, bool parallel, Action<int> body)
    {
        if (parallel)
        {
            Parallel.ForEach(order, new ParallelOptions { MaxDegreeOfParallelism = ParallelWorkers }, body);
            return;
        }

        foreach (var i in order) body(i);
    }

    static string RunOne(Property property, ulong seed)
    {
        var trace = new Trace(new() { Seed = seed });
        string outcome;
        try
        {
            property.Run(trace);
            outcome = "  outcome passed\n";
        }
        catch (PropertyFailedException failure)
        {
            outcome = Failure(failure);
        }

        return string.Create(CultureInfo.InvariantCulture, $"run {property.Name} seed {seed}\n") + trace.Text + outcome;
    }

    static string Failure(PropertyFailedException failure)
    {
        var text = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"  outcome {(failure.Case < 0 ? "rejected" : "failed")}\n  case {failure.Case}\n  seed {failure.Seed}\n");
        if (failure.ReplayToken is { } token)
        {
            text.Append("  token ").Append(token).Append('\n')
                .Append("  signature ").Append(failure.Signature).Append('\n')
                .Append("  choices ").Append(Tokens.Choices(token)).Append('\n');
        }

        text.Append("  counterexample ").Append(string.Join(" | ", Tokens.Counterexample(failure.Message))).Append('\n');
        if (failure.InnerException is { } cause) text.Append("  cause ").Append(cause.GetType().FullName).Append('\n');
        foreach (var line in failure.Message.TrimEnd('\n').Split('\n')) text.Append("  > ").Append(line).Append('\n');
        return text.ToString();
    }

    /// <summary>그 seed의 결과 폴더로 측정 세션의 CLI 리포트를 만든다. 세션을 손으로 정하므로 proofmark test가 제 세션에 내리는 판정(HarnessEntry.Judge, Q507)을 받는다. 관문을 끄므로 stub 실행이 필요 없다. 표준 오류는 경로를 담으므로 버린다.</summary>
    static string Report(string folder, ulong seed)
    {
        using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        var code = Cli.HarnessEntry.Judge(["--results", folder, "--no-gates", "--session", Session], stdout, TextWriter.Null);
        var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"report seed {seed} exit {code}\n");
        foreach (var line in stdout.ToString().TrimEnd('\n').Split('\n')) text.Append("  | ").Append(line).Append('\n');
        return text.ToString();
    }

    /// <summary>고정 토큰 하나를 다시 돌린다. 같은 반례로 실패하고 같은 토큰을 내면 맞다.</summary>
    static (bool Matched, string Text) Replay(FixtureEntry entry)
    {
        var head = $"replay {entry.Property} {entry.Token}\n";
        if (Suite.All.FirstOrDefault(p => p.Name == entry.Property) is not { } property) return (false, head + "  result unknown-property\n");
        var trace = new Trace(new() { Replay = entry.Token });
        try
        {
            property.Run(trace);
            return (false, head + trace.Text + "  result passed\n");
        }
        catch (PropertyFailedException failure)
        {
            var counterexample = Tokens.Counterexample(failure.Message);
            var matched = counterexample.SequenceEqual(entry.Counterexample, StringComparer.Ordinal) && failure.ReplayToken == entry.Token;
            return (matched, head + trace.Text + "  counterexample " + string.Join(" | ", counterexample) + "\n  result " + (matched ? "same" : "different") + "\n");
        }
        catch (ArgumentException rejected)
        {
            return (false, head + "  result rejected " + rejected.GetType().FullName + "\n");
        }
    }
}
