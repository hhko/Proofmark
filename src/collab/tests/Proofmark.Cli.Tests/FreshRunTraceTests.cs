using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 틀린 코드에서 프로세스가 죽거나 끊겨도 사용자의 컴퓨터에는 그 흔적이 남지 않는다(#246): Windows의 응용 프로그램 이벤트 로그, Linux의 시스템 로그와 코어 덤프, 임시 폴더.
/// 사용자의 제품은 죽은 적이 없으므로, 그런 기록이 쌓이면 진짜로 죽은 것을 찾을 때 거기에 묻힌다.
/// 읽지 못한 것을 "없다"로 보지 않는다: 판정이 끝난 뒤 아무 대비 없이 죽는 프로세스 하나를 띄우고, 그 기록이 보여야 센다. 앞서 죽은 것의 늦은 기록도 그때는 와 있다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>앱의 코드를 부른 프로세스의 번호나 앱의 표식이 든 기록만 이 앱의 것이다. 같은 때 다른 프로그램이 남긴 것은 세지 않는다.</item>
/// <item>죽는 property의 판정은 묻지 않는다(<see cref="FreshRunDeadlyTests"/>). 틀린 코드에서 죽는 자리에 닿은 것만 확인한다.</item>
/// <item>.NET이 프로세스마다 임시 폴더에 여는 진단용 소켓도 <see cref="FreshRuns.Judge"/>가 받은 폴더 밖에 만든 파일이다(Linux, macOS).</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
[CICondition(ConditionMode.Include, IgnoreMessage = OnlyInCiTests.Reason)]
public sealed class FreshRunTraceTests
{
    const string Answer = "Assert.AreEqual(x + x, Numbers.Twice(x));";

    /// <summary>틀린 코드에서 죽는 자리에 닿았다고 수첩에 적는다.</summary>
    const string Reached = $"if {Wrong} Notes.Write(\"wrong\");";

    /// <summary>죽으면서 남기는 글의 자리. 시험마다 다른 표식으로 바꾼다.</summary>
    const string Sign = "SIGN";

    static readonly Dictionary<string, string> Deaths = new(StringComparer.Ordinal)
    {
        ["debug assertion"] = Check($"{Reached} System.Diagnostics.Debug.Assert(Numbers.Twice(x) == x + x, \"{Sign}\"); {Answer}"),
        ["assertion on another thread"] = Check($"{Reached} var other = new System.Threading.Thread(() => Assert.AreEqual(x + x, Numbers.Twice(x), \"{Sign}\")); other.Start(); other.Join(); {Answer}"),
        ["endless recursion"] = "static int Down(int from) => Numbers.Twice(1) == 2 ? 0 : 1 + Down(from + 1); " + Check($"{Reached} Assert.AreEqual(0, Down(0)); {Answer}"),
        ["fail fast"] = Check($"{Reached} if {Wrong} Environment.FailFast(\"{Sign}\"); {Answer}"),
    };

    public static IEnumerable<string> Names => Deaths.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    [OSCondition(OperatingSystems.Windows | OperatingSystems.Linux)]
    public void Wrong_code_that_ends_the_process_leaves_no_record(string death)
    {
        OnlyOnGitHub();
        var sign = NewSign();
        using var app = Of(("a dies", Deaths[death].Replace(Sign, sign, StringComparison.Ordinal)));
        var records = new Records();

        app.Judge();

        Assert.Contains("wrong", app.Noted, "Precondition: the app met the wrong code.");
        var processes = ProcessesOf(app);
        var left = records.AfterOneMore().Where(one => one.Contains(sign, StringComparison.Ordinal) || IsAbout(one, processes)).ToList();
        Assert.IsEmpty(left, "The computer recorded the processes that ran the wrong code:\n" + string.Join("\n", left.Select(one => one.Length > 400 ? one[..400] + "…" : one)));
    }

    /// <summary>위의 시험이 보는 자리가 맞는지: 대비 없이 죽은 프로세스는 이 컴퓨터에 적히고, 우리는 그것을 읽는다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows | OperatingSystems.Linux)]
    public void A_process_that_dies_unprepared_is_recorded()
    {
        OnlyOnGitHub();
        _ = new Records().AfterOneMore();
    }

    /// <summary>끊긴 프로세스는 제가 연 것을 치울 틈이 없다. 답을 적고 바로 끝내는 프로세스도 그럴 수 있다.</summary>
    [TestMethod]
    [DataRow("", DisplayName = "ends")]
    [DataRow($"while {Wrong} {{ }}", DisplayName = "never ends")]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    public void Wrong_code_leaves_no_file_in_the_temporary_folder(string more)
    {
        using var app = Of(("a judged", Check($"{Reached} {more} {Answer}")));
        var before = Temporary();
        Assert.Contains(file => IsAbout(file, [Environment.ProcessId]), before, "Precondition: a file in the temporary folder tells its process.");

        app.Judge();

        Assert.Contains("wrong", app.Noted, "Precondition: the app met the wrong code.");
        var processes = ProcessesOf(app);
        Assert.IsEmpty(Temporary().Except(before).Where(file => IsAbout(file, processes)));

        static string[] Temporary() => [.. Directory.EnumerateFileSystemEntries(Path.GetTempPath()).Select(file => Path.GetFileName(file))];
    }

    /// <summary>일부러 죽인 프로세스가 컴퓨터의 로그에 남는다. 개발자가 CI라고 알리고 돌려도 그 컴퓨터에는 남기지 않는다.</summary>
    static void OnlyOnGitHub()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") Assert.Inconclusive("Runs only on the computers of GitHub: it makes a process die and leaves a record in the logs of the computer.");
    }

    static string NewSign() => $"proofmark-trace-{Guid.NewGuid():N}";

    static List<int> ProcessesOf(FreshApp app) => [.. Directory.EnumerateFiles(app.Notes).Select(file => int.Parse(Path.GetFileName(file).Split(',')[1], CultureInfo.InvariantCulture)).Distinct()];

    /// <summary>프로세스 하나의 번호가 낱말로 있다. Windows의 오류 보고는 번호를 16진수로 적는다.</summary>
    static bool IsAbout(string record, IEnumerable<int> processes) =>
        processes.Any(one => Regex.IsMatch(record, string.Create(CultureInfo.InvariantCulture, $@"\b(?:{one}|0x0*{one:x})\b"), RegexOptions.IgnoreCase));

    /// <summary>만든 때부터 이 컴퓨터가 적은 것. 기록마다 글 하나이고, 적은 프로세스의 번호를 앞에 둔다. 읽지 못하면 던진다.</summary>
    sealed class Records
    {
        /// <summary>죽은 프로세스가 적히기를 기다리는 한도. 값은 가설이다.</summary>
        static readonly TimeSpan Late = TimeSpan.FromMinutes(1);

        /// <summary>Linux에서 코어 덤프를 모으는 폴더. 어느 것을 쓰는지는 배포판이 정한다. 파일 이름에 프로세스 번호가 있다.</summary>
        static readonly string[] Dumped = ["/var/lib/systemd/coredump", "/var/lib/apport/coredump"];

        /// <summary>제 번호를 말하고, 떨어진 Debug.Assert로 끝나는 프로그램. 이 죽음은 여기서 읽는 자리마다 기록을 남긴다.</summary>
        static readonly Lazy<byte[]> Dying = new(() =>
        {
            var compilation = Sample.Compilation([("/repo/Dies.cs", """
                System.Console.WriteLine(System.Environment.ProcessId);
                System.Diagnostics.Debug.Fail(args[0]);
                """)], "dies");
            foreach (var tree in compilation.SyntaxTrees) compilation = compilation.ReplaceSyntaxTree(tree, CSharpSyntaxTree.ParseText(tree.GetText(), Sample.ParseOptions.WithPreprocessorSymbols("DEBUG"), tree.FilePath));
            using var image = new MemoryStream();
            var emitted = compilation.WithOptions(compilation.Options.WithOutputKind(OutputKind.ConsoleApplication)).Emit(image);
            Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
            return image.ToArray();
        });

        readonly string last = OperatingSystem.IsWindows() ? Events("*", "/c:1", "/rd:true").Select(one => In(one, "EventRecordID")).First() : Field(Journal("-n", "1").First(), "__CURSOR");

        readonly HashSet<string> dumps = [.. Dumps()];

        /// <summary>대비 없이 죽는 프로세스를 하나 더 띄우고, 그것이 자리마다 적힐 때까지 기다린 뒤 읽는다.</summary>
        public IReadOnlyList<string> AfterOneMore()
        {
            var sign = NewSign();
            var dead = Die(sign);
            var clock = Stopwatch.StartNew();
            while (true)
            {
                List<string> log = [.. Log()], dumped = [.. Dumps().Where(file => !dumps.Contains(file))];
                // Linux에서는 .NET이 남긴 글 말고도 시스템이 적은 줄과 덤프까지 보여야 한다.
                if (log.Any(one => one.Contains(sign, StringComparison.Ordinal))
                    && (OperatingSystem.IsWindows() || (log.Any(one => IsAbout(one, [dead]) && !one.Contains(sign, StringComparison.Ordinal)) && dumped.Any(file => IsAbout(file, [dead])))))
                    return [.. log.Concat(dumped)];
                Assert.IsLessThan(Late, clock.Elapsed, $"This computer did not record process {dead}, which died unprepared, so an empty record means nothing. It recorded:\n{string.Join("\n", log.Concat(dumped))}");
                Thread.Sleep(200);
            }
        }

        static int Die(string sign)
        {
            var folder = Harness.NewDirectory();
            try
            {
                var program = Path.Combine(folder.FullName, "dies.dll");
                File.WriteAllBytes(program, Dying.Value);
                File.WriteAllText(Path.ChangeExtension(program, ".runtimeconfig.json"), """{ "runtimeOptions": { "framework": { "name": "Microsoft.NETCore.App", "version": "11.0.0" } } }""");
                var (exitCode, stdout, stderr) = Harness.Process("dotnet", ["exec", program, sign]);
                Assert.AreNotEqual(0, exitCode, "Precondition: the process died.\n" + stderr);
                return int.Parse(Encoding.UTF8.GetString(stdout), CultureInfo.InvariantCulture);
            }
            finally
            {
                Harness.Delete(folder);
            }
        }

        IEnumerable<string> Log() => OperatingSystem.IsWindows()
            ? Events($"*[System[EventRecordID>{last}]]").Select(one => $"{one.Descendants().First(at => at.Name.LocalName == "Provider").Attribute("Name")?.Value}[{one.Descendants().First(at => at.Name.LocalName == "Execution").Attribute("ProcessID")?.Value}] {In(one, "EventID")}: {In(one, "EventData")}")
            : Journal("--after-cursor=" + last).Select(one => $"{Field(one, "SYSLOG_IDENTIFIER")}[{Field(one, "_PID")}]: {Field(one, "MESSAGE")}");

        static IEnumerable<string> Dumps() => Dumped.Where(Directory.Exists).SelectMany(Directory.EnumerateFiles);

        static IReadOnlyList<XElement> Events(string query, params IEnumerable<string> more) =>
            [.. XElement.Parse(Encoding.Unicode.GetString(Read("wevtutil", ["qe", "Application", "/q:" + query, "/f:xml", "/e:Events", "/uni:true", .. more])).TrimStart('\uFEFF')).Elements()];

        static string In(XElement record, string name) => string.Join(" ", record.Descendants().Where(at => at.Name.LocalName == name).SelectMany(at => at.DescendantNodes().OfType<XText>()).Select(text => text.Value));

        static IReadOnlyList<JsonElement> Journal(params IEnumerable<string> more) =>
            [.. Encoding.UTF8.GetString(Read("journalctl", ["--quiet", "--no-pager", "--all", "--output=json", .. more])).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonElement.Parse(line))];

        /// <summary>글로 적을 수 없는 바이트가 있으면 바이트마다의 수로 온다.</summary>
        static string Field(JsonElement record, string name) => !record.TryGetProperty(name, out var value) ? ""
            : value.ValueKind == JsonValueKind.Array ? Encoding.UTF8.GetString([.. value.EnumerateArray().Select(one => one.GetByte())]) : value.ToString();

        static byte[] Read(string program, IEnumerable<string> arguments)
        {
            var (exitCode, stdout, stderr) = Harness.Process(program, arguments);
            Assert.AreEqual(0, exitCode, $"The records of this computer cannot be read.\n{stderr}");
            return stdout;
        }
    }
}
