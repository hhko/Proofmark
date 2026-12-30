using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 엔진이 쓴 ID 목록 파일 하나: 한 프로세스가 불러온 어셈블리 하나의 빌드, 실행, 그 빌드의 모든 property ID, [Covers]가 있는 property마다 요구사항 ID(Q425).
/// 리포트 항목의 covers는 이것을 따른다. 돌지 않은 항목도 가진 하나뿐인 원본이기 때문이다. 이 기능 전의 엔진이 쓴 목록에는 covers가 없다.
/// Session은 엔진이 적은 세션(Q439)이고 없으면 null이다. AnalyzersOff는 생성기가 분석기를 끈 빌드라고 표시한 속성 이름이다(Q442).
/// Number는 파일 이름의 번호이고 같은 이름의 어셈블리를 불러온 순서다. Variant는 이름이 같은 두 빌드를 가르는 표지다(대상 프레임워크 등).
/// Libraries는 참조했거나 빌드가 배포한, property가 있는 라이브러리다(Q490, Q516). DeploymentUnknown은 엔진이 그 어셈블리의 배포 집합을 확인하지 못한
/// 까닭이고(엔진의 DeployedLibraries), 확인했으면 null이다. 그러면 Libraries가 모자랄 수 있다. Stub은 엔진 stub 위에서 돈 실행이면 그 이름이다(#226).
/// </summary>
internal sealed record IdList(int Number, string Assembly, Guid Build, Guid Run, IReadOnlyList<string> Ids, IReadOnlyDictionary<string, List<string>> Covers, string? Session,
    IReadOnlyList<string> AnalyzersOff, string? Variant, IReadOnlyList<LibraryUse> Libraries, string? DeploymentUnknown = null, string? Stub = null);

/// <summary>참조한 라이브러리의 빌드 하나와 그 property. Run은 그 프로세스에서 그것을 불러온 실행이고, 불러오지 않았으면 null이다.</summary>
internal sealed record LibraryUse(string Assembly, string Variant, Guid? Run, IReadOnlyList<string> Ids, IReadOnlyDictionary<string, List<string>> Covers);

/// <summary>
/// 엔진이 쓴 결과 파일 하나. Outcome은 그 프로세스에서 일어난 일(started, passed, failed, rejected, cancelled)이고, 리포트의 verdict는 이것과 stub 실행으로
/// 내린 증거의 판단이다(Q409). CodeHash는 property의 코드 해시, Assertion은 실패가 단언으로 반증된 것인지다. NotReproduced는 엔진이 같은 값으로
/// 한 번 더 돌렸을 때 다시 실패하지 않은 실패다(결과 파일의 "reproduced": false, Q484). Covers는 [Covers]가 표시한
/// 요구사항 ID이고(#89), 이 기능 전의 엔진이 쓴 파일에는 없다. Session은 엔진이 적은 세션(Q439)이고 없으면 null이다. Stub은 엔진 stub 위에서 돈 실행이면
/// 그 이름이고(#226), 그런 결과는 구현의 판정에 들지 않는다. Leftover는 그 stub 실행이 본, 앞 실행이 디스크에 남긴 것의 경로다. Faults는 이 property가 도는 동안 런타임이 코드를
/// 불러오거나 컴파일하지 못해 던진 예외의 형식이고 구현 실행에도 있을 수 있다. Changed는 CLI가 적는다: stub 실행이 도는 동안 바뀐 실행 파일이다.
/// Compared는 stub 실행의 실패를 원래 코드와 견주어 틀린 답 때문이라고 가렸는지이고, 가리지 못했으면 Misfit이 그 까닭이다(<see cref="ResultFormat.Misfit"/>). Runs는 한 프로세스에서 이 property가
/// 불린 수다(되풀이 특성, 인자가 있는 테스트 클래스). NotCalled는 stub에서 통과했지만 제품의 바뀐 메서드를 부르지 않은 것이다. Cases는 stub에서 오래 걸려 여기까지만 본 사례의 수이고, 끝까지 보았으면 0이다.
/// </summary>
internal sealed record PropertyOutcome(
    string Id, Guid Build, Guid Run, string Outcome, IReadOnlyList<string>? Counterexample, string? Exception, string? Replay, string? Signature, bool Stale, string? Seed,
    string? CodeHash, bool Assertion, bool NotReproduced, IReadOnlyList<string>? Covers, string? Session, string? Stub = null, string? Leftover = null, IReadOnlyList<string>? Faults = null,
    string? Blocked = null, string? Allow = null, IReadOnlyList<string>? Reached = null, string? Changed = null, bool Compared = false, int Runs = 1, string? Misfit = null, bool NotCalled = false,
    int Cases = 0);

/// <summary>결과 폴더에서 읽은 세션 하나.</summary>
/// <param name="Problems">비지 않으면 증거를 믿을 수 없다.</param>
/// <param name="Unread">읽지 못한 이번 세션의 파일. 판정에서는 Problems와 같다. stub을 돌리는 동안에는 다시 읽어 볼 수 있다.</param>
/// <param name="Unknown">다른 세션에만 있는 어셈블리의 읽지 못한 목록.</param>
internal sealed record LoadedResults(Evidence Evidence, IReadOnlyList<string> Problems, IReadOnlyList<string> Unread, IReadOnlyList<string> Unknown);

/// <summary>
/// report 한 번의 설정. Project는 있는 폴더인지만 본다. Record와 Retrofit은 예전 명령줄을 받아 줄 뿐 아무것도 쓰지 않는다(#226). Session의 파일만 증거로 센다(Q439). 세션 없는 판정은 없다(Q444).
/// Proves는 증명됨과 0을 낼 수 있는지다(Q507). proofmark test가 제 세션을 판정할 때만 참이고, 봉인한 세션을 다시 판정하는 report --session은 거짓이다. 돌린
/// 어셈블리를 지금의 소스에 잇지 못한 proofmark test도 거짓이다(#188). 그 까닭은 proofmark test가 알리므로, Rejudged가 거짓이면 다시 판정한다고 알리지 않는다.
/// </summary>
internal sealed record ReportOptions(string Results, string? Project, bool Record, bool Retrofit, bool Gates, string Session, bool Proves, bool Rejudged = true);

/// <summary>리포트 항목 하나: 판정과, 통과한 property가 거부해야 할 stub의 결과(관문을 켰을 때만). Bare는 stub이 하나도 없는 빌드가 있는지다.</summary>
internal sealed record Entry(string Id, PropertyOutcome? Outcome, string Verdict, IReadOnlyList<StubResult>? Stubs = null, bool Bare = false);

/// <summary>
/// 결과 폴더를 리포트 하나로 모은다(Q384). 이번 세션이 불러온 어셈블리와 그것이 참조한 라이브러리의 property마다 항목 하나를 ID의 서수 순으로 싣는다.
/// 무엇이 증거인지는 <see cref="Evidence"/>가 정하고, 여럿이면 가장 나쁜 것을 싣는다: 실패, 거부, 취소, 돌지 않음(not-run, 끝나지 않음도), 증명 아님, 증명됨 순.
/// 통과는 그 빌드의 엔진 stub을 모두 단언으로 거부했을 때만 증명됨이다(#226, `ADR draft-evidence-by-rejection`). 하나라도 거부하지 못했거나 stub이 없는
/// 빌드가 있으면 증명 아님이다. 커밋한 red 기록은 읽지 않는다. 검사한 사례가 없는 property는 거부다.
/// 종료 코드는 실패와 거부(1)가 남은 작업(2: 증명 아님, 돌지 않음, 취소, 낡은 토큰, 결과 없음)보다 앞서고, 0은 모두 증명됨일 때만이다.
/// 관문을 끄면 증명됨을 내지 않으므로 실패가 없어도 2다. 증명할 수 없는 판정(봉인한 세션을 다시 판정, Q507)도 그렇다. 통과는 거부한 수를 그대로
/// 보이되 증명 아님이다.
/// 주어진 세션(Q439)이 서수로 같은 ID 목록과 결과만 센다. 다른 세션의 것, 세션이 없는 것, 분석기를 끈 빌드의 것(Q442)은 증거가 아니다.
/// 파일 이름에 다른 세션이 드러난 파일은 열지 않는다. 두고 쓰는 폴더에 쌓였거나 망가졌어도 이번 세션을 막거나 늦추지 않는다(#187). 다만 이번 세션이
/// 불러오지도 참조하지도 않은 어셈블리는 마지막 목록을 읽어, 그 property가 돌지 않았다고 알린다(Q448).
/// 폴더 하나만 판정하고 조각을 합치지 않는다(Q441).
/// </summary>
internal static class Report
{
    const string NotRun = "not-run";
    const string Proven = "proven";
    const string NotProven = "not-proven";
    const string Rejected = "rejected";

    public static int Run(ReportOptions options, TextWriter stdout, TextWriter stderr)
    {
        var path = Path.GetFullPath(options.Results);
        if (options.Project is { } project && Path.GetFullPath(project) is var projectPath && !Directory.Exists(projectPath))
        {
            stderr.Write($"proofmark: the test project folder {projectPath} does not exist. Give the folder of the test project, or leave out --project.\n");
            return ExitCodes.NoProject;
        }

        if (options.Record)
        {
            stderr.Write($"proofmark: {(options.Retrofit ? "--record and --retrofit do" : "--record does")} nothing now and can be left out. "
                + "The evidence is no longer a stored failure: every proofmark test run makes its own stubs and requires each property to reject them.\n");
        }

        var session = options.Session;
        var (evidence, problems, unread, unknown) = Load(path, session);
        if (problems.Count + unread.Count > 0)
        {
            foreach (var problem in unread.Concat(problems)) stderr.Write($"proofmark: {problem}.\n");
            stderr.Write($"proofmark: no report, because the results in {path} cannot be trusted.\n");
            return ExitCodes.BadResults;
        }

        foreach (var (assembly, off) in evidence.Lists.Where(l => l.AnalyzersOff.Count > 0)
                     .Select(l => (l.Assembly, Off: string.Join(" and ", l.AnalyzersOff.Select(p => p + "=false")))).Distinct().OrderBy(l => l.Assembly, StringComparer.Ordinal))
            stderr.Write($"proofmark: {assembly} was built with {off}, so the Proofmark analyzer did not run and its results are not evidence. Build it with the analyzers on.\n");

        foreach (var (library, user) in evidence.UnloadedLibraries)
            stderr.Write($"proofmark: {user} references {library.Assembly} ({library.Variant}), but no test used that build in this session, so its properties are not run.\n");
        foreach (var problem in unknown)
            stderr.Write($"proofmark: {problem}. It lists the properties of an assembly that did not run in this session, so the report may miss some. Run that assembly's tests, or delete the file if the assembly is gone.\n");
        // Q516: 배포 집합을 확인하지 못한 어셈블리는 불러올 수 있던 라이브러리의 property가 돌지 않았어도 리포트에 없을 수 있다. 그래서 0으로 끝내지 않는다.
        List<(string Assembly, string Problem)> undeployed = [.. evidence.Lists.Where(l => l.DeploymentUnknown is not null).Select(l => (l.Assembly, Problem: l.DeploymentUnknown!))
            .Distinct().OrderBy(u => u.Assembly, StringComparer.Ordinal).ThenBy(u => u.Problem, StringComparer.Ordinal)];
        foreach (var (assembly, problem) in undeployed)
            stderr.Write($"proofmark: {assembly} {Undeployed(problem)}, so the report cannot see which libraries the build deployed for it and may miss properties that did not run. The run does not end with 0.\n");

        List<Entry> entries = [.. evidence.Ids.Select(id => Judge(id, evidence, options.Gates, options.Proves))];
        stdout.Write(Json(entries, options.Gates, evidence, session));

        var count = (string verdict) => entries.Count(e => e.Verdict == verdict);
        var (proven, notProven, failed, rejected, cancelled, notRun) = (count(Proven), count(NotProven), count("failed"), count(Rejected), count("cancelled"), count(NotRun));
        var stale = entries.Count(e => e.Outcome?.Stale == true);
        if (!options.Gates) stderr.Write("proofmark: gates are off, so no property is proven.\n");
        if (!options.Proves && options.Rejudged)
            stderr.Write($"proofmark: this judges sealed session {session} again, so no property is proven: only proofmark test proves, in the session it opens and judges. Run proofmark test -- <dotnet test arguments> to prove.\n");
        if (entries.Count == 0) stderr.Write($"proofmark: no results in {path}. Run the tests first; without results there is no evidence.\n");
        else
            stderr.Write(string.Create(CultureInfo.InvariantCulture,
                $"proofmark: {entries.Count} properties: {proven} proven, {notProven} not proven, {failed} failed, {rejected} rejected (no case checked), {cancelled} cancelled, {notRun} not run in session {session}, {stale} with a stale replay token.\n"));
        foreach (var entry in entries)
        {
            Explain(entry, stderr);
            if (entry.Verdict == Proven && evidence.ReachedBy(entry.Id) is { Count: > 0 } reached)
                stderr.Write($"proofmark: {entry.Id} is proven with stubs that used {string.Join(", ", reached)}. The files and databases there were a new copy for each run, and your own code passed on such a copy too.\n");
        }

        if (entries.Any(e => e.Bare))
            stderr.Write("proofmark: a pass is proven only when the property rejects wrong code, and Proofmark had no stub to run for at least one build. "
                + "If a line above says why a run on stubs could not be prepared, fix that. Otherwise: Proofmark makes stubs from the projects the test project references, so put the implementation in one of them, outside the test project.\n");

        return failed + rejected > 0 ? ExitCodes.Failed
            : !options.Gates || !options.Proves || entries.Count == 0 || entries.Count != proven || stale > 0 || unknown.Count > 0 || undeployed.Count > 0 ? ExitCodes.Remaining
            : ExitCodes.Passed;
    }

    /// <summary>결과 폴더에서 세션 하나의 증거를 읽는다.</summary>
    internal static LoadedResults Load(string path, string session)
    {
        var tag = ResultFormat.SessionTag(session);
        List<IdList> lists = [];
        List<PropertyOutcome> outcomes = [];
        List<StubDeclaration> stubs = [];
        List<string> problems = [], unread = [];
        List<(string File, string Assembly, string? Session, int Number)> otherLists = [];
        if (Directory.Exists(path))
        {
            foreach (var file in Directory.EnumerateFiles(path).Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                // 엔진이 쓰는 세 종류와 CLI가 쓰는 stub 묶음만 읽는다. OS가 만드는 파일(.DS_Store, desktop.ini, Thumbs.db)과 쓰는 중인 임시 파일은 건너뛴다.
                if (((string[])[ResultFormat.ListSuffix, ResultFormat.ResultSuffix, ResultFormat.StubsSuffix, ResultFormat.StubResultsSuffix]).FirstOrDefault(s => name.EndsWith(s, StringComparison.Ordinal)) is not { } suffix)
                    continue;
                var (stem, written, number) = ResultFormat.PartsOf(name, suffix);
                if (written != tag)
                {
                    if (suffix == ResultFormat.ListSuffix) otherLists.Add((file, stem, written, number));
                    continue;
                }

                var problem = suffix == ResultFormat.StubResultsSuffix ? Problem(file, () => outcomes.AddRange(StubLogReader.Read(file).Select(static row => row.Outcome))) : Problem(file, root =>
                {
                    if (suffix == ResultFormat.ListSuffix) lists.Add(ReadList(number, root));
                    else if (suffix == ResultFormat.ResultSuffix) outcomes.Add(ReadOutcome(root));
                    else if (ReadStubs(root) is var (of, declaration) && of == session) stubs.Add(declaration);
                });
                if (problem is not null) unread.Add(problem);
            }
        }

        // 이번 세션이 불러오지도 참조하지도 않은 어셈블리의 목록. 어셈블리마다 마지막으로 불러온 세션의 것만 연다.
        HashSet<string> present = [with(StringComparer.Ordinal), .. lists.SelectMany(l => l.Libraries.Select(library => library.Assembly).Prepend(l.Assembly)).Select(ResultFormat.Stem)];
        List<IdList> elsewhere = [];
        List<string> unknown = [];
        foreach (var assembly in otherLists.Where(l => !present.Contains(l.Assembly)).GroupBy(l => l.Assembly, StringComparer.Ordinal))
        {
            var last = assembly.MaxBy(l => l.Number).Session;
            foreach (var (file, _, _, number) in assembly.Where(l => l.Session == last))
                if (Problem(file, root => elsewhere.Add(ReadList(number, root))) is { } problem) unknown.Add(problem);
        }

        // Q448: 같은 ID를 이름이 다른 두 어셈블리가 적었는지는 이번 세션의 목록끼리만 본다. 다른 세션의 목록(이름을 바꾸기 전의 어셈블리 등)은 증거가
        // 아니므로 이번 세션의 판정을 막지 않는다(Q439, Q441). 이름이 같은 두 빌드는 함께 판정한다(Q491).
        var evidence = new Evidence(lists, outcomes, elsewhere, stubs, session);
        foreach (var (id, owners) in evidence.Lists.SelectMany(l => l.Ids.Select(id => (Id: id, l.Assembly)))
                     .Concat(evidence.UnloadedLibraries.SelectMany(u => u.Library.Ids.Select(id => (Id: id, u.Library.Assembly)))).Distinct()
                     .GroupBy(x => x.Id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => (g.Key, g.Select(x => x.Assembly).Order(StringComparer.Ordinal))))
            problems.Add($"property ID {id} is listed by more than one assembly ({string.Join(", ", owners)}), so the report cannot tell whose evidence it is. Give one of them another ID with [Proposition(Id = ...)]");

        return new(evidence, problems, unread, unknown);
    }

    /// <summary>
    /// 항목 하나의 판정: 일어난 일마다 판정하고 가장 나쁜 것. 통과는 관문을 켰을 때 그 빌드들의 stub을 모두 거부했는지로 증명됨과 증명 아님을 가른다.
    /// 증명할 수 없는 판정(<paramref name="proves"/>가 거짓)이면 증명됨이었을 통과도 증명 아님이고, 거부한 수는 그대로 보인다.
    /// </summary>
    static Entry Judge(string id, Evidence evidence, bool gates, bool proves)
    {
        // 나쁜 것이 앞이므로, 통과가 앞에 있으면 모두 통과다.
        if (evidence.Of(id)[0] is not { } worst) return new(id, null, NotRun);
        if (worst.Outcome != "passed") return new(id, worst, worst.Outcome);
        if (!gates) return new(id, worst, NotProven);

        var (stubs, bare) = evidence.StubsOf(id);
        return new(id, worst, proves && !bare && stubs.All(s => s.End == StubEnd.Rejected) ? Proven : NotProven, stubs, bare);
    }

    /// <summary>
    /// 거부하지 못한 stub마다 까닭 한 줄. 통과한 것과 단언 전에 예외로 끝난 것은 고칠 곳이 다르므로 갈라 말한다: 앞은 단언이 약하고, 뒤는 단언에 닿지 못했다.
    /// 뒤의 경우 예외를 거부로 세면 제품과 상관없는 준비 코드의 실패도 증거가 된다(#191).
    /// </summary>
    static void Explain(Entry entry, TextWriter stderr)
    {
        foreach (var stub in entry.Stubs ?? [])
        {
            if (stub.End == StubEnd.Rejected) continue;
            var name = $"stub \"{stub.Stub}\"" + (stub.Variant is { } variant ? $" ({variant})" : "");
            stderr.Write($"proofmark: {entry.Id} did not reject {name}: " + stub.End switch
            {
                StubEnd.Changed => $"{stub.Leftover} in the folder that it ran from was changed during the run, by another program or by the tests, so nothing from that run counts. "
                    + "Run proofmark test again. If it happens every time, a test changes that file.",
                StubEnd.Unlike => "it did not pass with your own code either, when it ran where stubs run. That is a copy of the build output, with the app's startup hooks moved into it and without profilers and diagnostic tools, and the property runs there several times in one process. "
                    + "So a failure there says nothing about the stub. Make the property independent of where it runs and of what its earlier runs left.",
                StubEnd.Passed => (stub.Cases == 0 ? "it passed there." : string.Create(CultureInfo.InvariantCulture, $"the first {stub.Cases} cases passed there, and they took so long that Proofmark ran no more of them."))
                    + $" {Wrong(stub.Stub)} Strengthen the property with an assertion that this wrong answer breaks, or draw inputs whose right answer is different."
                    + (stub.Cases == 0 ? "" : " If each case waits for its own time limit there, a shorter limit lets Proofmark run them all."),
                StubEnd.NotCalled => "it passed there without calling any product method that the stub changes, so it says nothing about the product. Constructors, constants and auto-properties stay as they are. Call the product in the property and assert on what it returns.",
                StubEnd.OnlyTime => "it failed there only because the wrong code takes a different time than yours. With the wrong answers and the time of your own code it passed. Assert on the answer, and check the time in another test.",
                StubEnd.Threw => $"it ended with {stub.Exception ?? "an exception"} before an assertion refuted it, and an exception is not a rejection. "
                    + "Assert on what the product returned before the property uses it (for example, that it is not null, or that a list has the expected count before you index it).",
                StubEnd.NotRepeated => "it failed once and did not fail again on the same values. Draw the clock, random source or shared state that the result depends on, or pass it in.",
                StubEnd.Endless => "a case there did not end in time, or used too much memory. Usually a loop or a wait goes on until the product returns a value that the wrong code never returns. "
                    + "Give it its own time limit, so that the property reaches its assertion. Proofmark waits for a limit of up to 10 seconds, and a short one keeps proofmark test fast.",
                StubEnd.Crashed => "the test host died there while this property ran, or had to be stopped (a stack overflow, a crash, or a loop that never ends), so the other properties ran again without it. Give recursion and loops that depend on the product their own bound.",
                StubEnd.NotCompared => "it failed there, but Proofmark could not see that the wrong answer is the reason. For that it runs the property again on your own code and on the stub in turn. The test framework did not run it again, or its state could not be made new, "
                    + "or another test or setup code stopped halfway on the wrong code. Give the property its own setup and no time limit of the test framework.",
                StubEnd.NoCase => "no case was checked there. Do not call the product in a filter such as Where; assert on its answer instead.",
                StubEnd.Cancelled => "the run was cancelled there.",
                StubEnd.Broken => $".NET could not load or compile code there ({stub.Exception}), which did not happen on your code. So the failure may come from how the stub was made. "
                    + "Nothing is wrong with the property; please report this to Proofmark.",
                StubEnd.Blocked when stub.Leftover!.EndsWith(ResultFormat.Withheld, StringComparison.Ordinal) =>
                    $"the tests there tried to {stub.Leftover}. A run on a stub starts without what changed, so that nothing the tests left can decide a verdict, and this property cannot do its work without it. Let the test make the file itself."
                    + Permit(stub.Leftover, stub.Exception),
                StubEnd.Blocked => $"the tests there tried to {stub.Leftover}, and Proofmark stopped them before it happened, because a stub gives wrong values that could damage data outside the tests. "
                    + "Use a fake in this property, or files that the test itself makes." + Permit(stub.Leftover, stub.Exception),
                StubEnd.Leftover => $"it failed there, but the tests had looked at {stub.Leftover}, which an earlier run of the tests made or changed. "
                    + "So the failure may come from that and not from the stub. Delete it at the end of the test, or give each test a new temporary folder.",
                _ => "it has no finished result there: the test host did not start or stopped early, or the test did not run again. See the lines above.",
            } + "\n");
        }
    }

    /// <summary>막힌 곳을 허락하는 방법. 허락할 수 없는 일이면 비운다. <paramref name="what"/>은 하려던 일, <paramref name="allow"/>는 "속성=값"이다.</summary>
    static string Permit(string? what, string? allow)
    {
        if (allow?.Split('=', 2) is not [var name, var value]) return "";
        if (what?.StartsWith(ResultFormat.LookUp, StringComparison.Ordinal) == true)
            return $" If the tests may ask the network for this name, put <{name}>{value}</{name}> in the test project file.";
        var here = name == ResultFormat.StubHosts && value.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) || value.StartsWith("127.", StringComparison.Ordinal) || value.StartsWith("[::1]", StringComparison.Ordinal);
        return name == ResultFormat.StubFolders
            ? $" If the tests may read what is already there, put <{name}>{value}</{name}> in the test project file. Proofmark then gives each run its own copy of that folder and leaves the original alone, so name a small folder made for tests."
            : $" If it is a PostgreSQL server or a port that the tests themselves listen on, put <{name}>{value}</{name}> in the test project file. Proofmark then gives each run its own copy of the database, so name only a server made for tests."
            + (here ? " This computer's own address also reaches the databases and services you develop with; give the port of the one made for tests." : "");
    }

    /// <summary>거부하지 못한 까닭의 이름. 리포트의 notRejected에 싣는다. <see cref="Explain"/>의 문장과 하나씩 짝이다.</summary>
    static string ReasonOf(StubEnd end) => end switch
    {
        StubEnd.Changed => "changed",
        StubEnd.Unlike => "implementation-failed",
        StubEnd.Passed => "passed",
        StubEnd.NotCalled => "not-called",
        StubEnd.OnlyTime => "only-time",
        StubEnd.Threw => "threw",
        StubEnd.NotRepeated => "not-repeated",
        StubEnd.Endless => "endless",
        StubEnd.Crashed => "crashed",
        StubEnd.NotCompared => "not-compared",
        StubEnd.NoCase => "no-case",
        StubEnd.Cancelled => "cancelled",
        StubEnd.Broken => "broken-stub",
        StubEnd.Blocked => "blocked",
        StubEnd.Leftover => "leftover",
        _ => "no-result",
    };

    /// <summary>엔진 stub이 무엇을 하는지 한 문장. 모르는 이름이면 비운다.</summary>
    static string Wrong(string stub) => stub switch
    {
        EngineStubs.Default => "In that stub the product methods that it calls do nothing and return an empty value (0, false, \"\", an empty list, an object whose fields are default values).",
        EngineStubs.Negative => "In that stub the product methods that it calls do nothing and return -1 for signed numbers and an empty value otherwise.",
        _ => "",
    };

    /// <summary>엔진이 배포 집합을 확인하지 못한 까닭(엔진의 DeployedLibraries)을 사람이 읽을 말로. 모르는 까닭은 그대로 보인다.</summary>
    static string Undeployed(string problem) => problem switch
    {
        "no-deps" => "ran without a deps.json on disk (NativeAOT, a single-file app, or a build that makes no deps.json)",
        "missing-file" => "ran where a file its deps.json deploys is not on disk (a single-file bundle, or a deps.json left from another build)",
        "unreadable-file" => "ran where Proofmark could not open a file the build deployed (another process may hold it open, or access is denied)",
        "outside" => "ran in a process whose deps.json is not its own and does not deploy it (loaded by path, or a runner that hosts several test assemblies in one process)",
        _ => $"ran where Proofmark could not see the libraries the build deployed ({problem})",
    };

    /// <summary>파일 하나를 JSON으로 읽어 넘긴다. 읽지 못하거나 모양이 다르면 파일 이름을 대는 까닭을 돌려준다.</summary>
    static string? Problem(string file, Action<JsonElement> read) => Problem(file, () =>
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(file));
        read(document.RootElement);
    });

    /// <inheritdoc cref="Problem(string, Action{JsonElement})"/>
    static string? Problem(string file, Action read)
    {
        try
        {
            read();
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return $"cannot read {Path.GetFileName(file)}: {error.Message}";
        }
    }

    static IdList ReadList(int number, JsonElement root)
    {
        CheckFormat(root);
        var (ids, covers) = Properties(root);
        List<string> analyzersOff = root.TryGetProperty("analyzersOff", out _) ? OptionalStrings(root, "analyzersOff")! : [];
        List<LibraryUse> libraries = root.TryGetProperty("libraries", out _) ? [.. Member(root, "libraries", JsonValueKind.Array).EnumerateArray().Select(Library)] : [];
        return new(number, String(root, "assembly"), Build(root), RunId(root), ids, covers, OptionalString(root, "session"), analyzersOff, OptionalString(root, "variant"), libraries,
            OptionalString(root, "deploymentUnknown"), OptionalString(root, "stub"));
    }

    static LibraryUse Library(JsonElement library)
    {
        if (library.ValueKind != JsonValueKind.Object) throw new InvalidDataException("libraries has a value that is not an object");
        var (ids, covers) = Properties(library);
        return new(String(library, "assembly"), String(library, "variant"), library.TryGetProperty("run", out _) ? RunId(library) : null, ids, covers);
    }

    /// <summary>어셈블리 하나의 property ID와, [Covers]가 있는 property마다 요구사항 ID.</summary>
    static (List<string> Ids, Dictionary<string, List<string>> Covers) Properties(JsonElement root)
    {
        var ids = Member(root, "ids", JsonValueKind.Array).EnumerateArray().Select(NonEmptyString).ToList();
        Dictionary<string, List<string>> covers = [with(StringComparer.Ordinal)];
        if (root.TryGetProperty("covers", out _))
        {
            HashSet<string> listed = [with(StringComparer.Ordinal), .. ids];
            foreach (var member in Member(root, "covers", JsonValueKind.Object).EnumerateObject())
            {
                if (!listed.Contains(member.Name)) throw new InvalidDataException($"covers names property ID {member.Name}, which is not in ids");
                covers[member.Name] = member.Value.ValueKind == JsonValueKind.Array
                    ? [.. member.Value.EnumerateArray().Select(StringValue)]
                    : throw new InvalidDataException($"covers of {member.Name} is not an array");
            }
        }

        return (ids, covers);
    }

    internal static PropertyOutcome ReadOutcome(JsonElement root)
    {
        CheckFormat(root);
        var happened = String(root, "outcome");
        if (happened is not ("started" or "passed" or "failed" or "rejected" or "cancelled")) throw new InvalidDataException($"unknown outcome '{happened}'");
        var seed = OptionalString(root, "seed");
        if (seed is not null && !ulong.TryParse(seed, NumberStyles.None, CultureInfo.InvariantCulture, out _)) throw new InvalidDataException($"seed '{seed}' is not a 64-bit number");
        var counterexample = OptionalStrings(root, "counterexample");
        return new(NonEmptyString(Member(root, "id", JsonValueKind.String)), Build(root), RunId(root), happened, counterexample,
            OptionalString(root, "exception"), OptionalString(root, "replay"), OptionalString(root, "signature"), Flag(root, "stale"), seed,
            OptionalString(root, "codeHash"), Flag(root, "assertion"), root.TryGetProperty("reproduced", out _) && !Flag(root, "reproduced"), OptionalStrings(root, "covers"), OptionalString(root, "session"),
            OptionalString(root, "stub"), OptionalString(root, "leftover"), OptionalStrings(root, "faults"), OptionalString(root, "blocked"), OptionalString(root, "allow"), OptionalStrings(root, "reached"), OptionalString(root, "changed"),
            Flag(root, ResultFormat.Compared), root.TryGetProperty(ResultFormat.Runs, out _) ? Member(root, ResultFormat.Runs, JsonValueKind.Number).GetInt32() : 1, OptionalString(root, ResultFormat.Misfit),
            root.TryGetProperty(ResultFormat.Called, out _) && !Flag(root, ResultFormat.Called),
            root.TryGetProperty(ResultFormat.Cases, out _) ? Member(root, ResultFormat.Cases, JsonValueKind.Number).GetInt32() : 0);
    }

    static (string Session, StubDeclaration Declaration) ReadStubs(JsonElement root)
    {
        CheckFormat(root);
        return (String(root, "session"), new(Build(root), [.. Member(root, "stubs", JsonValueKind.Array).EnumerateArray().Select(StringValue)]));
    }

    /// <summary>있으면 문자열 배열이어야 하는 멤버. 없으면 null.</summary>
    static List<string>? OptionalStrings(JsonElement root, string name) =>
        root.TryGetProperty(name, out _) ? [.. Member(root, name, JsonValueKind.Array).EnumerateArray().Select(StringValue)] : null;

    static bool Flag(JsonElement root, string name) => root.TryGetProperty(name, out var flag) && (flag.ValueKind is JsonValueKind.True or JsonValueKind.False
        ? flag.GetBoolean()
        : throw new InvalidDataException($"{name} is not true or false"));

    static void CheckFormat(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("the file is not a JSON object");
        if (!Member(root, "format", JsonValueKind.Number).TryGetInt32(out var format) || format != ResultFormat.Format)
            throw new InvalidDataException($"it has an unknown format; this Proofmark reads format {ResultFormat.Format}");
    }

    static Guid Build(JsonElement root) => GuidOf(root, "build");

    static Guid RunId(JsonElement root) => GuidOf(root, "run");

    static Guid GuidOf(JsonElement root, string name) =>
        Guid.TryParseExact(String(root, name), "D", out var value) ? value : throw new InvalidDataException($"{name} is not a GUID");

    static JsonElement Member(JsonElement root, string name, JsonValueKind kind) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == kind ? value : throw new InvalidDataException($"{name} is missing or not a {kind.ToString().ToLowerInvariant()}");

    static string String(JsonElement root, string name) => StringValue(Member(root, name, JsonValueKind.String));

    static string? OptionalString(JsonElement root, string name) => root.TryGetProperty(name, out _) ? String(root, name) : null;

    static string StringValue(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw new InvalidDataException("a value is not a string");

    static string NonEmptyString(JsonElement value) =>
        StringValue(value) is { Length: > 0 } text ? text : throw new InvalidDataException("a property ID is empty");

    /// <summary>
    /// 리포트의 바이트: 두 칸 들여쓰기, LF만, 줄바꿈 하나로 끝. 맨 앞 멤버는 "session"(판정한 세션)이고, 관문을 끄면 그 뒤에
    /// "gates": "off"를 둔다.
    /// 항목의 필드 순서는 id, covers, verdict, stubs, notRejected, reproduced, counterexample, exception, replay, signature, stale, seed.
    /// stubs는 거부한 수와 전체 수이고 관문을 켠 판정에서 통과한 항목에만 있다. notRejected는 거부하지 못한 stub의 이름, 빌드 표지, 까닭
    /// (<see cref="ReasonOf"/>), 까닭이 threw나 broken-stub이면 예외 형식, leftover면 앞 실행이 남긴 것의, changed면 바뀐 파일의 경로이고 비면 없다(#226). reached는 stub이 닿은, 테스트 프로젝트가 허락한 곳이고 비면 없다(#236). covers는 ID 목록의 것을 그대로 옮기고
    /// 판정과 관계없이 싣는다(Q425). 결과 파일의 covers는 모양만 검사하고 쓰지 않는다.
    /// 문자열은 따옴표, 역슬래시, 제어 문자, 짝 없는 서로게이트만 이스케이프한다. ID의 '+'나 한글은 그대로 둔다.
    /// </summary>
    static string Json(List<Entry> entries, bool gates, Evidence evidence, string session)
    {
        var json = new StringBuilder("{\n  \"session\": ").Append(Quote(session)).Append(",\n");
        if (!gates) json.Append("  \"gates\": \"off\",\n");
        json.Append("  \"properties\": [");
        for (var i = 0; i < entries.Count; i++)
        {
            var (id, outcome, verdict, stubs, _) = entries[i];
            json.Append(i == 0 ? "\n" : ",\n").Append("    {\n");
            List<string> fields = [Field("id", Quote(id))];
            if (evidence.CoversOf(id) is { } requirements) fields.Add(Field("covers", Strings(requirements)));
            fields.Add(Field("verdict", Quote(verdict)));
            if (stubs is not null)
            {
                fields.Add(Field("stubs", string.Create(CultureInfo.InvariantCulture,
                    $"{{\n        \"rejected\": {stubs.Count(s => s.End == StubEnd.Rejected)},\n        \"total\": {stubs.Count}\n      }}")));
                List<string> notRejected = [.. stubs.Where(s => s.End != StubEnd.Rejected)
                    .Select(s => "        {\n          \"stub\": " + Quote(s.Stub) + (s.Variant is { } variant ? ",\n          \"variant\": " + Quote(variant) : "")
                        + ",\n          \"reason\": " + Quote(ReasonOf(s.End))
                        + (s.End is StubEnd.Threw or StubEnd.Broken && s.Exception is { } thrown ? ",\n          \"exception\": " + Quote(thrown) : "")
                        + (s.End is StubEnd.Leftover or StubEnd.Changed ? ",\n          \"path\": " + Quote(s.Leftover!) : "")
                        + (s.End == StubEnd.Blocked ? ",\n          \"attempt\": " + Quote(s.Leftover!) + (s.Exception is { } allow ? ",\n          \"allow\": " + Quote(allow) : "") : "") + "\n        }")];
                if (evidence.ReachedBy(id) is { Count: > 0 } reached) fields.Add(Field("reached", Strings(reached)));
                if (notRejected.Count > 0) fields.Add(Field("notRejected", "[\n" + string.Join(",\n", notRejected) + "\n      ]"));
            }

            if (outcome is not null)
            {
                if (outcome.NotReproduced) fields.Add(Field("reproduced", "false"));
                if (outcome.Counterexample is { } values)
                    fields.Add(Field("counterexample", Strings(values)));
                if (outcome.Exception is { } exception) fields.Add(Field("exception", Quote(exception)));
                if (outcome.Replay is { } replay) fields.Add(Field("replay", Quote(replay)));
                if (outcome.Signature is { } signature) fields.Add(Field("signature", Quote(signature)));
                if (outcome.Stale) fields.Add(Field("stale", "true"));
                if (outcome.Seed is { } seed) fields.Add(Field("seed", Quote(seed)));
            }

            json.Append(string.Join(",\n", fields)).Append("\n    }");
        }

        return json.Append(entries.Count == 0 ? "]\n}\n" : "\n  ]\n}\n").ToString();
    }

    static string Field(string name, string value) => "      " + Quote(name) + ": " + value;

    /// <summary>항목 안의 문자열 배열: 원소마다 한 줄.</summary>
    static string Strings(IReadOnlyList<string> values) =>
        values.Count == 0 ? "[]" : "[\n" + string.Join(",\n", values.Select(v => "        " + Quote(v))) + "\n      ]";

    static string Quote(string text)
    {
        var quoted = new StringBuilder(text.Length + 2).Append('"');
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var lone = (char.IsHighSurrogate(c) && !(i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])))
                || (char.IsLowSurrogate(c) && !(i > 0 && char.IsHighSurrogate(text[i - 1])));
            quoted.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\b' => "\\b",
                '\f' => "\\f",
                _ when c < ' ' || lone => string.Create(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}"),
                _ => c.ToString(),
            });
        }

        return quoted.Append('"').ToString();
    }
}
