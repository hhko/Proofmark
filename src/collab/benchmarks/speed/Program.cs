using System.Globalization;
using System.Reflection;

namespace Proofmark.Benchmarks.Speed;

/// <summary>
/// 판정 시간을 재는 장비의 진입점(#352, Q675). 고정한 앱(<see cref="Apps"/>)에서 proofmark test가 걸리는 시간을 재고, 그때 낸 판정이 맞는지 함께 본다.
/// 빠른데 틀린 명령을 빠르다고 말하지 않으려고, 틀린 판정이 하나라도 있으면 그 수와 이름을 맨 앞에 쓰고 1로 끝난다.
/// <list type="bullet">
/// <item><c>run --command &lt;이름&gt;=&lt;Proofmark의 소스 폴더&gt; [--command ...] [--calls installed,dotnet,direct] [--reference &lt;이름&gt;] [--apps p10,p200,p2000,weak]
/// [--situations start,again,edit,first] [--rounds &lt;수&gt;] [--work &lt;폴더&gt;] [--out &lt;파일&gt;]</c>: 폴더마다 도구를 패키지로 만들어 임시 폴더에 설치하고, dotnet test만 돌린 것과 번갈아 잰다.
/// 표는 표준 출력에, 잰 값 모두는 --out의 JSON에 쓴다. --reference는 앱이 기대하는 판정에 더해, 고른 명령의 판정과도 견준다. 만든 것은 모두 --work(기본은 임시 폴더)
/// 아래의 새 폴더에 두고 끝나면 지운다.</item>
/// <item><c>compare &lt;앞&gt; &lt;뒤&gt;</c>: run이 쓴 JSON 둘을 견준다. 저장소의 출발점은 src/collab/benchmarks/baselines/에 있는 JSON이다.</item>
/// </list>
/// 시간은 프로세스를 띄우기 직전부터 그 프로세스가 끝날 때까지의 벽시계다.
/// 종료 코드: 0 쟀거나 견주었고 판정이 모두 맞음, 1 틀린 판정이 있음, 2 견줄 수 없음, 64 사용법 오류, 65 재지 못함.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            return args switch
            {
                ["run", .. var rest] => Run(Options(rest, "--command", "--calls", "--reference", "--apps", "--situations", "--rounds", "--work", "--out")),
                ["compare", var before, var after] => Compare(before, after),
                _ => throw new UsageException("give one of the commands run, compare <before> <after>"),
            };
        }
        catch (UsageException usage)
        {
            Console.Error.WriteLine("speed: " + usage.Message + ".");
            return 64;
        }
        catch (NotComparableException problem)
        {
            Console.Error.WriteLine("speed: not compared: " + problem.Message + ".");
            return 2;
        }
        catch (NotMeasuredException problem)
        {
            Console.Error.WriteLine("speed: not measured: " + problem.Message);
            return 65;
        }
    }

    static int Compare(string before, string after)
    {
        var (one, other) = (Read(before), Read(after));
        Console.Write(Comparison.Of(one, other));
        return one.Wrong.Count + other.Wrong.Count > 0 ? 1 : 0;
    }

    static Result Read(string file) => File.Exists(file) ? Result.Read(File.ReadAllText(file), Path.GetFileName(file)) : throw new UsageException($"there is no file {file}");

    static int Run(ILookup<string, string> options)
    {
        List<(string Name, string Source)> sources = [.. options["--command"].Select(value => value.Split('=', 2) is [{ Length: > 0 } name, { Length: > 0 } folder]
            ? name.All(char.IsAsciiLetterOrDigit) ? (name, Path.GetFullPath(folder)) : throw new UsageException($"a command name has only letters and digits, not '{name}'")
            : throw new UsageException($"--command takes <name>=<folder>, not '{value}'"))];
        if (sources.Count == 0) throw new UsageException("give at least one --command <name>=<folder>");
        if (sources.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new UsageException($"the name {twice.Key} is given twice");
        var calls = Chosen(options, "--calls", Calls.All, Calls.Installed, Calls.Dotnet);
        var apps = Chosen(options, "--apps", [.. Apps.All.Keys]).Select(name => Apps.All[name]()).ToArray();
        var situations = Chosen(options, "--situations", [Bench.Start, Bench.Again, Bench.Edited, Bench.First]);
        var rounds = options["--rounds"].FirstOrDefault() is not { } text ? 5
            : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number
            : throw new UsageException($"--rounds takes a number above zero, not '{text}'");
        var reference = options["--reference"].FirstOrDefault();
        if (reference is not null && !sources.Any(s => s.Name == reference)) throw new UsageException($"--reference takes the name of a --command, not '{reference}'");
        var output = options["--out"].FirstOrDefault() is { } file ? Path.GetFullPath(file) : null;

        var family = Family.Start();
        var work = Directory.CreateDirectory(Path.Combine(Path.GetFullPath(options["--work"].FirstOrDefault() ?? Path.GetTempPath()), "pmspeed" + Guid.NewGuid().ToString("N")[..8])).FullName;
        try
        {
            Isolate(work);
            List<Command> commands = [.. sources.Select(s => Command.Install(s.Name, s.Source, Directory.CreateDirectory(Path.Combine(work, s.Name)).FullName, calls, family))];
            List<Column> columns =
            [
                new("dotnet", new("test", "dotnet"), "test", commands[0], Judges: false),
                .. commands.SelectMany(command => command.Ways.Select(way => new Column(command.Name, way, "test", command))),
            ];
            Bench bench = new(columns, work, family, rounds, situations);
            var sdk = bench.Warm(apps[0]);
            var before = Outside.Look(commands);
            foreach (var app in apps) bench.Measure(app);
            var judged = Judge.Of(bench.Readings, reference is null ? null : columns.First(c => c.Command == reference).Name);
            Result result = new(Result.CurrentFormat, ToolCommit(), Machine.Here(sdk), rounds, [.. commands.Select(c => new MeasuredCommand(c.Name, c.Commit, c.Changed, c.Version))],
                [.. apps.Select(app => new MeasuredApp(app.Name, app.Expected.Count, app.Hash))], bench.Times, bench.Left,
                [.. Notes(commands, apps, judged, bench.Readings, [.. Outside.Look(commands).Except(before).Select(f => f.Name)])], reference, judged.Differences);
            if (output is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                File.WriteAllText(output, result.Json());
            }

            Console.Write(Text.Of(result));
            return result.Wrong.Count > 0 ? 1 : 0;
        }
        finally
        {
            family.End();
            Folders.Delete(work);
        }
    }

    /// <summary>시간을 읽을 때 알아야 하는 것. 틀린 판정은 아니다.</summary>
    static IEnumerable<string> Notes(IReadOnlyList<Command> commands, IReadOnlyList<App> apps, Judged judged, IReadOnlyList<Reading> readings, IReadOnlyList<string> outside)
    {
        foreach (var command in commands.Where(c => c.Changed || c.Commit is null))
            yield return $"{command.Name} was built from {(command.Commit is null ? "a folder without a commit" : "a folder with changes that are not committed")}, so it cannot be built again";
        yield return $"dotnet test runs with the engine of {commands[0].Name}";
        if (!apps.Any(app => app.Expected.Values.Contains(Verdict.NotProven))) yield return "the app with weak properties was not measured, so a command that proves without trying wrong code would not be noticed";
        foreach (var column in judged.Unproving) yield return $"{column} proves nothing: it answers not-proven with \"red\": \"missing\" for every property that passes, because the apps have no red records";
        foreach (var (column, runs) in judged.Repeating)
            yield return $"{column} gave the session of an earlier run again in {runs} of {readings.Count(r => r.Column == column)} runs, so it ran no new test there";
        if (outside.Count > 0) yield return $"these files outside the apps and their temporary folders are new or changed, so first may not be a first run: {string.Join(", ", outside.Take(10))}{(outside.Count > 10 ? $" and {outside.Count - 10} more" : "")}";
    }

    /// <summary>이 장비의 커밋. 빌드가 어셈블리의 판 뒤에 적는다.</summary>
    static string? ToolCommit() =>
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+') is [_, var commit] ? commit : null;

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

    /// <summary>옵션은 모두 값 하나를 받는다. 여러 번 줄 수 있는 것은 --command뿐이다.</summary>
    static ILookup<string, string> Options(string[] args, params string[] allowed)
    {
        List<(string Name, string Value)> options = [];
        for (var i = 0; i < args.Length; i += 2)
        {
            if (!allowed.Contains(args[i]) || i + 1 >= args.Length || args[i] != "--command" && options.Any(o => o.Name == args[i]))
                throw new UsageException($"unexpected argument '{args[i]}' (options: {string.Join(", ", allowed)}, each with one value)");
            options.Add((args[i], args[i + 1]));
        }

        return options.ToLookup(o => o.Name, o => o.Value, StringComparer.Ordinal);
    }
}

internal sealed class UsageException(string message) : Exception(message);

/// <summary>숫자를 낼 수 없다. 틀린 숫자보다 실패가 낫다.</summary>
internal sealed class NotMeasuredException(string message) : Exception(message);
