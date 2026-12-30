using System.Diagnostics;
using System.Text;

namespace Proofmark.Benchmarks.Coverage;

/// <summary>
/// 커버리지 측정 장비의 진입점. 명령은 둘이다.
/// <list type="bullet">
/// <item><c>run [--out-dir &lt;폴더&gt;] [--commit &lt;sha&gt;] [--history &lt;파일&gt;]</c>: 테스트 프로젝트 셋을 커버리지를 켜고 차례로 돌리고, 결과를 합쳐 아래 파일을 쓴다.
/// 폴더를 주지 않으면 git이 무시하는 artifacts/coverage다.</item>
/// <item><c>report [--out-dir &lt;폴더&gt;] [--commit &lt;sha&gt;] [--history &lt;파일&gt;]</c>: 테스트를 돌리지 않고, 그 폴더의 raw/에 있는 결과에서 파일만 다시 쓴다.</item>
/// </list>
/// --history는 앞서 게시한 history.json이다. 커밋을 주면 그 이력에 이번 값을 더한다.
/// 쓰는 파일: site/(요약과 이력 index.html, 소스마다 files/, history.json, badge.svg), summary.md. raw/에는 테스트 프로젝트마다 cobertura 파일이 남는다.
/// 숫자가 낮다고 실패하지 않는다(Q502). 재지 못하면 실패한다: 테스트 실패, 빠진 어셈블리, 빠진 분기, 세지 못한 자식 프로세스.
/// 종료 코드: 0 쟀음, 1 재지 못함, 64 사용법 오류.
/// </summary>
public static class Program
{
    /// <summary>
    /// 바이너리 형식(.coverage)으로 받아 dotnet-coverage로 합치지 않는다. 18.12.0으로 합친 cobertura에는 분기가 없고,
    /// 일부만 지나간 줄이 지나가지 않은 줄로 나온다.
    /// </summary>
    const string Extension = ".cobertura.xml";

    static readonly string[] Suites =
    [
        "src/engine/tests/Proofmark.Tests",
        "src/collab/tests/Proofmark.Cli.Tests",
        "src/engine/tests/verdict",
    ];

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        try
        {
            return args switch
            {
                ["run", .. var rest] => Run(Options(rest, "--out-dir", "--commit", "--history")),
                ["report", .. var rest] => Write(Root(), Options(rest, "--out-dir", "--commit", "--history")),
                _ => throw new UsageException("give one of the commands run, report"),
            };
        }
        catch (UsageException usage)
        {
            Console.Error.WriteLine("coverage: " + usage.Message + ".");
            return 64;
        }
        catch (NotMeasuredException problem)
        {
            Console.Error.WriteLine("coverage: not measured: " + problem.Message);
            return 1;
        }
    }

    static int Run(Dictionary<string, string> options)
    {
        var root = Root();
        var raw = Directory.CreateDirectory(Path.Combine(Output(root, options), "raw")).FullName;
        var settings = Path.Combine(raw, "settings.xml");
        File.WriteAllText(settings, Settings());

        foreach (var suite in Suites)
        {
            var part = Raw(raw, suite);
            File.Delete(part);
            Console.Error.WriteLine($"coverage: running {suite}");
            Dotnet(root, "test", "--project", suite, "--coverage", "--coverage-output-format", "cobertura", "--coverage-output", part, "--coverage-settings", settings);
        }

        return Write(root, options);
    }

    static string Output(string root, Dictionary<string, string> options) => Path.GetFullPath(options.GetValueOrDefault("--out-dir") ?? Path.Combine(root, "artifacts", "coverage"));

    static string Raw(string folder, string suite) => Path.Combine(folder, Path.GetFileName(suite) + Extension);

    static int Write(string root, Dictionary<string, string> options)
    {
        var output = Output(root, options);
        string[] parts = [.. Suites.Select(s => Raw(Path.Combine(output, "raw"), s))];
        if (parts.FirstOrDefault(p => !File.Exists(p)) is { } missing) throw new NotMeasuredException($"there is no {missing}.");
        var measured = Measurement.Read(parts, root);
        var pages = new Pages(measured);
        var commit = options.GetValueOrDefault("--commit");
        var history = History.Join(
            options.TryGetValue("--history", out var published) ? History.Read(published) : [],
            History.Read(Path.Combine(root, "src", "engine", "benchmarks", "coverage", "history-seed.json")),
            commit is null ? [] : [new Point(commit, History.DateOf(commit, root), measured.All.Lines, measured.All.Branches)]);
        var site = Directory.CreateDirectory(Path.Combine(output, "site")).FullName;
        new Site(measured, history, commit, root).Write(site);
        File.WriteAllText(Path.Combine(site, "history.json"), History.Json(history));
        File.WriteAllText(Path.Combine(site, "badge.svg"), pages.Badge());
        var summary = pages.Markdown();
        File.WriteAllText(Path.Combine(output, "summary.md"), summary);
        Console.WriteLine(summary);
        Console.Error.WriteLine("coverage: wrote " + output);
        return 0;
    }

    /// <summary>
    /// 제품 어셈블리 셋만 센다. 테스트와 테스트가 컴파일한 예제 어셈블리는 세지 않는다.
    /// 돌 때 끼우는 계측 하나만 쓴다(Q651). 도구는 기본으로 디스크의 DLL을 고쳐 쓰는 계측까지 함께 켜는데, 그러면 어느 시험도 지나지 않은 줄까지 지난 것으로 센다: 같은 커밋이 82.8%인데 91.4%로 나왔다.
    /// 그 DLL을 복사해 새 프로세스에서 돌리는 시험은 두 계측이 섞인 코드 때문에 InvalidProgramException으로 떨어지기도 한다(#333).
    /// </summary>
    static string Settings()
    {
        var modules = string.Concat(Measurement.Assemblies.Select(a => $"""<ModulePath>.*[/\\]{a.Name.Replace(".", @"\.", StringComparison.Ordinal)}\.dll$</ModulePath>"""));
        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <Configuration><CodeCoverage><EnableStaticManagedInstrumentation>False</EnableStaticManagedInstrumentation><ModulePaths><Include>{modules}</Include></ModulePaths></CodeCoverage></Configuration>
            """;
    }

    /// <summary>dotnet 명령 하나를 돌린다. 출력은 모두 표준 오류로 보낸다. 표준 출력은 요약뿐이다.</summary>
    static void Dotnet(string root, params string[] args)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = root, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        while (process.StandardOutput.ReadLine() is { } line) Console.Error.WriteLine(line);
        process.WaitForExit();
        if (process.ExitCode != 0) throw new NotMeasuredException($"dotnet {string.Join(' ', args.Take(3))} exited with {process.ExitCode}.");
    }

    static string Root()
    {
        for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "Proofmark.slnx"))) return folder.FullName;
        throw new UsageException("run this inside the repository");
    }

    static Dictionary<string, string> Options(string[] args, params string[] known)
    {
        Dictionary<string, string> options = [];
        for (var i = 0; i < args.Length; i += 2)
        {
            if (!known.Contains(args[i])) throw new UsageException($"unknown option '{args[i]}'");
            if (i + 1 == args.Length || args[i + 1].Length == 0) throw new UsageException($"{args[i]} needs a value");
            if (!options.TryAdd(args[i], args[i + 1])) throw new UsageException($"{args[i]} is given twice");
        }

        return options;
    }
}

internal sealed class UsageException(string message) : Exception(message);

/// <summary>숫자를 낼 수 없다. 틀린 숫자보다 실패가 낫다.</summary>
internal sealed class NotMeasuredException(string message) : Exception(message);
