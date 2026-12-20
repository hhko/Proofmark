using System.Diagnostics;
using System.Text;

namespace Proofmark.Benchmarks.Coverage;

/// <summary>
/// 커버리지 측정 장비의 진입점. 명령은 둘이다.
/// <list type="bullet">
/// <item><c>run [--out-dir &lt;폴더&gt;] [--commit &lt;sha&gt;]</c>: 테스트 프로젝트 셋을 커버리지를 켜고 차례로 돌리고, 결과를 하나로 합쳐 아래 파일을 쓴다.
/// 폴더를 주지 않으면 git이 무시하는 artifacts/coverage다.</item>
/// <item><c>report --cobertura &lt;파일&gt; --out-dir &lt;폴더&gt; [--commit &lt;sha&gt;]</c>: 이미 합친 결과에서 파일만 다시 쓴다.</item>
/// </list>
/// 쓰는 파일: site/index.html(요약과 지나가지 않은 줄), site/badge.svg, summary.md, coverage.cobertura.xml.
/// 숫자가 낮다고 실패하지 않는다(Q502). 재지 못하면 실패한다: 테스트 실패, 빠진 어셈블리, 세지 못한 자식 프로세스.
/// 종료 코드: 0 쟀음, 1 재지 못함, 64 사용법 오류.
/// </summary>
public static class Program
{
    /// <summary>테스트 결과를 합치는 도구. 실행할 때 NuGet에서 받는다.</summary>
    const string MergeTool = "dotnet-coverage@18.12.0";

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
                ["run", .. var rest] => Run(Options(rest, "--out-dir", "--commit")),
                ["report", .. var rest] => ReportOnly(Options(rest, "--cobertura", "--out-dir", "--commit")),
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
        var output = Path.GetFullPath(options.GetValueOrDefault("--out-dir") ?? Path.Combine(root, "artifacts", "coverage"));
        var raw = Directory.CreateDirectory(Path.Combine(output, "raw")).FullName;
        var settings = Path.Combine(raw, "settings.xml");
        File.WriteAllText(settings, Settings());

        List<string> parts = [];
        foreach (var suite in Suites)
        {
            var part = Path.Combine(raw, Path.GetFileName(suite) + ".coverage");
            File.Delete(part);
            Console.Error.WriteLine($"coverage: running {suite}");
            Dotnet(root, "test", "--project", suite, "--coverage", "--coverage-output-format", "coverage", "--coverage-output", part, "--coverage-settings", settings);
            if (!File.Exists(part)) throw new NotMeasuredException($"{suite} wrote no coverage file.");
            parts.Add(part);
        }

        var merged = Path.Combine(output, "coverage.cobertura.xml");
        Dotnet(root, ["tool", "exec", MergeTool, "--yes", "--", "merge", "--output", merged, "--output-format", "cobertura", .. parts]);
        return Write(root, merged, output, options);
    }

    static int ReportOnly(Dictionary<string, string> options)
    {
        if (!options.TryGetValue("--cobertura", out var merged) || !options.TryGetValue("--out-dir", out var output))
            throw new UsageException("report needs --cobertura and --out-dir");
        return Write(Root(), Path.GetFullPath(merged), Path.GetFullPath(output), options);
    }

    static int Write(string root, string merged, string output, Dictionary<string, string> options)
    {
        var measured = Measurement.Read(merged, root);
        var pages = new Pages(measured, options.GetValueOrDefault("--commit"), root);
        var site = Directory.CreateDirectory(Path.Combine(output, "site")).FullName;
        File.WriteAllText(Path.Combine(site, "index.html"), pages.Html());
        File.WriteAllText(Path.Combine(site, "badge.svg"), pages.Badge());
        var summary = pages.Markdown();
        File.WriteAllText(Path.Combine(output, "summary.md"), summary);
        Console.WriteLine(summary);
        Console.Error.WriteLine("coverage: wrote " + output);
        return 0;
    }

    /// <summary>제품 어셈블리 셋만 센다. 테스트와 테스트가 컴파일한 예제 어셈블리는 세지 않는다.</summary>
    static string Settings()
    {
        var modules = string.Concat(Measurement.Assemblies.Select(a => $"""<ModulePath>.*[/\\]{a.Name.Replace(".", @"\.", StringComparison.Ordinal)}\.dll$</ModulePath>"""));
        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <Configuration><CodeCoverage><ModulePaths><Include>{modules}</Include></ModulePaths></CodeCoverage></Configuration>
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
