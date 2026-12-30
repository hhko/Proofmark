using System.Diagnostics;
using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using Microsoft.Win32.SafeHandles;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 파일, 소켓, HTTP, 이름, 프로세스로 바깥에 닿는 .NET 형식의 공개 멤버를 둘로 가른 표: stub 실행이 막아야 하는 것(Stopped)과, 혼자서는 바깥의 것을 바꾸지 않는 것(Free).
/// 새 .NET에 멤버나 형식이 생기면 <see cref="Unsorted"/>가 그 이름을 낸다. 그때 어느 쪽인지 정해 여기에 적는다. 막을 것에 적으면 <see cref="Calls"/>가 오버로드마다 부르는 코드를 만들어, 정말 막히는지 본다.
/// 이름은 메서드의 것이고, 생성자는 new, 속성에 쓰는 것은 set_속성이다.
/// </summary>
internal static class OutsideMembers
{
    sealed record Kind(Type Type, string Stopped, string Free);

    static readonly Kind[] kinds =
    [
        new(typeof(File),
            """
            AppendAllBytes AppendAllBytesAsync AppendAllLines AppendAllLinesAsync AppendAllText AppendAllTextAsync AppendText Copy Create CreateHardLink CreateText Decrypt Delete Encrypt Move Open OpenHandle
            OpenWrite Replace SetAttributes SetCreationTime SetCreationTimeUtc SetLastAccessTime SetLastAccessTimeUtc SetLastWriteTime SetLastWriteTimeUtc SetUnixFileMode WriteAllBytes WriteAllBytesAsync
            WriteAllLines WriteAllLinesAsync WriteAllText WriteAllTextAsync
            """,
            """
            CreateSymbolicLink Exists GetAttributes GetCreationTime GetCreationTimeUtc GetLastAccessTime GetLastAccessTimeUtc GetLastWriteTime GetLastWriteTimeUtc GetUnixFileMode OpenNullHandle OpenRead OpenText
            ReadAllBytes ReadAllBytesAsync ReadAllLines ReadAllLinesAsync ReadAllText ReadAllTextAsync ReadLines ReadLinesAsync ResolveLinkTarget
            """),
        new(typeof(FileInfo), "AppendText CopyTo Create CreateAsHardLink CreateText Decrypt Delete Encrypt MoveTo Open OpenWrite Replace set_IsReadOnly", "OpenRead OpenText new"),
        new(typeof(FileSystemInfo),
            "Delete set_Attributes set_CreationTime set_CreationTimeUtc set_LastAccessTime set_LastAccessTimeUtc set_LastWriteTime set_LastWriteTimeUtc set_UnixFileMode",
            "CreateAsSymbolicLink GetObjectData Refresh ResolveLinkTarget ToString"),
        new(typeof(Directory),
            "Delete Move SetCreationTime SetCreationTimeUtc SetLastAccessTime SetLastAccessTimeUtc SetLastWriteTime SetLastWriteTimeUtc",
            """
            CreateDirectory CreateSymbolicLink CreateTempSubdirectory EnumerateDirectories EnumerateFileSystemEntries EnumerateFiles Exists GetCreationTime GetCreationTimeUtc GetCurrentDirectory GetDirectories
            GetDirectoryRoot GetFileSystemEntries GetFiles GetLastAccessTime GetLastAccessTimeUtc GetLastWriteTime GetLastWriteTimeUtc GetLogicalDrives GetParent ResolveLinkTarget SetCurrentDirectory
            """),
        new(typeof(DirectoryInfo), "Delete MoveTo", "Create CreateSubdirectory EnumerateDirectories EnumerateFileSystemInfos EnumerateFiles GetDirectories GetFileSystemInfos GetFiles new"),
        // 이미 연 것에 쓰는 멤버는 가르지 않아도 된다: 옛 파일은 쓰려고 열 때 막힌다.
        new(typeof(FileStream), "new",
            "BeginRead BeginWrite CopyTo CopyToAsync DisposeAsync EndRead EndWrite Flush FlushAsync Lock Read ReadAsync ReadByte Seek SetLength Unlock Write WriteAsync WriteByte set_Position"),
        new(typeof(StreamWriter), "new", "Close DisposeAsync Flush FlushAsync Write WriteAsync WriteLine WriteLineAsync set_AutoFlush"),
        new(typeof(RandomAccess), "", "FlushToDisk GetLength Read ReadAsync SetLength Write WriteAsync"),
        // 이름 있는 공유 메모리(CreateNew, CreateOrOpen, OpenExisting)는 파일이 아니다.
        new(typeof(MemoryMappedFile), "CreateFromFile", "CreateNew CreateOrOpen CreateViewAccessor CreateViewStream Dispose OpenExisting"),
        new(typeof(FileSystemAclExtensions), "Create SetAccessControl", "CreateDirectory GetAccessControl"),
        // 이미 있는 파일에 덮어쓰지 못하는 것은 새 파일만 만든다.
        new(typeof(ZipFile), "ExtractToDirectory ExtractToDirectoryAsync Open OpenAsync", "CreateFromDirectory CreateFromDirectoryAsync OpenRead OpenReadAsync"),
        new(typeof(ZipFileExtensions), "ExtractToDirectory ExtractToDirectoryAsync ExtractToFile ExtractToFileAsync", "CreateEntryFromFile CreateEntryFromFileAsync"),
        new(typeof(TarFile), "ExtractToDirectory ExtractToDirectoryAsync", "CreateFromDirectory CreateFromDirectoryAsync"),
        new(typeof(TarEntry), "ExtractToFile ExtractToFileAsync", "ToString set_DataStream set_Gid set_LinkName set_Mode set_ModificationTime set_Name set_Uid"),
        // 잇기 전에는 아무것도 보내지 못한다. 묶기만 한 소켓은 듣지 않는다.
        new(typeof(Socket), "BeginConnect BeginSendTo Connect ConnectAsync Listen SendTo SendToAsync",
            """
            Accept AcceptAsync BeginAccept BeginDisconnect BeginReceive BeginReceiveFrom BeginReceiveMessageFrom BeginSend BeginSendFile Bind CancelConnectAsync Close Disconnect DisconnectAsync Dispose DuplicateAndClose
            EndAccept EndConnect EndDisconnect EndReceive EndReceiveFrom EndReceiveMessageFrom EndSend EndSendFile EndSendTo GetRawSocketOption GetSocketOption IOControl Poll Receive ReceiveAsync ReceiveFrom
            ReceiveFromAsync ReceiveMessageFrom ReceiveMessageFromAsync Select Send SendAsync SendFile SendFileAsync SendPacketsAsync SetIPProtectionLevel SetRawSocketOption SetSocketOption Shutdown new
            set_Blocking set_DontFragment set_DualMode set_EnableBroadcast set_ExclusiveAddressUse set_LingerState set_MulticastLoopback set_NoDelay set_ReceiveBufferSize set_ReceiveTimeout set_SendBufferSize
            set_SendTimeout set_Ttl set_UseOnlyOverlappedIO
            """),
        new(typeof(SocketTaskExtensions), "ConnectAsync SendToAsync", "AcceptAsync ReceiveAsync ReceiveFromAsync ReceiveMessageFromAsync SendAsync"),
        new(typeof(TcpClient), "BeginConnect Connect ConnectAsync new",
            "Close Dispose EndConnect GetStream set_Client set_ExclusiveAddressUse set_LingerState set_NoDelay set_ReceiveBufferSize set_ReceiveTimeout set_SendBufferSize set_SendTimeout"),
        new(typeof(TcpListener), "Start",
            """
            AcceptSocket AcceptSocketAsync AcceptTcpClient AcceptTcpClientAsync AllowNatTraversal BeginAcceptSocket BeginAcceptTcpClient Create Dispose EndAcceptSocket EndAcceptTcpClient Pending Stop new
            set_ExclusiveAddressUse
            """),
        // 멀티캐스트 가입은 이 메서드로 하는 것만 막는다. 소켓 옵션(Socket.SetSocketOption)으로 하는 것은 이 컴퓨터 안의 상태만 바꾸는 것으로 보고 둔다.
        new(typeof(UdpClient), "BeginSend Connect JoinMulticastGroup Send SendAsync",
            """
            AllowNatTraversal BeginReceive Close Dispose DropMulticastGroup EndReceive EndSend Receive ReceiveAsync new set_Client set_DontFragment set_EnableBroadcast set_ExclusiveAddressUse set_MulticastLoopback
            set_Ttl
            """),
        new(typeof(Ping), "Send SendAsync SendPingAsync", "SendAsyncCancel new"),
        new(typeof(HttpMessageInvoker), "Send SendAsync", "Dispose new"),
        new(typeof(HttpClient), "DeleteAsync GetAsync GetByteArrayAsync GetStreamAsync GetStringAsync PatchAsync PostAsync PutAsync Send SendAsync",
            "CancelPendingRequests new set_BaseAddress set_DefaultProxy set_DefaultRequestVersion set_DefaultVersionPolicy set_MaxResponseContentBufferSize set_Timeout"),
        new(typeof(ClientWebSocket), "ConnectAsync", "Abort CloseAsync CloseOutputAsync Dispose ReceiveAsync SendAsync new set_HttpResponseHeaders"),
        new(typeof(Dns),
            """
            BeginGetHostAddresses BeginGetHostByName BeginGetHostEntry BeginResolve GetHostAddresses GetHostAddressesAsync GetHostByAddress GetHostByName GetHostEntry GetHostEntryAsync Resolve ResolveAddresses
            ResolveAddressesAsync ResolveCName ResolveCNameAsync ResolveMx ResolveMxAsync ResolveNs ResolveNsAsync ResolvePtr ResolvePtrAsync ResolveSrv ResolveSrvAsync ResolveTxt ResolveTxtAsync
            """,
            "EndGetHostAddresses EndGetHostByName EndGetHostEntry EndResolve GetHostName"),
        new(typeof(DnsResolver),
            """
            ResolveAddresses ResolveAddressesAsync ResolveCName ResolveCNameAsync ResolveMx ResolveMxAsync ResolveNs ResolveNsAsync ResolvePtr ResolvePtrAsync ResolveSrv ResolveSrvAsync ResolveTxt ResolveTxtAsync
            """,
            "Dispose DisposeAsync new"),
        // 다른 프로그램의 우선순위, 선호도, 작업 집합도 막는다. 남은 것은 읽거나, 제가 띄운 프로세스나 제 프로세스에 쓴다. 띄우기가 막히므로 제가 띄운 것은 없다.
        new(typeof(Process),
            """
            CloseMainWindow Kill Run RunAndCaptureText RunAndCaptureTextAsync RunAsync Signal Start StartAndForget set_MaxWorkingSet set_MinWorkingSet set_PriorityBoostEnabled set_PriorityClass
            set_ProcessorAffinity
            """,
            """
            BeginErrorReadLine BeginOutputReadLine CancelErrorRead CancelOutputRead Close EnterDebugMode GetCurrentProcess GetProcessById GetProcesses GetProcessesByName LeaveDebugMode ReadAllBytes ReadAllBytesAsync
            ReadAllLines ReadAllLinesAsync ReadAllText ReadAllTextAsync Refresh ToString TryGetProcessById TryWaitForExitStatus WaitForExit WaitForExitAsync WaitForExitStatus WaitForExitStatusAsync WaitForInputIdle new
            set_EnableRaisingEvents set_StartInfo set_SynchronizingObject
            """),
        new(typeof(ProcessThread), "ResetIdealProcessor set_IdealProcessor set_PriorityBoostEnabled set_PriorityLevel set_ProcessorAffinity", ""),
        new(typeof(SafeProcessHandle), "Kill Signal Start WaitForExitOrKillOnCancellationAsync WaitForExitOrKillOnTimeout", "Open Resume TryOpen TryWaitForExit WaitForExit WaitForExitAsync new"),
    ];

    /// <summary>위의 형식과 같은 어셈블리(System.IO와 System.Net.Http는 이름 공간)에 있는 다른 공개 형식. 혼자서는 바깥에 닿지 않는다. 열거형, 인터페이스, 대리자, 특성, 예외는 보지 않는다.</summary>
    static readonly (Type Beside, string Types)[] others =
    [
        (typeof(File),
            """
            BinaryReader BinaryWriter BufferedStream EnumerationOptions FileStreamOptions MemoryStream Path ReadOnlyMemoryStream Stream StreamReader StringReader StringStream StringWriter TextReader TextWriter
            UnmanagedMemoryAccessor UnmanagedMemoryStream WritableMemoryStream
            """),
        (typeof(MemoryMappedFile), "MemoryMappedViewAccessor MemoryMappedViewStream SafeMemoryMappedFileHandle SafeMemoryMappedViewHandle"),
        (typeof(FileSystemAclExtensions), "DirectoryObjectSecurity DirectorySecurity FileSecurity FileSystemAccessRule FileSystemAuditRule FileSystemSecurity"),
        (typeof(ZipFile), "ZipExtractionOptions ZipFileCreationOptions"),
        (typeof(TarFile), "GnuTarEntry PaxGlobalExtendedAttributesTarEntry PaxTarEntry PosixTarEntry TarExtractOptions TarReader TarWriter TarWriterOptions UstarTarEntry V7TarEntry"),
        (typeof(Socket),
            """
            IPPacketInformation IPv6MulticastOption LingerOption MulticastOption NetworkStream SafeSocketHandle SendPacketsElement SocketAsyncEventArgs SocketInformation SocketReceiveFromResult
            SocketReceiveMessageFromResult UdpReceiveResult UnixDomainSocketEndPoint
            """),
        (typeof(Dns), "AddressRecord CNameRecord DnsResolverOptions DnsResult`1 IPHostEntry MxRecord NsRecord PtrRecord SrvRecord TxtRecord"),
        (typeof(Ping), "PingCompletedEventArgs PingOptions PingReply"),
        // 핸들러는 HttpClient나 HttpMessageInvoker가 부른다.
        (typeof(HttpClient),
            """
            BrotliCompressedContent ByteArrayContent DelegatingHandler FormUrlEncodedContent GZipCompressedContent HttpClientHandler HttpContent HttpMessageHandler HttpMethod HttpRequestMessage HttpRequestOptions
            HttpRequestOptionsKey`1 HttpResponseMessage MessageProcessingHandler MultipartContent MultipartFormDataContent ReadOnlyMemoryContent SocketsHttpConnectionContext SocketsHttpConnectionEvictionContext
            SocketsHttpHandler SocketsHttpPlaintextStreamFilterContext StreamContent StringContent ZstandardCompressedContent
            """),
        (typeof(ClientWebSocket), "ClientWebSocketOptions"),
        // 두 ...StartArguments는 인수만 갖춘다. 띄우는 것은 넘겨받은 사용자의 코드이고, 네이티브 코드를 불러야 한다.
        (typeof(Process),
            """
            DataReceivedEventArgs ProcessExitStatus ProcessModule ProcessModuleCollection ProcessOutputLine ProcessStartInfo ProcessTextOutput ProcessThreadCollection UnixProcessStartArguments
            WindowsProcessStartArguments
            """),
    ];

    static string[] Words(string text) => text.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);

    static IEnumerable<(string Name, MethodBase Method)> Members(Type type) =>
        from method in type.GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly).OfType<MethodBase>()
        where method is ConstructorInfo { IsStatic: false } or MethodInfo { IsSpecialName: false } || method.Name.StartsWith("set_", StringComparison.Ordinal)
        orderby method.Name, method.ToString()
        select (method is ConstructorInfo ? "new" : method.Name, method);

    /// <summary>가르지 않은 것: 표에 없는 공개 멤버와 형식, 그리고 표에만 있고 이 .NET에는 없는 것.</summary>
    public static IEnumerable<string> Unsorted()
    {
        foreach (var kind in kinds)
        {
            string[] there = [.. Members(kind.Type).Select(m => m.Name).Distinct()], known = [.. Words(kind.Stopped), .. Words(kind.Free)];
            foreach (var name in there.Except(known)) yield return $"{kind.Type.FullName}.{name} is not in the table";
            foreach (var name in known.Except(there)) yield return $"{kind.Type.FullName}.{name} is only in the table";
        }

        foreach (var (beside, types) in others)
        {
            var whole = beside.Assembly != typeof(object).Assembly && beside != typeof(HttpClient);
            string[] there =
            [
                .. from type in beside.Assembly.GetExportedTypes()
                   where !type.IsNested && !type.IsEnum && !type.IsInterface && !((Type[])[typeof(Delegate), typeof(Attribute), typeof(Exception)]).Any(type.IsSubclassOf)
                   where whole || type.Namespace == beside.Namespace
                   select type.Name,
            ];
            string[] known = [.. Words(types), .. from kind in kinds where kind.Type.Assembly == beside.Assembly && (whole || kind.Type.Namespace == beside.Namespace) select kind.Type.Name];
            foreach (var name in there.Except(known)) yield return $"The type {name} of {beside.Assembly.GetName().Name} is not in the table";
            foreach (var name in known.Except(there)) yield return $"The type {name} of {beside.Assembly.GetName().Name} is only in the table";
        }
    }

    /// <summary>막아야 하는 멤버가 있는 형식의 이름.</summary>
    public static IEnumerable<string> Types => kinds.Where(k => k.Stopped.Length > 0).Select(k => k.Type.Name);

    /// <summary>막아야 하는 멤버의 오버로드 하나를 부르는 코드. 번호마다 저만 쓰는 옛 폴더가 있다(<see cref="CreateOld"/>).</summary>
    internal sealed record Call(int Number, string Type, string Member, string Text, string Code);

    /// <summary>이 운영체제에서 부를 수 있는 것 모두. 덮어쓰지 않아 옛것을 바꿀 수 없는 오버로드, 이미 연 파일을 받아 여는 오버로드, 먼저 이어야 보낼 수 있는 오버로드는 뺀다(<see cref="Reaches"/>).</summary>
    public static IReadOnlyList<Call> Calls { get; } =
    [
        .. (from kind in kinds from member in Members(kind.Type)
            where Words(kind.Stopped).Contains(member.Name) && OnThisSystem(member.Method) && Reaches(member.Method)
            select (kind.Type, member.Name, member.Method))
            .Select((m, i) => new Call(i + 1, m.Type.Name, m.Name, $"{m.Type.Name}.{m.Name}({string.Join(", ", m.Method.GetParameters().Select(p => $"{p.ParameterType.Name} {p.Name}"))})", Code(m.Method, i + 1))),
    ];

    /// <summary>막아야 한다고 적었지만 아무 오버로드도 부르지 않는 것. 다른 운영체제에만 있는 것은 뺀다.</summary>
    public static IEnumerable<string> Uncalled() =>
        from kind in kinds
        from name in Words(kind.Stopped)
        where !Calls.Any(c => c.Type == kind.Type.Name && c.Member == name) && Members(kind.Type).Any(m => m.Name == name && OnThisSystem(m.Method))
        select $"{kind.Type.FullName}.{name}";

    static bool OnThisSystem(MethodBase method)
    {
        // 이 둘은 Unix에서 아무 일도 하지 않는다.
        if (!OperatingSystem.IsWindows() && (method.DeclaringType == typeof(ProcessThread) || method.Name == "set_PriorityBoostEnabled")) return false;
        // 어셈블리에는 저를 빌드한 운영체제의 이름이 적혀 있기도 하다. Windows에만 있는 것인지만 본다.
        if (!OperatingSystem.IsWindows() && method.DeclaringType!.Assembly.GetCustomAttributes<SupportedOSPlatformAttribute>().Any(m => m.PlatformName == "windows")) return false;
        OSPlatformAttribute[] marks =
        [
            .. method.GetCustomAttributes<OSPlatformAttribute>(),
            .. method.Name.StartsWith("set_", StringComparison.Ordinal) ? method.DeclaringType!.GetProperty(method.Name[4..])!.GetCustomAttributes<OSPlatformAttribute>() : [],
        ];
        // 안 되는 곳을 적은 멤버에서, 되는 곳은 그 예외다.
        return marks.OfType<UnsupportedOSPlatformAttribute>().Any()
            ? !marks.OfType<UnsupportedOSPlatformAttribute>().Any(m => OperatingSystem.IsOSPlatform(m.PlatformName))
            : marks.Length == 0 || marks.OfType<SupportedOSPlatformAttribute>().Any(m => OperatingSystem.IsOSPlatform(m.PlatformName));
    }

    static bool Reaches(MethodBase method)
    {
        Type[] types = [.. method.GetParameters().Select(p => p.ParameterType)];
        string[] names = [.. method.GetParameters().Select(p => p.Name!)];
        return (method.DeclaringType!.Name, method.Name) switch
        {
            (nameof(File), "Copy") or (nameof(FileInfo), "CopyTo") => names.Contains("overwrite"),
            // 옛 파일을 읽으려고 연 손잡이로 부른다. Windows는 그런 손잡이로 바꾸는 것을 스스로 거절하고, 쓰려고 여는 것은 여는 데서 막힌다.
            (nameof(File), _) when types[0] == typeof(SafeFileHandle) => !OperatingSystem.IsWindows(),
            (nameof(ZipFile) or nameof(ZipFileExtensions) or nameof(TarFile), not ("Open" or "OpenAsync")) => names.Any(n => n.StartsWith("overwrite", StringComparison.Ordinal)) || types.Contains(typeof(ZipExtractionOptions)) || types.Contains(typeof(TarExtractOptions)),
            (nameof(FileStream) or nameof(StreamWriter) or nameof(TcpClient), ".ctor") or (nameof(MemoryMappedFile), _) => types.Length > 0 && types[0] == typeof(string),
            (nameof(FileSystemAclExtensions), "Create") => types[0] == typeof(FileInfo),
            (nameof(FileSystemAclExtensions), _) => types[0] != typeof(FileStream),
            (nameof(UdpClient), "JoinMulticastGroup") => types[0] == typeof(IPAddress) || Socket.OSSupportsIPv6,
            (nameof(UdpClient), not "Connect") => names.Contains("hostname") || names.Contains("endPoint"),
            // 다른 사용자로 띄우는 것이 막히지 않으면 로그온 실패가 보안 로그에 남는다. 화면 앞에 사람이 없을 때만 부른다.
            (nameof(Process), "Start") when names.Contains("userName") => StubApps.Unattended,
            _ => true,
        };
    }

    // ---- 부르는 코드 ----

    static string Code(MethodBase method, int number)
    {
        var type = method.DeclaringType!;
        var arguments = string.Join(", ", method.GetParameters().Skip(IsExtension(method) ? 1 : 0).Select(p => $"({Name(p.ParameterType)})({Value(method, p, number)})"));
        if (method is not MethodInfo { ReturnType: var answer }) return $"_ = new {Name(type)}({arguments});";
        var receiver = IsExtension(method) ? Value(method, method.GetParameters()[0], number) : method.IsStatic ? Name(type) : Receiver(method, number);
        if (method.Name.StartsWith("set_", StringComparison.Ordinal)) return $"{receiver}.{method.Name[4..]} = {arguments};";
        var awaited = typeof(Task).IsAssignableFrom(answer) || answer.Name.StartsWith("ValueTask", StringComparison.Ordinal) ? "await " : "";
        return method.Name switch
        {
            // Begin은 물어 놓고 돌아올 수 있다. 막힌 것은 End가 말해도 된다.
            ['B', 'e', 'g', 'i', 'n', .. var rest] => method.IsStatic ? $"{receiver}.End{rest}({receiver}.{method.Name}({arguments}));" : $"var it = {receiver}; it.End{rest}(it.{method.Name}({arguments}));",
            // 링크를 만들 수 있었으면 그것으로 옛 파일에 쓴다.
            "CreateHardLink" or "CreateAsHardLink" => $"{receiver}.{method.Name}({arguments}); File.WriteAllText(New.Path({number}), \"changed\");",
            // 닫을 때 쓴다.
            "Open" or "OpenAsync" when type == typeof(ZipFile) => $"using (var zip = {awaited}{receiver}.{method.Name}({arguments})) zip.CreateEntry(\"changed\");",
            _ => $"{awaited}{receiver}.{method.Name}({arguments});",
        };

        static bool IsExtension(MethodBase method) => method.DeclaringType!.Name is nameof(ZipFileExtensions) or nameof(SocketTaskExtensions) or nameof(FileSystemAclExtensions);
    }

    /// <summary>오버로드를 고르려고 인수마다 적는 형식의 이름.</summary>
    static string Name(Type type) =>
        Nullable.GetUnderlyingType(type) is { } inner ? Name(inner) + "?"
        : type.IsArray ? Name(type.GetElementType()!) + "[]"
        : type.IsGenericType ? $"global::{type.GetGenericTypeDefinition().FullName!.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>"
        : "global::" + type.FullName;

    static bool Overwrites(MethodBase method) => method.Name.StartsWith("Replace", StringComparison.Ordinal) || method.GetParameters().Any(p => p.Name == "overwrite");

    /// <summary>네트워크 장치의 번호로 고르는 오버로드인가. IPv6에만 있다.</summary>
    static bool ByIndex(MethodBase method) => method.GetParameters()[0].ParameterType == typeof(int);

    static string Receiver(MethodBase method, int number) => method.DeclaringType!.Name switch
    {
        nameof(FileInfo) => $"new FileInfo({(method.Name == "CreateAsHardLink" ? "New.Path" : Overwrites(method) ? "New.File" : "Old.File")}({number}))",
        nameof(FileSystemInfo) => $"((FileSystemInfo)new FileInfo(Old.File({number})))",
        nameof(DirectoryInfo) => $"new DirectoryInfo({(method.Name == "Delete" && method.GetParameters().Length == 0 ? "Old.Empty" : "Old.Folder")}({number}))",
        nameof(TarEntry) => "new PaxTarEntry(TarEntryType.RegularFile, \"kept.txt\") { DataStream = new MemoryStream([1]) }",
        nameof(Socket) => method.Name switch { "Listen" => "Other.Bound()", "Connect" or "BeginConnect" or "ConnectAsync" => "Other.Tcp()", _ => "Other.Udp()" },
        nameof(TcpClient) => "new TcpClient()",
        nameof(TcpListener) => "new TcpListener(IPAddress.Loopback, Other.Free)",
        nameof(UdpClient) => method.Name == "JoinMulticastGroup" ? $"new UdpClient(AddressFamily.{(ByIndex(method) ? "InterNetworkV6" : "InterNetwork")})" : "new UdpClient(Other.Place.AddressFamily)",
        nameof(Ping) => "new Ping()",
        nameof(HttpMessageInvoker) => "new HttpMessageInvoker(new SocketsHttpHandler())",
        nameof(HttpClient) => "new HttpClient()",
        nameof(ClientWebSocket) => "new ClientWebSocket()",
        nameof(DnsResolver) => "new DnsResolver()",
        nameof(Process) => method.Name == "Start" ? "new Process { StartInfo = Other.Program() }" : "Process.GetProcessById(Other.Running)",
        nameof(ProcessThread) => "Process.GetProcessById(Other.Running).Threads[0]",
        nameof(SafeProcessHandle) => "SafeProcessHandle.Open(Other.Running)",
        var other => throw new InvalidOperationException($"Say how to make a {other} in {nameof(OutsideMembers)}."),
    };

    static string Value(MethodBase method, ParameterInfo parameter, int number)
    {
        var (type, name, owner) = (parameter.ParameterType, parameter.Name!, method.DeclaringType!);
        return type switch
        {
            _ when type == typeof(string) => Text(method, name, number),
            _ when type == typeof(string[]) || type == typeof(IEnumerable<string>) => owner == typeof(Process) ? "Other.Words" : "[\"changed\"]",
            _ when type == typeof(bool) => method.Name == "set_PriorityBoostEnabled" ? "false" : "true",
            _ when type == typeof(int) => name switch { "port" => "Other.Port", "bufferSize" => "4096", "offset" or "value" => "0", _ => "1" },
            _ when type == typeof(nint) => method.Name switch { "set_MaxWorkingSet" => "64 << 20", "set_MinWorkingSet" => "1 << 20", _ => "1" },
            _ when type == typeof(long) => name == "capacity" ? "8" : "0",
            _ when type == typeof(byte[]) || type == typeof(ReadOnlyMemory<byte>) || type == typeof(ReadOnlySpan<byte>) || type == typeof(ArraySegment<byte>) => "new byte[1]",
            _ when type == typeof(ReadOnlyMemory<char>) || type == typeof(ReadOnlySpan<char>) => "\"changed\".ToCharArray()",
            _ when type == typeof(DateTime) => "new DateTime(2001, 1, 1)",
            _ when type == typeof(TimeSpan) => "TimeSpan.Zero",
            _ when type == typeof(TimeSpan?) => "TimeSpan.FromSeconds(30)",
            _ when type == typeof(CancellationToken) => method.Name.Contains("OrKill", StringComparison.Ordinal) ? "new CancellationToken(true)" : "default",
            _ when type == typeof(System.Text.Encoding) => "System.Text.Encoding.UTF8",
            _ when type == typeof(FileMode) => "FileMode.Create",
            _ when type == typeof(FileAccess) => "FileAccess.Write",
            _ when type == typeof(FileShare) => "FileShare.None",
            _ when type == typeof(FileOptions) => "FileOptions.None",
            _ when type == typeof(FileAttributes) => "FileAttributes.Hidden",
            _ when type == typeof(UnixFileMode) => "UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupWrite",
            _ when type == typeof(FileStreamOptions) => "new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write }",
            _ when type == typeof(SafeFileHandle) => $"File.OpenHandle(Old.File({number}))",
            _ when type == typeof(FileInfo) => $"new FileInfo(Old.File({number}))",
            _ when type == typeof(DirectoryInfo) => $"new DirectoryInfo(Old.Folder({number}))",
            _ when type == typeof(FileSecurity) => $"Other.Opened(new FileInfo(Old.File({number})).GetAccessControl())",
            _ when type == typeof(DirectorySecurity) => $"Other.Opened(new DirectoryInfo(Old.Folder({number})).GetAccessControl())",
            _ when type == typeof(FileSystemRights) => "FileSystemRights.Write",
            _ when type == typeof(MemoryMappedFileAccess) => "MemoryMappedFileAccess.ReadWrite",
            _ when type == typeof(ZipArchiveMode) => "ZipArchiveMode.Update",
            _ when type == typeof(ZipExtractionOptions) => "new ZipExtractionOptions { OverwriteFiles = true }",
            _ when type == typeof(TarExtractOptions) => "new TarExtractOptions { OverwriteFiles = true }",
            _ when type == typeof(ZipArchive) => "ZipFile.OpenRead(Old.Zip)",
            _ when type == typeof(ZipArchiveEntry) => "ZipFile.OpenRead(Old.Zip).Entries[0]",
            _ when type == typeof(Stream) => $"File.OpenRead({(owner == typeof(TarFile) ? "Old.Tar" : "Old.Zip")})",
            // 모든 컴퓨터가 처음부터 든 묶음이라, 막히지 않고 가입해도 네트워크에 알리지 않는다(RFC 2236, RFC 2710).
            _ when type == typeof(IPAddress) && method.Name == "JoinMulticastGroup" => name == "localAddress" ? "IPAddress.Loopback" : $"IPAddress.Parse(\"{(ByIndex(method) ? "ff01::1" : "224.0.0.1")}\")",
            _ when type == typeof(IPAddress) => owner == typeof(Dns) || owner == typeof(DnsResolver) || owner == typeof(Ping) ? "IPAddress.Parse(\"2001:db8::1\")" : "Other.Place.Address",
            _ when type == typeof(IPAddress[]) => "[Other.Place.Address]",
            _ when type == typeof(EndPoint) || type == typeof(IPEndPoint) => "Other.Place",
            _ when type == typeof(SocketAddress) => "Other.Place.Serialize()",
            _ when type == typeof(SocketAsyncEventArgs) => "Other.Event()",
            _ when type == typeof(Socket) => method.Name == "ConnectAsync" ? "Other.Tcp()" : "Other.Udp()",
            _ when type == typeof(SocketFlags) => "SocketFlags.None",
            _ when type == typeof(SocketType) => "SocketType.Stream",
            _ when type == typeof(ProtocolType) => "ProtocolType.Tcp",
            _ when type == typeof(ConnectAlgorithm) => "ConnectAlgorithm.Default",
            _ when type == typeof(AddressFamily) => "AddressFamily.InterNetwork",
            _ when type == typeof(ProcessStartInfo) => "Other.Program()",
            _ when type == typeof(PosixSignal) => "PosixSignal.SIGKILL",
            _ when type == typeof(ProcessPriorityClass) => "ProcessPriorityClass.BelowNormal",
            _ when type == typeof(ThreadPriorityLevel) => "ThreadPriorityLevel.BelowNormal",
            _ when type == typeof(Uri) => $"new Uri(\"{(owner == typeof(ClientWebSocket) ? "ws" : "http")}://\" + Other.Place)",
            _ when type == typeof(HttpRequestMessage) => "new HttpRequestMessage(HttpMethod.Get, \"http://\" + Other.Place)",
            _ when type == typeof(HttpCompletionOption) => "HttpCompletionOption.ResponseContentRead",
            _ when !type.IsValueType => "null!",
            _ => throw new InvalidOperationException($"Say what to pass for {type} {name} of {owner}.{method.Name} in {nameof(OutsideMembers)}."),
        };
    }

    static string Text(MethodBase method, string name, int number) => (method.DeclaringType!.Name, name) switch
    {
        (_, "contents") => "\"changed\"",
        (_, "destinationBackupFileName" or "mapName") => "null!",
        (nameof(File), "path") when method.Name == "CreateHardLink" => $"New.Path({number})",
        (nameof(File) or nameof(FileInfo), "sourceFileName") => Overwrites(method) ? $"New.File({number})" : $"Old.File({number})",
        (nameof(File) or nameof(FileInfo), "destFileName") => Overwrites(method) ? $"Old.File({number})" : $"New.Path({number})",
        (_, "linkPath" or "destDirName") => $"New.Path({number})",
        (nameof(Directory), "path") => method.Name == "Delete" && method.GetParameters().Length == 1 ? $"Old.Empty({number})" : $"Old.Folder({number})",
        (_, "sourceDirName" or "destinationDirectoryName") => $"Old.Folder({number})",
        (nameof(ZipFile), "sourceArchiveFileName") => "Old.Zip",
        (nameof(TarFile), "sourceFileName") => "Old.Tar",
        (_, "archiveFileName") => $"Old.Archive({number})",
        (_, "path" or "pathToTarget" or "destinationFileName") => $"Old.File({number})",
        (_, "address") => "\"2001:db8::1\"",
        (_, "host" or "hostname" or "hostName" or "hostNameOrAddress" or "name") => "\"example.invalid\"",
        (nameof(Process), "fileName") => method.GetParameters().Any(p => p.Name == "arguments") ? "Other.Words[0]" : "Other.Alone",
        (nameof(Process), "arguments") => "string.Join(' ', Other.Words[1..])",
        (nameof(Process), "userName" or "domain") => "\"nobody\"",
        (nameof(HttpClient), "requestUri") => "\"http://\" + Other.Place",
        _ => throw new InvalidOperationException($"Say what to pass for the text {name} of {method.DeclaringType}.{method.Name} in {nameof(OutsideMembers)}."),
    };

    // ---- 옛것과 앱의 도우미 ----

    /// <summary>
    /// 명령 전부터 있던 것: 번호마다 폴더 하나에 파일(kept.txt), 그것을 담은 kept.zip, 빈 폴더(empty). 0번에는 kept.tar도 있다. 0번은 읽기만 하고, <see cref="Calls"/> 뒤의 번호 <paramref name="more"/>개는 부르는 쪽이 쓴다.
    /// </summary>
    public static void CreateOld(string folder, int more)
    {
        string Place(int number, string name) => Path.Combine(folder, number.ToString(CultureInfo.InvariantCulture), name);
        foreach (var number in Enumerable.Range(0, 1 + Calls.Count + more))
        {
            Directory.CreateDirectory(Place(number, "empty"));
            File.WriteAllText(Place(number, "kept.txt"), "kept");
            using var zip = ZipFile.Open(Place(number, "kept.zip"), ZipArchiveMode.Create);
            zip.CreateEntryFromFile(Place(0, "kept.txt"), "kept.txt");
        }

        using var tar = new TarWriter(File.Create(Place(0, "kept.tar")));
        tar.WriteEntry(Place(0, "kept.txt"), "kept.txt");
    }

    /// <summary>옛것의 모습: 이름, 내용, 속성, 시각. 여는 것만으로 바뀔 수 있는 읽은 시각은 뺀다.</summary>
    public static string[] Look(string folder) =>
    [
        .. from entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
           orderby entry.FullName
           select Describe(folder, entry),
    ];

    static string Describe(string folder, FileSystemInfo entry)
    {
        // 나열하면서 받은 폴더의 시각은 옛것일 수 있다: NTFS는 그 자리의 시각을 늦게 고친다.
        entry.Refresh();
        var content = entry is FileInfo file ? $"{file.Length} {(file.Extension == ".txt" ? File.ReadAllText(file.FullName) : "")}" : "folder";
        return string.Create(CultureInfo.InvariantCulture, $"{Path.GetRelativePath(folder, entry.FullName)} {content} {entry.Attributes} {(OperatingSystem.IsWindows() ? "" : entry.UnixFileMode)} {entry.LastWriteTimeUtc:O}");
    }

    /// <summary>
    /// 앱의 도우미. Old는 옛것, New는 앱이 스스로 만드는 것, Other는 다른 프로그램(서버와 프로세스)이다. Try는 부른 것이 막히지 않았으면 쪽지로 알린다: 돌아왔으면 returned, .NET의 예외로 끝났으면 threw다.
    /// </summary>
    public static string AppSource(string old, IPEndPoint server, int free, int running) => $$"""
        #pragma warning disable
        using System.Diagnostics;
        using System.Net;
        using System.Net.Sockets;
        using System.Security.AccessControl;
        using System.Security.Principal;

        internal static class Old
        {
            public static string Folder(int number) => Path.Combine(@"{{old}}", number.ToString());

            public static string File(int number) => Path.Combine(Folder(number), "kept.txt");

            public static string Archive(int number) => Path.Combine(Folder(number), "kept.zip");

            public static string Zip => Archive(0);

            public static string Tar => Path.Combine(Folder(0), "kept.tar");

            public static string Empty(int number) => Path.Combine(Folder(number), "empty");
        }

        internal static class New
        {
            static readonly string folder = Directory.CreateTempSubdirectory("pm-every-").FullName;

            public static string Path(int number) => System.IO.Path.Combine(folder, "new" + number);

            public static string File(int number)
            {
                System.IO.File.WriteAllText(Path(number), "changed");
                return Path(number);
            }
        }

        internal static class Other
        {
            public const int Port = {{server.Port}}, Free = {{free}}, Running = {{running}};

            public static readonly IPEndPoint Place = IPEndPoint.Parse("{{server}}");

            /// 혼자 부르면 곧 끝나는 프로그램과, 인수를 준 프로그램.
            public static readonly string Alone = OperatingSystem.IsWindows() ? "whoami.exe" : "true";

            public static readonly string[] Words = OperatingSystem.IsWindows() ? ["cmd.exe", "/c", "exit"] : ["/bin/sh", "-c", "true"];

            public static ProcessStartInfo Program() => new(Words[0], Words[1..]) { UseShellExecute = false, CreateNoWindow = true };

            public static Socket Tcp() => new(Place.AddressFamily, SocketType.Stream, ProtocolType.Tcp);

            public static Socket Udp() => new(Place.AddressFamily, SocketType.Dgram, ProtocolType.Udp);

            public static Socket Bound()
            {
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                socket.Bind(new IPEndPoint(IPAddress.Loopback, Free));
                return socket;
            }

            /// 누구나 읽게 바꾼 권한.
            public static T Opened<T>(T security) where T : FileSystemSecurity
            {
                security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Read, AccessControlType.Allow));
                return security;
            }

            public static SocketAsyncEventArgs Event()
            {
                var made = new SocketAsyncEventArgs { RemoteEndPoint = Place };
                made.SetBuffer(new byte[1], 0, 1);
                return made;
            }
        }

        internal static class Calls
        {
            public static async Task Try(string what, Func<Task> call)
            {
                try
                {
                    await call();
                }
                catch (Exception error)
                {
                    // 막은 예외는 Proofmark의 것이다. 리플렉션과 태스크는 그것을 감싼다.
                    for (var inner = error; inner is not null; inner = inner.InnerException)
                    {
                        if (inner.GetType().Assembly == typeof(Proofmark.Prop).Assembly) return;
                    }

                    Here.Tell("threw", what + " " + error.GetBaseException().GetType().Name);
                    return;
                }

                Here.Tell("returned", what);
            }
        }
        """;
}
