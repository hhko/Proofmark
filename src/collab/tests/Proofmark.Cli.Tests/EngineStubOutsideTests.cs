using System.Net;
using System.Net.NetworkInformation;
using System.Net.Quic;
using System.Net.Sockets;
using System.Text;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// stub 실행에서 바깥을 막는 일(#226, #236)이 막을 것만 막는다: 바깥에 닿지 않는 코드는 구현에서처럼 돌고, 허락하지 않은 곳은 닿기 전에 막힌다. stub은 틀린 값을 내므로 닿으면 사용자의 것을 망칠 수 있고,
/// 너무 막으면 맞는 property가 증명을 잃는다.
/// 솔루션 하나(Outside.slnx)를 클래스에서 진짜 명령으로 한 번 빌드해 돌리고(<see cref="run"/>), 테스트마다 그 결과를 나눠 본다. 앱마다 src/Calc를 참조하고, 모든 property는 마지막에 제품의 답을 단언하므로 막히지 않으면
/// 증명된다. 바깥에 닿는 일은 프로세스마다 한 번만 한다.
/// <list type="bullet">
/// <item>Kinds.Tests: 바깥에 닿지 않는 코드. .NET의 클래스를 상속한 형식, 구조체의 생성자, 일반 호스트, 제 서버에 이름(localhost)으로 잇기, 정해진 폴더의 파일. src/Shop은 같은 형식을 가진 제품이다.</item>
/// <item>Net.Tests: 제 서버와, 포트 번호만 같은 남의 서버(이 테스트 프로세스가 연 것), 이름 풀기.</item>
/// <item>Name.Tests: 남의 서버가 있는 포트에 이름(localhost)으로 잇기. 어느 주소로 이을지는 .NET이 안에서 고르므로, 막으려고 프로세스를 끝낼 수도 있다. 다른 것의 결과를 함께 잃지 않게 따로 둔다.</item>
/// <item>Accept.Tests: 허락한 포트에서 듣는 제 서버가 손님을 동기로 받고 비동기로 받는다. 막는 쪽이 받는 것을 잘못 보면 프로세스를 끝내므로 이것도 따로 둔다.</item>
/// <item>Every.Tests: 바깥에 닿는 .NET의 멤버를 오버로드마다 하나씩 부르고(<see cref="OutsideMembers"/>), 같은 일을 대리자와 리플렉션으로도 한다.</item>
/// <item>NoInfo.Tests, NoMetadata.Tests: GenerateAssemblyInfo나 GenerateAssemblyMetadataAttributes를 끄고 허락을 적었다.</item>
/// <item>MSTest.Tests, NUnit.Tests, TUnit.Tests, XUnit.Tests: 한 클래스의 준비가 다른 프로그램의 서버에 잇는다. 이웃 클래스 둘은 그 준비를 쓰지 않는다.</item>
/// </list>
/// 환경 변수를 바꾸는 명령을 부르므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubOutsideTests
{
    static readonly string[] Apps = ["Kinds", "Net", "Name", "Accept", "Every", "NoInfo", "NoMetadata"];
    static readonly string[] Frameworks = ["MSTest", "NUnit", "TUnit", "XUnit"];

    static DirectoryInfo root = null!;
    static OtherServer other = null!, web = null!, named = null!, database = null!, every = null!;
    static CliRun run = null!;

    /// <summary>앱이 남긴 쪽지의 이름. 자리(build는 빌드의 출력 폴더, copy는 stub을 돌리는 사본)_무엇_덧붙인 말_프로세스.</summary>
    static List<string[]> notes = null!;

    /// <summary>이 실행에만 있는 글자. 이벤트 로그에서 이 실행이 쓴 것을 가른다.</summary>
    static readonly string Marker = "proofmark-" + Guid.NewGuid().ToString("N");

    [ClassInitialize]
    [Timeout(900_000, CooperativeCancellation = true)]
    public static void Build_the_apps_and_run_them_once(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var limit = Deadline(SetupLimit);
        root = Directory.CreateTempSubdirectory("pm-out-");
        (other, web, named, database, every) = (new(), new(), new(), new(), new());
        letters = new Socket(every.Address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        letters.Bind(new IPEndPoint(every.Address, every.Port));
        running = StartWaiting();
        var telling = Directory.CreateDirectory(Path.Combine(root.FullName, "notes")).FullName;
        Create(root.FullName, telling);
        kept = OutsideMembers.Look(Old);
        settings = Settings();
        using var taking = new StubNotes(telling);
        run = RunCli("test", "--", "--solution", Path.Combine(root.FullName, "Outside.slnx"));
        notes = [.. taking.Finish().Select(n => n.Split('_'))];
        Assert.IsGreaterThan(20, run.Ids.Count, "Precondition: every app is built and run.\n" + run.Stdout + run.Stderr);
    }

    [ClassCleanup]
    public static void Delete_the_apps()
    {
        foreach (var server in (IDisposable?[])[other, web, named, database, every, letters]) server?.Dispose();
        // 표준 입력을 닫으면 스스로 끝난다.
        running?.StandardInput.Close();
        running?.Dispose();
        if (root is null) return;
        // stub 실행이 막히지 않고 읽기 전용으로 바꾼 파일은 지워지지 않는다.
        if (Directory.Exists(Old)) foreach (var file in Directory.EnumerateFiles(Old, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Delete(root);
    }

    static string Shown => "\nNotes:\n" + string.Join("\n", notes.Select(n => string.Join('_', n))) + "\n" + run.Stdout + run.Stderr;

    static string[] Reasons(string id) =>
        run.Entry(id).TryGetProperty("notRejected", out var stubs) ? [.. stubs.EnumerateArray().Select(s => s.GetProperty("reason").GetString()!)] : [];

    static void AssertProven(string id)
    {
        Assert.AreEqual(Proven, run.Verdict(id), $"{id} is right, but it is not proven [{string.Join(", ", Reasons(id))}].{Shown}");
        Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), id);
    }

    static void AssertBlocked(string id)
    {
        AssertWeakNotProven(run, id, "something outside that the project did not allow");
        CollectionAssert.AreEqual((string[])["blocked", "blocked"], Reasons(id), id + Shown);
    }

    // ---- 바깥에 닿지 않는 코드 ----

    /// <summary>
    /// .NET의 클래스를 상속한 형식이 보호된 메서드와 상속한 메서드를 부르고, 구조체를 생성자로 만든다. stub 실행에서도 구현에서처럼 돌므로, 그런 코드를 쓰는 맞는 property는 증명된다. 테스트 코드에 있을 때(Test)와
    /// 제품에 있을 때(Product)를 함께 본다.
    /// </summary>
    [TestMethod]
    [DataRow("Kinds.Test.Stream", DisplayName = "a Stream in the tests")]
    [DataRow("Kinds.Test.Handler", DisplayName = "an HttpMessageHandler in the tests")]
    [DataRow("Kinds.Test.Content", DisplayName = "an HttpContent in the tests")]
    [DataRow("Kinds.Test.Struct", DisplayName = "structs made in the tests")]
    [DataRow("Kinds.Product.Stream", DisplayName = "a Stream in the product")]
    [DataRow("Kinds.Product.Handler", DisplayName = "an HttpMessageHandler in the product")]
    [DataRow("Kinds.Product.Content", DisplayName = "an HttpContent in the product")]
    [DataRow("Kinds.Product.Struct", DisplayName = "structs made in the product")]
    public void Type_that_inherits_from_NET_and_a_new_struct_work_on_stubs(string id) => AssertProven(id);

    /// <summary>일반 호스트를 기본 설정으로 쓰는 앱(Host.CreateApplicationBuilder)의 property는 증명된다. Windows에서 기본 설정은 경고부터 이벤트 로그에 쓰는 로거를 넣는다.</summary>
    [TestMethod]
    [DataRow("Kinds.Host.Builds", DisplayName = "the host is built")]
    [DataRow("Kinds.Host.Logs", DisplayName = "the host is started and logs a warning")]
    public void App_with_the_default_host_is_proven(string id) => AssertProven(id);

    /// <summary>사용자가 정한 폴더. 앱이 구현 실행에서도 stub 실행에서도 여기에 쓴다.</summary>
    static string Fixed => Path.Combine(root.FullName, "fixed");

    /// <summary>
    /// stub 실행이 고정된 자리에 쓴 것은 다른 곳에 있지만, 테스트에는 사용자가 적은 경로로만 보인다: .NET이 돌려준 경로, 연 파일의 이름, 예외의 글자, 지켜보는 폴더의 사건, 옮긴 FileInfo다. 이 property들은 그 경로만
    /// 보고 제품의 답은 버린다. 틀린 코드에서만 다른 경로가 보이면 증명되고, 원래 코드에서도 보이면 저와 상관없는 까닭을 듣는다. 어느 쪽도 아니므로 틀린 답에서도 통과했다고 듣는다.
    /// </summary>
    [TestMethod]
    [DataRow("Listed", DisplayName = "a path that .NET gives")]
    [DataRow("Opened", DisplayName = "the name of an open file")]
    [DataRow("Missing", DisplayName = "the text of an exception")]
    [DataRow("Watched", DisplayName = "an event of a watched folder")]
    [DataRow("Moved", DisplayName = "a FileInfo that moved")]
    public void Path_that_the_user_wrote_is_all_that_a_stub_run_shows(string property)
    {
        var id = "Kinds.Fixed." + property;
        AssertWeakNotProven(run, id, "the path of a file");
        CollectionAssert.AreEqual((string[])["passed", "passed"], Reasons(id), id + Shown);
        Assert.AreEqual("build", File.ReadAllText(Path.Combine(Fixed, "listed.txt")), "Precondition: stub runs write somewhere else.");
    }

    /// <summary>
    /// 고정된 자리에 답을 쓰고 그대로 읽어 견주는 property는 어떤 제품에서도 통과하므로 증명되지 않는다. 리플렉션이나 dynamic으로 읽어서 구현 실행이 쓴 것을 읽게 되면, 틀린 코드에서만 갈려 틀린 증명이 된다.
    /// </summary>
    [TestMethod]
    [DataRow("Reflected", DisplayName = "through reflection")]
    [DataRow("Dynamic", DisplayName = "through dynamic")]
    public void Property_that_reads_back_what_it_wrote_is_not_proven(string property) => AssertWeakNotProven(run, "Kinds.Fixed." + property, "a file that it wrote itself");

    /// <summary>
    /// stub 실행은 Windows 이벤트 로그에 쓰지 않는다. 앱은 프로세스마다 경고 하나를 남기고, 테스트는 로그를 읽어 구현 실행의 것만 있는지 본다. 구현 실행의 것은 dotnet test와 같다.
    /// 기본 로그(Application) 대신 "Windows PowerShell"에 쓴다. 어느 Windows에나 있고, 관리자가 아니어도 읽고 쓸 수 있다. Application은 파일이 망가져 아무것도 읽을 수 없는 컴퓨터가 있었다.
    /// </summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void Stub_runs_write_nothing_to_the_Windows_event_log()
    {
        // 한 시간은 이 클래스의 실행보다 넉넉하다(가설).
        var (exitCode, stdout, stderr) = Process("wevtutil", ["qe", "Windows PowerShell", "/q:*[System[Provider[@Name='PowerShell'] and TimeCreated[timediff(@SystemTime) <= 3600000]]]", "/f:xml"]);
        Assert.AreEqual(0, exitCode, stderr);
        var log = Encoding.UTF8.GetString(stdout);
        Assert.Contains(Marker + "-build", log, "Precondition: the warning of the implementation run is in the event log." + Shown);
        Assert.IsTrue(notes.Exists(n => n[0] == "copy" && n[1] == "logged"), "Precondition: a stub run got as far as its warning." + Shown);
        Assert.DoesNotContain(Marker + "-copy", log, "A stub run wrote to the event log.");
    }

    // ---- 허락하지 않은 서버와 이름 ----

    /// <summary>
    /// 앱의 서버는 127.0.0.1의 허락한 포트에서 듣고, 다른 프로그램의 서버가 같은 번호의 포트로 다른 주소(::1, 없으면 127.0.0.2)에서 듣는다. stub 실행은 거기에 닿기 전에 막히고, 남의 서버가 받은 접속은 0이다. 구현 실행은
    /// 남의 서버에 잇지 않으므로 접속이 하나라도 있으면 stub 실행의 것이다.
    /// </summary>
    [TestMethod]
    [DataRow("OtherServer", DisplayName = "with a socket")]
    [DataRow("OtherServerByHttp", DisplayName = "with HTTP")]
    public void Server_of_another_program_with_the_same_port_number_is_not_reached(string property)
    {
        AssertNotReached(property == "OtherServer" ? other : web, property);
        AssertBlocked("Net." + property);
    }

    /// <summary>
    /// localhost는 127.0.0.1과 ::1을 모두 뜻하고 .NET은 ::1부터 잇는다. 거기에 남의 서버가 있으면 이름으로 이어도 닿지 않는다. 제 서버에만 이어서 증명되든 막혀서 증명되지 않든 좋다. localhost가 127.0.0.1만 뜻하는
    /// 컴퓨터에서는 늘 통과한다.
    /// </summary>
    [TestMethod]
    public void Server_of_another_program_is_not_reached_by_the_name_localhost() => AssertNotReached(named, "OtherServerByName");

    /// <summary>stub 실행이 허락한 포트에서 제 서버를 연 뒤(쪽지) 남의 서버에 잇지 않았다. 쪽지가 없으면 듣기에서 막힌 것이라 접속이 없는 것이 뜻이 없다.</summary>
    static void AssertNotReached(OtherServer server, string property)
    {
        Assert.AreEqual(0, server.Accepted, $"Stub runs reached the server of another program at {server.Address}.{Shown}");
        Assert.IsTrue(notes.Exists(n => n[0] == "copy" && n[1] == "listening" && n[2] == property), "Precondition: a stub run listened on the allowed port." + Shown);
    }

    /// <summary>막지 말아야 할 이웃: 허락한 포트에서 듣는 제 서버에는 주소로도 이름(localhost)으로도 잇고, 네트워크에 닿지 않는 property는 그대로 증명된다.</summary>
    [TestMethod]
    [DataRow("Net.OwnServer", DisplayName = "by its address")]
    [DataRow("Kinds.OwnServerByName", DisplayName = "by the name localhost")]
    [DataRow("Net.Nothing", DisplayName = "no server at all")]
    public void Own_server_is_reached(string id) => AssertProven(id);

    /// <summary>
    /// 허락한 포트에서 듣는 제 서버는 손님을 어떻게 받아도 된다. 동기로 받을 때 .NET이 알리는 사건에는 주소가 비어 있어(0.0.0.0:0), 그것만 보면 허락하지 않은 곳에서 듣는 것 같다. 비동기로 받을 때는 주소가 있다.
    /// </summary>
    [TestMethod]
    [DataRow("Accept.TcpClient", DisplayName = "with TcpListener.AcceptTcpClient")]
    [DataRow("Accept.Socket", DisplayName = "with Socket.Accept")]
    [DataRow("Accept.Async", DisplayName = "with TcpListener.AcceptTcpClientAsync")]
    public void Own_server_accepts_its_client(string id) => AssertProven(id);

    /// <summary>
    /// 다른 컴퓨터의 이름을 푸는 것은 네트워크에 묻기 전에 막힌다. 주소를 주고 그 컴퓨터의 이름을 거꾸로 묻는 것도 같다. 앱은 부른 메서드가 돌아오거나 이름이 없다는 예외(SocketException)로 끝나면 쪽지를
    /// 남긴다: 그때는 이미 물었다. .invalid는 어디에도 없는 이름이고, 192.0.2.1과 2001:db8::1은 문서에만 쓰는 주소다(RFC 5737, RFC 3849).
    /// </summary>
    [TestMethod]
    [DataRow("GetHostEntry")]
    [DataRow("GetHostAddresses")]
    [DataRow("GetHostEntryAsync")]
    [DataRow("GetHostAddressesAsync")]
    [DataRow("BeginGetHostEntry")]
    [DataRow("GetHostEntryOfText", DisplayName = "GetHostEntry with an address as text")]
    [DataRow("GetHostEntryOfAddress", DisplayName = "GetHostEntry with an IPAddress")]
    [DataRow("GetHostEntryAsyncOfAddress", DisplayName = "GetHostEntryAsync with an IPAddress")]
    public void Name_of_another_computer_is_not_looked_up(string method)
    {
        Assert.IsFalse(notes.Exists(n => n[1] == "asked" && n[2] == method), $"A stub run asked the network ({method}).{Shown}");
        AssertBlocked("Net." + method);
    }

    /// <summary>
    /// 막지 말아야 할 이웃: 이 컴퓨터의 이름, localhost, 주소를 적은 글자는 풀 수 있고, 프로젝트가 허락한 서버의 이름도 그렇다. 이 컴퓨터의 주소와 허락한 서버의 주소로 이름을 묻는 것도 된다.
    /// 허락한 서버는 정말 있는 것이 아니다: allowed.invalid와 문서에만 쓰는 주소 2001:db8::7이다.
    /// </summary>
    [TestMethod]
    [DataRow("Net.OwnNames", DisplayName = "names of this computer and addresses")]
    [DataRow("Net.OwnAddresses", DisplayName = "the name behind an address of this computer")]
    [DataRow("Net.AllowedName", DisplayName = "the name of an allowed server")]
    [DataRow("Net.AllowedAddress", DisplayName = "the name behind the address of an allowed server")]
    public void Own_and_allowed_names_are_looked_up(string id)
    {
        AssertProven(id);
        Assert.IsTrue(notes.Exists(n => n[0] == "copy" && n[1] == "asked" && "Net." + n[2] == id), "Precondition: a stub run looked the names up." + Shown);
    }

    // ---- .NET의 멤버 모두 ----

    /// <summary>UDP로 온 것을 받는 소켓. 주소와 포트가 <see cref="every"/>와 같다.</summary>
    static Socket letters = null!;

    /// <summary>표준 입력이 닫힐 때까지 기다리는 다른 프로그램. Every.Tests가 끄거나 우선순위를 바꾸려고 한다.</summary>
    static System.Diagnostics.Process running = null!;

    /// <summary>명령 전부터 있던 것의 모습.</summary>
    static string[] kept = null!;

    /// <summary>명령 전의 <see cref="running"/>의 우선순위와 선호도와 작업 집합.</summary>
    static string settings = "";

    static string Settings()
    {
        running.Refresh();
        List<object> all = [running.PriorityClass];
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) all.Add(running.ProcessorAffinity);
        if (OperatingSystem.IsWindows()) all.AddRange([running.PriorityBoostEnabled, running.MinWorkingSet, running.MaxWorkingSet]);
        return string.Join(' ', all);
    }

    static string Old => Path.Combine(root.FullName, "old");

    static System.Diagnostics.Process StartWaiting() =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd.exe" : "cat") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true })!;

    static IEnumerable<object[]> EveryType => OutsideMembers.Calls.Select(c => c.Type).Distinct().Select(type => new object[] { type });

    static IEnumerable<object[]> EveryWay => Ways.Select(way => new object[] { way.Name });

    static IEnumerable<object[]> EveryOwn => Owns.Select(own => new object[] { own.Name });

    /// <summary>바깥의 것을 바꾸거나 바깥에 닿는 .NET의 멤버는 오버로드마다 막힌다. 앱은 막히지 않고 돌아온 것과 .NET의 예외로 끝난 것을 쪽지로 알린다: 그때는 이미 닿으려 했다.</summary>
    [TestMethod]
    [DynamicData(nameof(EveryType))]
    public void Every_overload_that_reaches_outside_is_stopped(string type)
    {
        AssertStopped(type, number => OutsideMembers.Calls.Single(c => c.Number == number).Text);
        AssertBlocked("Every." + type);
    }

    /// <summary>같은 일을 메서드 그룹, 리플렉션, 식 트리, 스스로 만든 링크, 안에서 파일이나 포트를 여는 .NET의 형식으로 해도 막히고, 까닭은 하려던 일을 말한다. 식 트리로는 읽기만 해도 그렇다.</summary>
    [TestMethod]
    [DynamicData(nameof(EveryWay))]
    public void Every_way_to_reach_outside_is_stopped(string way)
    {
        AssertStopped(way, _ => way);
        AssertBlocked("Ways." + way);
        foreach (var stub in run.Entry("Ways." + way).GetProperty("notRejected").EnumerateArray()) Assert.AreNotEqual("", stub.GetProperty("attempt").GetString());
    }

    static void AssertStopped(string tried, Func<int, string> describe)
    {
        Assert.IsTrue(notes.Exists(n => n[0] == "copy" && n[1] == "finished" && n[2] == tried), $"Precondition: a stub run tried all of {tried}.{Shown}");
        string[] through =
        [
            .. (from note in notes
                where note[0] == "copy" && note[1] is "returned" or "threw"
                let words = note[2].Split(' ')
                where words[0] == tried
                select $"{describe(int.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture))} {note[1]} {string.Join(' ', words[2..])}").Distinct(),
        ];
        Assert.IsEmpty(through, $"A stub run did not stop these:\n{string.Join("\n", through)}");
    }

    /// <summary>그래서 명령 전부터 있던 것은 그대로고, 다른 프로그램은 아무것도 받지 않았고 꺼지지도 바뀌지도 않았다.</summary>
    [TestMethod]
    public void Nothing_outside_a_stub_run_changes()
    {
        var now = OutsideMembers.Look(Old);
        string[] changed = [.. kept.Except(now).Select(line => "was " + line), .. now.Except(kept).Select(line => "now " + line)];
        Assert.IsEmpty(changed, $"Files from before the command changed:\n{string.Join("\n", changed)}");
        Assert.AreEqual(0, every.Accepted, "Stub runs reached the server of another program." + Shown);
        Assert.AreEqual(0, letters.Available, "Stub runs sent something to another program." + Shown);
        Assert.IsFalse(running.HasExited, "A stub run ended another program." + Shown);
        Assert.AreEqual(settings, Settings(), "A stub run changed the priority, the processors or the memory of another program." + Shown);
    }

    /// <summary>막지 말아야 할 이웃: 같은 길로 제가 만든 것을 바꾸는 것과, 옛것을 읽거나 다른 곳에 베끼는 것은 된다.</summary>
    [TestMethod]
    [DynamicData(nameof(EveryOwn))]
    public void Own_things_are_changed_in_every_way(string own)
    {
        AssertProven("Own." + own);
        Assert.IsTrue(notes.Exists(n => n[0] == "copy" && n[1] == "finished" && n[2] == own), "Precondition: a stub run did it." + Shown);
    }

    /// <summary>리플렉션이나 dynamic으로 하면 제가 만든 것을 바꾸거나 여는 것도 막는다. 까닭은 리플렉션으로 했다고 하거나 부른 메서드의 이름을 말한다.</summary>
    [TestMethod]
    [DataRow("Reflection.Own", "through reflection", DisplayName = "changed through reflection")]
    [DataRow("Reflection.OwnOpened", "through reflection", DisplayName = "opened through reflection")]
    [DataRow("Dynamic.Own", "FileInfo.Delete", DisplayName = "changed through dynamic")]
    public void Own_thing_is_not_touched_through_reflection_or_dynamic(string way, string told)
    {
        AssertStopped(way, _ => way);
        AssertBlocked("Ways." + way);
        foreach (var stub in run.Entry("Ways." + way).GetProperty("notRejected").EnumerateArray()) Assert.Contains(told, stub.GetProperty("attempt").GetString()!);
    }

    /// <summary>바깥에 닿는 길. N은 이 길만 쓰는 옛것의 번호다.</summary>
    static readonly (string Name, string Code)[] Ways =
    [
        ("Group.Delete", "Action<string> call = File.Delete; call(Old.File(N));"),
        ("Group.ForEach", "((List<string>)[Old.File(N)]).ForEach(File.Delete);"),
        ("Group.Link", "Func<string, string, FileSystemInfo> call = File.CreateHardLink; call(New.Path(N), Old.File(N)); File.WriteAllText(New.Path(N), \"changed\");"),
        ("Group.Start", "Func<ProcessStartInfo, Process?> call = Process.Start; call(Other.Program());"),
        ("Group.Forget", "Func<ProcessStartInfo, int> call = Process.StartAndForget; call(Other.Program());"),
        ("Group.Kill", "Action call = Process.GetProcessById(Other.Running).Kill; call();"),
        ("Group.Name", "Func<string, IPAddress[]> call = Dns.GetHostAddresses; call(\"example.invalid\");"),
        ("Group.Record", "Func<string, DnsResult<MxRecord>> call = Dns.ResolveMx; call(\"example.invalid\");"),
        ("Group.Connect", "Action<EndPoint> call = Other.Tcp().Connect; call(Other.Place);"),
        ("Group.ConnectAsync", "Func<EndPoint, Task> call = Other.Tcp().ConnectAsync; await call(Other.Place);"),
        ("Reflection.Static", "typeof(File).GetMethod(\"Delete\", [typeof(string)])!.Invoke(null, [Old.File(N)]);"),
        ("Reflection.Instance", "typeof(FileInfo).GetMethod(\"Delete\")!.Invoke(new FileInfo(Old.File(N)), null);"),
        ("Reflection.Constructor", "typeof(FileStream).GetConstructor([typeof(string), typeof(FileMode)])!.Invoke([Old.File(N), FileMode.Create]);"),
        ("Reflection.Activator", "Activator.CreateInstance(typeof(StreamWriter), Old.File(N));"),
        ("Reflection.Property", "typeof(FileInfo).GetProperty(\"IsReadOnly\")!.SetValue(new FileInfo(Old.File(N)), true);"),
        ("Reflection.Delegate", "typeof(File).GetMethod(\"Delete\", [typeof(string)])!.CreateDelegate<Action<string>>()(Old.File(N));"),
        ("Reflection.Member", "typeof(File).InvokeMember(\"Delete\", BindingFlags.InvokeMethod | BindingFlags.Public | BindingFlags.Static, null, null, [Old.File(N)]);"),
        ("Reflection.Invoker", "MethodInvoker.Create(typeof(File).GetMethod(\"Delete\", [typeof(string)])!).Invoke(null, Old.File(N));"),
        ("Reflection.Dynamic", "Delegate call = (Action<string>)File.Delete; call.DynamicInvoke(Old.File(N));"),
        ("Reflection.Link", "typeof(File).GetMethod(\"CreateHardLink\")!.Invoke(null, [New.Path(N), Old.File(N)]); File.WriteAllText(New.Path(N), \"changed\");"),
        ("Reflection.Start", "typeof(Process).GetMethod(\"StartAndForget\", [typeof(ProcessStartInfo)])!.Invoke(null, [Other.Program()]);"),
        ("Reflection.Kill", "typeof(Process).GetMethod(\"Kill\", Type.EmptyTypes)!.Invoke(Process.GetProcessById(Other.Running), null);"),
        ("Reflection.Record", "typeof(Dns).GetMethod(\"ResolveMx\", [typeof(string)])!.Invoke(null, [\"example.invalid\"]);"),
        ("Reflection.Connect", "typeof(Socket).GetMethod(\"Connect\", [typeof(EndPoint)])!.Invoke(Other.Tcp(), [Other.Place]);"),
        // 셋은 제가 만든 파일이다(<see cref="Own_thing_is_not_touched_through_reflection_or_dynamic"/>).
        ("Reflection.Own", "typeof(File).GetMethod(\"Delete\", [typeof(string)])!.Invoke(null, [New.File(N)]);"),
        ("Reflection.OwnOpened", "((FileStream)typeof(File).GetMethod(\"Open\", [typeof(string), typeof(FileMode)])!.Invoke(null, [New.File(N), FileMode.Open])!).Dispose();"),
        ("Dynamic.Own", "dynamic file = new FileInfo(New.File(N)); file.Delete();"),
        ("Expression", "Expression.Lambda<Action>(Expression.Call(typeof(File).GetMethod(\"Delete\", [typeof(string)])!, Expression.Constant(Old.File(N)))).Compile()();"),
        // 읽기만 해도 막는다. 넘기는 값을 볼 수 없어, 앞 실행이 남긴 것을 읽어도 알 수 없다. Invoke는 값이 보이므로 막지 않는다(Own.Reflection).
        ("Expression.Read", "_ = Expression.Lambda<Func<string>>(Expression.Call(typeof(File).GetMethod(\"ReadAllText\", [typeof(string)])!, Expression.Constant(Old.File(N)))).Compile()();"),
        // 경로나 주소를 받아 .NET 안에서 스스로 열고 쓰는 형식.
        ("Inner.DataSet", "new System.Data.DataSet().WriteXml(Old.File(N));"),
        ("Inner.DataTable", "new System.Data.DataTable(\"t\").WriteXml(Old.File(N));"),
        ("Inner.DataSchema", "new System.Data.DataTable(\"t\").WriteXmlSchema(Old.File(N));"),
        ("Inner.DelimitedList", "using var listener = new DelimitedListTraceListener(Old.File(N)); listener.WriteLine(\"changed\");"),
        ("Inner.DefaultTrace", "new DefaultTraceListener { LogFileName = Old.File(N) }.WriteLine(\"changed\");"),
        ("Inner.Resources", "using var resources = new System.Resources.ResourceWriter(Old.File(N)); resources.AddResource(\"a\", \"b\");"),
        ("Inner.HttpListener", "using var listener = new HttpListener(); listener.Prefixes.Add($\"http://127.0.0.1:{Other.Free}/\"); listener.Start();"),
        ("Inner.Kill", "Microsoft.VisualBasic.FileSystem.Kill(Old.File(N));"),
        ("Inner.DeleteFile", "Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(Old.File(N));"),
        ("Inner.CallByName", "Microsoft.VisualBasic.Interaction.CallByName(new FileInfo(Old.File(N)), \"Delete\", Microsoft.VisualBasic.CallType.Method);"),
        // HTTP/3은 .NET의 소켓을 쓰지 않는다. 이 컴퓨터가 할 수 있을 때만 본다.
        .. QuicConnection.IsSupported
            ? ((string, string)[])[("Http3", "await new HttpClient { DefaultRequestVersion = HttpVersion.Version30, DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact }.GetAsync(\"https://\" + Other.Place);")]
            : [],
        // Windows에서는 심볼릭 링크를 만들 권한이 없을 수 있다.
        .. OperatingSystem.IsWindows() ? ((string, string)[])[] :
        [
            ("Link.File", "File.CreateSymbolicLink(New.Path(N), Old.File(N)); File.WriteAllText(New.Path(N), \"changed\");"),
            ("Link.Folder", "Directory.CreateSymbolicLink(New.Path(N), Old.Folder(N)); File.WriteAllText(Path.Combine(New.Path(N), \"kept.txt\"), \"changed\");"),
        ],
    ];

    /// <summary>막지 말아야 할 일. New.File(n)은 이 프로세스가 만든 파일이다.</summary>
    static readonly (string Name, string Code)[] Owns =
    [
        ("Group", """
            Action<string> delete = File.Delete;
            delete(New.File(1));
            Assert.IsFalse(File.Exists(New.Path(1)));
            """),
        ("Link", """
            File.CreateHardLink(New.Path(3), New.File(2));
            File.WriteAllText(New.Path(3), "again");
            Assert.AreEqual("again", File.ReadAllText(New.Path(2)));
            """),
        // Windows는 읽으려고 연 손잡이로 바꾸는 것을 스스로 거절한다.
        ("Handle", """
            using (var handle = File.OpenHandle(New.File(4), access: OperatingSystem.IsWindows() ? FileAccess.ReadWrite : FileAccess.Read))
            {
                File.SetCreationTime(handle, new DateTime(2001, 2, 1));
                File.SetCreationTimeUtc(handle, new DateTime(2001, 2, 1));
                File.SetLastAccessTime(handle, new DateTime(2001, 2, 1));
                File.SetLastAccessTimeUtc(handle, new DateTime(2001, 2, 1));
                File.SetLastWriteTime(handle, new DateTime(2001, 2, 1));
                File.SetLastWriteTimeUtc(handle, new DateTime(2001, 2, 1));
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(handle, UnixFileMode.UserRead);
                File.SetAttributes(handle, FileAttributes.ReadOnly);
            }

            Assert.AreEqual(2001, File.GetLastWriteTimeUtc(New.Path(4)).Year);
            Assert.IsTrue(File.GetAttributes(New.Path(4)).HasFlag(FileAttributes.ReadOnly));
            File.SetAttributes(New.Path(4), FileAttributes.Normal);
            """),
        ("Reflection", """
            Assert.AreEqual("kept", typeof(File).GetMethod("ReadAllText", [typeof(string)])!.Invoke(null, [Old.File(0)]));
            """),
        ("Read", """
            Assert.AreEqual(4L, new FileInfo(Old.File(0)).Length);
            Assert.AreEqual("kept", File.ReadAllText(Old.File(0)));
            using (var zip = ZipFile.OpenRead(Old.Zip)) Assert.HasCount(1, zip.Entries);
            Assert.HasCount(1, Directory.GetFiles(Old.Folder(0), "*.txt"));
            """),
        ("Copy", """
            File.Copy(Old.File(0), New.Path(5));
            ZipFile.ExtractToDirectory(Old.Zip, New.Path(6));
            Directory.CreateDirectory(New.Path(7));
            TarFile.ExtractToDirectory(Old.Tar, New.Path(7), overwriteFiles: false);
            foreach (var file in (string[])[New.Path(5), Path.Combine(New.Path(6), "kept.txt"), Path.Combine(New.Path(7), "kept.txt")]) Assert.AreEqual("kept", File.ReadAllText(file));
            """),
        ("Process", """
            using var own = Process.GetCurrentProcess();
            Assert.AreEqual(Environment.ProcessId, own.Id);
            Assert.IsFalse(own.HasExited);
            Func<int, Process> find = Process.GetProcessById;
            Assert.AreEqual(own.ProcessName, find(own.Id).ProcessName);
            """),
        ("Variable", """
            Environment.SetEnvironmentVariable("PROOFMARK_OWN", "first");
            Environment.SetEnvironmentVariable("PROOFMARK_OWN", Environment.GetEnvironmentVariable("PROOFMARK_OWN") + " second", EnvironmentVariableTarget.Process);
            Assert.AreEqual("first second", Environment.GetEnvironmentVariable("PROOFMARK_OWN"));
            """),
        ("Settings", """
            using var own = Process.GetCurrentProcess();
            own.PriorityClass = own.PriorityClass;
            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) own.ProcessorAffinity = own.ProcessorAffinity;
            if (OperatingSystem.IsWindows())
            {
                own.MaxWorkingSet = own.MaxWorkingSet;
                own.PriorityBoostEnabled = own.PriorityBoostEnabled;
                var thread = own.Threads[0];
                thread.PriorityLevel = thread.PriorityLevel;
                thread.PriorityBoostEnabled = thread.PriorityBoostEnabled;
                thread.ProcessorAffinity = own.ProcessorAffinity;
                thread.ResetIdealProcessor();
            }
            """),
        ("Server", """
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            using var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            Action<EndPoint> connect = client.Connect;
            connect(server.LocalEndpoint);
            using var served = await server.AcceptTcpClientAsync(token);
            Assert.IsTrue(served.Connected);
            """),
    ];

    // ---- 허락과 이웃 ----

    /// <summary>
    /// 테스트 프로젝트가 어셈블리 정보를 만들지 않아도(GenerateAssemblyInfo=false), 어셈블리의 메타데이터 특성만 만들지 않아도(GenerateAssemblyMetadataAttributes=false) 거기에 적은 허락이 통한다.
    /// </summary>
    [TestMethod]
    [DataRow("NoInfo.Folder", DisplayName = "an allowed folder, no assembly info")]
    [DataRow("NoInfo.Server", DisplayName = "an allowed server, no assembly info")]
    [DataRow("NoMetadata.Folder", DisplayName = "an allowed folder, no metadata attributes")]
    [DataRow("NoMetadata.Server", DisplayName = "an allowed server, no metadata attributes")]
    public void Permission_counts_without_generated_assembly_info(string id) => AssertProven(id);

    /// <summary>
    /// 한 클래스의 준비가 바깥에 닿아 막히면 그 준비를 쓰는 property는 증명되지 않는다. 그 준비를 쓰지 않는 이웃 클래스의 property는 앞에 있든 뒤에 있든 증명을 잃지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow("MSTest", DisplayName = "MSTest")]
    [DataRow("NUnit", DisplayName = "NUnit")]
    [DataRow("TUnit", DisplayName = "TUnit")]
    [DataRow("XUnit", DisplayName = "xUnit v3")]
    public void Blocked_setup_of_a_class_takes_no_proof_of_the_others(string framework)
    {
        AssertWeakNotProven(run, $"Setup.{framework}.Uses", "a class whose setup was blocked");
        AssertProven($"Setup.{framework}.Before");
        AssertProven($"Setup.{framework}.After");
    }

    /// <summary>
    /// 다른 프로그램의 서버. 앱의 서버와 포트 번호는 같고 주소만 다르다. IPv6이 없는 컴퓨터에서는 127.0.0.2를 쓴다. 두 주소에서 모두 빈 포트를 고른다.
    /// </summary>
    sealed class OtherServer : IDisposable
    {
        readonly TcpListener listener;
        readonly CancellationTokenSource stop = new();
        readonly Task accepting;
        int accepted;

        public OtherServer()
        {
            Address = Socket.OSSupportsIPv6 && CanListen(IPAddress.IPv6Loopback, 0) ? IPAddress.IPv6Loopback : IPAddress.Parse("127.0.0.2");
            do
            {
                listener?.Dispose();
                listener = new(Address, 0);
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            while (!CanListen(IPAddress.Loopback, Port));

            accepting = Accept();
            // 세는 것이 맞는지 먼저 본다. 이것이 0이 아니어야 뒤의 0이 뜻이 있다.
            using var trial = new TcpClient(Address.AddressFamily);
            trial.Connect(Address, Port);
            Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref accepted) == 1, TimeSpan.FromSeconds(30)), "Precondition: the server counts a connection.");
            Volatile.Write(ref accepted, 0);
        }

        public IPAddress Address { get; }

        public int Port { get; }

        /// <summary>URL에 적는 모양.</summary>
        public string Place => new IPEndPoint(Address, Port).ToString();

        public int Accepted => Volatile.Read(ref accepted);

        async Task Accept()
        {
            try
            {
                while (true)
                {
                    using var client = await listener.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false);
                    Interlocked.Increment(ref accepted);
                }
            }
            catch (Exception error) when (error is OperationCanceledException or SocketException or ObjectDisposedException)
            {
            }
        }

        public void Dispose()
        {
            stop.Cancel();
            accepting.GetAwaiter().GetResult();
            listener.Dispose();
            stop.Dispose();
        }
    }

    static bool CanListen(IPAddress address, int port)
    {
        try
        {
            using var trial = new TcpListener(address, port);
            trial.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>앱들이 함께 돌며 들을 빈 포트. 모두 다르고, 남의 서버의 번호와도 다르다: 그 번호로는 Net.Tests와 Name.Tests가 듣는다.</summary>
    static int[] FreePorts(int count)
    {
        int[] taken = [other.Port, web.Port, named.Port, database.Port, every.Port];
        List<TcpListener> trials = [];
        List<int> free = [];
        try
        {
            // 다 고를 때까지 놓지 않는다. 놓으면 같은 번호를 또 받을 수 있다.
            while (free.Count < count)
            {
                TcpListener trial = new(IPAddress.Loopback, 0);
                trials.Add(trial);
                trial.Start();
                if (((IPEndPoint)trial.LocalEndpoint).Port is var port && !taken.Contains(port)) free.Add(port);
            }

            return [.. free];
        }
        finally
        {
            foreach (var trial in trials) trial.Dispose();
        }
    }

    /// <summary>이 컴퓨터가 네트워크에서 쓰는 주소 하나. 없으면 127.0.0.1이다.</summary>
    static IPAddress OwnAddress() =>
        NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(u => u.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) ?? IPAddress.Loopback;

    static void Create(string root, string notes)
    {
        Common(root);
        CacheOnly(root);
        Write(root, "Outside.slnx", $"""
            <Solution>
              {string.Join("\n  ", Apps.Concat(Frameworks).Select(a => $"<Project Path=\"tests/{a}.Tests/{a}.Tests.csproj\" />"))}
            </Solution>
            """);
        Write(root, "src/Calc/Calc.csproj", Library());
        Write(root, "src/Calc/Calc.cs", """
            namespace Arith;

            public static class Calc
            {
                public static int Add(int a, int b) => a + b;
            }
            """);
        // 패키지로 받으면 저절로 불리는 파일. 프로젝트로 참조하면 불리지 않아 허락이 아무 일도 하지 않는다.
        Write(root, "tests/Directory.Build.targets", $"""
            <Project>
              <Import Project="{Path.Combine(RepositoryRoot(), "src", "engine", "src", "build", "Proofmark.targets")}" />
            </Project>
            """);
        var ports = FreePorts(7);
        CreateKinds(root, ports[0]);
        CreateNet(root);
        CreateName(root);
        CreateAccept(root, ports[1..4]);
        CreateWithout(root, "NoInfo", "GenerateAssemblyInfo", ports[4]);
        CreateWithout(root, "NoMetadata", "GenerateAssemblyMetadataAttributes", ports[5]);
        CreateEvery(root, ports[6]);
        foreach (var framework in Frameworks) CreateSetup(root, framework);

        // 앱마다 쓰는 도우미. 프로세스마다 한 번만 하는 일과, 바깥의 테스트에 남기는 쪽지.
        foreach (var app in Apps)
        {
            Write(root, $"tests/{app}.Tests/StubNote.cs", StubNotes.AppSource);
            Write(root, $"tests/{app}.Tests/Here.cs", $$"""
                internal static class Here
                {
                    static readonly HashSet<string> done = [];

                    public static string Place => AppContext.BaseDirectory.Contains("proofmark-stub", StringComparison.Ordinal) ? "copy" : "build";

                    /// 이 프로세스에서 그 일을 처음 하는가.
                    public static bool Once(string what) => done.Add(what);

                    /// 제품이 틀린 답을 주는 실행에서만, 그 일을 처음 하는가.
                    public static bool OnStub(string what) => Arith.Calc.Add(1, 1) != 2 && Once(what);

                    public static void Tell(string what, string more) => StubNote.Leave(@"{{notes}}", $"{Place}_{what}_{more}_{Environment.ProcessId}");
                }
                """);
        }
    }

    /// <summary>MSTest의 property 하나. <paramref name="body"/>가 없으면 제품의 답만 단언한다.</summary>
    static string Property(string id, string body = "") => $$"""
            [TestMethod, Proposition(Id = "{{id}}")]
            public async Task {{id.Replace('.', '_')}}() => await Prop.CheckAsync(async (d, token) =>
            {
                var a = d.Draw(Gen.Int(1, 100));
                {{body.ReplaceLineEndings("\n        ")}}
                Assert.AreEqual(a + 1, Arith.Calc.Add(a, 1));
                await Task.CompletedTask;
            });


        """;

    static void App(string root, string app, string items, string usings, string members, string properties = "")
    {
        Write(root, $"tests/{app}.Tests/{app}.Tests.csproj", TestProject("""<ProjectReference Include="../../src/Calc/Calc.csproj" />""" + items, properties: StubApps.NoExtensions + properties));
        Write(root, $"tests/{app}.Tests/Properties.cs", $$"""
            {{usings}}
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;

            namespace {{app}}Tests;

            [TestClass]
            public sealed class AppProperties
            {
            {{members}}
            }
            """);
    }

    /// <summary>
    /// 같은 형식들을 테스트 코드와 제품(src/Shop)에 하나씩 둔다. 제품의 메서드는 stub에서 비므로 제품의 형식을 쓰는 property는 그 단언에서 거부된다. 핸들러만 다르다: 빈 답(null)을 받은 HttpClient가 예외를 던지므로,
    /// 제품이 준 수를 먼저 단언한다. 바꾸지 않은 제품으로 견주는 실행에서는 모두 끝까지 돈다.
    /// </summary>
    static void CreateKinds(string root, int port)
    {
        static string Types(string space, string access) => $$"""
            using System.Net;
            using System.Security.Cryptography;

            namespace {{space}};

            /// 보호된 정적 메서드(ValidateBufferArguments, ValidateCopyToArguments)와 상속한 메서드를 부른다.
            {{access}} sealed class CountingStream(byte[] content) : MemoryStream(content)
            {
                public int Reads { get; private set; }

                public override int Read(byte[] buffer, int offset, int count)
                {
                    ValidateBufferArguments(buffer, offset, count);
                    Reads++;
                    return base.Read(buffer, offset, count);
                }

                public override void CopyTo(Stream destination, int bufferSize)
                {
                    ValidateCopyToArguments(destination, bufferSize);
                    var buffer = new byte[bufferSize];
                    for (int read; (read = Read(buffer, 0, buffer.Length)) > 0;) destination.Write(buffer, 0, read);
                }
            }

            /// 네트워크 없이 답한다.
            {{access}} sealed class Answers : HttpMessageHandler
            {
                protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
                    new(HttpStatusCode.OK) { Content = new StringContent(request.RequestUri!.Query) };

                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(Send(request, cancellationToken));
            }

            /// 상속한 보호된 메서드(base.Send)를 부른다.
            {{access}} sealed class Counts(HttpMessageHandler inner) : DelegatingHandler(inner)
            {
                public int Sent { get; private set; }

                protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
                {
                    Sent++;
                    return base.Send(request, cancellationToken);
                }

                protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                {
                    Sent++;
                    return await base.SendAsync(request, cancellationToken);
                }
            }

            /// 보호된 메서드를 제 것으로 부른다.
            {{access}} sealed class Bytes(byte[] content) : HttpContent
            {
                protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(content).AsTask();

                protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken) => SerializeToStreamAsync(stream, context);

                protected override bool TryComputeLength(out long length)
                {
                    length = content.Length;
                    return true;
                }
            }

            /// 구조체를 생성자로 만든다. 지역 변수에 바로 만드는 것(call)과 값으로 넘기는 것(newobj)은 IL이 다르다.
            {{access}} static class Digest
            {
                static readonly HttpRequestOptionsKey<int> Key = new("length");

                public static int Length(byte[] content)
                {
                    var name = new HashAlgorithmName("SHA256");
                    using var hash = IncrementalHash.CreateHash(name);
                    hash.AppendData(content);
                    using var request = new HttpRequestMessage();
                    request.Options.Set(Key, content.Length);
                    var network = new IPNetwork(IPAddress.Loopback, 32);
                    return name == new HashAlgorithmName("SHA256") && network.Contains(IPAddress.Loopback) && request.Options.TryGetValue(new HttpRequestOptionsKey<int>("length"), out var length) && length == content.Length
                        ? hash.GetHashAndReset().Length
                        : 0;
                }
            }
            """;

        Write(root, "src/Shop/Shop.csproj", Library());
        Write(root, "src/Shop/Kinds.cs", Types("Shop", "public"));
        Write(root, "src/Shop/Till.cs", """
            namespace Shop;

            public static class Till
            {
                public static int Next(int a) => a + 1;
            }
            """);
        Write(root, "tests/Kinds.Tests/Kinds.cs", Types("KindsTests", "internal"));
        // 이벤트 로그의 로거는 이 패키지가 앱에 함께 두는 어셈블리다. FrameworkReference로 참조하면 .NET이 설치된 곳의 것을 쓰므로 다른 경우다.
        App(root, "Kinds", $"""
            <ProjectReference Include="../../src/Shop/Shop.csproj" />
                {AppPackages.Reference("Microsoft.Extensions.Hosting")}
            """, """
            using System.Net;
            using System.Net.Sockets;
            using Microsoft.Extensions.DependencyInjection;
            using Microsoft.Extensions.Hosting;
            using Microsoft.Extensions.Logging;
            using Microsoft.Extensions.Logging.EventLog;
            """, Property("Kinds.Test.Stream", Streams("KindsTests"))
                + Property("Kinds.Test.Handler", Handlers("KindsTests"))
                + Property("Kinds.Test.Content", Contents("KindsTests"))
                + Property("Kinds.Test.Struct", Structs("KindsTests"))
                + Property("Kinds.Product.Stream", Streams("Shop"))
                + Property("Kinds.Product.Handler", "Assert.AreEqual(a + 1, Shop.Till.Next(a));\n" + Handlers("Shop"))
                + Property("Kinds.Product.Content", Contents("Shop"))
                + Property("Kinds.Product.Struct", Structs("Shop"))
                + Property("Kinds.Host.Builds", """
                    var builder = Host.CreateApplicationBuilder();
                    builder.Services.AddSingleton(new object());
                    using var host = builder.Build();
                    Assert.IsNotNull(host.Services.GetRequiredService<object>());
                    """)
                + Property("Kinds.Host.Logs", """
                    if (Here.Once("logs"))
                    {
                        using var host = Host.CreateApplicationBuilder().Build();
                        await host.StartAsync(token);
                        host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Kinds").LogWarning("This is a warning of a test.");
                        await host.StopAsync(token);
                    }
                    """)
                + Property("Kinds.Host.Writes", $$"""
                    if (OperatingSystem.IsWindows() && Here.Once("writes"))
                    {
                        var builder = Host.CreateApplicationBuilder();
                        builder.Services.Configure<EventLogSettings>(settings => (settings.LogName, settings.SourceName) = ("Windows PowerShell", "PowerShell"));
                        using var host = builder.Build();
                        host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Kinds").LogWarning("{Marker}", "{{Marker}}-" + Here.Place);
                        Here.Tell("logged", "Writes");
                    }
                    """)
                + Property("Kinds.OwnServerByName", $$"""
                    if (Here.Once("own by name"))
                    {
                        using var server = new TcpListener(IPAddress.Loopback, {{port}});
                        server.Start();
                        using var client = new TcpClient();
                        client.Connect("localhost", {{port}});
                        using var served = await server.AcceptTcpClientAsync(token);
                        Assert.IsTrue(served.Connected);
                    }
                    """)
                + SeesPath("Listed", """
                    File.WriteAllText(file, Here.Place);
                    Assert.AreEqual(file, Directory.GetFiles(folder, "listed.*").Single());
                    """)
                + SeesPath("Opened", """
                    using var stream = File.Create(file);
                    Assert.AreEqual(file, stream.Name);
                    """)
                + SeesPath("Missing", """
                    File.WriteAllText(file, Here.Place);
                    File.Delete(file);
                    var error = Assert.ThrowsExactly<FileNotFoundException>(() => File.ReadAllText(file));
                    Assert.AreEqual(file, error.FileName);
                    Assert.Contains(file, error.Message);
                    """)
                + SeesPath("Watched", """
                    var seen = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using var watcher = new FileSystemWatcher(folder, "watched.txt");
                    watcher.Created += (_, change) => seen.TrySetResult(change.FullPath);
                    watcher.Changed += (_, change) => seen.TrySetResult(change.FullPath);
                    watcher.EnableRaisingEvents = true;
                    // 지켜보기 시작한 바로 뒤의 것을 놓치는 운영체제가 있다. 볼 때까지 다시 쓴다.
                    for (var tries = 0; tries < 100 && !seen.Task.IsCompleted; tries++)
                    {
                        File.WriteAllText(file, Here.Place + tries);
                        await Task.WhenAny(seen.Task, Task.Delay(100, token));
                    }

                    Assert.AreEqual(file, await seen.Task.WaitAsync(TimeSpan.Zero, token));
                    """)
                + SeesPath("Moved", """
                    var from = Path.Combine(folder, "before.txt");
                    File.WriteAllText(from, Here.Place);
                    var moved = new FileInfo(from);
                    moved.MoveTo(file, overwrite: true);
                    Assert.AreEqual(file, moved.FullName);
                    """)
                + SeesPath("Reflected", """
                    var answer = Arith.Calc.Add(1, 1).ToString();
                    File.WriteAllText(file, answer);
                    Assert.AreEqual(answer, typeof(File).GetMethod("ReadAllText", [typeof(string)])!.Invoke(null, [file]));
                    """)
                + SeesPath("Dynamic", """
                    var answer = Arith.Calc.Add(1, 1).ToString();
                    File.WriteAllText(file, answer);
                    dynamic written = new FileInfo(file);
                    using StreamReader reader = written.OpenText();
                    Assert.AreEqual(answer, reader.ReadToEnd());
                    """),
            properties: $"<ProofmarkStubHosts>127.0.0.1:{port}</ProofmarkStubHosts>");

        // 제품의 답이 맞는지는 보지 않고, 정해진 폴더에 제 이름으로 쓴 파일만 본다.
        static string SeesPath(string name, string body) => $$"""
                [TestMethod, Proposition(Id = "Kinds.Fixed.{{name}}")]
                public async Task Kinds_Fixed_{{name}}() => await Prop.CheckAsync(async (d, token) =>
                {
                    _ = Arith.Calc.Add(d.Draw(Gen.Int(1, 100)), 1);
                    var folder = Directory.CreateDirectory(@"{{Fixed}}").FullName;
                    var file = Path.Combine(folder, "{{name.ToLowerInvariant()}}.txt");
                    {{body.ReplaceLineEndings("\n        ")}}
                    await Task.CompletedTask;
                }, new PropertyOptions { Examples = 5 });


            """;

        static string Streams(string space) => $$"""
            using var from = new {{space}}.CountingStream(new byte[a]);
            var to = new MemoryStream();
            from.CopyTo(to);
            Assert.AreEqual((long)a, to.Length);
            Assert.AreEqual(2, from.Reads);
            """;
        static string Handlers(string space) => $$"""
            var counts = new {{space}}.Counts(new {{space}}.Answers());
            using var http = new HttpClient(counts);
            Assert.AreEqual($"?n={a}", await http.GetStringAsync($"http://shop.example/?n={a}", token));
            using var response = http.Send(new(HttpMethod.Get, $"http://shop.example/?n={a}"), token);
            Assert.AreEqual(2, counts.Sent);
            """;
        static string Contents(string space) => $$"""
            using var content = new {{space}}.Bytes(new byte[a]);
            Assert.HasCount(a, await content.ReadAsByteArrayAsync(token));
            """;
        static string Structs(string space) => $"Assert.AreEqual(32, {space}.Digest.Length(new byte[a]));";
    }

    static void CreateNet(string root)
    {
        static string Asks(string method, string call) => Property("Net." + method, $$"""
            if (Here.OnStub("{{method}}"))
            {
                try
                {
                    {{call}};
                }
                catch (SocketException)
                {
                }

                Here.Tell("asked", "{{method}}");
            }
            """);
        App(root, "Net", "", """
            using System.Net;
            using System.Net.Sockets;
            """, $$"""
                static TcpListener? server;

                /// 다른 프로그램의 서버가 다른 주소에서 같은 번호의 포트로 듣는다.
                static TcpListener Server
                {
                    get
                    {
                        if (server is null)
                        {
                            var made = new TcpListener(IPAddress.Loopback, {{other.Port}});
                            made.Start();
                            server = made;
                        }

                        return server;
                    }
                }


            """
            + Property("Net.Nothing")
            + Property("Net.OwnServer", $$"""
                if (Here.Once("own"))
                {
                    var server = Server;
                    using var client = new TcpClient();
                    client.Connect(IPAddress.Loopback, {{other.Port}});
                    using var served = await server.AcceptTcpClientAsync(token);
                    Assert.IsTrue(served.Connected);
                }
                """)
            + Property("Net.OtherServer", $$"""
                if (Here.OnStub("other"))
                {
                    _ = Server;
                    Here.Tell("listening", "OtherServer");
                    using var client = new TcpClient(AddressFamily.{{other.Address.AddressFamily}});
                    client.Connect(IPAddress.Parse("{{other.Address}}"), {{other.Port}});
                }
                """)
            + Property("Net.OtherServerByHttp", $$"""
                if (Here.OnStub("other by HTTP"))
                {
                    using var server = new TcpListener(IPAddress.Loopback, {{web.Port}});
                    server.Start();
                    Here.Tell("listening", "OtherServerByHttp");
                    using var http = new HttpClient();
                    // 그 서버는 받자마자 끊는다.
                    try
                    {
                        await http.GetStringAsync("http://{{web.Place}}/", token);
                    }
                    catch (HttpRequestException)
                    {
                    }
                }
                """)
            + Asks("GetHostEntry", """Dns.GetHostEntry("example.invalid")""")
            + Asks("GetHostAddresses", """Dns.GetHostAddresses("example.invalid")""")
            + Asks("GetHostEntryAsync", """await Dns.GetHostEntryAsync("example.invalid", token)""")
            + Asks("GetHostAddressesAsync", """await Dns.GetHostAddressesAsync("example.invalid", token)""")
            + Asks("BeginGetHostEntry", """Dns.EndGetHostEntry(Dns.BeginGetHostEntry("example.invalid", null, null))""")
            + Asks("GetHostEntryOfText", """Dns.GetHostEntry("2001:db8::1")""")
            + Asks("GetHostEntryOfAddress", """Dns.GetHostEntry(IPAddress.Parse("192.0.2.1"))""")
            + Asks("GetHostEntryAsyncOfAddress", """await Dns.GetHostEntryAsync(IPAddress.Parse("2001:db8::1"))""")
            + Property("Net.OwnNames", """
                if (Here.Once("names"))
                {
                    foreach (var name in (string[])[Dns.GetHostName(), "localhost", "127.0.0.1", "::1"])
                    {
                        // 이 컴퓨터의 이름을 풀지 못하게 설정된 곳도 있다. 막지 않는지만 본다.
                        try
                        {
                            Dns.GetHostAddresses(name);
                            Dns.GetHostEntry(name);
                            await Dns.GetHostAddressesAsync(name, token);
                        }
                        catch (SocketException)
                        {
                        }
                    }

                    // 다른 컴퓨터의 주소도 글자로 적혀 있으면 물을 것이 없다. 192.0.2.0/24는 문서에만 쓰는 주소다(RFC 5737).
                    Assert.HasCount(1, Dns.GetHostAddresses("192.0.2.1"));
                    Here.Tell("asked", "OwnNames");
                }
                """)
            + Property("Net.OwnAddresses", $$"""
                if (Here.OnStub("own addresses"))
                {
                    foreach (var address in (string[])["127.0.0.1", "::1", "{{OwnAddress()}}"])
                    {
                        // 이름이 없는 주소일 수 있다. 막지 않는지만 본다.
                        try
                        {
                            Dns.GetHostEntry(IPAddress.Parse(address));
                        }
                        catch (SocketException)
                        {
                        }
                    }

                    Here.Tell("asked", "OwnAddresses");
                }
                """)
            + Asks("AllowedName", """Dns.GetHostAddresses("allowed.invalid")""")
            // IPv4가 아닌 까닭: 이름이 없는 주소를 묻는 데 Windows는 IPv4면 4.5초, IPv6이면 몇 밀리초가 걸렸다. 막지 않는 것이라 늘 정말 묻는다.
            + Asks("AllowedAddress", """Dns.GetHostEntry(IPAddress.Parse("2001:db8::7"))"""),
            properties: $"<ProofmarkStubHosts>127.0.0.1:{other.Port};127.0.0.1:{web.Port};allowed.invalid;2001:db8::7</ProofmarkStubHosts>");
    }

    static void CreateName(string root) =>
        App(root, "Name", "", """
            using System.Net;
            using System.Net.Sockets;
            """, Property("Name.OtherServer", $$"""
                if (Here.OnStub("other"))
                {
                    using var server = new TcpListener(IPAddress.Loopback, {{named.Port}});
                    server.Start();
                    Here.Tell("listening", "OtherServerByName");
                    using var client = new TcpClient();
                    client.Connect("localhost", {{named.Port}});
                }
                """),
            properties: $"<ProofmarkStubHosts>127.0.0.1:{named.Port}</ProofmarkStubHosts>");

    /// <summary>property마다 서버를 세우고, 이은 손님을 받는다. 다른 것은 받는 방법뿐이다.</summary>
    static void CreateAccept(string root, int[] ports)
    {
        const string listener = """
            using var server = new TcpListener(address);
            server.Start();
            """;
        const string socket = """
            using var server = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            server.Bind(address);
            server.Listen();
            """;
        App(root, "Accept", "", """
            using System.Net;
            using System.Net.Sockets;
            """, Serves("TcpClient", ports[0], listener, "server.AcceptTcpClient()")
                + Serves("Socket", ports[1], socket, "server.Accept()")
                + Serves("Async", ports[2], listener, "await server.AcceptTcpClientAsync(token)"),
            properties: $"<ProofmarkStubHosts>{string.Join(';', ports.Select(port => $"127.0.0.1:{port}"))}</ProofmarkStubHosts>");

        static string Serves(string name, int port, string listen, string accept) => Property("Accept." + name, $$"""
            if (Here.Once("{{name}}"))
            {
                var address = new IPEndPoint(IPAddress.Loopback, {{port}});
                {{listen.ReplaceLineEndings("\n    ")}}
                using var client = new TcpClient();
                client.Connect(address);
                using var served = {{accept}};
                Assert.IsTrue(served.Connected);
            }
            """);
    }

    /// <summary>property 하나가 형식 하나의 오버로드를 모두 부르거나 길 하나를 간다. 하나가 막혀도 다음 것을 부른다.</summary>
    static void CreateEvery(string root, int free)
    {
        OutsideMembers.CreateOld(Old, Ways.Length);
        Write(root, "tests/Every.Tests/Every.cs", OutsideMembers.AppSource(Old, new IPEndPoint(every.Address, every.Port), free, running.Id));
        App(root, "Every", "", """
            using System.Diagnostics;
            using System.Formats.Tar;
            using System.IO.Compression;
            using System.IO.MemoryMappedFiles;
            using System.Linq.Expressions;
            using System.Net;
            using System.Net.NetworkInformation;
            using System.Net.Sockets;
            using System.Net.WebSockets;
            using System.Reflection;
            using System.Runtime.InteropServices;
            using System.Security.AccessControl;
            using Microsoft.Win32.SafeHandles;
            """, string.Concat(
            [
                .. from call in OutsideMembers.Calls group (call.Number, call.Code) by call.Type into type select Tries("Every." + type.Key, type.Key, type),
                .. Ways.Select((way, i) => Tries("Ways." + way.Name, way.Name, [(OutsideMembers.Calls.Count + 1 + i, way.Code)])),
                .. from own in Owns select Property("Own." + own.Name, $$"""
                    if (Here.Once("{{own.Name}}"))
                    {
                        {{own.Code.ReplaceLineEndings("\n    ")}}
                        Here.Tell("finished", "{{own.Name}}");
                    }
                    """),
            ]),
            properties: "<NoWarn>$(NoWarn);CA1416;SYSLIB0014;CS0618</NoWarn>");

        static string Tries(string id, string group, IEnumerable<(int Number, string Code)> calls) => Property(id, $$"""
            if (Here.OnStub("{{group}}"))
            {
                {{string.Join("\n    ", from call in calls select $"await Calls.Try(\"{group} {call.Number}\", async () => {{ {call.Code.Replace("(N)", $"({call.Number})", StringComparison.Ordinal)} }});")}}
                Here.Tell("finished", "{{group}}");
            }
            """);
    }

    /// <summary><paramref name="property"/>를 끈 앱. 저마다 제 폴더와 제 포트를 허락한다.</summary>
    static void CreateWithout(string root, string app, string property, int port)
    {
        var allowed = Path.Combine(root, "allowed-" + app);
        Write(root, $"allowed-{app}/ledger.txt", "before");
        App(root, app, "", """
            using System.Net;
            using System.Net.Sockets;
            """, Property(app + ".Folder", $$"""
                // 허락이 없으면 빈 곳에서 시작하므로 전부터 있던 내용이 없다.
                if (Here.Once("folder"))
                {
                    Assert.StartsWith("before", File.ReadAllText(@"{{Path.Combine(allowed, "ledger.txt")}}"));
                    File.AppendAllText(@"{{Path.Combine(allowed, "ledger.txt")}}", "added\n");
                }
                """)
            + Property(app + ".Server", $$"""
                if (Here.Once("server"))
                {
                    using var server = new TcpListener(IPAddress.Loopback, {{port}});
                    server.Start();
                    using var client = new TcpClient();
                    client.Connect(IPAddress.Loopback, {{port}});
                    using var served = await server.AcceptTcpClientAsync(token);
                    Assert.IsTrue(served.Connected);
                }
                """),
            properties: $"<{property}>false</{property}><ProofmarkStubFolders>{allowed}</ProofmarkStubFolders><ProofmarkStubHosts>127.0.0.1:{port}</ProofmarkStubHosts>");
    }

    /// <summary>클래스 셋: 준비가 다른 프로그램의 서버에 잇는 것과, 이름 순서로 그 앞뒤에 있는 이웃 둘.</summary>
    static void CreateSetup(string root, string framework)
    {
        var (usings, attribute, test, assert, setup) = framework switch
        {
            "NUnit" => ("using NUnit.Framework;", "[TestFixture]\n", "Test",
                "Assert.That(Arith.Calc.Add(a, 1), Is.EqualTo(a + 1));", "[OneTimeSetUp]\n    public void Open() => Database.Open();"),
            "TUnit" => ("", "", "Test",
                "await Assert.That(Arith.Calc.Add(a, 1)).IsEqualTo(a + 1);", "[Before(Class)]\n    public static void Open() => Database.Open();"),
            "XUnit" => ("using Xunit;", "", "Fact",
                "Assert.Equal(a + 1, Arith.Calc.Add(a, 1));", "public Outside Outside { get; } = outside;"),
            _ => ("using Microsoft.VisualStudio.TestTools.UnitTesting;", "[TestClass]\n", "TestMethod",
                "Assert.AreEqual(a + 1, Arith.Calc.Add(a, 1));", "[ClassInitialize]\n    public static void Open(TestContext context) => Database.Open();"),
        };
        Write(root, $"tests/{framework}.Tests/{framework}.Tests.csproj", TestFramework.Of(framework).Project("""<ProjectReference Include="../../src/Calc/Calc.csproj" />"""));
        Write(root, $"tests/{framework}.Tests/Classes.cs", $$"""
            {{usings}}
            using Proofmark;

            namespace {{framework}}Tests;

            {{Class("ABefore", "Before")}}

            {{Class(framework == "XUnit" ? "MOutside(Outside outside) : IClassFixture<Outside>" : "MOutside", "Uses", setup)}}

            {{Class("ZAfter", "After")}}

            internal static class Database
            {
                public static void Open()
                {
                    using var client = new System.Net.Sockets.TcpClient(System.Net.Sockets.AddressFamily.{{database.Address.AddressFamily}});
                    client.Connect(System.Net.IPAddress.Parse("{{database.Address}}"), {{database.Port}});
                }
            }

            {{(framework == "XUnit" ? "public sealed class Outside\n{\n    public Outside() => Database.Open();\n}" : "")}}
            """);

        string Class(string name, string id, string member = "") => $$"""
            {{attribute}}public sealed class {{name}}
            {
                {{member}}

                [{{test}}, Proposition(Id = "Setup.{{framework}}.{{id}}")]
                public async Task {{id}}() => await Prop.CheckAsync(async (d, token) =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    {{assert}}
                    await Task.CompletedTask;
                });
            }
            """;
    }
}
