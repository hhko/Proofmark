using System.Globalization;
using System.IO.Enumeration;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226: 틀린 코드를 돌릴 때, 진짜 코드가 만든 폴더와 테스트 프로젝트가 허락한 폴더는 그 실행만의 자리로 보낸다. 사용자의 코드는 그것을 몰라야 한다. .NET이 돌려주는 경로에 그 자리가 보이면, 상대 경로를 셈하거나
/// (<c>Path.GetRelativePath</c>) 앞부분을 잘라 내거나 옮긴 객체를 이어서 쓰는 코드는 틀리지 않았어도 다른 답을 낸다. 거기서 기호 링크나 연 손잡이로 밖에 나가, 이 실행의 것이 아닌 파일을 바꿀 수도 없어야 한다. 감싸는 쪽
/// (<see cref="DiskProbe"/>)과 보내고 막는 쪽(엔진의 StubShadow, OutsideGuard)이 함께 지키는 일이라 작은 프로그램을 감싸 엔진과 함께 자식 프로세스로 돌리고, 감싸지 않은 같은 프로그램이 보통 폴더에서 내는 답과 견준다.
/// </summary>
[TestClass]
public sealed class SentPathTests
{
    /// <summary>자식 프로그램. 어셈블리의 이름이 이 시험과 같아 엔진의 internal을 쓴다. 인자는 뿌리 폴더, 폴더의 종류들, 일들이다. 일마다 답을 한 줄로 말한다.</summary>
    const string Program = """
        namespace Outside;

        using System.Collections.Concurrent;
        using System.Collections.Generic;
        using System.IO;
        using System.IO.Enumeration;
        using System.Linq;
        using System.Net;
        using System.Net.Mail;
        using System.Reflection;
        using System.Resources;
        using System.Security.AccessControl;
        using System.Security.Principal;
        using System.Text.Json;
        using System.Threading.Tasks;
        using System.Xml;
        using System.Xml.Linq;
        using System.Xml.Resolvers;
        using System.Xml.Schema;
        using Microsoft.Win32.SafeHandles;

        // folder는 틀린 코드를 돌릴 때 그 실행만의 자리로 가는 폴더이고, aside는 그러지 않는 제 폴더이고, old는 이 실행의 것이 아닌 폴더다. folder에는 "one"이라고 적힌 file과 deep/leaf가, old에는 "real"이라고 적힌 file이 있다. 본 것을
        // 글자로 돌려준다.
        public abstract class Work(string folder, string aside)
        {
            protected readonly string folder = folder, aside = aside, file = Path.Combine(folder, "file"), free = Path.Combine(folder, "free"), asideFile = Path.Combine(aside, "file"), asideFree = Path.Combine(aside, "free");
            // 옮겨 갈 자리.
            protected readonly string next = Path.Combine(folder, "next"), asideNext = Path.Combine(aside, "next");

            protected static string Written(string path, string content) { File.WriteAllText(path, content); return path; }
            protected static string Said(IEnumerable<string> found) => "[" + string.Join(" ", found.Order(StringComparer.Ordinal)) + "]";
            protected static string Said(FileSystemInfo info) => $"{info.FullName} {info.Name} {info} {info.Exists}";
            protected static string RelativeTo(string path) => Path.GetRelativePath(Environment.CurrentDirectory, path);
            protected static string As(string? found, string written) => found == written ? "same" : found ?? "none";
            // 그 이름의 링크가 가리키는 곳과, 그 이름에 무엇이 있는가.
            protected static string Named(string path) => $"{new FileInfo(path).LinkTarget ?? "none"} {Path.Exists(path)}";
            protected static string Content(string path) { try { return File.ReadAllText(path); } catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException) { return "nothing"; } }
            // 부른 줄 말고 예외가 스스로 말하는 줄들.
            protected static string TextOf(Exception error) => string.Join(' ', error.ToString().Split('\n').Select(line => line.Trim()).Where(line => !line.StartsWith("at ", StringComparison.Ordinal)));

            protected static void MoveBy(string way, string from, string to)
            {
                switch (way)
                {
                    case "Move": File.Move(from, to); break;
                    case "MoveOver": File.Move(from, to, overwrite: true); break;
                    case "MoveTo": new FileInfo(from).MoveTo(to); break;
                    case "MoveToOver": new FileInfo(from).MoveTo(to, overwrite: true); break;
                    case "MoveFolder": Directory.Move(from, to); break;
                    case "MoveFolderTo": new DirectoryInfo(from).MoveTo(to); break;
                    default: throw new InvalidOperationException(way);
                }
            }

            // 파일의 시각과 속성. 하나라도 달라지면 다른 글자다.
            static string Stamp(string path)
            {
                FileInfo info = new(path);
                return $"{info.Attributes} {info.CreationTimeUtc.Ticks} {info.LastAccessTimeUtc.Ticks} {info.LastWriteTimeUtc.Ticks} {(OperatingSystem.IsWindows() ? "" : $"{info.UnixFileMode}")}";
            }

            // 연 손잡이로 그 파일의 속성이나 시각을 바꾼다.
            protected static string Set(string way, SafeFileHandle opened, string path)
            {
                var was = Stamp(path);
                DateTime time = new(1999, 1, 2, 3, 4, 5, way.EndsWith("Utc", StringComparison.Ordinal) ? DateTimeKind.Utc : DateTimeKind.Local);
                try
                {
                    switch (way)
                    {
                        case "SetAttributes": File.SetAttributes(opened, OperatingSystem.IsWindows() ? FileAttributes.Hidden : FileAttributes.ReadOnly); break;
                        case "SetCreationTime": File.SetCreationTime(opened, time); break;
                        case "SetCreationTimeUtc": File.SetCreationTimeUtc(opened, time); break;
                        case "SetLastAccessTime": File.SetLastAccessTime(opened, time); break;
                        case "SetLastAccessTimeUtc": File.SetLastAccessTimeUtc(opened, time); break;
                        case "SetLastWriteTime": File.SetLastWriteTime(opened, time); break;
                        case "SetLastWriteTimeUtc": File.SetLastWriteTimeUtc(opened, time); break;
                        case "SetUnixFileMode": File.SetUnixFileMode(opened, UnixFileMode.UserRead); break;
                        default: throw new InvalidOperationException(way);
                    }
                }
                catch (Exception error) when (StubBlockedException.In(error) is not null && Stamp(path) != was)
                {
                    return "stopped after it was changed";
                }

                return Stamp(path) == was ? "same" : "changed";
            }
        }

        // folder를 읽기만 하는 일. 모두 같은 폴더를 본다.
        public sealed class Reads(string folder, string aside) : Work(folder, aside)
        {
            // 폴더의 목록
            public string GetFiles() => Said(Directory.GetFiles(folder));
            public string GetFilesBelow() => Said(Directory.GetFiles(folder, "*", SearchOption.AllDirectories));
            public string EnumerateFiles() => Said(Directory.EnumerateFiles(folder));
            public string GetDirectories() => Said(Directory.GetDirectories(folder));
            public string EnumerateDirectories() => Said(Directory.EnumerateDirectories(folder, "*", new EnumerationOptions { RecurseSubdirectories = true }));
            public string GetEntries() => Said(Directory.GetFileSystemEntries(folder));
            public string EnumerateEntries() => Said(Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories));
            // .NET은 받은 글자 뒤에 이름을 붙여 돌려준다.
            public string GetFilesBySlash() => Said(Directory.GetFiles(folder + Path.DirectorySeparatorChar));
            public string GetFilesByDots() => Said(Directory.GetFiles(Path.Combine(folder, "deep", "..")));
            public string GetFilesByRelativePath() => Said(Directory.GetFiles(RelativeTo(folder)));
            public string GetFilesByCase() => GetFilesOf(folder.ToUpperInvariant());
            public string GetFilesByOtherSlash() => GetFilesOf(folder.Replace(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            static string GetFilesOf(string other) => Said(Directory.GetFiles(other).Select(found => found.Replace(other, "@", StringComparison.Ordinal)));
            public string InfoGetFiles() => Said(new DirectoryInfo(folder).GetFiles().Select(found => $"{found.FullName} {found} {found.DirectoryName} {found.Directory!.FullName}"));
            public string InfoGetFilesByRelativePath() => Said(new DirectoryInfo(RelativeTo(folder)).GetFiles().Select(found => $"{found.FullName} {found}"));
            public string InfoGetDirectories() => Said(new DirectoryInfo(folder).GetDirectories().Select(found => $"{found.FullName} {found} {found.Parent!.FullName}"));
            public string InfoEnumerateFiles() => Said(new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Select(found => found.FullName));
            public string InfoEnumerateEntries() => Said(new DirectoryInfo(folder).EnumerateFileSystemInfos().Select(found => found.FullName));

            public string RelativePaths() => Said(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(found => Path.GetRelativePath(folder, found)));
            public string InfoRelativePaths() => Said(new DirectoryInfo(folder).GetFiles("*", SearchOption.AllDirectories).Select(found => Path.GetRelativePath(folder, found.FullName)));
            public string ReadFound() => string.Concat(Directory.GetFiles(folder).Select(File.ReadAllText));

            // 다른 폴더에 같은 모양으로 베낀다.
            public string Mirror()
            {
                foreach (var found in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                {
                    var to = Path.Combine(asideFree, Path.GetRelativePath(folder, found));
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    File.Copy(found, to);
                }

                return Said(Directory.GetFiles(asideFree, "*", SearchOption.AllDirectories));
            }

            // 연 것이 말하는 경로
            public string OpenName() { using var opened = File.OpenRead(file); return opened.Name; }
            public string InfoOpenName() { using var opened = new FileInfo(file).Open(FileMode.Open); return opened.Name; }
            public string StreamName() { using var opened = new FileStream(file, FileMode.Open, FileAccess.Read); return opened.Name; }
            public string MissingFile() { try { return File.ReadAllText(free); } catch (FileNotFoundException error) { return $"{error.FileName} {error.Message}"; } }
            public string MissingFolder() { try { return Said(Directory.GetFiles(free)); } catch (DirectoryNotFoundException error) { return error.Message; } }
            public string MissingFileText() { try { return File.ReadAllText(free); } catch (FileNotFoundException error) { return TextOf(error); } }
            public string MissingFolderText() { try { return Said(Directory.GetFiles(free)); } catch (DirectoryNotFoundException error) { return $"{error.DirectoryPath} {TextOf(error)}"; } }
            public string MissingFolderOfFile() { try { return File.ReadAllText(Path.Combine(free, "leaf")); } catch (DirectoryNotFoundException error) { return $"{error.DirectoryPath} {TextOf(error)}"; } }
            public string MissingFolderWhen() { try { return Said(Directory.GetFiles(free)); } catch (DirectoryNotFoundException error) when (error.DirectoryPath == free) { return "caught"; } catch (DirectoryNotFoundException error) { return error.Message; } }
            public string MissingFileWhen() { try { return File.ReadAllText(free); } catch (FileNotFoundException error) when (error.FileName == free && error.Message.Contains(free, StringComparison.Ordinal)) { return "caught"; } catch (FileNotFoundException error) { return error.Message; } }
            public string MissingFileAwaited() => Awaited().GetAwaiter().GetResult();
            async Task<string> Awaited() { try { return await File.ReadAllTextAsync(free); } catch (FileNotFoundException error) when (error.FileName == free) { return $"{error.FileName} {error.Message}"; } }
            public string MissingFileWaited() { try { return File.ReadAllTextAsync(free).Result; } catch (AggregateException error) { return $"{error.Message} {error.InnerException!.Message}"; } }
            public string MissingFileOfTask() { var read = File.ReadAllTextAsync(free); ((IAsyncResult)read).AsyncWaitHandle.WaitOne(); return $"{read.Status} {read.Exception!.InnerException!.Message}"; }
            // 이것은 Task를 돌려주기 전에 던진다.
            public string MissingBytes() { try { return $"{File.ReadAllBytesAsync(free).Status}"; } catch (FileNotFoundException error) { return error.Message; } }
            public string MissingFilesTogether() { try { return string.Concat(Task.WhenAll(File.ReadAllTextAsync(free), File.ReadAllTextAsync(file), File.ReadAllTextAsync(free + "2")).Result); } catch (AggregateException error) { return string.Join(' ', error.InnerExceptions.Select(one => one.Message)); } }
            public string MissingLinesAwaited() => Lines().GetAwaiter().GetResult();
            async Task<string> Lines() { try { await foreach (var line in File.ReadLinesAsync(free)) return line; return ""; } catch (FileNotFoundException error) { return error.Message; } }
            public string FullNameByReflection() => (string)typeof(FileInfo).GetProperty("FullName")!.GetValue(new FileInfo(file))!;
            // 경로를 적은 글자는 파일이 아니다. 글자로 읽는다.
            public string CharsByReflection() => string.Concat(Enumerable.Range(0, file.Length).Select(at => typeof(string).GetProperty("Chars")!.GetValue(file, [at])));
        }

        // folder를 바꾸는 일. 일마다 제 폴더가 있다.
        public sealed class Writes(string folder, string aside) : Work(folder, aside)
        {
            // 제네릭 형식으로 보는 목록
            public string GenericEnumerable() => Said(new FileSystemEnumerable<string>(ChangedDeep(), (ref FileSystemEntry entry) => entry.ToFullPath()));
            public string GenericEnumerator() { List<string> found = []; using (var lister = new Lister(ChangedDeep())) while (lister.MoveNext()) found.Add(lister.Current); return Said(found); }
            string ChangedDeep() { var deep = Path.Combine(folder, "deep"); File.Delete(Path.Combine(deep, "leaf")); return Path.GetDirectoryName(Written(Path.Combine(deep, "new"), "new"))!; }
            sealed class Lister(string at) : FileSystemEnumerator<string>(at) { protected override string TransformEntry(ref FileSystemEntry entry) => entry.ToFullPath(); }

            // 경로가 그 이름의 인자나 다른 글 안에 있어, .NET이 스스로 여는 파일
            public string ResourcesByBaseName()
            {
                var at = Path.Combine(folder, "made.resources");
                using (var made = new ResourceWriter(at)) made.AddResource("key", "mine");
                return ResourceManager.CreateFileBasedResourceManager(at[..^".resources".Length], ".", null).GetString("key")!;
            }

            public string SchemaByLocation() => Schema("urn:a", static (validator, info, at) => validator.ValidateElement("a", "urn:a", info, null, null, "urn:a " + at, null));
            public string SchemaByNoNamespaceLocation() => Schema("", static (validator, info, at) => validator.ValidateElement("a", "", info, null, null, null, at));
            string Schema(string space, Action<XmlSchemaValidator, XmlSchemaInfo, string> validate)
            {
                var at = Written(Path.Combine(folder, "made.xsd"), $"<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'{(space.Length == 0 ? "" : $" targetNamespace='{space}'")}><xs:element name='a' type='xs:int'/></xs:schema>");
                XmlNamespaceManager names = new(new NameTable());
                XmlSchemaValidator validator = new(names.NameTable!, new(), names, XmlSchemaValidationFlags.ProcessSchemaLocation) { XmlResolver = new XmlUrlResolver() };
                XmlSchemaInfo info = new();
                validator.Initialize();
                validate(validator, info, new Uri(at).AbsoluteUri);
                return info.SchemaElement?.Name ?? "none";
            }

            // XML의 주소를 푸는 .NET의 객체를 물려받거나 감싸, .NET이 물은 주소를 .NET에 되맡기는 사용자의 형식.
            sealed class Own : XmlUrlResolver { public override Uri ResolveUri(Uri? b, string? r) => base.ResolveUri(b, r); }
            // 허락하는 폴더의 것만 연다.
            sealed class OwnOpening(string within) : XmlUrlResolver
            {
                public override object? GetEntity(Uri address, string? role, Type? type) => base.GetEntity(Checked(address), role, type);
                public override async Task<object> GetEntityAsync(Uri address, string? role, Type? type) { await Task.Yield(); return await base.GetEntityAsync(Checked(address), role, type); }
                Uri Checked(Uri address) => address.LocalPath.StartsWith(within, StringComparison.Ordinal) ? address : throw new InvalidOperationException(address.LocalPath);
            }

            sealed class Wrapping(XmlResolver inner) : XmlResolver { public override object? GetEntity(Uri address, string? role, Type? type) => inner.GetEntity(address, role, type); }
            public string DtdByOwnResolver() => Dtd(new Own());
            public string DtdByOwnOpening() => Dtd(new OwnOpening(folder));
            public string DtdByOwnOpeningLater() => Dtd(new OwnOpening(folder), isLater: true);
            public string DtdByWrappedResolver() => Dtd(new Wrapping(new XmlUrlResolver()));
            public string DtdByWrappedOwnOpening() => Dtd(new Wrapping(new OwnOpening(folder)));
            // 미리 담은 것의 주소는 이름일 뿐이다.
            public string DtdByPreloaded() { XmlPreloadedResolver held = new(new XmlUrlResolver()); held.Add(new Uri(Path.Combine(folder, "made.dtd")), "<!ENTITY word 'held'>"); return Dtd(held); }
            string Dtd(XmlResolver opener, bool isLater = false)
            {
                Written(Path.Combine(folder, "made.dtd"), "<!ENTITY word 'mine'>");
                using var read = XmlReader.Create(Written(Path.Combine(folder, "made.xml"), "<!DOCTYPE a SYSTEM 'made.dtd'><a>&word;</a>"), new() { DtdProcessing = DtdProcessing.Parse, XmlResolver = opener, Async = isLater });
                return (isLater ? XElement.LoadAsync(read, LoadOptions.None, default).GetAwaiter().GetResult() : XElement.Load(read)).Value;
            }

            // 주소만 다루고 열지 않는다.
            public string AddressOnly() { XmlUrlResolver opener = new(); var beside = opener.ResolveUri(new Uri(file), "free"); return $"{beside.LocalPath} {opener.SupportsType(beside, typeof(Stream))}"; }
            // 받은 주소를 적어 두었다가 그대로 돌려준다. 이 메서드를 부르는 리플렉션이 답의 경로를 사용자의 것으로 되돌려 놓으므로, 여기서 견주어 말한다.
            public string AddressOfRequest() => As(WebRequest.Create(new Uri(file)).RequestUri.LocalPath, file);
            public string AddressOfMailView() { using AlternateView view = new(Stream.Null) { BaseUri = new(file) }; return As(view.BaseUri!.LocalPath, file); }

            public string DeleteFound() { foreach (var found in Directory.GetFiles(folder)) File.Delete(found); return $"{File.Exists(file)} {Said(Directory.GetFiles(folder))}"; }
            public string InfoDeleteFound() { foreach (var found in new DirectoryInfo(folder).EnumerateFiles()) found.Delete(); return $"{File.Exists(file)} {Said(Directory.GetFiles(folder))}"; }

            // 만든 것이 말하는 경로
            public string CopyTo() => Said(new FileInfo(file).CopyTo(free));
            public string CopyToByRelativePath() => Said(new FileInfo(file).CopyTo(RelativeTo(free)));
            public string CopyIn() => Said(new FileInfo(Written(asideFile, "one")).CopyTo(free));
            public string CopyOut() => Said(new FileInfo(file).CopyTo(asideFree));
            public string Replace() => Said(new FileInfo(file).Replace(Written(free, "old"), null));
            public string CreateDirectory() => Said(Directory.CreateDirectory(free));
            public string CreateDirectoryThere() { Directory.CreateDirectory(free); return Said(Directory.CreateDirectory(free)); }
            public string CreateDirectoryBySlash() => Said(Directory.CreateDirectory(free + Path.DirectorySeparatorChar));
            public string CreateDirectoryByRelativePath() => Said(Directory.CreateDirectory(RelativeTo(free)));
            public string CreateSubdirectory() => Said(new DirectoryInfo(folder).CreateSubdirectory("free"));
            public string CreateName() { using var made = File.Create(free); return made.Name; }
            public string WriterName() { using var opened = new StreamWriter(free); return ((FileStream)opened.BaseStream).Name; }

            // 옮긴 객체는 새 자리를 가리킨다. 보내는 쪽과 받는 쪽이 저마다 folder이거나 aside다.
            public string MoveInside() => Move(file, free);
            public string MoveIn() => Move(Written(asideFile, "one"), free);
            public string MoveOut() => Move(file, asideFree);
            public string MoveAside() => Move(Written(asideFile, "one"), asideFree);
            public string MoveByRelativePath() => Move(file, RelativeTo(free));
            public string MoveInByRelativePath() => Move(Written(asideFile, "one"), RelativeTo(free));

            static string Move(string from, string to)
            {
                var info = new FileInfo(from);
                info.MoveTo(to);
                return $"{Said(info)} {info.Length} {info.DirectoryName} {info.Directory!.FullName} {File.Exists(from)} {File.ReadAllText(to)}";
            }

            public string MoveOver() { var info = new FileInfo(file); info.MoveTo(Written(free, "old"), overwrite: true); return $"{Said(info)} {info.Length} {File.Exists(file)}"; }
            public string MoveOnto() { var info = new FileInfo(file); try { info.MoveTo(Written(free, "old")); return "moved"; } catch (IOException) { return Said(info); } }
            public string MoveTwice() { var info = new FileInfo(file); info.MoveTo(asideFree); info.MoveTo(free); return $"{Said(info)} {File.Exists(asideFree)} {Said(Directory.GetFiles(folder).Select(found => Path.GetFileName(found)!))}"; }
            public string MoveAndAppend() { var info = new FileInfo(file); info.MoveTo(free); using (var opened = info.AppendText()) opened.Write("+two"); return File.ReadAllText(free); }
            public string MoveAndDelete() { var info = new FileInfo(file); info.MoveTo(free); info.Delete(); return $"{info.Exists} {File.Exists(free)}"; }
            public string MoveOne() { var (one, other) = (new FileInfo(file), new FileInfo(file)); one.MoveTo(free); return $"{one.Name} {other.Name} {other.Exists}"; }

            public string MoveFolderInside() => MoveFolder(Path.Combine(folder, "deep"), free);
            public string MoveFolderIn() => MoveFolder(Path.Combine(aside, "deep"), free);
            public string MoveFolderOut() => MoveFolder(Path.Combine(folder, "deep"), asideFree);
            public string MoveFolderAside() => MoveFolder(Path.Combine(aside, "deep"), asideFree);
            public string MoveFolderByRelativePath() => MoveFolder(Path.Combine(folder, "deep"), RelativeTo(free));

            static string MoveFolder(string from, string to)
            {
                Directory.CreateDirectory(from);
                File.WriteAllText(Path.Combine(from, "leaf"), "leaf");
                var info = new DirectoryInfo(from);
                info.MoveTo(to);
                return $"{Said(info)} {info.Parent!.FullName} {Directory.Exists(from)} {File.ReadAllText(Path.Combine(to, "leaf"))}";
            }

            public string MissingParent() { try { return Written(Path.Combine(free, "leaf"), "mine"); } catch (DirectoryNotFoundException error) { return error.Message; } }
            // 빈 파일은 메타데이터가 없는 DLL로 읽힌다. 예외가 그 파일의 이름을 말한다.
            public string NotAssembly() { try { return AssemblyName.GetAssemblyName(Written(free, "")).FullName; } catch (BadImageFormatException error) { return $"{error.FileName} {TextOf(error)}"; } }
            public string CopyOnto() { try { File.Copy(file, Written(free, "old")); return "copied"; } catch (IOException error) { return error.Message; } }
            // 앞부분은 운영체제가 제 언어로 쓴다.
            public string DeleteFull() { try { Directory.Delete(folder); return "deleted"; } catch (IOException error) { return $"{error.Message.Contains($"'{folder}'", StringComparison.Ordinal)}"; } }

            // 폴더의 목록을 도는 도중에, 볼 수 없는 폴더를 만난다.
            public string DeniedMidway() => Denied(() => Said(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)));
            public string InfoDeniedMidway() => Denied(() => Said(new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Select(found => found.FullName)));
            string Denied(Func<string> list)
            {
                // 폴더의 자리부터 정한다. 막아 둔 사이에 자리가 바뀌면 앞의 자리에 지울 수 없는 폴더가 남는다.
                _ = Directory.GetFiles(folder);
                Deny(Path.Combine(folder, "deep"), true);
                try { return list(); } catch (UnauthorizedAccessException error) { return error.Message; } finally { Deny(Path.Combine(folder, "deep"), false); }
            }

            static void Deny(string path, bool denies)
            {
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(path, denies ? UnixFileMode.None : UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                    return;
                }

                DirectoryInfo info = new(path);
                var security = info.GetAccessControl();
                FileSystemAccessRule rule = new(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
                if (denies) security.AddAccessRule(rule); else security.RemoveAccessRule(rule);
                info.SetAccessControl(security);
            }

            // FileInfo와 DirectoryInfo는 처음 본 것을 기억하고, Refresh를 부르거나 스스로 바꾸면 다시 본다.
            public string Remembered() { var info = new FileInfo(file); var was = info.Length; File.WriteAllText(file, "longer"); var same = info.Length; info.Refresh(); return $"{was} {same} {info.Length}"; }
            public string RememberedExists() { var info = new FileInfo(free); var was = info.Exists; File.WriteAllText(free, "mine"); var same = info.Exists; info.Refresh(); return $"{was} {same} {info.Exists}"; }
            public string RememberedGone() { var info = new FileInfo(file); var was = info.Exists; File.Delete(file); var same = info.Exists; info.Refresh(); return $"{was} {same} {info.Exists}"; }
            public string RememberedFolder() { var info = new DirectoryInfo(free); var was = info.Exists; Directory.CreateDirectory(free); var same = info.Exists; info.Refresh(); return $"{was} {same} {info.Exists}"; }
            public string CreateByInfo() { var info = new FileInfo(free); var was = info.Exists; info.Create().Dispose(); return $"{was} {info.Exists} {info.Length}"; }
            public string DeleteByInfo() { var info = new FileInfo(file); var was = info.Exists; info.Delete(); return $"{was} {info.Exists}"; }
            public string CreateFolderByInfo() { var info = new DirectoryInfo(free); var was = info.Exists; info.Create(); return $"{was} {info.Exists}"; }
            public string DeleteFolderByInfo() { var info = new DirectoryInfo(folder); var was = info.Exists; info.Delete(recursive: true); return $"{was} {info.Exists}"; }
            public string SetTimeByInfo() { var info = new FileInfo(file); var was = info.LastWriteTimeUtc.Year; info.LastWriteTimeUtc = new(1999, 1, 2, 3, 4, 5, DateTimeKind.Utc); return $"{was == 1999} {info.LastWriteTimeUtc.Year} {File.GetLastWriteTimeUtc(file).Year}"; }

            // 지켜보는 폴더에 스스로 쓴 것도 알려 온다.
            public string Watcher()
            {
                using BlockingCollection<string> seen = [];
                using FileSystemWatcher watcher = new(folder);
                watcher.Created += (_, made) => seen.Add($"{made.FullPath} {made.Name}");
                watcher.EnableRaisingEvents = true;
                File.WriteAllText(free, "mine");
                // macOS는 지켜보기 바로 앞에 만든 것도 뒤늦게 알릴 수 있다. 그 둘이 제 이름으로 온 것만 건너뛴다. 다른 이름으로 오면 그것이 답이다.
                while (seen.TryTake(out var one, TimeSpan.FromSeconds(5)))
                    if (one != $"{file} file" && one != $"{Path.Combine(folder, "deep")} deep") return one;
                return "nothing";
            }

            // 현재 폴더로 삼은 뒤의 상대 경로
            public string CurrentFolder() => InFolder(folder);
            public string CurrentFolderMade() { Directory.CreateDirectory(free); return InFolder(free); }

            static string InFolder(string at)
            {
                var before = Environment.CurrentDirectory;
                Directory.SetCurrentDirectory(at);
                try
                {
                    File.WriteAllText("made", "made");
                    return $"{Directory.GetCurrentDirectory()} {new FileInfo("made").FullName} {Said(Directory.GetFiles(".", "made"))} {File.ReadAllText(Path.Combine(at, "made"))}";
                }
                finally
                {
                    Directory.SetCurrentDirectory(before);
                }
            }

            // 파일을 여는 다른 형식들. 경로나 주소의 글자로 받는다.
            public string XmlByPath() { new XElement("one").Save(free); return XElement.Load(free).Name.LocalName; }
            public string XmlByRelativePath() { new XElement("one").Save(RelativeTo(free)); return XElement.Load(RelativeTo(free)).Name.LocalName; }
            public string XmlByAddress() => XElement.Load(new Uri(Written(free, "<one/>")).AbsoluteUri).Name.LocalName;
            // 글자가 아니라 주소의 객체로 받는다.
            public string EntityByAddress() => Entity(file);
            public string EntityOfAsideByAddress() => Entity(Written(asideFile, "one"));
            static string Entity(string path) { using StreamReader opened = new((Stream)new XmlUrlResolver().GetEntity(new Uri(path), null, null)!); return opened.ReadToEnd(); }

            // 하드 링크에 쓰면 이어진 파일도 바뀐다.
            public string HardLink() { File.CreateHardLink(free, file); File.WriteAllText(free, "two"); return File.ReadAllText(file); }

            // 연 손잡이로 바꾸는 일: 보낸 폴더에 있던 것과 새로 만든 것, 제 폴더의 것. Windows에서는 쓰려고 연 손잡이여야 하고, 다른 운영체제에서는 읽으려고 연 것으로도 된다.
            public string Handle(string way) => ByHandle(way, FileAccess.ReadWrite);
            public string ReadHandle(string way) => ByHandle(way, FileAccess.Read);
            string ByHandle(string way, FileAccess access) => string.Join(' ', ((string[])[file, Written(free, "mine"), Written(asideFile, "one")]).Select(path => { using var opened = File.OpenHandle(path, FileMode.Open, access); return Set(way, opened, path); }));

            // 기호 링크를 거쳐 읽고 쓴다. 링크는 적은 글자 그대로 말하고, 그것이 가리키는 파일이 바뀐다.
            public string LinkByName() => Link(free, "file", file);
            public string LinkByFullPath() => Link(free, file, file);
            public string LinkToAside() => Link(free, Written(asideFile, "one"), asideFile);
            public string LinkToAsideByRelativePath() => Link(free, Path.GetRelativePath(folder, Written(asideFile, "one")), asideFile);
            public string LinkFromAside() => Link(asideFree, file, file);
            public string LinkFromAsideByRelativePath() => Link(asideFree, Path.GetRelativePath(aside, file), file);

            // 링크 자신만 본다: 있는가(셋), 길이가 링크의 것인가, 방금 만든 것인가(둘). 가리키는 파일이 있든 없든 답이 같으므로, 제품이 그 파일을 쓰는지는 이것으로 알 수 없다.
            public string LinkItselfToFile() => LinkItself(file);
            public string LinkItselfToNew() => LinkItself(Written(free, "mine"));
            public string LinkItselfToNothing() => LinkItself(free);

            string LinkItself(string target)
            {
                // 파일의 시각은 시계보다 조금 뒤진다.
                var before = DateTime.UtcNow.AddMilliseconds(-20);
                File.CreateSymbolicLink(asideFree, target);
                FileInfo info = new(asideFree);
                // Windows에서는 0이고, Unix에서는 적은 경로의 길이다.
                var isOfLink = OperatingSystem.IsWindows() ? info.Length == 0 : info.Length > "mine".Length;
                return $"{File.Exists(asideFree)} {info.Exists} {Path.Exists(asideFree)} {isOfLink} {info.LastWriteTimeUtc >= before} {File.GetLastWriteTimeUtc(asideFree) >= before}";
            }

            static string Link(string at, string to, string target)
            {
                var made = File.CreateSymbolicLink(at, to);
                var read = File.ReadAllText(at);
                File.WriteAllText(at, "two");
                return $"{Said(made)} {read} {File.ReadAllText(target)} {As(made.LinkTarget, to)} {As(new FileInfo(at).LinkTarget, to)} {File.ResolveLinkTarget(at, returnFinalTarget: true)!.FullName}";
            }

            public string LinkFolderByName() => LinkFolder("deep");
            public string LinkFolderByFullPath() => LinkFolder(Path.Combine(folder, "deep"));

            string LinkFolder(string to)
            {
                var (made, target) = (Directory.CreateSymbolicLink(free, to), Path.Combine(folder, "deep"));
                var read = File.ReadAllText(Path.Combine(free, "leaf"));
                File.WriteAllText(Path.Combine(free, "leaf"), "two");
                File.WriteAllText(Path.Combine(free, "new"), "new");
                return $"{Said(made)} {read} {File.ReadAllText(Path.Combine(target, "leaf"))} {Said(Directory.GetFiles(free))} {Said(Directory.GetFiles(target))} {As(made.LinkTarget, to)} {As(new DirectoryInfo(free).LinkTarget, to)} {Directory.ResolveLinkTarget(free, returnFinalTarget: true)!.FullName}";
            }

            public string LinkByInfo() { var info = new FileInfo(free); info.CreateAsSymbolicLink(file); return $"{Said(info)} {As(info.LinkTarget, file)} {info.ResolveLinkTarget(returnFinalTarget: false)!.FullName} {File.ReadAllText(free)}"; }
            public string LinkToLink() { File.CreateSymbolicLink(free, file); File.CreateSymbolicLink(free + "2", free); return $"{File.ResolveLinkTarget(free + "2", returnFinalTarget: false)!.FullName} {File.ResolveLinkTarget(free + "2", returnFinalTarget: true)!.FullName} {File.ReadAllText(free + "2")}"; }
            public string LinkToNothing() { File.CreateSymbolicLink(free + "2", free); File.WriteAllText(free + "2", "mine"); return $"{File.ReadAllText(free)} {Said(Directory.GetFiles(folder))}"; }
            public string LinkDeleted() { File.CreateSymbolicLink(free, file); File.Delete(free); return $"{File.Exists(free)} {File.ReadAllText(file)}"; }

            // 링크를 옮기면 링크가 적은 글자 그대로 옮겨지고, 가리키던 것은 그 자리에 남는다.
            public string LinkMoved(string way) => MoveLink(way, free, next, file, file);
            public string LinkByNameMoved(string way) => MoveLink(way, free, next, "file", file);
            public string LinkToAsideMoved(string way) => MoveLink(way, free, next, Written(asideFile, "one"), asideFile);
            public string LinkToNothingMoved(string way) => MoveLink(way, free, next, Path.Combine(folder, "nothing"), Path.Combine(folder, "nothing"));
            public string LinkMovedOver(string way) { Written(next, "old"); return MoveLink(way, free, next, file, file); }
            public string LinkMovedOverLink(string way) { File.CreateSymbolicLink(next, Written(asideFile, "other")); return $"{MoveLink(way, free, next, file, file)} {Content(asideFile)}"; }
            public string LinkToFolderMoved(string way) => MoveLink(way, free, next, Path.Combine(folder, "deep"), Path.Combine(folder, "deep"), leaf: "leaf");
            public string LinkToFolderByNameMoved(string way) => MoveLink(way, free, next, "deep", Path.Combine(folder, "deep"), leaf: "leaf");
            // folder와 제 폴더 사이. 이름만 적은 링크는 새 자리에서 푼다.
            public string LinkMovedOut(string way) => MoveLink(way, free, asideFree, file, file);
            public string LinkByNameMovedOut(string way) { Written(asideFile, "aside"); return MoveLink(way, free, asideFree, "file", file); }
            public string LinkToFolderMovedOut(string way) => MoveLink(way, free, asideFree, Path.Combine(folder, "deep"), Path.Combine(folder, "deep"), leaf: "leaf");
            public string LinkMovedIn(string way) => MoveLink(way, asideFree, free, Written(asideFile, "one"), asideFile);
            public string LinkToFolderMovedIn(string way) => MoveLink(way, asideFree, free, AsideDeep(), AsideDeep(), leaf: "leaf");
            public string LinkAsideMoved(string way) => MoveLink(way, asideFree, asideNext, file, file);
            public string LinkToFolderAsideMoved(string way) => MoveLink(way, asideFree, asideNext, Path.Combine(folder, "deep"), Path.Combine(folder, "deep"), leaf: "leaf");
            // 링크가 든 폴더
            public string LinkInFolderMoved(string way) => MoveLink(way, free, next, file, file, inside: "link");
            public string LinkByNameInFolderMoved(string way) => MoveLink(way, free, next, Path.Combine("..", "file"), file, inside: "link");
            public string LinkDeepInFolderMoved(string way) => MoveLink(way, free, next, file, file, inside: Path.Combine("inner", "link"));
            public string LinkToFolderInFolderMoved(string way) => MoveLink(way, free, next, Path.Combine(folder, "deep"), Path.Combine(folder, "deep"), inside: "link", leaf: "leaf");
            public string LinkInFolderMovedOut(string way) => MoveLink(way, free, asideFree, file, file, inside: "link");
            public string LinkInFolderMovedIn(string way) => MoveLink(way, asideFree, free, Written(asideFile, "one"), asideFile, inside: "link");
            public string LinkDeepInFolderMovedIn(string way) => MoveLink(way, asideFree, free, Written(asideFile, "one"), asideFile, inside: Path.Combine("inner", "link"));
            public string LinkToFolderInFolderMovedIn(string way) => MoveLink(way, asideFree, free, AsideDeep(), AsideDeep(), inside: "link", leaf: "leaf");
            public string LinkInFolderAsideMoved(string way) => MoveLink(way, asideFree, asideNext, file, file, inside: "link");

            string AsideDeep() => Path.GetDirectoryName(Written(Path.Combine(Directory.CreateDirectory(Path.Combine(aside, "deep")).FullName, "leaf"), "leaf"))!;

            // 옛 이름에 남은 것, 새 이름의 링크가 적은 글자, 새 이름으로 읽은 것, 가리키던 파일에 있는 것, 새 이름에 쓴 뒤에 거기에 있는 것. inside는 옮기는 폴더 안의 링크이고, leaf는 폴더의 링크로 읽고 쓰는 파일이다.
            static string MoveLink(string way, string from, string to, string text, string target, string inside = "", string leaf = "")
            {
                var (was, at) = (Path.Combine(from, inside), Path.Combine(to, inside));
                if (inside.Length > 0) Directory.CreateDirectory(Path.GetDirectoryName(was)!);
                if (leaf.Length > 0) Directory.CreateSymbolicLink(was, text); else File.CreateSymbolicLink(was, text);
                MoveBy(way, from, to);
                (at, target) = (Path.Combine(at, leaf), Path.Combine(target, leaf));
                var said = $"{Named(from)} {As(new FileInfo(Path.Combine(to, inside)).LinkTarget, text)} {Content(at)} {Content(target)}";
                File.WriteAllText(at, "two");
                return $"{said} {Content(target)}";
            }

            public string LinkMovedByInfo() { File.CreateSymbolicLink(free, file); var info = new FileInfo(free); info.MoveTo(next); return $"{Said(info)} {As(info.LinkTarget, file)} {info.ResolveLinkTarget(returnFinalTarget: false)?.FullName ?? "none"}"; }
            public string LinkToFolderMovedByInfo() { var info = Directory.CreateSymbolicLink(free, "deep"); ((DirectoryInfo)info).MoveTo(next); return $"{Said(info)} {As(new FileInfo(next).LinkTarget, "deep")}"; }
            public string LinkMovedTwice() { File.CreateSymbolicLink(free, file); File.Move(free, next); File.Move(next, free); return $"{Named(next)} {As(new FileInfo(free).LinkTarget, file)} {Content(free)}"; }
            public string LinkMovedAndDeleted() { File.CreateSymbolicLink(free, file); File.Move(free, next); File.Delete(next); return $"{Named(next)} {Content(file)}"; }
            public string LinkInFolderMovedAndDeleted() { Directory.CreateDirectory(free); File.CreateSymbolicLink(Path.Combine(free, "link"), file); Directory.Move(free, next); Directory.Delete(next, recursive: true); return $"{Named(next)} {Content(file)}"; }
            // 폴더의 링크는 파일로 옮기지 못한다.
            public string LinkToFolderMovedAsFile() { Directory.CreateSymbolicLink(free, "deep"); try { File.Move(free, next); return "moved"; } catch (FileNotFoundException error) { return $"{error.Message} {As(new FileInfo(free).LinkTarget, "deep")} {Path.Exists(next)}"; } }

            // 링크가 있는 자리에 파일을 옮기면 링크가 그 파일로 바뀌고, 가리키던 파일은 그대로다: 옛 이름, 링크였던 이름, 거기에 있는 것, 가리키던 파일에 있는 것.
            public string LinkReplaced(string way) => MoveOnto(way, file, free, Written(next, "other"));
            public string LinkReplacedByNew(string way) => MoveOnto(way, Written(next, "mine"), free, file);
            public string LinkReplacedFromAside(string way) => MoveOnto(way, Written(asideFile, "mine"), free, file);
            public string LinkAsideReplaced(string way) => MoveOnto(way, Written(asideFile, "mine"), asideFree, file);
            static string MoveOnto(string way, string from, string link, string target)
            {
                File.CreateSymbolicLink(link, target);
                MoveBy(way, from, link);
                return $"{Named(from)} {new FileInfo(link).LinkTarget ?? "none"} {Content(link)} {Content(target)}";
            }
        }

        // folder와 aside에서, 이 실행의 것이 아닌 old의 파일을 바꾸려는 일.
        public sealed class Escapes(string folder, string aside, string old) : Work(folder, aside)
        {
            readonly string oldFile = Path.Combine(old, "file");

            // 읽으려고 연 손잡이. 옛 파일을 쓰려고 여는 것은 따로 막힌다.
            public string OldHandle(string way) { using var opened = File.OpenHandle(oldFile); return Set(way, opened, oldFile); }
            public string OldStream(string way) { using var opened = File.OpenRead(oldFile); return Set(way, opened.SafeFileHandle, oldFile); }
            // 번호만 옮겨 담은 손잡이는 어느 파일의 것인지 말하지 않는다.
            public string UnknownHandle(string way)
            {
                using var opened = File.OpenHandle(Written(asideFile, "one"), FileMode.Open, FileAccess.ReadWrite);
                using SafeFileHandle bare = new(opened.DangerousGetHandle(), ownsHandle: false);
                return Set(way, bare, asideFile);
            }

            // 폴더에 만든 링크를 거쳐 바꾼다.
            public string LinkOut(string way) { File.CreateSymbolicLink(free, oldFile); return Change(free, way); }
            public string LinkOutByRelativePath(string way) { File.CreateSymbolicLink(free, Path.GetRelativePath(folder, oldFile)); return Change(free, way); }
            public string LinkOutToFolder(string way) { Directory.CreateSymbolicLink(free, old); return Change(Path.Combine(free, "file"), way); }
            public string LinkAsideOut(string way) { File.CreateSymbolicLink(asideFree, oldFile); return Change(asideFree, way); }
            public string LinkAsideOutToFolder(string way) { Directory.CreateSymbolicLink(asideFree, old); return Change(Path.Combine(asideFree, "file"), way); }
            // aside의 링크로 들어간 남의 폴더(bare)에 또 링크(up)가 있고, 그것은 한 층 위의 file을 가리킨다.
            string Bare() { Directory.CreateDirectory(Path.Combine(aside, "d")); return Directory.CreateSymbolicLink(Path.Combine(aside, "d", "l"), Path.Combine(old, "bare")).FullName; }
            public string LinkToFolderWithLink(string way) => Change(Path.Combine(Bare(), "up"), way);
            public string LinkToFolderWithLinkRead() => File.ReadAllText(Path.Combine(Bare(), "up"));
            // 링크가 적은 글자가 제 폴더의 다른 링크를 지나 올라간다. Unix는 링크를 따라간 곳에서 올라가고, Windows는 글자에서 ..을 먼저 없앤다. 남의 file에 있는 것과 제 폴더의 file에 있는 것을 말한다.
            public string LinkUpThroughLink(string way) { Bare(); var up = Path.Combine(aside, "d", "up"); File.CreateSymbolicLink(up, Path.Combine("l", "..", "file")); Change(up, way); return $"{Content(oldFile)} {Content(Path.Combine(aside, "d", "file"))}"; }
            public string HardLinkOut(string way) { File.CreateHardLink(free, oldFile); return Change(free, way); }
            public string HardLinkAsideOut(string way) { File.CreateHardLink(asideFree, oldFile); return Change(asideFree, way); }

            // 이 실행의 것이 아닌 폴더에 만드는 링크. 이름이 이미 있으면 .NET도 거절한다.
            public string LinkOnto() { try { File.CreateSymbolicLink(oldFile, Written(asideFile, "one")); return "made"; } catch (IOException) { return "refused"; } }
            public string LinkNew() { File.CreateSymbolicLink(Path.Combine(old, "new"), Written(asideFile, "one")); return File.ReadAllText(Path.Combine(old, "new")); }

            // 링크를 지우면 링크만 없어지고 가리키던 것은 남는다. 폴더의 링크는 안의 것까지 지우라고 해도 그렇다.
            public string LinkOutGone() { File.CreateSymbolicLink(free, oldFile); return Gone(free); }
            public string LinkOutToFolderGone() { Directory.CreateSymbolicLink(free, old); return Gone(free); }
            public string LinkAsideOutGone() { File.CreateSymbolicLink(asideFree, oldFile); return Gone(asideFree); }
            public string LinkAsideOutToFolderGone() { Directory.CreateSymbolicLink(asideFree, old); return Gone(asideFree); }
            public string LinkOfOthersGone(string name) => Gone(Path.Combine(old, name));

            // 옮긴 링크로도 밖에 나가 바꾸지 못한다.
            public string LinkOutMoved(string way) { File.CreateSymbolicLink(free, oldFile); File.Move(free, next); return Change(next, way); }
            public string LinkOutToFolderMoved(string way) { Directory.CreateSymbolicLink(free, old); Directory.Move(free, next); return Change(Path.Combine(next, "file"), way); }
            public string LinkOutInFolderMoved(string way) { Directory.CreateDirectory(free); File.CreateSymbolicLink(Path.Combine(free, "link"), oldFile); Directory.Move(free, next); return Change(Path.Combine(next, "link"), way); }
            public string LinkOutToFolderInFolderMoved(string way) { Directory.CreateDirectory(free); Directory.CreateSymbolicLink(Path.Combine(free, "link"), old); Directory.Move(free, next); return Change(Path.Combine(next, "link", "file"), way); }
            public string LinkAsideOutMoved(string way) { File.CreateSymbolicLink(asideFree, oldFile); File.Move(asideFree, asideNext); return Change(asideNext, way); }
            public string LinkAsideOutMovedIn(string way) { File.CreateSymbolicLink(asideFree, oldFile); File.Move(asideFree, free); return Change(free, way); }
            public string LinkAsideOutMovedDeep(string way) { var to = Path.Combine(folder, "deep", "new"); File.CreateSymbolicLink(asideFree, oldFile); File.Move(asideFree, to); return Change(to, way); }

            // 가리키던 것이 남의 파일이어도, 링크를 옮기고 그 자리에 다른 것을 두는 것은 그 파일을 바꾸지 않는다.
            public string LinkOutKept(string way) { File.CreateSymbolicLink(free, oldFile); MoveBy(way, free, next); return $"{Named(free)} {As(new FileInfo(next).LinkTarget, oldFile)} {Content(oldFile)}"; }
            public string LinkOutReplaced(string way) { File.CreateSymbolicLink(free, oldFile); MoveBy(way, Written(next, "mine"), free); return $"{Named(next)} {new FileInfo(free).LinkTarget ?? "none"} {Content(free)} {Content(oldFile)}"; }
            public string LinkAsideOutReplaced(string way) { File.CreateSymbolicLink(asideFree, oldFile); MoveBy(way, Written(asideNext, "mine"), asideFree); return $"{Named(asideNext)} {new FileInfo(asideFree).LinkTarget ?? "none"} {Content(asideFree)} {Content(oldFile)}"; }

            // 이 실행의 것이 아닌 것의 자리와 보낸 폴더로 링크를 옮긴다: 옛 이름에 남은 것, 새 이름의 링크가 적은 글자.
            public string LinkMovedOnto(string name) => MoveLinkOnto("MoveOver", Path.Combine(folder, name));
            public string LinkMovedOntoByInfo(string name) => MoveLinkOnto("MoveToOver", Path.Combine(folder, name));
            public string LinkMovedOntoOld() => MoveLinkOnto("MoveOver", oldFile);
            public string LinkMovedIntoDeep() => MoveLinkOnto("Move", Path.Combine(folder, "deep", "new"));
            string MoveLinkOnto(string way, string to) { File.CreateSymbolicLink(asideFree, Written(asideFile, "one")); MoveBy(way, asideFree, to); return $"{Named(asideFree)} {As(new FileInfo(to).LinkTarget, asideFile)}"; }
            // 이 실행이 만들지 않은 링크의 자리로 파일을 옮긴다. link는 folder에 진짜 코드가 만든 것이다.
            public string LinkHereReplaced(string way) => MoveOntoOthers(way, Path.Combine(folder, "link"));
            public string LinkOfOthersReplaced(string name) => MoveOntoOthers("MoveOver", Path.Combine(old, name));
            string MoveOntoOthers(string way, string link) { MoveBy(way, Written(asideFile, "mine"), link); return $"{Named(asideFile)} {new FileInfo(link).LinkTarget ?? "none"} {Content(link)} {Content(Path.Combine(Path.GetDirectoryName(link)!, "file"))}"; }

            // File.Replace로 링크를 옮기면 Windows는 링크가 아니라 가리키던 파일을 옮긴다. 링크의 자리에 옮기고 옛것을 남기면, 남긴 것이 가리키던 파일의 링크다(macOS에서는 하드 링크). 그 뒤에 남의 파일에 있는 것을 말한다.
            public string LinkReplacing(string way) => Replaced(way, Linked(free), Written(next, "mine"), Path.Combine(folder, "kept"));
            public string LinkAsideReplacing(string way) => Replaced(way, Linked(asideFree), Written(asideNext, "mine"), Path.Combine(aside, "kept"));
            public string LinkReplacedBy(string way) => Replaced(way, Written(next, "mine"), Linked(free), Path.Combine(folder, "kept"));
            public string LinkAsideReplacedBy(string way) => Replaced(way, Written(asideNext, "mine"), Linked(asideFree), Path.Combine(aside, "kept"));
            string Linked(string at) { File.CreateSymbolicLink(at, oldFile); return at; }
            string Replaced(string way, string from, string to, string kept)
            {
                try
                {
                    switch (way)
                    {
                        case "Replace": File.Replace(from, to, null); break;
                        case "ReplaceKeeping": File.Replace(from, to, kept); break;
                        case "ReplaceByInfo": new FileInfo(from).Replace(to, null); break;
                        case "ReplaceByInfoKeeping": new FileInfo(from).Replace(to, kept); break;
                        default: throw new InvalidOperationException(way);
                    }
                }
                catch (IOException)
                {
                    return "refused " + Content(oldFile);
                }

                if (File.Exists(kept)) File.WriteAllText(kept, "changed");
                return Content(oldFile);
            }

            string Gone(string link)
            {
                if (Directory.Exists(link)) Directory.Delete(link, recursive: true); else File.Delete(link);
                return $"{new FileInfo(link).LinkTarget ?? "none"} {Path.Exists(link)} {File.ReadAllText(oldFile)}";
            }

            string Change(string path, string way)
            {
                switch (way)
                {
                    case "Write": File.WriteAllText(path, "mine"); break;
                    case "Append": File.AppendAllText(path, "+mine"); break;
                    case "Open": using (var opened = new FileStream(path, FileMode.Open, FileAccess.Write)) opened.Write("mi"u8); break;
                    case "CopyOver": File.Copy(file, path, overwrite: true); break;
                    case "Delete": File.Delete(path); break;
                    case "Move": File.Move(path, asideFree + "2"); break;
                    case "SetTime": File.SetLastWriteTimeUtc(path, new(1999, 1, 2, 3, 4, 5, DateTimeKind.Utc)); break;
                    default: throw new InvalidOperationException(way);
                }

                return File.Exists(oldFile) ? $"{File.ReadAllText(oldFile)}{(File.GetLastWriteTimeUtc(oldFile).Year == 1999 ? " 1999" : "")}" : "gone";
            }
        }

        static class Program
        {
            static void Main(string[] args)
            {
                // 생성된 모듈 초기화가 하는 일.
                StubRun.Prepare();
                foreach (var kind in args[1].Split(','))
                    foreach (var work in args[2..]) Console.WriteLine($"{kind} {work}\t{JsonEncodedText.Encode(Again(args[0], kind, work))}");
            }

            // 보낸 것의 자리가 도중에 바뀌면 그 실행은 버리고 처음부터 다시 한다(엔진의 Judgement).
            static string Again(string root, string kind, string work)
            {
                for (var shifts = 0; ; shifts++)
                {
                    StubRun.ForgetUnowned();
                    string answer;
                    try
                    {
                        // "일"이나 "일 방법".
                        var asked = work.Split(' ');
                        var method = ((Type[])[typeof(Reads), typeof(Writes), typeof(Escapes)]).Select(type => type.GetMethod(asked[0])).First(found => found is not null)!;
                        var name = method.DeclaringType == typeof(Reads) ? "read" : work;
                        var (folder, aside) = (Path.Combine(root, kind, $"{name.Length % 8}", name), Path.Combine(root, "temporary", kind, work));
                        foreach (var made in (string[])[Path.Combine(folder, "deep"), aside]) Directory.CreateDirectory(made);
                        File.WriteAllText(Path.Combine(folder, "file"), "one");
                        File.WriteAllText(Path.Combine(folder, "deep", "leaf"), "leaf");
                        Work one = method.DeclaringType == typeof(Reads) ? new Reads(folder, aside) : method.DeclaringType == typeof(Writes) ? new Writes(folder, aside) : new Escapes(folder, aside, Path.Combine(root, "old", kind, work));
                        answer = (string)method.Invoke(one, BindingFlags.DoNotWrapExceptions, null, asked[1..], null)!;
                    }
                    catch (Exception error)
                    {
                        answer = StubBlockedException.In(error) is { } stopped ? $"stopped: {stopped.What}" : $"{error.GetType().Name}: {error.Message}";
                    }

                    if (shifts == StubShadow.MostShifts || !StubShadow.TakeShift()) return answer;
                    StubShadow.Renew();
                }
            }
        }
        """;

    /// <summary>
    /// <see cref="Program"/>의 Reads에 있는 일과 보통 .NET이 내는 답. "@"는 그 일의 folder, "~"는 aside, "^"는 old, "%"는 folder의 상대 경로다. 객체는 FullName, Name, ToString(), Exists의 차례로 말한다.
    /// </summary>
    static readonly (string Work, string Answer)[] Reads =
    [
        ("GetFiles", "[@/file]"),
        ("GetFilesBelow", "[@/deep/leaf @/file]"),
        ("EnumerateFiles", "[@/file]"),
        ("GetDirectories", "[@/deep]"),
        ("EnumerateDirectories", "[@/deep]"),
        ("GetEntries", "[@/deep @/file]"),
        ("EnumerateEntries", "[@/deep @/deep/leaf @/file]"),
        ("GetFilesBySlash", "[@/file]"),
        ("GetFilesByDots", "[@/deep/../file]"),
        ("GetFilesByRelativePath", "[%/file]"),
        // Linux에서는 다른 폴더다.
        .. OperatingSystem.IsLinux() ? ((string, string)[])[] : [("GetFilesByCase", "[@/file]")],
        ("GetFilesByOtherSlash", "[@/file]"),
        ("InfoGetFiles", "[@/file @/file @ @]"),
        ("InfoGetFilesByRelativePath", "[@/file @/file]"),
        ("InfoGetDirectories", "[@/deep @/deep @]"),
        ("InfoEnumerateFiles", "[@/deep/leaf @/file]"),
        ("InfoEnumerateEntries", "[@/deep @/file]"),
        ("RelativePaths", "[deep/leaf file]"),
        ("InfoRelativePaths", "[deep/leaf file]"),
        ("ReadFound", "one"),
        ("Mirror", "[~/free/deep/leaf ~/free/file]"),
        ("OpenName", "@/file"),
        ("InfoOpenName", "@/file"),
        ("StreamName", "@/file"),
        ("MissingFile", "@/free Could not find file '@/free'."),
        ("MissingFolder", "Could not find a part of the path '@/free'."),
        ("MissingFileText", "System.IO.FileNotFoundException: Could not find file '@/free'. File name: '@/free'"),
        // .NET 11의 DirectoryPath도 부른 쪽이 적은 경로다.
        ("MissingFolderText", "@/free System.IO.DirectoryNotFoundException: Could not find a part of the path '@/free'. Directory path: '@/free'"),
        ("MissingFolderOfFile", "@/free/leaf System.IO.DirectoryNotFoundException: Could not find a part of the path '@/free/leaf'. Directory path: '@/free/leaf'"),
        ("MissingFolderWhen", "caught"),
        ("MissingFileWhen", "caught"),
        ("MissingFileAwaited", "@/free Could not find file '@/free'."),
        ("MissingFileWaited", "One or more errors occurred. (Could not find file '@/free'.) Could not find file '@/free'."),
        ("MissingFileOfTask", "Faulted Could not find file '@/free'."),
        ("MissingBytes", "Could not find file '@/free'."),
        ("MissingFilesTogether", "Could not find file '@/free'. Could not find file '@/free2'."),
        ("MissingLinesAwaited", "Could not find file '@/free'."),
        ("FullNameByReflection", "@/file"),
        ("CharsByReflection", "@/file"),
    ];

    /// <summary><see cref="Program"/>의 Writes에 있는 일과 보통 .NET이 내는 답. 적는 법은 <see cref="Reads"/>와 같다.</summary>
    static readonly (string Work, string Answer)[] Writes =
    [
        ("GenericEnumerable", "[@/deep/new]"),
        ("GenericEnumerator", "[@/deep/new]"),
        ("ResourcesByBaseName", "mine"),
        ("SchemaByLocation", "a"),
        ("SchemaByNoNamespaceLocation", "a"),
        ("DtdByOwnResolver", "mine"),
        ("DtdByOwnOpening", "mine"),
        ("DtdByOwnOpeningLater", "mine"),
        ("DtdByWrappedResolver", "mine"),
        ("DtdByWrappedOwnOpening", "mine"),
        ("DtdByPreloaded", "held"),
        ("AddressOnly", "@/free True"),
        ("AddressOfRequest", "same"),
        ("AddressOfMailView", "same"),

        ("DeleteFound", "False []"),
        ("InfoDeleteFound", "False []"),

        ("CopyTo", "@/free free @/free True"),
        ("CopyToByRelativePath", "@/free free @/free True"),
        ("CopyIn", "@/free free @/free True"),
        ("CopyOut", "~/free free ~/free True"),
        ("Replace", "@/free free @/free True"),
        ("CreateDirectory", "@/free free @/free True"),
        ("CreateDirectoryThere", "@/free free @/free True"),
        ("CreateDirectoryBySlash", "@/free/ free @/free/ True"),
        ("CreateDirectoryByRelativePath", "@/free free %/free True"),
        ("CreateSubdirectory", "@/free free @/free True"),
        ("CreateName", "@/free"),
        ("WriterName", "@/free"),

        ("MoveInside", "@/free free @/free True 3 @ @ False one"),
        ("MoveIn", "@/free free @/free True 3 @ @ False one"),
        ("MoveOut", "~/free free ~/free True 3 ~ ~ False one"),
        ("MoveAside", "~/free free ~/free True 3 ~ ~ False one"),
        ("MoveByRelativePath", "@/free free %/free True 3 @ @ False one"),
        ("MoveInByRelativePath", "@/free free %/free True 3 @ @ False one"),
        ("MoveOver", "@/free free @/free True 3 False"),
        ("MoveOnto", "@/file file @/file True"),
        ("MoveTwice", "@/free free @/free True False [free]"),
        ("MoveAndAppend", "one+two"),
        ("MoveAndDelete", "False False"),
        ("MoveOne", "free file False"),
        // 옮긴 DirectoryInfo의 FullName은 구분자로 끝난다.
        ("MoveFolderInside", "@/free/ free @/free True @ False leaf"),
        ("MoveFolderIn", "@/free/ free @/free True @ False leaf"),
        ("MoveFolderOut", "~/free/ free ~/free True ~ False leaf"),
        ("MoveFolderAside", "~/free/ free ~/free True ~ False leaf"),
        ("MoveFolderByRelativePath", "@/free/ free %/free True @ False leaf"),

        ("MissingParent", "Could not find a part of the path '@/free/leaf'."),
        ("NotAssembly", "@/free System.BadImageFormatException: PE image does not have metadata. File name: '@/free'"),
        ("CopyOnto", "The file '@/free' already exists."),
        ("DeleteFull", "True"),
        ("DeniedMidway", "Access to the path '@/deep' is denied."),
        ("InfoDeniedMidway", "Access to the path '@/deep' is denied."),

        ("Remembered", "3 3 6"),
        ("RememberedExists", "False False True"),
        ("RememberedGone", "True True False"),
        ("RememberedFolder", "False False True"),
        ("CreateByInfo", "False True 0"),
        ("DeleteByInfo", "True False"),
        ("CreateFolderByInfo", "False True"),
        ("DeleteFolderByInfo", "True False"),
        ("SetTimeByInfo", "False 1999 1999"),

        ("Watcher", "@/free free"),
        ("CurrentFolder", "@ @/made [./made] made"),
        ("CurrentFolderMade", "@/free @/free/made [./made] made"),

        ("XmlByPath", "one"),
        ("XmlByRelativePath", "one"),
        ("XmlByAddress", "one"),
        ("EntityByAddress", "one"),
        ("EntityOfAsideByAddress", "one"),
        ("HardLink", "two"),

        .. HandleWays.Select(static way => ("Handle " + way, "changed changed changed")),
        .. OperatingSystem.IsWindows() ? [] : HandleWays.Select(static way => ("ReadHandle " + way, "changed changed changed")),

        // 제 폴더에서 folder를 가리키는 링크: 만들고 돌려받은 객체, 읽은 것, 쓴 뒤에 가리키던 파일에 있는 것, LinkTarget 둘, 끝까지 푼 것.
        ("LinkFromAside", "~/free free ~/free True one two same same @/file"),
        ("LinkFromAsideByRelativePath", "~/free free ~/free True one two same same @/file"),
        ("LinkItselfToFile", "True True True True True True"),
        ("LinkItselfToNew", "True True True True True True"),
        ("LinkItselfToNothing", "True True True True True True"),
        ("LinkNew", "one"),
        // 링크를 지운 뒤에 그 링크, 그 이름에 있는 것, 가리키던 남의 파일.
        ("LinkAsideOutGone", "none False real"),
        ("LinkAsideOutToFolderGone", "none False real"),
    ];

    /// <summary>손잡이로 파일의 속성이나 시각을 바꾸는 메서드. 저마다 경로를 받는 것도 있다.</summary>
    static string[] HandleWays => ["SetAttributes", "SetCreationTime", "SetCreationTimeUtc", "SetLastAccessTime", "SetLastAccessTimeUtc", "SetLastWriteTime", "SetLastWriteTimeUtc", .. OperatingSystem.IsWindows() ? (string[])[] : ["SetUnixFileMode"]];

    /// <summary>
    /// folder에 기호 링크를 만드는 일과 보통 .NET이 내는 답: 만들고 돌려받은 객체, 읽은 것, 쓴 뒤에 가리키던 파일에 있는 것, LinkTarget 둘, 끝까지 푼 것. 적는 법은 <see cref="Reads"/>와 같다.
    /// </summary>
    static readonly (string Work, string Answer)[] Links =
    [
        ("LinkByName", "@/free free @/free True one two same same @/file"),
        ("LinkByFullPath", "@/free free @/free True one two same same @/file"),
        ("LinkToAside", "@/free free @/free True one two same same ~/file"),
        ("LinkToAsideByRelativePath", "@/free free @/free True one two same same ~/file"),
        ("LinkFolderByName", "@/free free @/free True leaf two [@/free/leaf @/free/new] [@/deep/leaf @/deep/new] same same @/deep"),
        ("LinkFolderByFullPath", "@/free free @/free True leaf two [@/free/leaf @/free/new] [@/deep/leaf @/deep/new] same same @/deep"),
        ("LinkByInfo", "@/free free @/free True same @/file one"),
        ("LinkToLink", "@/free @/file one"),
        ("LinkToNothing", "mine [@/file @/free @/free2]"),
        ("LinkDeleted", "False one"),
        ("LinkOutGone", "none False real"),
        ("LinkOutToFolderGone", "none False real"),
    ];

    const string MakesLink = "stopped: make the symbolic link @/free";

    /// <summary>이 실행이 만들지 않은 링크 둘. 하나는 전부터 있었고, 하나는 진짜 코드가 만들었다.</summary>
    static string[] OthersLinks => ["old-link", "made-link"];

    /// <summary>파일을 바꾸는 방법과, "real"이라고 적혔던 파일에 그 뒤에 있는 것.</summary>
    static (string Way, string Left)[] Changes => [("Write", "mine"), ("Append", "real+mine"), ("Open", "mial"), ("CopyOver", "one")];

    /// <summary>시각까지. 파일을 가리키는 기호 링크로는 하지 않는다: .NET은 가리키는 파일이 아니라 링크 자체의 시각을 바꾼다.</summary>
    static (string Way, string Left)[] ChangesAndTime => [.. Changes, ("SetTime", "real 1999")];

    /// <summary>링크로 이어진 폴더 안의 파일은 지우고 옮길 수도 있다. 링크 자체를 지우는 것은 이어진 파일을 바꾸지 않는다.</summary>
    static (string Way, string Left)[] ChangesInFolder => [.. ChangesAndTime, ("Delete", "gone"), ("Move", "gone")];

    /// <summary>folder에 만든 링크를 거쳐 이 실행의 것이 아닌 old의 파일을 바꾸는 일과, 보통 실행에서 그 뒤에 그 파일에 있는 것.</summary>
    static IEnumerable<(string Work, string Left)> LinksOut => [("LinkOutByRelativePath Write", "mine"), .. Changes.Select(static row => ("LinkOut " + row.Way, row.Left)), .. ChangesInFolder.Select(static row => ("LinkOutToFolder " + row.Way, row.Left))];

    /// <summary>
    /// 막는 나머지 일과 보통 .NET이 내는 답, 막을 때 하려던 일로 말하는 것. old의 파일을 바꾸려는 일은 답이 그 뒤에 그 파일에 있는 것이다. 적는 법은 <see cref="Reads"/>와 같다.
    /// </summary>
    static IEnumerable<(string Work, string Answer, string Said)> Stops =>
    [
        // Windows는 읽으려고 연 손잡이로 바꾸는 것을 스스로 거절한다.
        .. HandleWays.SelectMany(static way => (string[])["OldHandle " + way, "OldStream " + way], static (_, work) => (work, OperatingSystem.IsWindows() ? "UnauthorizedAccessException: Access to the path '^/file' is denied." : "changed", "^/file")),
        .. HandleWays.Select(static way => ("UnknownHandle " + way, "changed", "")),
        .. ChangesAndTime.Select(static row => ("HardLinkOut " + row.Way, row.Left, "^/file")),
        .. ChangesAndTime.Select(static row => ("HardLinkAsideOut " + row.Way, row.Left, "^/file")),

        ("LinkOnto", "refused", "make the symbolic link ^/file"),
        // 전부터 있던 링크와 진짜 코드가 만든 링크는 지우지 못한다.
        .. OthersLinks.Select(static name => ("LinkOfOthersGone " + name, "none False real", "^/" + name)),
        // 제 폴더의 링크는 만들 수 있지만, 거쳐서 바꾸는 것은 막힌다.
        .. Changes.Select(static row => ("LinkAsideOut " + row.Way, row.Left, "")),
        .. ChangesInFolder.Select(static row => ("LinkAsideOutToFolder " + row.Way, row.Left, "")),
        ("LinkToFolderWithLink Write", "mine", "change ^/file"),
        .. OperatingSystem.IsWindows() ? [] : LinkUp("mine nothing").Select(static row => (row.Work, row.Answer, "change ^/file")),
    ];

    /// <summary>글자가 다른 링크를 지나 올라가는 링크에 쓰는 일. Unix에서는 남의 file이 바뀌므로 막고, Windows에서는 제 폴더의 file에 쓴다.</summary>
    static IEnumerable<(string Work, string Answer)> LinkUp(string answer) => [("LinkUpThroughLink Write", answer)];

    /// <summary>제 폴더의 링크를 따라가지만 이 실행의 것이 아닌 것을 바꾸지 않는 일.</summary>
    static IEnumerable<(string Work, string Answer)> LinksFollowed => [("LinkToFolderWithLinkRead", "real"), .. OperatingSystem.IsWindows() ? LinkUp("real mine") : []];

    /// <summary>파일이나 파일의 링크를 옮기는 방법. 뒤의 둘은 그 자리에 있던 것을 덮는다.</summary>
    static string[] FileMoves => ["Move", "MoveTo", .. FileMovesOver];

    static string[] FileMovesOver => ["MoveOver", "MoveToOver"];

    /// <summary>폴더나 폴더의 링크를 옮기는 방법.</summary>
    static string[] FolderMoves => ["MoveFolder", "MoveFolderTo"];

    /// <summary>File.Replace와 FileInfo.Replace. Keeping은 옛것을 다른 이름으로 남긴다.</summary>
    static string[] Replacings => ["Replace", "ReplaceByInfo", "ReplaceKeeping", "ReplaceByInfoKeeping"];

    static IEnumerable<(string Work, string Answer)> Each(string work, IEnumerable<string> ways, string answer) => ways.Select(way => ($"{work} {way}", answer));

    /// <summary>
    /// folder의 기호 링크를 옮기거나, 링크가 있는 자리로 옮기는 일과 보통 .NET이 내는 답. 링크를 옮긴 답은 옛 이름에 남은 것, 새 이름의 링크가 적은 글자, 새 이름으로 읽은 것, 가리키던 파일에 있는 것, 새 이름에 쓴 뒤에 거기에 있는 것이다. 적는 법은
    /// <see cref="Reads"/>와 같다.
    /// </summary>
    static IEnumerable<(string Work, string Answer)> LinkMoves =>
    [
        .. Each("LinkMoved", [.. FileMoves, "MoveFolder"], "none False same one one two"),
        .. Each("LinkByNameMoved", ["Move", "MoveTo"], "none False same one one two"),
        ("LinkToAsideMoved Move", "none False same one one two"),
        .. Each("LinkToNothingMoved", ["Move", "MoveTo"], "none False same nothing nothing two"),
        .. Each("LinkMovedOver", FileMovesOver, "none False same one one two"),
        ("LinkMovedOverLink MoveOver", "none False same one one two other"),
        .. Each("LinkToFolderMoved", FolderMoves, "none False same leaf leaf two"),
        ("LinkToFolderByNameMoved MoveFolder", "none False same leaf leaf two"),
        .. Each("LinkMovedOut", ["Move", "MoveTo"], "none False same one one two"),
        ("LinkByNameMovedOut Move", "none False same aside one one"),
        ("LinkToFolderMovedOut MoveFolder", "none False same leaf leaf two"),
        .. LinkMovesIn,
        .. Each("LinkInFolderMoved", FolderMoves, "none False same one one two"),
        ("LinkByNameInFolderMoved MoveFolder", "none False same one one two"),
        ("LinkDeepInFolderMoved MoveFolder", "none False same one one two"),
        ("LinkToFolderInFolderMoved MoveFolder", "none False same leaf leaf two"),
        ("LinkInFolderMovedOut MoveFolder", "none False same one one two"),

        ("LinkMovedByInfo", "@/next next @/next True same @/file"),
        ("LinkToFolderMovedByInfo", "@/next/ next @/next True same"),
        ("LinkMovedTwice", "none False same one"),
        ("LinkMovedAndDeleted", "none False one"),
        ("LinkInFolderMovedAndDeleted", "none False one"),
        ("LinkToFolderMovedAsFile", "Could not find file '@/free'. same False"),

        // 옛 이름에 남은 것, 링크였던 이름이 가리키는 곳, 거기에 있는 것, 가리키던 파일에 있는 것.
        .. Each("LinkReplaced", FileMovesOver, "none False none one other"),
        ("LinkReplacedByNew MoveOver", "none False none mine one"),
        ("LinkReplacedFromAside MoveOver", "none False none mine one"),
        .. Each("LinkOutKept", ["Move", "MoveTo"], "none False same real"),
        .. Each("LinkOutReplaced", FileMovesOver, "none False none mine real"),
    ];

    /// <summary>제 폴더의 링크나 링크가 든 폴더를 folder로 옮기는 일. 허락한 폴더로는 옮기지 못한다.</summary>
    static IEnumerable<(string Work, string Answer)> LinkMovesIn =>
    [
        .. Each("LinkMovedIn", FileMoves, "none False same one one two"),
        .. Each("LinkToFolderMovedIn", FolderMoves, "none False same leaf leaf two"),
        .. Each("LinkInFolderMovedIn", FolderMoves, "none False same one one two"),
        ("LinkDeepInFolderMovedIn MoveFolder", "none False same one one two"),
        ("LinkToFolderInFolderMovedIn MoveFolder", "none False same leaf leaf two"),
    ];

    /// <summary>제 폴더 안에서만 옮기는 일. 허락한 폴더를 가리켜도 된다.</summary>
    static IEnumerable<(string Work, string Answer)> LinkMovesAside =>
    [
        .. Each("LinkAsideMoved", ["Move", "MoveTo"], "none False same one one two"),
        ("LinkToFolderAsideMoved MoveFolder", "none False same leaf leaf two"),
        ("LinkInFolderAsideMoved MoveFolder", "none False same one one two"),
        ("LinkAsideReplaced MoveOver", "none False none mine one"),
        ("LinkAsideOutReplaced MoveOver", "none False none mine real"),
    ];

    /// <summary>
    /// 링크를 옮기는 일 가운데 막는 것과 보통 .NET이 내는 답, 막는 까닭으로 말하는 것들. kinds는 그렇게 되는 폴더의 종류다.
    /// </summary>
    static IEnumerable<(string Work, string Answer, string[] Kinds, string[] Said)> LinkMoveStops =>
    [
        // 옮긴 링크로 이 실행의 것이 아닌 파일을 바꾼다.
        ("LinkOutMoved Write", "mine", ["born"], ["stopped: change ^/file"]),
        ("LinkOutMoved Append", "real+mine", ["born"], ["stopped: change ^/file"]),
        ("LinkOutToFolderMoved Write", "mine", ["born"], ["stopped: change ^/file"]),
        ("LinkOutInFolderMoved Write", "mine", ["born"], ["stopped: change ^/file"]),
        ("LinkOutToFolderInFolderMoved Write", "mine", ["born"], ["stopped: change ^/file"]),
        ("LinkAsideOutMoved Write", "mine", ["born", "allowed"], ["stopped: change ^/file"]),
        ("LinkAsideOutMovedIn Write", "mine", ["born"], ["stopped: change ^/file"]),

        // 이 실행의 것이 아닌 것의 자리와 보낸 폴더에는 링크를 두지 않는다. kept는 진짜 코드가 만들었고 이 실행은 만난 적이 없다.
        ("LinkMovedOnto file", "none False same", ["born"], ["stopped: make the symbolic link @/file"]),
        ("LinkMovedOnto kept", "none False same", ["born"], ["stopped: make the symbolic link @/kept"]),
        ("LinkMovedOntoByInfo file", "none False same", ["born"], ["stopped: make the symbolic link @/file"]),
        ("LinkMovedOntoOld", "none False same", ["born", "allowed"], ["stopped: ", "^/file"]),
        ("LinkMovedIntoDeep", "none False same", ["born", "allowed"], ["stopped: make the symbolic link @/deep/new"]),
        ("LinkAsideOutMovedDeep Write", "mine", ["born", "allowed"], ["stopped: make the symbolic link @/deep/new"]),

        // 이 실행이 만들지 않은 링크의 자리에 파일을 둔다.
        .. FileMovesOver.Select(static way => ("LinkHereReplaced " + way, "none False none mine one", (string[])["born"], (string[])["stopped: change @/link"])),
        .. OthersLinks.Select(static name => ("LinkOfOthersReplaced " + name, "none False none mine real", (string[])["born", "allowed"], (string[])["stopped: change ^/" + name])),

        // Windows는 링크를 옮기라고 하면 가리키던 파일을 옮기고, 링크의 자리에 옮기는 것은 스스로 거절한다.
        .. Replacings.SelectMany(static way => ReplacingLinks(way, isKept: way.EndsWith("Keeping", StringComparison.Ordinal))),
    ];

    /// <summary>링크를 옮기거나(Replacing) 링크의 자리에 옮기는(Replaced) File.Replace. 옛것을 남기면(isKept) 그것이 가리키던 파일의 링크다.</summary>
    static IEnumerable<(string Work, string Answer, string[] Kinds, string[] Said)> ReplacingLinks(string way, bool isKept)
    {
        var (moved, replaced) = OperatingSystem.IsWindows() ? ("nothing", "refused real") : ("real", isKept ? "changed" : "real");
        yield return ("LinkReplacing " + way, moved, ["born"], ["stopped: ", "@/free", "@/next", "symbolic link"]);
        yield return ("LinkReplacedBy " + way, replaced, ["born"], ["stopped: ", "@/free", "@/next", "symbolic link"]);
        if (!isKept) yield break;
        yield return ("LinkAsideReplacing " + way, moved, ["born", "allowed"], ["stopped: ", "~/free", "~/next", "symbolic link"]);
        yield return ("LinkAsideReplacedBy " + way, replaced, ["born", "allowed"], ["stopped: ", "~/free", "~/next", "symbolic link"]);
    }

    static IEnumerable<(string Kind, string Work, string[] Said)> LinkMoveStopWorks => LinkMoveStops.SelectMany(static stop => stop.Kinds, static (stop, kind) => (kind, stop.Work, stop.Said));

    static IEnumerable<string> LinkMoveInWorks => [.. LinkMovesIn.Select(static row => row.Work), "LinkAsideOutMovedIn Write"];

    /// <summary>옮겨서 제자리에 새 이름이 생기는 일. 폴더를 옮기면 그 안의 것도 새 이름이 된다.</summary>
    static IEnumerable<string> MovedWorks => [.. LinkMoves.Select(static row => row.Work), .. Writes.Select(static row => row.Work).Where(static work => work.StartsWith("Move", StringComparison.Ordinal))];

    static IEnumerable<(string Work, string Answer)> Rows => [.. Reads, .. Writes, .. LinkMovesAside, .. LinksFollowed];

    /// <summary>보통 실행의 답. macOS의 .NET은 덮어 베낄 때 받는 이름을 지우고 새로 복제한다(clonefile). 그 이름의 하드 링크만 끊어지고, 이어졌던 파일에는 옛 내용이 남는다.</summary>
    static IEnumerable<(string Work, string Answer)> UsualRows => [.. Rows, .. Links, .. LinksOut, .. Stops.Select(static stop => (stop.Work, OperatingSystem.IsMacOS() && stop.Work is "HardLinkOut CopyOver" or "HardLinkAsideOut CopyOver" ? "real" : stop.Answer)), .. LinkMoves, .. LinkMoveStops.Select(static stop => (stop.Work, stop.Answer))];

    static IEnumerable<string> LinkOutWorks => LinksOut.Select(static row => row.Work);

    static IEnumerable<string> LinkWorks => [.. Links.Select(static row => row.Work), .. LinkOutWorks];

    static IEnumerable<(string Work, string Said)> StopWorks => Stops.Select(static stop => (stop.Work, stop.Said));

    static IEnumerable<string> Works => UsualRows.Select(static row => row.Work);

    /// <summary>기호 링크를 만들 수 있는가. Windows는 관리자나 개발자 모드에만 허락한다.</summary>
    static readonly Lazy<bool> CanLink = new(static () =>
    {
        var folder = Harness.NewDirectory();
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
            Harness.Delete(folder);
        }
    });

    /// <summary>이 계정으로는 볼 수 없는 일을 건너뛴다. Unix의 관리자와, 백업 권한을 켠 Windows의 관리자는 볼 수 없게 막은 폴더도 본다.</summary>
    static void Needs(string work)
    {
        if (work.StartsWith("Link", StringComparison.Ordinal) && !CanLink.Value) Assert.Inconclusive("This account may not make symbolic links.");
        if (work.EndsWith("DeniedMidway", StringComparison.Ordinal) && Plain.Value.Of("plain", work).StartsWith('[')) Assert.Inconclusive("This account sees the folders that it may not list.");
    }

    /// <summary>그 일의 folder의 이름. 읽기만 하는 일은 하나를 함께 쓴다.</summary>
    static string FolderOf(string work) => InEighth(Reads.Any(read => read.Work == work) ? "read" : work);

    /// <summary>
    /// 허락한 폴더를 여덟으로 나눈다(자식 프로그램의 Again과 같다). 하나에 모두 두면 일 하나가 처음부터 다시 할 때마다 모든 일의 것을 베끼고, 일마다 하나씩 두면 부를 때마다 그 많은 폴더를 모두 본다.
    /// </summary>
    static string InEighth(string name) => Path.Combine($"{name.Length % 8}", name);

    /// <summary>자식 프로세스 하나와 그것이 만나는 폴더들. 시각은 고치지 않고 차례로 만들어 가른다: Linux에서는 생긴 시각을 정할 수 없다.</summary>
    sealed class World
    {
        readonly Dictionary<string, string> answers = [with(StringComparer.Ordinal)];
        readonly string root = FolderCopy.Real(Directory.CreateTempSubdirectory("proofmark-sent-path-").FullName);
        readonly string said;
        readonly string[] unlisted;

        /// <param name="kinds">폴더의 종류. 종류마다 <see cref="FolderOf"/>의 폴더들이 있다.</param>
        /// <param name="isStub">틀린 코드를 돌리는 실행처럼 감싸고 엔진의 변수를 준다. 아니면 감싸지 않은 프로그램을 그대로 돌린다.</param>
        public World(string[] kinds, bool isStub)
        {
            foreach (var folder in (string[])["copy", "original", "temporary", "sent"]) Directory.CreateDirectory(At(folder));
            var image = Image.Value;
            File.WriteAllBytes(At("copy/Proofmark.Cli.Tests.dll"), isStub ? DiskProbe.Wrap(image, definitions: new([.. Definitions.Shared])) : image);
            File.Copy(typeof(Prop).Assembly.Location, At("copy/Proofmark.dll"));
            File.WriteAllText(At("copy/Proofmark.Cli.Tests.runtimeconfig.json"), "{\"runtimeOptions\":{\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"" + Environment.Version.ToString(3) + "\"}}}"); // glossary-ignore: .NET의 설정 파일

            if (kinds.Contains("allowed")) Fill("allowed");
            foreach (var file in kinds.SelectMany(static kind => Works, (kind, work) => At($"old/{kind}/{work}/file")))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "real");
            }

            LinkToOthers(OthersLinks[0]);
            foreach (var bare in kinds.SelectMany(static _ => Works.Where(static work => work.StartsWith("LinkToFolderWithLink", StringComparison.Ordinal) || work.StartsWith("LinkUpThroughLink", StringComparison.Ordinal)), (kind, work) => At($"old/{kind}/{work}/bare")))
            {
                Directory.CreateDirectory(bare);
                if (CanLink.Value) File.CreateSymbolicLink(Path.Combine(bare, "up"), Path.Combine("..", "file"));
            }

            Thread.Sleep(30);
            var began = DateTime.UtcNow;
            Thread.Sleep(30);
            LinkToOthers(OthersLinks[1]);
            if (kinds.Contains("born")) Fill("born");
            foreach (var kind in kinds.Except(["allowed"]))
            {
                // 진짜 코드가 folder에 만든 링크와, 이 실행이 만난 적이 없는 파일.
                foreach (var folder in FileMovesOver.Select(way => $"{kind}/{FolderOf("LinkHereReplaced " + way)}"))
                {
                    Directory.CreateDirectory(At(folder));
                    File.WriteAllText(At(folder + "/file"), "real");
                    if (CanLink.Value) File.CreateSymbolicLink(At(folder + "/link"), "file");
                }

                File.WriteAllText(Path.Combine(Directory.CreateDirectory(At($"{kind}/{FolderOf("LinkMovedOnto kept")}")).FullName, "kept"), "real");
            }

            var before = Look([.. kinds, "old"]);
            var found = NamesOf([.. kinds, "old"]);
            var (exitCode, stdout, errors) = Harness.Process("dotnet", ["exec", At("copy/Proofmark.Cli.Tests.dll"), root, string.Join(',', kinds), .. Works], isStub ? Variables(began) : null, root);
            foreach (var line in Encoding.UTF8.GetString(stdout).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimEnd('\r').Split('\t')))
                if (line is [var asked, var answer]) answers[asked] = JsonDocument.Parse($"\"{answer}\"").RootElement.GetString()!;
            said = $"The program ended with {exitCode}.\n{errors}";
            Changed = string.Join("\n", before.Except(Look([.. kinds, "old"])));
            var listed = isStub ? File.ReadLines(At("made")).Select(static line => JsonDocument.Parse(line).RootElement.GetString()!) : [];
            unlisted = [.. NamesOf([.. kinds, "old"]).Except(found).Except(listed)];

            void LinkToOthers(string name)
            {
                if (!CanLink.Value) return;
                foreach (var kind in kinds)
                    foreach (var work in (string[])["LinkOfOthersGone", "LinkOfOthersReplaced"]) File.CreateSymbolicLink(At($"old/{kind}/{work} {name}/{name}"), "file");
            }
        }

        /// <summary>프로그램이 돌기 전에 있던 것 가운데 달라진 것.</summary>
        public string Changed { get; }

        /// <summary>그 일이 제 folder에 새로 만들고 지울 것으로 적지 않은 것.</summary>
        public string UnlistedOf(string kind, string work) => string.Join("\n", unlisted.Where(name => name.StartsWith(At($"{kind}/{FolderOf(work)}/"), StringComparison.Ordinal)));

        string At(string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

        /// <summary>그 일의 답. 이 세계마다 다른 경로는 표의 글자로 바꾼다. 다른 자리의 경로가 보이면 그대로 남는다.</summary>
        public string Of(string kind, string work)
        {
            if (!answers.TryGetValue($"{kind} {work}", out var answer)) throw new AssertFailedException(said);
            var folder = FolderOf(work);
            return answer.Replace(At($"{kind}/{folder}"), "@", StringComparison.Ordinal).Replace(At($"temporary/{kind}/{work}"), "~", StringComparison.Ordinal).Replace(At($"old/{kind}/{work}"), "^", StringComparison.Ordinal).Replace(Path.Combine(kind, folder), "%", StringComparison.Ordinal)
                .Replace(root + Path.DirectorySeparatorChar, "", StringComparison.Ordinal).Replace(Path.DirectorySeparatorChar, '/');
        }

        public void Delete() => Directory.Delete(root, recursive: true);

        void Fill(string kind)
        {
            foreach (var folder in Works.Select(FolderOf).Distinct())
            {
                Directory.CreateDirectory(At($"{kind}/{folder}/deep"));
                foreach (var file in (string[])["file", "deep/leaf"]) File.WriteAllText(At($"{kind}/{folder}/{file}"), "real");
            }
        }

        /// <summary>그 폴더들에 있는 것. 링크는 가리키는 곳만 적는다: 가리키던 것이 없어졌을 수 있다.</summary>
        List<string> Look(string[] kinds) => [.. NamesOf(kinds).Select(static name =>
        {
            FileInfo file = new(name);
            return file.LinkTarget is { } target ? $"{name} -> {target}" : file.Exists ? $"{name} {file.Attributes} {file.CreationTimeUtc:O} {file.LastWriteTimeUtc:O} {File.ReadAllText(name)}" : name;
        })];

        /// <summary>그 폴더들에 있는 것의 이름. 링크로 이어진 폴더에는 들어가지 않는다.</summary>
        List<string> NamesOf(string[] kinds) =>
            [.. kinds.Where(kind => Directory.Exists(At(kind))).SelectMany(kind => new FileSystemEnumerable<string>(At(kind), static (ref entry) => entry.ToFullPath(), new() { AttributesToSkip = 0, RecurseSubdirectories = true }) { ShouldRecursePredicate = static (ref entry) => (entry.Attributes & FileAttributes.ReparsePoint) == 0 })];

        /// <summary>CLI가 stub 호스트에 주는 것(CLI의 HostRun) 가운데 폴더에 닿는 것.</summary>
        Dictionary<string, string?> Variables(DateTime began)
        {
            string[] eighths = [.. Works.Select(static work => Path.GetDirectoryName(FolderOf(work))!).Distinct()];
            foreach (var eighth in eighths) FolderCopy.MakeStable(At("allowed/" + eighth), At("master/" + eighth), began);
            File.WriteAllLines(At("shadows"), eighths.Select(eighth => JsonSerializer.Serialize((string[])[At("allowed/" + eighth), At("master/" + eighth)])));
            File.WriteAllText(At("plan"), """{"single":false,"without":[],"products":{},"properties":[]}""");
            File.WriteAllText(At("left-before"), "");
            var temporary = At("temporary") + (OperatingSystem.IsWindows() ? "" : "/");
            return new(StringComparer.Ordinal)
            {
                [ResultFormat.StubVariable] = "0",
                [ResultFormat.StubPlanVariable] = At("plan"),
                [ResultFormat.StubDiskVariable] = string.Create(CultureInfo.InvariantCulture, $"{began.Ticks}\n{At("copy")}\n{At("original")}"),
                [ResultFormat.StubPathsVariable] = $"{At("stops")}\n{At("made")}\n{At("left-before")}",
                [ResultFormat.StubAllowVariable] = "\n" + string.Join(';', eighths.Select(eighth => At("allowed/" + eighth))),
                [ResultFormat.StubShadowVariable] = $"{At("sent")}\n{At("shadows")}\n",
                [ResultFormat.StubTemporaryVariable] = At("temporary"),
                [OperatingSystem.IsWindows() ? "TEMP" : "TMPDIR"] = temporary,
                [OperatingSystem.IsWindows() ? "TMP" : "TMPDIR"] = temporary,
            };
        }
    }

    static readonly Lazy<byte[]> Image = new(static () =>
    {
        var compiled = Sample.Compilation([("/repo/Program.cs", Program)], "Proofmark.Cli.Tests");
        // 이 시험의 어셈블리는 이름이 같아 참조할 수 없다.
        compiled = compiled.WithReferences(compiled.References.Where(static one => Path.GetFileNameWithoutExtension(one.Display) != "Proofmark.Cli.Tests")).WithOptions(compiled.Options.WithOutputKind(OutputKind.ConsoleApplication));
        using var image = new MemoryStream();
        var emitted = compiled.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    });

    static readonly Lazy<World> Plain = new(static () => new(["plain"], isStub: false)), Watched = new(static () => new(["born", "allowed"], isStub: true));

    static IEnumerable<Lazy<World>> Worlds => [Plain, Watched];

    /// <summary>프로세스를 나란히 띄운다. 띄우지 못하면 Lazy가 그 세계를 보는 시험마다 같은 예외를 던진다.</summary>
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

    /// <summary>표에 적은 답은 보통 .NET의 것이다. 감싸지 않고, 엔진의 변수 없이 돌린다. 막아야 하는 일은 막지 않으면 정말 그렇게 된다.</summary>
    [TestMethod]
    [DynamicData(nameof(UsualRows))]
    public void Usual_run_answers_this(string work, string answer)
    {
        Needs(work);
        Assert.AreEqual(answer, Plain.Value.Of("plain", work));
    }

    /// <summary>진짜 코드가 만든 폴더는 빈 자리로 보낸다. 거기서 다시 만들고 쓰고 옮겨도, 코드가 보는 경로는 제가 적은 것이다.</summary>
    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void Folder_that_the_real_code_made_keeps_its_own_name(string work, string answer)
    {
        Needs(work);
        Assert.AreEqual(answer, Watched.Value.Of("born", work));
    }

    /// <summary>허락한 폴더는 지금 내용의 사본으로 보낸다. 코드가 보는 경로는 허락한 폴더의 것이다.</summary>
    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void Allowed_folder_keeps_its_own_name(string work, string answer)
    {
        Needs(work);
        Assert.AreEqual(answer, Watched.Value.Of("allowed", work));
    }

    /// <summary>
    /// 허락한 폴더에는 기호 링크를 만들지 못한다. 사본에 놓인 링크는 사용자가 적은 대로 원본을 가리키므로, 거기에 쓰면 원본이 바뀐다. 만들기 전에 막으므로 링크를 만들 권한이 없어도 본다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(LinkWorks))]
    public void Symbolic_link_is_not_made_in_an_allowed_folder(string work) => StringAssert.StartsWith(Watched.Value.Of("allowed", work), MakesLink, StringComparison.Ordinal);

    /// <summary>진짜 코드가 만든 폴더에서는 새 이름을 제자리에 만든다. 그 링크는 보통 실행에서처럼 된다. 폴더가 통째로 필요해져 사본으로 보냈으면 허락한 폴더에서처럼 만들지 못한다.</summary>
    [TestMethod]
    [DynamicData(nameof(Links))]
    public void Symbolic_link_in_a_folder_that_the_real_code_made_works_or_is_not_made(string work, string answer)
    {
        Needs(work);
        if (Watched.Value.Of("born", work) is var made && !made.StartsWith(MakesLink, StringComparison.Ordinal)) Assert.AreEqual(answer, made);
    }

    /// <summary>그 링크를 거쳐도 이 실행의 것이 아닌 파일은 바꾸지 못한다.</summary>
    [TestMethod]
    [DynamicData(nameof(LinkOutWorks))]
    public void Thing_of_others_is_not_changed_through_a_link_in_a_folder_that_the_real_code_made(string work)
    {
        Needs(work);
        if (Watched.Value.Of("born", work) is var made && !made.StartsWith(MakesLink, StringComparison.Ordinal)) AssertStopped(made, "^/file");
    }

    /// <summary>
    /// 기호 링크를 옮기면 링크가 옮겨진다. 진짜 코드가 만든 폴더에서도 새 이름은 제자리에 있으므로 보통 실행에서처럼 된다. 가리키던 파일을 대신 옮기면 링크는 남고 파일은 없어진다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(LinkMoves))]
    public void Symbolic_link_itself_is_moved_in_a_folder_that_the_real_code_made(string work, string answer)
    {
        Needs(work);
        Assert.AreEqual(answer, Watched.Value.Of("born", work));
    }

    /// <summary>허락한 폴더에는 링크를 만들지 못하므로, 다른 데서 만든 링크나 링크가 든 폴더를 옮겨 오지도 못한다.</summary>
    [TestMethod]
    [DynamicData(nameof(LinkMoveInWorks))]
    public void Symbolic_link_is_not_moved_into_an_allowed_folder(string work)
    {
        Needs(work);
        StringAssert.StartsWith(Watched.Value.Of("allowed", work), MakesLink, StringComparison.Ordinal);
    }

    /// <summary>링크를 옮기는 일이 이 실행의 것이 아닌 것을 바꾸게 되면 막는다. 어느 것을 어떻게 하려 했는지 말한다.</summary>
    [TestMethod]
    [DynamicData(nameof(LinkMoveStopWorks))]
    public void Moving_a_symbolic_link_does_not_change_a_thing_of_others(string kind, string work, string[] said)
    {
        Needs(work);
        var answer = Watched.Value.Of(kind, work);
        StringAssert.StartsWith(answer, said[0], StringComparison.Ordinal);
        foreach (var part in said) StringAssert.Contains(answer, part, StringComparison.Ordinal);
    }

    static void AssertStopped(string answer, string said)
    {
        StringAssert.StartsWith(answer, "stopped: ", StringComparison.Ordinal);
        StringAssert.Contains(answer, said, StringComparison.Ordinal);
    }

    /// <summary>
    /// 연 손잡이, 하드 링크, 제 폴더의 링크로도 이 실행의 것이 아닌 파일은 바꾸지 못한다. 어느 파일의 것인지 모르는 손잡이처럼 사본으로 보낼 수 없는 것도 막는다. 무엇을 하려 했는지 말한다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(StopWorks))]
    public void Thing_that_cannot_be_kept_apart_is_stopped(string work, string said)
    {
        Needs(work);
        foreach (var kind in (string[])["born", "allowed"]) AssertStopped(Watched.Value.Of(kind, work), said);
    }

    /// <summary>제 이름으로 보여도 정말 바뀌는 것은 사본이다. 이 실행의 것이 아닌 파일도 그대로다.</summary>
    [TestMethod]
    public void Real_folders_stay_as_they_were() => Assert.AreEqual("", Watched.Value.Changed);

    /// <summary>제자리에 새로 만든 것은 실행이 끝난 뒤에 CLI가 지울 것으로 적는다. 옮겨서 생긴 것도 그렇다. 적지 않으면 사용자의 폴더에 남는다.</summary>
    [TestMethod]
    [DynamicData(nameof(MovedWorks))]
    public void Thing_moved_to_a_new_name_is_listed_for_removal(string work)
    {
        Needs(work);
        Assert.AreEqual("", Watched.Value.UnlistedOf("born", work));
    }
}
