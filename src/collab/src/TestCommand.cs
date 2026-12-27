using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Proofmark.Cli;

/// <summary>
/// test 한 번의 설정. Results가 없으면 이번 호출만의 빈 임시 폴더를 쓴다. TestArgs는 dotnet test에 그대로 넘긴다. Built면 이미 빌드한 출력을 돌리고 지금의 소스에서
/// 나왔는지 보지 않는다. 명령줄로는 켤 수 없고 <see cref="HarnessEntry.TestBuilt"/>만 켠다.
/// </summary>
internal sealed record TestOptions(string? Results, bool Record, bool Retrofit, IReadOnlyList<string> TestArgs, bool Built = false);

/// <summary>
/// <c>proofmark test</c>(Q444): 이번 실행을 연다. 호출마다 새 세션 값을 만들어 PROOFMARK_SESSION으로 정하고(환경에 이미 있던 값은 쓰지 않는다),
/// 결과 폴더를 PROOFMARK_RESULTS로 정한 채 <c>dotnet test</c>를 돌리고, 통과한 property를 엔진 stub 위에서 다시 돌린 뒤
/// (<see cref="StubRuns"/>, #226), 그 세션을 봉인하고(<see cref="Seal"/>) 그 세션만 판정한다. 그래서 지난 실행의 통과,
/// 이번에 돌지 않은 테스트 어셈블리, 다른 조각의 결과는 증거가 되지 않는다(Q439, Q441). 증명됨과 종료 코드 0은 이 판정만 낸다(Q507). 봉인한 뒤에는
/// 엔진이 그 세션에 결과를 더하지 않으므로, 판정한 것이 그 세션의 전부다. report --session은 봉인한 세션만 다시 판정하고 증명하지 않는다.
/// <list type="bullet">
/// <item>결과 폴더: --results가 있으면 그 폴더, 없으면 이번 호출만의 빈 임시 폴더를 만들고 판정한 뒤 지운다. 한 폴더라서 솔루션의 테스트 어셈블리 여럿도 함께 판정한다.</item>
/// <item>지금의 소스: 지금 빌드하지 않거나 실패를 숨기는 인자는 dotnet test를 돌리기 전에 거부한다(#188, <see cref="RefusedArguments"/>). 돌린 뒤에는 돌린 어셈블리가 지금의 소스에서
/// 나왔는지 확인하고(#188, <see cref="ThisBuild"/>), 아니거나 확인할 수 없으면 까닭을 알리고 증명하지 않는다.</item>
/// <item>출력: dotnet test의 출력(표준 출력과 오류)은 모두 표준 오류로 보낸다. 표준 출력은 리포트 JSON 하나뿐이다.</item>
/// <item>러너: Microsoft.Testing.Platform만 지원한다. 아니면 아무것도 돌리지 않고 멈춘다(<see cref="TestRunner"/>).</item>
/// <item>종료 코드: 리포트의 것이다. 다만 dotnet test가 실패로 끝났는데(빌드 실패, property가 아닌 테스트의 실패) 리포트가 실패를 보지 못했으면 1이다.
/// 테스트가 하나도 돌지 않은 끝(Microsoft.Testing.Platform의 8)은 실패로 보지 않는다. 돌지 않은 property는 리포트에서 not-run이다. 설정이
/// 종료 코드를 무시하게 해도 실패는 남는다(<see cref="ExitCodeGuard"/>).
/// stub 실행의 종료 코드는 보지 않는다. 거부한 property와 property가 아닌 테스트가 거기서 실패하는 것은 바라던 일이다.</item>
/// </list>
/// </summary>
internal static class TestCommand
{
    /// <summary>Microsoft.Testing.Platform이 테스트를 하나도 돌리지 않았을 때의 종료 코드. 필터가 한 어셈블리의 테스트를 모두 거른 경우다.</summary>
    const int ZeroTests = 8;

    /// <summary>.NET SDK의 스위치. 1이면 dotnet이 UTF-8 대신 콘솔의 코드 페이지로 쓴다.</summary>
    const string DefaultEncodingVariable = "DOTNET_CLI_CONSOLE_USE_DEFAULT_ENCODING";

    public static int Run(TestOptions options, TextWriter stdout, TextWriter stderr)
    {
        if (TestRunner.Refuse(stderr)) return ExitCodes.Usage;
        if (RefusedArguments.Refuse(options, stderr)) return ExitCodes.Usage;
        // 초안(#275): 새 방법의 부분마다 끄고 켜며 견주던 스위치다. 정한 것만 켠다. 방법을 확정하면 스위치와 옛 길을 함께 지운다.
        foreach (var part in (string[])["NOORIG", "ANSWER", "FAN", "PAR", "EARLY", "TMP", "GATE", "LOW", "FINAL", "FACES", "ONLY"])
        {
            if (Environment.GetEnvironmentVariable("PM_" + part) is null) Environment.SetEnvironmentVariable("PM_" + part, "1");
        }

        var session = Guid.NewGuid().ToString("N");
        var temporary = options.Results is null;
        var results = temporary ? Path.Combine(Path.GetTempPath(), "proofmark-" + session) : Path.GetFullPath(options.Results!);
        var project = ProjectFolder(options.TestArgs);
        var workspace = StubWorkspace.PathFor(session);
        try
        {
            // 구현 실행이 앞에서 끊긴 stub의 것을 보기 전이어야 한다.
            var left = StubWorkspace.SweepAbandoned(stderr, project);
            stderr.Write($"proofmark: session {session}; results in {results}.\n");
            using var build = options.Built ? null : new ThisBuild(session);
            var runner = new StubRuns(session, results, workspace, project, left, options.TestArgs, TimeSpan.Zero, stderr);
            using var early = runner;
            using var hosts = new TestHosts(runner.Foresee);
            var clock = Stopwatch.StartNew();
            runner.Mark("test-start");
            var testExit = DotnetTest(options, build, session, results, hosts.Pipe, stderr);
            var took = clock.Elapsed;
            runner.Mark("test-end");
            try
            {
                var (ran, unknown) = hosts.Finish();
                foreach (var problem in unknown) stderr.Write($"proofmark: a test host did not say how it was started, so its properties get no stub: {problem}\n");
                runner.Took(took);
                runner.Mark("finished-listening");
                runner.Run(ran);
                runner.Mark("stubs-end");
                Seal(results, session);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                stderr.Write($"proofmark: no report, because session {session} cannot be sealed or given its stubs in {results}: {error.Message}\n");
                return ExitCodes.CannotRecord;
            }

            var problems = build?.Problems(results, session) ?? [];
            foreach (var problem in problems) stderr.Write($"proofmark: {problem}.\n");
            var current = problems.Count == 0;
            if (!current) stderr.Write("proofmark: this run cannot be tied to the current source, so no property is proven.\n");
            var reportExit = Report.Run(new(results, project, options.Record, options.Retrofit, Gates: true, Session: session, Proves: current, Rejudged: false), stdout, stderr);
            runner.Mark("reported");
            if (testExit is 0 or ZeroTests || reportExit is not (ExitCodes.Passed or ExitCodes.Remaining)) return reportExit;
            stderr.Write(string.Create(CultureInfo.InvariantCulture, $"proofmark: dotnet test exited with {testExit}, so this run failed. See its output above.\n"));
            return ExitCodes.Failed;
        }
        finally
        {
            StubWorkspace.Close(workspace);
            if (temporary) TryDelete(results);
        }
    }

    /// <summary>
    /// 결과 폴더 <paramref name="results"/>의 세션 <paramref name="session"/>을 봉인한다(Q507, <see cref="ResultFormat.SealName"/>). 폴더가 없으면 만든다.
    /// 이미 봉인했으면 그대로 둔다. 임시 파일에 쓰고 없는 이름으로만 옮기므로, 읽는 쪽은 쓰다 만 봉인을 보지 않는다. 쓰지 못하면 던진다.
    /// 봉인한 뒤에는 봉인 전에 들어간 쓰기가 끝나기를 기다린다(#214, <see cref="ResultFormat.AwaitWrites"/>). 그래서 돌아온 뒤 읽는 폴더가 그 세션의 전부다.
    /// <see cref="ResultFormat.WriteWait"/> 안에 끝나지 않는 쓰기가 있으면 <see cref="IOException"/>을 던지고, proofmark test는 판정하지 않는다.
    /// </summary>
    internal static void Seal(string results, string session)
    {
        var folder = Path.GetFullPath(results);
        if (!ResultFormat.Sealed(folder, session)) CreateSeal(folder, session);
        ResultFormat.AwaitWrites(folder, session, ResultFormat.WriteWait);
    }

    static void CreateSeal(string folder, string session)
    {
        Directory.CreateDirectory(folder);
        var seal = Path.Combine(folder, ResultFormat.SealName(session));
        var temporary = ResultFormat.Temporary(seal);
        try
        {
            File.WriteAllText(temporary, session + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            try
            {
                File.Move(temporary, seal, overwrite: false);
            }
            catch (IOException) when (File.Exists(seal))
            {
            }
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    /// <summary>dotnet test 인자의 --project가 가리키는 폴더(프로젝트 파일이면 그 폴더). 없으면 현재 폴더.</summary>
    static string ProjectFolder(IReadOnlyList<string> testArgs)
    {
        string? given = null;
        for (var i = 0; i < testArgs.Count; i++)
        {
            if (testArgs[i] == "--project" && i + 1 < testArgs.Count) given = testArgs[i + 1];
            else if (testArgs[i].StartsWith("--project=", StringComparison.Ordinal)) given = testArgs[i]["--project=".Length..];
        }

        if (string.IsNullOrEmpty(given)) return Directory.GetCurrentDirectory();
        var path = Path.GetFullPath(given);
        return File.Exists(path) ? Path.GetDirectoryName(path)! : path;
    }

    /// <summary>
    /// 세션과 결과 폴더를 정하고 dotnet test를 돌린다. 출력은 줄마다 표준 오류로 보낸다. dotnet은 콘솔의 코드 페이지와 관계없이 UTF-8로 쓰므로 UTF-8로 읽고,
    /// 사용자의 환경이 코드 페이지로 쓰라고 정해 두었어도 이 자식에게는 UTF-8로 쓰게 한다(#221).
    /// </summary>
    static int DotnetTest(TestOptions options, ThisBuild? build, string session, string results, string pipe, TextWriter stderr)
    {
        var info = new ProcessStartInfo(Dotnet())
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // 더하는 인자는 사용자의 것 뒤에 두어 이긴다. 안쪽 -- 뒤는 테스트 앱의 것이므로 그 앞이다.
        List<string> arguments = ["test", .. options.TestArgs];
        var end = arguments.IndexOf("--");
        arguments.InsertRange(end < 0 ? arguments.Count : end, [.. build?.Arguments ?? ["--no-build"], .. ExitCodeGuard.Arguments()]);
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        build?.Set(info.Environment);
        ExitCodeGuard.Set(info.Environment);
        info.Environment[ResultFormat.SessionVariable] = session;
        info.Environment[ResultFormat.Variable] = results;
        info.Environment[ResultFormat.HostVariable] = pipe;
        // 이 CLI가 다른 stub 실행 안에서 불렸어도 구현 실행이다.
        info.Environment.Remove(ResultFormat.StubVariable);
        info.Environment[DefaultEncodingVariable] = "0";

        var gate = new Lock();
        void Forward(object sender, DataReceivedEventArgs line)
        {
            if (line.Data is null) return;
            lock (gate) stderr.Write(line.Data + "\n");
        }

        using var process = new Process { StartInfo = info };
        process.OutputDataReceived += Forward;
        process.ErrorDataReceived += Forward;
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();
        return process.ExitCode;
    }

    /// <summary>이 CLI를 띄운 dotnet 호스트(dotnet tool과 SDK가 DOTNET_HOST_PATH로 알린다). 없으면 PATH의 dotnet.</summary>
    static string Dotnet() =>
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host && File.Exists(host) ? host : "dotnet";

    internal static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
