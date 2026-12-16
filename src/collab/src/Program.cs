using System.Text;

namespace Proofmark.Cli;

/// <summary>
/// CLI 진입점. <c>report --results &lt;폴더&gt;</c>는 그 폴더의 ID 목록과 같은 빌드의 결과 파일을 모아 JSON 리포트 하나를
/// 표준 출력에 쓰고, 종료 코드로 판정을 알린다: 0 통과, 1 실패, 2 남은 작업. 진단은 표준 오류에 쓴다.
/// 판정이 아닌 끝은 다른 코드다: 사용법 오류 64, 결과 폴더를 믿을 수 없음(읽지 못하는 파일, 두 어셈블리의 같은 ID) 65.
/// </summary>
public static class Program
{
    /// <summary>표준 출력과 표준 오류는 콘솔의 코드 페이지와 관계없이 BOM 없는 UTF-8로 쓴다. 리포트가 OS와 설정에 관계없이 같은 바이트가 된다.</summary>
    public static int Main(string[] args)
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        using var stdout = new StreamWriter(Console.OpenStandardOutput(), utf8);
        using var stderr = new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true };
        return Run(args, stdout, stderr);
    }

    /// <summary>명령 하나를 실행하고 종료 코드를 돌려준다. 테스트가 프로세스를 띄우지 않고 부른다.</summary>
    public static int Run(IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        if (args.Count == 0 || args[0] != "report") return Usage(stderr, args.Count == 0 ? "no command given" : $"unknown command '{args[0]}'");

        string? results = null;
        for (var i = 1; i < args.Count; i++)
        {
            if (args[i] == "--results" && results is null && i + 1 < args.Count && args[i + 1].Length > 0)
            {
                results = args[++i];
                continue;
            }

            return Usage(stderr, args[i] == "--results" ? "--results needs one folder" : $"unknown argument '{args[i]}'");
        }

        return results is null ? Usage(stderr, "report needs --results <folder>") : Report.Run(results, stdout, stderr);
    }

    static int Usage(TextWriter stderr, string problem)
    {
        stderr.Write($"proofmark: {problem}.\nUsage: proofmark report --results <folder>\n");
        return ExitCodes.Usage;
    }
}

/// <summary>종료 코드. 0, 1, 2만 판정이고, 나머지는 판정을 내지 못한 경우다(BSD sysexits의 번호).</summary>
internal static class ExitCodes
{
    public const int Passed = 0;
    public const int Failed = 1;
    public const int Remaining = 2;
    public const int Usage = 64;
    public const int BadResults = 65;
}
