namespace Proofmark.Cli.Tests;

/// <summary>
/// 계산만 하는 .NET의 멤버를 쓰는 property는 골라지고, 같은 형식이나 이웃한 형식으로 파일과 망에 닿는 property는 골라지지 않는다.
/// 고르는 표는 이름으로 적는다. 흔한 멤버를 빠뜨리면 맞는 property가 증명되지 않고(위쪽 줄들), 형식이나 네임스페이스를 통째로 적으면 파일을 쓰는 것까지 골라진다(아래쪽 줄들).
/// 코드는 컴파일만 하고 돌리지 않는다. .resx의 글이 새 프로세스에서 맞게 나오는지는 <see cref="FreshRunResourceTests"/>가 본다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>메모리의 글에서 읽는 XML은 모두 고른다. .NET은 그 글에 적힌 다른 파일을 스스로 읽지 않고, 읽는 것(XmlResolver)을 넘길 때만 읽는다(11.0에서 돌려 확인).</item>
/// <item>HTML의 색을 읽고 쓰는 ColorTranslator도 Color와 함께 고른다.</item>
/// <item>Windows의 색 이름(Color.FromName("Window"))과 IPv6의 인터페이스 이름(%eth0)은 이 컴퓨터의 설정을 읽는다. 문화권이나 시간대처럼 읽기만 하므로 고른다.</item>
/// <item>리소스는 글(GetString)만 고른다. 나머지(GetObject)는 리소스 파일에 적힌 이름의 형식을 만든다.</item>
/// <item>어느 운영체제인지는 묻는 길이 둘이다(OperatingSystem, RuntimeInformation.IsOSPlatform). 둘 다 고르고, 판을 묻는 것은 고르지 않는다.</item>
/// <item>빠진 까닭은 밖에 닿는 그 멤버를 말한다. 함께 쓴 계산을 말하면 사용자는 그것을 지우러 간다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class ClosedCodeLibraryTests
{
    const string Usings = """
        using System.Collections.Generic;
        using System.Drawing;
        using System.Globalization;
        using System.IO;
        using System.Linq;
        using System.Net;
        using System.Net.Http;
        using System.Net.Mail;
        using System.Net.Sockets;
        using System.Resources;
        using System.Runtime.InteropServices;
        using System.Security.Claims;
        using System.Text;
        using System.Text.Json;
        using System.Web;
        using System.Xml;
        using System.Xml.Linq;

        """;

    /// <summary>빌드가 Strings.resx에서 만드는 클래스. 글은 <c>Items</c>와 <c>Negative</c> 둘이다.</summary>
    internal const string Strings = """
        namespace Store
        {
            [global::System.CodeDom.Compiler.GeneratedCodeAttribute("System.Resources.Tools.StronglyTypedResourceBuilder", "17.0.0.0")]
            [global::System.Diagnostics.DebuggerNonUserCodeAttribute()]
            [global::System.Runtime.CompilerServices.CompilerGeneratedAttribute()]
            internal class Strings
            {
                private static global::System.Resources.ResourceManager resourceMan = null!;

                private static global::System.Globalization.CultureInfo resourceCulture = null!;

                internal Strings()
                {
                }

                [global::System.ComponentModel.EditorBrowsableAttribute(global::System.ComponentModel.EditorBrowsableState.Advanced)]
                internal static global::System.Resources.ResourceManager ResourceManager
                {
                    get
                    {
                        if (object.ReferenceEquals(resourceMan, null))
                        {
                            global::System.Resources.ResourceManager temp = new global::System.Resources.ResourceManager("Store.Strings", typeof(Strings).Assembly);
                            resourceMan = temp;
                        }
                        return resourceMan;
                    }
                }

                [global::System.ComponentModel.EditorBrowsableAttribute(global::System.ComponentModel.EditorBrowsableState.Advanced)]
                internal static global::System.Globalization.CultureInfo Culture
                {
                    get { return resourceCulture; }
                    set { resourceCulture = value; }
                }

                internal static string Items
                {
                    get { return ResourceManager.GetString("Items", resourceCulture)!; }
                }

                internal static string Negative
                {
                    get { return ResourceManager.GetString("Negative", resourceCulture)!; }
                }
            }
        }

        """;

    /// <summary>제품(네임스페이스 Store의 형식들)과 그것을 맞게 시험하는 property의 본문.</summary>
    static readonly Dictionary<string, (string Product, string Body)> Computing = new(StringComparer.Ordinal)
    {
        // 이 글은 사례 어디에서도 나오지 않는다. 그래도 고르기는 부를 수 있는 코드를 모두 본다.
        ["a text of a guard"] = (
            "public static class Till { public static int Add(int total, int more) => more < 0 ? throw new ArgumentOutOfRangeException(nameof(more), Strings.Negative) : total + more; }",
            "Assert.AreEqual(x + 1, Store.Till.Add(x, 1));"),
        ["a text of the answer"] = (
            "public static class Bill { public static string Items(int count) => string.Format(CultureInfo.InvariantCulture, Strings.Items, count); }",
            """Assert.AreEqual(x + " items", Store.Bill.Items(x));"""),
        ["a text of the culture it is given"] = (
            """public static class Bill { public static string Items(int count, CultureInfo culture) => string.Format(culture, Strings.ResourceManager.GetString("Items", culture)!, count); }""",
            """Assert.AreEqual(x + "개", Store.Bill.Items(x, CultureInfo.GetCultureInfo("ko")));"""),
        ["a text without the generated class"] = (
            """
            public static class Bill
            {
                static readonly ResourceManager Texts = new(typeof(Bill));

                public static string Items(int count) => string.Format(CultureInfo.InvariantCulture, Texts.GetString("Items") ?? "{0} items", count);
            }
            """,
            """Assert.AreEqual(x + " items", Store.Bill.Items(x));"""),
        ["an IP address"] = (
            """
            public static class Network
            {
                public static bool IsPrivate(string text)
                {
                    if (!IPAddress.TryParse(text, out var at)) return false;
                    if (at.IsIPv4MappedToIPv6) at = at.MapToIPv4();
                    if (at.AddressFamily != AddressFamily.InterNetwork) return IPAddress.IsLoopback(at);
                    var bytes = at.GetAddressBytes();
                    return bytes[0] == 10 || (bytes[0] == 192 && bytes[1] == 168) || at.Equals(IPAddress.Loopback);
                }
            }
            """,
            """Assert.IsTrue(Store.Network.IsPrivate("::ffff:10.0.0." + x)); Assert.IsFalse(Store.Network.IsPrivate(new IPAddress([8, 8, 8, (byte)x]).ToString()));"""),
        ["an IP address and a port"] = (
            """
            public static class Host
            {
                public static string Of(string text, int port) => IPEndPoint.TryParse(text, out var at) ? new IPEndPoint(at.Address, at.Port == 0 ? port : at.Port).ToString() : throw new FormatException(text);
            }
            """,
            """Assert.AreEqual("127.0.0.1:" + (8000 + x), Store.Host.Of("127.0.0.1", 8000 + x));"""),
        ["a network of IP addresses"] = (
            "public static class Office { public static bool Has(string net, string text) => IPNetwork.TryParse(net, out var all) && all.PrefixLength > 0 && all.Contains(IPAddress.Parse(text)); }",
            """Assert.IsTrue(Store.Office.Has("10.0.0.0/8", "10.0.0." + x)); Assert.IsFalse(Store.Office.Has("10.0.0.0/8", "11.0.0." + x));"""),
        ["text for HTML and a URL"] = (
            """public static class Links { public static string Text(string name) => WebUtility.HtmlEncode(name); public static string Query(string name) => "?q=" + WebUtility.UrlEncode(name); }""",
            """
            var name = "<a&b>" + x;
            Assert.DoesNotContain("<", Store.Links.Text(name));
            Assert.AreEqual(name, WebUtility.HtmlDecode(Store.Links.Text(name)));
            Assert.AreEqual("?q=" + name, WebUtility.UrlDecode(Store.Links.Query(name)));
            """),
        ["a query of a URL"] = (
            """
            public static class Pages
            {
                public static string Turn(string query, int page)
                {
                    var all = HttpUtility.ParseQueryString(query);
                    all["page"] = page.ToString(CultureInfo.InvariantCulture);
                    return all.ToString()!;
                }
            }
            """,
            """Assert.AreEqual("q=" + HttpUtility.UrlEncode("a b") + "&page=" + x, Store.Pages.Turn("?q=a%20b&page=0", x));"""),
        ["a mail address"] = (
            """public static class Letter { public static string? To(string text) => MailAddress.TryCreate(text, out var at) ? new MailAddress(at.Address, at.User).ToString() + " in " + at.Host : null; }""",
            """Assert.AreEqual($"\"kim\" <kim@shop{x}> in shop{x}", Store.Letter.To($"Kim <kim@shop{x}>")); Assert.IsNull(Store.Letter.To("kim" + x));"""),
        ["an HTTP method"] = (
            """public static class Request { public static bool IsSafe(HttpMethod how) => how == HttpMethod.Get || how == HttpMethod.Head; public static string Line(HttpMethod how, int id) => $"{how.Method} /{id} HTTP/1.1"; }""",
            """Assert.IsTrue(Store.Request.IsSafe(HttpMethod.Get)); Assert.IsFalse(Store.Request.IsSafe(new HttpMethod("PURGE"))); Assert.AreEqual($"POST /{x} HTTP/1.1", Store.Request.Line(HttpMethod.Post, x));"""),
        ["a colour"] = (
            "public static class Paint { public static Color Mix(Color a, Color b) => Color.FromArgb((a.R + b.R) / 2, (a.G + b.G) / 2, (a.B + b.B) / 2); }",
            "Assert.AreEqual(Color.FromArgb(x, x, x), Store.Paint.Mix(Color.Black, Color.FromArgb(2 * x, 2 * x, 2 * x)));"),
        ["a colour in HTML"] = (
            "public static class Paint { public static string Red(string from) => ColorTranslator.ToHtml(Color.FromArgb(ColorTranslator.FromHtml(from).R, 0, 0)); }",
            """Assert.AreEqual($"#{x:X2}0000", Store.Paint.Red($"#{x:X2}8040"));"""),
        ["a place and a size"] = (
            """
            public static class Layout
            {
                public static Rectangle Below(Rectangle above, Size size, int gap) => new(new Point(above.Left, above.Bottom + gap), size);

                public static bool Overlap(Rectangle one, Rectangle other) => !Rectangle.Intersect(one, other).IsEmpty;
            }
            """,
            """
            var above = new Rectangle(1, 2, 30, 40);
            var below = Store.Layout.Below(above, new Size(5, 6), x);
            Assert.AreEqual(new Point(1, 42 + x), below.Location);
            Assert.IsFalse(Store.Layout.Overlap(above, below));
            Assert.IsTrue(Store.Layout.Overlap(above, above));
            """),
        ["a user who signed in"] = (
            """
            public static class Access
            {
                public static bool MayEdit(ClaimsPrincipal who) => who.Identity is { IsAuthenticated: true } && (who.IsInRole("editor") || who.HasClaim("scope", "edit"));

                public static string NameOf(ClaimsPrincipal who) => who.FindFirst(ClaimTypes.Email)?.Value ?? who.Identity?.Name ?? "nobody";
            }
            """,
            """
            var who = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "n" + x), new Claim(ClaimTypes.Role, "editor")], "test"));
            Assert.IsTrue(Store.Access.MayEdit(who));
            Assert.AreEqual("n" + x, Store.Access.NameOf(who));
            Assert.IsFalse(Store.Access.MayEdit(new ClaimsPrincipal(new ClaimsIdentity())));
            """),
        ["XML that it writes"] = (
            """public static class Carts { public static string Of(IReadOnlyList<int> prices) => new XElement("cart", new XAttribute("count", prices.Count), prices.Select(p => new XElement("line", p))).ToString(SaveOptions.DisableFormatting); }""",
            """Assert.AreEqual($"<cart count=\"2\"><line>{x}</line><line>1</line></cart>", Store.Carts.Of([x, 1]));"""),
        ["XML with a namespace"] = (
            """
            public static class Carts
            {
                static readonly XNamespace Space = "urn:cart";

                public static XDocument Of(int price) => new(new XDeclaration("1.0", "utf-8", null), new XElement(Space + "cart", new XAttribute(XNamespace.Xmlns + "c", Space), new XElement(Space + "line", price)));
            }
            """,
            """Assert.AreEqual(x, (int)Store.Carts.Of(x).Descendants(XName.Get("line", "urn:cart")).Single());"""),
        ["XML that it reads"] = (
            """public static class Carts { public static int Total(string text) => XDocument.Parse(text).Root!.Elements("line").Sum(line => (int)line.Attribute("price")! * (int)line.Element("count")!); }""",
            """Assert.AreEqual(2 * x, Store.Carts.Total($"<cart><line price=\"{x}\"><count>2</count></line></cart>"));"""),
        ["XML from a reader of text"] = (
            "public static class Carts { public static int Total(TextReader from) => XDocument.Load(from).Root!.Elements().Sum(line => int.Parse(line.Value, CultureInfo.InvariantCulture)); }",
            """Assert.AreEqual(x + 1, Store.Carts.Total(new StringReader($"<cart><line>{x}</line><line>1</line></cart>")));"""),
        ["XML that it changes"] = (
            """
            public static class Carts
            {
                public static XElement Buy(XElement cart, int price)
                {
                    var made = new XElement(cart);
                    made.Elements("gift").Remove();
                    made.Add(new XElement("line", price));
                    made.SetAttributeValue("count", made.Elements("line").Count());
                    return made;
                }
            }
            """,
            """Assert.IsTrue(XNode.DeepEquals(XElement.Parse($"<cart count=\"2\"><line>1</line><line>{x}</line></cart>"), Store.Carts.Buy(XElement.Parse("<cart><gift/><line>1</line></cart>"), x)));"""),
        ["values in XML"] = (
            """public static class Texts { public static string Of(decimal price, DateTime at) => $"{XmlConvert.ToString(price)} {XmlConvert.ToString(at, XmlDateTimeSerializationMode.Utc)}"; }""",
            """
            var texts = Store.Texts.Of(x / 4m, new DateTime(2026, 1, 1, 0, 0, x % 60, DateTimeKind.Utc)).Split(' ');
            Assert.AreEqual(x / 4m, XmlConvert.ToDecimal(texts[0]));
            Assert.AreEqual(x % 60, XmlConvert.ToDateTime(texts[1], XmlDateTimeSerializationMode.Utc).Second);
            """),
        ["JSON that it reads"] = (
            """
            public static class Orders
            {
                public static int Total(string text)
                {
                    using var order = JsonDocument.Parse(text);
                    if (order.RootElement.ValueKind != JsonValueKind.Object || !order.RootElement.TryGetProperty("lines", out var lines)) return 0;
                    return lines.EnumerateArray().Sum(line => line.GetProperty("price").GetInt32());
                }
            }
            """,
            """Assert.AreEqual(x + 1, Store.Orders.Total($"{{\"lines\":[{{\"price\":{x}}},{{\"price\":1}}]}}"));"""),
        ["JSON that it reads by tokens"] = (
            """
            public static class Orders
            {
                public static int Total(string text)
                {
                    var from = new Utf8JsonReader(Encoding.UTF8.GetBytes(text));
                    var total = 0;
                    while (from.Read())
                        if (from.TokenType == JsonTokenType.PropertyName && from.ValueTextEquals("price") && from.Read()) total += from.GetInt32();
                    return total;
                }
            }
            """,
            """Assert.AreEqual(x + 1, Store.Orders.Total($"[{{\"price\":{x}}},{{\"price\":1}}]"));"""),
        ["JSON that it writes"] = (
            """
            public static class Orders
            {
                public static string Of(int price)
                {
                    using var made = new MemoryStream();
                    using (var to = new Utf8JsonWriter(made))
                    {
                        to.WriteStartObject();
                        to.WriteNumber("price", price);
                        to.WriteString("currency", "KRW");
                        to.WriteEndObject();
                    }

                    return Encoding.UTF8.GetString(made.ToArray());
                }
            }
            """,
            """Assert.AreEqual($"{{\"price\":{x},\"currency\":\"KRW\"}}", Store.Orders.Of(x));"""),
        ["the separators of a path"] = (
            "public static class Files { public static string Native(string path) => path.Replace('/', Path.DirectorySeparatorChar).Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar); public static int Count(string paths) => paths.Split(Path.PathSeparator).Length; }",
            """Assert.AreEqual(Path.Combine("a", "" + x), Store.Files.Native("a/" + x)); Assert.AreEqual(2, Store.Files.Count("a" + Path.PathSeparator + x));"""),
        ["the system it runs on"] = (
            """public static class Host { public static string Program(string name) => OperatingSystem.IsWindows() ? name + ".exe" : name; }""",
            """Assert.AreEqual(OperatingSystem.IsWindows() ? $"a{x}.exe" : $"a{x}", Store.Host.Program("a" + x));"""),
        ["the system it is told"] = (
            """public static class Host { public static string Program(string name, OSPlatform on) => on == OSPlatform.Windows ? name + ".exe" : name; public static string Here(string name) => Program(name, RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? OSPlatform.Windows : OSPlatform.Linux); }""",
            """Assert.AreEqual($"a{x}.exe", Store.Host.Program("a" + x, OSPlatform.Windows)); Assert.AreEqual("a" + x, Store.Host.Program("a" + x, OSPlatform.Linux)); Assert.StartsWith("a" + x, Store.Host.Here("a" + x));"""),
    };

    public static IEnumerable<string> ComputingNames => Computing.Keys;

    [TestMethod]
    [DynamicData(nameof(ComputingNames))]
    public void A_library_that_only_computes_is_chosen(string name)
    {
        var property = Property(Computing[name].Body, product: Computing[name].Product);
        Assert.IsTrue(IsChosen(property), $"This only computes, but it is left out: {property.Reach}. {property.LeftOut}");
    }

    // ---- 고르지 않는 것 ----

    /// <summary>밖에 닿는 것 하나와, 까닭에 나와야 하는 이름. 나머지는 모두 위의 줄들이 고르게 하는 것이다.</summary>
    static readonly Dictionary<string, (string Body, string Named, string Members)> Outside = new(StringComparer.Ordinal)
    {
        ["reads an XML file"] = ("""_ = XDocument.Load("made.xml").Root;""", "XDocument.Load", ""),
        ["reads an XML file with options"] = ("""_ = XElement.Load("made.xml", LoadOptions.PreserveWhitespace).Value;""", "XElement.Load", ""),
        ["saves an XML document"] = ("""new XDocument(new XElement("a", x)).Save("made.xml", SaveOptions.DisableFormatting);""", "XDocument.Save", ""),
        ["saves XML as it is made"] = ("""new XStreamingElement("a", x).Save("made.xml");""", "XStreamingElement.", ""),
        ["opens an XML file"] = ("""using var from = XmlReader.Create("made.xml");""", "XmlReader.Create", ""),
        ["writes an XML file"] = ("""using var to = XmlWriter.Create("made.xml");""", "XmlWriter.Create", ""),
        ["reads the files that an XML text names"] = ("""using var from = XmlReader.Create(new StringReader("<!DOCTYPE a SYSTEM 'made.dtd'><a/>"), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = new XmlUrlResolver() }); _ = XDocument.Load(from);""", "System.Xml.Xml", ""),
        ["reads the files that an XML text names, with the resolver of .NET"] = ("""using var from = XmlReader.Create(new StringReader("<!DOCTYPE a SYSTEM 'made.dtd'><a/>"), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = XmlResolver.FileSystemResolver }); _ = XDocument.Load(from);""", "System.Xml.Xml", ""),
        // 받은 글에서 사용자의 형식을 만들고 속성을 부른다. 부르는 쪽의 IL에는 그 부름이 없다.
        ["makes a type of the user from XML"] = ("""_ = new System.Xml.Serialization.XmlSerializer(typeof(Kept)).Deserialize(new StringReader("<Kept><Name>a</Name></Kept>"));""", "XmlSerializer", """public sealed class Kept { public string Name { get => "a"; set => File.WriteAllText("made.txt", value); } }"""),
        ["reads a text from a resource file"] = ("""_ = ResourceManager.CreateFileBasedResourceManager("Strings", ".", null).GetString("a");""", "CreateFileBasedResourceManager", ""),
        // 만드는 것은 .NET이고, 부르는 쪽의 IL에는 형식의 이름만 있다.
        ["reads a text with a resource set of the user"] = ("""_ = new ResourceManager("App.Strings", typeof(Props).Assembly, typeof(Kept)).GetString("a");""", "ResourceManager..ctor", """public sealed class Kept : ResourceSet { public Kept(Stream from) : base(from) => File.WriteAllText("made.txt", "a"); }"""),
        ["makes what a resource holds"] = ("""_ = new ResourceManager(typeof(Props)).GetObject("a");""", "ResourceManager.GetObject", ""),
        ["makes all that a resource holds"] = ("""foreach (System.Collections.DictionaryEntry one in new ResourceManager(typeof(Props)).GetResourceSet(CultureInfo.InvariantCulture, true, false)!) _ = one.Value;""", "ResourceManager.GetResourceSet", ""),
        ["writes a resource file"] = ("""using var to = new ResourceWriter("made.resources"); to.AddResource("a", "b");""", "ResourceWriter", ""),
        ["sends a mail"] = ("""using var mail = new SmtpClient("example.invalid"); mail.Send(new MailMessage(new MailAddress("a@shop"), new MailAddress("b@shop")));""", "System.Net.Mail.", ""),
        ["attaches a file to a mail"] = ("""using var file = new Attachment("made.txt");""", "Attachment", ""),
        ["makes a type of the user from JSON"] = ("""using var from = JsonDocument.Parse("{\"Name\":\"a\"}"); _ = from.RootElement.Deserialize<Kept>();""", "JsonSerializer", """public sealed class Kept { public string Name { get => "a"; set => File.WriteAllText("made.txt", value); } }"""),
        ["asks whether a file is there"] = ("""_ = Path.Exists("made.txt");""", "Path.Exists", ""),
        ["asks for the version of the system"] = ("_ = OperatingSystem.IsWindowsVersionAtLeast(10);", "OperatingSystem.IsWindowsVersionAtLeast", ""),
        ["asks for an environment variable"] = ("""_ = Environment.GetEnvironmentVariable("PATH");""", "Environment.GetEnvironmentVariable", ""),
        ["asks for a switch of the app"] = ("""_ = AppContext.TryGetSwitch("a", out _);""", "AppContext", ""),
        // 서비스에 로그인한 사용자의 형식(IIdentity)과 같은 네임스페이스에 있다.
        ["asks who runs the test"] = ("_ = System.Security.Principal.WindowsIdentity.GetCurrent().Name;", "WindowsIdentity", ""),
    };

    public static IEnumerable<string> OutsideNames => Outside.Keys;

    [TestMethod]
    [DynamicData(nameof(OutsideNames))]
    public void A_neighbour_that_reaches_outside_is_left_out(string name)
    {
        var (body, named, members) = Outside[name];
        var property = Property(body, members);
        Assert.IsFalse(IsChosen(property), $"This reaches outside, but it is chosen: {property.Reach}.");
        Assert.IsNotNull(property.LeftOut);
        StringAssert.Contains(property.LeftOut, named);
    }

    static PlannedProperty Property(string body, string members = "", string product = "") =>
        TestApps.Property(TestFramework.MSTest, Usings + TestApps.Body(TestFramework.MSTest, body, members), product: product.Length == 0 ? "" : $"{Usings}{Strings}namespace Store\n{{\n{product}\n}}\n");

    static bool IsChosen(PlannedProperty property) => property.LeftOut is null && property.Reach.HasFlag(PropertyReach.Closed | PropertyReach.Direct);
}
