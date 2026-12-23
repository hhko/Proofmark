using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 구현에서 통과한 property를 엔진 stub 위에서 다시 돌린다(#226). 결과는 같은 세션, 같은 빌드(테스트 어셈블리는 바뀌지 않는다)에 "stub"을 적어 남고,
/// 판정은 <see cref="Report"/>가 한다.
/// <list type="bullet">
/// <item>dotnet test를 다시 부르지 않고 테스트 호스트만 다시 띄운다. MSBuild의 평가와 빌드 확인이 stub마다 되풀이되지 않는다. VSTest는 호스트를 직접 띄울 수
/// 없어 dotnet vstest를 쓴다.</item>
/// <item>stub 하나에 프로세스 하나다. 한 프로세스에서 제품을 갈아 끼우면 앞의 제품이 남긴 정적 상태가 섞여 거부가 stub 때문인지 알 수 없다.</item>
/// <item>한 앱의 stub은 차례로 돈다. 같은 테스트가 동시에 돌면 같은 파일이나 포트를 다투고, 그 때문에 난 단언 실패가 거부로 보인다. 서로 다른 앱은 dotnet test가
/// 돌린 만큼 겹쳐 돈다.</item>
/// <item>사용자의 출력 폴더는 고치지 않는다. 임시 폴더에 그 폴더를 하드 링크로 비추고(다른 볼륨이면 복사) 제품 어셈블리만 바꿔 넣는다. AppContext.BaseDirectory는
/// 원래 폴더를 가리키게 한다(<see cref="ResultFormat.StubBaseVariable"/>).</item>
/// <item>구현에서 통과한 property만, 그것을 부르는 테스트만 돌린다(<see cref="Filter"/>). 그래도 결과가 없는 property가 있으면 거르지 않고 다시 돌린다.</item>
/// </list>
/// 무엇이 잘못되든 거부가 줄어들 뿐이라 틀린 쪽으로 증명하지 않는다.
/// </summary>
internal sealed class StubRuns(string session, string results, string workspace, IReadOnlyList<string> testArgs, string dotnet, TimeSpan implementation, TextWriter stderr)
{
    /// <summary>
    /// stub 실행 한 번의 시간 한도: 이 세션의 dotnet test가 걸린 시간의 배수이고 적어도 <see cref="LeastLimit"/>. stub은 제품의 반복을 끝나지 않게 할 수 있다(늘 false를
    /// 돌려주는 IsDone). 두 값 모두 가설이다. 한도에 걸리는 정상 실행이 보이면 다시 본다.
    /// </summary>
    const int LimitFactor = 3;
    static readonly TimeSpan LeastLimit = TimeSpan.FromMinutes(1);

    /// <summary>필터 식의 최대 길이. Windows의 명령줄 한도(32767자)에 다른 인자의 자리를 넉넉히 남긴다. 넘으면 거르지 않는다.</summary>
    const int LongestFilter = 16_000;

    readonly Lock gate = new();
    TimeSpan making, starting, running;
    int runs;

    /// <summary>stub을 만들고, 적고, 돌린다. 단계마다 걸린 시간을 표준 오류에 한 줄로 알린다.</summary>
    public void Run(IReadOnlyList<TestHost> hosts)
    {
        var (evidence, problems, _) = Report.Load(results, session);
        if (problems.Count > 0) return;
        List<(TestHost Host, HashSet<(Guid Build, string Id)> Wanted)> targets = [.. hosts.Select(h => (h, evidence.PassedIn(h.Runs.Keys))).Where(t => t.Item2.Count > 0)];
        if (targets.Count == 0) return;

        var clock = Stopwatch.StartNew();
        Parallel.ForEach(targets.Index(), new ParallelOptions { MaxDegreeOfParallelism = Degree(targets) }, target =>
            RunApp(target.Item.Host, Path.Combine(workspace, target.Index.ToString(CultureInfo.InvariantCulture)), target.Item.Wanted));
        stderr.Write(string.Create(CultureInfo.InvariantCulture,
            $"proofmark: dotnet test took {implementation.TotalSeconds:F1} s; {runs} runs on engine stubs took {clock.Elapsed.TotalSeconds:F1} s (summed over runs: making stubs {making.TotalSeconds:F1} s, starting test hosts {starting.TotalSeconds:F1} s, running properties {running.TotalSeconds:F1} s).\n"));
    }

    /// <summary>함께 돌릴 앱의 수. dotnet test와 같다: Microsoft.Testing.Platform이면 --max-parallel-test-modules나 프로세서의 수, VSTest면 하나.</summary>
    int Degree(List<(TestHost Host, HashSet<(Guid Build, string Id)> Wanted)> targets)
    {
        if (targets.Any(t => t.Host.IsVsTest)) return 1;
        return int.TryParse(ValueOf("--max-parallel-test-modules"), NumberStyles.None, CultureInfo.InvariantCulture, out var given) && given > 0 ? given : Environment.ProcessorCount;
    }

    void RunApp(TestHost host, string mirror, HashSet<(Guid Build, string Id)> wanted)
    {
        try
        {
            var clock = Stopwatch.StartNew();
            var product = ProductAssemblies.Of(host.Folder, host.App);
            var stubs = EngineStubs.Of([.. product.Select(p => p.Image)]);
            foreach (var build in wanted.Select(w => w.Build).Distinct()) StubDeclarations.Write(results, session, build, [.. stubs.Select(s => s.Name)]);
            if (stubs.Count == 0) return;
            Mirror(host.Folder, mirror, [.. product.Select(p => p.File)]);
            Add(ref making, clock.Elapsed);

            foreach (var stub in stubs)
            {
                clock.Restart();
                for (var i = 0; i < product.Count; i++) File.WriteAllBytes(Path.Combine(mirror, product[i].File), stub.Assemblies[i].Image);
                Add(ref making, clock.Elapsed);
                RunStub(host, mirror, stub.Name, wanted);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException or OverflowException
            or IndexOutOfRangeException or System.ComponentModel.Win32Exception)
        {
            lock (gate) stderr.Write($"proofmark: a run on engine stubs could not be prepared, so its properties are not proven: {error.Message}\n");
        }
    }

    /// <summary>
    /// stub 하나를 돌린다. 남은 property가 있으면 다시 돌린다: 필터가 부르는 테스트를 놓쳤거나, 한 property가 호스트를 죽여 뒤의 것이 돌지 못했다. 시작하고
    /// 끝내지 못한 property는 다시 돌리지 않는다. 돌릴 때마다 남은 것이 줄어야 하므로 끝난다.
    /// </summary>
    void RunStub(TestHost host, string mirror, string stub, HashSet<(Guid Build, string Id)> wanted)
    {
        var filter = Filter(host);
        var left = wanted;
        while (true)
        {
            var list = Path.Combine(workspace, Path.GetFileName(mirror) + ".only");
            File.WriteAllLines(list, left.Select(w => w.Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(id => "\"" + JsonEncodedText.Encode(id) + "\""));
            var (ended, output) = Start(host, mirror, stub, list, filter);

            var (evidence, problems, _) = Report.Load(results, session);
            if (problems.Count > 0) return;
            HashSet<(Guid Build, string Id)> next = [.. left.Where(w => !evidence.StubRunOf(w.Build, w.Id, stub).Started)];
            if (next.Count == 0) return;
            if (filter is null && (ended == 0 || next.Count == left.Count))
            {
                if (next.Count == wanted.Count && output.Count > 0)
                    lock (gate) stderr.Write($"proofmark: no property ran on stub \"{stub}\" (the test host exited with {ended?.ToString(CultureInfo.InvariantCulture) ?? "no code"}). The end of its output:\n{string.Concat(output.Select(line => "  " + line + "\n"))}");
                return;
            }

            // 거른 실행이 그냥 끝났는데 남았으면 필터가 놓친 것이다.
            if (ended is not null && (next.Count == left.Count || AllFinished(evidence, left, stub))) filter = null;
            left = next;
        }
    }

    static bool AllFinished(Evidence evidence, HashSet<(Guid Build, string Id)> ran, string stub) =>
        ran.Select(w => evidence.StubRunOf(w.Build, w.Id, stub)).All(r => !r.Started || r.Finished);

    /// <summary>호스트 하나를 띄우고 끝까지 기다린다. 종료 코드(한도를 넘겨 끊었으면 null)와 출력의 끝을 돌려준다.</summary>
    (int? Ended, IReadOnlyList<string> Output) Start(TestHost host, string mirror, string stub, string list, string? filter)
    {
        var info = new ProcessStartInfo { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = host.Directory };
        info.Environment.Clear();
        foreach (var (name, value) in host.Environment) info.Environment[name] = value;
        // 커버리지 같은 프로파일러는 stub 실행의 것을 구현의 것에 섞는다.
        foreach (var name in info.Environment.Keys.Where(n => n.StartsWith("CORECLR_", StringComparison.OrdinalIgnoreCase) || n.StartsWith("COR_", StringComparison.OrdinalIgnoreCase)).ToList())
            info.Environment.Remove(name);
        var pipe = TestHosts.NewPipe();
        info.Environment[ResultFormat.SessionVariable] = session;
        info.Environment[ResultFormat.Variable] = results;
        info.Environment[ResultFormat.StubVariable] = stub;
        info.Environment[ResultFormat.StubOnlyVariable] = list;
        info.Environment[ResultFormat.StubBaseVariable] = host.Base;
        info.Environment[ResultFormat.HostVariable] = pipe;
        if (host.IsVsTest) VsTest(info, host, mirror, filter);
        else TestingPlatform(info, host, mirror, filter);

        using var reached = new NamedPipeServerStream(pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var stop = new CancellationTokenSource();
        var first = reached.WaitForConnectionAsync(stop.Token);
        Queue<string> output = [];
        void Keep(object sender, DataReceivedEventArgs line)
        {
            if (line.Data is null) return;
            lock (output)
            {
                output.Enqueue(line.Data);
                if (output.Count > 20) output.Dequeue();
            }
        }

        var clock = Stopwatch.StartNew();
        TimeSpan? reachedAt = null;
        var timed = first.ContinueWith(_ => reachedAt = clock.Elapsed, CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        using var process = new Process { StartInfo = info };
        process.OutputDataReceived += Keep;
        process.ErrorDataReceived += Keep;
        process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        var scaled = implementation * LimitFactor;
        var limit = scaled > LeastLimit ? scaled : LeastLimit;
        var ended = process.WaitForExit(limit);
        if (!ended)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            lock (gate)
                stderr.Write(string.Create(CultureInfo.InvariantCulture, $"proofmark: a run on stub \"{stub}\" did not end in {limit.TotalSeconds:F0} s and was stopped. A product method that never returns the expected value can keep a loop in the property running; give the loop its own bound.\n"));
        }
        else
        {
            process.WaitForExit();
        }

        var whole = clock.Elapsed;
        stop.Cancel();
        try
        {
            timed.Wait(CancellationToken.None);
        }
        catch (AggregateException)
        {
        }

        lock (gate)
        {
            runs++;
            starting += reachedAt ?? whole;
            running += reachedAt is { } at ? whole - at : TimeSpan.Zero;
        }

        lock (output) return (ended ? process.ExitCode : null, [.. output]);
    }

    /// <summary>테스트 앱이 곧 실행 파일인 실행(Microsoft.Testing.Platform). 구현 실행의 인자에서 dotnet test와의 연결, 리포트, 커버리지처럼 stub에 뜻이 없는 것만 뺀다.</summary>
    static void TestingPlatform(ProcessStartInfo info, TestHost host, string mirror, string? filter)
    {
        var process = Path.GetFileNameWithoutExtension(host.Process);
        if (string.Equals(process, "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            info.FileName = host.Process;
            info.ArgumentList.Add("exec");
            info.ArgumentList.Add(Path.Combine(mirror, host.Entry + ".dll"));
        }
        else
        {
            info.FileName = Path.Combine(mirror, Path.GetFileName(host.Process));
        }

        var skipping = false;
        string? given = null;
        for (var i = 0; i < host.Arguments.Count; i++)
        {
            var argument = host.Arguments[i];
            if (argument.StartsWith('-')) skipping = Dropped.Any(d => argument.StartsWith(d, StringComparison.OrdinalIgnoreCase));
            if (skipping) continue;
            if (filter is not null && argument == "--filter" && i + 1 < host.Arguments.Count) given = host.Arguments[++i];
            else info.ArgumentList.Add(argument);
        }

        if (filter is not null)
        {
            info.ArgumentList.Add("--filter");
            info.ArgumentList.Add(Both(given, filter));
        }

        info.ArgumentList.Add("--results-directory");
        info.ArgumentList.Add(Path.Combine(mirror, "TestResults"));
    }

    /// <summary>
    /// stub 실행에 넘기지 않는 Microsoft.Testing.Platform 인자의 앞부분. 값도 함께 뺀다. 재시도는 stub에서 난 실패를 다시 돌리느라 시간만 쓰고, 최대 실패 수는
    /// 거부 몇 개 만에 실행을 멈춘다.
    /// </summary>
    static readonly string[] Dropped =
    [
        "--server", "--dotnet-test-pipe", "--client-", "--internal-", "--report-", "--coverage", "--crashdump", "--hangdump", "--retry-", "--results-directory", "--minimum-expected-tests",
        "--maximum-failed-tests", "--diagnostic", "--exit-on-process-exit", "--timeout",
    ];

    void VsTest(ProcessStartInfo info, TestHost host, string mirror, string? filter)
    {
        info.FileName = dotnet;
        info.ArgumentList.Add("vstest");
        info.ArgumentList.Add(Path.Combine(mirror, host.App + ".dll"));
        var given = ValueOf("--filter");
        if (filter is not null || given is not null) info.ArgumentList.Add("--TestCaseFilter:" + (filter is null ? given : Both(given, filter)));
        if ((ValueOf("--settings") ?? ValueOf("-s")) is { } settings) info.ArgumentList.Add("--Settings:" + Path.GetFullPath(settings));
        info.ArgumentList.Add("--ResultsDirectory:" + Path.Combine(mirror, "TestResults"));
        var inline = testArgs.ToList().IndexOf("--");
        if (inline < 0) return;
        foreach (var argument in testArgs.Skip(inline)) info.ArgumentList.Add(argument);
    }

    static string Both(string? given, string filter) => string.IsNullOrWhiteSpace(given) ? filter : $"({given})&({filter})";

    /// <summary>dotnet test 인자에서 이름 하나의 값. <c>이름 값</c>과 <c>이름=값</c>을 안다.</summary>
    string? ValueOf(string name)
    {
        for (var i = 0; i < testArgs.Count && testArgs[i] != "--"; i++)
        {
            if (testArgs[i] == name && i + 1 < testArgs.Count) return testArgs[i + 1];
            if (testArgs[i].StartsWith(name + "=", StringComparison.Ordinal)) return testArgs[i][(name.Length + 1)..];
        }

        return null;
    }

    /// <summary>
    /// [Proposition]이 있는 메서드의 테스트만 고르는 식. property가 아닌 테스트를 stub마다 다시 돌리지 않는다. 식을 받는지 모르는 프레임워크, 식에 쓸 수 없는 이름,
    /// 다른 방식의 필터가 있는 실행이면 null이고 모두 돌린다. 파생 픽스처의 이름은 다르므로 메서드 이름만 본다.
    /// </summary>
    static string? Filter(TestHost host)
    {
        if (!ProductAssemblies.TakesFilter(Path.Combine(host.Folder, host.App + ".dll")) || host.Arguments.Any(a => a.StartsWith("--filter-", StringComparison.Ordinal))) return null;
        List<string> methods = [.. host.Runs.Values.Select(r => r.Location).Distinct(StringComparer.Ordinal).Where(l => l.Length > 0).SelectMany(ProductAssemblies.PropertyMethods).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (methods.Count == 0 || methods.Any(m => !m.All(c => char.IsLetterOrDigit(c) || c == '_'))) return null;
        var filter = string.Join('|', methods.Select(m => "FullyQualifiedName~." + m));
        return filter.Length <= LongestFilter ? filter : null;
    }

    /// <summary>
    /// 출력 폴더를 비춘다. 바꿔 넣을 제품 어셈블리는 잇지 않는다. 이은 파일에 쓰면 원래 파일이 바뀐다. 하드 링크는 디스크를 거의 쓰지 않고, 다른 프로세스가 공유 없이
    /// 연 파일도 이을 수 있다. 다른 볼륨이라 이을 수 없으면 복사한다.
    /// </summary>
    void Mirror(string folder, string mirror, HashSet<string> product)
    {
        Directory.CreateDirectory(mirror);
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
        {
            if (product.Contains(file.Name)) continue;
            var target = Path.Combine(mirror, file.Name);
            try
            {
                File.CreateHardLink(target, file.FullName);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                file.CopyTo(target, overwrite: true);
            }
        }

        foreach (var child in new DirectoryInfo(folder).EnumerateDirectories())
        {
            if (child.Name is "TestResults" or "proofmark" || child.LinkTarget is not null || string.Equals(child.FullName, Path.TrimEndingDirectorySeparator(results), StringComparison.OrdinalIgnoreCase)) continue;
            Mirror(child.FullName, Path.Combine(mirror, child.Name), []);
        }
    }

    void Add(ref TimeSpan total, TimeSpan more)
    {
        lock (gate) total += more;
    }
}
