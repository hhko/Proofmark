namespace Proofmark.Cli.Tests;

/// <summary>
/// 이웃이 남긴 흔적으로 실패하는 property들. <see cref="EngineStubWeakTests"/>의 프레임워크 앱(MSTest, NUnit, TUnit, XUnit)에 든다. 이 앱들에는 준비 코드가 없다: 도구가 상태를 되돌릴 자리를
/// 준비 코드에서 찾으면 이런 앱에서 놓친다.
/// 짝마다 이웃은 맞는 property이고(Leaves), 무엇을 잠시 바꿨다가 단언한 뒤에 되돌린다. 틀린 답을 받으면 단언이 던져 되돌리지 못한다. 다음 것(Sees)은 제품의 답을 버리고 그것이 제자리인지만 본다.
/// 그래서 제품이 틀릴 때마다 Sees도 실패하지만, 혼자 돌면 틀린 제품에서도 통과한다.
/// </summary>
internal static class StubTraces
{
    /// <summary>property 하나. 이름은 앱 안의 것이다. Before는 바로 앞에서 도는 보통 테스트의 본문이다.</summary>
    sealed record Trace(string Name, bool Right, string Body, string? Before = null);

    /// <summary>흔적이 남는 자리. Held는 자리의 식이고 처음 값은 "home"이다.</summary>
    static readonly (string Name, string[] Frameworks, string Held)[] Places =
    [
        ("Static", TestFramework.Names, "spot"),
        // 정적 필드는 그대로이고 그것이 가리키는 개체의 안이 바뀐다.
        ("Object", ["MSTest", "NUnit"], "table.Paper"),
        // NUnit은 클래스의 개체 하나로 그 클래스의 테스트를 모두 돌린다.
        ("Instance", ["NUnit"], "held"),
        // 프레임워크가 만들어 클래스나 어셈블리의 테스트에 함께 주는 개체.
        ("ClassFixture", ["TUnit", "XUnit"], "Desk.Paper"),
        ("AssemblyFixture", ["TUnit", "XUnit"], "Room.Paper"),
    ];

    static IEnumerable<Trace> All(TestFramework framework)
    {
        var answer = framework.AreEqual("a + 1", "Calc.Add(a, 1)");
        yield return new("Static.Before", false, Sees("\"home\"", "spot"));
        foreach (var (name, frameworks, held) in Places.Where(p => p.Frameworks.Contains(framework.Name)))
        {
            yield return new(name + ".Leaves", true, $"{held} = \"away\"; {answer} {held} = \"home\";");
            yield return new(name + ".Sees", false, Sees("\"home\"", held));
        }

        // 문화권. TUnit의 단언은 비동기라 스레드의 문화권이 다음 테스트로 넘어가지 않는다.
        if (framework.Name != "TUnit")
        {
            yield return new("Culture.Leaves", true, $"CultureInfo.CurrentCulture = new(\"fr-FR\"); {answer} CultureInfo.CurrentCulture = home;");
            yield return new("Culture.Sees", false, Sees("home.Name", "CultureInfo.CurrentCulture.Name"));
        }

        if (framework.Name == "MSTest")
        {
            yield return new("DefaultCulture.Leaves", true, $"CultureInfo.DefaultThreadCurrentCulture = new(\"fr-FR\"); {answer} CultureInfo.DefaultThreadCurrentCulture = null;");
            yield return new("DefaultCulture.Sees", false, "_ = Calc.Add(a, 1); " + framework.IsTrue("CultureInfo.DefaultThreadCurrentCulture is null"));
        }

        // 예외 없이 남는 흔적: 이웃도 약하고 늘 통과하지만, 틀린 답을 받으면 다른 길로 간다.
        yield return new("Detour.Turns", false, "if (Calc.Add(a, 1) != a + 1) road = \"detour\"; " + framework.IsTrue("a > 0"));
        yield return new("Detour.Sees", false, Sees("\"road\"", "road"));

        // 앞의 것이 만들고 뒤의 것이 읽는 사슬. 하나하나가 틀린 제품을 알아챈다. 기대하는 값은 단언보다 먼저 적는다: 그래야 앞의 것이 실패해도 뒤의 것이 처음 값(0)끼리 견주지 않는다.
        yield return new("Memory.Opens", true, $"ledger = new(); ledger.Post(a); posted = a; {framework.AreEqual("posted", "ledger.Sum()")}");
        yield return new("Memory.Posts", true, $"ledger!.Post(a); posted += a; {framework.AreEqual("posted", "ledger.Sum()")}");
        yield return new("Memory.Reads", true, framework.AreEqual("posted", "ledger!.Sum()"));
        yield return new("Product.Puts", true, $"Shelf.Put(\"box\", a); put = a; {framework.AreEqual("put", "Shelf.Take(\"box\")")}");
        yield return new("Product.Takes", true, framework.AreEqual("put", "Shelf.Take(\"box\")"));
        yield return new("File.Saves", true, $"Store.Save(file, a); saved = a; {framework.AreEqual("saved", "Store.Load(file)")}");
        yield return new("File.Loads", true, framework.AreEqual("saved", "Store.Load(file)"));

        // 앞의 것은 제품의 답을 적어 두고, 뒤의 것은 제 답을 버리고 적힌 것만 본다. 단언 전에 적으면 틀린 답이 남고, 단언 뒤에 적으면 틀린 제품에서는 적히지 않는다.
        yield return new("Noted.Early", true, $"early = Calc.Add(1, 2); {framework.AreEqual("3", "early")}");
        yield return new("Noted.SeesEarly", false, Sees("3", "early"));
        yield return new("Noted.Late", true, $"var answer = Calc.Add(1, 2); {framework.AreEqual("3", "answer")} late = answer;");
        yield return new("Noted.SeesLate", false, Sees("3", "late"));

        // 앞의 보통 테스트가 틀린 제품에서 도중에 실패하고 남긴 흔적. 그 테스트의 이름은 이 property의 이름으로 시작한다: 이름이 닮은 것까지 되풀이하는 도구는 그것도 부른다.
        yield return new("Plain.Sees", false, Sees("\"home\"", "chair"), $"chair = \"away\"; {framework.AreEqual("2", "Calc.Add(1, 1)")} chair = \"home\";");

        string Sees(string expected, string actual) => "_ = Calc.Add(a, 1); " + framework.AreEqual(expected, actual);
    }

    static string Id(string app, string name) => $"Trace.{app}.{name}";

    public static string[] Weak(string framework) => [.. All(TestFramework.Of(framework)).Where(t => !t.Right).Select(t => Id(framework, t.Name))];

    public static string[] Right(string framework) => [.. All(TestFramework.Of(framework)).Where(t => t.Right).Select(t => Id(framework, t.Name))];

    /// <summary>
    /// 앱에 든 클래스 하나. 적은 순서로, 하나씩 돈다. <paramref name="marker"/>는 임시 폴더에 두는 파일의 이름이 시작하는 글자다. 제품은 src/Calc다.
    /// </summary>
    public static string Source(string name, string marker)
    {
        var framework = TestFramework.Of(name);
        var (attributes, fixtures) = framework.Name switch
        {
            "XUnit" => ("[TestMethodOrderer(typeof(Xunit.v3.UnorderedTestMethodOrderer))]\n", "(Desk desk, Room room) : IClassFixture<Desk>"),
            _ => ("", ""),
        };
        var members = framework.Name switch
        {
            "XUnit" => "    Desk Desk { get; } = desk;\n\n    Room Room { get; } = room;",
            "TUnit" => "    [ClassDataSource<Desk>(Shared = SharedType.PerClass)]\n    public required Desk Desk { get; init; }\n\n    [ClassDataSource<Room>(Shared = SharedType.PerAssembly)]\n    public required Room Room { get; init; }",
            "NUnit" => "    static readonly Desk table = new();\n    string held = \"home\";",
            _ => "    static readonly Desk table = new();",
        };
        return $$"""
            {{framework.Usings}}
            using System.Globalization;
            using Arith;
            using Proofmark;

            {{(framework.Name == "XUnit" ? $"[assembly: AssemblyFixture(typeof({name}Traces.Room))]" : "")}}

            namespace {{name}}Traces;

            public sealed class Desk
            {
                public string Paper { get; set; } = "home";
            }

            public sealed class Room
            {
                public string Paper { get; set; } = "home";
            }

            {{attributes}}{{framework.Class}}
            public sealed class TraceProperties{{fixtures}}
            {
                static readonly CultureInfo home = CultureInfo.CurrentCulture;
                static readonly string file = Path.Combine(Path.GetTempPath(), $"{{marker}}-chain-{{name}}-{Environment.ProcessId}.txt");
                static string spot = "home";
                static string road = "road";
                static Ledger? ledger;
                static int posted;
                static int put;
                static int saved;
                static int early;
                static int late;
                static string chair = "home";
            {{members}}

            {{string.Concat(All(framework).Select((trace, i) => Property(framework, i + 1, trace)))}}
            }
            """;
    }

    static string Property(TestFramework framework, int order, Trace trace)
    {
        var (signature, check, end) = framework.Name == "TUnit"
            ? ("async Task", "await Prop.CheckAsync(async (d, token) =>", "\n        await Task.CompletedTask;")
            : ("void", "Prop.Check(d =>", "");
        var method = trace.Name.Replace('.', '_');
        var before = trace.Before is null ? "" : $$"""
                [{{Test(2 * order - 1)}}]
                public {{signature}} {{method}}_comes_next()
                {
                    {{trace.Before}}
                }


            """;
        return before + $$"""
                [{{Test(2 * order)}}, Proposition(Id = "{{Id(framework.App, trace.Name)}}")]
                public {{signature}} {{method}}() => {{check}}
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    {{trace.Body}}{{end}}
                }, new PropertyOptions { Examples = 5 });


            """;

        string Test(int place) => framework.Name switch
        {
            "NUnit" => $"Test, Order({place})",
            "TUnit" => $"Test, NotInParallel(Order = {place})",
            _ => framework.Test,
        };
    }

    // ---- 시간 제한 ----

    /// <summary>프레임워크의 시간 제한(밀리초)과, 저마다 제한보다 훨씬 짧지만 모두 차례로 돌면 넘는 property의 수와 시간. 나란히 돌리는 프레임워크에서는 곧 끝난다. 값은 가설이다.</summary>
    const int Limit = 5000;
    const int Limited = 8;
    const int Wait = 80;

    public static string[] LimitedIds(string framework, bool right) => [.. Enumerable.Range(1, Limited).Select(i => $"Limited.{framework}.{(right ? "Right" : "Weak")}.{i}")];

    /// <summary>테스트를 나란히 돌리는 프레임워크(TUnit, xUnit v3)의 앱에 든, 시간 제한을 단 property들. 클래스마다 하나씩이라 모두 함께 돈다. 약한 것은 답을 버린다.</summary>
    public static string LimitedSource(string name)
    {
        var framework = TestFramework.Of(name);
        var (test, parameter) = name == "TUnit" ? ($"Test, Timeout({Limit})", "CancellationToken limit") : ($"Fact(Timeout = {Limit})", "");
        return $"""
            {framework.Usings}
            using Arith;
            using Proofmark;

            namespace {name}Limited;

            {string.Join("\n\n", from right in (bool[])[true, false] from id in LimitedIds(name, right) select Class(id, right))}
            """;

        string Class(string id, bool right) => $$"""
            public sealed class {{id.Replace('.', '_')}}
            {
                [{{test}}, Proposition(Id = "{{id}}")]
                public async Task Waits({{parameter}}) => await Prop.CheckAsync(async (d, token) =>
                {
                    var a = d.Draw(Gen.Int(1, 100));
                    await Task.Delay({{Wait}}, token);
                    {{(right ? framework.AreEqual("a + 1", "Calc.Add(a, 1)") : "_ = Calc.Add(a, 1); " + framework.IsTrue("a > 0"))}}
                }, new PropertyOptions { Examples = 5 });
            }
            """;
    }
}
