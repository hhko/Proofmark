using System.Text;

namespace Proofmark.Cli;

/// <summary>
/// CLI 진입점. 명령은 둘이다.
/// <c>test [--record [--retrofit]] [--results &lt;폴더&gt;] [-- &lt;dotnet test 인자&gt;]</c>는 이번 실행을 연다(Q444): 새 세션으로 dotnet test를 돌리고, 그 세션을
/// 봉인하고, 그 세션만 판정한다(<see cref="TestCommand"/>). 증명됨과 종료 코드 0은 이 명령만 낸다(Q507).
/// <c>report --results &lt;폴더&gt; --session &lt;값&gt;</c>은 proofmark test가 봉인한 세션을 다시 판정한다. 그 세션이 불러온 어셈블리와 참조한 라이브러리의
/// property를 모두 모아 JSON 리포트 하나를 표준 출력에 쓰고, 종료 코드로 판정을 알린다: 1 실패(거부 포함), 2 남은 작업. 증명됨은 내지 않으므로 통과는
/// 증명 아님이고, 0으로 끝나지 않으며, 표준 오류의 한 줄이 proofmark test만 증명한다고 알린다. 봉인이 없는 세션(손으로 정한 값, 봉인하기 전에 끊긴
/// 호출)은 판정하지 않고 사용법 오류(64)다. 진단은 표준 오류에 쓴다.
/// 세션(PROOFMARK_SESSION)이 적힌 파일만 증거로 센다(Q439). 세션 없는 report는 판정하지 않고 사용법 오류다(Q444).
/// <c>--project &lt;테스트 프로젝트&gt;</c>를 주면 그 폴더의 red 기록(.proofmark/red/)으로 통과가 증명됨인지 가른다. 기록은 읽기만 한다.
/// <c>--record</c>를 더하면 그 세션에서 단언으로 반증된 실패를 red 기록으로 쓰고(Q401. 다시 실패하지 않은 실패는 쓰지 않고 까닭을 알린다, Q484), <c>--retrofit</c>을 더하면 그 기록에 "retrofit": true(이미 있던 구현에 stub을 바꿔 넣어 얻은 red)를 표시한다.
/// <c>--no-gates</c>는 관문을 끈다: 증명됨을 내지 않고, 실패가 없으면 2다(Q403). 관문을 끈 실행은 증거를 만들지 않으므로 <c>--record</c>와 함께 주면
/// 판정하지 않고 사용법 오류다(#113). report는 환경 변수를 읽지 않는다.
/// 판정이 아닌 끝은 다른 코드다: 사용법 오류 64, 결과 폴더를 믿을 수 없음(읽지 못하는 파일, 두 어셈블리의 같은 ID) 65,
/// 없는 테스트 프로젝트 폴더 66, red 기록이나 봉인을 쓰지 못함 73.
/// </summary>
public static class Program
{
    const string RetrofitNeedsRecord = "--retrofit marks the red records that --record writes, so it needs --record";

    /// <summary>
    /// 표준 출력과 표준 오류는 읽는 쪽에 맞춰 따로 쓴다(#221). 리디렉션된 흐름은 콘솔의 코드 페이지와 관계없이 BOM 없는 UTF-8이다. 그래서 리포트가 OS와
    /// 설정에 관계없이 같은 바이트가 된다. Windows 콘솔에 바로 쓰는 흐름은 화면에 글자가 바르게 보이도록 UTF-16으로 쓴다(<see cref="Writer"/>).
    /// </summary>
    public static int Main(string[] args)
    {
        if (args is [FreshHost.Command, ..]) return FreshHost.Run(args);
        using var stdout = Writer(Console.IsOutputRedirected, Console.OpenStandardOutput);
        using var stderr = Writer(Console.IsErrorRedirected, Console.OpenStandardError);
        stderr.AutoFlush = true;
        return Run(args, stdout, stderr);
    }

    /// <summary>
    /// .NET의 콘솔 흐름은 OutputEncoding이 UTF-16이면 받은 바이트를 WriteConsoleW로 쓴다. 이 값은 콘솔의 코드 페이지를 바꾸지 않고, 자식 dotnet이 도는 동안
    /// 코드 페이지를 바꿔도 글자가 깨지지 않는다. 흐름을 열 때 정해지므로 먼저 정하고 연다. 리디렉션된 흐름은 이 값과 관계없이 바이트를 그대로 쓴다.
    /// </summary>
    static StreamWriter Writer(bool redirected, Func<Stream> open)
    {
        if (redirected || !OperatingSystem.IsWindows()) return new(open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        var utf16 = new UnicodeEncoding(bigEndian: false, byteOrderMark: false);
        Console.OutputEncoding = utf16;
        return new(open(), utf16);
    }

    /// <summary>명령 하나를 실행하고 종료 코드를 돌려준다. 테스트가 프로세스를 띄우지 않고 부른다.</summary>
    public static int Run(IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        if (args.Count == 0) return Usage(stderr, "no command given");
        if (args[0] == "test") return TestOptionsOf([.. args.Skip(1)], stderr, out var test) ?? TestCommand.Run(test, stdout, stderr);
        if (args[0] != "report") return Usage(stderr, $"unknown command '{args[0]}'");
        if (ReportOptionsOf([.. args.Skip(1)], stderr, out var options) is { } usage) return usage;

        // Q507: 증명됨과 0은 proofmark test 한 번만 낸다. report는 그 호출이 봉인한 세션만 다시 판정하고, 증명하지 않는다.
        if (!ResultFormat.Sealed(Path.GetFullPath(options.Results), options.Session))
        {
            stderr.Write($"proofmark: session {options.Session} has no seal in {Path.GetFullPath(options.Results)}, so report does not judge it. "
                + "Only proofmark test opens a session, seals it after the tests and judges it; a session set by hand or a call that stopped before sealing is not evidence. "
                + "Run the tests with proofmark test -- <dotnet test arguments>.\n");
            return ExitCodes.Usage;
        }

        return Report.Run(options with { Proves = false }, stdout, stderr);
    }

    /// <summary>
    /// report의 인자(명령 이름 뒤)를 읽는다. 사용법 오류면 표준 오류에 알리고 그 종료 코드를 돌려준다. <see cref="HarnessEntry.Judge"/>도 같은 인자를 받는다.
    /// 돌려준 설정은 증명할 수 있다(Proves). 증명하지 않을 쪽이 끈다.
    /// </summary>
    internal static int? ReportOptionsOf(IReadOnlyList<string> args, TextWriter stderr, out ReportOptions options)
    {
        options = null!;
        string? results = null, project = null, session = null;
        bool record = false, retrofit = false, noGates = false;
        for (var i = 0; i < args.Count; i++)
        {
            var hasValue = i + 1 < args.Count && args[i + 1].Length > 0;
            switch (args[i])
            {
                case "--results" when results is null && hasValue:
                    results = args[++i];
                    break;
                case "--project" when project is null && hasValue:
                    project = args[++i];
                    break;
                case "--session" when session is null && hasValue:
                    session = args[++i];
                    break;
                case "--record" when !record:
                    record = true;
                    break;
                case "--retrofit" when !retrofit:
                    retrofit = true;
                    break;
                case "--no-gates" when !noGates:
                    noGates = true;
                    break;
                case "--results" or "--project":
                    return Usage(stderr, $"{args[i]} needs one folder, given once");
                case "--session":
                    return Usage(stderr, "--session needs one non-empty value, given once");
                case "--record" or "--retrofit" or "--no-gates":
                    return Usage(stderr, $"{args[i]} is given twice");
                default:
                    return Usage(stderr, $"unknown argument '{args[i]}'");
            }
        }

        if (results is null) return Usage(stderr, "report needs --results <folder>");
        if (session is null)
        {
            return Usage(stderr, "report judges only the results of one session, so it needs --session <id>. "
                + "To run the tests and judge them, use proofmark test -- <dotnet test arguments>: it opens a new session and judges only that session");
        }

        if (record && project is null) return Usage(stderr, "--record needs --project <test project folder>, where the red records live");
        if (record && noGates) return Usage(stderr, "--no-gates and --record cannot be given together: a run with the gates off is no evidence, so it writes no red record");
        if (retrofit && !record) return Usage(stderr, RetrofitNeedsRecord);
        options = new(results, project, record, retrofit, Gates: !noGates, Session: session, Proves: true);
        return null;
    }

    /// <summary>
    /// test의 인자: <c>--</c> 앞에서 --record, --retrofit(--record와 함께만, Q475), --results만 받는다. <c>--</c> 뒤는 dotnet test에 그대로 넘긴다. 사용법 오류면 표준 오류에
    /// 알리고 그 종료 코드를 돌려주며, dotnet test를 돌리지 않는다. <see cref="HarnessEntry.TestBuilt"/>도 같은 인자(명령 이름 뒤)를 받는다.
    /// </summary>
    internal static int? TestOptionsOf(IReadOnlyList<string> args, TextWriter stderr, out TestOptions options)
    {
        options = null!;
        string? results = null;
        bool record = false, retrofit = false;
        var i = 0;
        for (; i < args.Count && args[i] != "--"; i++)
        {
            var hasValue = i + 1 < args.Count && args[i + 1].Length > 0 && args[i + 1] != "--";
            switch (args[i])
            {
                case "--results" when results is null && hasValue:
                    results = args[++i];
                    break;
                case "--record" when !record:
                    record = true;
                    break;
                case "--retrofit" when !retrofit:
                    retrofit = true;
                    break;
                case "--results":
                    return Usage(stderr, "--results needs one folder, given once");
                case "--record" or "--retrofit":
                    return Usage(stderr, $"{args[i]} is given twice");
                default:
                    return Usage(stderr, $"proofmark test takes only --record, --retrofit and --results before --, not '{args[i]}'. Give dotnet test arguments after --");
            }
        }

        if (retrofit && !record) return Usage(stderr, RetrofitNeedsRecord);
        options = new(results, record, retrofit, [.. args.Skip(i + 1)]);
        return null;
    }

    static int Usage(TextWriter stderr, string problem)
    {
        stderr.Write($"proofmark: {problem}.\n"
            + "Usage: proofmark report --results <folder> --session <id> [--project <test project folder> [--record [--retrofit]]] [--no-gates]\n"
            + "       proofmark test [--record [--retrofit]] [--results <folder>] [-- <dotnet test arguments>]\n");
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
    public const int NoProject = 66;
    public const int CannotRecord = 73;
}
