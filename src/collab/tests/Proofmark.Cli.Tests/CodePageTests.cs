using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #221: <c>proofmark test</c>가 전달하는 dotnet test의 출력은 콘솔의 코드 페이지와 관계없이 자식이 쓴 내용 그대로이고, BOM 없는 UTF-8이다. dotnet test는 기본으로
/// 콘솔의 코드 페이지와 관계없이 UTF-8로 쓴다. 코드 페이지로 읽으면 실패 메시지와 경로가 되돌릴 수 없게 깨진다.
/// <para>
/// 코드 페이지는 콘솔의 것이라 같은 콘솔을 쓰는 모든 프로세스에 닿는다. 그래서 경우마다 창 없는 새 콘솔을 띄우고 그 안에서만 바꾼다(<see cref="InConsole"/>).
/// 코드 페이지는 Windows에만 있으므로 다른 OS에서는 65001 행만 돌고(그 OS의 콘솔이 쓰는 UTF-8과 같다) 나머지는 건너뛴다.
/// </para>
/// 초안 밖 가정:
/// <list type="bullet">
/// <item>자식의 줄바꿈이 CRLF일 때 CRLF로 전달할지 LF로 전달할지는 정하지 않는다. 줄의 내용만 견준다.</item>
/// <item>두 흐름(표준 출력과 오류)의 줄 사이 순서는 정하지 않는다. 다만 한 줄의 중간에 다른 흐름이 끼어들지 않고, 자식이 줄바꿈 없이 끝나도
/// proofmark의 다음 줄은 새 줄에서 시작한다.</item>
/// <item>자식이 UTF-8이 아닌 바이트를 쓰는 경우는 dotnet이 콘솔의 코드 페이지로 쓰도록 정해 둔 환경만 본다. 그 밖은 정하지 않는다.</item>
/// <item>proofmark test는 사용자 콘솔의 코드 페이지를 바꾸지 않는다. 도는 동안에도, 끝난 뒤에도 그렇다.</item>
/// <item>리디렉션되지 않은 흐름은 사람이 읽는다. 그 코드 페이지에 있는 글자는 화면에 바르게 보인다. 없는 글자가 어떻게 보이는지는 정하지 않는다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class CodePageTests
{
    /// <summary>949와 437은 멀티바이트와 단일 바이트 OEM, 1252는 정의되지 않은 바이트가 있는 ANSI, 65001은 UTF-8이다.</summary>
    static readonly int[] Pages = OperatingSystem.IsWindows() ? [949, 437, 1252, 65001] : [65001];

    /// <summary>949에 없는 글자(é, ✓, 😀), 437과 1252에 없는 글자(한글), 비 ASCII로 끝나 다음 줄바꿈까지 삼켜질 수 있는 줄, 읽기 버퍼의 경계를 여러 번 넘는 줄.</summary>
    static readonly string[] Lines =
    [
        "plain ASCII",
        @"C:\작업 폴더\주문 é\OrderProperties.cs:line 12",
        "실패: 기대값 한글 é ß ✓ 😀 뷁",
        "\u001b[31m빨강\u001b[m\t탭",
        "",
        "줄 끝이 비 ASCII인 가",
        "é",
        "a" + string.Concat(Enumerable.Repeat("가é😀", 4000)),
        "줄바꿈 없이 끝나는 마지막 줄 é",
    ];

    /// <summary>
    /// 자식이 표준 출력과 오류에 쓴 줄이 모두 글자 하나 바뀌지 않고 표준 오류에 있다. dotnet test 대신 정해 둔 바이트를 쓰고 3으로 끝나는 자식을 쓴다
    /// (DOTNET_HOST_PATH). proofmark 자신의 줄(종료 코드 안내)은 새 줄에서 시작하고, 콘솔의 코드 페이지는 그대로다.
    /// </summary>
    [TestMethod]
    [DataRow(949)]
    [DataRow(437)]
    [DataRow(1252)]
    [DataRow(65001)]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Forwarded_lines_are_what_the_child_wrote(int page) => InFolder(page, root =>
    {
        var stdout = Lines.Select(line => "out|" + line).ToList();
        var stderr = Lines.Select(line => "err|" + line).ToList();
        var child = Child(root, string.Join("\r\n", stdout), string.Join("\n", stderr));
        var alone = InConsole(root, page, child, ["test"]);
        CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(root, "out.txt")), alone.Stdout, "Precondition: the child writes its bytes as they are.");
        CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(root, "err.txt")), alone.Stderr, "Precondition: the child writes its bytes as they are.");

        var run = Cli(root, page, child, [], "test");

        var lines = LinesOf(run.Stderr);
        AssertLines(stdout, [.. lines.Where(line => line.StartsWith("out|", StringComparison.Ordinal))], page);
        AssertLines(stderr, [.. lines.Where(line => line.StartsWith("err|", StringComparison.Ordinal))], page);
        Assert.HasCount(1, lines.Where(line => line.StartsWith("proofmark: dotnet test exited with 3", StringComparison.Ordinal)).ToList(),
            "The line of proofmark itself starts on a new line.\n" + Shown(run.Stderr));
        Assert.AreEqual(page, run.PageAfter, "proofmark test leaves the code page of the console as it was.");
    });

    /// <summary>
    /// 자식이 두 흐름에 함께 많이 쓴다. 쓰는 덩어리의 경계는 줄이나 글자의 경계와 맞지 않는다. 그래도 전달된 줄은 하나도 잘리거나 섞이지 않고, 흐름마다
    /// 순서가 같다.
    /// </summary>
    [TestMethod]
    [DataRow(949)]
    [DataRow(65001)]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Lines_of_the_two_streams_do_not_mix(int page) => InFolder(page, root =>
    {
        List<string> stdout = [], stderr = [];
        for (var i = 0; i < 4000; i++)
        {
            var tail = string.Concat(Enumerable.Repeat("가é😀", i % 23));
            stdout.Add(string.Create(CultureInfo.InvariantCulture, $"out|{i}|{tail}"));
            stderr.Add(string.Create(CultureInfo.InvariantCulture, $"err|{i}|{tail}끝"));
        }

        var child = Child(root, string.Join("\n", stdout) + "\n", string.Join("\n", stderr) + "\n", together: true);

        var run = Cli(root, page, child, [], "test");

        var lines = LinesOf(run.Stderr);
        AssertLines(stdout, [.. lines.Where(line => line.StartsWith("out|", StringComparison.Ordinal))], page);
        AssertLines(stderr, [.. lines.Where(line => line.StartsWith("err|", StringComparison.Ordinal))], page);
    });

    /// <summary>.NET SDK의 스위치. 1이면 dotnet이 콘솔의 코드 페이지를 UTF-8로 바꾸지 않고 그 코드 페이지로 쓴다.</summary>
    const string DefaultEncodingVariable = "DOTNET_CLI_CONSOLE_USE_DEFAULT_ENCODING";

    /// <summary>
    /// 진짜 dotnet test. 비 ASCII 경로의 저장소에서 비 ASCII 메시지로 실패하는 property를 돌린다. 메시지, 소스 경로, 테스트 어셈블리의 경로가 코드
    /// 페이지마다 그대로 전달된다. proofmark test는 --no-build를 거부하므로(#188) 코드 페이지마다 증분 빌드하고 돈다.
    /// 사용자가 dotnet에게 코드 페이지로 쓰라고 정해 둔 환경(<see cref="DefaultEncodingVariable"/>)에서도 한글이 깨지지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Real_failure_keeps_its_message_and_path_on_every_code_page()
    {
        const string Message = "합계가 다르다 é ✓ 😀";
        var root = Directory.CreateTempSubdirectory("proofmark-code-page-");
        try
        {
            var repository = root.CreateSubdirectory("주문 é").FullName;
            var tests = TestCommandTests.Repository.Create(repository);
            var source = Path.Combine(tests, "OrderProperties.cs");
            var text = File.ReadAllText(source);
            var changed = text.Replace("Order.Add(a, b));", $"Order.Add(a, b), \"{Message}\");", StringComparison.Ordinal);
            Assert.AreNotEqual(text, changed, "Precondition: the property fails with the message.");
            File.WriteAllText(source, changed);
            var product = Path.Combine(repository, "src", "Shop", "Order.cs");
            var right = File.ReadAllText(product);
            var wrong = right.Replace("=> a + b;", "=> 0;", StringComparison.Ordinal);
            Assert.AreNotEqual(right, wrong, "Precondition: the implementation is wrong.");
            File.WriteAllText(product, wrong);
            var (built, output, errors) = Process("dotnet", ["build", tests, "-v", "q"]);
            Assert.AreEqual(0, built, Encoding.UTF8.GetString(output) + errors);

            List<string> broken = [];
            foreach (var page in Pages)
                Look(page, null, Message, source, Path.Combine(tests, "bin"));
            // 이 설정이면 dotnet은 UTF-8 대신 콘솔의 코드 페이지로 쓴다. 949에 없는 글자는 dotnet이 스스로 잃을 수 있으므로 한글만 본다.
            if (OperatingSystem.IsWindows()) Look(949, "1", "합계가 다르다", "주문");

            if (OperatingSystem.IsWindows())
            {
                // 콘솔에 바로 쓴 전달 줄. dotnet은 도는 동안 콘솔의 코드 페이지를 스스로 65001로 바꾼다.
                var shown = Screen(root.FullName, 949, ["test", "--", "--project", tests], Piped.Stdout);
                foreach (var part in (string[])["합계가 다르다", @"\주문"])
                    if (!shown.Has(part)) broken.Add($"[949, console] the screen does not show '{part}':\n{shown.Text}");
            }

            Assert.IsEmpty(broken, string.Join("\n", broken));

            void Look(int page, string? defaultEncoding, params string[] parts)
            {
                var run = Cli(root.FullName, page, null, new() { [DefaultEncodingVariable] = defaultEncoding }, "test", "--", "--project", tests);

                Assert.AreEqual(1, run.ExitCode, Shown(run.Stderr));
                var lines = LinesOf(run.Stderr);
                var missing = parts.Where(part => !lines.Any(line => line.Contains(part, StringComparison.OrdinalIgnoreCase))).ToList();
                if (missing.Count == 0) return;
                broken.Add($"[{page}, {DefaultEncodingVariable}={defaultEncoding ?? "unset"}] has no line with: {string.Join(" | ", missing)}");
                broken.AddRange(lines.Where(line => line.Contains("OrderProperties.cs:", StringComparison.Ordinal)).Take(1));
            }
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 작업대의 <see cref="Harness.Process"/>가 도는 콘솔의 코드 페이지와 관계없이 자식의 표준 오류를 UTF-8로 읽는다. 작업대가 도는 프로세스의 콘솔이
    /// 문제이므로, 이 테스트 어셈블리를 그 코드 페이지의 새 콘솔에서 띄워 아래의 자식 테스트 하나만 돌린다.
    /// </summary>
    [TestMethod]
    [DataRow(949)]
    [DataRow(437)]
    [DataRow(1252)]
    [DataRow(65001)]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Harness_reads_the_standard_error_as_UTF8(int page) => InFolder(page, root =>
    {
        var run = InConsole(root, page, "dotnet",
        [
            "exec", typeof(CodePageTests).Assembly.Location,
            "--filter", $"FullyQualifiedName={typeof(CodePageTests).FullName}.{nameof(Child_reads_the_standard_error)}",
            "--results-directory", Path.Combine(root, "TestResults"),
        ], new() { [ChildVariable] = root });

        Assert.AreEqual(0, run.ExitCode, Shown(run.Stdout) + Shown(run.Stderr));
        Assert.IsTrue(File.Exists(Path.Combine(root, "checked.txt")), "Precondition: the child test ran.\n" + Shown(run.Stdout));
    });

    const string ChildVariable = "PROOFMARK_TEST_CODE_PAGE_CHILD";

    /// <summary>위 테스트가 띄운 자식 프로세스에서만 일한다. 평소 실행에서는 아무것도 하지 않고 통과한다.</summary>
    [TestMethod]
    public void Child_reads_the_standard_error()
    {
        if (Environment.GetEnvironmentVariable(ChildVariable) is not { } root) return;
        var expected = string.Join("\n", Lines);
        var child = Child(root, expected, expected);
        File.WriteAllText(Path.Combine(root, "checked.txt"), "");

        var (exitCode, stdout, stderr) = Process(child, ["test"]);

        Assert.AreEqual(3, exitCode);
        Assert.AreEqual(expected, Encoding.UTF8.GetString(stdout));
        Assert.AreEqual(expected, stderr);
    }

    /// <summary>
    /// 흔한 경우: 표준 출력은 파이프나 파일이고 표준 오류는 콘솔이다. CLI 자신의 줄(결과 폴더의 경로)과 전달된 줄이 화면에 글자 그대로 보인다. 그 코드
    /// 페이지에 있는 글자만 요구한다. 리포트는 리디렉션됐으므로 BOM 없는 UTF-8 그대로다. <paramref name="switching"/>이면 자식이 진짜 dotnet처럼 도는
    /// 동안 콘솔의 코드 페이지를 65001로 바꿨다가 되돌린다. 그동안 전달된 줄도, 되돌린 뒤의 줄도 바르다. CLI는 코드 페이지를 바꾸지 않는다.
    /// </summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [DataRow(949, "주문 합계", false)]
    [DataRow(949, "주문 합계", true)]
    [DataRow(1252, "échec ßü", false)]
    [DataRow(1252, "échec ßü", true)]
    [DataRow(65001, "주문 é", false)]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Screen_shows_the_lines_of_the_CLI_and_of_the_child(int page, string word, bool switching) => InFolder(page, root =>
    {
        var child = Child(root, $"out {word} 1\nout {word} 2\n", $"err {word}\n", switching: switching);
        var results = Path.Combine(root, word);

        var run = Screen(root, page, ["test", "--results", results], Piped.Stdout, child);

        foreach (var line in (string[])[$"{word}.", $"out {word} 1", $"out {word} 2", $"err {word}"])
            Assert.IsTrue(run.Has(line), $"[{page}] the screen does not show '{line}':\n{run.Text}");
        Assert.AreEqual(page, int.Parse(File.ReadAllText(Path.Combine(root, "during.txt")).Trim(), CultureInfo.InvariantCulture), "proofmark test does not change the code page while the child runs.");
        Assert.AreEqual(page, run.PageAfter, "proofmark test leaves the code page as it was.");
        AssertReport(run.Stdout);
    });

    /// <summary>
    /// 표준 출력만 콘솔이다. 리포트의 글자(세션 이름)가 화면에 그대로 보이고, 리디렉션된 표준 오류는 BOM 없는 UTF-8 그대로다.
    /// </summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [DataRow(949, "주문")]
    [DataRow(1252, "échec")]
    [DataRow(65001, "주문é")]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Screen_shows_the_report_while_the_standard_error_stays_UTF8(int page, string word) => InFolder(page, root =>
    {
        var results = Directory.CreateDirectory(Path.Combine(root, word)).FullName;
        Seal(results, word);

        var expected = RunCli("report", "--results", results, "--session", word).Stderr;
        StringAssert.Contains(expected, word, "Precondition: the standard error holds the characters.");

        var run = Screen(root, page, ["report", "--results", results, "--session", word], Piped.Stderr);

        Assert.IsTrue(run.Has($"\"session\": \"{word}\""), $"[{page}] the screen does not show the session of the report:\n{run.Text}");
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(expected), run.Stderr, Shown(run.Stderr));
        Assert.AreEqual(page, run.PageAfter);
    });

    /// <summary>둘 다 리디렉션된 report는 코드 페이지마다 같은 UTF-8 바이트다. 글자는 JSON 안에 이스케이프 없이 든다.</summary>
    [TestMethod]
    [DataRow(949)]
    [DataRow(437)]
    [DataRow(1252)]
    [DataRow(65001)]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Redirected_report_is_the_same_UTF8_bytes(int page) => InFolder(page, root =>
    {
        const string Word = "주문 é 😀";
        var results = Directory.CreateDirectory(Path.Combine(root, "주문")).FullName;
        Seal(results, Word);
        var expected = RunCli("report", "--results", results, "--session", Word);
        StringAssert.Contains(expected.Stdout, Word, "Precondition: the report holds the characters as they are.");

        var run = InConsole(root, page, "dotnet", ["exec", Dll, "report", "--results", results, "--session", Word]);

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(expected.Stdout), run.Stdout, Shown(run.Stdout));
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(expected.Stderr), run.Stderr, Shown(run.Stderr));
    });

    static void AssertReport(byte[] stdout)
    {
        Assert.AreEqual((byte)'{', stdout.FirstOrDefault(), "The redirected report has no BOM.\n" + Shown(stdout));
        using var report = System.Text.Json.JsonDocument.Parse(stdout);
    }

    static string Dll => Path.Combine(AppContext.BaseDirectory, "Proofmark.Cli.dll");

    enum Piped
    {
        Stdout,
        Stderr,
    }

    /// <summary>화면의 글과 리디렉션한 한 흐름의 바이트. 다른 흐름의 바이트는 비어 있다.</summary>
    sealed record ScreenRun(string Text, byte[] Stdout, byte[] Stderr, int PageAfter)
    {
        /// <summary>화면은 줄을 폭에 맞춰 접고 빈칸으로 채우므로 공백을 빼고 견준다.</summary>
        public bool Has(string text) => Bare(Text).Contains(Bare(text), StringComparison.Ordinal);

        static string Bare(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
    }

    const string ScreenVariable = "PROOFMARK_TEST_SCREEN";

    /// <summary>proofmark test는 dotnet test가 VSTest를 쓸 자리에서는 돌지 않는다. 현재 폴더에 global.json이 있는지에 기대지 않도록 그보다 앞서는 변수로 러너를 정한다.</summary>
    const string RunnerVariable = "DOTNET_TEST_RUNNER";

    const string Runner = "Microsoft.Testing.Platform";

    /// <summary>
    /// 새 콘솔에서 CLI를 돌린다. <paramref name="piped"/>만 파이프로 받고 다른 흐름은 그 콘솔에 바로 쓴다. 콘솔은 새로 띄운 이 테스트 어셈블리의 것이고,
    /// 아래의 자식 테스트가 그 안에서 CLI를 띄우고 화면 버퍼를 읽는다. 버퍼는 글꼴과 관계없이 글자(UTF-16)를 담는다.
    /// </summary>
    static ScreenRun Screen(string root, int page, string[] args, Piped piped, string? dotnet = null)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "screen")).FullName;
        File.WriteAllLines(Path.Combine(folder, "args.txt"), args);
        var run = InConsole(root, page, "dotnet",
        [
            "exec", typeof(CodePageTests).Assembly.Location,
            "--filter", $"FullyQualifiedName={typeof(CodePageTests).FullName}.{nameof(Child_runs_the_CLI_on_its_console)}",
            "--results-directory", Path.Combine(root, "TestResults"),
        ], new()
        {
            [ScreenVariable] = string.Join('|', folder, piped, dotnet),
            [SessionVariable] = null,
            [ResultsVariable] = null,
            [RunnerVariable] = Runner,
        });
        Assert.AreEqual(0, run.ExitCode, Shown(run.Stdout) + Shown(run.Stderr));
        var screen = Path.Combine(folder, "screen.txt");
        Assert.IsTrue(File.Exists(screen), "Precondition: the child test ran.\n" + Shown(run.Stdout));
        var bytes = File.ReadAllBytes(Path.Combine(folder, "piped.bin"));
        return new(File.ReadAllText(screen), piped == Piped.Stdout ? bytes : [], piped == Piped.Stderr ? bytes : [], int.Parse(File.ReadAllText(Path.Combine(folder, "page.txt")), CultureInfo.InvariantCulture));
    }

    /// <summary><see cref="Screen"/>이 띄운 자식 프로세스에서만 일한다. 평소 실행에서는 아무것도 하지 않고 통과한다.</summary>
    [TestMethod]
    public void Child_runs_the_CLI_on_its_console()
    {
        if (Environment.GetEnvironmentVariable(ScreenVariable) is not { } given || !OperatingSystem.IsWindows()) return;
        var parts = given.Split('|');
        var stdout = parts[1] == nameof(Piped.Stdout);
        using var console = ConsoleScreen.TakeOver();
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = stdout, RedirectStandardError = !stdout };
        foreach (var arg in (string[])["exec", Dll, .. File.ReadAllLines(Path.Combine(parts[0], "args.txt"))]) start.ArgumentList.Add(arg);
        start.Environment.Remove("DOTNET_HOST_PATH");
        if (parts[2].Length > 0) start.Environment["DOTNET_HOST_PATH"] = parts[2];
        using var process = System.Diagnostics.Process.Start(start)!;
        using (var bytes = File.Create(Path.Combine(parts[0], "piped.bin")))
            (stdout ? process.StandardOutput : process.StandardError).BaseStream.CopyTo(bytes);
        process.WaitForExit();
        File.WriteAllText(Path.Combine(parts[0], "page.txt"), ConsoleScreen.CodePage.ToString(CultureInfo.InvariantCulture));
        File.WriteAllText(Path.Combine(parts[0], "screen.txt"), console.Read());
    }

    static int PageIn(string file) =>
        // chcp의 말은 Windows의 언어를 따르지만 숫자는 ASCII다.
        int.Parse(string.Concat(Encoding.ASCII.GetString(File.ReadAllBytes(file)).Where(char.IsAsciiDigit)), CultureInfo.InvariantCulture);

    /// <summary>한 코드 페이지의 경우를 임시 폴더에서 돌린다. 이 OS에 코드 페이지가 없으면 건너뛴다.</summary>
    static void InFolder(int page, Action<string> action)
    {
        if (!Pages.Contains(page)) Assert.Inconclusive("Only a Windows console has a code page to change.");
        var root = Directory.CreateTempSubdirectory("proofmark-code-page-");
        try
        {
            action(root.FullName);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// dotnet 대신 부를 자식. 받은 인자와 관계없이 두 글을 UTF-8 바이트 그대로 표준 출력과 오류에 쓰고 3으로 끝난다. <paramref name="together"/>면 두 흐름에
    /// 함께 쓴다. Windows에서는 시작할 때의 코드 페이지를 during.txt에 적고, <paramref name="switching"/>이면 진짜 dotnet처럼 코드 페이지를 65001로 바꿔 쓴 뒤,
    /// 부모가 그 줄을 전달할 틈을 두고 되돌린다.
    /// </summary>
    static string Child(string root, string stdout, string stderr, bool together = false, bool switching = false)
    {
        File.WriteAllBytes(Path.Combine(root, "out.txt"), Encoding.UTF8.GetBytes(stdout));
        File.WriteAllBytes(Path.Combine(root, "err.txt"), Encoding.UTF8.GetBytes(stderr));
        if (OperatingSystem.IsWindows())
        {
            var script = Path.Combine(root, "child.cmd");
            var first = together ? "start \"\" /b cmd /d /c type out.txt" : "type out.txt";
            File.WriteAllText(script, $"""
                @echo off
                cd /d "%~dp0"
                for /f "tokens=2 delims=:." %%p in ('chcp') do set PAGE=%%p
                (echo %PAGE%)>during.txt
                {(switching ? Switch("[Text.Encoding]::UTF8") : "rem")}
                {first}
                type err.txt 1>&2
                {(switching ? "ping -n 3 127.0.0.1 >nul" : "rem")}
                {(switching ? Switch("[Text.Encoding]::GetEncoding(%PAGE%)") : "rem")}
                exit /b 3
                """.ReplaceLineEndings("\r\n") + "\r\n");
            return script;

            // chcp는 949를 드나들 때 화면을 지운다. dotnet은 지우지 않는 Console.OutputEncoding으로 바꾸므로 그것을 쓴다.
            static string Switch(string encoding) => $"powershell -NoProfile -Command \"[Console]::OutputEncoding = {encoding}\" >nul 2>&1";
        }

        var shell = Path.Combine(root, "child.sh");
        File.WriteAllText(shell, $"#!/bin/sh\ncd \"$(dirname \"$0\")\"\ncat out.txt{(together ? " &" : "")}\ncat err.txt 1>&2\nwait\nexit 3\n");
        File.SetUnixFileMode(shell, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return shell;
    }

    /// <summary>코드 페이지가 <paramref name="page"/>인 콘솔에서 CLI를 돌린다. <paramref name="dotnet"/>이 있으면 CLI가 dotnet 대신 그것을 부른다. 표준 오류는 BOM 없는 올바른 UTF-8이어야 한다.</summary>
    static ConsoleRun Cli(string root, int page, string? dotnet, Dictionary<string, string?> environment, params string[] args)
    {
        var run = InConsole(root, page, "dotnet", ["exec", Dll, .. args], new(environment)
        {
            [SessionVariable] = null,
            [ResultsVariable] = null,
            ["DOTNET_HOST_PATH"] = dotnet,
            [RunnerVariable] = Runner,
        });
        Assert.IsLessThan(0, run.Stderr.AsSpan().IndexOf((byte[])[0xEF, 0xBB, 0xBF]), "The standard error has a BOM.\n" + Shown(run.Stderr));
        return run;
    }

    sealed record ConsoleRun(int ExitCode, byte[] Stdout, byte[] Stderr, int PageAfter);

    /// <summary>
    /// Windows에서는 새 콘솔의 코드 페이지를 바꾼 뒤 그 안에서 명령을 돌리고, 끝난 뒤의 코드 페이지를 읽는다. 다른 OS에서는 그대로 돌린다.
    /// </summary>
    static ConsoleRun InConsole(string root, int page, string fileName, string[] args, Dictionary<string, string?>? environment = null)
    {
        if (!OperatingSystem.IsWindows())
        {
            var plain = ProcessBytes(fileName, args, environment);
            return new(plain.ExitCode, plain.Stdout, plain.Stderr, page);
        }

        var script = Path.Combine(root, "console.cmd");
        File.WriteAllText(script, """
            @echo off
            chcp %PROOFMARK_TEST_PAGE% >nul || exit /b 97
            call "%PROOFMARK_TEST_COMMAND%" %*
            set PROOFMARK_TEST_EXIT=%errorlevel%
            chcp >"%~dp0page.txt"
            exit /b %PROOFMARK_TEST_EXIT%
            """.ReplaceLineEndings("\r\n") + "\r\n");
        var run = ProcessBytes(script, args, new Dictionary<string, string?>(environment ?? [])
        {
            ["PROOFMARK_TEST_PAGE"] = page.ToString(CultureInfo.InvariantCulture),
            ["PROOFMARK_TEST_COMMAND"] = fileName,
        }, ownConsole: true);
        Assert.AreNotEqual(97, run.ExitCode, $"Precondition: this machine has code page {page}.");
        return new(run.ExitCode, run.Stdout, run.Stderr, PageIn(Path.Combine(root, "page.txt")));
    }

    static string[] LinesOf(byte[] stderr) => Encoding.UTF8.GetString(stderr).ReplaceLineEndings("\n").Split('\n');

    /// <summary>줄마다 견주어 처음 달라진 줄을 보인다.</summary>
    static void AssertLines(List<string> expected, List<string> actual, int page, [CallerArgumentExpression(nameof(expected))] string stream = "")
    {
        for (var i = 0; i < Math.Min(expected.Count, actual.Count); i++)
            Assert.AreEqual(expected[i], actual[i], $"[{page}] {stream} line {i} was changed on the way.");
        Assert.HasCount(expected.Count, actual, $"[{page}] {stream}: a line was lost, cut or added.");
    }

    static string Shown(byte[] bytes) => Encoding.UTF8.GetString(bytes);
}

/// <summary>이 프로세스가 붙은 Windows 콘솔의 화면 버퍼. 자식이 물려받는 표준 출력과 오류를 그 화면으로 돌린다.</summary>
internal sealed class ConsoleScreen : IDisposable
{
    const ushort TrailingHalf = 0x0200;

    readonly SafeFileHandle console;

    ConsoleScreen(SafeFileHandle console) => this.console = console;

    public static uint CodePage => GetConsoleOutputCP();

    /// <summary>화면을 열고 이 프로세스의 표준 출력과 오류로 정한다. 이미 만들어진 Console.Out은 그대로다. 새 콘솔의 기본 버퍼(9001줄)면 줄이 넘쳐 사라지지 않는다.</summary>
    public static ConsoleScreen TakeOver()
    {
        var console = CreateFile("CONOUT$", 0xC0000000, 3, 0, 3, 0, 0);
        Check(!console.IsInvalid, "CreateFile");
        Check(SetHandleInformation(console, 1, 1), "SetHandleInformation");
        Check(SetStdHandle(-11, console) && SetStdHandle(-12, console), "SetStdHandle");
        return new(console);
    }

    public void Dispose() => console.Dispose();

    static void Check(bool done, string call)
    {
        var error = Marshal.GetLastPInvokeError();
        if (!done) throw new Win32Exception(error, $"{call} failed with {error}.");
    }

    /// <summary>커서가 있는 줄까지의 글. 두 칸을 차지하는 글자는 한 번만 센다.</summary>
    public string Read()
    {
        Check(GetConsoleScreenBufferInfo(console, out var info), "GetConsoleScreenBufferInfo");
        var text = new StringBuilder();
        for (short y = 0; y <= info.Cursor.Y; y++)
        {
            var cells = new Cell[info.Size.X];
            var row = new Box(0, y, (short)(info.Size.X - 1), y);
            Check(ReadConsoleOutput(console, cells, new(info.Size.X, 1), default, ref row), "ReadConsoleOutput");
            foreach (var cell in cells)
                if ((cell.Attributes & TrailingHalf) == 0) text.Append(cell.Character);
            text.Append('\n');
        }

        return text.ToString();
    }

    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Point(short X, short Y);

    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Box(short Left, short Top, short Right, short Bottom);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    readonly record struct Cell(char Character, ushort Attributes);

    [StructLayout(LayoutKind.Sequential)]
    readonly record struct BufferInfo(Point Size, Point Cursor, ushort Attributes, Box Window, Point MaximumWindow);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);

    [DllImport("kernel32.dll")]
    static extern uint GetConsoleOutputCP();

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetStdHandle(int which, SafeFileHandle handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetHandleInformation(SafeFileHandle handle, uint mask, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetConsoleScreenBufferInfo(SafeFileHandle console, out BufferInfo info);

    [DllImport("kernel32.dll", EntryPoint = "ReadConsoleOutputW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ReadConsoleOutput(SafeFileHandle console, [Out] Cell[] cells, Point size, Point at, ref Box region);
}
