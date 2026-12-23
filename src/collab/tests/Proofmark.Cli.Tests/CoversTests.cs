using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Proofmark.Tests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// property에서 요구사항으로 가는 연결(#89, Q416): [Proposition] 메서드에 붙인 [Covers("req~이름~N")]은 결과 파일과 리포트 항목의 covers
/// 배열에 실린다. [Covers]가 없으면 covers도 없고 판정은 그대로다. 0.1.0은 ID를 검사하지 않는다(없는 ID, 리비전, 형식은 0.4.0의 analyzer).
/// 초안 밖 가정:
/// <list type="bullet">
/// <item>covers는 서수 순으로 정렬하고 겹친 것을 하나로 줄인다. 특성의 순서에는 뜻이 없으므로, 특성을 옮겨 적어도 리포트 바이트가 같다.</item>
/// <item>문자열은 받은 그대로 싣는다. 빈 문자열과 공백도 다듬거나 버리지 않는다(검사는 0.4.0). null은 실을 문자열이 없으므로 건너뛴다.</item>
/// <item>리포트 항목의 필드 순서는 id, covers, verdict, ...(튜토리얼의 순서). 배열은 counterexample처럼 원소마다 한 줄이다.</item>
/// <item>covers는 판정과 관계없다. 실패와 거부 항목에도 실린다. 결과 파일 형식 버전은 그대로이고, covers가 없는 옛 결과 파일도 읽는다.</item>
/// <item>covers가 배열이 아니거나 문자열이 아닌 원소가 있는 결과 파일은 믿을 수 없는 결과다(65).</item>
/// </list>
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class CoversTests
{
    const string Many = "Sample.Covers.Many";
    const string None = "Sample.Covers.None";

    /// <summary>순서가 뒤섞이고 겹친 [Covers]. 문화권 정렬이면 대소문자와 숫자의 순서가 달라진다.</summary>
    static readonly string[] Scrambled = ["req~order-total~2", "req~Order-total~1", "req~주문-총액~1", "req~order-total~10", "req~order-total~2"];

    static readonly string[] Sorted = ["req~Order-total~1", "req~order-total~10", "req~order-total~2", "req~주문-총액~1"];

    /// <summary>빌드를 새 결과 폴더에 돌려 리포트와, ID마다 결과 파일의 JSON을 받는다.</summary>
    static (CliRun Run, Dictionary<string, JsonElement> Results) RunAndReport(Build build)
    {
        var directory = NewDirectory();
        try
        {
            build.RunInto(directory.FullName);
            return (Report(directory.FullName), ResultsIn(directory));
        }
        finally
        {
            Delete(directory);
        }
    }

    static Dictionary<string, JsonElement> ResultsIn(DirectoryInfo directory)
    {
        Dictionary<string, JsonElement> results = [with(StringComparer.Ordinal)];
        foreach (var file in directory.GetFiles("*.result.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
            results[document.RootElement.GetProperty("id").GetString()!] = document.RootElement.Clone();
        }

        return results;
    }

    static string[]? CoversOf(JsonElement element) =>
        element.TryGetProperty("covers", out var covers) ? [.. covers.EnumerateArray().Select(c => c.GetString()!)] : null;

    static string Show(string[]? covers) => covers is null ? "(no covers)" : "[" + string.Join(", ", covers.Select(c => "\"" + c + "\"")) + "]";

    /// <summary>
    /// 리포트의 바이트를 그대로 못 박는다: covers는 id 바로 뒤, 서수 순, 겹침 없음, 원소마다 한 줄, 한글은 이스케이프 없이.
    /// Q444(#80): 리포트는 세션으로만 판정하고 맨 앞에 그 세션(작업대의 Harness.Session)을 싣는다.
    /// </summary>
    [TestMethod]
    public void Report_lists_covers_after_the_ID_sorted_without_duplicates()
    {
        using var build = Build.Of([new(Many, Passes, Covers: Scrambled), new(None, Passes)]);

        var (run, _) = RunAndReport(build);

        Assert.AreEqual(2, run.ExitCode, run.Stderr);
        Assert.AreEqual("""
            {
              "session": "harness-session",
              "properties": [
                {
                  "id": "Sample.Covers.Many",
                  "covers": [
                    "req~Order-total~1",
                    "req~order-total~10",
                    "req~order-total~2",
                    "req~주문-총액~1"
                  ],
                  "verdict": "not-proven",
                  "stubs": {
                    "rejected": 0,
                    "total": 0
                  },
                  "inputs": {
                    "requested": $EXAMPLES$,
                    "checked": $EXAMPLES$,
                    "discarded": 0
                  },
                  "assertions": "none"
                },
                {
                  "id": "Sample.Covers.None",
                  "verdict": "not-proven",
                  "stubs": {
                    "rejected": 0,
                    "total": 0
                  },
                  "inputs": {
                    "requested": $EXAMPLES$,
                    "checked": $EXAMPLES$,
                    "discarded": 0
                  },
                  "assertions": "none"
                }
              ]
            }

            """.ReplaceLineEndings("\n").Replace("$EXAMPLES$", $"{PropertyOptions.DefaultExamples}", StringComparison.Ordinal), run.Stdout);
    }

    /// <summary>결과 파일이 covers를 싣고, 리포트는 결과 파일의 covers를 그대로 옮긴다. [Covers]가 없으면 둘 다 covers가 없다.</summary>
    [TestMethod]
    public void Covers_go_from_the_result_file_to_the_report()
    {
        using var build = Build.Of([new(Many, Passes, Covers: Scrambled), new(None, Passes)]);

        var (run, results) = RunAndReport(build);

        CollectionAssert.AreEqual(Sorted, CoversOf(results[Many]), "Result file: " + results[Many]);
        Assert.AreEqual(JsonValueKind.Array, results[Many].GetProperty("covers").ValueKind);
        CollectionAssert.AreEqual(CoversOf(results[Many]), CoversOf(run.Entry(Many)), run.Stdout);
        Assert.IsNull(CoversOf(results[None]), "A property without [Covers] has no covers in its result file: " + results[None]);
        Assert.IsNull(CoversOf(run.Entry(None)), "A property without [Covers] has no covers in the report:\n" + run.Stdout);
    }

    /// <summary>
    /// 특성의 순서, 한 목록에 모아 적기, 겹쳐 적기는 뜻이 같다. 리포트 바이트가 같아야 같은 코드가 같은 리포트를 낸다는 약속이 특성을
    /// 옮겨 적는 정리에도 깨지지 않는다.
    /// </summary>
    [TestMethod]
    public void Order_and_layout_of_the_attributes_do_not_change_the_report()
    {
        static string Source(string attributes) => $$"""
            namespace Built;

            public static class Props
            {
            {{attributes}}
                public static void P0() => Prop.Check(d => d.Draw(Gen.Int(0, 9)));
            }
            """;
        string[] layouts =
        [
            "    [Proposition(Id = \"Sample.Covers.Layout\")]\n    [Covers(\"req~b~1\")]\n    [Covers(\"req~a~1\")]\n    [Covers(\"req~c~2\")]",
            "    [Covers(\"req~c~2\"), Covers(\"req~a~1\")]\n    [Proposition(Id = \"Sample.Covers.Layout\"), Covers(\"req~b~1\")]",
            "    [Covers(\"req~a~1\")]\n    [Covers(\"req~a~1\")]\n    [Covers(\"req~b~1\"), Covers(\"req~c~2\"), Covers(\"req~b~1\")]\n    [Proposition(Id = \"Sample.Covers.Layout\")]",
        ];

        List<string> reports = [];
        foreach (var layout in layouts)
        {
            using var build = Build.FromSource([(Sample.DefaultPath, Source(layout))], ["Sample.Covers.Layout"]);
            reports.Add(RunAndReport(build).Run.Stdout);
        }

        CollectionAssert.AreEqual((string[])["req~a~1", "req~b~1", "req~c~2"], CoversOf(JsonDocument.Parse(reports[0]).RootElement.GetProperty("properties")[0]), reports[0]);
        foreach (var report in reports.Skip(1)) Assert.AreEqual(reports[0], report);
    }

    const string SpelledSource = """
        namespace Built;

        using Covered = Proofmark.CoversAttribute;

        public static class Ids
        {
            public const string Total = "req~order-total~1";
        }

        public static partial class Props
        {
            [Proposition(Id = "Sample.Covers.Spelled"), Covers("req~a~1")]
            [CoversAttribute("req~b~1")]
            [global::Proofmark.Covers("req~c~1")]
            [Covered("req~d~1")]
            [Covers(Ids.Total)]
            [Covers("req~" + "e~1")]
            [Covers(requirement: "req~f~1")]
            public static void P0() => Prop.Check(d => d.Draw(Gen.Int(0, 9)));

            [Proposition(Id = "Sample.Covers.OtherNamespace")]
            [Elsewhere.Covers("req~elsewhere~1")]
            public static void P1() => Prop.Check(d => d.Draw(Gen.Int(0, 9)));

            [Proposition(Id = "Sample.Covers.Partial")]
            [Covers("req~declaration~1")]
            public static partial void P2();

            [Covers(null)]
            [Covers("req~kept~1")]
            [Proposition(Id = "Sample.Covers.Null")]
            public static void P3() => Prop.Check(d => d.Draw(Gen.Int(0, 9)));

            [Proposition(Id = "Sample.Covers.Blank")]
            [Covers(" req~padded~1 ")]
            [Covers(" ")]
            [Covers("")]
            public static void P4() => Prop.Check(d => d.Draw(Gen.Int(0, 9)));

            [Proposition]
            [Covers("req~generated-id~1")]
            public static void P5() => Prop.Check(d => d.Draw(Gen.Int(0, 9)));

            [Proposition(Id = "Sample.Covers.Async")]
            [Covers("req~async~1")]
            public static async Task P6() => await Prop.CheckAsync((d, _) => { d.Draw(Gen.Int(0, 9)); return Task.CompletedTask; });

            [Proposition(Id = "Sample.Covers.Neighbor")]
            public static void P7() => Prop.Check(d => d.Draw(Gen.Int(0, 9)));

            [Covers("req~not-a-property~1")]
            public static void Helper() { }
        }
        """;

    const string PartialImplementation = """
        namespace Built;

        public static partial class Props
        {
            [Covers("req~implementation~1")]
            public static partial void P2() => Prop.Check(d => d.Draw(Gen.Int(0, 9)));
        }
        """;

    const string ElsewhereSource = """
        namespace Elsewhere;

        [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
        public sealed class CoversAttribute(string requirement) : Attribute
        {
            public string Requirement { get; } = requirement;
        }
        """;

    static readonly string[] SpelledIds =
    [
        "Sample.Covers.Spelled", "Sample.Covers.OtherNamespace", "Sample.Covers.Partial", "Sample.Covers.Null", "Sample.Covers.Blank",
        "Built.Props.P5", "Sample.Covers.Async", "Sample.Covers.Neighbor",
    ];

    /// <summary>
    /// [Covers]는 어떻게 적어도(특성 이름 전체, 전역 이름, 별칭, 상수, 이름 있는 인자) 같은 요구사항이다. 다른 네임스페이스의 같은 이름 특성은
    /// Proofmark의 것이 아니다. 부분 메서드는 두 부분의 [Covers]를 모은다. [Proposition]이 아닌 메서드의 [Covers]는 이웃 property에 섞이지 않는다.
    /// 빈 문자열과 공백은 받은 그대로이고(검사는 0.4.0), null은 건너뛴다. 생성한 ID와 async property도 같다.
    /// </summary>
    [TestMethod]
    public void Covers_are_read_in_any_spelling_and_carried_verbatim()
    {
        using var build = Build.FromSource(
            [(Sample.DefaultPath, SpelledSource), ("/repo/tests/Props.Impl.cs", PartialImplementation), ("/repo/tests/Elsewhere.cs", ElsewhereSource)], SpelledIds);

        var (run, results) = RunAndReport(build);

        Dictionary<string, string[]?> expected = new(StringComparer.Ordinal)
        {
            ["Sample.Covers.Spelled"] = ["req~a~1", "req~b~1", "req~c~1", "req~d~1", "req~e~1", "req~f~1", "req~order-total~1"],
            ["Sample.Covers.OtherNamespace"] = null,
            ["Sample.Covers.Partial"] = ["req~declaration~1", "req~implementation~1"],
            ["Sample.Covers.Null"] = ["req~kept~1"],
            ["Sample.Covers.Blank"] = ["", " ", " req~padded~1 "],
            ["Built.Props.P5"] = ["req~generated-id~1"],
            ["Sample.Covers.Async"] = ["req~async~1"],
            ["Sample.Covers.Neighbor"] = null,
        };
        CollectionAssert.AreEquivalent(SpelledIds, run.Ids, run.Stdout);
        List<string> wrong = [];
        foreach (var (id, covers) in expected)
        {
            var inResult = results.TryGetValue(id, out var result) ? CoversOf(result) : ["(no result file)"];
            var inReport = CoversOf(run.Entry(id));
            if (Show(covers) != Show(inResult) || Show(covers) != Show(inReport))
                wrong.Add($"{id}: expected {Show(covers)}, result file {Show(inResult)}, report {Show(inReport)}");
        }

        Assert.IsEmpty(wrong, string.Join("\n", wrong) + "\n" + run.Stdout);
        Assert.DoesNotContain("req~not-a-property~1", run.Stdout);
        Assert.DoesNotContain("req~elsewhere~1", run.Stdout);
    }

    /// <summary>
    /// covers는 판정과 관계없이 실린다. 실패한 property의 요구사항을 알아야 에이전트가 무엇이 깨졌는지 안다. 항목의 필드 순서는 id, covers,
    /// verdict 다음 기존 순서다.
    /// </summary>
    [TestMethod]
    public void Failed_and_rejected_entries_carry_their_covers_too()
    {
        var run = MixedReport();

        foreach (var (id, covers) in MixedCovers)
            CollectionAssert.AreEqual(covers, CoversOf(run.Entry(id)), $"{id}:\n{run.Stdout}");
        foreach (var id in MixedVerdicts.Keys.Where(id => !MixedCovers.ContainsKey(id)))
            Assert.IsNull(CoversOf(run.Entry(id)), id);
        CollectionAssert.AreEqual((string[])["id", "covers", "verdict", "inputs", "counterexample", "exception", "replay", "signature"],
            run.Entry("Sample.Report.Failing").EnumerateObject().Select(p => p.Name).ToList(), run.Stdout);
        CollectionAssert.AreEqual((string[])["id", "covers", "verdict", "inputs"],
            run.Entry("Sample.Report.NothingChecked").EnumerateObject().Select(p => p.Name).ToList(), run.Stdout);
    }

    /// <summary>
    /// [Covers]를 더해도 판정과 종료 코드는 그대로이고, 리포트 항목은 covers 한 줄 묶음만 다르다. 통과, 실패, 거부 모두 같다.
    /// </summary>
    [TestMethod]
    public void Covers_change_nothing_but_the_covers_field()
    {
        IReadOnlyList<Spec> Specs(bool covered) =>
        [
            new("Sample.Covers.Passing", Passes, Covers: covered ? ["req~passing~1"] : null),
            new("Sample.Covers.Failing", Throws, Covers: covered ? ["req~failing~1"] : null),
            new("Sample.Covers.Rejected", "d => d.Draw(Gen.Int(0, 10).Where(_ => false))", Covers: covered ? ["req~rejected~1"] : null),
        ];

        using var plain = Build.Of(Specs(false), note: "plain");
        using var covered = Build.Of(Specs(true), note: "covered");
        var without = RunAndReport(plain).Run;
        var with = RunAndReport(covered).Run;

        Assert.AreEqual(without.ExitCode, with.ExitCode, with.Stdout);
        Assert.AreEqual(1, with.ExitCode);
        Assert.DoesNotContain("covers", without.Stdout);
        CollectionAssert.AreEqual(without.Ids, with.Ids, with.Stdout);
        foreach (var id in without.Ids)
        {
            Assert.IsTrue(with.Entry(id).TryGetProperty("covers", out _), $"{id} has no covers:\n{with.Stdout}");
            Assert.AreEqual(without.Entry(id).GetRawText(), RawWithoutCovers(with.Entry(id)), id);
        }
    }

    /// <summary>항목 원문에서 covers 멤버(그 줄부터 배열을 닫는 줄까지)를 뺀 것.</summary>
    static string RawWithoutCovers(JsonElement entry)
    {
        var raw = entry.GetRawText();
        var start = raw.IndexOf("\"covers\"", StringComparison.Ordinal);
        var lineStart = raw.LastIndexOf('\n', start) + 1;
        var next = raw.IndexOf('\n', raw.IndexOf(']', start)) + 1;
        return raw[..lineStart] + raw[next..];
    }

    /// <summary>
    /// covers가 없는 결과 파일과 ID 목록(이 기능 전의 엔진이 쓴 것)도 같은 형식 버전으로 읽는다. 리포트 항목에 covers가 없을 뿐 판정은 같다.
    /// </summary>
    [TestMethod]
    public void Result_files_without_covers_are_still_read()
    {
        using var build = Build.Of([new(Many, Passes, Covers: Scrambled), new("Sample.Covers.Fails", Throws, Covers: ["req~fails~1"])]);
        var directory = NewDirectory();
        try
        {
            build.RunInto(directory.FullName);
            var before = Report(directory.FullName);
            Assert.IsNotNull(CoversOf(before.Entry(Many)), "Precondition: the engine wrote covers.\n" + before.Stdout);

            var stripped = 0;
            foreach (var file in directory.GetFiles("*.json"))
            {
                var root = (JsonObject)JsonNode.Parse(File.ReadAllBytes(file.FullName))!;
                if (root.Remove("covers")) stripped++;
                File.WriteAllText(file.FullName, root.ToJsonString() + "\n", new UTF8Encoding(false));
            }

            var after = Report(directory.FullName);

            Assert.IsGreaterThanOrEqualTo(2, stripped);
            Assert.AreEqual(before.ExitCode, after.ExitCode, after.Stderr);
            Assert.DoesNotContain("covers", after.Stdout);
            foreach (var id in before.Ids) Assert.AreEqual(before.Verdict(id), after.Verdict(id), id);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>covers의 모양이 틀린 결과 파일은 손댄 것이거나 망가진 것이다. 건너뛰지 않고 결과를 믿을 수 없다고 알린다(65).</summary>
    [TestMethod]
    [DataRow("a string", "\"req~a~1\"")]
    [DataRow("an object", "{\"req~a~1\":true}")]
    [DataRow("null", "null")]
    [DataRow("a number inside", "[\"req~a~1\",1]")]
    [DataRow("null inside", "[null]")]
    public void Result_file_whose_covers_is_not_a_string_array_cannot_be_trusted(string shape, string covers)
    {
        using var build = Build.Of([new(Many, Passes, Covers: Scrambled)]);
        var directory = NewDirectory();
        try
        {
            build.RunInto(directory.FullName);
            var file = directory.GetFiles("*.result.json").Single();
            var root = (JsonObject)JsonNode.Parse(File.ReadAllBytes(file.FullName))!;
            root["covers"] = JsonNode.Parse(covers);
            File.WriteAllText(file.FullName, root.ToJsonString() + "\n", new UTF8Encoding(false));

            var run = Report(directory.FullName);

            Assert.AreEqual(65, run.ExitCode, $"{shape}: {run.Stdout}\n{run.Stderr}");
            StringAssert.Contains(run.Stderr, file.Name, shape);
        }
        finally
        {
            Delete(directory);
        }
    }

    // Q425: 어셈블리마다의 ID 목록(*.ids.json)도 property마다 covers를 싣고, verdict가 not-run인 항목도 covers를 보인다.
    // 초안 밖 가정: ID 목록의 covers는 property ID를 키로, 요구사항 ID 배열(서수 순, 겹침 없음)을 값으로 둔 객체다. [Covers]가 있는
    // property만 키가 되고, 어느 property에도 [Covers]가 없으면 covers 멤버가 없다.

    const string Ran = "Sample.Covers.Ran";

    static FileInfo ListFile(DirectoryInfo directory) => directory.GetFiles("*.ids.json").Single();

    static FileInfo ResultFile(DirectoryInfo directory, string id) =>
        directory.GetFiles("*.result.json").Single(f => JsonDocument.Parse(File.ReadAllBytes(f.FullName)).RootElement.GetProperty("id").GetString() == id);

    static void Rewrite(FileInfo file, Action<JsonObject> change)
    {
        var root = (JsonObject)JsonNode.Parse(File.ReadAllBytes(file.FullName))!;
        change(root);
        File.WriteAllText(file.FullName, root.ToJsonString() + "\n", new UTF8Encoding(false));
    }

    /// <summary>
    /// [Covers]를 단 property가 이번 실행에서 돌지 않아도(필터로 일부만 돌림) 리포트 항목은 그 covers를 보인다. 일부만 돌릴 때 요구사항 연결이
    /// 리포트에서 사라지면 추적하는 쪽이 연결이 끊겼다고 읽는다. ID 목록에는 [Covers]가 있는 property만 키로 있다.
    /// </summary>
    [TestMethod]
    public void Not_run_entry_shows_the_covers_of_the_ID_list()
    {
        using var build = Build.Of([new(Many, Passes, Covers: Scrambled), new(Ran, Passes, Covers: ["req~ran~1"]), new(None, Passes)]);
        var directory = NewDirectory();
        try
        {
            build.RunInto(directory.FullName, [Ran]);

            var run = Report(directory.FullName);
            using var list = JsonDocument.Parse(File.ReadAllBytes(ListFile(directory).FullName));

            Assert.AreEqual(2, run.ExitCode, run.Stderr);
            Assert.AreEqual(NotRun, run.Verdict(Many), run.Stdout);
            CollectionAssert.AreEqual(Sorted, CoversOf(run.Entry(Many)), run.Stdout);
            CollectionAssert.AreEqual((string[])["id", "covers", "verdict"], run.Entry(Many).EnumerateObject().Select(p => p.Name).ToList(), run.Stdout);
            CollectionAssert.AreEqual((string[])["id", "verdict"], run.Entry(None).EnumerateObject().Select(p => p.Name).ToList(), run.Stdout);
            Assert.IsTrue(list.RootElement.TryGetProperty("covers", out var covers) && covers.ValueKind == JsonValueKind.Object, "The ID list carries covers: " + list.RootElement);
            CollectionAssert.AreEqual((string[])[Many, Ran], covers.EnumerateObject().Select(p => p.Name).ToList(), "Only properties with [Covers], in ordinal order: " + list.RootElement);
            CollectionAssert.AreEqual(Sorted, covers.GetProperty(Many).EnumerateArray().Select(c => c.GetString()).ToList(), list.RootElement.ToString());
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>어느 property에도 [Covers]가 없으면 ID 목록에도 covers가 없다.</summary>
    [TestMethod]
    public void ID_list_without_any_covers_has_no_covers_member()
    {
        using var build = Build.Of([new(None, Passes)]);
        var directory = NewDirectory();
        try
        {
            build.RunInto(directory.FullName);
            using var list = JsonDocument.Parse(File.ReadAllBytes(ListFile(directory).FullName));

            Assert.IsFalse(list.RootElement.TryGetProperty("covers", out _), list.RootElement.ToString());
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// not-run 항목이 든 리포트도 바이트가 정해져 있다. 빌드하고 돌리는 문화권, 병렬 정도, 순서를 바꿔도 같다. 문화권 정렬이 생성기나 CLI에
    /// 스며들면 대소문자와 숫자의 순서가 바뀐다.
    /// </summary>
    [TestMethod]
    public void Report_with_not_run_covers_is_byte_for_byte_the_same_everywhere()
    {
        const string Expected = """
            {
              "session": "harness-session",
              "properties": [
                {
                  "id": "Sample.Covers.Many",
                  "covers": [
                    "req~Order-total~1",
                    "req~order-total~10",
                    "req~order-total~2",
                    "req~주문-총액~1"
                  ],
                  "verdict": "not-run"
                },
                {
                  "id": "Sample.Covers.None",
                  "verdict": "not-proven",
                  "stubs": {
                    "rejected": 0,
                    "total": 0
                  },
                  "inputs": {
                    "requested": $EXAMPLES$,
                    "checked": $EXAMPLES$,
                    "discarded": 0
                  },
                  "assertions": "none"
                }
              ]
            }

            """;
        foreach (var (culture, parallelism, reverse) in ((string, int, bool)[])[("en-US", 1, false), ("tr-TR", 4, true), ("ko-KR", 16, false), ("", 2, true)])
        {
            var stdout = WithCulture(culture, () =>
            {
                using var build = Build.Of([new(Many, Passes, Covers: Scrambled), new(None, Passes)], note: culture);
                var directory = NewDirectory();
                try
                {
                    build.RunInto(directory.FullName, [None], parallelism, reverse);
                    return Report(directory.FullName).Stdout;
                }
                finally
                {
                    Delete(directory);
                }
            });

            Assert.AreEqual(Expected.ReplaceLineEndings("\n").Replace("$EXAMPLES$", $"{PropertyOptions.DefaultExamples}", StringComparison.Ordinal), stdout, $"{culture} x{parallelism} reverse={reverse}");
        }
    }

    /// <summary>
    /// 같은 빌드와 실행의 ID 목록과 결과 파일이 covers를 달리 적으면(손으로 고친 파일, 엔진의 버그) ID 목록을 따른다. 결정: covers는 빌드가
    /// 컴파일할 때 정한 사실이고, ID 목록은 돌았든 안 돌았든 모든 항목이 가진 하나뿐인 원본이다. 항목마다 원본이 다르면 같은 property가 필터에
    /// 따라 다른 covers를 보일 수 있다. 목록에 그 property의 키가 없으면 covers가 없다.
    /// </summary>
    [TestMethod]
    [DataRow("another requirement in the list", true)]
    [DataRow("no covers in the list", false)]
    public void ID_list_wins_when_it_disagrees_with_the_result_file(string change, bool listHasMany)
    {
        using var build = Build.Of([new(Many, Passes, Covers: Scrambled), new(Ran, Passes, Covers: ["req~ran~1"])]);
        var directory = NewDirectory();
        try
        {
            build.RunInto(directory.FullName);
            Rewrite(ListFile(directory), root =>
            {
                var covers = (JsonObject)root["covers"]!;
                covers.Remove(Many);
                if (listHasMany) covers[Many] = new JsonArray("req~list~1");
            });
            Rewrite(ResultFile(directory, Many), root => root["covers"] = new JsonArray("req~result~1"));

            var run = Report(directory.FullName);

            Assert.AreEqual(2, run.ExitCode, $"{change}: {run.Stderr}");
            CollectionAssert.AreEqual(listHasMany ? (string[])["req~list~1"] : null, CoversOf(run.Entry(Many)), $"{change}:\n{run.Stdout}");
            CollectionAssert.AreEqual((string[])["req~ran~1"], CoversOf(run.Entry(Ran)), $"{change}:\n{run.Stdout}");
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// ID 목록의 covers 모양이 틀리면 그 목록은 손댄 것이거나 망가진 것이다. 건너뛰지 않고 결과를 믿을 수 없다고 알린다(65). 목록에 없는 ID의
    /// covers도 이 엔진이 쓴 목록이 아니다.
    /// </summary>
    [TestMethod]
    [DataRow("an array", "[\"req~a~1\"]")]
    [DataRow("a string", "\"req~a~1\"")]
    [DataRow("null", "null")]
    [DataRow("a string value", "{\"Sample.Covers.Many\":\"req~a~1\"}")]
    [DataRow("a null value", "{\"Sample.Covers.Many\":null}")]
    [DataRow("a number inside a value", "{\"Sample.Covers.Many\":[\"req~a~1\",1]}")]
    [DataRow("null inside a value", "{\"Sample.Covers.Many\":[null]}")]
    [DataRow("an ID outside the list", "{\"Sample.Covers.Many\":[\"req~a~1\"],\"Sample.Covers.Ghost\":[\"req~a~1\"]}")]
    public void ID_list_whose_covers_is_malformed_cannot_be_trusted(string shape, string covers)
    {
        using var build = Build.Of([new(Many, Passes, Covers: Scrambled)]);
        var directory = NewDirectory();
        try
        {
            build.RunInto(directory.FullName);
            var file = ListFile(directory);
            Rewrite(file, root => root["covers"] = JsonNode.Parse(covers));

            var run = Report(directory.FullName);

            Assert.AreEqual(65, run.ExitCode, $"{shape}: {run.Stdout}\n{run.Stderr}");
            StringAssert.Contains(run.Stderr, file.Name, shape);
        }
        finally
        {
            Delete(directory);
        }
    }
}
