using System.Globalization;
using System.Reflection;

namespace Proofmark.Benchmarks.Speed;

/// <summary>
/// 판정 시간을 재는 장비의 진입점(#352, Q675). 고정한 앱(<see cref="Apps"/>)에서 proofmark test가 걸리는 시간을 재고, 그때 낸 판정이 맞는지 함께 본다.
/// 빠른데 틀린 명령을 빠르다고 말하지 않으려고, 틀린 판정이 하나라도 있으면 그 수와 이름을 맨 앞에 쓰고 1로 끝난다.
/// <list type="bullet">
/// <item><c>run --command &lt;이름&gt;=&lt;커밋 id, tag, 또는 Proofmark의 소스 폴더&gt; [--command ...] [--calls installed,dotnet,direct] [--reference &lt;이름&gt;] [--red &lt;이름&gt;] [--red ...] [--apps p100,p500,p1000,p2000,weak,mixed,plain,p100-shared,p500-shared,p100-groups,p500-groups,p100-one,p500-one]
/// [--situations start,again,edit,edit-test,edit-plain,first] [--rounds &lt;수&gt;] [--work &lt;폴더&gt;] [--record &lt;파일&gt; --reason &lt;글&gt;]</c>: 명령마다 도구를 패키지로 만들어 임시 폴더에 설치하고, dotnet test만 돌린 것과
/// 번갈아 잰다. 같은 커밋을 두 이름으로 주면 그 차이가 이 기계의 흔들림이다. 앱 mixed에는 property와 보통 테스트가 함께 있고, 앱 plain은 시간을 재지 않고 떨어지는 보통 테스트까지 답하는지만 본다. --reference는 앱이 기대하는 판정에 더해, 고른 명령의 판정과도 견준다. --red로 고른 명령들은 모든 property에 red 기록이 있는 앱에서 잰다. 기록은 그 명령의 test --record로 만든다. 같은 커밋을 다른 이름으로 함께 주면 기록이 있을 때와 없을 때를 번갈아 잰다. 표는 표준 출력에 쓴다. --record는 잰 값과 그 조건 모두를
/// 새 파일에 쓰고, --reason은 왜 이 기준을 두거나 바꾸는지다. 커밋하지 않은 고침이 있으면 커밋 id가 그 코드를 가리키지 않으므로 기록하지 않는다. 만든 것은 모두 --work(기본은 임시 폴더) 아래의 새 폴더에
/// 두고 끝나면 지운다.</item>
/// <item><c>write &lt;앱&gt; &lt;새 폴더&gt;</c>: 재는 앱을 그 폴더의 app에 글자 그대로 쓴다. 이 장비로 재지 못하는 시제품을 같은 앱에서 잴 때 쓴다. 앱은 옆의 proofmark 폴더에서 엔진(Proofmark.dll, Proofmark.Generators.dll, Proofmark.targets)을 찾으므로 거기 넣는다.</item>
/// <item><c>show &lt;기록&gt; [--records &lt;폴더&gt;]</c>: 기록을 표로 보인다. 기록은 파일이거나, 커밋 id나 tag다. 뒤의 둘은 --records(기본은 src/collab/benchmarks/baselines)에서 찾는다.</item>
/// <item><c>compare &lt;앞&gt; &lt;뒤&gt; [--records &lt;폴더&gt;]</c>: 두 커밋을 한 실행에서 번갈아 잰 기록이 있으면 그것으로 몇 배인지 말한다. 없으면 다른 실행의 기록 둘을 견주되 어느 쪽이 빠른지는 말하지 않는다. 조건이 하나라도 다르면
/// 견주지 않고, 두 커밋을 함께 다시 재는 명령을 알린다.</item>
/// </list>
/// 시간은 둘 다 프로세스를 띄우기 직전부터 잰 벽시계다. 끝난 때(end)는 프로세스가 끝난 때이고, 몇 배 빠른지는 이것으로 말한다(flow.verdict-speed). 답이 나온 때(answer)는 리포트의 JSON이 닫힌 때이고 함께 보인다.
/// 종료 코드: 0 쟀거나 견주었고 판정이 모두 맞음, 1 틀린 판정이 있음, 2 견줄 수 없거나 기록이 없음, 64 사용법 오류, 65 재거나 기록하지 못함.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            return args switch
            {
                ["write", var app, var place] => Write(app, place),
                ["run", .. var rest] => Run(Options(rest, "--command", "--calls", "--reference", "--red", "--apps", "--situations", "--rounds", "--work", "--record", "--reason")),
                ["show", var record, .. var rest] => Show(Found(record, Options(rest, "--records"))),
                ["compare", var before, var after, .. var rest] => Compare(Found(before, Options(rest, "--records")), Found(after, Options(rest, "--records"))),
                _ => throw new UsageException("give one of the commands run, show <record>, compare <before> <after>"),
            };
        }
        catch (UsageException usage)
        {
            Console.Error.WriteLine("speed: " + usage.Message + ".");
            return 64;
        }
        catch (NotComparableException problem)
        {
            Console.Error.WriteLine("speed: " + problem.Message);
            return 2;
        }
        catch (NotMeasuredException problem)
        {
            Console.Error.WriteLine("speed: " + problem.Message);
            return 65;
        }
    }

    static int Show(IReadOnlyList<Side> found)
    {
        Record[] records = [.. found.Select(side => Record.Of(side.Saved))];
        foreach (var (side, record) in found.Zip(records)) Console.Write($"{side.Saved.Name}: measured {record.Measured.Start}, because: {record.Reason}\n{Text.Of(record)}\n");
        return records.Any(r => r.WrongVerdicts > 0) ? 1 : 0;
    }

    static int Write(string name, string place)
    {
        if (!Apps.All.TryGetValue(name, out var make)) throw new UsageException($"write takes {string.Join(", ", Apps.All.Keys)}, not '{name}'");
        var folder = Path.GetFullPath(place);
        if (Directory.Exists(folder) || File.Exists(folder)) throw new UsageException($"write needs a new folder, and {Path.GetFileName(folder)} exists");
        var app = make();
        foreach (var (file, text) in app.Files)
        {
            var path = Path.Combine(folder, "app", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        Console.Write($"{name} ({app.Hash}) is in app; put the engine in {Apps.EngineFolder} next to it and run the tests in app/{App.TestFolder}\n");
        return 0;
    }

    static int Compare(IReadOnlyList<Side> befores, IReadOnlyList<Side> afters)
    {
        var pairs = Comparison.Pairs(befores, afters);
        Console.Write(string.Join('\n', pairs.Select(pair => Comparison.Of(pair.Before, pair.After))));
        return pairs.Any(pair => Record.Of(pair.Before.Saved).WrongVerdicts + Record.Of(pair.After.Saved).WrongVerdicts > 0) ? 1 : 0;
    }

    static IReadOnlyList<Side> Found(string given, ILookup<string, string> options) =>
        Records.Find(given, options["--records"].FirstOrDefault() ?? Path.Combine(Git.Root ?? Directory.GetCurrentDirectory(), Git.Records), Git.Root);

    static int Run(ILookup<string, string> options)
    {
        List<Source> sources = [.. options["--command"].Select(value => value.Split('=', 2) is [{ Length: > 0 } name, { Length: > 0 } what]
            ? name.All(char.IsAsciiLetterOrDigit) && name != Bench.Floor ? Source.Of(name, what) : throw new UsageException($"a command name has only letters and digits and is not {Bench.Floor}, unlike '{name}'")
            : throw new UsageException($"--command takes <name>=<commit, tag or folder>, not '{value}'"))];
        if (sources.Count == 0) throw new UsageException("give at least one --command <name>=<commit, tag or folder>");
        if (sources.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new UsageException($"the name {twice.Key} is given twice");
        var calls = Chosen(options, "--calls", Calls.All, Calls.Installed, Calls.Dotnet);
        var apps = Chosen(options, "--apps", [.. Apps.All.Keys]).Select(name => Apps.All[name]()).ToArray();
        var situations = Chosen(options, "--situations", Bench.Compared);
        var rounds = options["--rounds"].FirstOrDefault() is not { } text ? 5
            : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number
            : throw new UsageException($"--rounds takes a number above zero, not '{text}'");
        if (options["--situations"].Any() && situations.Contains(Bench.EditedPlain) && apps.All(app => app.PlainEdits.Count == 0)) throw new UsageException($"--situations {Bench.EditedPlain} needs an app with plain tests that is timed (mixed)");
        // 고침마다 한 번만 잰다. 본 적 있는 글의 답을 간직하는 명령은 같은 고침을 두 번째 잴 때 빠르게 나온다.
        foreach (var app in apps.Where(app => app.Timed))
            foreach (var (situation, _, edits) in Bench.EditsOf(app))
                if (situations.Contains(situation) && rounds > edits.Count - Bench.WarmUps)
                    throw new UsageException($"--rounds takes at most {edits.Count - Bench.WarmUps} with {situation}, because {app.Name} has that many edits to time and a repeated edit can be answered from a cache");
        var reference = options["--reference"].FirstOrDefault();
        if (reference is not null && !sources.Any(s => s.Name == reference)) throw new UsageException($"--reference takes the name of a --command, not '{reference}'");
        string[] reds = [.. options["--red"].Distinct()];
        if (reds.FirstOrDefault(red => !sources.Any(s => s.Name == red)) is { } stray) throw new UsageException($"--red takes the name of a --command, not '{stray}'");
        if (reds.Length > 0 && reference is not null) throw new UsageException("--red and --reference do not go together, because a command with red records gives other verdicts after a property is edited");
        if (reds.Length > 0 && apps.FirstOrDefault(app => app.Stub is null) is { } unfit) throw new UsageException($"--red needs apps where a red of every property can be recorded ({string.Join(", ", Apps.All.Where(app => app.Value().Stub is not null).Select(app => app.Key))}), not {unfit.Name}");
        var (file, reason) = Recording(options);
        if (file is not null) Refuse([.. sources.Select(s => s.Unrecordable), ToolProblem()]);

        var family = Family.Start();
        var work = Directory.CreateDirectory(Path.Combine(Path.GetFullPath(options["--work"].FirstOrDefault() ?? Path.GetTempPath()), "pmspeed" + Guid.NewGuid().ToString("N")[..8])).FullName;
        try
        {
            Isolate(work);
            List<Command> commands = [];
            foreach (var source in sources) commands.Add(Command.Install(source, Directory.CreateDirectory(Path.Combine(work, source.Name)).FullName, calls, commands, family));
            // 만드는 동안 누가 폴더를 고쳤을 수 있다.
            if (file is not null) Refuse([.. commands.Select(c => c.Source.Unrecordable)]);

            var personal = Personal.Here(work);
            List<Column> columns =
            [
                new(Bench.Floor, new("test", "dotnet"), "test", commands[0], Judges: false),
                .. commands.SelectMany(command => command.Ways.Select(way => new Column(command.Name, way, "test", command, Red: reds.Contains(command.Name)))),
            ];
            Bench bench = new(columns, work, family, rounds, situations);
            var dotnet = bench.Warm(apps[0], personal);
            var outside = Outside.Look(commands);
            Record draft = new(Record.CurrentFormat, Bench.Definition,
                new(Unknown.Time(DateTimeOffset.UtcNow), Unknown.Text, rounds, Bench.WarmUps, [.. Enumerable.Range(0, rounds).Select(round => (IReadOnlyList<string>)[.. Bench.Order(columns, round).Select(c => c.Name)])], Clock.Console, reference ?? "none", family.MemoryIs, Bench.RestSeconds),
                reason, ToolCommit ?? Unknown.Text, Machine.Here(work), dotnet, [.. commands.Select(c => c.Measured("test", personal, reds.Contains(c.Name)))], [], [], [], []);
            // 다 잰 뒤에 거절하면 잰 것을 잃으므로, 재기 전에 먼저 본다.
            if (file is not null) Refuse(Shows(personal, draft));

            foreach (var app in apps) bench.Measure(app);
            var judged = Judge.Of(bench.Readings, reference is null ? null : columns.First(c => c.Command == reference).Name);
            var record = draft with
            {
                Measured = draft.Measured with { End = Unknown.Time(DateTimeOffset.UtcNow) },
                Apps = [.. apps.Select(app => new MeasuredApp(app.Name, app.Expected.Count, app.Plain.Count, app.Timed, app.Hash, bench.Packages[app.Name]))],
                Times = bench.Times(judged),
                Left = bench.Left,
                Notes = [.. Notes(commands, apps, judged, bench, reds, [.. Outside.Look(commands).Except(outside).Select(f => f.Name)]).Select(personal.Hide)],
            };
            Console.Write(Text.Of(record));
            if (file is not null)
            {
                Refuse(Shows(personal, record));
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, record.Json());
                Console.Write($"\nrecorded in {Path.GetFileName(file)}\n");
            }

            return record.WrongVerdicts > 0 ? 1 : 0;
        }
        finally
        {
            family.End();
            Folders.Delete(work);
        }
    }

    /// <summary>기록할 파일과 까닭. 있는 파일은 덮어쓰지 않는다. 승인받은 기준일 수 있다.</summary>
    static (string? File, string Reason) Recording(ILookup<string, string> options)
    {
        var reason = options["--reason"].FirstOrDefault()?.Trim() ?? "";
        if (options["--record"].FirstOrDefault() is not { } value) return reason.Length == 0 ? (null, "") : throw new UsageException("--reason is kept only in a record, so give --record <file> too");
        if (reason.Length == 0) throw new UsageException("--record needs --reason <one sentence: why this baseline is set or changed>");
        if (Personal.Here().Found(reason) is [var name, ..]) throw new UsageException($"--reason contains {name}, and a record is public");
        var file = Path.GetFullPath(value);
        return File.Exists(file) ? throw new UsageException($"--record: there is already a file {Path.GetFileName(file)}, and a record is never overwritten") : (file, reason);
    }

    static void Refuse(IEnumerable<string?> problems)
    {
        string[] found = [.. problems.OfType<string>()];
        if (found.Length > 0) throw new NotMeasuredException($"not recorded: {string.Join("; ", found)}.");
    }

    static IEnumerable<string> Shows(Personal personal, Record record) => personal.Found(record.Json()).Select(name => $"the record would show {name}");

    /// <summary>이 장비의 코드를 커밋 id가 가리키지 않는 까닭. 장비가 다르면 같은 명령도 다르게 잴 수 있으므로, 장비도 명령과 같은 규칙을 따른다.</summary>
    static string? ToolProblem() =>
        Git.Root is not { } repository ? "this tool does not run from its repository, so no commit names its code"
        : ToolCommit is not { } commit || Git.Head(repository, "src/collab/benchmarks/speed/Program.cs") != commit ? "this tool was not built from the commit that is checked out (build it again)"
        : !Git.IsClean(repository) ? "the repository of this tool has changes that are not committed, so its commit does not name its code"
        : Directory.EnumerateFiles(Path.Combine(repository, "src", "collab", "benchmarks", "speed"), "*.cs").Any(source => File.GetLastWriteTimeUtc(source) > File.GetLastWriteTimeUtc(typeof(Program).Assembly.Location))
            ? "this tool was built before its sources were last written (build it again)"
        : null;

    /// <summary>이 장비의 커밋. 빌드가 어셈블리의 판 뒤에 적는다.</summary>
    static string? ToolCommit { get; } =
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+') is [_, var commit] ? commit : null;

    /// <summary>시간을 읽을 때 알아야 하는 것. 틀린 판정은 아니다.</summary>
    static IEnumerable<string> Notes(IReadOnlyList<Command> commands, IReadOnlyList<App> apps, Judged judged, Bench bench, IReadOnlyList<string> reds, IReadOnlyList<string> outside)
    {
        foreach (var problem in commands.Select(c => c.Source.Unrecordable).Append(ToolProblem()).OfType<string>()) yield return problem;
        foreach (var (name, repository, commit) in commands.Select(c => (c.Name, c.Source.Repository, c.Source.Named)).Append(("this tool", Git.Root ?? ".", Git.Root is null ? null : ToolCommit)))
            if (commit is not null && !Git.IsKept(repository, commit)) yield return $"the commit of {name} is neither on origin/main nor under a tag, so it can vanish with its branch, and then this cannot be measured again (tag it)";
        yield return $"dotnet test runs with the engine of {commands[0].Name}";
        foreach (var red in reds) yield return $"every property has a red record for {red}, made by its own test --record while every product method returned its default value, and {(reds.Count == commands.Count ? "every command has them" : $"no command other than {string.Join(", ", reds)} has any")}; after edit-test the edited property has an outdated record, so a pass of it is right to be not-proven";
        foreach (var missing in App.NotSeen(apps)) yield return missing;
        foreach (var column in judged.Unproving) yield return $"{Judge.ProvesNothing(column)}it answers not-proven with \"red\": \"missing\" for every property that passes, because the apps have no red records";
        foreach (var (column, runs) in judged.Repeating)
            yield return $"{column} gave the session of an earlier run again in {runs} of {bench.Readings.Count(r => r.Column == column)} runs, so it ran no new test there";
        foreach (var column in bench.WithoutPackages) yield return $"{column} left no project.assets.json in the test project, so nothing shows which packages it used or that it built the tests at all";
        if (outside.Count > 0) yield return $"these files outside the apps and their temporary folders are new or changed, so first may not be a first run: {string.Join(", ", outside.Take(10))}{(outside.Count > 10 ? $" and {outside.Count - 10} more" : "")}";
    }

    /// <summary>작업 폴더의 위에 있는 설정(저장소의 Directory.Build.props, NuGet 설정)이 앱에 닿지 않게 한다.</summary>
    static void Isolate(string work)
    {
        foreach (var file in (string[])["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"]) File.WriteAllText(Path.Combine(work, file), "<Project />\n");
        File.WriteAllText(Path.Combine(work, ".editorconfig"), "root = true\n");
        File.WriteAllText(Path.Combine(work, "nuget.config"), """
            <configuration>
              <packageSources><clear /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources>
              <packageSourceMapping><clear /></packageSourceMapping>
              <disabledPackageSources><clear /></disabledPackageSources>
              <fallbackPackageFolders><clear /></fallbackPackageFolders>
            </configuration>

            """);
    }

    /// <summary>쉼표로 나눈 이름들. 주지 않으면 <paramref name="normal"/>이고, 그것도 없으면 모두다.</summary>
    static List<string> Chosen(ILookup<string, string> options, string name, IReadOnlyList<string> known, params string[] normal)
    {
        if (options[name].FirstOrDefault() is not { } value) return [.. normal.Length > 0 ? normal : known];
        List<string> chosen = [.. value.Split(',').Distinct()];
        return chosen.FirstOrDefault(one => !known.Contains(one)) is { } unknown ? throw new UsageException($"{name} takes {string.Join(", ", known)}, separated by commas, not '{unknown}'") : chosen;
    }

    /// <summary>옵션은 모두 값 하나를 받는다. 여러 번 줄 수 있는 것은 --command와 --red뿐이다.</summary>
    static ILookup<string, string> Options(string[] args, params string[] allowed)
    {
        List<(string Name, string Value)> options = [];
        for (var i = 0; i < args.Length; i += 2)
        {
            if (!allowed.Contains(args[i]) || i + 1 >= args.Length || args[i] is not ("--command" or "--red") && options.Any(o => o.Name == args[i]))
                throw new UsageException($"unexpected argument '{args[i]}' (options: {string.Join(", ", allowed)}, each with one value)");
            options.Add((args[i], args[i + 1]));
        }

        return options.ToLookup(o => o.Name, o => o.Value, StringComparer.Ordinal);
    }
}

internal sealed class UsageException(string message) : Exception(message);

/// <summary>숫자를 낼 수 없거나 기록할 수 없다. 틀린 숫자보다 실패가 낫다.</summary>
internal sealed class NotMeasuredException(string message) : Exception(message);
