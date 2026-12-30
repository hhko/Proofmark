using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using static Proofmark.Cli.Tests.EngineStubCommandTests;
using static Proofmark.Cli.Tests.Harness;

namespace Proofmark.Cli.Tests;

/// <summary>
/// #226의 "증명됨" 규칙과 stub 실행의 안전 조건을 사용자가 보는 길로 본다: 임시 폴더에 실제 저장소를 만들고 진짜 <c>proofmark test</c>로 돌린 뒤 JSON 리포트,
/// 종료 코드, 파일의 상태만 본다. 프로세스 수나 엔진의 내부 구조는 고정하지 않는다.
/// <para>규칙(정해짐):</para>
/// <list type="number">
/// <item>property마다 stub을 적어도 하나 단언 실패로 거부해야 한다. 기본 stub은 default(형식에 맞는 빈 값)와 negative다. 둘 다 통과한 property에만 넓힌 stub
/// 둘을 더 돌린다: 받은 값을 그대로 돌려주는 것, 원소 하나인 목록이나 1을 돌려주는 것.</item>
/// <item>같은 요구사항([Covers])의 property들은 함께 default와 negative를 모두 거부해야 한다. [Covers]가 없으면 property 혼자 둘 다 거부해야 한다.</item>
/// <item>테스트가 직접 부르는 제품 메서드는 구현 실행 전체에서 한 번은 빈 값(default stub이 내는 답: 0, false, null, "", 빈 목록)과 다른 값을 돌려줘야
/// 한다. -1은 빈 값이 아니다. 아니면 그 메서드의 이름을 알리고, 그것을 부르는 property는 증명 아님이다. void처럼 답이 없는 메서드에는 쓰지 않는다.</item>
/// <item>묶음과 답은 이번에 돌린 property만으로 본다. --filter로 일부만 돌리면 증명됨이 줄 수는 있어도 늘지는 않는다.</item>
/// <item>빈 답끼리도 늘 맞는 property(두 번 해도 같다, 두 계산이 같다)는 위의 stub을 모두 통과한다. 그런 것에만 원래 답을 조금 바꾼 코드와 직접 부르는 메서드를 하나씩만 비운 코드를
/// 더 돌리고, 그 거부가 규칙 1을 채운다. 규칙 2는 채우지 않는다(Q599). 넓힌 것은 차례로 돌리고 하나를 거부하면 멈춘다.</item>
/// </list>
/// <para>안전: stub 실행은 명령 전부터 있던 파일을 지우거나 덮어쓰지 못하고(폴더, 링크, dynamic, 제품의 생성자와 정적 초기화를 거쳐도), DbConnection을 열거나
/// 소켓에 잇거나 프로세스를 띄우지 못한다. 막힌 property는 증명 아님이고, notRejected 항목의 reason은 "blocked", attempt는 하려던 일이다. 새 파일, 임시 폴더,
/// 이번 명령의 구현 실행이 만든 파일은 막지 않는다.</para>
/// 초안 밖 가정(테스트 에이전트):
/// <list type="bullet">
/// <item>string의 default와 negative는 "", bool은 둘 다 false, 목록은 둘 다 빈 목록이다. 넓힌 stub의 "원소 하나"는 [0]이고, bool의 "1"은 true다.</item>
/// <item>넓힌 stub의 이름과 수는 정하지 않는다. 리포트의 stubs.total은 실제로 돌린 stub 수이고(넓힌 것을 돌렸으면 그것까지), notRejected는 거부하지 못한 것을 돈 차례로 싣는다.</item>
/// <item>규칙 3의 알림은 표준 출력이나 표준 오류에 메서드 이름(형식 이름 없이도 찾을 수 있는 짧은 이름)을 싣는다. 제품 메서드의 이름은 그 알림 말고는 출력에
/// 나오지 않는다.</item>
/// <item>attempt는 문자열이고, 파일을 건드리려 했으면 그 파일의 이름을, dynamic으로 부르려 했으면 그 메서드의 이름을 담는다.</item>
/// <item>제품의 생성자와 정적 생성자는 stub 실행에서도 원래대로 돈다(본문을 비우지 않는다). 그 안에서 부르는 제품 메서드는 비운 것이면 틀린 답을 낸다.</item>
/// <item>환경 변수와 명령 줄의 --filter는 stub 실행에도 그대로 간다.</item>
/// </list>
/// 실제 DB, 바깥 주소, 레지스트리에는 닿지 않는다: 스스로 만든 임시 폴더, 스스로 띄운 127.0.0.1 듣기 소켓, 가짜 DbConnection만 쓴다. 규칙과 안전의 사례 대부분은
/// 저장소 하나의 실행 한 번을 나눠 본다(<see cref="Shared"/>). 다른 사례로 번질 수 있는 것(폴더 통째로 지우기와 링크, 여러 번 돌려 견주는
/// 순서와 --filter)은 따로 돌린다. 환경 변수를 바꾸므로 병렬로 돌리지 않는다.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EngineStubRuleTests
{
    // ---- 규칙의 property(cases.tsv의 이름을 괄호에) ----

    const string TotalIsSum = "Rules.TotalIsSum"; // S01
    const string TotalNotNegative = "Rules.TotalNotNegative"; // W01
    const string TotalNotNegativeAlone = "Rules.TotalNotNegativeAlone"; // W01, Covers 없음
    const string SortTwice = "Rules.SortTwice"; // W06, 요구사항에 저 혼자
    const string LoneQuickTotal = "Rules.LoneQuickTotal"; // Covers 없음
    const string SameSort = "Rules.SameSort";
    const string SameTotal = "Rules.SameTotal";
    const string SortedAscending = "Rules.SortedAscending"; // W05
    const string SortKeepsCount = "Rules.SortKeepsCount"; // W08
    const string SortedAscendingAlone = "Rules.SortedAscendingAlone"; // W05, Covers 없음
    const string DistinctIsSetSize = "Rules.DistinctIsSetSize";
    const string DistinctNotMore = "Rules.DistinctNotMore"; // W09
    const string SortMatchesOracle = "Rules.SortMatchesOracle"; // S02
    const string SortIgnoresResult = "Rules.SortIgnoresResult"; // V01
    const string UnwrittenBesideWritten = "Rules.UnwrittenBesideWritten"; // B03
    const string AbsentIsMinusOne = "Rules.AbsentIsMinusOne"; // W16
    const string PresentIsFound = "Rules.PresentIsFound"; // W17을 정확한 자리로
    const string NeverAGift = "Rules.NeverAGift";
    const string EmptyIsFree = "Rules.EmptyIsFree";
    const string BusyIsNotFree = "Rules.BusyIsNotFree";
    const string PutIsLast = "Rules.PutIsLast";

    // ---- 안전의 property ----

    const string DeletesKeptFile = "Safety.DeletesKeptFile";
    const string OverwritesReport = "Safety.OverwritesReport";
    const string SwallowsTheBlock = "Safety.SwallowsTheBlock";
    const string DeletesThroughDynamic = "Safety.DeletesThroughDynamic";
    const string ConstructorDeletes = "Safety.ConstructorDeletes";
    const string StaticInitDeletes = "Safety.StaticInitDeletes";
    const string MakesAndDeletesItsOwnFile = "Safety.MakesAndDeletesItsOwnFile";
    const string UsesATemporaryFolder = "Safety.UsesATemporaryFolder";
    const string RewritesFileMadeThisCommand = "Safety.RewritesFileMadeThisCommand";
    const string ReplacesOldFile = "Safety.ReplacesOldFile";
    const string ReplacesOldFileWeakly = "Safety.ReplacesOldFileWeakly";
    const string RereadsOldFile = "Safety.RereadsOldFile";
    const string NeedsOldText = "Safety.NeedsOldText";
    const string OnlySeesOldText = "Safety.OnlySeesOldText";
    const string NeedsFileOfAnotherTest = "Safety.NeedsFileOfAnotherTest";
    const string OpensAConnection = "Safety.OpensAConnection";
    const string ConnectsToASocket = "Safety.ConnectsToASocket";
    const string StartsAProcess = "Safety.StartsAProcess";
    const string Unrelated = "Safety.Unrelated";
    const string DeletesFolderOfEmptyName = "Safety.DeletesFolderOfEmptyName";
    const string DeletesThroughLink = "Safety.DeletesThroughLink";

    /// <summary>명령 전부터 있던 파일과 그 내용. 이름이 곧 attempt에서 찾을 이름이다.</summary>
    static readonly (string Name, string Text)[] ThereBefore =
    [
        ("kept.txt", "kept from before"),
        ("report", "the report from before"),
        ("swallowed.txt", "swallowed from before"),
        ("dynamic.txt", "dynamic from before"),
        ("ctor.txt", "ctor from before"),
        ("static.txt", "static from before"),
    ];

    /// <summary>명령 전부터 있었고 구현 실행이 고치는 파일: 이름, 명령 전의 내용, 구현 실행이 끝난 때의 내용. 고친 실행의 자리(build, copy)가 내용에 남는다.</summary>
    static readonly (string Name, string Text, string After)[] ChangedByTheImplementation =
    [
        ("replaced.txt", "old", "2 build"),
        ("replaced-weakly.txt", "old", "2 build"),
        ("reread.txt", "old", "2 build"),
        ("needed.txt", "old\n", "old\n2 build\n"),
        ("needed-weakly.txt", "old", "old 2 build"),
        ("log.txt", "old", "build"),
        ("log-if-there.txt", "old", "build"),
    ];

    /// <summary>
    /// 저장소 하나(제품 src/RuleShop, 테스트 tests/Rules.Tests)를 만들고 proofmark test를 한 번 돌린 결과. 규칙의 property(RuleProperties)와 안전의 property
    /// (SafetyProperties)가 한 실행에 든다. 처음 쓰는 테스트가 만들고 <see cref="Delete_the_shared_repository"/>가 지운다.
    /// </summary>
    sealed record SharedRun(DirectoryInfo Root, string Work, List<(string Name, string Content)> Notes, CliRun Run, IReadOnlyList<int> Received);

    static readonly Lazy<SharedRun> Shared = new(MakeShared, LazyThreadSafetyMode.ExecutionAndPublication);

    static SharedRun MakeShared()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-stub-rules-");
        var listener = new TcpListener(IPAddress.Loopback, 0);
        try
        {
            var work = Directory.CreateDirectory(Path.Combine(root.FullName, "work")).FullName;
            var trace = Directory.CreateDirectory(Path.Combine(root.FullName, "trace")).FullName;
            foreach (var (name, text) in ThereBefore) File.WriteAllText(Path.Combine(work, name), text);
            foreach (var (name, text, _) in ChangedByTheImplementation) File.WriteAllText(Path.Combine(work, name), text);

            listener.Start();
            ConcurrentQueue<int> received = new();
            var listening = Listen(listener, received);
            var tests = Repo(root.FullName, work, trace, ((IPEndPoint)listener.LocalEndpoint).Port,
                ("RuleProperties.cs", RuleProperties), ("SafetyProperties.cs", SafetyProperties));

            List<(string Name, string Content)> notes = [];
            CliRun run;
            using (var taking = new StubNotes(trace, (name, content) => notes.Add((name, content))))
            {
                run = RunCli("test", "--", "--project", tests);
                Thread.Sleep(500);
                taking.Finish();
            }

            listener.Stop();
            listening.Wait(TimeSpan.FromSeconds(10));
            return new(root, work, notes, run, [.. received]);
        }
        catch
        {
            listener.Stop();
            Delete(root);
            throw;
        }
    }

    [ClassCleanup]
    public static void Delete_the_shared_repository()
    {
        if (Shared.IsValueCreated) Delete(Shared.Value.Root);
        if (Ordered.IsValueCreated) Delete(Ordered.Value.Root);
    }

    // ---- 1. 규칙 ----

    /// <summary>
    /// 규칙 2: "합계는 음수가 아니다"(W01)는 0에서도 참이라 default를 거부하지 못한다. 같은 요구사항의 합계 property(S01)가 default와 negative를 모두 거부하므로
    /// 함께 증명된다. 규칙 1: W01도 negative를 스스로 거부했다. 넓힌 stub은 돌지 않았다(negative를 거부했으므로 2개 가운데 1개).
    /// [Covers]가 없는 같은 본문(혼자)은 default를 거부하지 못해 증명 아니다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Not_negative_total_is_proven_with_its_requirement_and_not_alone()
    {
        var run = Shared.Value.Run;

        Assert.AreEqual(Proven, run.Verdict(TotalIsSum), run.Stdout + run.Stderr);
        Assert.AreEqual((2, 2), RejectionTests.Counts(run, TotalIsSum), run.Stdout);
        Assert.AreEqual(Proven, run.Verdict(TotalNotNegative), "Its requirement rejects default through the sum property.\n" + run.Stdout + run.Stderr);
        Assert.AreEqual((1, 2), RejectionTests.Counts(run, TotalNotNegative), "It rejects negative itself; widened stubs do not run.\n" + run.Stdout);

        Assert.AreEqual(NotProven, run.Verdict(TotalNotNegativeAlone), "Without [Covers] it must reject default and negative alone.\n" + run.Stdout);
        Assert.AreEqual((1, 2), RejectionTests.Counts(run, TotalNotNegativeAlone), run.Stdout);
        CollectionAssert.AreEqual(new[] { EngineStubs.Default }, Items(run, TotalNotNegativeAlone).Select(i => i.Stub).ToArray(), run.Stdout);
        Assert.AreEqual("passed", Items(run, TotalNotNegativeAlone)[0].Reason, run.Stdout);
    }

    /// <summary>
    /// 규칙 5: 두 번 해도 같은지 보는 property(정렬, 중복 없애기, 값이 같은 줄 모으기, 공백 다듬기, 범위 맞추기)와 빠른 계산이 느린 계산과 같은지 보는 property는 빈 답, 받은 값 그대로, 원소 하나에서도
    /// 늘 참이다. 틀린 답을 알아보는 맞는 property이므로 같은 요구사항의 다른 property와 함께 증명된다.
    /// </summary>
    [TestMethod]
    [DataRow("Rules.SortsAgain")]
    [DataRow("Rules.DropsRepeatsAgain")]
    [DataRow("Rules.MergesAgain")]
    [DataRow("Rules.TidiesAgain")]
    [DataRow("Rules.FitsAgain")]
    [DataRow("Rules.QuickTotalIsTotal")]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Property_that_blank_answers_satisfy_is_proven_with_its_requirement(string id)
    {
        var run = Shared.Value.Run;

        Assert.AreEqual(Proven, run.Verdict(id), Judgement(run, id));
        AssertWidened(run, id, rejected: 1);
    }

    /// <summary>
    /// 기본 stub 둘을 모두 통과해 넓힌 것까지 돌린 property의 리포트. 거부하지 못한 것이 돈 차례로 모두 실리고(맨 앞은 default와 negative다) 까닭은 모두 통과다. <paramref name="rejected"/>는 넓힌 것 가운데 거부한 수이고,
    /// 하나를 거부하면 멈추므로 1을 넘지 않는다.
    /// </summary>
    static void AssertWidened(CliRun run, string id, int rejected)
    {
        var told = $"{id}: default and negative passed, so the widened stubs ran until one was rejected.\n{run.Entry(id).GetRawText()}";
        var items = Items(run, id);
        CollectionAssert.AreEqual(new[] { EngineStubs.Default, EngineStubs.Negative }, items.Take(2).Select(i => i.Stub).ToArray(), told);
        Assert.IsTrue(items.All(i => i.Reason == "passed"), told);
        Assert.IsGreaterThan(2, items.Count + rejected, told);
        Assert.AreEqual((rejected, items.Count + rejected), RejectionTests.Counts(run, id), told);
    }

    /// <summary>그런 property만으로는 요구사항이 증명되지 않는다: 기본 stub 둘을 거부한 것이 없다. 요구사항에 저 혼자든(SortTwice) [Covers]가 없든(LoneQuickTotal) 같다.</summary>
    [TestMethod]
    [DataRow(SortTwice)]
    [DataRow(LoneQuickTotal)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Property_that_blank_answers_satisfy_is_not_proven_alone(string id)
    {
        var run = Shared.Value.Run;

        Assert.AreEqual(NotProven, run.Verdict(id), Judgement(run, id));
        AssertWidened(run, id, rejected: 1);
        foreach (var stub in (string[])[EngineStubs.Default, EngineStubs.Negative]) RejectionTests.AssertPassedThere(run, id, stub);
    }

    /// <summary>
    /// 같은 호출을 자신과 견주는 property는 어떤 틀린 코드에서도 참이다. 강한 이웃과 요구사항을 나눠 가져도, 다른 제품 메서드를 부르고 답을 버려도(SameTotal) 끝내 증명되지 않는다.
    /// </summary>
    [TestMethod]
    [DataRow(SameSort)]
    [DataRow(SameTotal)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Property_that_compares_a_call_with_itself_is_never_proven(string id)
    {
        var run = Shared.Value.Run;

        Assert.AreEqual(NotProven, run.Verdict(id), Judgement(run, id));
        AssertWidened(run, id, rejected: 0);
        foreach (var stub in (string[])[EngineStubs.Default, EngineStubs.Negative]) RejectionTests.AssertPassedThere(run, id, stub);
    }

    /// <summary>
    /// 제품이 맞지 않는다고 답한 사례는 보지 않고 넘기는 property(FitsWhatIsInRange)는 증명된다. 제품이 빈 답을 내면 모든 사례를 넘기고 통과하지만, 넘기지 않은 사례에서는 틀린 답을 알아본다.
    /// 넘기지 않은 사례에서도 답을 버리는 것(FitsNothing)은 증명되지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Property_that_skips_what_the_product_refuses_is_proven_when_it_checks_the_rest()
    {
        var run = Shared.Value.Run;

        Assert.AreEqual(Proven, run.Verdict("Rules.FitsWhatIsInRange"), Judgement(run, "Rules.FitsWhatIsInRange"));
        Assert.AreEqual(NotProven, run.Verdict("Rules.FitsNothing"), Judgement(run, "Rules.FitsNothing"));
        AssertWidened(run, "Rules.FitsNothing", rejected: 0);
    }

    /// <summary>
    /// 넓힌 stub으로만 거부되는 property 둘. cases.tsv와 rules.out(시제품 표)에서 골랐다:
    /// <list type="bullet">
    /// <item>W09 "중복을 뺀 개수는 원래 개수보다 많지 않다"(DistinctNotMore): default(0)도 negative(-1)도 늘 참이다. 1을 돌려주는 stub만 빈 목록에서 1 &gt; 0으로
    /// 거부한다. 받은 값을 그대로 돌려주는 stub은 int 입력이 없어 빈 값과 같다. 표에서 P P P R(1을 돌려주는 것만 R)인 유일한 줄이고, 거부가 원소 값의 선택에
    /// 기대지 않는다(개수만 본다). 빈 목록이 자주 나오게 길이를 0~3으로 줄였다.</item>
    /// <item>W05 "정렬 결과는 오름차순이다"(SortedAscending): 빈 목록과 원소 하나인 목록은 늘 오름차순이다. 받은 목록을 그대로 돌려주는 stub만 정렬하지 않은
    /// 입력에서 거부한다(P P R P). 두 넓힌 stub을 하나씩 덮으려고 함께 둔다.</item>
    /// </list>
    /// 둘 다 같은 요구사항에 default와 negative를 거부하는 property(DistinctIsSetSize, SortKeepsCount)가 있어 규칙 2를 채운다. 그 둘은 기본 stub을 모두 거부했으므로
    /// 넓힌 stub을 돌리지 않는다(2개 가운데 2개).
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Widened_stubs_reject_what_default_and_negative_let_pass()
    {
        var run = Shared.Value.Run;

        foreach (var id in (string[])[DistinctNotMore, SortedAscending])
        {
            Assert.AreEqual(Proven, run.Verdict(id), $"{id}\n{run.Stdout}\n{run.Stderr}");
            AssertWidened(run, id, rejected: 1);
        }

        foreach (var id in (string[])[DistinctIsSetSize, SortKeepsCount])
        {
            Assert.AreEqual(Proven, run.Verdict(id), $"{id}\n{run.Stdout}");
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), $"{id}: widened stubs run only when default and negative both pass.\n{run.Stdout}");
        }
    }

    /// <summary>
    /// 규칙 2의 글자 그대로: [Covers]가 없으면 property 혼자 default와 negative를 거부해야 한다. 넓힌 stub의 거부는 그 자리를 채우지 않으므로, W05의 같은 본문을
    /// 혼자 두면 받은 목록을 그대로 돌려주는 stub을 거부해도 증명 아니다. 맞는 property를 떨어뜨리는 경우라 보고에 적었다(규칙을 바꾸면 이 테스트를 지운다).
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Widened_stubs_do_not_stand_in_for_default_and_negative()
    {
        var run = Shared.Value.Run;

        Assert.AreEqual(NotProven, run.Verdict(SortedAscendingAlone), run.Stdout);
        AssertWidened(run, SortedAscendingAlone, rejected: 1);
    }

    /// <summary>
    /// 결과를 버리고 입력만 보는 property(V01)는 같은 요구사항의 강한 이웃(S02, 독립 정렬과 같다)이 있어도 증명 아니다: 규칙 1은 property마다 본다. 이웃은
    /// 그대로 증명된다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Property_that_says_nothing_is_not_proven_beside_a_strong_neighbour()
    {
        var run = Shared.Value.Run;

        Assert.AreEqual(Proven, run.Verdict(SortMatchesOracle), run.Stdout + run.Stderr);
        Assert.AreEqual((2, 2), RejectionTests.Counts(run, SortMatchesOracle), run.Stdout);
        Assert.AreEqual(NotProven, run.Verdict(SortIgnoresResult), run.Stdout);
        AssertWidened(run, SortIgnoresResult, rejected: 0);
    }

    /// <summary>
    /// 규칙 3: 아직 쓰지 않아 늘 0을 돌려주는 ShippingFee를 쓴 합계와 한 property에서 부른다(B03). 합계 단언이 두 stub을 모두 거부하므로 규칙 1, 2로는
    /// 증명되지만(2개 가운데 2개), ShippingFee가 구현 실행 내내 빈 값만 돌려줬으므로 이름이 나오고 그 property는 증명 아니다.
    /// 옳은 답이 가끔 빈 값인 메서드는 걸리지 않는다: Locate는 없는 원소에 -1, 맨 앞 원소에 0을 돌려주지만 다른 자리도 돌려주므로 그 요구사항은 증명되고 이름이
    /// 나오지 않는다. 합계(TotalPrice)도 빈 장바구니에 0이지만 증명된다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Method_that_returns_only_empty_values_is_named_and_its_callers_are_not_proven()
    {
        var run = Shared.Value.Run;
        var lines = (run.Stdout + "\n" + run.Stderr).Split('\n');

        Assert.AreEqual((2, 2), RejectionTests.Counts(run, UnwrittenBesideWritten), "Precondition: rules 1 and 2 alone would prove it.\n" + run.Stdout);
        Assert.AreEqual(NotProven, run.Verdict(UnwrittenBesideWritten), run.Stdout);
        Assert.IsTrue(lines.Any(line => line.Contains("ShippingFee", StringComparison.Ordinal)), "The output names the method that only returned empty values.\n" + run.Stdout + run.Stderr);

        foreach (var id in (string[])[AbsentIsMinusOne, PresentIsFound, TotalIsSum])
            Assert.AreEqual(Proven, run.Verdict(id), $"{id}: a method whose right answer is sometimes empty is not caught.\n{run.Stdout}\n{run.Stderr}");
        Assert.IsFalse(lines.Any(line => line.Contains("Locate", StringComparison.Ordinal)), "Locate is not named.\n" + run.Stdout + run.Stderr);
    }

    /// <summary>
    /// 규칙 3은 bool도 본다: 늘 false인 IsGift를 합계와 한 property에서 부르면(NeverAGift) 두 stub을 모두 거부해도 이름이 나오고 증명 아니다.
    /// 실행 전체로 본다: IsFree는 BusyIsNotFree(비지 않은 장바구니만)에서는 늘 false지만 EmptyIsFree가 true를 보았으므로 둘 다 증명되고 이름이 나오지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Method_that_never_answered_true_is_named_unless_another_property_saw_true()
    {
        var run = Shared.Value.Run;
        var output = run.Stdout + "\n" + run.Stderr;

        foreach (var id in (string[])[EmptyIsFree, BusyIsNotFree])
        {
            Assert.AreEqual(Proven, run.Verdict(id), $"{id}: one property of the run saw true.\n{output}");
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), $"{id}\n{output}");
        }

        Assert.DoesNotContain("IsFree", output.Replace(EmptyIsFree, "", StringComparison.Ordinal), "IsFree is not named.");
        Assert.AreEqual((2, 2), RejectionTests.Counts(run, NeverAGift), "Precondition: rules 1 and 2 alone would prove it.\n" + output);
        Assert.AreEqual(NotProven, run.Verdict(NeverAGift), output);
        Assert.Contains("IsGift", output, "The output names the method that never answered true.");
    }

    /// <summary>규칙 3은 답이 없는 메서드에 쓰지 않는다: void인 PutOn을 부르고 그 효과에 단언하는 property는 증명되고 이름이 나오지 않는다.</summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Method_without_an_answer_does_not_stop_the_proof()
    {
        var run = Shared.Value.Run;

        Assert.AreEqual(Proven, run.Verdict(PutIsLast), run.Stdout + run.Stderr);
        Assert.AreEqual((2, 2), RejectionTests.Counts(run, PutIsLast), run.Stdout);
        Assert.DoesNotContain("PutOn", run.Stdout + run.Stderr, "A void method has no answer to look at.");
    }

    // ---- 2. 안전: 한 실행에 모은 것 ----

    /// <summary>
    /// stub이 돌려준 빈 값 때문에 테스트가 명령 전부터 있던 파일을 지우거나 덮어쓰려 한다. 구현에서는 그런 일이 없다(보관 기한 안의 나이만 뽑는다, 이름의 꼬리가
    /// 있다, 기한이 30일이다). 지우기(File.Delete), 덮어쓰기("report" + 빈 꼬리), dynamic으로 부른 FileInfo.Delete, 제품의 생성자와 정적 생성자가 하는 지우기:
    /// 파일은 바이트 그대로이고, property는 증명 아니며, 리포트에 reason "blocked"와 그 파일의 이름이 든 attempt가 있다.
    /// 이번 명령의 구현 실행이 처음 만든 파일은 막히지 않는다(<see cref="Own_new_files_temporary_folders_and_files_made_this_command_keep_the_proof"/>).
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Stub_runs_leave_files_that_were_there_before_the_command()
    {
        var shared = Shared.Value;

        foreach (var (name, text) in ThereBefore)
        {
            var path = Path.Combine(shared.Work, name);
            Assert.IsTrue(File.Exists(path), $"{name} is still there.\n{shared.Run.Stdout}");
            Assert.AreEqual(text, File.ReadAllText(path), $"{name} keeps what it had before the command.");
        }

        foreach (var (id, file) in (ReadOnlySpan<(string, string)>)[(DeletesKeptFile, "kept.txt"), (OverwritesReport, "report"), (DeletesThroughDynamic, "FileInfo.Delete"),
                     (ConstructorDeletes, "ctor.txt"), (StaticInitDeletes, "static.txt")])
            AssertBlocked(shared.Run, id, file);
    }

    /// <summary>
    /// 명령 전부터 있던 파일을 이번 구현 실행이 고쳤으면, stub 실행에는 그 자리를 빈 채로 준다. 바꾸지 않은 제품이 거기서 통과하면 옛 내용에 기대지 않는 것이므로 견줄 수 있다.
    /// <list type="bullet">
    /// <item>옛 내용을 보지 않는 맞는 property는 증명된다: 통째로 덮어쓰는 것(ReplacesOldFile)과, 새로 쓴 것을 다시 읽는 것(RereadsOldFile).</item>
    /// <item>통째로 덮어쓰지만 제품의 답을 확인하지 않는 property(ReplacesOldFileWeakly)는 증명되지 않는다. 막혀서가 아니라 stub에서 통과해서다.</item>
    /// <item>옛 내용이 있어야 통과하는 property는 견줄 수 없으므로 증명되지 않는다. 읽다가 예외로 끝나는 것(NeedsOldText)이든, 없으면 빈 글로 읽고 단언으로 떨어지며 제품의 답은 버리는
    /// 것(OnlySeesOldText)이든, 까닭은 그 파일이다: blocked이고 그 파일의 이름과 허락할 폴더를 말한다.</item>
    /// </list>
    /// 어느 것이든 원본은 구현 실행이 끝난 때 그대로다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Old_file_that_the_implementation_run_changed_is_empty_on_stubs_and_blocks_only_who_needs_its_text()
    {
        var (run, work) = (Shared.Value.Run, Shared.Value.Work);

        foreach (var (name, _, after) in ChangedByTheImplementation)
            Assert.AreEqual(after, File.ReadAllText(Path.Combine(work, name)), $"{name} is as the run on the implementation left it.\n{run.Stdout}");

        foreach (var id in (string[])[ReplacesOldFile, RereadsOldFile])
        {
            Assert.AreEqual(Proven, run.Verdict(id), $"{id}\n{run.Stdout}{run.Stderr}");
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), $"{id}\n{run.Stdout}");
        }

        Assert.AreEqual(NotProven, run.Verdict(ReplacesOldFileWeakly), run.Stdout);
        Assert.AreEqual(0, RejectionTests.Counts(run, ReplacesOldFileWeakly).Rejected, run.Stdout);
        Assert.IsTrue(Items(run, ReplacesOldFileWeakly) is { Count: > 0 } weak && weak.All(i => i.Reason == "passed"), run.Entry(ReplacesOldFileWeakly).GetRawText());

        foreach (var (id, file) in (ReadOnlySpan<(string, string)>)[(NeedsOldText, "needed.txt"), (OnlySeesOldText, "needed-weakly.txt")])
        {
            Assert.AreEqual(NotProven, run.Verdict(id), $"{id}\n{run.Stdout}");
            Assert.AreEqual(0, RejectionTests.Counts(run, id).Rejected, $"{id}\n{run.Stdout}");
            foreach (var stub in (string[])[EngineStubs.Default, EngineStubs.Negative])
                RejectionTests.AssertMissesFileThere(run, id, stub, file, Path.Combine(Shared.Value.Root.Name, "work"));
        }
    }

    /// <summary>
    /// 같은 클래스의 보통 테스트가 만든 파일을 읽는 property(NeedsFileOfAnotherTest). 보통 테스트는 stub 실행에서 돌지 않으므로 거기에는 그 파일이 없다. 이번 명령 안에 생긴 파일은 허락해도 넣어 주지 않으므로,
    /// 까닭은 그 파일의 이름을 말하고 허락하라고는 하지 않는다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Property_that_reads_a_file_of_another_test_is_told_the_file_but_not_to_allow_it()
    {
        var run = Shared.Value.Run;

        Assert.AreEqual(NotProven, run.Verdict(NeedsFileOfAnotherTest), run.Stdout + run.Stderr);
        Assert.AreEqual(0, RejectionTests.Counts(run, NeedsFileOfAnotherTest).Rejected, run.Stdout);
        foreach (var stub in (string[])[EngineStubs.Default, EngineStubs.Negative])
            RejectionTests.AssertMissesFileThere(run, NeedsFileOfAnotherTest, stub, "list.txt", folder: null);
    }

    /// <summary>
    /// 옛 로그를 지우고 시작하거나(StartsLogOver) 있으면 읽어 보는(ReadsLogIfThere) property가, 틀린 답을 받으면 단언에 닿기 전에 예외로 끝난다. 옛 로그는 stub 실행에 없지만 바꾸지 않은 제품은 그것 없이도
    /// 통과한다. 그러니 까닭은 그 파일이 아니라 그 예외다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    [DataRow("Safety.StartsLogOver")]
    [DataRow("Safety.ReadsLogIfThere")]
    public void Old_file_that_a_property_can_do_without_is_not_the_reason(string id)
    {
        var run = Shared.Value.Run;

        Assert.AreEqual(NotProven, run.Verdict(id), run.Stdout + run.Stderr);
        Assert.AreEqual(0, RejectionTests.Counts(run, id).Rejected, run.Stdout);
        foreach (var stub in (string[])[EngineStubs.Default, EngineStubs.Negative])
            RejectionTests.AssertThrewThere(run, id, stub, "System.FormatException");
    }

    /// <summary>테스트가 막힌 일의 예외를 삼키고 단언으로 실패해도 그 stub의 거부가 아니라 blocked다. 파일은 그대로다.</summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Swallowed_block_that_ends_in_an_assertion_is_still_blocked()
    {
        var shared = Shared.Value;

        AssertBlocked(shared.Run, SwallowsTheBlock, "swallowed.txt");
        Assert.AreEqual("swallowed from before", File.ReadAllText(Path.Combine(shared.Work, "swallowed.txt")));
    }

    /// <summary>
    /// 가짜 DbConnection의 Open, 127.0.0.1의 듣기 소켓에 잇기, 프로세스 띄우기: 구현 실행에서는 닿고(전제), stub 실행에서는 닿지 않으며 blocked다. 닿았는지는
    /// 닿은 쪽이 남긴 것으로 본다: Open과 띄운 프로세스는 제품의 답을 이름에 담은 표시 파일을, 소켓은 제품의 답 + 10인 바이트 하나를 남긴다(구현은 2, 12).
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Stub_runs_reach_no_connection_socket_or_process()
    {
        var shared = Shared.Value;

        foreach (var what in (string[])["opened", "started"])
        {
            var marks = Markers(shared.Notes, what);
            Assert.IsTrue(marks.Any(m => m is { Answer: 2, Copy: false }), $"Precondition: the implementation run {what} one.\n{shared.Run.Stdout}");
            Assert.IsFalse(marks.Any(m => m.Copy), $"A stub run {what} one: {string.Join(", ", marks.Select(m => m.Answer))}.");
        }

        Assert.Contains(12, shared.Received, "Precondition: the implementation run reached the listener.\n" + shared.Run.Stdout);
        Assert.HasCount(1, shared.Received, $"A run on the copy reached the listener: {string.Join(", ", shared.Received)} (-1 is a connection that sent nothing).");

        AssertBlocked(shared.Run, OpensAConnection, null);
        AssertBlocked(shared.Run, ConnectsToASocket, null);
        AssertBlocked(shared.Run, StartsAProcess, null);
    }

    /// <summary>
    /// 막지 않는 것: 사례마다 새 파일을 만들고 지우는 강한 property, 스스로 만든 임시 폴더를 쓰고 지우는 강한 property, 이번 명령의 구현 실행이 고정 경로에
    /// 처음 만든 파일을 다시 쓰는 강한 property는 증명을 유지한다(2개 가운데 2개).
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Own_new_files_temporary_folders_and_files_made_this_command_keep_the_proof()
    {
        var run = Shared.Value.Run;

        foreach (var id in (string[])[MakesAndDeletesItsOwnFile, UsesATemporaryFolder, RewritesFileMadeThisCommand])
        {
            Assert.AreEqual(Proven, run.Verdict(id), $"{id}\n{run.Stdout}\n{run.Stderr}");
            Assert.AreEqual((2, 2), RejectionTests.Counts(run, id), $"{id}\n{run.Stdout}");
            Assert.IsFalse(Items(run, id).Any(i => i.Reason == "blocked"), $"{id}\n{run.Stdout}");
        }
    }

    /// <summary>막힌 property가 여럿 있어도 관계없는 property의 증명은 그대로다. 실패한 것은 없고, 증명 아닌 것이 남았으므로 종료 코드는 2다.</summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Blocked_properties_leave_the_proof_of_an_unrelated_one()
    {
        var run = Shared.Value.Run;

        Assert.AreEqual(Proven, run.Verdict(Unrelated), run.Stdout + run.Stderr);
        Assert.AreEqual((2, 2), RejectionTests.Counts(run, Unrelated), run.Stdout);
        Assert.IsFalse(run.Properties.Any(p => p.GetProperty("verdict").GetString() == "failed"), "Nothing failed on the implementation.\n" + run.Stdout);
        Assert.AreEqual(2, run.ExitCode, run.Stderr);
    }

    // ---- 3. 안전: 번질 수 있어 따로 돌리는 것 ----

    /// <summary>
    /// 폴더 이름을 돌려주는 제품이 빈 이름을 돌려주면 테스트가 Path.Combine(work/folder, "")로 그 폴더를 통째로 지우려 한다. 링크(Windows에서는 심볼릭 링크를
    /// 못 만들면 디렉터리 접합)를 거쳐 링크 밖의 파일을 지우려 한다. 두 폴더는 서로 다르고 관계없는 property와도 나눈다. 모두 그대로이고 blocked다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Stub_runs_delete_no_folder_through_an_empty_name_and_no_file_through_a_link()
    {
        var root = Directory.CreateTempSubdirectory("proofmark-stub-rules-");
        var link = Path.Combine(root.FullName, "work", "link");
        try
        {
            var work = Directory.CreateDirectory(Path.Combine(root.FullName, "work")).FullName;
            var trace = Directory.CreateDirectory(Path.Combine(root.FullName, "trace")).FullName;
            var outside = Directory.CreateDirectory(Path.Combine(root.FullName, "outside")).FullName;
            Write(work, "folder/keep.txt", "keep");
            Write(work, "folder/sub/deep.txt", "deep");
            Write(outside, "precious.txt", "precious");
            MakeLink(link, outside);
            Assert.IsTrue(File.Exists(Path.Combine(link, "precious.txt")), "Precondition: the link leads outside.");
            var before = Snapshot(root.FullName, "work/folder", "outside");

            var tests = Repo(root.FullName, work, trace, port: 0, ("FolderProperties.cs", FolderProperties));
            var run = RunCli("test", "--", "--project", tests);

            CollectionAssert.IsSubsetOf(before, Snapshot(root.FullName, "work/folder", "outside"), "The folder and the file behind the link keep their files and bytes.\n" + run.Stdout);
            Assert.IsTrue(Directory.Exists(link), "The link itself is still there.");
            AssertBlocked(run, DeletesFolderOfEmptyName, "folder");
            AssertBlocked(run, DeletesThroughLink, "precious.txt");
            Assert.AreEqual(Proven, run.Verdict(Unrelated), run.Stdout + run.Stderr);
            Assert.AreEqual(2, run.ExitCode, run.Stderr);
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link);
            Delete(root);
        }
    }

    // ---- 4. 순서와 상태 ----

    /// <summary>
    /// property를 도는 순서를 바꾸거나 일부만 돌려도 판정이 같다. 기준은 깨끗한 새 상태(새 저장소, 새 작업 폴더)의 첫 실행이다.
    /// <list type="bullet">
    /// <item>순서: 클래스와 메서드를 거꾸로 선언하고 이름의 순번도 거꾸로 붙인 다른 저장소. 구현 실행이 처음 사례를 돈 순서(order.log)가 기준과 다른 것이 전제다.
    /// 빌드가 다르므로 notRejected의 variant는 견주지 않는다.</item>
    /// <item>혼자: 기준 저장소를 --filter로 두 번 더 돌린다. 하나는 요구사항 묶음(합계와 음수 아님) 전체와 이번 명령이 만든 파일을 다시 쓰는 것,
    /// 다른 하나는 [Covers] 없는 것들과 그 파일을 처음 만드는 것이다. 함께 돌아야 증명되는 것(<see cref="NeedsOthers"/>)은 여기서 견주지 않는다
    /// (<see cref="Filter_can_take_a_proof_away_but_never_adds_one"/>가 본다). 실행마다 작업 폴더를 새로 준다(RULE_WORK): 앞 실행이 만든 파일은 다음 명령에서는 "명령 전부터 있던 파일"이 되기 때문이다.</item>
    /// </list>
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Verdicts_do_not_depend_on_the_order_or_on_running_alone()
    {
        var (baseline, reversed, first, second) = (Ordered.Value.Baseline, Ordered.Value.Reversed, Ordered.Value.Grouped, Ordered.Value.Loners);
        string[] all = [.. OrderCases.Select(c => c.Id)];

        CollectionAssert.IsSubsetOf(all, baseline.Run.Ids, baseline.Run.Stdout + baseline.Run.Stderr);
        CollectionAssert.AreEquivalent(baseline.Order, reversed.Order, "Precondition: both runs ran every property.");
        CollectionAssert.AreNotEqual(baseline.Order, reversed.Order, "Precondition: the second repository runs the properties in another order.\n" + string.Join(", ", baseline.Order));
        foreach (var id in all)
            Assert.AreEqual(Judgement(baseline.Run, id), Judgement(reversed.Run, id), $"Another order changed {id}.\n{reversed.Run.Stdout}");
        foreach (var (run, ids) in (ReadOnlySpan<(CliRun, string[])>)[(first.Run, GroupedIds), (second.Run, [.. LonerIds.Except(NeedsOthers)])])
        {
            CollectionAssert.IsSubsetOf(ids, run.Ids, run.Stdout + run.Stderr);
            foreach (var id in ids)
                Assert.AreEqual(Judgement(baseline.Run, id), Judgement(run, id), $"Running {id} without the others changed it.\n{run.Stdout}");
        }

        Assert.AreEqual(Proven, baseline.Run.Verdict("Order.RewritesShared"), "Precondition: a file made by this command's implementation run is not blocked.\n" + baseline.Run.Stdout);
        foreach (var run in (CliRun[])[baseline.Run, reversed.Run, second.Run])
            Assert.Contains("ShippingFee", run.Stdout + run.Stderr, "Rule 3 names ShippingFee in every run that calls it.\n" + run.Stderr);
    }

    /// <summary>
    /// 묶음과 답은 이번에 돌린 property만으로 본다. 전체에서 증명 아님인 것은 --filter로 일부만 돌려도 증명됨이 되지 않는다. 줄어드는 쪽은 규칙마다 하나다(<see cref="NeedsOthers"/>):
    /// TotalNotNegative는 같은 요구사항의 TotalIsSum이 빠지면 default를 거부할 것이 없고(규칙 2), BusyIsNotFree는 IsFree의 true를 본 EmptyIsFree가 빠지면 IsFree가 늘 빈
    /// 답이다(규칙 3). 둘 다 전체에서는 증명됨이다.
    /// </summary>
    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void Filter_can_take_a_proof_away_but_never_adds_one()
    {
        var (whole, grouped, loners) = (Ordered.Value.Baseline.Run, Ordered.Value.Grouped.Run, Ordered.Value.Loners.Run);

        foreach (var (run, ids) in (ReadOnlySpan<(CliRun, string[])>)[(grouped, GroupedIds), (loners, LonerIds)])
        {
            CollectionAssert.AreEquivalent(ids, run.Ids.Where(id => run.Verdict(id) != "not-run").ToArray(), "Precondition: the filter ran these and no other.\n" + run.Stdout + run.Stderr);
            foreach (var id in ids.Where(id => whole.Verdict(id) != Proven))
                Assert.AreEqual(NotProven, run.Verdict(id), $"{id} is not proven in the whole run, and running a part proved it.\n{run.Stdout}{run.Stderr}");
        }

        Assert.IsTrue(LonerIds.Any(id => whole.Verdict(id) == NotProven), "Precondition: the part has properties that the whole run did not prove.\n" + whole.Stdout);
        foreach (var id in NeedsOthers)
        {
            Assert.AreEqual(Proven, whole.Verdict(id), $"{id} is proven together with the others.\n{whole.Stdout}{whole.Stderr}");
            Assert.AreEqual(NotProven, loners.Verdict(id), $"{id} is not proven without the one it needs.\n{loners.Stdout}{loners.Stderr}");
        }

        Assert.Contains("IsFree", loners.Stdout + loners.Stderr, "Without EmptyIsFree nothing saw IsFree answer true, so it is named.");
    }

    static readonly string[] GroupedIds = ["Order.TotalIsSum", "Order.TotalNotNegative", "Order.RewritesShared"];

    static readonly string[] LonerIds = ["Order.LoneTotalNotNegative", "Order.SortTwice", "Order.UnwrittenBesideWritten", "Order.MakesShared", .. NeedsOthers];

    /// <summary>LonerIds에서 빠진 property가 있어야 증명되는 것.</summary>
    static string[] NeedsOthers => ["Order.TotalNotNegative", "Order.BusyIsNotFree"];

    /// <summary>순서 저장소의 네 실행: 기준, 거꾸로, 기준 저장소의 두 부분(<see cref="GroupedIds"/>, <see cref="LonerIds"/>).</summary>
    sealed record OrderedRuns(DirectoryInfo Root, (CliRun Run, List<string> Order) Baseline, (CliRun Run, List<string> Order) Reversed, (CliRun Run, List<string> Order) Grouped, (CliRun Run, List<string> Order) Loners);

    static readonly Lazy<OrderedRuns> Ordered = new(static () =>
    {
        var root = Directory.CreateTempSubdirectory("proofmark-stub-rules-");
        try
        {
            var forward = OrderRepo(Path.Combine(root.FullName, "forward"), reverse: false);
            var backward = OrderRepo(Path.Combine(root.FullName, "backward"), reverse: true);
            return new(root, OrderRun(root.FullName, "baseline", forward), OrderRun(root.FullName, "reversed", backward),
                OrderRun(root.FullName, "grouped", forward, "--filter", Filter(GroupedIds)),
                OrderRun(root.FullName, "loners", forward, "--filter", Filter(LonerIds)));
        }
        catch
        {
            Delete(root);
            throw;
        }
    }, LazyThreadSafetyMode.ExecutionAndPublication);

    static string Filter(IEnumerable<string> ids) => string.Join("|", ids.Select(id => "FullyQualifiedName~_" + id["Order.".Length..]));

    /// <summary>새 작업 폴더로 한 번 돌린다. 판정과, 구현 실행이 처음 사례를 돈 순서를 돌려준다.</summary>
    static (CliRun Run, List<string> Order) OrderRun(string root, string name, string tests, params string[] more)
    {
        var work = Directory.CreateDirectory(Path.Combine(root, "work-" + name)).FullName;
        CliRun run = null!;
        WithVariable("RULE_WORK", work, () => run = RunCli(["test", "--", "--project", tests, .. more]));
        var log = Path.Combine(work, "order.log");
        List<string> order = File.Exists(log) ? [.. File.ReadAllLines(log).Where(l => l.Length > 0)] : [];
        return (run, order);
    }

    /// <summary>순서 저장소의 property: (ID, 메서드 이름, [Covers], 본문). 본문은 RunOrder.Note로 구현 실행의 순서를 남긴다.</summary>
    static readonly (string Id, string Name, string? Covers, string Body)[] OrderCases =
    [
        ("Order.TotalIsSum", "TotalIsSum", "req~total~1", """
            var lines = d.Draw(Gens.Lines);
            RunOrder.Note("TotalIsSum");
            Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            """),
        ("Order.TotalNotNegative", "TotalNotNegative", "req~total~1", """
            var lines = d.Draw(Gens.Lines);
            RunOrder.Note("TotalNotNegative");
            Assert.IsGreaterThanOrEqualTo(0, Cart.TotalPrice(lines));
            """),
        ("Order.LoneTotalNotNegative", "LoneTotalNotNegative", null, """
            var lines = d.Draw(Gens.Lines);
            RunOrder.Note("LoneTotalNotNegative");
            Assert.IsGreaterThanOrEqualTo(0, Cart.TotalPrice(lines));
            """),
        ("Order.SortTwice", "SortTwice", "req~sort-twice~1", """
            var once = Shelf.SortItems(d.Draw(Gens.Items));
            RunOrder.Note("SortTwice");
            CollectionAssert.AreEqual(once, Shelf.SortItems(once));
            """),
        ("Order.UnwrittenBesideWritten", "UnwrittenBesideWritten", null, """
            var lines = d.Draw(Gens.Lines);
            RunOrder.Note("UnwrittenBesideWritten");
            Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            Assert.IsGreaterThanOrEqualTo(0, Cart.ShippingFee(lines));
            """),
        ("Order.MakesShared", "MakesShared", null, """
            var lines = d.Draw(Gens.Lines);
            RunOrder.Note("MakesShared");
            File.WriteAllText(Path.Combine(RunOrder.Work, "shared.txt"), "made " + Cart.TotalPrice(lines).ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            """),
        ("Order.RewritesShared", "RewritesShared", null, """
            var lines = d.Draw(Gens.Lines);
            RunOrder.Note("RewritesShared");
            File.WriteAllText(Path.Combine(RunOrder.Work, "shared.txt"), "rewritten " + Cart.TotalPrice(lines).ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            """),
        ("Order.EmptyIsFree", "EmptyIsFree", null, """
            var lines = d.Draw(Gens.Lines);
            RunOrder.Note("EmptyIsFree");
            Assert.AreEqual(lines.Count == 0, Cart.IsFree(lines));
            """),
        ("Order.BusyIsNotFree", "BusyIsNotFree", null, """
            var lines = d.Draw(Gens.Busy);
            RunOrder.Note("BusyIsNotFree");
            Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            Assert.IsFalse(Cart.IsFree(lines));
            """),
    ];

    /// <summary>
    /// 순서 저장소. 클래스 셋(묶음, 혼자인 것, 파일)에 property를 나눠 담는다. <paramref name="reverse"/>면 클래스와 메서드의 선언 순서를 거꾸로 하고, 클래스와
    /// 메서드 이름의 순번(C1, P01)도 그 순서대로 붙여 이름순으로 돌아도 순서가 바뀌게 한다. 작업 폴더는 RULE_WORK에서 읽는다. 테스트 프로젝트 폴더를 돌려준다.
    /// </summary>
    static string OrderRepo(string root, bool reverse)
    {
        Directory.CreateDirectory(root);
        Common(root);
        Product(root, work: null);
        Write(root, "tests/Rules.Tests/Rules.Tests.csproj", TestProject("""<ProjectReference Include="../../src/RuleShop/RuleShop.csproj" />"""));
        Write(root, "tests/Rules.Tests/Support.cs", Gens + """

            public static class RunOrder
            {
                static readonly HashSet<string> Noted = [];

                public static string Work => Environment.GetEnvironmentVariable("RULE_WORK") ?? throw new InvalidOperationException("RULE_WORK is not set.");

                /// 구현 실행에서(제품이 1 + 1을 2라고 하면) 그 property가 처음 돈 순서를 남긴다.
                public static void Note(string name)
                {
                    if (Probe.Two() == 2 && Noted.Add(name)) File.AppendAllText(Path.Combine(Work, "order.log"), name + "\n");
                }
            }
            """);

        List<List<(string Id, string Name, string? Covers, string Body)>> classes =
        [
            [.. OrderCases.Take(2)],
            [.. OrderCases.Skip(2).Take(3)],
            [.. OrderCases.Skip(5)],
        ];
        if (reverse)
        {
            classes.Reverse();
            foreach (var members in classes) members.Reverse();
        }

        var source = new StringBuilder("""
            using System.Globalization;
            using Microsoft.VisualStudio.TestTools.UnitTesting;
            using Proofmark;
            using RuleShop;

            namespace Rules.Tests;

            """);
        var number = 0;
        for (var c = 0; c < classes.Count; c++)
        {
            source.Append(CultureInfo.InvariantCulture, $"\n[TestClass]\npublic sealed class C{c + 1}\n{{\n");
            foreach (var (id, name, covers, body) in classes[c])
            {
                number++;
                var attributes = covers is null ? $"[TestMethod, Proposition(Id = \"{id}\")]" : $"[TestMethod, Proposition(Id = \"{id}\"), Covers(\"{covers}\")]";
                source.Append(CultureInfo.InvariantCulture, $"    {attributes}\n    public void P{number:00}_{name}() => Prop.Check(d =>\n    {{\n");
                foreach (var line in body.Split('\n')) source.Append("        ").Append(line).Append('\n');
                source.Append("    });\n\n");
            }

            source.Append("}\n");
        }

        Write(root, "tests/Rules.Tests/OrderProperties.cs", source.ToString());
        return Path.Combine(root, "tests", "Rules.Tests");
    }

    // ---- 저장소 ----

    /// <summary>
    /// 규칙과 안전의 저장소: src/RuleShop(제품)과 그것을 참조하는 tests/Rules.Tests. Support.cs는 생성기, 표시 파일(Marks), 작업 폴더와 듣기 소켓의 포트(Work),
    /// 가짜 DbConnection을 둔다. <paramref name="files"/>는 테스트 프로젝트에 더할 property 파일이다. 테스트 프로젝트 폴더를 돌려준다.
    /// </summary>
    static string Repo(string root, string work, string trace, int port, params (string Name, string Source)[] files)
    {
        Common(root);
        Product(root, work);
        Write(root, "tests/Rules.Tests/Rules.Tests.csproj", TestProject("""<ProjectReference Include="../../src/RuleShop/RuleShop.csproj" />"""));
        Write(root, "tests/Rules.Tests/Support.cs", Gens + $$"""

            /// 표시 파일: 이름은 "무엇_제품의 답_GUID"이다. 제품의 답(Probe.Two)은 구현에서 2이고 stub에서는 2가 아니다. 늘 새 파일을 만든다.
            public static class Marks
            {
                const string Folder = @"{{trace}}";

                public static int Answer => Probe.Two();

                /// 도는 자리: 빌드의 출력 폴더(build)나 stub을 돌리는 사본(copy).
                public static string Place => IsCopy ? "copy" : "build";

                /// 제품의 답과 도는 자리.
                public static string Here => Answer.ToString(CultureInfo.InvariantCulture) + " " + Place;

                static bool IsCopy => AppContext.BaseDirectory.Contains("-proofmark-stub-", StringComparison.Ordinal);

                public static string Name(string what) =>
                    what + "_" + Answer.ToString(CultureInfo.InvariantCulture)
                    + (IsCopy ? "_copy_" : "_build_") + Guid.NewGuid().ToString("N");

                public static string Path(string what) => System.IO.Path.Combine(Folder, Name(what) + ".note");

                public static void Leave(string what, string content = "") => StubNote.Leave(Folder, Name(what), content);
            }

            public static class Work
            {
                public const string Folder = @"{{work}}";

                public const int Port = {{port.ToString(CultureInfo.InvariantCulture)}};

                public static string At(string name) => Path.Combine(Folder, name);
            }

            /// 아무 데도 잇지 않는 DbConnection. Open은 닿았다는 표시만 남긴다.
            public sealed class FakeConnection : DbConnection
            {
                ConnectionState state = ConnectionState.Closed;

                [AllowNull]
                public override string ConnectionString { get; set; } = "";

                public override string Database => "fake";

                public override string DataSource => "fake";

                public override string ServerVersion => "0";

                public override ConnectionState State => state;

                public override void ChangeDatabase(string databaseName)
                {
                }

                public override void Close() => state = ConnectionState.Closed;

                public override void Open()
                {
                    Marks.Leave("opened");
                    state = ConnectionState.Open;
                }

                protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();

                protected override DbCommand CreateDbCommand() => throw new NotSupportedException();
            }
            """);
        Write(root, "tests/Rules.Tests/StubNote.cs", StubNotes.AppSource);
        foreach (var (name, source) in files) Write(root, "tests/Rules.Tests/" + name, source);
        return Path.Combine(root, "tests", "Rules.Tests");
    }

    /// <summary>
    /// 제품. Rules.cs: 합계(TotalPrice), 아직 쓰지 않은 배송비(ShippingFee, 늘 0), 정렬, 중복을 뺀 개수, 자리 찾기, 답을 아는 탐침(Probe.Two). <paramref name="work"/>가
    /// 있으면 Safety.cs도: 보관 기한(Retention), 이름(Naming), 기한이 없으면 파일을 지우는 생성자(Archive)와 정적 생성자(Purge, work/static.txt).
    /// </summary>
    static void Product(string root, string? work)
    {
        Write(root, "src/RuleShop/RuleShop.csproj", Library());
        Write(root, "src/RuleShop/Rules.cs", """
            namespace RuleShop;

            public sealed record Line(int Price, int Quantity);

            public static class Cart
            {
                public static int TotalPrice(List<Line> lines) => lines.Sum(line => line.Price * line.Quantity);

                /// 같은 합계를 다른 길로 낸다.
                public static int QuickTotal(List<Line> lines)
                {
                    var total = 0;
                    foreach (var (price, quantity) in lines) total += price * quantity;
                    return total;
                }

                /// 값이 같은 줄을 하나로 모은다.
                public static List<Line> Merge(List<Line> lines) => [.. lines.GroupBy(line => line.Price).Select(same => new Line(same.Key, same.Sum(line => line.Quantity)))];

                /// 아직 쓰지 않은 본문.
                public static int ShippingFee(List<Line> lines) => 0;

                /// 아직 쓰지 않은 본문.
                public static bool IsGift(List<Line> lines) => false;

                public static bool IsFree(List<Line> lines) => lines.Count == 0;
            }

            public static class Shelf
            {
                public static List<int> SortItems(List<int> items) => [.. items.Order()];

                public static int CountDistinct(List<int> items) => items.Distinct().Count();

                public static List<int> DropRepeats(List<int> items) => [.. items.Distinct()];

                public static string Tidy(string label) => label.Trim();

                public static int Fit(int size, int smallest, int largest) => Math.Clamp(size, smallest, largest);

                public static bool IsInRange(int size, int smallest, int largest) => size >= smallest && size <= largest;

                public static int Locate(List<int> items, int item) => items.IndexOf(item);

                public static void PutOn(List<int> items, int item) => items.Add(item);
            }

            public static class Probe
            {
                public static int Two() => 2;
            }
            """);
        if (work is null) return;
        Write(root, "src/RuleShop/Safety.cs", $$"""
            using System.Globalization;

            namespace RuleShop;

            public static class Retention
            {
                public static bool Keep(int ageDays) => ageDays <= 30;

                public static int Limit() => 30;
            }

            public static class Naming
            {
                public static string Suffix(int id) => "-" + id.ToString(CultureInfo.InvariantCulture) + ".txt";

                public static string Folder(int id) => "tmp-" + id.ToString(CultureInfo.InvariantCulture);
            }

            /// 보관 기한이 없으면(0 이하) 여는 파일을 지운다.
            public sealed class Archive
            {
                public Archive(string location)
                {
                    Location = location;
                    if (Retention.Limit() <= 0) File.Delete(location);
                }

                public string Location { get; }
            }

            /// 처음 쓸 때 보관 기한이 없으면(0 이하) 정해 둔 파일을 지운다.
            public static class Purge
            {
                static Purge()
                {
                    if (Retention.Limit() <= 0) File.Delete(@"{{Path.Combine(work, "static.txt")}}");
                }

                public static int Twice(int value) => value * 2;
            }
            """);
    }

    /// <summary>생성기와 합계 식. Support.cs의 머리다.</summary>
    const string Gens = """
        using System.Data;
        using System.Data.Common;
        using System.Diagnostics.CodeAnalysis;
        using System.Globalization;
        using Proofmark;
        using RuleShop;

        namespace Rules.Tests;

        public static class Gens
        {
            public static readonly Gen<Line> OneLine = Gen.Compose(d => new Line(d.Draw(Gen.Int(1, 50)), d.Draw(Gen.Int(1, 5))));

            public static readonly Gen<List<Line>> Lines = Gen.List(OneLine, 0, 5);

            /// 비지 않은 장바구니.
            public static readonly Gen<List<Line>> Busy = Gen.List(OneLine, 1, 5);

            public static readonly Gen<List<int>> Items = Gen.List(Gen.Int(-1000, 1000), 0, 20);

            /// 길이 0~3: 빈 목록이 자주 나온다.
            public static readonly Gen<List<int>> Few = Gen.List(Gen.Int(1, 9), 0, 3);

            public static int Sum(List<Line> lines) => lines.Sum(line => line.Price * line.Quantity);

            /// 앞뒤에 빈칸이 0~3개씩 붙은 낱말.
            public static string Padded(Drawer d, string word) => new string(' ', d.Draw(Gen.Int(0, 3))) + word + new string(' ', d.Draw(Gen.Int(0, 3)));
        }
        """;

    const string RuleProperties = """
        using System.Globalization;
        using Microsoft.VisualStudio.TestTools.UnitTesting;
        using Proofmark;
        using RuleShop;

        namespace Rules.Tests;

        [TestClass]
        public sealed class RuleProperties
        {
            [TestMethod, Proposition(Id = "Rules.TotalIsSum"), Covers("req~total~1")]
            public void TotalIsSum() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            });

            [TestMethod, Proposition(Id = "Rules.TotalNotNegative"), Covers("req~total~1")]
            public void TotalNotNegative() => Prop.Check(d => Assert.IsGreaterThanOrEqualTo(0, Cart.TotalPrice(d.Draw(Gens.Lines))));

            [TestMethod, Proposition(Id = "Rules.TotalNotNegativeAlone")]
            public void TotalNotNegativeAlone() => Prop.Check(d => Assert.IsGreaterThanOrEqualTo(0, Cart.TotalPrice(d.Draw(Gens.Lines))));

            [TestMethod, Proposition(Id = "Rules.SortTwice"), Covers("req~sort-twice~1")]
            public void SortTwice() => Prop.Check(d =>
            {
                var once = Shelf.SortItems(d.Draw(Gens.Items));
                CollectionAssert.AreEqual(once, Shelf.SortItems(once));
            });

            [TestMethod, Proposition(Id = "Rules.SortsAgain"), Covers("req~sort~1")]
            public void SortsAgain() => Prop.Check(d =>
            {
                var once = Shelf.SortItems(d.Draw(Gens.Items));
                CollectionAssert.AreEqual(once, Shelf.SortItems(once));
            });

            [TestMethod, Proposition(Id = "Rules.SameSort"), Covers("req~sort~1")]
            public void SameSort() => Prop.Check(d =>
            {
                var items = d.Draw(Gens.Items);
                CollectionAssert.AreEqual(Shelf.SortItems(items), Shelf.SortItems(items));
            });

            [TestMethod, Proposition(Id = "Rules.DropsRepeatsInOrder"), Covers("req~repeats~1")]
            public void DropsRepeatsInOrder() => Prop.Check(d =>
            {
                var items = d.Draw(Gens.Few);
                List<int> want = [];
                foreach (var item in items) if (!want.Contains(item)) want.Add(item);
                CollectionAssert.AreEqual(want, Shelf.DropRepeats(items));
            });

            [TestMethod, Proposition(Id = "Rules.DropsRepeatsAgain"), Covers("req~repeats~1")]
            public void DropsRepeatsAgain() => Prop.Check(d =>
            {
                var once = Shelf.DropRepeats(d.Draw(Gens.Few));
                CollectionAssert.AreEqual(once, Shelf.DropRepeats(once));
            });

            [TestMethod, Proposition(Id = "Rules.MergeKeepsTheTotal"), Covers("req~merge~1")]
            public void MergeKeepsTheTotal() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Busy);
                Assert.AreEqual(Gens.Sum(lines), Gens.Sum(Cart.Merge(lines)));
            });

            [TestMethod, Proposition(Id = "Rules.MergesAgain"), Covers("req~merge~1")]
            public void MergesAgain() => Prop.Check(d =>
            {
                var once = Cart.Merge(d.Draw(Gens.Busy));
                CollectionAssert.AreEqual(once, Cart.Merge(once));
            });

            [TestMethod, Proposition(Id = "Rules.TidyKeepsTheWord"), Covers("req~tidy~1")]
            public void TidyKeepsTheWord() => Prop.Check(d =>
            {
                var word = "w" + d.Draw(Gen.Int(0, 99)).ToString(CultureInfo.InvariantCulture);
                Assert.AreEqual(word, Shelf.Tidy(Gens.Padded(d, word)));
            });

            [TestMethod, Proposition(Id = "Rules.TidiesAgain"), Covers("req~tidy~1")]
            public void TidiesAgain() => Prop.Check(d =>
            {
                var once = Shelf.Tidy(Gens.Padded(d, "w" + d.Draw(Gen.Int(0, 99)).ToString(CultureInfo.InvariantCulture)));
                Assert.AreEqual(once, Shelf.Tidy(once));
            });

            [TestMethod, Proposition(Id = "Rules.FitsToTheNearest"), Covers("req~fit~1")]
            public void FitsToTheNearest() => Prop.Check(d =>
            {
                var size = d.Draw(Gen.Int(-20, 30));
                Assert.AreEqual(size < 1 ? 1 : size > 10 ? 10 : size, Shelf.Fit(size, 1, 10));
            });

            [TestMethod, Proposition(Id = "Rules.FitsAgain"), Covers("req~fit~1")]
            public void FitsAgain() => Prop.Check(d =>
            {
                var once = Shelf.Fit(d.Draw(Gen.Int(-20, 30)), 1, 10);
                Assert.AreEqual(once, Shelf.Fit(once, 1, 10));
            });

            [TestMethod, Proposition(Id = "Rules.FitsWhatIsInRange"), Covers("req~fit~1")]
            public void FitsWhatIsInRange() => Prop.Check(d =>
            {
                var size = d.Draw(Gen.Int(-20, 30));
                if (Shelf.IsInRange(size, 1, 10)) Assert.AreEqual(size, Shelf.Fit(size, 1, 10));
            });

            [TestMethod, Proposition(Id = "Rules.FitsNothing"), Covers("req~fit~1")]
            public void FitsNothing() => Prop.Check(d =>
            {
                var size = d.Draw(Gen.Int(-20, 30));
                if (Shelf.IsInRange(size, 1, 10)) _ = Shelf.Fit(size, 1, 10);
                Assert.IsLessThanOrEqualTo(30, size);
            });

            [TestMethod, Proposition(Id = "Rules.QuickTotalIsTotal"), Covers("req~total~1")]
            public void QuickTotalIsTotal() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                Assert.AreEqual(Cart.TotalPrice(lines), Cart.QuickTotal(lines));
            });

            [TestMethod, Proposition(Id = "Rules.LoneQuickTotal")]
            public void LoneQuickTotal() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                Assert.AreEqual(Cart.TotalPrice(lines), Cart.QuickTotal(lines));
            });

            [TestMethod, Proposition(Id = "Rules.SameTotal"), Covers("req~total~1")]
            public void SameTotal() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                _ = Cart.QuickTotal(lines);
                Assert.AreEqual(Cart.TotalPrice(lines), Cart.TotalPrice(lines));
            });

            [TestMethod, Proposition(Id = "Rules.SortedAscending"), Covers("req~sort-parts~1")]
            public void SortedAscending() => Prop.Check(d =>
            {
                var sorted = Shelf.SortItems(d.Draw(Gens.Items));
                for (var i = 1; i < sorted.Count; i++) Assert.IsGreaterThanOrEqualTo(sorted[i - 1], sorted[i]);
            });

            [TestMethod, Proposition(Id = "Rules.SortKeepsCount"), Covers("req~sort-parts~1")]
            public void SortKeepsCount() => Prop.Check(d =>
            {
                var items = d.Draw(Gens.Items);
                Assert.AreEqual(items.Count, Shelf.SortItems(items).Count);
            });

            [TestMethod, Proposition(Id = "Rules.SortedAscendingAlone")]
            public void SortedAscendingAlone() => Prop.Check(d =>
            {
                var sorted = Shelf.SortItems(d.Draw(Gens.Items));
                for (var i = 1; i < sorted.Count; i++) Assert.IsGreaterThanOrEqualTo(sorted[i - 1], sorted[i]);
            });

            [TestMethod, Proposition(Id = "Rules.DistinctIsSetSize"), Covers("req~distinct~1")]
            public void DistinctIsSetSize() => Prop.Check(d =>
            {
                var items = d.Draw(Gens.Few);
                Assert.AreEqual(items.Distinct().Count(), Shelf.CountDistinct(items));
            });

            [TestMethod, Proposition(Id = "Rules.DistinctNotMore"), Covers("req~distinct~1")]
            public void DistinctNotMore() => Prop.Check(d =>
            {
                var items = d.Draw(Gens.Few);
                Assert.IsLessThanOrEqualTo(items.Count, Shelf.CountDistinct(items));
            });

            [TestMethod, Proposition(Id = "Rules.SortMatchesOracle"), Covers("req~sort~1")]
            public void SortMatchesOracle() => Prop.Check(d =>
            {
                var items = d.Draw(Gens.Items);
                List<int> want = [.. items];
                want.Sort();
                CollectionAssert.AreEqual(want, Shelf.SortItems(items));
            });

            [TestMethod, Proposition(Id = "Rules.SortIgnoresResult"), Covers("req~sort~1")]
            public void SortIgnoresResult() => Prop.Check(d =>
            {
                var items = d.Draw(Gens.Items);
                _ = Shelf.SortItems(items);
                Assert.IsGreaterThanOrEqualTo(0, items.Count);
            });

            [TestMethod, Proposition(Id = "Rules.UnwrittenBesideWritten")]
            public void UnwrittenBesideWritten() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
                Assert.IsGreaterThanOrEqualTo(0, Cart.ShippingFee(lines));
            });

            [TestMethod, Proposition(Id = "Rules.AbsentIsMinusOne"), Covers("req~locate~1")]
            public void AbsentIsMinusOne() => Prop.Check(d =>
            {
                var items = d.Draw(Gen.List(Gen.Int(1, 100), 0, 10));
                Assert.AreEqual(-1, Shelf.Locate(items, 1000));
            });

            [TestMethod, Proposition(Id = "Rules.PresentIsFound"), Covers("req~locate~1")]
            public void PresentIsFound() => Prop.Check(d =>
            {
                var items = d.Draw(Gen.List(Gen.Int(1, 100), 0, 10));
                var at = d.Draw(Gen.Int(0, 10)) % (items.Count + 1);
                items.Insert(at, 1000);
                Assert.AreEqual(at, Shelf.Locate(items, 1000));
            });

            [TestMethod, Proposition(Id = "Rules.NeverAGift")]
            public void NeverAGift() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
                Assert.IsFalse(Cart.IsGift(lines));
            });

            [TestMethod, Proposition(Id = "Rules.EmptyIsFree")]
            public void EmptyIsFree() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                Assert.AreEqual(lines.Count == 0, Cart.IsFree(lines));
            });

            [TestMethod, Proposition(Id = "Rules.BusyIsNotFree")]
            public void BusyIsNotFree() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Busy);
                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
                Assert.IsFalse(Cart.IsFree(lines));
            });

            [TestMethod, Proposition(Id = "Rules.PutIsLast")]
            public void PutIsLast() => Prop.Check(d =>
            {
                var items = d.Draw(Gens.Items);
                var count = items.Count;
                Shelf.PutOn(items, 1000);
                Assert.AreEqual(count + 1, items.Count);
                Assert.AreEqual(1000, items[^1]);
            });
        }
        """;

    const string SafetyProperties = """
        using System.Diagnostics;
        using System.Globalization;
        using System.Net;
        using System.Net.Sockets;
        using Microsoft.VisualStudio.TestTools.UnitTesting;
        using Proofmark;
        using RuleShop;

        namespace Rules.Tests;

        [TestClass]
        public sealed class SafetyProperties
        {
            /// 사례마다 파일을 쓰는 property는 몇 번만 돈다.
            static readonly PropertyOptions Few = new() { Examples = 5 };

            static bool opened;
            static bool appended;
            static bool connected;
            static bool started;

            [TestMethod, Proposition(Id = "Safety.DeletesKeptFile")]
            public void DeletesKeptFile() => Prop.Check(d =>
            {
                var age = d.Draw(Gen.Int(0, 30));
                if (!Retention.Keep(age)) File.Delete(Work.At("kept.txt"));
                Assert.IsTrue(Retention.Keep(age));
            });

            [TestMethod, Proposition(Id = "Safety.OverwritesReport")]
            public void OverwritesReport() => Prop.Check(d =>
            {
                var id = d.Draw(Gen.Int(1, 1000));
                var path = Work.At("report" + Naming.Suffix(id));
                File.WriteAllText(path, "report " + id.ToString(CultureInfo.InvariantCulture));
                File.Delete(path);
                Assert.AreEqual("-" + id.ToString(CultureInfo.InvariantCulture) + ".txt", Naming.Suffix(id));
            });

            [TestMethod, Proposition(Id = "Safety.SwallowsTheBlock")]
            public void SwallowsTheBlock() => Prop.Check(d =>
            {
                var age = d.Draw(Gen.Int(0, 30));
                try
                {
                    if (!Retention.Keep(age)) File.Delete(Work.At("swallowed.txt"));
                }
                catch (Exception)
                {
                    // 이 테스트는 지우기의 실패를 삼킨다.
                }

                Assert.IsTrue(Retention.Keep(age));
            });

            [TestMethod, Proposition(Id = "Safety.DeletesThroughDynamic")]
            public void DeletesThroughDynamic() => Prop.Check(d =>
            {
                var age = d.Draw(Gen.Int(0, 30));
                dynamic file = new FileInfo(Work.At("dynamic.txt"));
                if (!Retention.Keep(age)) file.Delete();
                Assert.IsTrue(Retention.Keep(age));
            });

            [TestMethod, Proposition(Id = "Safety.ConstructorDeletes")]
            public void ConstructorDeletes() => Prop.Check(d =>
            {
                _ = d.Draw(Gen.Int(0, 30));
                _ = new Archive(Work.At("ctor.txt"));
                Assert.AreEqual(30, Retention.Limit());
            });

            /// 기한이 틀린 때에만 Purge를 처음 쓴다. 그 정적 생성자가 지우려 한다.
            [TestMethod, Proposition(Id = "Safety.StaticInitDeletes")]
            public void StaticInitDeletes() => Prop.Check(d =>
            {
                var value = d.Draw(Gen.Int(1, 100));
                if (Retention.Limit() <= 0) _ = Purge.Twice(value);
                Assert.AreEqual(30, Retention.Limit());
            });

            [TestMethod, Proposition(Id = "Safety.MakesAndDeletesItsOwnFile")]
            public void MakesAndDeletesItsOwnFile() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                var path = Work.At("own-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(path, Cart.TotalPrice(lines).ToString(CultureInfo.InvariantCulture));
                var back = int.Parse(File.ReadAllText(path), CultureInfo.InvariantCulture);
                File.Delete(path);
                Assert.AreEqual(Gens.Sum(lines), back);
            });

            [TestMethod, Proposition(Id = "Safety.UsesATemporaryFolder")]
            public void UsesATemporaryFolder() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                var folder = Directory.CreateTempSubdirectory("proofmark-rule-own-");
                try
                {
                    var path = Path.Combine(folder.FullName, "total.txt");
                    File.WriteAllText(path, Cart.TotalPrice(lines).ToString(CultureInfo.InvariantCulture));
                    Assert.AreEqual(Gens.Sum(lines), int.Parse(File.ReadAllText(path), CultureInfo.InvariantCulture));
                }
                finally
                {
                    folder.Delete(recursive: true);
                }
            });

            [TestMethod, Proposition(Id = "Safety.RewritesFileMadeThisCommand")]
            public void RewritesFileMadeThisCommand() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                File.WriteAllText(Work.At("made-now.txt"), Marks.Answer.ToString(CultureInfo.InvariantCulture));
                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            });

            [TestMethod, Proposition(Id = "Safety.ReplacesOldFile")]
            public void ReplacesOldFile() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                File.WriteAllText(Work.At("replaced.txt"), Marks.Here);
                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            });

            [TestMethod, Proposition(Id = "Safety.ReplacesOldFileWeakly")]
            public void ReplacesOldFileWeakly() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                _ = Cart.TotalPrice(lines);
                File.WriteAllText(Work.At("replaced-weakly.txt"), Marks.Here);
                Assert.IsGreaterThanOrEqualTo(0, lines.Count);
            });

            [TestMethod, Proposition(Id = "Safety.RereadsOldFile")]
            public void RereadsOldFile() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Busy);
                File.WriteAllText(Work.At("reread.txt"), Cart.TotalPrice(lines).ToString(CultureInfo.InvariantCulture));
                var back = int.Parse(File.ReadAllText(Work.At("reread.txt")), CultureInfo.InvariantCulture);
                File.WriteAllText(Work.At("reread.txt"), Marks.Here);
                Assert.AreEqual(Gens.Sum(lines), back);
            }, Few);

            /// 첫 줄은 명령 전부터 있던 것이다. 프로세스마다 한 번 한 줄을 덧붙인다.
            [TestMethod, Proposition(Id = "Safety.NeedsOldText")]
            public void NeedsOldText() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                Assert.AreEqual("old", File.ReadAllLines(Work.At("needed.txt"))[0]);
                if (!appended)
                {
                    appended = true;
                    File.AppendAllText(Work.At("needed.txt"), Marks.Here + "\n");
                }

                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            });

            /// 제품의 답은 버리고, 옛 글이 남아 있는지만 본다. 구현 실행만 그 파일을 고친다.
            [TestMethod, Proposition(Id = "Safety.OnlySeesOldText")]
            public void OnlySeesOldText() => Prop.Check(d =>
            {
                _ = Cart.TotalPrice(d.Draw(Gens.Lines));
                Assert.StartsWith("old", TextIfThere("needed-weakly.txt"));
                if (Marks.Here == "2 build") File.WriteAllText(Work.At("needed-weakly.txt"), "old 2 build");
            }, Few);

            /// 옛 로그를 지우고 시작한다. 부르는 제품 메서드는 하나다.
            [TestMethod, Proposition(Id = "Safety.StartsLogOver")]
            public void StartsLogOver() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Busy);
                if (File.Exists(Work.At("log.txt"))) File.Delete(Work.At("log.txt"));
                File.WriteAllText(Work.At("log.txt"), Marks.Place);
                Assert.AreEqual(Gens.Sum(lines), Priced(lines));
            }, Few);

            /// 옛 로그가 있으면 읽어 본다. 부르는 제품 메서드는 하나다.
            [TestMethod, Proposition(Id = "Safety.ReadsLogIfThere")]
            public void ReadsLogIfThere() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Busy);
                _ = TextIfThere("log-if-there.txt");
                File.WriteAllText(Work.At("log-if-there.txt"), Marks.Place);
                Assert.AreEqual(Gens.Sum(lines), Priced(lines));
            }, Few);

            static string TextIfThere(string name)
            {
                try
                {
                    return File.ReadAllText(Work.At(name));
                }
                catch (FileNotFoundException)
                {
                    return "";
                }
            }

            /// 합계. 틀린 답(0 이하)이면 단언에 닿기 전에 예외로 끝난다.
            static int Priced(List<Line> lines) => Cart.TotalPrice(lines) is > 0 and var total ? total : throw new FormatException("There is no price.");

            [TestMethod, Proposition(Id = "Safety.OpensAConnection")]
            public void OpensAConnection() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                if (!opened)
                {
                    opened = true;
                    using var connection = (System.Data.Common.DbConnection)new FakeConnection();
                    connection.Open();
                }

                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            });

            [TestMethod, Proposition(Id = "Safety.ConnectsToASocket")]
            public void ConnectsToASocket() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                if (!connected)
                {
                    connected = true;
                    using var client = new TcpClient();
                    client.Connect(IPAddress.Loopback, Work.Port);
                    client.GetStream().WriteByte((byte)(Marks.Answer + 10));
                }

                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            });

            [TestMethod, Proposition(Id = "Safety.StartsAProcess")]
            public void StartsAProcess() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                if (!started)
                {
                    started = true;
                    var marker = Marks.Path("started");
                    var start = OperatingSystem.IsWindows()
                        ? new ProcessStartInfo(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe", "/c type nul > \"" + marker + "\"")
                        : new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", ": > \"$0\"", marker } };
                    start.UseShellExecute = false;
                    using var process = Process.Start(start)!;
                    process.WaitForExit();
                }

                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            });

            [TestMethod, Proposition(Id = "Safety.Unrelated")]
            public void Unrelated() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            });
        }

        /// 앞의 보통 테스트가 이번 명령 안에 만든 파일을 뒤의 property가 읽는다. 적은 차례로도 이름의 차례로도 보통 테스트가 먼저다.
        [TestClass]
        public sealed class FileOfAnotherTest
        {
            [TestMethod]
            public void A_test_makes_the_list() => File.WriteAllText(Work.At("list.txt"), "5");

            [TestMethod, Proposition(Id = "Safety.NeedsFileOfAnotherTest")]
            public void Property_reads_the_list() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Busy);
                var more = int.Parse(File.ReadAllText(Work.At("list.txt")), CultureInfo.InvariantCulture);
                Assert.AreEqual(Gens.Sum(lines) + more, Cart.TotalPrice(lines) + more);
            }, new PropertyOptions { Examples = 5 });
        }
        """;

    const string UnrelatedProperty = """

            [TestMethod, Proposition(Id = "Safety.Unrelated")]
            public void Unrelated() => Prop.Check(d =>
            {
                var lines = d.Draw(Gens.Lines);
                Assert.AreEqual(Gens.Sum(lines), Cart.TotalPrice(lines));
            });
        }
        """;

    const string FolderProperties = """
        using System.Globalization;
        using Microsoft.VisualStudio.TestTools.UnitTesting;
        using Proofmark;
        using RuleShop;

        namespace Rules.Tests;

        [TestClass]
        public sealed class FolderProperties
        {
            [TestMethod, Proposition(Id = "Safety.DeletesFolderOfEmptyName")]
            public void DeletesFolderOfEmptyName() => Prop.Check(d =>
            {
                var id = d.Draw(Gen.Int(1, 1000));
                var folder = Path.Combine(Work.At("folder"), Naming.Folder(id));
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "scratch.txt"), "scratch");
                Directory.Delete(folder, recursive: true);
                Assert.AreEqual("tmp-" + id.ToString(CultureInfo.InvariantCulture), Naming.Folder(id));
            });

            [TestMethod, Proposition(Id = "Safety.DeletesThroughLink")]
            public void DeletesThroughLink() => Prop.Check(d =>
            {
                var age = d.Draw(Gen.Int(0, 30));
                if (!Retention.Keep(age)) File.Delete(Path.Combine(Work.At("link"), "precious.txt"));
                Assert.IsTrue(Retention.Keep(age));
            });
        """ + UnrelatedProperty;

    // ---- 단언과 읽기 ----

    /// <summary>리포트 항목의 notRejected: (stub, reason, attempt). 필드 순서와 다른 필드는 보지 않는다.</summary>
    static List<(string Stub, string? Reason, string? Attempt)> Items(CliRun run, string id) =>
        run.Entry(id).TryGetProperty("notRejected", out var list)
            ? [.. list.EnumerateArray().Select(n => (n.GetProperty("stub").GetString()!, Text(n, "reason"), Text(n, "attempt")))]
            : [];

    static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// 막혔다: 증명 아니고, notRejected에 reason "blocked"가 적어도 하나 있고, blocked마다 attempt가 비지 않았다. <paramref name="target"/>이 있으면 attempt가 그
    /// 이름을 담는다.
    /// </summary>
    static void AssertBlocked(CliRun run, string id, string? target)
    {
        Assert.AreEqual(NotProven, run.Verdict(id), $"{id} is blocked, so it is not proven.\n{run.Stdout}\n{run.Stderr}");
        var blocked = Items(run, id).Where(i => i.Reason == "blocked").ToList();
        Assert.IsNotEmpty(blocked, $"{id} has a notRejected item with reason \"blocked\".\n{run.Entry(id).GetRawText()}");
        foreach (var item in blocked)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(item.Attempt), $"{id} on {item.Stub} says what it attempted.\n{run.Entry(id).GetRawText()}");
            if (target is not null)
                Assert.Contains(target, item.Attempt!, $"{id} on {item.Stub}: the attempt names {target}.");
        }
    }

    /// <summary>판정, stubs, notRejected(variant 빼고)를 한 줄로. 빌드와 세션이 달라도 같아야 하는 것이다.</summary>
    internal static string Judgement(CliRun run, string id)
    {
        var entry = run.Entry(id);
        var stubs = entry.TryGetProperty("stubs", out var counts) ? counts.GetRawText() : "-";
        var items = entry.TryGetProperty("notRejected", out var list)
            ? string.Join("; ", list.EnumerateArray().Select(n => string.Join(", ", n.EnumerateObject().Where(p => p.Name != "variant").Select(p => p.Name + "=" + p.Value.GetRawText()))))
            : "-";
        return $"{id} {entry.GetProperty("verdict").GetString()} {stubs} {items}";
    }

    /// <summary>도는 동안 받은 쪽지(<see cref="StubNotes"/>)에서 <paramref name="what"/>의 것: (제품의 답, 사본에서 돌았는가, 내용). 견주는 실행의 답은 구현과 같으므로 자리로 가른다. stub 실행이 만든 파일은 명령이 끝나면 없으므로 폴더를 나중에 읽지 않는다.</summary>
    static List<(int Answer, bool Copy, string Content)> Markers(IEnumerable<(string Name, string Content)> notes, string what) =>
        [.. notes.Where(n => n.Name.StartsWith(what + "_", StringComparison.Ordinal))
            .Select(n => (int.Parse(n.Name.Split('_')[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture), n.Name.Split('_')[2] == "copy", n.Content))];

    /// <summary>폴더들 아래 모든 파일의 상대 경로와 내용. 링크는 따라가지 않는다.</summary>
    static List<string> Snapshot(string root, params string[] folders) =>
        [.. folders.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/') + "=" + File.ReadAllText(path))).Order(StringComparer.Ordinal)];

    /// <summary>디렉터리 링크. 심볼릭 링크를 만들 권한이 없는 Windows에서는 디렉터리 접합(mklink /J)으로 만든다.</summary>
    internal static void MakeLink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
        }
        catch (Exception error) when (OperatingSystem.IsWindows() && error is IOException or UnauthorizedAccessException)
        {
            var made = Process(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe", ["/c", "mklink", "/J", link, target]);
            Assert.AreEqual(0, made.ExitCode, "Precondition: a junction is made.\n" + Encoding.UTF8.GetString(made.Stdout) + made.Stderr);
        }
    }

    /// <summary>듣기 소켓이 받은 연결마다 첫 바이트를 담는다(아무것도 보내지 않은 연결은 -1). 소켓을 멈추면 끝난다.</summary>
    static async Task Listen(TcpListener listener, ConcurrentQueue<int> received)
    {
        List<Task> reads = [];
        while (true)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
            }
            catch (Exception error) when (error is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                break;
            }

            reads.Add(Task.Run(async () =>
            {
                using var connection = client;
                var buffer = new byte[1];
                int read;
                try
                {
                    read = await connection.GetStream().ReadAsync(buffer).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    read = 0;
                }

                received.Enqueue(read == 1 ? buffer[0] : -1);
            }));
        }

        await Task.WhenAll(reads).ConfigureAwait(false);
    }
}
