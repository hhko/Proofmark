using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Proofmark.Benchmarks.Speed;

/// <summary>사람이 읽는 글. 틀린 판정이 있으면 맨 앞에 온다. 빠른데 틀린 명령을 빠른 명령으로 읽지 않게 하기 위해서다.</summary>
internal static class Text
{
    /// <summary>표에 이름을 적는 틀린 판정의 수. 나머지는 기록에 있다.</summary>
    const int ShownNames = 10;

    public static string Of(Record record)
    {
        StringBuilder text = new();
        text.Append(Wrong(record, ""));
        foreach (var note in record.Notes) text.Append("note: ").Append(note).Append('\n');
        var (machine, dotnet) = (record.Machine, record.Dotnet);
        text.Append($"machine: {machine.Os} {machine.OsBuild} {machine.OsArchitecture}, {machine.Cpu}, {Known(machine.PhysicalCores)} cores, {Known(machine.LogicalCores)} threads, {Known(machine.CpuBusyPercent)}% busy and {Known(machine.FreeMemoryBytes is { } free ? Math.Round(free / 1e9, 1) : null)} GB free just before; SDK {dotnet.Sdk}, runtime {dotnet.Runtime}\n"); // glossary-ignore: .NET의 런타임
        foreach (var command in record.Commands)
            text.Append($"{command.Name}: commit {Short(command.Commit)} of {command.Committed}, {(command.Tags.Count > 0 ? string.Join(", ", command.Tags) : $"no tag ({command.Describe})")}, {string.Join(", ", command.Packages.Select(p => $"{p.Id} {p.Version}"))}, {Inputs(command)}{(command.RedRecords ? ", with a red record for every property" : "")}\n");

        Times[] rows = [.. record.Times.Where(t => t.EndedMilliseconds.Count > 0 && Bench.Compared.Contains(t.Situation)).OrderBy(t => record.Apps.Select(a => a.Name).ToList().IndexOf(t.App)).ThenBy(t => Array.IndexOf(Bench.Compared, t.Situation))];
        foreach (var app in record.Apps)
            text.Append(CultureInfo.InvariantCulture, $"{app.Name}: {app.Properties} properties and {app.PlainTests} plain tests{(rows.Any(t => t.App == app.Name) ? "" : app.Timed ? ", not timed" : ", not timed, only its answers were checked")}\n");
        if (rows.Length > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"\ntime in ms from the call: median [min-max] of {record.Measured.Rounds} rounds\n").Append(ByColumn(rows, [.. Until.All.Select(until => (until.Name, until.Has, (Func<Times, string>)until.Shown))]));
            text.Append("answer: until the report is complete; end: until the process ended, which says how many times faster a command is\n");
            text.Append("start is the same call with --version, which does no work and gives no report: the part of each time that starting takes\n");
            text.Append($"\nlargest memory in MB ({record.Measured.Memory}), of a round that is not timed\n").Append(ByColumn(rows, ("", _ => true, row => Megabytes(row.PeakMemoryBytes))));
        }

        // 남은 것이 없는 것과 세지 않은 것은 다르다. 둘 다 말한다.
        foreach (var left in record.Left)
            text.Append(CultureInfo.InvariantCulture, $"left running after {left.App}: {left.Column}: {(left.Programs.Count == 0 ? "nothing" : string.Join(", ", left.Programs.Select(p => $"{p.Value} {p.Key}")) + $"; memory after {record.Measured.RestSeconds} seconds of rest: {Megabytes(left.RestedMemoryBytes)} MB")}{After(rows, left)}\n");
        foreach (var app in record.Apps.Where(app => record.Left.All(l => l.App != app.Name))) text.Append($"left running after {app.Name}: not counted\n");
        return text.Append(Comparison.Within(record)).ToString();
    }

    /// <summary>앱과 상황마다 한 줄이다. 값의 종류가 여럿이면 종류마다 한 줄이고, 어느 열에도 없는 종류는 뺀다.</summary>
    static string ByColumn(Times[] rows, params (string Name, Func<Times, bool> Has, Func<Times, string> Shown)[] kinds)
    {
        string[] columns = [.. rows.Select(t => t.Column).Distinct()];
        var lines = from row in rows.GroupBy(t => (t.App, t.Situation))
                    from kind in kinds
                    where row.Any(kind.Has)
                    select (string[])[row.Key.App, row.Key.Situation, .. Label(kind.Name), .. columns.Select(c => row.FirstOrDefault(t => t.Column == c) is { } one ? kind.Shown(one) : "-")];
        return Table([["app", "situation", .. Label("until"), .. columns], .. lines]);

        string[] Label(string name) => kinds.Length > 1 ? [name] : [];
    }

    /// <summary>답만 본 앱에서는 재지 않으므로, 0이라고 적지 않고 아무 말도 하지 않는다.</summary>
    static string After(Times[] rows, LeftRunning left) =>
        Spread.Of(rows.Where(t => t.App == left.App && t.Column == left.Column && t.Situation != Bench.Start).SelectMany(t => t.CpuAfterMilliseconds)) is { } after
            ? string.Create(CultureInfo.InvariantCulture, $"; CPU time of these programs after the end: {after.Median:F0} ms (median)") : "";

    /// <summary>틀린 판정의 수와 이름. 없으면 없다고 적는다.</summary>
    public static string Wrong(Record record, string from)
    {
        if (record.WrongVerdicts == 0) return $"{from}wrong verdicts: 0\n";
        StringBuilder text = new();
        text.Append(CultureInfo.InvariantCulture, $"{from}WRONG VERDICTS: {record.WrongVerdicts}\n");
        foreach (var column in record.Times.GroupBy(t => t.Column))
            foreach (var (other, pick) in ((string, Func<Times, IReadOnlyList<Difference>>)[])[("the expected verdicts", t => t.Wrong), (record.Measured.Reference, t => t.UnlikeReference)])
            {
                (Times Row, Difference One)[] wrong = [.. column.SelectMany(t => pick(t).Select(d => (t, d)))];
                if (wrong.Length == 0) continue;
                text.Append(CultureInfo.InvariantCulture, $"  {column.Key} differs from {other}: {wrong.Sum(w => w.One.Runs)}\n");
                foreach (var (row, one) in wrong.Take(ShownNames)) text.Append(CultureInfo.InvariantCulture, $"    {row.App} {row.Situation} {one.Property}: expected {one.Expected}, got {one.Actual} ({one.Runs} times)\n");
                if (wrong.Length > ShownNames) text.Append(CultureInfo.InvariantCulture, $"    and {wrong.Length - ShownNames} more\n");
            }

        return text.ToString();
    }

    public static string Shown(Spread times) => $"{Shown(times.Median)} [{Shown(times.Min)}-{Shown(times.Max)}]";

    /// <summary>100ms보다 짧으면 소수 한 자리까지 보인다.</summary>
    static string Shown(double time) => time.ToString(time < 100 ? "F1" : "F0", CultureInfo.InvariantCulture);

    static string Known(double? number) => number?.ToString(CultureInfo.InvariantCulture) ?? Unknown.Text;

    static string Megabytes(long? bytes) => bytes is { } known ? (known / 1e6).ToString("F0", CultureInfo.InvariantCulture) : Unknown.Text;

    public static string Inputs(MeasuredCommand command) => $"{Known(command.ExamplesPerProperty)} inputs per property";

    public static string Short(string commit) => commit[..Math.Min(12, commit.Length)];

    public static string Table(IReadOnlyList<string[]> rows)
    {
        int[] widths = [.. Enumerable.Range(0, rows[0].Length).Select(i => rows.Max(r => r[i].Length))];
        return string.Concat(rows.Select(row => string.Join("  ", row.Select((cell, i) => cell.PadRight(widths[i]))).TrimEnd() + "\n"));
    }
}

/// <summary>시간 하나의 뜻: 부른 때부터 언제까지인가. Has가 거짓인 줄에는 그 시간이 원래 없다.</summary>
internal sealed record Until(string Name, Func<Times, bool> Has, Func<Times, Spread?> Of)
{
    /// <summary>답이 나온 때와 끝난 때. 명령이 몇 배 빠른지는 끝난 때로 말한다(flow.verdict-speed). 답을 먼저 보이고 보통 테스트를 이어서 돌리는 명령(Q682)에서 둘이 갈라지므로 답이 나온 때도 보인다.</summary>
    public static readonly Until Answer = new("answer", times => times.Reports, times => times.Answered), End = new("end", _ => true, times => times.Ended);

    public static readonly Until[] All = [Answer, End];

    /// <summary>답이 나온 때가 없으면 없다고 적는다. 0이나 빈칸은 아주 빠른 것으로 읽힌다.</summary>
    public string Shown(Times times) => Of(times) is { } spread ? Text.Shown(spread) : times.Reports ? $"no report in {times.AnsweredMilliseconds.Count(time => time is null)} of {times.AnsweredMilliseconds.Count}" : "no report";
}

/// <summary>견줄 한쪽. Commit이 있으면 기록에서 그 커밋을 잰 열만 본다.</summary>
internal sealed record Side(Saved Saved, string? Commit = null);

/// <summary>
/// 두 열을 견준다. 같은 앱, 같은 상황에서 같은 방법으로 부른 것끼리만이다. 배수는 앞의 가운뎃값을 뒤의 가운뎃값으로 나눈 것이고, 범위가 겹치면 차이를 말하지 않는다. 빠르다거나 느리다는 말은 끝난 때에만 쓴다.
/// 얼마나 빨라야 하는지도, 어느 앱과 상황이 그 대상인지도 정하지 않는다. 그것은 출시 기준(ssot/release-criteria.json의 flow.verdict-speed)의 일이고, 여기서는 모든 앱을 같은 방법으로 보인다.
/// 어느 코드가 몇 배 빠른지는 한 실행 안에서 번갈아 잰 두 열(<see cref="Within(Record)"/>)로만 말한다. GitHub의 러너는 작업마다 다른 기계다. 12-31에 함께 띄운 두 작업의 CPU가 Xeon Platinum 8573C와 EPYC 7763이었다.
/// CPU의 이름이 같아도 다른 기계일 수 있으므로, 다른 실행의 기록 둘에서는 범위가 떨어져 있어도 빠르다거나 느리다고 말하지 않는다.
/// </summary>
internal static class Comparison
{
    /// <summary>다른 실행의 기록 둘을 견주려면 같아야 하는 칸. *는 이름 하나, **는 그 아래의 모두다. 앱은 두 기록에 함께 있는 것만 본다.</summary>
    internal static readonly string[] MustMatch =
    [
        "format", "definition",
        "machine.os", "machine.osVersion", "machine.osBuild", "machine.osArchitecture", "machine.processArchitecture", "machine.cpu", "machine.physicalCores", "machine.logicalCores",
        "dotnet.sdk", "dotnet.sdkCommit", "dotnet.runtime", "dotnet.runtimeCommit", "dotnet.host", "dotnet.rid",
        "apps.*.hash", "apps.*.packages", "apps.*.packages.**",
    ];

    /// <summary>실행마다 다른 것이 당연한 칸. 여기에도 위에도 없는 칸이 다르면 견주되 알린다.</summary>
    internal static readonly string[] MayDiffer =
    [
        "reason", "measured.start", "measured.end", "measured.order", "machine.freeMemoryBytes", "machine.cpuBusyPercent", "machine.gitHub.run", "commands", "commands.**", "times", "left", "notes",
    ];

    /// <summary>한 실행 안의 견주기: 명령 둘마다. 출발점이 둘이면(main과 시제품) 새 명령의 배수도 둘이다. 명령이 하나면 빈 글이다.</summary>
    public static string Within(Record record) => string.Concat(record.Commands.SelectMany((other, at) => record.Commands.Take(at).Select(first => Within(record, first, other))));

    static string Within(Record record, MeasuredCommand first, MeasuredCommand other)
    {
        var commit = first.Commit == other.Commit && first.Commit != Unknown.Text;
        var same = commit && first.RedRecords == other.RedRecords;
        var rows = Rows(record.Times.Where(t => t.Command == first.Name), record.Times.Where(t => t.Command == other.Name)).ToArray();
        var wrong = record.Times.Any(t => (t.Command == first.Name || t.Command == other.Name) && t.Wrong.Count + t.UnlikeReference.Count > 0);
        var text = $"\n{first.Name} and {other.Name}, measured in turns in this run{(same ? ", are the SAME commit: any difference is the noise of this machine" : commit ? $", are the same commit, but only {(other.RedRecords ? other : first).Name} has a red record for every property" : "")}\n"
            + Shown(rows, first.Name, other.Name, Claim) + Uneven(first, other);
        return same && rows.Count(row => row.Apart) is > 0 and var apart
            ? text + $"note: the same commit came apart in {apart} of {rows.Length} rows, so this run says nothing about the code where a difference is not larger than that\n" : text;

        // 빠르다는 말만 옮겨 적어도 뜻이 남게 한다. 판정이 하나라도 틀리면 빨라도 실패다. 아무것도 증명하지 않는 명령은 틀렸다고 세지 않으므로, 새 판정을 끈 채로 재면 빠르게만 보인다.
        string Claim(Row row, bool less) =>
            $"{other.Name} {(row.Until == Until.Answer ? less ? "answers sooner" : "answers later" : row.One.Reports ? less ? "is faster" : "is slower" : less ? "starts sooner" : "starts later")}"
            + (row.One.Reports && record.Notes.Any(note => note.StartsWith(Judge.ProvesNothing(row.Other.Column), StringComparison.Ordinal)) ? ", but it proves nothing" : "")
            + (wrong ? ", but not every verdict was right" : "");
    }

    /// <summary>
    /// 견줄 두 쪽. 두 커밋을 번갈아 잰 실행이 있으면 그 기록마다 하나씩이다. 없으면 다른 실행의 기록 둘이고, 그때는 저마다 하나로 정해져야 한다.
    /// </summary>
    public static IReadOnlyList<(Side Before, Side After)> Pairs(IReadOnlyList<Side> befores, IReadOnlyList<Side> afters)
    {
        (Side, Side)[] together = [.. from one in befores from other in afters where one.Saved.IsSameAs(other.Saved) select (one, other)];
        return together.Length > 0 ? together : [(Only(befores), Only(afters))];

        static Side Only(IReadOnlyList<Side> found) =>
            found is [var only] ? only : throw new UsageException($"{found.Count} records measured {found[0].Commit}, name one of the files: {string.Join(", ", found.Select(f => f.Saved.Name))}");
    }

    /// <summary>
    /// 두 쪽이 한 기록이면 한 실행 안의 견주기다. 다른 실행의 기록 둘이면, 조건이 하나라도 다르거나 모를 때 다른 칸의 이름을 모두 대고 두 커밋을 함께 다시 재는 명령을 알린다.
    /// </summary>
    public static string Of(Side before, Side after)
    {
        var (one, other) = (before.Saved, after.Saved);
        if (one.IsSameAs(other)) return InOneRun(Record.Of(one), before, after);
        string[] shared = [.. one.Apps.Intersect(other.Apps)];
        List<string> problems = [], notes = [];
        foreach (var path in one.Leaves.Keys.Union(other.Leaves.Keys).Where(path => !path.StartsWith("apps.", StringComparison.Ordinal) || shared.Contains(path.Split('.')[1])))
        {
            var (here, there) = (one[path], other[path]);
            if (Fits(path, MustMatch))
            {
                if (here != there) problems.Add($"{path} ({here}, then {there})");
                else if (here == Unknown.Text) problems.Add($"{path} (unknown in both)");
            }
            else if (here != there && !Fits(path, MayDiffer))
            {
                notes.Add($"{path} differs ({here}, then {there})");
            }
        }

        // 견줄 것이 하나도 없을 때도 무엇이 다른지 말한다.
        foreach (var (what, here, there) in ((string, IReadOnlyList<string>, IReadOnlyList<string>)[])[("apps", one.Apps, other.Apps), ("situations", one.Situations, other.Situations), ("calls", one.Calls, other.Calls)])
        {
            if (!here.Intersect(there).Any()) problems.Add($"{what} ({string.Join(", ", here)}, then {string.Join(", ", there)})");
            else if (here.Except(there).Concat(there.Except(here)).ToArray() is [_, ..] single) notes.Add($"only one record has these {what}: {string.Join(", ", single)}");
        }

        if (problems.Count > 0) throw new NotComparableException($"not compared, because these fields differ: {string.Join("; ", problems)}. To compare the code, measure the commits together in one run:\n  {Together(one, other)}");

        var (first, second) = (Record.Of(one), Record.Of(other));
        StringBuilder text = new();
        text.Append(Text.Wrong(first, "before: ")).Append(Text.Wrong(second, "after: "));
        foreach (var note in notes.Concat(first.Notes.Select(n => "before: " + n)).Concat(second.Notes.Select(n => "after: " + n))) text.Append("note: ").Append(note).Append('\n');
        text.Append($"note: these are two runs, so a difference can also come from the machine. To say how many times faster or slower the code is, measure the commits together in one run:\n  {Together(one, other)}\n");

        // red 기록이 있는 프로젝트와 없는 프로젝트의 시간은 같은 일을 견준 것이 아니다.
        (MeasuredCommand Was, MeasuredCommand Now)[] pairs = [.. from was in Chosen(first, before.Commit) from now in Chosen(second, after.Commit) where was.RedRecords == now.RedRecords select (was, now)];
        if (pairs.Length == 0) text.Append("note: one record was measured with red records and the other without, so no command is compared\n");
        foreach (var (was, now) in pairs)
        {
            var same = was.Commit == now.Commit ? ", are the SAME commit: any difference is the machine or .NET, not the code" : "";
            text.Append($"\n{was.Name} ({Text.Short(was.Commit)}) before and {now.Name} ({Text.Short(now.Commit)}) after{same}\n")
                .Append(Shown([.. Rows(first.Times.Where(t => t.Command == was.Name), second.Times.Where(t => t.Command == now.Name))], "before", "after", TwoRuns)).Append(Uneven(was, now));
        }

        // 명령이 아니라 dotnet test만 돌린 것. 여기서도 다르면 명령의 코드 때문만은 아니다.
        return text.Append("\ndotnet test alone, without the command\n")
            .Append(Shown([.. Rows(first.Times.Where(t => t.Command == Bench.Floor), second.Times.Where(t => t.Command == Bench.Floor))], "before", "after", TwoRuns)).ToString();

        static string TwoRuns(Row row, bool less) => "the ranges are apart, but these can be two machines";
    }

    /// <summary>property마다 도는 입력의 수가 다르면 시간은 같은 일을 견준 것이 아니다.</summary>
    static string Uneven(MeasuredCommand first, MeasuredCommand other) => first.ExamplesPerProperty == other.ExamplesPerProperty ? ""
        : $"note: {first.Name} runs {Text.Inputs(first)} and {other.Name} runs {Text.Inputs(other)}, so these times do not compare the same work\n";

    static string InOneRun(Record record, Side before, Side after)
    {
        var pairs = before.Commit is null && after.Commit is null ? Within(record)
            : string.Concat(from was in Chosen(record, before.Commit) from now in Chosen(record, after.Commit) where was.Name != now.Name select Within(record, was, now));
        return $"{before.Saved.Name}: measured {record.Measured.Start}, because: {record.Reason}\n{Text.Wrong(record, "")}{string.Concat(record.Notes.Select(note => $"note: {note}\n"))}{pairs}";
    }

    static IEnumerable<MeasuredCommand> Chosen(Record record, string? commit) => record.Commands.Where(c => commit is null || c.Commit == commit);

    /// <summary>견줄 줄 하나: 두 열의 같은 시간. 한쪽이라도 답을 내지 못한 부름이 있으면 Both가 없다. 끝난 때도 그렇다. 답을 못 내고 바로 죽은 명령이 빠른 명령으로 읽힌다.</summary>
    readonly record struct Row(Times One, Times Other, Until Until)
    {
        public (Spread One, Spread Other)? Both => One.Complete && Other.Complete && (Until.Of(One), Until.Of(Other)) is ({ } one, { } other) ? (one, other) : null;

        public bool Apart => Both is var (one, other) && (one.Max < other.Min || other.Max < one.Min);
    }

    static IEnumerable<Row> Rows(IEnumerable<Times> before, IEnumerable<Times> after) =>
        from one in before
        where Bench.Compared.Contains(one.Situation) && one.EndedMilliseconds.Count > 0
        from other in after
        where (other.App, other.Situation, other.Call) == (one.App, one.Situation, one.Call) && other.EndedMilliseconds.Count > 0
        from until in Until.All
        where until.Has(one)
        select new Row(one, other, until);

    /// <param name="apart">범위가 겹치지 않는 줄에서 할 말. 뒤의 것이 더 짧은지를 함께 받는다.</param>
    static string Shown(IReadOnlyList<Row> rows, string first, string second, Func<Row, bool, string> apart) => rows.Count == 0 ? "nothing was timed, so there is nothing to compare\n" : Text.Table(
    [
        ["app", "situation", "call", "until", first, second, $"{first} / {second}", ""],
        .. rows.Select(row => (string[])[row.One.App, row.One.Situation, row.One.Call, row.Until.Name, row.Until.Shown(row.One), row.Until.Shown(row.Other),
            .. row.Both is var (one, other)
                ? (string[])[string.Create(CultureInfo.InvariantCulture, $"{one.Median / other.Median:F2}"), row.Apart ? apart(row, other.Median < one.Median) : "cannot tell a difference (the ranges overlap)"]
                : ["-", "cannot compare, because a call gave no report"]]),
    ]);

    static bool Fits(string path, string[] patterns) => patterns.Any(pattern => Regex.IsMatch(path, "^" + Regex.Escape(pattern).Replace(@"\*\*", ".+").Replace(@"\*", @"[^.]+") + "$"));

    /// <summary>
    /// 두 기록의 커밋을 한 실행에서 번갈아 재는 명령. 같은 이름이 다른 커밋을 가리키면 뒤의 것에 번호를 붙인다. red 기록을 두고 잰 명령은 그렇게 다시 재고, 그때는 기록을 만들 수 있는 앱만 적는다.
    /// </summary>
    static string Together(Saved one, Saved other)
    {
        List<(string Name, string Commit, bool Red)> commands = [];
        foreach (var (name, commit, red) in ((Saved[])[one, other]).SelectMany(saved => saved.Commits.Select(c => (c.Name, c.Commit, Red: saved.Red.Contains(c.Name)))).DistinctBy(c => (c.Commit, c.Red)))
            commands.Add((commands.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ? $"{name}{commands.Count + 1}" : name, commit, red));
        var reds = string.Concat(commands.Where(c => c.Red).Select(c => $" --red {c.Name}"));
        var apps = one.Apps.Union(other.Apps).Where(app => reds.Length == 0 || Apps.All.TryGetValue(app, out var make) && make().Stub is not null);
        return $"dotnet run -c Release --project src/collab/benchmarks/speed -- run {string.Join(' ', commands.Select(c => $"--command {c.Name}={c.Commit}"))}{reds} --apps {string.Join(',', apps)} --calls {string.Join(',', one.Calls.Union(other.Calls))}";
    }
}

/// <summary>기록을 두는 폴더에서 기록을 찾는다.</summary>
internal static class Records
{
    /// <summary>
    /// <paramref name="given"/>이 파일이면 그 기록이고, 아니면 커밋 id나 tag로 보고 <paramref name="folder"/>에서 그 커밋을 잰 기록을 모두 찾는다. tag는 기록에 적힌 글자가 아니라 지금 git이 가리키는 커밋으로 푼다.
    /// 잰 뒤에 붙은 tag로도 찾고, 옮겨진 tag의 옛 뜻으로는 찾지 않는다.
    /// </summary>
    public static IReadOnlyList<Side> Find(string given, string folder, string? repository)
    {
        if (File.Exists(given)) return [new(Saved.Read(Path.GetFileName(given), File.ReadAllText(given)))];
        if (repository is null || Git.Commit(repository, given) is not { } commit) throw new UsageException($"'{given}' is neither a record file nor a commit or tag of this repository");
        List<Side> found = [];
        if (Directory.Exists(folder))
            foreach (var file in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                if (Saved.Read(Path.GetFileName(file), File.ReadAllText(file)) is var saved && saved.Commits.Any(c => c.Commit == commit)) found.Add(new(saved, commit));
        return found.Count > 0 ? found : throw new NotComparableException($"no record in {folder} measured the commit {commit} ({given})");
    }
}

/// <summary>두 기록을 견줄 수 없거나 기록이 없다. 메시지는 까닭이다.</summary>
internal sealed class NotComparableException(string message) : Exception(message);
