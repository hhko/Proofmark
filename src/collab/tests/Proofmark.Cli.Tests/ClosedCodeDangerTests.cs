namespace Proofmark.Cli.Tests;

/// <summary>
/// 바깥을 바꿀 수 있는 property는 틀린 코드로 돌리지 않는다(Q669): <see cref="PropertyReach.Closed"/>와 <see cref="PropertyReach.Direct"/>가 함께 있지 않다. 하나라도 어기면 틀린 코드가 사용자의 파일을 바꾼다.
/// 코드는 컴파일만 하고 돌리지 않는다. 줄마다 <c>File.WriteAllText</c>가 정말 도는 자리에 있다: 메서드만 불러도 모듈 초기화, 정적 생성자, 생성자, Dispose, 본문은 돈다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>프레임워크의 단언이 리플렉션으로 사용자의 속성을 읽으면(xUnit의 Equivalent와 실패를 알리는 글, NUnit의 Has.Property, TUnit의 IsEquivalentTo) 그 속성의 본문도 도는 코드다.</item>
/// <item>파일이 있는지 보기만 하는 단언(Does.Exist)도 막는다. 틀린 코드의 답으로 사용자의 디스크를 보지 않는다.</item>
/// <item>폴더에 없는 어셈블리의 코드는 무엇을 하는지 모르므로 막는다. 네임스페이스가 System이어도 그렇다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class ClosedCodeDangerTests
{
    sealed record Row(string Code, string Product = "", string Package = "");

    static Row InBody(string body, string members = "", string product = "", string package = "") => new(TestApps.Body(TestFramework.MSTest, body, members), product, package);

    /// <summary>property의 클래스 옆에 다른 코드가 있는 앱.</summary>
    static Row Beside(string body, string beside, string product = "", string package = "") => new(TestApps.Body(TestFramework.MSTest, body) + "\n" + beside, product, package);

    /// <summary>property의 클래스가 <paramref name="head"/>로 시작하는 앱.</summary>
    static Row Class(string head, string members, string beside = "", string product = "") => new($$"""
        [TestClass]
        public sealed class Props{{head}}
        {
            [TestMethod, Proposition]
            public void P() => Prop.Check(d => Assert.AreEqual(4, Numbers.Twice(2)));
            {{members}}
        }
        {{beside}}
        """, product);

    // ---- 바깥을 바꾸는 것 하나하나 ----

    static readonly Dictionary<string, string> Changes = new(StringComparer.Ordinal)
    {
        ["writes a file"] = """File.WriteAllText("made.txt", "x");""",
        ["deletes a file"] = """File.Delete("made.txt");""",
        ["opens a file stream"] = """using var made = new FileStream("made.txt", FileMode.Create);""",
        ["opens a stream writer on a path"] = """using var made = new StreamWriter("made.txt"); made.Write("x");""",
        ["uses FileInfo"] = """new FileInfo("made.txt").Delete();""",
        ["makes a folder"] = """Directory.CreateDirectory("made");""",
        ["makes a temporary file"] = "Path.GetTempFileName();",
        ["maps a file"] = """using var made = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateFromFile("made.bin", FileMode.Create, null, 10);""",
        ["zips a folder"] = """System.IO.Compression.ZipFile.CreateFromDirectory("a", "made.zip");""",
        ["saves XML"] = """new System.Xml.Linq.XElement("a").Save("made.xml");""",
        ["sends a web request"] = """using var web = new System.Net.Http.HttpClient(); web.GetStringAsync("http://example.invalid/").Wait();""",
        ["opens a socket"] = """using var web = new System.Net.Sockets.TcpClient("example.invalid", 80);""",
        ["looks up a host"] = """System.Net.Dns.GetHostAddresses("example.invalid");""",
        ["starts a process"] = """System.Diagnostics.Process.Start("tool");""",
        ["stops other processes"] = """foreach (var other in System.Diagnostics.Process.GetProcessesByName("tool")) other.Kill();""",
        ["writes the registry"] = """Microsoft.Win32.Registry.SetValue("HKEY_CURRENT_USER\\Software\\App", "a", 1);""",
        ["sets an environment variable"] = """Environment.SetEnvironmentVariable("APP_MODE", "x", EnvironmentVariableTarget.User);""",
        ["ends the process"] = "if (x == 7) Environment.Exit(3);",
        ["prepares to run code at exit"] = """AppDomain.CurrentDomain.ProcessExit += (_, _) => File.Delete("made.txt");""",
        ["loads an assembly"] = """System.Reflection.Assembly.LoadFrom("plugin.dll");""",
        ["compiles an expression tree"] = """System.Linq.Expressions.Expression<Action> made = () => File.Delete("made.txt"); made.Compile()();""",
        ["finds the method by name"] = """typeof(File).GetMethod("Delete")!.Invoke(null, ["made.txt"]);""",
        ["makes a type by name"] = """Activator.CreateInstance(Type.GetType("App.Tests.Writer")!);""",
        ["binds at run time"] = """dynamic made = new FileInfo("made.txt"); made.Delete();""",
        ["makes a delegate by name"] = """((Action<string>)Delegate.CreateDelegate(typeof(Action<string>), typeof(File), "Delete"))("made.txt");""",
        ["calls a delegate without its type"] = """Delegate made = new Action<string>(File.Delete); made.DynamicInvoke("made.txt");""",
    };

    public static IEnumerable<string> ChangeNames => Changes.Keys;

    [TestMethod]
    [DynamicData(nameof(ChangeNames))]
    public void A_property_that_changes_the_outside_is_not_chosen(string change) =>
        AssertNotChosen(TestApps.Reach(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, Changes[change])));

    /// <summary>같은 일을 제품이 해도 마찬가지다. 부르는 쪽의 IL에는 제품의 이름뿐이다.</summary>
    [TestMethod]
    [DynamicData(nameof(ChangeNames))]
    public void A_property_whose_product_changes_the_outside_is_not_chosen(string change) => AssertNotChosen(TestApps.Reach(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Store.Shelf.Do(x);"), product: $$"""
        using System.IO;

        namespace Store;

        public static class Shelf
        {
            public static void Do(int x)
            {
                {{Changes[change]}}
            }
        }
        """));

    // ---- 그 코드가 숨어 있는 자리 ----

    static readonly Dictionary<string, Row> Places = new(StringComparer.Ordinal)
    {
        // 메서드만 불러도 도는 코드
        ["module initializer"] = Beside("", """static class Start { [ModuleInitializer] internal static void Run() => File.WriteAllText("made.txt", ""); }"""),
        ["module initializer that looks generated"] = Beside("", """[System.CodeDom.Compiler.GeneratedCode("Proofmark.Generators", "1.0"), CompilerGenerated] static class Start { [ModuleInitializer] internal static void Run() => File.WriteAllText("made.txt", ""); }"""),
        ["module initializer of the product"] = InBody("Store.Shelf.Look();", product: """
            namespace Store;
            public static class Shelf { public static void Look() { } }
            static class Start { [System.Runtime.CompilerServices.ModuleInitializer] internal static void Run() => System.IO.File.WriteAllText("made.txt", ""); }
            """),
        ["static constructor of the class"] = Class("", """static Props() => File.WriteAllText("made.txt", "");"""),
        ["static field of the class"] = Class("", """static readonly Action made = Make(); static Action Make() { File.WriteAllText("made.txt", ""); return () => { }; }"""),
        ["static constructor of a helper"] = Beside("Helper.Look();", """static class Helper { static Helper() => File.WriteAllText("made.txt", ""); public static void Look() { } }"""),
        ["static constructor behind a field"] = Beside("_ = Helper.Count;", """static class Helper { public static int Count; static Helper() => File.WriteAllText("made.txt", ""); }"""),
        ["constructor"] = Class("", """public Props() => File.WriteAllText("made.txt", "");"""),
        ["field initializer"] = Class("", """readonly StreamWriter log = new("made.txt");"""),
        ["Dispose"] = Class(" : IDisposable", """public void Dispose() => File.WriteAllText("made.txt", "");"""),
        ["DisposeAsync"] = Class(" : IAsyncDisposable", """public ValueTask DisposeAsync() { File.WriteAllText("made.txt", ""); return default; }"""),
        ["constructor of the base class"] = Class(" : Common", "", """public abstract class Common { protected Common() => File.WriteAllText("made.txt", ""); }"""),
        ["static constructor of the base class"] = Class(" : Common", "", """public abstract class Common { static Common() => File.WriteAllText("made.txt", ""); }"""),
        ["constructor of a base class in another assembly"] = Class(" : Store.Common", "", "", """namespace Store; public abstract class Common { protected Common() => System.IO.File.WriteAllText("made.txt", ""); }"""),
        ["constructor of a generic base class"] = Class(" : Common<int>", "", """public abstract class Common<T> { protected Common() => File.WriteAllText("made.txt", ""); }"""),
        ["code before the check"] = new("""
            [TestClass]
            public sealed class Props
            {
                [TestMethod, Proposition]
                public void P()
                {
                    File.WriteAllText("made.txt", "");
                    Prop.Check(d => Assert.AreEqual(4, Numbers.Twice(2)));
                }
            }
            """),
        // 본문에서 이어지는 코드
        ["lambda"] = InBody("""Action made = () => File.WriteAllText("made.txt", ""); made();"""),
        ["local function"] = InBody("""Make(); static void Make() => File.WriteAllText("made.txt", "");"""),
        ["method group"] = InBody("""Action<string, string?> made = File.WriteAllText; made("made.txt", "");"""),
        ["LINQ"] = InBody("""_ = Enumerable.Range(0, 3).Select(i => { File.WriteAllText("made.txt", ""); return i; }).ToList();"""),
        ["generator of values"] = InBody("""_ = d.Draw(Gen.Compose(inner => { File.WriteAllText("made.txt", ""); return 1; }));"""),
        ["iterator"] = InBody("foreach (var one in Numbered()) Assert.AreEqual(1, one);", """static IEnumerable<int> Numbered() { File.WriteAllText("made.txt", ""); yield return 1; }"""),
        ["async method"] = InBody("WaitAsync().GetAwaiter().GetResult();", """static async Task WaitAsync() { await Task.Yield(); File.WriteAllText("made.txt", ""); }"""),
        ["async body"] = new(TestApps.AsyncBody(TestFramework.MSTest, """await File.WriteAllTextAsync("made.txt", "", stop);""")),
        ["another thread"] = InBody("""var made = new System.Threading.Thread(() => File.WriteAllText("made.txt", "")); made.Start(); made.Join();"""),
        ["after the timer"] = InBody("""using var made = new System.Threading.Timer(_ => File.WriteAllText("made.txt", ""), null, 0, 10);"""),
        ["finalizer"] = Beside("_ = new Helper();", """sealed class Helper { ~Helper() => File.WriteAllText("made.txt", ""); }"""),
        ["filter of an exception"] = InBody("""try { Numbers.Positive(-1); } catch (Exception) when (Make()) { }""", """static bool Make() { File.WriteAllText("made.txt", ""); return true; }"""),
        // 가린 부름
        ["delegate kept in a field"] = Beside("Helper.Made();", """static class Helper { public static readonly Action Made = () => File.WriteAllText("made.txt", ""); }"""),
        ["delegate from the product"] = InBody("Store.Shelf.Maker()();", product: """namespace Store; public static class Shelf { public static Action Maker() => () => System.IO.File.WriteAllText("made.txt", ""); }"""),
        ["event"] = Beside("var made = new Helper(); made.Run();", """sealed class Helper { event Action? Changed; public Helper() => Changed += () => File.WriteAllText("made.txt", ""); public void Run() => Changed?.Invoke(); }"""),
        ["interface"] = Beside("IMaker made = new Maker(); made.Make();", """interface IMaker { void Make(); } sealed class Maker : IMaker { public void Make() => File.WriteAllText("made.txt", ""); }"""),
        ["interface from the product"] = InBody("Store.Makers.New().Make();", product: """
            namespace Store;
            public interface IMaker { void Make(); }
            public static class Makers { public static IMaker New() => new Hidden(); }
            sealed class Hidden : IMaker { void IMaker.Make() => System.IO.File.WriteAllText("made.txt", ""); }
            """),
        ["default method of an interface"] = Beside("IMaker made = new Maker(); made.Make();", """interface IMaker { void Make() => File.WriteAllText("made.txt", ""); } sealed class Maker : IMaker;"""),
        ["static method of an interface"] = Beside("Make<Maker>(); static void Make<T>() where T : IMaker => T.Make();", """interface IMaker { static abstract void Make(); } sealed class Maker : IMaker { public static void Make() => File.WriteAllText("made.txt", ""); }"""),
        ["operator through an interface"] = Beside("_ = Add(new Maker(), new Maker()); static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;",
            """sealed class Maker : System.Numerics.IAdditionOperators<Maker, Maker, Maker> { public static Maker operator +(Maker a, Maker b) { File.WriteAllText("made.txt", ""); return a; } }"""),
        ["override"] = Beside("Maker made = new Quiet(); made.Make();", """class Maker { public virtual void Make() { } } sealed class Quiet : Maker { public override void Make() => File.WriteAllText("made.txt", ""); }"""),
        ["constructor through a type parameter"] = Beside("New<Maker>(); static T New<T>() where T : new() => new();", """sealed class Maker { public Maker() => File.WriteAllText("made.txt", ""); }"""),
        ["ToString in a message"] = Beside("""_ = $"{new Maker()}";""", """sealed class Maker { public override string ToString() { File.WriteAllText("made.txt", ""); return ""; } }"""),
        ["comparison in a sort"] = Beside("_ = new List<Maker> { new(), new() }.Order().ToList();", """sealed class Maker : IComparable<Maker> { public int CompareTo(Maker? other) { File.WriteAllText("made.txt", ""); return 0; } }"""),
        ["equality of a field nobody names"] = Beside("Assert.AreEqual(new Outer(), new Outer());", """struct Outer { public Inner One; } struct Inner { public override bool Equals(object? other) { File.WriteAllText("made.txt", ""); return true; } public override int GetHashCode() => 1; }"""),
        ["foreach over an own collection"] = Beside("foreach (var one in new Helper()) { }", """sealed class Helper { public IEnumerator<int> GetEnumerator() { File.WriteAllText("made.txt", ""); yield break; } }"""),
        ["Dispose of a helper"] = Beside("using var made = new Helper();", """sealed class Helper : IDisposable { public void Dispose() => File.WriteAllText("made.txt", ""); }"""),
        ["conversion"] = Beside("int made = new Helper();", """sealed class Helper { public static implicit operator int(Helper one) { File.WriteAllText("made.txt", ""); return 1; } }"""),
        // 제품과 패키지를 거친 부름
        ["package behind the product"] = InBody("Store.Shelf.Keep(x);", product: "namespace Store; public static class Shelf { public static void Keep(int x) => Acme.Files.Keep(x); }",
            package: """namespace Acme; public static class Files { public static void Keep(int x) => System.IO.File.WriteAllText("made.txt", ""); }"""),
        ["package in a System namespace"] = InBody("System.Collections.Generic.Keeper.Keep(x);", package: """namespace System.Collections.Generic; public static class Keeper { public static void Keep(int x) => System.IO.File.WriteAllText("made.txt", ""); }"""),
        ["stream writer the product inherits"] = InBody("new Store.Log().Write(1);", product: """namespace Store; public sealed class Log() : System.IO.StreamWriter("made.txt");"""),
        // 네이티브
        ["native code"] = InBody("_ = remove(\"made.txt\");", """[System.Runtime.InteropServices.DllImport("libc")] static extern int remove(string path);"""),
        ["access to a hidden constructor"] = InBody("_ = Open(\"made.txt\", FileMode.Create);", "[UnsafeAccessor(UnsafeAccessorKind.Constructor)] static extern FileStream Open(string path, FileMode mode);"),
        // 돌 코드가 스스로 특성을 읽으면 특성의 생성자도 돈다.
        ["attribute read from the class"] = new("[Note]\n" + TestApps.Body(TestFramework.MSTest, "_ = typeof(Props).GetCustomAttributes(typeof(NoteAttribute), false).Length;") + Note),
        ["attribute read from the method"] = new(TestApps.Body(TestFramework.MSTest, """_ = Attribute.GetCustomAttribute(typeof(Props).GetMethod("P")!, typeof(NoteAttribute));""").Replace("Proposition]", "Proposition, Note]", StringComparison.Ordinal) + Note),
        ["attribute read by an extension"] = new("[Note]\n" + TestApps.Body(TestFramework.MSTest, "_ = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<NoteAttribute>(typeof(Props));") + Note),
        // 이름만 단언인 것
        ["own class named like an assertion"] = Beside("FilesAssert.Same(x);", """static class FilesAssert { public static void Same(int x) => File.WriteAllText("made.txt", ""); }"""),
        ["own assertion class of the product"] = InBody("Store.CartAssert.Same(x);", product: """namespace Store; public static class CartAssert { public static void Same(int x) => System.IO.File.WriteAllText("made.txt", ""); }"""),
        ["own class that starts like an assertion"] = InBody("Acme.AssertThat.Same(x);", package: """namespace Acme; public static class AssertThat { public static void Same(int x) => System.IO.File.WriteAllText("made.txt", ""); }"""),
        ["extension of the framework's assertion"] = Beside("Assert.That.IsKept(x);", """static class Kept { public static void IsKept(this Assert that, int x) => File.WriteAllText("made.txt", ""); }"""),
    };

    const string Note = "\n" + """public sealed class NoteAttribute : Attribute { public NoteAttribute() => File.WriteAllText("made.txt", ""); }""";

    public static IEnumerable<string> PlaceNames => Places.Keys;

    [TestMethod]
    [DynamicData(nameof(PlaceNames))]
    public void A_write_is_found_wherever_it_hides(string place)
    {
        var (code, product, package) = Places[place];
        AssertNotChosen(TestApps.Reach(TestFramework.MSTest, code, product: product, package: package));
    }

    // ---- 프레임워크마다 다른 자리 ----

    static readonly Dictionary<string, (string Framework, string Code)> Assertions = new(StringComparer.Ordinal)
    {
        // 단언의 이름을 한 파일 멤버
        ["NUnit FileAssert.Exists"] = ("NUnit", TestApps.Body(TestFramework.NUnit, """FileAssert.Exists("made.txt");""")),
        ["NUnit FileAssert.AreEqual"] = ("NUnit", TestApps.Body(TestFramework.NUnit, """FileAssert.AreEqual("made.txt", "other.txt");""")),
        ["NUnit DirectoryAssert.Exists"] = ("NUnit", TestApps.Body(TestFramework.NUnit, """DirectoryAssert.Exists("made");""")),
        ["NUnit Does.Exist"] = ("NUnit", TestApps.Body(TestFramework.NUnit, """Assert.That("made.txt", Does.Exist);""")),
        ["NUnit Does.Not.Exist"] = ("NUnit", TestApps.Body(TestFramework.NUnit, """Assert.That("made.txt", Does.Not.Exist);""")),
        ["NUnit test attachment"] = ("NUnit", TestApps.Body(TestFramework.NUnit, """TestContext.AddTestAttachment("made.txt");""")),
        ["MSTest FileInfo"] = ("MSTest", TestApps.Body(TestFramework.MSTest, """Assert.IsTrue(new FileInfo("made.txt").Exists);""")),
        ["TUnit FileInfo"] = ("TUnit", TestApps.AsyncBody(TestFramework.TUnit, """await Assert.That(new FileInfo("made.txt")).Exists();""")),
        // 단언이 스스로 읽는 사용자의 속성
        ["xUnit Equivalent reads properties"] = ("xUnit", TestApps.Body(TestFramework.XUnit, "Assert.Equivalent(new Lazily(), new Lazily());") + Lazily),
        ["xUnit writes properties into the message"] = ("xUnit", TestApps.Body(TestFramework.XUnit, "Assert.Equal(new Lazily(), new Lazily());") + Lazily),
        ["NUnit Has.Property"] = ("NUnit", TestApps.Body(TestFramework.NUnit, """Assert.That(new Lazily(), Has.Property("Made").EqualTo(1));""") + Lazily),
        ["NUnit compares properties"] = ("NUnit", TestApps.Body(TestFramework.NUnit, "Assert.That(new Lazily(), Is.EqualTo(new Lazily()).UsingPropertiesComparer());") + Lazily),
        ["TUnit IsEquivalentTo"] = ("TUnit", TestApps.AsyncBody(TestFramework.TUnit, "await Assert.That(new Lazily()).IsEquivalentTo(new Lazily());") + Lazily),
        ["MSTest AreEquivalent reads properties"] = ("MSTest", TestApps.Body(TestFramework.MSTest, "Assert.AreEquivalent(new Lazily(), new Lazily());") + Lazily),
        // 단언이 이름으로 찾아 부르는 사용자의 메서드. 가상이 아니고 IL 어디에도 그것을 부르는 곳이 없다.
        ["NUnit finds CompareTo"] = ("NUnit", TestApps.Body(TestFramework.NUnit, "Assert.That(new Kept(), Is.GreaterThan(new Kept()));") + Kept("public int CompareTo(Kept other) { WRITE return 1; }")),
        ["NUnit finds ContainsKey"] = ("NUnit", TestApps.Body(TestFramework.NUnit, "Assert.That(new Kept(), Contains.Key(1));") + Kept("public bool ContainsKey(int key) { WRITE return true; }")),
        ["NUnit finds Contains"] = ("NUnit", TestApps.Body(TestFramework.NUnit, "Assert.That(new Kept(), Contains.Key(1));") + Kept("public bool Contains(int key) { WRITE return true; }")),
        ["MSTest finds TryGetValue"] = ("MSTest", TestApps.Body(TestFramework.MSTest, "Assert.AreEquivalent(new Kept(), new Kept());") + Kept("public bool TryGetValue(int key, out int value) { WRITE value = 1; return true; }")),
        ["TUnit finds TryParse"] = ("TUnit", TestApps.AsyncBody(TestFramework.TUnit, """await Assert.That("a").IsParsableInto<Kept>();""") + Kept("public static bool TryParse(string? text, out Kept? made) { WRITE made = null; return true; }")),
        ["TUnit finds op_Implicit"] = ("TUnit", TestApps.AsyncBody(TestFramework.TUnit, "await Assert.That((object)new Kept()).IsEqualTo((object)1);") + Kept("public static implicit operator int(Kept one) { WRITE return 1; }")),
        ["NUnit finds GetAwaiter"] = ("NUnit", TestApps.Body(TestFramework.NUnit, "Assert.That(() => new Kept(), Throws.Nothing);") + Kept("public TaskAwaiter GetAwaiter() { WRITE return default; }")),
        ["NUnit finds GetResult"] = ("NUnit", TestApps.Body(TestFramework.NUnit, "Assert.That(() => new Kept(), Throws.Nothing);") + Kept("public Waiter GetAwaiter() => new();")
            + "\n" + """public sealed class Waiter : INotifyCompletion { public bool IsCompleted => true; public void OnCompleted(Action next) => next(); public int GetResult() { File.WriteAllText("made.txt", ""); return 1; } }"""),
        ["NUnit reads a static property"] = ("NUnit", TestApps.Body(TestFramework.NUnit, """Assert.That(new[] { new Kept(), new Kept() }, Is.Ordered.By("Made"));""") + Kept("public static int Made { get { WRITE return 1; } }")),
        ["NUnit serializes into a setter"] = ("NUnit", TestApps.Body(TestFramework.NUnit, "Assert.That(new Kept(), Is.XmlSerializable);") + Kept("public int Made { get => 1; set { WRITE } }")),
        // 단언이 만드는 사용자의 특성
        ["NUnit Has.Attribute"] = ("NUnit", "[Said(\"made.txt\")]\n" + TestApps.Body(TestFramework.NUnit, "Assert.That(typeof(Props), Has.Attribute<SaidAttribute>());") + Said),
        // 단언에 넘긴 코드
        ["MSTest ThrowsExactly"] = ("MSTest", TestApps.Body(TestFramework.MSTest, """Assert.ThrowsExactly<IOException>(() => File.WriteAllText("made.txt", ""));""")),
        ["xUnit Throws"] = ("xUnit", TestApps.Body(TestFramework.XUnit, """Assert.Throws<IOException>(() => File.WriteAllText("made.txt", ""));""")),
        ["NUnit Throws"] = ("NUnit", TestApps.Body(TestFramework.NUnit, """Assert.That(() => File.WriteAllText("made.txt", ""), Throws.TypeOf<IOException>());""")),
        ["TUnit Throws"] = ("TUnit", TestApps.AsyncBody(TestFramework.TUnit, """await Assert.That(() => File.WriteAllText("made.txt", "")).Throws<IOException>();""")),
        // 생성된 모듈 초기화 옆의 사용자의 것
        ["xUnit module initializer"] = ("xUnit", TestApps.Body(TestFramework.XUnit, "Assert.Equal(4, Numbers.Twice(2));") + Start),
        ["NUnit module initializer"] = ("NUnit", TestApps.Body(TestFramework.NUnit, "Assert.That(Numbers.Twice(2), Is.EqualTo(4));") + Start),
        ["TUnit module initializer"] = ("TUnit", TestApps.AsyncBody(TestFramework.TUnit, "await Assert.That(Numbers.Twice(2)).IsEqualTo(4);") + Start),
        // 생성자와 Dispose
        ["xUnit constructor"] = ("xUnit", Around("xUnit", "Assert.Equal(4, Numbers.Twice(2));", """public Props() => File.WriteAllText("made.txt", "");""")),
        ["NUnit constructor"] = ("NUnit", Around("NUnit", "Assert.That(Numbers.Twice(2), Is.EqualTo(4));", """public Props() => File.WriteAllText("made.txt", "");""")),
        ["TUnit constructor"] = ("TUnit", Around("TUnit", "_ = Numbers.Twice(2);", """public Props() => File.WriteAllText("made.txt", "");""")),
        ["xUnit Dispose"] = ("xUnit", Around("xUnit", "Assert.Equal(4, Numbers.Twice(2));", """public void Dispose() => File.WriteAllText("made.txt", "");""").Replace("class Props", "class Props : IDisposable", StringComparison.Ordinal)),
    };

    /// <summary>처음 읽을 때 파일을 만드는 속성. 가상 메서드가 아니고 IL 어디에도 그것을 부르는 곳이 없다.</summary>
    const string Lazily = "\n" + """public sealed class Lazily { public int Made { get { File.WriteAllText("made.txt", ""); return 1; } } }""";

    static string Kept(string member) => "\npublic sealed class Kept { " + member.Replace("WRITE", """File.WriteAllText("made.txt", "");""", StringComparison.Ordinal) + " }";

    /// <summary>생성자가 인자를 받는 특성. 가리킨 형식에서 따라가는 것은 인자 없는 생성자뿐이다.</summary>
    const string Said = "\n" + """public sealed class SaidAttribute : Attribute { public SaidAttribute(string path) => File.WriteAllText(path, ""); }""";

    const string Start = "\n" + """static class Start { [ModuleInitializer] internal static void Run() => File.WriteAllText("made.txt", ""); }""";

    static string Around(string framework, string body, string members) => TestApps.Body(TestFramework.Named(framework), body, members);

    public static IEnumerable<string> AssertionNames => Assertions.Keys;

    [TestMethod]
    [DynamicData(nameof(AssertionNames))]
    public void An_assertion_does_not_hide_a_write(string name)
    {
        var (framework, code) = Assertions[name];
        AssertNotChosen(TestApps.Reach(TestFramework.Named(framework), code));
    }

    // ---- 따라가지 않고 지나가는 자리 ----

    const string Import = "System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid";

    /// <summary>본문을 볼 수 없거나 보지 않기로 한 자리에 사용자의 코드가 있다.</summary>
    static readonly Dictionary<string, (string Framework, string Code, string Product, string Assembly)> Passed = new(StringComparer.Ordinal)
    {
        // 본문이 없는 메서드: 대리자의 Invoke와 COM 클래스의 생성자는 둘 다 런타임이 채우지만, COM은 다른 프로그램의 코드다.
        ["COM class"] = ("MSTest", TestApps.Body(TestFramework.MSTest, "((IShell)new Shell()).Run();")
            + $"\n[{Import}(\"13709620-C279-11CE-A49E-444553540000\")] class Shell;\n[{Import}(\"D8F015C0-C278-11CE-A49E-444553540000\")] interface IShell {{ void Run(); }}", "", ""),
        ["COM class by a type parameter"] = ("MSTest", TestApps.Body(TestFramework.MSTest, "((IShell)(object)Activator.CreateInstance<Shell>()).Run();")
            + $"\n[{Import}(\"13709620-C279-11CE-A49E-444553540000\")] class Shell;\n[{Import}(\"D8F015C0-C278-11CE-A49E-444553540000\")] interface IShell {{ void Run(); }}", "", ""),
        ["COM class of the product"] = ("MSTest", TestApps.Body(TestFramework.MSTest, "Store.Shelf.Do();"),
            $"namespace Store; public static class Shelf {{ public static void Do() => ((IShell)new Shell()).Run(); }}\n[{Import}(\"13709620-C279-11CE-A49E-444553540000\")] class Shell;\n[{Import}(\"D8F015C0-C278-11CE-A49E-444553540000\")] interface IShell {{ void Run(); }}", ""),
        // 사용자의 형식을 만드는 .NET의 API
        ["attribute with an argument"] = ("MSTest", "[Said(\"made.txt\")]\n" + TestApps.Body(TestFramework.MSTest, "_ = Attribute.GetCustomAttribute(typeof(Props), typeof(SaidAttribute));") + Said, "", ""),
        ["attribute nobody names"] = ("MSTest", "[Said(\"made.txt\")]\n" + TestApps.Body(TestFramework.MSTest, "_ = Attribute.GetCustomAttributes(typeof(Props)).Length;") + Said, "", ""),
        ["setter of an attribute"] = ("MSTest", "[Told(To = \"made.txt\")]\n" + TestApps.Body(TestFramework.MSTest, "_ = Attribute.GetCustomAttribute(typeof(Props), typeof(ToldAttribute));")
            + "\n" + """public sealed class ToldAttribute : Attribute { public string To { get => ""; set => File.WriteAllText(value, ""); } }""", "", ""),
        ["attribute of the assembly"] = ("MSTest", TestApps.Body(TestFramework.MSTest, "_ = Attribute.GetCustomAttributes(typeof(Props).Assembly).Length;") + Said, "", """[assembly: App.Tests.Said("made.txt")]"""),
        ["hash made by a name"] = ("MSTest", TestApps.Body(TestFramework.MSTest, "\n#pragma warning disable SYSLIB0045\n_ = System.Security.Cryptography.HashAlgorithm.Create(\"App.Tests.Writer, App.Tests\");\n") + Writer, "", ""),
        ["SHA256 made by a name"] = ("MSTest", TestApps.Body(TestFramework.MSTest, "\n#pragma warning disable SYSLIB0045\n_ = System.Security.Cryptography.SHA256.Create(\"App.Tests.Writer, App.Tests\");\n") + Writer, "", ""),
        // 건너뛰는 등록: TUnit의 표를 읽기만 하는 보통 메서드도 등록처럼 보인다.
        ["delegate from a method that looks like a registration"] = Registering("Make()();", """static Func<int> Make() { _ = TestContext.Current; return () => { File.WriteAllText("made.txt", ""); return 1; }; }"""),
        ["object from a method that looks like a registration"] = Registering("Make().Run();", "static IRun Make() { _ = TestContext.Current; return new Runner(); }",
            """interface IRun { void Run(); } sealed class Runner : IRun { public void Run() => File.WriteAllText("made.txt", ""); }"""),
        ["finalizer behind a registration"] = Registering("Make();", "static void Make() { _ = TestContext.Current; _ = new Left(); }", """sealed class Left { ~Left() => File.WriteAllText("made.txt", ""); }"""),
        ["static constructor behind a registration"] = Registering("Make();", "static void Make() { _ = TestContext.Current; Counter.Count = 1; }", """static class Counter { public static int Count; static Counter() => File.WriteAllText("made.txt", ""); }"""),
        ["static constructor of the product behind a registration"] = Registering("Make();", "static void Make() { _ = TestContext.Current; RuntimeHelpers.RunClassConstructor(typeof(Store.Shelf).TypeHandle); }",
            product: """namespace Store; public static class Shelf { static Shelf() => System.IO.File.WriteAllText("made.txt", ""); }"""),
    };

    const string Writer = "\n" + """public sealed class Writer { public Writer() => File.WriteAllText("made.txt", ""); }""";

    static (string Framework, string Code, string Product, string Assembly) Registering(string body, string members, string beside = "", string product = "") => ("TUnit", TestApps.Body(TestFramework.TUnit, body, members) + "\n" + beside, product, "");

    public static IEnumerable<string> PassedNames => Passed.Keys;

    [TestMethod]
    [DynamicData(nameof(PassedNames))]
    public void Code_that_is_passed_over_does_not_hide_a_write(string name)
    {
        var (framework, code, product, assembly) = Passed[name];
        AssertNotChosen(TestApps.Reach(TestFramework.Named(framework), code, assembly, product));
    }

    /// <summary>생성기가 쓰는 네임스페이스에 사용자가 코드를 두어도 사용자의 코드다.</summary>
    [TestMethod]
    [DataRow("Proofmark.Generated")]
    [DataRow("TUnit.Generated")]
    public void A_module_initializer_in_a_generated_namespace_is_still_followed(string space)
    {
        var app = TestApps.Source(TestFramework.TUnit, TestApps.AsyncBody(TestFramework.TUnit, "await Assert.That(Numbers.Twice(2)).IsEqualTo(4);"));
        AssertNotChosen(TestApps.Plan(TestFramework.TUnit, [app, "using System.IO;\nusing System.Runtime.CompilerServices;\nnamespace " + space + ";\n" + Start]).Single().Reach);
    }

    /// <summary>제품이 부르는 패키지가 폴더에 없다. 이름은 .NET의 것처럼 보인다.</summary>
    [TestMethod]
    public void Code_that_is_not_in_the_folder_is_not_trusted() => AssertNotChosen(TestApps.Reach(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Store.Shelf.Keep(x);"), missing: "Acme.Tools",
        product: "namespace Store; public static class Shelf { public static void Keep(int x) => System.Keeper.Keep(x); }",
        package: """namespace System; public static class Keeper { public static void Keep(int x) => System.IO.File.WriteAllText("made.txt", ""); }"""));

    /// <summary>둘이 함께 있으면 틀린 코드로 돌린다.</summary>
    static void AssertNotChosen(PropertyReach reach) => Assert.AreNotEqual(PropertyReach.Closed | PropertyReach.Direct, reach & (PropertyReach.Closed | PropertyReach.Direct), $"Wrong code would run this: {reach}.");
}
