using System.Globalization;

namespace Proofmark.Benchmarks.Speed;

/// <summary>표의 열 하나: 어느 명령을 어떻게 부르는가. Judges가 거짓이면 견줄 바닥인 <c>dotnet test</c>다. 리포트가 없으므로 종료 코드만 본다.</summary>
internal sealed record Column(string Command, Call Call, string Test, Command Home, bool Judges = true)
{
    public string Name => Command + " " + Call.Name;
}

/// <summary>
/// 열 하나가 앱 하나를 돌리는 자리. 앱의 사본, 엔진의 DLL, 임시 폴더, 서버의 이름이 자리마다 다르므로 다른 열이 데운 것도, 앞의 자리가 남긴 것도 쓰지 않는다.
/// </summary>
internal sealed class Site
{
    readonly Column column;
    readonly App app;
    readonly string folder;
    readonly Family family;
    readonly Dictionary<string, string?> environment;
    int calls;

    public Site(Column column, App app, string folder, Family family)
    {
        (this.column, this.app, this.folder, this.family) = (column, app, folder, family);
        foreach (var (file, text) in app.Files) Write(file, text);
        var engine = Directory.CreateDirectory(Path.Combine(folder, Apps.EngineFolder)).FullName;
        foreach (var file in Directory.GetFiles(column.Home.Engine)) File.Copy(file, Path.Combine(engine, Path.GetFileName(file)));
        // 서버의 이름은 실행과 자리마다 다른 폴더의 이름에서 온다.
        environment = Surroundings.Of(column.Home.Folder, Directory.CreateDirectory(Path.Combine(folder, "tmp")).FullName, string.Join('-', folder.Split(Path.DirectorySeparatorChar)[^3..]));
    }

    /// <summary>이 자리의 앱에 한 고침. 원본 그대로면 null이다.</summary>
    public Edit? State { get; private set; }

    /// <summary>앱을 원본에서 <paramref name="edit"/>만 한 상태로 바꾼다. null이면 원본으로 되돌린다.</summary>
    public void Change(Edit? edit)
    {
        if (State is { } old) Write(old.File, app.Files[old.File]);
        if (edit is not null) Write(edit.File, app.Files[edit.File].Replace(edit.Before, edit.After, StringComparison.Ordinal));
        State = edit;
    }

    /// <summary>사용자가 부르는 것과 같게, 테스트 프로젝트의 폴더에서 부른다.</summary>
    public Ran Test() => Run(column.Test);

    /// <summary>아무 일도 하지 않는 부름. 걸리는 시간은 켜지는 시간뿐이다. 이 옵션을 모르는 명령은 종료 코드 64로 끝나지만, 거기까지 하는 일은 같다.</summary>
    public Ran Nothing() => Run("--version");

    Ran Run(string argument)
    {
        family.Turn(this);
        var ran = Clock.Run(column.Call, [argument], Path.Combine(folder, "app", App.TestFolder), environment, Path.Combine(folder, "run" + ++calls));
        return ran with { After = family.Rest() };
    }

    /// <summary>이 자리에서 켜 둔 것 가운데 지금 살아 있는 것.</summary>
    public Dictionary<string, int> Left() => family.Left(this).GroupBy(name => name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>켜 둔 것을 끝내고 폴더를 지운다.</summary>
    public void Close()
    {
        family.End(this);
        Folders.Delete(folder);
    }

    void Write(string file, string text)
    {
        var path = Path.Combine(folder, "app", file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}

/// <summary>앱마다, 상황마다, 회마다 열을 번갈아 재는 곳.</summary>
internal sealed class Bench(IReadOnlyList<Column> columns, string work, Family family, int rounds, IReadOnlyList<string> situations)
{
    /// <summary>
    /// 상황의 이름. start는 아무 일도 하지 않는 부름, again은 성공한 뒤 아무것도 바꾸지 않고 다시, edit는 제품 메서드 하나의 본문을 고친 바로 뒤,
    /// first는 빌드 결과도, 켜 둔 프로그램도, 명령이 남긴 파일도 없는 처음이다. NuGet 캐시와 .NET CLI의 홈은 first에도 데워져 있다.
    /// </summary>
    public const string Start = "start", Again = "again", Edited = "edit", First = "first";

    /// <summary>켜 둔 프로그램을 세기 전에 기다리는 시간. 끝나는 중인 프로세스를 켜 둔 것으로 세지 않는다.</summary>
    static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);

    readonly Dictionary<(string App, string Situation, Column Column), List<Ran>> values = [];
    readonly HashSet<Column> explained = [];
    int sites;

    public List<Reading> Readings { get; } = [];

    public List<LeftRunning> Left { get; } = [];

    public IReadOnlyList<Times> Times => [.. values.Select(v => new Times(v.Key.App, v.Key.Situation, v.Key.Column.Command, v.Key.Column.Call.Name, [.. v.Value.Select(r => Math.Round(r.Time, 1))], [.. v.Value.Select(r => r.After)]))];

    /// <summary>
    /// 명령마다 따로 둔 NuGet 캐시와 .NET CLI의 홈을 데우고, 방금 설치한 실행 파일을 한 번씩 부른다. 처음 한 번만 드는 내려받기와 백신의 검사가 first에 섞이지 않는다.
    /// 앱이 고르는 .NET SDK의 판을 돌려준다.
    /// </summary>
    public string Warm(App app)
    {
        var sdk = "";
        foreach (var column in columns.DistinctBy(c => c.Home))
        {
            Console.Error.WriteLine($"speed: {column.Home.Name}: filling the NuGet cache");
            var site = Open(column with { Command = "dotnet", Call = new("test", "dotnet"), Test = "test", Judges = false }, app);
            try
            {
                site.Test().Succeeded($"{column.Home.Name}: dotnet test on {app.Name}");
                sdk = site.Nothing().Output.Trim();
            }
            finally
            {
                site.Close();
            }
        }

        foreach (var column in columns.Where(c => c.Judges))
        {
            var site = Open(column, app);
            site.Nothing();
            site.Close();
        }

        return sdk;
    }

    public void Measure(App app)
    {
        // 재자마자 자리를 닫으므로, 다음 first를 잴 때는 어느 열이 켜 둔 프로그램도 없다. 사용자마다 하나만 켜 두고 여러 앱이 함께 쓰는 프로그램이 있어도 처음이다.
        for (var round = 0; round < rounds && situations.Contains(First); round++)
        {
            Console.Error.WriteLine($"speed: {app.Name}: first, round {round + 1} of {rounds}");
            foreach (var column in Order(columns, round))
            {
                var site = Open(column, app);
                Test(app, column, site, First, round);
                site.Close();
            }
        }

        string[] others = [.. situations.Where(s => s != First)];
        if (others.Length == 0) return;
        Dictionary<Column, Site> open = [];
        try
        {
            Console.Error.WriteLine($"speed: {app.Name}: warming up");
            foreach (var column in columns) Test(app, column, open[column] = Open(column, app), "warm-up", 0, timed: false);
            for (var round = 0; round < rounds; round++)
            {
                Console.Error.WriteLine($"speed: {app.Name}: {string.Join(", ", others)}, round {round + 1} of {rounds}");
                Column[] order = [.. Order(columns, round)];
                if (others.Contains(Edited))
                {
                    foreach (var column in order)
                    {
                        open[column].Change(app.Edits[round % app.Edits.Count]);
                        Test(app, column, open[column], Edited, round);
                    }

                    // 되돌린 것도 고침이다. 시간은 재지 않지만 판정은 본다. 이 부름이 성공해야 다음 again이 "성공한 뒤 다시"가 된다.
                    foreach (var column in order)
                    {
                        open[column].Change(null);
                        Test(app, column, open[column], "undo", round, timed: false);
                    }
                }

                if (others.Contains(Start))
                    foreach (var column in order) Add(app, column, Start, open[column].Nothing());
                if (others.Contains(Again))
                    foreach (var column in order) Test(app, column, open[column], Again, round);
            }

            Thread.Sleep(Settle);
            foreach (var column in columns) Left.Add(new(app.Name, column.Name, open[column].Left()));
        }
        finally
        {
            foreach (var site in open.Values) site.Close();
        }
    }

    Site Open(Column column, App app) => new(column, app, Path.Combine(work, column.Home.Name, (++sites).ToString(CultureInfo.InvariantCulture)), family);

    void Test(App app, Column column, Site site, string situation, int round, bool timed = true)
    {
        var ran = site.Test();
        if (timed) Add(app, column, situation, ran);
        var report = column.Judges ? Report.Read(ran.Output) : null;
        Readings.Add(new(app, $"{situation} {round + 1}", column.Name, site.State, ran.ExitCode, report));
        // 리포트를 내지 못한 까닭은 명령의 오류 출력에 있다. 열마다 한 번만 보인다.
        if (report?.Problem is not null && explained.Add(column))
            Console.Error.WriteLine($"speed: {column.Name} gave {report.Problem} on {app.Name} with exit code {ran.ExitCode}. Its error output ends with:\n{ran.Tail()}");
    }

    void Add(App app, Column column, string situation, Ran ran)
    {
        if (!values.TryGetValue((app.Name, situation, column), out var runs)) values[(app.Name, situation, column)] = runs = [];
        runs.Add(ran);
    }

    /// <summary>회마다 열의 차례를 바꾼다. 이어지는 두 회는 서로 거꾸로이고, 두 회마다 처음 도는 열이 바뀐다(열이 둘이면 AB BA BA AB AB).</summary>
    internal static IEnumerable<T> Order<T>(IReadOnlyList<T> items, int round)
    {
        var turned = Enumerable.Range(0, items.Count).Select(i => items[(i + round / 2) % items.Count]);
        return round % 2 == 0 ? turned : turned.Reverse();
    }
}

internal static class Folders
{
    /// <summary>장비가 만든 폴더를 지운다. 방금 끝낸 프로세스가 파일을 잠시 쥐고 있을 수 있어 다시 해 본다.</summary>
    public static void Delete(string folder)
    {
        for (var attempt = 1; Directory.Exists(folder); attempt++)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt == 20) throw new NotMeasuredException($"the tool cannot delete its own folder {folder}: {error.Message}");
                Thread.Sleep(250);
            }
        }
    }
}
