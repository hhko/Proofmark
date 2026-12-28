using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Proofmark.Benchmarks.Determinism;

/// <summary>실제 호스트에서 한 번 도는 방식: 이름, dotnet test에 넘길 인자, 빌드를 둔 폴더(없으면 프로젝트의 bin).</summary>
public sealed record HostVariation(string Name, IReadOnlyList<string> Arguments, string? Output = null);

/// <summary>
/// 호스트 하나의 결과: 돈 변형의 수, 첫 변형과 바이트가 다른 항목의 수, 관찰한 서로 다른 완료 순서의 수, 판정을 막는 문제.
/// 완료 순서는 결과 파일의 수정 시각 순이고, 변형이 순서를 실제로 바꿨는지 보이는 증거일 뿐 판정에 들지 않는다.
/// </summary>
public sealed record HostOutcome(string Host, int Variations, int Differences, int Orders, IReadOnlyList<string> Problems)
{
    /// <summary>두 변형 이상을 돌았고, 다른 항목이 없고, 문제가 없다.</summary>
    public bool Pass => Variations >= 2 && Differences == 0 && Problems.Count == 0;
}

/// <summary>
/// det.no-ambient의 실제 호스트 단계(Q436). hosts/의 xUnit v3와 MSTest 테스트 프로젝트(같은 property 모음, 몇은 실패한다)를 dotnet test로
/// 병렬 실행과 테스트 순서를 바꿔 돌린다. 변형마다 결과 폴더를 비우고, dotnet test를 돌리고, proofmark test가 제 세션에 내리는 판정
/// (HarnessEntry.Judge, Q507)을 그 폴더로 받은 뒤, 리포트 JSON과 결과 폴더의 파일(property마다의 결과 파일, ID 목록)과 두 종료 코드를 그 호스트의
/// 첫 변형과 바이트로 비교한다. 두 호스트는 어셈블리가 달라
/// ID 목록과 빌드가 다르므로 호스트 안에서만 비교한다.
/// 비교에서 빼는 것은 정의상 실행마다 다른 값 하나뿐이다: 결과 파일과 ID 목록의 "run"(엔진이 테스트 프로세스마다 새로 만드는 GUID,
/// PropertyOwner.Run). "build"(어셈블리의 MVID)는 변형이 같은 빌드를 돌므로 비교한다. 리포트 JSON에서는 아무것도 빼지 않는다.
/// </summary>
public static class Hosts
{
    /// <summary>비교에서 빼는 필드와 그 이유. 장비가 출력에 그대로 보인다.</summary>
    public const string Exclusion =
        "the field \"run\" of each *.result.json and *.ids.json is excluded, because the engine writes a new GUID for every test process (PropertyOwner.Run); "
        + "\"build\" (the assembly MVID) is compared, because the variations run the same build; nothing is excluded from the report JSON";

    /// <summary>dotnet test가 실패한 테스트를 알리는 종료 코드(Microsoft.Testing.Platform). 모음에 실패하는 property가 있으므로 이것만 정상이다.</summary>
    const int TestsFailed = 2;

    /// <summary>병렬 변형의 스레드 수. 근거 없는 값이고, 여럿이면 된다.</summary>
    const int Workers = 4;

    const string HostsFolder = "src/engine/benchmarks/determinism/hosts";

    static readonly Regex RunField = new("\"run\":\"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\"", RegexOptions.CultureInvariant);

    static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>두 호스트를 모두 재고 호스트마다 결과를 돌려준다. 진행과 차이는 표준 오류에 쓴다.</summary>
    public static IReadOnlyList<HostOutcome> Measure(string root, string scratch)
    {
        var folder = Path.Combine(scratch, "hosts");
        Directory.CreateDirectory(folder);
        Console.Error.WriteLine("determinism: real hosts: " + Exclusion);
        return [Xunit(root, folder), MSTest(root, folder)];
    }

    /// <summary>
    /// xUnit v3: seed 두 개 × 병렬(끔, 모든 테스트를 스레드 여럿에서) × 빌드를 둔 폴더 두 개. xUnit v3 4.x는 컬렉션과 클래스 안 메서드의 순서를
    /// seed가 아니라 테스트 어셈블리의 경로에서 정하므로(seed는 남아 있지만 순서를 바꾸지 않는다), 같은 빌드를 두 폴더에 두어 순서를 바꾼다.
    /// </summary>
    static HostOutcome Xunit(string root, string folder)
    {
        const string name = "xunit";
        var project = $"{HostsFolder}/xunit/Proofmark.Benchmarks.Determinism.Xunit.csproj";
        string[] outputs = [Path.Combine(folder, "xunit-build-a") + Path.DirectorySeparatorChar, Path.Combine(folder, "xunit-build-b") + Path.DirectorySeparatorChar];
        List<HostVariation> variations = [];
        foreach (var (output, place) in outputs.Zip((string[])["a", "b"]))
        {
            foreach (var seed in (string[])["1", "2"])
            {
                variations.Add(new($"build {place}, seed {seed}, parallel none", ["--seed", seed, "--parallel", "none"], output));
                variations.Add(new($"build {place}, seed {seed}, parallel all ({Workers} threads)",
                    ["--seed", seed, "--parallel", "all", "--max-threads", Workers.ToString(CultureInfo.InvariantCulture)], output));
            }
        }

        return Measure(name, root, project, folder, [.. outputs.Select(o => (string?)o)], variations);
    }

    /// <summary>MSTest: 병렬 끔, 메서드 단위 병렬(작업자 2, 4). 병렬은 runsettings로 정한다(어셈블리에 병렬 특성이 없다).</summary>
    static HostOutcome MSTest(string root, string folder)
    {
        const string name = "mstest";
        var project = $"{HostsFolder}/mstest/Proofmark.Benchmarks.Determinism.MSTest.csproj";
        var off = Settings(folder, "mstest-parallel-off.runsettings", "<RunConfiguration><DisableParallelization>true</DisableParallelization></RunConfiguration>");
        var two = Settings(folder, "mstest-method-2.runsettings", "<MSTest><Parallelize><Workers>2</Workers><Scope>MethodLevel</Scope></Parallelize></MSTest>");
        var four = Settings(folder, "mstest-method-4.runsettings",
            $"<MSTest><Parallelize><Workers>{Workers}</Workers><Scope>MethodLevel</Scope></Parallelize></MSTest>");
        List<HostVariation> variations =
        [
            new("parallel off", ["--settings", off]),
            new("parallel method level (2 workers)", ["--settings", two]),
            new($"parallel method level ({Workers} workers)", ["--settings", four]),
        ];
        return Measure(name, root, project, folder, [null], variations);
    }

    static string Settings(string folder, string file, string body)
    {
        var path = Path.Combine(folder, file);
        File.WriteAllBytes(path, Utf8.GetBytes($"<RunSettings>{body}</RunSettings>\n"));
        return path;
    }

    static HostOutcome Measure(string host, string root, string project, string folder, IReadOnlyList<string?> outputs, IReadOnlyList<HostVariation> variations)
    {
        List<string> problems = [];
        foreach (var output in outputs)
        {
            var (code, stdout, stderr) = Program.Execute(Dotnet(root, ["build", project, "-nologo", "-v", "q", "-nodeReuse:false", .. Property(output)]));
            if (code != 0)
            {
                Console.Error.Write(stdout + stderr);
                problems.Add($"dotnet build {project} exited with {code}");
            }
        }

        if (problems.Count > 0) return Report(new(host, 0, 0, 0, problems));

        var results = Path.Combine(folder, host + "-results");
        SortedDictionary<string, byte[]>? baseline = null;
        string? baselineName = null;
        HashSet<string> orders = [with(StringComparer.Ordinal)];
        var differences = 0;
        foreach (var variation in variations)
        {
            // 1) 결과 폴더를 비운다. 2) dotnet test. 3) proofmark test의 판정.
            if (Directory.Exists(results)) Directory.Delete(results, recursive: true);
            Directory.CreateDirectory(results);
            var info = Dotnet(root,
            [
                "test", "--project", project, "--no-build", .. Property(variation.Output), "--results-directory", Path.Combine(folder, host + "-test-results"),
                .. variation.Arguments,
            ]);
            // 리포트는 세션의 결과만 판정하므로(Q444) 측정의 고정 세션으로 돈다. 바깥 환경의 세션은 넘기지 않는다.
            info.Environment.Remove("PROOFMARK_REPLAY");
            info.Environment[Measurement.SessionVariable] = Measurement.Session;
            info.Environment[Measurement.ResultsVariable] = results;
            var (code, stdout, stderr) = Program.Execute(info);
            if (code != TestsFailed)
            {
                Console.Error.Write(stdout + stderr);
                problems.Add($"{variation.Name}: dotnet test exited with {code}, not {TestsFailed} (some tests failed)");
            }

            var snapshot = Snapshot(results, code, variation.Name, problems, out var order);
            orders.Add(order);
            if (baseline is null)
            {
                (baseline, baselineName) = (snapshot, variation.Name);
                continue;
            }

            differences += Compare(baselineName!, baseline, variation.Name, snapshot);
        }

        return Report(new(host, variations.Count, differences, orders.Count, problems));
    }

    static HostOutcome Report(HostOutcome outcome)
    {
        Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"determinism: host {outcome.Host}: {outcome.Variations} variations, {outcome.Differences} differences, {outcome.Orders} distinct completion orders"));
        foreach (var problem in outcome.Problems) Console.Error.WriteLine($"determinism: host {outcome.Host}: problem: {problem}");
        return outcome;
    }

    /// <summary>
    /// 결과 폴더의 파일(실행 ID를 뺀 바이트), 리포트 JSON, 두 종료 코드를 이름 순으로 모은다. 완료 순서는 결과 파일의 수정 시각 순이다.
    /// 결과 파일의 수가 ID 목록의 수와 다르거나 실행 ID가 한 번 있지 않으면 문제로 적는다.
    /// </summary>
    static SortedDictionary<string, byte[]> Snapshot(string results, int testCode, string variation, List<string> problems, out string order)
    {
        SortedDictionary<string, byte[]> snapshot = [with(StringComparer.Ordinal)];
        var files = new DirectoryInfo(results).GetFiles();
        var listed = 0;
        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file.FullName);
            if (file.Name.EndsWith(".result.json", StringComparison.Ordinal) || file.Name.EndsWith(".ids.json", StringComparison.Ordinal))
            {
                var text = Utf8.GetString(bytes);
                var matches = RunField.Count(text);
                if (matches != 1) problems.Add($"{variation}: {file.Name} has {matches} \"run\" fields, not one");
                bytes = Utf8.GetBytes(RunField.Replace(text, "\"run\":\"(excluded)\""));
                if (file.Name.EndsWith(".ids.json", StringComparison.Ordinal))
                {
                    using var document = JsonDocument.Parse(text);
                    listed += document.RootElement.GetProperty("ids").GetArrayLength();
                }
            }

            snapshot[file.Name] = bytes;
        }

        var resultFiles = files.Where(f => f.Name.EndsWith(".result.json", StringComparison.Ordinal)).ToList();
        if (resultFiles.Count == 0 || resultFiles.Count != listed)
            problems.Add($"{variation}: {resultFiles.Count} result files for {listed} listed properties");
        order = string.Join(",", resultFiles.OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal).Select(f => f.Name));

        using var report = new StringWriter(CultureInfo.InvariantCulture);
        var reportCode = Cli.HarnessEntry.Judge(["--results", results, "--no-gates", "--session", Measurement.Session], report, TextWriter.Null);
        snapshot["(report JSON)"] = Utf8.GetBytes(report.ToString());
        snapshot["(exit codes)"] = Utf8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"dotnet test {testCode}\nreport {reportCode}\n"));
        return snapshot;
    }

    /// <summary>두 모음에서 바이트가 다른 항목을 세고, 다른 항목마다 처음 다른 줄을 양쪽 모두 보인다.</summary>
    static int Compare(string expectedName, SortedDictionary<string, byte[]> expected, string actualName, SortedDictionary<string, byte[]> actual)
    {
        var differences = 0;
        foreach (var key in expected.Keys.Union(actual.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var (a, b) = (expected.GetValueOrDefault(key), actual.GetValueOrDefault(key));
            if (a is not null && b is not null && a.AsSpan().SequenceEqual(b)) continue;
            differences++;
            Console.Error.WriteLine($"determinism: difference in {key} between '{expectedName}' and '{actualName}'");
            if (a is null || b is null)
            {
                Console.Error.WriteLine($"determinism:   only in '{(a is null ? actualName : expectedName)}'");
                continue;
            }

            var (left, right) = (Utf8.GetString(a).Split('\n'), Utf8.GetString(b).Split('\n'));
            var line = Enumerable.Range(0, Math.Max(left.Length, right.Length))
                .First(i => i >= left.Length || i >= right.Length || !string.Equals(left[i], right[i], StringComparison.Ordinal));
            Console.Error.WriteLine($"determinism:   line {line + 1} in '{expectedName}': {(line < left.Length ? left[line] : "(none)")}");
            Console.Error.WriteLine($"determinism:   line {line + 1} in '{actualName}': {(line < right.Length ? right[line] : "(none)")}");
        }

        return differences;
    }

    static string[] Property(string? output) => output is null ? [] : ["-p:HostOutput=" + output];

    static ProcessStartInfo Dotnet(string root, IReadOnlyList<string> args)
    {
        var info = new ProcessStartInfo(Program.Host.Dotnet) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = root };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return info;
    }

    /// <summary>호스트 결과를 JSON 객체 하나로 쓴다(runtimes가 이름표마다 남기고 compare가 읽는다).</summary>
    public static byte[] Json(string label, IReadOnlyList<HostOutcome> outcomes)
    {
        ArgumentNullException.ThrowIfNull(outcomes);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new() { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteString("label", label);
            writer.WriteString("excluded", Exclusion);
            writer.WriteStartArray("hosts");
            foreach (var outcome in outcomes) Write(writer, outcome);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return [.. stream.ToArray(), (byte)'\n'];
    }

    public static void Write(Utf8JsonWriter writer, HostOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(outcome);
        writer.WriteStartObject();
        writer.WriteString("host", outcome.Host);
        writer.WriteNumber("variations", outcome.Variations);
        writer.WriteNumber("differences", outcome.Differences);
        writer.WriteNumber("orders", outcome.Orders);
        writer.WriteStartArray("problems");
        foreach (var problem in outcome.Problems) writer.WriteStringValue(problem);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>JSON으로 읽은 호스트 결과.</summary>
    public static List<HostOutcome> Read(JsonElement hosts) =>
    [
        .. hosts.EnumerateArray().Select(h => new HostOutcome(
            h.GetProperty("host").GetString()!,
            h.GetProperty("variations").GetInt32(),
            h.GetProperty("differences").GetInt32(),
            h.GetProperty("orders").GetInt32(),
            [.. h.GetProperty("problems").EnumerateArray().Select(p => p.GetString()!)])),
    ];
}
