using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Speed = Proofmark.Benchmarks.Speed;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #352: 판정 시간을 재는 장비(src/collab/benchmarks/speed)의 기록과 견주기. 몇 달 뒤에 기록만 보고, 느려진 것이 우리 코드 때문인지 기계나 .NET 때문인지 가리고, 그때의 코드를 다시 잴 수 있어야 한다.
/// 재는 일은 하지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed partial class SpeedRecordTests
{
    const string First = "1111111111111111111111111111111111111111", Second = "2222222222222222222222222222222222222222";

    DirectoryInfo folder = null!;

    [TestInitialize]
    public void MakeFolder() => folder = Directory.CreateTempSubdirectory("proofmark-speed-");

    [TestCleanup]
    public void DeleteFolder() => Speed.Folders.Delete(folder.FullName);

    [TestMethod]
    public void A_record_reads_back_as_it_was_written()
    {
        var record = Sample() with
        {
            Times = [Row("main", "installed", 100.5, 90, 120.5) with { PeakMemoryBytes = null, Wrong = [new("App.Tests.A", "failed", "proven", 2)] }, Row("dotnet", "test", 10, 9, 11), Row("fast", "installed", 1, 2, 3) with { AnsweredMilliseconds = [1, null, 3] }],
            Left = [new("p100", "main installed", new Dictionary<string, int> { ["MSBuild"] = 1 }, null), new("p100", "main dotnet", new Dictionary<string, int> { ["MSBuild"] = 1 }, 2_000_000)],
            Commands = [Command("main", First), Command("old", Second) with { ExamplesPerProperty = null }],
        };
        var culture = CultureInfo.CurrentCulture;
        string json;
        try
        {
            // 소수점을 쉼표로 쓰는 언어에서도 같은 글자다.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            json = record.Json();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        var read = Speed.Record.Of(Speed.Saved.Read("x.json", json));

        Assert.AreEqual(json, read.Json());
        CollectionAssert.AreEqual((double?[])[100.5, 90, 120.5], read.Times[0].AnsweredMilliseconds.ToArray());
        CollectionAssert.AreEqual((double[])[101.5, 91, 121.5], read.Times[0].EndedMilliseconds.ToArray());
        CollectionAssert.AreEqual((double?[])[1, null, 3], read.Times[2].AnsweredMilliseconds.ToArray());
        Assert.IsNull(read.Times[0].PeakMemoryBytes);
        Assert.AreEqual(2, read.WrongVerdicts);
        StringAssert.Contains(json, "\"answeredMilliseconds\": [100.5, 90, 120.5],\n      \"endedMilliseconds\": [101.5, 91, 121.5],\n");
        // 답이 나온 때가 없으면 0도 빈칸도 아닌 "none"이다.
        StringAssert.Contains(json, "\"answeredMilliseconds\": [\"none\", \"none\", \"none\"],\n      \"endedMilliseconds\": [10, 9, 11],\n");
        StringAssert.Contains(json, "\"answeredMilliseconds\": [1, \"none\", 3],\n");
        StringAssert.Contains(json, "\"peakMemoryBytes\": \"unknown\",\n");
        // 읽지 못한 메모리와 모르는 입력의 수는 0이 아니다.
        CollectionAssert.AreEqual((long?[])[null, 2_000_000], read.Left.Select(l => l.RestedMemoryBytes).ToArray());
        CollectionAssert.AreEqual((int?[])[100, null], read.Commands.Select(c => c.ExamplesPerProperty).ToArray());
        StringAssert.Contains(json, "\"restedMemoryBytes\": \"unknown\"\n");
        StringAssert.Contains(json, "\"examplesPerProperty\": \"unknown\",\n");
        StringAssert.EndsWith(json, "}\n");
        Assert.IsFalse(json.Contains('\r'));
        // 가운뎃값과 범위는 잰 값에서 셈하는 것이라 적지 않는다.
        Assert.IsFalse(Regex.IsMatch(json, "\"(median|min|max)\"", RegexOptions.IgnoreCase));
    }

    /// <summary>앞의 형식의 메모리는 나눠 쓰는 몫을 겹쳐 센 것이었고, 입력의 수가 없었다. 없는 값을 짐작해 채우지 않고 읽지 않는다.</summary>
    [TestMethod]
    public void A_record_of_an_older_format_is_not_read() =>
        Assert.AreEqual("x.json has format 2, and this tool reads format 3", Assert.ThrowsExactly<Speed.NotComparableException>(() => Speed.Record.Of(Speed.Saved.Read("x.json", "{\"format\": 2}"))).Message);

    /// <summary>부름마다 두 시간과 종료 코드가 모두 있어야 한다. 하나를 빠뜨린 기록은 다른 부름의 값과 짝을 지어 읽힌다.</summary>
    [TestMethod]
    public void A_record_with_a_missing_time_is_not_read()
    {
        foreach (var broken in (Speed.Times[])[Row("main", "installed", 1, 2) with { AnsweredMilliseconds = [1] }, Row("main", "installed", 1, 2) with { EndedMilliseconds = [2] }, Row("main", "installed", 1, 2) with { ExitCodes = [0] }])
            Assert.AreEqual("record.json does not have an answer time, an end time and an exit code for every call",
                Assert.ThrowsExactly<Speed.NotComparableException>(() => Speed.Record.Of(Saved(Sample() with { Times = [broken] }))).Message);
    }

    [TestMethod]
    [DataRow("not JSON")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("{\"format\": 3}")]
    [DataRow("{\"format\": 3, \"format\": 3}")]
    public void A_file_that_is_not_a_record_is_not_read(string text) =>
        StringAssert.StartsWith(Assert.ThrowsExactly<Speed.NotComparableException>(() => Speed.Record.Of(Speed.Saved.Read("x.json", text))).Message, "x.json is not a record of this tool");

    /// <summary>다른 실행의 기록과 견주려면 같아야 하는 칸 모두(#352): 형식, 정의, 앱의 해시, OS와 그 판, 아키텍처, CPU 이름, 코어 수, SDK, 런타임, 앱의 패키지. 부르는 방법은 아래에서 따로 본다.</summary>
    static readonly string[] Needed =
    [
        "format", "definition", "apps.p100.hash", "machine.os", "machine.osVersion", "machine.osBuild", "machine.osArchitecture", "machine.processArchitecture", "machine.cpu", "machine.physicalCores", "machine.logicalCores",
        "dotnet.sdk", "dotnet.sdkCommit", "dotnet.runtime", "dotnet.runtimeCommit", "dotnet.host", "dotnet.rid", "apps.p100.packages.MSTest.TestFramework",
    ];

    /// <summary>실행마다 다른 것이 당연해 알리지도 않는 칸.</summary>
    static readonly string[] Free =
    [
        "measured.start", "measured.end", "measured.order", "reason", "machine.freeMemoryBytes", "machine.cpuBusyPercent", "machine.gitHub.run", "times",
        "commands.main.commit", "commands.main.committed", "commands.main.describe", "commands.main.packages", "commands.main.sdk", "commands.main.configuration", "commands.main.examplesPerProperty",
        "commands.main.calls.installed.program", "commands.main.calls.installed.arguments", "commands.main.calls.dotnet.program", "commands.main.calls.dotnet.arguments",
    ];

    /// <summary>
    /// 칸을 하나씩 바꾼다. 같아야 하는 칸이면 견주지 않고 그 칸의 이름과 두 값, 다시 재는 명령을 댄다. 나머지는 견주되 알린다. 알리지도 않는 것은 다른 것이 당연한 칸뿐이다. 기록에 칸을 더하면 셋 가운데
    /// 어디에 드는지 여기서 정하게 된다.
    /// </summary>
    [TestMethod]
    public void Every_field_that_differs_stops_the_comparison_or_is_told()
    {
        var original = Saved(Sample());
        HashSet<string> refused = [], told = [], silent = [];
        foreach (var at in Values(original.Fields, []))
        {
            var fields = (JsonObject)original.Fields.DeepClone();
            Change(fields, at);
            Speed.Saved changed = new("after.json", fields);
            var path = original.Leaves.Keys.Single(p => original[p] != changed[p]);
            var difference = $"({original[path]}, then {changed[path]})";
            try
            {
                var text = Speed.Comparison.Of(new(original), new(changed));
                (text.Contains($"note: {path} differs {difference}\n", StringComparison.Ordinal) ? told : silent).Add(path);
            }
            catch (Speed.NotComparableException problem)
            {
                Assert.AreEqual($"not compared, because these fields differ: {path} {difference}. To compare the code, measure the commits together in one run:\n"
                    + $"  dotnet run -c Release --project src/collab/benchmarks/speed -- run --command main={First} --apps p100 --calls installed,dotnet", problem.Message);
                refused.Add(path);
            }
        }

        CollectionAssert.AreEquivalent(Needed, refused.ToArray());
        CollectionAssert.AreEquivalent(Free, silent.ToArray());
        CollectionAssert.IsSubsetOf((string[])["tool", "machine.antivirus", "machine.powerPlan", "machine.language", "machine.memoryBytes", "machine.gitHub.imageVersion", "dotnet.settings.System.GC.Server", "dotnet.environment.DOTNET_NOLOGO", "measured.rounds", "measured.console", "measured.memory", "measured.restSeconds"], told.ToArray());
    }

    [TestMethod]
    public void All_fields_that_differ_are_named_together()
    {
        var before = Sample();
        var after = before with { Machine = before.Machine with { Cpu = "Other CPU", LogicalCores = null }, Dotnet = before.Dotnet with { Sdk = "11.0.101" }, Commands = [Command("main", Second)] };

        NotCompared(before, after, "dotnet.sdk (11.0.100, then 11.0.101); machine.cpu (Some CPU, then Other CPU); machine.logicalCores (4, then unknown). "
            + $"To compare the code, measure the commits together in one run:\n  dotnet run -c Release --project src/collab/benchmarks/speed -- run --command main={First} --command main2={Second} --apps p100");
    }

    /// <summary>둘 다 모르는 것은 같은 것이 아니다.</summary>
    [TestMethod]
    public void A_condition_that_is_not_known_is_never_the_same()
    {
        var record = Sample() with { Machine = Sample().Machine with { Cpu = "unknown" } };

        NotCompared(record, Later(record), "machine.cpu (unknown in both). ");
    }

    /// <summary>같아야 하는 칸을 재는 곳에서 읽지 못하면, 거기서 만든 기록은 어떤 기록과도 견줄 수 없다. 재는 곳은 Windows와 GitHub의 Ubuntu(x64)다.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows | OperatingSystems.Linux)]
    public void The_machine_facts_that_must_match_are_known_where_times_are_measured()
    {
        if (!OperatingSystem.IsWindows() && (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" || RuntimeInformation.OSArchitecture != Architecture.X64)) Assert.Inconclusive("Records are made on Windows and on the x64 Linux of GitHub.");
        var saved = Saved(Sample() with { Machine = Speed.Machine.Here(folder.FullName) });

        string[] facts = [.. Needed.Where(path => path.StartsWith("machine.", StringComparison.Ordinal)), "machine.memoryBytes", "machine.freeMemoryBytes", "machine.cpuBusyPercent", "machine.fileSystem", "machine.virtualization"];
        Assert.IsEmpty(facts.Where(path => saved[path] is "unknown" or "missing").ToArray(), saved.Fields["machine"]!.ToJsonString());
    }

    /// <summary>부르는 방법이 다르면 켜지는 시간이 다르다. 함께 있는 방법끼리만 견준다.</summary>
    [TestMethod]
    public void Only_the_same_calling_method_is_compared()
    {
        var both = Sample();
        var installed = both with { Times = [.. both.Times.Where(t => t.Call != "dotnet")] };
        var dotnet = both with { Times = [.. both.Times.Where(t => t.Call != "installed")] };

        NotCompared(installed, dotnet, "calls (installed, then dotnet). ");
        var text = Compare(both, installed);
        StringAssert.Contains(text, "note: only one record has these calls: dotnet\n");
        StringAssert.Contains(text, "p100 again installed answer 100 [90.0-120] 100 [90.0-120] 1.00 cannot tell a difference (the ranges overlap)\n");
        Assert.IsFalse(text.Contains("p100 again dotnet", StringComparison.Ordinal), text);
        NotCompared(both, both with { Apps = [both.Apps[0] with { Name = "p500" }] }, "apps (p100, then p500). ");
    }

    /// <summary>코드가 느려졌는지는 한 실행 안의 두 열로만 말한다. 범위가 겹치면 말하지 않는다.</summary>
    [TestMethod]
    public void In_one_run_a_difference_is_told_only_when_the_ranges_are_apart()
    {
        var record = Sample() with
        {
            Commands = [Command("main", First), Command("fast", Second)],
            Times = [Row("main", "installed", 100, 90, 120), Row("fast", "installed", 10, 9, 12), Row("main", "dotnet", 50, 40, 60), Row("fast", "dotnet", 55, 45, 70), Row("fast", "direct", 1, 1, 1)],
        };

        Assert.AreEqual("\nmain and fast, measured in turns in this run\napp situation call until main fast main / fast\n"
            + "p100 again installed answer 100 [90.0-120] 10.0 [9.0-12.0] 10.00 fast answers sooner\n"
            + "p100 again installed end 101 [91.0-121] 11.0 [10.0-13.0] 9.18 fast is faster\n"
            + "p100 again dotnet answer 50.0 [40.0-60.0] 55.0 [45.0-70.0] 0.91 cannot tell a difference (the ranges overlap)\n"
            + "p100 again dotnet end 51.0 [41.0-61.0] 56.0 [46.0-71.0] 0.91 cannot tell a difference (the ranges overlap)\n", Flat(Speed.Comparison.Within(record)));
        Assert.AreEqual("", Speed.Comparison.Within(Sample()));
    }

    /// <summary>
    /// 몇 배 빠른지는 끝난 때로 말한다(flow.verdict-speed). 답을 먼저 보이고 보통 테스트를 이어서 돌리는 명령(Q682)은 답이 빨라도 늦게 끝날 수 있다. 답을 한 번이라도 내지 못한 것은 남은 값으로 셈하지 않는다. 그때는 끝난 때로도
    /// 견주지 않는다. 답을 못 내고 바로 죽은 명령은 언제나 일찍 끝난다.
    /// </summary>
    [TestMethod]
    public void The_end_says_how_fast_a_command_is_and_the_answer_stands_above()
    {
        var late = Row("fast", "installed", 10, 9, 12) with { EndedMilliseconds = [300, 290, 310] };
        var record = Sample() with { Commands = [Command("main", First), Command("fast", Second)], Times = [Row("dotnet", "test", 10, 9, 11), Row("main", "installed", 100, 90, 120), late] };

        var text = Flat(Speed.Text.Of(record));
        StringAssert.Contains(text, "\napp situation until dotnet test main installed fast installed\np100 again answer no report 100 [90.0-120] 10.0 [9.0-12.0]\np100 again end 10.0 [9.0-11.0] 101 [91.0-121] 300 [290-310]\n");
        StringAssert.EndsWith(text, "p100 again installed answer 100 [90.0-120] 10.0 [9.0-12.0] 10.00 fast answers sooner\np100 again installed end 101 [91.0-121] 300 [290-310] 0.34 fast is slower\n");

        text = Flat(Speed.Text.Of(record with { Times = [.. record.Times.Take(2), late with { AnsweredMilliseconds = [10, null, 12], EndedMilliseconds = [11, 3, 13] }] }));
        StringAssert.Contains(text, "\np100 again answer no report 100 [90.0-120] no report in 1 of 3\n");
        StringAssert.EndsWith(text, "\np100 again installed answer 100 [90.0-120] no report in 1 of 3 - cannot compare, because a call gave no report\n"
            + "p100 again installed end 101 [91.0-121] 11.0 [3.0-13.0] - cannot compare, because a call gave no report\n");
    }

    /// <summary>
    /// 판정이 하나라도 틀린 명령은 빨라도 실패다. 다른 상황에서 틀렸어도 그렇다. 새 판정을 끈 채로 잰 명령은 아무것도 증명하지 않는데, 그것은 틀린 판정으로 세지 않는다. 몇 배인지 말하는 줄마다 그 말이 붙는다.
    /// </summary>
    [TestMethod]
    public void A_command_that_is_wrong_or_proves_nothing_is_never_called_just_fast()
    {
        IReadOnlyList<Speed.Difference> wrong = [new("App.Tests.A", "proven", "failed", 1)];
        var undo = Row("fast", "installed", 10, 9, 12) with { Situation = "undo" };
        var right = Sample() with { Commands = [Command("main", First), Command("fast", Second)], Times = [Row("main", "installed", 100, 90, 120), Row("fast", "installed", 10, 9, 12), undo] };

        Claims(right, "");
        Claims(right with { Times = [.. right.Times.Take(2), undo with { Wrong = wrong }] }, ", but not every verdict was right");
        Claims(right with { Times = [.. right.Times.Take(2), undo with { UnlikeReference = wrong }] }, ", but not every verdict was right");
        Claims(right with { Notes = [Speed.Judge.ProvesNothing("fast installed") + "why"] }, ", but it proves nothing");
        // 견주는 앞의 것(main)이 증명하지 않는 것은 새 명령의 흠이 아니다.
        Claims(right with { Notes = [Speed.Judge.ProvesNothing("main installed") + "why"] }, "");

        static void Claims(Speed.Record record, string but) =>
            StringAssert.EndsWith(Flat(Speed.Comparison.Within(record)), $" 10.00 fast answers sooner{but}\np100 again installed end 101 [91.0-121] 11.0 [10.0-13.0] 9.18 fast is faster{but}\n");
    }

    /// <summary>아무 일도 하지 않는 부름은 리포트를 내지 않는다. 답의 줄은 없고 끝난 때만 있다.</summary>
    [TestMethod]
    public void A_call_that_does_no_work_has_only_an_end()
    {
        Speed.Times Start(string command) => Row(command, "installed", 5, 4, 6) with { Situation = "start", AnsweredMilliseconds = [null, null, null] };
        var record = Sample() with { Commands = [Command("main", First), Command("fast", Second)], Times = [Start("main"), Start("fast")] };

        var text = Flat(Speed.Text.Of(record));
        StringAssert.Contains(text, "\napp situation until main installed fast installed\np100 start end 6.0 [5.0-7.0] 6.0 [5.0-7.0]\n");
        StringAssert.EndsWith(text, "\napp situation call until main fast main / fast\np100 start installed end 6.0 [5.0-7.0] 6.0 [5.0-7.0] 1.00 cannot tell a difference (the ranges overlap)\n");
        // 아무 일도 하지 않는 부름이 짧은 것을 명령이 빠르다고 말하지 않는다.
        StringAssert.EndsWith(Flat(Speed.Text.Of(record with { Times = [Start("main"), Start("fast") with { EndedMilliseconds = [2, 1, 3] }] })), "p100 start installed end 6.0 [5.0-7.0] 2.0 [1.0-3.0] 3.00 fast starts sooner\n");
    }

    /// <summary>출발점은 둘(main과 시제품)이고 목표는 둘 중 빠른 쪽에 견준다. 새 명령의 배수가 둘 다 나와야 한다.</summary>
    [TestMethod]
    public void A_new_command_is_compared_with_every_command_before_it()
    {
        var record = Sample() with
        {
            Commands = [Command("main", First), Command("proto", Second), Command("fast", new string('3', 40))],
            Times = [Row("main", "installed", 100, 90, 120), Row("proto", "installed", 200, 190, 210), Row("fast", "installed", 1, 1, 1)],
        };

        var text = Flat(Speed.Comparison.Within(record));
        foreach (var line in (string[])["main and proto, measured in turns in this run", "p100 again installed end 101 [91.0-121] 201 [191-211] 0.50 proto is slower",
            "main and fast, measured in turns in this run", "p100 again installed end 101 [91.0-121] 2.0 [2.0-2.0] 50.50 fast is faster",
            "proto and fast, measured in turns in this run", "p100 again installed end 201 [191-211] 2.0 [2.0-2.0] 100.50 fast is faster"]) StringAssert.Contains(text, $"\n{line}\n");
    }

    /// <summary>같은 커밋을 두 이름으로 주면 그 차이는 코드가 아니라 이 기계의 흔들림이다.</summary>
    [TestMethod]
    public void The_same_commit_under_two_names_shows_the_noise_of_the_machine()
    {
        var steady = Sample() with { Commands = [Command("a", First), Command("b", First)], Times = [Row("a", "installed", 100, 90, 120), Row("b", "installed", 101, 95, 130)] };
        var shaken = steady with { Times = [steady.Times[0], Row("b", "installed", 200, 190, 210)] };

        var text = Speed.Comparison.Within(steady);
        StringAssert.StartsWith(text, "\na and b, measured in turns in this run, are the SAME commit: any difference is the noise of this machine\n");
        Assert.IsFalse(text.Contains("came apart", StringComparison.Ordinal), text);
        StringAssert.Contains(Speed.Comparison.Within(shaken), "note: the same commit came apart in 2 of 2 rows, so this run says nothing about the code where a difference is not larger than that\n");
    }

    /// <summary>red 기록이 있을 때와 없을 때를 같은 커밋으로 번갈아 잰 것은 흔들림이 아니다. 어느 쪽에 기록이 있는지 말한다.</summary>
    [TestMethod]
    public void The_same_commit_with_and_without_red_records_is_not_noise()
    {
        var record = Sample() with { Commands = [Command("main", First), Command("recorded", First) with { RedRecords = true }], Times = [Row("main", "installed", 100, 90, 120), Row("recorded", "installed", 200, 190, 210)] };

        var text = Flat(Speed.Text.Of(record));

        StringAssert.Contains(text, "\nmain and recorded, measured in turns in this run, are the same commit, but only recorded has a red record for every property\n");
        StringAssert.Contains(text, ", 100 inputs per property, with a red record for every property\n");
        StringAssert.Contains(text, "recorded is slower");
        foreach (var noise in (string[])["SAME commit", "came apart"]) Assert.IsFalse(text.Contains(noise, StringComparison.Ordinal), text);
    }

    /// <summary>칸이 생기기 전의 기록은 그대로 읽히고, red 기록 없이 잰 기록의 글자는 달라지지 않는다. 다른 실행끼리는 기록이 있는 쪽과 없는 쪽을 견주지 않는다.</summary>
    [TestMethod]
    public void Only_a_command_with_red_records_has_that_field()
    {
        var with = Sample() with { Commands = [Command("main", First) with { RedRecords = true }] };

        Assert.IsFalse(Sample().Json().Contains("redRecords", StringComparison.Ordinal));
        Assert.IsFalse(Speed.Record.Of(Saved(Sample())).Commands[0].RedRecords);
        Assert.IsTrue(Speed.Record.Of(Saved(with)).Commands[0].RedRecords);
        var text = Compare(Sample(), Later(with));
        StringAssert.Contains(text, "note: one record was measured with red records and the other without, so no command is compared\n");
        Assert.IsFalse(text.Contains(" before and ", StringComparison.Ordinal), text);
    }

    /// <summary>다시 재라고 권하는 명령을 그대로 부르면 같은 것을 다시 잰다. 같은 커밋이라도 red 기록이 있는 것과 없는 것은 따로 재고, 기록을 만들 수 없는 앱은 권하지 않는다.</summary>
    [TestMethod]
    public void The_suggested_command_keeps_the_red_records()
    {
        var weak = Sample().Apps[0] with { Name = "weak" };
        var before = Sample() with { Apps = [.. Sample().Apps, weak], Commands = [Command("main", First), Command("recorded", First) with { RedRecords = true }] };
        var after = Sample() with { Apps = [.. Sample().Apps, weak], Commands = [Command("recorded", Second) with { RedRecords = true }] };

        StringAssert.Contains(Compare(before, Later(after)), $" -- run --command main={First} --command recorded={First} --command recorded3={Second} --red recorded --red recorded3 --apps p100 --calls ");
        StringAssert.Contains(Compare(before with { Commands = [before.Commands[0]] }, Later(before with { Commands = [Command("main", Second)] })), $" -- run --command main={First} --command main2={Second} --apps p100,weak --calls ");
    }

    /// <summary>
    /// 다른 실행의 기록 둘은 조건이 모두 같아도 다른 기계일 수 있다. 범위가 떨어져 있어도 어느 쪽이 빠른지 말하지 않고, 한 실행에서 다시 재는 명령을 알린다. 두 실행에 같은 커밋이 있으면 그 차이는 코드의 것이 아니다.
    /// </summary>
    [TestMethod]
    public void Two_runs_never_decide_if_the_code_got_slower()
    {
        var text = Compare(Sample(), Sample() with { Commands = [Command("main", First), Command("fast", Second)], Times = [Row("dotnet", "test", 20, 19, 21), Row("main", "installed", 200, 190, 220), Row("fast", "installed", 1, 1, 1)] });

        StringAssert.Contains(text, "note: these are two runs, so a difference can also come from the machine. To say how many times faster or slower the code is, measure the commits together in one run:\n"
            + $" dotnet run -c Release --project src/collab/benchmarks/speed -- run --command main={First} --command fast={Second} --apps p100 --calls installed,dotnet\n");
        StringAssert.Contains(text, "\nmain (111111111111) before and main (111111111111) after, are the SAME commit: any difference is the machine or .NET, not the code\n");
        StringAssert.Contains(text, "p100 again installed answer 100 [90.0-120] 200 [190-220] 0.50 the ranges are apart, but these can be two machines\n");
        StringAssert.Contains(text, "\nmain (111111111111) before and fast (222222222222) after\n");
        StringAssert.Contains(text, "p100 again installed answer 100 [90.0-120] 1.0 [1.0-1.0] 100.00 the ranges are apart, but these can be two machines\n");
        StringAssert.Contains(text, "\ndotnet test alone, without the command\n");
        StringAssert.Contains(text, "p100 again test end 10.0 [9.0-11.0] 20.0 [19.0-21.0] 0.50 the ranges are apart, but these can be two machines\n");
        foreach (var claim in (string[])["is faster", "is slower", " sooner", " later"]) Assert.IsFalse(text.Contains(claim, StringComparison.Ordinal), text);
    }

    /// <summary>두 커밋을 번갈아 잰 기록이 있으면 그것마다(재는 OS는 둘이다) 말하고, 다른 실행의 것끼리는 견주지 않는다.</summary>
    [TestMethod]
    public void Commits_measured_in_one_run_are_compared_there()
    {
        var both = Sample() with { Commands = [Command("main", First), Command("fast", Second)], Times = [Row("main", "installed", 100, 90, 120), Row("fast", "installed", 10, 9, 12)] };
        var windows = both with { Machine = both.Machine with { Os = "windows" } };
        Speed.Side Side(string name, Speed.Record record, string commit) => new(Speed.Saved.Read(name, record.Json()), commit);

        var pairs = Speed.Comparison.Pairs([Side("ubuntu.json", both, First), Side("windows.json", windows, First), Side("older.json", Sample(), First)], [Side("ubuntu.json", both, Second), Side("windows.json", windows, Second)]);

        CollectionAssert.AreEqual((string[])["ubuntu.json", "windows.json"], pairs.Select(p => p.Before.Saved.Name).ToArray());
        Assert.AreEqual("ubuntu.json: measured 2026-12-31T00:00:00Z, because: the first baseline\nwrong verdicts: 0\n\nmain and fast, measured in turns in this run\napp situation call until main fast main / fast\n"
            + "p100 again installed answer 100 [90.0-120] 10.0 [9.0-12.0] 10.00 fast answers sooner\np100 again installed end 101 [91.0-121] 11.0 [10.0-13.0] 9.18 fast is faster\n", Flat(Speed.Comparison.Of(pairs[0].Before, pairs[0].After)));
        // 함께 잰 기록이 없고 어느 기록인지도 정해지지 않으면 파일을 대게 한다.
        var unclear = Assert.ThrowsExactly<Speed.UsageException>(() => Speed.Comparison.Pairs([Side("ubuntu.json", both, First), Side("older.json", Sample(), First)], [Side("later.json", Later(both), Second)]));
        Assert.AreEqual($"2 records measured {First}, name one of the files: ubuntu.json, older.json", unclear.Message);
    }

    /// <summary>답만 본 앱은 시간의 표에도 견주기에도 나오지 않지만, 틀린 답은 맨 앞에 나온다.</summary>
    [TestMethod]
    public void An_app_without_times_shows_only_its_wrong_answers()
    {
        var unlike = Row("main", "installed") with { App = "plain", Wrong = [new("(exit code)", "1, because a plain test fails", "0", 5)] };
        var left = new Dictionary<string, int> { ["MSBuild"] = 1 };
        var record = Sample() with { Apps = [.. Sample().Apps, Sample().Apps[0] with { Name = "plain", PlainTests = 5, Timed = false }], Times = [.. Sample().Times, unlike], Left = [new("p100", "main installed", left, 210_400_000), new("plain", "main installed", left, null), new("plain", "main dotnet", left.Take(0).ToDictionary(), 0)] };

        var text = Flat(Speed.Text.Of(record));
        StringAssert.StartsWith(text, "WRONG VERDICTS: 5\n main installed differs from the expected verdicts: 5\n plain again (exit code): expected 1, because a plain test fails, got 0 (5 times)\n");
        StringAssert.Contains(text, "\np100: 100 properties and 0 plain tests\nplain: 100 properties and 5 plain tests, not timed, only its answers were checked\n");
        Assert.IsFalse(text.Contains("\nplain again", StringComparison.Ordinal), text);
        // 끝난 뒤의 CPU 시간도 재지 않았으므로 0이라고 하지 않는다. 남은 것이 없는 것과 세지 않은 것은 다른 말이다.
        StringAssert.Contains(text, "\nleft running after p100: main installed: 1 MSBuild; memory after 60 seconds of rest: 210 MB; CPU time of these programs after the end: 0 ms (median)\n"
            + "left running after plain: main installed: 1 MSBuild; memory after 60 seconds of rest: unknown MB\nleft running after plain: main dotnet: nothing\n");
        Assert.IsFalse(text.Contains("not counted", StringComparison.Ordinal), text);
        StringAssert.Contains(Speed.Text.Of(record with { Left = [] }), "\nleft running after p100: not counted\nleft running after plain: not counted\n");
        Assert.IsFalse(Compare(record, Later(record)).Contains("\nplain again", StringComparison.Ordinal));
        // 시간을 잰 앱이 하나도 없으면 빈 표를 보이지 않고, 재지 않았다고 말한다.
        text = Speed.Text.Of(record with { Commands = [Command("main", First), Command("fast", Second)], Times = [unlike, unlike with { Command = "fast" }] });
        Assert.IsFalse(text.Contains("time in ms", StringComparison.Ordinal), text);
        StringAssert.EndsWith(text, "\nmain and fast, measured in turns in this run\nnothing was timed, so there is nothing to compare\n");
    }

    /// <summary>표는 메모리를 무엇으로 셌는지와 명령마다 property 하나에 도는 입력의 수를 말한다. 수가 다른 두 명령의 시간은 같은 일의 시간이 아니므로 그렇게 말한다.</summary>
    [TestMethod]
    public void The_text_says_what_memory_is_and_how_many_inputs_run()
    {
        var fewer = Command("fast", Second) with { ExamplesPerProperty = 10 };
        var record = Sample() with { Commands = [Command("main", First), fewer], Times = [Row("main", "installed", 100, 90, 120) with { PeakMemoryBytes = 1_234_000_000 }, Row("fast", "installed", 10, 9, 12) with { PeakMemoryBytes = null }] };

        var text = Flat(Speed.Text.Of(record));
        StringAssert.Contains(text, "\nlargest memory in MB (private commit), of a round that is not timed\napp situation main installed fast installed\np100 again 1234 unknown\n");
        foreach (var line in (string[])["Proofmark 0.0.0-alpha.0.155, 100 inputs per property\n", "Proofmark 0.0.0-alpha.0.155, 10 inputs per property\n"]) StringAssert.Contains(text, line);
        const string Uneven = "note: main runs 100 inputs per property and fast runs 10 inputs per property, so these times do not compare the same work\n";
        StringAssert.EndsWith(text, Uneven);
        StringAssert.Contains(Speed.Text.Of(record with { Commands = [Command("main", First), fewer with { ExamplesPerProperty = null }] }), "fast runs unknown inputs per property");
        Assert.IsFalse(Speed.Text.Of(record with { Commands = [Command("main", First), Command("fast", Second)] }).Contains("the same work", StringComparison.Ordinal));
        StringAssert.Contains(Compare(Sample(), Later(Sample()) with { Commands = [fewer with { Name = "main" }] }), "note: main runs 100 inputs per property and main runs 10 inputs per property");
    }

    /// <summary>입력의 수는 재는 엔진의 파일에서 읽는다. 엔진이 없거나 그 상수가 없는 파일이면 모른다.</summary>
    [TestMethod]
    public void The_number_of_inputs_is_read_from_the_engine()
    {
        Assert.AreEqual(PropertyOptions.DefaultExamples, Speed.Command.Examples(typeof(PropertyOptions).Assembly.Location));
        Assert.IsNull(Speed.Command.Examples(typeof(Speed.Command).Assembly.Location));
        Assert.IsNull(Speed.Command.Examples(Path.Combine(folder.FullName, "Proofmark.dll")));
    }

    /// <summary>파일로 쓰고 읽어도 그대로이고, 틀린 판정이 있으면 보거나 견주어도 1로 끝난다.</summary>
    [TestMethod]
    public void Records_are_shown_and_compared_by_the_command()
    {
        var saved = Save("record.json", Sample());
        var wrong = Save("wrong.json", Sample() with { Times = [Row("dotnet", "test", 10, 9, 11), Row("main", "installed", 1, 1, 1) with { Wrong = [new("App.Tests.A", "failed", "proven", 3)] }] });

        var shown = Call("show", saved);
        Assert.AreEqual(0, shown.Code);
        StringAssert.StartsWith(shown.Output, "record.json: measured 2026-12-31T00:00:00Z, because: the first baseline\nwrong verdicts: 0\n");
        StringAssert.Contains(Flat(shown.Output), "\napp situation until dotnet test main installed main dotnet\np100 again answer no report 100 [90.0-120] 50.0 [40.0-60.0]\np100 again end 10.0 [9.0-11.0] 101 [91.0-121] 51.0 [41.0-61.0]\n");
        Assert.AreEqual(1, Call("show", wrong).Code);
        Assert.AreEqual(0, Call("compare", saved, saved).Code);
        var compared = Call("compare", saved, wrong);
        Assert.AreEqual(1, compared.Code);
        StringAssert.StartsWith(compared.Output, "before: wrong verdicts: 0\nafter: WRONG VERDICTS: 3\n  main installed differs from the expected verdicts: 3\n    p100 again App.Tests.A: expected failed, got proven (3 times)\n");
        var other = Call("compare", saved, Save("other.json", Sample() with { Machine = Sample().Machine with { Cpu = "Other CPU" } }));
        Assert.AreEqual(2, other.Code);
        StringAssert.Contains(other.Error, "machine.cpu (Some CPU, then Other CPU)");
        Assert.AreEqual(64, Call("compare", saved, Path.Combine(folder.FullName, "missing.json")).Code);
    }

    /// <summary>기록은 공개 저장소에 둔다.</summary>
    [TestMethod]
    public void A_record_shows_neither_the_user_nor_the_computer()
    {
        var (home, temp) = (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
        var personal = Speed.Personal.Here(folder.FullName);
        var environment = Speed.Surroundings.Recorded(new Dictionary<string, string?>
        {
            ["DOTNET_ROOT"] = Path.Combine(home, "sdk"), ["NUGET_HTTP_CACHE_PATH"] = Path.Combine(temp, "http"), ["COMPlus_TieredPGO"] = "0", ["TESTINGPLATFORM_TELEMETRY_OPTOUT"] = "1",
            ["NUGET_AUTH_TOKEN"] = "abc", ["DOTNET_INSTALL_FEED"] = "https://name:abc@feed.example", ["PATH"] = home, ["HOME"] = home, ["MSBUILDDEBUGPATH"] = home,
        }, personal);

        Assert.AreEqual(Path.Combine("<home>", "sdk"), environment["DOTNET_ROOT"]);
        Assert.AreEqual(Path.Combine("<temp>", "http"), environment["NUGET_HTTP_CACHE_PATH"]);
        Assert.AreEqual(("0", "1", "<hidden>", "<address>"), (environment["COMPlus_TieredPGO"], environment["TESTINGPLATFORM_TELEMETRY_OPTOUT"], environment["NUGET_AUTH_TOKEN"], environment["DOTNET_INSTALL_FEED"]));
        // 홈 밖의 폴더에는 회사나 일의 이름이 들 수 있다. 누구에게나 같은 설치 폴더만 그대로 적는다.
        foreach (var (value, shown) in ((string, string)[])
        [
            (@"D:\Acme\sdk", "<folder>"), ("D:/Acme/sdk", "<folder>"), ("/opt/acme/sdk", "<folder>"), (@"\\acme\share", "<folder>"), ("a.dll;/srv/acme/b.dll", "<folder>"), ($"{home};/srv/acme", "<folder>"), ("-bl:/srv/acme/log", "<folder>"),
            (@"C:\Program Files\dotnet", @"C:\Program Files\dotnet"), ("/usr/share/dotnet/", "/usr/share/dotnet/"), ("/usr/share/dotnet/acme", "<folder>"), ("1", "1"), ("Major", "Major"), (home, "<home>"), ("bin/log", "bin/log"),
        ])
            Assert.AreEqual(shown, Speed.Surroundings.Recorded(new Dictionary<string, string?> { ["DOTNET_X"] = value }, personal)["DOTNET_X"], value);

        // 이 장비가 스스로 준 것도 적는다. 자리마다 다른 값은 이 컴퓨터의 경로가 아니라 자리를 가리키는 글자다.
        Assert.AreEqual(("<command>/nuget", "<place>", "<place>/tmp"), (environment["NUGET_PACKAGES"], environment["MSBUILDNODEHANDSHAKESALT"], environment["TMP"]));
        Assert.IsFalse(environment.Keys.Any(name => name is "PATH" or "HOME" or "MSBUILDDEBUGPATH"), string.Join(' ', environment.Keys));

        Speed.Source source = new("main", folder.FullName, folder.FullName, null, false);
        Speed.Command command = new("main", folder.FullName, source, [new("Proofmark.Cli", "1.0.0", "ab")], "11.0.100",
            [new("installed", Path.Combine(folder.FullName, "tool", "proofmark")), new("direct", "dotnet", Path.Combine(folder.FullName, "tool", "Proofmark.Cli.dll"))]);
        var record = Sample() with { Machine = Speed.Machine.Here(folder.FullName), Dotnet = Sample().Dotnet with { Environment = environment }, Commands = [command.Measured("test", personal, red: false)] };
        var json = record.Json();

        StringAssert.Contains(json, "\"program\": \"<work>/tool/proofmark\",\n");
        StringAssert.Contains(json, "\"arguments\": [\"<work>/tool/Proofmark.Cli.dll\", \"test\"]\n");
        Assert.IsEmpty(personal.Found(json), json);
        // Linux의 임시 폴더는 /tmp라, 이 장비가 적은 <place>/tmp의 뒷부분과 글자가 같다.
        foreach (var place in (string[])[home, temp, home.Replace(@"\", @"\\"), temp.Replace(@"\", @"\\")]) Assert.IsFalse(Regex.IsMatch(json, "(?<!<place>)" + Regex.Escape(place), RegexOptions.IgnoreCase), json);
        foreach (var name in (string[])[Environment.MachineName, Environment.UserName]) Assert.IsFalse(Regex.IsMatch(json, $@"(?<!\w){Regex.Escape(name)}(?!\w)", RegexOptions.IgnoreCase), json);
    }

    [TestMethod]
    [DataRow(@"C:\Users\kim\AppData\Local\Temp\x", @"<temp>\x")]
    [DataRow("C:/Users/Kim/.nuget;C:/Users/Kim", "<home>/.nuget;<home>")]
    [DataRow(@"C:\Users\kimberly\x", @"C:\Users\kimberly\x")]
    [DataRow(@"D:\kim\cache on KIM-PC", @"D:\<user>\cache on <computer>")]
    [DataRow("kim이 정했다", "<user>이 정했다")]
    [DataRow("skim kim_1 kimono", "skim kim_1 kimono")]
    public void Folders_and_names_are_written_as_what_they_are(string text, string shown)
    {
        Speed.Personal personal = new([(@"C:\Users\kim", "<home>"), (@"C:\Users\kim\AppData\Local\Temp", "<temp>")], [("KIM-PC", "<computer>"), ("kim", "<user>")]);

        Assert.AreEqual(shown, personal.Hide(text));
        // 기록 전체를 한 번 더 볼 때도 같은 것을 찾는다. JSON에서는 \가 둘이다.
        Assert.AreEqual(text == shown, personal.Found(text.Replace(@"\", @"\\")).Count == 0);
        Assert.IsEmpty(personal.Found(shown.Replace(@"\", @"\\")));
    }

    /// <summary>Linux의 임시 폴더는 /tmp라, 이 장비가 자리마다 두는 tmp 폴더와 이름이 같다.</summary>
    [TestMethod]
    [DataRow("/tmp/pmspeed1/main/tool", "<work>/main/tool")]
    [DataRow("<place>/tmp", "<place>/tmp")]
    [DataRow("<work>/main/tmp /usr/tmp", "<work>/main/tmp /usr/tmp")]
    [DataRow("a=/tmp;file:///tmp/b", "a=<temp>;file://<temp>/b")]
    [DataRow("/home/kim/x /home/kimberly", "<home>/x /home/kimberly")]
    public void Folders_of_linux_are_written_as_what_they_are(string text, string shown)
    {
        Speed.Personal personal = new([("/home/kim", "<home>"), ("/tmp", "<temp>"), ("/tmp/pmspeed1", "<work>")], []);

        Assert.AreEqual(shown, personal.Hide(text));
        Assert.AreEqual(text == shown, personal.Found(text).Count == 0);
        Assert.IsEmpty(personal.Found(shown));
    }

    /// <summary>커밋 id가 그 코드를 가리키지 않으면 몇 달 뒤에 다시 만들 수 없다.</summary>
    [TestMethod]
    public void Code_that_no_commit_names_is_not_recorded()
    {
        Write(Speed.Source.Tool, "<Project />");
        Write(Speed.Source.Engine, "<Project />");
        Assert.AreEqual("x is not in a git repository, so no commit names its code", Unrecordable());

        Git("init", "--quiet");
        var commit = Commit("first");
        Assert.IsNull(Unrecordable());
        Assert.AreEqual(commit, Measured().Commit);
        // 새로 쓴 기록은 코드가 아니다. 기록을 하나 남겼다고 다음 기록을 막지 않는다.
        Write("src/collab/benchmarks/baselines/new.json", "{}");
        Assert.IsNull(Unrecordable());

        Write("new.cs", "// 아직 커밋하지 않은 파일");
        Assert.AreEqual("x has changes that are not committed, so its commit does not name its code", Unrecordable());
        // 고친 코드에 HEAD를 적으면, HEAD 그대로인 코드와 견줄 때 "같은 커밋"이라고 하게 된다.
        Assert.AreEqual(("unknown", "unknown", "unknown", 0), (Measured().Commit, Measured().Committed, Measured().Describe, Measured().Tags.Count));
        var file = Path.Combine(folder.FullName, "record.json");
        var run = Call("run", "--command", "x=" + folder.FullName, "--record", file, "--reason", "the first baseline");
        Assert.AreEqual(65, run.Code);
        StringAssert.Contains(run.Error, "not recorded: x has changes that are not committed, so its commit does not name its code");
        Assert.IsFalse(File.Exists(file));

        // 이 저장소가 무시하는 폴더에 둔 사본. git은 바깥 저장소의 커밋을 답하지만 그것은 사본의 커밋이 아니다.
        Write(".gitignore", "copy/\n");
        Commit("second");
        foreach (var project in (string[])[Speed.Source.Tool, Speed.Source.Engine]) Write("copy/" + project, "<Project />");
        Assert.IsNull(Unrecordable());
        Assert.AreEqual("y is not in a git repository, so no commit names its code", Speed.Source.Of("y", Path.Combine(folder.FullName, "copy")).Unrecordable);

        Git("clone", "--quiet", "--depth", "1", "--no-local", folder.FullName, "shallow");
        StringAssert.StartsWith(Speed.Source.Of("x", Path.Combine(folder.FullName, "shallow")).Unrecordable, "x comes from a shallow clone");

        string? Unrecordable() => Speed.Source.Of("x", folder.FullName).Unrecordable;
        Speed.MeasuredCommand Measured() => new Speed.Command("x", folder.FullName, Speed.Source.Of("x", folder.FullName), [], "11.0.100", []).Measured("test", new([], []), red: false);
    }

    /// <summary>까닭이 없는 기록과 있는 파일을 덮는 기록은 재기 전에 거절한다.</summary>
    [TestMethod]
    public void A_record_needs_a_reason_and_a_new_file()
    {
        Write(Speed.Source.Tool, "<Project />");
        Write(Speed.Source.Engine, "<Project />");
        var existing = Save("existing.json", Sample());
        string[] run = ["run", "--command", "x=" + folder.FullName];

        Expect("--record needs --reason", "--record", Path.Combine(folder.FullName, "new.json"));
        Expect("--record needs --reason", "--record", Path.Combine(folder.FullName, "new.json"), "--reason", " ");
        Expect("--reason is kept only in a record", "--reason", "the first baseline");
        Expect("there is already a file existing.json", "--record", existing, "--reason", "the first baseline");
        Expect("--reason contains <home>", "--record", Path.Combine(folder.FullName, "new.json"), "--reason", $"{Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)} was slow");
        Expect("--red takes the name of a --command, not 'y'", "--red", "y");
        Expect("--red needs apps where a red of every property can be recorded (p100, p500, p1000, p2000, p100-shared, p500-shared, p100-groups, p500-groups, p100-one, p500-one), not weak", "--red", "x", "--apps", "p100,weak");
        Expect("--red and --reference do not go together", "--red", "x", "--reference", "x", "--apps", "p100");
        // 고침은 저마다 한 번만 잰다. 재지 않는 회가 둘을 쓴다.
        Expect("--rounds takes at most 8 with edit,", "--rounds", "9");
        Expect("--rounds takes at most 8 with edit-test,", "--rounds", "9", "--situations", "edit-test");
        Expect("--record needs --reason", "--record", Path.Combine(folder.FullName, "new.json"), "--rounds", "8");
        Expect("--record needs --reason", "--record", Path.Combine(folder.FullName, "new.json"), "--rounds", "9", "--situations", "again");

        void Expect(string message, params string[] more)
        {
            var result = Call([.. run, .. more]);
            Assert.AreEqual(64, result.Code, result.Error);
            StringAssert.Contains(result.Error, message);
        }
    }

    /// <summary>장비로 재지 못하는 시제품도 같은 글자의 앱에서 재게 한다. 있는 폴더는 건드리지 않는다.</summary>
    [TestMethod]
    public void An_app_is_written_to_a_new_folder()
    {
        var place = Path.Combine(folder.FullName, "here");

        var result = Call("write", "p100-shared", place);

        Assert.AreEqual(0, result.Code, result.Error);
        var app = Speed.Apps.All["p100-shared"]();
        StringAssert.Contains(result.Output, app.Hash);
        foreach (var (file, text) in app.Files) Assert.AreEqual(text, File.ReadAllText(Path.Combine(place, "app", file)));
        Assert.HasCount(app.Files.Count, Directory.GetFiles(place, "*", SearchOption.AllDirectories));
        Assert.AreEqual(64, Call("write", "p100-shared", place).Code);
        Assert.AreEqual(64, Call("write", "p3", place + "2").Code);
    }

    /// <summary>tag는 잰 뒤에 붙을 수도 옮겨질 수도 있다. 기록에 적힌 글자가 아니라 지금 git이 가리키는 커밋으로 찾는다.</summary>
    [TestMethod]
    public void A_tag_and_a_commit_id_find_the_same_record()
    {
        Git("init", "--quiet");
        var one = Commit("first");
        var two = Commit("second");
        var records = folder.CreateSubdirectory("records");
        File.WriteAllText(Path.Combine(records.FullName, "one.json"), (Sample() with { Commands = [Command("main", one) with { Tags = ["moved"] }] }).Json());
        File.WriteAllText(Path.Combine(records.FullName, "two.json"), (Sample() with { Commands = [Command("other", First), Command("main", two)] }).Json());
        // 기록한 뒤에 붙인 tag.
        Git("tag", "later", one);
        Git("tag", "-a", "-m", "a tag with its own object", "annotated", one);
        Git("tag", "moved", two);

        foreach (var name in (string[])[one, one[..10], "later", "annotated"]) Assert.AreEqual("one.json", Find(name));
        foreach (var name in (string[])[two, "moved"]) Assert.AreEqual("two.json", Find(name));
        Assert.AreEqual(two, Speed.Records.Find("moved", records.FullName, folder.FullName).Single().Commit);
        StringAssert.Contains(Assert.ThrowsExactly<Speed.NotComparableException>(() => Find(Commit("third"))).Message, "no record in ");
        Assert.ThrowsExactly<Speed.UsageException>(() => Find("no-such-tag"));

        string Find(string name) => Speed.Records.Find(name, records.FullName, folder.FullName).Single().Saved.Name;
    }

    /// <summary>한 기록에 명령이 여럿이면, 커밋으로 고른 것만 견준다.</summary>
    [TestMethod]
    public void A_commit_picks_its_command_in_a_record()
    {
        var both = Sample() with { Commands = [Command("main", First), Command("fast", Second)], Times = [Row("dotnet", "test", 10, 9, 11), Row("main", "installed", 100, 90, 120), Row("fast", "installed", 10, 9, 12)] };

        var text = Flat(Speed.Comparison.Of(new(Saved(both), First), new(Saved(Later(both)), Second)));

        StringAssert.Contains(text, "\nmain (111111111111) before and fast (222222222222) after\n");
        Assert.HasCount(1, text.Split('\n').Where(line => line.Contains(" before and ", StringComparison.Ordinal)).ToArray());
        StringAssert.Contains(text, "p100 again installed answer 100 [90.0-120] 10.0 [9.0-12.0] 10.00 ");
    }

    [TestMethod]
    public void The_sdk_the_runtime_and_the_packages_are_read_from_dotnet()
    {
        const string Info = """
            .NET SDK:
             Version:           11.0.100
             Commit:            297acf930f
             MSBuild version:   18.12.2-1.26529.118+297acf930

             OS Name:     ubuntu
             OS Version:  24.04
             RID:         linux-x64
             Base Path:   /dotnet/sdk/11.0.100

            Host:
              Version:      12.0.0-preview.1
              Architecture: x64

            .NET runtimes installed:
              Microsoft.AspNetCore.App 11.0.3 [/dotnet/shared/Microsoft.AspNetCore.App]
              Microsoft.NETCore.App 10.0.9 [/dotnet/shared/Microsoft.NETCore.App]
              Microsoft.NETCore.App 11.0.0-rc.1 [/dotnet/shared/Microsoft.NETCore.App]
              Microsoft.NETCore.App 11.0.2 [/dotnet/shared/Microsoft.NETCore.App]
              Microsoft.NETCore.App 11.0.10 [/dotnet/shared/Microsoft.NETCore.App]
              Microsoft.NETCore.App 12.0.0-preview.1 [/dotnet/shared/Microsoft.NETCore.App]

            """;
        Dictionary<string, string> none = [];
        var config = """{"runtimeOptions": {"tfm": "net11.0", "framework": {"name": "Microsoft.NETCore.App", "version": "11.0.0"}, "configProperties": {"System.GC.Server": true, "Some.Name": "text"}}}""";

        // Windows의 출력은 줄 끝이 CR LF다.
        foreach (var info in (string[])[Info, Info.Replace("\n", "\r\n")])
        {
            var dotnet = Speed.Dotnet.Read(info, config, file => "commit of " + file.Replace('\\', '/'), none);

            Assert.AreEqual(("11.0.100", "commit of /dotnet/sdk/11.0.100/.version", "linux-x64"), (dotnet.Sdk, dotnet.SdkCommit, dotnet.Rid));
            Assert.AreEqual(("11.0.10", "commit of /dotnet/shared/Microsoft.NETCore.App/11.0.10/.version", "12.0.0-preview.1"), (dotnet.Runtime, dotnet.RuntimeCommit, dotnet.Host));
            Assert.AreEqual(("true", "default", "text"), (dotnet.Settings["System.GC.Server"], dotnet.Settings["System.Runtime.TieredPGO"], dotnet.Settings["Some.Name"]));
        }

        var nothing = Speed.Dotnet.Read("", config, _ => null, none);
        Assert.AreEqual(("unknown", "unknown", "unknown", "unknown", "unknown", "unknown"), (nothing.Sdk, nothing.SdkCommit, nothing.Runtime, nothing.RuntimeCommit, nothing.Host, nothing.Rid));
        var packages = Speed.Dotnet.Packages("""{"libraries": {"MSTest.TestFramework/4.5.3": {"type": "package"}, "App/1.0.0": {"type": "project"}, "Mono.Cecil/0.11.6": {"type": "package"}}}""");
        Assert.AreEqual("MSTest.TestFramework 4.5.3, Mono.Cecil 0.11.6", string.Join(", ", packages.Select(p => $"{p.Key} {p.Value}")));
    }

    /// <summary>값이 있는 자리 모두. 이름 없는 것들의 목록은 한 칸이므로 첫 값만 고르고, 이름은 바꾸면 다른 것이 되므로 뺀다.</summary>
    static IEnumerable<object[]> Values(JsonNode? node, object[] at) => node switch
    {
        JsonObject fields => fields.Where(field => field.Key != "name").SelectMany(field => Values(field.Value, [.. at, field.Key])),
        JsonArray list when list.All(item => item is JsonObject named && named.ContainsKey("name")) => list.SelectMany((item, i) => Values(item, [.. at, i])),
        JsonArray list => list.SelectMany((item, i) => Values(item, [.. at, i])).Take(1),
        _ => [at],
    };

    static void Change(JsonNode root, object[] at)
    {
        var parent = at[..^1].Aggregate(root, (node, step) => step is int i ? node[i]! : node[(string)step]!);
        var old = at[^1] is int index ? parent[index]! : parent[(string)at[^1]]!;
        JsonNode changed = old.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.Number => old.GetValue<double>() + 1,
            System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False => !old.GetValue<bool>(),
            _ => old + "x",
        };
        if (at[^1] is int place) parent[place] = changed;
        else parent[(string)at[^1]] = changed;
    }

    /// <summary>같은 것을 같은 조건으로 잰 다른 실행의 기록.</summary>
    static Speed.Record Later(Speed.Record record) => record with { Measured = record.Measured with { Start = "2027-01-01T00:00:00Z" } };

    static string Compare(Speed.Record before, Speed.Record after) => Flat(Speed.Comparison.Of(new(Saved(before)), new(Saved(after))));

    static void NotCompared(Speed.Record before, Speed.Record after, string fields) =>
        StringAssert.StartsWith(Assert.ThrowsExactly<Speed.NotComparableException>(() => Compare(before, after)).Message, "not compared, because these fields differ: " + fields);

    /// <summary>표의 칸을 맞추는 빈칸을 하나로 줄인 글.</summary>
    static string Flat(string text) => Spaces().Replace(text, " ").Replace(" \n", "\n");

    [GeneratedRegex(" {2,}")]
    private static partial Regex Spaces();

    static Speed.Saved Saved(Speed.Record record) => Speed.Saved.Read("record.json", record.Json());

    string Save(string name, Speed.Record record) => Write(name, record.Json());

    string Write(string name, string text)
    {
        var file = Path.Combine(folder.FullName, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    static (int Code, string Output, string Error) Call(params string[] args)
    {
        var (output, error) = (Console.Out, Console.Error);
        using StringWriter said = new(), complained = new();
        Console.SetOut(said);
        Console.SetError(complained);
        try
        {
            return (Speed.Program.Main(args), said.ToString(), complained.ToString());
        }
        finally
        {
            Console.SetOut(output);
            Console.SetError(error);
        }
    }

    string Commit(string message)
    {
        Git("add", "--all");
        Git("commit", "--quiet", "--allow-empty", "-m", message);
        return Git("rev-parse", "HEAD");
    }

    /// <summary>시험이 만든 저장소에서만 도는 git. 이 컴퓨터의 git 설정과 hook이 물려준 저장소를 쓰지 않는다.</summary>
    string Git(params string[] arguments)
    {
        ProcessStartInfo start = new("git", ["-c", "user.name=test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false", "-c", "tag.gpgsign=false", "-c", "core.hooksPath=/dev/null", .. arguments])
        {
            WorkingDirectory = folder.FullName, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var name in start.Environment.Keys.Where(name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray()) start.Environment.Remove(name);
        using var git = Process.Start(start)!;
        var error = git.StandardError.ReadToEndAsync();
        var output = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        Assert.AreEqual(0, git.ExitCode, error.Result);
        return output.Trim();
    }

    /// <summary>명령은 답을 내고 1ms 뒤에 끝난다. dotnet test에는 답이 없고 끝난 때만 있다.</summary>
    static Speed.Times Row(string command, string call, params double[] values)
    {
        var answers = command != "dotnet";
        return new("p100", "again", command, call, [.. values.Select(value => answers ? value : (double?)null)], [.. values.Select(value => answers ? value + 1 : value)], [.. values.Select(_ => 0)], [.. values.Select(_ => 0.0)], 1000, [], []);
    }

    static Speed.MeasuredCommand Command(string name, string commit) =>
        new(name, commit, "2026-12-30T00:00:00Z", [], "vpre-0.1.0-594-g1111111", [new("Proofmark.Cli", "0.0.0-alpha.0.155", "ab"), new("Proofmark", "0.0.0-alpha.0.155", "cd")], "11.0.100", "Release", 100,
            [new("installed", "<work>/main/tool/proofmark", ["test"]), new("dotnet", "dotnet", ["proofmark", "test"])]);

    static Speed.Record Sample() => new(Speed.Record.CurrentFormat, Speed.Bench.Definition,
        new("2026-12-31T00:00:00Z", "2026-12-31T01:00:00Z", 3, 1, [["dotnet test", "main installed"], ["main installed", "dotnet test"]], "shared with the tool", "none", "private commit", Speed.Bench.RestSeconds), "the first baseline", Second,
        new("ubuntu", "24.04", "6.11.0-1018-azure", "x64", "x64", "Some CPU", 2, 4, 2900, 16_000_000_000, "virtual machine (Hyper-V)", "ext4", "off", "off", "performance", "mains", "Normal", "en-US", 14_000_000_000, 3.5,
            new("ubuntu24", "20261129.29.1", "https://github.com/example/example/actions/runs/1/attempts/1")),
        new("11.0.100", Second, "11.0.0", Second, "11.0.0", "linux-x64", new Dictionary<string, string> { ["System.GC.Server"] = "default" }, new Dictionary<string, string> { ["DOTNET_NOLOGO"] = "1" }),
        [Command("main", First)], [new("p100", 100, 0, true, "aaaa", new Dictionary<string, string> { ["MSTest.TestFramework"] = "4.5.3" })],
        [Row("dotnet", "test", 10, 9, 11), Row("main", "installed", 100, 90, 120), Row("main", "dotnet", 50, 40, 60)], [], []);
}
