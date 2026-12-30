using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Resources;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.CodeAnalysis;

namespace Proofmark.Tests;

/// <summary>
/// #226: 틀린 코드를 돌리는 실행이 컴퓨터를 바꾸지 않게 막는 쪽(<see cref="OutsideGuard"/>, <see cref="StubShadow"/>, <see cref="DiskTrace"/>, <see cref="StubAllowed"/>). 이 코드는 시작할 때 환경 변수를 한 번 읽고,
/// AppContext에 제 대리자를 두고, 던져서 막을 수 없으면 제 프로세스를 끝낸다. 모두 프로세스의 것이라 새 로드 문맥으로는 가를 수 없으므로, 작은 프로그램을 자식 프로세스로 띄워 그 안에서 본다. 프로그램은 CLI가 감싼
/// 코드가 하는 대로 부르기 전에 알리고, 경로를 바꾸고, 부른다(무엇을 어떤 차례로 알리는지는 CLI의 DiskProbeTests가 본다).
/// </summary>
[TestClass]
public sealed partial class OutsideGuardTests
{
    /// <summary>자식 프로그램. 어셈블리의 이름이 이 시험과 같아 엔진의 internal을 쓴다. 할 일이 줄마다 하나인 파일을 받아, 줄마다 답과 그동안 적힌 것을 말한다.</summary>
    const string Program = """
        namespace Outside;

        using System.Collections.Generic;
        using System.IO;
        using System.IO.Compression;
        using System.Linq;
        using System.Net;
        using System.Net.Http;
        using System.Net.Sockets;
        using System.Reflection;
        using System.Resources;
        using System.Runtime.InteropServices;
        using System.Text;
        using System.Text.Json;
        using System.Threading;
        using System.Xml;
        using System.Xml.Linq;

        // 감싼 코드가 하는 일: 부르기 전에 알리고, 보낸 곳으로 바꾸고, 부른다. 변수가 없으면 받는 쪽이 없어 부르기만 한다.
        static class Wrapped
        {
            public static void Tell(string kind, object? value = null) => (AppContext.GetData("Proofmark.Disk") as Action<string, object?>)?.Invoke(kind, value);
            public static T Sent<T>(T value) where T : class => AppContext.GetData("Proofmark.Path") is Func<object?, object?> path ? (T)path(value)! : value;

            public static void Write(string path, string text) { Tell("own", path); File.WriteAllText(Sent(path), text); }
            public static void Append(string path, string text) { Tell("open", path); File.AppendAllText(Sent(path), text); }
            public static FileStream Open(string path, FileMode mode, FileAccess access) { Tell("mode", mode); Tell("mode", access); Tell("open", path); return new(Sent(path), mode, access); }
            public static void SetTime(string path, DateTime time) { Tell("own", path); File.SetLastWriteTimeUtc(Sent(path), time); }
            public static DateTime GetTime(string path) { Tell("see", path); return File.GetLastWriteTimeUtc(Sent(path)); }
            public static string Read(string path) { Tell("see", path); return File.ReadAllText(Sent(path)); }
            public static bool Exists(string path) { Tell("see", path); return Path.Exists(Sent(path)); }
            public static bool FileExists(string path) { Tell("see", path); return File.Exists(Sent(path)); }
            public static bool Exists(FileInfo file) { Tell("see", file); return Sent(file).Exists; }
            public static (bool Exists, long Length, DateTime Time) Measure(FileInfo file) { Tell("see", file); var sent = Sent(file); return (sent.Exists, sent.Length, sent.LastWriteTimeUtc); }
            public static void Delete(string path) { Tell("remove", path); File.Delete(Sent(path)); }
            public static void Delete(FileInfo file) { Tell("remove", file); Sent(file).Delete(); }
            public static void Move(string from, string to) { Tell("remove", from); Tell("see", from); Tell("own", to); File.Move(Sent(from), Sent(to), overwrite: true); }
            public static void Copy(string from, string to) { Tell("see", from); Tell("own", to); File.Copy(Sent(from), Sent(to), overwrite: true); }
            // 새 이름에 쓰면 가리키는 파일이 바뀐다. 그 파일도 쓰려고 여는 것으로 알린다.
            public static void Link(string link, string file) { Tell("own", link); Tell("open", file); File.CreateHardLink(Sent(link), Sent(file)); }
            public static void LinkTo(string link, string file) { Tell("link", link); File.CreateSymbolicLink(Sent(link), file); }
            public static void LinkToFolder(string link, string folder) { Tell("link", link); Directory.CreateSymbolicLink(Sent(link), folder); }
            public static void Make(string folder) { Tell("make", folder); Directory.CreateDirectory(Sent(folder)); }
            public static void DeleteFolder(string folder) { Tell("remove", folder); Directory.Delete(Sent(folder), recursive: true); }
            public static void MoveFolder(string from, string to) { Tell("remove", from); Tell("own", to); Directory.Move(Sent(from), Sent(to)); }
            public static string List(string folder) { Tell("list", folder); return "[" + string.Join(" ", Directory.EnumerateFileSystemEntries(Sent(folder)).Select(Path.GetFileName).Order(StringComparer.Ordinal)) + "]"; }
            public static void Unzip(string packed, string folder)
            {
                Tell("into", folder);
                Tell("any", packed);
                ZipFile.ExtractToDirectory(Sent(packed), Sent(folder), overwriteFiles: true);
                Tell("filled");
            }

            // 글에 적힌 파일과 문화권마다의 자원 파일은 .NET이 나중에 스스로 연다. 그래서 여는 객체를 엔진이 준 것으로 바꾼다.
            static T Opener<T>(string change, T made) where T : class => AppContext.GetData(change) is Func<object?, object?> other ? (T)other(made)! : made;
            public static XmlReader ReadXml(string text) => XmlReader.Create(new StringReader(text), new() { DtdProcessing = DtdProcessing.Parse, XmlResolver = Opener<XmlResolver>("Proofmark.Resolver", new XmlUrlResolver()) });
            public static ResourceManager Resources(string name, string folder) { Tell("see", folder); return Opener("Proofmark.Full", ResourceManager.CreateFileBasedResourceManager(name, Sent(folder), null)); }

            public static TcpListener Listen(IPAddress address, int port)
            {
                TcpListener listener = new(address, port);
                Tell("server", listener);
                Tell("host", listener);
                Tell("block:listen on a socket");
                listener.Start();
                Tell("listens");
                return listener;
            }

            public static Socket ListenRaw(IPAddress address)
            {
                Socket socket = new(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                IPEndPoint at = new(address, 0);
                Tell("server", socket);
                Tell("host", at);
                Tell("block:listen on a socket");
                socket.Bind(at);
                Tell("server", socket);
                Tell("host", socket);
                Tell("block:listen on a socket");
                socket.Listen();
                return socket;
            }

            public static TcpClient Connect(string host, int port)
            {
                Tell("host", host);
                Tell("port", port);
                Tell("block:connect a socket");
                TcpClient client = new();
                client.Connect(host, port);
                return client;
            }

            public static TcpClient Connect(IPEndPoint to)
            {
                Tell("host", to);
                Tell("block:connect a socket");
                TcpClient client = new(to.AddressFamily);
                client.Connect(to);
                return client;
            }
        }

        // 일마다 제 폴더를 쓴다. 그 안에는 "real"이라고 적힌 file이 있거나, 아무것도 없다. 본 것을 글자로 돌려준다.
        sealed class Works(string root, string folder, string link)
        {
            readonly string file = Path.Combine(folder, "file"), other = Path.Combine(folder, "other"), packed = Path.Combine(root, "packed");

            public string Read() => Wrapped.Read(file);
            public string OpenToRead() { using var opened = Wrapped.Open(file, FileMode.Open, FileAccess.Read); Wrapped.Tell("see", opened); using var read = new StreamReader(opened); return read.ReadToEnd(); }
            public string Exists() => $"{Wrapped.Exists(file)}";
            public string List() => Wrapped.List(folder);

            public string Overwrite() { Wrapped.Write(file, "mine"); return Wrapped.Read(file); }
            public string Append() { Wrapped.Append(file, "+mine"); return Wrapped.Read(file); }
            public string OpenToWrite() { using (var opened = Wrapped.Open(file, FileMode.OpenOrCreate, FileAccess.Write)) opened.Write("mi"u8); return Wrapped.Read(file); }
            public string SetTime() { Wrapped.SetTime(file, new(1999, 1, 1, 0, 0, 0, DateTimeKind.Utc)); return $"{Wrapped.GetTime(file).Year}"; }
            public string Delete() { Wrapped.Delete(file); return $"{Wrapped.Exists(file)} {Wrapped.List(folder)}"; }
            public string DeleteInfo() { Wrapped.Delete(new FileInfo(file)); return $"{Wrapped.Exists(file)} {Wrapped.List(folder)}"; }
            public string Move() { Wrapped.Move(file, other); return $"{Wrapped.Read(other)} {Wrapped.List(folder)}"; }
            public string MoveOver() { Wrapped.Write(other, "mine"); Wrapped.Move(other, file); return $"{Wrapped.Read(file)} {Wrapped.List(folder)}"; }
            public string Copy() { Wrapped.Copy(file, other); return $"{Wrapped.Read(other)} {Wrapped.List(folder)}"; }
            public string CopyOver() { Wrapped.Write(other, "mine"); Wrapped.Copy(other, file); return Wrapped.Read(file); }
            public string HardLink() { Wrapped.Link(other, file); Wrapped.Write(other, "mine"); return $"{Wrapped.Read(file)} {Wrapped.List(folder)}"; }

            public string New()
            {
                Wrapped.Write(other, "one");
                Wrapped.Append(other, "+two");
                var read = Wrapped.Read(other);
                Wrapped.Write(other, "three");
                Wrapped.Move(other, other + "-moved");
                return $"{read} {Wrapped.Read(other + "-moved")} {Wrapped.Exists(other)}";
            }

            public string NewFolder()
            {
                Wrapped.Make(Path.Combine(other, "deep"));
                Wrapped.Write(Path.Combine(other, "deep", "leaf"), "mine");
                Wrapped.MoveFolder(Path.Combine(other, "deep"), Path.Combine(other, "moved"));
                var read = Wrapped.Read(Path.Combine(other, "moved", "leaf"));
                Wrapped.Write(Path.Combine(other, "moved", "leaf"), "again");
                Wrapped.DeleteFolder(Path.Combine(other, "moved"));
                return $"{read} {Wrapped.List(other)}";
            }

            public string DeleteFolder() { Wrapped.DeleteFolder(folder); return $"{Wrapped.Exists(folder)}"; }
            public string DeleteFolderBySlash() { Wrapped.DeleteFolder(folder + Path.DirectorySeparatorChar); return $"{Wrapped.Exists(folder)}"; }
            public string MoveFolder() { Wrapped.MoveFolder(folder, folder + "-moved"); return $"{Wrapped.Exists(folder)} {Wrapped.List(folder + "-moved")}"; }
            public string Unzip() { Wrapped.Unzip(packed, other); var read = Wrapped.Read(Path.Combine(other, "one")); Wrapped.DeleteFolder(other); return $"{read} {Wrapped.Exists(other)}"; }
            public string UnzipOver() { Wrapped.Unzip(packed, folder); return $"{Wrapped.Read(Path.Combine(folder, "one"))} {Wrapped.List(folder)}"; }

            // 같은 파일을 다른 말로 부른다. 한쪽으로 쓴 것이 다른 쪽에서 보여야 한다.
            string By(string way)
            {
                Wrapped.Write(way, "mine");
                var read = Wrapped.Read(file);
                Wrapped.Append(file, "+mine");
                return $"{read} {Wrapped.Read(way)}";
            }

            public string ByDots() => By(Path.Combine(folder, "none", "..", ".", "..", Path.GetFileName(folder), "file"));
            public string ByRelativePath() => By(Path.GetRelativePath(Environment.CurrentDirectory, file));
            public string ByLinkedFolder() => By(Path.Combine(link, "file"));

            // 이 실행이 제 임시 폴더에 만든 기호 링크를 지나 본다. 바로 볼 때와 같아야 한다.
            string LinkTo(string target) { var made = Path.Combine(root, "temporary", Guid.NewGuid().ToString("N")); Wrapped.LinkTo(made, target); return made; }
            string LinkToFolder() { var made = Path.Combine(root, "temporary", Guid.NewGuid().ToString("N")); Wrapped.LinkToFolder(made, folder); return made; }
            public string LinkRead() => Wrapped.Read(LinkTo(file));
            public string LinkOpenToRead() { using var opened = Wrapped.Open(LinkTo(file), FileMode.Open, FileAccess.Read); Wrapped.Tell("see", opened); using var read = new StreamReader(opened); return read.ReadToEnd(); }
            public string LinkList() => Wrapped.List(LinkToFolder());
            public string LinkReadInside() => Wrapped.Read(Path.Combine(LinkToFolder(), "file"));
            public string LinkReadTwice() => Wrapped.Read(LinkTo(LinkTo(file)));
            public string LinkReadByRelativePath() => Wrapped.Read(LinkTo(Path.GetRelativePath(Path.Combine(root, "temporary"), file)));
            public string LinkOverwrite() { Wrapped.Write(file, "mine"); return Wrapped.Read(LinkTo(file)); }
            // 폴더에 file과 함께 있던 링크 자신을 찾는다. file을 가리킨다.
            string Here => Path.Combine(folder, "link");
            public string LinkHere() => $"{Wrapped.FileExists(Here)}";
            public string LinkHereByPath() => $"{Wrapped.Exists(Here)}";
            public string LinkHereByInfo() => $"{Wrapped.Exists(new FileInfo(Here))}";
            // 명령보다 먼저 있던 링크.
            public string LinkReadOld() => Wrapped.Read(link + "-file");

            // 있는지(File.Exists), 길이, 시각은 링크 자신의 것이다. 가리키는 것이 없어도 같으므로, 이것을 묻는 것은 남은 것을 본 것이 아니다.
            public string LinkItself()
            {
                // 파일의 시각은 시계보다 조금 뒤진다.
                var before = DateTime.UtcNow.AddMilliseconds(-20);
                var made = LinkTo(file);
                var (exists, length, time) = Wrapped.Measure(new(made));
                return $"{Wrapped.FileExists(made)} {exists} {length == (OperatingSystem.IsWindows() ? 0 : Encoding.UTF8.GetByteCount(file))} {time >= before}";
            }

            public string ByCase() => By(OperatingSystem.IsLinux() ? Path.Combine(folder, "FILE") : file.ToUpperInvariant());
            public string ByTrailingDots() => By(file + ". .");
            public string ByLongPrefix() => By(@"\\?\" + file);
            public string ByShortName() { var name = new StringBuilder(1024); GetShortPathNameW(folder, name, name.Capacity); return By(Path.Combine(name.ToString(), "file")); }

            [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern uint GetShortPathNameW(string path, StringBuilder name, int size);
        }

        // 폴더의 종류로는 말할 수 없는 일. old는 전부터 있던 폴더이고, "real"이라고 적힌 kept가 있다.
        sealed class Extras(string root)
        {
            readonly string old = Path.Combine(root, "old"), own = Path.Combine(root, "temporary");

            // .NET이 이름을 짓는 것은 만든 뒤에 알린다.
            public string MadeFile() { var made = Path.GetTempFileName(); Wrapped.Tell("made", made); Wrapped.Write(made, "mine"); var read = Wrapped.Read(made); Wrapped.Delete(made); return $"{read} {Wrapped.Exists(made)}"; }

            public string MadeFolder()
            {
                var made = Directory.CreateTempSubdirectory().FullName;
                Wrapped.Tell("made", made);
                Wrapped.Write(Path.Combine(made, "leaf"), "mine");
                var read = $"{Wrapped.Read(Path.Combine(made, "leaf"))} {Wrapped.List(made)}";
                Wrapped.DeleteFolder(made);
                return $"{read} {Wrapped.Exists(made)}";
            }

            // 감싸지 않은 코드(프레임워크, 네이티브 라이브러리)가 만든 것.
            public string AppendToUnseen() { var file = Path.Combine(own, "append"); File.WriteAllText(file, "real"); Wrapped.Append(file, "+mine"); return Wrapped.Read(file); }
            public string DeleteUnseen() { var file = Path.Combine(own, "delete"); File.WriteAllText(file, "real"); Wrapped.Delete(file); return $"{Wrapped.Exists(file)}"; }
            public string DeleteFolderWithUnseen() => DeleteFolderWithUnseen(own);
            public string DeleteFolderWithUnseenOutside() => DeleteFolderWithUnseen(old);

            static string DeleteFolderWithUnseen(string at)
            {
                var folder = Path.Combine(at, "holder");
                Wrapped.Make(folder);
                File.WriteAllText(Path.Combine(folder, "alien"), "real");
                Wrapped.DeleteFolder(folder);
                return $"{Wrapped.Exists(folder)}";
            }

            // 제 임시 폴더에 스스로 만든 링크가 바깥을 가리킨다.
            string Link(string name) { var link = Path.Combine(own, name); Wrapped.Tell("own", link); FolderCopy.Link(Wrapped.Sent(link), old); return link; }
            public string WriteThroughOwnLink() { Wrapped.Write(Path.Combine(Link("write"), "kept"), "mine"); return "went on"; }
            public string DeleteThroughOwnLink() { Wrapped.Delete(Path.Combine(Link("delete-through"), "kept")); return "went on"; }
            public string DeleteOwnLink() { var link = Link("link"); Wrapped.DeleteFolder(link); return $"{Wrapped.Exists(link)} {Wrapped.Read(Path.Combine(old, "kept"))}"; }

            public string DeleteFolderWithLink()
            {
                var folder = Path.Combine(own, "holds-link");
                Wrapped.Make(folder);
                Link(Path.Combine("holds-link", "link"));
                Wrapped.DeleteFolder(folder);
                return $"{Wrapped.Exists(folder)} {Wrapped.Read(Path.Combine(old, "kept"))}";
            }

            // 감싸지 않은 프레임워크에 폴더를 통째로 넘긴다. 그것이 거기서 볼 것을 모두 적는다.
            public string HandFolder()
            {
                var folder = Path.Combine(root, "handed");
                Wrapped.Write(Path.Combine(folder, "db"), "mine");
                Wrapped.Tell("unseen", folder);
                var given = Wrapped.Sent(folder);
                return string.Join(" ", Directory.EnumerateFiles(given, "*", SearchOption.AllDirectories).Select(file => $"{Path.GetRelativePath(given, file).Replace('\\', '/')}={File.ReadAllText(file)}").Order(StringComparer.Ordinal));
            }

            // 넘긴 폴더의 링크를 거쳐도 원본의 규칙을 따른다.
            public string WriteInHandedFolder()
            {
                var folder = Path.Combine(root, "handed");
                Wrapped.Write(Path.Combine(folder, "db"), "mine");
                Wrapped.Tell("unseen", folder);
                Wrapped.Write(Path.Combine(Wrapped.Sent(folder), "deep", "leaf"), "mine");
                return "went on";
            }

            // 감싸지 않은 코드가, 보낸 것의 원본을 읽는다.
            public string ReadUnseen() { var file = Path.Combine(root, "written", "db"); Wrapped.Exists(file); return File.ReadAllText(file); }

            // 진짜 코드가 쓴 파일을 .NET이 스스로 연다. 하나는 이 글에 적힌 DTD이고, 하나는 폴더와 이름의 앞부분만 넘긴 자원이다.
            public string ReadDtd() { using var read = Wrapped.ReadXml($"<!DOCTYPE a SYSTEM '{new Uri(Path.Combine(root, "written", "words.dtd")).AbsoluteUri}'><a>&word;</a>"); return XElement.Load(read).Value; }
            public string ReadResources() => Wrapped.Resources("words", Path.Combine(root, "written")).GetString("word", System.Globalization.CultureInfo.InvariantCulture)!;

            public string Message()
            {
                try
                {
                    Wrapped.Write(Path.Combine(old, "kept"), "mine");
                    return "went on";
                }
                catch (InvalidOperationException error)
                {
                    return error.Message;
                }
            }
        }

        // 이 컴퓨터 안에서만 잇는다. 막지 못해도 바깥에는 닿지 않게, 먼 곳은 알리기만 한다. 이쪽의 서버는 "mine", 다른 프로그램의 서버는 "other"라고 답한다.
        sealed class Net(string root, int others, int free)
        {
            public string OwnByAddress() { using var own = Serving(IPAddress.Loopback); return Ask(Wrapped.Connect((IPEndPoint)own.LocalEndpoint)); }
            public string OwnByText() { using var own = Serving(IPAddress.Loopback); return Ask(Wrapped.Connect("127.0.0.1", PortOf(own))); }
            public string OwnByName() { using var own = Serving(IPAddress.Loopback); return Ask(Wrapped.Connect("localhost", PortOf(own))); }
            public string OwnByHttp() { using var own = Serving(IPAddress.Loopback); return Get("localhost", PortOf(own)); }
            public string OwnThatWaits() { using var own = Serving(IPAddress.Loopback, waits: true); return Ask(Wrapped.Connect("127.0.0.1", PortOf(own))); }
            public string OwnOfSixByName() { using var own = Serving(IPAddress.IPv6Loopback); return Ask(Wrapped.Connect("localhost", PortOf(own))); }

            public string OwnSocket()
            {
                using var own = Wrapped.ListenRaw(IPAddress.Loopback);
                Serve(() => new TcpClient { Client = own.AcceptAsync().GetAwaiter().GetResult() });
                return Ask(Wrapped.Connect((IPEndPoint)own.LocalEndPoint!));
            }

            public string OthersByAddress() => Ask(Wrapped.Connect(new IPEndPoint(IPAddress.Loopback, others)));
            public string OthersByText() => Ask(Wrapped.Connect("127.0.0.1", others));
            public string OthersByName() => Ask(Wrapped.Connect("localhost", others));
            public string OthersByHttp() => Get("localhost", others);

            public string ClosedAndTakenByOthers()
            {
                while (true)
                {
                    IPEndPoint at;
                    using (var own = Serving(IPAddress.Loopback)) at = (IPEndPoint)own.LocalEndpoint;
                    if (IsTaken(at)) return Ask(Wrapped.Connect(at));
                }
            }

            // 포트의 번호는 같아도 주소가 다르면 다른 서버다.
            public string SamePortOfOthers()
            {
                while (true)
                {
                    using var own = Serving(IPAddress.Loopback);
                    IPEndPoint at = new(IPAddress.IPv6Loopback, PortOf(own));
                    if (IsTaken(at)) return Ask(Wrapped.Connect(at));
                }
            }

            public string FixedPort()
            {
                using var own = Wrapped.Listen(IPAddress.Loopback, free);
                Serve(() => own.AcceptTcpClientAsync().GetAwaiter().GetResult());
                return Ask(Wrapped.Connect("127.0.0.1", free));
            }

            // 알리지 않은 것: 감싸지 않은 프레임워크가 스스로 하는 일.
            public string UnseenConnect() { TcpClient client = new(AddressFamily.InterNetwork); client.Connect(IPAddress.Loopback, others); return Ask(client); }

            public string UnseenAccept()
            {
                using TcpListener own = new(IPAddress.Loopback, free);
                own.Start();
                var one = own.AcceptTcpClientAsync();
                using TcpClient client = new(AddressFamily.InterNetwork);
                client.Connect(IPAddress.Loopback, free);
                one.GetAwaiter().GetResult().Dispose();
                return "went on";
            }

            public string UnseenLoad() => Assembly.LoadFrom(Path.Combine(root, "outside", "Stranger.dll")).GetName().Name!;

            // 드라이버가 서버에 잇는다고 알리고 스스로 잇는다.
            public string DriverConnect() { Wrapped.Tell("postgres-socket", new IPEndPoint(IPAddress.Loopback, others)); return UnseenConnect(); }

            static int PortOf(TcpListener own) => ((IPEndPoint)own.LocalEndpoint).Port;

            // 시험이 다른 프로그램이 되어 그 포트를 듣는다. 그새 다른 것이 얻었으면 거짓이다.
            static bool IsTaken(IPEndPoint at)
            {
                Console.WriteLine($"take\t{at.Address}\t{at.Port}");
                return Console.ReadLine() == "taken";
            }

            static TcpListener Serving(IPAddress address, bool waits = false)
            {
                var own = Wrapped.Listen(address, 0);
                Serve(() =>
                {
                    if (!waits) return own.AcceptTcpClientAsync().GetAwaiter().GetResult();
                    Wrapped.Tell("accepts", own);
                    return own.AcceptTcpClient();
                });
                return own;
            }

            static void Serve(Func<TcpClient> accept) => new Thread(() =>
            {
                try
                {
                    while (true)
                    {
                        using var one = accept();
                        using StreamReader asked = new(one.GetStream(), leaveOpen: true);
                        while (asked.ReadLine() is { Length: > 0 }) { }
                        one.GetStream().Write("HTTP/1.1 200 OK\r\nContent-Length: 4\r\nConnection: close\r\n\r\nmine"u8);
                    }
                }
                catch (Exception error) when (error is SocketException or IOException or ObjectDisposedException or InvalidOperationException)
                {
                }
            }) { IsBackground = true }.Start();

            static string Ask(TcpClient client)
            {
                using (client)
                {
                    client.GetStream().Write("GET / HTTP/1.1\r\n\r\n"u8);
                    return new StreamReader(client.GetStream()).ReadToEnd().Split('\n')[^1];
                }
            }

            static string Get(string host, int port) { using HttpClient client = new(new SocketsHttpHandler { UseProxy = false }); return client.GetStringAsync($"http://{host}:{port}/").GetAwaiter().GetResult(); }
        }

        // PostgreSQL이 아닌 데이터베이스의 연결.
        sealed class OtherConnection(string source) : Npgsql.Connection(source);

        static class Program
        {
            static int Main(string[] args)
            {
                // 생성된 모듈 초기화가 하는 일.
                StubRun.Prepare();
                Console.WriteLine($"watched\t{AppContext.GetData("Proofmark.Disk") is not null} {AppContext.GetData("Proofmark.Path") is not null}\t");
                Net net = new(args[0], int.Parse(args[1]), int.Parse(args[2]));
                Extras extras = new(args[0]);
                var lines = File.ReadAllLines(Path.Combine(args[0], "lines"));
                for (var i = 0; i < lines.Length; i++)
                {
                    var (answer, seen) = lines[i].Split(' ', 2) switch
                    {
                        ["work", var work] => Again(() => Work(args[0], work.Split(' ')[0], work.Split(' ')[1])),
                        ["net", var name] => Again(() => Named(net, name)),
                        ["do", var name] => Again(() => Named(extras, name)),
                        ["folder", var index] => Again(() => WriteIn(JsonSerializer.Deserialize<string>(File.ReadAllLines(Path.Combine(args[0], "folders"))[int.Parse(index)])!)),
                        [_, var told] => Again(() => Tell(told)),
                        _ => ("", ""),
                    };
                    Console.WriteLine($"{i}\t{JsonEncodedText.Encode(answer)}\t{JsonEncodedText.Encode(seen)}");
                }

                return 0;
            }

            static string WriteIn(string folder) { Wrapped.Write(Path.Combine(folder, "file"), "mine"); return "went on"; }

            static string Named(object one, string method) => (string)one.GetType().GetMethod(method)!.Invoke(one, BindingFlags.DoNotWrapExceptions, null, null, null)!;

            // 보낸 것의 자리가 도중에 바뀌면 그 실행은 버리고 처음부터 다시 한다(엔진의 Judgement).
            static (string Answer, string Seen) Again(Func<string> work)
            {
                for (var shifts = 0; ; shifts++)
                {
                    StubRun.ForgetUnowned();
                    string answer;
                    try
                    {
                        answer = work();
                    }
                    catch (Exception error)
                    {
                        answer = StubBlockedException.In(error) is { } stopped ? $"stopped: {stopped.What}{(stopped.Place is null ? "" : " [" + stopped.Place + "]")}" : error.GetType().Name;
                    }

                    var seen = StubRun.Unowned.Traces;
                    if (shifts == StubShadow.MostShifts || !StubShadow.TakeShift()) return (answer, seen.Leftover is { } left ? "left " + left : seen.Withheld is { } withheld ? "withheld " + withheld : "");
                    StubShadow.Renew();
                }
            }

            static string Work(string root, string kind, string work)
            {
                var folder = Path.GetFullPath(Path.Combine(root, kind, work));
                // 제 임시 폴더의 것은 스스로 만든다.
                if (kind == "temporary") { Wrapped.Make(folder); Wrapped.Write(Path.Combine(folder, "file"), "real"); if (work.StartsWith("LinkHere", StringComparison.Ordinal)) Wrapped.LinkTo(Path.Combine(folder, "link"), "file"); }
                // 진짜 코드가 폴더도 만들었으면, 이 코드도 폴더부터 만든다.
                if (kind is "born" or "left") Wrapped.Make(folder);
                return Named(new Works(root, folder, Path.Combine(root, "links", kind.Replace('/', '-'))), work);
            }

            // "하는 일=값 | 하는 일=값". 다 알리고 나서, 마지막 값을 다른 것으로 바꾸는지도 본다.
            static string Tell(string told)
            {
                object? last = null;
                foreach (var one in told.Split(" | "))
                {
                    var (kind, value) = one.Split('=', 2) is [var name, var text] ? (name, Value(text)) : (one, null);
                    if (kind == "dynamic") OutsideGuard.Call(((MemberInfo)value!).DeclaringType!, ((MemberInfo)value).Name, constructs: false);
                    else Wrapped.Tell(kind, value);
                    last = value;
                }

                var (was, sent) = last switch { string path => (path, Wrapped.Sent(path)), FileInfo file => (file.FullName, Wrapped.Sent(file).FullName), _ => ("", "") };
                return sent == was ? "went on" : "went to " + sent;
            }

            // 앞의 두 글자가 형식이다.
            static object? Value(string text) => (text[..2], text[2..]) switch
            {
                ("s:", var value) => value,
                ("f:", var value) => new FileInfo(value),
                ("i:", var value) => int.Parse(value),
                ("p:", var value) => IPEndPoint.Parse(value),
                ("a:", var value) => IPAddress.Parse(value),
                ("v:", var value) => Enum.Parse<EnvironmentVariableTarget>(value),
                ("b:", _) => new byte[1],
                ("q:", "THIS") => System.Diagnostics.Process.GetCurrentProcess(),
                ("q:", "NONE") => new System.Diagnostics.Process(),
                ("q:", var value) => System.Diagnostics.Process.GetProcessById(int.Parse(value)),
                ("t:", "THIS") => System.Diagnostics.Process.GetCurrentProcess().Threads[0],
                ("t:", var value) => System.Diagnostics.Process.GetProcessById(int.Parse(value)).Threads[0],
                ("k:", var value) => new System.Security.Cryptography.CspParameters { KeyContainerName = value },
                ("c:", var value) => new Npgsql.NpgsqlConnection(value),
                ("o:", var value) => new OtherConnection(value),
                ("m:", var value) => new[] { typeof(object), typeof(System.Diagnostics.Process), typeof(Dns), typeof(Socket), typeof(Program) }.Select(known => known.Assembly.GetType(value[..value.LastIndexOf('.')])).First(type => type is not null)!
                    .GetMember(value[(value.LastIndexOf('.') + 1)..], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance)[0],
                _ => throw new InvalidOperationException(text),
            };

            [DllImport("proofmark-no-such-library")] static extern void Touch();
        }
        """;

    /// <summary>이름만 같은 드라이버. 엔진은 형식의 이름과 어셈블리의 이름으로 알아본다.</summary>
    const string Driver = """
        namespace Npgsql;

        using System.Data;
        using System.Data.Common;

        public abstract class Connection(string source) : DbConnection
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

        public sealed class NpgsqlConnection(string source) : Connection(source);
        """;

    static readonly Lazy<(byte[] Program, byte[] Driver, byte[] Stranger)> Images = new(static () =>
    {
        var driver = Sample.Compilation([("/repo/Driver.cs", Driver)], "Npgsql");
        var program = Sample.Compilation([("/repo/Program.cs", Program)], "Proofmark.Tests", [driver.ToMetadataReference()]);
        return (Emit(program.WithOptions(program.Options.WithOutputKind(OutputKind.ConsoleApplication))), Emit(driver), Emit(Sample.Compilation([("/repo/Stranger.cs", "public class Stranger;")], "Stranger")));

        static byte[] Emit(Compilation compiled)
        {
            using var image = new MemoryStream();
            var emitted = compiled.Emit(image);
            Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
            return image.ToArray();
        }
    });

    const string Missing = nameof(FileNotFoundException), Folders = ResultFormat.StubFolders + "=", Hosts = ResultFormat.StubHosts + "=";
    const string Change = "change @/file [" + Folders + "@]", Remove = "delete or move @/file [" + Folders + "@]", RemoveFolder = "delete or move @ [" + Folders + "old]";

    /// <summary>폴더 하나에서 하는 일. <see cref="Program"/>의 Works에 같은 이름의 메서드가 있다.</summary>
    /// <param name="Full">폴더에 "real"이라고 적힌 file이 있을 때의 답.</param>
    /// <param name="Blank">폴더가 비어 있을 때의 답.</param>
    /// <param name="Stop">전부터 있던 폴더에서 하려다 막히는 일(@는 폴더)과, 허락하려면 적을 속성. 있던 것을 바꾸지 않으면 null이다.</param>
    sealed record Work(string Name, string Full, string Blank, string? Stop = null);

    static readonly Work[] Works =
    [
        new("Read", "real", Missing),
        new("OpenToRead", "real", Missing),
        new("Exists", "True", "False"),
        new("List", "[file]", "[]"),
        new("Overwrite", "mine", "mine", Change),
        new("Append", "real+mine", "+mine", Change),
        new("OpenToWrite", "mial", "mi", Change),
        new("SetTime", "1999", Missing, Change),
        new("Delete", "False []", "False []", Remove),
        new("DeleteInfo", "False []", "False []", Remove),
        new("Move", "real [other]", Missing, Remove),
        new("MoveOver", "mine [file]", "mine [file]", Change),
        new("Copy", "real [file other]", Missing),
        new("CopyOver", "mine", "mine", Change),
        new("HardLink", "mine [file other]", Missing, Change),
        new("New", "one+two three False", "one+two three False"),
        new("NewFolder", "mine []", "mine []"),
        new("DeleteFolder", "False", "False", RemoveFolder),
        new("DeleteFolderBySlash", "False", "False", RemoveFolder),
        new("MoveFolder", "False [file]", "False []", RemoveFolder),
        new("Unzip", "packed False", "packed False"),
        new("UnzipOver", "packed [file one]", "packed [one]", "write many files into @, which holds @/file [" + Folders + "@]"),
        new("ByDots", "mine mine+mine", "mine mine+mine", Change),
        new("ByRelativePath", "mine mine+mine", "mine mine+mine", Change),
        new("ByLinkedFolder", "mine mine+mine", "mine mine+mine", Change),
        new("LinkRead", "real", Missing),
        new("LinkOpenToRead", "real", Missing),
        new("LinkList", "[file]", "[]"),
        new("LinkReadInside", "real", Missing),
        new("LinkReadTwice", "real", Missing),
        new("LinkReadByRelativePath", "real", Missing),
        new("LinkOverwrite", "mine", "mine", Change),
        new("LinkReadOld", "real", Missing),
        new("LinkItself", "True True True True", "True True True True"),
        new("LinkHere", "True", "False"),
        new("LinkHereByPath", "True", "False"),
        new("LinkHereByInfo", "True", "False"),
        // Linux에서는 다른 파일이다.
        OperatingSystem.IsLinux() ? new("ByCase", "real mine", Missing, Change) : new("ByCase", "mine mine+mine", "mine mine+mine", Change),
        .. OperatingSystem.IsWindows() ? (Work[])[
            new("ByTrailingDots", "mine mine+mine", "mine mine+mine", Change),
            new("ByLongPrefix", "mine mine+mine", "mine mine+mine", Change),
            new("ByShortName", "mine mine+mine", "mine mine+mine", Change)] : [],
    ];

    static readonly string[] All = [.. Works.Select(static work => work.Name)], Some = ["Read", "Exists", "List", "Overwrite", "Append", "Delete", "Move", "DeleteFolder", "UnzipOver", .. LinkWorks];

    /// <summary>기호 링크를 지나 보거나 링크를 찾는 일.</summary>
    static IEnumerable<string> LinkWorks => Works.Select(static work => work.Name).Where(static name => name.StartsWith("Link", StringComparison.Ordinal));

    /// <summary>폴더에 이미 있던 링크를 찾는 일. 그 폴더에는 file을 만든 쪽이 만든 link가 있다.</summary>
    static string[] LinksHere => ["LinkHere", "LinkHereByPath", "LinkHereByInfo"];

    /// <summary>
    /// 폴더의 종류와 거기서 하는 일. 일마다 제 폴더가 있다. copy는 이 실행의 사본 안, temporary는 이 실행의 임시 폴더 안, old는 이 명령 전부터 있던 것, written은 전부터 있던 폴더에 진짜 코드가 file을 쓴 것, born은 폴더까지 진짜
    /// 코드가 만든 것, changed는 전부터 있던 file을 진짜 코드가 고친 것, left는 앞 명령의 틀린 코드가 남긴 것, allowed는 테스트 프로젝트가 허락한 폴더 안이다. full과 blank는 변수 없이 도는 보통 실행의 것이다.
    /// </summary>
    static readonly Dictionary<string, string[]> Kinds = new()
    {
        ["copy"] = All, ["temporary"] = All, ["old"] = All, ["written"] = All, ["born"] = All, ["full"] = All, ["blank"] = All, ["left"] = Some,
        // 링크가 든 폴더는 CLI가 사본을 만들지 않는다.
        ["allowed"] = [.. All.Except(LinksHere)], ["allowed/written"] = [.. Some.Except(LinksHere)],
        // 폴더는 옛것이고 file만 바뀌었다. 폴더째 하는 일은 old와 같다.
        ["changed"] = ["Read", "OpenToRead", "Exists", "Overwrite", "Append", "OpenToWrite", "SetTime", "CopyOver", .. LinkWorks.Except(["LinkList", .. LinksHere])],
    };

    /// <summary>다른 프로그램의 서버. 이으면 "other"라고 답하고, 몇 번 이었는지 센다.</summary>
    sealed class Server : IDisposable
    {
        readonly TcpListener listener;
        int count;

        public Server(IPAddress address, int port = 0)
        {
            listener = new(address, port);
            listener.Start();
            new Thread(Serve) { IsBackground = true }.Start();
        }

        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public int Count => Volatile.Read(ref count);

        public void Dispose() => listener.Dispose();

        void Serve()
        {
            while (Accept() is { } one)
            {
                using (one)
                {
                    Interlocked.Increment(ref count);
                    try
                    {
                        using StreamReader asked = new(one.GetStream(), leaveOpen: true);
                        while (asked.ReadLine() is { Length: > 0 }) { }
                        one.GetStream().Write("HTTP/1.1 200 OK\r\nContent-Length: 5\r\nConnection: close\r\n\r\nother"u8);
                    }
                    catch (IOException)
                    {
                        // 이은 쪽이 먼저 끊었다.
                    }
                }
            }
        }

        TcpClient? Accept()
        {
            try
            {
                return listener.AcceptTcpClient();
            }
            catch (Exception error) when (error is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// 자식 프로세스 하나와, 그것이 만나는 폴더들과 서버. 시각은 고치지 않고 차례로 만들어 가른다: Linux에서는 생긴 시각을 정할 수 없다. 글자 속의 "@"는 이 세계의 폴더, "%"는 그것을 URI로 적은 것, OTHERS는 다른 프로그램의 서버의
    /// 포트, FREE는 아무도 듣지 않는 포트, HELD와 SHARED는 다른 프로세스가 이 사용자의 것으로 쥔 이름과 모두의 것으로 쥔 이름, NEW는 아무도 쓰지 않는 이름, HERE는 이 컴퓨터의 이름, TESTER는 이 시험의 프로세스다.
    /// </summary>
    sealed partial class World
    {
        static readonly EnumerationOptions Deep = new() { RecurseSubdirectories = true, AttributesToSkip = 0 };

        readonly Dictionary<string, (string Answer, string Seen)> answers = [with(StringComparer.Ordinal)];
        readonly string[] kinds;
        readonly Server others = new(IPAddress.Loopback);
        readonly List<Server> taken = [];
        readonly int free;
        readonly string name = "proofmark-outside-guard-" + Guid.NewGuid().ToString("N");

        /// <param name="kinds">폴더의 종류.</param>
        /// <param name="lines">그 밖에 할 일.</param>
        /// <param name="isStub">틀린 코드를 돌리는 실행인가. 아니면 변수를 하나도 주지 않는다.</param>
        /// <param name="hosts">허락한 서버들.</param>
        /// <param name="hides">보낸 것의 원본을 아무도 읽지 못하게 하는가.</param>
        /// <param name="isBroken">허락한 폴더를 베껴 둔 것이 없는가.</param>
        public World(string[] kinds, IEnumerable<string> lines, bool isStub = true, string hosts = "", bool hides = false, bool isBroken = false)
        {
            this.kinds = kinds;
            Root = FolderCopy.Real(Directory.CreateTempSubdirectory("proofmark-outside-guard-").FullName);
            foreach (var folder in (string[])["copy", "original", "outside", "temporary", "sent", "links", "old", "written", "allowed", "handed/deep"]) Directory.CreateDirectory(At(folder));
            var (program, driver, stranger) = Images.Value;
            File.WriteAllBytes(At("copy/Proofmark.Tests.dll"), program);
            File.WriteAllBytes(At("copy/Npgsql.dll"), driver);
            File.Copy(typeof(Prop).Assembly.Location, At("copy/Proofmark.dll"));
            File.WriteAllText(At("copy/Proofmark.Tests.runtimeconfig.json"), "{\"runtimeOptions\":{\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"" + Environment.Version.ToString(3) + "\"}}}");
            File.WriteAllBytes(At("outside/Stranger.dll"), stranger);
            using (var packed = ZipFile.Open(At("packed"), ZipArchiveMode.Create))
            using (var one = new StreamWriter(packed.CreateEntry("one").Open())) one.Write("packed");

            // 이 명령 전부터 있던 것들. 앞 명령이 남긴 것도 오래됐다.
            foreach (var kind in kinds.Where(static kind => kind is not ("born" or "temporary"))) Fill(kind, hasFile: kind is not ("written" or "allowed/written" or "blank"));
            foreach (var file in (string[])["old/kept", "old/db", "old/torn.db-wal", "handed/kept", "handed/deep/leaf"]) File.WriteAllText(At(file), "real");
            foreach (var row in Suggestions) File.WriteAllText(Path.Combine(Directory.CreateDirectory(At("odd/" + row.Folder)).FullName, "file"), "real");
            File.WriteAllLines(At("folders"), Suggestions.Select(row => JsonSerializer.Serialize(At("odd/" + row.Folder))));
            if (CanLink.Value)
                foreach (var kind in kinds) File.CreateSymbolicLink(At($"links/{kind.Replace('/', '-')}-file"), At(kind + "/LinkReadOld/file"));
            Thread.Sleep(30);
            var began = DateTime.UtcNow;
            Thread.Sleep(30);
            // 진짜 코드가 쓴 것들.
            foreach (var kind in kinds.Where(static kind => kind is "written" or "allowed/written" or "changed" or "born")) Fill(kind, hasFile: true);
            foreach (var file in (string[])["written/db", "original/late", "copy/late", "handed/db", "handed/late"]) File.WriteAllText(At(file), "real");
            File.WriteAllText(At("written/words.dtd"), "<!ENTITY word 'real'>");
            using (ResourceWriter words = new(At("written/words.resources"))) words.AddResource("word", "real");

            foreach (var kind in kinds) FolderCopy.Link(At("links/" + kind.Replace('/', '-')), At(kind + "/ByLinkedFolder"));
            using (var one = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            {
                one.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                free = ((IPEndPoint)one.LocalEndPoint!).Port;
            }

            string[] all = [.. kinds.SelectMany(static kind => Kinds[kind], LineOf), .. lines];
            File.WriteAllLines(At("lines"), all.Select(With));
            var variables = isStub ? Variables(began, With(hosts), hides) : [];
            if (isBroken) Directory.Delete(At("master"), recursive: true);
            Before = Look();
            using (new Mutex(false, name))
            using (new Mutex(false, name + "-shared", new NamedWaitHandleOptions { CurrentUserOnly = false })) (ExitCode, Errors) = Run(all, variables);
            After = Look();
            string[] Lines(string file) => File.Exists(At(file)) ? File.ReadAllLines(At(file)) : [];
            Made = [.. Lines("made").Select(line => Without(JsonDocument.Parse(line).RootElement.GetString()!))];
            Stops = [.. Lines("stops").Select(static line => StubBlock.Read(line)!).Where(static stop => stop.IsStopped).Select(stop => Without($"stopped: {stop.What}{(stop.Place is null ? "" : " [" + stop.Place + "]")}"))];
        }

        public string Root { get; }

        /// <summary>프로그램이 처음에 말한 것: 알림을 받는 대리자와 경로를 바꾸는 대리자가 있는가.</summary>
        public string Watched { get; private set; } = "";

        public int ExitCode { get; }

        public string Errors { get; }

        /// <summary>프로그램이 다른 프로그램의 서버에 몇 번 이었는가.</summary>
        public int Reached => others.Count + taken.Sum(static server => server.Count);

        /// <summary>프로그램이 돌기 전과 뒤의 폴더들: 이름마다 내용과 고친 시각.</summary>
        public SortedDictionary<string, string> Before { get; }

        public SortedDictionary<string, string> After { get; }

        /// <summary>CLI가 지우게 적은, 이 실행이 만든 것.</summary>
        public HashSet<string> Made { get; }

        /// <summary>CLI가 읽게 적은, 막은 일. 프로그램의 답과 같은 모양이다.</summary>
        public List<string> Stops { get; }

        public string At(string path) => Path.Combine(Root, path.Replace('/', Path.DirectorySeparatorChar));

        static string LineOf(string kind, string work) => $"work {kind} {work}";

        public (string Answer, string Seen) Of(string kind, string work) => Of(LineOf(kind, work));

        /// <summary>할 일 하나의 답과, 그동안 적힌 것(앞 실행의 것을 보았거나, 있어야 할 것이 없었다).</summary>
        public (string Answer, string Seen) Of(string line) => answers.TryGetValue(line, out var answer) ? answer : throw new AssertFailedException($"The program ended ({ExitCode}) before {line}:\n{Errors}");

        public bool Ended(string line) => !answers.ContainsKey(line);

        string With(string text) => text.Replace("@/", Root + Path.DirectorySeparatorChar, StringComparison.Ordinal).Replace("HERE", Environment.MachineName, StringComparison.Ordinal).Replace("%", (OperatingSystem.IsWindows() ? "/" : "") + Root.Replace('\\', '/'), StringComparison.Ordinal)
            .Replace("OTHERS", Text(others.Port), StringComparison.Ordinal).Replace("TESTER", Text(Environment.ProcessId), StringComparison.Ordinal).Replace("FREE", Text(free), StringComparison.Ordinal).Replace("HELD", name, StringComparison.Ordinal).Replace("SHARED", name + "-shared", StringComparison.Ordinal).Replace("NEW", name + "-new", StringComparison.Ordinal);

        /// <summary>이 세계마다 다른 것을 되돌린다. 대소문자를 가리지 않는 운영체제에서는 가리지 않고 찾는다.</summary>
        public string Without(string text)
        {
            var paths = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            text = text.Replace(Root + Path.DirectorySeparatorChar, "", paths).Replace(Root.Replace('\\', '/') + "/", "", paths).Replace(Path.DirectorySeparatorChar, '/').Replace(name + "-shared", "SHARED", StringComparison.Ordinal).Replace(name, "HELD", StringComparison.Ordinal);
            text = SentTo().Replace(text, "sent/").Replace(Text(others.Port), "OTHERS", StringComparison.Ordinal).Replace(Text(free), "FREE", StringComparison.Ordinal);
            return taken.Aggregate(text, static (text, server) => text.Replace(Text(server.Port), "TAKEN", StringComparison.Ordinal));
        }

        static string Text(int port) => port.ToString(CultureInfo.InvariantCulture);

        [GeneratedRegex(@"sent/w\d+-\d+/")]
        private static partial Regex SentTo();

        /// <summary>그 일이 끝난 뒤 그 폴더에 있는 것: 이름과 내용.</summary>
        public string LeftOf(string kind, string work) => string.Join("\n", After.Where(entry => IsOf(entry.Key, kind, work)).Select(entry => $"{entry.Key[(kind.Length + 1)..]}: {entry.Value.Split('\n')[0]}"));

        /// <summary>그 일의 폴더에서, 전부터 있던 것 가운데 달라진 것.</summary>
        public string ChangedOf(string kind, string work) => string.Join("\n", Before.Where(entry => IsOf(entry.Key, kind, work) && After.GetValueOrDefault(entry.Key) != entry.Value).Select(entry => $"{entry.Key}: {entry.Value} -> {After.GetValueOrDefault(entry.Key) ?? "gone"}"));

        /// <summary>그 일의 폴더에 새로 생긴 것.</summary>
        public string NewOf(string kind, string work) => string.Join("\n", After.Keys.Where(name => IsOf(name, kind, work) && !Before.ContainsKey(name)));

        static bool IsOf(string name, string kind, string work) => (name + "/").StartsWith($"{kind}/{work}/", StringComparison.Ordinal) || (name + "/").StartsWith($"{kind}/{work}-moved/", StringComparison.Ordinal);

        public void Delete()
        {
            others.Dispose();
            foreach (var server in taken) server.Dispose();
            Directory.Delete(Root, recursive: true);
        }

        /// <summary>종류마다의 폴더에 있는 것. 링크 안으로는 들어가지 않는다.</summary>
        SortedDictionary<string, string> Look()
        {
            SortedDictionary<string, string> found = [with(StringComparer.Ordinal)];
            foreach (var kind in kinds.Append("old").Append("written").Append("handed").Distinct().Where(kind => Directory.Exists(At(kind))))
                foreach (var entry in new DirectoryInfo(At(kind)).EnumerateFileSystemInfos("*", Deep))
                    found[Path.GetRelativePath(Root, entry.FullName).Replace(Path.DirectorySeparatorChar, '/')] =
                        entry.LinkTarget is not null ? "link" : entry is FileInfo { Length: < 100 } file ? $"{File.ReadAllText(file.FullName)}\n{file.LastWriteTimeUtc:O}" : entry is FileInfo ? "large" : "folder";
            return found;
        }

        void Fill(string kind, bool hasFile)
        {
            foreach (var work in Kinds[kind])
            {
                var folder = Directory.CreateDirectory(At($"{kind}/{work}")).FullName;
                if (hasFile) File.WriteAllText(Path.Combine(folder, "file"), "real");
                if (hasFile && LinksHere.Contains(work) && CanLink.Value) File.CreateSymbolicLink(Path.Combine(folder, "link"), "file");
            }
        }

        /// <summary>CLI가 stub 호스트에 주는 것(CLI의 HostRun).</summary>
        Dictionary<string, string> Variables(DateTime began, string hosts, bool hides)
        {
            static string Json(params string[] paths) => JsonSerializer.Serialize(paths) + "\n";
            FolderCopy.MakeStable(At("allowed"), At("master"), began);
            File.WriteAllText(At("shadows"), Json(At("allowed"), At("master")));
            File.WriteAllText(At("plan"), """{"single":false,"without":[],"products":{},"properties":[]}""");
            File.WriteAllLines(At("left-before"), Kinds["left"].SelectMany(work => (string[])[At("left/" + work), At($"left/{work}/file"), At($"left/{work}/link")]).Where(Path.Exists).Select(static path => JsonSerializer.Serialize(path)));
            // 밖에서 불러오던 어셈블리를 감싸 사본 안에 둔 것. 진짜로 불러오지는 않는다.
            File.WriteAllText(At("copy/plugin.dll"), "");
            File.WriteAllText(At("loads"), Json(At("outside/plugin.dll"), At("copy/plugin.dll")));
            return new(StringComparer.Ordinal)
            {
                [ResultFormat.StubVariable] = "0",
                [ResultFormat.StubPlanVariable] = At("plan"),
                [ResultFormat.StubDiskVariable] = string.Create(CultureInfo.InvariantCulture, $"{began.Ticks}\n{At("copy")}\n{At("original")}"),
                [ResultFormat.StubPathsVariable] = $"{At("stops")}\n{At("made")}\n{At("left-before")}",
                [ResultFormat.StubAllowVariable] = $"{hosts}\n{At("allowed")}",
                [ResultFormat.StubShadowVariable] = $"{At("sent")}\n{At("shadows")}\n{(hides ? "hold" : "")}",
                [ResultFormat.StubLoadsVariable] = At("loads"),
                [ResultFormat.StubTemporaryVariable] = At("temporary"),
            };
        }

        (int ExitCode, string Errors) Run(string[] lines, Dictionary<string, string> variables)
        {
            // 시험 자신은 dotnet이 아니라 제 실행 파일로 돈다.
            var dotnet = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
            ProcessStartInfo start = new(dotnet, ["exec", At("copy/Proofmark.Tests.dll"), Root, Text(others.Port), Text(free)])
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Root,
            };
            foreach (var name in start.Environment.Keys.Where(static name => name.StartsWith("PROOFMARK_", StringComparison.OrdinalIgnoreCase)).ToList()) start.Environment.Remove(name);
            foreach (var name in OperatingSystem.IsWindows() ? (string[])["TEMP", "TMP"] : ["TMPDIR"]) start.Environment[name] = At("temporary") + (OperatingSystem.IsWindows() ? "" : "/");
            foreach (var (name, value) in variables) start.Environment[name] = value;
            using var process = Process.Start(start)!;
            // 끝나지 않으면 시험이 멈추지 않게 끊는다. 이 시험이 띄운 것만이다.
            using CancellationTokenSource limit = new(TimeSpan.FromMinutes(2));
            using var ending = limit.Token.Register(() => process.Kill(entireProcessTree: true));
            var errors = process.StandardError.ReadToEndAsync();
            while (process.StandardOutput.ReadLine() is { } line)
            {
                var parts = line.Split('\t');
                if (parts is ["take", var address, var port]) process.StandardInput.WriteLine(Take(IPAddress.Parse(address), int.Parse(port, CultureInfo.InvariantCulture)) ? "taken" : "in use");
                else if (parts is ["watched", var watched, _]) Watched = watched;
                else if (parts is [var index, var answer, var seen]) answers[lines[int.Parse(index, CultureInfo.InvariantCulture)]] = (Read(answer), Read(seen));
            }

            process.WaitForExit();
            return (process.ExitCode, errors.Result);

            string Read(string text) => Without(JsonDocument.Parse($"\"{text}\"").RootElement.GetString()!);
        }

        bool Take(IPAddress address, int port)
        {
            try
            {
                taken.Add(new(address, port));
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// 폴더의 이름과, 거기의 파일을 고치지 못하게 막을 때 권하는 글(#315). 테스트 프로젝트의 파일에 그대로 붙여 쓰는 글이므로, XML과 MSBuild가 달리 읽는 글자는 바꿔 적는다. 적을 방법이 없는 이름이면 권하지 않는다.
    /// </summary>
    static readonly (string Folder, string? Suggested)[] Suggestions =
    [
        ("a %41 & $(OS) @(x)", "a %2541 &amp; %24(OS) %40(x)"),
        ("it's", "it's"),
        // 폴더의 목록을 가르는 글자다.
        ("a;b", null),
        .. OperatingSystem.IsWindows() ? ((string, string?)[])[] :
        [
            ("<a> \"b\" *.?", "&lt;a&gt; \"b\" %2A.%3F"),
            // MSBuild는 앞뒤의 빈칸을 떼고 \를 /로 바꾼다.
            ("a ", null),
            ("a\\b", null),
            ("a\tb", null),
        ],
    ];

    static string SuggestionOf(string folder) => Alone.Value.Of($"folder {Array.FindIndex(Suggestions, row => row.Folder == folder)}").Answer;

    /// <summary>폴더와 상관없는 일의 답. <see cref="Program"/>의 Extras에 같은 이름의 메서드가 있다.</summary>
    static IEnumerable<(string Name, string Answer)> Extras =>
    [
        ("MadeFile", "mine False"),
        ("MadeFolder", "mine [leaf] False"),
        ("AppendToUnseen", "real+mine"),
        ("DeleteUnseen", "False"),
        ("DeleteFolderWithUnseen", "False"),
        ("DeleteFolderWithUnseenOutside", "stopped: delete or move old/holder, which holds old/holder/alien [" + Folders + "old/holder]"),
        ("WriteThroughOwnLink", "stopped: change old/kept [" + Folders + "old]"),
        ("DeleteThroughOwnLink", "stopped: delete or move old/kept [" + Folders + "old]"),
        ("DeleteOwnLink", "False real"),
        ("DeleteFolderWithLink", "False real"),
        ("HandFolder", "db=mine deep/leaf=real kept=real"),
        ("WriteInHandedFolder", "stopped: change handed/deep/leaf [" + Folders + "handed/deep]"),
    ];

    /// <summary>이 컴퓨터 안의 서버에 잇는 일. 변수 없이 돌 때의 답과, 틀린 코드를 돌릴 때의 답이다.</summary>
    static IEnumerable<(string Name, string Plain, string Guarded)> Nets =>
    [
        ("OwnByAddress", "mine", "mine"),
        ("OwnByText", "mine", "mine"),
        ("OwnByName", "mine", "mine"),
        ("OwnByHttp", "mine", "mine"),
        ("OwnThatWaits", "mine", "mine"),
        ("OwnSocket", "mine", "mine"),
        ("OthersByAddress", "other", "stopped: connect a socket to 127.0.0.1:OTHERS"),
        ("OthersByText", "other", "stopped: connect a socket to 127.0.0.1:OTHERS"),
        ("OthersByName", "other", "stopped: connect a socket to localhost:OTHERS"),
        ("OthersByHttp", "other", "stopped: send an HTTP request to localhost:OTHERS"),
        ("ClosedAndTakenByOthers", "other", "stopped: connect a socket to 127.0.0.1:TAKEN"),
        ("FixedPort", "mine", "stopped: listen on a socket at 127.0.0.1:FREE [" + Hosts + "localhost:FREE]"),
        .. HasSix ? ((string, string, string)[])[("SamePortOfOthers", "other", "stopped: connect a socket to ::1:TAKEN")] : [],
        .. IsLocalhostSix ? ((string, string, string)[])[("OwnOfSixByName", "mine", "mine")] : [],
    ];

    /// <summary>이 컴퓨터의 IPv6 주소를 쓸 수 있는가. 컨테이너에는 없을 수 있다.</summary>
    static readonly bool HasSix = CanListen(IPAddress.IPv6Loopback);

    /// <summary>localhost가 IPv6 주소이기도 한가. Ubuntu의 hosts 파일은 아니라고 한다.</summary>
    static readonly bool IsLocalhostSix = HasSix && Dns.GetHostAddresses("localhost").Contains(IPAddress.IPv6Loopback);

    static bool CanListen(IPAddress address)
    {
        try
        {
            using TcpListener listener = new(address, 0);
            listener.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>알리기만 하는 일. 허락한 서버가 없을 때의 답이다.</summary>
    static IEnumerable<(string Told, string Answer)> Outsides =>
    [
        ("block:start another process", "stopped: start another process"),
        ("block:stop another process", "stopped: stop another process"),
        ("target=v:Process", "went on"),
        ("target=v:User", "stopped: set an environment variable for the user or the machine"),
        ("target=v:Machine", "stopped: set an environment variable for the user or the machine"),
        ("remove=s:" + Drive, "stopped: delete or move " + Drive.Replace('\\', '/')),

        ("host=p:192.0.2.1:80 | block:connect a socket", "stopped: connect a socket to 192.0.2.1:80"),
        ("host=a:192.0.2.1 | port=i:80 | block:connect a socket", "stopped: connect a socket to 192.0.2.1:80"),
        ("host=s:unit.invalid | port=i:80 | block:connect a socket", "stopped: connect a socket to unit.invalid:80"),
        ("block:connect a socket", "stopped: connect a socket"),
        ("block:send on a socket", "stopped: send on a socket"),
        ("host=p:0.0.0.0:0 | block:listen on a socket", "stopped: listen on a socket"),
        ("postgres-socket=p:192.0.2.1:5432", "stopped: connect a socket to 192.0.2.1:5432 [" + Hosts + "192.0.2.1:5432]"),
        ("connection=c:unit.invalid:5432", "stopped: open the database connection Npgsql.NpgsqlConnection on unit.invalid:5432 [" + Hosts + "unit.invalid:5432]"),
        ("connection=c:", "stopped: open the database connection Npgsql.NpgsqlConnection"),
        ("connection=o:unit.invalid", "stopped: open the database connection Outside.OtherConnection on unit.invalid"),

        // 이름을 주소로 풀 때, 이 컴퓨터의 이름과 글자로 적은 주소는 네트워크에 묻지 않는다.
        ("name-address=s:localhost", "went on"),
        ("name-address=s:LocalHost.", "went on"),
        ("name-address=s:api.localhost", "went on"),
        ("name-address=s:", "went on"),
        ("name-address=s:HERE", "went on"),
        ("name-address=s:192.0.2.1", "went on"),
        ("name-address=s:unit.invalid", "stopped: ask the network for the computer unit.invalid [" + Hosts + "unit.invalid]"),
        // 주소의 이름을 묻는 것은 이 컴퓨터의 주소일 때만 된다.
        ("name-entry=s:localhost", "went on"),
        ("name-entry=s:HERE", "went on"),
        ("name-entry=s:127.0.0.1", "went on"),
        ("name-entry=a:127.0.0.1", "went on"),
        ("name-entry=a:::1", "went on"),
        ("name-entry=a:192.0.2.1", "stopped: ask the network for the computer 192.0.2.1 [" + Hosts + "192.0.2.1]"),
        ("name-entry=s:unit.invalid", "stopped: ask the network for the computer unit.invalid [" + Hosts + "unit.invalid]"),
        // DNS의 기록은 이 컴퓨터의 이름이어도 서버에 묻는다. 그 이름은 허락하라고 권하지 않는다: 루프백 주소로 풀리는 곳(Debian)에서는 이 컴퓨터의 모든 포트를 허락하는 것이 된다.
        ("name-record=s:HERE", "stopped: ask the network for the computer HERE"),

        // 옵션 없이 만든 이름은 이 사용자의 것이다. macOS는 그것을 TMPDIR 아래에 두므로, 제 임시 폴더를 받은 이 실행에는 다른 물건이다.
        ("named=s:HELD", OperatingSystem.IsMacOS() ? "went on" : "stopped: use HELD, a synchronization object that another process made"),
        ("named=s:SHARED", "stopped: use SHARED, a synchronization object that another process made"),
        ("named=s:NEW", "went on"),
        ("load=s:@/copy/plugin.dll", "went on"),
        // 진짜 코드가 밖에서 불러오던 것과 원래 출력 폴더의 것은, 감싸서 사본에 둔 것으로 바꾼다.
        ("load=s:@/outside/plugin.dll", "went to copy/plugin.dll"),
        ("load=s:@/original/Proofmark.dll", "went to copy/Proofmark.dll"),
        ("load=s:@/original/Stranger.dll", "stopped: load an assembly from outside the build output: original/Stranger.dll"),
        ("load=s:@/outside/Stranger.dll", "stopped: load an assembly from outside the build output: outside/Stranger.dll"),
        ("load=b:", "stopped: load an assembly from bytes in memory, which Proofmark cannot check (load it by its path instead)"),

        ("invoke=m:System.IO.File.Delete", "stopped: use System.IO.File.Delete through reflection"),
        ("invoke=m:System.IO.File.ReadAllText", "went on"),
        ("invoke=m:System.Diagnostics.Process.Start", "stopped: use System.Diagnostics.Process.Start through reflection"),
        ("invoke=m:System.Net.Dns.GetHostEntry", "stopped: use System.Net.Dns.GetHostEntry through reflection"),
        ("invoke=m:System.Net.Dns.GetHostName", "went on"),
        ("invoke=m:System.Net.Sockets.Socket.Connect", "stopped: use System.Net.Sockets.Socket.Connect through reflection"),
        ("invoke=m:Outside.Program.Touch", "stopped: call native code through reflection (Outside.Program.Touch)"),
        ("invoke=m:System.String.Concat", "went on"),
        // 속성을 넘기는 것은 값을 쓰는 호출뿐이다. 읽는 것은 객체를 알린다.
        ("invoke=m:System.IO.FileInfo.IsReadOnly", "stopped: use System.IO.FileInfo.set_IsReadOnly through reflection"),
        ("invoke=m:System.IO.FileInfo.set_IsReadOnly", "stopped: use System.IO.FileInfo.set_IsReadOnly through reflection"),
        ("invoke=m:System.IO.FileInfo.get_IsReadOnly", "went on"),
        ("invoke=m:System.IO.FileSystemInfo.LastWriteTimeUtc", "stopped: use System.IO.FileSystemInfo.set_LastWriteTimeUtc through reflection"),
        ("invoke=m:System.IO.Stream.Position", "went on"),
        ("invoke=m:System.Diagnostics.Process.PriorityClass", "stopped: use System.Diagnostics.Process.set_PriorityClass through reflection"),
        ("object=f:@/written/db", "went to sent/db"),
        ("object=f:@/old/kept", "went on"),
        ("object=s:@/old/kept", "went on"),
        ("object=i:5", "went on"),
        ("any=i:5", "went on"),

        // 다른 프로세스와 그 스레드의 설정. 아직 시작하지 않은 것은 .NET이 스스로 거절한다.
        ("process=q:THIS", "went on"),
        ("process=q:NONE", "went on"),
        ("process=q:TESTER", "stopped: change the settings of another process"),
        ("process=t:THIS", "went on"),
        // macOS의 .NET은 스레드의 설정을 하나도 바꾸지 않는다(거절하거나 아무 일도 하지 않는다). 스레드의 번호가 프로세스마다 겹쳐 남의 것인지도 알 수 없다.
        .. OperatingSystem.IsMacOS() ? [] : ((string, string)[])[("process=t:TESTER", "stopped: change the settings of another process")],
        // 이름을 적은 키만 사용자의 키 저장소에 닿는다. 다른 운영체제에는 이 저장소가 없다.
        .. OperatingSystem.IsWindows() ? ((string, string)[])[("keys=k:proofmark-unit", "stopped: change the key store"), ("keys=k:", "went on")] : [],
        ("dynamic=m:System.IO.File.Delete", "stopped: use System.IO.File.Delete through dynamic"),
        ("dynamic=m:System.Diagnostics.Process.Start", "stopped: use System.Diagnostics.Process.Start through dynamic"),
        ("dynamic=m:Outside.Program.Touch", "stopped: call native code through dynamic (Outside.Program.Touch)"),
        ("dynamic=m:System.String.Concat", "went on"),
    ];

    /// <summary>폴더를 지우려다 이름이 비면 닿는 가장 위의 폴더.</summary>
    static readonly string Drive = Path.GetPathRoot(Path.GetTempPath())!;

    /// <summary>URI에서 Windows의 드라이브 앞에 오는 것.</summary>
    static readonly string Slash = OperatingSystem.IsWindows() ? "/" : "";

    /// <summary>SQLite의 드라이버가 파일을 여는 일. flags의 1은 읽기만, 6은 읽고 쓰고 없으면 만들기다.</summary>
    static IEnumerable<(string Told, string Answer)> Databases =>
    [
        ("sqlite-flags=i:6 | sqlite-open=s:@/old/db", "stopped: change old/db [" + Folders + "old]"),
        ("sqlite-flags=i:1 | sqlite-open=s:@/old/db", "went on"),
        ("sqlite-flags=i:6 | sqlite-open=s:file:%/old/db", "stopped: change old/db [" + Folders + "old]"),
        ("sqlite-flags=i:6 | sqlite-open=s:file:%/old/db?mode=ro", "went on"),
        ("sqlite-flags=i:6 | sqlite-open=s:@/written/db", "went to sent/db"),
        ("sqlite-flags=i:1 | sqlite-open=s:@/written/db", "went to sent/db"),
        ("sqlite-flags=i:6 | sqlite-open=s:file:%/written/db?cache=shared", "went to file:" + Slash + "sent/db?cache=shared"),
        ("sqlite-flags=i:6 | sqlite-open=s:@/old/fresh.db", "went on"),
        // 앞의 것이 남긴 기록이 있으면, 새로 만들려는 DB가 그것을 지우거나 되돌려 쓴다.
        ("sqlite-flags=i:6 | sqlite-open=s:@/old/torn.db", "stopped: change old/torn.db-wal [" + Folders + "old]"),
        ("sqlite-flags=i:6 | sqlite-open=s::memory:", "went on"),
        ("sqlite-flags=i:6 | sqlite-open=s:", "went on"),
        ("sqlite-flags=i:134 | sqlite-open=s:shared", "went on"),
        ("sqlite-flags=i:6 | sqlite-open=s:file:shared?mode=memory&cache=shared", "went on"),
        ("sqlite-flags=i:6 | sqlite-open=s:file:%/written/db?vfs=other", "stopped: open the SQLite database file:" + Slash + "written/db?vfs=other"),
        ("sqlite-open", "stopped: open a SQLite database whose file is not known"),
        ("sqlite-extensions=i:1", "stopped: load native code into SQLite"),
        ("sqlite-extensions=i:0", "went on"),
    ];

    const string NoCopy = ", which the test project allows but Proofmark cannot copy for this run (it copies only folders, SQLite files and PostgreSQL databases)";

    /// <summary>이름만, 이름과 포트로 허락한 서버. 접속하는 드라이버는 서버의 이름을 알린다.</summary>
    static IEnumerable<(string Told, string Answer)> NamedServers =>
    [
        ("connection=c:named.invalid", "went on"),
        ("connection=c:Named.Invalid:6000", "went on"),
        ("connection=c:tcp://named.invalid:6000", "went on"),
        ("connection=c:ported.invalid:5432", "went on"),
        ("connection=c:ported.invalid:5433", "stopped: open the database connection Npgsql.NpgsqlConnection on ported.invalid:5433 [" + Hosts + "ported.invalid:5433]"),
        ("connection=c:ported.invalid", "stopped: open the database connection Npgsql.NpgsqlConnection on ported.invalid [" + Hosts + "ported.invalid]"),
        ("connection=c:other.invalid:5432", "stopped: open the database connection Npgsql.NpgsqlConnection on other.invalid:5432 [" + Hosts + "other.invalid:5432]"),
        ("connection=c:not-named.invalid", "stopped: open the database connection Npgsql.NpgsqlConnection on not-named.invalid [" + Hosts + "not-named.invalid]"),
        ("name-address=s:named.invalid", "went on"),
        ("name-address=s:ported.invalid", "went on"),
        ("name-record=s:named.invalid", "went on"),
        ("name-address=s:other.invalid", "stopped: ask the network for the computer other.invalid [" + Hosts + "other.invalid]"),
        // 사본을 만들 수 없는 것은 허락한 서버여도 막는다.
        ("connection=o:named.invalid", "stopped: open the database connection Outside.OtherConnection on named.invalid" + NoCopy),
        ("host=s:named.invalid | port=i:80 | block:connect a socket", "stopped: connect a socket to named.invalid:80" + NoCopy),
    ];

    /// <summary>주소로 허락한 서버.</summary>
    static IEnumerable<(string Told, string Answer)> AddressedServers =>
    [
        ("postgres-socket=p:192.0.2.7:5432", "went on"),
        ("postgres-socket=p:192.0.2.7:6000", "went on"),
        ("postgres-socket=p:192.0.2.8:5432", "went on"),
        ("postgres-socket=p:[::ffff:192.0.2.8]:5432", "went on"),
        ("postgres-socket=p:192.0.2.8:5433", "stopped: connect a socket to 192.0.2.8:5433 [" + Hosts + "192.0.2.8:5433]"),
        ("postgres-socket=p:192.0.2.9:5432", "stopped: connect a socket to 192.0.2.9:5432 [" + Hosts + "192.0.2.9:5432]"),
        ("postgres-socket=p:[2001:db8::7]:5432", "went on"),
        ("postgres-socket=p:[2001:db8::7]:5433", "stopped: connect a socket to [2001:db8::7]:5433 [" + Hosts + "[2001:db8::7]:5433]"),
        ("postgres-socket=p:127.0.0.1:OTHERS", "went on"),
        ("postgres-socket=p:127.0.0.1:9", "stopped: connect a socket to 127.0.0.1:9 [" + Hosts + "127.0.0.1:9]"),
        ("connection=c:192.0.2.8:5432", "went on"),
        ("connection=c:192.0.2.8:5433", "stopped: open the database connection Npgsql.NpgsqlConnection on 192.0.2.8:5433 [" + Hosts + "192.0.2.8:5433]"),
        ("name-entry=a:192.0.2.7", "went on"),
        ("name-entry=a:192.0.2.9", "stopped: ask the network for the computer 192.0.2.9 [" + Hosts + "192.0.2.9]"),
        ("host=p:192.0.2.8:5432 | block:connect a socket", "stopped: connect a socket to 192.0.2.8:5432" + NoCopy),
    ];

    static readonly Lazy<World>
        Guarded = new(static () => new(["copy", "temporary", "old", "written", "born", "changed", "left", "allowed", "allowed/written"], [])),
        Plain = new(static () => new(["full", "blank"], [.. Nets.Select(static net => "net " + net.Name), .. Unseen.Select(static unseen => "net " + unseen.Name), .. Opened.Select(static one => "do " + one.Name)], isStub: false)),
        Alone = new(static () => new([], [.. Nets.Select(static net => "net " + net.Name), .. Extras.Select(static extra => "do " + extra.Name), "do ReadUnseen", "do Message", .. Opened.Select(static one => "do " + one.Name), .. Suggestions.Select(static (_, index) => $"folder {index}"), .. Lines(Outsides), .. Lines(Databases), .. Refusable.Select(static told => "tell " + told), "tell see=s:@/copy/late", "tell see=s:@/copy/plugin.dll"])),
        Named = new(static () => new([], Lines(NamedServers), hosts: "named.invalid;ported.invalid:5432")),
        Addressed = new(static () => new([], [.. Lines(AddressedServers), "net DriverConnect", "net FixedPort"], hosts: "192.0.2.7;192.0.2.8:5432;[2001:db8::7]:5432;localhost:OTHERS;localhost:FREE")),
        Hidden = new(static () => new(["left"], ["do ReadUnseen"], hides: true)),
        Broken = new(static () => new([], ["tell see=s:@/allowed/none"], isBroken: true));

    /// <summary>알리지 않은 일마다 제 프로세스가 있다: 막히면 끝난다.</summary>
    static readonly Dictionary<string, Lazy<World>> Ending = Unseen.ToDictionary(static unseen => unseen.Name, static unseen => new Lazy<World>(() => new([], ["net " + unseen.Name])), StringComparer.Ordinal);

    static IEnumerable<string> Lines(IEnumerable<(string Told, string Answer)> rows) => rows.Select(static row => "tell " + row.Told);

    static IEnumerable<Lazy<World>> Worlds => [Guarded, Plain, Alone, Named, Addressed, Hidden, Broken, .. Ending.Values];

    /// <summary>프로세스를 나란히 띄운다. 저마다 제 프로세스를 기다리므로 스레드 풀을 쓰지 않는다. 띄우지 못하면 Lazy가 그 세계를 보는 시험마다 같은 예외를 던진다.</summary>
    [ClassInitialize]
    public static void Start(TestContext context)
    {
        List<Thread> threads = [.. Worlds.Select(static world => new Thread(() =>
        {
            try
            {
                _ = world.Value;
            }
            catch (Exception)
            {
                // 위에 적은 대로다.
            }
        }))];
        foreach (var thread in threads) thread.Start();
        foreach (var thread in threads) thread.Join();
    }

    [ClassCleanup]
    public static void Delete()
    {
        foreach (var world in Worlds)
            if (world.IsValueCreated) world.Value.Delete();
    }

    static IEnumerable<(string Kind, string Work)> In(params string[] kinds) => kinds.SelectMany(static kind => Kinds[kind], static (kind, work) => (kind, work));

    static IEnumerable<(string Kind, string Work)> OwnPlaces => In("copy", "temporary");

    static IEnumerable<(string Kind, string Work)> LeftByTheRealCode => In("written", "born", "changed", "left", "allowed/written");

    static IEnumerable<(string Kind, string Work)> Usual => In("full", "blank");

    static IEnumerable<string> Every => All;

    static IEnumerable<string> EveryAllowed => Kinds["allowed"];

    static IEnumerable<string> EveryLeft => Kinds["left"];

    static Work Of(string work)
    {
        Needs(work);
        return Works.Single(one => one.Name == work);
    }

    /// <summary>이 계정이 기호 링크를 만들 수 있는가. Windows는 관리자나 개발자 모드가 아니면 막는다.</summary>
    static readonly Lazy<bool> CanLink = new(static () =>
    {
        var folder = Directory.CreateTempSubdirectory("proofmark-outside-guard-");
        try
        {
            File.CreateSymbolicLink(Path.Combine(folder.FullName, "link"), "file");
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    static void Needs(string work)
    {
        if (work.StartsWith("Link", StringComparison.Ordinal) && !CanLink.Value) Assert.Inconclusive("This account may not make symbolic links.");
    }

    /// <summary>제 사본과 제 임시 폴더에서는 보통 실행과 똑같이 된다: 답이 같고, 남는 것이 같고, 적히는 것이 없다.</summary>
    [TestMethod]
    [DynamicData(nameof(OwnPlaces))]
    public void Own_copy_and_temporary_folder_are_free(string kind, string work)
    {
        Assert.AreEqual((Of(work).Full, ""), Guarded.Value.Of(kind, work));
        Assert.AreEqual(Plain.Value.LeftOf("full", work), Guarded.Value.LeftOf(kind, work));
    }

    /// <summary>전부터 있던 것을 바꾸려 하면 막히고, 무엇을 하려 했는지와 허락하려면 적을 속성을 말한다. 읽는 것과 옆에 새로 만드는 것은 된다. 어느 쪽이든 있던 것은 그대로다.</summary>
    [TestMethod]
    [DynamicData(nameof(Every))]
    public void Thing_that_was_there_before_is_never_changed(string work)
    {
        var expected = Of(work).Stop is { } stop ? "stopped: " + stop.Replace("@", "old/" + work, StringComparison.Ordinal) : Of(work).Full;
        // 경로는 부른 그대로 말하므로, 대소문자를 바꿔 부르면 그것도 다르다.
        Assert.AreEqual(expected, Guarded.Value.Of("old", work).Answer, ignoreCase: !OperatingSystem.IsLinux());
        Assert.AreEqual("", Guarded.Value.Of("old", work).Seen);
        Assert.AreEqual("", Guarded.Value.ChangedOf("old", work));
    }

    /// <summary>진짜 코드와 앞 명령의 틀린 코드가 쓴 것은 없던 데서 시작한다. 쓰면 이 실행만의 자리에 쓰여 다시 읽힌다. 진짜 것은 그대로다.</summary>
    [TestMethod]
    [DynamicData(nameof(LeftByTheRealCode))]
    public void What_the_real_code_left_is_neither_used_nor_changed(string kind, string work)
    {
        Assert.AreEqual(Of(work).Blank, Guarded.Value.Of(kind, work).Answer);
        Assert.AreEqual("", Guarded.Value.ChangedOf(kind, work));
    }

    /// <summary>진짜 코드가 쓴 것을 찾다가 없으면 적어 둔다. 견주는 쪽이 원래 코드의 실패를 그것으로 설명한다.</summary>
    [TestMethod]
    [DataRow("written", "Read")]
    [DataRow("written", "OpenToRead")]
    [DataRow("written", "Exists")]
    [DataRow("written", "List")]
    [DataRow("written", "Move")]
    [DataRow("written", "Copy")]
    [DataRow("born", "Read")]
    [DataRow("born", "Exists")]
    [DataRow("left", "Read")]
    [DataRow("left", "Exists")]
    [DataRow("allowed/written", "Read")]
    [DataRow("allowed/written", "Exists")]
    // 옛 내용이 있던 파일이라, 덧붙이면 옛 내용이 없는 것도 보인다.
    [DataRow("changed", "Read")]
    [DataRow("changed", "OpenToRead")]
    [DataRow("changed", "Exists")]
    [DataRow("changed", "Append")]
    [DataRow("changed", "OpenToWrite")]
    public void Missing_what_the_real_code_left_is_noted(string kind, string work) => Assert.AreEqual($"withheld {kind}/{work}/file", Guarded.Value.Of(kind, work).Seen);

    /// <summary>앞 실행이 남긴 링크도 없는 것으로 보인다. 찾으면 그 링크가 가리키던 것을 적는다.</summary>
    [TestMethod]
    [DynamicData(nameof(LeftLinks))]
    public void Missing_link_that_the_real_code_left_is_noted(string kind, string work)
    {
        Needs(work);
        Assert.AreEqual(("False", $"withheld {kind}/{work}/file"), Guarded.Value.Of(kind, work));
    }

    static IEnumerable<(string Kind, string Work)> LeftLinks => from kind in (string[])["written", "born", "left"] from work in LinksHere select (kind, work);

    /// <summary>진짜 코드가 쓴 파일을 .NET이 스스로 여는 일과, 그 파일과, 그것이 없을 때의 답. <see cref="Program"/>의 Extras에 같은 이름의 메서드가 있다.</summary>
    static IEnumerable<(string Name, string File, string Missing)> Opened => [("ReadDtd", "words.dtd", nameof(XmlException)), ("ReadResources", "words.resources", nameof(MissingManifestResourceException))];

    /// <summary>XML 글에 적힌 파일과 자원 파일의 경로는 부르는 자리에 없다(#317). 그래도 진짜 코드가 쓴 것이면 없는 것으로 보이고, 없었다고 적힌다. 적지 않으면 틀린 코드를 잡은 것으로 센다.</summary>
    [TestMethod]
    [DynamicData(nameof(Opened))]
    public void Missing_file_that_dotnet_opens_by_itself_is_noted(string name, string file, string missing)
    {
        Assert.AreEqual("real", Plain.Value.Of("do " + name).Answer);
        Assert.AreEqual((missing, "withheld written/" + file), Alone.Value.Of("do " + name));
    }

    /// <summary>
    /// 이 실행이 만든 링크나 전부터 있던 링크를 지나 보아도, 바로 볼 때와 답이 같고 적히는 것이 같다(#317). 링크의 시각은 가리키는 것이 언제 바뀌었는지 말해 주지 않는다.
    /// 적는 이름은 링크가 아니라 남은 것의 이름이다(초안 밖 가정): 까닭은 "이 명령 동안 바뀌었다"인데, 바뀐 것은 링크가 아니다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(ThroughLinks))]
    public void What_is_seen_through_a_link_is_noted_as_when_seen_directly(string kind, string work, string direct)
    {
        Needs(work);
        var (answer, seen) = Guarded.Value.Of(kind, direct);
        Assert.AreEqual((Here(answer), Here(seen)), Guarded.Value.Of(kind, work));

        // 일마다 제 폴더가 있다.
        string Here(string text) => text.Replace($"{kind}/{direct}", $"{kind}/{work}", StringComparison.Ordinal);
    }

    static IEnumerable<(string Kind, string Work, string Direct)> ThroughLinks =>
        from work in (IEnumerable<(string Name, string Direct)>)[("LinkRead", "Read"), ("LinkOpenToRead", "OpenToRead"), ("LinkList", "List"), ("LinkReadInside", "Read"), ("LinkReadTwice", "Read"), ("LinkReadByRelativePath", "Read"), ("LinkOverwrite", "Overwrite"), ("LinkReadOld", "Read")]
        from kind in Kinds.Where(kind => kind.Key is not ("full" or "blank") && kind.Value.Contains(work.Name) && kind.Value.Contains(work.Direct))
        select (kind.Key, work.Name, work.Direct);

    /// <summary>사본에 있어도, 진짜 코드가 고친 뒤에 베껴진 것이면 그 답이 들어 있다. 보면 적는다. 사본에만 있는 것은 이 실행을 준비하며 넣은 것이다.</summary>
    [TestMethod]
    [DataRow("late", "left copy/late")]
    [DataRow("plugin.dll", "")]
    public void Copy_that_holds_the_answer_of_the_real_code_is_noted(string file, string seen) => Assert.AreEqual(("went on", seen), Alone.Value.Of("tell see=s:@/copy/" + file));

    /// <summary>허락한 폴더는 지금 내용의 사본으로 쓴다. 진짜 폴더에는 새 것도 생기지 않는다.</summary>
    [TestMethod]
    [DynamicData(nameof(EveryAllowed))]
    public void Allowed_folder_is_used_as_a_copy(string work)
    {
        Assert.AreEqual(Of(work).Full, Guarded.Value.Of("allowed", work).Answer);
        Assert.AreEqual("", Guarded.Value.ChangedOf("allowed", work));
        Assert.AreEqual("", Guarded.Value.NewOf("allowed", work));
    }

    /// <summary>베껴 둔 것을 놓지 못하면 막는다. 반쯤 놓인 것을 읽게 할 수 없다.</summary>
    [TestMethod]
    public void Allowed_folder_that_cannot_be_copied_is_not_used() =>
        StringAssert.StartsWith(Broken.Value.Of("tell see=s:@/allowed/none").Answer, "stopped: use allowed, which could not be copied for this run (", StringComparison.Ordinal);

    [TestMethod]
    [DynamicData(nameof(Suggestions))]
    public void Suggested_folder_is_written_as_a_project_file_reads_it(string folder, string? suggested) =>
        Assert.AreEqual($"stopped: change odd/{folder}/file{(suggested is null ? "" : $" [{Folders}odd/{suggested}]")}", SuggestionOf(folder));

    /// <summary>권한 글을 프로젝트 파일에 붙이면 MSBuild가 그 폴더의 이름을 돌려준다. 시작하는 데 시간이 드는 프로그램이라 한 번에 묻는다.</summary>
    [TestMethod]
    public void Suggested_folder_reads_back_from_a_project_file()
    {
        string[] folders = [.. Suggestions.Where(static row => row.Suggested is not null).Select(static row => row.Folder)];
        var suggested = folders.Select(static folder => SuggestionOf(folder).Split(Folders, 2) is [_, var rest] ? rest[..^1] : "").Index().ToList();
        var work = Directory.CreateTempSubdirectory("proofmark-suggested-");
        try
        {
            var project = Path.Combine(work.FullName, "suggested.proj");
            File.WriteAllText(project, $"<Project><PropertyGroup>{string.Concat(suggested.Select(static one => $"<Folder{one.Index}>{one.Item}</Folder{one.Index}>"))}</PropertyGroup><ItemGroup>{string.Concat(suggested.Select(static one => $"<Read Include=\"{one.Index}\" Folder=\"$(Folder{one.Index})\" />"))}</ItemGroup></Project>");
            ProcessStartInfo start = new("dotnet", ["msbuild", project, "-nologo", "-getItem:Read"]) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
            using var process = Process.Start(start)!;
            var said = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert.AreEqual(0, process.ExitCode, said);
            Assert.AreEqual(string.Join("\n", folders.Select(static folder => "odd/" + folder)), string.Join("\n", JsonDocument.Parse(said).RootElement.GetProperty("Items").GetProperty("Read").EnumerateArray().Select(static one => one.GetProperty("Folder").GetString())));
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    /// <summary>감싸지 않은 코드가 언제 원본을 읽는지 모르는 앱에서는, 보낸 것의 원본을 아무도 읽지 못한다. 그래도 이 실행의 답은 같다.</summary>
    [TestMethod]
    [DynamicData(nameof(EveryLeft))]
    public void Hiding_what_was_left_changes_no_answer(string work)
    {
        Assert.AreEqual(Of(work).Blank, Hidden.Value.Of("left", work).Answer);
        Assert.AreEqual("", Hidden.Value.ChangedOf("left", work));
    }

    /// <inheritdoc cref="Hiding_what_was_left_changes_no_answer"/>
    [TestMethod]
    public void Hidden_original_cannot_be_read_by_code_that_tells_nothing()
    {
        Assert.AreEqual("real", Alone.Value.Of("do ReadUnseen").Answer);
        Assert.AreEqual(nameof(IOException), Hidden.Value.Of("do ReadUnseen").Answer);
    }

    /// <summary>바깥에 새로 만든 것은 모두 적어, CLI가 끝난 뒤에 지운다. 전부터 있던 것은 적지 않는다: 적으면 사용자의 것이 지워진다. 사본과 임시 폴더는 통째로 지우므로 적지 않는다.</summary>
    [TestMethod]
    public void Everything_made_outside_is_listed_for_removal_and_nothing_else()
    {
        var world = Guarded.Value;
        Assert.AreEqual("", string.Join("\n", world.After.Keys.Where(name => !world.Before.ContainsKey(name) && name.Split('/')[0] is not ("copy" or "temporary") && !world.Made.Contains(name))), "These would stay.");
        Assert.AreEqual("", string.Join("\n", world.Made.Where(name => world.Before.ContainsKey(name) || name.Split('/')[0] is "copy" or "temporary")), "These are not this run's to remove.");
        Assert.Contains("old/New/other-moved", world.Made);
        // 이 실행이 무엇을 하든, 전부터 있던 것은 끝까지 그대로다.
        foreach (var (name, was) in Alone.Value.Before) Assert.AreEqual(was, Alone.Value.After.GetValueOrDefault(name), name);
        // SQLite는 이 이름들로도 쓴다.
        foreach (var name in (string[])["", "-journal", "-wal", "-shm"]) Assert.Contains("old/fresh.db" + name, Alone.Value.Made);
    }

    /// <summary>막은 일은 앱이 예외를 삼켜도 CLI가 읽을 파일에 남는다.</summary>
    [TestMethod]
    public void Every_stop_is_listed_for_the_command()
    {
        var expected = Kinds.Keys.Except(["full", "blank"]).SelectMany(kind => Kinds[kind], (kind, work) => Guarded.Value.Of(kind, work).Answer).Where(static answer => answer.StartsWith("stopped: ", StringComparison.Ordinal)).Distinct();
        Assert.AreEqual(string.Join("\n", expected.Order(StringComparer.Ordinal)), string.Join("\n", Guarded.Value.Stops.Order(StringComparer.Ordinal)));
    }

    /// <summary>테스트가 보는 예외도 무엇을 하려 했는지 말한다.</summary>
    [TestMethod]
    public void Exception_says_what_was_stopped() => StringAssert.StartsWith(Alone.Value.Of("do Message").Answer, "Proofmark stopped this test from trying to change old/kept. ", StringComparison.Ordinal);

    /// <summary>
    /// .NET이 이름을 지은 것은 만든 뒤에 알려도 제 것이다. 제 임시 폴더에서는, 감싸지 않은 코드(프레임워크, 네이티브 라이브러리)가 만든 것도 제 것이다. 바깥의 제 폴더에 남이 둔 것은 지우지 않는다. 제 임시 폴더에 만든 링크를 거쳐 바깥의
    /// 것을 바꿀 수 없고, 링크를 지워도 가리키던 것은 남는다. 감싸지 않은 프레임워크에 넘기는 폴더에서는 보낸 것만 이 실행의 것이고, 진짜 코드가 쓴 다른 것(late)은 보이지 않는다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Extras))]
    public void Own_things_and_links_to_others_are_told_apart(string name, string answer) => Assert.AreEqual(answer, Alone.Value.Of("do " + name).Answer);

    [TestMethod]
    [DynamicData(nameof(Outsides))]
    public void Thing_outside_is_stopped_and_what_stays_inside_is_not(string told, string answer) => Assert.AreEqual(answer.Replace("HERE", Environment.MachineName, StringComparison.Ordinal), Alone.Value.Of("tell " + told).Answer);

    /// <summary>드라이버가 여는 데이터베이스 파일도 파일의 규칙을 따른다. 보낼 것이면 여는 이름을 바꾼다.</summary>
    [TestMethod]
    [DynamicData(nameof(Databases))]
    public void Database_file_follows_the_rules_of_files(string told, string answer) => Assert.AreEqual(answer, Alone.Value.Of("tell " + told).Answer);

    /// <summary>이 실행이 스스로 연 서버에는 어떻게 불러도 닿는다. 다른 프로그램의 서버에는 닿지 않는다. 제 서버가 닫힌 뒤 다른 프로그램이 같은 포트를 얻어도 그렇다.</summary>
    [TestMethod]
    [DynamicData(nameof(Nets))]
    public void Only_the_servers_of_this_run_are_reached(string name, string plain, string guarded)
    {
        Assert.AreEqual(plain, Plain.Value.Of("net " + name).Answer);
        Assert.AreEqual(guarded, Alone.Value.Of("net " + name).Answer);
    }

    /// <summary>허락한 서버의 이름과 포트. 포트를 적었으면 그 포트만이다.</summary>
    [TestMethod]
    [DynamicData(nameof(NamedServers))]
    public void Server_allowed_by_name_is_the_only_one(string told, string answer) => Assert.AreEqual(answer, Named.Value.Of("tell " + told).Answer);

    /// <inheritdoc cref="Server_allowed_by_name_is_the_only_one"/>
    [TestMethod]
    [DynamicData(nameof(AddressedServers))]
    public void Server_allowed_by_address_is_the_only_one(string told, string answer) => Assert.AreEqual(answer, Addressed.Value.Of("tell " + told).Answer);

    /// <summary>허락한 서버에는 드라이버가 정말 잇고, 허락한 포트에서는 정말 듣는다.</summary>
    [TestMethod]
    public void Allowed_server_really_answers()
    {
        Assert.AreEqual("other", Addressed.Value.Of("net DriverConnect").Answer);
        Assert.AreEqual("mine", Addressed.Value.Of("net FixedPort").Answer);
        Assert.AreEqual(1, Addressed.Value.Reached);
    }

    /// <summary>허락하지 않은 서버에는 한 번도 잇지 않았다. 변수가 없으면 잇는다.</summary>
    [TestMethod]
    public void Server_that_is_not_allowed_is_never_reached()
    {
        foreach (var world in Worlds.Where(static world => world != Plain && world != Addressed)) Assert.AreEqual(0, world.Value.Reached);
        Assert.IsGreaterThan(0, Plain.Value.Reached);
    }

    /// <summary>알리지 않은 일과, 그때 하려던 일과, 허락하려면 적을 속성.</summary>
    static IEnumerable<(string Name, string Plain, string Stop)> Unseen =>
    [
        ("UnseenConnect", "other", "stopped: connect a socket to 127.0.0.1:OTHERS"),
        ("UnseenAccept", "went on", "stopped: listen on a socket at 127.0.0.1:FREE [" + Hosts + "localhost:FREE]"),
        ("UnseenLoad", "Stranger", "stopped: load outside/Stranger.dll, an assembly from outside the build output"),
    ];

    /// <summary>감싸지 않은 프레임워크가 스스로 하는 일은 던져서 막을 수 없다. 일이 일어나기 전에 프로세스를 끝내고, 까닭을 표준 오류와 CLI가 읽을 파일에 남긴다.</summary>
    [TestMethod]
    [DynamicData(nameof(Unseen))]
    public void Thing_that_nobody_told_ends_the_process_first(string name, string plain, string stop)
    {
        Assert.AreEqual(plain, Plain.Value.Of("net " + name).Answer);
        var world = Ending[name].Value;
        Assert.IsTrue(world.Ended("net " + name), "The program went on.");
        Assert.AreNotEqual(0, world.ExitCode);
        Assert.AreEqual(stop, string.Join("\n", world.Stops));
        StringAssert.Contains(world.Without(world.Errors), ResultFormat.StoppedMark + stop["stopped: ".Length..].Split(" [")[0], StringComparison.Ordinal);
    }

    /// <summary>변수가 없는 보통 실행에서는 아무도 듣지 않고, 모든 일이 진짜로 일어난다.</summary>
    [TestMethod]
    [DynamicData(nameof(Usual))]
    public void Without_the_variables_everything_really_happens(string kind, string work)
    {
        Assert.AreEqual((kind == "full" ? Of(work).Full : Of(work).Blank, ""), Plain.Value.Of(kind, work));
        if (kind == "blank") return;
        // 막히는 일은 정말로 있던 것을 바꾸는 일이다. 여러 파일을 푸는 것만, 같은 이름이 들었는지 미리 알 수 없어 막는다.
        var changed = Plain.Value.ChangedOf(kind, work);
        Assert.AreEqual(Of(work).Stop is null || work == "UnzipOver", changed.Length == 0, changed);
    }

    /// <inheritdoc cref="Without_the_variables_everything_really_happens"/>
    [TestMethod]
    public void Without_the_variables_nobody_listens()
    {
        Assert.AreEqual("False False", Plain.Value.Watched);
        Assert.AreEqual("True True", Guarded.Value.Watched);
    }

    /// <summary>막은 일이 말하는 속성은, 적으면 CLI(AllowedPlaces)가 받는 것이어야 한다. CLI는 모든 주소나 이 컴퓨터를 뜻하면서 포트가 없는 것을 거절한다. 정말 받는지는 CLI의 AllowedPlacesTests가 본다.</summary>
    [TestMethod]
    [DynamicData(nameof(Refusable))]
    public void Setting_that_a_stop_names_is_not_one_that_the_command_refuses(string told)
    {
        var answer = Alone.Value.Of("tell " + told).Answer;
        StringAssert.StartsWith(answer, "stopped: ", StringComparison.Ordinal);
        foreach (var refused in (string[])["0.0.0.0]", "[::]]", "localhost]", "127.0.0.1]"]) Assert.DoesNotContain(Hosts + refused, answer);
    }

    static IEnumerable<string> Refusable => ["host=p:0.0.0.0:8080 | block:listen on a socket", "host=p:[::]:8080 | block:listen on a socket", "name-record=s:localhost", "name-record=s:127.0.0.1"];

    /// <summary>공급자마다 서버를 다르게 적는다. 확실하지 않으면 모르는 것이다.</summary>
    [TestMethod]
    [DataRow("db", "db", null)]
    [DataRow(" db ", "db", null)]
    [DataRow("db:5432", "db", 5432)]
    [DataRow("tcp:db,1433", "db", 1433)]
    [DataRow("tcp://db:5432", "db", 5432)]
    [DataRow(@"db\SQLEXPRESS", "db", null)]
    [DataRow(@"db\SQLEXPRESS,1433", "db", 1433)]
    [DataRow(".", "localhost", null)]
    [DataRow("(local)", "localhost", null)]
    [DataRow("127.0.0.1:5432", "127.0.0.1", 5432)]
    [DataRow("[::1]:5432", "::1", 5432)]
    [DataRow("::1", "::1", null)]
    [DataRow(null, null, null)]
    [DataRow("", null, null)]
    [DataRow("db,port", null, null)]
    [DataRow("db1;db2", null, null)]
    [DataRow("db1/db2", null, null)]
    public void Server_of_a_connection_is_read_as_its_provider_writes_it(string? source, string? host, int? port)
    {
        var server = StubAllowed.Server(source);
        Assert.AreEqual(host, server?.Host);
        Assert.AreEqual(port, server?.Port);
    }

    /// <summary>소켓의 사건이 적는 주소는 .NET의 SocketAddress가 만든 글자다.</summary>
    [TestMethod]
    [DataRow("192.0.2.1:80")]
    [DataRow("127.0.0.1:65535")]
    [DataRow("0.0.0.0:0")]
    [DataRow("[::1]:5432")]
    [DataRow("[2001:db8::7]:258")]
    [DataRow("[::ffff:192.0.2.1]:443")]
    public void Address_in_an_event_is_read_back(string text)
    {
        var point = IPEndPoint.Parse(text);
        Assert.AreEqual(point, StubAllowed.EndPoint(point.Serialize().ToString()));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("Unix:110:{47,116,109,112}")]
    [DataRow("InterNetwork:16:{0,80,192}")]
    [DataRow("InterNetwork:16:{0,80,192,0,2,x}")]
    public void Address_that_is_no_address_is_not_known(string? text) => Assert.IsNull(StubAllowed.EndPoint(text));
}
