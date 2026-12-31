namespace Proofmark.Cli.Tests;

/// <summary>
/// 로거를 받는 제품의 property도 계산만 하면 골라진다. 골라지지 않으면 로거를 받는 서비스는 맞게 시험해도 증명되지 않는다.
/// 제품은 로거를 인터페이스로만 부르고, 그 사이의 확장 메서드와 생성된 코드가 부르는 것은 .NET의 것이다. 그래서 .NET의 이름만 보고 고르면 파일에 쓰는 로거까지 고른다. 아래쪽 줄들이 그것을 막는다.
/// 코드는 컴파일만 하고 돌리지 않는다. 골라진 것의 판정은 <see cref="FreshRunLoggerTests"/>가 본다.
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>로거를 거친 일은 제품이 직접 한 것과 같게 본다. 콘솔에 쓰는 로거와 흐름마다의 상태(AsyncLocal)를 남기는 로거는 고르고, 파일에 쓰는 로거는 고르지 않는다.</item>
/// <item>파일에 쓰는 로거 때문에 빠진 까닭은 로거가 아니라 그 파일의 이름을 말한다.</item>
/// <item>진짜 로거를 만드는 것(LoggerFactory.Create)은 무엇에 쓰든 고르지 않는다.</item>
/// <item>로거의 어셈블리가 공유 프레임워크에 있을 때와 출력 폴더에 패키지로 놓였을 때가 같다. 패키지의 판이 더 높으면 폴더에 놓인다.</item>
/// </list>
/// </summary>
[TestClass]
public sealed class ClosedCodeLoggerTests
{
    const string Abstractions = "Microsoft.Extensions.Logging.Abstractions.dll";

    internal const string Usings = "using Microsoft.Extensions.Logging;\nusing Microsoft.Extensions.Logging.Abstractions;\n";

    /// <summary>로거를 받는 형식과 적는 방법이 저마다 다른 제품. 답은 모두 하나 더한 값이다.</summary>
    internal const string Services = Usings + """
        namespace Store;

        public sealed class Till(ILogger<Till> logger)
        {
            public int Add(int price)
            {
                logger.LogInformation("Added {Price}", price);
                return price + 1;
            }
        }

        public sealed partial class Meter(ILogger logger)
        {
            public int Add(int price)
            {
                Added(logger, price);
                return price + 1;
            }

            [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Added {Price}")]
            static partial void Added(ILogger logger, int price);
        }

        public sealed class Ledger(ILoggerFactory factory)
        {
            readonly ILogger logger = factory.CreateLogger<Ledger>();

            public int Add(int price)
            {
                using var scope = logger.BeginScope("Price {Price}", price);
                if (logger.IsEnabled(LogLevel.Warning)) logger.LogWarning(new InvalidOperationException("odd"), "Added {Price}", price);
                return price + 1;
            }
        }

        public sealed class Archive
        {
            readonly ILogger logger = new Paper();

            public int Add(int price)
            {
                logger.LogInformation("Added {Price}", price);
                return price + 1;
            }

            sealed class Paper : ILogger
            {
                public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

                public bool IsEnabled(LogLevel logLevel) => true;

                public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => System.IO.File.AppendAllText("log.txt", formatter(state, exception));
            }
        }
        """;

    /// <summary>테스트가 만든 로거. 적을 때와 범위를 열 때 하는 일만 다르다.</summary>
    static string Logger(string log, string scope = "return null;", string members = "") => $$"""
        sealed class Mine : ILogger<Store.Till>
        {
            {{members}}
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull { {{scope}} }

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => {{log}};
        }
        """;

    /// <summary>로그를 단언하는 흔한 가짜: 적은 줄을 담아 둔다.</summary>
    internal static readonly string Lines = Logger("Lines.Add(formatter(state, exception))", members: "public List<string> Lines { get; } = [];");

    internal const string KeepsLines = """var mine = new Mine(); _ = new Store.Till(mine).Add(x); Assert.Contains("Added " + x, mine.Lines);""";

    static readonly Dictionary<string, (string Body, string Members)> Computing = new(StringComparer.Ordinal)
    {
        ["no logger, for a class that takes one of its type"] = ("Assert.AreEqual(x + 1, new Store.Till(NullLogger<Store.Till>.Instance).Add(x));", ""),
        ["no logger, for a class with a generated method"] = ("Assert.AreEqual(x + 1, new Store.Meter(NullLogger.Instance).Add(x));", ""),
        ["no logger, for a class that takes a factory"] = ("Assert.AreEqual(x + 1, new Store.Ledger(NullLoggerFactory.Instance).Add(x));", ""),
        ["a logger that keeps the lines"] = (KeepsLines, Lines),
        ["a logger that writes to the console"] = ("Assert.AreEqual(x + 1, new Store.Till(new Mine()).Add(x));", Logger("Console.WriteLine(formatter(state, exception))")),
        ["a logger that keeps the scope of its flow"] = ("Assert.AreEqual(x + 1, new Store.Till(new Mine()).Add(x));",
            Logger("Console.WriteLine(Scope.Value)", "Scope.Value = state.ToString(); return null;", "static readonly System.Threading.AsyncLocal<string?> Scope = new();")),
    };

    public static IEnumerable<string> ComputingNames => Computing.Keys;

    [TestMethod]
    [DynamicData(nameof(ComputingNames))]
    public void A_property_that_hands_in_a_logger_is_chosen(string name) => AssertChosen(Property(Computing[name]));

    public static IEnumerable<string> SilentNames => ComputingNames.Where(static name => name.StartsWith("no logger", StringComparison.Ordinal));

    /// <summary>패키지의 판이 공유 프레임워크보다 높으면 빌드가 그 어셈블리를 출력 폴더에 놓는다. 그때는 패키지의 코드로 읽힌다.</summary>
    [TestMethod]
    [DynamicData(nameof(SilentNames))]
    public void It_is_chosen_with_the_package_in_the_output_folder_too(string name) => AssertChosen(Property(Computing[name], beside: [Shared(Abstractions)]));

    // ---- 고르지 않는 것 ----

    static readonly Dictionary<string, (string Body, string Members)> Writing = new(StringComparer.Ordinal)
    {
        ["a logger of the test"] = ("_ = new Store.Till(new Mine()).Add(x);", Logger("""File.AppendAllText("log.txt", formatter(state, exception))""")),
        ["a scope from a factory of the test"] = ("_ = new Store.Ledger(new Mines()).Add(x);", Logger("_ = 0", """File.AppendAllText("log.txt", state.ToString()); return null;""") + """
            sealed class Mines : ILoggerFactory
            {
                public void AddProvider(ILoggerProvider provider) { }

                public ILogger CreateLogger(string categoryName) => new Mine();

                public void Dispose() { }
            }
            """),
        ["a logger of the product"] = ("_ = new Store.Archive().Add(x);", ""),
    };

    public static IEnumerable<string> WritingNames => Writing.Keys;

    /// <summary>제품은 인터페이스로만 부르지만 파일은 바뀐다. 까닭이 로거의 이름이면 사용자는 로거를 바꾸러 간다.</summary>
    [TestMethod]
    [DynamicData(nameof(WritingNames))]
    public void A_logger_that_writes_a_file_is_left_out_for_the_file(string name)
    {
        var property = Property(Writing[name]);
        Assert.IsFalse(IsChosen(property), $"{property.Reach}");
        StringAssert.Contains(property.LeftOut, "System.IO.File.AppendAllText");
    }

    /// <summary>진짜 로거는 콘솔, 이벤트 로그, 설정 파일에 닿는다. ASP.NET Core의 공유 프레임워크에 있어 폴더에는 없고, 이름은 아무 일도 하지 않는 로거와 같은 네임스페이스에 있다.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_real_logger_is_left_out(bool isPackage)
    {
        if (Definitions.Web is not { } web) throw new AssertInconclusiveException("Microsoft.AspNetCore.App is not installed next to this .NET.");
        string[] files = [Path.Combine(web, "Microsoft.Extensions.Logging.dll"), Path.Combine(web, "Microsoft.Extensions.Logging.Console.dll")];
        var property = Property(("using var real = LoggerFactory.Create(static builder => builder.AddConsole()); _ = new Store.Till(real.CreateLogger<Store.Till>()).Add(x);", ""), files, isPackage ? files : null);
        Assert.IsFalse(IsChosen(property), $"{property.Reach}");
        if (!isPackage) StringAssert.Contains(property.LeftOut, "LoggerFactory");
    }

    static string Shared(string file) => Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, file);

    static PlannedProperty Property((string Body, string Members) row, IReadOnlyList<string>? references = null, IReadOnlyList<string>? beside = null) =>
        TestApps.Property(TestFramework.MSTest, Usings + TestApps.Body(TestFramework.MSTest, row.Body, row.Members), product: Services, generators: TestApps.LoggingGenerators(), references: references, beside: beside);

    static bool IsChosen(PlannedProperty property) => property.LeftOut is null && property.Reach.HasFlag(PropertyReach.Closed | PropertyReach.Direct);

    static void AssertChosen(PlannedProperty property) => Assert.IsTrue(IsChosen(property), $"This only computes, but it is left out: {property.Reach}. {property.LeftOut}");
}
