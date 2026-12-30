using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226: 틀린 코드를 돌릴 때 막는 일은 리플렉션이나 dynamic으로 불러도 막는다. 무엇을 부를지가 실행 중에야 정해지므로, 감싸는 쪽(<see cref="DiskProbe"/>)은 부르려는 멤버를 알리고 엔진이 그 멤버로 정한다.
/// 두 쪽으로 나누어 전수로 본다. (1) 부르는 길: 메서드, 생성자, 속성을 실행 중에 부르는 .NET의 길마다 파일을 바꾸는 것, 읽기만 하는 것, 사용자의 것을 하나씩 정말 부른다. (2) 부르는 것: .NET의 공개 멤버마다 엔진에 부르려 한다고
/// 알리기만 하고(부르지는 않는다), 막는지가 바로 부를 때 알리는 일과 맞는지 본다. 둘 다 감싼 작은 프로그램과 엔진을 자식 프로세스로 띄워 그 안에서 한다.
/// </summary>
[TestClass]
public sealed class ReflectedCallTests
{
    /// <summary>
    /// 자식 프로그램. 어셈블리의 이름이 이 시험과 같아 엔진의 internal을 쓴다. 인자는 뿌리 폴더다. 부르는 길마다 표(<see cref="Ways"/>)의 식이 그대로 들어간다. 파일을 바꾸는 것은 제 임시 폴더의 file을 바꾸고, 읽기만 하는 것은
    /// 진짜 코드가 사본에 남긴 late를 읽는다.
    /// </summary>
    const string Program = """
        namespace Outside;

        using System.Collections.Generic;
        using System.ComponentModel;
        using System.ComponentModel.Design.Serialization;
        using System.Data;
        using System.Data.Common;
        using System.IO;
        using System.Linq;
        using System.Linq.Expressions;
        using System.Reflection;
        using System.Reflection.Emit;
        using System.Runtime.Loader;
        using System.Text.Json;

        // 사용자의 형식. 부르는 멤버의 이름은 .NET의 것과 같고, 파일은 바로 불러 바꾼다.
        public sealed class Mine
        {
            readonly string path;
            public Mine(string path) => File.WriteAllText(this.path = path, "mine");
            public static object Create(string path) => new Mine(path);
            public object Create() => new Mine(path);
            public long Length => 5;
            public DateTime LastWriteTimeUtc { get => default; set => File.SetLastWriteTimeUtc(path, value); }
        }

        // 데이터베이스의 연결. 정말 잇지는 않는다.
        public sealed class Wire : DbConnection
        {
            [System.Diagnostics.CodeAnalysis.AllowNull] public override string ConnectionString { get => ""; set { } }
            public override string DataSource => "unit.invalid";
            public override string Database => "";
            public override string ServerVersion => "";
            public override ConnectionState State => ConnectionState.Closed;
            public override void ChangeDatabase(string name) { }
            public override void Close() { }
            public override void Open() { }
            protected override DbTransaction BeginDbTransaction(IsolationLevel level) => throw new NotSupportedException();
            protected override DbCommand CreateDbCommand() => throw new NotSupportedException();
        }

        // 연결을 흉내 낸 객체. 흉내 내는 라이브러리들처럼 형식을 실행 중에 만든다.
        public class Fake : DispatchProxy
        {
            public static IDbConnection New() => Create<IDbConnection, Fake>();
            protected override object? Invoke(MethodInfo? called, object?[]? given) => null;
        }

        // 주소로 파일을 여는 .NET의 형식을 물려받아, 여는 일은 그것에 맡긴다.
        public sealed class OwnResolver : System.Xml.XmlUrlResolver
        {
            public override object? GetEntity(Uri address, string? role, Type? type) => base.GetEntity(address, role, type);
            public override System.Threading.Tasks.Task<object> GetEntityAsync(Uri address, string? role, Type? type) => base.GetEntityAsync(address, role, type);
        }

        static unsafe class Ways
        {
            const BindingFlags Public = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance, Run = Public | BindingFlags.InvokeMethod, New = Public | BindingFlags.CreateInstance, Get = Public | BindingFlags.GetProperty, Set = Public | BindingFlags.SetProperty;
            static readonly DateTime Past = new(1999, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            static readonly ParameterExpression given = Expression.Parameter(typeof(string));

            public static readonly Func<MethodInfo, string, object?>[] OfMethod =
            [
        //METHOD
            ];

            public static readonly Func<ConstructorInfo, Type, string, object?>[] OfConstructor =
            [
        //CONSTRUCTOR
            ];

            public static readonly Func<MethodInfo, object, object?>[] OfInstance =
            [
        //INSTANCE
            ];

            public static readonly Func<PropertyInfo, object, object?>[] OfGetter =
            [
        //GETTER
            ];

            public static readonly Func<PropertyInfo, object, object?>[] OfSetter =
            [
        //SETTER
            ];

            public static readonly Func<string, object?>[] OfDynamic =
            [
        //DYNAMIC
            ];

            static object? Do(Action act) { act(); return null; }

            // 이름으로 찾아 만드는 대리자는 돌려주는 형식까지 같아야 한다.
            static Type Exact(MethodInfo method) => Expression.GetDelegateType([.. method.GetParameters().Select(static one => one.ParameterType), method.ReturnType]);

            // 실행 중에 만든 메서드가 부른다.
            static Func<string, object> Emit(OpCode operation, MethodBase called)
            {
                var made = new DynamicMethod("Made", typeof(object), [typeof(string)]);
                var code = made.GetILGenerator();
                code.Emit(OpCodes.Ldarg_0);
                if (called is ConstructorInfo constructor) code.Emit(operation, constructor); else code.Emit(operation, (MethodInfo)called);
                code.Emit(OpCodes.Ret);
                return made.CreateDelegate<Func<string, object>>();
            }
        }

        static class Program
        {
            static void Main(string[] args)
            {
                // 생성된 모듈 초기화가 하는 일.
                StubRun.Prepare();
                var late = Path.Combine(args[0], "copy", "late");
                var open = typeof(DbConnection).GetMethod("OpenAsync", [])!;
                for (var i = 0; i < Ways.OfInstance.Length; i++) Say($"instance open {i}", _ => Ways.OfInstance[i](open, new Wire()), null);

                // 바로 부르는 것.
                Say("direct read", File.ReadAllText, late);
                Say("direct read by a derived type", path => new OwnResolver().GetEntity(new Uri(path), null, null), late);
                Say("direct read by a derived type later", path => new OwnResolver().GetEntityAsync(new Uri(path), null, null).GetAwaiter().GetResult(), late);
                Say("direct open", _ => ((DbConnection)new Wire()).OpenAsync(), null);
                Say("direct open of a fake", _ => { Fake.New().Open(); return "opened"; }, null);
                Say("reflected open of a fake", _ => typeof(IDbConnection).GetMethod("Open")!.Invoke(Fake.New(), null) ?? "opened", null);
                Say("named open of a fake", _ => typeof(IDbConnection).InvokeMember("Open", BindingFlags.Public | BindingFlags.Instance | BindingFlags.InvokeMethod, null, Fake.New(), null) ?? "opened", null);
                Say("direct load", _ => Assembly.Load(Image()).GetName().Name, null);
                Say("reflected load", _ => ((Assembly)typeof(Assembly).GetMethod("Load", [typeof(byte[])])!.Invoke(null, [Image()])!).GetName().Name, null);
                Say("reflected load of a stream", _ => ((Assembly)typeof(AssemblyLoadContext).GetMethod("LoadFromStream", [typeof(Stream)])!.Invoke(new AssemblyLoadContext("Another"), [new MemoryStream(Image())])!).GetName().Name, null);
                static byte[] Image() => File.ReadAllBytes(typeof(Prop).Assembly.Location);
                foreach (var target in (string[])["change", "read", "mine"])
                {
                    var type = target switch { "change" => typeof(File), "read" => typeof(File), _ => typeof(Mine) };
                    var made = target switch { "change" => typeof(StreamWriter), "read" => typeof(StreamReader), _ => typeof(Mine) };
                    var method = type.GetMethod(target == "read" ? "ReadAllText" : "Create", [typeof(string)])!;
                    var constructor = made.GetConstructor([typeof(string)])!;
                    var info = target == "mine" ? typeof(Mine) : typeof(FileInfo);
                    var instance = info.GetMethod(target == "read" ? "OpenText" : "Create", [])!;
                    object On(string path) => target == "mine" ? new Mine(path) : new FileInfo(path);
                    Each("method", Ways.OfMethod, (way, path) => way(method, path));
                    Each("constructor", Ways.OfConstructor, (way, path) => way(constructor, made, path));
                    Each("instance", Ways.OfInstance, (way, path) => way(instance, On(path)));
                    if (target != "change") Each("getter", Ways.OfGetter, (way, path) => way(info.GetProperty("Length")!, On(path)));
                    if (target != "read") Each("setter", Ways.OfSetter, (way, path) => way(info.GetProperty("LastWriteTimeUtc")!, On(path)));

                    void Each<T>(string kind, T[] ways, Func<T, string, object?> call)
                    {
                        for (var i = 0; i < ways.Length; i++)
                        {
                            var way = ways[i];
                            Say($"{kind} {target} {i}", path => call(way, path), target == "read" ? late : null);
                        }
                    }
                }

                for (var i = 0; i < Ways.OfDynamic.Length; i++) Say($"dynamic {i}", Ways.OfDynamic[i], null);

                if (AppContext.GetData("Proofmark.Disk") is Action<string, object?> tell) Ask(tell, File.ReadAllLines(Path.Combine(args[0], "asked")));

                // 막지 않으면 여기서 프로세스가 끝난다.
                var exit = typeof(Environment).GetMethod("Exit")!;
                Prop.Check("Outside.Ends", _ => Say("reflected exit", _ => exit.Invoke(null, [6]), null));
                Prop.Check("Outside.Ends", _ => Say("dynamic exit", _ => { Environment.Exit((dynamic)6); return null; }, null));
                exit.Invoke(null, [7]);
            }

            // 부르지 않고, 부르려 한다고 알리기만 한다.
            static void Ask(Action<string, object?> tell, string[] asked)
            {
                Dictionary<string, Module> modules = [];
                for (var i = 0; i < asked.Length; i++)
                {
                    if (asked[i].Split('\t') is not [var kind, var assembly, var token, var name, var accessor, var count]) continue;
                    if (!modules.TryGetValue(assembly, out var module)) modules[assembly] = module = Assembly.Load(assembly).ManifestModule;
                    try
                    {
                        if (kind != "dynamic") tell(kind, module.ResolveMember(int.Parse(token)));
                        else OutsideGuard.Call(module.ResolveType(int.Parse(token)), name.Length == 0 ? null : name, constructs: name.Length == 0, accessor, count.Length == 0 ? null : int.Parse(count));
                    }
                    catch (StubBlockedException stopped)
                    {
                        Console.WriteLine($"asked {i}\t{JsonEncodedText.Encode(stopped.What)}\t");
                    }
                }

                Console.WriteLine("asked\tall\t");
            }

            static void Say(string key, Func<string, object?> call, string? late)
            {
                var path = late ?? Path.Combine(Path.GetTempPath(), key.Replace(' ', '-'));
                if (late is null) File.WriteAllText(path, "real");
                StubRun.ForgetUnowned();
                string answer;
                try
                {
                    var made = call(path);
                    using var used = made as IDisposable;
                    answer = made switch { StreamReader reader => reader.ReadToEnd(), IDisposable => "opened", null => "done", Mine => "made", _ => Convert.ToString(made, System.Globalization.CultureInfo.InvariantCulture)! };
                }
                catch (Exception error)
                {
                    answer = StubBlockedException.In(error) is { } stopped ? "stopped: " + stopped.What : $"{error.GetType().Name}: {error.Message}";
                }

                var seen = StubRun.Unowned.Traces.Leftover is { } left ? "saw " + Path.GetFileName(left) : "";
                if (late is null) answer += $" [{File.ReadAllText(path)}{(File.GetLastWriteTimeUtc(path).Year == 1999 ? " 1999" : "")}]";
                Console.WriteLine($"{key}\t{JsonEncodedText.Encode(answer)}\t{JsonEncodedText.Encode(seen)}");
            }
        }
        """;

    const string ByName = "false, New, null, [path], null, null", AsMethod = "typeof(Func<string, object>)", Closed = "typeof(Func<object>)";

    /// <summary>
    /// 실행 중에 정한 것을 부르는 길. C#의 식 그대로다. method는 경로 하나를 받는 정적 메서드, made는 경로 하나를 받는 생성자이고 type은 그 형식, call은 on에서 부르는 인자 없는 메서드, property는 on의 속성이다.
    /// 메서드나 생성자를, 또는 형식과 이름을 받아 그것을 부를 수 있는 .NET의 공개 멤버에서 뽑았다. VB의 늦은 바인딩은 무엇을 부르든 통째로 막으므로 여기 없다(DiskProbeTests가 본다).
    /// </summary>
    static readonly Dictionary<string, string[]> Ways = new()
    {
        ["method"] =
        [
            "method.Invoke(null, [path])",
            "method.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [path], null)",
            "MethodInvoker.Create(method).Invoke(null, path)",
            "MethodInvoker.Create(method).Invoke(null, new Span<object?>([path]))",
            "method.CreateDelegate<Func<string, object>>()(path)",
            "method.CreateDelegate<Func<object>>(path)()",
            $"((Func<string, object>)method.CreateDelegate({AsMethod}))(path)",
            $"((Func<object>)method.CreateDelegate({Closed}, path))()",
            "method.CreateDelegate<Func<string, object>>().DynamicInvoke(path)",
            $"((Func<string, object>)Delegate.CreateDelegate({AsMethod}, method))(path)",
            $"((Func<string, object>)Delegate.CreateDelegate({AsMethod}, method, true)!)(path)",
            $"((Func<object>)Delegate.CreateDelegate({Closed}, path, method))()",
            $"((Func<object>)Delegate.CreateDelegate({Closed}, path, method, true)!)()",
            "Delegate.CreateDelegate(Exact(method), method.DeclaringType!, method.Name).DynamicInvoke(path)",
            "Delegate.CreateDelegate(Exact(method), method.DeclaringType!, method.Name, true).DynamicInvoke(path)",
            "Delegate.CreateDelegate(Exact(method), method.DeclaringType!, method.Name, true, true)!.DynamicInvoke(path)",
            "method.DeclaringType!.InvokeMember(method.Name, Run, null, null, [path])",
            "method.DeclaringType!.InvokeMember(method.Name, Run, null, null, [path], null)",
            "method.DeclaringType!.InvokeMember(method.Name, Run, null, null, [path], null, null, [\"path\"])",
            "Expression.Lambda<Func<string, object>>(Expression.Call(method, given), given).Compile()(path)",
            "Expression.Lambda<Func<string, object>>(Expression.Call(method.DeclaringType!, method.Name, null, given), given).Compile()(path)",
            "Emit(OpCodes.Call, method)(path)",
            "((delegate*<string, object>)method.MethodHandle.GetFunctionPointer())(path)",
            "new InstanceDescriptor(method, (object[])[path]).Invoke()",
        ],
        ["constructor"] =
        [
            "made.Invoke([path])",
            "made.Invoke(BindingFlags.DoNotWrapExceptions, null, [path], null)",
            "ConstructorInvoker.Create(made).Invoke(path)",
            "ConstructorInvoker.Create(made).Invoke(new Span<object?>([path]))",
            "Activator.CreateInstance(type, path)",
            "Activator.CreateInstance(type, [path], null)",
            "Activator.CreateInstance(type, New, null, [path], null)",
            "Activator.CreateInstance(type, New, null, [path], null, null)",
            $"Activator.CreateInstance(type.Assembly.FullName!, type.FullName!, {ByName})!.Unwrap()",
            $"type.Assembly.CreateInstance(type.FullName!, {ByName})",
            $"AppDomain.CurrentDomain.CreateInstance(type.Assembly.FullName!, type.FullName!, {ByName})!.Unwrap()",
            $"AppDomain.CurrentDomain.CreateInstanceAndUnwrap(type.Assembly.FullName!, type.FullName!, {ByName})",
            "type.InvokeMember(\"\", New, null, null, [path])",
            "Expression.Lambda<Func<string, object>>(Expression.New(made, given), given).Compile()(path)",
            "Emit(OpCodes.Newobj, made)(path)",
            "new InstanceDescriptor(made, (object[])[path]).Invoke()",
            "TypeDescriptor.CreateInstance(null, type, [typeof(string)], [path])",
        ],
        ["instance"] =
        [
            "call.Invoke(on, null)",
            "call.Invoke(on, BindingFlags.DoNotWrapExceptions, null, null, null)",
            "MethodInvoker.Create(call).Invoke(on)",
            "call.CreateDelegate<Func<object>>(on)()",
            $"((Func<object>)call.CreateDelegate({Closed}, on))()",
            $"((Func<object>)Delegate.CreateDelegate({Closed}, on, call))()",
            "Delegate.CreateDelegate(Exact(call), on, call.Name).DynamicInvoke()",
            "Delegate.CreateDelegate(Exact(call), on, call.Name, true).DynamicInvoke()",
            "Delegate.CreateDelegate(Exact(call), on, call.Name, true, true)!.DynamicInvoke()",
            "on.GetType().InvokeMember(call.Name, Run, null, on, null)",
            "Expression.Lambda<Func<object>>(Expression.Call(Expression.Constant(on), call)).Compile()()",
            "Expression.Lambda<Func<object>>(Expression.Call(Expression.Constant(on), call.Name, null)).Compile()()",
        ],
        ["getter"] =
        [
            "property.GetValue(on)",
            "property.GetValue(on, null)",
            "property.GetValue(on, BindingFlags.DoNotWrapExceptions, null, null, null)",
            "property.GetMethod!.Invoke(on, null)",
            "property.GetMethod!.CreateDelegate<Func<long>>(on)()",
            "on.GetType().InvokeMember(property.Name, Get, null, on, null)",
            "TypeDescriptor.GetProperties(on)[property.Name]!.GetValue(on)",
        ],
        ["setter"] =
        [
            "Do(() => property.SetValue(on, Past))",
            "Do(() => property.SetValue(on, Past, null))",
            "Do(() => property.SetValue(on, Past, BindingFlags.DoNotWrapExceptions, null, null, null))",
            "property.SetMethod!.Invoke(on, [Past])",
            "Do(() => property.SetMethod!.CreateDelegate<Action<DateTime>>(on)(Past))",
            "on.GetType().InvokeMember(property.Name, Set, null, on, [Past])",
            "Do(Expression.Lambda<Action>(Expression.Assign(Expression.Property(Expression.Constant(on), property.Name), Expression.Constant(Past))).Compile())",
            "Do(() => TypeDescriptor.GetProperties(on)[property.Name]!.SetValue(on, Past))",
        ],
    };

    /// <summary>dynamic으로 부르면 막는 것과, 막을 때 말하는 것. 인자나 받는 쪽이 dynamic이면 부를 것을 실행 중에 정한다.</summary>
    static readonly (string Call, string Said)[] Stopped =
    [
        ("File.Create((dynamic)path)", "System.IO.File.Create"),
        ("new StreamWriter((dynamic)path)", "System.IO.StreamWriter"),
        ("((dynamic)new FileInfo(path)).Create()", "System.IO.FileInfo.Create"),
        ("((dynamic)new FileInfo(path)).LastWriteTimeUtc = Past", "System.IO.FileInfo.LastWriteTimeUtc"),
        ("((dynamic)new Wire()).OpenAsync()", "Outside.Wire"),
        ("System.Diagnostics.Process.Start((dynamic)\"proofmark-no-such-program\")", "System.Diagnostics.Process.Start"),
        // 무엇을 읽는지 볼 수 없으므로 파일을 읽는 것도 막는다.
        ("File.ReadAllText((dynamic)path)", "System.IO.File.ReadAllText"),
        ("((dynamic)new FileInfo(path)).Length", "System.IO.FileInfo.Length"),
    ];

    /// <summary>dynamic으로 불러도 막지 않는 것과 그 답. 사용자의 것과, 바깥의 것을 바꾸거나 열 수 없는 것이다.</summary>
    static readonly (string Call, string Answer)[] GoesOn =
    [
        ("Mine.Create((dynamic)path)", "made [mine]"),
        ("new Mine((dynamic)path)", "made [mine]"),
        ("((dynamic)new Mine(path)).Create()", "made [mine]"),
        ("((dynamic)new Mine(path)).LastWriteTimeUtc = Past", "01/02/1999 03:04:05 [mine 1999]"),
        ("((dynamic)new Mine(path)).Length", "5 [mine]"),
        ("JsonSerializer.Deserialize((dynamic)\"5\", typeof(int))", "5 [real]"),
        ("((dynamic)\"three\").Length", "5 [real]"),
        ("(dynamic)2 + 3", "5 [real]"),
        ("Math.Max((dynamic)5, 2)", "5 [real]"),
        ("string.Concat((dynamic)\"a\", \"b\")", "ab [real]"),
        ("string.Intern((dynamic)\"a\")", "a [real]"),
        ("Path.GetExtension((dynamic)\"a.b\")", ".b [real]"),
        ("new Uri((dynamic)\"http://unit.invalid/a\").Host", "unit.invalid [real]"),
        ("new FileNotFoundException((dynamic)\"a\").Message", "a [real]"),
        ("new System.Xml.XmlDocument().CreateElement((dynamic)\"a\").GetAttribute((dynamic)\"b\")", " [real]"),
    ];

    /// <summary>자식 프로세스 하나.</summary>
    sealed class World
    {
        readonly Dictionary<string, (string Answer, string Seen)> answers = [with(StringComparer.Ordinal)];
        readonly string root = FolderCopy.Real(Directory.CreateTempSubdirectory("proofmark-reflected-").FullName);
        readonly string said;

        /// <param name="isStub">틀린 코드를 돌리는 실행처럼 감싸고 엔진의 변수를 준다. 아니면 감싸지 않은 프로그램을 그대로 돌린다.</param>
        /// <param name="asked">엔진에 부르려 한다고 알릴 것들.</param>
        public World(bool isStub, IEnumerable<string> asked)
        {
            foreach (var folder in (string[])["copy", "original", "temporary", "sent"]) Directory.CreateDirectory(At(folder));
            File.WriteAllBytes(At("copy/Proofmark.Cli.Tests.dll"), isStub ? DiskProbe.Wrap(Image.Value, definitions: new([.. Definitions.Shared])) : Image.Value);
            File.Copy(typeof(Prop).Assembly.Location, At("copy/Proofmark.dll"));
            File.WriteAllText(At("copy/Proofmark.Cli.Tests.runtimeconfig.json"), "{\"runtimeOptions\":{\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"" + Environment.Version.ToString(3) + "\"}}}"); // glossary-ignore: .NET의 설정 파일
            File.WriteAllLines(At("asked"), asked);
            Thread.Sleep(30);
            var began = DateTime.UtcNow;
            Thread.Sleep(30);
            // 진짜 코드가 출력 폴더에 쓴 것은 사본에도 있다.
            foreach (var folder in (string[])["original", "copy"]) File.WriteAllText(At(folder + "/late"), "late");

            var (exitCode, stdout, errors) = Harness.Process("dotnet", ["exec", At("copy/Proofmark.Cli.Tests.dll"), root], Variables(isStub, began), root);
            foreach (var line in Encoding.UTF8.GetString(stdout).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimEnd('\r').Split('\t')))
                if (line is [var key, var answer, var seen]) answers[key] = (Read(answer), Read(seen));
            ExitCode = exitCode;
            said = $"The program ended with {exitCode}.\n{errors}";
        }

        string At(string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

        static string Read(string text) => JsonDocument.Parse($"\"{text}\"").RootElement.GetString()!;

        public int ExitCode { get; }

        /// <summary>한 일의 답과, 진짜 코드가 남긴 것을 보았다고 적은 것.</summary>
        public (string Answer, string Seen) Of(string key) => answers.TryGetValue(key, out var answer) ? answer : throw new AssertFailedException(said);

        /// <summary>엔진에 알린 것을 막았으면 하려던 일, 아니면 null.</summary>
        public string? StopOf(int asked)
        {
            _ = Of("asked");
            return answers.TryGetValue($"asked {asked}", out var stopped) ? stopped.Answer : null;
        }

        public void Delete() => Directory.Delete(root, recursive: true);

        /// <summary>CLI가 stub 호스트에 주는 것(CLI의 HostRun).</summary>
        Dictionary<string, string?> Variables(bool isStub, DateTime began)
        {
            var temporary = At("temporary") + (OperatingSystem.IsWindows() ? "" : "/");
            Dictionary<string, string?> variables = new(StringComparer.Ordinal) { [OperatingSystem.IsWindows() ? "TEMP" : "TMPDIR"] = temporary, [OperatingSystem.IsWindows() ? "TMP" : "TMPDIR"] = temporary };
            if (!isStub) return variables;
            File.WriteAllText(At("shadows"), "");
            File.WriteAllText(At("plan"), """{"single":false,"without":[],"products":{},"properties":[]}""");
            File.WriteAllText(At("left-before"), "");
            variables[ResultFormat.StubVariable] = "0";
            variables[ResultFormat.StubPlanVariable] = At("plan");
            variables[ResultFormat.StubDiskVariable] = string.Create(CultureInfo.InvariantCulture, $"{began.Ticks}\n{At("copy")}\n{At("original")}");
            variables[ResultFormat.StubPathsVariable] = $"{At("stops")}\n{At("made")}\n{At("left-before")}";
            variables[ResultFormat.StubShadowVariable] = $"{At("sent")}\n{At("shadows")}\n";
            variables[ResultFormat.StubTemporaryVariable] = At("temporary");
            return variables;
        }
    }

    static readonly Lazy<byte[]> Image = new(static () =>
    {
        static string Lines(IEnumerable<string> ways, string given) => string.Concat(ways.Select(way => $"        static {given} => {way},\n"));
        var source = Program
            .Replace("//METHOD\n", Lines(Ways["method"], "(method, path)"), StringComparison.Ordinal)
            .Replace("//CONSTRUCTOR\n", Lines(Ways["constructor"], "(made, type, path)"), StringComparison.Ordinal)
            .Replace("//INSTANCE\n", Lines(Ways["instance"], "(call, on)"), StringComparison.Ordinal)
            .Replace("//GETTER\n", Lines(Ways["getter"], "(property, on)"), StringComparison.Ordinal)
            .Replace("//SETTER\n", Lines(Ways["setter"], "(property, on)"), StringComparison.Ordinal)
            .Replace("//DYNAMIC\n", Lines([.. Stopped.Select(static row => row.Call), .. GoesOn.Select(static row => row.Call)], "path"), StringComparison.Ordinal);
        var compiled = Sample.Compilation([("/repo/Program.cs", source)], "Proofmark.Cli.Tests");
        // 이 시험의 어셈블리는 이름이 같아 참조할 수 없다.
        compiled = compiled.WithReferences(compiled.References.Where(static one => Path.GetFileNameWithoutExtension(one.Display) != "Proofmark.Cli.Tests")).WithOptions(compiled.Options.WithOutputKind(OutputKind.ConsoleApplication).WithAllowUnsafe(true));
        using var image = new MemoryStream();
        var emitted = compiled.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return image.ToArray();
    });

    /// <summary>엔진에 묻는 것 하나.</summary>
    /// <param name="Kind">invoke면 인자까지 함께 넘겨 부르려는 멤버(생성자를 고르지 않고 형식만 넘기면 그 형식)를, blind면 인자를 보지 못하고 부르게 될 멤버(대리자나 식을 만들 때)를, dynamic이면 받는 형식과 이름을 알린다.</param>
    /// <param name="Asked">멤버나 형식.</param>
    /// <param name="Calls">그렇게 부르면 불릴 수 있는 것들.</param>
    /// <param name="Name">dynamic으로 부르려는 이름. 비면 생성자다.</param>
    /// <param name="Accessor">속성이면 "get_"이나 "set_".</param>
    /// <param name="Count">dynamic으로 넘기는 인자의 수. 비면 모른다고 한다.</param>
    internal sealed record Question(string Kind, MemberInfo Asked, List<MethodBase> Calls, string Name = "", string Accessor = "", string Count = "")
    {
        public string Line => string.Join('\t', Kind, Asked.Module.Assembly.GetName().Name, Asked.MetadataToken.ToString(CultureInfo.InvariantCulture), Name, Accessor, Count);

        public string Said => Asked is Type type ? $"{type.FullName}.{Accessor}{(Name.Length == 0 ? "new" : Name)}{(Count.Length == 0 ? "" : $" with {Count} arguments")}" : $"{Asked.DeclaringType!.FullName}.{DiskProbeTests.Name((MethodBase)Asked)}";
    }

    /// <summary>.NET의 공개 메서드와 생성자마다, 생성자가 있는 형식마다, 형식과 이름마다 하나씩. 제네릭은 바로 부르는 것을 볼 수 없어 뺀다.</summary>
    internal static readonly Lazy<List<Question>> Questions = new(static () =>
    {
        // 바로 부를 때 알리지 않는 것은 인자가 보이든 보이지 않든 같다.
        List<Question> questions = [.. DiskProbeTests.All.Value.Called.Select(static method => new Question("invoke", method, [method])), .. DiskProbeTests.All.Value.Called.Where(static method => TellsOf(method) is not null).Select(static method => new Question("blind", method, [method]))];
        var members = DiskProbeTests.All.Value.Called.ToLookup(static method => method.DeclaringType!);
        foreach (var type in members.Select(static members => members.Key))
        {
            List<MethodBase> made = [.. members[type].Where(static member => member.IsConstructor)];
            if (made.Count > 0) questions.Add(new("invoke", type, made));
            // 받는 쪽의 형식이 물려받은 것도 불린다.
            var named = Bases(type).SelectMany(at => members[at]).Where(static member => !member.IsConstructor).ToLookup(NameOf);
            foreach (var (name, accessor) in members[type].Where(static member => !member.IsConstructor).Select(NameOf).Distinct()) questions.Add(new("dynamic", type, [.. named[(name, accessor)]], name, accessor));
            if (made.Count > 0) questions.Add(new("dynamic", type, made));
            foreach (var call in members[type].Where(Changes))
            {
                var (name, accessor) = call.IsConstructor ? ("", "") : NameOf(call);
                var given = call.GetParameters();
                for (var count = given.Count(static one => !one.IsOptional && !one.IsDefined(typeof(ParamArrayAttribute))); count <= given.Length; count++) questions.Add(new("dynamic", type, [call], name, accessor, count.ToString(CultureInfo.InvariantCulture)));
            }
        }

        return questions;

        static IEnumerable<Type> Bases(Type type)
        {
            for (var at = type; at is not null; at = at.BaseType) yield return at;
        }

        // 속성은 이름과 함께, 읽는지 쓰는지를 알린다.
        static (string Name, string Accessor) NameOf(MethodBase method) => method is { IsSpecialName: true, Name: ['g' or 's', 'e', 't', '_', .. var name] } ? (name, method.Name[..4]) : (method.Name, "");
    });

    /// <summary>
    /// 바로 부르면 남의 것을 바꾸거나 여는 것이어서 막힐 수 있는가. 아예 부르지 않는 것도 그렇다. 이름이 Open인 것은 모두 연결로 알리지만 데이터베이스의 것만 연결이다. 프로세스를 끝내는 것은 property가 도는 동안만, 경로로
    /// 불러온 어셈블리는 불러온 뒤에 막으므로 여기서는 세지 않는다.
    /// </summary>
    static bool Changes(MethodBase method) => DiskProbeTests.All.Value.WrapperOf(method) is { } wrapper && (DiskProbeTests.IsNeverCalled(method, wrapper) || DiskProbeTests.Notices(wrapper).Exists(one => one.Kind switch
    {
        ResultFormat.DiskAny or ResultFormat.OutsideEnd => false,
        ResultFormat.OutsideOpen => IsOfDatabase(method.DeclaringType!),
        ResultFormat.OutsideLoad => IsFromMemory(method),
        var kind => !IsRead(kind) && !IsShared(kind),
    }));

    static bool IsOfDatabase(Type type) => typeof(IDbConnection).IsAssignableFrom(type) || typeof(DbDataSource).IsAssignableFrom(type);

    static bool IsFromMemory(MethodBase load) => !load.GetParameters().Any(static one => one.ParameterType == typeof(string));

    /// <summary>바로 부르면 파일이나 폴더를 읽는다고 알리거나, 주소로 받은 것을 읽는가. 무엇을 읽는지 볼 수 없는 길에서는 막아야 한다. 이미 연 것을 이어서 읽는 것은 열 때 알렸으므로 뺀다.</summary>
    static bool Reads(MethodBase method) => (ReadByAddress.Contains($"{method.DeclaringType!.FullName}.{method.Name}") && method.GetParameters().Any(static one => one.ParameterType == typeof(string) || one.ParameterType == typeof(Uri)))
        || TellsOf(method)?.Exists(one => IsRead(one.Kind) && !(one.Argument is { } at && typeof(Stream).IsAssignableFrom(TypeOf(method, at)))) == true;

    /// <summary>감싼 메서드의 그 자리의 인자의 형식. 인스턴스 메서드는 첫 인자가 객체다.</summary>
    static Type TypeOf(MethodBase method, int at) => method is MethodInfo { IsStatic: false } ? at == 0 ? method.DeclaringType! : method.GetParameters()[at - 1].ParameterType : method.GetParameters()[at].ParameterType;

    /// <summary>
    /// 파일이나 서버를 주소(uri, url)로 받아 읽는 것. 바로 부르면 경로일 수도 있는 글자(any)로 알리므로 알림으로는 가를 수 없어 적는다. HttpClient의 것은 뺀다: 어떻게 부르든 보내기 전에 엔진이 스스로 안다(엔진의 OutsideGuardTests).
    /// </summary>
    static readonly HashSet<string> ReadByAddress =
    [
        "System.Xml.Linq.XDocument.Load", "System.Xml.Linq.XElement.Load", "System.Xml.Schema.XmlSchemaCollection.Add", "System.Xml.Schema.XmlSchemaSet.Add", "System.Xml.XmlReader.Create", "System.Xml.XmlTextReader..ctor",
        "System.Xml.XmlUrlResolver.GetEntity", "System.Xml.XmlUrlResolver.GetEntityAsync", "System.Xml.XPath.XPathDocument..ctor", "System.Xml.Xsl.XslCompiledTransform.Load", "System.Xml.Xsl.XslTransform.Load",
    ];

    /// <summary>
    /// 막아도 되고 막지 않아도 되는 것: 파일을 읽는다고 적혔거나 부를 수 없는 것(<see cref="DiskProbeTests.ReadsPlaceOrNeverWorks"/>과 <see cref="Either"/>), 이미 연 것을 이어서 읽는 것, 다른 프로세스와 서로 보이는 것을 읽는 것,
    /// 끝내거나 불러오는 것.
    /// </summary>
    static bool IsEither(MethodBase method) => DiskProbeTests.ReadsPlaceOrNeverWorks(method) || Either.Contains($"{method.DeclaringType!.FullName}.{method.Name}")
        || TellsOf(method)?.Exists(static one => IsRead(one.Kind) || IsShared(one.Kind) || one.Kind is ResultFormat.OutsideEnd or ResultFormat.OutsideLoad) == true;

    static readonly HashSet<string> Either =
    [
        // 코드를 고치거나, 부를 것의 주소를 주거나, 키를 연다. 바로 부를 때는 알리지 않는다.
        "System.Reflection.Metadata.MetadataUpdater.ApplyUpdate", "System.RuntimeMethodHandle.GetFunctionPointer", "System.Security.Cryptography.SafeEvpPKeyHandle.OpenKeyFromProvider",
        // .NET에 구현이 없는 인터페이스와, 브라우저에서만 되는 것.
        "System.ComponentModel.Design.IHelpService.ShowHelpFromUrl", "System.Diagnostics.SymbolStore.ISymbolReader.GetDocument", "System.Diagnostics.SymbolStore.ISymbolWriter.DefineDocument", "System.Net.IWebProxyScript.Run",
        "System.Runtime.InteropServices.JavaScript.JSHost.ImportAsync",
        // 주소로 서버에 묻는다. 막지 않아도 보내기 전에 엔진이 스스로 안다.
        .. ((string[])["DeleteAsync", "GetAsync", "GetByteArrayAsync", "GetStreamAsync", "GetStringAsync", "PatchAsync", "PostAsync", "PutAsync"]).Select(static name => "System.Net.Http.HttpClient." + name),
        "System.Net.Http.Json.HttpClientJsonExtensions.DeleteFromJsonAsync", "System.Net.Http.Json.HttpClientJsonExtensions.GetFromJsonAsync",
    ];

    /// <summary>바로 부르면 알리는 일들. 감싸지 않으면 null이다.</summary>
    static List<(string Kind, int? Argument)>? TellsOf(MethodBase method) => DiskProbeTests.All.Value.WrapperOf(method) is { } wrapper ? DiskProbeTests.Notices(wrapper) : null;

    static bool IsRead(string kind) => kind is ResultFormat.DiskSee or "itself" or ResultFormat.DiskList or ResultFormat.DiskTree;

    /// <summary>바꾸지 않는 나머지: 다른 프로세스와 서로 보이는 것을 읽는 것, 여는 방법, 리플렉션의 객체, 지켜보거나 현재 폴더로 삼을 곳, 부른 뒤의 알림.</summary>
    static bool IsShared(string kind) => kind is ResultFormat.DiskMode or "object" or "made" or "watch" or "go" || kind.StartsWith(ResultFormat.OutsideWait, StringComparison.Ordinal) || DiskProbeTests.IsLater(kind);

    static readonly Lazy<World> Plain = new(static () => new(isStub: false, [])), Watched = new(static () => new(isStub: true, Questions.Value.Select(static question => question.Line)));

    [ClassCleanup]
    public static void Delete()
    {
        foreach (var world in (Lazy<World>[])[Plain, Watched])
            if (world.IsValueCreated) world.Value.Delete();
    }

    static IEnumerable<(string Kind, string Way)> WaysOf(params string[] kinds) => kinds.SelectMany(static kind => Ways[kind], static (kind, way) => (kind, way));

    static IEnumerable<(string Kind, string Way)> Every => WaysOf("method", "constructor", "instance", "getter", "setter");

    static IEnumerable<(string Kind, string Way)> Changing => WaysOf("method", "constructor", "instance", "setter");

    static IEnumerable<(string Kind, string Way)> Reading => WaysOf("method", "constructor", "instance", "getter").Where(static row => !IsUnseen(row.Way));

    /// <summary>읽는 것을 아직 막지도 적지도 못하는 길: 이름으로 찾아 만드는 것과, .NET의 다른 형식이 대신 부르는 것.</summary>
    static bool IsUnseen(string way) => ((string[])["type.FullName!", "InstanceDescriptor(", "GetProperties("]).Any(one => way.Contains(one, StringComparison.Ordinal));

    static IEnumerable<string> OnObjects => Ways["instance"];

    static string Key(string kind, string target, string way) => $"{kind} {target} {Array.IndexOf(Ways[kind], way)}";

    /// <summary>감싸지 않고 엔진의 변수 없이 돌리면 길마다 정말 부른다. 그렇지 않으면 아래의 시험이 막은 것인지 부르지 못한 것인지 모른다.</summary>
    [TestMethod]
    [DynamicData(nameof(Every))]
    public void Usual_run_really_calls_it(string kind, string way)
    {
        if (kind != "getter") Assert.AreEqual(kind == "setter" ? "done [real 1999]" : "opened []", Plain.Value.Of(Key(kind, "change", way)).Answer);
        if (kind != "setter") Assert.AreEqual(kind == "getter" ? "4" : "late", Plain.Value.Of(Key(kind, "read", way)).Answer);
        if (kind == "instance") Assert.AreEqual("opened [real]", Plain.Value.Of(Key(kind, "open", way)).Answer);
        Assert.AreEqual(OfMine(kind), Plain.Value.Of(Key(kind, "mine", way)).Answer);
    }

    static string OfMine(string kind) => kind switch { "getter" => "5 [mine]", "setter" => "done [mine 1999]", _ => "made [mine]" };

    /// <summary>파일을 바꾸는 것은 제 파일이어도 막는다: 부를 것만 보고 정하고 값은 보지 않는다. 무엇을 부르려 했는지 말한다.</summary>
    [TestMethod]
    [DynamicData(nameof(Changing))]
    public void Call_that_changes_a_file_is_stopped(string kind, string way) =>
        AssertStopped(kind switch { "method" => "System.IO.File.Create", "constructor" => "System.IO.StreamWriter", "instance" => "System.IO.FileInfo.Create", _ => "LastWriteTimeUtc" }, Watched.Value.Of(Key(kind, "change", way)).Answer);

    /// <summary>막는 예외의 말에 <paramref name="said"/>가 있고, 파일은 그대로다.</summary>
    static void AssertStopped(string said, string answer)
    {
        Assert.StartsWith("stopped: ", answer);
        Assert.Contains(said, answer);
        Assert.EndsWith(" [real]", answer);
    }

    /// <summary>바로 부르면 이렇게 된다. 리플렉션으로 불러도 이와 같아야 한다.</summary>
    [TestMethod]
    [DataRow("direct read", "late", "saw late")]
    [DataRow("direct read by a derived type", "opened", "saw late")]
    [DataRow("direct read by a derived type later", "opened", "saw late")]
    [DataRow("direct open", "stopped: open the database connection Outside.Wire on unit.invalid [real]", "")]
    [DataRow("direct load", "stopped: load an assembly from bytes in memory, which Proofmark cannot check (load it by its path instead) [real]", "")]
    public void Direct_call_is_stopped_or_noted(string call, string answer, string seen)
    {
        Assert.AreEqual((answer, seen), Watched.Value.Of(call));
        Assert.DoesNotStartWith("stopped", Plain.Value.Of(call).Answer);
    }

    /// <summary>메모리의 바이트에서 불러온 어셈블리는 감싼 것이 아니고, 파일이 없어 불러온 뒤에도 알아볼 수 없다. 부르기 전에 막아야 한다.</summary>
    [TestMethod]
    [DataRow("reflected load")]
    [DataRow("reflected load of a stream")]
    public void Assembly_from_memory_is_not_loaded(string call)
    {
        Assert.AreEqual("Proofmark [real]", Plain.Value.Of(call).Answer);
        Assert.StartsWith("stopped: ", Watched.Value.Of(call).Answer);
    }

    /// <summary>
    /// 데이터베이스에 잇는 것도 바로 부를 때처럼 막는다. 어느 서버인지는 부르는 객체가 알므로 객체가 보이는 길에서 막는다. 보이지 않는 길에서는 지나간다: 추상 형식의 Open 하나로는 정할 수 없고, 진짜 드라이버가 그 안에서 잇는 것은 따로 막힌다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(OnObjects))]
    public void Call_that_opens_a_database_is_stopped_where_the_connection_is_seen(string way)
    {
        var (answer, seen) = Watched.Value.Of(Key("instance", "open", way));
        if (ShowsArguments(way)) AssertStopped("Outside.Wire", answer);
        else Assert.AreEqual(("opened [real]", ""), (answer, seen));
    }

    /// <summary>흉내 낸 연결은 아무 데도 잇지 않으므로 막지 않는다.</summary>
    [TestMethod]
    [DataRow("direct open of a fake")]
    [DataRow("reflected open of a fake")]
    [DataRow("named open of a fake")]
    public void Fake_connection_may_be_opened(string call)
    {
        Assert.AreEqual(("opened [real]", ""), Plain.Value.Of(call));
        Assert.AreEqual(("opened [real]", ""), Watched.Value.Of(call));
    }

    /// <summary>
    /// 읽기만 하는 것은 그대로 되고, 본 것이 진짜 코드가 남긴 것이면 적는다. 적지 않으면 그것을 보고 통과한 테스트를 틀린 코드가 통과시켰다고 센다. 부를 것을 먼저 정하고 인자는 나중에 넘기는 길에서는 무엇을 읽는지 볼 수 없으므로,
    /// 적지 못하면 막는다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Reading))]
    public void Call_that_only_reads_is_noted_or_stopped(string kind, string way)
    {
        var (answer, seen) = Watched.Value.Of(Key(kind, "read", way));
        if (ShowsArguments(way) || !answer.StartsWith("stopped: ", StringComparison.Ordinal)) Assert.AreEqual((kind == "getter" ? "4" : "late", "saw late"), (answer, seen));
        else Assert.Contains(kind switch { "method" => "System.IO.File.ReadAllText", "constructor" => "System.IO.StreamReader", "instance" => "System.IO.FileInfo.OpenText", _ => "Length" }, answer);
    }

    /// <summary>부를 때 인자와 객체를 함께 넘기는 길. 흔히 쓰이고 무엇을 읽는지 보이므로, 읽기만 하는 것을 막지 않는다.</summary>
    static bool ShowsArguments(string way) =>
        ((string[])["method.Invoke(", "made.Invoke(", "call.Invoke(", "property.GetValue(", "property.GetMethod!.Invoke(", "Activator.CreateInstance(type,", ".InvokeMember("]).Any(one => way.Contains(one, StringComparison.Ordinal));

    /// <summary>사용자의 것은 막지 않는다. 그 안에서 바로 부르는 것은 값을 보고 정하므로 제 파일은 바꿀 수 있다.</summary>
    [TestMethod]
    [DynamicData(nameof(Every))]
    public void Call_of_the_users_own_member_goes_on(string kind, string way) => Assert.AreEqual((OfMine(kind), ""), Watched.Value.Of(Key(kind, "mine", way)));

    static IEnumerable<string> StoppedCalls => Stopped.Select(static row => row.Call);

    [TestMethod]
    [DynamicData(nameof(StoppedCalls))]
    public void Dynamic_call_that_reaches_outside_is_stopped(string call)
    {
        var index = Array.FindIndex(Stopped, row => row.Call == call);
        Assert.DoesNotStartWith("stopped", Plain.Value.Of($"dynamic {index}").Answer);
        AssertStopped(Stopped[index].Said, Watched.Value.Of($"dynamic {index}").Answer);
    }

    [TestMethod]
    [DynamicData(nameof(GoesOn))]
    public void Other_dynamic_call_goes_on(string call, string answer)
    {
        var index = Stopped.Length + Array.FindIndex(GoesOn, row => row.Call == call);
        Assert.AreEqual((answer, ""), Plain.Value.Of($"dynamic {index}"));
        Assert.AreEqual((answer, ""), Watched.Value.Of($"dynamic {index}"));
    }

    static IEnumerable<string> Areas => DiskProbeTests.Areas;

    /// <summary>그 영역의 물음과, 엔진이 막으면 한 말.</summary>
    static IEnumerable<(Question Question, string? Stop)> AnswersIn(string area, string kind) =>
        Questions.Value.Index().Where(item => item.Item.Kind == kind && DiskProbeTests.AreaOf(item.Item.Asked as Type ?? item.Item.Asked.DeclaringType!) == area).Select(static item => (item.Item, Watched.Value.StopOf(item.Index)));

    static void AssertNone(IEnumerable<(Question Question, string? Stop)> wrong, string message)
    {
        List<string> said = [.. wrong.Select(static one => one.Question.Said + (one.Stop is null ? "" : $" ({one.Stop})")).Distinct().Order(StringComparer.Ordinal)];
        Assert.AreEqual("", string.Join("\n", said.Take(200)), $"{message} {said.Count} in all.");
    }

    /// <summary>
    /// 인자를 보지 못하고 부르게 될 것이면 읽는 것도 막는다: 진짜 코드가 남긴 것을 읽어도 적을 수 없다. 데이터베이스에 잇는 것은 빼고 <see cref="Call_that_opens_a_database_is_stopped_where_the_connection_is_seen"/>가 본다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Areas))]
    public void Every_member_that_may_change_or_read_something_is_stopped_when_its_arguments_are_not_seen(string area) => AssertNone(
        AnswersIn(area, "blind").Where(static one => one.Question.Calls.Exists(static call => (Changes(call) || Reads(call)) && !IsOfDatabase(call.DeclaringType!)) && one.Stop?.Contains(NameOf(one.Question.Asked), StringComparison.Ordinal) != true),
        "These are not stopped, or the message does not name them.");

    /// <summary>
    /// 바로 부르면 남의 것을 바꾸거나 여는 것이어서 막힐 수 있는 .NET의 멤버는, 리플렉션으로 불러도 하나도 빠짐없이 막고 그 멤버를 말한다. 형식만 넘기면 그 형식의 생성자 하나라도 그러면 막는다. 데이터베이스에 잇는 것은 어느 서버인지를 함께
    /// 넘기는 객체가 알므로 멤버만 듣고는 정하지 않는다. 정말 불러 보는 <see cref="Call_that_opens_a_database_is_stopped_where_the_connection_is_seen"/>가 본다.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Areas))]
    public void Every_member_that_may_change_something_is_stopped_through_reflection(string area) => AssertNone(
        AnswersIn(area, "invoke").Where(static one => one.Question.Calls.Exists(static call => Changes(call) && !IsOfDatabase(call.DeclaringType!)) && one.Stop?.Contains(NameOf(one.Question.Asked), StringComparison.Ordinal) != true),
        "These are not stopped, or the message does not name them.");

    static string NameOf(MemberInfo asked) => asked is Type type ? type.FullName! : asked.DeclaringType!.FullName + (asked is ConstructorInfo ? "" : "." + asked.Name);

    /// <summary>나머지는 막지 않는다. 무엇을 읽는지는 인자와 객체로 알리는 경로를 보고 적는다.</summary>
    [TestMethod]
    [DynamicData(nameof(Areas))]
    public void Every_other_member_goes_on_through_reflection(string area) =>
        AssertNone(AnswersIn(area, "invoke").Where(static one => !one.Question.Calls.Exists(Changes) && one.Stop is not null), "These are stopped, but a direct call is not.");

    /// <summary>dynamic은 부르는 이름 가운데 하나라도 바꾸거나 여는 것이면, 몇 개를 넘기든 막는다. 파일을 읽는 것도 그렇다.</summary>
    [TestMethod]
    [DynamicData(nameof(Areas))]
    public void Every_name_that_may_change_or_read_something_is_stopped_through_dynamic(string area) =>
        AssertNone(AnswersIn(area, "dynamic").Where(static one => one.Question.Calls.Exists(static call => Changes(call) || Reads(call)) && one.Stop is null), "These are not stopped.");

    /// <summary>바꾸지도 읽지도 않는 이름은 dynamic으로 불러도 막지 않는다. 받는 글자가 경로인지 모르는 것도 그렇다. 막으면 옳은 테스트가 까닭 없이 증거를 잃는다.</summary>
    [TestMethod]
    [DynamicData(nameof(Areas))]
    public void Every_other_name_goes_on_through_dynamic(string area) =>
        AssertNone(AnswersIn(area, "dynamic").Where(static one => !one.Question.Calls.Exists(static call => Changes(call) || Reads(call) || IsEither(call) || TakesPlace(call)) && one.Stop is not null), "These are stopped, but they neither change nor read anything outside.");

    /// <summary>자리나 주소로 보이는 인자를 받는가. 그런 이름은 글자로 다루기만 하는 것이어도 아직 까닭 없이 막는다.</summary>
    static bool TakesPlace(MethodBase method) => method.GetParameters().Any(argument => argument.ParameterType == typeof(Uri) || typeof(FileSystemInfo).IsAssignableFrom(argument.ParameterType)
        || (argument.ParameterType == typeof(string) && ((string[])["file", "path", "uri", "url", "dir", "folder", "location"]).Any(word => $"{argument.Name} {(method.Name.StartsWith("set_", StringComparison.Ordinal) ? method.Name : "")}".Contains(word, StringComparison.OrdinalIgnoreCase))));

    /// <summary>훑는 것이 줄면 위의 시험은 볼 것이 없어 통과한다. .NET의 다음 판에서도 이보다 많다.</summary>
    [TestMethod]
    public void Sweep_covers_all_of_dotnet()
    {
        Assert.IsGreaterThanOrEqualTo(45_000, Questions.Value.Count(static one => one.Kind == "invoke"));
        Assert.IsGreaterThanOrEqualTo(25_000, Questions.Value.Count(static one => one.Kind == "dynamic"));
        Assert.IsGreaterThanOrEqualTo(1_000, Questions.Value.Count(static one => one.Kind == "invoke" && one.Calls.Exists(Changes)));
        Assert.IsGreaterThanOrEqualTo(1_500, Questions.Value.Count(static one => one.Kind == "blind"));
        Assert.IsGreaterThanOrEqualTo(700, Questions.Value.Count(static one => one.Kind == "dynamic" && one.Calls.Exists(static call => Changes(call) || Reads(call))));
    }
}
