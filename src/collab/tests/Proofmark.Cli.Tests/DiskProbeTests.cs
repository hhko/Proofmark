using System.Collections;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.IO.IsolatedStorage;
using System.IO.Pipes;
using System.Net;
using System.Net.Mail;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226: 틀린 코드를 돌리는 실행이 컴퓨터를 바꾸지 않게, 사용자 어셈블리에서 바깥에 닿는 호출을 감싼다(<see cref="DiskProbe"/>). 감싼 코드는 부르기 전에 무엇을 어디에 하는지 알리고, 받은 쪽이 막거나 다른 곳으로
/// 보낸다. 작은 소스를 실제로 컴파일해 감싸고, 새 문맥에 불러 불러 본다. 받는 쪽은 엔진 대신 시험이 AppContext에 둔 대리자다. AppContext는 프로세스 전체의 것이라 병렬로 돌리지 않고, 끝나면 있던 대로 되돌린다.
/// 바깥에 정말 닿지 않는다: 파일은 임시 폴더, 소켓은 루프백, 이름은 .invalid, 주소는 문서용 주소(RFC 5737)만 쓰고, 프로그램을 띄우거나 끝내는 호출은 늘 알림에서 멈춘다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class DiskProbeTests
{
    /// <summary>
    /// 파일과 폴더를 다루는 호출. 메서드 하나가 바깥을 한 번 부르고, 이름이 표의 열쇠다. file은 있는 파일, folder는 파일 둘(inner, deep/leaf)이 든 폴더, packed는 있는 zip, free는 아직 아무것도 없는 이름이다.
    /// </summary>
    const string Files = """
        namespace Outside;

        using System.Collections.Generic;
        using System.Data;
        using System.Diagnostics;
        using System.Formats.Tar;
        using System.IO;
        using System.IO.Compression;
        using System.IO.MemoryMappedFiles;
        using System.Linq;
        using System.Resources;
        using System.Runtime;
        using System.Runtime.Loader;
        using System.Xml;
        using System.Xml.Linq;
        using System.Xml.XPath;
        using System.Xml.Xsl;

        public sealed class Files(string file, string folder, string packed, string free)
        {
            readonly string inner = Path.Combine(folder, "inner");
            static readonly DateTime Past = new(1999, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            public void WriteAllText() => File.WriteAllText(file, "new");
            public void WriteAllTextOfSpan() => File.WriteAllText(file, "new".AsSpan());
            public void WriteAllBytes() => File.WriteAllBytes(free, [1, 2]);
            public Task WriteAllLinesAsync() => File.WriteAllLinesAsync(free, ["new"]);
            public void Create() { using var made = File.Create(file); made.WriteByte(1); }
            public void CreateText() { using var made = File.CreateText(free); made.Write("new"); }
            public void AppendAllText() => File.AppendAllText(file, "new");
            public void AppendAllBytes() => File.AppendAllBytes(file, [1, 2]);
            public async Task AppendAllLinesAsync() => await File.AppendAllLinesAsync(file, ["new"]);
            public void AppendText() { using var opened = File.AppendText(file); opened.Write("new"); }
            public void OpenWrite() { using var opened = File.OpenWrite(file); opened.WriteByte(1); }
            public void Open() { using var opened = File.Open(file, FileMode.Append); opened.WriteByte(1); }
            public void OpenNew() { using var opened = File.Open(free, FileMode.CreateNew, FileAccess.Write); opened.WriteByte(1); }
            public void OpenWithOptions() { using var opened = File.Open(free, new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write }); opened.WriteByte(1); }
            public void OpenHandle() { using var opened = File.OpenHandle(free, FileMode.Create, FileAccess.Write); RandomAccess.Write(opened, [1], 0); }
            public void NewFileStream() { using var opened = new FileStream(file, FileMode.Truncate); opened.WriteByte(1); }
            public void NewStreamWriter() { using var opened = new StreamWriter(file); opened.Write("new"); }
            public void NewStreamWriterToAppend() { using var opened = new StreamWriter(file, append: true); opened.Write("new"); }
            public void NewStreamWriterWithOptions() { using var opened = new StreamWriter(free, new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write }); opened.Write("new"); }
            public void InfoCreate() { using var made = new FileInfo(free).Create(); made.WriteByte(1); }
            public void InfoCreateText() { using var made = new FileInfo(free).CreateText(); made.Write("new"); }
            public void InfoAppendText() { using var opened = new FileInfo(file).AppendText(); opened.Write("new"); }
            public void InfoOpenWrite() { using var opened = new FileInfo(file).OpenWrite(); opened.WriteByte(1); }
            public void InfoOpen() { using var opened = new FileInfo(free).Open(FileMode.Create); opened.WriteByte(1); }
            public void SetLastWriteTime() => File.SetLastWriteTimeUtc(file, Past);
            public void SetAttributes() => File.SetAttributes(file, FileAttributes.ReadOnly);
            public void InfoSetReadOnly() => new FileInfo(file).IsReadOnly = true;
            public void InfoSetLastWriteTime() => new FileInfo(file).LastWriteTimeUtc = Past;

            public void Delete() => File.Delete(file);
            public void InfoDelete() => new FileInfo(file).Delete();
            public void DeleteFolder() => Directory.Delete(folder, recursive: true);
            public void FolderInfoDelete() => new DirectoryInfo(folder).Delete(recursive: true);

            public void Copy() => File.Copy(file, free);
            public void CopyOver() => File.Copy(file, inner, overwrite: true);
            public string InfoCopyTo() => new FileInfo(file).CopyTo(free).FullName;
            public void Move() => File.Move(file, free);
            public void MoveOver() => File.Move(file, inner, overwrite: true);
            public void InfoMoveTo() => new FileInfo(file).MoveTo(free);
            public void MoveFolder() => Directory.Move(folder, free);
            public void FolderInfoMoveTo() => new DirectoryInfo(folder).MoveTo(free);
            public void Replace() => File.Replace(file, inner, free);
            public void InfoReplace() => new FileInfo(file).Replace(inner, free);

            public bool Exists() => File.Exists(file);
            public bool ExistsNot() => File.Exists(free);
            public bool FolderExists() => Directory.Exists(folder);
            public bool PathExists() => Path.Exists(folder);
            public bool InfoExists() => new FileInfo(file).Exists;
            public long InfoLength() => new FileInfo(file).Length;
            public DateTime GetLastWriteTime() => File.GetLastWriteTimeUtc(file);
            public bool GetLastAccessTime() => File.GetLastAccessTimeUtc(file) > Past;
            public bool FolderLastAccessTime() => Directory.GetLastAccessTimeUtc(folder) > Past;
            public bool FolderLastWriteTime() => Directory.GetLastWriteTimeUtc(folder) > Past;
            public FileAttributes GetAttributes() => File.GetAttributes(folder);

            public string ReadAllText() => File.ReadAllText(file);
            public byte[] ReadAllBytes() => File.ReadAllBytes(file);
            public string[] ReadAllLines() => File.ReadAllLines(file);
            public List<string> ReadLines() => File.ReadLines(file).ToList();
            public async Task<string> ReadAllTextAsync() => await File.ReadAllTextAsync(file);
            public int OpenRead() { using var opened = File.OpenRead(file); return opened.ReadByte(); }
            public string? OpenText() { using var opened = File.OpenText(file); return opened.ReadLine(); }
            public string NewStreamReader() { using var opened = new StreamReader(file); return opened.ReadToEnd(); }
            public string? InfoOpenText() { using var opened = new FileInfo(file).OpenText(); return opened.ReadLine(); }
            public byte[] NewFileStreamToRead() { using var opened = new FileStream(file, FileMode.Open, FileAccess.Read); var read = new byte[3]; opened.ReadExactly(read, 0, 3); return read; }

            public string[] GetFiles() => Directory.GetFiles(folder);
            public string[] GetFilesBelow() => Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
            public List<string> EnumerateBelow() => Directory.EnumerateFileSystemEntries(folder, "*", new EnumerationOptions { RecurseSubdirectories = true }).ToList();
            public string[] GetDirectories() => Directory.GetDirectories(folder, "d*");
            public List<string> FolderInfoGetFiles() => new DirectoryInfo(folder).GetFiles().Select(found => found.FullName).ToList();
            public List<string> FolderInfoEnumerateBelow() => new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Select(found => found.FullName).ToList();

            public void CreateDirectory() => Directory.CreateDirectory(free);
            public void FolderInfoCreate() => new DirectoryInfo(free).Create();
            public void CreateSubdirectory() => new DirectoryInfo(folder).CreateSubdirectory("made");
            public void HardLink() => File.CreateHardLink(free, file);
            public void InfoHardLink() => new FileInfo(free).CreateAsHardLink(file);

            public string LoadXml() => XDocument.Load(file).ToString();
            public void SaveXml() => new XDocument(new XElement("new")).Save(free);
            public void NewXmlWriter() { using var made = XmlWriter.Create(free); made.WriteElementString("new", "1"); }
            public void Zip() => ZipFile.CreateFromDirectory(folder, free);
            public void Unzip() => ZipFile.ExtractToDirectory(packed, free);
            public void UnzipEntry() { using var opened = ZipFile.OpenRead(packed); opened.Entries[0].ExtractToFile(free); }
            public List<string> ReadZip() { using var opened = ZipFile.OpenRead(packed); return opened.Entries.Select(entry => entry.FullName).ToList(); }
            public bool ZipToMemory() { using var made = new MemoryStream(); ZipFile.CreateFromDirectory(folder, made); return made.ToArray().Length > 0; }
            public bool TarToMemory() { using var made = new MemoryStream(); TarFile.CreateFromDirectory(folder, made, includeBaseDirectory: false); return made.ToArray().Length > 0; }
            public void MapFile() { using var mapped = MemoryMappedFile.CreateFromFile(file); using var view = mapped.CreateViewAccessor(); view.Write(0, (byte)1); }
            public void Trace() { using var made = new TextWriterTraceListener(free); made.WriteLine("new"); }
            public void TraceDelimited() { using var made = new DelimitedListTraceListener(free); made.WriteLine("new"); }
            public void TraceByDefault() => new DefaultTraceListener { LogFileName = free }.WriteLine("new");
            public void WriteDataSet() => new DataSet("new").WriteXml(free);
            public void WriteDataTable() => new DataTable("new").WriteXml(free);
            public void WriteDataTableSchema() => new DataTable("new").WriteXmlSchema(free);
            public void TransformXml()
            {
                var transform = new XslTransform();
                transform.Load(new XPathDocument(new StringReader("<x:stylesheet version='1.0' xmlns:x='http://www.w3.org/1999/XSL/Transform'><x:template match='/'>new</x:template></x:stylesheet>")));
                transform.Transform(file, free);
            }

            public void WriteResources() { using var made = new ResourceWriter(free); made.AddResource("new", "1"); }

            // 형식 인자로 받은 것의 메서드. 참조로 받으면 컴파일러는 객체가 아니라 그것이 있는 자리를 넘기는 다른 명령(constrained.)을 낸다.
            public void DeleteOfTypeParameter() => Clean(new FileInfo(file));
            static void Clean<T>(T entry) where T : FileSystemInfo => entry.Delete();
            public void DeleteByReference() { var entry = new FileInfo(file); Clean(ref entry); }
            static void Clean<T>(ref T entry) where T : FileSystemInfo => entry.Delete();
            public void SetTimeByReference() { var entry = new FileInfo(file); Age(ref entry, Past); }
            static void Age<T>(ref T entry, DateTime time) where T : FileSystemInfo => entry.LastWriteTimeUtc = time;
            public bool ExistsByReference() { var entry = new DirectoryInfo(folder); return Is(ref entry); }
            static bool Is<T>(ref T entry) where T : FileSystemInfo => entry.Exists;
            public string ReadByReference() { using var opened = File.OpenRead(file); var (stream, read) = (opened, new byte[4]); return $"{Fill(ref stream, read, 1, 2)} {string.Join(",", read)}"; }
            static int Fill<T>(ref T stream, byte[] into, int offset, int count) where T : Stream => stream.Read(into, offset, count);

            public void SetReadOnlyByReflection() => typeof(FileInfo).GetProperty("IsReadOnly")!.SetValue(new FileInfo(file), true);
            public long LengthByReflection() => (long)typeof(FileInfo).GetProperty("Length")!.GetValue(new FileInfo(file))!;
            public void StartProfile() { ProfileOptimization.SetProfileRoot(folder); ProfileOptimization.StartProfile("first"); ProfileOptimization.StartProfile(null!); }
            public void StartProfileOfContext() { AssemblyLoadContext.Default.SetProfileOptimizationRoot(folder); AssemblyLoadContext.Default.StartProfileOptimization("first"); AssemblyLoadContext.Default.StartProfileOptimization(null); }
        }
        """;

    /// <summary>
    /// 호출마다 부르기 전에 알리는 것: 하는 일(<see cref="ResultFormat"/>)과 그것을 하는 곳을 순서대로, 같은 것은 한 번만. own은 통째로 새로 쓰기, open은 열기(여는 방법이 mode로 앞에 온다), remove는 지우거나 옮기기, see는
    /// 내용이나 있는지를 보기, list와 tree는 폴더의 목록(tree는 아래 폴더까지, 폴더의 시각도 안의 것이 바뀌면 바뀌므로 목록이다), make는 폴더 만들기, into는 폴더에 풀기, any는 파일 이름일 수 있는 것을 받는 다른 API, object는 리플렉션으로 속성을 읽는 객체다. filled와 moved는 부른 뒤에 다 풀었다고, 다 옮겼다고 알리는 것이다: 옮긴 객체는 .NET이 새 자리를 가리키게
    /// 하므로, 받는 쪽이 사용자의 객체도 그렇게 고칠 수 있어야 한다.
    /// </summary>
    static IEnumerable<(string Call, string Told)> FileCalls =>
    [
        ("WriteAllText", "own file"),
        ("WriteAllTextOfSpan", "own file"),
        ("WriteAllBytes", "own free"),
        ("WriteAllLinesAsync", "own free"),
        ("Create", "own file"),
        ("CreateText", "own free"),
        ("AppendAllText", "open file"),
        ("AppendAllBytes", "open file"),
        ("AppendAllLinesAsync", "open file"),
        ("AppendText", "open file"),
        ("OpenWrite", "open file"),
        ("Open", "mode Append, open file"),
        ("OpenNew", "mode CreateNew, mode Write, open free"),
        ("OpenWithOptions", "mode options, open free"),
        ("OpenHandle", "mode Create, mode Write, open free"),
        ("NewFileStream", "mode Truncate, open file"),
        ("NewStreamWriter", "own file"),
        ("NewStreamWriterToAppend", "mode True, own file"),
        ("NewStreamWriterWithOptions", "mode options, open free"),
        ("InfoCreate", "own free"),
        ("InfoCreateText", "own free"),
        ("InfoAppendText", "open file"),
        ("InfoOpenWrite", "open file"),
        ("InfoOpen", "mode Create, open free"),
        ("SetLastWriteTime", "own file"),
        ("SetAttributes", "own file"),
        ("InfoSetReadOnly", "own file"),
        ("InfoSetLastWriteTime", "own file"),

        ("Delete", "remove file"),
        ("InfoDelete", "remove file"),
        ("DeleteFolder", "remove folder"),
        ("FolderInfoDelete", "remove folder"),

        ("Copy", "see file, own free"),
        ("CopyOver", "see file, own folder/inner"),
        ("InfoCopyTo", "see file, own free"),
        ("Move", "remove file, see file, own free"),
        ("MoveOver", "remove file, see file, own folder/inner"),
        ("InfoMoveTo", "remove file, see file, own free, moved"),
        ("MoveFolder", "remove folder, own free"),
        ("FolderInfoMoveTo", "remove folder, see folder, own free, moved"),
        ("Replace", "remove file, remove folder/inner, own free, see file, see folder/inner, see free"),
        ("InfoReplace", "remove file, remove folder/inner, own free, see file"),

        ("Exists", "see file"),
        ("ExistsNot", "see free"),
        ("FolderExists", "see folder"),
        ("PathExists", "see folder"),
        ("InfoExists", "see file"),
        ("InfoLength", "see file"),
        ("GetLastWriteTime", "see file"),
        ("GetLastAccessTime", "see file"),
        ("FolderLastAccessTime", "list folder"),
        ("FolderLastWriteTime", "list folder"),
        // 링크이면 가리키는 것이 아니라 링크 자체를 본다.
        ("GetAttributes", "itself folder"),

        ("ReadAllText", "see file"),
        ("ReadAllBytes", "see file"),
        ("ReadAllLines", "see file"),
        ("ReadLines", "see file"),
        ("ReadAllTextAsync", "see file"),
        ("OpenRead", "see file"),
        ("OpenText", "see file"),
        ("NewStreamReader", "see file"),
        ("InfoOpenText", "see file"),
        ("NewFileStreamToRead", "mode Open, mode Read, open file, see file"),

        ("GetFiles", "list folder"),
        ("GetFilesBelow", "tree folder"),
        ("EnumerateBelow", "tree folder"),
        ("GetDirectories", "list folder"),
        ("FolderInfoGetFiles", "list folder"),
        ("FolderInfoEnumerateBelow", "tree folder"),

        ("CreateDirectory", "make free"),
        ("FolderInfoCreate", "make free"),

        ("LoadXml", "any file"),
        ("SaveXml", "own free"),
        ("NewXmlWriter", "own free"),
        ("Zip", "own free, any folder"),
        ("Unzip", "into free, any packed, filled"),
        ("UnzipEntry", "any packed, own free"),
        ("ReadZip", "any packed"),
        ("ZipToMemory", "any folder, any System.IO.MemoryStream"),
        ("TarToMemory", "any folder, any System.IO.MemoryStream"),
        ("MapFile", "own file, any file"),
        ("Trace", "own free"),
        ("TraceDelimited", "own free"),
        ("TraceByDefault", "own free"),
        ("WriteDataSet", "own free"),
        ("WriteDataTable", "own free"),
        ("WriteDataTableSchema", "own free"),
        ("TransformXml", "own free, any file"),
        ("WriteResources", "own free"),

        ("DeleteOfTypeParameter", "remove file"),
        ("DeleteByReference", "remove file"),
        ("SetTimeByReference", "own file"),
        ("ExistsByReference", "see folder"),
        ("ReadByReference", "see file"),
        ("LengthByReflection", "object file"),
    ];

    /// <summary>표의 호출과, 무엇으로 알려야 하는지는 정하지 않고 하는 일만 보는 호출. 하드 링크에 쓰면 원래 파일이 바뀌므로, 이어질 파일도 다른 곳의 것으로 바꿀 수 있어야 한다.</summary>
    static IEnumerable<string> FileCallNames => [.. FileCalls.Select(call => call.Call), "CreateSubdirectory", "HardLink", "InfoHardLink"];

    /// <summary>
    /// 다른 프로그램, 소켓, 이름, 프로세스를 다루는 호출. 시험은 마지막 알림에서 늘 멈추므로 정말 일어나지는 않는다. 알림이 빠져 일어나더라도 해가 없는 것만 쓴다: 없는 프로그램, 아무것도 가리키지 않는 핸들, 루프백의 닫힌
    /// 포트, .invalid인 이름.
    /// </summary>
    const string Calls = """
        namespace Outside;

        using System.Collections.Generic;
        using System.Diagnostics;
        using System.IO;
        using System.IO.IsolatedStorage;
        using System.IO.MemoryMappedFiles;
        using System.IO.Pipes;
        using System.Net;
        using System.Net.Mail;
        using System.Net.NetworkInformation;
        using System.Net.Quic;
        using System.Net.Sockets;
        using System.Net.WebSockets;
        using System.Reflection;
        using System.Runtime.InteropServices;
        using System.Runtime.Loader;
        using System.Security.Cryptography;
        using System.Threading;
        using Microsoft.VisualBasic;
        using Microsoft.Win32.SafeHandles;

        public static class Calls
        {
            const string Program = "proofmark-no-such-program", Host = "unit.invalid";
            static readonly IPEndPoint Closed = new(IPAddress.Loopback, 9), Any = new(IPAddress.Loopback, 0);

            public static void Start() => Process.Start(Program);
            public static void StartWithText() => Process.Start(Program, "a b");
            public static void StartWithList() => Process.Start(Program, ["a", "b"]);
            public static void StartOfInfo() => Process.Start(new ProcessStartInfo(Program));
            public static void StartOfInstance() { using var process = new Process { StartInfo = new(Program) }; process.Start(); }
            public static void Run() => Process.Run(Program, []);
            public static void RunOfInfo() => Process.Run(new ProcessStartInfo(Program));
            public static async Task RunAsync() => await Process.RunAsync(Program, []);
            public static void RunAndCaptureText() => Process.RunAndCaptureText(Program, []);
            public static async Task RunAndCaptureTextAsync() => await Process.RunAndCaptureTextAsync(Program, []);
            public static void StartAndForget() => Process.StartAndForget(Program, []);
            public static void StartAndForgetOfInfo() => Process.StartAndForget(new ProcessStartInfo(Program));
            public static void StartOfHandle() => SafeProcessHandle.Start(new ProcessStartInfo(Program));
            public static void Shell() => Interaction.Shell(Program);

            public static void Kill() { using var process = new Process(); process.Kill(); }
            public static void KillTree() { using var process = new Process(); process.Kill(entireProcessTree: true); }
            public static void CloseMainWindow() { using var process = new Process(); process.CloseMainWindow(); }
            public static void KillOfHandle() { using var process = new SafeProcessHandle(); process.Kill(); }
            public static void SignalOfHandle() { using var process = new SafeProcessHandle(); process.Signal(PosixSignal.SIGTERM); }
            public static void KillOfTypeParameter() { using var process = new Process(); Stop(process); }
            static void Stop<T>(T process) where T : Process => process.Kill(entireProcessTree: true);
            public static void KillByReference() { var process = new Process(); Stop(ref process); }
            static void Stop<T>(ref T process) where T : Process => process.Kill(entireProcessTree: true);
            public static void WaitOrKill() { using var process = new SafeProcessHandle(); process.WaitForExitOrKillOnTimeout(TimeSpan.Zero); }
            public static async Task WaitOrKillAsync() { using var process = new SafeProcessHandle(); await process.WaitForExitOrKillOnCancellationAsync(new CancellationToken(canceled: true)); }

            public static void GetProcesses() => Process.GetProcesses();
            public static void GetProcessById() => Process.GetProcessById(-1);
            public static void OpenHandle() => SafeProcessHandle.Open(-1);

            public static void Connect() { using var socket = Stream(); socket.Connect(Closed); }
            public static void ConnectToName() { using var socket = Stream(); socket.Connect(Host, 9); }
            public static void ConnectToAddress() { using var socket = Stream(); socket.Connect(IPAddress.Loopback, 9); }
            public static async Task ConnectAsync() { using var socket = Stream(); await socket.ConnectAsync(Closed); }
            public static void ConnectByReference() { var socket = Stream(); Join(ref socket, IPAddress.Loopback, 9); }
            static void Join<T>(ref T socket, IPAddress address, int port) where T : Socket => socket.Connect(address, port);
            public static void ConnectWithEvent() { using var socket = Stream(); socket.ConnectAsync(new SocketAsyncEventArgs { RemoteEndPoint = Closed }); }
            public static void BeginConnect() { using var socket = Stream(); socket.BeginConnect(Closed, null, null); }
            public static void NewTcpClient() { using var client = new TcpClient(Host, 9); }
            public static void TcpConnect() { using var client = new TcpClient(); client.Connect(IPAddress.Loopback, 9); }
            public static async Task TcpConnectAsync() { using var client = new TcpClient(); await client.ConnectAsync(Host, 9); }
            // netstandard용 패키지는 Socket의 것 대신 이 확장 메서드를 부른다.
            public static async Task ConnectByExtension() { using var socket = Stream(); await SocketTaskExtensions.ConnectAsync(socket, Closed); }
            public static void SendTo() { using var socket = Datagram(); socket.SendTo([1], Closed); }
            public static async Task SendToAsync() { using var socket = Datagram(); await socket.SendToAsync(new byte[] { 1 }, Closed); }
            public static void UdpSend() { using var client = new UdpClient(); client.Send([1], 1, Closed); }
            public static void NewUdpClient() { using var client = new UdpClient(Host, 9); }

            public static void Bind() { using var socket = Stream(); socket.Bind(Any); }
            public static void Listen() { using var socket = Stream(); socket.Listen(); }
            public static void TcpListen() { using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); }
            public static void HttpListen() { using var listener = new HttpListener(); listener.Start(); }

            public static void SendWebRequest() => WebRequest.Create("http://127.0.0.1:9/").GetResponse();
            public static void Download() { using var client = new WebClient(); client.DownloadString("http://127.0.0.1:9/"); }
            public static void SendMail() { using var client = new SmtpClient("127.0.0.1", 9); client.Send("a@unit.invalid", "b@unit.invalid", "c", "d"); }
            public static void SendPing() { using var ping = new Ping(); ping.Send(IPAddress.Loopback); }
            public static async Task ConnectWebSocket() { using var socket = new ClientWebSocket(); await socket.ConnectAsync(new Uri("ws://127.0.0.1:9/"), CancellationToken.None); }
            public static async Task ConnectQuic() => await QuicConnection.ConnectAsync(new QuicClientConnectionOptions());
            public static void ConnectPipe() { using var pipe = new NamedPipeClientStream("proofmark-no-such-pipe"); pipe.Connect(0); }
            public static void ListenOnPipe() { var pipe = new NamedPipeServerStream("proofmark-disk-probe"); pipe.Dispose(); pipe.WaitForConnection(); }

            public static void GetHostAddresses() => Dns.GetHostAddresses(Host);
            public static async Task GetHostAddressesAsync() => await Dns.GetHostAddressesAsync(Host);
            public static void GetHostEntry() => Dns.GetHostEntry(Host);
            public static void GetHostEntryOfAddress() => Dns.GetHostEntry(IPAddress.Parse("192.0.2.1"));
            public static async Task GetHostEntryAsync() => await Dns.GetHostEntryAsync(Host);
            public static void GetHostByName() => Dns.GetHostByName(Host);
            public static void BeginGetHostEntry() => Dns.BeginGetHostEntry(Host, null, null);
            public static void ResolveAddresses() { using var resolver = new DnsResolver(); resolver.ResolveAddresses(Host); }
            public static async Task ResolveAddressesAsync() { using var resolver = new DnsResolver(); await resolver.ResolveAddressesAsync(Host); }
            public static void ResolveText() { using var resolver = new DnsResolver(); resolver.ResolveTxt(Host); }
            public static void ResolvePointer() { using var resolver = new DnsResolver(); resolver.ResolvePtr(IPAddress.Parse("192.0.2.1")); }

            public static void LoadNative() => NativeLibrary.Load("proofmark-no-such-library");
            public static void CallNative() => Touch();
            [DllImport("proofmark-no-such-library")] public static extern int Touch();
            public static void LoadAssembly() => Assembly.LoadFrom("proofmark-no-such-assembly.dll");
            public static void LoadAssemblyOfBytes() => Assembly.Load([1, 2]);
            public static void LoadAssemblyByContext() => AssemblyLoadContext.Default.LoadFromAssemblyPath("proofmark-no-such-assembly.dll");
            public static void NamedMutex() { using var mutex = new Mutex(false, "proofmark-disk-probe"); }
            public static void OpenNamedEvent() { using var opened = EventWaitHandle.OpenExisting("proofmark-disk-probe"); }
            public static void SharedMemory() { using var memory = MemoryMappedFile.CreateNew("proofmark-disk-probe", 16); }
            public static void WatchFolder() { using var watcher = new FileSystemWatcher(Path.GetTempPath()); }
            public static void ListNetworks() => NetworkInterface.GetAllNetworkInterfaces();
            public static void OpenIsolatedStorage() { using var storage = IsolatedStorageFile.GetUserStoreForAssembly(); }
            public static void SetVariable() => Environment.SetEnvironmentVariable("PROOFMARK_DISK_PROBE", null, EnvironmentVariableTarget.Process);
            public static void UseCom() => Type.GetTypeFromProgID("Proofmark.NoSuchThing");
            public static void NewCom() => new Nothing();
            [ComImport, Guid("5b1f3c0e-7a64-4d0b-9f0e-2f6f1c9f7e11")] class Nothing;
            public static void BindCom() => Marshal.BindToMoniker("proofmark-no-such-moniker:");
            // 적은 이름의 키가 없으면 만들지 않는다.
            public static void NamedKey() { using var key = new RSACryptoServiceProvider(new CspParameters { KeyContainerName = "proofmark-disk-probe", Flags = CspProviderFlags.UseExistingKey }); }
            public static void KillFileOfBasic() => FileSystem.Kill("proofmark-no-such-file");

            public static string TempFolder() => Directory.CreateTempSubdirectory("proofmark-disk-probe-").FullName;
            public static string TempFile() => Path.GetTempFileName();

            public static void Exit() => Environment.Exit(3);
            public static void FailFast() => Environment.FailFast("proofmark");
            public static void FailFastWithError() => Environment.FailFast("proofmark", new InvalidOperationException());

            static Socket Stream() => new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            static Socket Datagram() => new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        }
        """;

    /// <summary>
    /// 호출마다 부르기 전에 차례대로 알리는 것(<see cref="ResultFormat"/>). host와 port는 바로 뒤의 일이 닿으려는 곳, server는 바로 뒤에 듣기 시작할 것이다. "block:"은 뒤에 적은 일을 하려는 것이고, "wait:"은 바꾸지는 않지만 다른
    /// 프로세스의 것을 보는 일이다. name-*은 이름이나 주소로 다른 컴퓨터를 찾는 일이다. keys는 사용자의 키 저장소에서 쓸 것이다.
    /// </summary>
    static IEnumerable<(string Call, string Told)> OutsideCalls =>
    [
        .. ((string[])["Start", "StartWithText", "StartWithList", "StartOfInfo", "StartOfInstance", "Run", "RunOfInfo", "RunAsync", "RunAndCaptureText", "RunAndCaptureTextAsync", "StartAndForget", "StartAndForgetOfInfo", "StartOfHandle", "Shell"])
            .Select(call => (call, "block:start another process")),
        .. ((string[])["Kill", "KillTree", "KillOfTypeParameter", "KillByReference", "CloseMainWindow", "KillOfHandle", "SignalOfHandle", "WaitOrKill", "WaitOrKillAsync"]).Select(call => (call, "block:stop another process")),
        .. ((string[])["GetProcesses", "GetProcessById", "OpenHandle"]).Select(call => (call, "wait:processes")),

        ("Connect", "host 127.0.0.1:9, block:connect a socket"),
        ("ConnectToName", "host unit.invalid, port 9, block:connect a socket"),
        ("ConnectToAddress", "host 127.0.0.1, port 9, block:connect a socket"),
        ("ConnectAsync", "host 127.0.0.1:9, block:connect a socket"),
        ("ConnectByExtension", "host 127.0.0.1:9, block:connect a socket"),
        ("ConnectByReference", "host 127.0.0.1, port 9, block:connect a socket"),
        ("ConnectWithEvent", "block:connect a socket"),
        ("BeginConnect", "host 127.0.0.1:9, block:connect a socket"),
        ("NewTcpClient", "host unit.invalid, port 9, block:connect a socket"),
        ("TcpConnect", "host 127.0.0.1, port 9, block:connect a socket"),
        ("TcpConnectAsync", "host unit.invalid, port 9, block:connect a socket"),
        .. ((string[])["SendTo", "SendToAsync", "UdpSend", "NewUdpClient"]).Select(call => (call, "block:send on a socket")),

        ("Bind", "server System.Net.Sockets.Socket, host 127.0.0.1:0, block:listen on a socket"),
        ("Listen", "server System.Net.Sockets.Socket, host System.Net.Sockets.Socket, block:listen on a socket"),
        ("TcpListen", "server System.Net.Sockets.TcpListener, host System.Net.Sockets.TcpListener, block:listen on a socket"),
        ("HttpListen", "block:listen on a socket"),

        ("SendWebRequest", "block:send a web request"),
        ("Download", "block:send a web request"),
        ("SendMail", "block:send mail"),
        ("SendPing", "block:send a ping"),
        ("ConnectWebSocket", "block:connect a web socket"),
        ("ConnectQuic", "block:connect or listen with QUIC"),
        ("ConnectPipe", "block:connect to a named pipe"),
        ("ListenOnPipe", "wait:named pipe, block:listen on a named pipe"),

        ("GetHostAddresses", "name-address unit.invalid"),
        ("GetHostAddressesAsync", "name-address unit.invalid"),
        ("GetHostEntry", "name-entry unit.invalid"),
        ("GetHostEntryOfAddress", "name-entry 192.0.2.1"),
        ("GetHostEntryAsync", "name-entry unit.invalid"),
        ("GetHostByName", "name-address unit.invalid"),
        ("BeginGetHostEntry", "name-entry unit.invalid"),
        ("ResolveAddresses", "name-record unit.invalid"),
        ("ResolveAddressesAsync", "name-record unit.invalid"),
        ("ResolveText", "name-record unit.invalid"),
        ("ResolvePointer", "name-record 192.0.2.1"),

        ("LoadNative", "block:load native code"),
        ("CallNative", "block:call native code (proofmark-no-such-library!Touch)"),
        ("LoadAssembly", "load proofmark-no-such-assembly.dll"),
        ("LoadAssemblyOfBytes", "load"),
        ("LoadAssemblyByContext", "load proofmark-no-such-assembly.dll"),
        ("NamedMutex", "named proofmark-disk-probe"),
        ("OpenNamedEvent", "named proofmark-disk-probe"),
        ("SharedMemory", "wait:shared memory"),
        ("WatchFolder", "wait:file system events"),
        ("ListNetworks", "wait:network"),
        ("OpenIsolatedStorage", "block:open isolated storage"),
        ("SetVariable", "target Process"),
        ("UseCom", "block:use a COM component"),
        ("NewCom", "block:use a COM component"),
        ("BindCom", "block:use a COM component"),
        ("NamedKey", "keys System.Security.Cryptography.CspParameters"),
        ("KillFileOfBasic", "block:use files through Microsoft.VisualBasic"),
    ];

    /// <summary>
    /// 호출의 여러 모양. 메서드 하나가 모양 하나이고, 감싸서 그 모양이 깨지면 달라질 것을 모두 답에 담는다. 바깥 형식은 감싼 메서드가 부를 수 있게 공개이고, 비공개인 것은 까닭이 있어서다.
    /// </summary>
    const string Shapes = """
        namespace Outside;

        using System.Collections.Generic;
        using System.Data;
        using System.Data.Common;
        using System.Diagnostics;
        using System.IO;
        using System.Linq;
        using System.Linq.Expressions;
        using System.Net;
        using System.Net.Sockets;
        using System.Security.Cryptography;
        using System.Text;
        using System.Text.Json;
        using System.Threading;

        public sealed class Shapes(string file, string folder, string packed, string free)
        {
            // 여러 인자, 기본값, 이름 붙인 인자, 참조로 넘기는 인자
            public string ManyArguments() { using var opened = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, FileOptions.SequentialScan); return $"{opened.CanRead} {opened.CanWrite} {opened.Length}"; }
            public string MixedArguments() { var read = new byte[8]; using var opened = File.OpenRead(file); return opened.Read(read, 2, 3) + " " + string.Join(",", read); }
            public long DefaultArguments() { using var opened = File.OpenHandle(file); return RandomAccess.GetLength(opened); }
            public long NamedArguments() { using var made = File.OpenHandle(free, access: FileAccess.Write, mode: FileMode.CreateNew, preallocationSize: 64); return RandomAccess.GetLength(made); }
            public bool OutArgument() => Process.TryGetProcessById(Environment.ProcessId, out var found) && found.Id == Environment.ProcessId;
            public bool OutOfConstructor() { using var made = new Mutex(false, "proofmark-disk-probe-shapes", out var isNew); return isNew; }

            // 데이터베이스 연결일 수 있어 사용자의 Open도 감싼다. 인자를 넘기는 방법마다 하나씩이다.
            public string OwnArguments()
            {
                var (door, a, b) = (new Door(), 1, 2L);
                return $"{door.Open(in a)} {door.Open(ref b)} {b} {door.Open(out string c)} {c} {door.Open("x", "y")} {door.OpenConnection()}";
            }

            public int ReferenceAnswers() { ILatch latch = new Latch(); ref var turned = ref latch.OpenConnection(); turned += 2; return latch.Open(Guid.Empty); }

            // 구조체: 그 자리에서 바뀌어야 한다
            public string Structs() { var gate = new Gate(); IGate boxed = gate; Func<int> open = boxed.Open; return $"{gate.Open()}{gate.Open()} {boxed.Open()}{open()} {Twice(ref gate)}"; }
            static int Twice<T>(ref T gate) where T : IGate { gate.Open(); return gate.Open(); }
            public string StructsOfDotnet()
            {
                using var document = JsonDocument.Parse("[{\"a\": 5}]");
                using var hash = IncrementalHash.CreateHash(new HashAlgorithmName("SHA256"));
                return $"{document.RootElement[0].GetProperty("a").GetInt32()} {hash.AlgorithmName.Name}";
            }

            // 제네릭
            public string Generics() { var shelf = new Shelf<string>(file); return shelf.Read(name => name) + shelf.Open("a") + Shelf<int>.LengthOf(new FileInfo(file)); }

            // 형식 인자로 받은 것: 인터페이스에 묶이면 구조체일 수 있어 그 자리에서 바뀌어야 하고, 참조로 받은 것은 인자를 모두 셈한 뒤의 것이다
            public string TypeParameters()
            {
                var (till, safe, none) = (new Till(), new Safe(), (FileInfo)null!);
                Open(ref till);
                Open(ref safe);
                OpenSafe(ref safe);
                Stream first = new MemoryStream([1]), second = new MemoryStream([2]);
                return $"{till.ConnectionTimeout} {Open(ref till)} {safe.ConnectionTimeout} {OpenSafe(ref safe)} {ReadLater(ref first, second)} {Thrown(() => Delete(ref none))}";
            }

            static int Open<T>(ref T connection) where T : IDbConnection { connection.Open(); connection.Open(); return connection.ConnectionTimeout; }
            static int OpenSafe<T>(ref T connection) where T : DbConnection { connection.Open(); return connection.ConnectionTimeout; }
            static void Delete<T>(ref T entry) where T : FileSystemInfo => entry.Delete();
            static int ReadLater<T>(ref T stream, T other) where T : Stream { var read = new byte[1]; stream.Read(Replace(ref stream, other, read), 0, 1); return read[0]; }
            static byte[] Replace<T>(ref T kept, T other, byte[] read) { kept = other; return read; }

            // 상속: 기반 생성자와 base의 메서드
            public string BaseCalls()
            {
                using (var log = new Log(free)) log.Write("new");
                using var counted = new Counted(free);
                return $"{counted.Read(new byte[4], 0, 4)} {counted.Reads} {new Level().DisplayName}";
            }

            public int BaseDelegate() { using var retrying = new Retrying(file); return retrying.Read(new byte[4], 0, 4); }

            // 감싼 메서드는 다른 형식에 있어 비공개인 것을 부르지 못한다
            sealed class Fake { public string Open(string name) => "fake " + name; }
            public string PrivateType() { var fake = new Fake(); return fake.Open("a"); }
            public string ProtectedMethod() => new Fence().Climb();

            // 대리자
            public string MethodGroups()
            {
                var info = new FileInfo(file);
                Func<FileStream> open = info.OpenRead;
                Action delete = info.Delete, again = info.Delete;
                var text = new[] { file }.Select(File.ReadAllText).Single();
                using (var opened = open()) text += opened.Length;
                delete();
                return $"{text} {ReferenceEquals(delete.Target, info)} {delete == again} {File.Exists(file)}";
            }

            // 예외
            public string Exceptions() => string.Join("\n",
                Thrown(() => File.ReadAllText(free)), Thrown(() => File.ReadAllText(null!)), Thrown(() => File.ReadAllText("")), Thrown(() => new FileStream(file, (FileMode)99)),
                Thrown(() => Directory.Delete(folder)), Thrown(() => ((FileInfo)null!).Delete()), Thrown(() => Process.GetProcessById(-1)));
            static string Thrown(Action act)
            {
                try { act(); return "nothing"; }
                catch (Exception error) { return $"{error.GetType().Name}: {error.Message} {(error as ArgumentException)?.ParamName} {(error as FileNotFoundException)?.FileName}"; }
            }

            // 비동기
            public async Task<string> Async()
            {
                await using var opened = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1, useAsync: true);
                var read = new byte[3];
                var count = await opened.ReadAsync(read.AsMemory(1));
                List<string> lines = [];
                await foreach (var line in File.ReadLinesAsync(file)) lines.Add(line);
                var both = await Task.WhenAll(File.ReadAllTextAsync(file), File.ReadAllTextAsync(file));
                return $"{count} {string.Join(",", read)} {string.Join("|", lines)} {both[0] == both[1]}";
            }

            public async Task<string> AsyncExceptions()
            {
                // 인자가 틀린 것은 부를 때, 파일이 없는 것과 취소한 것은 기다릴 때 던진다.
                List<string> thrown = [Thrown(() => File.ReadAllTextAsync(null!))];
                Task<string> late = File.ReadAllTextAsync(free), canceled = File.ReadAllTextAsync(file, new CancellationToken(canceled: true));
                try { await late; } catch (FileNotFoundException error) { thrown.Add(error.Message); }
                try { await canceled; } catch (TaskCanceledException) { thrown.Add("canceled " + canceled.IsCanceled); }
                return string.Join("\n", thrown);
            }

            // 소켓: 이 컴퓨터 안에서 주고받는다
            public async Task<string> Connections()
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                using var client = new TcpClient();
                var connecting = client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
                using var accepted = await listener.AcceptTcpClientAsync();
                await connecting;
                await client.GetStream().WriteAsync("hello"u8.ToArray());
                var read = new byte[5];
                await accepted.GetStream().ReadExactlyAsync(read);
                listener.Stop();
                return Encoding.UTF8.GetString(read);
            }

            public string Datagrams()
            {
                using Socket to = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp), from = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                to.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                from.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                var sent = from.SendTo([7, 8], to.LocalEndPoint!);
                (byte[] read, EndPoint sender) = (new byte[4], new IPEndPoint(IPAddress.Any, 0));
                return $"{sent} {to.ReceiveFrom(read, ref sender)} {read[1]} {sender.Equals(from.LocalEndPoint)}";
            }

            // 대상을 실행 중에야 아는 것
            public string Reflected()
            {
                var read = typeof(File).GetMethod("ReadAllText", [typeof(string)])!;
                Expression<Func<string, string>> tree = path => File.ReadAllText(path);
                dynamic info = new FileInfo(file);
                return $"{read.Invoke(null, [file])} {read.CreateDelegate<Func<string, string>>()(file)} {tree.Compile()(file)} {info.Length} {((FileInfo)Activator.CreateInstance(typeof(FileInfo), file)!).Exists}";
            }

            // 메모리 안에서만 도는 것
            public string InMemory()
            {
                using var memory = new MemoryStream();
                using (var writer = new StreamWriter(memory, leaveOpen: true)) writer.Write("one\ntwo");
                memory.Position = 0;
                using var reader = new StreamReader(memory);
                using var text = new StringReader(reader.ReadToEnd());
                using var made = new StringWriter();
                made.Write(text.ReadLine() + Path.GetFileName(file));
                return $"{made} {memory.ToArray().Length}";
            }

            public string StreamInMemory() { using var memory = new MemoryStream([1, 2, 3]); using var copy = new MemoryStream(); memory.CopyTo(copy); copy.Position = 0; return $"{memory.Length} {copy.ReadByte()} {copy.Read(new byte[4], 0, 4)}"; }
        }

        public class Door
        {
            public string Open(in int a) => "in " + a;
            public string Open(ref long b) => "ref " + b++;
            public string Open(out string c) { c = "set"; return "out"; }
            public string Open(params string[] d) => "params " + d.Length;
            public string OpenConnection(long e = 7) => "default " + e;
        }

        public interface ILatch { ref readonly int Open(in Guid key); ref int OpenConnection(); }
        public sealed class Latch : ILatch { int turned = 5; public ref readonly int Open(in Guid key) => ref turned; public ref int OpenConnection() => ref turned; }

        public interface IGate { int Open(); }
        public struct Gate : IGate { int opened; public int Open() => ++opened; }

        public struct Till : IDbConnection
        {
            int opened;
            public void Open() => opened++;
            public readonly int ConnectionTimeout => opened;
            public string? ConnectionString { readonly get => ""; set { } }
            public readonly string Database => "";
            public readonly ConnectionState State => ConnectionState.Closed;
            public readonly IDbTransaction BeginTransaction() => throw new NotSupportedException();
            public readonly IDbTransaction BeginTransaction(IsolationLevel level) => throw new NotSupportedException();
            public readonly void ChangeDatabase(string name) { }
            public readonly void Close() { }
            public readonly IDbCommand CreateCommand() => throw new NotSupportedException();
            public readonly void Dispose() { }
        }

        public sealed class Safe : DbConnection
        {
            int opened;
            public override void Open() => opened++;
            public override int ConnectionTimeout => opened;
            [System.Diagnostics.CodeAnalysis.AllowNull] public override string ConnectionString { get => ""; set { } }
            public override string DataSource => "";
            public override string Database => "";
            public override string ServerVersion => "";
            public override ConnectionState State => ConnectionState.Closed;
            public override void ChangeDatabase(string name) { }
            public override void Close() { }
            protected override DbTransaction BeginDbTransaction(IsolationLevel level) => throw new NotSupportedException();
            protected override DbCommand CreateDbCommand() => throw new NotSupportedException();
        }

        public sealed class Shelf<T>(T name)
        {
            public string Read(Func<T, string> pathOf) => File.ReadAllText(pathOf(name));
            public string Open(T other) => $"{name} {other}";
            public static long LengthOf<TInfo>(TInfo info) where TInfo : FileSystemInfo => info.Exists ? new FileInfo(info.FullName).Length : -1;
        }

        public sealed class Log(string path) : StreamWriter(path, append: true);

        public sealed class Counted(string path) : FileStream(path, FileMode.Open, FileAccess.Read)
        {
            public int Reads;
            public override int Read(byte[] buffer, int offset, int count) { Reads++; return base.Read(buffer, offset, count); }
        }

        public sealed class Retrying(string path) : FileStream(path, FileMode.Open, FileAccess.Read)
        {
            int depth;

            public override int Read(byte[] buffer, int offset, int count)
            {
                // 틀리면 끝없이 되불려 스택이 넘친다. 그 전에 던진다.
                if (++depth > 3) throw new InvalidOperationException("base.Read called Read again.");
                Func<byte[], int, int, int> read = base.Read;
                return read(buffer, offset, count);
            }
        }

        // 기반 생성자가 보호된 것이다.
        public sealed class Level() : Switch("level", "a switch");

        public class Wall { protected virtual string Open() => "wall"; public string Climb() => Open(); }
        public sealed class Fence : Wall { protected override string Open() => "fence on a " + base.Open(); }
        """;

    /// <summary>모양마다 알리는 것. 네 자리가 넘는 수(포트)는 N으로 적는다.</summary>
    static IEnumerable<(string Shape, string Told)> ShapeCalls =>
    [
        ("ManyArguments", "mode Open, mode Read, open file, see file"),
        ("MixedArguments", "see file"),
        ("DefaultArguments", "mode Open, mode Read, open file"),
        ("NamedArguments", "mode CreateNew, mode Write, open free"),
        ("OutArgument", "wait:processes"),
        ("OutOfConstructor", "named proofmark-disk-probe-shapes"),
        ("OwnArguments", "connection Outside.Door"),
        ("ReferenceAnswers", "connection Outside.Latch"),
        ("Structs", "connection Outside.Gate"),
        ("StructsOfDotnet", ""),
        ("Generics", "see file"),
        ("TypeParameters", "connection Outside.Safe, see System.IO.MemoryStream, remove"),
        ("BaseCalls", "mode True, own free, mode Open, mode Read, open free, see free"),
        ("BaseDelegate", "mode Open, mode Read, open file, see file"),
        ("PrivateType", ""),
        ("ProtectedMethod", ""),
        ("MethodGroups", "see file, remove file"),
        ("Exceptions", "see free, see, see , mode 99, open file, remove folder, remove, wait:processes"),
        ("Async", "mode Open, mode Read, open file, see file"),
        ("AsyncExceptions", "see, see free, see file"),
        ("Connections", "server System.Net.Sockets.TcpListener, host System.Net.Sockets.TcpListener, block:listen on a socket, listens, host 127.0.0.1:N, block:connect a socket, see System.Net.Sockets.NetworkStream"),
        ("Datagrams", "server System.Net.Sockets.Socket, host 127.0.0.1:0, block:listen on a socket, block:send on a socket"),
        ("Reflected", "blind System.String ReadAllText(System.String), invoke System.String ReadAllText(System.String), object, any System.Object[], binder System.Object[], invoke System.IO.FileInfo, see file"),
        // 스트림을 받거나 읽는 메서드는 어떤 스트림인지 모르므로 그 스트림을 알린다. 파일이 아닌 것은 받는 쪽이 가린다. 경로는 알리지 않는다.
        ("InMemory", "any System.IO.MemoryStream"),
        ("StreamInMemory", "see System.IO.MemoryStream"),
    ];

    // ---- 도우미 ----

    /// <summary>제품이 넘기는 것과 같은, 이 .NET의 공유 프레임워크의 정의.</summary>
    static readonly Definitions Known = new([.. Definitions.Shared]);

    /// <param name="isOptimized">Release 빌드처럼 컴파일한다.</param>
    static byte[] Compile(string assembly, string source, bool isOptimized = false, params IEnumerable<MetadataReference> references)
    {
        var compiled = Sample.Compilation([($"/repo/src/{assembly}.cs", source)], assembly, references);
        using var image = new MemoryStream();
        var emitted = compiled.WithOptions(compiled.Options.WithOptimizationLevel(isOptimized ? OptimizationLevel.Release : OptimizationLevel.Debug)).Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    }

    /// <summary>같은 소스를 감싼 것과 감싸지 않은 것. 컴파일하고 불러오는 데 시간이 들어 시험들이 나눠 쓴다.</summary>
    sealed class Pair
    {
        public Pair(string assembly, string source, bool isOptimized = false)
        {
            Image = Compile(assembly, source, isOptimized);
            Wrapped = DiskProbe.Wrap(Image, definitions: Known);
            (Plain, Watched) = (new(Image), new(Wrapped));
        }

        public byte[] Image { get; }

        public byte[] Wrapped { get; }

        public Loaded Plain { get; }

        public Loaded Watched { get; }
    }

    static readonly Lazy<Pair> Filed = new(() => new("Files", Files)), Called = new(() => new("Calls", Calls)), Shaped = new(() => new("Shapes", Shapes)), ShapedForRelease = new(() => new("Shapes", Shapes, isOptimized: true));

    /// <summary>새 문맥에 불러온 어셈블리 하나. 형식마다 인스턴스를 만들어 메서드를 부른다.</summary>
    internal sealed class Loaded
    {
        /// <param name="image">불러올 것.</param>
        /// <param name="find">.NET에 없는 의존을 이름으로 찾는다.</param>
        public Loaded(byte[] image, Func<string, byte[]?>? find = null)
        {
            // 수집되는 문맥이면 잡아 두지 않은 사이에 내려가기 시작해, 의존을 더 불러오지 못한다.
            var context = new AssemblyLoadContext("proofmark-disk-probe");
            context.Resolving += (asked, name) => find?.Invoke(name.Name!) is { } found ? asked.LoadFromStream(new MemoryStream(found)) : null;
            context.ResolvingUnmanagedDll += (_, name) => name == "e_sqlite3" ? NativeLibrary.Load(OfPackage($"sqlite/3.53.4/runtimes/{RuntimeInformation.RuntimeIdentifier}/native/{(OperatingSystem.IsWindows() ? "e_sqlite3.dll" : OperatingSystem.IsMacOS() ? "libe_sqlite3.dylib" : "libe_sqlite3.so")}")) : 0;
            Assembly = context.LoadFromStream(new MemoryStream(image));
        }

        public Assembly Assembly { get; }

        /// <summary>인스턴스 메서드면 <paramref name="made"/>로 만든 것에서 부른다. 작업이면 끝까지 기다리고 그 결과를 준다. 예외는 코드가 던진 그대로 나온다.</summary>
        public object? Call(string type, string method, object?[] made, params object?[] args)
        {
            const BindingFlags direct = BindingFlags.DoNotWrapExceptions;
            var holder = Assembly.GetType("Outside." + type, throwOnError: true)!;
            var called = holder.GetMethod(method)!;
            var answer = called.Invoke(called.IsStatic ? null : Activator.CreateInstance(holder, direct, null, made, CultureInfo.InvariantCulture), direct, null, args, CultureInfo.InvariantCulture);
            if (answer is not Task task) return answer;
            task.GetAwaiter().GetResult();
            return called.ReturnType.IsGenericType ? task.GetType().GetProperty("Result")!.GetValue(task) : null;
        }
    }

    /// <summary>엔진 대신 알림을 받아, 알린 그때의 글자로 적는다. 끝나면 AppContext를 있던 대로 되돌린다.</summary>
    sealed class Watch : IDisposable
    {
        static readonly string[] Keys = ["Proofmark.Disk", "Proofmark.Path", ResultFormat.MissedKey];
        readonly object?[] before = [.. Keys.Select(AppContext.GetData)];
        readonly List<string> told = [];

        Watch(object? disk, object? path)
        {
            AppContext.SetData(Keys[0], disk);
            AppContext.SetData(Keys[1], path);
            AppContext.SetData(Keys[2], null);
        }

        /// <param name="place">경로를 이 안의 이름으로 적는다.</param>
        /// <param name="heard">적은 다음에 부른다. 던지면 감싼 호출에서 그 예외가 나온다.</param>
        /// <param name="sent">그 안의 경로를 이 폴더의 같은 이름으로 보낸다. 없으면 보내는 쪽이 없는 것이다.</param>
        public Watch(Place? place = null, Action<string>? heard = null, Place? sent = null) : this(null, sent is null ? null : place!.To(sent)) =>
            AppContext.SetData(Keys[0], (Action<string, object?>)((kind, value) =>
            {
                if (Text(kind, value, path => place?.NameOf(sent?.NameOf(path) ?? path) ?? path) is not { } text) return;
                lock (told) told.Add(text);
                heard?.Invoke(text);
            }));

        /// <summary>엔진이 아직 지켜보지 않는 때. 받을 쪽이 없다.</summary>
        public static Watch Nobody() => new(null, (object?)null);

        /// <summary>알린 것을 차례대로. 같은 것은 처음 하나만 남긴다.</summary>
        public string Told => string.Join(", ", told.Distinct());

        /// <summary>감싼 코드가 스스로 막고 적은 것.</summary>
        public static object? Missed => AppContext.GetData(ResultFormat.MissedKey);

        public void Dispose()
        {
            for (var i = 0; i < Keys.Length; i++) AppContext.SetData(Keys[i], before[i]);
        }

        /// <summary>any는 파일 이름일 수 있는 글자다. 엔진처럼, 그때 그런 것이 없으면 세지 않는다.</summary>
        static string? Text(string kind, object? value, Func<string, string> nameOf) => value switch
        {
            null => kind,
            string name when kind == ResultFormat.DiskAny && !Path.Exists(name) => null,
            string path => $"{kind} {nameOf(path)}",
            FileSystemInfo info => $"{kind} {nameOf(info.FullName)}",
            FileStream stream => $"{kind} {nameOf(stream.Name)}",
            FileStreamOptions => kind + " options",
            _ => string.Create(CultureInfo.InvariantCulture, $"{kind} {value}"),
        };
    }

    /// <summary>
    /// 호출 하나가 쓰는 임시 폴더. 늘 같은 것이 들어 있고, 파일의 고친 시각은 모두 2001년이다. 파일을 새로 만드는 데 하나에 10ms쯤 들어(바이러스 검사), 쓴 폴더를 버리지 않고 바뀐 것만 되돌려 다음 시험이 쓴다.
    /// </summary>
    sealed class Place : IDisposable
    {
        static readonly EnumerationOptions Deep = new() { RecurseSubdirectories = true, AttributesToSkip = 0 };
        static readonly List<Place> Made = [];
        static readonly Lazy<byte[]> Packed = new(() =>
        {
            using var packed = new MemoryStream();
            using (var archive = new ZipArchive(packed, ZipArchiveMode.Create, leaveOpen: true))
            {
                var entry = archive.CreateEntry("one");
                entry.LastWriteTime = new(2001, 1, 1, 0, 0, 0, default);
                using var writer = new StreamWriter(entry.Open());
                writer.Write("packed one");
            }

            return packed.ToArray();
        });

        readonly DirectoryInfo root = Directory.CreateTempSubdirectory("proofmark-disk-probe-");
        readonly string mark;
        bool isUsed = true;

        Place(string mark)
        {
            this.mark = mark;
            Fill();
            Fresh = Look();
        }

        /// <summary>아무도 바꾸지 않았을 때의 <see cref="Look"/>.</summary>
        public string Fresh { get; }

        /// <param name="mark">내용과 고친 시각에 넣는 글자. 어느 폴더의 것을 읽었는지 이것으로 안다.</param>
        public static Place Take(string mark = "here")
        {
            if (Made.Find(made => !made.isUsed && made.mark == mark) is not { } place) Made.Add(place = new(mark));
            place.isUsed = true;
            return place;
        }

        void Fill()
        {
            foreach (var file in root.EnumerateFiles("*", Deep)) if (file.IsReadOnly) file.IsReadOnly = false;
            foreach (var extra in root.EnumerateFileSystemInfos("*", Deep).Select(found => found.FullName).Where(found => NameOf(found) is not ("file" or "folder" or "folder/inner" or "folder/deep" or "folder/deep/leaf" or "packed")).ToList())
            {
                if (Directory.Exists(extra)) Directory.Delete(extra, recursive: true);
                else if (File.Exists(extra)) File.Delete(extra);
            }

            Directory.CreateDirectory(At("folder/deep"));
            foreach (var (name, content) in ((string, byte[])[])[("file", Encoding.UTF8.GetBytes($"<one>{mark}</one>\n<!--two-->\n")), ("folder/inner", Encoding.UTF8.GetBytes("inner " + mark)), ("folder/deep/leaf", Encoding.UTF8.GetBytes("leaf " + mark)), ("packed", Packed.Value)])
            {
                if (!File.Exists(At(name)) || !File.ReadAllBytes(At(name)).AsSpan().SequenceEqual(content)) File.WriteAllBytes(At(name), content);
                File.SetLastWriteTimeUtc(At(name), new DateTime(2001, 1, mark.Length, 0, 0, 0, DateTimeKind.Utc));
            }
        }

        public object?[] Names => [At("file"), At("folder"), At("packed"), At("free")];

        public string At(string name) => Path.Combine(root.FullName, name.Replace('/', Path.DirectorySeparatorChar));

        /// <summary>이 폴더 안의 이름. 밖의 것이면 받은 그대로다.</summary>
        public string NameOf(string path) => IsIn(path) ? path[(root.FullName.Length + 1)..].Replace(Path.DirectorySeparatorChar, '/') : path;

        /// <summary>글자 속의 이 폴더를 지운다. 예외의 메시지에도 경로가 있다.</summary>
        public string Without(string text) => text.Replace(root.FullName + Path.DirectorySeparatorChar, "", StringComparison.Ordinal);

        bool IsIn(string path) => path.StartsWith(root.FullName + Path.DirectorySeparatorChar, StringComparison.Ordinal);

        /// <summary>이 폴더 안의 것을 가리키면 다른 폴더의 같은 이름으로 바꾼다. 아니면 받은 그대로다.</summary>
        public Func<object, object> To(Place other) => value => value switch
        {
            string path when IsIn(path) => other.At(NameOf(path)),
            FileInfo file when IsIn(file.FullName) => new FileInfo(other.At(NameOf(file.FullName))),
            DirectoryInfo folder when IsIn(folder.FullName) => new DirectoryInfo(other.At(NameOf(folder.FullName))),
            _ => value,
        };

        /// <summary>지금 들어 있는 것 모두: 이름, 고친 해, 읽기 전용인지, 내용.</summary>
        public string Look() => string.Join("\n", root.EnumerateFileSystemInfos("*", Deep)
            .Select(found => found is FileInfo file ? $"{NameOf(file.FullName)} {file.LastWriteTimeUtc.Year}{(file.IsReadOnly ? " read-only" : "")}: {Content(file)}" : NameOf(found.FullName) + "/").Order(StringComparer.Ordinal));

        static string Content(FileInfo file)
        {
            // 감싼 코드가 열어 둔 채로 알릴 수 있다.
            using var opened = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var copy = new MemoryStream();
            opened.CopyTo(copy);
            var content = copy.ToArray();
            return content.Contains((byte)0) ? $"{content.Length} bytes {Convert.ToHexString(SHA256.HashData(content))[..8]}" : Encoding.UTF8.GetString(content);
        }

        public void Dispose()
        {
            if (Look() != Fresh) Fill();
            isUsed = false;
        }

        public static void DeleteAll()
        {
            foreach (var made in Made) made.root.Delete(recursive: true);
            Made.Clear();
        }
    }

    [ClassCleanup]
    public static void DeletePlaces() => Place.DeleteAll();

    /// <summary>돌려받은 것을 글자로. 폴더가 달라도 견줄 수 있게 경로는 그 안의 이름으로 쓴다. 폴더의 목록은 순서가 정해져 있지 않다.</summary>
    static string Text(object? answer, Place place) => answer switch
    {
        null => "nothing",
        string text => place.Without(place.NameOf(text)),
        DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
        IEnumerable items => "[" + string.Join(", ", items.Cast<object>().Select(item => Text(item, place)).Order(StringComparer.Ordinal)) + "]",
        _ => string.Create(CultureInfo.InvariantCulture, $"{answer}"),
    };

    // ---- 1. 파일과 폴더 ----

    /// <summary>부른 뒤의 알림. 나머지는 모두 부르기 전의 것이다.</summary>
    internal static bool IsLater(string told) => told is ResultFormat.DiskFilled or "moved";

    static readonly Dictionary<string, (string Answer, string Left)> Originals = [with(StringComparer.Ordinal)];

    /// <summary>감싸지 않은 호출이 "there"라고 적힌 폴더에서 준 답과 남긴 것.</summary>
    static (string Answer, string Left) Original(string call)
    {
        if (Originals.TryGetValue(call, out var known)) return known;
        using var place = Place.Take("there");
        var answer = Text(Filed.Value.Plain.Call("Files", call, place.Names), place);
        return Originals[call] = (answer, place.Look());
    }

    /// <summary>
    /// 파일과 폴더를 다루는 호출은 저마다 무엇을 어디에 하는지 알리고, 알릴 때 디스크는 아직 그대로다. 다 했다는 알림은 정말 다 한 뒤에 온다. 막지 않으면 감싸지 않은 것과 같은 답을 주고 같은 것을 남긴다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(FileCalls))]
    public void File_call_is_told_before_it_happens_and_does_the_same(string call, string told)
    {
        var (answer, left) = Original(call);
        using var place = Place.Take("there");
        List<string> before = [], after = [];
        using var watch = new Watch(place, text => (IsLater(text) ? after : before).Add(place.Look()));
        var watched = Filed.Value.Watched.Call("Files", call, place.Names);

        Assert.AreEqual(told, watch.Told);
        Assert.IsTrue(before.All(look => look == place.Fresh), "The disk changed before the call was told:\n" + string.Join("\n\n", before));
        Assert.IsTrue(after.All(look => look == left), "The call was told as done too early:\n" + string.Join("\n\n", after));
        Assert.AreEqual(answer, Text(watched, place), "The answer differs.");
        Assert.AreEqual(left, place.Look(), "What is left on the disk differs.");
    }

    /// <summary>알림을 받은 쪽이 던지면, 몇째 알림에서 던지든 그 예외가 그대로 나오고 디스크는 그대로다.</summary>
    [TestMethod]
    [DynamicData(nameof(FileCallNames))]
    public void File_call_that_is_stopped_never_happens(string call)
    {
        using var place = Place.Take();
        for (var stop = 1; ; stop++)
        {
            var stopped = new InvalidDataException("stopped");
            var left = stop;
            using var watch = new Watch(place, text => { if (!IsLater(text) && --left == 0) throw stopped; });
            try
            {
                Filed.Value.Watched.Call("Files", call, place.Names);
            }
            catch (InvalidDataException error) when (error == stopped)
            {
                Assert.AreEqual(place.Fresh, place.Look(), $"The call was stopped at notice {stop} ({watch.Told}).");
                continue;
            }

            // 끝까지 돌았다: 모든 알림에서 멈춰 보았다.
            Assert.IsGreaterThan(1, stop, "The call was never told.");
            Assert.IsGreaterThan(0, left, "The call swallowed what the listener threw.");
            return;
        }
    }

    /// <summary>알림을 받는 쪽이 다른 경로를 주면 진짜 호출은 그 경로에서 일어난다. 원래 경로의 것은 그대로다.</summary>
    [TestMethod]
    [DynamicData(nameof(FileCallNames))]
    public void File_call_goes_to_the_place_it_is_sent(string call)
    {
        var (answer, left) = Original(call);
        using Place here = Place.Take(), there = Place.Take("there");
        using var watch = new Watch(here, sent: there);
        var sent = Filed.Value.Watched.Call("Files", call, here.Names);

        Assert.AreEqual(here.Fresh, here.Look(), "The call reached the place it was sent away from.");
        Assert.AreEqual(answer, Text(sent, there), "The answer is not from the place the call was sent to.");
        Assert.AreEqual(left, there.Look(), "What is left in the place the call was sent to differs.");
    }

    /// <summary>실행 중에 고른 속성에 값을 넣는 것은 그 속성을 정하는 메서드를 부르는 것이라, 부르기 전에 알린다. 필드에 넣는 것은 이 프로세스의 메모리만 바꾸므로 보지 않는다.</summary>
    [TestMethod]
    public void Property_that_is_set_through_reflection_is_told_before_it_happens()
    {
        using var place = Place.Take();
        var stopped = new InvalidDataException("stopped");
        using var watch = new Watch(place, text => { if (text.StartsWith("invoke ", StringComparison.Ordinal) && text.Contains("IsReadOnly", StringComparison.Ordinal)) throw stopped; });
        var thrown = Record(() => Filed.Value.Watched.Call("Files", "SetReadOnlyByReflection", place.Names));
        Assert.AreEqual(place.Fresh, place.Look(), $"The file changed. Told: {watch.Told}");
        Assert.AreSame(stopped, thrown);
    }

    /// <summary>.NET이 다음 시작을 앞당기려고 사용자의 폴더에 적는 프로필은 아예 적지 않는다. 적지 않아도 코드의 답은 같다.</summary>
    [TestMethod]
    [DataRow("StartProfile")]
    [DataRow("StartProfileOfContext")]
    public void Profile_for_the_next_start_is_never_written(string call)
    {
        using var place = Place.Take();
        using var watch = new Watch(place);
        Filed.Value.Watched.Call("Files", call, place.Names);
        Assert.AreEqual(place.Fresh, place.Look());
    }

    // ---- 2. 다른 프로그램, 소켓, 이름, 프로세스 ----

    /// <summary>
    /// 다른 프로그램을 띄우거나 끝내고, 소켓을 잇거나 듣고, 이름으로 컴퓨터를 찾는 호출은 저마다 무엇을 어디에 하는지 부르기 전에 알린다. 마지막 알림에서 던진 예외가 나오면 진짜 호출은 일어나지 않은 것이다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(OutsideCalls))]
    public void Outside_call_is_told_before_it_happens(string call, string told)
    {
        var (stopped, last) = (new InvalidDataException("stopped"), told.Split(", ")[^1]);
        using var watch = new Watch(heard: text => { if (text == last) throw stopped; });
        var thrown = Assert.Throws<Exception>(() => Called.Value.Watched.Call("Calls", call, []));
        Assert.AreEqual(told, watch.Told, thrown.ToString());
        Assert.AreSame(stopped, thrown);
    }

    /// <summary>프로세스를 끝내는 호출도 알린 다음에 한다. 틀렸으면 이 시험의 프로세스가 끝나므로, 부르기 전에 본문부터 본다: 부르는 자리는 감싼 것을 부르고, 감싼 것은 알린 다음에 끝낸다.</summary>
    [TestMethod]
    [DataRow("Exit")]
    [DataRow("FailFast")]
    [DataRow("FailFastWithError")]
    public void Call_that_ends_the_process_is_told_before_it_happens(string call)
    {
        var wrapper = CalledBy(Called.Value.Watched.Assembly.GetType("Outside.Calls")!.GetMethod(call)!)[^1];
        Assert.AreNotEqual(typeof(Environment), wrapper.DeclaringType, "The call is not wrapped.");
        var inside = CalledBy(wrapper);
        Assert.IsGreaterThan(-1, inside.FindIndex(called => called.Name == "Invoke"), "The call is not told.");
        Assert.IsLessThan(inside.FindIndex(called => called.DeclaringType == typeof(Environment)), inside.FindIndex(called => called.Name == "Invoke"), "The call is told too late.");

        var stopped = new InvalidDataException("stopped");
        using var watch = new Watch(heard: _ => throw stopped);
        Assert.AreSame(stopped, Assert.Throws<Exception>(() => Called.Value.Watched.Call("Calls", call, [])));
        Assert.AreEqual("end", watch.Told);
    }

    /// <summary>.NET이 이름을 짓는 것은 만들어야 이름을 안다. 만들자마자, 부른 쪽이 쓰기 전에 알린다.</summary>
    [TestMethod]
    [DataRow("TempFolder")]
    [DataRow("TempFile")]
    public void Thing_that_dotnet_names_is_told_as_soon_as_it_is_made(string call)
    {
        var wasThere = false;
        using var watch = new Watch(heard: text => wasThere = Path.Exists(text["made ".Length..]));
        var made = (string)Called.Value.Watched.Call("Calls", call, [])!;
        try
        {
            Assert.AreEqual("made " + made, watch.Told);
            Assert.IsTrue(wasThere, "It was told before it was made.");
        }
        finally
        {
            if (File.Exists(made)) File.Delete(made);
            else Directory.Delete(made);
        }
    }

    /// <summary>
    /// 파일, 폴더, 프로세스, 이름을 다루는 형식의 공개 멤버는 해가 없다고 적어 둔 것 말고 모두 알린다. .NET의 다음 판이 더하는 것이 여기서 드러난다. 해가 없는 것은 경로를 글자로만 다루거나, 이미 알리고 연 핸들을 쓰거나,
    /// 이 프로세스의 것이나 드라이브의 크기만 본다.
    /// </summary>
    [TestMethod]
    [DataRow(typeof(File), "GetAttributes(SafeFileHandle); GetCreationTime(SafeFileHandle); GetCreationTimeUtc(SafeFileHandle); GetLastAccessTime(SafeFileHandle); GetLastAccessTimeUtc(SafeFileHandle); GetLastWriteTime(SafeFileHandle); GetLastWriteTimeUtc(SafeFileHandle); GetUnixFileMode(SafeFileHandle); OpenNullHandle()")]
    [DataRow(typeof(Directory), "GetDirectoryRoot(String); GetLogicalDrives()")]
    [DataRow(typeof(FileInfo), "get_Directory(); get_DirectoryName(); get_Name()")]
    [DataRow(typeof(DirectoryInfo), "get_Name(); get_Parent(); get_Root()")]
    [DataRow(typeof(FileSystemInfo), "ToString(); get_Extension(); get_FullName(); get_Name()")]
    [DataRow(typeof(DriveInfo), ".ctor(String); GetDrives(); ToString(); get_AvailableFreeSpace(); get_DriveFormat(); get_DriveType(); get_IsReady(); get_Name(); get_RootDirectory(); get_TotalFreeSpace(); get_TotalSize(); get_VolumeLabel()")]
    [DataRow(typeof(ZipFile), "")]
    [DataRow(typeof(ZipFileExtensions), "")]
    [DataRow(typeof(TarFile), "")]
    [DataRow(typeof(SafeProcessHandle), ".ctor(); .ctor(IntPtr, Boolean); TryWaitForExit(TimeSpan, ProcessExitStatus&); WaitForExit(); WaitForExitAsync(CancellationToken); get_ProcessId()")]
    [DataRow(typeof(Dns), "EndGetHostAddresses(IAsyncResult); EndGetHostByName(IAsyncResult); EndGetHostEntry(IAsyncResult); EndResolve(IAsyncResult); GetHostName()")]
    [DataRow(typeof(DnsResolver), ".ctor(); .ctor(DnsResolverOptions); Dispose(); DisposeAsync()")]
    public void Every_member_is_told_unless_it_is_harmless(Type type, string harmless) =>
        Assert.AreEqual(harmless, string.Join("; ", Everything.Of(type).Where(method => All.Value.WrapperOf(method) is null).Select(Name).Order(StringComparer.Ordinal)));

    /// <summary>그 이름의 오버로드는 하나도 빠짐없이 같은 일로 알린다.</summary>
    /// <param name="type">멤버를 가진 형식.</param>
    /// <param name="kind">알리는 일. "block:"만 적으면 무엇으로 막든 된다.</param>
    /// <param name="members">멤버의 이름들.</param>
    [TestMethod]
    [DataRow(typeof(File), "own", "WriteAllText WriteAllTextAsync WriteAllBytes WriteAllBytesAsync WriteAllLines WriteAllLinesAsync Create CreateText Copy Move")]
    [DataRow(typeof(File), "open", "Open OpenHandle OpenWrite AppendAllText AppendAllTextAsync AppendAllBytes AppendAllBytesAsync AppendAllLines AppendAllLinesAsync AppendText")]
    [DataRow(typeof(File), "remove", "Delete Move Replace")]
    [DataRow(typeof(Directory), "remove", "Delete Move")]
    [DataRow(typeof(Directory), "make", "CreateDirectory")]
    [DataRow(typeof(ZipFile), "into", "ExtractToDirectory ExtractToDirectoryAsync")]
    [DataRow(typeof(ZipFileExtensions), "into", "ExtractToDirectory ExtractToDirectoryAsync")]
    [DataRow(typeof(ZipFileExtensions), "own", "ExtractToFile ExtractToFileAsync")]
    [DataRow(typeof(TarFile), "into", "ExtractToDirectory ExtractToDirectoryAsync")]
    [DataRow(typeof(IsolatedStorageFileStream), "block:open isolated storage", ".ctor")]
    [DataRow(typeof(Process), "block:start another process", "Start Run RunAsync RunAndCaptureText RunAndCaptureTextAsync StartAndForget")]
    [DataRow(typeof(Process), "block:stop another process", "Kill CloseMainWindow")]
    [DataRow(typeof(Process), "process", "set_MaxWorkingSet set_MinWorkingSet set_PriorityBoostEnabled set_PriorityClass set_ProcessorAffinity")]
    [DataRow(typeof(ProcessThread), "process", "ResetIdealProcessor set_IdealProcessor set_PriorityBoostEnabled set_PriorityLevel set_ProcessorAffinity")]
    [DataRow(typeof(SafeProcessHandle), "block:start another process", "Start")]
    [DataRow(typeof(SafeProcessHandle), "block:stop another process", "Kill Signal WaitForExitOrKillOnTimeout WaitForExitOrKillOnCancellationAsync")]
    [DataRow(typeof(Socket), "block:connect a socket", "Connect ConnectAsync BeginConnect")]
    [DataRow(typeof(Socket), "block:listen on a socket", "Bind Listen")]
    [DataRow(typeof(Socket), "block:send on a socket", "SendTo SendToAsync BeginSendTo")]
    [DataRow(typeof(SocketTaskExtensions), "block:connect a socket", "ConnectAsync")]
    [DataRow(typeof(SocketTaskExtensions), "block:send on a socket", "SendToAsync")]
    [DataRow(typeof(TcpClient), "block:connect a socket", "Connect ConnectAsync BeginConnect")]
    [DataRow(typeof(TcpListener), "block:listen on a socket", "Start")]
    [DataRow(typeof(UdpClient), "block:send on a socket", "Connect Send SendAsync BeginSend")]
    [DataRow(typeof(UdpClient), "block:", "JoinMulticastGroup")]
    [DataRow(typeof(NamedPipeClientStream), "block:connect to a named pipe", "Connect ConnectAsync")]
    [DataRow(typeof(NamedPipeServerStream), "block:listen on a named pipe", "WaitForConnection WaitForConnectionAsync BeginWaitForConnection")]
    [DataRow(typeof(HttpListener), "block:listen on a socket", "Start")]
    [DataRow(typeof(WebClient), "block:send a web request", "DownloadData DownloadFile DownloadString OpenRead OpenWrite UploadData UploadFile UploadString UploadValues DownloadStringTaskAsync UploadStringTaskAsync")]
    [DataRow(typeof(SmtpClient), "block:send mail", "Send SendAsync SendMailAsync")]
    [DataRow(typeof(Ping), "block:send a ping", "Send SendAsync SendPingAsync")]
    [DataRow(typeof(ClientWebSocket), "block:connect a web socket", "ConnectAsync")]
    [DataRow(typeof(Registry), "block:change the registry", "SetValue")]
    [DataRow(typeof(RegistryKey), "block:change the registry", "CreateSubKey DeleteSubKey DeleteSubKeyTree DeleteValue SetValue SetAccessControl")]
    [DataRow(typeof(X509Store), "block:change the certificate store", "Add AddRange Remove RemoveRange")]
    [DataRow(typeof(CngKey), "block:change the key store", "Create Delete Import Open")]
    [DataRow(typeof(PropertyInfo), "invoke", "SetValue")]
    [DataRow(typeof(Microsoft.VisualBasic.CompilerServices.NewLateBinding), "block:call a member that is known only at run time", "LateCall LateCallInvokeDefault LateGet LateGetInvokeDefault LateIndexGet LateIndexSet LateIndexSetComplex LateSet LateSetComplex")]
    [DataRow(typeof(Microsoft.VisualBasic.CompilerServices.Versioned), "block:call a member that is known only at run time", "CallByName")]
    [DataRow(typeof(Microsoft.VisualBasic.Interaction), "block:use CallByName of Microsoft.VisualBasic", "CallByName")]
    [DataRow(typeof(Assembly), "load", "LoadFile LoadFrom UnsafeLoadFrom")]
    [DataRow(typeof(AssemblyLoadContext), "load", "LoadFromAssemblyPath LoadFromNativeImagePath LoadFromStream")]
    [DataRow(typeof(NativeLibrary), "block:load native code", "Load TryLoad")]
    [DataRow(typeof(Dns), "name-address", "GetHostAddresses GetHostAddressesAsync BeginGetHostAddresses")]
    [DataRow(typeof(Dns), "name-entry", "GetHostEntry GetHostEntryAsync BeginGetHostEntry")]
    public void Every_overload_is_told_as_what_it_does(Type type, string kind, string members)
    {
        var names = members.Split(' ');
        var methods = Everything.Of(type).Where(method => names.Contains(method.Name)).ToList();
        Assert.AreEqual("", string.Join(" ", names.Except(methods.Select(method => method.Name))), "There is no such member.");
        Assert.AreEqual("", string.Join("\n", methods.Where(method => All.Value.WrapperOf(method) is not { } wrapper || !Notices(wrapper).Exists(told => kind == ResultFormat.OutsideBlock ? told.Kind.StartsWith(kind, StringComparison.Ordinal) : told.Kind == kind)).Select(Name)), $"These are not told as \"{kind}\".");
    }

    /// <summary>
    /// .NET의 공개 멤버 가운데 이름에 file, path, dir, folder가 든 글자 인자를 받는 것은, 그 인자를 바꾸는 곳으로 알리거나 호출을 통째로 막거나, 그 자리를 바꾸지 않는 까닭이 <see cref="Harmless"/>에 있다. 읽는다고만
    /// 알리는 것도 까닭을 적는다: 표에 없는 멤버는 읽는 것으로 알리므로, 쓰는 것이 그렇게 지나갈 수 있다. 이름을 하나씩 적은 표가 놓친 것과 .NET의 다음 판이 더하는 것이 여기서 드러난다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Areas))]
    public void Every_argument_that_names_a_place_is_told_as_a_change_or_known_to_change_nothing(string area)
    {
        var missed = All.Value.Places.Where(place => AreaOf(place.Member) == area && !IsToldAsChange(place.Member, place.Argument) && WhyHarmless(place.Member, place.Argument) is null);
        Assert.AreEqual("", string.Join("\n", missed.Select(place => $"{place.Member.DeclaringType}.{Name(place.Member)}: {place.Argument.Name}").Order(StringComparer.Ordinal)), "Nobody says what these calls do to the place that the argument names.");
    }

    /// <summary>까닭을 적은 멤버는 지금도 있고, 바꾸는 것으로 알리지 않는다. 그렇지 않으면 목록에서 뺀다.</summary>
    [TestMethod]
    public void Reasons_are_given_only_for_what_needs_them()
    {
        var needed = All.Value.Places.Where(place => !IsToldAsChange(place.Member, place.Argument)).Select(place => WhyHarmless(place.Member, place.Argument)).ToHashSet();
        Assert.AreEqual("", string.Join("\n", Reasons.Where(reason => !needed.Contains(reason))));
    }

    /// <summary>훑는 시험을 나누는 네임스페이스. 빈 글자는 나머지다.</summary>
    internal static IEnumerable<string> Areas => ["", "Microsoft", "System.Data", "System.Diagnostics", "System.IO", "System.Net", "System.Reflection", "System.Resources", "System.Runtime", "System.Security", "System.Xml"]; // glossary-ignore: .NET의 네임스페이스

    static string AreaOf(MethodBase member) => AreaOf(member.DeclaringType!);

    internal static string AreaOf(Type type) => Areas.Where(area => area.Length == 0 || IsIn(type, area)).MaxBy(area => area.Length)!;

    static bool IsIn(Type type, string space) => type.Namespace == space || type.Namespace?.StartsWith(space + ".", StringComparison.Ordinal) == true;

    /// <summary>
    /// 파일이나 폴더의 이름일 수 있는 인자를 받지만 그 자리의 것을 바꾸지 않는 멤버와 그 까닭. 인자 하나만 그러면 괄호 안에 적는다. 예외, 특성, 사건의 인자(<see cref="EventArgs"/>)는 담기만 하므로 적지 않는다.
    /// </summary>
    static IEnumerable<(string Type, string Members, string Why)> Harmless
    {
        get
        {
            const string reads = "읽기만 한다", keeps = "적어 두기만 한다", text = "글자만 다룬다", points = "링크에 적는 글자다. 링크를 지나 쓰면 그때 이어진 곳을 본다", copies = "읽어서, 이미 연 것에 적는다",
                holds = "이름만 든다. 하는 일은 저마다 알린다", own = "이 프로세스의 것만 바꾼다", key = "설정의 열쇠다", node = "파일이 아니라 XML 안의 자리다", address = "주소의 일부다", label = "함께 보내는 이름이다", never = "늘 던진다",
                nobody = ".NET에 구현이 없는 인터페이스다", sends = "읽어서, 이을 때 알린 소켓으로 보낸다", certificate = "읽기만 한다. PersistKeySet으로 부르면 키 저장소에 남는데, 그것은 여기서 보지 못한다";
            return
            [
                ("System.IO.Path", "ChangeExtension Combine EndsInDirectorySeparator GetDirectoryName GetExtension GetFileName GetFileNameWithoutExtension GetFullPath GetPathRoot GetRelativePath HasExtension IsPathFullyQualified IsPathRooted Join TrimEndingDirectorySeparator", text),
                ("System.IO.Path", "Exists", reads),
                ("System.IO.File", "Copy(sourceFileName) Exists GetAttributes GetCreationTime GetCreationTimeUtc GetLastAccessTime GetLastAccessTimeUtc GetLastWriteTime GetLastWriteTimeUtc GetUnixFileMode OpenRead OpenText ReadAllBytes ReadAllBytesAsync ReadAllLines ReadAllLinesAsync ReadAllText ReadAllTextAsync ReadLines ReadLinesAsync ResolveLinkTarget", reads),
                ("System.IO.File", "CreateSymbolicLink(pathToTarget)", points),
                ("System.IO.Directory", "EnumerateDirectories EnumerateFileSystemEntries EnumerateFiles Exists GetCreationTime GetCreationTimeUtc GetDirectories GetFileSystemEntries GetFiles GetLastAccessTime GetLastAccessTimeUtc GetLastWriteTime GetLastWriteTimeUtc ResolveLinkTarget", reads),
                ("System.IO.Directory", "GetDirectoryRoot GetParent", text),
                ("System.IO.Directory", "CreateSymbolicLink(pathToTarget)", points),
                ("System.IO.Directory", "SetCurrentDirectory", own),
                ("System.IO.FileInfo", ".ctor", holds),
                ("System.IO.DirectoryInfo", ".ctor", holds),
                ("System.IO.FileSystemInfo", "CreateAsSymbolicLink", points),
                ("System.IO.StreamReader", ".ctor", reads),
                ("System.IO.Enumeration.FileSystemEnumerable`1", ".ctor", reads),
                ("System.IO.Enumeration.FileSystemEnumerator`1", ".ctor", reads),
                ("System.IO.Compression.ZipFile", "CreateFromDirectory(sourceDirectoryName) CreateFromDirectoryAsync(sourceDirectoryName) ExtractToDirectory(sourceArchiveFileName) ExtractToDirectoryAsync(sourceArchiveFileName) OpenRead OpenReadAsync", reads),
                ("System.IO.Compression.ZipFileExtensions", "CreateEntryFromFile CreateEntryFromFileAsync", copies),
                ("System.IO.IsolatedStorage.IsolatedStorageFile", "CopyFile CreateDirectory CreateFile DeleteDirectory DeleteFile DirectoryExists FileExists GetCreationTime GetLastAccessTime GetLastWriteTime MoveDirectory MoveFile OpenFile", "저장소를 여는 호출이 먼저 막힌다"),
                ("System.Formats.Tar.TarFile", "CreateFromDirectory(sourceDirectoryName) CreateFromDirectoryAsync(sourceDirectoryName) ExtractToDirectory(sourceFileName) ExtractToDirectoryAsync(sourceFileName)", reads),
                ("System.Formats.Tar.TarWriter", "WriteEntry WriteEntryAsync", copies),
                ("System.Environment", "set_CurrentDirectory", own),
                ("System.AppDomain", "AppendPrivatePath SetCachePath SetDynamicBase SetShadowCopyPath", "아무 일도 하지 않는다"),
                ("System.UriBuilder", ".ctor set_Path", address),
                ("System.Linq.Expressions.Expression", "SymbolDocument", keeps),
                ("System.Text.RegularExpressions.Regex", "CompileToAssembly", never),

                ("System.Data.DataSet", "InferXmlSchema ReadXml ReadXmlSchema", reads),
                ("System.Data.DataTable", "ReadXml ReadXmlSchema", reads),
                ("System.Xml.XmlDocument", "Load", reads),
                ("System.Xml.XmlDataDocument", "Load", reads),
                ("System.Xml.Xsl.XslTransform", "Transform(inputfile)", reads),
                ("System.Xml.XmlNode", "SelectNodes SelectSingleNode", node),
                ("System.Xml.Schema.XmlSchemaXPath", "set_XPath", node),
                ("System.Xml.XPath.XPathExpression", "Compile", node),
                ("System.Xml.XPath.XPathNavigator", "Compile Evaluate Matches Select SelectSingleNode", node),
                ("System.Resources.ResourceManager", "CreateFileBasedResourceManager", reads),
                ("System.Resources.ResourceReader", ".ctor", reads),
                ("System.Resources.ResourceSet", ".ctor", reads),

                ("System.Diagnostics.FileVersionInfo", "GetVersionInfo", reads),
                ("System.Diagnostics.ProcessStartInfo", ".ctor set_FileName set_WorkingDirectory", keeps + ". 띄우는 것은 Process가 알린다"),
                ("System.Diagnostics.StackFrame", ".ctor", keeps),
                ("System.Diagnostics.Tracing.EventSource", "GenerateManifest", text),
                ("System.Diagnostics.SymbolStore.ISymbolBinder", "GetReader", nobody),
                ("System.Diagnostics.SymbolStore.ISymbolBinder1", "GetReader", nobody),
                ("System.Diagnostics.SymbolStore.ISymbolWriter", "Initialize", nobody),

                ("System.Reflection.Assembly", "ReflectionOnlyLoadFrom", never),
                ("System.Reflection.AssemblyName", "GetAssemblyName", reads),
                ("System.Reflection.AssemblyNameProxy", "GetAssemblyName", reads),
                ("System.Reflection.ManifestResourceInfo", ".ctor", keeps),
                ("System.Reflection.Metadata.MetadataReader", "GetAssemblyName", reads),
                ("System.Reflection.PortableExecutable.DebugDirectoryBuilder", "AddCodeViewEntry", keeps),
                ("System.Reflection.PortableExecutable.PEReader", "TryOpenAssociatedPortablePdb", "부른 쪽이 준 대리자가 연다"),
                ("System.Runtime.InteropServices.ComTypes.IPersistFile", "Load", reads),
                ("System.Runtime.InteropServices.ComTypes.IPersistFile", "SaveCompleted", "다 썼다고 알려 주기만 한다"),
                ("System.Runtime.Loader.AssemblyDependencyResolver", ".ctor", reads),
                ("System.Runtime.Loader.AssemblyLoadContext", "GetAssemblyName", reads),
                ("System.Runtime.Versioning.FrameworkName", ".ctor", text),

                ("System.Security.AccessControl.FileSecurity", ".ctor", reads),
                ("System.Security.Cryptography.X509Certificates.X509Certificate", ".ctor CreateFromCertFile CreateFromSignedFile Import", certificate),
                ("System.Security.Cryptography.X509Certificates.X509Certificate2", ".ctor CreateFromEncryptedPemFile CreateFromPemFile GetCertContentType Import", certificate),
                ("System.Security.Cryptography.X509Certificates.X509Certificate2Collection", "Import ImportFromPemFile", certificate),
                ("System.Security.Cryptography.X509Certificates.X509CertificateLoader", "LoadCertificateFromFile LoadPkcs12CollectionFromFile LoadPkcs12FromFile", certificate),

                ("System.Net.Cookie", ".ctor set_Path", address),
                ("System.Net.HttpListenerResponse", "set_RedirectLocation", address),
                ("System.Net.Http.Headers.ContentDispositionHeaderValue", "set_FileName set_FileNameStar", label),
                ("System.Net.Http.MultipartFormDataContent", "Add", label),
                ("System.Net.Mime.ContentDisposition", "set_FileName", label),
                ("System.Net.Mime.MediaTypeMap", "GetMediaType", text),
                ("System.Net.Mail.AlternateView", ".ctor", reads),
                ("System.Net.Mail.Attachment", ".ctor", reads),
                ("System.Net.Mail.LinkedResource", ".ctor", reads),
                ("System.Net.Mail.SmtpClient", "set_PickupDirectoryLocation", keeps + ". 거기에 쓰는 것은 Send가 알린다"),
                ("System.Net.Sockets.SendPacketsElement", ".ctor", sends),
                ("System.Net.Sockets.Socket", "BeginSendFile SendFile SendFileAsync", sends),
                ("System.Net.Sockets.UnixDomainSocketEndPoint", ".ctor", keeps + ". 잇고 듣는 것은 Socket이 알린다"),

                ("Microsoft.Extensions.Configuration.ConfigurationDebugViewContext", ".ctor", key),
                ("Microsoft.Extensions.Configuration.ConfigurationPath", "GetParentPath GetSectionKey", key),
                ("Microsoft.Extensions.Configuration.IConfigurationProvider", "GetChildKeys", key),
                ("Microsoft.Extensions.FileProviders.IFileProvider", "GetDirectoryContents GetFileInfo", reads),
                ("Microsoft.Extensions.FileProviders.NullFileProvider", "GetDirectoryContents GetFileInfo", "늘 없다고 답한다"),
                ("Microsoft.Extensions.Hosting.IHostEnvironment", "set_ContentRootPath", keeps),
                ("Microsoft.Extensions.Hosting.IHostingEnvironment", "set_ContentRootPath", keeps),
                ("Microsoft.VisualBasic.ErrObject", "set_HelpFile", keeps),
                ("Microsoft.VisualBasic.FileIO.FileSystem", "CombinePath GetName GetParentPath", text),
                ("Microsoft.VisualBasic.FileIO.TextFieldParser", ".ctor", reads),
            ];
        }
    }

    /// <summary>"형식.멤버"나 "형식.멤버(인자)"마다 하나씩.</summary>
    static readonly HashSet<string> Reasons = [.. Harmless.SelectMany(row => row.Members.Split(' ').Select(member => $"{row.Type}.{member}"))];

    /// <summary>그 인자의 자리를 바꾸지 않는 까닭이 적힌 곳(<see cref="Reasons"/>). 없으면 null이다.</summary>
    static string? WhyHarmless(MethodBase member, ParameterInfo argument)
    {
        var (type, name) = (member.DeclaringType!, $"{member.DeclaringType!.FullName}.{member.Name}");
        return ((Type[])[typeof(Exception), typeof(Attribute), typeof(EventArgs)]).Any(holder => holder.IsAssignableFrom(type)) ? "" : ((string[])[name, $"{name}({argument.Name})"]).FirstOrDefault(Reasons.Contains);
    }

    /// <summary>까닭(<see cref="Harmless"/>)으로 보아, 인자가 말하는 자리를 읽거나 부를 수 없는 멤버인가. 나머지는 글자로 다루거나 적어 두기만 한다.</summary>
    internal static bool ReadsPlaceOrNeverWorks(MethodBase member) => member.GetParameters().Any(argument => WhyHarmless(member, argument) is { } reason && ReadingOrNeverWorking.Contains(reason));

    static readonly HashSet<string> ReadingOrNeverWorking =
        [.. Harmless.Where(row => ((string[])["읽", "부른 쪽이", "저장소를", "늘 던진다", ".NET에 구현이"]).Any(start => row.Why.StartsWith(start, StringComparison.Ordinal))).SelectMany(row => row.Members.Split(' ').Select(member => $"{row.Type}.{member}"))];

    /// <summary>그 인자를 바꾸는 곳으로 알리거나 호출을 통째로 알리는가. 아예 부르지 않는 것도 된다. 부른 뒤의 알림은 세지 않는다.</summary>
    static bool IsToldAsChange(MethodBase member, ParameterInfo argument) => All.Value.WrapperOf(member) is { } wrapper && (IsNeverCalled(member, wrapper) || Notices(wrapper).Exists(told =>
        told.Kind is not (ResultFormat.DiskAny or ResultFormat.DiskSee or "itself" or ResultFormat.DiskList or ResultFormat.DiskTree or ResultFormat.DiskMode or "object" or "watch" or "go") && !IsLater(told.Kind)
            && (told.Argument is not { } at || at == argument.Position + (member is MethodInfo { IsStatic: false } ? 1 : 0))));

    /// <summary>감싼 메서드가 원래의 것을 부르지 않는가.</summary>
    internal static bool IsNeverCalled(MethodBase member, MethodBase wrapper) => !CalledBy(wrapper).Contains(member);

    /// <summary>.NET의 공개 메서드를 모두 감싸도, 감싼 메서드가 저마다 컴파일된다. 서명 하나라도 잘못 옮기면 그것을 부르는 코드가 멈춘다.</summary>
    [TestMethod]
    public void Every_wrapped_call_of_dotnet_compiles() => AssertCompiles(All.Value.Watched.Assembly, 2000);

    /// <summary>감싼 메서드를 모두 컴파일한다.</summary>
    /// <param name="atLeast">이보다 적으면 감싸지 못한 것이 있다.</param>
    static void AssertCompiles(Assembly assembly, int atLeast)
    {
        List<string> wrong = [];
        var wrappers = assembly.GetTypes().Single(type => type.Name == Holder).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
        foreach (var wrapper in wrappers)
            if (Record(() => RuntimeHelpers.PrepareMethod(wrapper.MethodHandle)) is { } error) wrong.Add($"{wrapper}: {error.GetType().Name} {error.Message}");
        Assert.AreEqual("", string.Join("\n", wrong.Take(20)), $"{wrong.Count} wrapped calls do not compile.");
        Assert.IsGreaterThanOrEqualTo(atLeast, wrappers.Length);
    }

    /// <summary>감싼 메서드를 담는 형식.</summary>
    const string Holder = "<ProofmarkDisk>";

    internal static readonly Lazy<Everything> All = new(() => new());

    /// <summary>이 .NET의 공개 메서드와 생성자를 저마다 한 번씩 부르는 어셈블리를 감싼 것. 돌리지 않고 본문만 본다.</summary>
    internal sealed class Everything
    {
        readonly Dictionary<MethodBase, MethodInfo> callers;

        public Everything()
        {
            var folder = RuntimeEnvironment.GetRuntimeDirectory();
            List<Type> types = [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(file => file.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                .SelectMany(file => Assembly.Load(Path.GetFileNameWithoutExtension(file)).GetExportedTypes()).Distinct()];
            Places = [.. types.SelectMany(Members).SelectMany(member => member.GetParameters().Where(NamesPlace).Select(argument => (member, argument)))];
            var (image, called) = CallEach(types.Where(type => !type.ContainsGenericParameters));
            Watched = new(DiskProbe.Wrap(image, definitions: Known));
            var each = Watched.Assembly.GetType("Outside.Each")!.GetMethods().ToDictionary(method => method.Name, StringComparer.Ordinal);
            callers = called.Index().ToDictionary(item => item.Item, item => each["M" + item.Index]);
        }

        public Loaded Watched { get; }

        /// <summary>부르는 메서드와 생성자들. 제네릭과 추상 형식의 생성자는 부르는 코드를 만들 수 없어 없다.</summary>
        public IEnumerable<MethodBase> Called => callers.Keys;

        /// <summary>파일이나 폴더의 이름일 수 있는 글자 인자와 그것을 받는 공개 멤버. .NET 전체의 것이다. 다른 형식의 글자(ReadOnlySpan&lt;char&gt;, string[])로 받는 것은 Path처럼 글자만 다루는 것뿐이라 보지 않는다.</summary>
        public List<(MethodBase Member, ParameterInfo Argument)> Places { get; }

        /// <summary>속성을 정하는 것은 인자의 이름이 value이므로 속성의 이름으로 본다.</summary>
        static bool NamesPlace(ParameterInfo argument) => argument.ParameterType == typeof(string)
            && $"{argument.Name} {(argument.Member.Name.StartsWith("set_", StringComparison.Ordinal) ? argument.Member.Name : "")}" is var name && ((string[])["file", "path", "dir", "folder"]).Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));

        /// <summary>그 형식의 공개 메서드와 생성자.</summary>
        public static IEnumerable<MethodBase> Of(Type type) => All.Value.callers.Keys.Where(method => method.DeclaringType == type);

        /// <summary>그 메서드를 부르는 자리에서 부르게 된 감싼 메서드. 감싸지 않았거나 부르는 코드를 만들지 못하는 것(제네릭, 추상 형식의 생성자)이면 null이다.</summary>
        public MethodBase? WrapperOf(MethodBase method) => callers.TryGetValue(method, out var caller) && CalledBy(caller)[^1] is { DeclaringType.Name: Holder } wrapper ? wrapper : null;
    }

    /// <summary>감싼 메서드가 알리는 일들과, 함께 넘기는 인자의 번호. 인자가 아니면 null이다. 인스턴스 메서드의 0번은 그 인스턴스다.</summary>
    internal static List<(string Kind, int? Argument)> Notices(MethodBase wrapper)
    {
        List<(string, int?)> told = [];
        var (kind, argument) = ("", (int?)null);
        foreach (var (_, operation, operand) in Read(wrapper))
        {
            if (operation == OpCodes.Ldstr) (kind, argument) = (wrapper.Module.ResolveString(operand), null);
            else if (operation == OpCodes.Ldarg || operation == OpCodes.Ldarg_S) argument = operand;
            else if (operation.Value >= OpCodes.Ldarg_0.Value && operation.Value <= OpCodes.Ldarg_3.Value) argument = operation.Value - OpCodes.Ldarg_0.Value;
            else if (operation == OpCodes.Callvirt && wrapper.Module.ResolveMethod(operand)!.DeclaringType == typeof(Action<string, object>)) told.Add((kind, argument));
        }

        return told;
    }

    internal static string Name(MethodBase method) => $"{method.Name}({string.Join(", ", method.GetParameters().Select(parameter => parameter.ParameterType.Name))})";

    /// <summary>.NET이 아는 명령들. 두 바이트인 것은 0xFE가 앞에 온다.</summary>
    static readonly Dictionary<int, OpCode> Operations = typeof(OpCodes).GetFields().Select(field => (OpCode)field.GetValue(null)!).ToDictionary(operation => operation.Value & 0xFFFF);

    /// <summary>본문의 명령을 차례대로: 자리, 명령, 4바이트까지의 인자(없으면 0).</summary>
    static IEnumerable<(int At, OpCode Operation, int Operand)> Read(byte[] code)
    {
        for (var at = 0; at < code.Length;)
        {
            var (start, operation) = (at, Operations[code[at] == 0xFE ? 0xFE00 | code[at + 1] : code[at]]);
            at += operation.Size;
            var length = LengthOf(operation) ?? 4 + 4 * BitConverter.ToInt32(code, at);
            yield return (start, operation, length switch { 1 => code[at], 2 => BitConverter.ToUInt16(code, at), 4 => BitConverter.ToInt32(code, at), _ => 0 });
            at += length;
        }
    }

    /// <summary>명령 뒤에 오는 인자의 바이트 수. switch는 갈래의 수에 따라 달라 null이다.</summary>
    static int? LengthOf(OpCode operation) => operation.OperandType switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => null,
        _ => 4,
    };

    static IEnumerable<(int At, OpCode Operation, int Operand)> Read(MethodBase method) => Read(method.GetMethodBody()!.GetILAsByteArray()!);

    /// <summary>본문이 부르는 메서드를 차례대로. 대리자로 만드는 것도 든다.</summary>
    static List<MethodBase> CalledBy(MethodBase method) =>
        [.. Read(method).Where(step => step.Operation.OperandType == OperandType.InlineMethod).Select(step => method.Module.ResolveMethod(step.Operand)!)];

    /// <summary>그 형식이 스스로 정의한 공개 메서드와 생성자. 속성은 읽고 정하는 메서드로 든다.</summary>
    static IEnumerable<MethodBase> Members(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        return [.. type.GetMethods(all), .. type.GetConstructors(all).Where(made => !made.IsStatic)];
    }

    /// <summary>공개 메서드와 생성자마다, 그것을 기본값 인자로 한 번 부르기만 하는 메서드 M0, M1, …을 담은 어셈블리. 돌리지 않고 본문만 본다.</summary>
    static (byte[] Image, List<MethodBase> Called) CallEach(IEnumerable<Type> types)
    {
        List<MethodBase> called = [.. types.SelectMany(Members).Where(method => !method.ContainsGenericParameters && !(method.IsStatic && method.IsAbstract) && !(method is ConstructorInfo && method.DeclaringType!.IsAbstract) && (method.CallingConvention & CallingConventions.VarArgs) == 0)];
        var built = new PersistedAssemblyBuilder(new AssemblyName("Each"), typeof(object).Assembly);
        var holder = built.DefineDynamicModule("Each").DefineType("Outside.Each", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
        foreach (var (index, method) in called.Index())
        {
            var code = holder.DefineMethod("M" + index, MethodAttributes.Public | MethodAttributes.Static, typeof(void), []).GetILGenerator();
            void Push(Type type)
            {
                if (type.IsPointer || type.IsFunctionPointer)
                {
                    code.Emit(OpCodes.Ldc_I4_0);
                    code.Emit(OpCodes.Conv_U);
                }
                else if (type.IsByRef) code.Emit(OpCodes.Ldloca, code.DeclareLocal(type.GetElementType()!));
                else if (type.IsValueType) code.Emit(OpCodes.Ldloc, code.DeclareLocal(type));
                else code.Emit(OpCodes.Ldnull);
            }

            var self = method.DeclaringType!;
            if (method is MethodInfo { IsStatic: false }) Push(self.IsValueType ? self.MakeByRefType() : self);
            foreach (var parameter in method.GetParameters()) Push(parameter.ParameterType);
            if (method is ConstructorInfo made) code.Emit(OpCodes.Newobj, made);
            else code.Emit(method.IsStatic || self.IsValueType ? OpCodes.Call : OpCodes.Callvirt, (MethodInfo)method);
            if (method is not MethodInfo { ReturnType: var returned } || returned != typeof(void)) code.Emit(OpCodes.Pop);
            code.Emit(OpCodes.Ret);
        }

        holder.CreateType();
        using var image = new MemoryStream();
        built.Save(image);
        return (image.ToArray(), called);
    }

    // ---- 3. 같은 답 ----

    static readonly Regex Port = new(@"\d{4,}");

    /// <summary>감싸도 인자, 돌려주는 값, 던지는 예외, 던지는 때, 남기는 것이 같다. Debug와 Release 빌드 모두에서 본다: 컴파일러가 내는 명령이 다르다.</summary>
    [TestMethod]
    [DynamicData(nameof(ShapeCalls))]
    public void Wrapped_call_does_the_same_as_the_call_itself(string shape, string told)
    {
        foreach (var pair in (Pair[])[Shaped.Value, ShapedForRelease.Value])
        {
            using Place here = Place.Take(), there = Place.Take();
            var answer = Text(pair.Plain.Call("Shapes", shape, here.Names), here);
            using var watch = new Watch(there);
            Assert.AreEqual(answer, Text(pair.Watched.Call("Shapes", shape, there.Names), there), "The answer differs.");
            Assert.AreEqual(here.Look(), there.Look(), "What is left on the disk differs.");
            Assert.AreEqual(told, Port.Replace(watch.Told, "N"));
        }
    }

    /// <summary>
    /// 다른 어셈블리의 메서드도 이름이 Open이면 연결을 여는 것일 수 있어 감싼다. 그런데 부르는 쪽의 참조에는 그것이 구조체의 것인지, 보호된 것인지 적혀 있지 않다. 정의를 읽어 가려야 하고, 잘못 감싸면 앱이 멈춘다.
    /// </summary>
    [TestMethod]
    public void Struct_and_protected_method_of_another_assembly_still_work()
    {
        var lent = Compile("Lent", """
            namespace Lent;

            public struct Door { int times; public int Open() => ++times; }
            public class Shop { protected virtual string Open() => "closed"; public string Start() => Open(); }
            """);
        var image = Compile("Borrower", """
            namespace Outside;

            using Lent;

            public static class Borrower
            {
                public static string Use()
                {
                    var door = new Door();
                    door.Open();
                    Func<int> again = door.Open;
                    var shop = new Mine();
                    return $"{door.Open()} {again()} {again()} {shop.Twice()} {shop.Start()}";
                }
            }

            public sealed class Mine : Shop
            {
                protected override string Open() => "not " + base.Open();
                public string Twice() => Open() + ", " + Open();
            }
            """, references: [MetadataReference.CreateFromImage(lent)]);
        using var place = Place.Take();
        File.WriteAllBytes(place.At("Lent.dll"), lent);
        var known = new Definitions([Path.GetDirectoryName(place.At("Lent.dll"))!, .. Definitions.Shared]);
        using var watch = new Watch();
        Assert.AreEqual("2 2 3 not closed, not closed not closed", new Loaded(DiskProbe.Wrap(image, definitions: known), name => name == "Lent" ? lent : null).Call("Borrower", "Use", []));
    }

    /// <summary>tail. 접두사가 붙은 호출도 알린다. C#은 내지 않지만 F#의 Release 빌드는 <c>let delete (file: FileInfo) = file.Delete()</c>처럼 가상 메서드를 마지막에 부르면 붙인다. 접두사 다음에는 ret가 와야 하므로, 감싼 뒤에도 그대로 돌아야 한다.</summary>
    [TestMethod]
    public void Call_with_a_tail_prefix_is_told_too()
    {
        var built = new PersistedAssemblyBuilder(new AssemblyName("Tail"), typeof(object).Assembly);
        var holder = built.DefineDynamicModule("Tail").DefineType("Outside.Tail", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
        var code = holder.DefineMethod("Delete", MethodAttributes.Public | MethodAttributes.Static, typeof(void), [typeof(FileInfo)]).GetILGenerator();
        code.Emit(OpCodes.Ldarg_0);
        code.Emit(OpCodes.Tailcall);
        code.Emit(OpCodes.Callvirt, typeof(FileInfo).GetMethod("Delete", [])!);
        code.Emit(OpCodes.Ret);
        holder.CreateType();
        using var image = new MemoryStream();
        built.Save(image);

        using var place = Place.Take();
        var stopped = new InvalidDataException("stopped");
        using var watch = new Watch(place, _ => throw stopped);
        var thrown = Record(() => new Loaded(DiskProbe.Wrap(image.ToArray(), definitions: Known)).Call("Tail", "Delete", [], new FileInfo(place.At("file"))));
        Assert.AreEqual(place.Fresh, place.Look(), "The file was deleted without being told.");
        Assert.AreSame(stopped, thrown);
        Assert.AreEqual("remove file", watch.Told);
    }

    /// <summary>던진 예외. 던지지 않았으면 null이다.</summary>
    static Exception? Record(Action act)
    {
        try
        {
            act();
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }

    // ---- 4. 신원 ----

    /// <summary>
    /// 감싸도 이름, 버전, 공개 키, MVID, 있던 형식과 멤버와 참조의 토큰이 같다. 결과는 MVID와 이름에 묶이고, 다른 어셈블리와 PDB는 토큰으로 가리킨다. 새로 생기는 것은 공개하지 않은 형식 하나뿐이다.
    /// </summary>
    [TestMethod]
    public void Wrapping_keeps_the_identity_and_every_token()
    {
        foreach (var pair in (Pair[])[Filed.Value, Called.Value, Shaped.Value])
        {
            using PEReader before = new(new MemoryStream(pair.Image)), after = new(new MemoryStream(pair.Wrapped));
            List<string> old = [.. Rows(before.GetMetadataReader())], now = [.. Rows(after.GetMetadataReader())];
            Assert.AreEqual("", string.Join("\n", old.Except(now)), "These rows are gone or changed.");
            Assert.AreEqual(old.Count, old.Distinct().Count());
            // 더해진 행은 모두 있던 것의 뒤에 있으므로 토큰이 겹치지 않는다. 형식은 하나만 는다.
            var added = now.Except(old).ToList();
            Assert.AreEqual("", string.Join("\n", added.Where(row => row.StartsWith("type", StringComparison.Ordinal)).Skip(1)));
            var made = pair.Watched.Assembly.GetTypes().Single(type => pair.Plain.Assembly.GetType(type.FullName!) is null);
            Assert.IsFalse(made.IsVisible, $"{made} is visible.");
            Assert.AreEqual(pair.Plain.Assembly.FullName, pair.Watched.Assembly.FullName);
            Assert.AreEqual(pair.Plain.Assembly.ManifestModule.ModuleVersionId, pair.Watched.Assembly.ManifestModule.ModuleVersionId);
            CollectionAssert.AreEqual(pair.Plain.Assembly.GetExportedTypes().Select(type => type.FullName).ToList(), pair.Watched.Assembly.GetExportedTypes().Select(type => type.FullName).ToList());
        }
    }

    /// <summary>본문은 호출 명령만 같은 자리에서 바뀐다: 길이, 지역 변수, 예외 처리의 범위가 같고, 바뀐 명령은 모두 새 형식의 메서드를 가리킨다.</summary>
    [TestMethod]
    public void Bodies_change_only_where_they_call_out()
    {
        foreach (var pair in (Pair[])[Filed.Value, Called.Value, Shaped.Value, ShapedForRelease.Value])
        {
            using PEReader before = new(new MemoryStream(pair.Image)), after = new(new MemoryStream(pair.Wrapped));
            var (old, now) = (before.GetMetadataReader(), after.GetMetadataReader());
            var changed = 0;
            foreach (var handle in old.MethodDefinitions.Where(method => old.GetMethodDefinition(method).RelativeVirtualAddress != 0))
            {
                var name = old.GetString(old.GetMethodDefinition(handle).Name);
                var (from, to) = (before.GetMethodBody(old.GetMethodDefinition(handle).RelativeVirtualAddress), after.GetMethodBody(now.GetMethodDefinition(handle).RelativeVirtualAddress));
                Assert.AreEqual((from.MaxStack, from.LocalVariablesInitialized, from.LocalSignature, string.Join(" ", from.ExceptionRegions.Select(Region))), (to.MaxStack, to.LocalVariablesInitialized, to.LocalSignature, string.Join(" ", to.ExceptionRegions.Select(Region))), name);
                byte[] code = from.GetILBytes()!, watched = to.GetILBytes()!;
                Assert.HasCount(code.Length, watched, name);
                var steps = Read(watched).ToDictionary(step => step.At);
                foreach (var (at, operation, operand) in Read(code))
                {
                    var length = operation.Size + (LengthOf(operation) ?? 0);
                    if (code.AsSpan(at, length).SequenceEqual(watched.AsSpan(at, length))) continue;
                    // 가상 메서드의 대리자를 만드는 두 명령(dup, ldvirtftn)은 nop과 ldftn이 된다. 형식 인자로 받은 것을 부르는 명령의 접두사(constrained.)도 nop이 된다.
                    if ((operation == OpCodes.Dup || operation == OpCodes.Constrained) && Enumerable.Range(at, length).All(byAt => steps.GetValueOrDefault(byAt).Operation == OpCodes.Nop && watched[byAt] == 0)) continue;
                    var (_, step, target) = steps[at];
                    Assert.IsTrue(step == OpCodes.Call || step == OpCodes.Ldftn, $"{name} at {at}: {operation} became {step}.");
                    Assert.AreEqual(0x06, target >>> 24);
                    Assert.IsGreaterThan(old.MethodDefinitions.Count, target & 0xFFFFFF, $"{name} at {at} calls an old method.");
                    changed++;
                }
            }

            Assert.IsGreaterThan(20, changed);
        }

        static string Region(ExceptionRegion region) => $"{region.Kind} {region.TryOffset} {region.TryLength} {region.HandlerOffset} {region.HandlerLength} {region.FilterOffset}";
    }

    /// <summary>표의 있던 행이 저마다 무엇인지: 토큰, 이름, 표시, 서명.</summary>
    static IEnumerable<string> Rows(MetadataReader reader)
    {
        string At(EntityHandle handle) => MetadataTokens.GetToken(handle).ToString("X8", CultureInfo.InvariantCulture);
        string Blob(BlobHandle handle) => Convert.ToHexString(reader.GetBlobBytes(handle));
        var name = reader.GetAssemblyDefinition();
        yield return $"assembly {reader.GetString(name.Name)} {name.Version} {reader.GetString(name.Culture)} {Blob(name.PublicKey)} {name.Flags} {reader.GetGuid(reader.GetModuleDefinition().Mvid)}";
        foreach (var handle in reader.TypeDefinitions)
        {
            var type = reader.GetTypeDefinition(handle);
            yield return $"type {At(handle)} {reader.GetString(type.Namespace)}.{reader.GetString(type.Name)} {type.Attributes} {At(type.BaseType)} {string.Join(",", type.GetMethods().Select(method => At(method)))} {string.Join(",", type.GetFields().Select(field => At(field)))}";
        }

        foreach (var handle in reader.MethodDefinitions)
        {
            var method = reader.GetMethodDefinition(handle);
            yield return $"method {At(handle)} {reader.GetString(method.Name)} {method.Attributes} {method.ImplAttributes} {method.RelativeVirtualAddress} {Blob(method.Signature)} {string.Join(",", method.GetParameters().Select(parameter => reader.GetString(reader.GetParameter(parameter).Name) + reader.GetParameter(parameter).Attributes))}";
        }

        foreach (var handle in reader.FieldDefinitions) yield return $"field {At(handle)} {reader.GetString(reader.GetFieldDefinition(handle).Name)} {reader.GetFieldDefinition(handle).Attributes} {Blob(reader.GetFieldDefinition(handle).Signature)}";
        foreach (var handle in reader.PropertyDefinitions) yield return $"property {At(handle)} {reader.GetString(reader.GetPropertyDefinition(handle).Name)} {At(reader.GetPropertyDefinition(handle).GetAccessors().Getter)}";
        foreach (var handle in reader.TypeReferences) yield return $"reference {At(handle)} {reader.GetString(reader.GetTypeReference(handle).Namespace)}.{reader.GetString(reader.GetTypeReference(handle).Name)} {At(reader.GetTypeReference(handle).ResolutionScope)}";
        foreach (var handle in reader.MemberReferences) yield return $"member {At(handle)} {reader.GetString(reader.GetMemberReference(handle).Name)} {At(reader.GetMemberReference(handle).Parent)} {Blob(reader.GetMemberReference(handle).Signature)}";
        foreach (var handle in reader.AssemblyReferences) yield return $"needs {At(handle)} {reader.GetAssemblyReference(handle).GetAssemblyName().FullName}";
        foreach (var handle in reader.CustomAttributes) yield return $"attribute {At(handle)} {At(reader.GetCustomAttribute(handle).Parent)} {At(reader.GetCustomAttribute(handle).Constructor)} {Blob(reader.GetCustomAttribute(handle).Value)}";
        for (var row = 1; row <= reader.GetTableRowCount(TableIndex.TypeSpec); row++) yield return $"specification {row} {Blob(reader.GetTypeSpecification(MetadataTokens.TypeSpecificationHandle(row)).Signature)}";
    }

    /// <summary>감쌀 호출이 없으면 받은 바이트 그대로다. 파일의 형식을 참조하기만 하거나 메모리에서만 쓰는 것도 그렇다.</summary>
    [TestMethod]
    [DataRow("public static class Pure { public static int Add(int a, int b) => a + b; }")]
    [DataRow("public static class Pure { public static string Name(string path) => System.IO.Path.GetFileName(path); public static void Fill(System.IO.MemoryStream made) => made.WriteByte(1); public static System.IO.FileInfo? None; }")]
    public void Image_with_nothing_to_watch_comes_back_as_it_was(string source)
    {
        var image = Compile("Pure", source);
        Assert.AreSame(image, DiskProbe.Wrap(image, definitions: Known));
        Assert.AreSame(image, DiskProbe.Wrap(image, web: true, definitions: Known));
        Assert.AreSame(image, DiskProbe.Quiet(image));
        Assert.AreSame(image, DiskProbe.Thaw(image));
    }

    /// <summary>같은 바이트에서는 늘 같은 바이트가 나온다. 언어 설정이 다르거나, 여럿을 함께 감싸거나, 정의를 새로 읽어도 그렇다.</summary>
    [TestMethod]
    public void Same_image_is_always_wrapped_the_same()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            // 터키어는 I와 i의 대소문자가 다르다.
            CultureInfo.CurrentCulture = new("tr-TR");
            CollectionAssert.AreEqual(Called.Value.Wrapped, DiskProbe.Wrap(Called.Value.Image, definitions: new([.. Definitions.Shared])));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        var images = new byte[8][];
        Parallel.For(0, images.Length, i => images[i] = DiskProbe.Wrap(Shaped.Value.Image, definitions: Known));
        foreach (var image in images) CollectionAssert.AreEqual(Shaped.Value.Wrapped, image);
    }

    /// <summary>본문을 읽는 데 쓰는 명령의 길이가 .NET이 아는 것과 같다. 하나라도 틀리면 그 뒤의 바이트를 명령으로 잘못 읽는다.</summary>
    [TestMethod]
    public void Length_of_every_operation_is_known()
    {
        var wrong = Operations.Where(operation => LengthOf(operation.Value) is { } length && operation.Value.OpCodeType != OpCodeType.Nternal && length != DiskProbe.OperandSize(operation.Key))
            .Select(operation => $"{operation.Value}: {LengthOf(operation.Value)}, not {DiskProbe.OperandSize(operation.Key)}");
        Assert.AreEqual("", string.Join("\n", wrong));
    }

    // ---- 5. 아직 아무도 듣지 않을 때 ----

    /// <summary>엔진이 지켜보기 전이면 막을 수 있는 쪽이 없다. 바꾸는 호출은 스스로 막고, 무엇을 막았는지 적어 둔다. 보기만 하는 호출은 그대로 돈다.</summary>
    [TestMethod]
    [DynamicData(nameof(FileCalls))]
    public void File_call_before_anyone_listens_changes_nothing(string call, string told)
    {
        using var place = Place.Take("there");
        using var watch = Watch.Nobody();
        object? answer = null;
        var thrown = Record(() => answer = Filed.Value.Watched.Call("Files", call, place.Names));
        Assert.AreEqual(place.Fresh, place.Look(), "The call changed the disk.");
        if (!told.Split(", ").Any(text => text.Split(' ')[0] is "own" or "open" or "remove" or "into" or "make"))
        {
            Assert.IsNull(thrown);
            Assert.IsNull(Watch.Missed);
            Assert.AreEqual(Original(call).Answer, Text(answer, place));
            return;
        }

        Assert.IsInstanceOfType<InvalidOperationException>(thrown);
        StringAssert.EndsWith(Watch.Missed as string, " before Proofmark was ready", StringComparison.Ordinal);
    }

    /// <summary>다른 프로그램, 소켓, 이름을 다루는 호출도 스스로 막는다. 적어 둔 것은 어느 호출인지 말한다.</summary>
    [TestMethod]
    [DynamicData(nameof(OutsideCalls))]
    public void Outside_call_before_anyone_listens_is_stopped(string call, string told)
    {
        using var watch = Watch.Nobody();
        var thrown = Record(() => Called.Value.Watched.Call("Calls", call, []));
        Assert.IsInstanceOfType<InvalidOperationException>(thrown, told);
        StringAssert.Contains(thrown.Message, "Proofmark stopped a call that a stub run must not make", StringComparison.Ordinal);
        StringAssert.EndsWith(Watch.Missed as string, " before Proofmark was ready", StringComparison.Ordinal);
    }

    // ---- 데이터베이스의 드라이버 ----

    /// <summary>csproj의 PackageDownload가 내려받아 둔 패키지 안의 파일.</summary>
    static string OfPackage(string file) => Path.Combine(Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } given ? given : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages"), file);

    /// <summary>제품이 하듯, 드라이버의 어셈블리를 저마다 맡은 일로 감싼다.</summary>
    static readonly Dictionary<string, (string File, DriverPart Part)> Drivers = new()
    {
        ["Microsoft.Data.Sqlite"] = ("microsoft.data.sqlite.core/11.0.1/lib/net10.0/Microsoft.Data.Sqlite.dll", DriverPart.Sqlite),
        ["SQLitePCLRaw.core"] = ("sqlitepclraw.core/3.0.5/lib/net8.0/SQLitePCLRaw.core.dll", DriverPart.None),
        ["SQLitePCLRaw.batteries_v2"] = ("sqlitepclraw.config.e_sqlite3/3.0.5/lib/net8.0/SQLitePCLRaw.batteries_v2.dll", DriverPart.None),
        ["SQLitePCLRaw.provider.e_sqlite3"] = ("sqlitepclraw.provider.e_sqlite3/3.0.5/lib/net8.0/SQLitePCLRaw.provider.e_sqlite3.dll", DriverPart.SqliteNative),
        ["Npgsql"] = ("npgsql/9.0.3/lib/net8.0/Npgsql.dll", DriverPart.Postgres),
    };

    static readonly Lazy<Loaded> Shop = new(() => new(DiskProbe.Wrap(Compile("Shop", """
        namespace Outside;

        using Microsoft.Data.Sqlite;
        using Npgsql;

        public sealed class Shop(string file, string folder, string packed, string free)
        {
            public string Sell()
            {
                using var connection = new SqliteConnection($"Data Source={free};Pooling=False");
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "create table sales (id integer); insert into sales values (1), (2); select count(*) from sales";
                return $"{command.ExecuteScalar()} sales in {connection.DataSource}";
            }

            public void OpenWithoutDriver() => SQLitePCL.raw.sqlite3_open(free, out _);

            public void Order()
            {
                using var connection = new NpgsqlConnection("Host=unit.invalid;Port=9;Database=shop;Username=tests;Password=tests;Pooling=False");
                connection.Open();
            }
        }
        """, references: Drivers.Values.Select(driver => MetadataReference.CreateFromFile(OfPackage(driver.File)))), definitions: Known), Driver));

    static byte[]? Driver(string name) => Drivers.TryGetValue(name, out var driver) ? DiskProbe.Wrap(File.ReadAllBytes(OfPackage(driver.File)), driver.Part, definitions: Known) : null;

    /// <summary>SQLite의 파일은 네이티브가 열어 .NET의 파일 호출로는 보이지 않는다. 그래서 드라이버가 네이티브를 부르기 직전에 여는 방법과 파일을 알리고, 보낸 곳의 파일을 연다.</summary>
    [TestMethod]
    public void Sqlite_driver_tells_the_file_and_opens_the_one_it_is_sent_to()
    {
        using Place here = Place.Take(), there = Place.Take("there");
        using var watch = new Watch(here, sent: there);
        StringAssert.StartsWith((string)Shop.Value.Call("Shop", "Sell", here.Names)!, "2 sales in ", StringComparison.Ordinal);
        // 처음 쓸 때에는 드라이버가 네이티브를 고르느라 리플렉션을 부른다. 그 알림은 앞에 온다.
        StringAssert.EndsWith(watch.Told, "connection Microsoft.Data.Sqlite.SqliteConnection, sqlite-flags 6, sqlite-open free, sqlite-opened SQLitePCL.sqlite3", StringComparison.Ordinal);
        Assert.AreEqual(here.Fresh, here.Look(), "The call reached the place it was sent away from.");
        Assert.IsTrue(File.Exists(there.At("free")));
    }

    /// <summary>모르는 코드가 드라이버를 거치지 않고 SQLite의 파일을 열면 막는다.</summary>
    [TestMethod]
    public void Sqlite_file_opened_without_the_driver_is_stopped()
    {
        var stopped = new InvalidDataException("stopped");
        using var place = Place.Take();
        using var watch = new Watch(place, _ => throw stopped);
        Assert.AreSame(stopped, Assert.Throws<Exception>(() => Shop.Value.Call("Shop", "OpenWithoutDriver", place.Names)));
        Assert.AreEqual("block:open SQLite without Microsoft.Data.Sqlite", watch.Told);
        Assert.AreEqual(place.Fresh, place.Look());
    }

    /// <summary>PostgreSQL의 드라이버는 이름을 풀거나 소켓을 잇기 전에 접속을 알린다. 이을 소켓, 서버에 알릴 데이터베이스의 이름, 보낼 SQL을 넘기는 자리도 모두 찾는다.</summary>
    [TestMethod]
    public void Postgres_driver_tells_the_connection_before_it_connects()
    {
        var driver = new Loaded(Driver("Npgsql")!).Assembly;
        AssertCompiles(driver, 4);
        var kinds = driver.GetTypes().Single(type => type.Name == Holder).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly).SelectMany(Notices).Select(told => told.Kind).Where(kind => kind.StartsWith(ResultFormat.Postgres, StringComparison.Ordinal));
        Assert.AreEqual("postgres-connector postgres-name postgres-open postgres-socket postgres-sql", string.Join(" ", kinds.Distinct().Order(StringComparer.Ordinal)));

        var stopped = new InvalidDataException("stopped");
        using var place = Place.Take();
        using var watch = new Watch(heard: text => { if (text.StartsWith(ResultFormat.PostgresOpen, StringComparison.Ordinal)) throw stopped; });
        Assert.AreSame(stopped, Assert.Throws<Exception>(() => Shop.Value.Call("Shop", "Order", place.Names)));
        Assert.AreEqual("connection Npgsql.NpgsqlConnection, postgres-open Npgsql.NpgsqlConnection", watch.Told);
    }

    /// <summary>그 자리들을 하나라도 찾지 못하면 모르는 판이다. 보통 어셈블리처럼 감싸, 소켓을 잇는 자리에서 막는다.</summary>
    [TestMethod]
    public void Postgres_driver_that_is_not_known_is_wrapped_like_any_other() =>
        CollectionAssert.AreEqual(Called.Value.Wrapped, DiskProbe.Wrap(Called.Value.Image, DriverPart.Postgres, definitions: Known));

    // ---- 6. 미리 컴파일된 이미지 ----

    /// <summary>ASP.NET Core의 공유 프레임워크. 이 컴퓨터에 없으면 건너뛴다.</summary>
    static string Web()
    {
        if (Definitions.Web is null) Assert.Inconclusive("Microsoft.AspNetCore.App is not installed next to this .NET.");
        return Definitions.Web;
    }

    static byte[]? OfWeb(string name) => Path.Combine(Definitions.Web!, name + ".dll") is var file && File.Exists(file) ? File.ReadAllBytes(file) : null;

    static IEnumerable<MetadataReference> WebReferences => Directory.EnumerateFiles(Web(), "Microsoft.*.dll").Select(file => MetadataReference.CreateFromFile(file));

    /// <summary>
    /// 공유 프레임워크의 DLL에는 미리 컴파일된 기계어가 있다. IL을 바꾸면 그 기계어는 낡은 것이라 버려야 하고, 그래도 신원은 같고 불러와서 돌아야 한다. ASP.NET Core가 스스로 바깥에 닿는 여섯과 파일을 읽는 하나를 본다.
    /// </summary>
    [TestMethod]
    [DataRow("Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets")]
    [DataRow("Microsoft.AspNetCore.Server.Kestrel.Transport.NamedPipes")]
    [DataRow("Microsoft.AspNetCore.Server.Kestrel.Transport.Quic")]
    [DataRow("Microsoft.AspNetCore.Server.HttpSys")]
    [DataRow("Microsoft.AspNetCore.DataProtection")]
    [DataRow("Microsoft.Extensions.Logging.EventLog")]
    [DataRow("Microsoft.Extensions.FileProviders.Physical")]
    public void Image_compiled_ahead_of_time_still_loads_and_compiles(string name)
    {
        var file = Path.Combine(Web(), name + ".dll");
        if (!File.Exists(file)) Assert.Inconclusive(name + " is not a part of Microsoft.AspNetCore.App here.");
        var image = File.ReadAllBytes(file);
        using (var before = new PEReader(new MemoryStream(image))) Assert.AreNotEqual(0, before.PEHeaders.CorHeader!.ManagedNativeHeaderDirectory.Size, "This image is not compiled ahead of time.");
        var loaded = new Loaded(DiskProbe.Wrap(image, definitions: Known), OfWeb).Assembly;
        Assert.AreEqual(AssemblyName.GetAssemblyName(file).FullName, loaded.FullName);
        AssertCompiles(loaded, 1);
    }

    /// <summary>감싼 서버가 정말 듣고 답한다. 안에서 여는 소켓도 알린다.</summary>
    [TestMethod]
    public void Server_compiled_ahead_of_time_still_answers()
    {
        const string transport = "Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets";
        var server = Compile("Server", """
            namespace Outside;

            using System.Buffers;
            using System.IO.Pipelines;
            using System.Net;
            using System.Net.Sockets;
            using System.Text;
            using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
            using Microsoft.Extensions.Logging.Abstractions;
            using Microsoft.Extensions.Options;

            public static class Server
            {
                public static async Task<string> Answer()
                {
                    var made = new SocketTransportFactory(Options.Create(new SocketTransportOptions()), NullLoggerFactory.Instance);
                    await using var listener = await made.BindAsync(new IPEndPoint(IPAddress.Loopback, 0));
                    using var client = new TcpClient();
                    await client.ConnectAsync((IPEndPoint)listener.EndPoint);
                    await using var accepted = (await listener.AcceptAsync())!;
                    await client.GetStream().WriteAsync("hello"u8.ToArray());
                    var read = await accepted.Transport.Input.ReadAtLeastAsync(5);
                    var text = Encoding.UTF8.GetString(read.Buffer.ToArray());
                    accepted.Transport.Input.AdvanceTo(read.Buffer.End);
                    return text;
                }
            }
            """, references: WebReferences);
        var watched = new Loaded(server, name => name == transport ? DiskProbe.Wrap(OfWeb(name)!, definitions: Known) : OfWeb(name));
        using var watch = new Watch();
        Assert.AreEqual("hello", watched.Call("Server", "Answer", []));
        StringAssert.StartsWith(watch.Told, "server System.Net.Sockets.Socket, host 127.0.0.1:0, block:listen on a socket", StringComparison.Ordinal);
    }

    /// <summary>공유 프레임워크 안에서 파일을 여는 것은 보이지 않는다. 그래서 웹 앱이 ASP.NET Core에 넘기는 경로를 알리고(unseen), 다른 곳으로 바꿀 수 있다. 웹 앱이 아니면 알리지 않는다.</summary>
    [TestMethod]
    public void Folder_handed_to_a_web_framework_is_told_and_can_be_sent_elsewhere()
    {
        var image = Compile("Pages", """
            namespace Outside;

            using System.IO;
            using Microsoft.Extensions.FileProviders;

            public sealed class Pages(string file, string folder, string packed, string free)
            {
                public string Read()
                {
                    using var files = new PhysicalFileProvider(folder);
                    using var read = new StreamReader(files.GetFileInfo("inner").CreateReadStream());
                    return read.ReadToEnd();
                }
            }
            """, references: WebReferences);
        using Place here = Place.Take(), there = Place.Take("there");
        using (var watch = new Watch(here, sent: there))
        {
            Assert.AreEqual("inner there", new Loaded(DiskProbe.Wrap(image, web: true, definitions: Known), OfWeb).Call("Pages", "Read", here.Names));
            StringAssert.StartsWith(watch.Told, "unseen folder", StringComparison.Ordinal);
        }

        using (var watch = new Watch(here, sent: there))
        {
            Assert.AreEqual("inner here", new Loaded(DiskProbe.Wrap(image, definitions: Known), OfWeb).Call("Pages", "Read", here.Names));
            Assert.IsFalse(watch.Told.Contains("unseen", StringComparison.Ordinal), watch.Told);
        }
    }

    /// <summary>웹 앱의 사본에 둘 것: 감싼 서버의 파일들과, .NET이 공유 프레임워크의 것보다 그것을 먼저 고르게 하는 deps.json. 앱이 적은 것은 그대로다.</summary>
    [TestMethod]
    public void Web_app_gets_its_own_watched_server()
    {
        Web();
        using var place = Place.Take();
        File.WriteAllText(place.At("Shop.deps.json"), Deps(("Shop/1.0.0", "project", ["Shop.dll"]), ("Dapper/2.1.66", "package", ["lib/net8.0/Dapper.dll"])));
        var files = WebServer.Of(new(Path.GetDirectoryName(place.At("file"))!, "Shop", "", "", "", "", [], ImmutableDictionary<string, string>.Empty, [], 0));

        var deps = files.Single(file => file.Name == "Shop.deps.json");
        var (before, after) = (JsonNode.Parse(File.ReadAllBytes(place.At("Shop.deps.json")))!, JsonNode.Parse(deps.Image)!);
        var target = after["targets"]!.AsObject().Single().Value!.AsObject();
        var added = target.Single(library => before["targets"]!.AsObject().Single().Value![library.Key] is null);
        Assert.AreEqual("reference", (string?)after["libraries"]![added.Key]!["type"]);
        foreach (var (name, from, image) in files.Where(file => file != deps))
        {
            Assert.AreEqual(Path.Combine(Web(), name), from);
            Assert.AreEqual(1, new Loaded(image, OfWeb).Assembly.GetTypes().Count(type => type.Name == Holder), name + " is not watched.");
            // 어셈블리의 판이 같으면 파일의 판이 높은 것을 고른다.
            var listed = added.Value!["runtime"]![name]!; // glossary-ignore: deps.json의 키
            Assert.AreEqual(AssemblyName.GetAssemblyName(from).Version, Version.Parse((string)listed["assemblyVersion"]!));
            Assert.IsGreaterThan(Version.Parse(FileVersionInfo.GetVersionInfo(from).FileVersion!.Split(' ', '+', '-')[0]), Version.Parse((string)listed["fileVersion"]!));
        }

        Assert.IsGreaterThanOrEqualTo(4, files.Count);
        target.Remove(added.Key);
        after["libraries"]!.AsObject().Remove(added.Key);
        Assert.AreEqual(before.ToJsonString(), after.ToJsonString());
    }

    /// <summary>관리되지 않는 기계어가 섞인 어셈블리(C++/CLI)는 IL을 바꿔도 막을 수 없으므로 감싸지 않고 거절한다.</summary>
    [TestMethod]
    public void Image_with_native_code_inside_is_refused()
    {
        byte[] mixed = [.. Filed.Value.Image];
        using (var image = new PEReader(new MemoryStream(mixed)))
        {
            // CLI 머리의 표시는 16번째 바이트부터다(II.25.3.3).
            var at = image.PEHeaders.CorHeaderStartOffset + 16;
            Assert.IsTrue(((CorFlags)mixed[at]).HasFlag(CorFlags.ILOnly));
            mixed[at] = (byte)(mixed[at] & ~(int)CorFlags.ILOnly);
        }

        StringAssert.Contains(Assert.Throws<InvalidOperationException>(() => DiskProbe.Wrap(mixed, definitions: Known)).Message, "native code", StringComparison.Ordinal);
    }

    // ---- 7. 읽기 전용 정적 필드, 이벤트 로그, 테스트 도구 ----

    /// <summary>
    /// 정적 필드의 읽기 전용 표시만 사라진다: 상수, 인스턴스 필드, 이미지에 든 자료를 가리키는 필드, 나머지 바이트는 그대로다. 표시가 있으면 JIT가 값을 굳혀, 나중에 되돌린 값을 코드가 보지 못한다.
    /// </summary>
    [TestMethod]
    public void Thaw_lets_only_readonly_statics_change()
    {
        var image = Compile("Frozen", """
            namespace Outside;

            public static class Frozen
            {
                public const int Constant = 5;
                public static readonly int Number = Constant + Environment.ProcessorCount * 0;
                public static readonly string Name = new('a', 1);
                public static int Free = 1;
                static readonly byte[] Bytes = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17];
                public static string Read() => $"{Number} {Name} {Free} {Constant} {Bytes[16]}";
            }

            public sealed class Kept { public readonly int Number = 6; }
            """);
        var thawed = DiskProbe.Thaw(image);

        using PEReader before = new(new MemoryStream(image)), after = new(new MemoryStream(thawed));
        var (old, now) = (before.GetMetadataReader(), after.GetMetadataReader());
        var changed = 0;
        foreach (var handle in old.FieldDefinitions)
        {
            var (was, name) = (old.GetFieldDefinition(handle).Attributes, old.GetString(old.GetFieldDefinition(handle).Name));
            var isThawed = was.HasFlag(FieldAttributes.Static | FieldAttributes.InitOnly) && !was.HasFlag(FieldAttributes.HasFieldRVA);
            Assert.AreEqual(isThawed ? was & ~FieldAttributes.InitOnly : was, now.GetFieldDefinition(handle).Attributes, name);
            if (isThawed) changed++;
        }

        Assert.AreEqual(3, changed);
        Assert.AreEqual(changed, image.Zip(thawed).Count(pair => pair.First != pair.Second), "Something else changed.");

        var frozen = new Loaded(thawed).Assembly.GetType("Outside.Frozen")!;
        string Read() => (string)frozen.GetMethod("Read")!.Invoke(null, null)!;
        Assert.AreEqual("5 a 1 5 17", Read());
        frozen.GetField("Number")!.SetValue(null, 8);
        frozen.GetField("Name")!.SetValue(null, "b");
        Assert.AreEqual("8 b 1 5 17", Read());
    }

    /// <summary>Windows 이벤트 로그에 적는 기록기는 어느 수준도 켜지지 않았다고 답한다. 그래서 틀린 코드의 오류가 사용자의 로그에 쌓이지 않는다.</summary>
    [TestMethod]
    public void Quiet_turns_the_event_log_writer_off()
    {
        const string name = "Microsoft.Extensions.Logging.EventLog";
        Web();
        var image = OfWeb(name);
        if (image is null) Assert.Inconclusive(name + " is not a part of Microsoft.AspNetCore.App here.");
        var logger = new Loaded(DiskProbe.Quiet(DiskProbe.Wrap(image, definitions: Known)), OfWeb).Assembly.GetTypes().Single(type => type.Name == "EventLogLogger");
        // 설정이 없는 채로 만든 것이라, 바꾸지 않은 기록기였으면 묻는 것만으로 던진다.
        var made = RuntimeHelpers.GetUninitializedObject(logger);
        var asked = logger.GetMethod("IsEnabled")!;
        foreach (var level in Enum.GetValues(asked.GetParameters()[0].ParameterType)) Assert.IsFalse((bool)asked.Invoke(made, [level])!, $"{level} is on.");
    }

    /// <summary>XML 안에 적힌 다른 파일을 읽을 수 있는 어셈블리를 안다.</summary>
    [TestMethod]
    [DataRow("public static class Reader { public static object Make() => new System.Xml.XmlUrlResolver(); }", true)]
    [DataRow("public static class Reader { public static object Make() => new System.Xml.XmlDocument(); }", false)]
    public void Assembly_that_follows_links_in_xml_is_known(string source, bool follows) => Assert.AreEqual(follows, DiskProbe.ResolvesXml(Compile("Reader", source)));

    /// <summary>테스트 도구에서는 프로세스를 끝내는 것만 본다. 다른 일로 알리고(leave), 도구가 제 일로 여는 파일과 소켓은 건드리지 않는다.</summary>
    [TestMethod]
    public void Test_tool_is_watched_only_where_it_ends_the_process()
    {
        var tool = new Loaded(DiskProbe.Wrap(Called.Value.Image, DriverPart.Tool));
        foreach (var method in Called.Value.Plain.Assembly.GetType("Outside.Calls")!.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Where(method => method.GetMethodBody() is not null))
        {
            var watched = tool.Assembly.GetType("Outside.Calls")!.GetMethod(method.Name)!.GetMethodBody()!.GetILAsByteArray()!;
            Assert.AreEqual(method.Name is not ("Exit" or "FailFast" or "FailFastWithError"), watched.AsSpan().SequenceEqual(method.GetMethodBody()!.GetILAsByteArray()), method.Name);
        }

        var stopped = new InvalidDataException("stopped");
        using var watch = new Watch(heard: _ => throw stopped);
        Assert.AreSame(stopped, Assert.Throws<Exception>(() => tool.Call("Calls", "Exit", [])));
        Assert.AreEqual("leave", watch.Told);
        Assert.AreSame(Filed.Value.Image, DiskProbe.Wrap(Filed.Value.Image, DriverPart.Tool), "This one never ends the process.");
    }

    /// <summary>무엇이 테스트 도구인지는 파일의 이름이 아니라 그것을 실은 패키지로 안다. 도구가 아니면 감싸므로, 사용자의 코드를 도구로 잘못 알면 막지 못한다.</summary>
    [TestMethod]
    public void Test_tool_is_known_by_its_package_not_by_its_name()
    {
        using var place = Place.Take();
        var folder = Path.GetDirectoryName(place.At("file"))!;
        File.WriteAllText(place.At("Shop.Tests.deps.json"), Deps(
            ("Shop.Tests/1.0.0", "project", ["Shop.Tests.dll"]),
            ("Proofmark/0.1.0", "project", ["Proofmark.dll"]),
            ("MSTest.TestFramework/4.5.3", "package", ["lib/net9.0/MSTest.TestFramework.dll", "lib/net9.0/Shared.dll"]),
            ("mstest.testadapter/4.5.3", "package", []),
            ("Microsoft.Testing.Platform/2.5.3", "package", ["lib/net9.0/Microsoft.Testing.Platform.dll"]),
            ("Microsoft.Testing.Platform.Mine/1.0.0", "package", ["lib/net9.0/Microsoft.Testing.Platform.Mine.dll"]),
            ("NUnit/4.0.0", "project", ["nunit.framework.dll"]),
            ("xunit.abstractions/2.0.3.0", "reference", ["xunit.abstractions.dll"]),
            ("Mine/1.0.0", "package", ["lib/net9.0/Mine.dll", "lib/net9.0/Shared.dll"]),
            ("Microsoft.Data.Sqlite.Core/11.0.0", "package", ["lib/net8.0/Microsoft.Data.Sqlite.dll"]),
            ("SQLitePCLRaw.provider.e_sqlite3/3.0.2", "package", ["runtimes/win/lib/net8.0/SQLitePCLRaw.provider.e_sqlite3.dll"]),
            ("Npgsql/10.0.1", "package", ["lib/net10.0/Npgsql.dll"]),
            ("Npgsql.Mine/1.0.0", "package", ["lib/net10.0/Npgsql.Mine.dll"])));

        var (tools, drivers) = TestTools.In(folder, "Shop.Tests");
        Assert.AreEqual("Microsoft.Testing.Platform.dll MSTest.TestAdapter.dll MSTest.TestFramework.dll MSTest.TestFramework.Extensions.dll MSTestAdapter.PlatformServices.dll Proofmark.dll", string.Join(" ", tools.Order(StringComparer.OrdinalIgnoreCase)));
        Assert.AreEqual($"Microsoft.Data.Sqlite.dll Sqlite, Npgsql.dll Postgres, {Path.Combine("runtimes", "win", "lib", "net8.0", "SQLitePCLRaw.provider.e_sqlite3.dll")} SqliteNative",
            string.Join(", ", drivers.OrderBy(driver => driver.Key, StringComparer.OrdinalIgnoreCase).Select(driver => $"{driver.Key} {driver.Value}")));
    }

    /// <summary>무엇이 도구인지 알 수 없으면 짐작하지 않고, 무엇이 있어야 하는지 말한다.</summary>
    [TestMethod]
    [DataRow(null, "no .deps.json file")]
    [DataRow("{", "could not read it")]
    [DataRow("{}", "could not read it")]
    public void App_without_a_readable_deps_file_is_refused(string? content, string said)
    {
        using var place = Place.Take();
        if (content is not null) File.WriteAllText(place.At("Shop.deps.json"), content);
        var thrown = Assert.Throws<InvalidOperationException>(() => TestTools.In(Path.GetDirectoryName(place.At("file"))!, "Shop"));
        StringAssert.Contains(thrown.Message, said, StringComparison.Ordinal);
    }

    /// <summary>빌드가 쓰는 것과 같은 모양의 deps.json. lib의 것은 어느 환경에서나 쓰는 파일이고, runtimes의 것은 그 환경에서만 쓴다.</summary>
    static string Deps(params IEnumerable<(string Library, string Type, string[] Files)> libraries)
    {
        JsonObject target = [], types = [];
        foreach (var (library, type, files) in libraries)
        {
            JsonObject Listed(bool perPlatform) => new(files.Where(file => file.StartsWith("runtimes/", StringComparison.Ordinal) == perPlatform).Select(file => KeyValuePair.Create(file, (JsonNode?)new JsonObject())));
            target[library] = new JsonObject { ["runtime"] = Listed(false), ["runtimeTargets"] = Listed(true) }; // glossary-ignore: deps.json의 키
            types[library] = new JsonObject { ["type"] = type, ["serviceable"] = type == "package", ["sha512"] = "" };
        }

        return new JsonObject { ["targets"] = new JsonObject { [".NETCoreApp,Version=v11.0"] = target }, ["libraries"] = types }.ToJsonString();
    }
}
