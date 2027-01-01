using static Proofmark.Cli.Tests.FreshApp;

namespace Proofmark.Cli.Tests;

/// <summary>
/// 제품의 답이 .NET의 클래스여도, 그 멤버를 읽어 견주는 맞는 property는 증명된다. 틀린 답이 null이면 단언에 닿기 전에 예외로 끝나고, 그 예외는 거부가 아니다. 그래서 만들 수 있는 것은 추상 클래스도 모두 만든다.
/// 어떤 값이 대신 나오는지는 정하지 않는다. 거부한 수만 본다. 클래스에는 부호가 없으므로 default와 negative에서 바라는 결과가 같다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>기다려서 받는 답(Task)도 같다.</item>
/// <item>답이 있는지만 보는 property는 default도 negative도 거부하지 못하고, 그래서 증명되지 않는다. 답이 null이면 둘 다 거부한 것이 되어 증명된다.</item>
/// <item>생성자가 운영체제의 것을 여는 형식이 답이면, 그 property를 고르지 않거나 틀린 답이 null이다. null을 낸 실행은 거부로 세지 않는다(<see cref="FreshRunNoAnswerTests"/>).</item>
/// <item>HttpRequestMessage나 MethodInfo를 읽는 property는 고르기에서 빠진다. 그래서 판정만 본다.</item>
/// </list>
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FreshRunAnswerTests
{
    const string Answers = """
        using System.Collections.Specialized;
        using System.Globalization;
        using System.IO;
        using System.Net;
        using System.Net.Http;
        using System.Net.Mail;
        using System.Reflection;
        using System.Security.Claims;
        using System.Text;
        using System.Text.RegularExpressions;
        using System.Xml.Linq;

        namespace Answers;

        public static class Make
        {
            public static Uri Link(int x) => new("http://shop/find?q=" + x);
            public static async Task<Uri> LinkLater(int x) { await Task.CompletedTask; return Link(x); }
            public static Version Next(int x) => new(1, x + 1);
            public static StringBuilder Draw(int x) => new StringBuilder().Append(x).Append('!');
            public static CultureInfo Culture(int x) => CultureInfo.GetCultureInfo(x > 50 ? "ko" : "en");
            public static XElement Element(int x) => new("a", new XAttribute("n", x));
            public static XDocument Document(int x) => new(new XElement("a", x));
            public static IPAddress Address(int x) => new([10, 0, 0, (byte)x]);
            public static ClaimsPrincipal User(int x) => new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "n" + x)], "test"));
            public static MailAddress Mail(int x) => new("a@shop" + x);
            public static HttpMethod Method(int x) => x > 50 ? HttpMethod.Post : HttpMethod.Put;
            public static HttpRequestMessage Request(int x) => new(HttpMethod.Post, "http://shop/" + x);
            public static ArgumentException Refuse(int x) => new("refused " + x);
            public static MemoryStream Bytes(int x) => new([(byte)x]);
            public static NameValueCollection Fields(int x) => new() { ["a"] = "" + x };
            public static Random Dice(int x) => new(x);
            public static Regex Rule(int x) => new("^a" + x + "$");

            public static Stream Open(int x) => new MemoryStream([(byte)x]);
            public static Assembly Home(int x) => typeof(Make).Assembly;
            public static MethodInfo Way(int x) => ((Func<int, Uri>)Link).Method;
        }
        """;

    static readonly Dictionary<string, string> Read = new(StringComparer.Ordinal)
    {
        ["Uri"] = """Assert.AreEqual("?q=" + x, Answers.Make.Link(x).Query);""",
        ["Uri in a task"] = """Assert.AreEqual("?q=" + x, (await Answers.Make.LinkLater(x)).Query);""",
        ["Version"] = "Assert.AreEqual(x + 1, Answers.Make.Next(x).Minor);",
        ["StringBuilder"] = """Assert.AreEqual(x + "!", Answers.Make.Draw(x).ToString());""",
        ["CultureInfo"] = """Assert.AreEqual(x > 50 ? "ko" : "en", Answers.Make.Culture(x).Name);""",
        ["XElement"] = """Assert.AreEqual("" + x, Answers.Make.Element(x).Attribute("n")?.Value);""",
        ["XDocument"] = """Assert.AreEqual("" + x, Answers.Make.Document(x).Root?.Value);""",
        ["IPAddress"] = """Assert.AreEqual("10.0.0." + x, Answers.Make.Address(x).ToString());""",
        ["ClaimsPrincipal"] = """Assert.AreEqual("n" + x, Answers.Make.User(x).Identity?.Name);""",
        ["MailAddress"] = """Assert.AreEqual("shop" + x, Answers.Make.Mail(x).Host);""",
        ["HttpMethod"] = """Assert.AreEqual(x > 50 ? "POST" : "PUT", Answers.Make.Method(x).Method);""",
        ["HttpRequestMessage"] = """Assert.AreEqual("/" + x, Answers.Make.Request(x).RequestUri?.AbsolutePath);""",
        ["ArgumentException"] = """Assert.AreEqual("refused " + x, Answers.Make.Refuse(x).Message);""",
        ["MemoryStream"] = "CollectionAssert.AreEqual(new[] { (byte)x }, Answers.Make.Bytes(x).ToArray());",
        ["NameValueCollection"] = """Assert.AreEqual("" + x, Answers.Make.Fields(x)["a"]);""",
        ["Random"] = "Assert.AreEqual(new Random(x).Next(), Answers.Make.Dice(x).Next());",
        // 추상 클래스다. 본문이 없는 멤버가 틀린 답을 낸다.
        ["Stream"] = "Assert.AreEqual(1L, Answers.Make.Open(x).Length);",
        ["MethodInfo"] = """Assert.AreEqual("Link", Answers.Make.Way(x).Name);""",
        // 맞는 것만 물으면 무엇에나 맞는 규칙이 통과한다.
        ["Regex"] = """Assert.IsTrue(Answers.Make.Rule(x).IsMatch("a" + x)); Assert.IsFalse(Answers.Make.Rule(x).IsMatch("b" + x));""",
    };

    /// <summary>추상 클래스라도 본문이 있는 멤버는 원래 것이 돈다. 이것의 본문은 예외를 던진다.</summary>
    static readonly Dictionary<string, string> Written = new(StringComparer.Ordinal)
    {
        ["Assembly"] = """Assert.AreEqual("Answers", Answers.Make.Home(x).GetName().Name);""",
    };

    static readonly Dictionary<string, string> Weak = new(StringComparer.Ordinal)
    {
        ["whether there is a Uri"] = "Assert.IsNotNull(Answers.Make.Link(x));",
        ["whether there is a StringBuilder"] = "Assert.IsNotNull(Answers.Make.Draw(x));",
    };

    static readonly Lazy<FreshApp> App = new(() => new(TestFramework.MSTest, CodeOf(Read.Concat(Written).Concat(Weak).Select(static r => (r.Key, Check(r.Value)))), added: new AddedAssembly("Answers", TestApps.Compile("Answers", Answers), IsProduct: true)));
    static readonly Lazy<IReadOnlyList<FreshVerdict>> Verdicts = new(() => App.Value.Judge());

    [ClassCleanup]
    public static void Delete()
    {
        if (App.IsValueCreated) App.Value.Dispose();
    }

    public static IEnumerable<string> ReadNames => Read.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(ReadNames))]
    public void A_property_that_reads_the_answer_is_proven(string id)
    {
        AssertVerdict(Verdicts.Value, id, Expected.Rejected);
        if (id is not ("HttpRequestMessage" or "MethodInfo")) Assert.IsNull(App.Value.With(id).Properties.Single().LeftOut);
    }

    public static IEnumerable<string> WrittenNames => Written.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(WrittenNames))]
    public void A_body_that_the_abstract_class_wrote_still_runs(string id) => AssertVerdict(Verdicts.Value, id, Expected.Both(Unrejected.NotByAssertion));

    public static IEnumerable<string> WeakNames => Weak.Keys;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DynamicData(nameof(WeakNames))]
    public void A_property_that_only_asks_whether_there_is_an_answer_is_not_proven(string id) => AssertVerdict(Verdicts.Value, id, Expected.Both(Unrejected.Passed));

    /// <summary>
    /// 생성자가 소켓, 파이프, 타이머처럼 운영체제의 것을 열거나 뒤에 도는 코드에 영향을 주는 .NET의 클래스. 원래 코드는 만들지 않는데 판정이 만들면, 판정할 때마다 그것이 열린다.
    /// </summary>
    static readonly Dictionary<string, (string Members, string Body)> Opening = new(StringComparer.Ordinal)
    {
        ["a socket"] = ("public static System.Net.Sockets.UdpClient? Find(int x) => null;", "Assert.IsNull(Opened.Find(x));"),
        ["a pipe"] = ("public static System.IO.Pipes.AnonymousPipeServerStream? Find(int x) => null;", "Assert.IsNull(Opened.Find(x));"),
        ["a lock of the system"] = ("public static System.Threading.Mutex? Find(int x) => null;", "Assert.IsNull(Opened.Find(x));"),
        ["a timer"] = ("public static System.Timers.Timer? Find(int x) => null;", "Assert.IsNull(Opened.Find(x));"),
        ["a transaction around what follows"] = ("public static System.Transactions.TransactionScope? Find(int x) => null;", "Assert.IsNull(Opened.Find(x));"),
        ["a socket in a task"] = ("public static Task<System.Net.Sockets.UdpClient?> Find(int x) => Task.FromResult<System.Net.Sockets.UdpClient?>(null);", "Assert.IsNull(await Opened.Find(x));"),
        ["a socket through out"] = ("public static void Find(int x, out System.Net.Sockets.UdpClient? found) => found = null;", "Opened.Find(x, out var found); Assert.IsNull(found);"),
    };

    /// <summary>답이 없는지만 묻는 property다. 거부했으면 틀린 코드가 그 물건을 만든 것이다.</summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void A_wrong_answer_opens_nothing_of_the_system()
    {
        var product = TestApps.Compile("Openings", "namespace Openings;\n" + string.Join("\n", Opening.Values.Select(static (row, i) => $"public static class Opened{i} {{ {row.Members} }}")));
        using var app = new FreshApp(TestFramework.MSTest, "using Openings;\n" + CodeOf(Opening.Select(static (row, i) => (row.Key, Check(row.Value.Body.Replace("Opened.", $"Opened{i}.", StringComparison.Ordinal))))), added: new AddedAssembly("Openings", product, IsProduct: true));
        string[] chosen = [.. app.With().Properties.Where(static p => p.LeftOut is null).Select(static p => p.Id!)];
        if (chosen.Length == 0) return;
        var made = app.Judge(chosen).Where(static v => v.Rejected > 0).Select(static v => v.Id);
        Assert.IsEmpty(made, "The wrong code made what the original code never makes:\n" + string.Join("\n", made));
    }
}
