using System.Globalization;
using System.Security.Cryptography;
using System.Text;

// CLI는 이 파일을 링크해 제 네임스페이스로 컴파일한다. 엔진과 CLI가 모두 internal을 여는 테스트 어셈블리에서 두 형식이 같은 이름으로 겹치지 않게 하려는 것이다.
#if PROOFMARK_CLI
namespace Proofmark.Cli;
#else
namespace Proofmark;
#endif

/// <summary>
/// 결과 폴더의 파일 형식 중 쓰는 쪽(엔진)과 읽는 쪽(CLI)이 함께 쓰는 정의와, CLI가 테스트 호스트에 거는 환경 변수. 엔진이 소유하고, CLI는 이 파일을 링크한 소스로 컴파일한다.
/// 출시하는 엔진은 internal을 열지 않으므로(Q394) 어셈블리 참조로 나누지 않는다. 이 파일은 다른 엔진 형식에 기대지 않는다.
/// </summary>
internal static class ResultFormat
{
    /// <summary>결과 폴더를 가리키는 환경 변수.</summary>
    public const string Variable = "PROOFMARK_RESULTS";

    /// <summary>
    /// 이번 실행의 세션을 담는 환경 변수(Q439). 엔진은 값이 있으면 ID 목록과 결과 파일의 "session"에 받은 글자 그대로 적고, CLI의 report --session은
    /// 그 값이 서수로 같은 파일만 증거로 센다. 비었거나 공백뿐이면 세션이 없고 멤버도 없다. CLI는 이 변수를 읽지 않는다.
    /// </summary>
    public const string SessionVariable = "PROOFMARK_SESSION";

    /// <summary>
    /// 이 실행이 도는 엔진 stub의 이름을 담는 환경 변수(#226). CLI가 stub을 바꿔 넣은 실행에만 정한다. 엔진은 값이 있으면 ID 목록과 결과 파일에 "stub"으로
    /// 받은 글자 그대로 적고, 비었거나 공백뿐이면 stub 실행이 아니며 멤버도 없다. CLI는 stub 실행의 결과를 구현의 결과로 세지 않고 거부를 세는 데에만 쓴다.
    /// 초안 밖 가정(테스트 에이전트): 변수 이름과 멤버 이름.
    /// </summary>
    public const string StubVariable = "PROOFMARK_STUB";

    /// <summary>
    /// 구현 실행의 테스트 호스트가 자신을 알릴 이름 있는 파이프(#226, 엔진의 HostNotice). proofmark test만 정한다. CLI는 받은 대로 같은 호스트를 stub 위에서
    /// 다시 띄운다. stub 실행에서는 첫 property에 닿은 순간을 알리는 파이프다. 환경 변수의 값에는 비밀이 있을 수 있어 파일로 남기지 않는다.
    /// </summary>
    public const string HostVariable = "PROOFMARK_HOST";

    /// <summary>
    /// 이 stub 호스트가 할 일을 적은 파일(<see cref="StubPlan"/>). 있으면 엔진이 property마다 틀린 코드와 원래 코드에서 되풀이해 견주고, 그렇게 가린 결과만 거부로 센다
    /// (<see cref="Compared"/>). <see cref="StubVariable"/>이 있을 때만 본다.
    /// </summary>
    public const string StubPlanVariable = "PROOFMARK_STUB_PLAN";

    /// <summary>계획 옆에 두는, 지금 도는 property를 적는 파일의 꼬리(엔진의 Alive). 호스트가 도중에 죽어도 남아서, CLI가 무엇을 돌다 죽었는지 안다.</summary>
    public const string RunningSuffix = ".running";

    /// <summary>그 파일의 자리 하나의 바이트 수. 첫 바이트가 상태이고 나머지가 ID의 UTF-8이다. 첫 자리의 상태는 호스트가 일을 모두 마쳤으면 <see cref="RunningDone"/>이다.</summary>
    public const int RunningSize = 1024;

    /// <summary>자리의 상태. <see cref="RunningCut"/>은 끝나지 않아 끊는 중이라는 뜻이다: 그 뒤에 호스트가 죽었으면 그 property가 까닭이다.</summary>
    /// <inheritdoc cref="RunningSize"/>
    public const byte RunningNow = 1, RunningDone = 2, RunningCut = 3;

    /// <summary>첫 자리 안에서, 지금까지 시작하고 끝낸 property의 수(8바이트, 작은 자리부터)가 있는 곳. CLI는 이것이 늘지 않은 시간으로 호스트가 멈췄는지 본다.</summary>
    public const int RunningCount = 8;

    /// <summary>
    /// 결과 파일의 멤버. compared는 이 실패를 같은 호스트에서 원래 코드와 견주어 가렸다는 뜻이고, 그것이 없는 stub의 실패는 거부로 세지 않는다. runs는 한 프로세스에서 그 property가 몇 번
    /// 돌았는가다(테스트 프레임워크의 되풀이, 인자가 있는 테스트 클래스). 한 번이면 적지 않는다.
    /// </summary>
    public const string Compared = "compared", Runs = "runs";

    /// <summary>
    /// 결과 파일의 멤버 misfit: 틀린 코드에서 실패했지만 틀린 답 때문이라고 할 수 없는 까닭. 있으면 거부로 세지 않는다.
    /// </summary>
    public const string Misfit = "misfit";

    /// <summary>
    /// <see cref="Misfit"/>의 값. 원래 코드에서도 실패했다, 틀린 코드에서 다시 하니 같은 실패가 나지 않았다, 걸린 시간은 그대로 두고 답만 바꾸니 통과했다, 끝나지 않는다, 다시 돌지 않았다, 앱의
    /// 상태(정적 필드, 파일)를 처음으로 되돌리지 못했다.
    /// </summary>
    public const string FailsOnOriginal = "fails-on-original", NotRepeated = "not-repeated", OnlyTime = "only-time", Endless = "endless", NotRunAgain = "not-run-again", NotRenewed = "not-renewed";

    /// <summary>
    /// 결과 파일의 멤버 called: 거짓이면, 틀린 코드에서 통과했지만 바뀐 메서드를 하나도 지나지 않았다(#245). 그 밖에는 적지 않는다.
    /// </summary>
    public const string Called = "called";

    /// <summary>
    /// 결과 파일의 멤버 cases: 틀린 코드에서 통과한 사례의 수. 사례마다 틀린 코드에서만 오래 걸려 끝까지 보지 않았을 때만 적는다(#246).
    /// </summary>
    public const string Cases = "cases";

    /// <summary>
    /// stub 실행의 AppContext.BaseDirectory. stub 실행은 출력 폴더의 사본에서 돈다. 앱을 실행 파일로 띄우지 않으면 이 값이 없을 때 다른 폴더가 나올 수 있다.
    /// <see cref="StubVariable"/>이 있을 때만 본다.
    /// </summary>
    public const string StubBaseVariable = "PROOFMARK_STUB_BASE";

    /// <summary>
    /// 앞 실행이 디스크에 남긴 것을 가리는 데 쓸 것(엔진의 DiskTrace). 세 줄: 구현 실행의 테스트 호스트가 시작한 시각(UTC의 Ticks), 이 stub이 도는 출력 폴더의 사본,
    /// 원래 출력 폴더.
    /// </summary>
    public const string StubDiskVariable = "PROOFMARK_STUB_DISK";

    /// <summary>
    /// 구현 실행이 출력 폴더 밖에서 불러온 어셈블리들의 목록이 있는 파일. 줄마다 [원래 경로(링크를 푼 것), 이 호스트가 대신 불러올 경로]다. 여기 없는 것을 밖에서 불러오려 하면 엔진이 막는다.
    /// </summary>
    public const string StubLoadsVariable = "PROOFMARK_STUB_LOADS";

    /// <summary>stub 실행에서 위의 변수들을 옮겨 두는 AppContext의 자리(<see cref="RunVariables"/>). 값은 IReadOnlyDictionary&lt;string, string&gt;다.</summary>
    public const string TakenVariables = "Proofmark.Variables";

    /// <summary>
    /// 엔진이 적을 파일 둘과 읽을 파일 하나(세 줄). 첫째에는 막은 일(<see cref="StubBlock"/>), 둘째에는 이 실행이 만든 파일과 폴더의 경로를 한 줄에 하나씩 JSON 문자열로 적는다. CLI는 호스트가 끝난 뒤
    /// 둘째의 것을 지운다: stub이 만든 파일이 남으면 다음 명령의 판정을 바꾼다. 셋째는 앞 명령의 stub이 남겼고 아직 지우지 못한 경로들이다. 시각과 상관없이 앞 실행의 흔적으로 본다.
    /// </summary>
    public const string StubPathsVariable = "PROOFMARK_STUB_PATHS";

    /// <summary>
    /// stub이 사본을 쓰게 하려고 테스트 프로젝트가 적은 곳(#236). 두 줄: 호스트들, 폴더들(세미콜론으로 나눈다).
    /// </summary>
    public const string StubAllowVariable = "PROOFMARK_STUB_ALLOW";

    /// <summary>
    /// 원본 대신 이 호스트만의 폴더로 보내는 방법(엔진의 StubShadow). 세 줄: 보낼 폴더, 처음부터 보낼 경로들을 적은 파일, 보내는 원본을 아무도 읽지 못하게 열어 둘지(그러면 "hold", 아니면 빈 줄).
    /// 파일에는 한 줄에 하나씩 JSON 배열 [경로, 시작할 내용이 있는 곳]을 적는다. 비어 있는 데서 시작하면 둘째가 null이다. 구현 실행이 쓴 고정 경로는 여기 없다: 엔진이 처음 닿을 때 찾아 보낸다.
    /// </summary>
    public const string StubShadowVariable = "PROOFMARK_STUB_SHADOW";

    /// <summary>PostgreSQL의 복제본에 대해 적는 <see cref="StubBlock"/>의 Place. Clone은 "이름 on 서버"다. 만들려는 것(made)과 끝난 것(ready) 사이는 서버가 베끼는 시간이라 실행의 시간 한도에 들지 않는다. 지웠다고 적히지 않은 것은 서버에 남았을 수 있다.</summary>
    public const string CloneMade = "clone-made", CloneReady = "clone-ready", CloneDropped = "clone-dropped";

    /// <summary><see cref="StubAllowVariable"/>의 곳을 적는 MSBuild 속성의 이름. 테스트 어셈블리의 AssemblyMetadata에 같은 이름으로 남는다.</summary>
    public const string StubHosts = "ProofmarkStubHosts", StubFolders = "ProofmarkStubFolders";

    /// <summary>
    /// 다시 돌릴 때 stub의 이름 자리에 적는, 본문을 바꾸지 않은 제품. 같은 사본, 같은 property로 돌아 stub 실행과 본문만 다르다. 거부해야 할 stub 묶음에는 들지 않는다.
    /// </summary>
    public const string Original = "original";

    /// <summary>stub 실행에 쓰는 출력 폴더의 사본의 이름에 드는 글자. 사본은 원래 폴더 옆에 있다. ~를 쓰지 않는다: .NET은 그것이 든 경로를 풀 때마다 짧은 이름인지 디스크에 묻는다.</summary>
    public const string CopyMark = "-proofmark-stub-";

    /// <summary>
    /// CLI가 감싼 파일 API 호출이 엔진에 알리는 일의 이름. own은 통째로 새로 쓰기, open은 열기(mode가 앞에 온다), see는 내용이나 있는지를 보기, itself는 링크를 따라가지 않고 링크 자신을 보기, list와 tree는 폴더의
    /// 목록(tree는 아래 폴더까지), any는 경로일 수도 있는 인자, object는 리플렉션으로 속성을 읽는 객체(글자는 경로여도 읽기만 한다),
    /// mode는 바로 뒤의 own이나 open에 붙는 FileMode, FileStreamOptions, append, unseen은 감싸지 않은 프레임워크에 넘기는 인자, watch는 지켜볼 폴더, go는 현재 폴더로 삼을 폴더다.
    /// </summary>
    public const string DiskOwn = "own", DiskOpen = "open", DiskSee = "see", DiskItself = "itself", DiskList = "list", DiskTree = "tree", DiskAny = "any", DiskObject = "object", DiskMode = "mode", DiskUnseen = "unseen", DiskWatch = "watch", DiskGo = "go";

    /// <summary>
    /// 바깥 상태를 바꿀 수 있어 닿기 전에 막을지 보는 일(엔진의 OutsideGuard). own과 open도 본다. remove는 지우거나 옮기기, link는 기호 링크를 만들기, into는 폴더에 풀기, made는 방금 만들어 돌려준 경로, filled는 앞의 into가 끝났다는 알림(결과가 Task면 그것이 끝날 때), make는 없으면 만들기(폴더), moved는 바로 앞에 옮긴 것을 다 옮겼다는 알림,
    /// connection은 데이터베이스 연결 열기, target은 환경 변수의 범위, invoke는 리플렉션으로 부르거나 식 트리에 넣을 메서드(형식이면 그 생성자, 속성이면 값을 쓰는 것), blind는 invoke와 같지만 무엇을 넘겨 부를지 보지 못하는 것(대리자, 식 트리), member는 바로 뒤의 것이 이름으로 찾을 멤버와 찾는 방법이나 찾을 어셈블리, type은 이름으로 만들 형식, process는 설정을 바꿀 프로세스, keys는 키 저장소의 어느 것을 쓸지 적은 것, load는 불러올 어셈블리, binder는 dynamic 호출 자리의 바인더(원소 하나인 배열에 담아 주면 엔진이 바꿔 넣는다), named는 다른 프로세스와 나누는 개체(Mutex 등)의 이름, host와 port는 바로 뒤의 "block:"이 이으려는 곳, server는 바로 뒤에 듣기 시작할 것, listens는 듣기 시작했다는 알림, accepts는 바로 뒤에 동기로 연결을 받을 것, "block:"은 뒤에 적은 일을 늘 막기다.
    /// </summary>
    public const string DiskRemove = "remove", DiskLink = "link", DiskInto = "into", DiskMade = "made", DiskMake = "make", DiskMoved = "moved", DiskFilled = "filled", OutsideOpen = "connection", OutsideTarget = "target", OutsideInvoke = "invoke", OutsideBlind = "blind", OutsideMember = "member", OutsideType = "type", OutsideProcess = "process", OutsideKeys = "keys", OutsideLoad = "load", OutsideBinder = "binder", OutsideNamed = "named", OutsideHost = "host", OutsidePort = "port", OutsideServer = "server", OutsideListens = "listens", OutsideAccepts = "accepts",
        OutsideBlock = "block:";

    /// <summary>
    /// SQLite 드라이버(SQLitePCLRaw)의 네이티브는 막지 않으므로 드라이버가 부르기 직전에 알리는 일. open은 파일 이름(flags가 앞에 온다), opened는 연 DB의 핸들, extensions는 네이티브
    /// 확장을 켜는 값(0이면 끈다)이다.
    /// </summary>
    public const string Sqlite = "sqlite-", SqliteFlags = Sqlite + "flags", SqliteOpen = Sqlite + "open", SqliteOpened = Sqlite + "opened", SqliteExtensions = Sqlite + "extensions";

    /// <summary>
    /// Npgsql이 접속을 시작하기 전(open, 접속), 커널에 소켓을 이으려 할 때(socket, 주소), 서버에 DB의 이름을 알릴 때(name, 설정), SQL을 보낼 때(connector, sql) 알리는 일(엔진의
    /// PostgresClones).
    /// </summary>
    public const string Postgres = "postgres-", PostgresOpen = Postgres + "open", PostgresSocket = Postgres + "socket", PostgresName = Postgres + "name", PostgresConnector = Postgres + "connector", PostgresText = Postgres + "sql";

    /// <summary>
    /// 이름이나 주소로 다른 컴퓨터를 찾기 전에 그것을 알리는 일. address는 이름을 주소로 풀고(글자로 적은 주소는 물을 것이 없다), entry는 주소를 받으면 그 이름을 거꾸로 묻고, record는 무엇이든 DNS 서버에 묻는다.
    /// </summary>
    public const string OutsideAddress = "name-address", OutsideEntry = "name-entry", OutsideRecord = "name-record";

    /// <summary>찾는 것을 막았을 때 하려던 일의 앞부분. 뒤에 이름이나 주소가 온다. 리포트가 허락하는 방법을 이것으로 가른다.</summary>
    public const string LookUp = "ask the network for the computer ";

    /// <summary>
    /// 읽으려던 것이 이 실행에 없을 때 하려던 일의 끝부분. 앞에 경로가 온다. stub 실행은 이 명령 안에 바뀐 파일을 비운 채로 시작한다: 앞 실행이 남긴 것이 판정에 닿지 않는다.
    /// </summary>
    public const string Withheld = ", which changed during this command";

    /// <summary>System.Net의 Dns와 DnsResolver의 메서드가 하는 일. 묻지 않는 것이면 null이다. 모르는 Get은 묻는 것으로 친다.</summary>
    public static string? LooksUp(string method)
    {
        if (method.StartsWith("Begin", StringComparison.Ordinal)) method = method[5..];
        if (method.EndsWith("Async", StringComparison.Ordinal)) method = method[..^5];
        return method switch
        {
            "GetHostName" or "GetType" or "GetHashCode" => null,
            "GetHostAddresses" or "GetHostByName" => OutsideAddress,
            "GetHostEntry" or "GetHostByAddress" or "Resolve" => OutsideEntry,
            _ => method.StartsWith("Resolve", StringComparison.Ordinal) || method.StartsWith("Get", StringComparison.Ordinal) ? OutsideRecord : null,
        };
    }

    /// <summary>다른 프로그램을 띄우는 메서드인가. .NET 11이 Start 말고도 여럿을 더했다. 감싸는 쪽(CLI의 DiskProbe)과 리플렉션을 보는 쪽(엔진의 OutsideGuard)이 함께 쓴다.</summary>
    public static bool StartsProcess(string? space, string type, string method) => (space, type) switch
    {
        ("System.Diagnostics", "Process") => (method.StartsWith("Start", StringComparison.Ordinal) && method is not ("StartInfo" or "StartTime")) || method.StartsWith("Run", StringComparison.Ordinal),
        ("Microsoft.Win32.SafeHandles", "SafeProcessHandle") or ("System.Runtime.InteropServices", "WindowsProcessStartArguments" or "UnixProcessStartArguments") => method == "Start",
        ("Microsoft.VisualBasic", "Interaction") => method == "Shell",
        _ => false,
    };

    /// <summary>다른 프로그램을 끝낼 수 있는 메서드인가. 창을 닫으라고 하는 것과 신호도 그렇다. 이름에 Kill이 든 것은 기다리다 끝내는 것도 있다.</summary>
    public static bool StopsProcess(string? space, string type, string method) => (space, type) is ("System.Diagnostics", "Process") or ("Microsoft.Win32.SafeHandles", "SafeProcessHandle")
        && (method.Contains("Kill", StringComparison.Ordinal) || method is "Signal" or "CloseMainWindow" or "Resume");

    /// <summary>SQLitePCLRaw의 메서드 가운데 파일이나 네이티브 코드를 열거나, 엔진이 건 authorizer를 떼는 것. 알려진 드라이버가 아닌 코드가 부르면 막는다.</summary>
    public static bool OpensSqlite(string method) => method.StartsWith("sqlite3_open", StringComparison.Ordinal) || method is "sqlite3_load_extension" or "sqlite3_enable_load_extension" or "sqlite3_set_authorizer";

    /// <summary>엔진이 지켜보기 전에 감싼 코드가 그런 일을 하려 했을 때, 감싼 코드가 스스로 막고 적는 AppContext의 이름.</summary>
    public const string MissedKey = "Proofmark.Missed";

    /// <summary>
    /// 구현 실행과 함께 도는 stub 호스트의 문들(엔진의 Turn, CLI의 훅이 만들고 연다)을 두는 AppContext의 이름.
    /// </summary>
    public const string TurnKey = "Proofmark.Turn";

    /// <summary>
    /// 그 호스트만의 임시 폴더. TEMP(Linux, macOS는 TMPDIR)도 이곳이다. 앱의 정적 상태를 처음으로 되돌릴 때 엔진이 비운다. <see cref="StubVariable"/>이 있을 때만 본다.
    /// </summary>
    public const string StubTemporaryVariable = "PROOFMARK_STUB_TMP";

    /// <summary>막지는 않지만 다른 프로세스와 함께 돌면 서로 보이는 것(프로세스 목록, 레지스트리, 이름 있는 공유 메모리). 뒤에 무엇인지 붙는다.</summary>
    public const string OutsideWait = "wait:";

    /// <summary>
    /// CLI가 고쳐 쓴 코드가 엔진을 찾는 AppContext의 이름. 제품 어셈블리는 처음 쓰일 때 자기 스위치의 형식(<see cref="SwitchType"/>)을 넘기고(엔진의 BodySwitch), 앱의 정적 생성자는 시작과
    /// 끝을 알린다(엔진의 Statics).
    /// </summary>
    public const string SwitchKey = "Proofmark.Switch", StaticKey = "Proofmark.Static";

    /// <summary>
    /// 제품 어셈블리마다 CLI가 넣는 스위치의 형식과 그 정적 필드들. Mode가 <see cref="ModeStub"/>이면 모든 메서드가 stub의 값만 돌려주고, <see cref="ModeOriginal"/>이면 원래 본문만 돌고,
    /// <see cref="ModeAsk"/>면 메서드마다 시작할 때 MethodDef의 행으로 묻는다. Enter는 답이 있는 메서드, EnterSilent는 답이 없는 메서드가 부른다.
    /// 돌려받는 수는 <see cref="WayOriginal"/>부터 <see cref="WayBlank"/>까지다. Leave와 After는 답만 바꾸는 메서드가 원래 본문을 돌린 뒤에 부른다.
    /// </summary>
    public const string SwitchType = "<ProofmarkSwitch>", SwitchMode = "Mode", SwitchEnter = "Enter", SwitchEnterSilent = "EnterSilent", SwitchLeave = "Leave", SwitchAfter = "After";

    /// <inheritdoc cref="SwitchType"/>
    public const int ModeStub = 0, ModeOriginal = 1, ModeAsk = 2;

    /// <summary>
    /// 메서드를 한 번 부를 때 할 일. Original은 원래 본문, Kept는 답을 바꾸는 데 드는 일을 모두 하고 원래 답을 주기, Swapped는 원래 본문을 끝까지 돌리고 답만 stub의 값으로 바꾸기, Blank는 본문을 돌리지 않고
    /// stub의 값을 주기다.
    /// </summary>
    public const int WayOriginal = 0, WayKept = 1, WaySwapped = 2, WayBlank = 3;

    /// <summary>원래 본문을 돌리고, 그 안에서 부르는 제품 메서드도 모두 원래 본문을 돌리기. 제품 메서드가 하는 일은 <see cref="WayKept"/>과 같다.</summary>
    public const int WayWhole = 4;

    /// <summary>프로세스를 끝내려 한다. 사례가 돌지 않을 때는 앱이 제 일을 마친 것이다.</summary>
    public const string OutsideEnd = "end";

    /// <summary>테스트 도구가 프로세스를 끝내려 한다. property의 탓이 아니다.</summary>
    public const string OutsideLeave = "leave";

    /// <summary>엔진이 테스트 호스트를 스스로 끝낼 때 표준 오류에 적는 줄의 머리. CLI가 찾아 보여 준다.</summary>
    public const string StoppedMark = "proofmark-stopped: ";

    /// <summary>property 하나의 결과 파일 이름 꼬리.</summary>
    public const string ResultSuffix = ".result.json";

    /// <summary>
    /// 엔진 stub 위에서 돈 프로세스 하나의 결과 파일 이름 꼬리(#226). 열쇠는 stub의 이름이다. 한 줄이 <see cref="ResultSuffix"/> 파일 하나와 같은 JSON이고, 같은 빌드와
    /// 실행과 property의 줄이 여럿이면 마지막 줄이 결과다. property마다 파일을 만들면 stub마다 property 수만큼의 파일을 만들고 읽는다. 프로세스가 적는 도중에
    /// 죽으면 파일이 줄바꿈으로 끝나지 않고, 그 파일의 결과는 하나도 세지 않는다. 줄과 줄 사이에 죽으면 끝나지 않은 property에 "started"만 남는다.
    /// </summary>
    public const string StubResultsSuffix = ".stub-results.jsonl";

    /// <summary>테스트 어셈블리 하나의 ID 목록 파일 이름 꼬리.</summary>
    public const string ListSuffix = ".ids.json";

    /// <summary>
    /// 테스트 빌드 하나가 거부해야 할 stub 묶음의 파일 이름 꼬리. CLI가 stub을 돌리기 전에 쓰고, 열쇠는 그 빌드의 MVID다. 내용은 JSON 객체 하나다:
    /// format, build, session, stubs(이름, 서수 순).
    /// </summary>
    public const string StubsSuffix = ".stubs.json";

    /// <summary>파일 형식의 버전. 읽는 쪽은 아는 버전만 읽는다.</summary>
    public const int Format = 1;

    /// <summary>
    /// CLI와 앱의 엔진이 stub 실행에서 주고받는 것(PROOFMARK_STUB_* 변수, 거기 적힌 파일)의 버전. 엔진이 HostNotice로 알리고, 다르면 CLI가 그 앱을 stub에 돌리지 않는다. 주고받는 것의
    /// 꼴이나 뜻을 바꾸면 올린다. 알리지 않은 엔진은 0이다.
    /// </summary>
    public const int StubRunFormat = 2;

    /// <summary>
    /// 예전 판(`ADR 0023`)이 red 기록을 커밋한 폴더와 파일 이름의 꼬리. 지금은 아무것도 읽거나 쓰지 않는다(#226). 옛 기록이 있어도 판정이 바뀌지 않는지
    /// 테스트가 이 이름으로 심어 본다.
    /// </summary>
    public static readonly string[] RedFolder = [".proofmark", "red"];

    /// <inheritdoc cref="RedFolder"/>
    public const string RedSuffix = ".json";

    /// <summary>파일 이름에서 사람이 읽을 부분의 최대 글자 수. 255바이트 이름 한도 안에 해시와 꼬리를 두려는 가설이다. 긴 ID가 많이 쓰이면 다시 본다.</summary>
    const int ReadableLength = 64;

    /// <summary>파일 이름에 붙는 해시의 16진수 자리 수(64비트). 근거 없는 가설이고, 한 폴더의 property 수가 커지면 다시 본다.</summary>
    const int HashDigits = 16;

    /// <summary>
    /// 파일 이름의 몸통: 읽을 부분(영문자, 숫자, 점, 밑줄, 하이픈만, 나머지는 밑줄), 점, 원래 키의 UTF-8 바이트를 SHA-256으로 해시한 앞부분.
    /// 첫 조각이 Windows 예약 이름(CON, NUL, COM1 등)이면 밑줄을 붙이고, 점으로 시작하면(숨김 파일) 밑줄로 바꾼다.
    /// 해시가 유일성을 맡으므로 대소문자나 유니코드 정규화를 무시하는 파일 시스템에서도 겹치지 않는다. 파일 안의 키가 원본이다.
    /// </summary>
    public static string Stem(string key)
    {
        var readable = new StringBuilder(ReadableLength);
        foreach (var c in key)
        {
            if (readable.Length == ReadableLength) break;
            readable.Append(char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_');
        }

        if (readable.Length > 0 && readable[0] == '.') readable[0] = '_';
        var first = readable.ToString().Split('.')[0];
        if (IsReservedOnWindows(first)) readable.Insert(first.Length, '_');
        return readable.Append('.').Append(Hash(key)).ToString();
    }

    static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..HashDigits];

    /// <summary>
    /// 파일 이름에 드러내는 세션: 's'와 세션의 해시. 망가진 파일도 어느 세션의 것인지 열지 않고 안다(#187). 's'는 16진수가 아니므로 키의 해시와 헷갈리지
    /// 않는다. 파일 안의 "session"이 원본이고, 이름은 열어 볼 파일을 고르는 데에만 쓴다.
    /// </summary>
    public static string SessionTag(string session) => SessionMark + Hash(session);

    const string SessionMark = "s";

    /// <summary>
    /// 결과 폴더에서 키 하나의 파일 이름: 몸통, 세션이 있으면 <see cref="SessionTag"/>, 번호, 꼬리를 점으로 잇는다. 프로세스마다 제 파일을 쓰므로(#187) 한 키의
    /// 파일이 여럿일 수 있다. 번호는 세션을 넘어 이어지고 1은 적지 않는다.
    /// </summary>
    public static string FileName(string key, string? session, int number, string suffix) =>
        Stem(key) + (session is null ? "" : "." + SessionTag(session)) + (number == 1 ? "" : "." + number.ToString(CultureInfo.InvariantCulture)) + suffix;

    /// <summary><see cref="FileName"/>이 붙인 것을 나눈다: 몸통, 세션(<see cref="SessionTag"/>, 없으면 null), 번호(없으면 1).</summary>
    public static (string Stem, string? Session, int Number) PartsOf(string fileName, string suffix)
    {
        var (rest, last) = SplitLast(fileName[..^suffix.Length]);
        if (last.Length < HashDigits && int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) fileName = rest + suffix;
        else number = 1;
        (rest, last) = SplitLast(fileName[..^suffix.Length]);
        return last.Length == SessionMark.Length + HashDigits && last.StartsWith(SessionMark, StringComparison.Ordinal) ? (rest, last, number) : (fileName[..^suffix.Length], null, number);
    }

    /// <summary>
    /// 결과 폴더에서 세션 하나의 봉인 파일 이름: <see cref="SessionTag"/>와 꼬리 <c>.sealed</c>(Q507). proofmark test가 dotnet test를 마친 뒤 만들고, 내용은
    /// 세션 값(UTF-8)과 줄바꿈이다. 봉인이 있으면 엔진은 그 세션에 아무것도 더하지 않고, report --session은 그 세션만 다시 판정한다. 목록과 결과의 꼬리가 아니므로
    /// 읽는 쪽이 결과로 열지 않는다. 봉인을 만들기 전에 봉인을 보지 못하고 들어간 쓰기는 봉인한 쪽이 기다린다(<see cref="Writing"/>, #214).
    /// </summary>
    public static string SealName(string session) => SessionTag(session) + SealSuffix;

    /// <summary>봉인 파일 이름의 꼬리.</summary>
    public const string SealSuffix = ".sealed";

    /// <summary>세션 <paramref name="session"/>을 결과 폴더 <paramref name="folder"/>에 봉인했는지. 세션이 없으면 봉인도 없다.</summary>
    public static bool Sealed(string folder, string? session) => session is not null && File.Exists(Path.Combine(folder, SealName(session)));

    /// <summary>쓰는 중 표지(<see cref="Writing"/>) 파일 이름의 꼬리. 목록과 결과의 꼬리가 아니므로 읽는 쪽이 결과로 열지 않는다.</summary>
    public const string WritingSuffix = ".writing";

    /// <summary>
    /// 잠금을 믿을 수 없는 프로세스가 만든 표지에 꼬리 앞에 붙는 표시(<see cref="Writing"/>). 이 표지는 열린다고 쓰던 프로세스가 죽었다는 증거가 아니므로
    /// 봉인은 지우지 않고 사라지기를 기다린다.
    /// </summary>
    public const string UnlockedMark = ".unlocked";

    /// <summary>
    /// 봉인이 봉인 전에 들어간 쓰기를 기다리는 한도(#214, <see cref="AwaitWrites"/>). 표지는 결과 하나를 쓰는 동안만 있다(임시 파일에 쓰고, 읽는 프로세스가
    /// 있으면 0.5초까지 다시 옮기고, 앞 세션의 제 파일을 지운다). 그러니 잠금을 믿을 수 있으면 이 한도를 넘기는 것은 쓰는 도중에 멈춘 프로세스(디버거,
    /// SIGSTOP)뿐이다. 잠금을 믿을 수 없는 곳에서는 쓰는 도중에 죽은 프로세스의 표지도 남으므로 그때도 이 한도를 넘긴다. 값은 가설이다. 한도를 넘기면
    /// 봉인은 던지고 proofmark test는 판정하지 않는다. 멈춘 쓰기를 빼고 판정하면 그 결과가 판정 뒤에 닿을 수 있다.
    /// </summary>
    public static readonly TimeSpan WriteWait = TimeSpan.FromSeconds(30);

    /// <summary>쓰는 중인 표지가 끝났는지 다시 보는 간격(밀리초). 값은 가설이다.</summary>
    const int WaitInterval = 10;

    /// <summary>
    /// 세션 <paramref name="session"/>을 봉인한 뒤 부른다(#214). 지금 결과 폴더에 있는 그 세션의 쓰는 중 표지(<see cref="Writing"/>)가 모두 끝나기를 기다린다.
    /// 그 뒤에 생긴 표지는 기다리지 않는다. 그 쓰기는 봉인을 보고 아무것도 쓰지 않는다. <paramref name="limit"/> 안에 끝나지 않으면 남은 표지를 이르는
    /// <see cref="IOException"/>을 던진다.
    /// 쓰던 프로세스가 죽었다는 증거가 있을 때만 표지를 끝난 것으로 보고 지운다. 증거는 이 프로세스와 쓴 프로세스의 잠금을 모두 믿을 수 있는데
    /// (<see cref="LocksHold"/>, <see cref="UnlockedMark"/>) 표지를 FileShare.None으로 열 수 있는 것이다. 그럴 때는 다른 세션의 죽은 표지도 지운다. 오래 쓰는
    /// 결과 폴더에 쌓이지 않게 하려는 것이고, 다른 세션의 표지는 기다리지 않는다. 증거가 없으면 사라지기만 기다린다. 그래서 잠금을 믿을 수 없는 곳에서는
    /// 쓰는 도중에 죽은 프로세스가 있으면 봉인이 한도 뒤에 던진다. 놓친 쓰기가 틀린 증명됨이 되는 것보다 판정하지 않는 쪽을 고른다.
    /// </summary>
    public static void AwaitWrites(string folder, string session, TimeSpan limit)
    {
        if (!Directory.Exists(folder)) return;
        var prefix = SessionTag(session) + ".";
        var trusted = LocksHold(folder, cached: false);
        List<string> pending = [];
        foreach (var marker in Directory.EnumerateFiles(folder, "*" + WritingSuffix))
        {
            if (Path.GetFileName(marker).StartsWith(prefix, StringComparison.Ordinal)) pending.Add(marker);
            else if (trusted) Writing.Ended(marker, trusted);
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            pending.RemoveAll(marker => Writing.Ended(marker, trusted));
            if (pending.Count == 0) return;
            if (clock.Elapsed >= limit)
            {
                throw new IOException(string.Create(CultureInfo.InvariantCulture,
                    $"a test host started writing a result of session {session} before the seal and has not finished after {limit.TotalSeconds} seconds ({string.Join(", ", pending.Select(Path.GetFileName))})"));
            }

            Thread.Sleep(WaitInterval);
        }
    }

    /// <summary>
    /// .NET의 파일 잠금을 끄는 런타임 설정(AppContext 스위치와 환경 변수). 켜면 Unix에서 FileShare가 flock이 되지 않는다. .NET처럼 스위치를 먼저 보고,
    /// 없으면 변수의 1이나 true를 본다.
    /// </summary>
    static bool LockingOff() =>
        AppContext.TryGetSwitch("System.IO.DisableFileLocking", out var off)
            ? off
            : Environment.GetEnvironmentVariable("DOTNET_SYSTEM_IO_DISABLEFILELOCKING") is { } value && (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase));

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Locking = [with(StringComparer.Ordinal)];

    /// <summary>
    /// 이 프로세스에서 결과 폴더 <paramref name="folder"/>의 FileShare.None이 다른 열기를 막는지. 파일 잠금을 껐거나(<see cref="LockingOff"/>), 파일 하나를
    /// FileShare.None으로 두 번 열 수 있으면 막지 못한다. 두 번째는 .NET이 flock을 걸지 못해도(ENOTSUP, ENOLCK) 조용히 넘기는 파일 시스템이다. 시험 파일은
    /// <see cref="Temporary"/> 이름이라 읽는 쪽이 열지 않고, 바로 지운다. <paramref name="cached"/>면 폴더마다 한 번만 잰다.
    /// </summary>
    static bool LocksHold(string folder, bool cached)
    {
        if (LockingOff()) return false;
        if (cached && Locking.TryGetValue(folder, out var known)) return known;
        var probe = Temporary(Path.Combine(folder, "lock-probe"));
        bool holds;
        using (new FileStream(probe, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 0, FileOptions.DeleteOnClose))
        {
            try
            {
                using (new FileStream(probe, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 0))
                {
                }

                holds = false;
            }
            catch (Exception error) when (error is IOException and not FileNotFoundException and not DirectoryNotFoundException)
            {
                holds = true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                holds = false;
            }

            if (!OperatingSystem.IsWindows()) File.Delete(probe);
        }

        if (cached) Locking[folder] = holds;
        return holds;
    }

    /// <summary>
    /// 세션 하나에 결과를 쓰는 중이라는 표지(#214). 엔진은 세션의 파일을 쓰기 전에 이것을 만들고, 봉인을 다시 본 뒤 쓰고, 다 쓰면 지운다. 봉인은 봉인 파일을
    /// 만든 뒤 그때 있던 표지가 모두 끝나기를 기다린다(<see cref="AwaitWrites"/>). 봉인을 보지 못하고 들어간 쓰기라면 그 표지는 봉인 파일보다 먼저 생겼으므로
    /// 봉인이 그것을 보고, 그 쓰기는 봉인이 끝나기 전에 폴더에 닿는다. 봉인 뒤에 만든 표지의 쓰기는 봉인을 본다. 그래서 판정한 뒤에는 결과가 더 닿지 않는다.
    /// 이름은 <see cref="SessionTag"/>, 점, 무작위 16진수 16자리, 이 프로세스의 잠금을 믿을 수 없으면 <see cref="UnlockedMark"/>, 그리고
    /// <see cref="WritingSuffix"/>다(43바이트나 52바이트). 쓰는 프로세스는 표지를 FileShare.None으로 열어 둔다. Windows에서는 그 핸들이 다른 열기를 막고,
    /// Unix에서는 .NET이 배타적 권고 잠금(flock)을 건다. 그래서 잠금을 믿을 수 있으면 표지를 열 수 있을 때 쓰던 프로세스가 죽은 것이다. Windows는 죽은
    /// 프로세스의 표지를 스스로 지우고(DeleteOnClose), Unix에서는 봉인이 잠근 채 지운다. .NET의 파일 잠금을 껐거나(DOTNET_SYSTEM_IO_DISABLEFILELOCKING)
    /// 파일 시스템이 flock을 받지 않으면 열린다는 것이 증거가 아니므로, 그런 프로세스는 이름에 <see cref="UnlockedMark"/>를 달고 봉인은 그 표지를 지우지 않는다.
    /// </summary>
    public sealed class Writing : IDisposable
    {
        /// <summary>표지를 만들다 실패하면(무작위 이름이 겹치거나, Unix에서 봉인이 막 만든 표지를 죽은 것으로 보고 지웠으면) 다시 해 보는 횟수. 값은 가설이다.</summary>
        const int Attempts = 10;

        readonly FileStream marker;
        readonly string path;

        Writing(FileStream marker, string path) => (this.marker, this.path) = (marker, path);

        /// <summary>결과 폴더 <paramref name="folder"/>에 세션 <paramref name="session"/>의 표지를 만든다. 폴더가 없으면 만든다. 만들지 못하면 던진다.</summary>
        public static Writing Begin(string folder, string session)
        {
            Directory.CreateDirectory(folder);
            var mark = LocksHold(folder, cached: true) ? "" : UnlockedMark;
            for (var attempt = 1; ; attempt++)
            {
                var path = Path.Combine(folder, SessionTag(session) + "." + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)) + mark + WritingSuffix);
                FileStream marker;
                try
                {
                    marker = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 0, FileOptions.DeleteOnClose);
                }
                catch (IOException) when (attempt < Attempts && Directory.Exists(folder))
                {
                    continue;
                }

                // Unix에서는 파일을 만든 뒤에 잠근다. 그 사이에 봉인이 이 표지를 열어 죽은 것으로 보고 지웠으면, 봉인이 이 쓰기를 기다리지 않으므로 새로 만든다.
                if (File.Exists(path)) return new(marker, path);
                marker.Dispose();
                if (attempt >= Attempts) throw new IOException($"Proofmark cannot keep a marker of its write in {folder}: it disappeared {Attempts} times.");
            }
        }

        /// <summary>표지를 지운다. Unix에서는 잠근 채 지운다. 잠금을 풀고 지우면 그 사이 봉인이 열어 죽은 표지로 볼 수 있다. Windows는 핸들을 닫을 때 지운다.</summary>
        public void Dispose()
        {
            if (!OperatingSystem.IsWindows())
            {
                try
                {
                    File.Delete(path);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                }
            }

            marker.Dispose();
        }

        /// <summary>
        /// 표지 하나가 끝났는지. 없으면 끝났다. 있으면 쓰던 프로세스가 죽었다는 증거가 있을 때만 지우고 끝난 것으로 본다: 봉인하는 쪽의 잠금을 믿을 수 있고
        /// (<paramref name="trusted"/>), 표지에 <see cref="UnlockedMark"/>가 없고, FileShare.None으로 열린다. 쓰는 프로세스가 열어 둔 동안은 열리지 않는다.
        /// 권한이 없어 열지 못한 표지는 끝나지 않은 것이다.
        /// </summary>
        internal static bool Ended(string path, bool trusted)
        {
            if (!trusted || path.EndsWith(UnlockedMark + WritingSuffix, StringComparison.Ordinal)) return !File.Exists(path);
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 0))
                {
                    // Unix: 잠근 채 지운다. 지우기 전에 잠금을 풀면, 막 표지를 만든 쓰기가 잠그고 남은 것을 보고 들어간 뒤에 지워질 수 있다.
                    if (!OperatingSystem.IsWindows()) File.Delete(path);
                }

                // Windows: 이 핸들이 FileShare.None이라 열어 둔 채로는 지우지 못한다. 쓰는 쪽은 만들 때 이미 열어 두므로 그 사이를 노릴 쓰기가 없다.
                if (OperatingSystem.IsWindows()) File.Delete(path);
                return true;
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// 파일 하나를 바꿔 넣기 전에 쓰는 임시 파일의 이름: 그 경로, 점, 무작위 16진수 16자리, <c>.tmp</c>. 이름 한도가 143바이트인 파일 시스템(eCryptfs)에서도
    /// 가장 긴 결과 파일 이름(읽을 부분 64자, 키 해시, 세션, 두 자리 번호, 꼬리)에 붙어 135바이트다.
    /// </summary>
    public static string Temporary(string path) => path + "." + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)) + ".tmp";

    /// <summary>마지막 점의 앞과 뒤. 점이 없으면 앞은 비고 뒤가 전부다.</summary>
    static (string Front, string Last) SplitLast(string name) => name.LastIndexOf('.') is >= 0 and var dot ? (name[..dot], name[(dot + 1)..]) : ("", name);

    static bool IsReservedOnWindows(string name) =>
        name.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL"
        || (name.Length == 4 && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && char.IsAsciiDigit(name[3]));
}
