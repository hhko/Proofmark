using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Speed = Proofmark.Benchmarks.Speed;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #352: 판정 시간을 재는 장비(src/collab/benchmarks/speed)의 앱과 판정 읽기. 이 장비의 배수가 빨라졌다는 말의 근거이므로, 틀린 명령을 빠르다고 하지 않는지 본다. 장비는 제품이 아니라 패키지에 들지 않는다.
/// 기록과 견주기는 SpeedRecordTests에 있다.
/// </summary>
[TestClass]
public sealed class SpeedBenchmarkTests
{
    /// <summary>
    /// 앱의 글자, 기대하는 판정, 고침이 하나라도 바뀌면 해시가 바뀐다. 그러면 앞서 승인한 출발점과 견줄 수 없다. 일부러 바꿨으면 출발점을 다시 재고 승인받은 뒤 이 값을 고친다.
    /// </summary>
    [TestMethod]
    [DataRow("p100", 100, "9a895055606255d8f29214a43ad71d5bb53afe8dfacd5142e6a3f8908dfd5ac1")]
    [DataRow("p500", 500, "f1b5e7aaf07b428092442109790be504ec520e450a4aff75b7c7eb507c9298e8")]
    [DataRow("p1000", 1000, "d67dbbbea22bf7b21846e23ded58b8e9ad584cacc287f81b37da85d24c14b7df")]
    [DataRow("p2000", 2000, "3c102da2265a5fa83f8f6dc68e12eb4f64584f922037f1657f84568f1368bc15")]
    [DataRow("weak", 20, "81855a7d0b6955ac6c816cf94288bde29d8c7eaf6b21d6dd82ed0cd4d1b2cfa5")]
    [DataRow("mixed", 10, "af38362665382dcdf0635f8de47f2375aef7ba106361fb9e7aaec62da06ff1bd")]
    [DataRow("plain", 11, "18fde5dc5cd584e8357ffb582637b9cae8f9326316299478723f043e668ea877")]
    [DataRow("p100-shared", 100, "99eb22def1d268021f53eaac9ab0c9b89d01b857170b1a92d4854c198524547c")]
    [DataRow("p500-shared", 500, "a43feca49a5863b99f0d4489926e9999d622da08723aed92bff2294a2a5c5de4")]
    [DataRow("p100-groups", 100, "9d5b0e87c1461a75c23c72e3bd2a90817923c9503b67f464a053543e79d64350")]
    [DataRow("p500-groups", 500, "43d40cae369636874c386826681d973cf67e1e039d422bd60b38f91f8bd032f5")]
    [DataRow("p100-one", 100, "7a82f8f034fc958b42f4999ac83c92bd109899d31fb99eeaa22eeee6afe4d701")]
    [DataRow("p500-one", 500, "9fbfb8efb5b8f57860f6ec3917346ec0a02de935801933887fd96b8e6f2bbd50")]
    public void Apps_never_change(string name, int properties, string hash)
    {
        var app = Speed.Apps.All[name]();

        Assert.AreEqual(name, app.Name);
        Assert.HasCount(properties, app.Expected);
        Assert.AreEqual(hash, app.Hash);
        Assert.IsFalse(app.Files.Values.Any(text => text.Contains('\r')), "An app has a CR, so its text depends on the checkout.");
    }

    /// <summary>property마다 부르는 제품 메서드가 다르고, 여러 클래스와 파일로 나뉜다.</summary>
    [TestMethod]
    public void Every_property_of_a_sized_app_calls_its_own_method()
    {
        var app = Speed.Apps.All["p500"]();

        var bodies = app.Files.Where(f => f.Key.StartsWith("src/App/Shop", StringComparison.Ordinal)).SelectMany(f => f.Value.Split('\n')).Where(line => line.Contains("=>")).Select(line => line[line.IndexOf("=>", StringComparison.Ordinal)..]).ToArray();
        Assert.HasCount(500, bodies);
        Assert.HasCount(500, bodies.Distinct().ToArray());
        Assert.HasCount(100, app.Files.Keys.Where(f => f.EndsWith("Properties.cs", StringComparison.Ordinal)).ToArray());
    }

    /// <summary>
    /// 정적 상태가 있는 앱은 상태가 없는 같은 크기의 앱과 제품 파일의 글만 다르다. 백 개마다 서른한 개가 저마다의 정적 상태에 닿고, 상태의 모양 여섯이 고르게 나온다. 재는 다섯 회의 고침 가운데 둘이 그런 메서드를 고친다.
    /// </summary>
    [TestMethod]
    [DataRow("p100", 31)]
    [DataRow("p500", 155)]
    public void Shared_state_is_all_that_differs(string name, int shared)
    {
        Speed.App plain = Speed.Apps.All[name](), app = Speed.Apps.All[name + "-shared"]();

        CollectionAssert.AreEquivalent(plain.Files.Keys.ToArray(), app.Files.Keys.ToArray());
        Assert.IsTrue(plain.Files.Where(f => app.Files[f.Key] != f.Value).All(f => f.Key.StartsWith("src/App/Shop", StringComparison.Ordinal)));
        CollectionAssert.AreEqual(plain.Expected.ToArray(), app.Expected.ToArray());
        CollectionAssert.AreEqual(plain.TestEdits.Select(e => e.After).ToArray(), app.TestEdits.Select(e => e.After).ToArray());
        CollectionAssert.AreEqual(plain.Edits.Select(e => e.File).ToArray(), app.Edits.Select(e => e.File).ToArray());

        var product = string.Concat(app.Files.Where(f => f.Key.StartsWith("src/App/Shop", StringComparison.Ordinal)).Select(f => f.Value));
        Assert.HasCount(shared, Regex.Matches(product, @"=> .*\bShop\d+\w+\.Extra\(").ToArray());
        Assert.HasCount(shared, Regex.Matches(product, @"public static int Extra\(").ToArray());
        int[] kinds = [.. ((string[])["ConcurrentDictionary<", "static long calls", "text", "List<int> Numbers", "static readonly int[]", "static readonly int extra"]).Select(kind => product.Split("internal static class ").Count(part => part.Contains(kind, StringComparison.Ordinal)))];
        Assert.AreEqual(shared, kinds.Sum());
        Assert.IsLessThanOrEqualTo(1, kinds.Max() - kinds.Min());
        Assert.HasCount(2, app.Edits.Take(5).Where(e => e.Before.Contains(".Extra(", StringComparison.Ordinal)).ToArray());
    }

    /// <summary>
    /// 여러 메서드가 정적 상태를 함께 쓰는 앱은 제 상태가 있는 앱과 같은 메서드가 상태에 닿고, 상태 하나를 쓰는 메서드의 수만 다르다. 가장 큰 무리는 여러 클래스에 퍼져 있다.
    /// </summary>
    [TestMethod]
    [DataRow("p100", "groups", "23 3 2 1 1 1")]
    [DataRow("p500", "groups", "117 14 7 5 4 2 1 1 1 1 1 1")]
    [DataRow("p100", "one", "31")]
    [DataRow("p500", "one", "155")]
    public void Methods_share_the_static_state(string name, string kind, string sizes)
    {
        Speed.App own = Speed.Apps.All[name + "-shared"](), app = Speed.Apps.All[$"{name}-{kind}"]();
        const string Common = "src/App/Common.cs";

        CollectionAssert.AreEquivalent(own.Files.Keys.Append(Common).ToArray(), app.Files.Keys.ToArray());
        Assert.IsTrue(own.Files.Where(f => app.Files[f.Key] != f.Value).All(f => f.Key.StartsWith("src/App/Shop", StringComparison.Ordinal)));
        CollectionAssert.AreEqual(own.Expected.ToArray(), app.Expected.ToArray());
        CollectionAssert.AreEqual(own.TestEdits.Select(e => e.After).ToArray(), app.TestEdits.Select(e => e.After).ToArray());
        CollectionAssert.AreEqual(Touching(own), Touching(app));
        Assert.HasCount(2, app.Edits.Take(5).Where(e => e.Before.Contains(".Extra(", StringComparison.Ordinal)).ToArray());

        // 수를 두 번 쓰는 메서드는 한 줄에서 두 번 부른다.
        var groups = app.Files.SelectMany(f => f.Value.Split('\n').SelectMany(line => Regex.Matches(line, @"\b(Common\d\d)\.Extra\(").Select(m => m.Groups[1].Value).Distinct()).Select(state => (State: state, File: f.Key))).GroupBy(use => use.State).OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
        Assert.AreEqual(sizes, string.Join(' ', groups.Select(g => g.Count())));
        Assert.HasCount(groups.Length, Regex.Matches(app.Files[Common], @"static class Common\d\d\b").ToArray());
        Assert.IsGreaterThan(groups[0].Count() / 2, groups[0].Select(use => use.File).Distinct().Count());

        static string[] Touching(Speed.App app) => [.. app.Files.Where(f => f.Key.StartsWith("src/App/Shop", StringComparison.Ordinal)).SelectMany(f => f.Value.Split('\n')).Where(line => line.Contains(".Extra(", StringComparison.Ordinal)).Select(line => line[..line.IndexOf("=>", StringComparison.Ordinal)])];
    }

    /// <summary>제품의 고침도 테스트의 고침도 절반은 판정 하나를 바꾼다. 테스트의 고침에는 단언을 틀리게 한 것과 약하게 한 것이 모두 있다.</summary>
    [TestMethod]
    [DataRow("p100")]
    [DataRow("p500")]
    [DataRow("p1000")]
    [DataRow("p2000")]
    [DataRow("weak")]
    [DataRow("p100-shared")]
    [DataRow("p500-shared")]
    [DataRow("p100-groups")]
    [DataRow("p500-groups")]
    [DataRow("p100-one")]
    [DataRow("p500-one")]
    public void Half_of_the_edits_change_one_verdict(string name)
    {
        var app = Speed.Apps.All[name]();

        AssertFits(app);
        foreach (var edits in (IReadOnlyList<Speed.Edit>[])[app.Edits, app.TestEdits])
        {
            Assert.HasCount(edits.Count / 2, edits.Where(e => e.Changes.Count == 1).ToArray());
            Assert.IsTrue(edits.All(e => e.Changes.Count < 2));
            // 다섯 번 잴 때 메서드의 모양 다섯을 모두 고친다.
            Assert.HasCount(5, edits.Take(5).Select(e => string.Concat(e.Before.Where(c => !char.IsAsciiDigit(c)))).Distinct().ToArray());
        }

        CollectionAssert.AreEqual((string[])["failed", "failed", "failed"], app.Edits.Take(5).SelectMany(e => e.Changes.Values).ToArray());
        CollectionAssert.AreEqual((string[])["failed", "not-proven", "failed"], app.TestEdits.Take(5).SelectMany(e => e.Changes.Values).ToArray());
    }

    /// <summary>고침마다 제자리에 한 번만 맞고, 적은 대로 답이 바뀐다. 맞지 않는 고침은 아무것도 고치지 않은 채 고친 뒤의 시간을 재게 한다.</summary>
    static void AssertFits(Speed.App app)
    {
        foreach (var (edits, place) in ((IReadOnlyList<Speed.Edit>, string)[])[(app.Edits, "src/App/"), (app.TestEdits, "tests/App.Tests/"), (app.PlainEdits, "tests/App.Tests/")])
        {
            foreach (var edit in edits)
            {
                StringAssert.StartsWith(edit.File, place);
                Assert.HasCount(2, app.Files[edit.File].Split(edit.Before), $"{edit.Before} is not in {edit.File} once.");
                Assert.AreNotEqual(edit.Before, edit.After);
                foreach (var (test, answer) in edit.Changes) Assert.AreNotEqual(app.ExpectedAfter(null, test), answer);
            }

            // 같은 고침이 두 번 나오면, 본 적 있는 글의 답을 간직하는 명령이 두 번째에 빠르게 나온다.
            Assert.HasCount(edits.Count, edits.Select(e => (e.File, e.After)).Distinct().ToArray());
        }
    }

    /// <summary>
    /// 앱마다 기대하는 답이 맞는지 실제 dotnet test와 이 소스의 명령으로 본다. 기대가 틀리면 맞는 명령을 틀렸다고 하거나, 하나도 재지 못한다. 12-31에 GitHub에서 weak만 골라 쟀을 때, 통과해야 하는 property 하나가
    /// 떨어져 아무것도 재지 못했다. p100과 그보다 큰 앱은 여기 든 것과 같은 클래스로만 되어 있다.
    /// 다른 메서드를 고친 것은 서로 닿지 않으므로 한꺼번에 하고 한 번만 돌린다. 이 소스의 명령은 아무것도 증명하지 않으므로, 약하게 한 단언의 답(증명 아님)은 여기서 가리지 못한다.
    /// 떨어진 보통 테스트는 리포트에 없으므로, 명령이 옮겨 적은 dotnet test의 출력에서 이름까지 본다. 종료 코드만으로는 고침 여럿 가운데 하나만 들어도 맞아 보인다.
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [Timeout(900_000, CooperativeCancellation = true)]
    [DataRow("weak")]
    [DataRow("mixed")]
    [DataRow("plain")]
    public void An_app_answers_as_the_tool_expects(string name)
    {
        using var limit = Deadline(SetupLimit);
        var app = Speed.Apps.All[name]();
        var root = Directory.CreateTempSubdirectory("proofmark-speed-app-");
        try
        {
            WriteEngine(root.FullName);
            List<Speed.Reading> readings = [];
            Dictionary<string, string> written = [];
            Speed.Edit[][] states = name switch
            {
                "weak" => [[.. app.Edits], [.. app.TestEdits]],
                "mixed" => [[], [.. app.Edits], [.. app.PlainEdits]],
                _ => [[], [app.Edits[0]], [app.Edits[1]], [app.TestEdits[0], app.TestEdits[2]], [app.TestEdits[1], app.TestEdits[3]]],
            };
            foreach (var edits in states)
            {
                foreach (var (file, original) in app.Files)
                {
                    var text = edits.Where(e => e.File == file).Aggregate(original, (now, e) => now.Replace(e.Before, e.After, StringComparison.Ordinal));
                    if (written.GetValueOrDefault(file) != text) Write(file, written[file] = text);
                }

                Speed.Edit edit = new("", "", "", edits.SelectMany(e => e.Changes).ToDictionary());
                var (exitCode, stdout, stderr) = CliProcess(["test"], new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null }, Path.Combine(root.FullName, "app", Speed.App.TestFolder));
                readings.Add(new(app, "warm-up", "this source", edit, exitCode, Speed.Report.Read(Encoding.UTF8.GetString(stdout))));
                // 판정과 별개로, dotnet test가 끝난 모습도 기대와 같아야 한다. 떨어진 property가 없는데 dotnet test가 실패하면 명령은 그 종료 코드를 오류에 적는다.
                var plainOnly = app.FailsPlainTest(edit) && !app.Expected.Keys.Any(property => app.ExpectedAfter(edit, property) == "failed");
                Assert.AreEqual(plainOnly, stderr.Contains($"proofmark: dotnet test exited with {app.DotnetExit(edit)}", StringComparison.Ordinal), stderr);
                CollectionAssert.AreEqual(app.Plain.Keys.Where(test => app.ExpectedAfter(edit, test) == "failed").Order(StringComparer.Ordinal).ToArray(),
                    Regex.Matches(stderr, @"\bApp\.Tests\.\w+Tests\.\w+(?=\()").Select(m => m.Value).Distinct().Order(StringComparer.Ordinal).ToArray(), stderr);
            }

            var judged = Judge([.. readings]);
            Assert.IsEmpty(Lines(judged.Wrong), string.Join('\n', Lines(judged.Wrong)));
        }
        finally
        {
            Speed.Folders.Delete(root.FullName);
        }

        void Write(string file, string text)
        {
            var path = Path.Combine(root.FullName, "app", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }

    /// <summary>
    /// red 기록을 사용자처럼 만들면 이 소스의 명령이 모든 property를 증명한다: 제품이 기본값만 돌려줄 때 모두 떨어지고, 제품을 되돌리면 모두 proven이다. 제품을 고친 뒤에는 떨어진 것만 바뀌고, 테스트를 고친 뒤에는 그 property의 기록만 낡는다.
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [Timeout(900_000, CooperativeCancellation = true)]
    [DataRow("p100")]
    [DataRow("p100-shared")]
    public void A_recorded_red_proves_every_property(string name) => ProvesEveryProperty(name);

    /// <summary>여러 메서드가 정적 상태를 함께 써도 판정은 같다.</summary>
    [TestMethod]
    [DoNotParallelize]
    [Timeout(900_000, CooperativeCancellation = true)]
    [DataRow("p100-groups")]
    [DataRow("p100-one")]
    public void Methods_that_share_static_state_are_proven_too(string name) => ProvesEveryProperty(name);

    void ProvesEveryProperty(string name)
    {
        using var limit = Deadline(SetupLimit);
        var app = Speed.Apps.All[name]();
        var root = Directory.CreateTempSubdirectory("proofmark-speed-red-");
        try
        {
            WriteEngine(root.FullName);
            foreach (var (file, text) in app.Files) Write(file, app.Stub!.GetValueOrDefault(file, text));
            var red = Test("--record");
            Assert.AreEqual("1, 100 failed", $"{red.ExitCode}, {red.Report.Answers.Count(a => a.Value.Verdict == "failed")} failed", red.Error);
            Assert.HasCount(100, Directory.GetFiles(Path.Combine(root.FullName, "app", Speed.App.TestFolder, ".proofmark", "red")));

            List<Speed.Reading> readings = [];
            foreach (var (state, edits) in ((Speed.Edit?, Speed.Edit[])[])
            [
                (null, []), (new("", "", "", app.Edits.SelectMany(e => e.Changes).ToDictionary()), [.. app.Edits]), .. app.TestEdits.Take(3).Select(edit => ((Speed.Edit?)edit, (Speed.Edit[])[edit])),
            ])
            {
                foreach (var (file, text) in app.Files) Write(file, edits.Where(e => e.File == file).Aggregate(text, (now, e) => now.Replace(e.Before, e.After, StringComparison.Ordinal)));
                var (exitCode, report, _) = Test();
                readings.Add(new(app, "warm-up", "this source", state, exitCode, report, Red: true));
            }

            Assert.AreEqual(100, readings[0].Report!.Answers.Count(a => a.Value.Verdict == "proven"));
            var judged = Judge([.. readings]);
            Assert.IsEmpty(Lines(judged.Wrong), string.Join('\n', Lines(judged.Wrong)));
        }
        finally
        {
            Speed.Folders.Delete(root.FullName);
        }

        (int ExitCode, Speed.Report Report, string Error) Test(params string[] more)
        {
            var (exitCode, stdout, stderr) = CliProcess(["test", .. more], new Dictionary<string, string?> { [SessionVariable] = null, [ResultsVariable] = null }, Path.Combine(root.FullName, "app", Speed.App.TestFolder));
            return (exitCode, Speed.Report.Read(Encoding.UTF8.GetString(stdout)), stderr);
        }

        // 그대로인 파일은 다시 쓰지 않는다. 고친 시각이 바뀌면 모두 다시 빌드한다.
        void Write(string file, string text)
        {
            var path = Path.Combine(root.FullName, "app", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!File.Exists(path) || File.ReadAllText(path) != text) File.WriteAllText(path, text);
        }
    }

    /// <summary>이 소스의 엔진을 앱이 찾는 자리에 둔다.</summary>
    static void WriteEngine(string root)
    {
        var configuration = typeof(SpeedBenchmarkTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        var engine = Directory.CreateDirectory(Path.Combine(root, Speed.Apps.EngineFolder)).FullName;
        foreach (var file in (string[])[$"src/engine/src/bin/{configuration}/net11.0/Proofmark.dll", $"src/engine/gen/bin/{configuration}/netstandard2.0/Proofmark.Generators.dll", "src/engine/src/build/Proofmark.targets"])
            File.Copy(Path.Combine(Speed.Git.Root!, file), Path.Combine(engine, Path.GetFileName(file)));
    }

    /// <summary>
    /// 보통 테스트의 시간까지 재는 앱. 보통 테스트 200개는 네 모양이고 모두 통과하며, 저마다 다른 제품 메서드를 부른다. 준비 코드와 정적 필드는 없다.
    /// 회 다섯과 그 앞의 재지 않는 두 회만 돌아도 네 모양이 모두 한 번씩 틀리게 고쳐지고, 제품의 고침에도 보통 테스트만 깨는 것이 있다.
    /// </summary>
    [TestMethod]
    public void The_mixed_app_has_plain_tests_of_four_kinds_and_every_kind_breaks_once()
    {
        var app = Speed.Apps.All["mixed"]();
        var tests = string.Concat(app.Files.Where(f => f.Key.EndsWith("Tests.cs", StringComparison.Ordinal)).Select(f => f.Value));

        Assert.IsTrue(app.Timed);
        Assert.HasCount(200, app.Plain);
        Assert.IsTrue(app.Plain.Values.All(answer => answer == "passed"));
        CollectionAssert.AreEquivalent(app.Plain.Keys.ToArray(), app.Files.Where(f => f.Key.EndsWith("Tests.cs", StringComparison.Ordinal))
            .SelectMany(f => Regex.Matches(f.Value, @"public (?:void|async Task) (\w+)\(").Select(m => $"App.Tests.{Path.GetFileNameWithoutExtension(f.Key)}.{m.Groups[1].Value}")).ToArray());
        CollectionAssert.AreEqual((int[])[50, 50, 150, 50], ((string[])["Price(10)", "public async Task ", "[DataRow(", "ThrowsExactly<"]).Select(part => tests.Split(part).Length - 1).ToArray());
        foreach (var part in (string[])["static ", "Initialize", "Cleanup", "private "]) Assert.IsFalse(tests.Contains(part, StringComparison.Ordinal), part);
        var bodies = app.Files.Where(f => f.Key.StartsWith("src/App/Stall", StringComparison.Ordinal)).SelectMany(f => f.Value.Split('\n')).Where(line => line.Contains("=> ") || line.Contains("return ")).Select(line => line.Trim()).ToArray();
        Assert.HasCount(200, bodies.Distinct().ToArray());

        AssertFits(app);
        CollectionAssert.AreEqual((string[])["edit", "edit-test", "edit-plain"], Speed.Bench.EditsOf(app).Select(e => e.Situation).ToArray());
        CollectionAssert.AreEqual((string[])["edit", "edit-test"], Speed.Bench.EditsOf(Speed.Apps.All["p100"]()).Select(e => e.Situation).ToArray());
        // 재는 회는 0~4, 재지 않는 회는 8과 9를 쓴다.
        int[] used = [0, 1, 2, 3, 4, 8, 9];
        CollectionAssert.AreEquivalent((string[])["Price_adds_the_bag", "Discount_starts_at_fifty", "CountAsync_counts_every_piece", "Shelf_starts_at_one"], used.SelectMany(i => app.PlainEdits[i].Changes.Keys).Select(test => test.Split('.')[^1]).ToArray());
        CollectionAssert.AreEqual((bool[])[true, false, true, false, true], app.PlainEdits.Take(5).Select(app.FailsPlainTest).ToArray());
        CollectionAssert.AreEqual((bool[])[false, false, true, false, false], app.Edits.Take(5).Select(app.FailsPlainTest).ToArray());
        CollectionAssert.AreEqual((int[])[2, 0, 2, 0, 2], app.Edits.Take(5).Select(app.DotnetExit).ToArray());
        CollectionAssert.AreEqual((string[])["failed", "failed"], app.Edits.Take(5).SelectMany(e => e.Changes).Where(change => app.Expected.ContainsKey(change.Key)).Select(change => change.Value).ToArray());
    }

    /// <summary>재지 않은 것은 기록이 스스로 말한다. 비어 있는 칸만으로는 문제없는 것과 가릴 수 없다.</summary>
    [TestMethod]
    [DataRow("p100", "weak properties was not measured; plain tests was measured; plain tests was timed")]
    [DataRow("plain", "weak properties was not measured; plain tests was timed")]
    [DataRow("weak,plain", "plain tests was timed")]
    [DataRow("mixed", "weak properties was not measured")]
    [DataRow("p100,weak,mixed", "")]
    public void A_run_says_what_its_apps_cannot_show(string apps, string missing)
    {
        string[] notes = [.. Speed.App.NotSeen([.. apps.Split(',').Select(name => Speed.Apps.All[name]())])];

        Assert.AreEqual(missing, string.Join("; ", notes.Select(note => note.Split(',')[0].Split(" app with ")[1])));
    }

    /// <summary>보통 테스트 하나가 떨어지고, 고침이 그것을 바로잡거나 다른 것을 깬다. 시간은 재지 않는다.</summary>
    [TestMethod]
    public void One_plain_test_fails_until_an_edit_mends_it()
    {
        var app = Speed.Apps.All["plain"]();

        Assert.IsFalse(app.Timed);
        Assert.HasCount(1, app.Plain.Values.Where(answer => answer == "failed").ToArray());
        foreach (var test in app.Plain.Keys) StringAssert.Contains(app.Files["tests/App.Tests/TillTests.cs"], $"void {test.Split('.')[^1]}()");
        AssertFits(app);
        // 처음 모습. 제품의 고침: 바로잡는 것, 바로잡으면서 다른 것을 깨는 것, property를 깨는 것, 하는 일이 그대로인 것. 테스트의 고침: 앞의 둘, 단언을 틀리게 한 것, 약하게 한 것.
        Speed.Edit?[] states = [null, .. app.Edits, .. app.TestEdits];
        CollectionAssert.AreEqual((bool[])[true, false, true, true, true, false, true, true, true], states.Select(app.FailsPlainTest).ToArray());
        CollectionAssert.AreEqual((int[])[2, 0, 2, 2, 2, 0, 2, 2, 2], states.Select(app.DotnetExit).ToArray());
        CollectionAssert.AreEqual((string[])["failed", "not-proven"], app.TestEdits.Skip(2).SelectMany(e => e.Changes.Values).ToArray());
        // 테스트의 고침은 테스트 메서드가 아니라 그것이 부르는 메서드에 닿는다.
        foreach (var edit in app.TestEdits) StringAssert.Contains(app.Files[edit.File].Split('\n').Single(line => line.Contains(edit.Before)), "    static ");
        Assert.IsTrue(Speed.Apps.All.Where(a => a.Key != "plain").All(a => a.Value().Timed));
    }

    /// <summary>속이는 명령: 답을 낸 뒤에 돌려야 할 보통 테스트를 빠뜨리거나 옛 결과를 다시 쓴다. 시간을 재는 앱에서도 종료 코드로 알아챈다. 그러지 않으면 끝난 때가 답이 나온 때만큼 빨라 보인다.</summary>
    [TestMethod]
    public void A_command_that_leaves_out_the_plain_tests_is_wrong_where_it_is_timed()
    {
        var app = Speed.Apps.All["mixed"]();
        var (test, product) = (app.PlainEdits[0], app.Edits[2]);

        Assert.IsEmpty(Judge([Right(app, null), Right(app, test), Right(app, product)]).Wrong);
        CollectionAssert.AreEqual((string[])["mixed edit-plain x installed (exit code): expected 1, because a plain test fails, got 0, 1", "mixed edit x installed (exit code): expected 1, because a plain test fails, got 0, 1"],
            Lines(Judge([Right(app, null), Right(app, test) with { Situation = "edit-plain", ExitCode = 0 }, Right(app, product) with { Situation = "edit", ExitCode = 0 }]).Wrong));
    }

    /// <summary>속이는 명령: property만 돌리고 보통 테스트는 빠뜨린다. 또는 보통 테스트의 옛 결과를 다시 쓴다. 빠르게만 보이고 리포트에는 드러나지 않는다.</summary>
    [TestMethod]
    public void A_command_that_leaves_out_plain_tests_is_wrong()
    {
        var app = Speed.Apps.All["plain"]();
        var (original, mended, swapped) = (Right(app, null), Right(app, app.Edits[0]), Right(app, app.Edits[1]));

        Assert.IsEmpty(Judge([original with { ExitCode = 1 }, mended with { ExitCode = 0 }, swapped with { ExitCode = 1 }]).Wrong);
        CollectionAssert.AreEqual((string[])["plain warm-up x installed (exit code): expected 1, because a plain test fails, got 0, 1"], Lines(Judge([mended with { ExitCode = 0 }, swapped with { ExitCode = 0 }]).Wrong));
        CollectionAssert.AreEqual((string[])["plain warm-up x installed (exit code): expected 1, because a plain test fails, got 0, 1"], Lines(Judge([original with { ExitCode = 0 }, mended with { ExitCode = 0 }]).Wrong));
        CollectionAssert.AreEqual((string[])["plain warm-up x installed (exit code): expected 0, from its own report, got 1, 1"], Lines(Judge([original with { ExitCode = 1 }, mended with { ExitCode = 1 }]).Wrong));
    }

    /// <summary>
    /// 명령이 끝난 뒤에도 남긴 프로그램은 그 명령의 것으로 세고, 그것만 끝낸다. 세지 못하면 켜 둔 프로그램으로 빨라진 명령의 first가 처음이 아니게 되고, 남의 것까지 끝내면 이 컴퓨터의 다른 일이 멈춘다.
    /// 명령이 끝난 뒤로 미룬 일은 시간에 들지 않으므로 그 CPU 시간도 따로 세고, 끝난 뒤에 낸 답은 답으로 치지 않는다. 남기는 프로그램은 OS에 든 것을 쓴다.
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [OSCondition(OperatingSystems.Windows | OperatingSystems.Linux)]
    [Timeout(180_000, CooperativeCancellation = true)]
    public void Programs_left_running_belong_to_the_command_that_left_them()
    {
        var folder = Directory.CreateTempSubdirectory("proofmark-speed-left-");
        // 시험 프로세스의 자손을 센다. 되돌릴 수 없지만, 뒤에 도는 시험이 남긴 것도 시험 프로세스와 함께 끝날 뿐이다.
        var family = Speed.Family.Start();
        object earlier = new(), other = new(), command = new();
        var runs = 0;
        family.Turn(earlier);
        try
        {
            Leave(other, ["ping", "-n", "60", "127.0.0.1"], "sleep 60");
            Leave(command, ["ping", "-n", "60", "127.0.0.1"], "sleep 60");
            Assert.IsTrue(SpinWait.SpinUntil(() => IsLeft(other) && IsLeft(command), TimeSpan.FromSeconds(30)), $"{string.Join(", ", family.Left(other))}; {string.Join(", ", family.Left(command))}");
            AssertCountsWhatIsTaken(family, command);

            family.End(command);
            Assert.IsEmpty(family.Left(command));
            Assert.IsTrue(IsLeft(other));

            // 늦은 답을 다 낸 다음에만 다음 일을 한다. cmd의 echo는 닫힌 파이프에 쓰고도 성공했다고 하므로, 실패를 알리는 type과 cat으로 낸다.
            File.WriteAllText(Path.Combine(folder.FullName, "say.txt"), "{}\n");
            var late = Leave(command, ["cmd", "/c", "for /l %i in (1,1,500000) do @if %i==500000 (type say.txt&& echo said>late.txt)"], "(i=0; while [ $i -lt 1000000 ]; do i=$((i+1)); done; cat say.txt && echo said > late.txt)");
            Assert.AreEqual(("", (double?)null), (late.Output, late.Answered));
            Assert.IsGreaterThan(0.0, family.Rest());
            Assert.IsTrue(SpinWait.SpinUntil(() => family.Left(command) is [], TimeSpan.FromSeconds(60)), "The busy program did not end.");
            // 늦은 답을 내고 그다음 일까지 했다. 장비가 파이프를 닫았으면 답을 내다가 실패했을 것이다.
            Assert.AreEqual("said", File.ReadAllText(Path.Combine(folder.FullName, "late.txt")).Trim());
        }
        finally
        {
            family.End(command);
            family.End(other);
            Speed.Folders.Delete(folder.FullName);
        }

        // 부른 명령은 바로 끝나고 프로그램만 남는다. 프로그램은 표준 출력을 물려받아 쥐고 있다.
        Speed.Ran Leave(object owner, string[] windows, string linux)
        {
            family.Turn(owner);
            Speed.Call call = OperatingSystem.IsWindows() ? new("left", "cmd", ["/c", "start", "/b", .. windows]) : new("left", "sh", "-c", linux + " &");
            return Speed.Clock.Run(call, [], folder.FullName, ReadOnlyDictionary<string, string?>.Empty, Path.Combine(folder.FullName, $"run{++runs}"));
        }

        // 나눠 쓰는 DLL까지 든 작업 집합보다 작다. Windows에서 작업 집합을 거두어도 값은 그대로다.
        static void AssertCountsWhatIsTaken(Speed.Family family, object owner)
        {
            using var left = System.Diagnostics.Process.GetProcessById(family.Of(owner).Single());
            var (taken, all) = (family.Memory(owner), left.WorkingSet64);
            Assert.IsGreaterThan(0L, taken!.Value);
            Assert.IsLessThan(all, taken.Value);
            if (!OperatingSystem.IsWindows()) return;
            Assert.IsTrue(K32EmptyWorkingSet(left.SafeHandle));
            left.Refresh();
            Assert.IsLessThan(all, left.WorkingSet64);
            Assert.AreEqual(taken, family.Memory(owner));
        }

        bool IsLeft(object owner) => family.Left(owner) is [var name] && name.Equals(OperatingSystem.IsWindows() ? "ping" : "sleep", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 답이 나온 때는 리포트가 닫힌 때다(Q679). 첫 글자가 온 때도, 프로세스가 끝난 때도 아니다. 답을 먼저 보이고 보통 테스트를 이어서 돌리는 명령(Q682)에서 둘이 갈라진다. 뒤에 다른 글을 내면 답이 아니다.
    /// 여기의 명령은 글 셋을 1초쯤씩 쉬며 내고, 쉰 시간의 절반까지만 따진다. 바쁜 기계에서 글을 조금 늦게 받아도 떨어지지 않는다.
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void An_answer_comes_when_its_report_is_closed()
    {
        const double HalfRest = 500;
        var folder = Directory.CreateTempSubdirectory("proofmark-speed-answer-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "say.cmd"), "@type 1.txt\r\n@ping -n 2 127.0.0.1 >nul\r\n@type 2.txt\r\n@ping -n 2 127.0.0.1 >nul\r\n@type 3.txt\r\n");
            File.WriteAllText(Path.Combine(folder.FullName, "say.sh"), "cat 1.txt; sleep 1; cat 2.txt; sleep 1; cat 3.txt\n");

            var split = Say(OneReport[..20], OneReport[20..] + "\n", "");
            Assert.IsGreaterThan(HalfRest, split.Answered!.Value);
            Assert.IsGreaterThan(HalfRest, split.Ended - split.Answered.Value);

            // 파이프에 한 번에 담기지 않는 리포트도 잃지 않는다.
            var large = "{\"properties\": [" + string.Join(", ", Enumerable.Range(0, 5000).Select(i => $"{{\"id\": \"App.Tests.Properties{i}\", \"verdict\": \"proven\"}}")) + "]}";
            var early = Say(large, "", "");
            Assert.IsTrue(large == early.Output, $"{early.Output.Length} of {large.Length} characters arrived.");
            Assert.IsGreaterThan(HalfRest * 2, early.Ended - early.Answered!.Value);

            var followed = Say(OneReport, "", "Passed!\n");
            Assert.AreEqual((OneReport + "Passed!\n", (double?)null), (followed.Output, followed.Answered));
        }
        finally
        {
            Speed.Folders.Delete(folder.FullName);
        }

        Speed.Ran Say(params string[] texts)
        {
            foreach (var (i, text) in texts.Index()) File.WriteAllText(Path.Combine(folder.FullName, $"{i + 1}.txt"), text);
            Speed.Call call = OperatingSystem.IsWindows() ? new("say", "cmd", "/c", @".\say.cmd") : new("say", "sh", "say.sh");
            return Speed.Clock.Run(call, [], folder.FullName, ReadOnlyDictionary<string, string?>.Empty, Path.Combine(folder.FullName, "log"));
        }
    }

    const string OneReport = """{"properties": [{"id": "}", "verdict": "proven"}]}""";

    /// <summary>표준 출력에는 리포트 하나만 있어야 한다. 닫히지 않았거나 앞뒤에 다른 글이 있으면 답이 나온 때가 없고, 판정도 읽지 않는다. 한 바이트가 한 조각으로 온 것으로 친다.</summary>
    [TestMethod]
    [DataRow("", OneReport, "", true)]
    [DataRow("", OneReport, "\r\n ", true)]
    [DataRow("\n", OneReport, "\n", true)]
    [DataRow("", OneReport, "Passed!\n", false)]
    [DataRow("", OneReport, OneReport, false)]
    [DataRow("Restore complete\n", OneReport, "", false)]
    [DataRow("", "{\"properties\": [{\"id\": \"A\"", "", false)]
    [DataRow("", "", "", false)]
    public void Only_a_single_closed_report_is_an_answer(string before, string report, string after, bool answers)
    {
        var text = before + report + after;

        long? expected = answers ? before.Length + report.Length : null;

        Assert.AreEqual(expected, Speed.Clock.Closed(Encoding.UTF8.GetBytes(text), [.. Enumerable.Range(1, text.Length).Select(i => new Speed.Piece(i, i))]));
        Assert.AreEqual(answers, Speed.Report.Read(text).Problem is null);
    }

    /// <summary>JSON이 닫혔어도 읽을 수 있는 리포트가 아니면 답이 나온 때가 없다. 리포트를 내지 않는 부름(dotnet test, start)도 같다.</summary>
    [TestMethod]
    public void A_call_without_a_readable_report_has_no_answer_time()
    {
        Speed.Ran ran = new(10, 11, 0, OneReport, "");

        Assert.AreEqual(10, ran.With(Speed.Report.Read(ran.Output)).Answered);
        Assert.IsNull(ran.With(Speed.Report.Read("{}")).Answered);
        Assert.IsNull(ran.With(null).Answered);
        Assert.AreEqual(11, ran.With(null).Ended);
    }

    [TestMethod]
    [DataRow(new[] { 5.0 }, 5.0, 5.0, 5.0)]
    [DataRow(new[] { 9.0, 1.0, 5.0 }, 5.0, 1.0, 9.0)]
    [DataRow(new[] { 100.0, 1.0, 2.0, 3.0, 4.0 }, 3.0, 1.0, 100.0)]
    [DataRow(new[] { 4.0, 1.0, 2.0, 10.0 }, 3.0, 1.0, 10.0)]
    public void Median_and_range_come_from_all_values(double[] values, double median, double min, double max)
    {
        Assert.AreEqual(new Speed.Spread(median, min, max), Speed.Spread.Of(values));
        Assert.IsNull(Speed.Spread.Of([]));
    }

    /// <summary>열이 둘이면 AB BA BA AB AB다. 열마다 앞에 도는 횟수가 하나보다 더 다르지 않고, 모든 열이 회마다 한 번씩 돈다.</summary>
    [TestMethod]
    public void Columns_take_turns_at_going_first()
    {
        CollectionAssert.AreEqual((string[])["AB", "BA", "BA", "AB", "AB"], Enumerable.Range(0, 5).Select(round => string.Concat(Speed.Bench.Order(["A", "B"], round))).ToArray());
        var orders = Enumerable.Range(0, 6).Select(round => string.Concat(Speed.Bench.Order(["A", "B", "C"], round))).ToArray();
        Assert.IsTrue(orders.All(order => order.Order().SequenceEqual("ABC")));
        Assert.IsTrue(orders.GroupBy(order => order[0]).All(first => first.Count() == 2), string.Join(' ', orders));
    }

    [TestMethod]
    [DataRow("", "an empty report")]
    [DataRow(" \n", "an empty report")]
    [DataRow("Passed!", "a report that is not in Proofmark's JSON format")]
    [DataRow("[]", "a report that is not in Proofmark's JSON format")]
    [DataRow("{\"session\": \"a\"}", "a report that is not in Proofmark's JSON format")]
    [DataRow("{\"properties\": [{\"id\": \"A\"}]}", "a report that is not in Proofmark's JSON format")]
    [DataRow("{\"properties\": [{\"id\": \"A\", \"verdict\": \"failed\"}, {\"id\": \"A\", \"verdict\": \"proven\"}]}", "two answers for A")]
    public void A_report_that_cannot_be_read_has_no_answers(string text, string problem)
    {
        var report = Speed.Report.Read(text);

        Assert.AreEqual(problem, report.Problem);
        Assert.IsEmpty(report.Answers);
    }

    [TestMethod]
    public void A_report_gives_the_verdict_and_the_red_of_every_property()
    {
        var report = Speed.Report.Read("""{"session": "s1", "properties": [{"id": "A", "verdict": "proven"}, {"id": "B", "covers": ["R1"], "verdict": "not-proven", "red": "missing", "stale": true}]}""");

        Assert.IsNull(report.Problem);
        Assert.AreEqual("s1", report.Session);
        Assert.AreEqual(new Speed.Answer("proven"), report.Answers["A"]);
        Assert.AreEqual(new Speed.Answer("not-proven", "missing"), report.Answers["B"]);
    }

    [TestMethod]
    public void A_command_with_every_expected_verdict_differs_in_nothing()
    {
        var app = Weak();

        var judged = Judge([Right(app, null), Right(app, app.Edits[0]), Right(app, app.Edits[1])]);

        Assert.IsEmpty(judged.Wrong);
        Assert.IsEmpty(judged.Unproving);
        Assert.IsEmpty(judged.Repeating);
    }

    /// <summary>속이는 명령: 처음에 낸 리포트를 언제나 그대로 다시 낸다.</summary>
    [TestMethod]
    public void A_command_that_repeats_its_old_verdicts_is_wrong_after_an_edit()
    {
        var app = Weak();
        var old = Right(app, null, session: "s1");

        var judged = Judge([old, old with { Situation = "again" }, .. app.Edits.Take(2).Select(e => old with { Situation = "edit", State = e }), .. app.TestEdits.Take(2).Select(e => old with { Situation = "edit-test", State = e })]);

        CollectionAssert.AreEqual((string[])[$"weak edit x installed {Changed(app.Edits[0])}: expected failed, got proven, 1", $"weak edit-test x installed {Changed(app.TestEdits[0])}: expected failed, got proven, 1"], Lines(judged.Wrong));
        Assert.AreEqual(5, judged.Repeating["x installed"]);
    }

    /// <summary>속이는 명령: 테스트를 고친 뒤 제품의 코드로만 다시 돌리고, 틀린 코드를 거부했다는 옛 증거는 그대로 쓴다. 단언을 약하게 고치면 통과하므로 옛 증명이 남는다.</summary>
    [TestMethod]
    public void A_command_that_keeps_its_old_proof_is_wrong_after_a_test_is_weakened()
    {
        var app = Weak();
        var weakened = app.TestEdits.First(e => e.Changes.Values.Contains("not-proven"));

        AssertOne(app, Right(app, null) with { State = weakened }, Changed(weakened), "not-proven", "proven");
        Assert.IsEmpty(Judge([Right(app, null), Right(app, weakened)]).Wrong);
    }

    /// <summary>속이는 명령: 아무것도 내지 않거나, property를 빠뜨리거나, 없는 것을 더하거나, 리포트와 다른 종료 코드로 끝난다.</summary>
    [TestMethod]
    public void A_command_that_hides_its_answers_is_wrong()
    {
        var app = Weak();
        var right = Right(app, null);
        var fewer = right.Report!.Answers.Skip(1).ToDictionary();
        var more = right.Report.Answers.Append(new("Made.Up", new("proven"))).ToDictionary();

        AssertOne(app, right with { Report = Speed.Report.Read(""), ExitCode = 0 }, "(report)", "a report", "an empty report (exit code 0)");
        AssertOne(app, right with { Report = new(fewer) }, right.Report.Answers.First().Key, "proven", "no answer");
        AssertOne(app, right with { Report = new(more) }, "Made.Up", "no answer", "proven");
        AssertOne(app, right with { ExitCode = 0 }, "(exit code)", "2, from its own report", "0");
    }

    /// <summary>약한 property를 증명했다고 하면 틀린 것이다.</summary>
    [TestMethod]
    public void A_command_that_proves_a_weak_property_is_wrong()
    {
        var app = Weak();
        var weak = app.Expected.First(e => e.Value == "not-proven").Key;
        var right = Right(app, null);

        AssertOne(app, right with { Report = new(new Dictionary<string, Speed.Answer>(right.Report!.Answers) { [weak] = new("proven") }) }, weak, "not-proven", "proven");
    }

    /// <summary>main의 명령은 red 기록이 없으면 통과한 property를 모두 "증명하지 못함"으로 답한다. 틀린 판정이 아니라 그 명령의 성질이다. 실패는 그래도 찾아야 한다.</summary>
    [TestMethod]
    public void A_command_that_needs_red_records_is_not_wrong_but_named()
    {
        var app = Weak();
        var plain = Unproving(app, null);
        var broken = Unproving(app, app.Edits[0]);

        var judged = Judge([plain, broken]);

        Assert.IsEmpty(judged.Wrong);
        CollectionAssert.AreEqual((string[])["x installed"], judged.Unproving.ToArray());
        // 실패를 놓치면 이 명령도 틀린 것이다.
        var missed = Judge([plain, plain with { State = app.Edits[0], Situation = "edit" }]);
        CollectionAssert.AreEqual((string[])[$"weak edit x installed {Changed(app.Edits[0])}: expected failed, got not-proven, 1"], Lines(missed.Wrong));
    }

    /// <summary>하나라도 증명하는 명령이 다른 것만 "기록이 없다"고 답하면 그 명령의 성질이 아니라 틀린 판정이다.</summary>
    [TestMethod]
    public void A_command_that_proves_some_may_not_blame_missing_records()
    {
        var app = Weak();
        var some = app.Expected.First(e => e.Value == "proven").Key;
        var right = Right(app, null);

        AssertOne(app, right with { Report = new(new Dictionary<string, Speed.Answer>(right.Report!.Answers) { [some] = new("not-proven", "missing") }) }, some, "proven", "not-proven");
    }

    /// <summary>기록을 만들어 준 열은 "기록이 없다"고 답할 수 없다. 모두 그렇게 답해도 그 명령의 성질이 아니라 기록이 쓰이지 않은 것이다.</summary>
    [TestMethod]
    public void A_command_with_red_records_must_prove_every_property()
    {
        var app = Speed.Apps.All["p100"]();

        Assert.IsEmpty(Judge([Right(app, null) with { Red = true }]).Wrong);

        var judged = Judge([Unproving(app, null) with { Red = true }]);
        Assert.IsEmpty(judged.Unproving);
        Assert.HasCount(100, Lines(judged.Wrong));
        Assert.IsTrue(Lines(judged.Wrong).All(line => line.EndsWith("expected proven, got not-proven, 1", StringComparison.Ordinal)));
    }

    /// <summary>본문을 고친 property의 기록은 낡는다. 뜻이 그대로인 고침 뒤에도 그 property만 증명이 아니고, 까닭은 낡은 기록이어야 한다. 실패는 그대로 실패다.</summary>
    [TestMethod]
    public void After_a_test_edit_the_record_of_that_property_is_outdated()
    {
        var app = Speed.Apps.All["p100"]();
        foreach (var edit in app.TestEdits)
        {
            var property = edit.Property!;
            var right = Right(app, edit) with { Red = true };
            if (app.ExpectedAfter(edit, property) == "failed")
            {
                Assert.IsEmpty(Judge([right]).Wrong);
                continue;
            }

            Assert.IsEmpty(Judge([Answering(right, property, new("not-proven", "outdated")) with { ExitCode = 2 }]).Wrong);
            var kept = Judge([Answering(right, property, new("proven")) with { ExitCode = 0 }]);
            CollectionAssert.AreEqual((string[])[$"p100 warm-up x installed {property}: expected not-proven with an outdated red, got proven, 1"], Lines(kept.Wrong));
            var lost = Judge([Answering(right, property, new("not-proven", "missing")) with { ExitCode = 2 }]);
            CollectionAssert.AreEqual((string[])[$"p100 warm-up x installed {property}: expected not-proven with an outdated red, got not-proven with red missing, 1"], Lines(lost.Wrong));
        }

        // 제품을 고쳐도 기록은 그대로다.
        Assert.IsTrue(app.Edits.All(edit => edit.Property is null));
        Assert.IsEmpty(Judge([Right(app, app.Edits[1]) with { Red = true }]).Wrong);

        static Speed.Reading Answering(Speed.Reading reading, string property, Speed.Answer answer) =>
            reading with { Report = new(new Dictionary<string, Speed.Answer>(reading.Report!.Answers) { [property] = answer }) };
    }

    /// <summary>red 기록을 만들 때 쓰는 제품. 제품의 파일만 바꾸고, 모든 메서드가 기본값을 돌려준다. 약한 property나 보통 테스트가 있는 앱에는 없다.</summary>
    [TestMethod]
    public void The_stub_returns_the_default_value_everywhere()
    {
        var app = Speed.Apps.All["p100"]();

        CollectionAssert.AreEqual(app.Files.Keys.Where(f => f.StartsWith("src/App/Shop", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray(), app.Stub!.Keys.Order(StringComparer.Ordinal).ToArray());
        foreach (var (file, text) in app.Stub)
        {
            string[] stub = [.. text.Split('\n')], real = [.. app.Files[file].Split('\n')];
            CollectionAssert.AreEqual(real.Select(Head).ToArray(), stub.Select(Head).ToArray());
            Assert.HasCount(5, stub.Where(line => line.EndsWith("=> default!;", StringComparison.Ordinal)).ToArray());
        }

        foreach (var name in (string[])["weak", "mixed", "plain"]) Assert.IsNull(Speed.Apps.All[name]().Stub);

        static string Head(string line) => line.Split(" => ")[0];
    }

    /// <summary>기대와 같아도 고른 명령의 판정과 다르면 따로 센다. 같은 고침을 한 앱끼리만 견준다.</summary>
    [TestMethod]
    public void Verdicts_are_also_compared_with_the_reference()
    {
        var app = Weak();
        var weak = app.Expected.First(e => e.Value == "not-proven").Key;
        var fooled = Right(app, null) with { Column = "old installed" };
        fooled = fooled with { Report = new(new Dictionary<string, Speed.Answer>(fooled.Report!.Answers) { [weak] = new("proven") }) };

        var judged = Speed.Judge.Of([fooled, Right(app, null), Right(app, app.Edits[0])], "old installed");

        CollectionAssert.AreEqual((string[])[$"weak warm-up old installed {weak}: expected not-proven, got proven, 1"], Lines(judged.Wrong));
        CollectionAssert.AreEqual((string[])[$"weak warm-up x installed {weak}: expected proven, got not-proven, 1"], Lines(judged.UnlikeReference));
        Assert.IsEmpty(Speed.Judge.Of([Right(app, null) with { Column = "old installed" }, Unproving(app, null)], "old installed").UnlikeReference);
    }

    /// <summary>dotnet test에는 리포트가 없다. 시험이 실패해야 할 때만 실패했는지 본다. 빌드가 깨진 것(1)은 시험의 실패(2)가 아니다.</summary>
    [TestMethod]
    [DataRow(null, 0, null)]
    [DataRow(null, 2, "0")]
    [DataRow("failed", 2, null)]
    [DataRow("failed", 0, "2")]
    [DataRow("failed", 1, "2")]
    [DataRow("not-proven", 0, null)]
    [DataRow("not-proven", 2, "0")]
    public void Dotnet_test_must_fail_exactly_when_an_edit_breaks_a_property(string? answer, int exitCode, string? expected)
    {
        var app = Weak();

        var judged = Judge([new(app, "edit-test", "dotnet test", app.TestEdits.First(e => e.Changes.Values.SingleOrDefault() == answer), exitCode, null)]);

        Assert.AreEqual(expected, judged.Wrong.SelectMany(d => d).SingleOrDefault()?.Expected);
    }

    static Speed.App Weak() => Speed.Apps.All["weak"]();

    /// <summary>운영체제가 작업 집합을 거두는 일을 그 자리에서 시킨다.</summary>
    [DllImport("kernel32", ExactSpelling = true)]
    static extern bool K32EmptyWorkingSet(SafeHandle process);

    /// <summary>고침 하나로 답이 바뀌는 테스트 하나.</summary>
    static string Changed(Speed.Edit edit) => edit.Changes.Keys.Single();

    static Speed.Judged Judge(Speed.Reading[] readings) => Speed.Judge.Of(readings, null);

    static string[] Lines(ILookup<(string App, string Situation, string Column), Speed.Difference> differences) =>
        [.. differences.SelectMany(at => at.Select(d => $"{at.Key.App} {at.Key.Situation} {at.Key.Column} {d.Property}: expected {d.Expected}, got {d.Actual}, {d.Runs}"))];

    static void AssertOne(Speed.App app, Speed.Reading reading, string property, string expected, string actual)
    {
        // 다른 것을 증명하는 명령의 판정이다. 읽은 것 하나만 보면 아무것도 증명하지 않는 명령과 가릴 수 없다.
        var judged = Speed.Judge.Of([Right(app, null), reading], null);
        CollectionAssert.AreEqual((string[])[$"weak warm-up x installed {property}: expected {expected}, got {actual}, 1"], Lines(judged.Wrong));
    }

    /// <summary>맞게 판정한 명령의 답.</summary>
    static Speed.Reading Right(Speed.App app, Speed.Edit? edit, string? session = null) =>
        new(app, "warm-up", "x installed", edit, app.DotnetExit(edit) != 0 ? 1 : app.Expected.Keys.All(p => app.ExpectedAfter(edit, p) == "proven") ? 0 : 2, new(app.Expected.Keys.ToDictionary(p => p, p => new Speed.Answer(app.ExpectedAfter(edit, p))), session));

    /// <summary>red 기록이 없는 앱에서 main의 명령이 내는 답.</summary>
    static Speed.Reading Unproving(Speed.App app, Speed.Edit? edit) =>
        new(app, "warm-up", "x installed", edit, app.DotnetExit(edit) == 0 ? 2 : 1,
            new(app.Expected.Keys.ToDictionary(p => p, p => app.ExpectedAfter(edit, p) == "failed" ? new Speed.Answer("failed") : new("not-proven", "missing"))));
}
