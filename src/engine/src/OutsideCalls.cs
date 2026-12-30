#if PROOFMARK_CLI
namespace Proofmark.Cli;
#else
namespace Proofmark;
#endif

/// <summary>
/// .NET의 공개 메서드 가운데 이 프로세스 밖에 닿거나 파일을 보는 것의 표(#226). 무엇을 어느 인자로 알 수 있는지를 말한다. 세 곳이 함께 쓴다: 바로 부르는 자리를 감싸는 CLI의 DiskProbe, 리플렉션으로 부르는 것과 dynamic으로 부르는
/// 것을 막는 엔진의 OutsideGuard. 표가 따로 있으면 한쪽에만 적은 메서드가 빠져나간다.
/// </summary>
internal static class OutsideCalls
{
    const byte Text = 0x0E, Boolean = 0x02;
    const string Io = "System.IO";

    /// <summary>알릴 것의 자리가 인자가 아니다: 값이 없거나, 부른 뒤의 결과거나, 값 없이 부른 뒤에 알린다.</summary>
    public const int None = -1, Result = -2, After = -3;

    /// <summary>이 값에서 인자의 자리를 뺀 것은 그 out 인자가 부른 뒤에 가리키는 객체다.</summary>
    public const int Referred = -1000;

    /// <summary>
    /// 감싼 호출이 돌려준 것과 던진 예외에서, 엔진이 보낸 자리(StubShadow)를 사용자가 적은 경로로 되돌리는 함수의 이름. 감싼 코드가 AppContext에서 이 이름으로 <c>Func&lt;object, object&gt;</c>를 찾는다. Back은
    /// 이번 호출에 적은 글자로, Typed는 앞에서 목록을 만들 때 적은 글자로(<see cref="IsListing"/>), Full은 완전한 경로로 되돌리고, Later는 작업이 던질 예외만 고친다.
    /// </summary>
    public const string Back = "Proofmark.Back", Typed = "Proofmark.Typed", Full = "Proofmark.Full", Later = "Proofmark.Later";

    /// <summary>XML 글에 적힌 다른 파일을 .NET이 열 때 쓸 인자(XmlResolver)를, 엔진이 여는 것을 볼 수 있는 것으로 바꾸는 함수의 이름. <see cref="Back"/>과 같은 모양이다.</summary>
    public const string Resolver = "Proofmark.Resolver";

    const string Listing = "System.IO.Enumeration";

    /// <summary>
    /// 이번 호출에 받은 글자와 상관없이 경로를 말하는 멤버와, 그것을 되돌리는 함수. 경로를 받지 않아 알릴 것이 없는 것도 있다: 열어 둔 파일의 이름, 지켜본 폴더의 사건, 현재 폴더에서 푼 경로, 목록에서 찾은 것. 나중에 스스로 파일을 찾아
    /// 여는 객체(XML의 주소를 푸는 것, 폴더에서 읽는 ResourceManager)도 여기서 받아, 엔진이 볼 수 있는 것으로 바꾼다.
    /// </summary>
    public static string? Shows(string space, string type, string name) => (space, type, name) switch
    {
        (Listing, "FileSystemEntry", "ToSpecifiedFullPath" or "get_OriginalRootDirectory") => Typed,
        (Io, "FileStream", "get_Name") or (Io, "FileSystemWatcher", "get_Path") or (Io, "FileSystemEventArgs", "get_FullPath") or (Io, "RenamedEventArgs", "get_OldFullPath") or (Io, "FileInfo", "CopyTo")
            or (Io, "FileInfo" or "DirectoryInfo", ".ctor") or (Io, "Directory", "GetCurrentDirectory" or "GetParent") or (Io, "Path", "GetFullPath") or ("System", "Environment", "get_CurrentDirectory")
            or (Listing, "FileSystemEntry", "ToFullPath" or "ToFileSystemInfo" or "get_Directory" or "get_RootDirectory")
            or ("System.Diagnostics", "FileVersionInfo", "get_FileName")
            or ("System.Xml", "XmlUrlResolver" or "XmlValidatingReader", ".ctor") or ("System.Xml", "XmlResolver", "get_FileSystemResolver") or ("System.Resources", "ResourceManager", "CreateFileBasedResourceManager")
            // 감싸지 않은 ASP.NET Core가 말하는 것.
            or ("Microsoft.Extensions.Hosting", "IHostEnvironment", "get_ContentRootPath") or ("Microsoft.AspNetCore.Hosting", "IWebHostEnvironment", "get_WebRootPath")
            or ("Microsoft.Extensions.FileProviders", "IFileInfo", "get_PhysicalPath") or ("Microsoft.Extensions.FileProviders", "PhysicalFileProvider", "get_Root") => Full,
        _ => null,
    };

    /// <summary>폴더의 목록을 직접 만드는 제네릭 형식인가. 만들 때 폴더를 받고, 찾은 것은 <see cref="IsEntry"/>의 구조체로 말한다.</summary>
    public static bool IsListing(string space, string type) => space == Listing && type is "FileSystemEnumerable`1" or "FileSystemEnumerator`1";

    /// <summary>목록에서 찾은 것 하나를 말하는 구조체(ref struct)인가.</summary>
    public static bool IsEntry(string space, string type) => space == Listing && type == "FileSystemEntry";

    /// <summary>이 표가 보는 네임스페이스. 그 아래의 것도 든다.</summary>
    static readonly string[] Spaces =
    [
        "System.IO", "System.Xml", "System.Text.Json", "System.Reflection", "System.Diagnostics", "System.Security.Cryptography", "System.Runtime.Loader", "System.Resources", "System.Net", "Microsoft.Win32", "System.Data",
        "System.Linq.Expressions", "System.Threading", "System.Runtime.InteropServices", "System.Formats.Tar", "System.ComponentModel", "Microsoft.CSharp.RuntimeBinder", "Microsoft.VisualBasic", "SQLitePCL",
        "Microsoft.Extensions.Logging", "Microsoft.Extensions.DependencyInjection", "Microsoft.AspNetCore.DataProtection", // glossary-ignore: .NET의 네임스페이스
    ];

    /// <summary>이 표가 보는 형식인가.</summary>
    public static bool Watches(string space, string type) => (space, type) is ("System", "Environment" or "Activator" or "Type" or "Delegate" or "AppDomain") or ("System.Runtime", "ProfileOptimization")
        || Array.Exists(Spaces, one => space.StartsWith(one, StringComparison.Ordinal) && (space.Length == one.Length || space[one.Length] == '.'));

    /// <summary>
    /// 글자나 Uri를 받는 매개 변수가 읽을 파일을 가리킬 수 있는가. .NET은 그런 것에 늘 file, path, uri 같은 이름을 붙인다. 이름을 모르면 그렇다고 본다. 다른 글자(JSON, 열의 이름, SQL)까지 그 이름의 파일이
    /// 있는지 물으면 사례마다 디스크를 수천 번 본다.
    /// </summary>
    public static bool IsFile(string space, string type, string method, string? parameter)
    {
        // 주소를 풀거나 적어 두기만 하고 열지 않는다. XML의 파일을 여는 것은 XmlResolver.GetEntity다.
        if ((type, method) is ("XmlResolver" or "XmlUrlResolver" or "XmlPreloadedResolver" or "XmlSecureResolver", "ResolveUri" or "SupportsType") or ("XmlPreloadedResolver", "Add" or "Remove") or ("XmlSchemaValidator", "set_SourceUri")
            or ("SubjectAlternativeNameBuilder", "AddUri")) return false;
        if (parameter is not { Length: > 0 }) return true;
        // 속성을 적는 메서드의 매개 변수는 모두 value다.
        if (parameter == "value" && method.StartsWith("set_", StringComparison.Ordinal)) parameter = method[4..];
        // 웹의 주소와, 예외가 말할 글자는 파일이 아니다.
        if (type.EndsWith("Exception", StringComparison.Ordinal) || space.StartsWith("System.Net.Http", StringComparison.Ordinal) || (space == "System.Net" && type is "Cookie" or "CookieContainer" or "CredentialCache" or "WebProxy")) return false;
        // 스키마의 자리는 적어 두기만 하는 것이다. 여는 것은 XML의 주소를 푸는 객체다(엔진의 StubXml).
        return !Array.Exists((string[])["namespace", "xpath", "profile", "schemaLocation"], Has) && Array.Exists((string[])["file", "path", "uri", "url", "dir", "folder", "location", "unmanagedDll"], Has);

        bool Has(string part) => parameter.Contains(part, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 주소(uri, url)로 받은 것을 그 자리에서 열어 읽는가. 바로 부르면 경로일 수도 있는 글자(any)로 알리지만, 부를 것의 이름만 알 때(dynamic)는 파일을 읽는 것으로 본다.
    /// </summary>
    public static bool ReadsAddress(string space, string type, string name) => (space, type, name) is ("System.Xml", "XmlReader", "Create") or ("System.Xml", "XmlTextReader", ".ctor") or ("System.Xml", "XmlUrlResolver", "GetEntity" or "GetEntityAsync")
        or ("System.Xml.Linq", "XDocument" or "XElement", "Load") or ("System.Xml.XPath", "XPathDocument", ".ctor") or ("System.Xml.Schema", "XmlSchemaCollection" or "XmlSchemaSet", "Add") or ("System.Xml.Xsl", "XslCompiledTransform" or "XslTransform", "Load");

    /// <summary>경로를 받는 일인가. 엔진이 이 호스트만의 폴더로 보낸 경로면 바꿔 넘긴다.</summary>
    public static bool IsPath(string kind) => kind is ResultFormat.DiskOwn or ResultFormat.DiskOpen or ResultFormat.DiskSee or ResultFormat.DiskItself or ResultFormat.DiskList or ResultFormat.DiskTree or ResultFormat.DiskAny
        or ResultFormat.DiskObject or ResultFormat.DiskRemove or ResultFormat.DiskInto or ResultFormat.DiskMake
        or ResultFormat.DiskUnseen or ResultFormat.DiskWatch or ResultFormat.DiskGo or ResultFormat.SqliteOpen or ResultFormat.PostgresText or ResultFormat.OutsideLoad;

    /// <summary>엔진이 막을 수 있어야 하는 일인가. 보기만 하는 것은 아니다.</summary>
    public static bool IsGuarded(string kind) => kind.StartsWith(ResultFormat.OutsideWait, StringComparison.Ordinal) || kind is ResultFormat.DiskOwn or ResultFormat.DiskOpen or ResultFormat.DiskRemove or ResultFormat.DiskLink or ResultFormat.DiskInto or ResultFormat.OutsideOpen or ResultFormat.OutsideTarget
        or ResultFormat.DiskMake or ResultFormat.OutsideProcess or ResultFormat.OutsideKeys or ResultFormat.OutsideAddress or ResultFormat.OutsideEntry or ResultFormat.OutsideRecord or ResultFormat.OutsideInvoke or ResultFormat.OutsideBlind or ResultFormat.OutsideType or ResultFormat.OutsideLoad or ResultFormat.OutsideBinder or ResultFormat.OutsideNamed or ResultFormat.SqliteOpen or ResultFormat.SqliteOpened or ResultFormat.SqliteExtensions || kind.StartsWith(ResultFormat.Postgres, StringComparison.Ordinal) || kind.StartsWith(ResultFormat.OutsideBlock, StringComparison.Ordinal);

    /// <summary>바깥 상태를 바꿀 수 있는 호출과, 부르기 전에 엔진이 막을지 볼 것. 파일을 쓰고 여는 것은 <see cref="Probes"/>의 own과 open이 함께 알린다.</summary>
    public static List<(int Index, string Kind)> Reaches(string space, string type, string name, bool instance, bool returns, List<OutsideArgument> arguments, DriverPart part)
    {
        const string remove = ResultFormat.DiskRemove, own = ResultFormat.DiskOwn, into = ResultFormat.DiskInto;
        var isLater = name.EndsWith("Async", StringComparison.Ordinal);
        if (isLater) name = name[..^5];
        List<int> texts = [.. Enumerable.Range(0, arguments.Count).Where(i => arguments[i].Code == Text)];
        List<(int, string)> Block(string what) => [(None, ResultFormat.OutsideBlock + what)];
        List<(int, string)> Connect() =>
        [
            .. Enumerable.Range(0, arguments.Count).Where(i => arguments[i].Code == Text || arguments[i].Name is "EndPoint" or "IPEndPoint" or "DnsEndPoint" or "IPAddress").Take(1).Select(i => (i, ResultFormat.OutsideHost)),
            .. Enumerable.Range(0, arguments.Count).Where(i => arguments[i].Code == 0x08).Take(1).Select(i => (i, ResultFormat.OutsidePort)), .. Block("connect a socket"),
        ];
        List<(int, string)> At(int index, string kind) => index < arguments.Count ? [(index, kind)] : [];
        List<(int, string)> LastText(string kind) => texts.Count == 0 ? [] : [(texts[^1], kind)];
        List<(int, string)> Filled() => [(returns ? Result : After, ResultFormat.DiskFilled)];
        // 속성은 값을 쓰는 식(Bind)에 넘길 때만 본다. 다른 식(MakeMemberAccess)은 읽는다.
        List<(int, string)> Methods() => [.. Enumerable.Range(0, arguments.Count).Where(i => arguments[i].Name is "MethodInfo" or "ConstructorInfo" or "MethodBase" || (arguments[i].Name == "MemberInfo" && name.EndsWith("Bind", StringComparison.Ordinal))).Select(i => (i, ResultFormat.OutsideBlind))];
        List<(int, string)> Arrays() => [.. Enumerable.Range(1, arguments.Count - 1).Where(i => arguments[i].Code == 0x1D).Select(i => (i, ResultFormat.DiskAny))];
        if (instance && name is "Open" or "OpenConnection" && arguments.Count <= 2 && space != Io) return [(0, ResultFormat.OutsideOpen)];
        if (space == "SQLitePCL")
        {
            if (!ResultFormat.OpensSqlite(name) || (part == DriverPart.SqliteNative)) return [];
            var number = Enumerable.Range(0, arguments.Count).Where(i => arguments[i].Code == 0x08).Take(1);
            var made = arguments.FindIndex(a => a.Code == 0x10);
            return part != DriverPart.Sqlite ? Block("open SQLite without Microsoft.Data.Sqlite")
                : name == "sqlite3_enable_load_extension" ? [.. number.Select(i => (i, ResultFormat.SqliteExtensions))]
                : name.StartsWith("sqlite3_open", StringComparison.Ordinal) && texts.Contains(0) && made > 0
                    ? [.. number.Select(i => (i, ResultFormat.SqliteFlags)), (0, ResultFormat.SqliteOpen), (Referred - made, ResultFormat.SqliteOpened)]
                    : Block("use " + name + " of SQLite");
        }

        var changes = name.StartsWith("Set", StringComparison.Ordinal) || name.StartsWith("set_", StringComparison.Ordinal);
        // 막지는 않지만 다른 프로세스와 서로 보이는 것. 구현이 도는 동안에는 기다려야 한다(엔진의 Turn).
        List<(int, string)> Wait(string what) => [(None, ResultFormat.OutsideWait + what)];
        return (space, type) switch
        {
            ("Microsoft.Win32", "Registry" or "RegistryKey" or "RegistryHive") when !(changes || name.StartsWith("Create", StringComparison.Ordinal) || name.StartsWith("Delete", StringComparison.Ordinal)) => Wait("registry"),
            ("System.Diagnostics", "Process") when name.StartsWith("GetProcess", StringComparison.Ordinal) || name == "TryGetProcessById" => Wait("processes"),
            ("Microsoft.Win32.SafeHandles", "SafeProcessHandle") when name is "Open" or "TryOpen" => Wait("processes"),
            ("System.IO.MemoryMappedFiles", "MemoryMappedFile") when name is "CreateNew" or "CreateOrOpen" or "OpenExisting" && texts.Contains(0) => Wait("shared memory"),
            ("System.IO.Pipes", "NamedPipeServerStream") when name == ".ctor" => Wait("named pipe"),
            ("System.Net.NetworkInformation", "IPGlobalProperties" or "NetworkInterface" or "NetworkChange") => Wait("network"),
            ("System.Diagnostics", "EventLog") when name.StartsWith("Get", StringComparison.Ordinal) || name.StartsWith("get_", StringComparison.Ordinal) || name.EndsWith("Exists", StringComparison.Ordinal) => Wait("event log"),
            (Io, "FileSystemWatcher") => [.. Wait("file system events"), .. name is ".ctor" or "set_Path" && texts.Count > 0 ? At(texts[0], ResultFormat.DiskWatch) : []],
            (Io, "File") => name switch
            {
                "Delete" => At(0, remove),
                "Move" => At(0, remove),
                "Replace" => [.. At(0, remove), .. At(1, remove), .. texts.Contains(2) ? At(2, own) : []],
                // 하드 링크에 쓰면 가리키는 파일의 내용이 바뀐다. 그 파일도 쓰려고 여는 것이다.
                "CreateHardLink" => [.. At(0, own), .. At(1, ResultFormat.DiskOpen)],
                "CreateSymbolicLink" => At(0, ResultFormat.DiskLink),
                "Encrypt" or "Decrypt" => At(0, own),
                _ => changes ? At(0, own) : [],
            },
            (Io, "Directory") => name switch
            {
                "Delete" => At(0, remove),
                "Move" => [.. At(0, remove), .. At(1, own)],
                "CreateDirectory" => At(0, ResultFormat.DiskMake),
                "CreateSymbolicLink" => At(0, ResultFormat.DiskLink),
                "CreateTempSubdirectory" => [(Result, ResultFormat.DiskMade)],
                "SetCurrentDirectory" => At(0, ResultFormat.DiskGo),
                _ => changes ? At(0, own) : [],
            },
            (Io, "Path") when name == "GetTempFileName" => [(Result, ResultFormat.DiskMade)],
            (Io, "FileInfo" or "DirectoryInfo" or "FileSystemInfo") when instance => name switch
            {
                "Delete" => [(0, remove)],
                "MoveTo" => [(0, remove), (After, ResultFormat.DiskMoved)],
                "Replace" => [(0, remove), .. At(1, remove), .. texts.Contains(2) ? At(2, own) : []],
                "Create" when type != "FileInfo" => [(0, ResultFormat.DiskMake)],
                "CreateSubdirectory" => [(Result, ResultFormat.DiskMake)],
                "CreateAsHardLink" => [(0, own), .. At(1, ResultFormat.DiskOpen)],
                "CreateAsSymbolicLink" => [(0, ResultFormat.DiskLink)],
                "Encrypt" or "Decrypt" => [(0, own)],
                _ => changes ? [(0, own)] : [],
            },
            (Io, "FileSystemAclExtensions") => name switch
            {
                "GetAccessControl" => [],
                "CreateDirectory" => At(1, ResultFormat.DiskMake),
                "Create" when arguments is [{ Name: "DirectoryInfo" }, ..] => At(0, ResultFormat.DiskMake),
                _ => At(0, own),
            },
            (Io, "DriveInfo") when name == "set_VolumeLabel" => Block("change the name of a drive"),
            ("System.IO.MemoryMappedFiles", "MemoryMappedFile") when name == "CreateFromFile" && texts.Contains(0) => At(0, own),
            // 파일이 아니라 스트림에 담으면 글자는 읽을 폴더 하나다.
            ("System.IO.Compression", "ZipFile") => name switch { "CreateFromDirectory" => texts.Count > 1 ? LastText(own) : [], "ExtractToDirectory" => [.. LastText(into), .. Filled()], "Open" => At(0, own), _ => [] },
            ("System.IO.Compression", "ZipFileExtensions") => name switch { "ExtractToFile" => LastText(own), "ExtractToDirectory" => [.. LastText(into), .. Filled()], _ => [] },
            ("System.Formats.Tar", "TarFile") => name switch { "CreateFromDirectory" => texts.Count > 1 ? LastText(own) : [], "ExtractToDirectory" => [.. LastText(into), .. Filled()], _ => [] },
            ("System.Formats.Tar", "TarEntry") when name == "ExtractToFile" => LastText(own),
            ("System.IO.IsolatedStorage", "IsolatedStorageFile") when !instance => Block("open isolated storage"),
            ("System.IO.IsolatedStorage", "IsolatedStorageFileStream") when name == ".ctor" => Block("open isolated storage"),
            ("System.IO.Pipes", "NamedPipeClientStream") when name == "Connect" => Block("connect to a named pipe"),
            ("System.IO.Pipes", "NamedPipeServerStream") when name is "WaitForConnection" or "BeginWaitForConnection" => Block("listen on a named pipe"),
            ("System.Xml.Linq", "XDocument" or "XElement" or "XStreamingElement") when name == "Save" && texts.Count > 0 => At(texts[0], own),
            ("System.Xml", "XmlDocument") when name == "Save" && texts.Count > 0 => At(texts[0], own),
            ("System.Data", "DataSet" or "DataTable") when name is "WriteXml" or "WriteXmlSchema" && texts.Count > 0 => At(texts[0], own),
            ("System.Resources", "ResourceWriter") when name == ".ctor" && texts.Contains(0) => At(0, own),
            ("System.Xml", "XmlWriter" or "XmlTextWriter") when name is "Create" or ".ctor" && texts.Contains(0) => At(0, own),
            ("System", "Environment") when name == "set_CurrentDirectory" => At(0, ResultFormat.DiskGo),
            // 사용자의 표준 폴더. 만들라고 하는지를 먼저 알린다.
            ("System", "Environment") when name == "GetFolderPath" && arguments.Count == 2 => [(1, ResultFormat.DiskMode), (0, ResultFormat.DiskMake)],
            ("System", "Environment") when name is "Exit" or "FailFast" => [(None, part == DriverPart.Tool ? ResultFormat.OutsideLeave : ResultFormat.OutsideEnd)],
            _ when ResultFormat.StartsProcess(space, type, name) => Block("start another process"),
            _ when ResultFormat.StopsProcess(space, type, name) => Block("stop another process"),
            ("System.Diagnostics", "Process") when instance && name is "set_PriorityClass" or "set_PriorityBoostEnabled" or "set_ProcessorAffinity" or "set_MinWorkingSet" or "set_MaxWorkingSet" => [(0, ResultFormat.OutsideProcess)],
            ("System.Diagnostics", "ProcessThread") when changes || name == "ResetIdealProcessor" => [(0, ResultFormat.OutsideProcess)],
            // .NET의 다음 판이 더하는 정적 메서드는 무엇을 하는지 모른다.
            ("System.Diagnostics", "Process") when !instance && name is not (".ctor" or "GetCurrentProcess" or "EnterDebugMode" or "LeaveDebugMode") => Block("use " + name + " of Process"),
            ("System.Threading", "Mutex" or "Semaphore" or "EventWaitHandle" or "MutexAcl" or "SemaphoreAcl" or "EventWaitHandleAcl") when texts.Count > 0 && (name is ".ctor" or "Create" || name.EndsWith("OpenExisting", StringComparison.Ordinal)) => At(texts[0], ResultFormat.OutsideNamed),
            ("System.Diagnostics", "EventLog") when name.StartsWith("Write", StringComparison.Ordinal) || name.StartsWith("Delete", StringComparison.Ordinal) || name is "CreateEventSource" or "Clear" or "ModifyOverflowPolicy" or "RegisterDisplayName" || changes && name == "set_MaximumKilobytes"
                => Block("change the Windows event log"),
            ("System.Diagnostics", "EventLogTraceListener") when !instance => Block("change the Windows event log"),
            ("System.Diagnostics", "TextWriterTraceListener" or "DelimitedListTraceListener" or "XmlWriterTraceListener") when texts.Contains(0) && !instance => At(0, own),
            ("System.Diagnostics", "DefaultTraceListener") when name == "set_LogFileName" => At(1, own),
            // 이름을 푸는 것은 네트워크에 묻는 일이다. 이 컴퓨터의 것과 허락한 서버의 것만 엔진이 지나가게 한다.
            ("System.Net", "Dns" or "DnsResolver") when ResultFormat.LooksUp(name) is { } asks =>
                Enumerable.Range(0, arguments.Count).Where(i => arguments[i].Code == Text || arguments[i].Name == "IPAddress").Take(1).Select(i => (i, asks)).ToList() is { Count: > 0 } wanted ? wanted : Block("look up a name on the network"),
            ("System.Net.Sockets", "Socket") when name is "Connect" or "BeginConnect" => Connect(),
            ("System.Net.Sockets", "Socket") when name is "Bind" or "Listen" => [(0, ResultFormat.OutsideServer), (name == "Bind" ? 1 : 0, ResultFormat.OutsideHost), .. Block("listen on a socket")],
            // 비동기로 받는 사건에는 듣는 곳이 적히므로 그것으로 가린다.
            ("System.Net.Sockets", "Socket" or "TcpListener") when name is "Accept" or "AcceptSocket" or "AcceptTcpClient" && !isLater => [(0, ResultFormat.OutsideAccepts)],
            ("System.Net.Sockets", "Socket") when name is "SendTo" or "BeginSendTo" => Block("send on a socket"),
            ("System.Net.Sockets", "SocketTaskExtensions") when name == "Connect" => Connect(),
            ("System.Net.Sockets", "SocketTaskExtensions") when name == "SendTo" => Block("send on a socket"),
            ("System.Net.Sockets", "TcpClient") when name is "Connect" or "BeginConnect" || (name == ".ctor" && arguments.Any(a => a.Code is Text or 0x12 or 0x08)) => Connect(),
            ("System.Net.Sockets", "UdpClient") when name is "Connect" or "BeginConnect" or "Send" or "BeginSend" || (name == ".ctor" && arguments.Any(a => a.Code is Text or 0x12 or 0x08)) => Block("send on a socket"),
            ("System.Net.Sockets", "UdpClient") when name == "JoinMulticastGroup" => Block("join a multicast group"),
            ("System.Net.Sockets", "TcpListener") when name == "Start" => [(0, ResultFormat.OutsideServer), (0, ResultFormat.OutsideHost), .. Block("listen on a socket"), (After, ResultFormat.OutsideListens)],
            ("System.Net", "HttpListener") when name == "Start" => Block("listen on a socket"),
            ("System.Net", "WebClient" or "WebRequest" or "HttpWebRequest" or "FtpWebRequest") when instance && !name.StartsWith("get_", StringComparison.Ordinal) && !changes => Block("send a web request"),
            ("System.Net.Mail", "SmtpClient") when name.StartsWith("Send", StringComparison.Ordinal) => Block("send mail"),
            ("System.Net.NetworkInformation", "Ping") when name.StartsWith("Send", StringComparison.Ordinal) => Block("send a ping"),
            ("System.Net.WebSockets", "ClientWebSocket") when name == "Connect" => Block("connect a web socket"),
            ("System.Net.Quic", _) when name is "Connect" or "Listen" => Block("connect or listen with QUIC"),
            ("Microsoft.Win32", "Registry" or "RegistryKey") when changes || name.StartsWith("Create", StringComparison.Ordinal) || name.StartsWith("Delete", StringComparison.Ordinal) => Block("change the registry"),
            ("System", "Environment") when name == "SetEnvironmentVariable" && arguments.Count == 3 => [(2, ResultFormat.OutsideTarget)],
            ("System", "Type") when name.StartsWith("GetTypeFromProgID", StringComparison.Ordinal) || name.StartsWith("GetTypeFromCLSID", StringComparison.Ordinal) => Block("use a COM component"),
            // 이름과 찾는 방법(BindingFlags)을 먼저 알린다. 넘기는 값은 배열 안에 있다.
            ("System", "Type") when name == "InvokeMember" => [(1, ResultFormat.OutsideMember), (2, ResultFormat.OutsideMember), (0, ResultFormat.OutsideInvoke), .. At(4, ResultFormat.DiskObject), .. Arrays()],
            ("System", "Activator") when name == "CreateInstance" && arguments is [{ Name: "Type" }, ..] => [(0, ResultFormat.OutsideInvoke), .. Arrays()],
            ("System.ComponentModel", "TypeDescriptor") when name == "CreateInstance" => [.. At(1, ResultFormat.OutsideInvoke), .. Arrays()],
            // 형식을 이름으로 적은 것. 어느 어셈블리의 것인지 먼저 알린다.
            ("System", "Activator") when name == "CreateInstance" && arguments is [{ Code: Text }, { Code: Text }, ..] => [(0, ResultFormat.OutsideMember), (1, ResultFormat.OutsideType), .. Arrays()],
            ("System", "AppDomain") when name is "CreateInstance" or "CreateInstanceAndUnwrap" => [.. At(1, ResultFormat.OutsideMember), .. At(2, ResultFormat.OutsideType), .. Arrays()],
            ("System.Reflection", "Assembly") when instance && name == "CreateInstance" => [(0, ResultFormat.OutsideMember), .. At(1, ResultFormat.OutsideType), .. Arrays()],
            ("System", "Delegate") when name == "CreateDelegate" => Methods() is { Count: > 0 } bound ? bound : [.. At(2, ResultFormat.OutsideMember), .. At(1, ResultFormat.OutsideBlind)],
            ("System.Reflection", "MethodBase" or "MethodInfo" or "ConstructorInfo") when instance && name == "Invoke" =>
                [(0, ResultFormat.OutsideInvoke), .. Enumerable.Range(1, arguments.Count - 1).Where(i => i == 1 && arguments[i].Code == 0x1C).Select(i => (i, ResultFormat.DiskObject)), .. Arrays()],
            // 핸들에서 함수 포인터를 얻을 수 있다.
            ("System.Reflection", "MethodBase" or "MethodInfo" or "ConstructorInfo") when instance && name is "CreateDelegate" or "get_MethodHandle" => [(0, ResultFormat.OutsideBlind)],
            ("System.ComponentModel", "PropertyDescriptor") when name == "SetValue" => [(0, ResultFormat.OutsideInvoke)],
            // 넘길 인자를 스스로 담고 있다.
            ("System.ComponentModel.Design.Serialization", "InstanceDescriptor") when name == "Invoke" => [(0, ResultFormat.OutsideInvoke), (0, ResultFormat.DiskObject)],
            // 읽기만 하는 GetValue는 객체를 본 것으로 알린다(Probes).
            ("System.Reflection", "PropertyInfo") when instance && name == "SetValue" => [(0, ResultFormat.OutsideInvoke)],
            // 이름으로 찾는 것은 만들어진 식에 찾은 메서드가 있다.
            ("System.Linq.Expressions", "Expression") when name is "Call" or "New" or "Bind" => Methods() is { Count: > 0 } found ? found : [(Result, ResultFormat.OutsideBlind)],
            ("System.Linq.Expressions", "Expression") when name.EndsWith("Assign", StringComparison.Ordinal) => [(Result, ResultFormat.OutsideBlind)],
            ("System.Linq.Expressions", "Expression") => Methods(),
            ("System.Reflection.Emit", "ILGenerator") when name is "Emit" or "EmitCall" => Methods(),
            ("System.Reflection.Emit", "PersistedAssemblyBuilder") when name == "Save" => LastText(own),
            ("Microsoft.CSharp.RuntimeBinder", "Binder") when !instance => [(Result, ResultFormat.OutsideBinder)],
            // C#에서도 부를 수 있는 .NET의 것이다. 늦은 바인딩(NewLateBinding)은 dynamic과 같은 일을 리플렉션으로 한다.
            ("Microsoft.VisualBasic", "FileSystem") when name is not ("FreeFile" or "SPC" or "TAB") => Block("use files through Microsoft.VisualBasic"),
            ("Microsoft.VisualBasic", "Interaction") when name is "Shell" or "CreateObject" or "GetObject" or "SaveSetting" or "DeleteSetting" or "AppActivate" or "CallByName" => Block("use " + name + " of Microsoft.VisualBasic"),
            ("Microsoft.VisualBasic.FileIO", "FileSystem") when name is not ("CombinePath" or "GetName" or "GetParentPath") => Block("use files through Microsoft.VisualBasic"),
            ("Microsoft.VisualBasic.CompilerServices", "NewLateBinding" or "LateBinding" or "Versioned") when name.Contains("Late", StringComparison.Ordinal) || name == "CallByName" => Block("call a member that is known only at run time"),
            ("System.Xml.Xsl", "XslCompiledTransform" or "XslTransform") when name == "Transform" && texts.Count > 1 => LastText(own),
            ("System.Data.Common", "DataAdapter" or "DbDataAdapter") when name is "Fill" or "FillSchema" or "Update" => Block("use a database through a data adapter"),
            ("System.Reflection", "MethodInvoker" or "ConstructorInvoker") when name == "Create" => [(0, ResultFormat.OutsideBlind)],
            ("System.Reflection", "MethodInvoker" or "ConstructorInvoker") when instance => [.. Enumerable.Range(1, arguments.Count - 1).Where(i => arguments[i].Code == 0x1C).Select(i => (i, ResultFormat.DiskAny))],
            ("System.Reflection", "Assembly") when name is "LoadFrom" or "LoadFile" or "UnsafeLoadFrom" => At(0, ResultFormat.OutsideLoad),
            ("System.Reflection", "Assembly") when name == "Load" && arguments is [{ Code: 0x1D }, ..] => [(None, ResultFormat.OutsideLoad)],
            ("System", "Activator") when name == "CreateInstanceFrom" => At(0, ResultFormat.OutsideLoad),
            ("System", "AppDomain") when name is "CreateInstanceFrom" or "CreateInstanceFromAndUnwrap" or "ExecuteAssembly" => At(1, ResultFormat.OutsideLoad),
            ("System.Runtime.Loader", "AssemblyLoadContext") when name is "LoadFromAssemblyPath" or "LoadFromNativeImagePath" => [.. At(1, ResultFormat.OutsideLoad), .. At(2, ResultFormat.OutsideLoad)],
            ("System.Runtime.Loader", "AssemblyLoadContext") when name == "LoadFromStream" => [(None, ResultFormat.OutsideLoad)],
            // 바로 부르는 것은 부르지 않고 지나가게 한다(CLI의 DiskProbe).
            ("System.Runtime", "ProfileOptimization") or ("System.Runtime.Loader", "AssemblyLoadContext") when IsProfile(name) => Block("write a startup profile"),
            ("System.Runtime.InteropServices", "NativeLibrary") when name is not ("SetDllImportResolver" or "Free") => Block("load native code"),
            ("System.Runtime.InteropServices", "Marshal") when name == "GetDelegateForFunctionPointer" => Block("call native code"),
            ("System.Runtime.InteropServices", "Marshal") when name == "BindToMoniker" => Block("use a COM component"),
            // COM 부품이 스스로 쓴다.
            ("System.Runtime.InteropServices.ComTypes", "IPersistFile") when name == "Save" => At(1, own),
            ("System.Security.Cryptography", "CngKey") when !instance || name == "Delete" => Block("change the key store"),
            // 이름을 적은 것만 사용자의 키 저장소에 닿는다.
            ("System.Security.Cryptography", "RSACryptoServiceProvider" or "DSACryptoServiceProvider") when name == ".ctor" =>
                [.. Enumerable.Range(0, arguments.Count).Where(i => arguments[i].Name == "CspParameters").Select(i => (i, ResultFormat.OutsideKeys))],
            ("System.Security.Cryptography.X509Certificates", "X509Store") when name.StartsWith("Add", StringComparison.Ordinal) || name.StartsWith("Remove", StringComparison.Ordinal) => Block("change the certificate store"),
            // 데이터 보호의 키는 사용자 폴더에 있고, 로거는 만들어진 뒤에는 프레임워크 안에서 쓴다.
            (_, "IDeletableKeyManager" or "XmlKeyManager") when name == "DeleteKeys" => Block("delete the data protection keys"),
            ("Microsoft.Extensions.DependencyInjection", _) when name == "AddW3CLogging" => Block("write W3C log files"),
            _ => [],
        };
    }

    /// <summary>앱을 빨리 띄우려고 사용자의 폴더에 기록을 두는 메서드인가.</summary>
    public static bool IsProfile(string name) => name is "SetProfileRoot" or "StartProfile" or "SetProfileOptimizationRoot" or "StartProfileOptimization";

    /// <summary>
    /// 부르기 전에 알릴 인자와 그 뜻(<see cref="ResultFormat.DiskSee"/> 등). 순서대로 알린다. 적기만 하는 호출은 앞 실행의 것을 드러내지 않으므로 알리지 않거나 own이다.
    /// 뜻을 모르는 멤버의 글자는 본 것일 수 있다(any). 이름을 아는 쪽이 <see cref="IsFile"/>로 거른다.
    /// </summary>
    public static List<(int Index, string Kind)> Probes(string space, string type, string name, bool instance, List<OutsideArgument> arguments)
    {
        // 파일 이름을 받아 읽는 것이 없는 네임스페이스다. 막을 것만 본다.
        if (!Watches(space, type) || space == "SQLitePCL" || space.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal) || space.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal)) return [];
        const string own = ResultFormat.DiskOwn, open = ResultFormat.DiskOpen, see = ResultFormat.DiskSee, itself = ResultFormat.DiskItself, mode = ResultFormat.DiskMode;
        if (name.EndsWith("Async", StringComparison.Ordinal)) name = name[..^5];
        List<int> texts = [.. Enumerable.Range(0, arguments.Count).Where(i => arguments[i].Code == Text)];
        // 여는 방법과 하려는 일(FileAccess)을 먼저 알린다.
        IEnumerable<(int, string)> How() => Enumerable.Range(0, arguments.Count).Where(i => arguments[i].Name is "FileMode" or "FileAccess" or "FileStreamOptions").Select(i => (i, mode));
        List<(int, string)> First(string kind) => texts.Count == 0 ? [] : [(texts[0], kind)];
        var deep = arguments.Any(a => a.Name is "SearchOption" or "EnumerationOptions") ? ResultFormat.DiskTree : ResultFormat.DiskList;

        if (space == Io && !instance)
        {
            switch (type)
            {
                case "Path":
                    return name == "Exists" ? First(see) : [];
                case "File":
                    return name switch
                    {
                        "WriteAllText" or "WriteAllBytes" or "WriteAllLines" or "Create" or "CreateText" => First(own),
                        "AppendAllText" or "AppendAllBytes" or "AppendAllLines" or "AppendText" or "OpenWrite" => First(open),
                        "Open" or "OpenHandle" => [.. How(), .. First(open)],
                        "Copy" or "Move" => [(0, see), (1, own)],
                        "Delete" or "Encrypt" or "Decrypt" or "CreateSymbolicLink" or "CreateHardLink" => [],
                        _ when name.StartsWith("Set", StringComparison.Ordinal) => [],
                        "Replace" => [.. texts.Select(i => (i, see))],
                        "ResolveLinkTarget" or "GetAttributes" => First(itself),
                        _ => First(see),
                    };
                case "Directory":
                    return name switch
                    {
                        "Exists" or "GetCreationTime" or "GetCreationTimeUtc" => First(see),
                        "ResolveLinkTarget" => First(itself),
                        "GetFiles" or "GetDirectories" or "GetFileSystemEntries" or "EnumerateFiles" or "EnumerateDirectories" or "EnumerateFileSystemEntries" => First(deep),
                        "GetLastWriteTime" or "GetLastWriteTimeUtc" or "GetLastAccessTime" or "GetLastAccessTimeUtc" => First(ResultFormat.DiskList),
                        _ => [],
                    };
                case "FileStream":
                    return [.. How(), .. First(open)];
                case "StreamWriter":
                    return [.. Enumerable.Range(0, arguments.Count).Where(i => arguments[i].Code == Boolean && texts.Count > 0).Take(1).Select(i => (i, mode)), .. texts.Count > 0 && How().Any() ? [.. How(), .. First(open)] : First(own)];
                case "FileInfo" or "DirectoryInfo" or "DriveInfo" or "FileSystemWatcher" or "StringReader" or "StringWriter" or "MemoryStream" or "BinaryWriter":
                    return [];
                case "StreamReader" when texts.Contains(0):
                    return First(see);
            }
        }

        if (space == Io && type is "FileInfo" or "DirectoryInfo" or "FileSystemInfo")
        {
            return name switch
            {
                "get_Name" or "get_FullName" or "get_Extension" or "get_DirectoryName" or "get_Directory" or "get_Parent" or "get_Root" or "ToString" or "Delete" or "CreateSubdirectory" => [],
                _ when name.StartsWith("set_", StringComparison.Ordinal) => [],
                "Create" => type == "FileInfo" ? [(0, own)] : [],
                "CreateText" => [(0, own)],
                "AppendText" or "OpenWrite" => [(0, open)],
                "Open" => [.. How(), (0, open)],
                "CopyTo" or "MoveTo" => [(0, see), (1, own)],
                "get_LinkTarget" or "ResolveLinkTarget" or "get_Attributes" => [(0, itself)],
                _ when name.StartsWith("Enumerate", StringComparison.Ordinal) || name is "GetFiles" or "GetDirectories" or "GetFileSystemInfos" => [(0, deep)],
                _ => [(0, see)],
            };
        }

        // 받은 글자를 기억했다가 찾은 것마다 앞에 붙여 말한다.
        if (IsListing(space, type)) return [.. First(mode), .. First(ResultFormat.DiskTree)];
        // 파일은 찾을 때마다 본다(엔진의 StubResources). 여기서는 폴더가 있는지만 본다.
        if ((space, type, name) is ("System.Resources", "ResourceManager", "CreateFileBasedResourceManager")) return [(1, see)];
        // 열어 둔 파일을 읽는 호출. 여는 때에는 적으려는 것인지 읽으려는 것인지 모른다.
        if (space == Io && instance && type is "Stream" or "FileStream")
            return name.StartsWith("Read", StringComparison.Ordinal) || name.StartsWith("CopyTo", StringComparison.Ordinal) || name is "get_Length" or "BeginRead" ? [(0, see)] : [];
        if (instance && space == Io) return [];
        // 리플렉션으로 FileInfo의 속성을 읽는 것일 수 있다.
        if ((space, type, name) is ("System.Reflection", "PropertyInfo", "GetValue") or ("System.ComponentModel", "PropertyDescriptor", "GetValue") && instance) return [(1, ResultFormat.DiskObject)];

        return [.. Enumerable.Range(instance ? 1 : 0, arguments.Count - (instance ? 1 : 0))
            .Where(i => arguments[i].Code == Text || arguments[i].Name is "Uri" or "Stream" or "FileStream" or "FileInfo" or "DirectoryInfo" or "FileSystemInfo").Select(i => (i, ResultFormat.DiskAny))];
    }
}

/// <summary>메서드의 인자 하나. 인스턴스 메서드는 부르는 객체가 첫 인자다.</summary>
/// <param name="Code">서명에서 그 형식의 첫 바이트(II.23.1.16): 0x0E string, 0x02 bool, 0x08 int, 0x1C object, 0x10 참조로 넘기는 것, 0x1D 배열, 0x11 구조체, 0x12 클래스, 0x15 제네릭.</param>
/// <param name="Name">구조체와 클래스의 이름. 제네릭이거나 이 어셈블리가 정의한 형식이면 null이다.</param>
internal readonly record struct OutsideArgument(byte Code, string? Name);

/// <summary>어셈블리 하나가 맡은 일(CLI의 TestTools). 드라이버마다 보는 곳이 다르다.</summary>
internal enum DriverPart
{
    None,

    /// <summary>파일을 여는 관리 코드. 여기서 파일 이름을 본다.</summary>
    Sqlite,

    /// <summary>네이티브 SQLite를 부르기만 하는 코드. 부르는 쪽에서 막으므로 그 네이티브 호출은 둔다.</summary>
    SqliteNative,

    /// <summary>PostgreSQL에 붙는 관리 코드. 접속하는 DB의 이름을 바꾸고 보내는 SQL을 본다.</summary>
    Postgres,

    /// <summary>테스트 도구. 드라이버가 아니다. 프로세스를 끝내는 것만 본다.</summary>
    Tool,
}
