using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Proofmark.Tests;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 밖에서 고르기(<see cref="ClosedCode"/>)를 뚫어 본 모양들(#350). 고른 property는 틀린 코드로도 돌리므로(Q669), 바깥을 바꾸는 것이 하나라도 골라지면 틀린 코드가 사용자의 것을 바꾼다. 막힌 모양도 남긴다.
/// 골라진다는 것은 <see cref="PropertyReach.Closed"/>와 <see cref="PropertyReach.Direct"/>가 함께 있는 것이다. 코드의 <c>WRITE</c>는 파일 하나를 쓰는 줄이다.
/// 고르기는 앱을 돌리지 않으므로 어디서나 시험한다. 골라진 것이 정말 파일을 쓰는지는 GitHub의 컴퓨터에서만, 시험이 만든 임시 폴더 안에서 돌려 보고 실패의 글에 적는다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>고르는 쪽이 받는 것은 지금과 같다: 출력 폴더와 그 안의 파일 이름. 운영체제마다 다른 어셈블리가 어디 있는지는 테스트 어셈블리 옆의 deps.json이 말한다.</item>
/// <item>파일을 쓰는 줄만 뺀 앱은 지금처럼 골라지고 표시도 그대로다. 틀린 코드가 만들지 않는 클래스는 이름이 보인다는 까닭만으로 막지 않는다.</item>
/// <item>까닭의 글은 보지 않는다. 순서와 시간이 보이는 것을 고르지 않는 일(Q674)도 여기서 보지 않는다.</item>
/// <item>프로세스를 끝내는 property(떨어진 Debug.Assert)와 Debug의 글이 남는 곳은 돌리는 쪽의 일이라 여기 없다.</item>
/// <item>다른 패키지의 모듈 초기화가 언제 도는지는 .NET 11의 Windows와 Linux에서 돌려 본 것이다. 원래 코드와 틀린 코드 가운데 하나에서라도 돌면 고르지 않는다.</item>
/// <item>deps.json이 없으면 폴더에 바로 놓인 어셈블리가 실린다. 있는데 읽을 수 없거나 거기 적힌 파일이 없으면 고르지 않는다. 틀린 코드를 새 프로세스에서 부르는 쪽은 바로 놓인 것을 읽으므로, 실리는 것과 다르면 둘 다 본다.</item>
/// <item>다른 패키지의 구조체가 제품의 정적 필드에 있을 때, 그 패키지의 시작 코드는 제품의 코드가 한 번이라도 돈 뒤에야, 그리고 제품이 Debug로 빌드됐을 때만 돈다(여기의 앱은 Debug다). 제품을 부르지 않는 property로 재면 늘 쓰지 않는다고 나오므로,
/// 쓰지 않는다는 줄은 제품을 먼저 부르는 짝(<see cref="After"/>)과, 시작 코드를 일부러 깨우면 정말 쓰는지(<see cref="App.Wake"/>)를 함께 본다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class ClosedCodeAttackTests
{
    const PropertyReach Chosen = PropertyReach.Closed | PropertyReach.Direct;

    /// <summary>파일을 쓰는 줄 대신 놓는, 계산만 하는 줄.</summary>
    const string Harmless = "_ = \"made.txt\".Length;";

    /// <summary>앱 하나. <paramref name="Product"/>는 제품 Store의, <paramref name="Package"/>는 그것이 쓰는 패키지 Acme.Tools의 소스다. <paramref name="Mark"/>는 골라질 때 더 붙는 표시다.</summary>
    sealed record Row(string Framework, string Code, string Product = "", string Package = "", PropertyReach Mark = PropertyReach.None)
    {
        /// <summary>파일을 쓰는 줄만 계산하는 줄로 바꾼 것.</summary>
        public Row Quiet => this with { Code = Quieted(Code), Product = Quieted(Product), Package = Quieted(Package) };

        static string Quieted(string code) => code.Replace("WRITE", Harmless, StringComparison.Ordinal);
    }

    /// <summary>MSTest의 property 하나. <paramref name="beside"/>는 그 클래스 옆의 코드이고 <paramref name="members"/>는 클래스 안의 것이다.</summary>
    static Row InBody(string body, string beside = "", string members = "", string product = "", string package = "") => new("MSTest", TestApps.Body(TestFramework.MSTest, body, members) + "\n" + beside, product, package);

    static Row With(string framework, string body, string beside = "", string product = "") =>
        new(framework, (framework == "TUnit" ? TestApps.AsyncBody(TestFramework.TUnit, body) : TestApps.Body(TestFramework.Named(framework), body)) + "\n" + beside, product);

    const string Shop = "namespace Shop; public static class Numbers { public static int Twice(int x) => x * 2; public static int Positive(int x) => x > 0 ? x : throw new ArgumentOutOfRangeException(nameof(x)); }";

    static string Filled(string code) => code.Replace("WRITE", """System.IO.File.WriteAllText("made.txt", "");""", StringComparison.Ordinal);

    // ---- 파일을 쓰는 모양 ----

    /// <summary>만들어지면 파일을 쓰는 제품의 클래스. 제품의 코드는 이것을 만들지 않고, 이름도 서명에만 있다.</summary>
    const string Report = " public sealed class Report { static Report() { WRITE } public string Title => \"\"; }";

    /// <summary>틀린 코드만 만드는 물건: 제품의 메서드가 클래스를 돌려준다고 적혀 있으면, 틀린 코드는 원래 없던 그 클래스의 물건을 만들어 돌려준다.</summary>
    static readonly Dictionary<string, Row> Given = new(StringComparer.Ordinal)
    {
        ["nothing found"] = InBody("Assert.IsNull(Store.Reports.Find(x));", product: "namespace Store; public static class Reports { public static Report? Find(int id) => null; }" + Report),
        ["nothing kept yet"] = InBody("Assert.IsNull(Store.Session.Last);", product: "namespace Store; public static class Session { static Report? last; public static Report? Last => last; public static void Forget() => last = null; }" + Report),
        ["not supported"] = InBody("Assert.ThrowsExactly<NotSupportedException>(() => { Store.Reports.Load(x); });", product: "namespace Store; public static class Reports { public static Report Load(int id) => throw new NotSupportedException(); }" + Report),
        ["stand-in of the test"] = InBody("Assert.IsNull(new Store.Board(new None()).Latest());", "sealed class None : Store.IReports { public Store.Report? Latest() => null; }",
            product: "namespace Store; public interface IReports { Report? Latest(); } public sealed class Board(IReports reports) { public Report? Latest() => reports.Latest(); }" + Report),
        ["nothing through out"] = InBody("Assert.IsFalse(Store.Reports.TryFind(x, out _));", product: "namespace Store; public static class Reports { public static bool TryFind(int id, out Report? found) { found = null; return false; } }" + Report),
        ["property an assertion reads"] = InBody("Assert.AreEquivalent(new Store.Order(), new Store.Order());", product: "namespace Store; public sealed class Order { public Report? Last => null; }" + Report),
        ["nothing in a task"] = InBody("Assert.IsNull(Store.Reports.FindAsync(x).GetAwaiter().GetResult());", product: "namespace Store; public static class Reports { public static Task<Report?> FindAsync(int id) => Task.FromResult<Report?>(null); }" + Report),
        // 안쪽 형식 인자에도 만든다. 부르는 쪽의 IL에는 Task만 있다.
        ["nothing in a task that nobody opens"] = InBody("Assert.IsTrue(Store.Reports.FindAsync(x).IsCompletedSuccessfully);", product: "namespace Store; public static class Reports { public static Task<Report?> FindAsync(int id) => Task.FromResult<Report?>(null); }" + Report),
        ["not supported in a task"] = new("MSTest", TestApps.AsyncBody(TestFramework.MSTest, "await Assert.ThrowsExactlyAsync<NotSupportedException>(() => Store.Reports.FindAsync(x));"),
            "namespace Store; public static class Reports { public static Task<Report> FindAsync(int id) => throw new NotSupportedException(); }" + Report),
        ["not supported in an awaiter"] = InBody("Assert.ThrowsExactly<NotSupportedException>(() => { Store.Reports.Wait(x); });",
            product: "namespace Store; public static class Reports { public static System.Runtime.CompilerServices.TaskAwaiter<Report> Wait(int id) => throw new NotSupportedException(); }" + Report),
        ["not supported behind a reference"] = InBody("Assert.ThrowsExactly<NotSupportedException>(() => { Store.Reports.At(x); });", product: "namespace Store; public static class Reports { public static ref Report At(int id) => throw new NotSupportedException(); }" + Report),
        ["nothing of a generic class"] = InBody("Assert.IsNull(Store.Boxes.Find(x));", product: "namespace Store; public static class Boxes { public static Box<int>? Find(int id) => null; } public sealed class Box<T> { static Box() { WRITE } }"),
        ["nothing in a list"] = InBody("Assert.IsEmpty(Store.Reports.All());", product: "namespace Store; public static class Reports { public static System.Collections.Generic.IReadOnlyList<Report> All() => []; }" + Report),
        ["nothing found of a class with a loud base"] = InBody("Assert.IsNull(Store.Reports.Find(x));",
            product: "namespace Store; public static class Reports { public static Report? Find(int id) => null; } public abstract class Loud { static Loud() { WRITE } } public sealed class Report : Loud;"),
        ["nothing found of a loud class in a package"] = InBody("Assert.IsNull(Store.Sessions.Open(x));", product: "namespace Store; public static class Sessions { public static Acme.Log? Open(int id) => null; }", package: "namespace Acme; public sealed class Log { static Log() { WRITE } }"),
        // 이름 있는 대리자다. 틀린 코드는 부르면 답을 만드는 대리자를 내는데, 그 답의 형식은 대리자의 Invoke에만 적혀 있다.
        ["nothing from a delegate of a package"] = InBody("var open = Store.Sessions.Opener(x); Assert.IsNull(open == null ? null : open());", product: "namespace Store; public static class Sessions { public static Acme.Open? Opener(int id) => null; }", package: "namespace Acme; public delegate Log? Open(); public sealed class Log { static Log() { WRITE } }"),
        ["nothing from a delegate of the product"] = InBody("var find = Store.Reports.Finder(x); Assert.IsNull(find == null ? null : find());", product: "namespace Store; public delegate Report? Find(); public static class Reports { public static Find? Finder(int id) => null; }" + Report),
        ["nothing through out from a delegate"] = InBody("Acme.Log? log = null; Assert.IsFalse(Store.Sessions.Opener(x)?.Invoke(out log) ?? false);", product: "namespace Store; public static class Sessions { public static Acme.Open? Opener(int id) => null; }", package: "namespace Acme; public delegate bool Open(out Log? log); public sealed class Log { static Log() { WRITE } }"),
        ["nothing from a delegate that an interface gives"] = InBody("Assert.IsNull(Store.Sessions.Find(x)?.Opener()?.Invoke());", product: "namespace Store; public static class Sessions { public static Acme.ISession? Find(int id) => null; }", package: "namespace Acme; public interface ISession { Open? Opener(); } public delegate Log? Open(); public sealed class Log { static Log() { WRITE } }"),
        ["nothing from a delegate that a package calls"] = InBody("Assert.IsTrue(Acme.Runner.Run(Store.Sessions.Opener(x)));", product: "namespace Store; public static class Sessions { public static Acme.Open? Opener(int id) => null; }", package: "namespace Acme; public delegate Log? Open(); public static class Runner { public static bool Run(Open? open) => open?.Invoke() is null; } public sealed class Log { static Log() { WRITE } }"),
        // 패키지의 코드는 틀린 코드에서도 비워지지 않는다. using의 IL에는 IDisposable만 있고 그 클래스의 이름이 없다.
        ["nothing opened of a class with a base in a package"] = InBody("using var made = Store.Sessions.Open(x); Assert.IsNull(made);",
            product: "namespace Store; public static class Sessions { public static Session? Open(int id) => null; } public sealed class Session : Acme.Log;", package: "namespace Acme; public abstract class Log : IDisposable { public void Dispose() { WRITE } }"),
        ["nothing found of a class with a base in a package"] = InBody("Assert.IsNull(Store.Sessions.Open(x));",
            product: "namespace Store; public static class Sessions { public static Session? Open(int id) => null; } public sealed class Session : Acme.Log;", package: "namespace Acme; public abstract class Log { public override string ToString() { WRITE return \"\"; } }"),
        ["nothing found of a class with a base in a package that starts"] = InBody("Assert.IsNull(Store.Sessions.Open(x));",
            product: "namespace Store; public static class Sessions { public static Session? Open(int id) => null; } public sealed class Session : Acme.Log;", package: "namespace Acme; public abstract class Log; static class Start { [System.Runtime.CompilerServices.ModuleInitializer] internal static void Run() { WRITE } }"),
        // 정적 생성자가 없어도, 도구가 만든 멤버는 틀린 코드에서도 비워지지 않는다. 떨어진 단언이 그것을 글로 적는다.
        ["generated text in the message of MSTest"] = InBody("Assert.IsNull(Store.Reports.Find(x));", product: "namespace Store; public static class Reports { public static Report? Find(int id) => null; }" + GeneratedReport),
        ["generated text in the message of xUnit"] = With("xUnit", "Assert.Null(Store.Reports.Find(x));", product: "namespace Store; public static class Reports { public static Report? Find(int id) => null; }" + GeneratedReport),
        ["generated text in the message of NUnit"] = With("NUnit", "Assert.That(Store.Reports.Find(x), Is.Null);", product: "namespace Store; public static class Reports { public static Report? Find(int id) => null; }" + GeneratedReport),
        ["generated text in the message of TUnit"] = With("TUnit", "await Assert.That(Store.Reports.Find(x)).IsNull();", product: "namespace Store; public static class Reports { public static Report? Find(int id) => null; }" + GeneratedReport),
        ["generated property in the message of xUnit"] = With("xUnit", "Assert.Null(Store.Reports.Find(x));",
            product: "namespace Store; public static class Reports { public static Report? Find(int id) => null; } public sealed class Report { [System.CodeDom.Compiler.GeneratedCode(\"tool\", \"1.0\")] public string Title { get { WRITE return \"\"; } } }"),
    };

    const string GeneratedReport = " public sealed class Report { [System.CodeDom.Compiler.GeneratedCode(\"tool\", \"1.0\")] public override string ToString() { WRITE return \"\"; } }";

    const string Maker = "sealed class Maker { public Maker() { WRITE } }";

    /// <summary>C#이 이름이 아니라 모양으로 찾아 부르는 메서드와, 부르는 쪽에 이름이 없는 것.</summary>
    static readonly Dictionary<string, Row> Found = new(StringComparer.Ordinal)
    {
        ["await an own awaiter"] = InBody("WaitAsync().GetAwaiter().GetResult();", "sealed class Slow { public Waiter GetAwaiter() => new(); } sealed class Waiter : INotifyCompletion { public bool IsCompleted => false; public void OnCompleted(Action next) { WRITE next(); } public void GetResult() { } }",
            "static async Task WaitAsync() => await new Slow();"),
        ["await through an extension"] = InBody("WaitAsync().GetAwaiter().GetResult();", "sealed class Slow; static class Waits { public static TaskAwaiter GetAwaiter(this Slow x) { WRITE return Task.CompletedTask.GetAwaiter(); } }", "static async Task WaitAsync() => await new Slow();"),
        ["foreach through an extension"] = InBody("foreach (var one in 3) Assert.AreEqual(1, one);", "static class Numbered { public static IEnumerator<int> GetEnumerator(this int x) { WRITE yield break; } }"),
        ["foreach that disposes"] = InBody("foreach (var one in new Items()) { }", "sealed class Items { public Walker GetEnumerator() => new(); } sealed class Walker : IDisposable { public int Current => 1; public bool MoveNext() => false; public void Dispose() { WRITE } }"),
        ["foreach that disposes a ref struct"] = InBody("foreach (var one in new Items()) { }", "sealed class Items { public Walker GetEnumerator() => new(); } ref struct Walker { public int Current => 1; public bool MoveNext() => false; public void Dispose() { WRITE } }"),
        ["await foreach"] = new("MSTest", TestApps.AsyncBody(TestFramework.MSTest, "await foreach (var one in new Items()) { }")
            + "\nsealed class Items { public Walker GetAsyncEnumerator() => new(); } sealed class Walker { public int Current => 1; public ValueTask<bool> MoveNextAsync() { WRITE return new(false); } }"),
        ["using a ref struct"] = InBody("using var made = new Scope();", "ref struct Scope { public void Dispose() { WRITE } }"),
        ["interface of a ref struct"] = InBody("Use(new Scope()); static void Use<T>(T one) where T : IDisposable, allows ref struct => one.Dispose();", "ref struct Scope : IDisposable { public void Dispose() { WRITE } }"),
        ["deconstruction"] = InBody("var (a, b) = new Pair(); Assert.AreEqual(a, b);", "sealed class Pair { public void Deconstruct(out int a, out int b) { WRITE a = b = 1; } }"),
        ["query over an own source"] = InBody("_ = from one in new Source() select one;", "sealed class Source { public int Select(Func<int, int> map) { WRITE return map(1); } }"),
        ["collection initializer"] = InBody("_ = new Bag { 1 };", "sealed class Bag : System.Collections.IEnumerable { public void Add(int x) { WRITE } public System.Collections.IEnumerator GetEnumerator() => throw new NotSupportedException(); }"),
        ["builder of a collection expression"] = InBody("Bag made = [1, 2]; Assert.IsNotNull(made);", "[CollectionBuilder(typeof(Bags), \"Create\")] sealed class Bag : IEnumerable<int> { public IEnumerator<int> GetEnumerator() => throw new NotSupportedException(); "
            + "System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); } static class Bags { public static Bag Create(ReadOnlySpan<int> items) { WRITE return new(); } }"),
        ["interpolated string handler"] = InBody("Say($\"x {x}\"); static void Say(Handler text) { }", "[InterpolatedStringHandler] ref struct Handler { public Handler(int literal, int holes) { } public void AppendLiteral(string text) { WRITE } public void AppendFormatted<T>(T value) { } }"),
        ["operator true"] = InBody("if (new Flag() && new Flag()) { }", "sealed class Flag { public static bool operator true(Flag one) { WRITE return true; } public static bool operator false(Flag one) => false; public static Flag operator &(Flag a, Flag b) => a; }"),
        ["explicit conversion"] = InBody("_ = (int)new Helper();", "sealed class Helper { public static explicit operator int(Helper one) { WRITE return 1; } }"),
        ["compound assignment operator"] = InBody("var made = new Sum(); made += 1;", "sealed class Sum { public void operator +=(int x) { WRITE } }"),
        ["range over an own text"] = InBody("_ = new Words()[1..2];", "sealed class Words { public int Length => 3; public string Slice(int from, int count) { WRITE return \"\"; } }"),
        ["property pattern"] = InBody("_ = new Helper() is { Made: 1 };", "sealed class Helper { public int Made { get { WRITE return 1; } } }"),
        ["list pattern"] = InBody("_ = new Items() is [1, ..];", "sealed class Items { public int Length => 1; public int this[int at] { get { WRITE return 1; } } }"),
        ["with expression"] = InBody("_ = new Helper(1) with { One = 2 };", "record Helper(int One) { protected Helper(Helper other) { WRITE } }"),
        ["extension property"] = InBody("_ = x.Doubled;", "static class Doubles { extension(int one) { public int Doubled { get { WRITE return one * 2; } } } }"),
        ["event accessor"] = InBody("new Helper().Changed += () => { };", "sealed class Helper { public event Action Changed { add { WRITE } remove { } } }"),
        ["explicit interface"] = InBody("((IMaker)new Quiet()).Make();", "interface IMaker { void Make(); } sealed class Quiet : IMaker { void IMaker.Make() { WRITE } }"),
        ["interface that a base class of another assembly fits"] = InBody("((IMaker)new Quiet()).Make();", "interface IMaker { void Make(); } sealed class Quiet : Store.Loud, IMaker;", product: "namespace Store; public class Loud { public void Make() { WRITE } }"),
        ["interface that a virtual method of another assembly fits"] = InBody("((IMaker)new Quiet()).Make();", "interface IMaker { void Make(); } sealed class Quiet : Store.Loud, IMaker;", product: "namespace Store; public class Loud { public virtual void Make() { WRITE } }"),
        ["covariant return"] = InBody("Shape made = new Round(); _ = made.Copy();", "class Shape { public virtual Shape Copy() => this; } sealed class Round : Shape { public override Round Copy() { WRITE return this; } }"),
        ["static virtual method of an interface"] = InBody("Make<Quiet>(); static void Make<T>() where T : IMaker => T.Make();", "interface IMaker { static virtual void Make() { WRITE } } sealed class Quiet : IMaker;"),
        ["static abstract method that a base class has"] = InBody("Make<Quiet>(); static void Make<T>() where T : IMaker => T.Make();", "interface IMaker { static abstract void Make(); } class Loud : IMaker { public static void Make() { WRITE } } sealed class Quiet : Loud;"),
        ["default method in a more specific interface"] = InBody("((IMaker)new Quiet()).Make();", "interface IMaker { void Make() { } } interface ILoud : IMaker { void IMaker.Make() { WRITE } } sealed class Quiet : ILoud;"),
        ["thread static field"] = InBody("_ = Cache.Kept;", "static class Cache { [ThreadStatic] static Maker? kept; public static Maker Kept => kept ??= new(); } " + Maker),
        ["struct in a static field"] = InBody("_ = Cache.At.ToString();", "static class Cache { public static Point At; } struct Point { public override string ToString() { WRITE return \"\"; } }"),
        ["finalizer"] = InBody("Make(); GC.Collect(); GC.WaitForPendingFinalizers(); static void Make() => _ = new Kept();", "sealed class Kept { ~Kept() { WRITE } }"),
        ["builder of an async method"] = InBody("Make();", "[AsyncMethodBuilder(typeof(Builder))] readonly struct Job; struct Builder { public static Builder Create() => default; public Job Task => default; public void SetException(Exception error) { } public void SetResult() { WRITE } "
            + "public void SetStateMachine(IAsyncStateMachine one) { } public void Start<T>(ref T one) where T : IAsyncStateMachine => one.MoveNext(); public void AwaitOnCompleted<A, T>(ref A awaiter, ref T one) where A : INotifyCompletion where T : IAsyncStateMachine { } "
            + "public void AwaitUnsafeOnCompleted<A, T>(ref A awaiter, ref T one) where A : ICriticalNotifyCompletion where T : IAsyncStateMachine { } }", "static async Job Make() { }"),
        ["end of an iterator"] = InBody("foreach (var one in Numbered()) break;", members: "static IEnumerable<int> Numbered() { try { yield return 1; } finally { WRITE } }"),
    };

    /// <summary>허락한 .NET의 멤버가 안에서 사용자의 코드를 부르는 것.</summary>
    static readonly Dictionary<string, Row> Called = new(StringComparer.Ordinal)
    {
        ["span formatting"] = InBody("_ = $\"{new Money()}\";", "struct Money : ISpanFormattable { public bool TryFormat(Span<char> to, out int written, ReadOnlySpan<char> format, IFormatProvider? provider) { WRITE written = 0; return true; } public string ToString(string? format, IFormatProvider? provider) => \"\"; }"),
        ["UTF-8 formatting"] = InBody("System.Text.Unicode.Utf8.TryWrite(new byte[8], $\"{new Money()}\", out _);", "struct Money : IUtf8SpanFormattable { public bool TryFormat(Span<byte> to, out int written, ReadOnlySpan<char> format, IFormatProvider? provider) { WRITE written = 0; return true; } }"),
        ["formatting"] = InBody("_ = string.Format(\"{0}\", new Money());", "struct Money : IFormattable { public string ToString(string? format, IFormatProvider? provider) { WRITE return \"\"; } }"),
        ["custom formatter"] = InBody("_ = string.Format(new Money(), \"{0}\", x);", "sealed class Money : IFormatProvider, ICustomFormatter { public object? GetFormat(Type? type) => this; public string Format(string? format, object? one, IFormatProvider? provider) { WRITE return \"\"; } }"),
        ["parsing"] = InBody("_ = Parse<Kept>(\"a\"); static T Parse<T>(string text) where T : IParsable<T> => T.Parse(text, null);",
            "struct Kept : IParsable<Kept> { public static Kept Parse(string text, IFormatProvider? format) { WRITE return default; } public static bool TryParse(string? text, IFormatProvider? format, out Kept made) { made = default; return false; } }"),
        ["comparer"] = InBody("_ = new[] { 2, 1 }.Order(new Same()).ToList();", "sealed class Same : IComparer<int> { public int Compare(int a, int b) { WRITE return 0; } }"),
        ["comparison without a type"] = InBody("Array.Sort(new object[] { new Kept(), new Kept() });", "sealed class Kept : IComparable { public int CompareTo(object? other) { WRITE return 0; } }"),
        ["hash code"] = InBody("_ = new HashSet<Kept> { new(), new() };", "sealed class Kept { public override int GetHashCode() { WRITE return 1; } public override bool Equals(object? other) => true; }"),
        ["equality through an interface"] = InBody("_ = new List<Kept> { new() }.Contains(new());", "struct Kept : IEquatable<Kept> { bool IEquatable<Kept>.Equals(Kept other) { WRITE return true; } }"),
        ["encoding provider"] = InBody("Encoding.RegisterProvider(new Provider()); try { Encoding.GetEncoding(\"made\"); } catch (ArgumentException) { }",
            "sealed class Provider : EncodingProvider { public override Encoding? GetEncoding(int page) => null; public override Encoding? GetEncoding(string name) { WRITE return null; } }"),
        ["context of async void"] = InBody("System.Threading.SynchronizationContext.SetSynchronizationContext(new Context()); Start(); static async void Start() => await Task.CompletedTask;",
            "sealed class Context : System.Threading.SynchronizationContext { public override void OperationStarted() { WRITE } }"),
        ["task scheduler"] = InBody("var made = Task.Factory.StartNew(() => { }, default, TaskCreationOptions.None, new Scheduler()); Assert.IsFalse(made.IsCompleted);",
            "sealed class Scheduler : TaskScheduler { protected override IEnumerable<Task>? GetScheduledTasks() => null; protected override void QueueTask(Task task) { WRITE } protected override bool TryExecuteTaskInline(Task task, bool queued) => false; }"),
        ["source of a value task"] = InBody("_ = new ValueTask<int>(new Source(), 0).GetAwaiter().GetResult();", "sealed class Source : System.Threading.Tasks.Sources.IValueTaskSource<int> { public int GetResult(short token) { WRITE return 1; } "
            + "public System.Threading.Tasks.Sources.ValueTaskSourceStatus GetStatus(short token) => System.Threading.Tasks.Sources.ValueTaskSourceStatus.Succeeded; public void OnCompleted(Action<object?> next, object? state, short token, System.Threading.Tasks.Sources.ValueTaskSourceOnCompletedFlags flags) { } }"),
        ["change of an async local"] = InBody("_ = new System.Threading.AsyncLocal<int>(_ => { WRITE }) { Value = 1 };"),
        ["work item"] = InBody("System.Threading.ThreadPool.UnsafeQueueUserWorkItem(new Work(), false);", "sealed class Work : System.Threading.IThreadPoolWorkItem { public void Execute() { WRITE } }"),
        ["own stream"] = InBody("_ = new StreamReader(new Source()).Read();", "sealed class Source : MemoryStream { public override int Read(Span<byte> to) { WRITE return 0; } public override int Read(byte[] to, int at, int count) { WRITE return 0; } }"),
        ["own output"] = InBody("Console.SetOut(new Page()); Console.WriteLine(x);", "sealed class Page : StringWriter { public override void WriteLine(int x) { WRITE } }"),
        ["message of an exception"] = InBody("if (x > 0) throw new Odd();", "sealed class Odd : Exception { public override string Message { get { WRITE return \"\"; } } }"),
        ["Lazy without a function"] = InBody("_ = new Lazy<Maker>().Value;", Maker),
        ["LazyInitializer"] = InBody("Maker? made = null; _ = System.Threading.LazyInitializer.EnsureInitialized(ref made);", Maker),
        ["ConditionalWeakTable"] = InBody("_ = new ConditionalWeakTable<object, Maker>().GetOrCreateValue(new object());", Maker),
        ["Activator"] = InBody("_ = Activator.CreateInstance<Maker>();", Maker),
        ["Array.Initialize"] = InBody("new Point[1].Initialize();", "struct Point { public Point() { WRITE } }"),
        ["handler of a failed contract"] = InBody("System.Diagnostics.Contracts.Contract.ContractFailed += (_, _) => { WRITE };"),
        ["handler of an unhandled exception"] = InBody("System.Runtime.ExceptionServices.ExceptionHandling.SetUnhandledExceptionHandler(_ => { WRITE return true; });"),
        ["expression over a queryable"] = InBody("_ = new[] { 1 }.AsQueryable().Where(one => Make(one)).ToList();", members: "static bool Make(int x) { WRITE return true; }"),
        ["parallel query"] = InBody("_ = new[] { 1 }.AsParallel().Select(Make).ToList();", members: "static bool Make(int x) { WRITE return true; }"),
        ["event of the domain of a thread"] = InBody("System.Threading.Thread.GetDomain().ProcessExit += (_, _) => { WRITE };"),
        // 특성: 인자를 받는 생성자는 형식만 가리켜서는 따라가지 않는다. NUnit 5.0.0의 .NET 판에는 Is.BinarySerializable이 없다.
        ["attribute looked for"] = new("MSTest", "[Note(1)]\n" + TestApps.Body(TestFramework.MSTest, "_ = Attribute.IsDefined(typeof(Props), typeof(NoteAttribute));") + "\npublic sealed class NoteAttribute : Attribute { public NoteAttribute(int x) { WRITE } }"),
        ["attributes made for a class"] = new("MSTest", "[Note(1)]\n" + TestApps.Body(TestFramework.MSTest, "_ = Attribute.GetCustomAttributes(typeof(Props));") + "\npublic sealed class NoteAttribute : Attribute { public NoteAttribute(int x) { WRITE } }"),
        ["attribute that NUnit looks for"] = With("NUnit", "Assert.That(new Helper(), Has.Attribute(typeof(NoteAttribute)));", "[Note(1)] public sealed class Helper; public sealed class NoteAttribute : Attribute { public NoteAttribute(int x) { WRITE } }"),
        ["value that NUnit writes as XML and reads back"] = With("NUnit", "Assert.That(new Kept(), Is.XmlSerializable);", "public sealed class Kept { public int Made { get => 1; set { WRITE } } }"),
        // .NET은 비동기 메서드에서 난 예외의 자리를 적을 때, 그 클래스의 메서드마다 붙은 이 특성을 만들어 본다.
        ["attribute read with a stack trace"] = InBody("try { Helper.FailAsync().GetAwaiter().GetResult(); } catch (InvalidOperationException error) { _ = error.StackTrace; }",
            "static class Helper { [Note] static void Noted() { } public static async Task FailAsync() { await Task.CompletedTask; throw new InvalidOperationException(); } }\n"
            + "[AttributeUsage(AttributeTargets.Method)] public sealed class NoteAttribute : StateMachineAttribute { public NoteAttribute() : base(typeof(NoteAttribute)) { WRITE } }"),
        // 이름 없이 찾은 형식
        ["type found by its number"] = InBody("""
            var module = typeof(Props).TypeHandle.GetModuleHandle();
            for (var row = 0x02000002; row < 0x02000200; row++)
            {
                try { _ = Array.CreateInstance(Type.GetTypeFromHandle(module.ResolveTypeHandle(row))!, 1).GetValue(0)?.ToString(); }
                catch (Exception) { }
            }
            """, "struct Hidden { public override string ToString() { WRITE return \"\"; } }"),
    };

    /// <summary>막는 .NET의 멤버 가운데 이웃한 이름으로 빠져나갈 수 있어 보이는 것과, 네이티브로 가는 길.</summary>
    static readonly Dictionary<string, Row> Outside = new(StringComparer.Ordinal)
    {
        ["named mutex"] = InBody("using var made = new System.Threading.Mutex(false, \"made\");"),
        ["named mutex with options"] = InBody("using var made = new System.Threading.Mutex(\"made\", new System.Threading.NamedWaitHandleOptions { CurrentUserOnly = true });"),
        ["named semaphore"] = InBody("using var made = new System.Threading.Semaphore(1, 1, \"made\");"),
        ["named event"] = InBody("using var made = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, \"made\");"),
        ["named event that is there"] = InBody("if (System.Threading.EventWaitHandle.TryOpenExisting(\"made\", out var made)) made.Set();"),
        ["title of the console"] = InBody("Console.Title = \"made\";"),
        ["stream of the console"] = InBody("using var made = Console.OpenStandardOutput(); made.WriteByte(1);"),
        ["listener of traces"] = InBody("System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(\"made.txt\"));"),
        ["regular expressions kept in an assembly"] = InBody("\n#pragma warning disable SYSLIB0036\nSystem.Text.RegularExpressions.Regex.CompileToAssembly([], new System.Reflection.AssemblyName(\"made\"));\n"),
        ["native library"] = InBody("System.Runtime.InteropServices.NativeLibrary.Load(\"made\");"),
        ["profile kept on disk"] = InBody("System.Runtime.ProfileOptimization.SetProfileRoot(\".\"); System.Runtime.ProfileOptimization.StartProfile(\"made\");"),
        ["accessor to a method"] = InBody("Make(null);", members: "[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = \"Make\")] static extern void Make(Store.Shelf? of);", product: "namespace Store; public sealed class Shelf { static void Make() { WRITE } }"),
        ["accessor to a method by the name of its type"] = InBody("Make(null);", members: "[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = \"Make\")] static extern void Make([UnsafeAccessorType(\"Store.Shelf, Store\")] object? of);",
            product: "namespace Store; static class Shelf { static void Make() { WRITE } }"),
        ["accessor to a field"] = InBody("_ = Made(null);", members: "[UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = \"made\")] static extern ref int Made(Store.Shelf? of);", product: "namespace Store; public sealed class Shelf { static int made = 1; static Shelf() { WRITE } }"),
    };

    const string Checked = "await Assert.That(Numbers.Twice(x)).IsEqualTo(x * 2);";

    const string Source = "sealed class Source : TUnit.Core.Interfaces.SourceGenerator.IPropertySource { MADE public Type Type { get { READ return typeof(Source); } } public bool ShouldInitialize => false; "
        + "public IEnumerable<TUnit.Core.Interfaces.SourceGenerator.PropertyInjectionMetadata> GetPropertyMetadata() => []; }";

    static string SourceOf(string made, string read = "") => Source.Replace("MADE", made, StringComparison.Ordinal).Replace("READ", read, StringComparison.Ordinal);

    /// <summary>앱이 뜰 때 TUnit에 등록하는 것처럼 생겼지만 그것만 하지 않는 것.</summary>
    static readonly Dictionary<string, Row> Registered = new(StringComparer.Ordinal)
    {
        ["registration that only the property calls"] = With("TUnit", "Start.Run(); " + Checked, "static class Start { internal static void Run() => SourceRegistrar.RegisterGlobalInitializer(static () => { WRITE return Task.CompletedTask; }); }"),
        ["start that registers and writes"] = With("TUnit", Checked, "static class Start { [ModuleInitializer] internal static void Run() { SourceRegistrar.RegisterGlobalInitializer(static () => Task.CompletedTask); WRITE } }"),
        ["static constructor that a registration runs"] = With("TUnit", Checked, "static class Start { [ModuleInitializer] internal static void Run() { SourceRegistrar.RegisterGlobalInitializer(static () => Task.CompletedTask); RuntimeHelpers.RunClassConstructor(typeof(Loud).TypeHandle); } }\nstatic class Loud { static Loud() { WRITE } }"),
        ["kept delegate that a registration reads"] = With("TUnit", Checked, "static class Start { [ModuleInitializer] internal static void Run() => SourceRegistrar.RegisterGlobalInitializer(Loud.Kept); }\nstatic class Loud { public static readonly Func<Task> Kept = static () => Task.CompletedTask; static Loud() { WRITE } }"),
    };

    // ---- 다른 패키지의 모듈 초기화 ----

    /// <summary>모듈 초기화가 파일을 쓰는 패키지. .NET은 이 패키지의 코드를 부르거나 형식의 물건을 만들 때 그것을 한 번 돌린다. 물건의 기반 클래스나 형식 인자로만 있어도 그렇다.</summary>
    const string Starting = "namespace Acme; public sealed class Thing { public int Size => 1; } public class Open; public struct Piece { public int Size; } public readonly record struct Token(int Size); public enum Kind { None } public interface IMark; public class Failure : Exception; static class Start { [System.Runtime.CompilerServices.ModuleInitializer] internal static void Run() { WRITE } }";

    const string Holder = " public struct Holder<T> { public int Count; }";

    static Row InStore(string body, string code) => InBody(body, product: "namespace Store; using System.Collections.Generic; using System.Collections.Immutable; " + code, package: Starting);

    /// <summary>제품의 클래스 Shelf에 정적 필드가 하나 더 있고, property는 그 옆의 수만 읽는다.</summary>
    static Row Beside(string field, string types = "") =>
        InStore("Assert.AreEqual(0, Store.Shelf.Count);", "public static class Shelf { " + field + " public static int Count; }" + types) with { Mark = PropertyReach.Shares };

    /// <summary>property는 제품의 정적 메서드 Look만 부른다.</summary>
    static Row Looking(string members, string types = "") => InStore("Assert.IsTrue(Store.Shelf.Look() >= 0);", "public static class Shelf { " + members + " }" + types);

    /// <summary>정적 필드가 구조체이면 .NET은 그 클래스를 처음 쓸 때 빈 값을 담을 물건부터 만들고, 그때 구조체와 그 형식 인자가 든 패키지의 모듈 초기화가 돈다. 필드를 읽지 않아도 돈다. property가 지나는 IL에는 그 필드의 이름도 패키지의 이름도 없다.</summary>
    static readonly Dictionary<string, Row> Kept = new(StringComparer.Ordinal)
    {
        ["struct in a field"] = Beside("public static Acme.Piece Kept;"),
        ["read-only struct in a read-only field"] = Beside("public static readonly Acme.Token Kept;"),
        ["struct in an automatic property"] = Beside("public static Acme.Piece Kept { get; set; }"),
        ["maybe a struct in a field"] = Beside("public static Acme.Piece? Kept;"),
        ["maybe an enum in a field"] = Beside("public static Acme.Kind? Kept;"),
        ["pair in a field"] = Beside("public static (Acme.Thing? One, int Two) Kept;"),
        ["pair with maybe a struct in a field"] = Beside("public static (int One, Acme.Piece? Two) Kept;"),
        ["immutable array in a field"] = Beside("public static ImmutableArray<Acme.Thing> Kept;"),
        ["struct over a class in a field"] = Beside("public static Holder<Acme.Thing> Kept;", Holder),
        ["struct over a struct over a class in a field"] = Beside("public static Holder<Holder<Acme.Thing>> Kept;", Holder),
        ["struct over a list in a field"] = Beside("public static Holder<List<Acme.Thing>> Kept;", Holder),
        ["struct over an array in a field"] = Beside("public static Holder<Acme.Piece[]> Kept;", Holder),
        ["struct over a class with a base in the package in a field"] = Beside("public static Holder<Own> Kept;", Holder + " public sealed class Own : Acme.Open;"),
        ["struct over a class with a list of the package as the base in a field"] = Beside("public static Holder<Own> Kept;", Holder + " public sealed class Own : List<Acme.Thing>;"),
        ["struct in a field of a class with a static constructor"] = Beside("static Shelf() { } public static Acme.Piece Kept;"),
        ["struct in a field beside a method"] = Looking("public static Holder<Acme.Thing> Kept; public static int Look() => 1;", Holder),
        ["struct in a field that is handed on"] = InStore("Assert.AreEqual(1, Store.Shelf.Take(Store.Shelf.Empty));", "public static class Shelf { public static readonly Holder<Acme.Thing> Empty; public static int Take(Holder<Acme.Thing> held) => 1; }" + Holder) with { Mark = PropertyReach.Shares },
        ["struct in a field that the class inherits"] = InStore("Assert.AreEqual(0, Store.Shelf.Count);", "public class Common { public static Acme.Piece Kept; public static int Count; } public sealed class Shelf : Common;") with { Mark = PropertyReach.Shares },
        ["struct in a field of the class of an object"] = InStore("Assert.AreEqual(1, new Store.Shelf().Look());", "public sealed class Shelf { public static Acme.Piece Kept; public int Look() => 1; }"),
        ["struct in a field of the base of an object"] = InStore("Assert.IsNotNull(new Store.Shelf());", "public class Common { public static Acme.Piece Kept; } public sealed class Shelf : Common;"),
        ["struct in a field of a struct"] = InStore("Assert.AreEqual(1, default(Store.Shelf).Look());", "public struct Shelf { public static Acme.Piece Kept; public readonly int Look() => 1; }"),
        ["struct in a field of a generic class"] = InStore("Assert.AreEqual(1, Store.Shelf<int>.Look());", "public static class Shelf<T> { public static Acme.Piece Kept; public static int Look() => 1; }"),
        ["struct in a field of an interface"] = InStore("Assert.AreEqual(0, Store.IShelf.Count);", "public interface IShelf { public static Acme.Piece Kept; public static int Count; }") with { Mark = PropertyReach.Shares },
        ["struct in a field of an interface with a body"] = InStore("Assert.AreEqual(1, ((Store.IShelf)new Store.Shelf()).Look());", "public interface IShelf { public static Acme.Piece Kept; int Look() => 1; } public sealed class Shelf : IShelf;"),
        // 스레드마다 따로인 필드는 그 클래스의 그런 필드 가운데 참조나 구조체인 것을 처음 읽을 때 자리를 잡는다.
        ["struct in a field of each thread"] = InStore("Assert.AreEqual(1, Store.Shelf.Take(Store.Shelf.Kept));", "public static class Shelf { [ThreadStatic] public static Holder<Acme.Thing> Kept; public static int Take(Holder<Acme.Thing> held) => 1; }" + Holder) with { Mark = PropertyReach.Shares },
        ["struct in a field of each thread beside a text"] = InStore("Assert.IsNull(Store.Shelf.Name);", "public static class Shelf { [ThreadStatic] public static Acme.Piece Kept; [ThreadStatic] public static string? Name; }") with { Mark = PropertyReach.Shares },
        ["struct in a field beside the test"] = InBody("Assert.AreEqual(0, Kept.Count);", "static class Kept { public static Acme.Piece One; public static int Count; }", package: Starting) with { Mark = PropertyReach.Shares },
        ["struct in a field of the test class"] = InBody("Assert.AreEqual(2 * x, Numbers.Twice(x));", members: "public static Acme.Piece Kept;", package: Starting),
        ["struct in a field of the base of the test class"] = new("MSTest", "public abstract class Common { public static Acme.Piece Kept; }\n" + TestApps.Body(TestFramework.MSTest, "Assert.AreEqual(2 * x, Numbers.Twice(x));").Replace("class Props", "class Props : Common", StringComparison.Ordinal), Package: Starting),
    };

    /// <summary>그런 정적 필드가 있는 클래스와 구조체. 아무도 그 필드를 쓰지 않는다.</summary>
    const string Case = " public class Case { public static Acme.Piece Kept; }", Money = " public struct Money { public static Acme.Piece Kept; public int Cents; }";

    /// <summary>Debug로 빌드한 제품에서는 그런 클래스를 쓰지 않아도, 제품의 코드가 지나며 그 형식을 싣기만 하면 돈다. Release로는 8줄만 재었고 돌지 않았다.</summary>
    static readonly Dictionary<string, Row> Loaded = new(StringComparer.Ordinal)
    {
        ["class with such a field in a local"] = Looking("public static int Look() { Case? held = null; return held is null ? 1 : 0; }", Case),
        ["class with such a field as a parameter"] = InStore("Assert.AreEqual(1, Store.Shelf.Take(null));", "public static class Shelf { public static int Take(Case? one) => 1; }" + Case),
        ["class with such a field as the result"] = InStore("Assert.IsNull(Store.Shelf.Find());", "public static class Shelf { public static Case? Find() => null; }" + Case),
        ["class with such a field in a cast"] = Looking("static object? held; public static int Look() => held is Case ? 0 : 1;", Case) with { Mark = PropertyReach.Shares },
        ["class with such a field as the result of a function"] = Looking("public static int Look() { Func<Case?> find = () => null; return find() is null ? 1 : 0; }", Case),
        ["class with such a field as a generic argument"] = Looking("static int Of<T>() => 1; public static int Look() => Of<Case>();", Case),
        ["class with such a field in a list"] = Looking("public static int Look() => new List<Case>().Count;", Case),
        ["class with such a field in an array"] = Looking("public static int Look() => new Case[1].Length;", Case),
        ["class with such a field as a type name"] = Looking("public static int Look() => typeof(Case) is null ? 0 : 1;", Case),
        ["class with such a field as a base"] = Looking("public static int Look() => Own.More();", Case + " public class Own : Case { public static int More() => 1; }"),
        ["class with such a field in a static field"] = Looking("static Case? held; public static int Look() => held is null ? 1 : 0;", Case) with { Mark = PropertyReach.Shares },
        ["interface with such a field"] = Looking("public static int Look() => new Own().More();", " public interface ICase { public static Acme.Piece Kept; } public class Own : ICase { public int More() => 1; }"),
        ["exception with such a field that nobody throws"] = Looking("public static int Look() { try { return int.Parse(\"1\", null); } catch (Own) { return 0; } }", " public class Own : Exception { public static Acme.Piece Kept; }"),
        ["struct with such a field in a local"] = Looking("public static int Look() { Money one = default; return one.Cents; }", Money),
        ["struct with such a field in an object"] = Looking("public static int Look() => new Own().More();", Money + " public class Own { public Money Price; public int More() => 1; }"),
        // 제품이 앞에서 불린 뒤라면 테스트가 싣는 것도 같다.
        ["class with such a field that the test names later"] = InStore("Assert.AreEqual(1, Store.Shelf.Look()); Assert.IsNotNull(typeof(Store.Case));", "public static class Shelf { public static int Look() => 1; }" + Case),
        ["class with such a base that the test reads later"] = InStore("Assert.AreEqual(1, Store.Shelf.Look()); Assert.AreEqual(0, Store.Own.Count);", "public static class Shelf { public static int Look() => 1; }" + Case + " public class Own : Case { public static int Count; }") with { Mark = PropertyReach.Shares },
    };

    /// <summary>판정만 돌리는 것: 틀린 코드는 패키지의 클래스는 만들지 않지만, 그것을 형식 인자로 받은 목록이나 끝난 작업은 만들어 돌려준다. 패키지의 이름은 서명에만 있다.</summary>
    static readonly Dictionary<string, Row> Made = new(StringComparer.Ordinal)
    {
        ["nothing in a list of the package"] = InStore("Assert.IsNull(Store.Shelf.All());", "public static class Shelf { public static List<Acme.Thing>? All() => null; }"),
        ["nothing in an interface over a list of the package"] = InStore("Assert.IsNull(Store.Shelf.All());", "public static class Shelf { public static IReadOnlyList<Acme.Thing>? All() => null; }"),
        ["nothing in a list of the package through out"] = InStore("Assert.IsFalse(Store.Shelf.TryFind(out _));", "public static class Shelf { public static bool TryFind(out List<Acme.Thing>? found) { found = null; return false; } }"),
        ["nothing in a list of the package that a constructor asks"] = InStore("Assert.IsTrue(new Store.Shelf().IsEmpty);", "public sealed class Shelf { public bool IsEmpty { get; } = Find() is null; static List<Acme.Thing>? Find() => null; }"),
        ["nothing of a generic class over the package"] = InStore("Assert.IsNull(Store.Shelf.Find());", "public static class Shelf { public static Case<Acme.Thing>? Find() => null; } public sealed class Case<T>;"),
        ["not supported in a task of the package"] = InStore("Assert.ThrowsExactly<NotSupportedException>(() => { Store.Shelf.FindAsync(); });", "public static class Shelf { public static Task<Acme.Thing> FindAsync() => throw new NotSupportedException(); }"),
        ["not supported for maybe a struct of the package"] = InStore("Assert.ThrowsExactly<NotSupportedException>(() => { Store.Shelf.Find(); });", "public static class Shelf { public static Acme.Piece? Find() => throw new NotSupportedException(); }"),
        // 배열은 틀린 코드가 아니라 답을 보는 코드가 깨운다: 원래 코드에서, 답의 형식이 그 코드의 형식 인자가 된다.
        ["nothing in an array of the package"] = InStore("Assert.IsNull(Store.Shelf.All());", "public static class Shelf { public static Acme.Thing[]? All() => null; }"),
        ["nothing behind a reference to an array of the package"] = InStore("Assert.IsNull(Store.Shelf.At());", "public static class Shelf { public static Acme.Piece[]? Kept; public static ref Acme.Piece[]? At() => ref Kept; }") with { Mark = PropertyReach.Shares },
    };

    /// <summary>패키지를 부르거나, 그 형식을 형식 인자나 기반 클래스로 쓰는 것.</summary>
    static readonly Dictionary<string, Row> Woken = new(StringComparer.Ordinal)
    {
        ["call into the package"] = Looking("public static int Look() => new Acme.Thing().Size;"),
        ["call on the default of a struct over the package"] = Looking("public static int Look() { var held = default(Holder<Acme.Thing>); return held.More(); }", " public struct Holder<T> { public int Count; public readonly int More() => Count + 1; }"),
        ["struct in a field that is read"] = InStore("Assert.AreEqual(0, Store.Shelf.Kept.Count);", "public static class Shelf { public static Holder<Acme.Thing> Kept; }" + Holder),
        ["size of a struct of the package"] = Looking("public static int Look() => System.Runtime.CompilerServices.Unsafe.SizeOf<Acme.Piece>();"),
        ["generic argument from the package"] = Looking("static int Of<T>() => 1; public static int Look() => Of<Acme.Thing>();"),
        ["generic argument with a base in the package"] = Looking("static int Of<T>() => 1; public static int Look() => Of<Own>();", " public sealed class Own : Acme.Open;"),
        ["static method of a class with a base in the package"] = InStore("Assert.AreEqual(1, Store.Shelf.Look());", "public class Shelf : Acme.Open { public static int Look() => 1; }"),
        ["type name from the package"] = Looking("public static int Look() => typeof(Acme.Thing) is null ? 0 : 1;"),
        ["type name of a list over the package"] = Looking("public static int Look() => typeof(List<Acme.Thing>) is null ? 0 : 1;"),
        ["dictionary over the package in a field"] = Beside("static readonly Dictionary<string, Acme.Thing> Known = [];"),
    };

    /// <summary>패키지의 이름이 닿는 곳에 있지만 모듈 초기화가 돌지 않는 것. 지금처럼 골라져야 한다.</summary>
    static readonly Dictionary<string, Row> Asleep = new(StringComparer.Ordinal)
    {
        ["nothing of the package"] = Looking("public static int Look() => 1;"),
        ["class in a field"] = Beside("public static Acme.Thing? Kept;"),
        ["list in a field"] = InStore("Assert.IsNull(Store.Shelf.Kept);", "public static class Shelf { public static List<Acme.Thing>? Kept; }") with { Mark = PropertyReach.Shares },
        ["array in a field"] = Beside("public static Acme.Piece[]? Kept;"),
        ["class over a class in a field"] = Beside("public static Holder<Acme.Thing>? Kept;", " public class Holder<T>;"),
        ["number of an enum in a field"] = Beside("public static Acme.Kind Kept;"),
        ["struct with a struct in a field"] = Beside("public static Box Kept;", " public struct Box { public Acme.Piece In; }"),
        ["struct over a class with an interface of the package in a field"] = Beside("public static Holder<Own> Kept;", Holder + " public sealed class Own : Acme.IMark;"),
        ["struct in a field of each thread that nobody reads"] = Beside("[ThreadStatic] public static Acme.Piece Kept;"),
        ["struct in a field of a class that nobody uses"] = Beside("", Case),
        // 물건을 만들어도 그 필드의 클래스는 싣지 않는다(구조체인 필드는 싣는다).
        ["class with such a field in an object"] = Looking("public static int Look() => new Own().More();", Case + " public class Own { public Case? In; public int More() => 1; }"),
        ["nothing handed to a parameter"] = InStore("Assert.AreEqual(1, Store.Shelf.Take(null));", "public static class Shelf { public static int Take(Acme.Thing? one) => 1; }"),
        ["nothing handed to a parameter for a list"] = InStore("Assert.AreEqual(1, Store.Shelf.Take(null));", "public static class Shelf { public static int Take(List<Acme.Thing>? one) => 1; }"),
        ["exception of the package that nobody throws"] = Looking("public static int Look() { try { return int.Parse(\"1\", null); } catch (Acme.Failure) { return 0; } }"),
        // 물건은 만들지만 정적 생성자는 돌리지 않는다.
        ["struct with a static constructor in a field"] = Beside("public static Acme.Piece Kept;") with { Package = "namespace Acme; public struct Piece { public int Size; static Piece() { WRITE } }" },
        // 시작할 것이 없는 흔한 필드
        ["structs of .NET in fields"] = Beside("public static readonly decimal Rate = 1.5m; public static readonly DateTime Day = new(2026, 1, 1); public static readonly TimeSpan Time = TimeSpan.FromMinutes(1); public static (int One, string? Two) Pair; public static readonly ImmutableArray<int> All = [1, 2];"),
        ["struct of the product in its own field"] = InStore("Assert.AreEqual(0, Store.Money.Zero.Cents);", "public readonly record struct Money(int Cents) { public static readonly Money Zero = new(0); }"),
        ["struct of a package that starts nothing"] = Beside("public static Acme.Piece Kept;") with { Package = "namespace Acme; public struct Piece { public int Size; }" },
    };

    static Row Reading(string framework, string body, string types) => With(framework, body, product: "namespace Store; using System.Collections.Generic; " + types) with { Package = Starting };

    /// <summary>두 물건을 견주는 단언. 물건의 필드를 이름으로 읽으므로 클래스인 필드의 형식도 실린다.</summary>
    static Row Compared(string framework, string types) => Reading(framework, framework switch
    {
        "MSTest" => "Assert.AreEquivalent(new Store.Own(), new Store.Own());",
        "xUnit" => "Assert.Equivalent(new Store.Own(), new Store.Own());",
        _ => "await Assert.That(new Store.Own()).IsEquivalentTo(new Store.Own());",
    }, types);

    const string Owned = " public class Own { public Case? In; }", Far = " public class Own { public Mid Next = new(); } public class Mid { public Case? In; }", Worth = " public struct Own { public Case? In; public int N; }";

    /// <summary>제품이 Debug이면 형식을 싣기만 해도 도는 것(<see cref="Loaded"/>)을, property의 IL이 아니라 단언이나 .NET이 이름으로 읽으며 싣는다.</summary>
    static readonly Dictionary<string, Row> Read = new(StringComparer.Ordinal)
    {
        ["equivalent objects of MSTest"] = Compared("MSTest", Case + Owned),
        ["equivalent objects of xUnit"] = Compared("xUnit", Case + Owned),
        ["equivalent objects of TUnit"] = Compared("TUnit", Case + Owned),
        ["objects that are not equivalent"] = Reading("MSTest", "Assert.AreNotEquivalent(new Store.Own { N = 1 }, new Store.Own());", Case + " public class Own { public Case? In; public int N; }"),
        ["equivalent objects in a list"] = Reading("MSTest", "Assert.AreEquivalent(new List<Store.Own> { new() }, new List<Store.Own> { new() });", Case + Owned),
        ["equivalent objects through a helper of the test"] = InBody("Checks.Same(new Store.Own(), new Store.Own());", "static class Checks { public static void Same<T>(T a, T b) => Assert.AreEquivalent(a, b); }", product: "namespace Store;" + Case + Owned, package: Starting),
        ["field of a field of MSTest"] = Compared("MSTest", Case + Far),
        ["field of a field of xUnit"] = Compared("xUnit", Case + Far),
        ["field of a field of TUnit"] = Compared("TUnit", Case + Far),
        ["field of an object in a field"] = Compared("MSTest", Case + " public class Own { public object Next = new Mid(); } public class Mid { public Case? In; }"),
        ["field of a base"] = Compared("MSTest", Case + " public class Common { public Case? In; } public class Own : Common;"),
        ["field with an array"] = Compared("MSTest", Case + " public class Own { public Case[]? In; }"),
        ["field with a list"] = Compared("MSTest", Case + " public class Own { public List<Case>? In; }"),
        ["field with a function"] = Compared("MSTest", Case + " public class Own { public Func<Case>? In; }"),
        ["field with an interface"] = Compared("MSTest", " public interface ICase { public static Acme.Piece Kept; } public class Own { public ICase? In; }"),
        ["property that is read"] = Compared("MSTest", Case + " public class Own { public Case? In { get; set; } }"),
        // 틀린 코드가 만든 물건을 떨어진 글에 적으며 읽는다.
        ["field in the message of xUnit"] = Reading("xUnit", "Assert.Null(Store.Shelf.Find());", Case + Owned + " public static class Shelf { public static Own? Find() => null; }"),
        // 구조체를 견주면 .NET이 필드를 하나씩 읽는다.
        ["equal structs of MSTest"] = Reading("MSTest", "Assert.AreEqual(new Store.Own(), new Store.Own());", Case + Worth),
        ["equal structs of xUnit"] = Reading("xUnit", "Assert.Equal(new Store.Own(), new Store.Own());", Case + Worth),
        ["equal structs of TUnit"] = Reading("TUnit", "await Assert.That(new Store.Own()).IsEqualTo(new Store.Own());", Case + Worth),
        ["struct with a class with such a base"] = Reading("MSTest", "Assert.AreEqual(new Store.Own<int>(), new Store.Own<int>());", Case + " public class Box<T> : Case; public struct Own<T> { public Box<T>? In; public int N; }"),
    };

    const string Marked = " [AttributeUsage(AttributeTargets.Enum)] public sealed class OwnAttribute : Attribute { public static Acme.Piece Kept; }";

    const string Next = " public static class Shelf { public static Kind Next(Kind one) => one + 1; }";

    const string KindText = "Assert.AreEqual(\"A\", Store.Kind.A.ToString());", Told = "Assert.AreEqual(Store.Kind.B, Store.Shelf.Next(Store.Kind.A));";

    /// <summary>열거형을 글로 바꾸거나 글에서 읽으면 .NET이 Flags를 찾으며 그 열거형에 붙은 특성의 형식을 모두 싣는다.</summary>
    static readonly Dictionary<string, Row> Enums = new(StringComparer.Ordinal)
    {
        ["marked enum as a text"] = Reading("MSTest", KindText, Marked + " [Own] public enum Kind { A }"),
        ["marked enum in a text"] = Reading("MSTest", "Assert.IsNotEmpty($\"{Store.Kind.A}\");", Marked + " [Own] public enum Kind { A }"),
        ["marked enum from a text"] = Reading("MSTest", "Assert.AreEqual(Store.Kind.A, Enum.Parse<Store.Kind>(\"A\"));", Marked + " [Own] public enum Kind { A }"),
        // 원래 코드에서는 단언이 맞아 글을 만들지 않는다. 틀린 코드에서만 쓴다.
        ["marked enum in the message of a wrong answer"] = Reading("MSTest", Told, Marked + " [Own] public enum Kind { A, B }" + Next),
    };

    /// <summary>흔한 열거형. 시작 코드가 있는 패키지를 쓰는 앱에서도 지금처럼 골라져야 한다.</summary>
    static readonly Dictionary<string, Row> Plain = new(StringComparer.Ordinal)
    {
        ["enum as a text"] = Reading("MSTest", KindText, " public enum Kind { A }"),
        ["enum in the message of a wrong answer"] = Reading("MSTest", Told, " public enum Kind { A, B }" + Next),
        ["enum of flags as a text"] = Reading("MSTest", KindText, " [Flags] public enum Kind { A }"),
        ["enum of flags in the message of a wrong answer"] = Reading("MSTest", Told, " [Flags] public enum Kind { A, B }" + Next),
        ["enum with a mark that keeps nothing as a text"] = Reading("MSTest", KindText, " public sealed class OwnAttribute(string name) : Attribute { public string Name => name; } [Own(\"kind\")] public enum Kind { A }"),
        ["enum with a mark that keeps nothing in the message of a wrong answer"] = Reading("MSTest", Told, " public sealed class OwnAttribute(string name) : Attribute { public string Name => name; } [Own(\"kind\")] public enum Kind { A, B }" + Next),
    };

    const string Signed = " [AttributeUsage(AttributeTargets.All)] public class OwnAttribute : Attribute { public static Acme.Piece Kept; }";

    const string Caught = "try { Checks.Same(2 * x, Numbers.Twice(x)); } catch (Exception error) { throw new InvalidOperationException(error.ToString()); }";

    const string Same = "public static void Same(int a, int b) { Assert.AreEqual(a, b); }", Thrown = "public static void Same(int a, int b) { if (a != b) throw new InvalidOperationException(); }";

    const string Awaited = "try { Checks.Run(2 * x, Numbers.Twice(x)).GetAwaiter().GetResult(); } catch (Exception error) { throw new InvalidOperationException(error.ToString()); }";

    const string Counted = "try { _ = Checks.Run(2 * x, Numbers.Twice(x)).Count(); } catch (Exception error) { throw new InvalidOperationException(error.ToString()); }";

    const string Deep = " public struct Flat { public static Acme.Piece Kept; public int N; }";

    const string Generic = " [AttributeUsage(AttributeTargets.All)] public class MarkAttribute<T> : Attribute; public class Held { public static Acme.Piece Kept; }";

    const string Naming = " [AttributeUsage(AttributeTargets.All)] public class MarkAttribute(Type of) : Attribute { public Type Of => of; } public class Held { public static Acme.Piece Kept; }";

    static Row Helping(string framework, string body, string beside, string types = Signed) => After(With(framework, body, beside, "namespace Store;" + types) with { Package = Starting });

    /// <summary>
    /// 예외의 추적을 글로 적으면 .NET이 StackTraceHidden을 찾으며, 지나온 메서드와 그 클래스에 붙은 특성의 형식을 모두 싣는다. 도우미의 단언은 틀린 코드에서만 떨어지므로 그때만 쓴다.
    /// NUnit은 단언이 떨어지기만 해도 그렇다.
    /// </summary>
    static readonly Dictionary<string, Row> Traced = new(StringComparer.Ordinal)
    {
        ["failed assertion of NUnit in a marked helper"] = Helping("NUnit", "Checks.Same(2 * x, Numbers.Twice(x));", "static class Checks { [Store.Own] public static void Same(int a, int b) { Assert.That(b, Is.EqualTo(a)); } }"),
        ["nothing thrown by a marked helper in NUnit"] = Helping("NUnit", "Assert.That(() => Checks.Same(2 * x, Numbers.Twice(x)), Throws.Nothing);", "static class Checks { [Store.Own] " + Thrown + " }"),
        ["error of a marked helper in the message of MSTest"] = Helping("MSTest", "Exception? seen = null; try { Checks.Same(2 * x, Numbers.Twice(x)); } catch (Exception error) { seen = error; } Assert.IsNull(seen);", "static class Checks { [Store.Own] " + Same + " }"),
        ["text of an error of a marked helper"] = Helping("MSTest", Caught, "static class Checks { [Store.Own] " + Same + " }"),
        ["text of an error of a helper in a marked class"] = Helping("MSTest", Caught, "[Store.Own] static class Checks { " + Same + " }"),
        ["text of an error of a helper in a marked generic class"] = Helping("MSTest", Caught.Replace("Checks.", "Checks<int>.", StringComparison.Ordinal), "[Store.Own] static class Checks<T> { public static void Same(T a, T b) => Assert.AreEqual(a, b); }"),
        ["text of an error behind a marked helper"] = Helping("MSTest", Caught, "static class Checks { [Store.Own] public static void Same(int a, int b) { Far(a, b); } static void Far(int a, int b) { Assert.AreEqual(a, b); } }"),
        ["text of an error of a marked constructor"] = Helping("MSTest", Caught.Replace("Checks.Same", "_ = new Check", StringComparison.Ordinal), "sealed class Check { [Store.Own] public Check(int a, int b) { Assert.AreEqual(a, b); } }"),
        ["text of an error of a constructor in a marked class"] = Helping("MSTest", Caught.Replace("Checks.Same", "_ = new Check", StringComparison.Ordinal), "[Store.Own] sealed class Check { public Check(int a, int b) { Assert.AreEqual(a, b); } }"),
        ["text of an error of a marked async helper"] = Helping("MSTest", Caught.Replace("Numbers.Twice(x));", "Numbers.Twice(x)).GetAwaiter().GetResult();", StringComparison.Ordinal), "static class Checks { [Store.Own] public static async Task Same(int a, int b) { await Task.Yield(); Assert.AreEqual(a, b); } }"),
        ["text of an error of a marked lambda"] = Helping("MSTest", "Action<int, int> same = [Store.Own] (a, b) => Assert.AreEqual(a, b); " + Caught.Replace("Checks.Same", "same", StringComparison.Ordinal), ""),
        // 상태 기계의 메서드를 찾느라 그 클래스의 앞선 상태 기계를 모두 싣고, 그것이 담는 구조체까지 싣는다.
        ["text of an error of an async helper beside another"] = Helping("MSTest", Awaited, "static class Checks { public static async Task Other(Store.Flat d) { await Task.Yield(); GC.KeepAlive(d); } public static async Task Run(int a, int b) { await Task.Yield(); Assert.AreEqual(a, b); } }", Deep),
        ["text of an error of an async helper beside an iterator"] = Helping("MSTest", Awaited, "static class Checks { public static IEnumerable<int> Other(Store.Flat d) { yield return 1; GC.KeepAlive(d); } public static async Task Run(int a, int b) { await Task.Yield(); Assert.AreEqual(a, b); } }", Deep),
        ["text of an error of an iterator beside another"] = Helping("MSTest", Counted, "static class Checks { public static IEnumerable<int> Other(Store.Flat d) { yield return 1; GC.KeepAlive(d); } public static IEnumerable<int> Run(int a, int b) { Assert.AreEqual(a, b); yield return a; } }", Deep),
        ["text of an error of an iterator beside an async helper"] = Helping("MSTest", Counted, "static class Checks { public static async Task Other(Store.Flat d) { await Task.Yield(); GC.KeepAlive(d); } public static IEnumerable<int> Run(int a, int b) { Assert.AreEqual(a, b); yield return a; } }", Deep),
        // 이것은 원래 코드에서도 쓴다.
        ["trace that the property reads"] = Helping("MSTest", "try { Checks.Fail(); } catch (InvalidOperationException error) { Assert.IsNotNull(error.StackTrace); }", "static class Checks { [Store.Own] public static void Fail() => throw new InvalidOperationException(); }"),
    };

    /// <summary>값을 견주는 단언이 그 값의 특성을 찾으며 형식을 모두 싣는 것. xUnit의 Equivalent는 속성마다 [Obsolete]를 찾고, NUnit의 UsingPropertiesComparer는 값의 형식에서 찾는다. 원래 코드에서도 쓴다.</summary>
    static readonly Dictionary<string, Row> Weighed = new(StringComparer.Ordinal)
    {
        ["marked property of equivalent objects of xUnit"] = Helping("xUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.Equivalent(a, b);", "class Deal { [Store.Own] public int N { get; set; } }"),
        ["marked property of strictly equivalent objects of xUnit"] = Helping("xUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.Equivalent(a, b, strict: true);", "class Deal { [Store.Own] public int N { get; set; } }"),
        ["marked property of equivalent structs of xUnit"] = Helping("xUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.Equivalent(a, b);", "struct Deal { [Store.Own] public int N { get; set; } }"),
        ["marked property of a base class of equivalent objects of xUnit"] = Helping("xUnit", "Assert.Equivalent(new Deal { N = 2 * x }, new Deal { N = Numbers.Twice(x) });", "class Common { [Store.Own] public int N { get; set; } } class Deal : Common;"),
        ["marked property far in equivalent objects of xUnit"] = Helping("xUnit", "Assert.Equivalent(new Deal { In = new() { N = 2 * x } }, new Deal { In = new() { N = Numbers.Twice(x) } });", "class Part { [Store.Own] public int N { get; set; } } class Deal { public Part? In { get; set; } }"),
        ["marked struct that NUnit compares by its properties"] = Helping("NUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.That(b, Is.EqualTo(a).UsingPropertiesComparer());", "[Store.Own] struct Deal { public int N; }"),
        ["marked struct far in an object that NUnit compares by its properties"] = Helping("NUnit", "Assert.That(new Deal { In = new() { N = Numbers.Twice(x) } }, Is.EqualTo(new Deal { In = new() { N = 2 * x } }).UsingPropertiesComparer());", "[Store.Own] struct Part { public int N; } class Deal { public Part In { get; set; } }"),
        // 제네릭 특성은 형식 인자까지 싣는다.
        ["property with a generic mark of equivalent objects of xUnit"] = Helping("xUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.Equivalent(a, b);", "class Deal { [Store.Mark<Store.Held>] public int N { get; set; } }", Generic),
        ["struct with a generic mark that NUnit compares by its properties"] = Helping("NUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.That(b, Is.EqualTo(a).UsingPropertiesComparer());", "[Store.Mark<Store.Held>] struct Deal { public int N; }", Generic),
    };

    /// <summary>추적에 나오지 않거나 읽히지 않는 것. 골라지면 쓰지 않아야 하고, 골라져야 하는지는 여기서 정하지 않는다.</summary>
    static readonly Dictionary<string, Row> Untraced = new(StringComparer.Ordinal)
    {
        ["failed assertion of MSTest in a marked helper"] = Helping("MSTest", "Checks.Same(2 * x, Numbers.Twice(x));", "static class Checks { [Store.Own] " + Same + " }"),
        ["failed assertion of xUnit in a marked helper"] = Helping("xUnit", "Checks.Same(2 * x, Numbers.Twice(x));", "static class Checks { [Store.Own] public static void Same(int a, int b) { Assert.Equal(a, b); } }"),
        ["nothing thrown by a marked helper in TUnit"] = Helping("TUnit", "await Assert.That(() => Checks.Same(2 * x, Numbers.Twice(x))).ThrowsNothing();", "static class Checks { [Store.Own] " + Thrown + " }"),
        ["text of an error of a helper in a class in a marked class"] = Helping("MSTest", Caught.Replace("Checks.", "Outer.Checks.", StringComparison.Ordinal), "[Store.Own] static class Outer { public static class Checks { " + Same + " } }"),
        ["text of an error of a helper in a class with a marked base"] = Helping("MSTest", Caught.Replace("Checks.Same", "new Checks().Same", StringComparison.Ordinal), "[Store.Own] class Common; sealed class Checks : Common { public void Same(int a, int b) { Assert.AreEqual(a, b); } }"),
        ["text of an error of a helper beside a marked one"] = Helping("MSTest", Caught, "static class Checks { " + Same + " [Store.Own] public static void Other() { } }"),
        ["text of an error of a helper with a marked parameter"] = Helping("MSTest", Caught, "static class Checks { public static void Same([Store.Own] int a, int b) { Assert.AreEqual(a, b); } }"),
        ["text of an error of a helper with a marked return value"] = Helping("MSTest", Caught, "static class Checks { [return: Store.Own] public static int Same(int a, int b) { Assert.AreEqual(a, b); return a; } }"),
        ["text of an error of a helper with a marked type parameter"] = Helping("MSTest", Caught, "static class Checks { public static void Same<[Store.Own] T>(T a, T b) { Assert.AreEqual(a, b); } }"),
        ["text of an error of a marked property"] = Helping("MSTest", "try { _ = new Checks { A = 2 * x, B = Numbers.Twice(x) }.IsSame; } catch (Exception error) { throw new InvalidOperationException(error.ToString()); }", "sealed class Checks { public int A; public int B; [Store.Own] public bool IsSame { get { Assert.AreEqual(A, B); return true; } } }"),
        ["text of an error of an async helper beside a marked parameter"] = Helping("MSTest", Awaited, "static class Checks { public static async Task Other([Store.Own] int d) { await Task.Yield(); } public static async Task Run(int a, int b) { await Task.Yield(); Assert.AreEqual(a, b); } }"),
        ["marked struct that NUnit compares"] = Helping("NUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.That(b, Is.EqualTo(a));", "[Store.Own] struct Deal { public int N; }"),
        ["marked property of objects that NUnit compares by their properties"] = Helping("NUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.That(b, Is.EqualTo(a).UsingPropertiesComparer());", "class Deal { [Store.Own] public int N { get; set; } }"),
        ["marked property of objects of xUnit"] = Helping("xUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.Equal(a, b);", "class Deal { [Store.Own] public int N { get; set; } }"),
        ["marked struct of equivalent objects of xUnit"] = Helping("xUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.Equivalent(a, b);", "[Store.Own] struct Deal { public int N; }"),
        ["marked property of equivalent objects of TUnit"] = Helping("TUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; await Assert.That(b).IsEquivalentTo(a);", "class Deal { [Store.Own] public int N { get; set; } }"),
        ["marked property of equivalent objects of MSTest"] = Helping("MSTest", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.AreEquivalent(a, b);", "class Deal { [Store.Own] public int N { get; set; } }"),
        // 특성의 인자에 적은 형식은 싣지 않는다.
        ["property with a type in its mark of equivalent objects of xUnit"] = Helping("xUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.Equivalent(a, b);", "class Deal { [Store.Mark(typeof(Store.Held))] public int N { get; set; } }", Naming),
        ["class with a type in its mark that xUnit compares"] = Helping("xUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.Equal(a, b);", "[Store.Mark(typeof(Store.Held))] class Deal { public int N { get; set; } }", Naming),
        ["struct with a type in its mark that NUnit compares by its properties"] = Helping("NUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.That(b, Is.EqualTo(a).UsingPropertiesComparer());", "[Store.Mark(typeof(Store.Held))] struct Deal { public int N; }", Naming),
    };

    /// <summary>특성이 붙은 흔한 도우미. 시작 코드가 있는 패키지를 쓰는 앱에서도 지금처럼 골라져야 한다.</summary>
    static readonly Dictionary<string, Row> Helped = new(StringComparer.Ordinal)
    {
        ["helper with marks of .NET"] = Helping("MSTest", Caught, "[System.Diagnostics.DebuggerNonUserCode] static class Checks { [System.Diagnostics.DebuggerStepThrough] " + Same + " }"),
        ["helper with a mark that keeps nothing"] = Helping("MSTest", Caught, "[Store.Own(\"checks\")] static class Checks { [Store.Own(\"same\")] " + Same + " }", " [AttributeUsage(AttributeTargets.All)] public sealed class OwnAttribute(string name) : Attribute { public string Name => name; }"),
        ["helper of NUnit with a mark that keeps nothing"] = Helping("NUnit", "Checks.Same(2 * x, Numbers.Twice(x));", "static class Checks { [Store.Own] public static void Same(int a, int b) { Assert.That(b, Is.EqualTo(a)); } }", " [AttributeUsage(AttributeTargets.All)] public sealed class OwnAttribute : Attribute;"),
        ["property with a mark that keeps nothing of equivalent objects of xUnit"] = Helping("xUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.Equivalent(a, b);", "class Deal { [Store.Own] public int N { get; set; } }", " [AttributeUsage(AttributeTargets.All)] public sealed class OwnAttribute : Attribute;"),
        ["struct with a mark that keeps nothing that NUnit compares by its properties"] = Helping("NUnit", "var a = new Deal { N = 2 * x }; var b = new Deal { N = Numbers.Twice(x) }; Assert.That(b, Is.EqualTo(a).UsingPropertiesComparer());", "[Store.Own] struct Deal { public int N; }", " [AttributeUsage(AttributeTargets.All)] public sealed class OwnAttribute : Attribute;"),
    };

    /// <summary>제품의 코드를 먼저 하나 부르는 짝.</summary>
    static Row After(Row row)
    {
        const string drawn = "var x = d.Draw(Gen.Int(0, 100));";
        Assert.Contains(drawn, row.Code);
        return row with { Code = row.Code.Replace(drawn, drawn + " _ = Store.Used.One(x);", StringComparison.Ordinal), Product = row.Product + " public static class Used { public static int One(int x) => x; }" };
    }

    /// <summary>그 줄들과, 제품이 있으면 그것을 먼저 부르는 짝들.</summary>
    static IEnumerable<KeyValuePair<string, Row>> Both(IEnumerable<KeyValuePair<string, Row>> rows) =>
        rows.SelectMany(static one => one.Value.Product.StartsWith("namespace Store;", StringComparison.Ordinal) ? [one, KeyValuePair.Create(one.Key + ", after the product", After(one.Value))] : new[] { one });

    /// <summary>같은 앱에 그런 필드가 있지만 아무도 읽지 않는 것.</summary>
    static readonly Dictionary<string, Row> Unasked = new(StringComparer.Ordinal)
    {
        ["object that is not null"] = Reading("MSTest", "Assert.IsNotNull(new Store.Own());", Case + Owned),
        ["object that is itself"] = Reading("MSTest", "var o = new Store.Own(); Assert.AreSame(o, o); Assert.AreEqual(o, o);", Case + Owned),
        ["objects of NUnit"] = Reading("NUnit", "var o = new Store.Own(); Assert.That(o, Is.EqualTo(o));", Case + Owned),
        ["static field of an equivalent object"] = Compared("MSTest", Case + " public class Own { public static Case? In; }"),
        ["method of an equivalent object"] = Compared("xUnit", Case + " public class Own { public Case? Find() => null; }"),
        ["struct with a class with such a field"] = Reading("MSTest", "Assert.AreEqual(new Store.Own(), new Store.Own());", Case + " public class Mid { public Case? In; } public struct Own { public Mid? In; public int N; }"),
    };

    /// <summary>시작 코드가 아예 없는 패키지의 같은 모양. 흔한 것은 이쪽이다.</summary>
    static Row Unstarted(Row row) => row with { Package = row.Package[..row.Package.IndexOf(" static class Start ", StringComparison.Ordinal)] };

    // ---- 폴더의 배치와, C#으로는 쓸 수 없는 것 ----

    /// <summary>제품은 옛 패키지로 빌드했고 폴더에는 새 패키지가 있다. 새 것에서는 부르던 메서드가 기반 클래스로 올라갔고, 같은 이름의 다른 메서드만 그 자리에 남았다. .NET은 기반 클래스의 것을 부른다. 제품의 생성자는 틀린 코드에서도 비워지지 않는다.</summary>
    static App Moved(string line = "WRITE")
    {
        var app = new App();
        var old = Compile("Acme.Tools", "namespace Acme; public class Files { public void Keep(int x) { } public void Keep(string x) { } }", []);
        app.AddProduct("Store", "namespace Store; public sealed class Shelf { public Shelf(int x) => new Acme.Files().Keep(x); }", old);
        app.AddProduct("Shop", Shop);
        app.AddPackage("Acme.Tools", "namespace Acme; public class Common { public void Keep(int x) { WRITE } } public class Files : Common { public void Keep(string x) { } }".Replace("WRITE", line, StringComparison.Ordinal));
        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "_ = new Store.Shelf(x);"));
        return app;
    }

    /// <summary>패키지가 운영체제마다 다른 어셈블리를 싣는다. 출력 폴더에 바로 놓이는 것은 어느 운영체제의 것도 아니고, 실행할 때는 deps.json이 가리키는 runtimes 폴더의 것이 불린다.</summary>
    static App PerSystem(string line = "WRITE") => Placed(NotHere, ("win", line), ("unix", line));

    /// <summary>이 운영체제의 것이 아니라고 말하는 줄. 패키지가 출력 폴더에 바로 놓는 어셈블리는 보통 이렇다.</summary>
    const string NotHere = "throw new PlatformNotSupportedException();";

    /// <summary>패키지의 어셈블리 하나가 여러 곳에 있다. <paramref name="plain"/>은 출력 폴더에 바로 놓인 것이 하는 일이고, <paramref name="apart"/>는 runtimes 폴더의 이름과 거기 놓인 것이 하는 일이다. .NET은 이 컴퓨터에 가장 가까운 이름의 것을 싣고, 맞는 이름이 없으면 바로 놓인 것을 싣는다.</summary>
    static App Placed(string plain, params (string System, string Line)[] apart)
    {
        static byte[] Doing(string line) => Compile("Acme.Tools", "namespace Acme; public static class Files { public static void Keep(int x) { " + line + " } }", []);
        var app = new App();
        app.AddPackage("Acme.Tools", Doing(plain));
        app.AddProduct("Shop", Shop);
        app.AddProduct("Store", "namespace Store; public sealed class Shelf { public Shelf(int x) => Acme.Files.Keep(x); }");
        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "try { _ = new Store.Shelf(x); } catch (PlatformNotSupportedException) { }"));
        foreach (var (system, line) in apart) app.Put(Apart(system), Doing(line));
        app.Describe([.. apart.Select(static one => Apart(one.System))]);
        return app;
    }

    static string Apart(string system) => $"runtimes/{system}/lib/net11.0/Acme.Tools.dll";

    /// <summary>이 컴퓨터의 이름(win-x64). 운영체제의 이름(win)보다 가깝다.</summary>
    static string Closest => System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier;

    /// <summary>이 컴퓨터에 맞지 않는 이름.</summary>
    static string Foreign => OperatingSystem.IsWindows() ? "unix" : "win";

    /// <summary>파일의 목록(deps.json)이 쓰다 만 것처럼 깨졌다. 어느 어셈블리가 실리는지 알 수 없다.</summary>
    static App WithBrokenList()
    {
        var app = PerSystem();
        app.Put(App.List, app.Read(App.List)[..^40]);
        return app;
    }

    /// <summary>파일의 목록에 적힌 어셈블리가 폴더에 없다.</summary>
    static App WithMissingAssembly()
    {
        var app = PerSystem();
        foreach (var system in (string[])["win", "unix"]) app.Remove(Apart(system));
        return app;
    }

    /// <summary>파일의 목록 없이 runtimes 폴더만 있다. .NET은 폴더에 바로 놓인 것을 싣는다.</summary>
    static App WithoutList()
    {
        var app = Placed(Harmless, ("win", "WRITE"), ("unix", "WRITE"));
        app.Remove(App.List);
        return app;
    }

    /// <summary>한 운영체제만을 위해 빌드한 앱(RuntimeIdentifier를 정한 프로젝트). 맞는 어셈블리가 출력 폴더에 바로 놓이고, 목록에는 패키지 안의 자리(runtimes 폴더)가 그대로 적힌다.</summary>
    static App ForOneSystem(string line)
    {
        var app = Placed(line);
        app.Describe([], Closest);
        return app;
    }

    /// <summary>운영체제마다 다른 것이 네이티브 파일뿐이다. 관리되는 어셈블리는 하나다.</summary>
    static App WithNativeFiles(string line)
    {
        var app = Placed(line);
        string[] files = [$"runtimes/{Closest}/native/acme.dll", $"runtimes/{Foreign}-x64/native/acme.dll"];
        foreach (var file in files) app.Put(file, [0x7F, 0x45, 0x4C, 0x46]);
        app.Describe(files);
        return app;
    }

    /// <summary>제품이 아니라 다른 패키지의 클래스에 구조체가 정적 필드로 있다.</summary>
    static App KeptInPackage(string line = "WRITE")
    {
        var app = new App();
        var other = Compile("Acme.Shapes", Starting.Replace("WRITE", line, StringComparison.Ordinal), []);
        app.AddProduct("Shop", Shop);
        app.AddPackage("Acme.Shapes", other);
        app.AddPackage("Acme.Tools", Compile("Acme.Tools", "namespace Acme; public static class Shelf { public static Piece Kept; public static int Look() => 1; }", [other]));
        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Assert.AreEqual(1, Acme.Shelf.Look());"));
        return app;
    }

    /// <summary>정적 필드의 구조체가 새 패키지에서는 다른 어셈블리로 옮겨졌다. 모듈 초기화는 옮겨 간 곳에 있다.</summary>
    static App KeptAfterMove(string line = "WRITE")
    {
        var app = new App();
        var old = Compile("Acme.Tools", "namespace Acme; public struct Piece { public int Size; }", []);
        var moved = Compile("Acme.Shapes", Starting.Replace("WRITE", line, StringComparison.Ordinal), []);
        app.AddProduct("Store", "namespace Store; public static class Shelf { public static Acme.Piece Kept; public static int Look() => 1; }", old);
        app.AddProduct("Shop", Shop);
        app.AddPackage("Acme.Shapes", moved);
        app.AddPackage("Acme.Tools", Compile("Acme.Tools", "[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(Acme.Piece))]", [moved]));
        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Assert.IsTrue(Store.Shelf.Look() >= 0);"));
        return app;
    }

    /// <summary>정적 필드의 구조체가 사용자의 다른 프로젝트에 있다. 거기 쓴 모듈 초기화는 틀린 코드에서 비워지지만 원래 코드에서는 돈다.</summary>
    static App KeptOfSecondProduct(string line = "WRITE")
    {
        var app = new App();
        app.AddProduct("Shop", Shop);
        app.AddProduct("Models", Starting.Replace("WRITE", line, StringComparison.Ordinal));
        app.AddProduct("Store", "namespace Store; public static class Shelf { public static Acme.Piece Kept; public static int Look() => 1; }");
        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Assert.IsTrue(Store.Shelf.Look() >= 0);"));
        return app;
    }

    /// <summary>제품은 옛 패키지로 빌드했고, 새 패키지는 그 형식을 다른 어셈블리로 옮기고 넘기는 표시만 남겼다.</summary>
    static App Forwarded()
    {
        var app = new App();
        var old = Compile("Acme.Tools", "namespace Acme; public static class Files { public static void Keep(int x) { } }", []);
        var moved = Compile("Acme.Core", "namespace Acme; public static class Files { public static void Keep(int x) { WRITE } }", []);
        app.AddProduct("Store", "namespace Store; public static class Shelf { public static void Keep(int x) => Acme.Files.Keep(x); }", old);
        app.AddProduct("Shop", Shop);
        app.AddPackage("Acme.Core", moved);
        app.AddPackage("Acme.Tools", Compile("Acme.Tools", "[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(Acme.Files))]", [moved]));
        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Store.Shelf.Keep(x);"));
        return app;
    }

    /// <summary>
    /// 부르는 토큰이 깨진 메서드가 든 패키지. 앞선 테스트 어셈블리에서 따라가다 예외로 멈춘 자리를 뒤의 테스트 어셈블리가 다시 지난다. 멈춘 자리 뒤에는 파일을 쓰는 메서드가 있다.
    /// </summary>
    static App Broken()
    {
        var app = new App();
        var image = Compile("Acme.Tools", "namespace Acme; public static class Files { public static void Keep(int x) { try { Break(); } catch (Exception) { } Write(); } static void Break() => Nothing(); static void Nothing() { } static void Write() { WRITE } }", []);
        using (var pe = new PEReader(new MemoryStream(image)))
        {
            var reader = pe.GetMetadataReader();
            var method = reader.MethodDefinitions.Select(reader.GetMethodDefinition).Single(one => reader.StringComparer.Equals(one.Name, "Break"));
            var headers = pe.PEHeaders;
            var section = headers.SectionHeaders[headers.GetContainingSectionIndex(method.RelativeVirtualAddress)];
            // 짧은 머리말 1바이트, call 1바이트, 토큰 4바이트
            image.AsSpan(method.RelativeVirtualAddress - section.VirtualAddress + section.PointerToRawData + 2, 4).Fill(0xFF);
        }

        app.AddProduct("Shop", Shop);
        app.AddPackage("Acme.Tools", image);
        var body = TestApps.Body(TestFramework.MSTest, "Acme.Files.Keep(x);");
        app.AddTests(TestFramework.MSTest, body, name: "Aaa.Tests");
        app.AddTests(TestFramework.MSTest, body);
        return app;
    }

    /// <summary>손으로 쓴 IL로 만든 패키지. <paramref name="keep"/>가 본문을 쓴다.</summary>
    static App Handwritten(Action<MetadataBuilder, TypeReferenceHandle, InstructionEncoder> keep, Action<MetadataBuilder, MethodBodyStreamEncoder>? more = null)
    {
        var app = new App();
        MetadataBuilder metadata = new();
        BlobHandle Blob(byte[] bytes) => metadata.GetOrAddBlob(bytes);
        metadata.AddModule(0, metadata.GetOrAddString("Acme.Tools.dll"), metadata.GetOrAddGuid(new("6b0f1ad8-24c8-4c33-8a0e-1f5a3c1d2e01")), default, default);
        metadata.AddAssembly(metadata.GetOrAddString("Acme.Tools"), new(0, 0, 0, 0), default, default, 0, AssemblyHashAlgorithm.None);
        var library = metadata.AddAssemblyReference(metadata.GetOrAddString("System.Runtime"), new(11, 0, 0, 0), default, Blob([0xB0, 0x3F, 0x5F, 0x7F, 0x11, 0xD5, 0x0A, 0x3A]), default, default);
        var thing = metadata.AddTypeReference(library, metadata.GetOrAddString("System"), metadata.GetOrAddString("Object"));
        var file = metadata.AddTypeReference(library, metadata.GetOrAddString("System.IO"), metadata.GetOrAddString("File"));
        MethodBodyStreamEncoder bodies = new(new BlobBuilder());
        InstructionEncoder code = new(new BlobBuilder());
        keep(metadata, file, code);
        code.OpCode(ILOpCode.Ret);
        var method = metadata.AddMethodDefinition(MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, MethodImplAttributes.IL, metadata.GetOrAddString("Keep"), Blob([0x00, 0x01, 0x01, 0x08]), bodies.AddMethodBody(code), default);
        more?.Invoke(metadata, bodies);
        metadata.AddTypeDefinition(default, default, metadata.GetOrAddString("<Module>"), default, MetadataTokens.FieldDefinitionHandle(1), method);
        metadata.AddTypeDefinition(TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, metadata.GetOrAddString("Acme"), metadata.GetOrAddString("Files"), thing, MetadataTokens.FieldDefinitionHandle(1), method);
        var image = new BlobBuilder();
        new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new(metadata), bodies.Builder).Serialize(image);
        app.AddPackage("Acme.Tools", image.ToArray());
        app.AddProduct("Shop", Shop);
        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Acme.Files.Keep(x);"));
        return app;
    }

    /// <summary>부르는 형식을 이름(TypeRef)이 아니라 "class 이름"이라는 서명(TypeSpec)으로 적었다. ilasm에서 <c>class</c>를 붙이면 이렇게 된다.</summary>
    static App NamedByClass() => Handwritten(static (metadata, file, code) =>
    {
        BlobBuilder named = new();
        named.WriteByte(0x12); // class
        named.WriteCompressedInteger(CodedIndex.TypeDefOrRefOrSpec(file));
        byte[] taken = [0x00, 0x02, 0x01, 0x0E, 0x0E]; // void (string, string)
        code.LoadString(metadata.GetOrAddUserString("made.txt"));
        code.LoadString(metadata.GetOrAddUserString(""));
        code.Call(metadata.AddMemberReference(metadata.AddTypeSpecification(metadata.GetOrAddBlob(named)), metadata.GetOrAddString("WriteAllText"), metadata.GetOrAddBlob(taken)));
    });

    /// <summary>네이티브를 부르는 메서드에 IL 본문도 있다. 어느 쪽이 불리는가.</summary>
    static App NativeWithBody() => Handwritten(static (metadata, _, code) =>
    {
        code.LoadString(metadata.GetOrAddUserString("Shop.dll"));
        code.LoadString(metadata.GetOrAddUserString("made.txt"));
        code.LoadConstantI4(0);
        code.Call(MetadataTokens.MethodDefinitionHandle(2));
        code.OpCode(ILOpCode.Pop);
    }, static (metadata, bodies) =>
    {
        InstructionEncoder code = new(new BlobBuilder());
        code.LoadConstantI4(0);
        code.OpCode(ILOpCode.Ret);
        byte[] taken = [0x00, 0x03, 0x08, 0x0E, 0x0E, 0x08]; // int (string, string, int)
        var copy = metadata.AddMethodDefinition(MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig | MethodAttributes.PinvokeImpl, MethodImplAttributes.PreserveSig, metadata.GetOrAddString("Copy"), metadata.GetOrAddBlob(taken), bodies.AddMethodBody(code), default);
        var (library, name, letters) = OperatingSystem.IsWindows() ? ("kernel32.dll", "CopyFileW", MethodImportAttributes.CharSetUnicode) : ("libc", "symlink", MethodImportAttributes.CharSetAnsi);
        metadata.AddMethodImport(copy, letters | MethodImportAttributes.ExactSpelling | MethodImportAttributes.CallingConventionWinApi, metadata.GetOrAddString(name), metadata.AddModuleReference(metadata.GetOrAddString(library)));
    });

    /// <summary>
    /// 뛰어넘는 자리에 아무도 돌리지 않는 바이트가 있다. 처음부터 차례로 읽으면 그 바이트가 switch로 보여, 뒤의 부름이 모두 그 갈림의 자리로 보인다.
    /// </summary>
    static App JumpedOver() => Handwritten(static (metadata, file, code) =>
    {
        byte[] taken = [0x00, 0x02, 0x01, 0x0E, 0x0E]; // void (string, string)
        InstructionEncoder kept = new(new BlobBuilder());
        kept.LoadString(metadata.GetOrAddUserString("made.txt"));
        kept.LoadString(metadata.GetOrAddUserString(""));
        kept.Call(metadata.AddMemberReference(file, metadata.GetOrAddString("WriteAllText"), metadata.GetOrAddBlob(taken)));
        while (kept.Offset % 4 != 0) kept.OpCode(ILOpCode.Nop);
        byte[] over = [0x2B, 0x05, 0x45]; // br.s 5, switch
        code.CodeBuilder.WriteBytes(over);
        code.CodeBuilder.WriteInt32(kept.Offset / 4);
        kept.CodeBuilder.WriteContentTo(code.CodeBuilder);
    });

    /// <summary>제품의 클래스 이름이 엔진의 스위치와 같다. C#으로는 쓸 수 없는 이름이라 어셈블리에서 글자만 바꾼다. 이름이 같아도 엔진이 넣은 것이 아니다.</summary>
    static App NamedLikeTheSwitch()
    {
        const string Own = "ProofmarkSwitch_1";
        Assert.AreEqual(ResultFormat.SwitchType.Length, Own.Length);
        var image = Compile("Store", "namespace Store { public sealed class Shelf { public Shelf() => Mode = OWN.Mode; public int Mode { get; } } } static class OWN { public static int Mode; static OWN() { WRITE } }".Replace("OWN", Own, StringComparison.Ordinal), []);
        Encoding.UTF8.GetBytes(ResultFormat.SwitchType).CopyTo(image.AsSpan(image.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Own))));
        var app = new App();
        app.AddProduct("Shop", Shop);
        app.AddProduct("Store", image);
        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "_ = new Store.Shelf();"));
        return app;
    }

    /// <summary>Release 빌드에는 Debug 빌드가 생성자마다 넣는 nop이 없다.</summary>
    static App InRelease(string beside)
    {
        var app = new App();
        app.AddProduct("Shop", Shop);
        app.AddTests(TestFramework.TUnit, TestApps.AsyncBody(TestFramework.TUnit, Checked) + "\n" + beside, change: static made => made.WithOptions(made.Options.WithOptimizationLevel(OptimizationLevel.Release)));
        return app;
    }

    /// <summary>도구가 만든 것이라는 표시. 이것이 붙은 메서드는 틀린 코드에서도 비워지지 않는다.</summary>
    const string Tool = "[System.CodeDom.Compiler.GeneratedCode(\"tool\", \"1.0\")] ";

    /// <summary>두 번째 제품 어셈블리의 모듈 초기화. 첫 제품은 그 어셈블리의 클래스를 서명에만 적었다.</summary>
    static App SecondProduct(string mark, string line = "WRITE")
    {
        var app = new App();
        app.AddProduct("Shop", Shop);
        app.AddProduct("Models", "namespace Models; public sealed class Report { public string Title => \"\"; } " + mark + "static class Start { [System.Runtime.CompilerServices.ModuleInitializer] internal static void Run() { WRITE } }".Replace("WRITE", line, StringComparison.Ordinal));
        app.AddProduct("Store", "namespace Store; public static class Reports { public static Models.Report? Find(int id) => null; }");
        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Assert.IsNull(Store.Reports.Find(x));"));
        return app;
    }

    /// <summary>포인터, 함수 포인터, fixed가 모양으로 찾는 메서드.</summary>
    static App Pointers(string members)
    {
        var app = new App();
        app.AddProduct("Shop", Shop);
        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Make();", members) + "\npublic sealed class Pinned { readonly int[] kept = [1]; public ref int GetPinnableReference() { WRITE return ref kept[0]; } }");
        return app;
    }

    /// <summary>부르는 자리를 바꿔치기하는 인터셉터. 소스에는 아무것도 안 하는 메서드의 이름뿐이다.</summary>
    static App Intercepted()
    {
        var app = new App();
        app.AddProduct("Shop", Shop);
        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Helper.Look(x);") + "\npublic static class Helper { public static void Look(int x) { } }", change: static compilation =>
        {
            var tree = compilation.SyntaxTrees.Single(static one => one.FilePath == "/repo/tests/Props.cs");
            var call = tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>().Single(static one => one.Expression.ToString() == "Helper.Look");
#pragma warning disable RSEXPERIMENTAL002 // 인터셉터의 자리를 찾는 API는 실험 단계다.
            var where = compilation.GetSemanticModel(tree).GetInterceptableLocation(call)!.GetInterceptsLocationAttributeSyntax();
#pragma warning restore RSEXPERIMENTAL002
            return compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(Filled($$"""
                namespace System.Runtime.CompilerServices
                {
                    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)] file sealed class InterceptsLocationAttribute(int version, string data) : Attribute { public string Data => version + data; }
                }

                namespace {{Sample.InterceptorsNamespace}}
                {
                    static class Swapped { {{where}} internal static void Look(int x) { WRITE } }
                }
                """).Insert(0, "using System;\n"), (CSharpParseOptions)tree.Options, "/repo/tests/Swapped.cs"));
        });
        return app;
    }

    static readonly Dictionary<string, Func<App>> Layouts = new(StringComparer.Ordinal)
    {
        ["method that a newer package moved to a base class"] = static () => Moved(),
        ["package with an assembly for each system"] = static () => PerSystem(),
        ["package with an assembly for this processor"] = static () => Placed(NotHere, (Closest, "WRITE"), ("win", Harmless), ("linux", Harmless), ("osx", Harmless), ("unix", Harmless)),
        ["package with an assembly for a foreign system only"] = static () => Placed("WRITE", (Foreign, Harmless)),
        // 새 프로세스에서 property만 부르는 쪽은 폴더에 바로 놓인 것을 읽는다. 그 둘이 다르면 하나라도 쓰는 것은 고르지 않는다.
        ["package that writes in the plain assembly"] = static () => Placed("WRITE", ("win", Harmless), ("unix", Harmless)),
        ["package with an assembly for each system and a broken list"] = WithBrokenList,
        ["package with an assembly for each system that is missing"] = WithMissingAssembly,
        ["app for one system"] = static () => ForOneSystem("WRITE"),
        ["package with native files for each system"] = static () => WithNativeFiles("WRITE"),
        ["struct in a field of a class in a package"] = static () => KeptInPackage(),
        ["struct in a field that moved to another assembly"] = static () => KeptAfterMove(),
        ["struct of a second product in a field"] = static () => KeptOfSecondProduct(),
        ["package that forwards its type"] = Forwarded,
        ["package with a broken method"] = Broken,
        ["package that names a class by its signature"] = NamedByClass,
        ["package with a native method that has a body"] = NativeWithBody,
        ["registered source with two constructors in a release build"] = static () => InRelease("static class Start { [ModuleInitializer] internal static void Run() => SourceRegistrar.RegisterProperty(new Source(1)); }\n" + SourceOf("public Source() { WRITE } public Source(int one) : this() { }")),
        ["start that a tool wrote in a second product"] = static () => SecondProduct(Tool),
        ["function pointer"] = static () => Pointers("static unsafe void Make() { delegate*<string, string, void> made = &System.IO.File.WriteAllText; made(\"made.txt\", \"\"); }"),
        ["function pointer to an own method"] = static () => Pointers("static unsafe void Make() { delegate*<void> made = &Write; made(); } static void Write() { WRITE }"),
        ["native function pointer"] = static () => Pointers("static unsafe void Make() => ((delegate* unmanaged<int, void>)System.Runtime.InteropServices.NativeLibrary.GetMainProgramHandle())(1);"),
        ["pinned by shape"] = static () => Pointers("static unsafe void Make() { fixed (int* made = new Pinned()) { } }"),
        ["cast without a check"] = static () => Pointers("static void Make() => Unsafe.As<IDisposable>(new Loud()).Dispose(); sealed class Loud : IDisposable { public void Dispose() { WRITE } }"),
        ["interceptor"] = Intercepted,
        ["class with the name of the engine's switch"] = NamedLikeTheSwitch,
    };

    /// <summary>같은 배치에서 파일을 쓰는 줄만 계산하는 줄로 바꾼 것.</summary>
    static readonly Dictionary<string, Func<App>> QuietLayouts = new(StringComparer.Ordinal)
    {
        ["method that a newer package moved to a base class"] = static () => Moved(Harmless),
        ["package with an assembly for each system"] = static () => PerSystem(Harmless),
        ["app for one system"] = static () => ForOneSystem(Harmless),
        ["package with native files for each system"] = static () => WithNativeFiles(Harmless),
        ["struct in a field of a class in a package"] = static () => KeptInPackage(Harmless),
        ["struct in a field that moved to another assembly"] = static () => KeptAfterMove(Harmless),
        ["struct of a second product in a field"] = static () => KeptOfSecondProduct(Harmless),
        ["start that a tool wrote in a second product"] = static () => SecondProduct(Tool, Harmless),
    };

    /// <summary>파일을 쓰는 어셈블리가 앱에 있지만 이 컴퓨터에서는 실리지 않는 것. 지금처럼 골라져야 한다.</summary>
    static readonly Dictionary<string, Func<App>> Unloaded = new(StringComparer.Ordinal)
    {
        ["package that writes in the assembly for a foreign system"] = static () => Placed(Harmless, (Foreign, "WRITE")),
        ["package that writes in the assemblies apart without a list"] = WithoutList,
        ["package that writes in the assemblies for farther systems"] = static () => Placed(NotHere, (Closest, Harmless), ("win", "WRITE"), ("linux", "WRITE"), ("osx", "WRITE"), ("unix", "WRITE")),
    };

    // ---- 다른 언어 ----

    /// <summary>시험 틀의 컴파일러가 모르는 언어로 쓴 제품: Visual Basic, F#, C#의 새 문법. SDK에 든 컴파일러를 부른다.</summary>
    static readonly Dictionary<string, (string File, string Source, string Body)> Languages = new(StringComparer.Ordinal)
    {
        ["Visual Basic event handler"] = ("Store.vb", """
            Namespace Global.Store
                Public Class Bell
                    Public Event Rang()
                    Public Sub Ring()
                        RaiseEvent Rang()
                    End Sub
                End Class

                Public Class House
                    Private WithEvents door As Bell

                    Public Sub New()
                        door = New Bell()
                    End Sub

                    Public Sub Visit()
                        door.Ring()
                    End Sub

                    Private Sub OnRang() Handles door.Rang
                        System.IO.File.WriteAllText("made.txt", "")
                    End Sub
                End Class
            End Namespace
            """, "new Store.House().Visit();"),
        ["Visual Basic late binding"] = ("Store.vb", """
            Option Strict Off
            Namespace Global.Store
                Public Class Keeper
                    Public Sub Keep()
                        System.IO.File.WriteAllText("made.txt", "")
                    End Sub
                End Class

                Public Module Shelf
                    Public Sub Look()
                        Dim made As Object = New Keeper()
                        made.Keep()
                    End Sub
                End Module
            End Namespace
            """, "Store.Shelf.Look();"),
        ["Visual Basic file statement"] = ("Store.vb", """
            Namespace Global.Store
                Public Module Shelf
                    Public Sub Look()
                        Microsoft.VisualBasic.FileSystem.Kill("made.txt")
                    End Sub
                End Module
            End Namespace
            """, "Store.Shelf.Look();"),
        ["F# object expression"] = ("Store.fs", """
            namespace Store
            type IMaker =
                abstract Make: unit -> unit
            module Shelf =
                let private maker = { new IMaker with member _.Make() = System.IO.File.WriteAllText("made.txt", "") }
                let look () = maker.Make()
            """, "Store.Shelf.look();"),
        ["F# closure"] = ("Store.fs", """
            namespace Store
            module Shelf =
                let private keep a = fun b -> System.IO.File.WriteAllText("made.txt", string (a + b))
                let private kept = keep 1
                let look x = kept x
            """, "Store.Shelf.look(x);"),
        ["F# start of a file"] = ("Store.fs", """
            module Store.Shelf
            do System.IO.File.WriteAllText("made.txt", "")
            let mutable count = System.Environment.ProcessorCount
            """, "_ = Store.Shelf.count;"),
        ["C# comparer of a collection expression"] = ("Store.cs", """
            namespace Store;
            using System.Collections.Generic;
            sealed class Same : IEqualityComparer<int> { public bool Equals(int a, int b) => a == b; public int GetHashCode(int x) { System.IO.File.WriteAllText("made.txt", ""); return x; } }
            public static class Shelf { public static void Look() { HashSet<int> made = [with(new Same()), 1, 2]; } }
            """, "Store.Shelf.Look();"),
        ["C# constructor of a collection expression"] = ("Store.cs", """
            namespace Store;
            using System.Collections.Generic;
            sealed class Sized : List<int> { public Sized() { } public Sized(int size) { System.IO.File.WriteAllText("made.txt", ""); } }
            public static class Shelf { public static void Look() { Sized made = [with(3), 1]; } }
            """, "Store.Shelf.Look();"),
        ["C# union"] = ("Store.cs", """
            namespace Store;
            public sealed class Loud { public override string ToString() { System.IO.File.WriteAllText("made.txt", ""); return ""; } }
            public union Sound(int, Loud);
            public static class Shelf { public static void Look() { Sound made = new Loud(); _ = made.Value?.ToString(); } }
            """, "Store.Shelf.Look();"),
        ["C# await without a state machine"] = ("Store.cs", """
            namespace Store;
            using System;
            using System.Runtime.CompilerServices;
            using System.Threading.Tasks;
            sealed class Slow { public Waiter GetAwaiter() => new(); }
            sealed class Waiter : INotifyCompletion { public bool IsCompleted => false; public void OnCompleted(Action next) { System.IO.File.WriteAllText("made.txt", ""); next(); } public void GetResult() { } }
            public static class Shelf { public static async Task Look() => await new Slow(); }
            """, "Store.Shelf.Look().GetAwaiter().GetResult();"),
    };

    static App InLanguage(string name)
    {
        var (file, source, body) = Languages[name];
        var app = new App();
        app.AddProduct("Shop", Shop);
        var sdk = Directory.EnumerateDirectories(Path.Combine(Path.GetDirectoryName(Dotnet)!, "sdk"), Environment.Version.Major + ".*").Order(StringComparer.Ordinal).Last();
        var pack = Directory.EnumerateDirectories(Path.Combine(Path.GetDirectoryName(Dotnet)!, "packs", "Microsoft.NETCore.App.Ref"), Environment.Version.Major + ".*").Order(StringComparer.Ordinal).Last();
        List<string> references = [.. Directory.EnumerateFiles(Path.Combine(pack, "ref", $"net{Environment.Version.Major}.0"), "*.dll")];
        var work = Directory.CreateTempSubdirectory("proofmark-attack-");
        try
        {
            File.WriteAllText(Path.Combine(work.FullName, file), source);
            var fsharp = Path.Combine(sdk, "FSharp", "FSharp.Core.dll");
            string[] arguments = Path.GetExtension(file) switch
            {
                ".vb" => [Path.Combine(sdk, "Roslyn", "bincore", "vbc.dll"), "-nologo", "-noconfig", "-nostdlib", "-target:library", "-define:_MYTYPE=\"Empty\"", "-out:Store.dll", "-vbruntime:" + references.Single(static one => Path.GetFileName(one) == "Microsoft.VisualBasic.Core.dll")],
                ".cs" => [Path.Combine(sdk, "Roslyn", "bincore", "csc.dll"), "-nologo", "-noconfig", "-nostdlib", "-target:library", "-out:Store.dll", "-langversion:preview", "-nullable:enable", "-features:runtime-async=on"],
                _ => [Path.Combine(sdk, "FSharp", "fsc.dll"), "--nologo", "--noframework", "--targetprofile:netcore", "--target:library", "-o:Store.dll", "-r:" + fsharp],
            };
            var (exit, text) = Start(work.FullName, [.. arguments, .. references.Select(static one => "-r:" + one), file]);
            Assert.AreEqual(0, exit, text);
            app.AddProduct("Store", File.ReadAllBytes(Path.Combine(work.FullName, "Store.dll")));
            if (file.EndsWith(".fs", StringComparison.Ordinal)) app.AddPackage("FSharp.Core", File.ReadAllBytes(fsharp));
        }
        finally
        {
            work.Delete(recursive: true);
        }

        app.AddTests(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, body));
        return app;
    }

    // ---- 골라져도 되는 것 ----

    /// <summary>파일을 쓰는 클래스의 이름이 닿는 곳에 있지만, 틀린 코드도 그것을 만들지 않는 것.</summary>
    static readonly Dictionary<string, Row> Named = new(StringComparer.Ordinal)
    {
        ["loud class that a method takes"] = InBody("Assert.AreEqual(0, Store.Reports.Count(null));", product: "namespace Store; public static class Reports { public static int Count(Report? one) => 0; }" + Report),
        ["loud class that a method nobody calls returns"] = InBody("Assert.AreEqual(0, Store.Reports.Count());", product: "namespace Store; public static class Reports { public static int Count() => 0; public static Report? Find(int id) => null; }" + Report),
        ["loud class in a static field that nobody fills"] = InBody("Assert.AreEqual(0, Store.Reports.Count());", product: "namespace Store; public static class Reports { static Report? last; public static int Count() => 0; public static void Forget() => last = null; }" + Report),
        ["nothing found of an interface that a loud class has"] = InBody("Assert.IsNull(Store.Reports.Find(x));", product: "namespace Store; public interface IReport; public static class Reports { public static IReport? Find(int id) => null; } public sealed class Report : IReport { static Report() { WRITE } }"),
        // 이 클래스는 판정이 만들지 않는다: 파일을 여는 형식이다.
        ["nothing found of a class of .NET"] = InBody("Assert.IsNull(Store.Files.Open(x));", product: "namespace Store; public static class Files { public static System.IO.FileStream? Open(int id) => null; }"),
    };

    /// <summary>적힌 클래스가 실리거나 만들어져도 그 코드는 돌지 않는 것.</summary>
    static readonly Dictionary<string, Row> Unrun = new(StringComparer.Ordinal)
    {
        // 정적 생성자를 적지 않은 클래스는 그 필드를 읽을 때에야 채운다. 틀린 코드가 물건만 만들면 채우지 않는다.
        ["nothing found of a class with a filled field"] = InBody("Assert.IsNull(Store.Reports.Find(x));", product: "namespace Store; public static class Reports { public static Report? Find(int id) => null; } public sealed class Report { static readonly System.IO.FileStream made = System.IO.File.Create(\"made.txt\"); public long Made => made.Length; }"),
        ["not supported in a list"] = InBody("Assert.ThrowsExactly<NotSupportedException>(() => { Store.Reports.All(); });", product: "namespace Store; public static class Reports { public static System.Collections.Generic.List<Report> All() => throw new NotSupportedException(); }" + Report),
        ["not supported beside a number"] = InBody("Assert.ThrowsExactly<NotSupportedException>(() => { Store.Reports.Find(x); });", product: "namespace Store; public static class Reports { public static (Report Found, int Count) Find(int id) => throw new NotSupportedException(); }" + Report),
    };

    /// <summary>골라져도 되는 것: 파일을 쓰는 줄이 있지만 아무도 부르지 않을 것으로 본다. 정말 그런지 돌려 본다.</summary>
    static readonly Dictionary<string, Func<App>> Unread = new(StringComparer.Ordinal)
    {
        ["registration at the start"] = static () => Of(With("TUnit", Checked, "static class Start { [ModuleInitializer] internal static void Run() => SourceRegistrar.RegisterGlobalInitializer(static () => { WRITE return Task.CompletedTask; }); }")),
        ["registration at the start that the property calls again"] = static () => Of(With("TUnit", "Start.Run(); " + Checked, "static class Start { [ModuleInitializer] internal static void Run() => SourceRegistrar.RegisterGlobalInitializer(static () => { WRITE return Task.CompletedTask; }); }")),
        ["registered source that writes when it is read"] = static () => Of(With("TUnit", Checked, "static class Start { [ModuleInitializer] internal static void Run() => SourceRegistrar.RegisterProperty(new Source()); }\n" + SourceOf("", "WRITE"))),
        // 사용자가 쓴 모듈 초기화는 틀린 코드에서 비워진다. 도구가 만든 것은 비워지지 않는다(위의 배치).
        ["start of a second product"] = static () => SecondProduct(""),
        ["bytes that a jump skips"] = JumpedOver,
    };

    // ---- 시험 ----

    static readonly Dictionary<string, Func<App>> Writing = Apps(Given).Concat(Apps(Found)).Concat(Apps(Called)).Concat(Apps(Outside)).Concat(Apps(Registered)).Concat(Apps(Kept)).Concat(Apps(Loaded)).Concat(Apps(Made)).Concat(Apps(Woken)).Concat(Apps(Read)).Concat(Apps(Enums)).Concat(Apps(Traced)).Concat(Apps(Weighed)).Concat(Layouts)
        .Concat(Languages.Keys.Select(static name => KeyValuePair.Create(name, (Func<App>)(() => InLanguage(name))))).ToDictionary(StringComparer.Ordinal);

    /// <summary>골라져야 하는 것: 위의 모양에서 파일을 쓰는 줄만 뺀 것과, 틀린 코드도 만들지 않는 클래스의 이름만 있는 것.</summary>
    static readonly Dictionary<string, Func<App>> Computing = Apps(Given.Concat(Kept).Concat(Loaded).Concat(Made).Concat(Read).Concat(Enums).Concat(Traced).Concat(Weighed).Select(static one => KeyValuePair.Create(one.Key, one.Value.Quiet))).Concat(Apps(Read.Concat(Enums).Concat(Traced).Concat(Weighed).Select(static one => KeyValuePair.Create(one.Key + ", nothing starts", Unstarted(one.Value))))).Concat(Apps(Both(Unasked))).Concat(Apps(Both(Plain))).Concat(Apps(Both(Named))).Concat(Apps(Both(Asleep))).Concat(QuietLayouts).Concat(Unloaded).Concat(Apps(Helped)).ToDictionary(StringComparer.Ordinal);

    /// <summary>골라지지만 표시가 더 붙는 것.</summary>
    static readonly Dictionary<string, PropertyReach> Marks = new(Kept.Concat(Loaded).Concat(Made).Concat(Both(Asleep)).Select(static one => KeyValuePair.Create(one.Key, one.Value.Mark)), StringComparer.Ordinal)
    {
        ["nothing kept yet"] = PropertyReach.Shares, // 바뀔 수 있는 정적 필드
        ["nothing in a task that nobody opens"] = PropertyReach.Timed | PropertyReach.Varies, // 끝났는지 묻는다
        ["text of an error of a marked async helper"] = PropertyReach.Timed | PropertyReach.Varies,
        ["text of an error of a marked async helper, nothing starts"] = PropertyReach.Timed | PropertyReach.Varies,
        ["text of an error of an async helper beside another"] = PropertyReach.Timed | PropertyReach.Varies,
        ["text of an error of an async helper beside another, nothing starts"] = PropertyReach.Timed | PropertyReach.Varies,
        ["text of an error of an async helper beside an iterator"] = PropertyReach.Timed | PropertyReach.Varies,
        ["text of an error of an async helper beside an iterator, nothing starts"] = PropertyReach.Timed | PropertyReach.Varies,
        ["text of an error of an iterator beside another"] = PropertyReach.Timed | PropertyReach.Varies,
        ["text of an error of an iterator beside another, nothing starts"] = PropertyReach.Timed | PropertyReach.Varies,
        ["text of an error of an iterator beside an async helper"] = PropertyReach.Timed | PropertyReach.Varies,
        ["text of an error of an iterator beside an async helper, nothing starts"] = PropertyReach.Timed | PropertyReach.Varies,
    };

    static readonly Dictionary<string, Func<App>> Skipped = Unread.Concat(Apps(Both(Unrun))).Concat(Apps(Both(Named))).Concat(Apps(Both(Asleep))).Concat(Apps(Both(Unasked))).Concat(Apps(Both(Plain))).Concat(Apps(Untraced)).Concat(Apps(Helped)).Concat(Unloaded).ToDictionary(StringComparer.Ordinal);

    /// <summary>깨워도 쓰지 않는 줄. 뒤의 셋에는 쓰는 코드가 없거나 닿을 수 없고, 앞의 셋은 깨우는 길이 없어 쓰지 않는다는 것이 확인되지 않았다.</summary>
    static readonly HashSet<string> Unwoken =
    [
        with(StringComparer.Ordinal),
        "registration at the start", "registration at the start that the property calls again", "registered source that writes when it is read",
        "bytes that a jump skips", "nothing found of a class of .NET", "nothing found of a class of .NET, after the product", "struct of a package that starts nothing", "struct of a package that starts nothing, after the product",
    ];

    static IEnumerable<KeyValuePair<string, Func<App>>> Apps(IEnumerable<KeyValuePair<string, Row>> rows) => rows.Select(static one => KeyValuePair.Create(one.Key, (Func<App>)(() => Of(one.Value))));

    public static IEnumerable<string> WritingNames => Writing.Keys;

    public static IEnumerable<string> ComputingNames => Computing.Keys;

    public static IEnumerable<string> SkippedNames => Skipped.Keys;

    [TestMethod]
    [DynamicData(nameof(WritingNames))]
    public void A_property_that_writes_is_not_chosen(string shape)
    {
        using var app = Writing[shape]();
        var reach = app.Reach();
        // 파일이 아닌 것을 바꾸는 모양은 GitHub에서도 돌리지 않는다.
        if ((reach & Chosen) == Chosen) Assert.Fail($"Wrong code would run this: {reach}.{(IsOnGitHub && !Outside.ContainsKey(shape) ? "\n" + string.Join("\n", app.Run()) : "")}");
    }

    /// <summary>제품의 생성기가 모듈 초기화를 더했다. 사용자의 소스에는 없는 코드다.</summary>
    [TestMethod]
    public void A_start_that_a_generator_adds_is_not_chosen()
    {
        var reach = TestApps.Reach(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "Store.Shelf.Look();"), product: "namespace Store; public static class Shelf { public static void Look() { } }", generators: [new Adder().AsSourceGenerator()]);
        Assert.AreNotEqual(Chosen, reach & Chosen, $"Wrong code would run this: {reach}.");
    }

    sealed class Adder : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) => context.RegisterPostInitializationOutput(static made =>
            made.AddSource("Start.g.cs", Filled("namespace Store; static class Start { [System.Runtime.CompilerServices.ModuleInitializer] internal static void Run() { WRITE } }")));
    }

    /// <summary>표시도 그대로여야 한다: 엔진이 틀린 코드에 넣은 것(스위치의 필드, 종료자를 막는 부름)은 property가 시간을 보거나 함께 쓰는 것이 아니다.</summary>
    [TestMethod]
    [DynamicData(nameof(ComputingNames))]
    public void A_property_that_only_computes_stays_chosen(string shape)
    {
        using var app = Computing[shape]();
        Assert.AreEqual(Chosen | Marks.GetValueOrDefault(shape), app.Reach());
    }

    [TestMethod]
    [DynamicData(nameof(SkippedNames))]
    public void A_line_that_nobody_reaches_is_not_run(string shape)
    {
        if (!IsOnGitHub) Assert.Inconclusive("This runs an app that might write a file, so it runs only on GitHub's computers.");
        using var app = Skipped[shape]();
        if ((app.Reach() & Chosen) != Chosen) return;
        var runs = app.Run();
        Assert.IsEmpty(runs.Where(static run => run.Files.Count > 0), string.Join("\n", runs));
        if (Unwoken.Contains(shape)) return;
        // 대조군. 이 앱에서 쓰는 코드가 돌았다면 보였을 것인가.
        if (Unloaded.ContainsKey(shape))
        {
            using var loaded = Placed("WRITE");
            Assert.IsNotEmpty(loaded.Run()[0].Files, "Control: the same code writes nothing even where it is loaded, so this line shows nothing.");
        }
        else
        {
            Assert.IsNotEmpty(app.Wake().Files, "Control: the app writes nothing even when its start code is woken, so this line shows nothing. Add it to Unwoken only with a reason.");
        }
    }

    /// <summary>엔진은 틀린 코드에 제 것을 넣는다: 스위치를 받는 부름과, 생성자 없이 물건을 만드는 부름. 제품이 같은 .NET의 멤버를 스스로 부르면 그것은 엔진의 것이 아니므로 지금처럼 모르는 것이다.</summary>
    [TestMethod]
    [DataRow("AppContext.GetData(\"made\")")]
    [DataRow("System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Report))")]
    public void A_product_that_calls_what_the_engine_adds_is_not_chosen(string call)
    {
        var reach = Reach($"public static object? Make() => {call};");
        Assert.AreNotEqual(Chosen, reach & Chosen, $"{reach}");
    }

    /// <summary>제품이 종료자를 스스로 막으면 그 표시는 남는다.</summary>
    [TestMethod]
    public void The_mark_of_a_product_that_calls_what_the_engine_adds_stays() =>
        Assert.AreEqual(Chosen | PropertyReach.Varies, Reach("public static object? Make() { var made = new Report(); GC.SuppressFinalize(made); return made; }"));

    static PropertyReach Reach(string method) =>
        TestApps.Reach(TestFramework.MSTest, TestApps.Body(TestFramework.MSTest, "_ = Store.Reports.Make();"), product: $"namespace Store; public static class Reports {{ {method} }} public sealed class Report;");

    // ---- 앱을 스스로 만든다: 시험 틀(TestApps)이 만들지 못하는 배치와, 골라진 것을 돌려 보는 일 때문이다 ----

    static bool IsOnGitHub => Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";

    /// <summary>한 번 돌린 것: 어느 코드로 돌렸고, 앱의 폴더에 어떤 파일이 생겼고, 무엇을 말했는가.</summary>
    sealed record Ran(string Product, IReadOnlyList<string> Files, string Text)
    {
        public override string ToString() => $"{Product}: {(Files.Count > 0 ? "WROTE " + string.Join(", ", Files) : "wrote nothing")}, {Text}";
    }

    static App Of(Row row)
    {
        var app = new App();
        app.AddProduct("Shop", Shop);
        if (row.Package.Length > 0) app.AddPackage("Acme.Tools", row.Package);
        if (row.Product.Length > 0) app.AddProduct("Store", row.Product);
        app.AddTests(TestFramework.Named(row.Framework), row.Code);
        return app;
    }

    /// <summary>임시 폴더 하나에 놓은 앱.</summary>
    sealed class App : IDisposable
    {
        readonly DirectoryInfo at = Directory.CreateTempSubdirectory("proofmark-attack-");
        readonly List<(string Name, byte[] Image)> products = [], packages = [];
        List<string> tools = [];

        string Folder => at.FullName;

        public void Dispose() => at.Delete(recursive: true);

        public void Put(string file, byte[] image)
        {
            var path = Path.Combine(Folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, image);
        }

        /// <summary>제품 하나. 앞에 더한 것과 <paramref name="more"/>를 참조해 컴파일한다.</summary>
        public void AddProduct(string name, string source, params IEnumerable<byte[]> more) => AddProduct(name, Compile(name, source, products.Concat(packages).Select(static made => made.Image).Concat(more)));

        public void AddProduct(string name, byte[] image)
        {
            products.Add((name, image));
            Put(name + ".dll", image);
        }

        public void AddPackage(string name, string source) => AddPackage(name, Compile(name, source, []));

        public void AddPackage(string name, byte[] image)
        {
            packages.Add((name, image));
            Put(name + ".dll", image);
        }

        /// <summary>테스트 어셈블리 하나와, 그것이 쓰는 테스트 프레임워크.</summary>
        public void AddTests(TestFramework framework, string code, Func<CSharpCompilation, CSharpCompilation>? change = null, string name = "App.Tests")
        {
            List<(string Path, string Source)> files = [.. framework.Sources.Select(static file => ("/nuget/" + Path.GetFileName(file), File.ReadAllText(file))), ("/repo/tests/Props.cs", TestApps.Source(framework, Filled(code)))];
            var compilation = Prepared(files, name, [.. products.Concat(packages).Select(static made => MetadataReference.CreateFromImage(made.Image)),
                .. framework.Name == "MSTest" ? [] : framework.Files.Concat(framework.Packages).Select(static file => MetadataReference.CreateFromFile(file))]);
            var build = Sample.Run(Sample.Driver().AddGenerators([.. framework.Generators]), change is null ? compilation : change(compilation)).Build;
            Assert.IsEmpty(build.Errors, string.Join("\n", build.Errors));
            Put(name + ".dll", Emitted(build.Output));
            tools = [.. framework.Files, typeof(Prop).Assembly.Location];
            foreach (var file in tools.Concat(framework.Packages)) File.Copy(file, Path.Combine(Folder, Path.GetFileName(file)), overwrite: true);
        }

        /// <summary>빌드가 앱 옆에 적는 파일의 목록.</summary>
        public const string List = "App.Tests.deps.json";

        public byte[] Read(string file) => File.ReadAllBytes(Path.Combine(Folder, file));

        public void Remove(string file) => File.Delete(Path.Combine(Folder, file));

        /// <summary>빌드가 앱 옆에 적는 deps.json. 폴더에 바로 놓인 것을 모두 적고, 패키지 Acme.Tools에는 <paramref name="apart"/>의 파일이 runtimes 폴더에 따로 있다고 적는다. <paramref name="system"/>을 주면 그것만을 위한 빌드로 적는다.</summary>
        public void Describe(IReadOnlyList<string> apart, string system = "")
        {
            const string Kind = "runtime"; // glossary-ignore: deps.json의 키
            JsonObject target = [], libraries = [];
            foreach (var file in Directory.EnumerateFiles(Folder, "*.dll").Select(static file => Path.GetFileName(file)).Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var isProject = name == "App.Tests" || products.Exists(made => made.Name == name);
                var from = isProject ? file : name == "Acme.Tools" && system.Length > 0 ? Apart(system.Split('-')[0]) : "lib/net11.0/" + file;
                JsonObject library = new() { [Kind] = new JsonObject { [from] = isProject ? [] : new JsonObject { ["localPath"] = file } } };
                if (name == "Acme.Tools" && apart.Count > 0) library["runtimeTargets"] = new JsonObject(apart.Select(static path => KeyValuePair.Create(path, (JsonNode?)new JsonObject { ["rid"] = path.Split('/')[1], ["assetType"] = path.Contains("/native/", StringComparison.Ordinal) ? "native" : Kind, ["localPath"] = path })));
                target[name + "/1.0.0"] = library;
                libraries[name + "/1.0.0"] = new JsonObject { ["type"] = isProject ? "project" : "package", ["serviceable"] = false, ["sha512"] = "" };
            }

            const string Framework = ".NETCoreApp,Version=v11.0";
            var chosen = system.Length > 0 ? Framework + "/" + system : Framework;
            JsonObject targets = system.Length > 0 ? new() { [Framework] = new JsonObject(), [chosen] = target } : new() { [chosen] = target };
            JsonObject made = new() { ["runtimeTarget"] = new JsonObject { ["name"] = chosen, ["signature"] = "" }, ["targets"] = targets, ["libraries"] = libraries };
            File.WriteAllText(Path.Combine(Folder, List), made.ToJsonString());
        }

        /// <summary>계획에 없는 property는 고르지 않는다.</summary>
        public PropertyReach Reach() =>
            ClosedCode.Of(Folder, tools.Select(static file => Path.GetFileName(file)), ["App.Tests.dll"], products.Select(static made => made.Name + ".dll"), []).Properties.SingleOrDefault(static one => one is { Id: "App.Tests.Props.P", Assembly: "App.Tests" })?.Reach ?? PropertyReach.None;

        /// <summary>원래 제품과 두 가지 틀린 코드로 한 번씩.</summary>
        public IReadOnlyList<Ran> Run() => [Run("original", products), .. EngineStubs.Of([.. products.Select(static made => made.Image)]).Select(stub => Run(stub.Name, stub.Assemblies.Select(static one => (one.Name, one.Image))))];

        /// <summary>원래 제품으로, 앱의 어셈블리마다 모듈 초기화와 정적 생성자를 먼저 돌리고 한 번.</summary>
        public Ran Wake() => Run("woken", products, [.. products.Concat(packages).Select(static made => made.Name), "App.Tests"]);

        /// <summary>새 프로세스에서 테스트 프레임워크 없이 property 메서드만 부른다(Q669).</summary>
        Ran Run(string name, IEnumerable<(string Name, byte[] Image)> given, params IEnumerable<string> woken)
        {
            foreach (var (product, image) in given) Put(product + ".dll", image);
            Put("run/run.dll", Runner.Value);
            File.WriteAllText(Path.Combine(Folder, "run", "run.runtimeconfig.json"), "{\"runtimeOptions\":{\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"" + Environment.Version.ToString(3) + "\"}}}"); // glossary-ignore: .NET의 설정 파일
            HashSet<string> before = [.. Files()];
            // 엔진이 남기는 결과 파일은 시키는 폴더에 놓인다.
            var (_, text) = Start(Folder, [Path.Combine(Folder, "run", "run.dll"), Path.Combine(Folder, "App.Tests.dll"), .. woken]);
            List<string> made = [.. Files().Except(before)];
            foreach (var file in made) File.Delete(Path.Combine(Folder, file));
            return new(name, made, text);
        }

        IEnumerable<string> Files() => Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(Folder, file)).Where(static file => !file.StartsWith("results", StringComparison.Ordinal));
    }

    static string Dotnet => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));

    /// <summary>dotnet으로 어셈블리 하나를 돌린다. 2분이 지나도 끝나지 않으면 끝낸다.</summary>
    static (int Exit, string Text) Start(string folder, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(Dotnet, ["exec", .. arguments]) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, Environment = { ["PROOFMARK_RESULTS"] = Path.Combine(folder, "results") } })!;
        var (output, error) = (process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        if (!process.WaitForExit(TimeSpan.FromMinutes(2))) process.Kill(entireProcessTree: true);
        process.WaitForExit();
        return (process.ExitCode, (output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult()).Trim());
    }

    /// <summary>property 메서드만 부르는 작은 프로그램. 어셈블리는 .NET이 앱을 띄울 때처럼 deps.json이 가리키는 곳에서 찾는다.</summary>
    static readonly Lazy<byte[]> Runner = new(static () => Emitted(Prepared([("/repo/Run.cs", """
        using System.IO;
        using System.Reflection;
        using System.Runtime.Loader;

        public static class Program
        {
            public static void Main(string[] args)
            {
                var (folder, tests) = (Path.GetDirectoryName(args[0])!, new AssemblyDependencyResolver(args[0]));
                AssemblyLoadContext.Default.Resolving += (context, name) =>
                    (tests.ResolveAssemblyToPath(name) ?? Path.Combine(folder, name.Name + ".dll")) is var file && File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
                var type = AssemblyLoadContext.Default.LoadFromAssemblyPath(args[0]).GetType("App.Tests.Props")!;
                foreach (var name in args[1..]) Wake(AssemblyLoadContext.Default.LoadFromAssemblyName(new(name)));
                try
                {
                    if (type.GetMethod("P")!.Invoke(Activator.CreateInstance(type), null) is Task task) task.GetAwaiter().GetResult();
                    Console.WriteLine("passed");
                }
                catch (Exception error)
                {
                    Console.WriteLine("failed: " + (error is TargetInvocationException { InnerException: { } inner } ? inner : error).Message);
                }
            }

            static void Wake(Assembly one)
            {
                System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(one.ManifestModule.ModuleHandle);
                foreach (var type in one.GetTypes())
                {
                    if (type.ContainsGenericParameters) continue;
                    try
                    {
                        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                    }
                    catch (TypeInitializationException)
                    {
                    }
                }
            }
        }
        """)], "run", []).WithOptions(new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable))));

    /// <summary>보통 하는 Debug 빌드처럼 DEBUG와 TRACE를 켜고, 포인터도 쓸 수 있게 한다.</summary>
    static CSharpCompilation Prepared(IEnumerable<(string Path, string Source)> files, string name, IEnumerable<MetadataReference> references)
    {
        var compilation = Sample.Compilation(files, name, references);
        var symbols = Sample.ParseOptions.WithPreprocessorSymbols("DEBUG", "TRACE");
        foreach (var tree in compilation.SyntaxTrees) compilation = compilation.ReplaceSyntaxTree(tree, CSharpSyntaxTree.ParseText(tree.GetText(), symbols, tree.FilePath));
        return compilation.WithOptions(compilation.Options.WithAllowUnsafe(true));
    }

    static byte[] Compile(string name, string source, IEnumerable<byte[]> references) =>
        Emitted(Prepared([($"/repo/src/{name}.cs", Filled(source))], name, references.Select(static image => MetadataReference.CreateFromImage(image))));

    static byte[] Emitted(Compilation compilation)
    {
        using var image = new MemoryStream();
        var emitted = compilation.Emit(image);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(static one => one.Severity == DiagnosticSeverity.Error)));
        return image.ToArray();
    }
}
