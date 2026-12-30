using System.Text.Json;
using Proofmark.Cli.Tests;
using static Proofmark.Cli.Tests.Harness;
using static Proofmark.Verdict.Tests.Bench;

namespace Proofmark.Verdict.Tests;

/// <summary>
/// [Requirement]과 red 기록(#89, `ADR 0023`). 결정: [Requirement]은 red 기록을 무효로 만들지 않는다. codeHash는 [Requirement]을 덮지 않고,
/// red 기록은 covers를 담지 않는다. 이유: red는 이 property 본문이 단언으로 반증될 수 있음을 보이는 증거이고, [Requirement]은 본문의 뜻을 바꾸지
/// 않는다. 이미 증명된 property에 요구사항을 나중에 이어도 다시 red를 얻을 수 없다(구현이 이미 있다). 요구사항 리비전이 오른 연결을 다시
/// 검토하게 하는 일은 0.4.0의 analyzer(outdated)와, 본문은 그대로이고 연결 리비전만 바뀐 변경을 따로 보이는 추적 리포트가 맡는다
/// (`ADR 0022`). 그 리포트가 그 변경을 가려내려면 본문 해시가 연결과 따로 움직여야 한다.
/// 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RequirementTests
{
    static string Covered(params string[] covers) =>
        string.Concat(covers.Select(c => $"    [Requirement(\"{c}\")]\n")) + Member(0, SumId, SumBody);

    static string[]? CoversOf(CliRun run, string id) =>
        run.Entry(id).TryGetProperty("covers", out var covers) ? [.. covers.EnumerateArray().Select(c => c.GetString()!)] : null;

    /// <summary>red는 <paramref name="redMembers"/>를 stub에 대고, green은 <paramref name="greenMembers"/>를 구현에 대고 빌드한다.</summary>
    static CliRun RedThenGreen(DirectoryInfo results, DirectoryInfo project, string redMembers, string greenMembers)
    {
        using (var stub = Compile(Stub, redMembers, SumId))
            Red(stub, results, project);
        Assert.IsTrue(Records(project).ContainsKey(SumId), "Precondition: the red run wrote a record.");

        using var built = Compile(Impl, greenMembers, SumId);
        return Green(built, results, project);
    }

    /// <summary>
    /// red를 얻은 뒤 [Requirement]을 더하거나, 다른 요구사항으로 바꾸거나, 리비전을 올리거나, 빼도 red 기록은 유효하다. green의 리포트는 지금의
    /// [Requirement]을 싣는다.
    /// </summary>
    [TestMethod]
    [DataRow("added after the red", new string[0], new[] { "req~sum~1" })]
    [DataRow("revision raised", new[] { "req~sum~1" }, new[] { "req~sum~2" })]
    [DataRow("another requirement", new[] { "req~sum~1" }, new[] { "req~total~1" })]
    [DataRow("one more requirement", new[] { "req~sum~1" }, new[] { "req~total~1", "req~sum~1" })]
    [DataRow("removed", new[] { "req~sum~1" }, new string[0])]
    public void Changing_covers_keeps_the_red_record(string change, string[] red, string[] green) => WithRepository((results, project) =>
    {
        var run = RedThenGreen(results, project, Covered(red), Covered(green));

        Assert.AreEqual(Proven, run.Verdict(SumId), $"{change}: [Requirement] voided the red record.\n{run.Stdout}");
        Assert.AreEqual("recorded", run.RedOf(SumId), change);
        Assert.AreEqual(0, run.ExitCode, change);
        var expected = green.Length == 0 ? null : green.Order(StringComparer.Ordinal).ToArray();
        CollectionAssert.AreEqual(expected, CoversOf(run, SumId), $"{change}: the report shows the covers of the green build.\n{run.Stdout}");
    });

    /// <summary>
    /// red 기록은 covers를 담지 않는다. [Requirement]이 있는 red와 없는 red는 같은 바이트의 기록을 쓴다. 기록에 covers가 들면 [Requirement]을 고칠 때마다
    /// 커밋된 기록이 흔들리거나, 기록의 covers와 지금의 [Requirement] 중 무엇을 믿을지 정해야 한다.
    /// </summary>
    [TestMethod]
    public void Red_record_holds_no_covers_and_is_the_same_with_or_without_them()
    {
        byte[] RecordBytes(string members)
        {
            byte[] bytes = [];
            WithRepository((results, project) =>
            {
                using (var stub = Compile(Stub, members, SumId))
                    Red(stub, results, project);
                var (file, record) = RecordOf(project, SumId);
                Assert.IsFalse(record.TryGetProperty("covers", out _), "The red record holds covers: " + record);
                bytes = File.ReadAllBytes(file.FullName);
            });
            return bytes;
        }

        var plain = RecordBytes(Covered());
        var covered = RecordBytes(Covered("req~sum~1", "req~total~3"));

        CollectionAssert.AreEqual(plain, covered, System.Text.Encoding.UTF8.GetString(covered));
    }

    /// <summary>
    /// 결과 파일의 codeHash는 [Requirement]을 덮지 않는다. red 기록과 맞춰 보는 값이 연결을 고친다고 바뀌지 않는다. 같은 빌드 조건에서 [Requirement]만
    /// 다른 두 빌드의 codeHash가 같다.
    /// </summary>
    [TestMethod]
    public void Code_hash_does_not_cover_the_covers() => WithRepository((results, project) =>
    {
        string CodeHash(string members)
        {
            var directory = NewDirectory();
            try
            {
                using var built = Compile(Impl, members, SumId);
                built.RunInto(directory.FullName);
                var file = directory.GetFiles("*.result.json").Single();
                using var document = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
                Assert.IsTrue(document.RootElement.TryGetProperty("covers", out _) || !members.Contains("[Requirement", StringComparison.Ordinal),
                    "Precondition: the result file carries the covers of the build: " + document.RootElement);
                return document.RootElement.GetProperty("codeHash").GetString()!;
            }
            finally
            {
                Delete(directory);
            }
        }

        var plain = CodeHash(Covered());

        Assert.AreEqual(plain, CodeHash(Covered("req~sum~1")));
        Assert.AreEqual(plain, CodeHash(Covered("req~sum~2", "req~total~1")));
    });

    /// <summary>[Requirement]이 없으면 red 다음 green은 지금처럼 증명됨이고 리포트에 covers가 없다.</summary>
    [TestMethod]
    public void Without_covers_the_verdict_is_unchanged() => WithRepository((results, project) =>
    {
        var run = RedThenGreen(results, project, Covered(), Covered());

        Assert.AreEqual(Proven, run.Verdict(SumId), run.Stdout);
        Assert.AreEqual(0, run.ExitCode);
        CollectionAssert.AreEqual((string[])["id", "verdict", "red"], run.Entry(SumId).EnumerateObject().Select(p => p.Name).ToList(), run.Stdout);
    });
}
