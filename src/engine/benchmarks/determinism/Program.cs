using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Proofmark.Benchmarks.Determinism;

/// <summary>
/// 결정성 측정 장비의 진입점. 명령은 다섯이다.
/// <list type="bullet">
/// <item><c>run [--out &lt;파일&gt;] [--summary &lt;파일&gt;] [--commit &lt;sha&gt;] [--hosts on|off]</c>: 이 프로세스의 런타임에서 모음을 돌려 정규화 출력을
/// 파일로 쓰고 SHA-256을 보인다. 새 프로세스로 같은 seed를 다시 돌려 비교하고(det.same-seed), 고정 토큰을 재생하고(det.replay-token), 주변 상태를
/// 바꿔 다시 돌려 다른 블록을 세고, 실제 호스트(xUnit v3, MSTest)를 병렬과 순서를 바꿔 dotnet test로 돌려 다른 항목을 센다(det.no-ambient, Q436).
/// 기준마다 결과 한 줄을 표준 출력에 쓴다. <c>--hosts off</c>면 실제 호스트를 돌지 않고 det.no-ambient 줄도 쓰지 않는다(흉내만으로는 판정하지 않는다).</item>
/// <item><c>runtimes --out-dir &lt;폴더&gt; --label &lt;이름&gt; [--commit &lt;sha&gt;]</c>: 설치된 런타임 11.0.0(GA)과 가장 새 11.0.x에서 같은 빌드를
/// <c>dotnet exec --fx-version</c>으로 돌리고(Q431), 실제 호스트 단계를 한 번 돈 뒤, 출력과 요약을 폴더에 모아 이 머신의 결과 줄을 쓴다.
/// GA가 없으면 알리고 det.same-seed는 실패다.</item>
/// <item><c>compare --dir &lt;폴더&gt; --labels &lt;a,b,...&gt; [--commit &lt;sha&gt;]</c>: OS마다 모은 출력을 바이트로 비교하고(Q432) 세 결과 줄을 쓴다.</item>
/// <item><c>fixture --write &lt;파일&gt;</c>: 고정 토큰 파일을 다시 만든다(Q433). 커밋한 파일을 다른 OS가 재생한다.</item>
/// <item><c>child --out &lt;파일&gt; [--culture &lt;이름&gt;]</c>: run이 띄우는 자식 프로세스. 모음을 한 번 돌려 출력만 쓴다.</item>
/// </list>
/// 종료 코드: 0 모든 판정 통과, 1 판정 실패, 64 사용법 오류, 65 원본의 문턱이 장비와 맞지 않음.
/// </summary>
public static class Program
{
    const string GaRuntime = "11.0.0";

    /// <summary>자식 프로세스 하나를 기다리는 시간. 넘으면 죽이고 멈춘다.</summary>
    static readonly TimeSpan ChildTimeout = TimeSpan.FromMinutes(5);

    static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static int Main(string[] args)
    {
        try
        {
            return args switch
            {
                ["run", .. var rest] => RunCommand(Options(rest, "--out", "--summary", "--commit", "--hosts")),
                ["runtimes", .. var rest] => RuntimesCommand(Options(rest, "--out-dir", "--label", "--commit")),
                ["compare", .. var rest] => CompareCommand(Options(rest, "--dir", "--labels", "--commit")),
                ["fixture", .. var rest] => FixtureCommand(Options(rest, "--write")),
                ["child", .. var rest] => ChildCommand(Options(rest, "--out", "--culture")),
                _ => throw new UsageException("give one of the commands run, runtimes, compare, fixture"),
            };
        }
        catch (UsageException usage)
        {
            Console.Error.WriteLine("determinism: " + usage.Message + ".");
            return 64;
        }
    }

    static int RunCommand(Dictionary<string, string> options)
    {
        var root = Verdicts.Root();
        if (Verdicts.ThresholdProblem(root) is { } problem)
        {
            Console.Error.WriteLine("determinism: " + problem + ".");
            return 65;
        }

        var commit = Verdicts.Commit(options.GetValueOrDefault("--commit"), root);
        var measureHosts = options.GetValueOrDefault("--hosts", "on") switch
        {
            "on" => true,
            "off" => false,
            var other => throw new UsageException($"--hosts takes on or off, not '{other}'"),
        };
        Environment.SetEnvironmentVariable("PROOFMARK_REPLAY", null);
        Environment.SetEnvironmentVariable("PROOFMARK_SESSION", null);
        var fixture = Measurement.ReadFixture(Path.Combine(AppContext.BaseDirectory, "replay-fixture.json"));
        var scratch = Scratch();
        try
        {
            var baseline = Measurement.Run(new("baseline"), fixture, scratch);
            var bytes = Utf8.GetBytes(baseline.Text);
            var output = Path.GetFullPath(options.GetValueOrDefault("--out") ?? Path.Combine(Path.GetTempPath(), "proofmark-determinism.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllBytes(output, bytes);
            var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));

            // 같은 seed를 새 프로세스에서 다시 돈다. 같은 런타임, 같은 환경이다.
            var sameSeed = Measurement.Differences(baseline.Text, Child("process", scratch, [], []));

            // 주변 상태를 바꾼 실행. 병렬과 순서 섞기는 장비 안에서 흉내 내고, 아래 실제 호스트 단계가 테스트 프레임워크의 것으로 다시 잰다(Q436).
            List<(string Name, int Differences)> variants =
            [
                ("parallel", Measurement.Differences(baseline.Text, Measurement.Run(new("parallel", Parallel: true), fixture, scratch).Text)),
                ("shuffled", Measurement.Differences(baseline.Text, Measurement.Run(new("shuffled", Shuffle: 434), fixture, scratch).Text)),
                ("parallel-shuffled", Measurement.Differences(baseline.Text, Measurement.Run(new("parallel-shuffled", Parallel: true, Shuffle: 433), fixture, scratch).Text)),
                ("culture-time-zone", Measurement.Differences(baseline.Text, WithCulture("tr-TR", "ar-SA", "Asia/Kathmandu", () => Measurement.Run(new("culture"), fixture, scratch).Text))),
                ("environment", Measurement.Differences(baseline.Text, WithEnvironment(() => Measurement.Run(new("environment"), fixture, scratch).Text))),
                ("processor-count-1", Measurement.Differences(baseline.Text, Child("processor-count", scratch, [], [("DOTNET_PROCESSOR_COUNT", "1")]))),
                ("time-zone-process", Measurement.Differences(baseline.Text, Child("time-zone", scratch, ["--culture", "th-TH"], [("TZ", "Pacific/Chatham")]))),
            ];
            var ambient = variants.Sum(v => v.Differences);
            IReadOnlyList<HostOutcome>? hosts = measureHosts ? Hosts.Measure(root, scratch) : null;

            Console.Error.WriteLine($"determinism: .NET {Host.Framework} on {RuntimeInformation.RuntimeIdentifier}, {Environment.ProcessorCount} processors");
            Console.Error.WriteLine($"determinism: same seeds in a new process: {sameSeed} different blocks");
            Console.Error.WriteLine($"determinism: replay tokens: {baseline.ReplayMatched} of {baseline.ReplayTotal} gave the same counterexample");
            foreach (var (name, differences) in variants) Console.Error.WriteLine($"determinism: {name}: {differences} different blocks");

            if (options.GetValueOrDefault("--summary") is { } summary)
                File.WriteAllBytes(summary, Summary(sha, sameSeed, baseline, variants, hosts));

            List<(string, bool)> lines =
            [
                (Verdicts.SameSeed, sameSeed == 0),
                (Verdicts.ReplayToken, baseline.ReplayTotal > 0 && baseline.ReplayMatched == baseline.ReplayTotal),
            ];
            if (hosts is not null) lines.Add((Verdicts.NoAmbient, ambient == 0 && hosts.All(h => h.Pass)));
            else Console.Error.WriteLine("determinism: no det.no-ambient line, because the real-host step was skipped (--hosts off)");
            Console.WriteLine($"sha256 {sha} {output}");
            foreach (var (criterion, pass) in lines) Console.WriteLine(Verdicts.Line(criterion, pass, commit));
            return lines.All(l => l.Item2) ? 0 : 1;
        }
        finally
        {
            Delete(scratch);
        }
    }

    static int ChildCommand(Dictionary<string, string> options)
    {
        var output = Required(options, "--out");
        if (options.GetValueOrDefault("--culture") is { } name)
        {
            var culture = Culture(name);
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
        }

        Console.Error.WriteLine($"determinism: child process with culture '{CultureInfo.CurrentCulture.Name}', time zone {TimeZoneInfo.Local.Id}, {Environment.ProcessorCount} processors");
        var fixture = Measurement.ReadFixture(Path.Combine(AppContext.BaseDirectory, "replay-fixture.json"));
        var scratch = Scratch();
        try
        {
            File.WriteAllBytes(output, Utf8.GetBytes(Measurement.Run(new("baseline"), fixture, scratch).Text));
            return 0;
        }
        finally
        {
            Delete(scratch);
        }
    }

    static int FixtureCommand(Dictionary<string, string> options)
    {
        var path = Path.GetFullPath(Required(options, "--write"));
        var scratch = Scratch();
        try
        {
            Environment.SetEnvironmentVariable("PROOFMARK_REPLAY", null);
            Environment.SetEnvironmentVariable("PROOFMARK_SESSION", null);
            var entries = Measurement.Record(scratch);
            File.WriteAllBytes(path, Measurement.FixtureBytes(entries, RuntimeInformation.RuntimeIdentifier));
            Console.WriteLine($"wrote {entries.Count} replay tokens to {path}");
            return 0;
        }
        finally
        {
            Delete(scratch);
        }
    }

    /// <summary>GA와 가장 새 패치에서 같은 빌드를 돌린다. 같은 버전이면 한 번만 돈다.</summary>
    static int RuntimesCommand(Dictionary<string, string> options)
    {
        var folder = Path.GetFullPath(Required(options, "--out-dir"));
        var label = Required(options, "--label");
        var commit = Verdicts.Commit(options.GetValueOrDefault("--commit"), Verdicts.Root());
        Directory.CreateDirectory(folder);

        var installed = InstalledRuntimes();
        var gaInstalled = installed.Contains(GaRuntime);
        List<string> measured = [.. new[] { gaInstalled ? GaRuntime : null, installed.LastOrDefault() }.OfType<string>().Distinct()];
        if (measured.Count == 0) throw new UsageException("no stable .NET 11.0.x is installed");
        Console.Error.WriteLine($"determinism: installed 11.0 runtimes {string.Join(", ", installed)}; measuring {string.Join(", ", measured)}");

        foreach (var version in measured)
        {
            var (code, output, error) = Execute(Host.Exec(version,
            [
                "run", "--out", Path.Combine(folder, $"{label}.{version}.txt"), "--summary", Path.Combine(folder, $"{label}.{version}.json"), "--commit", commit,
                "--hosts", "off",
            ]));
            Console.Error.Write(error);
            Console.Error.Write(output);
            Console.Error.WriteLine($"determinism: .NET {version} exited with {code}");
        }

        // 실제 호스트는 dotnet test가 띄우므로 장비의 런타임과 관계없다. 머신마다 한 번 돈다.
        var scratch = Scratch();
        try
        {
            File.WriteAllBytes(Path.Combine(folder, label + ".hosts.json"), Hosts.Json(label, Hosts.Measure(Verdicts.Root(), scratch)));
        }
        finally
        {
            Delete(scratch);
        }

        using (var stream = File.Create(Path.Combine(folder, label + ".runtimes.json")))
        using (var writer = new Utf8JsonWriter(stream, new() { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteString("label", label);
            writer.WriteString("ga", GaRuntime);
            writer.WriteBoolean("gaInstalled", gaInstalled);
            Strings(writer, "installed", installed);
            Strings(writer, "measured", measured);
            writer.WriteEndObject();
        }

        return Evaluate(folder, [label], commit, requireGa: false);
    }

    static int CompareCommand(Dictionary<string, string> options)
    {
        var folder = Path.GetFullPath(Required(options, "--dir"));
        List<string> labels = [.. Required(options, "--labels").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        return Evaluate(folder, labels, Verdicts.Commit(options.GetValueOrDefault("--commit"), Verdicts.Root()), requireGa: true);
    }

    /// <summary>
    /// 머신(이름표)마다 모은 출력과 요약으로 세 기준을 판정한다. 출력 파일은 모두 바이트가 같아야 하고, 머신마다 GA와 최신 패치가 있어야 det.same-seed가 통과한다.
    /// 머신 하나라도 결과가 없으면 세 기준 모두 실패다. <paramref name="requireGa"/>가 아니면 GA가 없는 것만으로는 종료 코드를 실패로 하지 않는다(알리기만 한다).
    /// </summary>
    static int Evaluate(string folder, IReadOnlyList<string> labels, string commit, bool requireGa)
    {
        List<string> problems = [];
        List<(string Name, byte[] Bytes)> outputs = [];
        List<(string Name, JsonElement Summary)> summaries = [];
        List<string> hostProblems = [];
        List<(string Label, HostOutcome Outcome)> hosts = [];
        var gaMissing = false;
        foreach (var label in labels)
        {
            var hostFile = Path.Combine(folder, label + ".hosts.json");
            if (File.Exists(hostFile))
            {
                using var parsed = JsonDocument.Parse(File.ReadAllBytes(hostFile));
                hosts.AddRange(Hosts.Read(parsed.RootElement.GetProperty("hosts")).Select(h => (label, h)));
            }
            else
            {
                hostProblems.Add($"no real-host results from {label}");
            }

            var manifest = Path.Combine(folder, label + ".runtimes.json");
            if (!File.Exists(manifest))
            {
                problems.Add($"no results from {label}");
                continue;
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(manifest));
            if (!document.RootElement.GetProperty("gaInstalled").GetBoolean())
            {
                gaMissing = true;
                Warn($".NET {GaRuntime} (GA) is not installed on {label}, so det.same-seed compares the latest patch only and cannot pass");
            }

            foreach (var version in document.RootElement.GetProperty("measured").EnumerateArray().Select(r => r.GetString()!))
            {
                var name = $"{label}.{version}";
                var (text, summary) = (Path.Combine(folder, name + ".txt"), Path.Combine(folder, name + ".json"));
                if (!File.Exists(text) || !File.Exists(summary))
                {
                    problems.Add($"no output from {name}");
                    continue;
                }

                outputs.Add((name, File.ReadAllBytes(text)));
                using var parsed = JsonDocument.Parse(File.ReadAllBytes(summary));
                summaries.Add((name, parsed.RootElement.Clone()));
            }
        }

        foreach (var problem in problems.Concat(hostProblems)) Warn(problem);
        var hashes = outputs.Select(o => (o.Name, Hash: Convert.ToHexStringLower(SHA256.HashData(o.Bytes)))).ToList();
        foreach (var (name, summary) in summaries)
        {
            Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"determinism: {name}: sha256 {hashes.First(h => h.Name == name).Hash}, new process {summary.GetProperty("sameSeedDifferences").GetInt32()}, replay {summary.GetProperty("replayMatched").GetInt32()}/{summary.GetProperty("replayTotal").GetInt32()}, ambient {summary.GetProperty("ambientDifferences").GetInt32()}"));
        }

        foreach (var (label, host) in hosts) PrintHost(label + ": ", host);

        var identical = outputs.Count > 0 && outputs.All(o => o.Bytes.AsSpan().SequenceEqual(outputs[0].Bytes));
        if (!identical && outputs.Count > 0)
        {
            foreach (var group in hashes.GroupBy(h => h.Hash, StringComparer.Ordinal))
                Console.Error.WriteLine($"determinism: output {group.Key} from {string.Join(", ", group.Select(h => h.Name))}");
        }

        var complete = problems.Count == 0 && summaries.Count > 0;
        var sameSeedMeasured = complete && identical && summaries.All(s => s.Summary.GetProperty("sameSeedDifferences").GetInt32() == 0);
        var sameSeed = sameSeedMeasured && !gaMissing;
        var replay = complete && summaries.All(s => s.Summary.GetProperty("replayTotal").GetInt32() is var total and > 0 && s.Summary.GetProperty("replayMatched").GetInt32() == total);
        var ambient = complete && summaries.All(s => s.Summary.GetProperty("ambientDifferences").GetInt32() == 0)
            && hostProblems.Count == 0 && hosts.Count > 0 && hosts.All(h => h.Outcome.Pass);
        Console.Error.WriteLine($"determinism: {outputs.Count} outputs from {labels.Count} machine(s) are {(identical ? "byte for byte the same" : "not the same")}");

        Console.WriteLine(Verdicts.Line(Verdicts.SameSeed, sameSeed, commit));
        Console.WriteLine(Verdicts.Line(Verdicts.ReplayToken, replay, commit));
        Console.WriteLine(Verdicts.Line(Verdicts.NoAmbient, ambient, commit));
        return (requireGa ? sameSeed : sameSeedMeasured) && replay && ambient ? 0 : 1;
    }

    /// <summary>실제 호스트 하나의 결과 줄.</summary>
    static void PrintHost(string prefix, HostOutcome host) => Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"determinism: {prefix}real host {host.Host}: {host.Variations} variations, {host.Differences} differences{(host.Problems.Count > 0 ? $", {host.Problems.Count} problems" : "")}"));

    static byte[] Summary(string sha, int sameSeed, SuiteOutput baseline, List<(string Name, int Differences)> variants, IReadOnlyList<HostOutcome>? hosts)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new() { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteString("framework", Host.Framework);
            writer.WriteString("rid", RuntimeInformation.RuntimeIdentifier);
            writer.WriteString("sha256", sha);
            writer.WriteNumber("runs", Suite.All.Count * Measurement.Seeds.Count);
            writer.WriteNumber("sameSeedDifferences", sameSeed);
            writer.WriteNumber("replayMatched", baseline.ReplayMatched);
            writer.WriteNumber("replayTotal", baseline.ReplayTotal);
            writer.WriteNumber("ambientDifferences", variants.Sum(v => v.Differences));
            writer.WriteStartObject("variants");
            foreach (var (name, differences) in variants) writer.WriteNumber(name, differences);
            writer.WriteEndObject();
            if (hosts is not null)
            {
                writer.WriteStartArray("hosts");
                foreach (var host in hosts) Hosts.Write(writer, host);
                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        return [.. stream.ToArray(), (byte)'\n'];
    }

    /// <summary>문화권과 시간대를 바꿔 돈다. 일하는 스레드도 따르도록 기본 문화권도 바꾼다. 시간대는 TZ로 바꾸며 Windows에서는 효과가 없다.</summary>
    static string WithCulture(string culture, string uiCulture, string timeZone, Func<string> body)
    {
        var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture, CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture,
            Environment.GetEnvironmentVariable("TZ"));
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = Culture(culture);
            CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = Culture(uiCulture);
            Environment.SetEnvironmentVariable("TZ", timeZone);
            TimeZoneInfo.ClearCachedData();
            Console.Error.WriteLine($"determinism: culture '{CultureInfo.CurrentCulture.Name}', UI culture '{CultureInfo.CurrentUICulture.Name}', time zone {TimeZoneInfo.Local.Id}");
            return body();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture, CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture) =
                (saved.Item1, saved.Item2, saved.Item3, saved.Item4);
            Environment.SetEnvironmentVariable("TZ", saved.Item5);
            TimeZoneInfo.ClearCachedData();
        }
    }

    /// <summary>
    /// 관계없는 환경 변수를 더해 돈다. 엔진이 읽을 법해 보이지만 읽지 않는 이름(seed, 예산, 탐색)도 넣는다. 엔진이 읽는 세 변수(PROOFMARK_RESULTS,
    /// PROOFMARK_REPLAY, PROOFMARK_SESSION)는 넣지 않는다.
    /// </summary>
    static string WithEnvironment(Func<string> body)
    {
        (string Name, string Value)[] noise =
        [
            ("SEED", "7"), ("RANDOM_SEED", "8"), ("PROOFMARK_SEED", "9"), ("PROOFMARK_EXAMPLES", "3"), ("PROOFMARK_EXPLORE", "1"),
            ("DOTNET_PROOFMARK_NOISE", "1"), ("LANG", "tr_TR.UTF-8"), ("HOME_NOISE", "/nonexistent"),
        ];
        var saved = noise.Select(n => (n.Name, Value: Environment.GetEnvironmentVariable(n.Name))).ToList();
        try
        {
            foreach (var (name, value) in noise) Environment.SetEnvironmentVariable(name, value);
            return body();
        }
        finally
        {
            foreach (var (name, value) in saved) Environment.SetEnvironmentVariable(name, value);
        }
    }

    /// <summary>같은 런타임으로 자식 프로세스를 띄워 모음을 한 번 돌리고 그 출력을 읽는다.</summary>
    static string Child(string name, string scratch, IReadOnlyList<string> args, IReadOnlyList<(string Name, string Value)> environment)
    {
        var output = Path.Combine(scratch, name + ".txt");
        var info = Host.Exec(Host.Framework, ["child", "--out", output, .. args]);
        info.Environment.Remove("PROOFMARK_REPLAY");
        info.Environment.Remove("PROOFMARK_SESSION");
        info.Environment.Remove(Measurement.ResultsVariable);
        foreach (var (key, value) in environment) info.Environment[key] = value;
        var (code, _, error) = Execute(info);
        Console.Error.Write(error);
        return code == 0 ? File.ReadAllText(output, Utf8) : throw new InvalidOperationException($"The child process '{name}' exited with {code}.");
    }

    /// <summary>설치된 안정판 11.0.x 런타임, 버전 순.</summary>
    static List<string> InstalledRuntimes()
    {
        var info = new ProcessStartInfo(Host.Dotnet) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        info.ArgumentList.Add("--list-runtimes");
        var (code, output, _) = Execute(info);
        if (code != 0) throw new InvalidOperationException("dotnet --list-runtimes failed.");
        return
        [
            .. output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(l => l.Split(' '))
                .Where(p => p.Length >= 2 && p[0] == "Microsoft.NETCore.App" && p[1].StartsWith("11.0.", StringComparison.Ordinal) && !p[1].Contains('-', StringComparison.Ordinal))
                .Select(p => p[1])
                .Distinct(StringComparer.Ordinal)
                .OrderBy(Version.Parse),
        ];
    }

    internal static (int Code, string Output, string Error) Execute(ProcessStartInfo info)
    {
        using var process = Process.Start(info) ?? throw new InvalidOperationException($"Cannot start {info.FileName}.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(ChildTimeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{info.FileName} {string.Join(' ', info.ArgumentList)} did not finish in {ChildTimeout}.");
        }

        return (process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }

    static CultureInfo Culture(string name)
    {
        try
        {
            return CultureInfo.GetCultureInfo(name);
        }
        catch (CultureNotFoundException)
        {
            Warn($"culture {name} is not available here (invariant globalization?), so the invariant culture is used");
            return CultureInfo.InvariantCulture;
        }
    }

    static void Warn(string message)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true") Console.WriteLine("::warning title=determinism::" + message);
        else Console.Error.WriteLine("determinism: warning: " + message);
    }

    static void Strings(Utf8JsonWriter writer, string name, IEnumerable<string> values)
    {
        writer.WriteStartArray(name);
        foreach (var value in values) writer.WriteStringValue(value);
        writer.WriteEndArray();
    }

    static string Scratch()
    {
        var path = Path.Combine(Path.GetTempPath(), "proofmark-determinism-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(path);
        return path;
    }

    static void Delete(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    static Dictionary<string, string> Options(string[] args, params string[] allowed)
    {
        Dictionary<string, string> options = [with(StringComparer.Ordinal)];
        for (var i = 0; i < args.Length; i += 2)
        {
            if (!allowed.Contains(args[i]) || i + 1 >= args.Length || options.ContainsKey(args[i]))
                throw new UsageException($"unexpected argument '{args[i]}' (options: {string.Join(", ", allowed)}, each with one value)");
            options[args[i]] = args[i + 1];
        }

        return options;
    }

    static string Required(Dictionary<string, string> options, string name) =>
        options.GetValueOrDefault(name) ?? throw new UsageException($"{name} is required");

    sealed class UsageException(string message) : Exception(message);

    /// <summary>같은 빌드를 정한 런타임으로 띄우는 방법.</summary>
    internal static class Host
    {
        /// <summary>이 프로세스의 런타임 버전: System.Private.CoreLib이 있는 공유 프레임워크 폴더의 이름.</summary>
        public static string Framework { get; } = Path.GetFileName(Path.GetDirectoryName(typeof(object).Assembly.Location)) is { Length: > 0 } folder
            ? folder
            : Environment.Version.ToString();

        /// <summary>dotnet 호스트. 이 프로세스가 dotnet으로 떴으면 그것, 아니면 PATH의 dotnet.</summary>
        public static string Dotnet { get; } = Environment.ProcessPath is { } path && Path.GetFileNameWithoutExtension(path) == "dotnet" ? path : "dotnet";

        public static ProcessStartInfo Exec(string version, IReadOnlyList<string> args)
        {
            var info = new ProcessStartInfo(Dotnet) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var arg in (string[])["exec", "--fx-version", version, Path.Combine(AppContext.BaseDirectory, "Proofmark.Benchmarks.Determinism.dll"), .. args])
                info.ArgumentList.Add(arg);
            return info;
        }
    }
}
