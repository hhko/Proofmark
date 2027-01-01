using System.Globalization;

namespace Proofmark.Benchmarks.Speed;

/// <summary>표의 열 하나: 어느 명령을 어떻게 부르는가. Judges가 거짓이면 견줄 바닥인 <c>dotnet test</c>다. 리포트가 없으므로 종료 코드만 본다.</summary>
/// <param name="Red">앱의 모든 property에 red 기록이 있는가. 기록은 이 명령이 만든다(<see cref="Bench.MakeRed"/>).</param>
internal sealed record Column(string Command, Call Call, string Test, Command Home, bool Judges = true, bool Red = false)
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

    public Site(Column column, App app, string folder, Family family, IReadOnlyDictionary<string, byte[]>? records)
    {
        (this.column, this.app, this.folder, this.family) = (column, app, folder, family);
        foreach (var (file, text) in app.Files) Write(file, text);
        if (records is not null)
        {
            Directory.CreateDirectory(RedFolder);
            foreach (var (file, bytes) in records) File.WriteAllBytes(Path.Combine(RedFolder, file), bytes);
        }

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
    public Ran Test(bool watched) => Run(watched, column.Test);

    /// <summary>사용자가 red 기록을 만드는 것과 같게 한다: 제품을 <see cref="App.Stub"/>으로 바꾸고 --record로 부른다. 이 자리의 제품은 그대로 둔다.</summary>
    public Ran MakeRed()
    {
        foreach (var (file, text) in app.Stub!) Write(file, text);
        return Run(watched: false, column.Test, "--record");
    }

    /// <summary>이 자리의 red 기록: 파일의 이름과 바이트.</summary>
    public IReadOnlyDictionary<string, byte[]> Records()
    {
        Dictionary<string, byte[]> records = [];
        if (Directory.Exists(RedFolder))
            foreach (var file in Directory.EnumerateFiles(RedFolder)) records[Path.GetFileName(file)] = File.ReadAllBytes(file);
        return records;
    }

    /// <summary>아무 일도 하지 않는 부름. 걸리는 시간은 켜지는 시간뿐이다. 이 옵션을 모르는 명령은 종료 코드 64로 끝나지만, 거기까지 하는 일은 같다.</summary>
    public Ran Nothing(bool watched) => Run(watched, "--version");

    /// <summary>이 자리의 테스트 프로젝트가 빌드된 뒤의 .NET: SDK와 런타임, 앱의 설정.</summary>
    public Dotnet DotnetHere(Personal personal)
    {
        // 출력은 언어를 탄다. 영어로 받는다.
        var info = Clock.Run(new("info", "dotnet"), ["--info"], TestFolder, new Dictionary<string, string?>(environment) { ["DOTNET_CLI_UI_LANGUAGE"] = "en" }, Path.Combine(folder, "info"));
        info.Succeeded("dotnet --info");
        var config = Made("App.Tests.runtimeconfig.json") ?? throw new NotMeasuredException($"dotnet test on {app.Name} left no App.Tests.runtimeconfig.json.");
        return Dotnet.Read(info.Output, config, file => File.Exists(file) ? File.ReadLines(file).FirstOrDefault() : null, Surroundings.Recorded(new System.Diagnostics.ProcessStartInfo().Environment, personal));
    }

    /// <summary>restore가 이 자리의 테스트 프로젝트에 고른 패키지. 그 결과를 여기 남기지 않는 명령이면 null이다.</summary>
    public IReadOnlyDictionary<string, string>? Packages() => Made("project.assets.json") is { } assets ? Dotnet.Packages(assets) : null;

    /// <summary>재는 동안 메모리를 볼 때의 간격.</summary>
    static readonly TimeSpan Beat = TimeSpan.FromMilliseconds(10);

    /// <summary><paramref name="watched"/>이면 부름이 끝날 때까지 이 자리의 프로세스가 쓰는 메모리를 본다. 보는 일도 CPU를 쓰므로, 이렇게 부른 시간은 쓰지 않는다.</summary>
    Ran Run(bool watched, params string[] arguments)
    {
        family.Turn(this);
        long? peak = 0;
        var done = false;
        Thread watch = new(() =>
        {
            for (; !Volatile.Read(ref done); Thread.Sleep(Beat)) Look();
        });
        if (watched) watch.Start();
        try
        {
            var ran = Clock.Run(column.Call, arguments, TestFolder, environment, Path.Combine(folder, "run" + ++calls));
            Volatile.Write(ref done, true);
            if (!watched) return ran with { After = family.Rest() };
            watch.Join();
            Look();
            return ran with { Peak = peak, After = family.Rest() };
        }
        finally
        {
            Volatile.Write(ref done, true);
        }

        // 한 번이라도 읽지 못하면 최댓값을 모른다.
        void Look() => peak = peak is { } most && family.Memory(this) is { } now ? Math.Max(most, now) : null;
    }

    /// <summary>이 자리에서 켜 둔 것이 지금 차지한 메모리(바이트). 읽지 못하면 null이다.</summary>
    public long? Memory() => family.Memory(this);

    /// <summary>이 자리에서 켜 둔 것 가운데 지금 살아 있는 것.</summary>
    public Dictionary<string, int> Left() => family.Left(this).GroupBy(name => name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>켜 둔 것을 끝내고 폴더를 지운다.</summary>
    public void Close()
    {
        family.End(this);
        Folders.Delete(folder);
    }

    string TestFolder => Path.Combine(folder, "app", App.TestFolder);

    string RedFolder => Path.Combine(TestFolder, ".proofmark", "red");

    /// <summary>빌드와 restore가 테스트 프로젝트의 폴더에 만든 파일 하나의 글. 없으면 null이다.</summary>
    string? Made(string name) => Directory.EnumerateFiles(TestFolder, name, SearchOption.AllDirectories).FirstOrDefault() is { } file ? File.ReadAllText(file) : null;

    void Write(string file, string text)
    {
        var path = Path.Combine(folder, "app", file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}

/// <summary>
/// 앱마다, 상황마다, 회마다 열을 번갈아 재는 곳. 상황의 뜻이나 재는 차례를 바꾸면 <see cref="Definition"/>을 올린다.
/// <list type="number">
/// <item>first를 재는 회마다 열마다 새 자리를 만들어 한 번 재고 바로 닫는다. 재기 전에 재지 않는 한 회를 같은 차례로 돈다.</item>
/// <item>열마다 새 자리를 만들어 한 번 부른다(warm-up).</item>
/// <item>재지 않는 두 회(<see cref="WarmUps"/>)와 재는 회마다: 열마다 제품을 고친 바로 뒤(edit), 되돌린 바로 뒤(undo), 테스트를 고친 바로 뒤(edit-test), 되돌린 바로 뒤(undo-test), 보통 테스트까지 재는 앱이면 보통 테스트를 고친
/// 바로 뒤(edit-plain)와 되돌린 바로 뒤(undo-plain), 아무 일도 하지 않는 부름(start),
/// 아무것도 바꾸지 않고 다시(again). 하나를 모든 열에서 잰 다음에 다음 것으로 간다.</item>
/// <item>다 재고 켜 둔 프로그램을 센 다음, 아무것도 부르지 않고 <see cref="RestSeconds"/>초가 지났을 때 그 프로그램이 차지한 메모리를 본다.</item>
/// </list>
/// 회마다 열의 차례가 바뀐다(<see cref="Order"/>). 부름과 부름 사이에는 켜 둔 프로그램이 쉴 때까지 기다린다. 시간을 재지 않는 앱(plain)은 답만 본다(<see cref="Check"/>).
/// 부를 때마다 시간은 둘이다. 부르기 직전부터 답이 나온 때까지, 그리고 프로세스가 끝난 때까지. 표준 출력은 파이프로 받는다.
/// </summary>
internal sealed class Bench(IReadOnlyList<Column> columns, string work, Family family, int rounds, IReadOnlyList<string> situations)
{
    public const int Definition = 4;

    /// <summary>
    /// 견주는 상황. start는 아무 일도 하지 않는 부름, again은 성공한 뒤 아무것도 바꾸지 않고 다시, edit는 제품 메서드 하나의 본문을 고친 바로 뒤, edit-test는 테스트 프로젝트의 메서드 하나의 본문을 고친 바로 뒤,
    /// edit-plain은 보통 테스트 하나의 본문을 고친 바로 뒤이고 앱 mixed에만 있다. first는 빌드 결과도, 켜 둔 프로그램도, 명령이 남긴 파일도 없는 처음이다. NuGet 캐시와 .NET CLI의 홈은 first에도 데워져 있다.
    /// </summary>
    public const string Start = "start", Again = "again", Edited = "edit", EditedTest = "edit-test", EditedPlain = "edit-plain", First = "first";

    /// <summary>견주지 않는 상황. 판정은 보고, 시간은 적어 두기만 한다. undo, undo-test, undo-plain은 고친 것을 되돌린 바로 뒤, warm-up은 자리를 만들고 처음 부른 것이다.</summary>
    public const string Undo = "undo", UndoTest = "undo-test", UndoPlain = "undo-plain", WarmUp = "warm-up";

    public static readonly string[] Compared = [Start, Again, Edited, EditedTest, EditedPlain, First];

    /// <summary>명령 없이 dotnet test만 돌리는 열의 이름. Proofmark가 더하는 시간을 이것과 견주어 읽는다.</summary>
    public const string Floor = "dotnet";

    /// <summary>
    /// 재지 않는 회의 수. 여기서 메모리를 보고, 판정도 본다. 컴파일러 서버는 여러 번 빌드해야 제 속도가 난다. 12-31에 GitHub에서 잰 edit의 다섯 값은 앞선 빌드가 세 번인 첫 값이 열한 번인 다섯째 값보다 7~78% 느렸고,
    /// 아홉 번인 넷째 값은 8% 안에서 같았다. 모든 상황을 재면 두 회로 첫 값 앞의 빌드가 아홉 번이 된다. 덜 데워진 채로 재면 출발점이 부풀어 배수가 커 보인다. 빌드가 늘 처음인 first의 앞에는 한 회면 된다.
    /// </summary>
    public const int WarmUps = 2;

    /// <summary>
    /// 켜 둔 프로그램이 쉴 때의 메모리를 보기까지 아무것도 하지 않고 기다리는 시간(초). 재자마자 보면 다음 부름에 쓰려고 잠시 쥔 메모리까지 든다. 기록에도 적는다.
    /// </summary>
    public const int RestSeconds = 60;

    /// <summary>켜 둔 프로그램을 세기 전에 기다리는 시간. 끝나는 중인 프로세스를 켜 둔 것으로 세지 않는다.</summary>
    static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);

    readonly Dictionary<(string App, string Situation, Column Column), (List<Ran> Timed, List<long?> Peaks)> values = [];
    readonly Dictionary<string, IReadOnlyDictionary<string, string>> packages = [];
    readonly HashSet<Column> explained = [];
    readonly Dictionary<(Command Home, string App), IReadOnlyDictionary<string, byte[]>> records = [];
    int sites;

    public List<Reading> Readings { get; } = [];

    public List<LeftRunning> Left { get; } = [];

    /// <summary>앱마다 restore가 고른 패키지.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Packages => packages;

    /// <summary>restore의 결과를 앱의 폴더에 남기지 않은 열. 어떤 패키지로 돌았는지, 돌기는 했는지 모른다.</summary>
    public SortedSet<string> WithoutPackages { get; } = [with(StringComparer.Ordinal)];

    /// <summary>앱의 고침과, 그것을 한 뒤와 되돌린 뒤를 재는 상황. 고침이 없는 상황은 그 앱에 없다.</summary>
    internal static IEnumerable<(string Situation, string Undo, IReadOnlyList<Edit> Edits)> EditsOf(App app) =>
        (((string Situation, string Undo, IReadOnlyList<Edit> Edits)[])[(Edited, Undo, app.Edits), (EditedTest, UndoTest, app.TestEdits), (EditedPlain, UndoPlain, app.PlainEdits)]).Where(e => e.Edits.Count > 0);

    /// <summary>잰 것 모두. 다르게 나온 판정은 그 판정이 나온 상황의 줄에 적는다.</summary>
    public IReadOnlyList<Times> Times(Judged judged) =>
    [
        .. values.Select(v => new Times(v.Key.App, v.Key.Situation, v.Key.Column.Command, v.Key.Column.Call.Name,
            [.. v.Value.Timed.Select(r => r.Answered is { } answered ? Math.Round(answered, 1) : (double?)null)], [.. v.Value.Timed.Select(r => Math.Round(r.Ended, 1))], [.. v.Value.Timed.Select(r => r.ExitCode)],
            [.. v.Value.Timed.Select(r => r.After)], !v.Value.Peaks.Contains(null) && v.Value.Peaks.Max() is > 0 and var peak ? peak : null,
            [.. judged.Wrong[(v.Key.App, v.Key.Situation, v.Key.Column.Name)]], [.. judged.UnlikeReference[(v.Key.App, v.Key.Situation, v.Key.Column.Name)]])),
    ];

    /// <summary>
    /// 명령마다 따로 둔 NuGet 캐시와 .NET CLI의 홈을 데우고, 방금 설치한 실행 파일을 한 번씩 부른다. 처음 한 번만 드는 내려받기와 백신의 검사가 first에 섞이지 않는다.
    /// 앱을 돌리는 .NET을 돌려준다.
    /// </summary>
    public Dotnet Warm(App app, Personal personal)
    {
        Dotnet? dotnet = null;
        foreach (var column in columns.DistinctBy(c => c.Home))
        {
            Console.Error.WriteLine($"speed: {column.Home.Name}: filling the NuGet cache");
            var site = Open(column with { Command = Floor, Call = new("test", "dotnet"), Test = "test", Judges = false }, app);
            try
            {
                site.Test(watched: false).Succeeded($"{column.Home.Name}: dotnet test on {app.Name}", app.DotnetExit(null));
                dotnet ??= site.DotnetHere(personal);
            }
            finally
            {
                site.Close();
            }
        }

        foreach (var column in columns.Where(c => c.Judges))
        {
            var site = Open(column, app);
            site.Nothing(watched: false);
            site.Close();
        }

        return dotnet!;
    }

    /// <summary>
    /// <paramref name="app"/>의 red 기록을 만든다. 손으로 쓰지 않고, 다른 자리에서 사용자처럼 만든다. 모든 property가 떨어지고 기록이 property마다 하나여야 한다. 뒤에 여는 자리마다 이 기록을 둔다(사용자는 커밋해 둔다).
    /// 기록이 정말 쓰였는지는 판정이 본다. 하나라도 proven이 아니면 틀린 판정이다.
    /// </summary>
    void MakeRed(App app, Column column)
    {
        Console.Error.WriteLine($"speed: {app.Name}: recording a red for every property with {column.Name}");
        var site = Open(column, app);
        try
        {
            var ran = site.MakeRed();
            var (failed, made) = (Report.Read(ran.Output).Answers.Count(a => a.Value.Verdict == Verdict.Failed), site.Records());
            if (ran.ExitCode != 1 || failed != app.Expected.Count || made.Count != app.Expected.Count)
                throw new NotMeasuredException($"{column.Name} test --record on {app.Name} without its implementation ended with exit code {ran.ExitCode}, {failed} failures and {made.Count} red records for {app.Expected.Count} properties. Its error output ends with:\n{ran.Tail()}");
            records[(column.Home, app.Name)] = made;
        }
        finally
        {
            site.Close();
        }
    }

    public void Measure(App app)
    {
        foreach (var column in columns.Where(c => c.Red).DistinctBy(c => c.Home)) MakeRed(app, column);
        if (!app.Timed)
        {
            Check(app);
            return;
        }

        // 재자마자 자리를 닫으므로, 다음 first를 잴 때는 어느 열이 켜 둔 프로그램도 없다. 사용자마다 하나만 켜 두고 여러 앱이 함께 쓰는 프로그램이 있어도 처음이다.
        for (var round = -1; round < rounds && situations.Contains(First); round++)
        {
            Say(app, First, round);
            foreach (var column in Order(columns, Math.Max(round, 0)))
            {
                var site = Open(column, app);
                Test(app, column, site, First, timed: round >= 0);
                site.Close();
            }
        }

        string[] others = [.. situations.Where(s => s != First)];
        if (others.Length == 0) return;
        Dictionary<Column, Site> open = [];
        try
        {
            Console.Error.WriteLine($"speed: {app.Name}: warming up");
            foreach (var column in columns) Test(app, column, open[column] = Open(column, app), WarmUp, timed: false);
            for (var round = -WarmUps; round < rounds; round++)
            {
                Say(app, string.Join(", ", others), round);
                var timed = round >= 0;
                Column[] order = [.. Order(columns, Math.Max(round, 0))];
                foreach (var (situation, undo, edits) in EditsOf(app).Where(e => others.Contains(e.Situation)))
                {
                    foreach (var column in order)
                    {
                        // 재는 회는 첫 고침부터 차례로, 재지 않는 회는 끝의 고침들을 쓴다.
                        open[column].Change(edits[(round + edits.Count) % edits.Count]);
                        Test(app, column, open[column], situation, timed);
                    }

                    // 이 부름이 성공해야 다음 고침도, again도 "성공한 뒤"가 된다.
                    foreach (var column in order)
                    {
                        open[column].Change(null);
                        Test(app, column, open[column], undo, timed);
                    }
                }

                if (others.Contains(Start))
                    foreach (var column in order) Add(app, column, Start, open[column].Nothing(!timed).With(null), timed);
                if (others.Contains(Again))
                    foreach (var column in order) Test(app, column, open[column], Again, timed);
            }

            Look(app, open);
        }
        finally
        {
            foreach (var site in open.Values) site.Close();
        }
    }

    /// <summary>
    /// 답만 보는 앱. 시간을 재지 않으므로 --situations와 --rounds를 따르지 않고 열마다 이어서 부른다: 처음, 다시, 고침마다 고친 뒤, 제품과 테스트를 저마다 다 고쳐 본 다음 되돌린 뒤.
    /// </summary>
    void Check(App app)
    {
        Dictionary<Column, Site> open = [];
        try
        {
            foreach (var column in columns)
            {
                Console.Error.WriteLine($"speed: {app.Name}: checking the answers of {column.Name}");
                var site = open[column] = Open(column, app);
                Test(app, column, site, WarmUp, timed: false);
                Test(app, column, site, Again, timed: false);
                foreach (var (situation, undo, edits) in EditsOf(app))
                {
                    foreach (var edit in edits)
                    {
                        site.Change(edit);
                        Test(app, column, site, situation, timed: false);
                    }

                    site.Change(null);
                    Test(app, column, site, undo, timed: false);
                }
            }

            Look(app, open);
        }
        finally
        {
            foreach (var site in open.Values) site.Close();
        }
    }

    /// <summary>열마다 켜 둔 프로그램을 세고, 모두 쉬게 둔 뒤에 그 메모리를 본다. 쉬는 동안 끝난 프로그램은 메모리에 들지 않는다.</summary>
    void Look(App app, Dictionary<Column, Site> open)
    {
        Thread.Sleep(Settle);
        var left = columns.ToDictionary(column => column, column => open[column].Left());
        Console.Error.WriteLine($"speed: {app.Name}: resting for {RestSeconds} seconds");
        Thread.Sleep(TimeSpan.FromSeconds(RestSeconds));
        foreach (var column in columns) Left.Add(new(app.Name, column.Name, left[column], open[column].Memory()));
    }

    void Say(App app, string what, int round) => Console.Error.WriteLine($"speed: {app.Name}: {what}, {(round < 0 ? "a round that is not timed" : $"round {round + 1} of {rounds}")}");

    Site Open(Column column, App app) => new(column, app, Path.Combine(work, column.Home.Name, (++sites).ToString(CultureInfo.InvariantCulture)), family, column.Red ? records.GetValueOrDefault((column.Home, app.Name)) : null);

    void Test(App app, Column column, Site site, string situation, bool timed)
    {
        var ran = site.Test(watched: !timed);
        var report = column.Judges ? Report.Read(ran.Output) : null;
        Add(app, column, situation, ran.With(report), timed);
        Readings.Add(new(app, situation, column.Name, site.State, ran.ExitCode, report, column.Red));
        // 리포트를 내지 못한 까닭은 명령의 오류 출력에 있다. 열마다 한 번만 보인다.
        if (report?.Problem is not null && explained.Add(column))
            Console.Error.WriteLine($"speed: {column.Name} gave {report.Problem} on {app.Name} with exit code {ran.ExitCode}. Its error output ends with:\n{ran.Tail()}");
        if (situation is First or WarmUp) SamePackages(app, column, site);
    }

    /// <summary>모든 열이 같은 패키지로 앱을 빌드해야 견줄 수 있다. 열마다 NuGet 캐시가 따로라 저마다 고른다. 첫 열은 dotnet test라 언제나 결과를 남긴다.</summary>
    void SamePackages(App app, Column column, Site site)
    {
        if (site.Packages() is not { } chosen) WithoutPackages.Add(column.Name);
        else if (!packages.TryAdd(app.Name, chosen) && !chosen.SequenceEqual(packages[app.Name])) throw new NotMeasuredException($"restore chose other packages for {app.Name} in {column.Name} than in the first column.");
    }

    void Add(App app, Column column, string situation, Ran ran, bool timed)
    {
        if (!values.TryGetValue((app.Name, situation, column), out var runs)) values[(app.Name, situation, column)] = runs = ([], []);
        if (timed) runs.Timed.Add(ran);
        else runs.Peaks.Add(ran.Peak);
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
    /// <summary>장비가 만든 폴더를 지운다. git은 객체를 읽기 전용으로 두므로 풀고 지운다. 방금 끝낸 프로세스가 파일을 잠시 쥐고 있을 수 있어 다시 해 본다.</summary>
    public static void Delete(string folder)
    {
        for (var attempt = 1; Directory.Exists(folder); attempt++)
        {
            try
            {
                foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                    if (file.IsReadOnly) file.IsReadOnly = false;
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
