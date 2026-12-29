using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #236: 테스트 프로젝트가 적은 시험용 자리를 명령이 읽는 곳(<see cref="AllowedPlaces"/>). 무엇을 받고 무엇을 거절하는지와, 틀린 코드를 돌리는 실행이 일을 막으면서 권하는 속성을 그대로 적으면 명령이 받고 그 일이 되는지를 본다.
/// 막고 권하는 것은 엔진(OutsideGuard)이다. 환경 변수를 시작할 때 한 번 읽으므로 작은 프로그램을 자식 프로세스로 띄워 본다.
/// </summary>
[TestClass]
public sealed class AllowedPlacesTests
{
    /// <summary>
    /// 자식 프로그램. 어셈블리의 이름이 이 시험과 같아 엔진의 internal을 쓴다. 인자는 할 일을 줄마다 적은 파일이다. 감싼 코드가 부르기 전에 하는 대로 알리기만 하고 부르지는 않는다: 허락한 뒤에도 바깥에 닿지 않는다.
    /// 일마다 막힌 일과 권한 속성을 말하고, 막히지 않았으면 비운다.
    /// </summary>
    const string Program = """
        namespace Outside;

        using System.IO;
        using System.Net;
        using System.Text.Json;

        static class Program
        {
            static void Main(string[] args)
            {
                // 생성된 모듈 초기화가 하는 일.
                StubRun.Prepare();
                foreach (var line in File.ReadAllLines(args[0]))
                {
                    var (what, place) = Tell(line);
                    Console.WriteLine($"{JsonEncodedText.Encode(line)}\t{JsonEncodedText.Encode(what)}\t{JsonEncodedText.Encode(place ?? "")}");
                }
            }

            // "하는 일=값 | 하는 일=값". 진짜 코드가 바꿔서 이 실행에 없는 것으로 치는 파일을 보면, 던지지 않아도 막힌 일로 알린다.
            static (string What, string? Place) Tell(string line)
            {
                StubRun.ForgetUnowned();
                try
                {
                    foreach (var one in line.Split(" | "))
                        ((Action<string, object?>)AppContext.GetData("Proofmark.Disk")!)(one.Split('=')[0], one.Split('=', 2) is [_, var value] ? Value(value) : null);
                }
                catch (Exception error) when (StubBlockedException.In(error) is { } stopped)
                {
                    return (stopped.What, stopped.Place);
                }

                return StubRun.Unowned.Traces.Withheld is { } path ? OutsideGuard.Withheld(path) : ("", null);
            }

            // 앞의 두 글자가 형식이다.
            static object Value(string text) => (text[..2], text[2..]) switch
            {
                ("s:", var value) => value,
                ("i:", var value) => int.Parse(value),
                ("p:", var value) => IPEndPoint.Parse(value),
                ("a:", var value) => IPAddress.Parse(value),
                ("c:", var value) => new Npgsql.NpgsqlConnection(value),
                _ => throw new InvalidOperationException(text),
            };
        }
        """;

    /// <summary>이름만 같은 드라이버. 엔진은 형식의 이름과 어셈블리의 이름으로 알아본다.</summary>
    const string Driver = """
        namespace Npgsql;

        using System.Data;
        using System.Data.Common;

        public sealed class NpgsqlConnection(string source) : DbConnection
        {
            [System.Diagnostics.CodeAnalysis.AllowNull] public override string ConnectionString { get => ""; set { } }
            public override string DataSource => source;
            public override string Database => "";
            public override string ServerVersion => "";
            public override ConnectionState State => ConnectionState.Closed;
            public override void ChangeDatabase(string name) { }
            public override void Close() { }
            public override void Open() { }
            protected override DbTransaction BeginDbTransaction(IsolationLevel level) => throw new NotSupportedException();
            protected override DbCommand CreateDbCommand() => throw new NotSupportedException();
        }
        """;

    /// <summary>적으면 되는 일. 막으면서 속성을 권해야 한다. 서로의 허락으로 풀리지 않게 저마다 다른 폴더, 이름, 포트를 쓴다. "@/"는 이 시험의 폴더다.</summary>
    static IEnumerable<string> Allowable =>
    [
        "own=s:@/own/file",
        "open=s:@/open/file",
        "remove=s:@/remove/file",
        "remove=s:@/remove-folder/deep",
        "own=s:@/dots/deep/../file",
        "own=s:@/link/file",
        "into=s:@/into",
        "see=s:@/see/changed",
        "sqlite-flags=i:6 | sqlite-open=s:@/sqlite/db",
        "own=s:@/project/data/file",

        "connection=c:ported.invalid:5432",
        "connection=c:tcp://url.invalid:5432",
        "connection=c:named.invalid",
        "connection=c:localhost:5401",
        "connection=c:127.0.0.1:5402",
        "connection=c:[::1]:5403",
        "connection=c:192.0.2.11:5432",
        "connection=c:[2001:db8::11]:5432",
        "postgres-socket=p:192.0.2.12:5432",
        "postgres-socket=p:[2001:db8::12]:5432",
        "postgres-socket=p:127.0.0.1:5404",
        "postgres-socket=p:[::1]:5405",

        "host=p:127.0.0.1:8081 | block:listen on a socket",
        "host=p:[::1]:8082 | block:listen on a socket",
        "host=p:192.0.2.13:8083 | block:listen on a socket",
        "host=p:0.0.0.0:8084 | block:listen on a socket",
        "host=p:[::]:8085 | block:listen on a socket",

        "name-address=s:address.invalid",
        "name-address=s:dotted.invalid.",
        "name-entry=s:entry.invalid",
        "name-entry=a:192.0.2.14",
        "name-entry=a:2001:db8::14",
        "name-record=s:record.invalid",
        "name-record=s:192.0.2.15",
    ];

    /// <summary>
    /// 권할 것이 없을 수 있는 일. 그 폴더를 적으면 명령이 거절하거나(빌드 출력을 담은 프로젝트 폴더, 임시 폴더, 홈 폴더), 적을 방법이 없거나(";"이 든 이름, 범위를 붙인 주소), 이 컴퓨터의 서버를 모두 허락하게 된다(포트 없는
    /// localhost). HOMEFILE과 TEMPFILE은 그 폴더에 바로 있는 파일이고, HERE는 이 컴퓨터의 이름이다.
    /// </summary>
    static IEnumerable<string> Others =>
    [
        "own=s:@/project/settings.json",
        "open=s:@/project/settings.json",
        "remove=s:@/project/settings.json",
        "remove=s:@/project/kept",
        "into=s:@/project",
        "see=s:@/project/changed",
        "sqlite-flags=i:6 | sqlite-open=s:@/project/db",
        "own=s:TEMPFILE",
        "own=s:HOMEFILE",
        "own=s:@/one;two/file",

        "connection=c:localhost",
        "connection=c:127.0.0.1",
        "connection=c:.",
        "connection=c:/var/run/postgresql",
        "postgres-socket=p:[fe80::1%3]:5432",
        "host=p:[fe80::1%3]:8086 | block:listen on a socket",
        "host=p:0.0.0.0:0 | block:listen on a socket",
        "host=p:192.0.2.16:80 | block:connect a socket",

        "name-entry=a:fe80::1%3",
        "name-record=s:localhost",
        "name-record=s:127.0.0.1",
        "name-record=s:::1",
        "name-record=s:HERE",
        "block:start another process",
    ];

    /// <summary>이 명령 전부터 있던 파일들. project는 테스트 프로젝트의 폴더이고, 그 안의 bin이 테스트 앱의 출력 폴더다.</summary>
    static readonly string[] Old =
    [
        "own/file", "open/file", "remove/file", "remove-folder/deep/leaf", "dots/file", "dots/deep/leaf", "behind/file", "into/file", "see/changed", "sqlite/db", "one;two/file",
        "project/data/file", "project/settings.json", "project/kept/leaf", "project/changed", "project/db",
    ];

    /// <summary>앞의 것 가운데 진짜 코드가 이 명령에서 바꾼 것.</summary>
    static readonly string[] Changed = ["see/changed", "project/changed"];

    /// <summary>폴더들과 두 번 돌린 답: 아무것도 허락하지 않은 때와, 그때 권한 것을 모두 허락한 때.</summary>
    sealed class World
    {
        readonly string root = FolderCopy.Real(Directory.CreateTempSubdirectory("proofmark-allowed-places-").FullName);
        readonly string temporary = Path.Combine(Path.GetTempPath(), "proofmark-allowed-places-" + Guid.NewGuid().ToString("N"));
        readonly string? home = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).EnumerateFiles().MinBy(static file => file.LastWriteTimeUtc)?.FullName;
        readonly DateTime began;

        public World()
        {
            foreach (var folder in (string[])["copy", "project/bin", "temporary"]) Directory.CreateDirectory(At(folder));
            foreach (var file in Old.Select(At))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "real");
            }

            File.WriteAllText(temporary, "real");
            FolderCopy.Link(At("link"), At("behind"));
            Thread.Sleep(30);
            began = DateTime.UtcNow;
            Thread.Sleep(30);
            foreach (var file in Changed) File.WriteAllText(At(file), "changed");

            var (program, driver) = Images.Value;
            File.WriteAllBytes(At("copy/Proofmark.Cli.Tests.dll"), program);
            File.WriteAllBytes(At("copy/Npgsql.dll"), driver);
            File.Copy(typeof(Prop).Assembly.Location, At("copy/Proofmark.dll"));
            File.WriteAllText(At("copy/Proofmark.Cli.Tests.runtimeconfig.json"), "{\"runtimeOptions\":{\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"" + Environment.Version.ToString(3) + "\"}}}"); // glossary-ignore: .NET의 설정 파일
            File.WriteAllLines(At("lines"), Allowable.Concat(Others).Select(With));

            Before = Run([]);
            // 저마다 따로 적어 본다. 하나가 거절되면 함께 적은 것이 모두 거절된다.
            var places = Before.Values.Select(static stop => stop.Place).Where(static place => place.Length > 0).Distinct().ToList();
            foreach (var place in places)
            {
                try
                {
                    Of([place]).Dispose();
                }
                catch (InvalidOperationException error)
                {
                    Refused[place] = error.Message;
                }
            }

            After = Run([.. places.Where(place => !Refused.ContainsKey(place))]);
        }

        /// <summary>일마다 막힌 일과 권한 속성. 막히지 않았으면 비어 있다.</summary>
        public Dictionary<string, (string What, string Place)> Before { get; }

        public Dictionary<string, (string What, string Place)> After { get; }

        /// <summary>권한 속성 가운데 명령이 거절한 것과 그 까닭.</summary>
        public Dictionary<string, string> Refused { get; } = [with(StringComparer.Ordinal)];

        string At(string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

        public string With(string line) => line.Replace("@/", root + Path.DirectorySeparatorChar, StringComparison.Ordinal).Replace("TEMPFILE", temporary, StringComparison.Ordinal).Replace("HOMEFILE", home, StringComparison.Ordinal).Replace("HERE", Environment.MachineName, StringComparison.Ordinal);

        public void Delete()
        {
            File.Delete(temporary);
            Directory.Delete(root, recursive: true);
        }

        /// <summary>권한 "속성=값"을 테스트 프로젝트에 적어 빌드한 앱에서, 명령이 읽는다.</summary>
        AllowedPlaces Of(List<string> places)
        {
            string Values(string name) => string.Join(';', places.Where(place => place.StartsWith(name + "=", StringComparison.Ordinal)).Select(place => place[(name.Length + 1)..]));
            return Written(At("project/bin"), Values(ResultFormat.StubHosts), Values(ResultFormat.StubFolders));
        }

        /// <summary>CLI가 stub 호스트에 주는 것(CLI의 HostRun) 가운데 자리에 닿는 것을 주고 돌린다.</summary>
        Dictionary<string, (string What, string Place)> Run(List<string> allowed)
        {
            using var places = Of(allowed);
            places.Copy(At("masters"), began);
            File.WriteAllLines(At("shadows"), places.Sent.Select(static sent => JsonSerializer.Serialize((string?[])[sent.Key, sent.Value])));
            File.WriteAllText(At("plan"), """{"single":false,"without":[],"products":{},"properties":[]}""");
            File.WriteAllText(At("left-before"), "");
            Dictionary<string, string?> variables = new(StringComparer.Ordinal)
            {
                [ResultFormat.StubVariable] = "0",
                [ResultFormat.StubPlanVariable] = At("plan"),
                [ResultFormat.StubDiskVariable] = string.Create(CultureInfo.InvariantCulture, $"{began.Ticks}\n{At("copy")}\n{At("project/bin")}"),
                [ResultFormat.StubPathsVariable] = $"{At("stops")}\n{At("made")}\n{At("left-before")}",
                [ResultFormat.StubAllowVariable] = places.Lines,
                [ResultFormat.StubShadowVariable] = $"{At("sent")}\n{At("shadows")}\n",
                [ResultFormat.StubTemporaryVariable] = At("temporary"),
                [OperatingSystem.IsWindows() ? "TEMP" : "TMPDIR"] = At("temporary"),
                [OperatingSystem.IsWindows() ? "TMP" : "TMPDIR"] = At("temporary"),
            };
            var (exitCode, stdout, errors) = Harness.Process("dotnet", ["exec", At("copy/Proofmark.Cli.Tests.dll"), At("lines")], variables, root);
            Assert.AreEqual(0, exitCode, errors);
            static string Read(string text) => JsonDocument.Parse($"\"{text}\"").RootElement.GetString()!;
            return Encoding.UTF8.GetString(stdout).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimEnd('\r').Split('\t')).ToDictionary(static line => Read(line[0]), static line => (Read(line[1]), Read(line[2])), StringComparer.Ordinal);
        }
    }

    static readonly Lazy<(byte[] Program, byte[] Driver)> Images = new(static () =>
    {
        var driver = Sample.Compilation([("/repo/Driver.cs", Driver)], "Npgsql");
        var program = Sample.Compilation([("/repo/Program.cs", Program)], "Proofmark.Cli.Tests", [driver.ToMetadataReference()]);
        // 이 시험의 어셈블리는 이름이 같아 참조할 수 없다.
        return (Emit(program.WithReferences(program.References.Where(static one => Path.GetFileNameWithoutExtension(one.Display) != "Proofmark.Cli.Tests")).WithOptions(program.Options.WithOutputKind(OutputKind.ConsoleApplication))), Emit(driver));
    });

    static byte[] Emit(Compilation compiled)
    {
        using var image = new MemoryStream();
        var emitted = compiled.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    }

    static readonly Lazy<World> Only = new(static () => new());

    [ClassCleanup]
    public static void Delete()
    {
        if (Only.IsValueCreated) Only.Value.Delete();
    }

    /// <summary>막으면서 권한 속성을 테스트 프로젝트에 그대로 적으면 명령이 받고, 다시 하면 막히지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(Allowable))]
    public void Setting_that_a_stop_names_is_taken_and_lets_the_thing_through(string told)
    {
        var (what, place) = Only.Value.Before[Only.Value.With(told)];
        Assert.AreNotEqual("", what, "Precondition: it is stopped.");
        Assert.AreNotEqual("", place, what);
        Helps(told);
    }

    /// <summary>적어도 명령이 받지 않거나 여전히 막히는 일에는 아무것도 권하지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(Others))]
    public void Stop_names_no_setting_that_would_not_help(string told)
    {
        if (told.Contains("HOMEFILE", StringComparison.Ordinal) && Only.Value.With(told).EndsWith(':')) Assert.Inconclusive("The home folder has no file of its own.");
        Assert.AreNotEqual("", Only.Value.Before[Only.Value.With(told)].What, "Precondition: it is stopped.");
        Helps(told);
    }

    /// <summary>권한 것이 있으면, 명령이 받고 그 일이 된다.</summary>
    static void Helps(string told)
    {
        var place = Only.Value.Before[Only.Value.With(told)].Place;
        if (place.Length == 0) return;
        Assert.AreEqual("", Only.Value.Refused.GetValueOrDefault(place, ""), $"The stop names {place}, and the command refuses it.");
        Assert.AreEqual("", Only.Value.After[Only.Value.With(told)].What, $"The project allows {place}, and it is still stopped.");
    }

    /// <summary>두 속성을 적어 빌드한 테스트 앱을 그 출력 폴더에 두고, 명령이 읽게 한다.</summary>
    static AllowedPlaces Written(string output, string hosts, string folders)
    {
        var metadata = typeof(AssemblyMetadataAttribute).GetConstructor([typeof(string), typeof(string)])!;
        PersistedAssemblyBuilder app = new(new("App"), typeof(object).Assembly, [new(metadata, [ResultFormat.StubHosts, hosts]), new(metadata, [ResultFormat.StubFolders, folders])]);
        app.DefineDynamicModule("App");
        app.Save(Path.Combine(output, "App.dll"));
        return AllowedPlaces.Of(new(output, "App", "", "App", output, output, [], (Dictionary<string, string>)[], [], 0));
    }

    /// <summary>한 폴더 안에 테스트 앱의 출력 폴더 bin을 두고 읽게 한 뒤 지운다.</summary>
    static void In(Action<string> look)
    {
        var root = Harness.NewDirectory();
        try
        {
            root.CreateSubdirectory("bin");
            look(root.FullName);
        }
        finally
        {
            Harness.Delete(root);
        }
    }

    static AllowedPlaces OfHosts(string root, string hosts) => Written(Path.Combine(root, "bin"), hosts, "");

    static AllowedPlaces OfFolders(string root, string folders) => Written(Path.Combine(root, "bin"), "", folders);

    /// <summary>서버 하나의 이름이나 주소. 이 컴퓨터의 것이나 모든 주소를 뜻하는 것이면 포트도 적는다.</summary>
    [TestMethod]
    [DataRow("db.invalid")]
    [DataRow("db.invalid:5432")]
    [DataRow("192.0.2.1")]
    [DataRow("192.0.2.1:5432")]
    [DataRow("2001:db8::7")]
    [DataRow("[2001:db8::7]:5432")]
    [DataRow("localhost:5432")]
    [DataRow("127.0.0.1:5432")]
    [DataRow("[::1]:5432")]
    [DataRow("0.0.0.0:8080")]
    [DataRow("[::]:8080")]
    [DataRow("db.invalid:5432;localhost:5432;0.0.0.0:8080")]
    public void One_server_is_taken(string hosts) => In(root =>
    {
        using var places = OfHosts(root, hosts);
        Assert.AreEqual(hosts + "\n", places.Lines);
        Assert.IsEmpty(places.Problems);
    });

    /// <summary>포트가 없으면 이 컴퓨터에서 개발에 쓰는 DB와 서비스까지 모두 허락하게 된다.</summary>
    [TestMethod]
    [DataRow("localhost")]
    [DataRow("LocalHost")]
    [DataRow("127.0.0.1")]
    [DataRow("127.0.0.2")]
    [DataRow("::1")]
    [DataRow("[::1]")]
    [DataRow("db.invalid:5432;localhost")]
    public void This_computer_without_a_port_is_refused(string hosts) => In(root =>
    {
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => OfHosts(root, hosts));
        StringAssert.StartsWith(error.Message, $"ProofmarkStubHosts has '{hosts.Split(';')[^1]}' without a port, which is every database and service on this computer.", StringComparison.Ordinal);
    });

    /// <summary>포트가 없는 0.0.0.0과 [::]는 서버 하나가 아니다. 여럿을 뜻하는 글자가 든 것도 그렇다.</summary>
    [TestMethod]
    [DataRow("0.0.0.0")]
    [DataRow("[::]")]
    [DataRow("::")]
    [DataRow("*")]
    [DataRow("*:8080")]
    [DataRow("*.invalid")]
    [DataRow("192.0.2.0/24")]
    [DataRow("http://db.invalid")]
    [DataRow("fe80::1%3")]
    [DataRow("one two")]
    [DataRow("db.invalid:5432;0.0.0.0")]
    public void More_than_one_server_is_refused(string hosts) => In(root =>
    {
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => OfHosts(root, hosts));
        StringAssert.StartsWith(error.Message, $"ProofmarkStubHosts has '{hosts.Split(';')[^1]}'. Give one host, such as localhost:5432.", StringComparison.Ordinal);
    });

    /// <summary>폴더의 이름. "@"는 bin을 담은 폴더, "~"는 홈 폴더, TEMP는 임시 폴더, ROOT는 드라이브의 가장 위다.</summary>
    static string FolderOf(string root, string written) => written.Replace("@", root, StringComparison.Ordinal).Replace("~", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.Ordinal)
        .Replace("TEMP", Path.TrimEndingDirectorySeparator(Path.GetTempPath()), StringComparison.Ordinal).Replace("ROOT", Path.GetPathRoot(root), StringComparison.Ordinal).Replace('/', Path.DirectorySeparatorChar);

    /// <summary>시험용으로 만든 폴더. 아직 없으면 받되 알린다.</summary>
    [TestMethod]
    [DataRow("@/data")]
    [DataRow("@/data/")]
    [DataRow("@/data;@/bin/data")]
    public void Folder_made_for_tests_is_taken(string folders) => In(root =>
    {
        var written = FolderOf(root, folders);
        using var places = OfFolders(root, written);
        Assert.AreEqual("\n" + written, places.Lines);
        Assert.AreEqual(string.Join("\n", written.Split(';').Select(static folder => $"ProofmarkStubFolders names {folder}, and there is no such folder, so it allows nothing. Check the name.")), string.Join("\n", places.Problems));
        foreach (var folder in written.Split(';')) Directory.CreateDirectory(folder);
        Assert.IsEmpty(places.Problems);
    });

    /// <summary>다른 프로그램이 쓰는 폴더(홈, 임시, 시스템)와 빌드 출력, 그것을 담은 폴더. stub 호스트마다 통째로 베끼게 된다.</summary>
    [TestMethod]
    [DataRow("@")]
    [DataRow("@/bin")]
    [DataRow("@/bin/")]
    [DataRow("@/data/..")]
    [DataRow("~")]
    [DataRow("~/..")]
    [DataRow("TEMP")]
    [DataRow("TEMP/")]
    [DataRow("ROOT")]
    [DataRow("data")]
    [DataRow("@/data;@/bin")]
    public void Folder_that_others_use_is_refused(string folders) => In(root =>
    {
        var written = FolderOf(root, folders);
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => OfFolders(root, written));
        StringAssert.StartsWith(error.Message, $"ProofmarkStubFolders has '{written.Split(';')[^1]}', which is or holds a folder that other programs use (your home folder, the temporary folder, a system folder) or the build output.", StringComparison.Ordinal);
    });

    /// <summary>링크를 거쳐 적어도 같은 폴더다. macOS의 임시 폴더는 늘 링크를 거친다(/var는 /private/var로 간다).</summary>
    [TestMethod]
    public void Folder_that_others_use_is_refused_through_a_link() => In(root =>
    {
        var link = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "project")).FullName, "link");
        FolderCopy.Link(link, root);
        Assert.ThrowsExactly<InvalidOperationException>(() => OfFolders(root, link));
    });

    /// <summary>Windows와 macOS에서는 대소문자가 달라도 같은 폴더다.</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Linux)]
    public void Folder_that_others_use_is_refused_in_another_case() => In(root => Assert.ThrowsExactly<InvalidOperationException>(() => OfFolders(root, Path.Combine(root, "BIN"))));
}
